"""Run against the local HTTPS pilot, with the certificate pinned as a trust root."""
import http.cookiejar
import json
import os
import pathlib
import ssl
import urllib.error
import urllib.request
import uuid

root = pathlib.Path(os.getenv("DataDirectory", "CloudBox/App_Data"))
base = "https://localhost:7443/api/"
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


new_user = session()
credentials = {"name": "test-" + uuid.uuid4().hex, "password": uuid.uuid4().hex + "Az1!"}
request(new_user, "register", {**credentials, "password": "short"}, status=400)
request(new_user, "register", credentials, status=204)
assert request(new_user, "me")["name"] == credentials["name"]
request(new_user, "logout", {}, 204)
request(new_user, "register", credentials, status=400)
request(new_user, "login", credentials)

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
