const el = id => document.getElementById(id);
const node = (tag, text) => Object.assign(document.createElement(tag), {textContent:text});
let account;
const localTime = new Intl.DateTimeFormat(undefined, {
  year: "numeric", month: "short", day: "numeric", hour: "2-digit",
  minute: "2-digit", second: "2-digit", timeZoneName: "short"
});
function timestamp(utc) {
  const time = node("time", localTime.format(new Date(utc)));
  time.dateTime = utc;
  return time;
}
function authScreen() {
  const registering = location.hash === "#register";
  el("signin").hidden = registering;
  el("signup").hidden = !registering;
  el("status").textContent = "";
  el("login").reset();
  el("register").reset();
}
window.addEventListener("hashchange", authScreen);
async function api(path, body) {
  const options = {headers: {"X-CloudBox":"1"}};
  if (body !== undefined) {
    options.method = "POST";
    if (body instanceof FormData) options.body = body;
    else { options.headers["Content-Type"]="application/json"; options.body=JSON.stringify(body); }
  }
  const response = await fetch("/api/"+path, options);
  if (!response.ok) {
    if (response.status === 400) {
      const message = await response.json().catch(() => null);
      if (typeof message === "string") throw Error(message);
    }
    const message = {401:"Please check your account name and password.",403:"You do not have permission for this action.",409:"Version conflict. Refresh and retry."};
    throw Error(message[response.status] || "Request failed. Please try again.");
  }
  return response.status === 204 ? null : response.text().then(text => text ? JSON.parse(text) : null);
}
function run(action) {
  return async event => {
    event?.preventDefault();
    try { el("status").textContent=""; await action(); }
    catch (error) { el("status").textContent=error.message; }
  };
}
function signedIn(name) {
  account=name;
  if (!name) authScreen();
  el("gate").hidden=!!name; el("desk").hidden=!name; el("session").hidden=!name;
  el("account").textContent=name || "";
}
function formFor(parent, fields, caption, submit) {
  const form=node("form","");
  for (const [label,control] of fields) {
    const wrap=node("label",label); wrap.append(control); form.append(wrap);
  }
  form.append(node("button",caption)); form.onsubmit=run(submit); parent.append(form);
}
async function library() {
  const files=await api("files");
  const list=el("library"); list.replaceChildren();
  el("count").textContent = files.length;
  if (!files.length) list.append(node("p","Your library is empty. Upload your first file."));
  for (const f of files) {
    const card=node("article",""), path="files/"+f.id;
    card.append(node("h3",f.name),node("small","Owner · "+f.owner));
    const details=node("details",""); details.append(node("summary","Version history ("+f.versions.length+")"));
    for (const v of f.versions) {
      const row=node("p",""); const link=node("a","Download v"+v.number);
      link.href="/api/"+path+"/versions/"+v.number;
      row.append(link,document.createTextNode(" · "+v.bytes+" bytes · "),timestamp(v.created)); details.append(row);
    }
    card.append(details);
    if(f.canUpdate) {
      const input=document.createElement("input"); input.type="file"; input.required=true;
      formFor(details,[["Replacement file",input]],"Add version",async()=>{
        const data=new FormData(); data.set("file",input.files[0]); await api(path+"/versions",data); await library();
      });
    }
    if(f.owner===account) {
      const name=document.createElement("input"); name.required=true;
      const role=document.createElement("select");
      for(const value of ["read","update","remove"]) role.add(new Option(value,value));
      formFor(details,[["Account name",name],["Access",role]],"Save access",async()=>{
        await api(path+"/access",{name:name.value,role:role.value}); el("status").textContent="Access saved.";
      });
    }
    list.append(card);
  }
}
async function logs(){
  const rows=await api("log");
  el("events").replaceChildren(...rows.map(event => {
    const row = node("li", "");
    const details = [event.actor, event.operation, event.result, event.documentId, event.version && "v"+event.version];
    row.append(timestamp(event.utc), " · " + details.filter(Boolean).join(" · "));
    return row;
  }));
}
async function enterWorkspace() {
  signedIn((await api("me")).name);
  await library();
}
el("login").onsubmit = run(async () => {
  await api("login", Object.fromEntries(new FormData(el("login"))));
  el("login").reset();
  await enterWorkspace();
});
el("register").onsubmit = run(async () => {
  const form = el("register");
  const {name, password, confirm} = Object.fromEntries(new FormData(form));
  if (password !== confirm) throw Error("The passwords do not match.");
  await api("register", {name, password});
  form.reset();
  history.replaceState(null, "", location.pathname + location.search);
  await enterWorkspace();
});
el("logout").onclick=run(async()=>{ await api("logout",{}); signedIn(null); el("library").replaceChildren(); el("events").replaceChildren(); el("audit").open=false; });
el("upload").onsubmit=run(async()=>{await api("files",new FormData(el("upload"))); el("upload").reset(); await library();});
el("audit").ontoggle=()=>{if(el("audit").open) run(logs)();};
el("refresh").onclick=run(logs);
(async()=>{try{signedIn((await api("me")).name);await library();}catch{signedIn(null);}})();
