// Device-local anchor positions retain prefab rows, banks and empty gaps.
// The rack transform is a compatibility fallback for older captured worlds.
const CableFlowPortGeometry=(()=>{
  function layout(ports,device,rack){
    const angle=(rack?.yaw||0)*Math.PI/180;
    const points=ports.map(p=>{const dx=p.position.x-device.position.x,dz=p.position.z-device.position.z;return {p,q:p.panelPosition||{x:dx*Math.cos(angle)-dz*Math.sin(angle),y:p.position.y-device.position.y,z:dx*Math.sin(angle)+dz*Math.cos(angle)}};});
    if(!points.length)return {ports:[],width:400,height:140};
    const face=points.reduce((s,v)=>s+v.q.z,0)<0?1:-1;
    const distances=points.flatMap((a,i)=>points.slice(i+1).map(b=>Math.hypot(a.q.x-b.q.x,a.q.y-b.q.y))).filter(d=>d>.006);
    const pitch=distances.length?Math.min(...distances):.013,scale=48/pitch;
    const raw=points.map(({p,q})=>({port:p,x:q.x*face*scale,y:-q.y*scale}));
    const minX=Math.min(...raw.map(p=>p.x)),minY=Math.min(...raw.map(p=>p.y));
    return {ports:raw.map(p=>({...p,x:p.x-minX+60,y:p.y-minY+42})),width:Math.max(240,Math.max(...raw.map(p=>p.x))-minX+120),height:Math.max(140,Math.max(...raw.map(p=>p.y))-minY+100)};
  }
  return {layout};
})();
// The forms are request adapters. The physical map and inspector are the UI.
if(typeof document!=='undefined')(() => {
  'use strict';
  const root=document.createElement('div');root.id='visual-workspace';
  root.innerHTML=`<div class="canvas-toolbar"><div><strong id="canvas-step">Cabling workspace</strong><span id="canvas-hint">Select a rack or overhead piece.</span></div><input id="canvas-search" type="search" placeholder="Find rack, device or overhead…" aria-label="Find rack, device or overhead"><div class="canvas-controls"><button data-canvas="back" hidden>← Back</button><button data-canvas="out" aria-label="Zoom out cabling map">−</button><output id="canvas-scale">100%</output><button data-canvas="in" aria-label="Zoom in cabling map">+</button><button data-canvas="fit">Fit view</button></div></div><div class="canvas-layout"><div class="canvas-surface"><svg id="wiring-canvas" tabindex="0" role="group" aria-label="Interactive physical floor plan. Select a rack for ports or an overhead piece for lanes. Drag to pan, wheel to zoom; Escape returns to the overview."></svg><div class="canvas-key"><span class="key-source">● From / Reference</span><span class="key-target">● To</span><span id="canvas-wire-count"></span></div></div><aside class="canvas-inspector" aria-label="Cabling selection"><div id="canvas-selection"></div><div id="canvas-equipment"></div><div id="canvas-actions"></div><div id="canvas-overhead" hidden></div></aside></div>`;
  $('#wiring>.workflow-tabs').after(root);$('#wiring>.workflow-tabs').hidden=true;
  const selection=$('#canvas-selection'),equipment=$('#canvas-equipment'),actions=$('#canvas-actions');
  const overheadEditor=$('#section-editor').closest('article');$('#canvas-overhead').append(overheadEditor);
  let selectedRack='',reference='',target='',peerKey='',role='a',a='',b='',search='',deviceQuery='',expandedDevice='';
  const tf=()=>$('#template-form'),wf=()=>$('#wire-form');
  const kind=d=>d.kind[0].toUpperCase()+d.kind.slice(1);
  const entityForDevice=id=>{const d=nodes().get(id);return d?.rackId||'@'+id;};
  const entities=()=>[...(world?.racks||[]),...(world?.devices||[]).filter(d=>!d.rackId).map(d=>({id:'@'+d.id,name:d.name,position:d.position,external:true}))];
  function popup(id,title){const dialog=document.createElement('dialog');dialog.id=id;dialog.className='workspace-dialog';dialog.innerHTML='<div class="dialog-header"><h2>'+title+'</h2><button type="button" data-dismiss="'+id+'" aria-label="Close '+title+'">×</button></div><div class="workspace-dialog-body"></div>';document.body.append(dialog);return dialog;}
  const planDialog=popup('plan-dialog','Review wiring'),styleDialog=popup('style-dialog','Cable style'),draftDialog=popup('draft-dialog','Connections'),portDialog=popup('port-dialog','Physical ports');
  planDialog.querySelector('.workspace-dialog-body').append($('#plan'));
  planDialog.append($('#plan .actions'));
  const cableDialog=popup('connection-dialog','Edit cable');let connectionEdit=null;
  function editConnection(source,index){
    const request=(source==='plan'?planRequests():draft)[index];if(!request)return;
    const row=source==='plan'?CableFlowReview.rows(state.plan).find(r=>r.index===index):null;
    const style=row?.wire||CableFlowReview.effective(world,request),media=CableFlowReview.compatibleMedia(world,request);
    connectionEdit={source,index,request,planId:state.planId};
    cableDialog.querySelector('.workspace-dialog-body').innerHTML=`<p class="connection-endpoints">${esc(portName(request.a))}<br>→ ${esc(portName(request.b))}</p><div id="connection-edit-error" role="alert" hidden></div><form id="connection-edit-form"><label>Cable preset<select name="preset"><option value="">Custom</option>${(state.presets||[]).filter(p=>media.includes(p.medium)).map(p=>`<option value="${esc(p.id)}">${esc(p.name)}</option>`).join('')}</select></label><div class="pair"><label>Cable type<select name="medium">${['UTP','Fibre','QFibre','FC'].map(m=>`<option value="${m}" ${m===style.medium?'selected':''} ${media.includes(m)?'':'disabled'}>${m}${media.includes(m)?'':' — incompatible ports'}</option>`).join('')}</select></label><label>Role<select name="role">${[['Any','Shared'],['Primary','Primary'],['Backup','Backup']].map(([value,label])=>`<option value="${value}" ${(style.role||'Any')===value?'selected':''}>${label}</option>`).join('')}</select></label></div><label>Color<input name="color" type="color" value="${esc(style.color)}"></label><p class="muted">${media.length?'Both ports support: '+esc(media.join(', '))+'. The route and total will be checked again.':'These ports have no compatible cable or purchasable module. Choose different ports in the workspace.'}</p><div class="actions"><button type="button" data-dismiss="connection-dialog">Cancel</button><button type="submit" ${media.length?'':'disabled'}>${source==='plan'?'Recheck connection':'Save connection'}</button></div></form>`;
    const f=$('#connection-edit-form'),preset=(state.presets||[]).find(p=>p.medium===style.medium&&p.color.toUpperCase()===style.color.toUpperCase()&&(p.role||'Any')===(style.role||'Any'));if(preset)f.preset.value=preset.id;
    const valid=()=>f.querySelector('[type=submit]').disabled=!media.includes(f.medium.value)||state.busy;
    f.preset.addEventListener('change',()=>{const p=state.presets.find(p=>p.id===f.preset.value);if(p){f.medium.value=p.medium;f.color.value=p.color;f.elements.role.value=p.role||'Any';}valid();});
    for(const name of ['medium','role','color'])f.elements[name].addEventListener('input',()=>{f.preset.value='';valid();});
    f.addEventListener('submit',async e=>{
      e.preventDefault();const error=$('#connection-edit-error');error.hidden=true;
      try{
        if(state.busy)throw Error('Wait for the current operation to finish.');
        if(!media.includes(f.medium.value))throw Error('Choose a cable supported by both ports.');
        f.querySelector('[type=submit]').disabled=true;
        const updated=CableFlowReview.edit(world,request,{medium:f.medium.value,color:f.color.value,role:f.elements.role.value});
        if(source==='plan'){
          if(!state.plan||state.planId!==connectionEdit.planId)throw Error('The preview changed. Close this editor and reopen the connection.');
          const requests=planRequests();requests[index]=updated;await recheckPlan(requests);
        }else{
          if(draft[index]!==request)throw Error('The draft changed. Reopen the connection.');
          draft[index]=updated;renderDraft();
        }
        cableDialog.close();
      }catch(ex){error.textContent=ex.message;error.hidden=false;valid();}
    });
    cableDialog.showModal();valid();
  }
  let panelDevice='',panelLayout=null,panelBox=null,panelDrag=null;
  portDialog.querySelector('.workspace-dialog-body').innerHTML='<div class="port-panel-toolbar"><div><strong id="port-panel-name"></strong><small id="port-panel-hint">Select a socket · Drag to pan · Wheel to zoom</small></div><button data-panel="out" aria-label="Zoom out port panel">−</button><button data-panel="in" aria-label="Zoom in port panel">+</button><button data-panel="fit">Fit panel</button></div><div class="port-panel-stage"><svg id="port-panel" role="group" aria-label="Physical device port panel" tabindex="0"></svg></div><div id="port-panel-detail" aria-live="polite">Choose an available port.</div>';
  const panel=portDialog.querySelector('#port-panel');
  const removeDialog=popup('server-remove-dialog','Disconnect server cables');let serverRemoval=null;
  function localSanCables(){const pp=ports(),nn=nodes(),san=k=>k==='storagebox'||k==='storageswitch'||k==='hba';return world.wires.filter(w=>{const x=nn.get(pp.get(w.a)?.deviceId),y=nn.get(pp.get(w.b)?.deviceId);return x?.rackId===selectedRack&&y?.rackId===selectedRack&&san(x.kind)&&san(y.kind)&&(x.kind==='storageswitch')!==(y.kind==='storageswitch');});}
  function localServerCables(){const pp=ports(),nn=nodes();return world.wires.filter(w=>{const x=nn.get(pp.get(w.a)?.deviceId),y=nn.get(pp.get(w.b)?.deviceId);return x?.rackId===selectedRack&&y?.rackId===selectedRack&&(x.kind==='server'&&y.kind==='switch'||y.kind==='server'&&x.kind==='switch');});}
  function panelView(){if(panelBox)panel.setAttribute('viewBox',`${panelBox.x} ${panelBox.y} ${panelBox.w} ${panelBox.h}`);}
  function panelZoom(f,cx=.5,cy=.5){if(!panelBox)return;const w=Math.max(150,Math.min(panelLayout.width*3,panelBox.w/f)),h=w*panelBox.h/panelBox.w;panelBox={x:panelBox.x+(panelBox.w-w)*cx,y:panelBox.y+(panelBox.h-h)*cy,w,h};panelView();}
  function panelFit(){const ratio=Math.max(1,panel.clientWidth)/Math.max(1,panel.clientHeight),w=Math.max(panelLayout.width,panelLayout.height*ratio);panelBox={x:(panelLayout.width-w)/2,y:(panelLayout.height-w/ratio)/2,w,h:w/ratio};panelView();}
  function choosePort(id){const p=ports().get(id);if(!p||p.cableId>=0||draft.some(w=>w.a===id||w.b===id))return;const end=role==='b'?'b':'a';if(end==='a')a=p.id;else b=p.id;wf()[end+'Device'].value=p.deviceId;populatePorts(end);wf()[end+'Port'].value=p.id;if(end==='a')role='b';portDialog.close();refresh();}
  function openPanel(id){
    const d=nodes().get(id);if(!d)return;panelDevice=id;const ps=world.ports.filter(p=>p.deviceId===id);panelLayout=CableFlowPortGeometry.layout(ps,d,world.racks.find(r=>r.id===d.rackId));
    $('#port-panel-name').textContent=d.name+' · '+d.model;$('#port-panel-detail').textContent='Choose an available port.';
    panel.innerHTML=`<rect class="device-face" x="5" y="5" width="${panelLayout.width-10}" height="${panelLayout.height-10}" rx="12"/>`+panelLayout.ports.map(({port:p,x,y})=>{const occupied=p.cableId>=0||draft.some(w=>w.a===p.id||w.b===p.id),name=p.label||'Port '+(p.index+1);return `<g class="panel-socket ${p.family<0?'copper':'optical'} ${occupied?'occupied':''} ${p.id===a?'source':''} ${p.id===b?'target':''}" data-panel-port="${esc(p.id)}" transform="translate(${x} ${y})" tabindex="${occupied?-1:0}" role="button" aria-disabled="${occupied}" aria-label="${esc(name)}, ${esc(p.medium)}${occupied?', occupied':''}"><title>${esc(name)} · ${esc(p.medium)}${p.cableId>=0?' · Cable #'+p.cableId:''}</title><rect class="socket-hit" x="-23" y="-17" width="46" height="45"/><rect class="socket-body" x="-18" y="-13" width="36" height="26" rx="${p.family<0?2:0}"/>${p.family<0?'<path class="socket-detail" d="M-10 -5h20v7H6v5H-6V2h-4z"/>':'<path class="socket-detail" d="M-12 -7h24v14h-24zM0 -7v14"/>'}<text y="27" text-anchor="middle">${p.index+1}</text></g>`;}).join('');
    portDialog.showModal();panelFit();
  }
  panel.addEventListener('pointerdown',e=>{if(e.button!==0)return;panelDrag={x:e.clientX,y:e.clientY,box:{...panelBox},port:e.target.closest('[data-panel-port]')?.dataset.panelPort};panel.setPointerCapture(e.pointerId);});
  panel.addEventListener('pointermove',e=>{const id=e.target.closest('[data-panel-port]')?.dataset.panelPort,p=ports().get(id);if(p)$('#port-panel-detail').textContent=(p.label||'Port '+(p.index+1))+' · '+p.medium+' · '+(p.speed*5)+' Gbps'+(p.cableId>=0?' · Cable #'+p.cableId:' · Available');if(!panelDrag)return;const r=panel.getBoundingClientRect();panelBox={...panelDrag.box,x:panelDrag.box.x-(e.clientX-panelDrag.x)*panelDrag.box.w/r.width,y:panelDrag.box.y-(e.clientY-panelDrag.y)*panelDrag.box.h/r.height};panelView();});
  panel.addEventListener('pointerup',e=>{const drag=panelDrag;panelDrag=null;if(drag&&Math.hypot(e.clientX-drag.x,e.clientY-drag.y)<5&&drag.port)choosePort(drag.port);});
  panel.addEventListener('pointercancel',()=>panelDrag=null);
  panel.addEventListener('wheel',e=>{e.preventDefault();const r=panel.getBoundingClientRect();panelZoom(e.deltaY<0?1.2:1/1.2,(e.clientX-r.left)/r.width,(e.clientY-r.top)/r.height);},{passive:false});
  panel.addEventListener('keydown',e=>{const id=e.target.closest('[data-panel-port]')?.dataset.panelPort;if(id&&(e.key==='Enter'||e.key===' ')){e.preventDefault();choosePort(id);}else if(e.key==='+'||e.key==='='){e.preventDefault();panelZoom(1.2);}else if(e.key==='-'){e.preventDefault();panelZoom(1/1.2);}else if(e.key==='Home'){e.preventDefault();panelFit();}});
  function showPlan(){if(state.plan&&!planDialog.open)planDialog.showModal();if(!state.plan&&!state.busy&&planDialog.open)planDialog.close();}
  function showOverhead(value){root.classList.toggle('editing-overhead',value);$('#canvas-overhead').hidden=!value;root.querySelector('[data-canvas=back]').hidden=!value;$('#canvas-step').textContent=value?(hookView?'Overhead hooks':'Overhead lanes'):a?'Choose destination port':'Cabling workspace';$('#canvas-hint').textContent=value?(hookView?'Select a numbered hook. Esc returns to the overview.':'Select a numbered lane. Esc returns to the overview.'):'Select a rack for ports or an overhead piece for hooks and lanes.';}
  function paintSelection(){
    const pick=(end,label,id)=>`<button type="button" class="pick-card ${role===end?'picking':''}" data-pick="${end}"><small>${label}</small><strong>${esc(id?portName(id):'Select a physical port')}</strong></button>`;
    const preset=state.presets?.find(p=>p.id===wf().preset.value);
    selection.innerHTML=`<h2>Connect equipment</h2><div class="endpoint-choices">${pick('a','From',a)}${pick('b','To',b)}</div><button id="visual-style" class="style-choice">${esc(preset?.name||wf().medium.value)} · ${esc(wf().color.value)} · ${esc(wf().elements.role.value==='Any'?'Shared':wf().elements.role.value)}</button>`;
    styleDialog.querySelector('.workspace-dialog-body').innerHTML=`<div class="medium-buttons" role="group" aria-label="Cable role">${[['Any','Shared'],['Primary','Primary'],['Backup','Backup']].map(([value,label])=>`<button data-wire-role="${value}" aria-pressed="${wf().elements.role.value===value}">${label}</button>`).join('')}</div><div class="preset-palette">${(state.presets||[]).map(p=>`<button type="button" data-palette="${esc(p.id)}" class="${wf().preset.value===p.id?'selected':''}" aria-label="${esc(p.name)}"><i data-color="${esc(p.color)}"></i><span>${esc(p.name)}<small>${esc(p.medium)} · ${esc(p.role||'Shared')}</small></span></button>`).join('')}</div><label class="custom-color">Custom color<input id="visual-color" type="color" value="${esc(wf().color.value)}"></label><div class="medium-buttons" role="group" aria-label="Cable medium">${['UTP','Fibre','QFibre','FC'].map(m=>`<button data-medium="${m}" aria-pressed="${wf().medium.value===m}">${m}</button>`).join('')}</div>`;
    draftDialog.querySelector('.workspace-dialog-body').innerHTML=`<div class="visual-draft">${draft.map((w,i)=>`<div><span class="swatch" data-color="${esc(w.color)}"></span><span>${esc(portName(w.a))}<small>→ ${esc(portName(w.b))}</small></span><button data-edit-draft="${i}" aria-label="Change cable for draft connection ${i+1}">Edit cable</button><button data-route-draft="${i}" aria-label="Choose route for connection ${i+1}">Route</button><button data-remove="${i}" aria-label="Remove connection ${i+1}">×</button></div>`).join('')}</div>`;
    actions.innerHTML=`${draft.length?`<button id="visual-drafts">${draft.length} connections</button><button id="visual-review-custom" class="primary-action" ${state.busy?'disabled':''}>Review wiring</button>`:''}<button id="visual-add" class="primary-action" ${!a||!b||a===b||state.busy?'disabled':''}>Add connection</button>`;
    document.querySelectorAll('#style-dialog [data-color],#draft-dialog [data-color]').forEach(n=>{if(/^#[0-9a-f]{6}$/i.test(n.dataset.color))n.style.backgroundColor=n.dataset.color;});
  }
  let suggested=new Map(),copyRevision=0;
  async function copyHere(){
    const request=++copyRevision,source=reference,destination=selectedRack,snapshot=world;
    if(!source||source===destination)return;
    target='';suggested.clear();refresh();
    const response=await fetch('/cableflow/api/template-peers?'+new URLSearchParams({source,target:destination}));
    const matches=await response.json();
    if(request!==copyRevision||reference!==source||selectedRack!==destination)return;
    if(snapshot!==world)throw Error('The captured equipment changed. Select the destination again.');
    if(!response.ok)throw Error(matches.error||'Unable to check neighbouring switches.');
    target=destination;tf().targetRack.value=target;
    suggested=new Map(Object.entries(matches));
    for(const select of tf().querySelectorAll('[data-peer]')){
      const id=select.dataset.peer;
      select.value=suggested.get(id)||id;
    }
    refresh();
  }
  function peerCard(select){
    const id=select.dataset.peer,node=nodes().get(select.value);
    const label=suggested.get(id)===select.value?'Matching neighbour':select.value===id?'Original switch':'Selected switch';
    const free=world.ports.filter(p=>p.deviceId===select.value&&p.cableId<0).length;
    return `<button type="button" class="pick-card" data-pick-peer="${esc(id)}"><small>${esc(nodes().get(id)?.name)} →</small><strong>${esc(node?.name||'Select switch on map')}</strong><small>${label} · ${free} free ports</small></button>`;
  }
  function paintEquipment(){
    const entity=entities().find(r=>r.id===selectedRack);
    if(!entity){equipment.innerHTML='<div class="selection-empty">Select a rack on the map to inspect its devices and ports.</div>';return;}
    const items=world.devices.filter(d=>d.rackId===selectedRack||'@'+d.id===selectedRack).sort((a,b)=>b.position.y-a.position.y||a.name.localeCompare(b.name,undefined,{numeric:true}));
    const allowed=role==='peer'?new Set([...tf().querySelector(`[data-peer="${CSS.escape(peerKey)}"]`)?.options||[]].map(o=>o.value)):null;
    const ref=world.racks.find(r=>r.id===reference);
    const peers=[...tf().querySelectorAll('[data-peer]')];
    equipment.innerHTML=`<h3>${esc(entity.name)}</h3>${entity.external?'':`<div class="rack-copy-actions"><button id="visual-reference">${selectedRack===reference?'Clear reference':'Use as wiring reference'}</button>${ref&&selectedRack!==reference&&selectedRack!==target&&role!=='peer'?`<button id="visual-copy-target">Copy ${esc(ref.name)} wiring here</button>`:''}</div>`}${reference&&target?`<details class="copy-peer-options" ${selectedRack===target?'open':''}><summary>Distribution switches · ${esc(ref?.name)} → ${esc(world.racks.find(r=>r.id===target)?.name)}</summary>${peers.map(peerCard).join('')}<button id="visual-review-template" ${state.busy||peers.some(s=>!s.value)?'disabled':''}>Review copied wiring</button></details>`:''}${!entity.external&&items.some(d=>d.kind==='storageswitch')?`<div class="rack-server-actions"><button id="visual-san-connect" title="Box → ports 1.. of both storage switches; servers top→bottom: HBA 1 → upper switch, HBA 2 → lower switch, from the last port down" ${state.busy?'disabled':''}>SAN wiring</button><button id="visual-san-disconnect" ${state.busy||!localSanCables().length?'disabled':''}>Disconnect SAN</button>${state.shortcuts?.sanRack&&state.shortcuts.sanRack!=='None'?`<small>In game: ${esc(state.shortcuts.sanRack)} while aiming at a SAN rack</small>`:''}</div>`:''}${!entity.external&&items.some(d=>d.kind==='server')?`<div class="rack-server-actions"><button type="button" data-server-order title="Which server receives switch port 1">${state.bottomUp?'Order: bottom → top':'Order: top → bottom'}</button><button id="visual-servers-connect" ${state.busy?'disabled':''}>Connect servers</button><button id="visual-servers-disconnect" ${state.busy||!localServerCables().length?'disabled':''}>Disconnect servers</button>${state.shortcuts?.serverRack&&state.shortcuts.serverRack!=='None'?`<small>In game: ${esc(state.shortcuts.serverRack)} while aiming at a rack</small>`:''}</div>`:''}<input id="canvas-device-search" type="search" placeholder="Find device…" aria-label="Find device in selected rack" value="${esc(deviceQuery)}"><div class="equipment-list">${items.map(d=>`<details class="equipment-card" data-equipment="${esc(d.id)}" data-equipment-search="${esc((d.name+' '+d.model).toLowerCase())}" ${expandedDevice===d.id?'open':''} ${deviceQuery&&!(d.name+' '+d.model).toLowerCase().includes(deviceQuery)?'hidden':''}><summary><strong>${esc(d.name)}</strong><small>${esc(kind(d))} · ${esc(d.model)}</small></summary>${role==='peer'?`<button data-choose-peer="${esc(d.id)}" ${allowed?.has(d.id)?'':'disabled'}>Use switch</button>`:physicalPreview(d)}</details>`).join('')||'<p class="muted">This rack is empty.</p>'}</div>`;
  }
  function physicalPreview(d){
    const ps=world.ports.filter(p=>p.deviceId===d.id),l=CableFlowPortGeometry.layout(ps,d,world.racks.find(r=>r.id===d.rackId));
    return `<button type="button" class="open-port-panel" data-open-panel="${esc(d.id)}" aria-label="Choose physical port on ${esc(d.name)}"><svg viewBox="0 0 ${l.width} ${l.height}" aria-hidden="true">${l.ports.map(({port:p,x,y})=>`<rect class="socket-body ${p.cableId>=0?'occupied':''}" x="${x-18}" y="${y-13}" width="36" height="26"/>`).join('')}</svg><span>Choose port on panel <small>${ps.filter(p=>p.cableId<0).length} of ${ps.length} available</small></span></button>`;
  }
  function refresh(){if(!world)return;paintSelection();paintEquipment();showOverhead(!!selectedSection);window.CableFlowOverhead?.render();}
  function pickRack(id){if(!entities().some(r=>r.id===id))return;window.CableFlowOverhead?.clear(false);if(selectedRack!==id){deviceQuery='';expandedDevice='';}selectedRack=id;refresh();}
  const onClick=guard(async e=>{
    const el=e.target.closest('button');if(!el||el.disabled)return;
    if(el.dataset.pick){role=el.dataset.pick;peerKey='';refresh();}
    if(el.id==='visual-reference'){copyRevision++;role=a?'b':'a';peerKey='';reference=reference===selectedRack?'':selectedRack;target='';if(reference){tf().referenceRack.value=reference;peerMapping();}refresh();}
    if(el.id==='visual-copy-target')await copyHere();
    if(el.dataset.pickPeer){role='peer';peerKey=el.dataset.pickPeer;selectedRack='';refresh();}
    if(el.dataset.choosePeer){const select=tf().querySelector(`[data-peer="${CSS.escape(peerKey)}"]`);if(select&&[...select.options].some(o=>o.value===el.dataset.choosePeer)){select.value=el.dataset.choosePeer;role=a?'b':'a';peerKey='';pickRack(target);}}
    if(el.dataset.openPanel)openPanel(el.dataset.openPanel);
    if(el.id==='visual-servers-connect')await post('rack-servers',{rack:selectedRack,action:'connect'});
    if(el.id==='visual-san-connect')await post('san-rack',{rack:selectedRack});
    if(el.id==='visual-servers-disconnect'){
      serverRemoval={rack:selectedRack,cables:localServerCables().map(w=>w.id)};
      removeDialog.querySelector('h2').textContent='Disconnect server cables';
      removeDialog.querySelector('.workspace-dialog-body').innerHTML=`<p>Disconnect ${serverRemoval.cables.length} server cables in ${esc(entities().find(r=>r.id===selectedRack)?.name)}?</p><p class="muted">Switch uplinks stay connected. Cables are removed without a refund; installed modules remain.</p><div class="actions"><button data-dismiss="server-remove-dialog">Cancel</button><button id="visual-servers-remove-confirm" class="remove-connection">Disconnect server cables</button></div>`;removeDialog.showModal();
    }
    if(el.id==='visual-san-disconnect'){
      serverRemoval={rack:selectedRack,cables:localSanCables().map(w=>w.id),scope:'san'};
      removeDialog.querySelector('h2').textContent='Disconnect SAN cables';
      removeDialog.querySelector('.workspace-dialog-body').innerHTML=`<p>Disconnect ${serverRemoval.cables.length} SAN cables in ${esc(entities().find(r=>r.id===selectedRack)?.name)}?</p><p class="muted">Storage box and HBA cables to the storage switches are removed without a refund. Storage assignments on the box are not changed.</p><div class="actions"><button data-dismiss="server-remove-dialog">Cancel</button><button id="visual-servers-remove-confirm" class="remove-connection">Disconnect SAN cables</button></div>`;removeDialog.showModal();
    }
    if(el.id==='visual-servers-remove-confirm'&&serverRemoval){await post('rack-servers',{...serverRemoval,action:'disconnect'});removeDialog.close();serverRemoval=null;}
    if(el.dataset.panel){if(el.dataset.panel==='fit')panelFit();else panelZoom(el.dataset.panel==='in'?1.25:.8);}
    if(el.dataset.choosePort){const p=ports().get(el.dataset.choosePort);if(!p||p.cableId>=0)return;const end=role==='b'?'b':'a';if(end==='a')a=p.id;else b=p.id;wf()[end+'Device'].value=p.deviceId;populatePorts(end);wf()[end+'Port'].value=p.id;if(end==='a')role='b';refresh();}
    if(el.dataset.palette){styleDialog.close();const p=state.presets.find(p=>p.id===el.dataset.palette);wf().preset.value=p.id;wf().medium.value=p.medium;wf().reference.value='';populateStyles();wf().color.value=p.color;wf().elements.role.value=p.role||'Any';refresh();}
    if(el.dataset.wireRole){wf().elements.role.value=el.dataset.wireRole;refresh();}
    if(el.dataset.medium){wf().medium.value=el.dataset.medium;wf().preset.value='';populateStyles();refresh();}
    if(el.id==='visual-review-template'){if(reference&&target)tf().requestSubmit();}
    if(el.id==='visual-add'){wf().requestSubmit();a='';b='';role='a';refresh();}
    if(el.id==='visual-review-custom'){draftDialog.close();await post('preview',{wires:draft});}
    if(el.id==='visual-style')styleDialog.showModal();if(el.id==='visual-drafts')draftDialog.showModal();if(el.dataset.dismiss)document.getElementById(el.dataset.dismiss)?.close();
    if(el.dataset.canvas){const map=window.CableFlowOverhead;if(el.dataset.canvas==='fit')map?.fit();else if(el.dataset.canvas==='back')map?.clear();else map?.zoom(el.dataset.canvas==='in'?1.25:.8);}
  });
  for(const node of [root,styleDialog,draftDialog,planDialog,portDialog,removeDialog,cableDialog])node.addEventListener('click',onClick);
  const onInput=e=>{if(e.target.id==='visual-color'){wf().color.value=e.target.value;wf().preset.value='';}if(e.target.id==='canvas-search'){search=e.target.value.trim().toLowerCase();window.CableFlowOverhead?.render();}if(e.target.id==='canvas-device-search'){deviceQuery=e.target.value.trim().toLowerCase();equipment.querySelectorAll('[data-equipment]').forEach(n=>n.hidden=!n.dataset.equipmentSearch.includes(deviceQuery));}};
  root.addEventListener('input',onInput);styleDialog.addEventListener('input',onInput);
  equipment.addEventListener('toggle',e=>{if(e.target.matches('[data-equipment]')&&e.target.open){expandedDevice=e.target.dataset.equipment;equipment.querySelectorAll('[data-equipment]').forEach(n=>{if(n!==e.target)n.open=false;});}},true);
  document.addEventListener('click',e=>{if(e.target.closest('[data-remove]'))queueMicrotask(refresh);});
  window.CableFlowWorkspace={refresh,showPlan,showOverhead,pickRack,editConnection,selection:()=>({selectedRack,reference,target,a,b,search,entities:entities()})};refresh();
})();
