"""Optional OAuth/OIDC and Steam OpenID login. No external call until the player chooses a provider."""
import base64
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import time
from urllib.parse import urlencode, parse_qs

STEAM = "https://steamcommunity.com/openid/login"
OPENID = "http://specs.openid.net/auth/2.0"
PROVIDERS = {
    "google": ("https://accounts.google.com/o/oauth2/v2/auth", "https://oauth2.googleapis.com/token"),
    "microsoft": ("https://login.microsoftonline.com/common/oauth2/v2.0/authorize",
                  "https://login.microsoftonline.com/common/oauth2/v2.0/token"),
    "discord": ("https://discord.com/oauth2/authorize", "https://discord.com/api/oauth2/token"),
    "apple": ("https://appleid.apple.com/auth/authorize", "https://appleid.apple.com/auth/token"),
    "steam": (STEAM, STEAM),
}
SCHEMA = """
CREATE TABLE IF NOT EXISTS signins (
 state BLOB PRIMARY KEY, proof BLOB NOT NULL, expires INTEGER NOT NULL,
 provider TEXT NOT NULL, profile BLOB, verifier TEXT NOT NULL, nonce TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS transfers (
 ticket BLOB PRIMARY KEY, device BLOB NOT NULL, source BLOB NOT NULL,
 target BLOB NOT NULL, expires INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS identities (
 provider TEXT NOT NULL, subject BLOB NOT NULL, profile BLOB NOT NULL,
 PRIMARY KEY(provider,subject), UNIQUE(profile,provider));
"""

def digest(text):
    return hashlib.sha256(text.encode("utf-8")).digest()

def setting(provider, key):
    return os.getenv("WIMPELTAL_"+provider.upper()+"_"+key, "").strip()

def available():
    result = []
    for provider in PROVIDERS:
        if provider == "steam":
            # Existing SSO deployments need no additional credentials. Keep
            # standalone code-only installations unchanged unless opted in.
            enabled = setting(provider, "ENABLED")
            if enabled == "1" or (not enabled and result):
                result.append(provider)
            continue
        if not setting(provider,"CLIENT_ID"):
            continue
        if provider == "apple":
            if not (setting(provider,"TEAM_ID") and setting(provider,"KEY_ID")
                    and Path(setting(provider,"PRIVATE_KEY_FILE")).is_file()):
                continue
        elif not setting(provider,"CLIENT_SECRET"):
            continue
        result.append(provider)
    if result:
        try:
            import requests
            if result != ["steam"]:
                import jwt, cryptography
        except ImportError:
            return []
    return result

def game_url(origin):
    path = os.getenv("WIMPELTAL_GAME_PATH", "/")
    if not re.fullmatch(r"/(?:[A-Za-z0-9_~-]+/)*",path):
        raise ValueError("Invalid game path")
    return origin+path

def redirect_uri(origin, provider):
    # Personal Microsoft accounts require a registered URI without a query.
    endpoint = game_url(origin)+"save-sync"
    return endpoint if provider=="microsoft" else endpoint+"?provider="+provider

def callback(env, origin, respond):
    # No account changes on redirect. The initiating tab must redeem the
    # authorization code with its private proof in a same-origin JSON POST.
    try:
        query = parse_qs(env.get("QUERY_STRING",""),max_num_fields=16)
        provider, = query.get("provider", ["microsoft"])
        if provider not in PROVIDERS:
            raise ValueError
        if env["REQUEST_METHOD"] == "POST":
            size = int(env.get("CONTENT_LENGTH") or 0)
            if provider!="apple" or env.get("CONTENT_TYPE","").split(";")[0]!="application/x-www-form-urlencoded" or not 0<size<=16384:
                raise ValueError
            query = parse_qs(env["wsgi.input"].read(size).decode(),max_num_fields=12)
        elif env["REQUEST_METHOD"]!="GET":
            raise ValueError
        state, = query["state"]
        if provider == "steam":
            mode, = query["openid.mode"]
            if mode not in ("id_res", "cancel"):
                raise ValueError
            # Carry only the OpenID assertion in the fragment. As with OAuth,
            # the browser must still prove it started this exact sign-in.
            fields = {k:v[0] for k,v in query.items() if k.startswith("openid.")}
            if any(len(v) != 1 for v in query.values()):
                raise ValueError
            code = urlencode(fields) if mode == "id_res" else ""
        else:
            code, = query.get("code",[""])
        if not re.fullmatch(r"[\w-]{43}",state,re.ASCII) or len(code)>4096:
            raise ValueError
        fragment = urlencode({"wimpeltal-sso":provider,"state":state,"code":code if "error" not in query else ""})
        respond("303 See Other",[("Location",game_url(origin)+"#"+fragment),("Cache-Control","no-store"),
                                 ("Referrer-Policy","no-referrer"),("Content-Length","0")])
    except (KeyError,TypeError,ValueError):
        respond("400 Bad Request",[("Content-Length","0"),("Cache-Control","no-store")])
    return [b""]

def begin(db, origin, provider, profile, now):
    state, proof, nonce, verifier = (secrets.token_urlsafe(32) for _ in range(4))
    db.execute("DELETE FROM signins WHERE expires<=?",(now,))
    db.execute("INSERT INTO signins VALUES (?,?,?,?,?,?,?)",
               (digest(state),digest(proof),now+600,provider,profile,verifier,nonce))
    args = dict(client_id=setting(provider,"CLIENT_ID"), response_type="code", state=state,
                redirect_uri=redirect_uri(origin,provider))
    if provider == "steam":
        select = OPENID + "/identifier_select"
        args = {"openid.ns": OPENID, "openid.mode": "checkid_setup",
                "openid.identity": select, "openid.claimed_id": select,
                "openid.realm": game_url(origin),
                "openid.return_to": redirect_uri(origin, provider) + "&state=" + state}
    elif provider=="discord":
        args["scope"]="identify"
    else:
        args["nonce"]=nonce
        if provider=="apple":
            args["response_mode"]="form_post"
        else:
            args.update(scope="openid",prompt="select_account",code_challenge_method="S256",
                        code_challenge=base64.urlsafe_b64encode(digest(verifier)).decode().rstrip("="))
    return {"state":state,"proof":proof,"url":PROVIDERS[provider][0]+"?"+urlencode(args)}

def apple_secret(client):
    import jwt
    now = int(time.time())
    return jwt.encode(dict(iss=setting("apple","TEAM_ID"),iat=now,exp=now+300,
                           aud="https://appleid.apple.com",sub=client),
                      Path(setting("apple","PRIVATE_KEY_FILE")).read_bytes(),algorithm="ES256",
                      headers={"kid":setting("apple","KEY_ID")})

def claims(provider, token, client, nonce):
    import jwt
    if provider=="microsoft":
        tenant=jwt.decode(token,options={"verify_signature":False}).get("tid")
        if not isinstance(tenant,str) or not re.fullmatch(r"[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}",tenant):
            raise ValueError
        base="https://login.microsoftonline.com/"+tenant
        issuer, keys = base+"/v2.0", base+"/discovery/v2.0/keys"
    elif provider=="google":
        issuer, keys = ["https://accounts.google.com","accounts.google.com"], "https://www.googleapis.com/oauth2/v3/certs"
    elif provider=="apple":
        issuer, keys = "https://appleid.apple.com", "https://appleid.apple.com/auth/keys"
    else:
        raise ValueError
    signing = jwt.PyJWKClient(keys,timeout=8).get_signing_key_from_jwt(token)
    data=jwt.decode(token,signing.key,algorithms=["RS256"],issuer=issuer,audience=client,
                    options={"require":["nonce","iat","exp","iss","aud","sub"],"strict_aud":True})
    if data["nonce"]!=nonce or data.get("azp",client)!=client:
        raise ValueError
    return data["iss"]+"|"+data["sub"] if provider=="microsoft" else data["sub"]

def steam_subject(origin, assertion, state):
    import requests
    parsed = parse_qs(assertion, strict_parsing=True, keep_blank_values=True, max_num_fields=14)
    if any(len(v) != 1 or not re.fullmatch(r"openid\.[a-z_]+", k) for k,v in parsed.items()):
        raise ValueError
    fields = {k:v[0] for k,v in parsed.items()}
    expected = redirect_uri(origin, "steam") + "&state=" + state
    if (fields["openid.ns"] != OPENID or fields["openid.mode"] != "id_res" or
            fields["openid.op_endpoint"] != STEAM or fields["openid.return_to"] != expected or
            fields["openid.claimed_id"] != fields["openid.identity"] or not fields["openid.sig"]):
        raise ValueError
    signed = set(fields["openid.signed"].split(","))
    required = {"op_endpoint","claimed_id","identity","return_to","response_nonce","assoc_handle"}
    if not required.issubset(signed) or any(not fields.get("openid."+k) for k in signed):
        raise ValueError
    match = re.fullmatch(r"https://steamcommunity\.com/openid/id/([0-9]{17})",fields["openid.identity"])
    # The signed return URL includes the single-use state consumed before this
    # request. An assertion cannot be reused even during its freshness window.
    sent = datetime.strptime(fields["openid.response_nonce"][:20], "%Y-%m-%dT%H:%M:%SZ")
    if not match or not -60 <= time.time() - sent.replace(tzinfo=timezone.utc).timestamp() <= 600:
        raise ValueError
    fields["openid.mode"] = "check_authentication"
    response = requests.post(STEAM, data=fields, timeout=10, allow_redirects=False)
    if response.status_code != 200 or [s for s in response.text.splitlines()
                                      if s.startswith("is_valid:")] != ["is_valid:true"]:
        raise ValueError
    return match[1]


def exchange(provider, origin, code, verifier, nonce):
    if provider == "steam":
        return steam_subject(origin, code, verifier)
    import requests
    client=setting(provider,"CLIENT_ID")
    form=dict(client_id=client,client_secret=apple_secret(client) if provider=="apple" else setting(provider,"CLIENT_SECRET"),
              grant_type="authorization_code",code=code,redirect_uri=redirect_uri(origin,provider))
    if provider in ("google","microsoft"):
        form["code_verifier"]=verifier
    response=requests.post(PROVIDERS[provider][1],data=form,timeout=10,allow_redirects=False)
    if response.status_code!=200:
        raise ValueError
    tokens=response.json()
    if provider!="discord":
        return claims(provider,tokens["id_token"],client,nonce)
    user=requests.get("https://discord.com/api/v10/users/@me",
                      headers={"Authorization":"Bearer "+tokens["access_token"]},timeout=8,allow_redirects=False)
    if user.status_code!=200:
        raise ValueError
    subject=user.json()["id"]
    if not re.fullmatch("[0-9]{1,24}",subject):
        raise ValueError
    return subject

def handle(db, origin, req, auth, now, new_code):
    owner = None
    if auth:
        if not re.fullmatch("Bearer [A-Z2-9]{24}",auth):
            return 401, {}
        token = digest(auth[7:])
        row=db.execute("SELECT id FROM profiles WHERE id=? UNION SELECT profile FROM devices WHERE token=?",
                       (token,token)).fetchone()
        if not row:
            return 401, {}
        owner=row[0]
        db.execute("UPDATE activity SET seen=max(seen,?) WHERE profile=?", (now,owner))
    if req["op"]=="providers":
        return 200, {"available":available(),"linked":[r[0] for r in db.execute(
            "SELECT provider FROM identities WHERE profile=?",(owner,))]}
    provider=req.get("provider")
    if provider not in available():
        return 400, {}
    if req["op"]=="authorize":
        return 200,begin(db,origin,provider,owner,now)
    if not all(isinstance(req.get(k),str) and 0<len(req[k])<=4096 for k in ("state","proof","authorization")):
        return 400, {}
    state=digest(req["state"])
    row=db.execute("""SELECT verifier,nonce FROM signins WHERE state=? AND proof=? AND provider=?
                      AND profile IS ? AND expires>?""",(state,digest(req["proof"]),provider,owner,now)).fetchone()
    if not row:
        return 401, {}
    db.execute("DELETE FROM signins WHERE state=?",(state,))
    db.commit()  # consume exactly once, never hold the write lock during remote calls
    try:
        verifier = req["state"] if provider == "steam" else row[0]
        subject=exchange(provider,origin,req["authorization"],verifier,row[1])
        if not isinstance(subject,str) or not 0<len(subject)<=512:
            return 401, {}
        key=digest(subject)
    except Exception:
        # A provider error may include a token or client secret. Do not log it.
        return 401, {}
    db.execute("BEGIN IMMEDIATE")
    linked=db.execute("SELECT profile FROM identities WHERE provider=? AND subject=?",(provider,key)).fetchone()
    # Provider exchange ran without the SQLite lock. Do not resurrect a
    # retired profile or attach an identity after its device was revoked.
    if owner is not None and not db.execute(
            "SELECT 1 FROM profiles WHERE id=? AND (id=? OR EXISTS "
            "(SELECT 1 FROM devices WHERE token=? AND profile=?))",
            (owner,token,token,owner)).fetchone():
        return 401, {}
    if owner is not None and linked and linked[0]!=owner:
        if req.get("transfer") is True and not db.execute(
                "SELECT 1 FROM identities WHERE profile=?", (owner,)).fetchone():
            db.execute("UPDATE activity SET seen=max(seen,?) WHERE profile=?", (now,linked[0]))
            ticket=secrets.token_urlsafe(32)
            db.execute("DELETE FROM transfers WHERE expires<=? OR device=?", (now,token))
            db.execute("INSERT INTO transfers VALUES (?,?,?,?,?)",
                       (digest(ticket),token,owner,linked[0],now+300))
            return 200, {"transfer":ticket}
        return 409, {}
    profile=owner or (linked[0] if linked else secrets.token_bytes(32))
    if not linked:
        if db.execute("SELECT 1 FROM identities WHERE provider=? AND profile=?",(provider,profile)).fetchone():
            return 409, {}
        if owner is None:
            db.execute("INSERT INTO profiles VALUES (?,?)",(profile,now))
        db.execute("INSERT INTO identities VALUES (?,?,?)",(provider,key,profile))
    db.execute("UPDATE activity SET seen=max(seen,?) WHERE profile=?", (now,profile))
    if owner is not None:
        return 200,{"linked":True}
    code=new_code()
    db.execute("INSERT INTO devices VALUES (?,?)",(digest(code),profile))
    return 200,{"code":code}
