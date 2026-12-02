// Selection is visual; the existing planner still validates every port and
// route before it can create a cable. Hidden forms are only request adapters.
(async () => {
  'use strict';
  const {floorLayout}=await import('/ui.js');
  const root=document.createElement('div');root.id='visual-workspace';
  root.innerHTML=`<div class="canvas-toolbar"><div><strong id="canvas-step"></strong><span id="canvas-hint" role="status"></span></div><input id="canvas-search" type="search" placeholder="Find rack or device…" aria-label="Find rack or device"><div class="canvas-controls"><button data-canvas="out" aria-label="Zoom out cabling map">−</button><output id="canvas-scale">100%</output><button data-canvas="in" aria-label="Zoom in cabling map">+</button><button data-canvas="fit">Fit view</button></div></div><div class="canvas-layout"><div class="canvas-surface"><svg id="wiring-canvas" tabindex="0" role="group" aria-label="Interactive cabling floor plan. Select racks and ports. Drag to pan; wheel to zoom. Arrow keys pan, plus and minus zoom, Home fits."></svg><div class="canvas-key"><span class="key-source">● Reference / From</span><span class="key-target">● Target / To</span><span id="canvas-wire-count"></span></div></div><aside class="canvas-inspector" aria-label="Cabling selection"><div id="canvas-selection"></div><div id="canvas-equipment"></div></aside></div>`;
  document.querySelector('#wiring>.workflow-tabs').after(root);
  const svg=root.querySelector('svg'),selection=root.querySelector('#canvas-selection'),equipment=root.querySelector('#canvas-equipment');
  let mode='template',role='reference',selectedRack='',reference='',target='',peerKey='',a='',b='',search='',layout,entities=[],camera={x:0,y:0,s:1},size={w:1,h:1},drag,knownWorld;
  const tf=()=>$('#template-form'),wf=()=>$('#wire-form');
  const kind=d=>d.kind==='switch'?'Switch':d.kind[0].toUpperCase()+d.kind.slice(1);
  const entityForDevice=id=>{const d=nodes().get(id);return d?.rackId||'@'+id;};
  function selectedEntity(end){const p=ports().get(end==='a'?a:b);return p?entityForDevice(p.deviceId):'';}
  const button=(label,pick,value)=>`<button type="button" class="pick-card ${role===pick?'picking':''}" data-pick="${pick}"><small>${label}</small><strong>${esc(value||'Select on map')}</strong></button>`;
  function paintSelection(){
    const rr=id=>world?.racks.find(r=>r.id===id)?.name;
    if(mode==='template'){
      const peers=[...tf().querySelectorAll('[data-peer]')];
      selection.innerHTML=`<h2>Copy rack wiring</h2>${button('Reference rack','reference',rr(reference))}<div class="selection-arrow" aria-hidden="true">↓</div>${button('Target rack','target',rr(target))}${reference&&target?`<div class="peer-choices"><h3>Distribution switches</h3>${peers.map(s=>`<button type="button" class="pick-card ${peerKey===s.dataset.peer?'picking':''}" data-pick-peer="${esc(s.dataset.peer)}"><small>${esc(nodes().get(s.dataset.peer)?.name)}</small><strong>${esc(nodes().get(s.value)?.name||'Select switch on map')}</strong></button>`).join('')||'<p class="muted">No external distribution links in this reference rack.</p>'}</div><button class="primary-action" id="visual-review-template" ${state.busy?'disabled':''}>Review wiring</button>`:''}`;
      $('#canvas-step').textContent=role==='peer'?'Choose distribution switch':reference&&target?'Ready to review':reference?'2. Choose target rack':'1. Choose reference rack';
      $('#canvas-hint').textContent=role==='peer'?'Select a rack, then a compatible switch.':reference&&target?'Change a highlighted selection, or review the wiring.':'Click a rack on the floor plan.';
    }else{
      selection.innerHTML=`<h2>Connect ports</h2>${button('From','a',a?portName(a):'')}<div class="selection-arrow" aria-hidden="true">↓</div>${button('To','b',b?portName(b):'')}<h3>Cable style</h3><div class="preset-palette">${(state.presets||[]).map(p=>`<button type="button" data-palette="${esc(p.id)}" class="${wf().preset.value===p.id?'selected':''}" aria-label="${esc(p.name)}"><i data-color="${esc(p.color)}"></i><span>${esc(p.name)}<small>${esc(p.medium)}</small></span></button>`).join('')}</div><label class="custom-color">Custom color<input id="visual-color" type="color" value="${esc(wf().color.value)}"></label><div class="medium-buttons" role="group" aria-label="Cable medium">${['UTP','Fibre','QFibre'].map(m=>`<button data-medium="${m}" aria-pressed="${wf().medium.value===m}">${m}</button>`).join('')}</div><button id="visual-add" class="primary-action" ${!a||!b||a===b||state.busy?'disabled':''}>Add connection</button>${draft.length?`<button id="visual-review-custom" class="primary-action" ${state.busy?'disabled':''}>Review ${draft.length} connection${draft.length===1?'':'s'}</button>`:''}<div class="visual-draft">${draft.map((w,i)=>`<div><span class="swatch" data-color="${esc(w.color)}"></span><span>${esc(portName(w.a))}<small>→ ${esc(portName(w.b))}</small></span><button data-route-draft="${i}" aria-label="Choose route for connection ${i+1}">Route</button><button data-remove="${i}" aria-label="Remove connection ${i+1}">×</button></div>`).join('')}</div>`;
      $('#canvas-step').textContent=a&&b?'Connection selected':a?'2. Select destination port':'1. Select source port';
      $('#canvas-hint').textContent='Select a rack, then an available physical port.';
    }
    root.querySelectorAll('[data-color]').forEach(n=>{if(/^#[0-9a-f]{6}$/i.test(n.dataset.color))n.style.backgroundColor=n.dataset.color;});
  }
  function paintEquipment(){
    const entity=entities.find(r=>r.id===selectedRack);
    if(!entity){equipment.innerHTML='';return;}
    const items=world.devices.filter(d=>d.rackId===selectedRack||'@'+d.id===selectedRack).sort((a,b)=>a.position.y===b.position.y?a.name.localeCompare(b.name,undefined,{numeric:true}):b.position.y-a.position.y);
    const allowed=role==='peer'?new Set([...tf().querySelector(`[data-peer="${CSS.escape(peerKey)}"]`)?.options||[]].map(o=>o.value)):null;
    equipment.innerHTML=`<h3>${esc(entity.name)}</h3><div class="equipment-list">${items.map(d=>`<section class="equipment-card"><div><strong>${esc(d.name)}</strong><small>${esc(kind(d))} · ${esc(d.model)}</small></div>${role==='peer'?`<button data-choose-peer="${esc(d.id)}" ${allowed?.has(d.id)?'':'disabled'}>Use switch</button>`:mode==='custom'?`<div class="physical-ports">${world.ports.filter(p=>p.deviceId===d.id).sort((a,b)=>a.index-b.index).map(p=>`<button type="button" class="port port-${p.medium.toLowerCase()} ${p.id===a?'source':''} ${p.id===b?'target':''}" data-choose-port="${esc(p.id)}" ${p.cableId>=0||draft.some(w=>w.a===p.id||w.b===p.id)?'disabled':''} aria-label="${esc(d.name)} port ${p.index+1}, ${esc(p.medium)}${p.cableId>=0?', occupied':''}" title="${esc(p.medium)} · ${p.speed*5} Gbps${p.cableId>=0?' · Cable #'+p.cableId:''}">${p.index+1}</button>`).join('')}</div>`:''}</section>`).join('')||'<p class="muted">This rack is empty.</p>'}</div>`;
  }
  function paintCanvas(){
    if(!layout)return;
    const source=mode==='template'?reference:selectedEntity('a'),dest=mode==='template'?target:selectedEntity('b');
    const positions=new Map(layout.nodes.map(n=>[n.id,{x:(n.px+n.w/2)*2,y:(n.py+n.h/2)*2}]));
    const lines=draft.length?draft:state.plan?.wires||[];
    const line=(from,to,color,dashed=false)=>{const a=positions.get(from),b=positions.get(to);if(!a||!b||from===to)return '';return `<path class="canvas-wire ${dashed?'draft':''}" stroke="${esc(/^#[0-9a-f]{6}$/i.test(color)?color:'#8cbcff')}" d="M${a.x} ${a.y} C${a.x} ${(a.y+b.y)/2} ${b.x} ${(a.y+b.y)/2} ${b.x} ${b.y}"/>`;};
    const connections=lines.map(w=>line(entityForDevice(ports().get(w.a)?.deviceId),entityForDevice(ports().get(w.b)?.deviceId),w.color,true)).join('');
    svg.innerHTML=`<g class="canvas-world">${connections}${!lines.length&&source&&dest?line(source,dest,'#8cbcff',true):''}${layout.nodes.map(n=>{
      const devices=world.devices.filter(d=>d.rackId===n.id||'@'+d.id===n.id),free=world.ports.filter(p=>devices.some(d=>d.id===p.deviceId)&&p.cableId<0).length;
      const matches=!search||devices.some(d=>`${d.name} ${d.model}`.toLowerCase().includes(search))||n.name.toLowerCase().includes(search);
      return `<g class="canvas-rack ${n.id===source?'source':''} ${n.id===dest?'target':''} ${n.id===selectedRack?'inspected':''} ${matches?'':'dim'} ${n.external?'external':''}" transform="translate(${n.px*2},${n.py*2})" data-canvas-rack="${esc(n.id)}" role="button" tabindex="0" aria-label="Select ${esc(n.name)}${mode==='template'&&role!=='peer'&&!n.external?' as '+role:''}"><rect width="120" height="88" rx="8"/><text class="canvas-rack-name ${n.name.length>9?'long':''}" x="60" y="32">${esc(n.name.length>16?n.name.slice(0,14)+'…':n.name)}</text><text x="60" y="53">${n.external?esc(devices[0]?.kind||'Panel'):devices.length+' devices'}</text><text x="60" y="71">${free} free ports</text>${n.id===source?'<text class="canvas-marker" x="109" y="15">A</text>':n.id===dest?'<text class="canvas-marker" x="109" y="15">B</text>':''}</g>`;
    }).join('')}</g>`;
    $('#canvas-wire-count').textContent=lines.length?draft.length?`${lines.length} draft cable${lines.length===1?'':'s'} · Review to validate routes`:`${lines.length} previewed cables`:'';
    draw();
  }
  function draw(){svg.querySelector('.canvas-world')?.setAttribute('transform',`translate(${camera.x} ${camera.y}) scale(${camera.s})`);$('#canvas-scale').textContent=Math.round(camera.s*100)+'%';}
  function fit(){if(!layout)return;camera.s=Math.max(.15,Math.min(1.35,(size.w-64)/(layout.width*2),(size.h-64)/(layout.height*2)));camera.x=(size.w-layout.width*2*camera.s)/2;camera.y=(size.h-layout.height*2*camera.s)/2;draw();}
  function zoom(factor,x=size.w/2,y=size.h/2){const next=Math.max(.15,Math.min(4,camera.s*factor)),ratio=next/camera.s;camera.x=x-(x-camera.x)*ratio;camera.y=y-(y-camera.y)*ratio;camera.s=next;draw();}
  function refresh(){
    if(!world)return;
    entities=[...world.racks,...world.devices.filter(d=>!d.rackId).map(d=>({id:'@'+d.id,name:d.name,position:d.position,external:true}))];
    layout=floorLayout(entities.map(r=>({...r,x:r.position.x,z:r.position.z})));
    paintSelection();paintEquipment();paintCanvas();if(knownWorld!==world){knownWorld=world;fit();}
  }
  function pickRack(id){
    const entity=entities.find(r=>r.id===id);if(!entity)return;selectedRack=id;
    if(mode==='template'&&role!=='peer'&&!entity.external){
      if(role==='reference'){reference=id;tf().referenceRack.value=id;peerMapping();role='target';}
      else if(reference===id){$('#canvas-hint').textContent='Choose a different target rack.';return;}
      else{target=id;tf().targetRack.value=id;}
    }
    refresh();
    svg.querySelector(`[data-canvas-rack="${CSS.escape(id)}"]`)?.focus({preventScroll:true});
  }
  root.addEventListener('click',guard(async e=>{
    const el=e.target.closest('button');if(!el||el.disabled)return;
    if(el.dataset.pick){role=el.dataset.pick;peerKey='';refresh();}
    if(el.dataset.pickPeer){role='peer';peerKey=el.dataset.pickPeer;selectedRack='';refresh();}
    if(el.dataset.choosePeer){const select=tf().querySelector(`[data-peer="${CSS.escape(peerKey)}"]`);if(select&&[...select.options].some(o=>o.value===el.dataset.choosePeer)){select.value=el.dataset.choosePeer;role='target';peerKey='';refresh();}}
    if(el.dataset.choosePort){const p=ports().get(el.dataset.choosePort);if(!p||p.cableId>=0)return;const end=role==='b'?'b':'a';if(end==='a')a=p.id;else b=p.id;wf()[end+'Device'].value=p.deviceId;populatePorts(end);wf()[end+'Port'].value=p.id;if(end==='a')role='b';refresh();}
    if(el.dataset.palette){const p=state.presets.find(p=>p.id===el.dataset.palette);wf().preset.value=p.id;wf().medium.value=p.medium;wf().reference.value='';populateStyles();wf().color.value=p.color;refresh();}
    if(el.dataset.medium){wf().medium.value=el.dataset.medium;wf().preset.value='';populateStyles();refresh();}
    if(el.id==='visual-review-template'){if(!reference||!target)return;tf().requestSubmit();}
    if(el.id==='visual-add'){wf().requestSubmit();a='';b='';role='a';refresh();}
    if(el.id==='visual-review-custom')await post('preview',{wires:draft});
    if(el.dataset.canvas){if(el.dataset.canvas==='fit')fit();else zoom(el.dataset.canvas==='in'?1.25:.8);}
  }));
  root.addEventListener('input',e=>{if(e.target.id==='visual-color'){wf().color.value=e.target.value;wf().preset.value='';}if(e.target.id==='canvas-search'){search=e.target.value.trim().toLowerCase();paintCanvas();}});
  document.addEventListener('click',e=>{const modeButton=e.target.closest('[data-workflow]');if(modeButton){mode=modeButton.dataset.workflow;role=mode==='template'?'reference':'a';selectedRack='';refresh();}if(e.target.closest('[data-remove]'))queueMicrotask(refresh);});
  svg.addEventListener('pointerdown',e=>{if(e.button!==0)return;drag={x:e.clientX,y:e.clientY,camera:{...camera},moved:false,rack:e.target.closest('[data-canvas-rack]')?.dataset.canvasRack};svg.setPointerCapture(e.pointerId);});
  svg.addEventListener('pointermove',e=>{if(!drag)return;const dx=e.clientX-drag.x,dy=e.clientY-drag.y;if(Math.hypot(dx,dy)>4)drag.moved=true;if(drag.moved){camera={...drag.camera,x:drag.camera.x+dx,y:drag.camera.y+dy};draw();}});
  svg.addEventListener('pointerup',e=>{const old=drag;drag=null;if(svg.hasPointerCapture(e.pointerId))svg.releasePointerCapture(e.pointerId);if(old&&!old.moved&&old.rack)pickRack(old.rack);});
  svg.addEventListener('pointercancel',()=>drag=null);
  svg.addEventListener('click',e=>{if(e.detail===0){const id=e.target.closest('[data-canvas-rack]')?.dataset.canvasRack;if(id)pickRack(id);}});
  svg.addEventListener('wheel',e=>{e.preventDefault();const r=svg.getBoundingClientRect();zoom(Math.exp(Math.max(-.4,Math.min(.4,-e.deltaY/500))),e.clientX-r.left,e.clientY-r.top);},{passive:false});
  svg.addEventListener('keydown',e=>{const id=e.target.closest('[data-canvas-rack]')?.dataset.canvasRack;if(id&&(e.key==='Enter'||e.key===' ')){e.preventDefault();pickRack(id);return;}if(e.target!==svg)return;if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(e.key)){e.preventDefault();camera.x+=e.key==='ArrowLeft'?60:e.key==='ArrowRight'?-60:0;camera.y+=e.key==='ArrowUp'?60:e.key==='ArrowDown'?-60:0;draw();}else if(['+','=','-','Home','0'].includes(e.key)){e.preventDefault();if(e.key==='Home'||e.key==='0')fit();else zoom(e.key==='-'?.8:1.25);}});
  new ResizeObserver(()=>{const r=svg.getBoundingClientRect();if(!r.width||!r.height||r.width===size.w&&r.height===size.h)return;size={w:r.width,h:r.height};svg.setAttribute('viewBox',`0 0 ${size.w} ${size.h}`);if(!drag)fit();}).observe(svg);
  window.CableFlowWorkspace={refresh};refresh();
})();
