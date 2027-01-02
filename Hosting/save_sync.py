"""Private Wimpeltal save sync. Mount application at ./save-sync behind HTTPS."""
import base64
from calendar import monthrange
from datetime import datetime, timezone
import hashlib
import json
import ipaddress
import math
import os
from pathlib import Path
import re
import secrets
import sqlite3
if __package__:
    from . import sso, rooms, friends
else:
    import sso, rooms, friends
import time
from contextlib import closing

MAX_FILE = 32 * 1024**2
MAX_REQUEST = (MAX_FILE + 2) // 3 * 4 + 4096
# Missions beside the campaign and the one with which they open. A number that is not
# in the game yet does no harm here, so the service can be updated before the game.
SIDE_MISSIONS = {"1202":13, "1301":14, "2801":29}
ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789'
SCHEMA = """
CREATE TABLE IF NOT EXISTS profiles (id BLOB PRIMARY KEY, created INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS activity (
 profile BLOB PRIMARY KEY REFERENCES profiles(id) ON DELETE CASCADE, seen REAL NOT NULL);
CREATE INDEX IF NOT EXISTS last_activity ON activity(seen);
CREATE TABLE IF NOT EXISTS maintenance (job TEXT PRIMARY KEY, due REAL NOT NULL);
CREATE TRIGGER IF NOT EXISTS start_activity AFTER INSERT ON profiles BEGIN
 INSERT INTO activity VALUES (NEW.id, NEW.created);
END;
CREATE TABLE IF NOT EXISTS progress (profile BLOB PRIMARY KEY, state TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS advice_holds (
 profile BLOB NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
 topic TEXT NOT NULL, receipt TEXT NOT NULL, expires REAL NOT NULL,
 PRIMARY KEY(profile,topic,receipt)
);
CREATE TABLE IF NOT EXISTS devices (token BLOB PRIMARY KEY, profile BLOB NOT NULL);
CREATE TABLE IF NOT EXISTS pairing (pin BLOB PRIMARY KEY, profile BLOB UNIQUE, expires INTEGER);
CREATE TABLE IF NOT EXISTS saves (
 profile BLOB NOT NULL, name TEXT NOT NULL, rev INTEGER NOT NULL,
 digest TEXT, stamp INTEGER NOT NULL, data BLOB, PRIMARY KEY(profile,name)
);
CREATE TABLE IF NOT EXISTS attempts (bucket BLOB PRIMARY KEY, failures INTEGER, retry INTEGER);
CREATE TABLE IF NOT EXISTS limits (bucket BLOB PRIMARY KEY, expires INTEGER, count INTEGER);
"""

def identity(code):
    return hashlib.sha256(code.encode("ascii")).digest()

def slot_name(name):
    return (isinstance(name, str) and len(name)<=133 and re.fullmatch(r'[^/\\\x00-\x1f\x7f]{1,128}\.save', name)
            and len(name.encode("utf-8")) <= 255 and len(name.encode("utf-16-le")) <= 266
            and name[:-5].strip())

def limited(db, key, now, seconds, maximum):
    db.execute("DELETE FROM limits WHERE expires <= ?", (now,))
    db.execute("""INSERT INTO limits VALUES (?, ?, 1)
                  ON CONFLICT(bucket) DO UPDATE SET count=count+1""", (key, now + seconds))
    return db.execute("SELECT count FROM limits WHERE bucket=?", (key,)).fetchone()[0] > maximum

def valid_setting(key, value):
    if key in ("music","sfx","fastBuilding","pathwayScrolling","invertScrolling","fullscreen","advisor"):
        return type(value) is bool
    if key in ("musicVolume","sfxVolume"):
        return type(value) is int and 0 <= value <= 100
    if key == "lastMission":
        return type(value) is int and 1 <= value <= 9999
    if key == "messages":
        return type(value) is int and 0 <= value <= 3
    if key == "graphics":
        return value in ("auto","low","medium","high")
    if key == "language":
        return value in ("system","de","en","it","fr","es","nl","pt","pl","tr","sv", "zh", "hi", "ar")
    return False


def merge_settings(state, changes):
    # Only explicit edits are sent. A stale volume never blocks a new language,
    # and older clients omitting a key cannot clear it.
    if not isinstance(changes, dict):
        return
    for key, edit in changes.items():
        if not isinstance(edit, dict) or not valid_setting(key, edit.get("value")):
            continue
        old = state.get("settings", {}).get(key, {})
        rev, current = edit.get("rev"), old.get("rev", 0)
        if type(rev) is not int or not 0 <= rev <= current:
            continue
        at = edit.get("at")
        # A connected device can edit offline on an older revision. Use
        # the actual choice time only when both edits are dated. Legacy
        # imports and devices with invalid clocks retain revision checks.
        if type(at) is not int or not 0 < at <= int(time.time()*1000) + 300_000:
            at = None
        if rev != current and not (at and old.get("at") and at > old["at"]):
            continue
        # Choosing the existing value again can supersede a third device's
        # outstanding edit. An identical retry must never bump the revision.
        if old.get("value") == edit["value"] and (not at or at <= old.get("at", 0)):
            continue
        updated = dict(value=edit["value"], rev=current+1)
        if at:
            updated["at"] = at
        state.setdefault("settings", {})[key] = updated


def valid_topic(key):
    return isinstance(key, str) and re.fullmatch("[a-z][a-zA-Z0-9]{0,39}", key)


def valid_receipt(value):
    return isinstance(value, str) and re.fullmatch("[a-f0-9]{24}", value)


def advice_limit(key):
    return 1 if re.fullmatch("welcome|tipSettings|cursorTip|stockTip|balanceTip|tribockTip|depotTip|story[1-5]", key) else 3


def merge_advice(state, changes):
    # Merge the actual displays, not a device's total. Retried sync requests
    # and restores of older profiles cannot increment or reset a count.
    if not isinstance(changes, dict) or len(changes) > 256:
        return
    for key, ids in changes.items():
        if not valid_topic(key) or not isinstance(ids, list) or len(ids) > 3:
            continue
        seen = state.setdefault("advice", {})
        if key not in seen and len(seen) >= 256:
            continue
        for token in ids:
            if valid_receipt(token):
                row = seen.setdefault(key, [])
                if len(row) < advice_limit(key) and token not in row:
                    row.append(token)


def reserve_advice(db, profile, req, now):
    # BEGIN IMMEDIATE serializes the last available display across devices.
    # Menu changes and invalidated map targets leave only a short-lived hold.
    key, token = req.get("key"), req.get("id")
    if not valid_topic(key) or not valid_receipt(token):
        return 400, {}
    if type(req.get("shown")) is bool:
        if req["shown"]:
            merge_progress(db, profile, {"advice": {key: [token]}})
        db.execute("DELETE FROM advice_holds WHERE profile=? AND topic=? AND receipt=?", (profile, key, token))
        return 200, {}
    state = merge_progress(db, profile, {"advice": {key: req.get("seen")}})
    seen = state.get("advice", {}).get(key, [])
    db.execute("DELETE FROM advice_holds WHERE profile=? AND expires<=?", (profile, now))
    held = {r[0] for r in db.execute(
        "SELECT receipt FROM advice_holds WHERE profile=? AND topic=?", (profile, key))}
    allowed = token not in seen and len((held - {token}).union(seen)) < advice_limit(key)
    if allowed:
        db.execute("INSERT OR REPLACE INTO advice_holds VALUES (?,?,?,?)", (profile, key, token, now+15))
    return 200, dict(allowed=allowed, seen=seen)


def merge_progress(db, profile, incoming):
    """Merge inside the same BEGIN IMMEDIATE as authentication and the slot list."""
    row = db.execute("SELECT state FROM progress WHERE profile=?", (profile,)).fetchone()
    state = json.loads(row[0]) if row else {
        "v":1, "unlocked":5, "wins":{}, "avatar":None, "avatarRev":0
    }
    identity_before = state.get("name"), state["avatar"]
    merge_settings(state, incoming.get("settings"))
    merge_advice(state, incoming.get("advice"))
    # Only an explicit choice based on the current revision can change a face.
    avatar, rev = incoming.get("avatar"), incoming.get("avatarRev")
    # Older tabs retain their last visible portrait even after receiving a
    # newer revision. Do not let that stale choice overwrite an unseen face.
    supported = incoming.get("avatarCount", 6)
    can_replace = (state["avatar"] is None or state["avatar"] < 6 or
                   (type(supported) is int and supported > state["avatar"]))
    if (can_replace and type(avatar) is int and 0 <= avatar < 18 and type(rev) is int and
            rev == state["avatarRev"] and avatar != state["avatar"]):
        state["avatar"] = avatar
        state["avatarRev"] += 1
    name, name_rev = incoming.get("name"), incoming.get("nameRev")
    if (isinstance(name,str) and len(name)<=24 and not re.search(r"[\x00-\x1f\x7f-\x9f\ud800-\udfff\u202a-\u202e\u2066-\u2069]",name)
            and type(name_rev) is int and name_rev==state.get("nameRev",0) and name.strip()!=state.get("name","")):
        state.update(name=name.strip(),nameRev=name_rev+1)
    unlocked = incoming.get("unlocked")
    if type(unlocked) is int and 5 <= unlocked <= 9999:
        state["unlocked"] = max(state["unlocked"], unlocked)
    wins = incoming.get("wins")
    if isinstance(wins, dict) and len(wins) <= 9999:
        for number, record in wins.items():
            if (not re.fullmatch("[1-9][0-9]{0,3}", number) or SIDE_MISSIONS.get(number, int(number)) > state["unlocked"]
                    or not isinstance(record, dict) or record.get("won") is not True):
                continue
            win = state["wins"].setdefault(number, {"won":True, "pennants":0})
            best, pennants = record.get("best"), record.get("pennants")
            if type(best) is int and 0 <= best < 2**53:
                win["best"] = min(win.get("best", best), best)
            if type(pennants) is int and 0 <= pennants <= 3:
                win["pennants"] = max(win["pennants"], pennants)
    encoded = json.dumps(state, separators=(",",":"))
    if not row or row[0] != encoded:
        db.execute("INSERT OR REPLACE INTO progress VALUES (?,?)", (profile,encoded))
        if not row or identity_before != (state.get("name"), state["avatar"]):
            friends.update(db,profile,state)
    return state

def transfer_profile(db, source, target):
    """Move one code-only profile into an authenticated SSO profile under BEGIN IMMEDIATE."""
    if (source == target or db.execute("SELECT 1 FROM identities WHERE profile=?", (source,)).fetchone()
            or not db.execute("SELECT 1 FROM identities WHERE profile=?", (target,)).fetchone()):
        return 409, {}
    # Never reassign a live seat, or give one profile two seats in a saved game.
    seats = "(host,guest,third,fourth)"
    if (db.execute(f"SELECT 1 FROM rooms WHERE phase!='closed' AND ? IN {seats}", (source,)).fetchone()
            or db.execute("SELECT 1 FROM mp_restored JOIN rooms USING(room) WHERE phase!='closed' "
                          "AND ? IN (mp_restored.guest,mp_restored.third,mp_restored.fourth)", (source,)).fetchone()
            or db.execute(f"SELECT 1 FROM mp_saves WHERE ? IN {seats} AND ? IN {seats}", (source,target)).fetchone()
            or db.execute("SELECT 1 FROM mp_saves a JOIN mp_saves b USING(id) WHERE a.host=? AND b.host=?",
                          (source,target)).fetchone()):
        return 409, {"error":"seats"}
    count, used = db.execute("SELECT count(*),coalesce(sum(bytes),0) FROM mp_saves WHERE host IN (?,?)",
                             (source,target)).fetchone()
    if count > 32 or used > 128 * 1024**2:
        return 507, {}
    peers = db.execute("SELECT sender,recipient,accepted FROM contacts WHERE sender=? OR recipient=?",
                       (source,source)).fetchall()
    existing = {b if a == target else a for a,b in db.execute(
        "SELECT sender,recipient FROM contacts WHERE sender=? OR recipient=?", (target,target))}
    if len((existing | {b if a == source else a for a,b,_ in peers}) - {target,source}) > 100:
        return 507, {}

    # Keep target revisions (including tombstones) valid for other devices.
    # Never replace a different same-named save or a second resume.
    slots = {n:d for n,d in db.execute("SELECT name,digest FROM saves WHERE profile=?", (target,))}
    used = db.execute("SELECT coalesce(sum(length(data)),0) FROM saves WHERE profile=?", (target,)).fetchone()[0]
    count = sum(bool(d) for d in slots.values())
    moves = []
    for name,digest,size in db.execute("SELECT name,digest,length(data) FROM saves WHERE profile=? AND data IS NOT NULL ORDER BY name",
                                       (source,)):
        if slots.get(name) == digest:
            continue
        dest = name
        if dest in slots:
            base = "Fortsetzen" if name == "@resume" else name[:-5]
            i = 1
            while True:
                dest = f"{base[:54]} ({i}).save"
                if dest not in slots:
                    break
                i += 1
        slots[dest] = digest
        count += 1
        used += size
        moves.append((target,dest,source,name))
    if len(slots) > 8192 or count > 512 or used > 128 * 1024**2:
        return 507, {}
    db.executemany("UPDATE saves SET profile=?,name=?,rev=1 WHERE profile=? AND name=?", moves)

    old = db.execute("SELECT state FROM progress WHERE profile=?", (source,)).fetchone()
    if old:
        state = json.loads(old[0])
        current = merge_progress(db,target,{})
        for field in ("name","avatar"):
            if current.get(field) in (None, ""):
                state[field+"Rev"] = current.get(field+"Rev",0)
            else:
                state.pop(field,None)
        state["avatarCount"] = 18
        state["settings"] = {k:dict(v,rev=0) for k,v in state.get("settings",{}).items()
                             if k not in current.get("settings",{})}
        merge_progress(db,target,state)

    for sender,recipient,accepted in peers:
        peer = recipient if sender == source else sender
        if peer == target:
            continue
        if peer in existing:
            if accepted:
                db.execute("UPDATE contacts SET accepted=1 WHERE (sender=? AND recipient=?) OR (sender=? AND recipient=?)",
                           (target,peer,peer,target))
        else:
            a,b = (target,peer) if sender == source else (peer,target)
            db.execute("INSERT INTO contacts VALUES (?,?,?)", (a,b,accepted))
    db.execute("UPDATE OR IGNORE invites SET recipient=? WHERE recipient=? AND host<>?", (target,source,target))

    # The composite mp_events FK must match again by commit. No event log,
    # replay seat number or multiplayer payload is rewritten.
    db.execute("PRAGMA defer_foreign_keys=ON")
    db.execute("UPDATE mp_events SET host=? WHERE host=?", (target,source))
    db.execute("UPDATE mp_worlds SET host=? WHERE host=?", (target,source))
    for seat in ("host","guest","third","fourth"):
        db.execute(f"UPDATE mp_saves SET {seat}=? WHERE {seat}=?", (target,source))
    # Retire all source credentials. A shared device must not gain SSO access.
    for table in ("devices","pairing","progress","saves","signins"):
        db.execute(f"DELETE FROM {table} WHERE profile=?", (source,))
    db.execute("DELETE FROM transfers WHERE source=?", (source,))
    db.execute("DELETE FROM profiles WHERE id=?", (source,))
    return 200, {"transferred":True}


def expired(seen, now, linked):
    last = datetime.fromtimestamp(seen, timezone.utc)
    months = 24 if linked else 8
    years, month = divmod(last.month - 1 + months, 12)
    year, month = last.year + years, month + 1
    day = min(last.day, monthrange(year, month)[1])
    return last.replace(year=year, month=month, day=day).timestamp() <= now


def purge_inactive(db, now, scheduled=False):
    # The write lock serialises the decision with sign-in, sync and transfer.
    if scheduled and db.execute("SELECT 1 FROM maintenance WHERE job='expiry' AND due>?", (now,)).fetchone():
        return 0
    # Eight calendar months always span more than 240 days. Use the index
    # to narrow the scan, then apply the exact UTC deadline per profile.
    rows = db.execute("""
        SELECT a.profile,seen,EXISTS(SELECT 1 FROM identities i WHERE i.profile=a.profile)
        FROM activity a WHERE seen<=? """, (now-240*86400,)).fetchall()
    count = 0
    for profile,seen,linked in rows:
        if not expired(seen,now,linked):
            continue
        db.execute("DELETE FROM rooms WHERE "+rooms.MEMBER+" OR room IN (SELECT room FROM mp_restored "
                   "WHERE ? IN (guest,third,fourth))", (profile,)*5)
        for table in ("devices","identities","pairing","progress","saves","signins"):
            db.execute(f"DELETE FROM {table} WHERE profile=?", (profile,))
        db.execute("DELETE FROM transfers WHERE source=? OR target=?", (profile,profile))
        db.execute("DELETE FROM profiles WHERE id=?", (profile,))
        count += 1
        if scheduled and count >= 8:
            break
    db.execute("DELETE FROM transfers WHERE expires<=?", (now,))
    db.execute("INSERT OR REPLACE INTO maintenance VALUES ('expiry',?)",
               (now+(60 if scheduled and count>=8 else 86400),))
    return count


class Service:
    def __init__(self, path, origin):
        self.path, self.origin = Path(path).resolve(), origin
        if not origin or not (origin.startswith("https://") or re.fullmatch(r"http://(localhost|127\.0\.0\.1):\d+", origin)):
            raise ValueError("Set WIMPELTAL_ORIGIN to the exact external HTTPS origin")
        self.path.parent.mkdir(parents=True, mode=0o700, exist_ok=True)
        if os.name == "posix":
            self.path.touch(mode=0o600, exist_ok=True)
            self.path.chmod(0o600)
        with closing(sqlite3.connect(self.path)) as db:
            db.executescript(SCHEMA+sso.SCHEMA+rooms.SCHEMA+friends.SCHEMA)
            rooms.migrate(db)
            friends.migrate(db)
            # Only creation time was recorded before migration. Never infer
            # inactivity from account age or the timestamp of a copied save.
            db.execute("INSERT OR IGNORE INTO activity SELECT id,? FROM profiles", (time.time(),))
            db.commit()

    def cleanup(self, now=None):
        with closing(sqlite3.connect(self.path, timeout=30)) as db, db:
            db.execute("PRAGMA foreign_keys=ON")
            db.execute("BEGIN IMMEDIATE")
            now = time.time() if now is None else now
            friends.cleanup(db, now)
            return purge_inactive(db, now)

    def handle(self, env):
        if env["REQUEST_METHOD"]=="GET" and env.get("QUERY_STRING")=="providers":
            return 200, {"available":sso.available(), "multiplayer":1, "multiSeats":4, "coopSeats":8,
                         "playerSettings":1, "maxRuleset":rooms.RULESET, "friends":1, "directChat":1,
                         "multiSaves":1, "worlds":1}
        if env["REQUEST_METHOD"] != "POST":
            return 405, {}
        if env.get("HTTP_ORIGIN") != self.origin or env.get("QUERY_STRING"):
            return 403, {}
        if env.get("CONTENT_TYPE") != "application/json":
            return 415, {}
        size = int(env.get("CONTENT_LENGTH") or 0)
        if not 0 < size <= MAX_REQUEST:
            return 413, {}
        body = env["wsgi.input"].read(size)
        if len(body) != size:
            return 400, {}
        req = json.loads(body.decode("utf8"))
        if not isinstance(req, dict):
            return 400, {}
        with closing(sqlite3.connect(self.path, timeout=5)) as db, db:
            db.execute("PRAGMA foreign_keys=ON")
            db.execute("BEGIN IMMEDIATE")
            now = time.time()
            rooms.cleanup(db, now)
            friends.cleanup(db, now)
            purge_inactive(db,now,scheduled=True)
            peer = env.get("REMOTE_ADDR", "127.0.0.1")
            if os.getenv("WIMPELTAL_TRUST_LOCAL_PROXY") == "1" and peer in ("127.0.0.1", "::1"):
                peer = env.get("HTTP_X_WIMPELTAL_PEER", peer)
            address = ipaddress.ip_address(peer)
            client = address.packed[:8] if address.version == 6 else address.packed
            polling = req.get("op") == "multi" and req.get("action") == "poll"
            key = b"poll:" + client if polling else client
            if limited(db, hashlib.sha256(key).digest(), now, 60, 2400 if polling else 600):
                return 429, {}
            if req.get("op") in ("providers","authorize","authenticate"):
                if req["op"]!="providers" and limited(db,hashlib.sha256(b"signin:"+client).digest(),now,600,40):
                    return 429, {"retry":60}
                return sso.handle(db,self.origin,req,env.get("HTTP_AUTHORIZATION",""),now,
                                  lambda: ''.join(secrets.choice(ALPHABET) for _ in range(24)))
            db.execute("DELETE FROM pairing WHERE expires<=?", (now,))
            # Only a hash of the direct peer is retained. Never trust a client-supplied IP header.
            bucket = hashlib.sha256(b"code:"+client).digest()
            db.execute("DELETE FROM attempts WHERE retry <= ?", (now-900,))
            attempt = db.execute("SELECT failures,retry FROM attempts WHERE bucket=?", (bucket,)).fetchone()
            blocked = attempt and attempt[1] > now
            if blocked and req.get("op") in ("login","join"):
                return 429, {"retry":math.ceil(attempt[1]-now)}

            def invalid():
                if blocked:
                    return 429, {"retry":math.ceil(attempt[1]-now)}
                failures = min(10, (attempt[0] if attempt else 0) + 1)
                delay = min(300, 1 << (failures-1))
                db.execute("INSERT OR REPLACE INTO attempts VALUES (?,?,?)", (bucket, failures, now+delay))
                return 401, {"retry":delay}

            if req.get("op") == "join":
                pin = req.get("pin")
                if not isinstance(pin,str) or not re.fullmatch("[0-9]{8}",pin):
                    return invalid()
                row = db.execute("SELECT profile FROM pairing WHERE pin=?", (identity(pin),)).fetchone()
                if not row:
                    return invalid()
                db.execute("DELETE FROM attempts WHERE bucket=?", (bucket,))
                db.execute("DELETE FROM pairing WHERE profile=?", row)
                db.execute("UPDATE activity SET seen=max(seen,?) WHERE profile=?", (now,row[0]))
                code = ''.join(secrets.choice(ALPHABET) for _ in range(24))
                db.execute("INSERT INTO devices VALUES (?,?)", (identity(code),row[0]))
                return 201, {"code":code}
            if req.get("op") == "create":
                if limited(db, hashlib.sha256(b"new:"+client).digest(), now, 3600, 12):
                    return 429, {}
                code = ''.join(secrets.choice(ALPHABET) for _ in range(24))
                db.execute("INSERT INTO profiles VALUES (?,?)", (identity(code), now))
                return 201, {"code":code}
            auth = env.get("HTTP_AUTHORIZATION", "")
            if not re.fullmatch(f"Bearer [{ALPHABET}]{{24}}", auth):
                return invalid()
            token = identity(auth[7:])
            row = db.execute("SELECT id FROM profiles WHERE id=? UNION SELECT profile FROM devices WHERE token=?",
                             (token, token)).fetchone()
            if not row:
                return invalid()
            db.execute("UPDATE activity SET seen=? WHERE profile=? AND seen<?", (now,row[0],now))
            if req.get("op") == "login":
                db.execute("DELETE FROM attempts WHERE bucket=?", (bucket,))
                return 200, {"ok":True}
            profile = row[0]
            if req.get("op") == "transfer":
                ticket = req.get("ticket")
                if isinstance(ticket,str):
                    row = db.execute("SELECT target FROM transfers WHERE ticket=? AND device=? AND source=? AND expires>?",
                                     (sso.digest(ticket),token,profile,now)).fetchone()
                    if not row:
                        return 409, {}
                    status, result = transfer_profile(db,profile,row[0])
                    if status == 200:
                        db.execute("UPDATE activity SET seen=max(seen,?) WHERE profile=?", (now,row[0]))
                        code = ''.join(secrets.choice(ALPHABET) for _ in range(24))
                        db.execute("INSERT INTO devices VALUES (?,?)", (identity(code),row[0]))
                        result["code"] = code
                    return status, result
                if blocked:
                    return 429, {"retry":math.ceil(attempt[1]-now)}
                value = req.get("source")
                if not isinstance(value,str):
                    return invalid()
                if re.fullmatch("[0-9]{8}",value):
                    row = db.execute("SELECT profile FROM pairing WHERE pin=?", (identity(value),)).fetchone()
                elif re.fullmatch(f"[{ALPHABET}]{{24}}",value):
                    source_token = identity(value)
                    row = db.execute("SELECT id FROM profiles WHERE id=? UNION SELECT profile FROM devices WHERE token=?",
                                     (source_token,source_token)).fetchone()
                else:
                    return invalid()
                if not row:
                    return invalid()
                return transfer_profile(db,row[0],profile)
            if req.get("op") == "friends":
                return friends.handle(db, profile, req, now, limited)
            if req.get("op") == "multi":
                if polling and limited(db, b"poll:" + profile, now, 60, 420):
                    return 429, {}
                return rooms.handle(db, profile, req, now, limited)
            if req.get("op") == "pair":
                if limited(db, b"pair:"+profile, now, 300, 10):
                    return 429, {}
                while True:
                    pin = f"{secrets.randbelow(100000000):08}"
                    if not db.execute("SELECT 1 FROM pairing WHERE pin=?", (identity(pin),)).fetchone():
                        break
                db.execute("INSERT OR REPLACE INTO pairing VALUES (?,?,?)", (identity(pin),profile,now+300))
                return 200, {"pin":pin}
            return self.sync(db, profile, req, now)

    @staticmethod
    def sync(db, profile, req, now):
        op, name = req.get("op"), req.get("name")
        if op == "advisor":
            return reserve_advice(db, profile, req, now)
        if op == "list":
            rows = db.execute("SELECT name,rev,digest,stamp FROM saves WHERE profile=?", (profile,))
            response = {"profile":hashlib.sha256(profile).hexdigest(),
                        "slots":[dict(name=n, rev=r, hash=h, time=t) for n,r,h,t in rows]}
            # Older clients have no progress field. They still receive the original response.
            progress = req.get("progress")
            if isinstance(progress, dict) and progress.get("v") == 1:
                response["progress"] = merge_progress(db, profile, progress)
            return 200, response
        if (name != "@resume" and not slot_name(name)) or op not in ("get","put","delete"):
            return 400, {}
        key = (profile, name)
        row = db.execute("SELECT rev,digest FROM saves WHERE profile=? AND name=?", key).fetchone()
        rev = row[0] if row else 0
        if type(req.get("rev")) is not int or req["rev"] != rev:
            return 409, {}
        if op == "get":
            if not row or not row[1]:
                return 404, {}
            data = db.execute("SELECT data FROM saves WHERE profile=? AND name=?", key).fetchone()[0]
            return 200, {"data":base64.b64encode(data).decode("ascii")}
        data = digest = None
        stamp = int(now * 1000)
        if op == "put":
            data = base64.b64decode(req["data"], validate=True)
            if len(data) > MAX_FILE or not re.match(rb"^\[game 0\]\r?\n", data) or b"\x00" in data:
                return 422, {}
            if b"[map " not in data or b"[player " not in data:
                return 422, {}
            if b"save_format" in data and not re.search(rb"\[save_end 0\]\r?\n  complete = 1\s*\Z", data):
                return 422, {}
            digest = hashlib.sha256(data).hexdigest()
            if type(req.get("time")) is int and 0 < req["time"] < stamp:
                stamp = req["time"]
            count, used = db.execute("""SELECT count(data),coalesce(sum(length(data)),0)
                FROM saves WHERE profile=? AND name<>?""", key).fetchone()
            if count >= 512 or used + len(data) > 128 * 1024**2:
                return 507, {}
        elif not row or not row[1]:
            return 404, {}
        if not row and db.execute("SELECT count(*) FROM saves WHERE profile=?", (profile,)).fetchone()[0] >= 8192:
            return 507, {}
        # Keep a tombstone so an offline device cannot resurrect an old save.
        db.execute("INSERT OR REPLACE INTO saves VALUES (?,?,?,?,?,?)",
                   (*key, rev+1, digest, stamp, data))
        return 200, dict(rev=rev+1, hash=digest, time=stamp)

    def __call__(self, env, start_response):
        from http import HTTPStatus
        query = env.get("QUERY_STRING","")
        if query.startswith("provider=") or (env["REQUEST_METHOD"]=="GET" and query and query!="providers"):
            return sso.callback(env,self.origin,start_response)
        try:
            status, response = self.handle(env)
        except (ValueError, KeyError, TypeError, RecursionError, OverflowError):
            status, response = 400, {}
        except (OSError, sqlite3.Error):
            status, response = 503, {}
        payload = json.dumps(response, separators=(",",":")).encode("ascii")
        retry = [("Retry-After", str(response["retry"]))] if "retry" in response else []
        start_response(f"{status} {HTTPStatus(status).phrase}", retry + [
            ("Content-Type","application/json"), ("Content-Length",str(len(payload))),
            ("Cache-Control","no-store"), ("X-Content-Type-Options","nosniff")])
        return [payload]

_service = None

def application(environ, start_response):
    global _service
    if _service is None:
        _service = Service(os.environ["WIMPELTAL_SYNC_DB"], os.environ["WIMPELTAL_ORIGIN"])
    return _service(environ, start_response)



if __name__ == "__main__":
    import sys
    if sys.argv[1:] != ["--cleanup"]:
        raise SystemExit("Usage: python save_sync.py --cleanup")
    path = Path(os.environ["WIMPELTAL_SYNC_DB"])
    if not path.is_file():
        raise SystemExit("Missing sync database")
    print("Expired profiles:", Service(path, os.environ["WIMPELTAL_ORIGIN"]).cleanup())
