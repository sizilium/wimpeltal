"""No external accounts or network. The provider boundary is simulated."""
import io
import os
import tempfile
import unittest
import json
from pathlib import Path
from urllib.parse import parse_qs, urlsplit, urlencode
from unittest.mock import patch
from Hosting import save_sync, sso

ORIGIN="https://game.example"

class SignIn(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.service=save_sync.Service(Path(tmp.name)/"db",ORIGIN)
        self.enterContext(patch.object(sso,"available",return_value=list(sso.PROVIDERS)))
        self.exchange=self.enterContext(patch.object(sso,"exchange",return_value="subject-1"))

    def call(self,op,owner="",expect=200,**args):
        body=json.dumps(dict(op=op,**args)).encode()
        env={"REQUEST_METHOD":"POST","HTTP_ORIGIN":ORIGIN,"CONTENT_TYPE":"application/json",
             "HTTP_AUTHORIZATION":"Bearer "+owner if owner else "", "CONTENT_LENGTH":str(len(body)),"wsgi.input":io.BytesIO(body)}
        status,result=self.service.handle(env)
        self.assertEqual(status,expect)
        return result

    def start(self,provider,owner=""):
        args=self.call("authorize",owner,provider=provider)
        url=urlsplit(args.pop("url"))
        self.assertEqual(url.hostname,urlsplit(sso.PROVIDERS[provider][0]).hostname)
        self.assertNotIn("proof",parse_qs(url.query))
        params=parse_qs(url.query)
        if provider=="steam":
            self.assertEqual(params["openid.realm"],[ORIGIN+"/"])
            self.assertEqual(params["openid.mode"],["checkid_setup"])
            params=parse_qs(urlsplit(params["openid.return_to"][0]).query)
        self.assertEqual(params["state"],[args["state"]])
        return dict(args,provider=provider,authorization="test-code")

    def test_existing_and_new(self):
        device=self.call("create",expect=201)["code"]
        data=self.call("list",device,progress=dict(v=1,name="Müller",nameRev=0,avatar=4,avatarRev=0))
        for provider in sso.PROVIDERS:
            login=self.start(provider,device)
            self.call("authenticate",device,**login)
            self.call("authenticate",device,expect=401,**login)
            another=self.call("authenticate",**self.start(provider))["code"]
            self.assertEqual(self.call("list",another,progress=dict(v=1,name="other",nameRev=0)),data)
        self.assertCountEqual(self.call("providers",device)["linked"],sso.PROVIDERS)
        self.exchange.return_value="subject-2"
        code=self.call("authenticate",**self.start("google"))["code"]
        self.assertNotEqual(data["profile"],self.call("list",code)["profile"])
        self.call("authenticate",device,expect=409,**self.start("google",device))

    def test_move_code_to_existing_login(self):
        import sqlite3, base64
        target=self.call("authenticate",**self.start("google"))["code"]
        old=self.call("create",expect=201)["code"]
        friend=self.call("create",expect=201)["code"]
        for code,name in [(target,"New"),(old,"Old"),(friend,"Friend")]:
            self.call("list",code,progress=dict(v=1,name=name,nameRev=0))
        self.call("list",old,progress=dict(v=1,unlocked=13,wins={"8":{"won":True,"best":57}}))
        for code in (target,old):
            payload=base64.b64encode(("[game 0]\n[map 0]\n[player 0]\n"+code[:6]).encode()).decode()
            self.call("put",code,name="Test.save",rev=0,data=payload)
        peer=save_sync.identity(friend)
        src=save_sync.identity(old)
        with save_sync.closing(sqlite3.connect(self.service.path)) as db, db:
            dst=db.execute("SELECT profile FROM devices WHERE token=?",(save_sync.identity(target),)).fetchone()[0]
            db.executemany("INSERT INTO contacts VALUES (?,?,?)",[(src,peer,1),(peer,dst,0),(dst,src,1)])
        auth=self.call("authenticate",old,transfer=True,**self.start("google",old))
        token=auth["transfer"]
        self.call("transfer",friend,expect=409,ticket=token)
        result=self.call("transfer",old,ticket=token)
        data=self.call("list",result["code"],progress={"v":1})
        self.assertEqual(data["profile"],self.call("list",target)["profile"])
        self.assertEqual(len(data["slots"]),2)
        self.assertEqual(data["progress"]["name"],"New")
        self.assertEqual(data["progress"]["wins"]["8"]["best"],57)
        with save_sync.closing(sqlite3.connect(self.service.path)) as db, db:
            self.assertEqual(db.execute("SELECT * FROM contacts").fetchall(),[(peer,dst,1)])
            self.assertEqual(db.execute("SELECT count(*) FROM directory").fetchone()[0],2)
        self.call("list",old,expect=401)

    def test_import_pin_only_into_sso(self):
        target=self.call("authenticate",**self.start("google"))["code"]
        old=self.call("create",expect=201)["code"]
        another=self.call("create",expect=201)["code"]
        pin=self.call("pair",old)["pin"]
        self.call("transfer",another,expect=409,source=pin)
        self.call("transfer",target,source=pin)
        self.call("join",expect=401,pin=pin)

    def test_import_from_paired_device_and_refuse_two_sso(self):
        target=self.call("authenticate",**self.start("google"))["code"]
        old=self.call("create",expect=201)["code"]
        pin=self.call("pair",old)["pin"]
        device=self.call("join",expect=201,pin=pin)["code"]
        other=self.call("authenticate",**self.start("apple"))["code"]
        self.call("transfer",target,expect=409,source=other)
        self.call("authenticate",other,transfer=True,expect=409,**self.start("google",other))
        self.call("transfer",target,source=device)
        self.call("list",old,expect=401)
        self.call("list",device,expect=429)  # second revoked credential during backoff
        self.call("list",other)

    def test_transfer_renews_target(self):
        import time
        now=time.time()
        with patch("Hosting.save_sync.time.time",return_value=now-732*86400):
            target=self.call("authenticate",**self.start("google"))["code"]
        # Simulate an account just approaching the anniversary.
        import sqlite3
        with save_sync.closing(sqlite3.connect(self.service.path)) as db, db:
            db.execute("UPDATE activity SET seen=?", (now-729*86400,))
        old=self.call("create",expect=201)["code"]
        offer=self.call("authenticate",old,transfer=True,**self.start("google",old))
        self.call("transfer",old,ticket=offer["transfer"])
        self.assertEqual(self.service.cleanup(now+3*86400),0)
        self.call("list",target)

    def test_transfer_ticket_expires_and_is_device_bound(self):
        target=self.call("authenticate",**self.start("google"))["code"]
        old=self.call("create",expect=201)["code"]
        device=self.call("join",expect=201,pin=self.call("pair",old)["pin"])["code"]
        offer=self.call("authenticate",old,transfer=True,**self.start("google",old))
        self.call("transfer",device,expect=409,ticket=offer["transfer"])
        import time
        with patch("Hosting.save_sync.time.time",return_value=time.time()+301):
            self.call("transfer",old,expect=409,ticket=offer["transfer"])
        self.assertNotEqual(self.call("list",old)["profile"],self.call("list",target)["profile"])

    def test_cancel_and_binding(self):
        flow=self.start("apple")
        for field in ("provider","proof","state"):
            self.call("authenticate",expect=401,**{**flow,field:"google"})
        self.exchange.assert_not_called()
        self.exchange.side_effect=ValueError()
        self.call("authenticate",expect=401,**flow)
        self.call("authenticate",expect=401,**flow)
        self.exchange.assert_called_once()

    def test_redirects(self):
        for provider in sso.PROVIDERS:
            state=self.start(provider)["state"]
            body=urlencode(dict(code="private",state=state))
            if provider=="steam":
                body=urlencode({"openid.mode":"cancel","state":state})
            post=provider=="apple"
            env=dict(REQUEST_METHOD="POST" if post else "GET",
                     QUERY_STRING="provider="+provider+("" if post else "&"+body),
                     CONTENT_TYPE="application/x-www-form-urlencoded",CONTENT_LENGTH=str(len(body)))
            if provider=="microsoft":
                self.assertEqual(sso.redirect_uri(ORIGIN,provider),ORIGIN+"/save-sync")
                env["QUERY_STRING"]=body
            env["wsgi.input"]=io.BytesIO(body.encode())
            result=[]
            self.service(env,lambda status,headers:result.append((status,dict(headers))))
            status,headers=result[0]
            self.assertEqual(status,"303 See Other")
            self.assertEqual(headers["Location"].split("#")[0],ORIGIN+"/")
            fragment=parse_qs(urlsplit(headers["Location"]).fragment)
            self.assertEqual(fragment["state"],[state])
            self.assertEqual(fragment["wimpeltal-sso"],[provider])

    def test_steam_assertion(self):
        import time
        state = self.start("steam")["state"]
        ident = "https://steamcommunity.com/openid/id/76561198000000000"
        fields = {"openid.ns":sso.OPENID, "openid.mode":"id_res", "openid.op_endpoint":sso.STEAM,
                  "openid.return_to":sso.redirect_uri(ORIGIN, "steam")+"&state="+state,
                  "openid.identity":ident, "openid.claimed_id":ident, "openid.sig":"abc+=",
                  "openid.assoc_handle":"123", "openid.response_nonce":time.strftime("%Y-%m-%dT%H:%M:%SZ123",time.gmtime()),
                  "openid.signed":"signed,op_endpoint,claimed_id,identity,return_to,response_nonce,assoc_handle"}
        result=[]
        self.service(dict(REQUEST_METHOD="GET", QUERY_STRING="provider=steam&state="+state+"&"+urlencode(fields)),
                     lambda status,headers:result.append((status,dict(headers))))
        self.assertEqual(result[0][0],"303 See Other")
        code = parse_qs(urlsplit(result[0][1]["Location"]).fragment)["code"][0]
        with patch("requests.post") as post:
            post.return_value.status_code=200
            post.return_value.text="ns:"+sso.OPENID+"\nis_valid:true\n"
            self.assertEqual(sso.steam_subject(ORIGIN,code,state),ident.rsplit("/",1)[1])
            post.assert_called_once_with(sso.STEAM, data={**fields,"openid.mode":"check_authentication"},
                                         timeout=10,allow_redirects=False)
            for key,bad in [("op_endpoint",ORIGIN),("signed","identity"),("return_to",ORIGIN),
                            ("identity",ident+"1"),("response_nonce","2000-01-01T00:00:00Zabc")]:
                with self.assertRaises(ValueError):
                    sso.steam_subject(ORIGIN,urlencode({**fields,"openid."+key:bad}),state)
            with self.assertRaises(ValueError):
                sso.steam_subject(ORIGIN,code,state+"x")
            self.assertEqual(post.call_count,1)
            post.return_value.text="is_valid:false"
            with self.assertRaises(ValueError):
                sso.steam_subject(ORIGIN,code,state)

    def test_name(self):
        code=self.call("create",expect=201)["code"]
        def name(value,rev):
            return self.call("list",code,progress=dict(v=1,name=value,nameRev=rev))["progress"]
        self.assertEqual(name(" Élise Köln ",0)["name"],"Élise Köln")
        self.assertEqual(name("B",0)["name"],"Élise Köln")
        self.assertEqual(name("x"*25,1)["name"],"Élise Köln")
        self.assertEqual(name("",1)["name"],"")
