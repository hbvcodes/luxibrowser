'use strict';
(()=>{
  const list=byId('palette-results');
  const filters=document.createElement('div');
  filters.id='command-filters';
  filters.setAttribute('role','group');
  filters.setAttribute('aria-label','Search in');
  const foot=document.createElement('div');
  foot.id='command-hint';
  list.before(filters);
  list.after(foot);
  paletteInput.placeholder='Find a tab, search saved pages or try 12 km to mi';
  paletteInput.setAttribute('aria-label','Search Luxi');
  paletteInput.setAttribute('role','combobox');
  paletteInput.setAttribute('aria-controls',list.id);
  paletteInput.setAttribute('aria-expanded','true');
  list.setAttribute('role','listbox');
  const groups={all:'All',command:'Commands',tab:'Tabs',bookmark:'Bookmarks',reading:'Reading',history:'History'};
  const paths={
    command:'M9 9H6a3 3 0 1 1 3-3v12a3 3 0 1 1-3-3h12a3 3 0 1 1-3 3V6a3 3 0 1 1 3 3H9',
    tab:'M3 5h18v14H3zM3 9h18', bookmark:'M6 3h12v18l-6-4-6 4z',
    reading:'M12 6Q7 3 2 5v14q5-2 10 1 5-3 10-1V5q-5-2-10 1v14',
    history:'M3 4v6h6M3 10a9 9 0 1 1 1 7M12 7v5l4 2',
    calculate:'M5 3h14v18H5zM8 7h8M9 12h1m4 0h1M9 16h1m4 0h1',
    web:'M20 20l-5-5M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0',
    pin:'M10 3h10l-2 3v5l3 3H9l3-3V6zM15 14v7',
    'New tab':'M12 4v16M4 12h16',
    'My day':'M4 5h16v16H4zM8 3v4m8-4v4M8 14l3 3 5-6',
    'Clean up tabs':'M3 6h18M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7m4-7v7',
    'Undo last tab cleanup':'M9 5L3 11l6 6M3 11h11q7 0 7 8',
    'Tab Atlas':'M3 3h7v10H3zM3 17h7v4H3zM14 3h7v4h-7zM14 11h7v10h-7z',
    'Notes':'M4 3h16v13l-5 5H4zM15 21v-5h5M8 8h8m-8 4h6',
    'Focus timer':'M21 14a9 9 0 1 1-18 0 9 9 0 1 1 18 0M9 2h6M12 14l3-4',
    'Downloads':'M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5',
    'Organize saved pages':'M3 5h7l2 3h9v12H3zM7 12h10m-10 4h7'
  };
  function mark(name){
    const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');
    svg.setAttribute('viewBox','0 0 24 24');svg.setAttribute('aria-hidden','true');
    const path=document.createElementNS(svg.namespaceURI,'path');
    path.setAttribute('d',paths[name]||paths.command);
    svg.append(path);return svg;
  }
  let scope='all', selected=0, model, pins=[];
  const key='luxi.commands.pins';
  function setHint(message){
    foot.textContent=message||'↑ ↓  Select     Enter  Open     Ctrl + Enter  Search web     Esc  Close';
  }
  function select(n){
    const rows=list.querySelectorAll('[role=option]');
    if(!rows.length){paletteInput.removeAttribute('aria-activedescendant');return;}
    rows[selected]?.setAttribute('aria-selected','false');
    selected=(n+rows.length)%rows.length;
    const row=rows[selected];
    row.setAttribute('aria-selected','true');
    paletteInput.setAttribute('aria-activedescendant',row.id);
    row.scrollIntoView({block:'nearest'});
  }
  function searchWeb(){
    const input=paletteInput.value.trim();
    if(!input)return;
    hidePanel(true);
    send('open-input',input);
  }
  function draw(){
    const input=paletteInput.value.trim(), q=input.toLowerCase(), terms=q.split(/\s+/);
    const answer=scope==='all'?quickAnswer(input):null;
    const matches=[];
    for(const row of model.rows){
      if(scope!=='all'&&scope!==row.kind)continue;
      if(!q&&scope==='all'&&row.kind!=='command')continue;
      const title=row.title.toLowerCase();
      const text=title+' '+row.detail.toLowerCase();
      if(!terms.every(word=>text.includes(word)))continue;
      const pinned=row.kind==='command'&&pins.includes(row.title);
      const score=q?(title===q?9:title.startsWith(q)?6:title.includes(q)?4:1)+(pinned?0.5:0):Number(pinned);
      matches.push({row,pinned,score});
    }
    matches.sort((a,b)=>b.score-a.score);
    list.replaceChildren();
    setHint();
    let index=0;
    function option(title,detail,glyph,fn){
      const node=selectRow(title,detail,fn);
      node.firstElementChild.prepend(mark(glyph));
      node.setAttribute('role','option');
      node.tabIndex=-1;
      node.id='command-choice-'+index++;
      node.setAttribute('aria-selected','false');
      return node;
    }
    if(answer!==null){
      const result=option(answer,'Use result','calculate',()=>{
        paletteInput.value=answer;paletteInput.select();draw();
      });
      result.classList.add('command-answer');
      list.append(result);
    }
    for(const {row,pinned} of matches.slice(0,80)){
      const wrap=document.createElement('div');
      wrap.className='command-entry';
      const symbol=row.kind==='command'?(row.title==='Search tabs'?'web':Object.hasOwn(paths,row.title)?row.title:'command'):row.kind;
      const item=option(row.title||row.detail,row.detail,symbol,()=>{
        hidePanel();send('run-row',{generation:model.generation,index:row.index,options:false});
      });
      item.title=row.title+'  '+row.detail;
      wrap.append(item);
      if(row.kind==='command'){
        const pin=button((pinned?'Unpin ':'Pin ')+row.title,()=>{
          pins=pinned?pins.filter(p=>p!==row.title):[row.title,...pins].slice(0,10);
          if(!state.privateWindow)try{localStorage.setItem(key,JSON.stringify(pins));}catch{}
          draw();paletteInput.focus();
        },'command-pin');
        pin.setAttribute('aria-pressed',String(pinned));
        pin.title=pin.getAttribute('aria-label');
        pin.append(mark('pin'));wrap.append(pin);
      }
      list.append(wrap);
    }
    if(!index){
      const empty=document.createElement('p');
      empty.textContent=q?'No local matches':'Nothing here yet';
      list.append(empty);
    }
    if(input&&scope==='all')list.append(option(input,'Open address or search web','web',searchWeb));
    if(matches.length>80)setHint('Showing 80 of '+matches.length+' matches · Keep typing to narrow the list');
    selected=0;list.scrollTop=0;select(0);
  }
  function choose(type){
    scope=type;
    for(const b of filters.children)b.setAttribute('aria-pressed',String(b.dataset.kind===scope));
    draw();paletteInput.focus();
  }
  window.luxiCommands={
    open(next){
      model=next;
      if(!state.privateWindow)try{
        const saved=JSON.parse(localStorage.getItem(key)||'[]');
        pins=Array.isArray(saved)?saved.filter(s=>typeof s==='string').slice(0,10):[];
      }catch{pins=[];}
      filters.replaceChildren();
      for(const [type,label] of Object.entries(groups)){
        if(state.privateWindow&&!['command','tab','all'].includes(type))continue;
        const b=button(label,()=>choose(type),'command-scope');
        b.dataset.kind=type;b.textContent=label;filters.append(b);
      }
      choose('all');
    },
    draw,
    key(e){
      if(e.isComposing||e.target!==paletteInput)return;
      if(e.key==='Enter'){
        e.preventDefault();
        if(e.ctrlKey)searchWeb();
        else list.querySelector('[aria-selected=true]')?.click();
      }else if(e.key==='ArrowDown'||e.key==='ArrowUp'){
        e.preventDefault();select(selected+(e.key==='ArrowDown'?1:-1));
      }
    }
  };
})();
