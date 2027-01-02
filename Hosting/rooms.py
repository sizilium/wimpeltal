"""Private rooms with two to four humans, up to eight realms in co-op.
Every action runs inside the authenticated
save service's BEGIN IMMEDIATE, including assignment of seats, ticks and IDs.
The command log is the record of a match. A world snapshot only shortens its replay.
It is taken from a player when at least two seats reported the same checksum for
its tick, and every client checks that checksum again after loading it.
"""

import base64
import binascii
import hashlib
import json
import re
import secrets

RULESET = 76
LIVE_RULESET = 40  # Rules 41 and later are fixed when the room is created.
DEFAULT = (2, 0, 3, False)
SEATS = ("host", "guest", "third", "fourth")
MEMBER = "(host=? OR guest=? OR third=? OR fourth=?)"

HZ = 50
OFFLINE = 5
LIFETIME = 1800
CLOSED = 120
MAX_WORLD = 3 * 1024**2
INVITE = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"

SCHEMA = """
CREATE TABLE IF NOT EXISTS rooms (
 room TEXT PRIMARY KEY, code TEXT UNIQUE NOT NULL, version TEXT NOT NULL, seed TEXT NOT NULL,
 host BLOB NOT NULL, guest BLOB, phase TEXT NOT NULL, host_seen REAL, guest_seen REAL,
 anchor REAL, expires REAL NOT NULL, seq INTEGER DEFAULT 0, bytes INTEGER DEFAULT 0,
 desync INTEGER DEFAULT 0
);
CREATE INDEX IF NOT EXISTS rooms_expiry ON rooms(expires);
CREATE INDEX IF NOT EXISTS rooms_by_host ON rooms(host);
CREATE INDEX IF NOT EXISTS rooms_by_guest ON rooms(guest);
CREATE TABLE IF NOT EXISTS events (
 room TEXT NOT NULL REFERENCES rooms(room) ON DELETE CASCADE,
 seq INTEGER NOT NULL, tick INTEGER NOT NULL, seat INTEGER NOT NULL,
 command TEXT NOT NULL, PRIMARY KEY(room,seq)
);
CREATE TABLE IF NOT EXISTS batches (
 room TEXT NOT NULL REFERENCES rooms(room) ON DELETE CASCADE,
 seat INTEGER NOT NULL, id TEXT NOT NULL, PRIMARY KEY(room,seat,id)
);
CREATE TABLE IF NOT EXISTS messages (
 room TEXT NOT NULL REFERENCES rooms(room) ON DELETE CASCADE,
 seat INTEGER NOT NULL, id TEXT NOT NULL, text TEXT NOT NULL, UNIQUE(room,seat,id)
);
CREATE INDEX IF NOT EXISTS messages_by_room ON messages(room);
CREATE TABLE IF NOT EXISTS chat_receipts (
 room TEXT NOT NULL REFERENCES rooms(room) ON DELETE CASCADE,
 seat INTEGER NOT NULL, id TEXT NOT NULL, UNIQUE(room,seat,id)
);
CREATE TABLE IF NOT EXISTS digests (
 room TEXT NOT NULL REFERENCES rooms(room) ON DELETE CASCADE,
 tick INTEGER NOT NULL, seat INTEGER NOT NULL, hash TEXT NOT NULL, PRIMARY KEY(room,tick,seat)
);

CREATE TABLE IF NOT EXISTS mp_saves (
 host BLOB NOT NULL REFERENCES profiles(id) ON DELETE CASCADE, id TEXT NOT NULL,
 guest BLOB NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
 name TEXT NOT NULL, stamp INTEGER NOT NULL, source TEXT NOT NULL,
 version TEXT NOT NULL, ruleset INTEGER NOT NULL, seed TEXT NOT NULL,
 tick INTEGER NOT NULL, seq INTEGER NOT NULL, bytes INTEGER NOT NULL, PRIMARY KEY(host,id)
);
CREATE INDEX IF NOT EXISTS mp_saves_guest ON mp_saves(guest);
CREATE TABLE IF NOT EXISTS mp_events (
 host BLOB NOT NULL, id TEXT NOT NULL, seq INTEGER NOT NULL,
 tick INTEGER NOT NULL, seat INTEGER NOT NULL, command TEXT NOT NULL,
 PRIMARY KEY(host,id,seq), FOREIGN KEY(host,id) REFERENCES mp_saves(host,id) ON DELETE CASCADE
);
CREATE TABLE IF NOT EXISTS worlds (
 room TEXT PRIMARY KEY REFERENCES rooms(room) ON DELETE CASCADE,
 version TEXT NOT NULL, tick INTEGER NOT NULL, hash TEXT NOT NULL, data BLOB NOT NULL
);
CREATE TABLE IF NOT EXISTS mp_worlds (
 host BLOB NOT NULL, id TEXT NOT NULL, version TEXT NOT NULL, tick INTEGER NOT NULL,
 hash TEXT NOT NULL, data BLOB NOT NULL, PRIMARY KEY(host,id),
 FOREIGN KEY(host,id) REFERENCES mp_saves(host,id) ON DELETE CASCADE
);
CREATE TABLE IF NOT EXISTS mp_deleted (
 source TEXT NOT NULL REFERENCES rooms(room) ON DELETE CASCADE,
 id TEXT NOT NULL, PRIMARY KEY(source,id)
);
CREATE TABLE IF NOT EXISTS mp_restored (
 room TEXT PRIMARY KEY REFERENCES rooms(room) ON DELETE CASCADE,
 guest BLOB NOT NULL, tick INTEGER NOT NULL, id TEXT NOT NULL
);
"""


def migrate(db):
    # Additive migration under the same lock used for seat assignment. Preserve
    # positions, clocks and events of existing two-seat rooms and saved games.
    setup = dict(humans="INTEGER NOT NULL DEFAULT 2", ai="INTEGER NOT NULL DEFAULT 0",
                 mapSize="INTEGER NOT NULL DEFAULT 3", player_setup="TEXT",
                 coop="INTEGER NOT NULL DEFAULT 0")
    with db:
        db.execute("BEGIN IMMEDIATE")
        for table, fields in (
            ("rooms", dict(setup, third="BLOB", fourth="BLOB", third_seen="REAL", fourth_seen="REAL",
                           lobbyRevision="INTEGER NOT NULL DEFAULT 0", ruleset="INTEGER",
                           speed="INTEGER NOT NULL DEFAULT 1", loading="INTEGER NOT NULL DEFAULT 0")),
            ("mp_saves", dict(setup, third="BLOB REFERENCES profiles(id) ON DELETE CASCADE",
                              fourth="BLOB REFERENCES profiles(id) ON DELETE CASCADE")),
            ("mp_restored", dict(third="BLOB", fourth="BLOB")),
            ("messages", dict(recipient="INTEGER")),
        ):
            known = {r[1] for r in db.execute(f"PRAGMA table_info({table})")}
            for name, kind in fields.items():
                if name not in known:
                    db.execute(f"ALTER TABLE {table} ADD COLUMN {name} {kind}")
        for seat in ("third", "fourth"):
            db.execute(f"CREATE INDEX IF NOT EXISTS rooms_by_{seat} ON rooms({seat})")
        # An invitation is consumed on join. Only revoke the rest on a full
        # lobby or a phase change, not when the very first guest arrives.
        db.execute("DROP TRIGGER IF EXISTS clear_invites")


def settings(data):
    return data["humans"], data["ai"], data["mapSize"], bool(data["coop"])


def parse_settings(req, defaults=DEFAULT, ruleset=RULESET):
    humans = req.get("humans", defaults[0])
    coop = req.get("coop", defaults[3])
    if type(coop) is not bool or type(humans) is not int or not 2 <= humans <= 4:
        return
    # A larger team needs a larger map. Adapt omitted fields together, but
    # never silently accept a contradictory count or an undersized map.
    minimum, maximum = (humans + 3, max(6, humans + 3)) if coop else (3, 5)
    if coop and humans == 3 and ruleset >= 32:
        minimum = 5
    # A team resize resets the suggested map. All other edits keep the host's choice.
    if ruleset >= 59:
        maximum = 7
    suggested = minimum if coop and humans != defaults[0] else max(minimum, min(defaults[2], maximum))
    size = req.get("mapSize", suggested)
    previous_ai = min(defaults[1], 4 - humans) if defaults[3] else defaults[1]
    ai = req.get("ai", humans if coop else previous_ai)
    if (type(size) is int and minimum <= size <= maximum and type(ai) is int
            and (ai == humans if coop else 0 <= ai <= 4 - humans)):
        return humans, ai, size, coop


def player_settings(humans, ai, raw=None):
    # NULL is the exact historical setup. Keep the older replay ruleset for
    # unchanged games, including after a host resets the sliders.
    if raw is not None:
        return json.loads(raw)
    return dict(supplies=[20] * (humans + ai), skills=[30] * ai)


def encode_settings(humans, ai, values):
    return None if values == player_settings(humans, ai) else json.dumps(values, separators=(",", ":"))


def setup_values(req, config, game=None, ruleset=None):
    humans, ai = config[:2]
    values = player_settings(humans, ai)
    if game:
        # Human seats come first. Move the whole AI section when their
        # starting index changes, keeping each role's ordering independent.
        old = game["humans"]
        old_ai = game["ai"]
        prev = player_settings(old, old_ai, game["player_setup"])
        n, m = min(old, humans), min(old_ai, ai)
        values["supplies"][:n] = prev["supplies"][:n]
        values["supplies"][humans:humans+m] = prev["supplies"][old:old+m]
        values["skills"][:m] = prev["skills"][:m]
    if (room_ruleset(game) if game else ruleset or 1) >= 59:
        old_options = prev if game else {}
        for key, default, limit in (("rivers", 1, 2), ("victory", 0, 1)):
            option = req.get(key, old_options.get(key, default))
            if type(option) is not int or not 0 <= option <= limit:
                return None
            values[key] = option
        if (room_ruleset(game) if game else ruleset) >= 72:
            # 0 is the endless world, 1 an island in the sea, 2 several islands, 3 the one island with ships.
            rules = room_ruleset(game) if game else ruleset
            most = 3 if rules >= 76 else 2 if rules >= 73 else 1
            option = req.get("island", old_options.get("island", 0))
            if type(option) is not int or not 0 <= option <= most:
                return None
            values["island"] = option
        enabled = req.get("tribock", old_options.get("tribock", False))
        if type(enabled) is not bool:
            return None
        values["tribock"] = enabled
        for key, initial in (("faces", [4, 5, 8, 7][:ai]), ("characters", [0] * ai)):
            previous = old_options.get(key, [])[:ai]
            initial[:len(previous)] = previous
            if key == "faces":
                for index in range(len(previous),ai):
                    initial[index] = next(x for x in (4,5,8,7,1,2,3,6,9,10) if x not in initial[:index])
            if key == "characters" and not enabled:
                initial = [0 if x == 20 else x for x in initial]
            items = req.get(key, initial)
            if (not isinstance(items, list) or len(items) != ai or
                    any(type(x) is not int or not (1 <= x <= 10 or
                        key == "characters" and (x == 0 or enabled and x == 20)) for x in items)):
                return None
            if key == 'faces' and len(set(items)) != ai:
                return None
            values[key] = items
    for key in ("supplies", "skills"):
        defaults = values[key]
        incoming = req.get(key, defaults)
        if (not isinstance(incoming, list) or len(incoming) != len(defaults)
                or any(type(x) is not int or not 0 <= x <= 40 for x in incoming)):
            return None
        values[key] = incoming
    return values


def negotiated_ruleset(req):
    maximum = req.get("maxRuleset")
    return min(maximum, RULESET) if type(maximum) is int and maximum >= 4 else None


def room_ruleset(game):
    # Migrated rooms and older hosts follow the pre-2.3.140 selection at start.
    # A restored game always keeps its original simulation, even after resaving.
    return game["ruleset"] or (3 if game["player_setup"] is not None else (2 if settings(game) != DEFAULT else 1))


def incompatible(req, config, raw, ruleset=None):
    if ruleset is not None and ruleset >= 4 and (negotiated_ruleset(req) or 0) < ruleset:
        return True
    if config[3] and (ruleset or 0) < (14 if config[0] == 4 else 11):
        return True
    if raw is not None or config[3]:
        return req.get("multiSeats") != 4 or type(req.get("playerSettings")) is not int or req["playerSettings"] != 1
    return config != DEFAULT and req.get("multiSeats") != 4


def seats(game):
    return [game[name] for name in SEATS[:game["humans"]]]


def heartbeats(game):
    return [game[name+"_seen"] for name in SEATS[:game["humans"]]]


def reservations(db, room):
    row = db.execute("SELECT guest,third,fourth,tick FROM mp_restored WHERE room=?", (room,)).fetchone()
    return (list(filter(None, row[:3])), row[3]) if row else ([], 0)


def can_invite(db, game, peer):
    active = seats(game)
    guests, _ = reservations(db, game["room"])
    return None in active and peer not in active and (not guests or peer in guests)


def cleanup(db, now):
    db.execute("DELETE FROM rooms WHERE expires<=?", (now,))


def ticks(now, anchor):
    # Subtracting Unix timestamps can turn 20 ms into 19.99998 ms.
    return round((now - anchor) * 1_000_000) * HZ // 1_000_000


def advance_clock(game, seen, now):
    # Only accelerate the interval since the last committed heartbeat.
    # The resulting tick stays absolute for commands, saves and replays.
    # It stands still while a device loads the match: nobody has to catch up
    # with a game that already runs for the others.
    last = max(seen)
    end = last if game["loading"] else max(last, min(now, min(seen) + OFFLINE))
    anchor = game["anchor"] + (now - end) - (end - last) * (game["speed"] - 1)
    # A pause stays one when a device was away, fast forward does not.
    return anchor, min(1, game["speed"]) if now > min(seen) + OFFLINE else game["speed"]


def error(status, reason):
    return status, {"error": reason}


def identifier(value):
    return isinstance(value, str) and re.fullmatch(r"[A-Za-z0-9_-]{1,64}", value)


def find(db, where, *args):
    cursor = db.execute("SELECT * FROM rooms WHERE " + where, args)
    row = cursor.fetchone()
    return dict(zip((desc[0] for desc in cursor.description), row)) if row else None


def portraits(db, players):
    # The directory mirrors name and avatar in the same transaction as
    # progress. Fetch just those two fields once, in the caller's seat order.
    ids = list(players)
    rows = db.execute("SELECT profile,name,avatar FROM directory WHERE profile IN (?,?,?,?)",
                      ids + [None] * (len(SEATS) - len(ids)))
    by_id = {profile: dict(name=name, avatar=avatar) for profile, name, avatar in rows}
    return [by_id.get(profile) or dict(name="", avatar=0) for profile in ids]


def chat(db, game, seat, req, limited, profile, now):
    room = game["room"]
    recipient = req.get("to")
    if "to" in req and (game["phase"] != "playing" or type(recipient) is not int
                        or recipient == seat or not 0 <= recipient < game["humans"]):
        return error(400, "invalid")
    text = req.get("text")
    key = req.get("id")
    if (
        not identifier(key)
        or not isinstance(text, str)
        or not text.strip()
        or len(text) > 240
        or re.search(r"[\x00-\x1f\x7f-\x9f\ud800-\udfff\u202a-\u202e\u2066-\u2069]", text)
    ):
        return error(400, "invalid")
    if db.execute("SELECT 1 FROM messages WHERE room=? AND seat=? AND id=?", (room, seat, key)).fetchone():
        return
    if db.execute("SELECT 1 FROM chat_receipts WHERE room=? AND seat=? AND id=?", (room, seat, key)).fetchone():
        return
    if limited(db, b"chat:" + profile, now, 10, 10):
        return error(429, "limited")
    db.execute("INSERT INTO messages(room,seat,id,text,recipient) VALUES (?,?,?,?,?)",
               (room, seat, key, text.strip(), recipient))
    # Keep recent retry IDs independently of the smaller text history.
    db.execute("INSERT INTO chat_receipts VALUES (?,?,?)", (room, seat, key))
    db.execute("""DELETE FROM chat_receipts WHERE rowid IN
                   (SELECT rowid FROM chat_receipts WHERE room=? AND seat=?
                    ORDER BY rowid DESC LIMIT -1 OFFSET 512)""", (room, seat))
    # A private conversation must not evict chat history for bystanders.
    # Keep at most 40 per channel, return only the last 40 visible to each seat.
    if recipient is None:
        channel, params = "recipient IS NULL", ()
    else:
        channel = "((seat=? AND recipient=?) OR (seat=? AND recipient=?))"
        params = (seat, recipient, recipient, seat)
    db.execute(
        f"""DELETE FROM messages WHERE rowid IN
                (SELECT rowid FROM messages WHERE room=? AND {channel} ORDER BY rowid DESC LIMIT -1 OFFSET 40)""",
        (room, *params),
    )


def world(db, game, req):
    room = game["room"]
    row = db.execute("SELECT version,tick,hash,data FROM worlds WHERE room=?", (room,)).fetchone()
    if "tick" not in req:
        if not row or game["phase"] != "playing":
            return error(404, "missing")
        seq = db.execute("SELECT coalesce(max(seq),0) FROM events WHERE room=? AND tick<=?", (room, row[1])).fetchone()[0]
        return 200, dict(tick=row[1], hash=row[2], seq=seq, data=base64.b64encode(row[3]).decode("ascii"))
    tick, value = req["tick"], req.get("hash")
    if game["phase"] != "playing" or type(tick) is not int or tick <= 0 or tick % 500 or not identifier(value):
        return error(400, "invalid")
    if row and row[0] == game["version"] and row[1] >= tick:
        return 200, dict(world=row[1])
    reports = db.execute("SELECT hash FROM digests WHERE room=? AND tick=?", (room, tick)).fetchall()
    if len(reports) < 2 or any(r[0] != value for r in reports):
        return 200, dict(ready=False)
    if "data" not in req:
        return 200, dict(ready=True)
    try:
        data = base64.b64decode(req["data"], validate=True)
    except (TypeError, ValueError, binascii.Error):
        return error(400, "invalid")
    if len(data) > MAX_WORLD or data[:2] != b"\x1f\x8b":
        return error(400, "invalid")
    db.execute("INSERT OR REPLACE INTO worlds VALUES (?,?,?,?,?)", (room, game["version"], tick, value, data))
    # The first replay of an older save shortens every later one.
    db.execute("""INSERT OR REPLACE INTO mp_worlds SELECT s.host,s.id,?,?,?,? FROM mp_restored r
                  JOIN mp_saves s ON s.host=? AND s.id=r.id LEFT JOIN mp_worlds w ON w.host=s.host AND w.id=s.id
                  WHERE r.room=? AND ?<=s.tick AND (w.tick IS NULL OR w.version!=? OR w.tick<?)""",
               (game["version"], tick, value, data, game["host"], room, tick, game["version"], tick))
    # A save taken moments ago moves on to this tick. It then loads at once
    # instead of recalculating everything since the world before.
    saved = db.execute("SELECT id,tick FROM mp_saves WHERE host=? AND source=? AND tick<? AND tick>=?",
                       (game["host"], room, tick, tick - 500)).fetchone()
    if saved:
        key, old = saved
        db.execute("""INSERT INTO mp_events SELECT ?,?,seq,tick,seat,command FROM events
                      WHERE room=? AND tick>? AND tick<=?""", (game["host"], key, room, old, tick))
        count, size = db.execute("SELECT count(*),coalesce(sum(length(command)),0) FROM events WHERE room=? AND tick<=?",
                                 (room, tick)).fetchone()
        db.execute("UPDATE mp_saves SET tick=?,seq=?,bytes=? WHERE host=? AND id=?", (tick, count, size, game["host"], key))
        db.execute("INSERT OR REPLACE INTO mp_worlds VALUES (?,?,?,?,?,?)",
                   (game["host"], key, game["version"], tick, value, data))
    return 200, dict(world=tick)


# Ships, by number in Game.SeaOrder: the largest value and the largest extra.
MAX_TILE = 2**24
MAX_ID = 2**32 - 1
SEA_ORDERS = ((0, 0), (MAX_TILE, 0), (0, 0), (MAX_ID, MAX_ID), (0, 0), (34, 12), (0, 0), (35, 17),
              (1, 0), (MAX_ID, 0), (MAX_TILE, 0), (0, 0), (3, 127), (MAX_TILE, 0), (0, 0))


def sea_order(cmd):
    """[40, action, ship or house, value, extra]. Who owns what is checked by the simulation."""
    if len(cmd) != 5 or cmd[1] >= len(SEA_ORDERS) or not 0 < cmd[2] <= MAX_ID:
        return False
    action, value, extra = cmd[1], cmd[3], cmd[4]
    if value > SEA_ORDERS[action][0] or extra > SEA_ORDERS[action][1]:
        return False
    if action == 3:  # A route joins two harbours.
        return 0 < value != extra > 0
    if action == 7:  # Goods, or from rule 75 on knights (33) and archers (34), where 17 sends them away. 35 is the harbour guard.
        return value < 32 and extra <= 16 or value in (33, 34) or value == 35 and extra <= 6
    if action == 5 and value == 32:  # Settlers
        return extra <= 8
    return action != 9 or value > 0


def valid_command(raw, coop=False, ruleset=11):
    # Keep in step with BrowserMultiplayer.ParseOrder and its unsigned integer parser.
    if not isinstance(raw, str) or not 5 <= len(raw) <= 6144 or not re.fullmatch(r"\[[0-9, ]+\]", raw):
        return False
    try:
        cmd = json.loads(raw)
    except (ValueError, RecursionError):
        return False
    if (not isinstance(cmd, list) or not 2 <= len(cmd) <= 512
            or any(type(v) is not int or not 0 <= v <= 4294967295 for v in cmd)):
        return False
    if cmd[0] == 2 and len(cmd) == 3 and cmd[2] == 30:
        return ruleset >= 15
    if cmd[0] == 33:  # A saved match takes over the current rules, see modernized().
        return ruleset >= 31 and len(cmd) == 2 and max(ruleset, 35) < cmd[1] <= LIVE_RULESET
    if cmd[0] == 40:
        return ruleset >= 73 and sea_order(cmd)
    if cmd[0] == 39:
        return (ruleset >= 58 and (cmd[1] <= (14 if ruleset >= 61 else 13) or
                ruleset >= 63 and cmd[1] in (17, 18) or ruleset >= 73 and cmd[1] in (19, 20)) and
                (len(cmd) == 4 or cmd[1] == 9 and 5 <= len(cmd) <= 105 and cmd[4] == len(cmd)-5))
    if cmd[0] == 38:  # Reserve archers. The simulation checks the player's current limit.
        return ruleset >= 53 and len(cmd) == 2 and cmd[1] <= 2147483647
    if cmd[0] == 37:  # A merchant remembers its recipient.
        return coop and ruleset >= 39 and len(cmd) == 4 and cmd[1] > 0 and cmd[3] < 8
    if cmd[0] == 36 and len(cmd) == 3:  # Knights by zone on one island.
        return ruleset >= 75 and cmd[1] <= 2 and cmd[2] <= 1048575
    if cmd[0] == 36:  # Knights by zone, or all archers together.
        return ruleset >= 39 and len(cmd) == 2 and cmd[1] <= (3 if ruleset >= 56 else 2)
    if cmd[0] == 35:  # How eagerly knights are trained, or train them now.
        return ruleset >= 39 and len(cmd) == 2 and cmd[1] <= 4
    if cmd[0] == 11 and len(cmd) != 4:  # Explicit archer selection, including zero.
        return (ruleset >= 56 and len(cmd) >= 5 and 0 < cmd[3] <= 100
                and cmd[4] == len(cmd) - 5 and cmd[4] <= cmd[3])
    if cmd[0] == 34:  # Accept, refuse or balance a good across stores.
        return ruleset >= 38 and len(cmd) == 4 and cmd[2] < 32 and cmd[3] <= (2 if ruleset >= 56 else 1)
    if cmd[0] == 32:
        return ruleset >= 33 and len(cmd) == 4 and cmd[1] > 0 and cmd[3] <= 1
    if cmd[0] == 31:
        return (ruleset >= 31 and 6 <= len(cmd) <= 261 and cmd[2] < 6 and cmd[4] > 0
                and all(d < 6 for d in cmd[5:]))
    if cmd[0] == 30:
        return ruleset >= 28 and len(cmd) == 5 and cmd[2] < 6 and cmd[3] <= 1 and cmd[4] > 0
    if cmd[0] == 29:
        return ruleset >= 15 and len(cmd) == 4 and cmd[1] > 0 and cmd[3] <= (3 if ruleset >= 37 else 2)
    if cmd[0] == 28:
        return coop and ruleset >= 12 and len(cmd) == 3
    if cmd[0] == 26 or (cmd[0] == 27 and ruleset >= 12):
        # Two (building, position) pairs followed by one to six actual goods.
        # The engine checks ownership, allies, warehouses and stock at execution.
        return (coop and 6 <= len(cmd) <= 11 and cmd[1] != cmd[3] and cmd[2] != cmd[4]
                and all(g <= 7 or 9 <= g <= 14 or 24 <= g <= 26 for g in cmd[5:]))
    if cmd[0] == 2 and len(cmd) == 3 and cmd[2] == 29:  # Merchant
        return coop
    return 1 <= cmd[0] <= 25


def modernized(db, game):
    ruleset = room_ruleset(game)
    if ruleset < 31:
        return ruleset
    for newer in range(LIVE_RULESET, max(ruleset, 35), -1):
        if db.execute("SELECT 1 FROM events WHERE room=? AND seat=0 AND command=? LIMIT 1",
                      (game["room"], f"[33,{newer}]")).fetchone():
            return newer
    return ruleset


def record(db, game, seat, req, tick, profile, limited, now):
    items = req.get("commands", [])
    if not isinstance(items, list) or len(items) > 16:
        return error(400, "invalid")
    if not items:
        return
    key = req.get("batchId")
    if (game["phase"] != "playing" or not identifier(key)
            or not all(valid_command(item, bool(game["coop"]), room_ruleset(game))
                       or valid_command(item, bool(game["coop"]), modernized(db, game)) for item in items)):
        return error(400, "invalid")
    room = game["room"]
    if db.execute("SELECT 1 FROM batches WHERE room=? AND seat=? AND id=?", (room, seat, key)).fetchone():
        return
    if limited(db, b"moves:" + profile, now, 10, 45):
        return error(429, "limited")
    size = sum(map(len, items))
    if game["seq"] + len(items) > 32768 or game["bytes"] + size > 16 * 1024 * 1024:
        return error(507, "capacity")
    # A tick already advertised to either browser must remain immutable.
    # Assign each batch one distinct tick, including simultaneous submissions.
    last = db.execute("SELECT tick FROM events WHERE room=? AND seq=?", (room, game["seq"])).fetchone()
    previous = ticks(max(heartbeats(game)), game["anchor"])
    when = max(tick, previous + 1, last[0] + 1 if last else 1)
    db.execute("INSERT INTO batches VALUES (?,?,?)", (room, seat, key))
    db.executemany(
        "INSERT INTO events VALUES (?,?,?,?,?)",
        ((room, game["seq"] + i, when, seat, cmd) for i, cmd in enumerate(items, 1)),
    )
    db.execute("UPDATE rooms SET seq=seq+?, bytes=bytes+? WHERE room=?", (len(items), size, room))


def timeline(db, room, seq, tick):
    rows = db.execute(
        """SELECT seq,tick,seat,command FROM events WHERE room=? AND seq>?
                        AND tick<=? ORDER BY seq LIMIT 129""",
        (room, seq, tick),
    ).fetchall()
    if len(rows) > 128:
        # Never split a batch across two simulation advances.
        rows = [e for e in rows if e[1] < rows[-1][1]]
        tick = rows[-1][1]
    return dict(events=[list(e[1:]) for e in rows], seq=rows[-1][0] if rows else seq, tick=tick)


def snapshots(db, host):
    entries = []
    for key, name, stamp, version, ruleset, tick, guest, third, fourth, humans, ai, size, coop, raw in db.execute(
        """SELECT id,name,stamp,version,ruleset,tick,guest,third,fourth,humans,ai,mapSize,coop,player_setup FROM mp_saves
               WHERE host=? ORDER BY stamp DESC,rowid DESC""",
        (host,),
    ):
        guests = portraits(db, (p for p in (guest, third, fourth) if p))
        entries.append(dict(id=key, name=name, time=stamp, version=version, ruleset=ruleset,
                            tick=tick, guest=guests[0], guests=guests, humans=humans, ai=ai, mapSize=size,
                            coop=bool(coop), **player_settings(humans, ai, raw)))
    return 200, dict(saves=entries)


def save_action(db, host, req, now, limited):
    action, key = req["action"], req.get("id")
    if action == "saves":
        return snapshots(db, host)
    if not identifier(key):
        return error(400, "invalid")
    prior = db.execute("SELECT source FROM mp_saves WHERE host=? AND id=?", (host, key)).fetchone()
    if action == "delete":
        if not prior:
            return error(404, "missing")
        # A delayed retry cannot resurrect a deleted copy while its source is still running.
        db.execute("INSERT OR IGNORE INTO mp_deleted SELECT room,? FROM rooms WHERE room=?", (key, prior[0]))
        db.execute("DELETE FROM mp_saves WHERE host=? AND id=?", (host, key))
        return snapshots(db, host)
    room, name = req.get("room"), req.get("name")
    if (
        not identifier(room)
        or not isinstance(name, str)
        or not name.strip()
        or len(name) > 64
        or re.search(r"[\x00-\x1f\x7f-\x9f\ud800-\udfff\u202a-\u202e\u2066-\u2069]", name)
    ):
        return error(400, "invalid")
    if prior:
        return snapshots(db, host) if prior[0] == room else error(409, "active")
    if db.execute("SELECT 1 FROM mp_deleted WHERE source=? AND id=?", (room, key)).fetchone():
        return error(409, "active")
    game = find(db, "room=? AND " + MEMBER, room, *([host]*4))
    if not game:
        return error(404, "missing")
    if game["host"] != host:
        return error(403, "forbidden")
    if game["version"] != req["version"]:
        return error(409, "version")
    if game["anchor"] is None or game["desync"]:
        return error(409, "notready")
    if limited(db, b"mp-save:" + host, now, 60, 20):
        return error(429, "limited")
    # Compute the current clock without charging time spent disconnected.
    seen = heartbeats(game)
    current = max(now, max(seen))
    anchor, speed = game["anchor"], game["speed"]
    if game["phase"] == "playing":
        anchor, speed = advance_clock(game, seen, current)
    bound = ticks(current if game["phase"] == "playing" else max(seen), anchor)
    tick = req.get("tick", bound)
    if type(tick) is not int or not 0 <= tick <= bound:
        return error(400, "invalid")
    seq, size = db.execute(
        """SELECT count(*),coalesce(sum(length(command)),0) FROM events
                          WHERE room=? AND tick<=?""",
        (room, tick),
    ).fetchone()
    # A match has one save. The seed names the match, also after it was loaded into a new room.
    count, used = db.execute(
        "SELECT count(*),coalesce(sum(bytes),0) FROM mp_saves WHERE host=? AND seed!=?", (host, game["seed"])
    ).fetchone()
    if count >= 32 or used + size > 128 * 1024**2:
        return error(507, "capacity")
    if game["phase"] == "playing":
        # Announce the cutoff as a host heartbeat. Concurrent commands arriving
        # at this same instant must be scheduled strictly after the snapshot.
        db.execute(
            "UPDATE rooms SET host_seen=?,anchor=?,speed=?,expires=? WHERE room=?",
            (current, anchor, speed, current + LIFETIME, room),
        )
    # A delayed retry of the replaced save must not bring it back.
    db.execute("INSERT OR IGNORE INTO mp_deleted SELECT room,id FROM rooms JOIN mp_saves ON source=room "
               "WHERE mp_saves.host=? AND mp_saves.seed=?", (host, game["seed"]))
    db.execute("DELETE FROM mp_saves WHERE host=? AND seed=?", (host, game["seed"]))
    db.execute(
        """INSERT INTO mp_saves(host,id,guest,name,stamp,source,version,ruleset,seed,tick,seq,bytes,
                 third,fourth,humans,ai,mapSize,coop,player_setup) VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)""",
        (
            host,
            key,
            game["guest"],
            name.strip(),
            int(now * 1000),
            room,
            game["version"],
            room_ruleset(game),
            game["seed"],
            tick,
            seq,
            size, game["third"], game["fourth"], *settings(game), game["player_setup"],
        ),
    )
    db.execute(
        """INSERT INTO mp_events SELECT ?,?,seq,tick,seat,command FROM events
                  WHERE room=? AND tick<=?""",
        (host, key, room, tick),
    )
    db.execute("INSERT INTO mp_worlds SELECT ?,?,version,tick,hash,data FROM worlds WHERE room=? AND tick<=?",
               (host, key, room, tick))
    return snapshots(db, host)


def restore(db, room, host, key, guest, tick, seq, size, third, fourth, now, limited):
    # The room owns an independent copy, even when the original slot is deleted.
    db.execute("INSERT INTO mp_restored(room,guest,tick,id,third,fourth) VALUES (?,?,?,?,?,?)", (room, guest, tick, key, third, fourth))
    db.execute("UPDATE rooms SET seq=?,bytes=? WHERE room=?", (seq, size, room))
    db.execute(
        """INSERT INTO events SELECT ?,seq,tick,seat,command FROM mp_events
                  WHERE host=? AND id=?""",
        (room, host, key),
    )
    db.execute("INSERT INTO worlds SELECT ?,version,tick,hash,data FROM mp_worlds WHERE host=? AND id=?", (room, host, key))
    for peer in (guest, third, fourth):
        if peer:
            auto_invite(db, host, peer, now, limited, room)


def turned_down(db, host, guest, now):
    # Set for a day when the guest declined or ended the friendship.
    return db.execute(
        "SELECT 1 FROM limits WHERE bucket=? AND expires>?", (b"rejected:" + host + guest, now)
    ).fetchone() is not None


def auto_invite(db, host, guest, now, limited, room):
    # The guests of a saved match took part in it, so they need not be friends.
    if not turned_down(db, host, guest, now) and not limited(db, b"invite:" + host, now, 60, 10):
        db.execute("INSERT OR REPLACE INTO invites VALUES(?,?,?)", (host, guest, room))


def lobby_changed(db, game):
    game["lobbyRevision"] += 1
    db.execute("UPDATE rooms SET lobbyRevision=? WHERE room=?", (game["lobbyRevision"], game["room"]))


def seat_values(active, seen):
    inactive = [None] * (len(SEATS) - len(active))
    return (*active[1:], *inactive, *seen, *inactive)


def handle(db, profile, req, now, limited):
    action = req.get("action")
    version = req.get("version")
    room = req.get("room")
    seq = req.get("seq", 0)
    if (
        action not in ("host", "configure", "join", "poll", "start", "leave", "chat", "saves", "save", "load", "delete", "world")
        or not isinstance(version, str)
        or not re.fullmatch(r"[a-zA-Z0-9._-]{1,64}", version)
        or type(seq) is not int
        or seq < 0
        or (action in ("host", "join", "load") and seq)
    ):
        return error(400, "invalid")
    if action in ("saves", "save", "delete"):
        return save_action(db, profile, req, now, limited)
    if action in ("host", "join", "load") or (action == "poll" and room is None):
        game = find(db, MEMBER + " AND phase!='closed'", *([profile]*4))
    elif identifier(room):
        game = find(db, "room=? AND " + MEMBER, room, *([profile]*4))
    else:
        return error(400, "invalid")
    # A second device can have a stale setup screen. Only retry a waiting
    # seat here. Returning a playing room would also unpause its clock.
    if game and action in ("host", "join") and (
        game["phase"] != "waiting" or (action == "host" and game["host"] != profile)
    ):
        return error(409, "active")
    slot = None
    if action == "load":
        key = req.get("id")
        if not identifier(key):
            return error(400, "invalid")
        slot = db.execute(
            """SELECT ruleset,seed,guest,tick,seq,bytes,third,fourth,humans,ai,mapSize,coop,player_setup
               FROM mp_saves WHERE host=? AND id=?""", (profile, key)
        ).fetchone()
        if not slot:
            return error(404, "missing")
        ruleset, seed, guest, tick, saved_seq, size, third, fourth, humans, ai, map_size, coop, raw = slot
        config = (humans, ai, map_size, bool(coop))
        if (ruleset not in range(1, RULESET + 1) or parse_settings({}, config, ruleset) != config
                or incompatible(req, config, raw, ruleset)):
            return error(409, "version")
        if game and (
            game["phase"] != "waiting"
            or game["host"] != profile
            or not db.execute(
                "SELECT 1 FROM mp_restored WHERE room=? AND id=?", (game["room"], key)
            ).fetchone()
        ):
            return error(409, "active")
    if action in ("host", "load") and not game:
        if not slot:
            ruleset = negotiated_ruleset(req)
            config = parse_settings(req, defaults=(2, 0, 4, False) if (ruleset or 1) >= 59 else DEFAULT, ruleset=ruleset or 1)
            if not config:
                return error(400, "invalid")
            values = setup_values(req, config, ruleset=ruleset)
            if values is None:
                return error(400, "invalid")
            raw = encode_settings(*config[:2], values)
            if incompatible(req, config, raw, ruleset):
                return error(409, "version")
        if limited(db, b"host:" + profile, now, 300, 12):
            return error(429, "limited")
        room = secrets.token_urlsafe(16)
        # Device pairing uses eight digits. Room invitations must never double as a PIN.
        while True:
            code = "".join(secrets.choice(INVITE) for _ in range(8))
            if not code.isdigit() and not find(db, "code=?", code):
                break
        if not slot:
            seed = "".join(secrets.choice("12345678") for _ in range(16))
        db.execute(
            """INSERT INTO rooms(room,code,version,seed,host,phase,host_seen,expires,humans,ai,mapSize,coop,player_setup,ruleset)
                      VALUES (?,?,?,?,?,'waiting',?,?,?,?,?,?,?,?)""",
            (room, code, version, seed, profile, now, now + LIFETIME, *config, raw, ruleset),
        )
        if slot:
            restore(db, room, profile, key, guest, tick, saved_seq, size, third, fourth, now, limited)
        game = find(db, "room=?", room)
    if action == "join":
        if limited(db, b"join:" + profile, now, 60, 20):
            return error(429, "limited")
        code = req.get("code")
        if not isinstance(code, str) or not re.fullmatch(r"[A-Za-z2-9]{8}", code):
            return error(400, "invalid")
        if game and game["code"] != code.upper():
            return error(409, "active")
        game = find(db, "code=? AND phase!='closed'", code.upper())
        if game:
            if game["host"] == profile:
                return error(409, "self")
            if game["version"] != version or incompatible(req, settings(game), game["player_setup"], game["ruleset"]):
                return error(409, "version")
            active = seats(game)
            if profile not in active:
                if game["phase"] != "waiting" or None not in active:
                    return error(409, "full")
                guests, _ = reservations(db, game["room"])
                if guests and profile not in guests:
                    return error(403, "forbidden")
                index = guests.index(profile)+1 if guests else active.index(None)
                lobby_changed(db, game)
                game[SEATS[index]] = profile
                game[SEATS[index]+"_seen"] = now
                db.execute("DELETE FROM invites WHERE room=? AND recipient=?", (game["room"], profile))
    if not game:
        return error(404, "missing")
    if action == "poll" and req.get("peek") is True:
        # Opening the menu must not resume the clock on a disconnected peer.
        return 200, dict(room=game["room"], phase=game["phase"], version=game["version"])
    # A delayed automatic lobby refresh cannot consent to a match that
    # started on another device between discovery and reconnect.
    if action in ("poll", "leave") and req.get("waitingOnly") is True and game["phase"] == "playing":
        return error(409, "active")
    if action != "leave" and (
        version != game["version"] or incompatible(req, settings(game), game["player_setup"], game["ruleset"])
    ):
        return error(409, "version")
    if action == "world":
        # Neither a heartbeat nor a poll: the clock and the seats stay as they are.
        if limited(db, b"world:" + profile, now, 60, 40):
            return error(429, "limited")
        return world(db, game, req)
    if seq > game["seq"]:
        return error(400, "invalid")

    room, phase = game["room"], game["phase"]
    guests, restored_tick = reservations(db, room)
    if action in ("configure", "start"):
        if profile != game["host"]:
            return error(403, "forbidden")
        # Legacy two-player clients omit the revision. Check the snapshot
        # shown to modern hosts before either changing or starting the match.
        if ("lobbyRevision" in req or req.get("multiSeats") == 4) and (
            type(req.get("lobbyRevision")) is not int or req["lobbyRevision"] != game["lobbyRevision"]
        ):
            return error(409, "stale")
    if action == "configure":
        if phase != "waiting" or guests:
            return error(409, "active")
        if req.get("multiSeats") != 4:
            return error(409, "version")
        config = parse_settings(req, settings(game), room_ruleset(game))
        if not config:
            return error(400, "invalid")
        if any(seats(game)[config[0]:]):
            return error(409, "full")
        values = setup_values(req, config, game)
        if values is None:
            return error(400, "invalid")
        raw = encode_settings(*config[:2], values)
        if incompatible(req, config, raw, game["ruleset"]):
            return error(409, "version")
        if config != settings(game) or raw != game["player_setup"]:
            lobby_changed(db, game)
        game["humans"], game["ai"], game["mapSize"], game["coop"] = config
        game["player_setup"] = raw
        db.execute("UPDATE rooms SET humans=?,ai=?,mapSize=?,coop=?,player_setup=? WHERE room=?", (*config, raw, room))
    active = seats(game)
    seat = active.index(profile)
    seen = heartbeats(game)
    now = max(now, *[t for t in seen if t is not None])
    desync = bool(game["desync"])
    anchor = game["anchor"]
    speed = game["speed"]
    if phase == "closed":
        now = max(t for t in seen if t is not None)
    if phase == "playing":
        # Count only time during which all human players were recently present.
        # The first poll after a gap must not fast-forward either browser.
        anchor, speed = advance_clock(game, seen, now)
    if "speed" in req:
        # 0 pauses the match for everybody. Only a team may play faster.
        if (action != "poll" or phase != "playing" or type(req["speed"]) is not int
                or req["speed"] not in ((0, 1, 4) if game["coop"] else (0, 1))):
            return error(400, "invalid")
        if now <= min(seen) + OFFLINE:
            speed = req["speed"]
    loading = game["loading"]
    if "loading" in req:
        if type(req["loading"]) is not bool:
            return error(400, "invalid")
        if action == "start" and phase == "waiting":
            loading = (1 << game["humans"]) - 1 if req["loading"] else 0
        elif action == "poll" and phase == "playing":
            loading = loading | 1 << seat if req["loading"] else loading & ~(1 << seat)
    if phase != "closed":
        if now - min(t for t in seen if t is not None) >= LIFETIME:
            phase = "closed"
        seen[seat] = now
    if action == "leave":
        if seat and phase == "waiting":
            lobby_changed(db, game)
            active[seat] = seen[seat] = None
            if not guests:
                # Lobby seats are provisional. After a vacancy, move later
                # players forward together with their last heartbeat.
                if game["player_setup"] is not None:
                    humans, ai = settings(game)[:2]
                    values = player_settings(humans, ai, game["player_setup"])
                    # Compact occupied seats only. Preserve pending seat
                    # allocations and avoid moving AI supplies into the gap.
                    first_free = sum(p is not None for p in active)
                    values["supplies"].pop(seat)
                    values["supplies"].insert(first_free, 20)
                    db.execute("UPDATE rooms SET player_setup=? WHERE room=?",
                               (encode_settings(humans, ai, values), room))
                for row in (seen, active):
                    row.pop(seat)
                    row.append(None)
            db.execute("""UPDATE rooms SET guest=?,third=?,fourth=?,host_seen=?,guest_seen=?,third_seen=?,fourth_seen=?
                          WHERE room=?""", (*seat_values(active, seen), room))
            db.execute("DELETE FROM messages WHERE room=?", (room,))
            db.execute("DELETE FROM chat_receipts WHERE room=?", (room,))
            return 200, dict(room=room, phase="closed", lobbyRevision=game["lobbyRevision"])
        phase = "closed"
    if phase != "closed":
        if action == "start":
            if None in seen or now - min(seen) > OFFLINE:
                return error(409, "notready")
            if phase == "waiting":
                phase, anchor = "playing", now - restored_tick / HZ
        if action == "chat":
            failure = chat(db, game, seat, req, limited, profile, now)
            if failure:
                return failure
    tick = ticks(now, anchor) if anchor is not None else 0
    if action == "poll" and phase != "closed":
        digest = req.get("digest")
        if digest is not None:
            if not isinstance(digest, dict):
                return error(400, "invalid")
            checkpoint, value = digest.get("tick"), digest.get("hash")
            if (
                phase != "playing"
                or type(checkpoint) is not int
                or not 0 < checkpoint <= tick
                or checkpoint % 500
                or not identifier(value)
            ):
                return error(400, "invalid")
            if db.execute(
                "SELECT 1 FROM digests WHERE room=? AND tick=? AND hash!=?", (room, checkpoint, value)
            ).fetchone():
                phase, desync = "closed", True
        if not desync:
            failure = record(db, game, seat, req, tick, profile, limited, now)
            if failure:
                return failure
            if digest is not None:
                db.execute("INSERT OR IGNORE INTO digests VALUES (?,?,?,?)", (room, checkpoint, seat, value))

    expires = now + LIFETIME if phase != "closed" else min(game["expires"], now + CLOSED)
    db.execute(
        """UPDATE rooms SET phase=?,anchor=?,speed=?,loading=?,expires=?,desync=?,
                  guest=?,third=?,fourth=?,host_seen=?,guest_seen=?,third_seen=?,fourth_seen=? WHERE room=?""",
        (phase, anchor, speed, loading, expires, desync, *seat_values(active, seen), room),
    )
    if phase != game["phase"] or (action in ("join", "configure") and None not in active):
        db.execute("DELETE FROM invites WHERE room=?", (room,))
    occupied = [(i, p) for i, p in enumerate(active) if p or guests]
    players = portraits(db, (p or guests[i-1] for i, p in occupied))
    for (i, p), card in zip(occupied, players):
        card["online"] = p is not None and now - seen[i] <= OFFLINE
        if phase == "playing" and loading >> i & 1:
            card["loading"] = True
        if guests:
            card["joined"] = p is not None
    # The room's seq predates record(). A submitted batch can already be visible.
    if phase == "waiting":
        response = dict(events=[], seq=0, tick=0)
    elif seq == game["seq"] and not req.get("commands"):
        response = dict(events=[], seq=seq, tick=tick)
    else:
        response = timeline(db, room, seq, tick)
    # Always: a short answer keeps what it does not mention, so a pause would never end.
    response["speed"] = speed
    # The first page may end well before the shared clock. Suppress old
    # letters through the whole replay and show its true length.
    if not seq and response["tick"] < tick:
        response["replayUntil"] = tick
    if phase == "playing":
        known = db.execute("SELECT tick FROM worlds WHERE room=?", (room,)).fetchone()
        if known:
            response["world"] = known[0]

    # Once playing, the setup and seats are fixed. Bind a cache validator to
    # this room, seat and visible portraits (including online state). It never
    # authorizes a request or advances the command or private chat cursors.
    roster = req.get("roster")
    if action == "poll" and phase == "playing" and req.get("room") == room and isinstance(roster, str):
        cards = json.dumps([room, seat, game["lobbyRevision"], players]).encode("ascii")
        tag = hashlib.blake2s(cards, digest_size=12).hexdigest()
        if roster == tag:
            response["delta"] = True
        else:
            response["roster"] = tag
    if "delta" not in response:
        response.update(
            room=room, code=game["code"], version=game["version"],
            seed=game["seed"], ruleset=room_ruleset(game), coop=bool(game["coop"]),
            seat=seat, players=players,
            humans=game["humans"], ai=game["ai"], mapSize=game["mapSize"], lobbyRevision=game["lobbyRevision"],
            **player_settings(game["humans"], game["ai"], game["player_setup"]),
            phase=phase, desync=desync, restored=restored_tick,
        )
    if guests and phase == "waiting":
        cards = []
        for guest in guests:
            card = db.execute(
                "SELECT public,name,avatar FROM directory WHERE profile=?", (guest,)
            ).fetchone()
            cards.append(dict(id=card[0], name=card[1], avatar=card[2]) if card else dict(id="", name="", avatar=0))
            if profile == game["host"]:
                cards[-1]["invited"] = db.execute(
                    "SELECT 1 FROM invites WHERE room=? AND recipient=?", (room, guest)
                ).fetchone() is not None
        response["reserved"] = cards[0]
        response["reservations"] = cards
    # Apply the privacy predicate to both the cursor and payload. A hidden
    # message must never appear in another player's response.
    visible = "FROM messages WHERE room=? AND (recipient IS NULL OR seat=? OR recipient=?)"
    args = room, seat, seat
    cursor = req.get("lastChat") if action == "poll" else None
    if cursor or "delta" in response:
        latest = db.execute("SELECT seat,id " + visible + " ORDER BY rowid DESC LIMIT 1", args).fetchone()
        if (not latest and not cursor) or (latest and cursor == f"{latest[0]}:{latest[1]}"):
            return 200, response
    response["chat"] = [
        dict(id=key, seat=author, text=text, **({"to": recipient} if recipient is not None else {}))
        for key, author, text, recipient in reversed(db.execute(
            "SELECT id,seat,text,recipient " + visible + " ORDER BY rowid DESC LIMIT 40", args
        ).fetchall())
    ]
    return 200, response
