'use strict';
const $ = id => document.getElementById(id);
const native = location.origin === 'https://accounts.luxi.invalid' && window.chrome?.webview;
const storageName = 'luxi.vault.v1';
const pending = new Map();
let seq = 0;
if (native) native.addEventListener('message', ({data}) => {
  const job = pending.get(data.id);
  pending.delete(data.id);
  if (job) data.failed ? job.reject(new Error()) : job.resolve(data.value);
});
async function device(op, value, previous) {
  if (native) return new Promise((resolve,reject) => {
    pending.set(++seq,{resolve,reject});
    native.postMessage({op,id:seq,value,previous});
  });
  if (op === 'read') return localStorage.getItem(storageName);
  if (op === 'write' && localStorage.getItem(storageName) === previous) {
    localStorage.setItem(storageName,value);
    return true;
  }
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
async function derive(secret, salt) {
  const raw = await crypto.subtle.importKey('raw',enc.encode(secret),'PBKDF2',false,['deriveKey']);
  return crypto.subtle.deriveKey({name:'PBKDF2',hash:'SHA-256',salt:bytes(salt),iterations:650000},raw,
    {name:'AES-GCM',length:256},false,['encrypt','decrypt']);
}
async function seal(key, salt, data, context) {
  const iv = random(12);
  const ciphertext = await crypto.subtle.encrypt({name:'AES-GCM',iv,additionalData:enc.encode(context)},key,enc.encode(JSON.stringify(data)));
  return JSON.stringify({version:1,salt,iv:base64(iv),body:base64(new Uint8Array(ciphertext))});
}
async function unseal(key, box, context) {
  if (box.version !== 1 || bytes(box.iv).length !== 12 || bytes(box.salt).length !== 16) throw new Error();
  const raw = await crypto.subtle.decrypt({name:'AES-GCM',iv:bytes(box.iv),additionalData:enc.encode(context)},key,bytes(box.body));
  return JSON.parse(new TextDecoder().decode(raw));
}

let localKey, salt, rawVault, entries = [], remote, session, idle, revealTimer, busy = false, failures = 0;
const localContext = 'Luxi.device.v1';
const connected = /^https:\/\/[a-z0-9]+\.supabase\.co$/.test(project.url) && project.key.startsWith('sb_publishable_');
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
  catch { status('Could not complete that action. Reopen your vault and try again.'); }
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
function lock() {
  document.body.hidden=true;
  location.reload();
}
$('lock').onclick=lock;
function resetIdle() {
  clearTimeout(idle);
  if (localKey) idle=setTimeout(lock,120000);
}
for (const event of ['pointerdown','keydown','wheel']) document.addEventListener(event,resetIdle);
window.addEventListener('blur',()=>{ if (localKey) { render(); hideCloudSecret(); $('secret').value=''; } });
document.addEventListener('visibilitychange',()=>{ if(document.hidden && localKey) lock(); });

async function persist(next) {
  const value = await seal(localKey,salt,next,localContext);
  await device('write',value,rawVault);
  rawVault=value;
  entries=next;
  render();
}
async function init() {
  rawVault=await device('read');
  const create=rawVault===null;
  $('heading').textContent=create?'Create your vault PIN':'Unlock your vault';
  $('hint').textContent=create?'Choose 6–12 digits to protect passwords saved in Luxi. Use a unique PIN.':'Enter your device PIN to view saved logins and backups.';
  $('again').hidden=!create;
  $('repeat').required=create;
  $('unlock').textContent=create?'Create PIN':'Unlock';
  $('pinForm').hidden=false;
  $('pin').focus();
  $('pinForm').onsubmit=e=>{
    e.preventDefault();
    run(async()=>{
      const pin=$('pin').value;
      if (!/^[0-9]{6,12}$/.test(pin)) return status('Use 6–12 digits.');
      if (create && pin!==$('repeat').value) return status('The PINs don’t match.');
      if (create && (/^(.)\1+$/.test(pin) || '01234567890123456789'.includes(pin) || '98765432109876543210'.includes(pin)))
        return status('Choose a less predictable PIN.');
      $('pinForm').reset();
      if (failures) await new Promise(r=>setTimeout(r,Math.min(30000,500*2**failures)));
      const box=create?null:JSON.parse(rawVault);
      salt=create?base64(random(16)):box.salt;
      const key=await derive(pin,salt);
      if (!create) {
        try { entries=await unseal(key,box,localContext); }
        catch { failures++; return status('Incorrect PIN or damaged vault.'); }
      }
      localKey=key;
      if (create) await persist([]);
      $('gate').hidden=true;
      $('lock').hidden=$('home').hidden=false;
      $('offline').hidden=connected;
      $('login').hidden=!connected;
      $('includeLibrary').parentElement.hidden=!native;
      $('backup').hidden=$('erase').hidden=!native;
      $('choices').hidden=!native;
      status('');
      tab(native?'vault':'cloud');
      resetIdle();
    });
  };
}
function tab(name) {
  hideCloudSecret();
  $('editor').reset();
  $('editor').hidden=true;
  $('phrase').value=$('checkPhrase').value=$('auth').value='';
  for (const el of document.querySelectorAll('[data-tab]')) {
    const chosen=el.dataset.tab===name;
    el.classList.toggle('active',chosen);
    $(el.dataset.tab).hidden=!chosen;
  }
  render();
  if (name==='library') renderLibrary();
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
      if (await confirmAction('Delete this login?',item.site+' · '+item.user+' will be removed from this device. Update any cloud backup separately.'))
        await persist(entries.filter(x=>x.id!==item.id));
    })));
    row.dataset.id=item.id;
    host.append(row);
  }
  if (!host.children.length) host.append(text('p',q?'No matching logins.':'No logins yet. Add your first one above.'));
}
$('filter').oninput=render;
function edit(item) {
  render();
  $('editor').reset();
  $('editor').hidden=false;
  $('editor').dataset.id=item?.id||'';
  $('site').value=item?.site||'';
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
    status('Saved on this device.');
  });
};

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
const endpoint='/rest/v1/luxi_backups';
const context=()=> 'Luxi.cloud.v1:'+session.uid;
function clearSession() {
  session=null;
  remote=null;
  $('login').reset();
  $('sync').reset();
  $('who').textContent=$('summary').textContent='';
  $('links').replaceChildren();
  $('login').hidden=false;
  $('connected').hidden=true;
  renderLibrary();
}
$('logout').onclick=()=>run(async()=>{
  try { await request('/auth/v1/logout?scope=local','POST'); }
  finally { clearSession(); status('Signed out on this device.'); }
});
function serviceFailure(err) {
  if (err.code===401 && session) { clearSession(); return status('Your session expired. Sign in again.'); }
  if (err.code===429) return status('Too many attempts. Please try again later.');
  if (err.code===409) return status('This changed on another device. Sign in again to refresh.');
  status('Could not reach Luxi Accounts. Check your connection and try again.');
}
function updateSummary(row) {
  session.revision=row?.revision;
  $('summary').textContent=row?'Last backup · '+new Date(row.saved_at).toLocaleString():'No cloud backup yet.';
  $('read').disabled=!row;
  $('erase').hidden=!native||!row;
  $('confirmBox').hidden=!native||!!row;
  $('checkPhrase').required=native&&!row;
  $('backup').textContent=row?'Replace backup':'Save backup';
}
$('login').onsubmit=e=>{
  e.preventDefault();
  const create=e.submitter===$('signup');
  run(async()=>{
    const handle=$('handle').value.toLowerCase(), password=$('auth').value;
    if (enc.encode(password).length>72) return status('Account passwords must fit within 72 UTF-8 bytes.');
    $('auth').value='';
    try {
      if (create) await request('/functions/v1/luxi-register','POST',{handle,password},false);
      const result=await request('/auth/v1/token?grant_type=password','POST',{email:handle+'@accounts.luxi.invalid',password},false);
      if (!result.access_token || !result.user?.id) throw new Error();
      session={uid:result.user.id,token:result.access_token,loginHash:base64(new Uint8Array(await crypto.subtle.digest('SHA-256',enc.encode(password))))};
      const rows=await request(endpoint+'?select=revision,saved_at');
      updateSummary(rows[0]);
      $('who').textContent='@'+handle;
      $('login').hidden=true;
      $('connected').hidden=false;
      status(create?'Account created. Choose what to back up.':'Signed in.');
    } catch(err) {
      clearSession();
      if(err.code===409) return status('That username is taken. Sign in or choose another.');
      if(err.code===400) return status(create?'Could not register. Check your username and password.':'Incorrect username or password.');
      serviceFailure(err);
    }
  });
};
async function openRemote(phrase) {
  const rows=await request(endpoint+'?select=payload,revision,saved_at');
  if (!rows.length || rows[0].revision!==session.revision) throw new ServiceError(409);
  try {
    const box=JSON.parse(rows[0].payload);
    const data=await unseal(await derive(phrase,box.salt),box,context());
    if (![data.entries,data.history,data.bookmarks].every(Array.isArray)) throw new Error();
    return data;
  } catch { throw new ServiceError('decrypt'); }
}
$('sync').onsubmit=e=>{
  e.preventDefault();
  const save=e.submitter===$('backup');
  run(async()=>{
    const phrase=$('phrase').value;
    if (!session.revision && phrase!==$('checkPhrase').value) return status('Backup passphrases don’t match.');
    if (session.loginHash===base64(new Uint8Array(await crypto.subtle.digest('SHA-256',enc.encode(phrase)))))
      return status('Choose a separate passphrase for your encrypted backup.');
    $('phrase').value=$('checkPhrase').value='';
    try {
      if (!save) {
        remote=await openRemote(phrase);
        tab('library');
        return;
      }
      if (!native) return;
      const passwords=$('includeVault').checked, browsing=$('includeLibrary').checked;
      if (!passwords&&!browsing) return status('Select what to include.');
      const data=browsing?await device('library'):{history:[],bookmarks:[]};
      data.entries=passwords?entries:[];
      const count=data.entries.length+' logins, '+data.history.length+' history items and '+data.bookmarks.length+' bookmarks';
      if (!await confirmAction(session.revision?'Replace your backup?':'Save encrypted backup?',
        $('who').textContent+' · '+count+'. '+(session.revision?'This replaces the entire previous backup, including omitted categories. ':'')+'Changes on this device require a new backup.')) return;
      if (session.revision) await openRemote(phrase);
      const salt=base64(random(16));
      const payload=await seal(await derive(phrase,salt),salt,data,context());
      if (payload.length>4194304) return status('Backup exceeds 4 MB. Select fewer categories.');
      const changes={payload,revision:crypto.randomUUID(),saved_at:new Date().toISOString()};
      const rows=session.revision ?
        await request(endpoint+'?revision=eq.'+session.revision+'&select=revision,saved_at','PATCH',changes) :
        await request(endpoint+'?select=revision,saved_at','POST',changes);
      if (!rows.length) throw new ServiceError(409);
      remote=data;
      updateSummary(rows[0]);
      status('Encrypted backup saved.');
    } catch(err) {
      if (err.code==='decrypt') return status('Wrong passphrase or damaged backup. Nothing changed.');
      serviceFailure(err);
    }
  });
};
$('erase').onclick=()=>run(async()=>{
  if (!session.revision || !await confirmAction('Delete cloud backup?','This permanently deletes the encrypted backup. Copies saved on devices stay intact.')) return;
  try {
    const rows=await request(endpoint+'?revision=eq.'+session.revision+'&select=revision','DELETE');
    if (!rows.length) throw new ServiceError(409);
    remote=null;
    updateSummary(null);
    renderLibrary();
    status('Cloud backup deleted.');
  } catch(err) { serviceFailure(err); }
});
let cloudTimer;
function hideCloudSecret() {
  clearTimeout(cloudTimer);
  $('links').querySelectorAll('code').forEach(node=>node.remove());
  $('links').querySelectorAll('[data-reveal]').forEach(node=>node.textContent='Reveal');
}
function renderLibrary() {
  const host=$('links');
  host.replaceChildren();
  $('import').hidden=!remote;
  if (!remote) { $('stats').textContent='Open a backup from Account & backup to see synced items here.'; return; }
  $('stats').textContent=remote.entries.length+' logins · '+remote.history.length+' history items · '+remote.bookmarks.length+' bookmarks. Merge to keep a local copy of new logins.';
  const query=$('find').value.toLowerCase();
  for (const item of remote.entries) {
    if (!(item.site+' '+item.user).toLowerCase().includes(query)) continue;
    const row=text('div',''), info=text('div','');
    row.className='item';
    info.append(text('strong',item.site),text('small',item.user));
    const reveal=button('Reveal',()=>{
      const showing=!!info.querySelector('code');
      hideCloudSecret();
      if (showing) return;
      info.append(text('code',item.password));
      reveal.textContent='Hide';
      cloudTimer=setTimeout(hideCloudSecret,15000);
    });
    reveal.dataset.reveal='';
    row.append(info,reveal);
    host.append(row);
  }
  for (const [label,links] of [['Bookmark',remote.bookmarks],['History',remote.history]]) {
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
$('import').onclick=()=>run(async()=>{
  if (!remote||!await confirmAction('Merge backup?',(native?'History, bookmarks and new logins':'New logins')+' will stay on this device after sign-out. Existing logins will be kept.')) return;
  const next=[...entries];
  let skipped=0;
  for (const item of remote.entries) {
    if (next.some(x=>x.id===item.id || (x.site===item.site && x.user===item.user))) { skipped++; continue; }
    next.push(item);
  }
  await persist(next);
  if (native) await device('restore',{history:remote.history,bookmarks:remote.bookmarks});
  tab('vault');
  status('Merged. '+skipped+' existing logins left unchanged.');
});
init().catch(()=>{ $('heading').textContent='Vault unavailable'; $('hint').textContent='Unable to read device storage. Your existing data has not been replaced.'; });
