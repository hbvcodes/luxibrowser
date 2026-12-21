'use strict';
(() => {
  const key = 'luxi.day.v1';
  const dateKey = (date, offset = 0) => {
    const local = new Date(date.getFullYear(), date.getMonth(), date.getDate() + offset, 12);
    return [local.getFullYear(), local.getMonth()+1, local.getDate()].map(n => String(n).padStart(2,'0')).join('-');
  };
  function group(tasks, today) {
    const priority = (a,b) => Number(b.star) - Number(a.star) || a.due.localeCompare(b.due);
    const now = tasks.filter(t => !t.done && t.due <= today).sort(priority);
    const later = tasks.filter(t => !t.done && t.due > today).sort(priority);
    const done = tasks.filter(t => t.done).sort((a,b) => b.finished - a.finished);
    const count = done.filter(t => t.done === today).length;
    return {now, later, done, count, total:count + now.length};
  }
  if (typeof document === 'undefined') {
    module.exports = {group, dateKey};
    return;
  }
  const launch = document.createElement('button');
  launch.type = 'button';
  launch.id = 'day-launch';
  launch.dataset.tool = 'day';
  launch.className = 'home-pill';
  launch.title = 'My day';
  launch.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="5" width="18" height="16" rx="4"/><path d="M7 3v4m10-4v4M8 14l3 3 5-6"/></svg><span>My day</span>';
  byId('home-controls').firstElementChild.after(launch);
  let tasks = [], privateMode, memoryOnly = false, draft = '', redraw, lastDay, timer;
  function badge() {
    const today = lastDay = dateKey(new Date());
    const {total, count} = group(tasks,today);
    const label = total ? 'My day · '+count+'/'+total : 'My day';
    launch.lastElementChild.textContent = label;
    launch.setAttribute('aria-label',label);
    launch.classList.toggle('day-complete',total > 0 && total === count);
  }
  function read() {
    if (privateMode !== false || memoryOnly) return;
    try {
      const value = JSON.parse(localStorage.getItem(key) || '[]');
      if (!Array.isArray(value) || !value.every(t=>t && typeof t.id==='string' &&
        typeof t.title==='string' && typeof t.due==='string' && typeof t.done==='string')) throw Error();
      tasks = value;
    } catch { memoryOnly = true; }
  }
  function save() {
    if (!privateMode && !memoryOnly) {
      try { localStorage.setItem(key, JSON.stringify(tasks)); }
      catch { memoryOnly = true; }
    }
    badge();
  }
  function rollover() {
    clearTimeout(timer);
    const date = new Date();
    if (dateKey(date) !== lastDay) { badge(); redraw?.(); }
    const midnight = new Date(date.getFullYear(),date.getMonth(),date.getDate()+1);
    timer = setTimeout(rollover, Math.min(3600000, midnight-date+200));
  }
  function init(model) {
    if (privateMode !== undefined) return;
    privateMode = !!model.privateWindow;
    read(); badge(); rollover();
  }
  host.addEventListener('message',({data})=>{if (data.type==='state') init(data.data);});
  window.addEventListener('storage',e=>{
    if (privateMode === false && (e.key===key || e.key===null)) {
      read(); badge(); redraw?.();
    }
  });
  window.addEventListener('focus',rollover);
  luxiTools.register('day','My day',(body, model)=>{
    init(model);
    let view='now', removed=[], editId=null;
    body.innerHTML = `
      <div id="day-summary">
        <div id="day-ring"><strong id="day-count"></strong></div>
        <div><time id="day-date"></time><h3 id="day-head"></h3></div>
      </div>
      <form id="day-form">
        <input id="day-entry" maxlength="180" autocomplete="off" aria-label="Task title" />
        <button type="submit" aria-label="Add task">+</button>
      </form>
      <button id="day-cancel" type="button" hidden>Cancel edit</button>
      <div id="day-nav" role="group" aria-label="Task views">
        <button type="button" data-list="now">Today</button>
        <button type="button" data-list="later">Tomorrow</button>
        <button type="button" data-list="done">Done</button>
      </div>
      <div id="day-list"></div>
      <div id="day-actions">
        <button type="button" id="day-focus">Focus timer ↗</button>
        <button type="button" id="day-undo" hidden>Undo removal</button>
        <button type="button" id="day-clear" hidden>Clear done</button>
      </div>
      <p id="day-note" aria-live="polite"></p>`;
    const entry=byId('day-entry'), submit=byId('day-form').querySelector('button');
    const list=byId('day-list');
    entry.value=draft;
    function resetEdit(){
      editId=null; entry.value=draft;
      byId('day-cancel').hidden=true;
      submit.textContent='+'; submit.setAttribute('aria-label','Add task');
    }
    function change(fn,focusId){
      read(); fn(); save(); draw();
      if (focusId) {
        const target=Array.from(list.children).find(row=>row.dataset.id===focusId);
        (target?.querySelector('button') || entry).focus({preventScroll:true});
      }
    }
    function remove(ids){
      change(()=>{
        removed=tasks.filter(t=>ids.has(t.id));
        tasks=tasks.filter(t=>!ids.has(t.id));
        if (ids.has(editId)) resetEdit();
      });
    }
    function taskRow(item,today) {
      const row=document.createElement('div');
      row.className='day-task'; row.dataset.id=item.id;
      row.classList.toggle('is-done',!!item.done);
      function action(cls,label,sign,fn){
        const b=document.createElement('button');
        b.type='button'; b.className=cls; b.title=label;
        b.setAttribute('aria-label',label+' · '+item.title);
        b.textContent=sign;
        b.onclick=()=>change(()=>{
          const task=tasks.find(t=>t.id===item.id);
          if(task)fn(task);
        },item.id);
        row.append(b);
        return b;
      }
      const toggle=action('day-check',item.done?'Reopen today':'Complete',item.done?'✓':'',task=>{
        const now=new Date();
        if(task.done){task.done='';task.due=dateKey(now);view='now';}
        else {task.done=dateKey(now);task.finished=now.getTime();}
      });
      toggle.setAttribute('aria-pressed',String(!!item.done));
      const title=action('day-title','Edit task',item.title);
      title.onclick=()=>{
        editId=item.id; entry.value=item.title; entry.focus(); entry.select();
        byId('day-cancel').hidden=false;
        submit.textContent='✓'; submit.setAttribute('aria-label','Save changes');
      };
      const hint=item.done?(item.done===today?'Today':item.done):item.due<today?'Carried over':'';
      if(hint){
        const note=document.createElement('small');note.textContent=hint;title.append(note);
      }
      if(!item.done){
        const star=action('day-star',item.star?'Remove priority':'Prioritize',item.star?'★':'☆',t=>{t.star=!t.star;});
        star.setAttribute('aria-pressed',String(item.star));
        action('day-move',view==='now'?'Move to tomorrow':'Bring to today',view==='now'?'→':'←',t=>{
          t.due=dateKey(new Date(),view==='now'?1:0);
        });
      }
      action('day-remove','Remove task','×').onclick=()=>remove(new Set([item.id]));
      list.append(row);
    }
    function draw(){
      const date=new Date(),today=dateKey(date),data=group(tasks,today);
      const left=data.now.length;
      byId('day-count').textContent=data.count+'/'+data.total;
      byId('day-ring').style.setProperty('--arc',(data.total?data.count/data.total*360:0)+'deg');
      byId('day-date').textContent=date.toLocaleDateString(undefined,{weekday:'long',month:'short',day:'numeric'});
      byId('day-head').textContent=left?left+' task'+(left===1?'':'s')+' left':data.count?'All done today':'Plan your day';
      entry.placeholder=view==='later'?'Add for tomorrow…':'Add a task for today…';
      for(const tab of byId('day-nav').children)tab.setAttribute('aria-pressed',String(tab.dataset.list===view));
      list.replaceChildren();
      for(const task of data[view]) taskRow(task,today);
      if(!data[view].length){
        const empty=document.createElement('p');
        empty.textContent={now:data.count?'Enjoy the rest of your day.':'Add a task above. Star one to keep it at the top.',later:'Move a task here with → or add one for tomorrow.',done:'Completed tasks will appear here.'}[view];
        list.append(empty);
      }
      byId('day-clear').hidden=view!=='done'||!data.done.length;
      byId('day-undo').hidden=!removed.length;
      byId('day-note').textContent=privateMode?'Private · tasks disappear when you close this window.':memoryOnly?'Storage unavailable. Changes only last in this window.':'Saved on this device · unfinished tasks carry over.';
      scheduleLayout();
    }
    redraw=draw;
    for(const tab of byId('day-nav').children)tab.onclick=()=>{view=tab.dataset.list;resetEdit();draw();};
    byId('day-cancel').onclick=()=>{resetEdit();entry.focus();};
    byId('day-focus').onclick=()=>luxiTools.open('focus');
    byId('day-undo').onclick=()=>change(()=>{
      tasks.push(...removed.filter(x=>!tasks.some(t=>t.id===x.id)));
      removed=[];
    });
    byId('day-clear').onclick=()=>remove(new Set(tasks.filter(t=>t.done).map(t=>t.id)));
    entry.oninput=()=>{if(!editId)draft=entry.value;};
    byId('day-form').onsubmit=e=>{
      e.preventDefault();
      const title=entry.value.trim();
      if(!title){entry.focus();return;}
      change(()=>{
        const current=editId&&tasks.find(t=>t.id===editId);
        if(current) current.title=title;
        else{
          if(view==='done')view='now';
          tasks.push({id:crypto.randomUUID(),title,star:false,done:'',due:dateKey(new Date(),view==='later'?1:0)});
          draft='';
        }
        resetEdit();
      });
      entry.focus();
    };
    draw(); entry.focus();
    return {dispose(){redraw=null;}};
  });
})();
