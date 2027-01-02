"""Run from the repository root with py -E -m unittest Hosting.test_save_sync."""
import base64
import gzip
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from Hosting.save_sync import Service

ORIGIN = "https://game.example"

class SyncTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.path = Path(temp.name) / "saves.db"
        self.service = Service(self.path, ORIGIN)
        self.now = 1700000000.95
        self.code = self.call("create",201)["code"]

    def call(self, op, expected=200, code=None, origin=ORIGIN, **fields):
        body = json.dumps(dict(op=op, **fields)).encode()
        env = {"REQUEST_METHOD":"POST","CONTENT_TYPE":"application/json","HTTP_ORIGIN":origin,
               "HTTP_AUTHORIZATION":"Bearer "+(code if code is not None else getattr(self,"code","")),
               "CONTENT_LENGTH":str(len(body)), "wsgi.input":io.BytesIO(body)}
        with patch("Hosting.save_sync.time.time", return_value=self.now):
            status, result = self.service.handle(env)
        self.assertEqual(status, expected)
        return result

    def test_half_an_emoji_in_the_name_never_stops_the_sync(self):
        reply=self.call("list",progress={"v":1,"name":"Anna","nameRev":0})
        self.assertEqual(reply["progress"]["name"],"Anna")
        reply=self.call("list",progress={"v":1,"name":"Anna\ud83d","nameRev":1})
        self.assertEqual(reply["progress"]["name"],"Anna")

    def test_inactivity_by_login_type(self):
        import sqlite3
        from contextlib import closing
        from datetime import datetime, timezone
        from Hosting.save_sync import identity
        def at(year,month,day):
            return datetime(year,month,day,12,tzinfo=timezone.utc).timestamp()
        self.now=at(2024,2,29)
        device=self.call("join",201,pin=self.call("pair")["pin"])["code"]
        self.call("list",progress={"v":1,"name":"Alva","nameRev":0})
        sso_code=self.call("create",201)["code"]
        recent=self.call("create",201)["code"]
        with closing(sqlite3.connect(self.path)) as db, db:
            db.execute("INSERT INTO identities VALUES (?,?,?)",("google",b"test",identity(sso_code)))
        self.assertEqual(self.service.cleanup(self.now),0)
        self.now=at(2024,10,29)-1
        self.call("list",code=recent)
        self.assertEqual(self.service.cleanup(self.now),0)
        self.now+=1
        self.assertEqual(self.service.cleanup(self.now),1)
        self.call("list",401,code=device)
        self.assertEqual(self.service.cleanup(at(2025,6,29)-2),0)
        self.assertEqual(self.service.cleanup(at(2025,6,29)-1),1)
        self.assertEqual(self.service.cleanup(at(2026,2,28)-1),0)
        self.assertEqual(self.service.cleanup(at(2026,2,28)),1)
        with closing(sqlite3.connect(self.path)) as db:
            for table in ("profiles","devices","progress","identities","directory","activity"):
                self.assertEqual(db.execute("SELECT count(*) FROM "+table).fetchone()[0],0)

    def test_eight_calendar_months_at_end_of_month(self):
        from datetime import datetime, timezone
        from Hosting.save_sync import expired
        for start,end in [((2023,6,30),(2024,2,29)), ((2024,6,30),(2025,2,28)),
                          ((2025,1,31),(2025,9,30)), ((2025,5,31),(2026,1,31))]:
            with self.subTest(start=start):
                seen=datetime(*start,18,23,59,tzinfo=timezone.utc).timestamp()
                due=datetime(*end,18,23,59,tzinfo=timezone.utc).timestamp()
                self.assertFalse(expired(seen,due-1,linked=False))
                self.assertTrue(expired(seen,due,linked=False))
                self.assertFalse(expired(seen,due,linked=True))

    def test_legacy_profiles_start_once_at_migration(self):
        import sqlite3
        from contextlib import closing
        with closing(sqlite3.connect(self.path)) as db,db:
            db.execute("DROP TRIGGER start_activity")
            db.execute("DROP TABLE activity")
        with patch("Hosting.save_sync.time.time", return_value=self.now+3*366*86400):
            service=Service(self.path,ORIGIN)
        self.assertEqual(service.cleanup(self.now+3*366*86400),0)
        with patch("Hosting.save_sync.time.time", return_value=self.now+5*366*86400):
            service=Service(self.path,ORIGIN)
        self.assertEqual(service.cleanup(self.now+5*366*86400),1)

    def test_persistent_backoff(self):
        for delay in (1,2,4,8,16,32,64,128,256,300,300):
            self.assertEqual(self.call("login",401,code="X"*24)["retry"],delay)
            self.service = Service(self.path,ORIGIN)
            self.now += .01
            self.assertEqual(self.call("join",429,pin="11111111")["retry"],delay)
            self.call("list")
            self.now += delay
        self.call("login")
        self.assertEqual(self.call("join",401,pin="12345678")["retry"],1)

    def test_progress_compatibility(self):
        # A profile in an earlier installation has no progress table or records.
        import sqlite3
        from contextlib import closing
        with closing(sqlite3.connect(self.path)) as db:
            db.execute("DROP TABLE IF EXISTS progress")
        self.service = Service(self.path, ORIGIN)
        old = self.call("list")
        self.assertEqual(set(old), {"profile","slots"})
        first = self.call("list", progress={"v":1,"avatar":4,"avatarRev":0,
                          "unlocked":9,"wins":{"3":{"won":True,"best":100,"pennants":2}}})["progress"]
        self.assertEqual(first["avatar"],4)
        self.assertEqual(first["avatarRev"],1)
        self.assertEqual(self.call("list"),old)
        merged = self.call("list",progress={"v":1,"avatar":1,"avatarRev":0,"unlocked":6,
                           "wins":{"3":{"won":True,"best":101,"pennants":3},"4":{"won":True}}})["progress"]
        self.assertEqual(merged["avatar"],4)
        self.assertEqual(merged["unlocked"],9)
        self.assertEqual(merged["wins"],{"3":{"won":True,"best":100,"pennants":3},
                                        "4":{"won":True,"pennants":0}})
        updated = self.call("list",progress={"v":1,"avatar":0,"avatarRev":1})["progress"]
        self.assertEqual(updated["avatar"],0)
        self.assertEqual(updated["avatarRev"],2)
        updated = self.call("list",progress={"v":1,"avatar":17,"avatarRev":2})["progress"]
        self.assertEqual((updated["avatar"],updated["avatarRev"]),(17,3))
        self.assertEqual(self.call("list",progress={"v":1,"avatar":18,"avatarRev":3,
                         "wins":{"6":{"won":False},"10":{"won":True}}})["progress"],updated)
        self.assertEqual(self.call("list",progress={"v":1})["progress"],updated)
        self.assertEqual(self.call("list",progress={"v":1,"avatar":0,"avatarRev":3})["progress"],updated)
        restored = self.call("list",progress={"v":1,"avatar":0,"avatarCount":18,"avatarRev":3})["progress"]
        self.assertEqual((restored["avatar"],restored["avatarRev"]),(0,4))
        other = self.call("create",201)["code"]
        self.assertEqual(self.call("list",code=other,progress={"v":1})["progress"]["wins"],{})

    def test_tribock_lesson_opens_with_thirteen(self):
        def report(frontier):
            return self.call("list", progress={"v":1, "unlocked":frontier,
                "wins":{"1202":{"won":True,"best":402,"pennants":3}}})["progress"]
        self.assertEqual(report(12)["wins"], {})
        result = report(13)
        self.assertEqual(result["unlocked"], 13)
        self.assertEqual(result["wins"], {"1202":{"won":True,"best":402,"pennants":3}})

    def test_side_missions_open_with_the_next_one(self):
        def report(frontier, *numbers):
            return self.call("list", progress={"v":1, "unlocked":frontier,
                "wins":{number:{"won":True,"best":900,"pennants":2} for number in numbers}})["progress"]["wins"]
        # 1301 belongs before 14, 2801 is reserved for a mission before 29.
        self.assertEqual(report(13, "1301", "2801"), {})
        self.assertEqual(set(report(14, "1301", "2801")), {"1301"})
        self.assertEqual(set(report(28, "2801")), {"1301"})
        self.assertEqual(set(report(29, "2801")), {"1301", "2801"})
        # An older page knows neither of them. It takes nothing away.
        self.assertEqual(set(report(9, "3")), {"3", "1301", "2801"})

    def test_advisor_receipts_and_last_place(self):
        def sync(**advice):
            return self.call("list",progress={"v":1,"advice":advice})["progress"]["advice"]
        tokens=[f"{n:024x}" for n in range(7)]
        a,b,c,d,e = tokens[:5]
        self.assertEqual(sync(road=[a,a], farm=[a], broken=[7,None,"bad"]), {"road":[a],"farm":[a]})
        self.assertEqual(sync(road=[a,b],welcome=[a,b])["welcome"],[a])
        for key in ("tipSettings", "cursorTip", "stockTip", "balanceTip", "tribockTip", "depotTip"):
            self.assertEqual(sync(**{key:[a,b]})[key],[a])
        self.assertEqual(sync(road=[b])["road"],[a,b])
        def ask(token):
            return self.call("advisor",key="road",id=token,seen=[a,b])
        self.assertTrue(ask(c)["allowed"])
        self.assertTrue(ask(c)["allowed"])
        self.assertFalse(ask(d)["allowed"])
        # A suggestion invalidated while loading never consumed a display.
        self.now += 16
        self.assertTrue(ask(d)["allowed"])
        self.call("advisor",key="road",id=d,shown=True)
        self.call("advisor",key="road",id=d,shown=True)
        self.assertEqual(ask(e), {"allowed":False,"seen":[a,b,d]})
        self.assertEqual(sync(road=[a,c,d],farm=[c,d])["farm"],[a,c,d])
        self.assertEqual(sync()["road"],[a,b,d])
        self.assertEqual(self.call("list",progress={"v":1})["progress"]["advice"]["road"],[a,b,d])
        other = self.call("create",201)["code"]
        self.assertTrue(self.call("advisor",code=other,key="road",id=d)["allowed"])
        self.call("advisor",400,key="../road",id=a)
        self.call("advisor",400,key="road",id="bad")

    def test_profile_settings(self):
        def sync(code, revision, **values):
            fields = {k:dict(rev=revision,value=v) for k,v in values.items()}
            return self.call("list",code=code,progress=dict(v=1,settings=fields))["progress"]["settings"]
        a = self.code
        b = self.call("join",201,pin=self.call("pair")["pin"])["code"]
        values = dict(music=False,sfx=True,musicVolume=0,sfxVolume=100,messages=2,
                      fastBuilding=True,pathwayScrolling=False,invertScrolling=True,
                      fullscreen=False,language="system",graphics="auto",lastMission=4,advisor=False)
        original = sync(a,0,**values)
        self.assertEqual(original,{k:dict(rev=1,value=v) for k,v in values.items()})
        self.assertEqual(sync(b,0,music=True,sfxVolume=40,advisor=True),original)
        sync(a,1,music=True,graphics="high")
        result = sync(b,1,music=False,graphics="low",messages=3,language="fr",advisor=True)
        self.assertEqual(result["advisor"],dict(rev=2,value=True))
        self.assertEqual(result["music"],dict(rev=2,value=True))
        self.assertEqual(result["graphics"],dict(rev=2,value="high"))
        self.assertEqual(result["messages"],dict(rev=2,value=3))
        self.assertEqual(result["language"],dict(rev=2,value="fr"))
        self.service = Service(self.path,ORIGIN)
        self.assertEqual(self.call("list",progress={"v":1,"avatar":1,"avatarRev":0})["progress"]["settings"], result)
        self.assertEqual(sync(a,2,graphics="ultra",music=0,language=[],messages=True,advisor=0,unknown="bad"),result)
        self.assertEqual(sync(a,1,sfxVolume=101,musicVolume=-1,fullscreen=1,fastBuilding=None,lastMission=0),result)
        self.assertEqual(sync(a,True,sfx=False),result)
        other = self.call("create",201)["code"]
        self.assertFalse(self.call("list",code=other,progress={"v":1})["progress"].get("settings"))

    def test_offline_settings_follow_choice_time_per_field(self):
        def sync(**fields):
            return self.call("list",progress=dict(v=1,settings=fields))["progress"]["settings"]
        def edit(value,offset,rev=0):
            return dict(value=value,rev=rev,at=int(self.now*1000)-10_000+offset)
        sync(musicVolume=edit(20,10),language=edit("fr",40))
        pending = dict(musicVolume=edit(0,20),language=edit("ar",30),music=edit(False,35))
        merged = sync(**pending)
        self.assertEqual(merged,dict(musicVolume=edit(0,20,2),language=edit("fr",40,1),
                                     music=edit(False,35,1)))
        self.assertEqual(sync(**pending),merged)
        # A newer edit returning to zero also precludes an older third device.
        newest = sync(musicVolume=edit(0,70,1))
        self.assertEqual(newest["musicVolume"],edit(0,70,3))
        self.assertEqual(sync(musicVolume=edit(90,60,2)),newest)
        self.assertEqual(sync(musicVolume=edit(40,80,4),music=edit(True,10**12)),newest)
        self.assertEqual(sync(musicVolume=dict(value=45,rev=0)),newest)
        self.assertEqual(sync(musicVolume=dict(value=45,rev=3))["musicVolume"],dict(value=45,rev=4))

    def test_pairing(self):
        pin = self.call("pair")["pin"]
        linked = self.call("join",201,pin=pin)["code"]
        self.assertEqual(self.call("list",code=linked),self.call("list"))
        self.call("join",401,pin=pin)
        pin = self.call("pair")["pin"]
        self.now += 301
        self.call("join",401,pin=pin)
        self.call("create",403,origin="https://other.example")
        self.assertNotIn(self.code.encode(), self.path.read_bytes())

    def test_resume_is_independent_of_named_saves(self):
        f = Path("Wimpeltal.Test/Fixtures/Saves/format-3.save.gz")
        data = base64.b64encode(gzip.decompress(f.read_bytes())).decode()
        self.call("put",name="Resume.save",rev=0,data=data)
        self.call("put",name="@resume",rev=0,data=data)
        self.call("delete",409,name="@resume",rev=0)
        self.call("delete",name="@resume",rev=1)
        self.assertEqual(self.call("get",name="Resume.save",rev=1)["data"],data)
        self.call("get",404,name="@resume",rev=2)

    def test_formats_revisions_and_deletion(self):
        other = self.call("create",201)["code"]
        name = "Aare.save"
        for i in range(5):
            f = Path("Wimpeltal.Test/Fixtures/Saves") / f"format-{i}.save.gz"
            data = base64.b64encode(gzip.decompress(f.read_bytes())).decode()
            self.call("put",name=name,rev=i,data=data)
            self.assertEqual(self.call("get",name=name,rev=i+1)["data"], data)
        self.assertEqual(self.call("list",code=other)["slots"],[])
        self.call("put",409,name=name,rev=3,data=data)
        self.call("put",422,name=name,rev=5,data=data[:-80])
        self.call("put",400,name="../Aare.save",rev=0,data=data)
        self.call("delete",name=name,rev=5)
        self.call("put",409,name=name,rev=5,data=data)
        self.assertIsNone(self.call("list")["slots"][0]["hash"])

