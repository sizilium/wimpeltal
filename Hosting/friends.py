"""Private contact list. Caller has authenticated the profile and locked the transaction."""

import hashlib
import json
import re
import secrets
import unicodedata

if __package__:
    from . import rooms
else:
    import rooms

SCHEMA = """
CREATE TABLE IF NOT EXISTS directory (
 profile BLOB PRIMARY KEY REFERENCES profiles(id) ON DELETE CASCADE,
 public TEXT NOT NULL UNIQUE, name TEXT NOT NULL, folded TEXT NOT NULL, avatar INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS contacts (
 sender BLOB NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
 recipient BLOB NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
 accepted INTEGER NOT NULL, PRIMARY KEY(sender,recipient)
);
CREATE INDEX IF NOT EXISTS contacts_recipient ON contacts(recipient);
CREATE TABLE IF NOT EXISTS friend_presence (
 profile BLOB PRIMARY KEY REFERENCES profiles(id) ON DELETE CASCADE,
 expires REAL NOT NULL
);
CREATE INDEX IF NOT EXISTS friend_presence_expiry ON friend_presence(expires);
CREATE TABLE IF NOT EXISTS direct_chats (
 chat INTEGER PRIMARY KEY, sender BLOB NOT NULL, recipient BLOB NOT NULL,
 last INTEGER NOT NULL, UNIQUE(sender,recipient),
 FOREIGN KEY(sender,recipient) REFERENCES contacts(sender,recipient) ON DELETE CASCADE
);
CREATE TABLE IF NOT EXISTS direct_messages (
 chat INTEGER NOT NULL REFERENCES direct_chats(chat) ON DELETE CASCADE,
 seq INTEGER NOT NULL, from_sender INTEGER NOT NULL, nonce TEXT NOT NULL,
 expires REAL NOT NULL, text TEXT, unread INTEGER,
 PRIMARY KEY(chat,seq), UNIQUE(chat,from_sender,nonce)
);
CREATE INDEX IF NOT EXISTS direct_expiry ON direct_messages(expires);
CREATE INDEX IF NOT EXISTS direct_unread ON direct_messages(chat,from_sender) WHERE unread=1;
CREATE TABLE IF NOT EXISTS invites (
 host BLOB NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
 recipient BLOB NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
 room TEXT NOT NULL REFERENCES rooms(room) ON DELETE CASCADE,
 PRIMARY KEY(host,recipient)
);
CREATE INDEX IF NOT EXISTS invites_recipient ON invites(recipient);
CREATE INDEX IF NOT EXISTS invites_room ON invites(room);
"""

PRESENCE_SECONDS = 35
HISTORY_SECONDS = 86400
HISTORY_LIMIT = 100


def cleanup(db, now):
    db.execute("DELETE FROM friend_presence WHERE expires<=?", (now,))
    db.execute("DELETE FROM direct_messages WHERE expires<=?", (now,))


def fold(name):
    return unicodedata.normalize("NFKC", name).casefold()


def update(db, profile, state):
    name = state.get("name", "")
    db.execute(
        """INSERT INTO directory VALUES(?,?,?,?,?) ON CONFLICT(profile) DO UPDATE
                  SET name=excluded.name,folded=excluded.folded,avatar=excluded.avatar""",
        (profile, secrets.token_urlsafe(16), name, fold(name), state.get("avatar") or 0),
    )


def migrate(db):
    # Existing players are searchable before their next login.
    with db:
        db.execute("BEGIN IMMEDIATE")
        for profile, state in db.execute(
            """SELECT p.profile,p.state FROM progress p JOIN profiles ON profiles.id=p.profile
                                         LEFT JOIN directory d ON d.profile=p.profile WHERE d.profile IS NULL"""
        ):
            update(db, profile, json.loads(state))


def error(status, reason):
    return status, dict(error=reason)


def card(public, name, avatar):
    return dict(id=public, name=name, avatar=avatar)


def summary(db, me):
    result = dict(friends=[], incoming=[], outgoing=[], sent=[], invites=[], results=[])
    for personal, accepted, public, name, avatar, online, unread in db.execute(
        """SELECT c.sender=?1,c.accepted,d.public,d.name,d.avatar,p.profile IS NOT NULL,
                  (SELECT count(*) FROM direct_messages m WHERE m.chat=t.chat AND unread=1
                   AND m.from_sender=(c.sender!=?1))
           FROM contacts c
           JOIN directory d ON d.profile=CASE WHEN c.sender=?1 THEN c.recipient ELSE c.sender END
           LEFT JOIN friend_presence p ON p.profile=d.profile
           LEFT JOIN direct_chats t ON t.sender=c.sender AND t.recipient=c.recipient
           WHERE c.sender=?1 OR c.recipient=?1 ORDER BY d.folded,d.public""",
        (me,),
    ):
        item = card(public, name, avatar)
        if accepted:
            item.update(online=bool(online), unread=unread)
        key = "friends" if accepted else ("outgoing" if personal else "incoming")
        result[key].append(item)
    for personal, public, name, avatar in db.execute(
        """SELECT host=?1,d.public,d.name,d.avatar FROM invites
           JOIN directory d ON d.profile=CASE WHEN host=?1 THEN recipient ELSE host END
           WHERE host=?1 OR recipient=?1 ORDER BY d.folded,d.public""",
        (me,),
    ):
        result["sent" if personal else "invites"].append(card(public, name, avatar))
    return result


def search(db, me, req, now, limited):
    query = req.get("query")
    if not isinstance(query, str) or not 3 <= len(query.strip()) <= 48:
        return error(400, "invalid")
    if limited(db, b"search:" + me, now, 60, 40):
        return error(429, "limited")
    result = summary(db, me)
    text = fold(query.strip())
    result["results"] = [
        card(*r)
        for r in db.execute(
            """
          SELECT public,name,avatar FROM directory d WHERE profile!=? AND instr(folded,?)>0
          AND NOT EXISTS(SELECT 1 FROM contacts WHERE (sender=? AND recipient=d.profile)
                        OR (recipient=? AND sender=d.profile))
          ORDER BY folded=? DESC,folded,public LIMIT 12""",
            (me, text, me, me, text),
        )
    ]
    return 200, result


def full(db, profile):
    return (
        db.execute(
            "SELECT count(*) FROM contacts WHERE sender=? OR recipient=?", (profile, profile)
        ).fetchone()[0]
        >= 100
    )


def direct(db, me, peer, sender, req, now, limited):
    # The direction of the original request identifies the contact even when
    # both people write at once. Only a conversation-local sequence is public.
    mine = me == sender
    pair = (me, peer) if mine else (peer, me)
    chat, last = db.execute(
        "SELECT chat,last FROM direct_chats WHERE sender=? AND recipient=?", pair
    ).fetchone() or (None, 0)
    action = req["action"]
    if action == "message":
        text, nonce = req.get("text"), req.get("nonce")
        if (
            not isinstance(nonce, str) or not re.fullmatch(r"[a-fA-F0-9]{32}", nonce)
            or not isinstance(text, str) or len(text) > 240 or not text.strip()
            or re.search(r"[\x00-\x1f\x7f-\x9f\ud800-\udfff\u202a-\u202e\u2066-\u2069]", text)
            or re.search(r"\[\s*map\b", text, re.IGNORECASE)
            or req.keys() - {"op", "action", "version", "id", "nonce", "text"}
        ):
            return error(400, "invalid")
        nonce = nonce.lower()
        if not db.execute(
            "SELECT 1 FROM direct_messages WHERE chat=? AND from_sender=? AND nonce=?", (chat, mine, nonce)
        ).fetchone():
            if limited(db, b"direct:" + me, now, 10, 10):
                return error(429, "limited")
            last += 1
            if chat is None:
                chat = db.execute(
                    "INSERT INTO direct_chats(sender,recipient,last) VALUES(?,?,1)", pair
                ).lastrowid
            else:
                db.execute("UPDATE direct_chats SET last=? WHERE chat=?", (last, chat))
            db.execute(
                "INSERT INTO direct_messages VALUES(?,?,?,?,?,?,1)",
                (chat, last, mine, nonce, now + HISTORY_SECONDS, text.strip()),
            )
            # Keep only a retry receipt for evicted messages until expiry.
            if last > HISTORY_LIMIT:
                db.execute(
                    "UPDATE direct_messages SET text=NULL,unread=NULL WHERE chat=? AND seq=?",
                    (chat, last - HISTORY_LIMIT),
                )
    elif action == "read":
        through = req.get("through")
        if type(through) is not int or not 1 <= through <= last:
            return error(400, "invalid")
        db.execute(
            "UPDATE direct_messages SET unread=0 WHERE chat=? AND from_sender=? AND seq<=? AND unread=1",
            (chat, not mine, through),
        )
    online = db.execute("SELECT 1 FROM friend_presence WHERE profile=?", (peer,)).fetchone()
    reply = dict(online=bool(online))
    if action == "messages" and "cursor" in req:
        # A visible conversation polls frequently. Return only presence if the
        # retained window is unchanged. Expiry or a new friendship invalidates it.
        first = db.execute(
            "SELECT seq,expires FROM direct_messages WHERE chat=? AND seq>? ORDER BY seq LIMIT 1",
            (chat, last - HISTORY_LIMIT),
        ).fetchone()
        cursor = hashlib.sha256(repr((first,last)).encode()).hexdigest()[:24]
        reply["cursor"] = cursor
        if req["cursor"] == cursor:
            return 200, reply
    reply["messages"] = [
        dict(id=seq, mine=bool(own), text=text)
        for seq, own, text in db.execute(
            """SELECT seq,from_sender=?,text FROM direct_messages
               WHERE chat=? AND seq>? AND text IS NOT NULL ORDER BY seq""",
            (mine, chat, last - HISTORY_LIMIT),
        )
    ]
    return 200, reply


def handle(db, me, req, now, limited):
    action = req.get("action")
    if action == "list":
        if req.get("presence") is True:
            db.execute(
                "INSERT OR REPLACE INTO friend_presence VALUES(?,?)", (me, now + PRESENCE_SECONDS)
            )
        return 200, summary(db, me)
    if action == "search":
        return search(db, me, req, now, limited)
    public = req.get("id")
    if not isinstance(public, str) or not re.fullmatch(r"[A-Za-z0-9_-]{22}", public):
        return error(400, "invalid")
    row = db.execute("SELECT profile,name FROM directory WHERE public=?", (public,)).fetchone()
    if not row:
        return error(404, "missing")
    peer, name = row
    if me == peer:
        return error(400, "invalid")
    chatting = action in ("messages", "message", "read")
    if chatting:
        if limited(db, b"direct-poll:" + me, now, 60, 240):
            return error(429, "limited")
    elif limited(db, b"social:" + me, now, 60, 60):
        return error(429, "limited")
    pair = (me, peer, peer, me)
    relation = db.execute(
        """SELECT sender,accepted FROM contacts WHERE
        (sender=? AND recipient=?) OR (sender=? AND recipient=?)""",
        pair,
    ).fetchone()
    conflict = error(409, "conflict")
    if chatting:
        if not relation or not relation[1]:
            return conflict
        return direct(db, me, peer, relation[0], req, now, limited)
    code = None
    if action == "request":
        if not name:
            return error(404, "missing")
        if not db.execute("SELECT 1 FROM directory WHERE profile=? AND name!=''", (me,)).fetchone():
            return error(400, "invalid")
        if relation:
            return conflict
        if (
            full(db, me)
            or full(db, peer)
            or limited(db, b"request:" + me, now, 3600, 20)
            or db.execute(
                "SELECT 1 FROM limits WHERE bucket=? AND expires>?", (b"rejected:" + me + peer, now)
            ).fetchone()
        ):
            return error(429, "limited")
        db.execute("INSERT INTO contacts VALUES (?,?,0)", (me, peer))
    elif action == "accept":
        if relation != (peer, 0):
            return conflict
        db.execute("UPDATE contacts SET accepted=1 WHERE sender=? AND recipient=?", (peer, me))
    elif action in ("decline", "remove"):
        if not relation or relation[1] != (action == "remove"):
            return conflict
        db.execute(
            "DELETE FROM contacts WHERE (sender=? AND recipient=?) OR (sender=? AND recipient=?)", pair
        )
        db.execute("DELETE FROM invites WHERE (host=? AND recipient=?) OR (host=? AND recipient=?)", pair)
        if relation[0] == peer or action == "remove":
            db.execute("INSERT OR REPLACE INTO limits VALUES(?,?,1)", (b"rejected:" + peer + me, now + 86400))
    elif action == "invite":
        room = rooms.find(db, "host=? AND phase='waiting'", me)
        if not room or not rooms.can_invite(db, room, peer):
            return conflict
        # Friends, or the original guests of a loaded match.
        if not (relation and relation[1]) and (
            peer not in rooms.reservations(db, room["room"])[0] or rooms.turned_down(db, me, peer, now)
        ):
            return conflict
        if limited(db, b"invite:" + me, now, 60, 10) or limited(db, b"invite:" + me + peer, now, 60, 1):
            return error(429, "limited")
        db.execute(
            "INSERT INTO invites VALUES(?,?,?) ON CONFLICT(host,recipient) DO NOTHING", (me, peer, room["room"])
        )
    elif action == "dismiss":
        db.execute("DELETE FROM invites WHERE host=? AND recipient=?", (peer, me))
    elif action == "join":
        row = db.execute(
            """SELECT code FROM rooms r JOIN invites i ON i.room=r.room WHERE i.recipient=?
            AND i.host=? AND r.phase='waiting'""",
            (me, peer),
        ).fetchone()
        if not row:
            return conflict
        code = row[0]
    else:
        return error(400, "invalid")
    result = summary(db, me)
    if code:
        result["code"] = code
    return 200, result
