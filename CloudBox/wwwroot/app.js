const $ = (s) => document.querySelector(s),
  root = $('#root'),
  modal = $('#modal')
const paths = {
  box: 'M12 2 22 7.5 12 13 2 7.5Z M2 7.5V17L12 22.5 22 17V7.5 M12 13V22 M7 5 17 10',
  files: 'M3 19V5Q3 4 4 4H9L12 7H20Q21 7 21 8V19Q21 20 20 20H4Q3 20 3 19Z',
  shared:
    'M15 20v-2a6 5 0 0 0-12 0v2 M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0M17 4q6 3 0 6M18 14q4 1 3 6',
  recent: 'M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0M12 6v6l4 2',
  star: 'm12 2 3 6 7 1-5 5 1 7-6-3-6 3 1-7-5-5 7-1Z',
  trash: 'M3 6H21M9 6V3H15V6M5 6L6 21H18L19 6M10 10V17M14 10V17',
  activity: 'M2 12h5l3-9 4 18 3-9h5',
  settings:
    'M3 7h3m5 0h10M3 17h10m5 0h3M11 7a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0M18 17a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0',
  admin: 'M12 2 21 6V11Q21 18 12 22Q3 18 3 11V6Z M8 12l3 3 5-6',
  upload: 'M12 16V3M7 8l5-5 5 5M3 15v6h18v-6',
  download: 'M12 3V16M7 11l5 5 5-5M3 17v4h18v-4',
  plus: 'M5 12h14M12 5v14',
  close: 'M6 6l12 12M6 18 18 6',
  more: 'M5 12h.2M12 12h.2M19 12h.2',
  list: 'M4 5h16M4 12h16M4 19h16',
  grid: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
  search: 'M18 10a8 8 0 1 1-16 0 8 8 0 1 1 16 0M16 16l6 6',
  file: 'M5 2h9l5 5v15H5zM14 2v6h5M9 12h6M9 16h4',
  panel: 'M2 4h20v16H2zM9 4v16',
  theme: 'M21 13A9 9 0 0 1 11 3a9 9 0 1 0 10 10Z',
  eye: 'M2 12Q12 -3 22 12Q12 27 2 12ZM15 12a3 3 0 1 1-6 0 3 3 0 1 1 6 0',
  logout: 'M10 3H4v18h6M10 12h12M17 7l5 5-5 5',
  drive: 'M3 14l3-10h12l3 10v6H3zM3 14h18M16 17h1',
  arrow: 'M4 12h16m-6-6 6 6-6 6',
}
const icon = (k) =>
  k
    ? `<svg aria-hidden="true" viewBox="0 0 24 24"><path d="${paths[k]}"/></svg>`
    : ''
const esc = (s) =>
  String(s ?? '')
    .replaceAll('&', '&amp;')
    .replaceAll('<', '&lt;')
    .replaceAll('>', '&gt;')
    .replaceAll('"', '&quot;')
const btn = (act, label, k = '', cls = '', id = '') =>
  `<button type="button" class="${cls}" data-act="${act}" data-id="${id}" title="${esc(label)}" aria-label="${esc(label)}">${icon(k)}${cls.includes('square') ? '' : esc(label)}</button>`
const brand = `<strong class="brand">${icon('box')}CloudBox</strong>`
const sections = {
  files: 'My files',
  shared: 'Shared with me',
  recent: 'Recent',
  star: 'Favorites',
  trash: 'Trash',
  activity: 'Activity',
  settings: 'Settings',
  admin: 'Administration',
}
let me,
  files = [],
  folders = [],
  page = 'files',
  parent = null,
  query = '',
  filter = '',
  sort = 'name',
  direction = 1
let selected = new Set(),
  grid = localStorage.view === 'grid',
  versionId = '',
  timer,
  remember = false,
  busy = false
const theme = () =>
  (document.documentElement.dataset.theme =
    localStorage.theme ||
    (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'))
theme()
matchMedia('(prefers-color-scheme: dark)').onchange = theme
function toast(message, undo = '') {
  clearTimeout(timer)
  const t = $('#toast')
  t.hidden = false
  t.innerHTML = esc(message) + (undo ? btn('undo', 'Undo', '', '', undo) : '')
  timer = setTimeout(() => (t.hidden = true), 5500)
}
function error(e) {
  const output = modal.open ? modal.querySelector('.error') : $('#gate .error')
  if (output) output.textContent = e.message
  else toast(e.message)
}
async function api(path, body) {
  const r = await fetch(
    '/api/' + path,
    body === undefined
      ? {}
      : {
          method: 'POST',
          headers: { 'X-CloudBox': '1', 'Content-Type': 'application/json' },
          body: JSON.stringify(body),
        },
  )
  const raw = await r.text()
  if (!r.ok) {
    if (r.status === 401 && me) {
      me = null
      location.reload()
    }
    throw Error(
      r.status === 401
        ? 'Check your credentials, email verification or sign-in code.'
        : raw.startsWith('"')
          ? JSON.parse(raw)
          : r.status === 403
            ? 'Access denied.'
            : 'Request failed. Please try again.',
    )
  }
  return raw ? JSON.parse(raw) : null
}
const field = (key, label, type = 'text', value = '', extra = '') =>
  `<label>${label}<span class="input"><input required type="${type}" name="${key}" value="${esc(value)}" ${extra}>${type === 'password' ? btn('show', 'Show password', 'eye', 'square ghost') : ''}</span></label>`
const password = (fresh = false, key = 'password') =>
  field(
    key,
    fresh ? 'New password' : 'Password',
    'password',
    '',
    fresh
      ? 'autocomplete="new-password" minlength="6"'
      : 'autocomplete="current-password"',
  )
const submit = (label) =>
  `<p class="error" role="alert"></p><button class="primary">${label}${icon('arrow')}</button>`
const authPages = {
  login: 'Welcome back',
  register: 'Create your account',
  forgot: 'Reset your password',
  resend: 'Verify your email',
  reset: 'Choose a password',
  code: 'Check your email',
  verify: 'Verify your email',
}
const authLink = (key, title) => `<a href="#${key}">${title}</a>`
let emailEnabled = false
function gate() {
  const key = location.hash.slice(1).split('?')[0] || 'login'
  const mode = emailEnabled && Object.hasOwn(authPages, key) ? key : 'login'
  const join = mode === 'register',
    login = mode === 'login',
    fresh = join || mode === 'reset'
  root.innerHTML = `<section id="gate"><div class="art">${brand}<div class="sculpture">${Array.from({ length: 15 }, (_, i) => `<i style="--n:${i}"></i>`).join('')}</div><small>CloudBox &nbsp; / &nbsp; Private file storage</small></div>
 <div class="entry">${btn('theme', 'Toggle theme', 'theme', 'square ghost corner')}
 <form data-form="${mode}">${brand}<h1>${authPages[mode]}</h1>
 <p>${login ? 'Sign in to your CloudBox workspace.' : join ? 'Get started with a private file library.' : mode === 'code' ? 'Enter the six-digit code we sent you.' : mode === 'verify' ? 'Confirm this address to activate your account.' : fresh ? 'Enter and confirm your new password.' : 'Enter your username or email to receive a link.'}</p>
 ${['code', 'verify', 'reset'].includes(mode) ? '' : field('name', join ? 'Username' : 'Username or email', 'text', '', 'autocomplete="username"')}
 ${join ? field('email', 'Email address', 'email', '', 'autocomplete="email"') : ''}
 ${login || fresh ? password(fresh) : ''}
 ${fresh ? '<meter max="5" value="0"></meter><small>6+ characters, upper and lowercase, number and symbol.</small>' + field('confirm', 'Confirm password', 'password', '', 'autocomplete="new-password"') : ''}
 ${login ? `<div class="row"><label class="inline"><input name="remember" type="checkbox"> Remember me</label>${emailEnabled ? authLink('forgot', 'Forgot password?') : ''}</div>` : ''}
 ${mode === 'code' ? field('token', 'Sign-in code', 'text', '', 'inputmode="numeric" pattern="[0-9]{6}" autocomplete="one-time-code"') : ''}
 ${submit({ login: 'Sign in', register: 'Create account', code: 'Sign in', verify: 'Verify email', reset: 'Save password' }[mode] || 'Send link')}
 <footer>${!emailEnabled ? 'Demo workspace · Sign in with a provided account.' : login ? 'New to CloudBox? ' + authLink('register', 'Create account') + '<br>' + authLink('resend', 'Resend verification email') : authLink('login', 'Back to sign in')}</footer></form></div></section>`
}
let registering = false
window.onhashchange = () => {
  if (registering) {
    history.replaceState(null, '', '#register')
    return
  }
  if (!me) gate()
}
function enter(mode, msg) {
  history.replaceState(null, '', '#' + mode)
  gate()
  if (msg) toast(msg)
}
const delay = (ms) => new Promise((resolve) => setTimeout(resolve, ms))
async function registerAccount(form, data) {
  if (registering) return
  registering = true
  const send = form.querySelector('.primary')
  send.disabled = true
  form.inert = true
  form.setAttribute('aria-busy', 'true')
  form.querySelector('.error').textContent = ''
  const status = document.createElement('div')
  status.className = 'sending'
  status.setAttribute('role', 'status')
  status.innerHTML = `<div class="delivery" aria-hidden="true"><i class="spinner"></i>
    <svg viewBox="0 0 120 62"><g class="letter"><rect x="7" y="12" width="32" height="22" rx="3"/><path d="m8 14 15 11 15-11"/></g>
    <path d="M66 43V26a13 13 0 0 1 13-13h20a13 13 0 0 1 13 13v17H66Zm13-30a13 13 0 0 1 13 13v17M72 27h14M89 43v14m6-14v14"/></svg></div>
    <strong>Sending verification email…</strong><small>Waiting for confirmation</small>`
  form.after(status)
  try {
    await api('register', data)
    status.classList.add('sent')
    status.querySelector('strong').textContent = 'Verification email sent'
    status.querySelector('small').textContent =
      'Check your inbox, then sign in.'
    await delay(1900)
    enter('login', 'Check your inbox to verify your email.')
  } finally {
    registering = false
    status.remove()
    form.inert = false
    form.removeAttribute('aria-busy')
    send.disabled = false
  }
}
async function authenticate(mode, data) {
  const params = new URLSearchParams(location.hash.split('?')[1])
  if (mode === 'verify' || mode === 'reset')
    Object.assign(data, {
      id: params.get('id'),
      email: params.get('email') || '',
      token: params.get('token'),
    })
  if (mode === 'login') remember = !!data.remember
  if (mode === 'login' || mode === 'code') {
    const r = await api(mode, { ...data, remember })
    if (r?.challenge) return enter('code')
    history.replaceState(null, '', '/')
    return start()
  }
  if (['forgot', 'resend'].includes(mode))
    await api('mail', { ...data, enabled: mode === 'forgot' })
  else await api(mode, data)
  enter(
    'login',
    mode === 'verify'
      ? 'Email verified. Sign in to continue.'
      : mode === 'reset'
        ? 'Password updated.'
        : 'Check your inbox for a link.',
  )
}
const size = (n) =>
  n >= 1e9
    ? (n / 1e9).toFixed(2) + ' GB'
    : n >= 1e6
      ? (n / 1e6).toFixed(1) + ' MB'
      : n >= 1000
        ? Math.ceil(n / 1000) + ' KB'
        : n + ' B'
const local = new Intl.DateTimeFormat(undefined, {
  dateStyle: 'medium',
  timeStyle: 'long',
})
function time(utc) {
  const d = new Date(utc),
    s = (Date.now() - d) / 1000
  const label =
    s < 60
      ? 'Just now'
      : s < 3600
        ? Math.floor(s / 60) + ' min ago'
        : s < 86400
          ? Math.floor(s / 3600) + ' hr ago'
          : s < 604800
            ? Math.floor(s / 86400) + 'd ago'
            : d.toLocaleDateString(undefined, {
                month: 'short',
                day: 'numeric',
                year: 'numeric',
              })
  return `<time tabindex="0" datetime="${utc}" title="${esc(local.format(d))}">${label}</time>`
}
setInterval(
  () =>
    document
      .querySelectorAll('time')
      .forEach((t) => (t.outerHTML = time(t.dateTime))),
  60000,
)
async function start() {
  emailEnabled = (await api('features')).emailEnabled
  try {
    me = await api('me')
  } catch {
    gate()
    return
  }
  if (/^#(verify|reset)\?/.test(location.hash)) {
    await api('logout', {})
    me = null
    gate()
    return
  }
  root.innerHTML = `<div id="desk"><aside>${brand}<nav>${Object.keys(sections)
    .filter((k) => k !== 'admin' || me.admin)
    .map(
      (k) =>
        (k === 'activity' ? '<hr>' : '') +
        btn('nav', sections[k], k, 'ghost', k),
    )
    .join('')}</nav>
 <div id="storage"></div><hr><div class="profile"><b>${esc(Array.from(me.display)[0].toUpperCase())}</b><strong>${esc(me.display)}</strong>${btn('logout', 'Sign out', 'logout', 'square ghost')}</div></aside>
 <section class="workspace"><header>${btn('panel', 'Toggle sidebar', 'panel', 'square ghost')}<label class="search">${icon('search')}<input id="search" placeholder="Search files…" type="search" aria-label="Search files"><kbd>⌘ K</kbd></label>${btn('theme', 'Toggle theme', 'theme', 'square ghost')}</header><article></article></section></div>`
  await refresh()
}
async function refresh() {
  $('article').innerHTML = '<div class="skeleton"></div>'
  ;[me, files, folders] = await Promise.all([
    api('me'),
    api('files'),
    api('folders'),
  ])
  $('#storage').innerHTML =
    `<strong>${icon('drive')} Storage</strong><progress value="${me.used}" max="${me.limits.quota}"></progress><small>${size(me.used)} of ${size(me.limits.quota)} used</small>`
  selected.clear()
  await render()
}
function parents(id) {
  const list = []
  while (id && list.length <= folders.length) {
    const f = folders.find((x) => x.id === id)
    if (!f) break
    list.unshift(f)
    id = f.parent
  }
  return list
}
const img = (f) => /\.(jpe?g|png)$/i.test(f.name)
const url = (f, n = f.versions[0].number) =>
  '/api/files/' + f.id + '/versions/' + n
const own = (f) => f.owner === me.name
function visible() {
  return files
    .filter((f) => {
      if (f.deleted) return !query && page === 'trash'
      if (query) return f.name.toLowerCase().includes(query.toLowerCase())
      return page === 'files'
        ? own(f) && f.folderId === parent
        : page === 'shared'
          ? !own(f) && f.folderId === parent
          : page === 'star'
            ? f.star
            : page === 'recent'
    })
    .filter((f) => !filter || (filter === 'images') === img(f))
    .sort((a, b) => {
      const key = (f) =>
        sort === 'name'
          ? f.name
          : sort === 'size'
            ? f.versions[0].bytes
            : f.deleted || f.versions[0].created
      return (
        direction *
        String(key(a)).localeCompare(String(key(b)), undefined, {
          numeric: true,
        })
      )
    })
}
function tile(f) {
  const v = f.versions[0]
  return `<div class="tile" data-file="${f.id}">
 <input type="checkbox" aria-label="Select ${esc(f.name)}" value="${f.id}" ${selected.has(f.id) ? 'checked' : ''}>
 <button class="filename ghost" data-act="${f.deleted ? 'menu' : 'preview'}" data-id="${f.id}">${img(f) && !f.deleted ? `<img loading="lazy" alt="" src="${url(f)}?preview">` : icon('file')}<span>${esc(f.name)}${!own(f) ? '<small>By ' + esc(f.owner) + '</small>' : accessRows(f).length ? '<small>Shared</small>' : ''}</span></button>
 ${time(f.deleted || v.created)}<small>${size(v.bytes)}</small>
 ${f.deleted ? '<span></span>' : btn('star', f.star ? 'Remove favorite' : 'Add favorite', 'star', 'square ghost ' + (f.star ? 'filled' : ''), f.id)}
 ${btn('menu', 'File actions', 'more', 'square ghost', f.id)}</div>`
}
function events(rows) {
  return (
    rows
      .map(
        (e) =>
          `<div class="line"><strong>${esc(e.actor)}</strong><span>${esc(e.operation)} · ${esc(e.result)}</span>${time(e.utc)}</div>`,
      )
      .join('') || '<p>No activity yet.</p>'
  )
}
async function render() {
  document
    .querySelectorAll('nav button')
    .forEach((b) =>
      b.classList.toggle('active', b.dataset.id === page && !query),
    )
  const area = $('article')
  const title = query ? 'Search results' : sections[page]
  if (!query && ['settings', 'activity', 'admin'].includes(page)) {
    area.innerHTML = '<h1>' + title + '</h1><section id="content"></section>'
    const content = $('#content')
    if (page === 'activity') content.innerHTML = events(await api('log'))
    if (page === 'admin') {
      const a = await api('admin')
      content.innerHTML =
        `<h2>${a.users.length} accounts · ${a.files} files · ${size(a.users.reduce((n, u) => n + u.bytes, 0))}</h2>` +
        a.users
          .map(
            (u) =>
              `<div class="line"><strong>${esc(u.userName)}</strong><span>${u.emailConfirmed ? 'Verified' : 'Unverified'} · ${size(u.bytes)}</span>${u.userName === me.name ? 'You' : btn(new Date(u.lockoutEnd) > new Date() ? 'unblock' : 'block', new Date(u.lockoutEnd) > new Date() ? 'Unblock' : 'Block', '', '', u.id)}</div>`,
          )
          .join('') +
        '<h2>System activity</h2>' +
        events(a.events)
    }
    if (page === 'settings')
      content.innerHTML = `<h2>Account</h2><p>${esc(me.name)} · ${esc(me.email || 'No email address')} · ${me.emailConfirmed ? 'Verified' : 'Unverified'}</p>
  <div class="tools">${btn('profile', 'Edit profile')}${!emailEnabled ? '' : me.emailConfirmed ? btn('2fa', me.twoFactorEnabled ? 'Disable email 2FA' : 'Enable email 2FA') : btn('email', 'Verify email')}${btn('password', 'Change password')}</div>
  <h2>Appearance</h2>${['system', 'light', 'dark'].map((t) => btn('appearance', t, '', (localStorage.theme || 'system') === t ? 'active' : '', t)).join(' ')}
  <h2>Local time</h2><p>${local.resolvedOptions().timeZone} · ${local.format(new Date())}</p>`
    return
  }
  const list = visible()
  const sub = query
    ? []
    : ['files', 'shared'].includes(page)
      ? folders.filter(
          (f) => own(f) === (page === 'files') && f.parent === parent,
        )
      : []
  const here = page === 'files' && !query
  const crumbs =
    (here || (page === 'shared' && !query)) && parent
      ? btn('open', title, '', 'ghost') +
        parents(parent)
          .map((f) => ' / ' + btn('open', f.name, '', 'ghost', f.id))
          .join('')
      : title
  area.innerHTML = `<div class="row heading"><h1>${crumbs}</h1><div class="tools">${here ? btn('folder', 'New folder', 'plus') + btn('upload', 'Upload', 'upload', 'primary') : page === 'trash' && !query && list.length ? btn('empty', 'Empty trash') : ''}</div></div>
 ${page === 'trash' && !query ? '<p>Files are permanently deleted after 30 days.</p>' : ''}
 <div class="row toolbar"><div class="tools">${['', 'docs', 'images'].map((k, i) => btn('filter', ['All files', 'Documents', 'Images'][i], '', 'ghost ' + (filter === k ? 'active' : ''), k)).join('')}</div>
 <div class="tools"><select id="sort" aria-label="Sort files">${[
   ['name', 'Name'],
   ['date', 'Date'],
   ['size', 'Size'],
 ]
   .map(
     ([k, l]) =>
       `<option value="${k}" ${sort === k ? 'selected' : ''}>${l}</option>`,
   )
   .join(
     '',
   )}</select>${btn('order', direction === 1 ? '↑' : '↓')}${btn('list', 'List', 'list', 'square ghost ' + (!grid ? 'active' : ''))}${btn('grid', 'Grid', 'grid', 'square ghost ' + (grid ? 'active' : ''))}</div></div>
 ${sub.length ? '<div class="folders">' + sub.map((f) => `<div>${btn('open', f.name, 'files', 'ghost', f.id)}${own(f) ? btn('share', 'Share folder', 'shared', 'square ghost', f.id) + btn('editfolder', 'Edit folder', 'more', 'square ghost', f.id) : '<small>' + (f.canUpdate ? 'Editor' : 'Viewer') + '</small>'}</div>`).join('') + '</div>' : ''}
 <div id="selection"></div>
 ${list.length ? `<div class="table ${grid ? 'grid' : ''}"><div class="columns"><input type="checkbox" id="all" aria-label="Select all"><span>Name</span><span>${page === 'trash' ? 'Deleted' : 'Modified'}</span><span>Size</span></div>${list.map(tile).join('')}</div>` : sub.length ? '' : `<div class="empty">${icon(here ? 'upload' : query ? 'search' : page)}<h2>${query || filter ? 'No matching files' : here ? 'Drop your first file here' : page === 'trash' ? 'Trash is empty' : 'No files yet'}</h2>${here && !filter ? `<p>PDF, DOCX, JPG or PNG · Up to ${size(me.limits.file)} each</p>${btn('upload', 'Choose files', 'plus')}` : ''}</div>`}
 ${list.length && here ? '<p class="hint">Drop files anywhere to upload</p>' : ''}`
  selection()
}
function selection() {
  const rows = files.filter((f) => selected.has(f.id))
  if ($('#all'))
    $('#all').checked = rows.length > 0 && rows.length === visible().length
  $('#selection').innerHTML = rows.length
    ? `<div class="tools batch">${rows.length} selected ${rows.every(own) ? (rows[0].deleted ? btn('restore', 'Restore') : btn('move', 'Move') + btn('trash', 'Trash')) : btn('favorites', 'Add to favorites')}${btn('clear', 'Clear selection', 'close', 'square ghost')}</div>`
    : ''
}
function dialog(title, body, mode, id = '', save = 'Save') {
  modal.innerHTML =
    `<div class="row"><h2>${esc(title)}</h2>${btn('close', 'Close', 'close', 'square ghost')}</div>` +
    (mode
      ? `<form data-form="${mode}" data-id="${id}">${body}${submit(save)}</form>`
      : body + '<p class="error"></p>')
  if (!modal.open) modal.showModal()
}
const destination = (current, skip) =>
  `<label>Location<select name="parent"><option value="">My files</option>${folders
    .filter((f) => own(f) && !parents(f.id).some((p) => p.id === skip))
    .map(
      (f) =>
        `<option value="${f.id}" ${current === f.id ? 'selected' : ''}>${esc(
          parents(f.id)
            .map((p) => p.name)
            .join(' / '),
        )}</option>`,
    )
    .join('')}</select></label>`
function resource(id) {
  return files.find((x) => x.id === id) || folders.find((x) => x.id === id)
}
function accessRows(item) {
  const people = new Map()
  for (const source of [
    item,
    ...parents(item.versions ? item.folderId : item.parent),
  ]) {
    for (const grant of source.grants) {
      const row = people.get(grant.user) || { user: grant.user, inherited: [] }
      row.editor ||= grant.canUpdate
      if (source === item) row.direct = grant
      else
        row.inherited.push(
          source.name + ' (' + (grant.canUpdate ? 'Editor' : 'Viewer') + ')',
        )
      people.set(grant.user, row)
    }
  }
  return [...people.values()]
}
function accessWindow(id, message = '') {
  const item = resource(id)
  const rows = accessRows(item)
  const list = rows
    .map((row, i) => {
      const sources = row.inherited.map((name) => 'Via ' + esc(name))
      if (row.direct)
        sources.unshift(
          'Direct access (' +
            (row.direct.canUpdate ? 'Editor' : 'Viewer') +
            ')',
        )
      const source = sources.join('<br>')
      const role = row.editor ? 'Editor' : 'Viewer'
      const key = id + ':' + i
      return `<div class="person"><div><strong>${esc(row.user)}</strong><small>${source}</small></div>
      <span>${role}</span>${row.direct ? btn('editgrant', 'Edit access', 'settings', 'square ghost', key) : ''}</div>`
    })
    .join('')
  dialog(
    'Share ' + item.name,
    `<div class="accessSummary">${item.versions ? 'Editors can upload new versions.' : 'Applies to current and future files in all subfolders. Editors can upload new versions.'}</div>
    ${field('name', 'Username or email')}<label>Access<select name="role"><option value="read">Viewer</option><option value="update">Editor</option></select></label>
    <div><strong>People with access (${rows.length + 1})</strong><div class="person"><b>${esc(me.name)} (you)</b><span>Owner</span></div>${list}</div>
    ${message ? '<small role="status">' + esc(message) + '</small>' : ''}`,
    'share',
    id,
    'Grant or update access',
  )
}
function menu(f) {
  const b = (a, l, k) => btn(a, l, k, 'ghost', f.id)
  dialog(
    f.name,
    '<div class="actions">' +
      (f.deleted
        ? b('restore', 'Restore', 'recent') +
          b('purge', 'Delete permanently', 'trash')
        : b('preview', 'Preview', 'eye') +
          `<a href="${url(f)}">${icon('download')}Download</a>` +
          b('versions', 'Version history', 'recent') +
          (f.canUpdate ? b('upload', 'Upload new version', 'upload') : '') +
          (own(f)
            ? b('share', 'Share', 'shared') +
              b('rename', 'Rename', 'file') +
              b('move', 'Move', 'files') +
              b('trash', 'Move to trash', 'trash')
            : '')) +
      '</div>',
  )
}
async function change(action, id, extra = {}) {
  const ids = id ? id.split(',') : [...selected]
  for (const key of ids) await api('change', { action, id: key, ...extra })
  modal.close()
  await refresh()
  toast(
    action === 'trash' ? 'Moved to trash' : 'Changes saved',
    action === 'trash' ? ids.join(',') : '',
  )
}
async function action(a, id, b) {
  const f = files.find((x) => x.id === id)
  switch (a) {
    case 'close':
      return modal.close()
    case 'theme':
      localStorage.theme =
        document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark'
      theme()
      if (me && page === 'settings') await render()
      return
    case 'appearance':
      if (id === 'system') delete localStorage.theme
      else localStorage.theme = id
      theme()
      return render()
    case 'show': {
      const input = b.previousElementSibling
      input.type = input.type === 'password' ? 'text' : 'password'
      b.title = b.ariaLabel =
        input.type === 'text' ? 'Hide password' : 'Show password'
      return
    }
    case 'logout':
      await api('logout', {})
      location.assign('/')
      return
    case 'panel':
      return $('#desk').classList.toggle('collapsed')
    case 'nav':
    case 'open':
      page = a === 'open' ? page : id
      parent = a === 'open' ? id || null : null
      query = filter = $('#search').value = ''
      sort = page === 'recent' || page === 'trash' ? 'date' : 'name'
      direction = sort === 'date' ? -1 : 1
      if (innerWidth <= 760) $('#desk').classList.remove('collapsed')
      selected.clear()
      return refresh()
    case 'list':
    case 'grid':
      grid = a === 'grid'
      localStorage.view = a
      return render()
    case 'order':
      direction *= -1
      return render()
    case 'filter':
      filter = id
      selected.clear()
      return render()
    case 'clear':
      selected.clear()
      return render()
    case 'favorites':
      for (const row of files.filter((x) => selected.has(x.id) && !x.star))
        await api('change', { id: row.id, action: 'star' })
      return refresh()
    case 'upload':
      versionId = id
      $('#picker').multiple = !id
      $('#picker').click()
      return
    case 'menu':
      return menu(f)
    case 'preview':
      dialog(
        f.name,
        (img(f)
          ? `<img class="preview" alt="" src="${url(f)}?preview">`
          : /\.pdf$/i.test(f.name)
            ? `<iframe title="Document preview" src="${url(f)}?preview"></iframe>`
            : '<p>Download this document to open it.</p>') +
          `<a class="download" href="${url(f)}">Download ${size(f.versions[0].bytes)}</a>`,
      )
      modal.classList.add('wide')
      return
    case 'versions':
      return dialog(
        'Version history',
        f.versions
          .map(
            (v, i) =>
              `<div class="line"><a href="${url(f, v.number)}">v${v.number} · ${size(v.bytes)}</a>${time(v.created)}${i && own(f) ? btn('version', 'Restore', '', '', id + ':' + v.number) : i ? '' : 'Current'}</div>`,
          )
          .join(''),
      )
    case 'version': {
      const [key, v] = id.split(':')
      return change(a, key, { version: Number(v) })
    }
    case 'share':
      return accessWindow(id)
    case 'editgrant': {
      const [key, n] = id.split(':')
      const row = accessRows(resource(key))[n]
      dialog(
        'Direct access for ' + row.user,
        '<p>' +
          esc(resource(key).name) +
          '</p><input type="hidden" name="name" value="' +
          esc(row.user) +
          '"><label>Direct role<select name="role"><option value="read">Viewer</option><option value="update">Editor</option><option value="remove">Remove direct access</option></select></label>' +
          (row.inherited.length
            ? '<small>Folder permissions still apply. Change them on the parent folder.</small>'
            : '') +
          btn('share', 'Back to people', '', '', key),
        'share',
        key,
        'Save changes',
      )
      modal.querySelector('select').value = row.direct.canUpdate
        ? 'update'
        : 'read'
      return
    }
    case 'folder':
    case 'editfolder': {
      const folder = folders.find((x) => x.id === id)
      return dialog(
        folder ? 'Edit folder' : 'New folder',
        field('name', 'Folder name', 'text', folder?.name) +
          destination(folder ? folder.parent : parent, id) +
          (folder
            ? btn('deletefolder', 'Delete empty folder', 'trash', '', id)
            : ''),
        'folder',
        id,
      )
    }
    case 'deletefolder':
      await api('folder', { id, action: 'delete' })
      break
    case 'rename':
      return dialog(
        'Rename file',
        field('name', 'File name', 'text', f.name),
        'rename',
        id,
      )
    case 'move':
      return dialog('Move to', destination(f?.folderId), 'move', id)
    case 'empty':
    case 'purge':
      return dialog(
        'Delete permanently?',
        '<p>This action cannot be undone.</p>',
        'purge',
        id ||
          files
            .filter((x) => x.deleted)
            .map((x) => x.id)
            .join(','),
        'Delete permanently',
      )
    case 'undo':
      $('#toast').hidden = true
      return change('restore', id)
    case 'star':
    case 'trash':
    case 'restore':
      return change(a, id)
    case 'block':
    case 'unblock':
      await api('admin', { id, enabled: a === 'block' })
      break
    case 'profile':
      return dialog(
        'Edit profile',
        field('name', 'Display name', 'text', me.display, 'maxlength="60"') +
          '<small>Your avatar uses the first letter. Your username stays the same.</small>',
        'profile',
      )
    case 'password':
    case '2fa':
    case 'email':
      return dialog(
        b.title,
        password() +
          (a === 'password'
            ? password(true, 'token')
            : a === 'email'
              ? field('email', 'Email address', 'email', me.email)
              : ''),
        'settings',
        a,
      )
  }
  modal.close()
  await refresh()
  toast('Changes saved')
}
modal.onclose = () => modal.classList.remove('wide')
let pendingSection
async function run(fn) {
  if (busy) return
  busy = true
  try {
    await fn()
  } catch (e) {
    error(e)
  } finally {
    busy = false
    if (pendingSection && me && !modal.open) {
      const section = pendingSection
      pendingSection = null
      run(() => action('nav', section))
    }
  }
}
document.onclick = (e) => {
  const stamp = e.target.closest('time')
  if (stamp) {
    if (modal.open) stamp.textContent = stamp.title
    else toast(stamp.title)
    return
  }
  const b = e.target.closest('[data-act]')
  if (b && b.dataset.act === 'nav' && busy) {
    pendingSection = b.dataset.id
    return
  }
  if (b) run(() => action(b.dataset.act, b.dataset.id, b))
  else if (innerWidth <= 760 && e.target.closest('.workspace'))
    $('#desk').classList.remove('collapsed')
}
document.oncontextmenu = (e) => {
  const row = e.target.closest('[data-file]')
  if (row && !busy) {
    e.preventDefault()
    menu(files.find((f) => f.id === row.dataset.file))
  }
}
document.onsubmit = (e) => {
  e.preventDefault()
  const form = e.target,
    { form: mode, id } = form.dataset
  const data = Object.fromEntries(new FormData(form))
  run(async () => {
    if (data.confirm && data.confirm !== data.password)
      throw Error('Passwords do not match.')
    if (!me && mode === 'register') return registerAccount(form, data)
    if (!me) return authenticate(mode, data)
    if (mode === 'profile') {
      await api('profile', data)
      modal.close()
      return start()
    }
    if (mode === 'share') {
      const send = form.querySelector('.primary')
      send.disabled = true
      try {
        await api('files/' + id + '/access', data)
        await refresh()
        accessWindow(
          id,
          data.role === 'remove' ? 'Direct access removed.' : 'Access updated.',
        )
      } finally {
        send.disabled = false
      }
      return
    } else if (mode === 'settings')
      await api(mode, { ...data, name: id, enabled: !me.twoFactorEnabled })
    else if (mode === 'folder')
      await api(mode, {
        ...data,
        action: 'save',
        id: id || null,
        parent: data.parent || null,
      })
    else return change(mode, id, { ...data, parent: data.parent || null })
    modal.close()
    await refresh()
    toast(
      id === 'email'
        ? 'Check your inbox for a verification link.'
        : 'Changes saved',
    )
  })
}
document.oninput = (e) => {
  const el = e.target
  if (el.id === 'search') {
    query = el.value.trim()
    filter = ''
    selected.clear()
    render().catch(error)
  }
  if (el.name === 'password' && $('meter'))
    $('meter').value = [/.{6}/, /[A-Z]/, /[a-z]/, /[0-9]/, /[^a-z0-9]/i].filter(
      (r) => r.test(el.value),
    ).length
}
document.onchange = (e) => {
  const el = e.target
  if (el.id === 'sort') {
    sort = el.value
    direction = sort === 'name' ? 1 : -1
    render()
  }
  if (el.id === 'all') {
    selected = new Set(el.checked ? visible().map((f) => f.id) : [])
    render()
  }
  if (el.closest('.tile')) {
    if (el.checked) selected.add(el.value)
    else selected.delete(el.value)
    selection()
  }
}
document.onkeydown = (e) => {
  if (
    me &&
    !modal.open &&
    (e.metaKey || e.ctrlKey) &&
    e.key.toLowerCase() === 'k'
  ) {
    e.preventDefault()
    $('#search').focus()
  }
  if (e.key === 'Escape') $('#desk')?.classList.remove('collapsed')
}
function upload(items, id) {
  run(async () => {
    dialog(
      'Uploading',
      '<div class="transfer">' +
        icon('upload') +
        '<strong id="uploadName"></strong></div><progress id="progress" max="1" value="0" aria-label="Upload progress"></progress><p id="uploadStage" role="status"></p>',
    )
    const errors = []
    modal.oncancel = (e) => e.preventDefault()
    modal.querySelector('[data-act=close]').disabled = true
    const stage = $('#uploadStage'),
      bar = $('#progress')
    for (const [index, file] of items.entries()) {
      bar.value = 0
      const step = `File ${index + 1} of ${items.length}`
      stage.textContent = step + ' · Starting…'
      $('#uploadName').textContent = file.name
      const body = new FormData()
      body.append('file', file)
      const suffix = id
        ? '/' + id + '/versions'
        : page === 'files' && parent
          ? '?folder=' + parent
          : ''
      const ok = await new Promise((resolve) => {
        const xhr = new XMLHttpRequest()
        xhr.open('POST', '/api/files' + suffix)
        xhr.setRequestHeader('X-CloudBox', '1')
        xhr.upload.onprogress = (e) => {
          if (!e.lengthComputable) return
          bar.value = e.loaded / e.total
          stage.textContent = step + ' · ' + Math.floor(bar.value * 100) + '%'
        }
        xhr.timeout = 180000
        xhr.upload.onload = () => {
          bar.value = 1
          stage.textContent = step + ' · Saving to your library…'
        }
        xhr.onloadend = () => resolve(xhr.status === 200)
        xhr.send(body)
      })
      if (!ok) errors.push(file.name)
    }
    modal.oncancel = null
    if (!errors.length) {
      stage.textContent = 'Upload complete'
      modal.querySelector('.transfer').classList.add('done')
      await delay(600)
    }
    modal.close()
    await refresh()
    if (errors.length)
      dialog(
        'Upload failed',
        '<p>' +
          esc(errors.join(', ')) +
          '</p><p>Check file type, quota and upload limit (' +
          size(me.limits.file) +
          '). Versions must keep the original extension.</p>',
      )
    else toast('Upload complete')
  })
}
$('#picker').onchange = (e) => {
  const items = [...e.target.files]
  e.target.value = ''
  upload(items, versionId)
}
document.ondragover = (e) => {
  e.preventDefault()
  if (me && !modal.open && page === 'files' && !query)
    root.classList.add('drop')
}
document.ondragleave = (e) => {
  if (!e.relatedTarget) root.classList.remove('drop')
}
document.ondrop = (e) => {
  e.preventDefault()
  root.classList.remove('drop')
  if (
    me &&
    !modal.open &&
    page === 'files' &&
    !query &&
    e.dataTransfer.files.length
  )
    upload([...e.dataTransfer.files], '')
}
start().catch(error)
