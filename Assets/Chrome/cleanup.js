'use strict';
(() => {
  luxiTools.register('cleanup','Tab cleanup',(body,model,data)=>{
    if (!data) return;
    const root=document.createElement('div');
    root.id='cleanup-root';
    root.innerHTML=`
      <div class="clean-summary">
        <div><b id="cleanup-total"></b><small>Extra copies</small></div>
        <div><b id="cleanup-idle"></b><small>Idle over 1h</small></div>
        <div><b id="cleanup-protected"></b><small>Kept safe</small></div>
      </div>
      <div class="clean-flex"><select id="cleanup-space" aria-label="Workspace"></select>
        <button id="cleanup-refresh" title="Refresh tabs" aria-label="Refresh tabs"><span class="material-symbols-outlined">refresh</span></button>
      </div>
      <div class="clean-flex clean-tabs" role="group" aria-label="Show tabs">
        <button id="cleanup-duplicates">Duplicates</button><button id="cleanup-stale">Idle</button>
        <button id="cleanup-asleep">Sleeping</button><button id="cleanup-all">All</button>
      </div>
      <input type="search" id="cleanup-search" aria-label="Search tabs" placeholder="Filter by title, site or group…">
      <div class="clean-flex"><span id="cleanup-count" role="status"></span><button id="cleanup-select"></button></div>
      <div id="cleanup-list"></div>
      <div class="clean-flex" id="cleanup-transfer"><select id="cleanup-dest" aria-label="Move to workspace"></select><button id="cleanup-move">Move</button></div>
      <div class="clean-flex"><button id="cleanup-close" disabled>Close selected</button><button id="cleanup-undo">Undo</button></div>
      <div id="cleanup-status" role="status"></div>
      <small>Duplicates keep one exact address per group in each workspace. Visible, pinned and protected pages stay open. Undo restores pages without unsaved edits.</small>`;
    body.append(root);
    const el=name=>root.querySelector('#cleanup-'+name);
    const scope=el('space'),dest=el('dest'),list=el('list'),query=el('search');
    const filters={duplicates:t=>t.duplicate,stale:t=>t.minutes>=60,asleep:t=>t.sleeping,all:()=>true};
    let filter='duplicates',shown=[];
    const checked=new Set();
    for(const name of data.workspaces){
      scope.add(new Option(name,name,false,name===data.workspace));
      dest.add(new Option('To '+name,name));
    }
    scope.add(new Option('All workspaces',''));
    dest.value=data.workspaces.find(name=>name!==data.workspace)||data.workspace;
    el('transfer').hidden=data.workspaces.length<2;
    el('undo').hidden=!data.undo;
    el('protected').textContent=data.protectedCount;
    el('idle').textContent=data.items.filter(filters.stale).length;
    el('total').textContent=data.items.filter(filters.duplicates).length;
    el('status').textContent=data.message;
    const submit=action=>send('cleanup-'+action,{token:data.token,ids:[...checked],space:dest.value,filter});
    el('refresh').onclick=()=>send('tab-cleanup');
    for(const action of ['close','move','undo'])el(action).onclick=()=>submit(action);
    function counts(){
      const count=checked.size;
      el('count').textContent=count+' of '+shown.length+' selected';
      el('select').textContent=count&&count===shown.length?'Clear':'Select all';
      el('select').disabled=!shown.length;
      el('close').textContent=count?'Close '+count+' selected':'Close selected';
      el('close').disabled=!count;
      el('move').disabled=!shown.some(t=>checked.has(t.id)&&t.space!==dest.value);
    }
    function draw(){
      checked.clear();
      for(const name of Object.keys(filters))el(name).setAttribute('aria-pressed',String(name===filter));
      const words=query.value.trim().toLowerCase().split(/\s+/);
      shown=data.items.filter(t=>(!scope.value||scope.value===t.space)&&filters[filter](t)&&
        words.every(word=>[t.title,t.address,t.group,t.space].join(' ').toLowerCase().includes(word)));
      list.replaceChildren();
      if(!shown.length)list.textContent=filter==='duplicates'&&!query.value?'No extra copies here.':'No matching background tabs.';
      for(const t of shown){
        const row=document.createElement('label'),input=document.createElement('input');
        const content=document.createElement('div'),title=document.createElement('strong'),detail=document.createElement('small');
        input.type='checkbox';
        input.value=t.id;
        input.onchange=()=>{
          if(input.checked)checked.add(t.id);else checked.delete(t.id);
          counts();
        };
        title.textContent=t.title||t.address;
        const age=t.minutes<1?'Just now':t.minutes<60?t.minutes+'m':t.minutes<1440?Math.floor(t.minutes/60)+'h':Math.floor(t.minutes/1440)+'d';
        detail.textContent=[age,scope.value?'':t.space,t.group,t.title?t.address:''].filter(Boolean).join(' · ');
        row.title=title.textContent+'\n'+detail.textContent;
        content.append(title,detail);
        row.append(input,content);
        list.append(row);
      }
      counts();
    }
    el('select').onclick=()=>{
      const all=checked.size!==shown.length;
      checked.clear();
      for(const box of list.querySelectorAll('input')){
        box.checked=all;
        if(all)checked.add(box.value);
      }
      counts();
    };
    for(const key of Object.keys(filters))el(key).onclick=()=>{filter=key;draw()};
    scope.onchange=draw;
    query.oninput=draw;
    dest.onchange=counts;
    draw();
    query.focus({preventScroll:true});
    return {dispose(){send('cleanup-end',{token:data.token})}};
  });
})();
