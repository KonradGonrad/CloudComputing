"""Run against the local HTTPS pilot, with the certificate pinned as a trust root."""
import http.cookiejar
import json
import os
import pathlib
import ssl
import urllib.error
import urllib.request
import uuid
import re
import time
import urllib.parse

root = pathlib.Path(os.getenv("DataDirectory", "CloudBox/App_Data"))
base = os.getenv("PublicUrl", "https://localhost:7443") + "/api/"
tls = ssl.create_default_context(cafile=str(root / "cert.pem"))


def session():
    return urllib.request.build_opener(urllib.request.HTTPSHandler(context=tls),
                                      urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))


def request(client, path, body=None, status=200, file=None):
    headers = {"X-CloudBox": "1"}
    if file is not None:
        boundary = uuid.uuid4().hex
        headers["Content-Type"] = "multipart/form-data; boundary=" + boundary
        name, content = file
        body = (f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{name}"\r\n\r\n'.encode()
                + content + f'\r\n--{boundary}--\r\n'.encode())
    elif body is not None:
        headers["Content-Type"] = "application/json"
        body = json.dumps(body).encode()
    try:
        response = client.open(urllib.request.Request(base + path, data=body, headers=headers))
    except urllib.error.HTTPError as error:
        response = error
    with response:
        payload = response.read()
        assert response.status == status, (path, response.status, payload[:200])
        return json.loads(payload) if payload and "json" in response.headers.get("Content-Type","") else payload


if __name__ == "__main__" and "--demo" in __import__("sys").argv:
    pilot=session()
    request(pilot, "login", {"name":"antoni","password":(root/"antoni.password").read_text().strip()})
    title="CloudBox demo"
    if any(f["name"]==title for f in request(pilot,"folders")):
        raise SystemExit("Demo folder already exists.")
    request(pilot,"folder",{"name":title,"action":"save"},204)
    folder=next(f["id"] for f in request(pilot,"folders") if f["name"]==title)
    def brief(n):
        return ("Project brief.pdf", pathlib.Path(f"docs/demo/brief-v{n}.pdf").read_bytes())
    doc=request(pilot,"files?folder="+folder,file=brief(1))["id"]
    request(pilot,f"files/{doc}/versions",file=brief(2))
    request(pilot,f"files/{doc}/access",{"name":"fabian","role":"read"},204)
    request(pilot,"change",{"id":doc,"action":"star"},204)
    print("CloudBox demo created for antoni and shared with fabian.")
    raise SystemExit

new_user = session()
credentials = {"name": "test-" + uuid.uuid4().hex, "password": uuid.uuid4().hex + "Az1!"}
email = credentials["name"] + "@example.test"
credentials["email"] = email

def inbox(subject):
    url = "http://127.0.0.1:8025/api/v1/"
    for _ in range(20):
        rows = json.load(urllib.request.urlopen(url + "messages"))["messages"]
        for row in rows:
            if row["To"][0]["Address"] == email and subject in row["Subject"]:
                return json.load(urllib.request.urlopen(url+"message/"+row["ID"]))["Text"].strip()
        time.sleep(0.1)
    raise AssertionError(subject)

def link(subject):
    return dict(urllib.parse.parse_qsl(inbox(subject).split("?")[-1]))

request(new_user, "register", {**credentials, "password": "short"}, status=400)
request(new_user, "register", credentials, status=204)
request(new_user, "me", status=401)
request(new_user, "login", credentials, 401)
request(new_user, "verify", link("Verify"), 204)
request(new_user, "login", {**credentials,"name":email})
assert request(new_user, "me")["name"] == credentials["name"]
request(new_user, "admin", status=403)
request(new_user, "profile", {"name":"Test account"},204)
assert request(new_user, "me")["display"]=="Test account"
request(new_user, "settings", {**credentials,"name":"2fa","enabled":True}, 204)
request(new_user, "logout", {}, 204)
request(new_user, "register", credentials, status=400)
assert request(new_user, "login", credentials)["challenge"]
request(new_user, "me", status=401)
request(new_user, "code", {"token":re.search(r"\d{6}", inbox("Sign-in code")).group()})
request(new_user, "logout", {}, 204)
request(new_user, "mail", {"name":email,"enabled":True},204)
request(new_user, "reset", {**link("Reset"), "password":"Az1!"+uuid.uuid4().hex},204)
request(new_user, "login", credentials,401)
print("PASS: registration, verification, email login, 2FA, password reset")

owner, reader = session(), session()
request(reader, "files", status=401)
for client, user in [(owner, "antoni"), (reader, "fabian")]:
    request(client, "login", {"name": user, "password": (root / (user + ".password")).read_text().strip()})
request(owner, "files", file=("bad.exe", b"sample"), status=400)
first = b"%PDF-1.4\nfirst version"
second = b"%PDF-1.4\nsecond version"
doc = request(owner, "files", file=("report.pdf", first))["id"]
path = "files/" + doc
assert doc not in [f["id"] for f in request(reader, "files")]
request(reader, path + "/versions/1", status=404)
request(owner, path+"/access", {"name":"fabian","role":"read"}, 204)
assert request(reader, path+"/versions/1") == first
request(reader, path+"/versions", file=("report.pdf",second), status=403)
request(reader, path+"/access", {"name":"antoni","role":"update"}, 403)
request(owner, path+"/versions", file=("report.pdf",second))
assert request(reader, path+"/versions/2") == second
assert request(reader, path+"/versions/1") == first
versions = next(f["versions"] for f in request(reader, "files") if f["id"] == doc)
assert [(v["number"], v["bytes"]) for v in versions] == [(2,len(second)),(1,len(first))]
assert all(v["created"].endswith("Z") for v in versions)
request(owner,path+"/access",{"name":"fabian","role":"update"},204)
request(reader,path+"/versions",file=("report.pdf",b"third version"))
request(owner,path+"/access",{"name":"fabian","role":"remove"},204)
request(reader,path+"/versions/3",status=404)
events = request(owner, "log")
assert any(e["documentId"]==doc and e["result"]=="denied" for e in events)
assert all(e["utc"].endswith("Z") for e in events)
request(reader,"logout",{},204)
request(reader,"files",status=401)
print("PASS: HTTPS login, upload, validation, isolation, sharing, denial, historical bytes, metadata, delegated update, revocation, audit and logout")
folder = uuid.uuid4().hex
request(owner,"folder",{"action":"save","name":folder},204)
fid = next(x["id"] for x in request(owner,"folders") if x["name"]==folder)
request(owner,"folder",{"action":"save","name":folder,"id":fid,"parent":fid},400)
for change in [dict(action="move",parent=fid),dict(action="star"),dict(action="version",version=1),dict(action="trash")]:
    request(owner,"change",dict(change,id=doc),204)
request(owner,path+"/versions/1",status=404)
request(owner,"change",dict(action="restore",id=doc),204)
assert request(owner,path+"/versions/4")==first
request(reader, "login", {"name":"fabian","password":(root/"fabian.password").read_text().strip()})
request(owner,"folder",{"action":"save","name":"Subfolder","parent":fid},204)
child = next(x["id"] for x in request(owner,"folders") if x["parent"]==fid)
request(owner,"change",dict(action="move",id=doc,parent=child),204)
acl = "files/"+fid+"/access"
request(reader,acl,dict(name="antoni",role="update"),403)
request(owner,acl,dict(name="fabian",role="read"),204)
assert request(reader,path+"/versions/1")==first
assert any(f["id"]==child and not f["grants"] for f in request(reader,"folders"))
request(reader,path+"/versions",file=("report.pdf",second),status=403)
request(owner,acl,dict(name="fabian",role="update"),204)
request(reader,path+"/versions",file=("report.pdf",second))
request(owner,"change",dict(action="move",id=doc),204)
request(reader,path+"/versions/1",status=404)
request(owner,"change",dict(action="move",id=doc,parent=child),204)
request(owner,path+"/access",dict(name="fabian",role="read"),204)
request(owner,acl,dict(name="fabian",role="remove"),204)
assert request(reader,path+"/versions/1")==first
request(reader,path+"/versions",file=("report.pdf",second),status=403)
request(owner,path+"/access",dict(name="fabian",role="remove"),204)
request(reader,path+"/versions/1",status=404)
request(owner,"change",dict(action="trash",id=doc),204)
request(owner,"change",dict(action="purge",id=doc),204)
request(owner,"folder",dict(action="delete",id=child),204)
print("PASS: inherited folder roles, move, revocation and direct access")
request(owner,"folder",dict(action="delete",id=fid),204)
print("PASS: folders, favorites, version restore, trash and purge")
admin=session()
request(admin, "login", {"name":"admin","password":(root/"admin.password").read_text().strip()})
users=request(admin,"admin")["users"]
test_id=next(u["id"] for u in users if u["userName"]==credentials["name"])
for flag in (True,False):
    request(admin,"admin",{"id":test_id,"enabled":flag},204)
    test_user=next(u for u in request(admin,"admin")["users"] if u["id"]==test_id)
    assert bool(test_user["lockoutEnd"])==flag
print("PASS: administrator access, block and unblock")

# Only attach an address on a throwaway instance. Normal pilot accounts stay unchanged.
if os.getenv("CLOUDBOX_TEST_PILOT_EMAIL") == "1":
    email = "pilot-" + uuid.uuid4().hex + "@example.test"
    password = (root / "antoni.password").read_text().strip()
    request(owner, "settings", {"name":"email","email":email,"password":password}, 204)
    assert not request(owner,"me")["emailConfirmed"]
    token = link("Verify")
    assert token["email"] == email
    request(owner, "verify", token, 204)
    request(owner, "login", {"name":email,"password":password})
    assert request(owner,"me")["emailConfirmed"]
    print("PASS: optional email verification on existing pilot account")
