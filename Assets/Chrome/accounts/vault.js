'use strict';
const $ = id => document.getElementById(id);
const native = location.protocol === 'file:' ? window.luxiHost : location.origin === 'https://accounts.luxi.invalid' && window.chrome?.webview;
const pending = new Map();
let seq = 0;
if (native) native.addEventListener('message', ({data}) => {
  const job = pending.get(data.id);
  if (data.type==='theme') { document.documentElement.classList.toggle('light',data.light); return; }
  if (data.type==='login') { offerLogin(); return; }
  pending.delete(data.id);
  if (job) data.failed ? job.reject(new Error()) : job.resolve(data.value);
});
async function device(op, value, previous) {
  if (native) return new Promise((resolve,reject) => {
    pending.set(++seq,{resolve,reject});
    native.postMessage({op,id:seq,value,previous});
  });
  throw new Error();
}

const enc = new TextEncoder();
const random = n => crypto.getRandomValues(new Uint8Array(n));
function base64(bytes) {
  let s = '';
  for (let i=0; i<bytes.length; i+=16384) s += String.fromCharCode(...bytes.subarray(i,i+16384));
  return btoa(s);
}
const bytes = s => Uint8Array.from(atob(s), c => c.charCodeAt(0));
async function seal(key, data, context) {
  const iv = random(12);
  const ciphertext = await crypto.subtle.encrypt({name:'AES-GCM',iv,additionalData:enc.encode(context)},key,enc.encode(JSON.stringify(data)));
  return JSON.stringify({version:2,iv:base64(iv),body:base64(new Uint8Array(ciphertext))});
}
async function unseal(key, box, context) {
  if (box.version !== 2 || bytes(box.iv).length !== 12) throw new Error();
  const raw = await crypto.subtle.decrypt({name:'AES-GCM',iv:bytes(box.iv),additionalData:enc.encode(context)},key,bytes(box.body));
  return JSON.parse(new TextDecoder().decode(raw));
}

let session, localKey, savedSession=null, revision, entries=[], historyItems=[], bookmarks=[], busy=false, revealTimer, creating=true;
const endpoint='/rest/v1/luxi_backups';
const context=()=> 'Luxi.account.v2:'+session.uid;
const text = (tag, value) => { const el=document.createElement(tag); el.textContent=value; return el; };
const button = (label, fn) => { const el=text('button',label); el.type='button'; el.onclick=fn; return el; };
let statusTimer;
function status(message) {
  $('status').textContent=message;
  clearTimeout(statusTimer);
  statusTimer=setTimeout(()=>$('status').textContent='',7500);
}
async function run(fn) {
  if (busy) return;
  busy=true;
  const area=$('home').hidden ? $('gate') : $('home');
  area.inert=true;
  try { await fn(); }
  catch(err) {
    if(err.code===413) status('Account exceeds 4 MB. Try fewer history items.');
    else if(err.code===409) status('Changed elsewhere. Sync now before editing again.');
    else if(err.code===429) status('Too many attempts. Try again later.');
    else if(err.code===401) { await signOut(false); status('Please sign in again.'); }
    else if(err.name==='OperationError') status('Could not decrypt account data. Nothing was overwritten.');
    else status('Could not sync. Check your connection and try again.');
  }
  finally { busy=false; area.inert=false; }
}
function confirmAction(title, detail) {
  $('question').textContent=title;
  $('detail').textContent=detail;
  const dialog=$('ask');
  dialog.returnValue='no';
  dialog.showModal();
  return new Promise(resolve=>dialog.onclose=()=>resolve(dialog.returnValue==='yes'));
}

class ServiceError extends Error { constructor(code) { super(); this.code=code; } }
async function request(path, method='GET', body, authenticated=true) {
  const headers={apikey:project.key,'Content-Type':'application/json'};
  if (authenticated) headers.Authorization='Bearer '+session.token;
  if (path.startsWith('/rest/')) headers.Prefer='return=representation';
  const response=await fetch(project.url+path,{method,headers,body:body?JSON.stringify(body):undefined,
    cache:'no-store',credentials:'omit',redirect:'error',signal:AbortSignal.timeout(20000)});
  if (!response.ok) throw new ServiceError(response.status);
  const raw=await response.text();
  return raw?JSON.parse(raw):null;
}

document.addEventListener('invalid',event=>{
  event.preventDefault();
  const field=event.target;
  if (field.form?.querySelector(':invalid')!==field) return;
  const error=field.validity.valueMissing?'Please fill in this field.':
    field.validity.typeMismatch?'Enter a valid email address.':
    field.validity.tooShort?'Use at least '+field.minLength+' characters.':'Check this field.';
  document.querySelectorAll('.field-error').forEach(el=>el.remove());
  const hint=text('span',error);
  hint.className='field-error';
  hint.role='alert';
  field.after(hint);
  field.focus();
  field.oninput=()=>hint.remove();
},true);
function setMode(create) {
  creating=create;
  $('heading').textContent=create?'Create your account':'Welcome back';
  $('submit').textContent=create?'Create account':'Sign in';
  $('switch').textContent=create?'Already have an account? Sign in':'New to Luxi? Create account';
  $('auth').autocomplete=create?'new-password':'current-password';
}
$('switch').onclick=()=>setMode(!creating);
$('rememberBox').hidden=!native;
setMode(!!native);

async function remember(value) {
  if(!native) return;
  const next=value?JSON.stringify(value):'';
  await device('write',next,savedSession);
  savedSession=next;
}
function accept(result,email,key,keep) {
  session={uid:result.user.id,email,token:result.access_token,refresh:result.refresh_token,
    expires:Date.now()+result.expires_in*1000,keep,key};
}
async function cacheSession() {
  if (session.keep) await remember({email:session.email,uid:session.uid,refresh:session.refresh,key:session.key});
}
async function renew(previous) {
  const result=await request('/auth/v1/token?grant_type=refresh_token','POST',{refresh_token:previous.refresh},false);
  if(result.user.id!==previous.uid) throw new Error();
  accept(result,previous.email,previous.key,previous.keep);
  await cacheSession();
}
async function signOut(revoke=true) {
  if(revoke && session) {
    try { await request('/auth/v1/logout?scope=local','POST'); } catch { /* clear local state even when offline */ }
  }
  session=localKey=revision=null;
  $('deviceList').replaceChildren();
  entries=[];historyItems=[];bookmarks=[];
  $('home').hidden=$('logout').hidden=true;
  $('gate').hidden=false;
  $('login').reset();
  $('editor').reset();
  $('filter').value=$('find').value=$('who').textContent='';
  render();
  renderLibrary();
  setMode(false);
  if(savedSession) await remember(null);
}
$('logout').onclick=()=>run(()=>signOut());
async function enter() {
  localKey=await crypto.subtle.importKey('raw',bytes(session.key),'AES-GCM',false,['encrypt','decrypt']);
  await sync();
  await cacheSession();
  $('who').textContent=session.email;
  $('gate').hidden=true;
  $('home').hidden=$('logout').hidden=false;
  $('windowsActions').hidden=!native;
  tab('vault');
  status('Signed in · Passwords synced');
  await offerLogin();
}
$('login').onsubmit=e=>{
  e.preventDefault();
  run(async()=>{
    const email=$('email').value.trim().toLowerCase(), password=$('auth').value;
    $('auth').value='';
    status(creating?'Creating account…':'Signing in…');
    // Email is a login identifier, never a claim of verified ownership.
    const hash=new Uint8Array(await crypto.subtle.digest('SHA-256',enc.encode('Luxi/email/v2/'+email)));
    const handle='e_'+Array.from(hash.slice(0,14),n=>n.toString(16).padStart(2,'0')).join('');
    const material=await crypto.subtle.importKey('raw',enc.encode(password),'PBKDF2',false,['deriveBits']);
    const derivePurpose=async purpose=>base64(new Uint8Array(await crypto.subtle.deriveBits({
      name:'PBKDF2',hash:'SHA-256',salt:enc.encode('Luxi/v2/'+purpose+'/'+email),iterations:650000
    },material,256)));
    const login=await derivePurpose('authentication');
    try {
      if(creating) await request('/functions/v1/luxi-register','POST',{handle,password:login},false);
      const result=await request('/auth/v1/token?grant_type=password','POST',{email:handle+'@accounts.luxi.invalid',password:login},false);
      accept(result,email,await derivePurpose('encryption/'+result.user.id),!!native && $('remember').checked);
      await enter();
    } catch(err) {
      if(err.code===409){ setMode(false); return status('Account already exists. Sign in instead.'); }
      if(err.code===400) return status('Check your email and password.');
      throw err;
    }
  });
};
async function sync() {
  if(session.expires<Date.now()+60000) await renew(session);
  const [row]=await request(endpoint+'?select=payload,revision');
  const data=row?await unseal(localKey,JSON.parse(row.payload),context()):{entries:[],history:[],bookmarks:[]};
  if(![data.entries,data.history,data.bookmarks].every(Array.isArray)) throw new Error();
  revision=row?.revision;
  entries=data.entries;historyItems=data.history;bookmarks=data.bookmarks;
  render();
  renderLibrary();
}
async function persist(next,history=historyItems,links=bookmarks) {
  if(session.expires<Date.now()+60000) await renew(session);
  const payload=await seal(localKey,{entries:next,history,bookmarks:links},context());
  if(payload.length>4194304) throw new ServiceError(413);
  const changes={payload,revision:crypto.randomUUID(),saved_at:new Date().toISOString()};
  const rows=revision ?
    await request(endpoint+'?revision=eq.'+revision+'&select=revision','PATCH',changes) :
    await request(endpoint+'?select=revision','POST',changes);
  if(!rows.length) throw new ServiceError(409);
  revision=rows[0].revision;
  entries=next;historyItems=history;bookmarks=links;
  render();renderLibrary();
  status('Synced to your account.');
}
$('refresh').onclick=()=>run(async()=>{
  if (!$('editor').hidden) {
    if (!await confirmAction('Refresh passwords?', 'Your unsaved edits will be discarded.')) return;
    tab('vault');
  }
  await sync();
  status('Up to date.');
});
function refreshOnReturn(){
  if(session && !$('home').hidden && $('editor').hidden && !$('ask').open && !document.hidden)
    run(sync);
}
window.addEventListener('focus',refreshOnReturn);
window.addEventListener('blur',()=>{ if(session) render(); });
setInterval(refreshOnReturn,60000);
async function loadDevices() {
  const list=$('deviceList');
  list.textContent='Checking sessions…';
  try {
    if(session.expires<Date.now()+60000) await renew(session);
    const rows=await request('/rest/v1/rpc/luxi_devices','POST',{});
    list.replaceChildren();
    for(const row of rows) {
      const item=document.createElement('article');
      item.append(text('strong',row.platform+(row.current_device?' · This session':'')),
        text('p','Signed in '+new Date(row.signed_in).toLocaleString()+
        ' · Last refresh '+new Date(row.last_refresh).toLocaleString()));
      list.append(item);
    }
    if(!rows.length) list.textContent='No sessions found.';
  } catch(error) {
    list.textContent='Could not load sessions. Try Refresh.';
    if(error.code===401) throw error;
  }
}
$('refreshDevices').onclick=()=>run(loadDevices);
function tab(name) {
  document.querySelectorAll('.field-error').forEach(el=>el.remove());
  $('editor').reset();
  $('editor').hidden=true;

  for (const el of document.querySelectorAll('[data-tab]')) {
    const chosen=el.dataset.tab===name;
    el.classList.toggle('active',chosen);
    $(el.dataset.tab).hidden=!chosen;
  }
  render();
  if (name==='library') renderLibrary();
  if (name==='devices') run(loadDevices);
}
for (const el of document.querySelectorAll('[data-tab]')) el.onclick=()=>tab(el.dataset.tab);
function render() {
  clearTimeout(revealTimer);
  const host=$('entries');
  host.replaceChildren();
  const q=$('filter').value.toLowerCase();
  for (const item of entries.filter(x=>(x.site+' '+x.user).toLowerCase().includes(q))) {
    const row=text('div',''), info=text('div','');
    row.className='item';
    info.append(text('strong',item.site),text('small',item.user));
    row.append(info, button('Reveal',()=>{
      render();
      const target=[...host.children].find(el=>el.dataset.id===item.id);
      target.firstChild.append(text('code',item.password));
      target.children[1].replaceWith(button('Hide',render));
      revealTimer=setTimeout(render,15000);
    }),button('Edit',()=>edit(item)),button('Delete',()=>run(async()=>{
      if (await confirmAction('Delete this login?',item.site+' · '+item.user+' will be removed from your account on every device.'))
        await persist(entries.filter(x=>x.id!==item.id));
    })));
    row.dataset.id=item.id;
    host.append(row);
  }
  if (!host.children.length) host.append(text('p',q?'No matching logins.':'No logins yet. Add your first one above.'));
}
$('filter').oninput=render;
async function offerLogin(){
  if (!native || !session || $('home').hidden || !$('editor').hidden) return;
  const origin=await device('login');
  if (origin) { tab('vault'); edit(); $('site').value=origin; $('username').focus(); }
}
function edit(item) {
  render();
  $('editor').reset();
  $('editor').hidden=false;
  $('editor').dataset.id=item?.id||'';
  $('site').value=item?.site||'';
  if(!item && native) device('site').then(origin=>{
    if (!$('editor').hidden && !$('editor').dataset.id && !$('site').value) $('site').value=origin||'';
  }).catch(()=>{});
  $('username').value=item?.user||'';
  $('secret').required=!item;
  $('secret').placeholder=item?'Leave blank to keep password':'';
  $('site').focus();
}
$('add').onclick=()=>edit();
$('cancel').onclick=()=>tab('vault');
$('editor').onsubmit=e=>{
  e.preventDefault();
  run(async()=>{
    let site=$('site').value.trim();
    try {
      const url=new URL(site.includes('://')?site:'https://'+site);
      if (!['https:','http:'].includes(url.protocol)||url.username||url.password) throw new Error();
      site=url.origin;
    } catch { return status('Enter a valid website address.'); }
    const user=$('username').value.trim(), id=$('editor').dataset.id||crypto.randomUUID();
    if (!user || entries.some(x=>x.id!==id && x.site===site && x.user===user)) return status('Use a unique website and username.');
    const password=$('secret').value||entries.find(x=>x.id===id)?.password;
    if (!password) return status('Enter your password.');
    await persist([{site,user,password,id},...entries.filter(x=>x.id!==id)]);
    $('filter').value='';
    tab('vault');
    status('Password synced.');
  });
};

function renderLibrary(){
  const host=$('links');
  host.replaceChildren();
  $('stats').textContent=historyItems.length+' history items · '+bookmarks.length+' bookmarks. '+(native?'Save a snapshot manually to share it across your devices.':'');
  $('clear').hidden=!historyItems.length&&!bookmarks.length;
  $('import').disabled=$('clear').hidden;
  const query=$('find').value.toLowerCase();
  for (const [label,links] of [['Bookmark',bookmarks],['History',historyItems]]) {
    for (const link of links) {
      if (!(link.Title+' '+link.Url).toLowerCase().includes(query)) continue;
      let url;
      try { url=new URL(link.Url); } catch { continue; }
      if (!['https:','http:'].includes(url.protocol)||url.username||url.password) continue;
      const row=text('div',''), info=text('div','');
      row.className='item';
      info.append(text('strong',link.Title),text('small',label+' · '+url.href));
      row.append(info,button('Open',()=>native?device('open',url.href):window.open(url.href,'_blank','noopener,noreferrer')));
      host.append(row);
    }
  }
}
$('find').oninput=renderLibrary;

$('share').onclick=()=>run(async()=>{
  if(!await confirmAction('Save history and bookmarks?', 'Replace the account copy with this device’s history and bookmarks, including full URLs?'))return;
  const data=await device('library');
  await persist(entries,data.history,data.bookmarks);
});
$('clear').onclick=()=>run(async()=>{
  if(await confirmAction('Clear shared history and bookmarks?', 'This removes the account copy on all devices. Local browser history is unchanged.'))await persist(entries,[],[]);
});
$('import').onclick=()=>run(async()=>{
  if(!await confirmAction('Merge browsing data?', 'These items will stay on this device after you sign out.'))return;
  await device('restore',{history:historyItems,bookmarks});
  status('Merged into Luxi.');
});
if(native) run(async()=>{
  document.documentElement.classList.toggle('light',await device('theme'));
  savedSession=await device('read');
  if(!savedSession){if(savedSession==='')setMode(false);return;}
  setMode(false);
  try { await renew({...JSON.parse(savedSession),keep:true});await enter(); }
  catch(err) {
    if(err.code===400||err.code===401) await signOut(false);
    status('Could not restore session. Sign in again.');
  }
});
