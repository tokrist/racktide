'use strict';
if(window.parent!==window){
  document.documentElement.dataset.embedded='true';
  const parentRoot=window.parent.document.documentElement;
  const syncTheme=()=>document.documentElement.dataset.theme=parentRoot.dataset.theme||'dark';
  syncTheme();new MutationObserver(syncTheme).observe(parentRoot,{attributes:true,attributeFilter:['data-theme']});
}
const $=s=>document.querySelector(s),esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
let token='',state={},world=null,revision=-1,view='wiring',selectedSection='',selectedLane='',draft=[],lastPlan='',lastBusy=false,retryAt=0;
let lookupWorld,lookupNodes,lookupPorts;
function lookups(){if(lookupWorld!==world){lookupWorld=world;lookupNodes=new Map((world?.devices||[]).map(d=>[d.id,d]));lookupPorts=new Map((world?.ports||[]).map(p=>[p.id,p]));}}
const nodes=()=>{lookups();return lookupNodes;},ports=()=>{lookups();return lookupPorts;};
const portName=id=>{const p=ports().get(id);return p?`${nodes().get(p.deviceId)?.name||p.deviceId} · ${p.index+1}`:id;};
const options=(items,selected)=>items.map(([id,text])=>`<option value="${esc(id)}" ${id===selected?'selected':''}>${esc(text)}</option>`).join('');
function showError(message){$('#error').textContent=message||'';$('#error').hidden=!message;}
async function requestJson(path,body,signal){
  const r=await fetch('/cableflow/api/'+path,{method:'POST',headers:{'Content-Type':'application/json','X-CableFlow-Token':token},body:JSON.stringify(body),signal});
  const data=await r.json();if(!r.ok)throw Error(data.error||'Request failed');
  return data;
}
async function post(path,body={}){showError('');await requestJson(path,body);state.busy=true;$('#apply').disabled=true;$('#rescan').disabled=true;}
function guard(fn){return async e=>{try{await fn(e);}catch(error){showError(error.message);}};}
function populate(){
  const saved={};for(const id of ['template-form','wire-form'])for(const el of $('#'+id).elements)if(el.name)saved[id+'/'+el.name]=el.value;
  const rackItems=[...world.racks].sort((a,b)=>a.name.localeCompare(b.name,undefined,{numeric:true})).map(r=>[r.id,r.name]);
  const tf=$('#template-form');tf.referenceRack.innerHTML=options(rackItems);tf.targetRack.innerHTML=options(rackItems,rackItems[1]?.[0]);
  const deviceItems=[...world.devices].sort((a,b)=>a.name.localeCompare(b.name,undefined,{numeric:true})).map(d=>[d.id,`${d.name} · ${d.kind}`]);
  const f=$('#wire-form');f.aDevice.innerHTML=options(deviceItems);f.bDevice.innerHTML=options(deviceItems,deviceItems[1]?.[0]);
  for(const id of ['template-form','wire-form'])for(const el of $('#'+id).elements)if(el.name&&saved[id+'/'+el.name]&&[...el.options||[]].some(o=>o.value===saved[id+'/'+el.name]))el.value=saved[id+'/'+el.name];
  for(const end of ['a','b'])populatePorts(end);
  for(const end of ['a','b'])if([...f[end+'Port'].options].some(o=>o.value===saved['wire-form/'+end+'Port']))f[end+'Port'].value=saved['wire-form/'+end+'Port'];
  populateStyles();peerMapping();renderOverhead();drawMap($('#route-map'),false);$('#loading').hidden=true;setView(view);window.CableFlowWorkspace?.refresh();
}
function populatePorts(end){const f=$('#wire-form'),id=f[end+'Device'].value;f[end+'Port'].innerHTML=options(world.ports.filter(p=>p.deviceId===id&&p.cableId<0).map(p=>[p.id,`${p.index+1} · ${p.medium}${p.moduleId<0&&p.family>=0?' cage':''}`]));populateStyles();}
function populateStyles(){const f=$('#wire-form'),old=f.reference.value,medium=f.medium.value;f.reference.innerHTML=options([['','None'],...world.wires.filter(w=>w.medium===medium&&/^#[0-9a-f]{6}$/i.test(w.color)).map(w=>[String(w.id),`#${w.id} · ${portName(w.a)} ↔ ${portName(w.b)} · ${w.color}`])],old);styleSelected();}
function styleSelected(){const w=world.wires.find(w=>String(w.id)===$('#wire-form').reference.value);if(w)$('#wire-form').color.value=w.color;}
function peerMapping(){
  const saved=new Map([...$('#peer-mapping').querySelectorAll('[data-peer]')].map(s=>[s.dataset.peer,s.value]));
  const reference=$('#template-form').referenceRack.value,pp=ports(),nn=nodes(),peers=new Set();
  for(const w of world.wires){const a=nn.get(pp.get(w.a)?.deviceId),b=nn.get(pp.get(w.b)?.deviceId);if(a?.rackId===reference&&b?.rackId!==reference)peers.add(b?.id);if(b?.rackId===reference&&a?.rackId!==reference)peers.add(a?.id);}
  $('#peer-mapping').innerHTML=[...peers].filter(Boolean).map(id=>{const d=nn.get(id);return `<label>Distribution peer: ${esc(d.name)}<select data-peer="${esc(id)}">${options(world.devices.filter(n=>n.kind===d.kind&&n.model===d.model&&n.rackId!==reference).map(n=>[n.id,n.name]),saved.get(id)||id)}</select></label>`;}).join('');
}
function setView(next){if(next==='overhead')next='wiring';view=next;document.documentElement.dataset.cableView=next;for(const name of ['wiring','overhead','presets'])$('#'+name).hidden=!world||view!==name;document.querySelectorAll('[data-view]').forEach(b=>b.setAttribute('aria-current',b.dataset.view===view?'page':'false'));}
function orderLabels(){document.querySelectorAll('[data-server-order]').forEach(n=>n.textContent=state.bottomUp?'Order: bottom → top':'Order: top → bottom');}
// Keep display geometry out of the draft requests sent for review. Changing
// a draft's cable replaces its request object, dropping the old path.
const draftRoutes=new WeakMap();
function draftWire(request){
  const saved=draftRoutes.get(request);
  return saved&&saved.revision===revision&&saved.settings===state.routeSettings?saved.wire:request;
}
function renderDraft(){
  $('#draft').innerHTML=draft.map((w,i)=>`<p>${esc(portName(w.a))} ↔ ${esc(portName(w.b))} <button type="button" data-route-draft="${i}">${w.via?.length?`${w.via.length} waypoints`:'Choose route'}</button> <button type="button" data-remove="${i}" aria-label="Remove connection ${i+1}">×</button></p>`).join('');$('#preview-draft').hidden=draft.length===0;window.CableFlowWorkspace?.refresh();
}
function describeRestriction(problem,error){
  const pair=problem?.ruleId&&CableFlowHooks.crossing(world,problem.ruleId);
  if(pair)return pair.name+' · '+error;
  if(problem?.ruleId&&problem.ruleId===problem.holder){
    const hook=CableFlowHooks.get(world,problem.holder);
    if(hook)return hook.name+' · '+error;
  }
  return error;
}
function renderPlan(){
  const p=state.plan;if(!p&&state.busy){window.CableFlowWorkspace?.showPlan();return;}$('#plan').hidden=!p;if(!p){drawMap($('#route-map'),false);window.CableFlowWorkspace?.showPlan();return;}
  $('#plan-summary').textContent=`${p.wires.length} cables · ${p.skipped.length} existing connections skipped`+(p.capacityNote?` · ${p.capacityNote}`:'');
  $('#plan-cost').textContent=world?.designer?'Designer · no charge':'$'+p.cost.toFixed(2);
  const rows=CableFlowReview.rows(p);
  $('#plan-errors').textContent=p.errors.length?`${p.errors.length} connection${p.errors.length===1?' needs':'s need'} changes. Review the cable, route or blocking rule below.`:'';
  $('#plan-rows').innerHTML=rows.map(({request:r,index:i,wire:w,error,problem})=>{
    const style=w||CableFlowReview.effective(world,r),customer=w?.customer||[r.a,r.b].some(id=>nodes().get(ports().get(id)?.deviceId)?.kind==='customer');
    return `<tr data-review-request="${i}" class="${error?'review-invalid':''}"><td>${esc(portName(r.a))}</td><td>${esc(portName(r.b))}</td><td><span class="swatch" data-color="${esc(style.color)}"></span>${esc(style.color)}</td><td>${esc(style.medium||'—')}</td><td>${customer?'Customer':'Non-customer'}</td><td>${esc(style.role==='Any'?'Shared':style.role||'Shared')}</td><td>${w?w.length.toFixed(2)+' m':'—'}</td><td>${w?(w.speed*5).toLocaleString()+' Gbps':'—'}</td><td>${w?w.modules.length:'—'}</td><td><button data-route-request="${i}" ${state.busy?'disabled':''}>${r.via?.length?`${r.via.length} waypoints`:'Edit route'}</button></td><td><button data-edit-request="${i}" aria-label="Change cable for connection ${i+1}" ${state.busy?'disabled':''}>Edit cable</button></td><td><button class="remove-connection" data-remove-request="${i}" aria-label="Remove connection ${i+1}" title="Remove connection" ${state.busy?'disabled':''}><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7h16M9 7V4h6v3M6 7l1 14h10l1-14M10 11v6M14 11v6"/></svg></button></td></tr>${error?`<tr class="review-error"><td colspan="12"><div class="route-rejection"><span>${esc(describeRestriction(problem,error))}</span>${problem?`<button data-route-request="${i}" data-diagnose ${state.busy?'disabled':''}>Show on map</button>${problem.ruleId?`<button data-edit-rule="${esc(problem.ruleId)}" data-blocked-holder="${esc(problem.holder)}" ${state.busy?'disabled':''}>Edit rule</button>`:''}`:''}</div></td></tr>`:''}`;
  }).join('');
  // CSSOM assignment keeps colors out of inline markup and only accepts a
  // six-digit color validated by the planner.
  document.querySelectorAll('[data-color]').forEach(e=>{if(/^#[0-9A-F]{6}$/i.test(e.dataset.color))e.style.backgroundColor=e.dataset.color;});
  drawMap($('#route-map'),false);window.CableFlowWorkspace?.refresh();window.CableFlowWorkspace?.showPlan();
}
function renderOverhead(){
  const query=$('#section-search').value.toLowerCase(),sections=world.sections.filter(s=>s.overhead&&`${s.name} ${s.position.x.toFixed(2)} ${s.position.z.toFixed(2)}`.toLowerCase().includes(query));
  $('#section-list').innerHTML=sections.map(s=>{const r=state.rules?.[s.id];return `<button data-section="${esc(s.id)}" aria-current="${selectedSection===s.id?'page':'false'}">${esc(s.name)}<small>X ${s.position.x.toFixed(2)} / Z ${s.position.z.toFixed(2)} · ${r?`${r.media.join(', ')||'No media'} · ${[r.customer?'Customer':'',r.internal?'Internal':''].filter(Boolean).join(', ')||'No class'}`:'All cables'}</small></button>`;}).join('');
  $('#orphaned').textContent=state.orphanedRules?.length?`${state.orphanedRules.length} saved section rules have no matching placed section. Check moved or removed overhead pieces.`:'';
  drawMap($('#overhead-map'),true);
}
function readRule(f){return {media:[...f.querySelectorAll('[name=media]:checked')].map(e=>e.value),customer:f.trafficClass.value!=='other',internal:f.trafficClass.value!=='customer',role:f.laneRole.value,sameSide:!!f.elements.sameSide?.checked};}
function ruleFields(r,laneId,crossing=false){return `<div class="check-row">${(crossing?['UTP','Fibre','QFibre']:['UTP','Fibre','QFibre','FC']).map(m=>`<label><input type="checkbox" name="media" value="${m}" ${r.media.includes(m)?'checked':''}>${m}</label>`).join('')}</div><div class="cable-class" role="group" aria-label="Cable category">${[['all','All cables',r.customer&&r.internal],['customer','Customer',r.customer&&!r.internal],['other','Non-customer',!r.customer]].map(([value,label,checked])=>`<label><input type="radio" name="trafficClass" value="${value}" ${checked?'checked':''}>${label}</label>`).join('')}</div><div class="cable-class" role="group" aria-label="Lane role">${[['Any','Shared'],['Primary','Primary'],['Backup','Backup']].map(([value,label])=>`<label><input type="radio" name="laneRole" value="${value}" ${(r.role||'Any')===value?'checked':''}>${label}</label>`).join('')}</div>${laneId?`<label class="lane-side"><input type="checkbox" name="sameSide" ${r.sameSide?'checked':''}>Racks on this side only</label>`:''}`;}
let hookView=false;
function selectSection(id,laneId='',layer=''){
  const piece=world.sections.find(s=>s.id===id);
  if(!piece)return;
  const changed=selectedSection!==id,previous=hookView;
  const {items,banks,byId,pairs}=CableFlowHooks.layout(world,id),hook=items.get(laneId),pair=!hook&&byId.get(laneId);
  const lanes=(world.lanes||[]).filter(l=>l.sectionId===id).sort((a,b)=>a.name.localeCompare(b.name,undefined,{numeric:true}));
  const lane=lanes.find(l=>l.id===laneId);
  const height=$('#overhead-height').value;
  const inLayer=banks.some(bank=>Math.abs(bank[0].position.y-Number(height))<=.08);
  hookView=!!items.size&&(hook||pair?true:lane?false:layer?layer==='hooks':
    changed?inLayer||lanes.length<2||height==='all':previous);
  selectedSection=id;selectedLane=laneId;
  const inherited=hook?.lane&&state.rules?.[hook.lane.id]?hook.lane.name:'piece default';
  const r=(pair?state.rules?.[laneId]:hook?CableFlowHooks.rule(hook,state.rules):state.rules?.[laneId]||state.rules?.[id])||
    {media:['UTP','Fibre','QFibre','FC'],customer:true,internal:true};
  $('#section-title').textContent=piece.name+' · X '+piece.position.x.toFixed(2)+' / Z '+piece.position.z.toFixed(2);
  const tabs=items.size&&lanes.length?
    '<div class="hook-tabs"><button data-plane="hooks" aria-pressed="'+hookView+'">Hooks · '+items.size+'</button>'+
    '<button data-plane="lanes" aria-pressed="'+!hookView+'">Lanes · '+lanes.length+'</button></div>':'';
  const defaults='<button type="button" data-lane-default="true" aria-pressed="'+!laneId+'">Piece default</button>';
  const nav=hookView&&!pair&&banks.some(bank=>bank.length>7)?
    '<button data-scroll-bank="-1" aria-label="Previous hooks">←</button><button data-scroll-bank="1" aria-label="Next hooks">→</button>':'';
  const choices=pair?[pair.a,pair.b].map(h=>'<button data-hook-rule="'+esc(h.id)+'">'+h.name+'</button>').join(''):
    hookView?banks.map(bank=>'<div class="hook-bank">'+bank.map(h=>
    '<button data-hook-rule="'+esc(h.id)+'" aria-label="Select '+items.get(h.id).name+'" aria-pressed="'+(laneId===h.id)+
    '" class="'+(state.rules?.[h.id]?'has-rule':'')+'">'+items.get(h.id).label+'</button>').join('')+'</div>').join(''):
    lanes.map(l=>'<button type="button" data-lane="'+esc(l.id)+'" aria-pressed="'+(l.id===laneId)+'">'+esc(l.name)+'</button>').join('');
  const info=pair?'<strong>'+pair.name+'</strong> · '+(state.rules?.[laneId]?'Custom rule':'No extra limits')+
    '<br>'+(lanes.some(l=>state.rules?.[l.id])?'A lane rule requires travel via the clip lanes.':'Both hook rules still apply.'):
    laneId?esc((hook||lane)?.name)+' · '+(state.rules?.[laneId]?'Custom rule':'Inherits '+esc(inherited)):
    hookView&&pairs.length?'Select a hook or a crossing to edit its rule.':hookView?'Select a numbered hook to override its inherited rule.':'Default for lanes without their own rule.';
  $('#section-editor').innerHTML=tabs+'<div class="lane-choices">'+defaults+nav+choices+'</div>'+
    '<form id="rule-form"><p class="muted">'+info+'</p>'+ruleFields(r,lane?.id,pair)+
    '<button type="submit">Save '+(pair?'crossing':hook?'hook':lane?'lane':'piece')+' rule</button>'+
    (laneId&&state.rules?.[laneId]?'<button type="button" id="lane-inherit">'+(pair?'Remove crossing rule':hook?'Inherit rule':'Use piece default')+'</button>':'')+'</form>';
  renderOverhead();
  if(changed||previous!==hookView)window.CableFlowOverhead?.focus(id);
  if(hook){
    const active=$('#section-editor button[aria-pressed=true][data-hook-rule]');
    if(active)scrollBanks(active.offsetLeft-active.parentElement.offsetLeft-active.parentElement.clientWidth/2+active.clientWidth/2);
    window.CableFlowOverhead?.focusHook(hook);
  }
}
function scrollBanks(left){
  for(const row of document.querySelectorAll('.hook-bank'))row.scrollLeft=left;
}
function selectHook(id){const h=CableFlowHooks.get(world,id);if(h)selectSection(h.sectionId,id);}
function selectLane(id){const lane=world?.lanes?.find(l=>l.id===id);if(lane)selectSection(lane.sectionId,id);}
function drawMap(svg,overhead){
  if(overhead&&window.CableFlowOverhead){window.CableFlowOverhead.render();return;}
  if(!world)return;const hh=new Map(world.holders.map(h=>[h.id,h])),pp=ports();const points=[...world.holders.map(h=>h.position),...world.racks.map(r=>r.position)];
  if(!points.length){svg.replaceChildren();return;}const xs=points.map(p=>p.x),zs=points.map(p=>p.z),minX=Math.min(...xs),minZ=Math.min(...zs),scale=Math.min(920/Math.max(1,Math.max(...xs)-minX),460/Math.max(1,Math.max(...zs)-minZ));
  const xy=p=>`${40+(p.x-minX)*scale},${510-(p.z-minZ)*scale}`;
  const sectionPoints=new Map();for(const h of world.holders){if(!sectionPoints.has(h.sectionId))sectionPoints.set(h.sectionId,[]);sectionPoints.get(h.sectionId).push(h.position);}
  let html=world.racks.map(r=>{const [x,y]=xy(r.position).split(',').map(Number);return `<g><rect class="rack" x="${x-10}" y="${y-8}" width="20" height="16"/><text x="${x+12}" y="${y+4}">${esc(r.name)}</text></g>`;}).join('');
  if(overhead)for(const [sectionIndex,s] of world.sections.filter(s=>s.overhead).entries()){
    const positions=new Set(sectionPoints.get(s.id)||[]);
    const segments=[...(typeof routeRails==='function'?routeRails().filter(([a,b])=>positions.has(a)&&positions.has(b)):[]),...world.edges.flatMap(e=>{const a=hh.get(e.a),b=hh.get(e.b);return a?.sectionId===s.id&&b?.sectionId===s.id?[[a.position,b.position]]:[];})];
    const path=segments.map(([a,b])=>`M${xy(a)} L${xy(b)}`).join(' '),[x,y]=xy(s.position).split(',').map(Number),rule=state.rules?.[s.id];
    const access=rule?[rule.media.join(' / ')||'Blocked',rule.customer&&rule.internal?'All leads':rule.customer?'Customer':rule.internal?'Internal':'No leads'].join(' · '):'All cables';
    html+=`<g class="overhead-section ${selectedSection===s.id?'is-selected':''}" data-section="${esc(s.id)}" tabindex="0" role="button" aria-label="${esc(s.name)}"><title>${esc(s.name)} · ${esc(access)}</title><path class="rail ${selectedSection===s.id?'selected':''}" d="${path}"/><path class="rail-hit" d="${path}"/><circle cx="${x}" cy="${y}" r="5" fill="${selectedSection===s.id?'#ffcf6e':'#8195ab'}"/><text class="section-index" x="${x+12}" y="${y+4}">S${sectionIndex+1}</text><text class="section-label" x="${x}" y="${y-18}">${esc(s.name)}</text><text class="section-label section-access" x="${x}" y="${y+24}">${esc(access)}</text></g>`;
  }
  else for(const w of state.plan?.wires||[]){const ps=[pp.get(w.a)?.position,...w.holders.map(id=>hh.get(id)?.position),pp.get(w.b)?.position].filter(Boolean);html+=`<polyline class="wire" stroke="${esc(w.color)}" points="${ps.map(xy).join(' ')}"><title>${esc(portName(w.a))} ↔ ${esc(portName(w.b))}</title></polyline>`;}
  svg.innerHTML=html;
}
// The planner identifies the effective rule, including inherited piece defaults.
let ruleEdit=null;
const ruleDialog=$('#restriction-dialog');
function openRestriction(ruleId,holderId){
  if(state.busy||!ruleId)return;
  const lane=world.lanes?.find(l=>l.id===ruleId);
  const hook=CableFlowHooks.get(world,ruleId),pair=CableFlowHooks.crossing(world,ruleId);
  const piece=world.sections.find(s=>s.id===(pair?.sectionId||hook?.sectionId||lane?.sectionId||ruleId)&&s.overhead);
  const rule=state.rules?.[ruleId];
  if(!piece||!rule)throw Error('This rule is no longer available. Review the connection again.');
  ruleEdit={id:ruleId,revision,routeSettings:state.routeSettings,planId:state.plan?state.planId:null};
  $('#restriction-title').textContent=pair?pair.name+' rule':hook?hook.name+' rule':lane?lane.name+' rule':'Piece default';
  const p=world.holders.find(h=>h.id===holderId)?.position||piece.position;
  $('#restriction-location').textContent=piece.name+' · X '+p.x.toFixed(2)+' / Y '+p.y.toFixed(2)+' / Z '+p.z.toFixed(2);
  $('#restriction-scope').textContent=pair?'Applies in both directions. Both hook rules still apply.':hook?'Applies only to this hook on the current plan and future routes.':lane?'Applies to this lane on the current plan and future routes.':'Applies to shared connectors and all lanes without an override.';
  $('#restriction-fields').innerHTML=ruleFields(rule,lane?.id,pair);
  $('#restriction-error').textContent='';
  rulePending(false);
  ruleDialog.showModal();
}
ruleDialog.addEventListener('cancel',e=>{if(ruleEdit?.saving)e.preventDefault();});
$('#restriction-cancel').addEventListener('click',()=>ruleDialog.close());
ruleDialog.addEventListener('close',()=>{if(!ruleDialog.open)ruleEdit=null;});
function rulePending(pending){
  ruleEdit.saving=pending;
  $('#restriction-fields').disabled=pending;
  $('#restriction-cancel').disabled=pending;
  $('#restriction-save').disabled=pending;
  $('#restriction-save').textContent=pending?'Rechecking…':'Save and recheck';
}
$('#restriction-form').addEventListener('submit',async e=>{
  e.preventDefault();
  if(!ruleEdit||ruleEdit.saving||state.busy)return;
  const {id,revision,routeSettings,planId}=ruleEdit;
  const rule=readRule(e.target);
  rulePending(true);
  try{await post('rule',{id,rule,revision,routeSettings,planId});}
  catch(error){if(ruleEdit){rulePending(false);$('#restriction-error').textContent=error.message;}}
});
function syncRestriction(s){
  if(!ruleEdit||!ruleDialog.open)return false;
  const edit=ruleEdit;
  if(!edit.saving){
    if(!s.ready||s.revision!==edit.revision||s.routeSettings!==edit.routeSettings||
        edit.planId&&s.planId!==edit.planId)ruleDialog.close();
    return false;
  }
  if(s.busy)return true;
  if(s.routeSettings===edit.routeSettings&&s.revision===edit.revision&&s.ready){
    if(!s.error)return true; // a poll already in flight when Save was pressed
    rulePending(false);$('#restriction-error').textContent=s.error;
    return false;
  }
  rulePending(false);ruleDialog.close();
  if(s.ready&&s.routeSettings===edit.routeSettings+1){
    if(selectedSection)selectSection(selectedSection,selectedLane);
    if(routeEdit&&s.revision===edit.revision&&(!edit.planId||s.planId)){
      routeEdit.settings=s.routeSettings;
      if(routeEdit.planId)routeEdit.planId=s.planId;
      redrawEditedRoute(true);
    }
  }
  return false;
}
async function poll(){
  try{
    if(window.parent!==window&&(window.parent.document.documentElement.hasAttribute('data-console-hidden')||window.parent.document.querySelector('#cabling-workspace')?.hidden))return;
    const r=await fetch('/cableflow/api/state?world='+revision);if(!r.ok)throw Error('Game connection unavailable');const s=await r.json();state=s;orderLabels();
    $('#status').textContent=s.status;$('#cancel').hidden=!s.busy;$('#rescan').disabled=s.busy;if(s.error)showError(s.error);else if(lastPlan!==s.planId||lastBusy&&!s.busy)showError('');
    if(!syncRestriction(s))invalidateRoute(s);
    if(s.world){world=s.world;revision=s.revision;populate();}
    renderPresets();
    if(!s.ready&&!s.busy&&Date.now()>retryAt){world=null;revision=-1;setView(view);$('#loading').hidden=false;$('#loading').textContent='Waiting for the loaded game…';retryAt=Date.now()+5000;await post('capture');}
    if(lastPlan!==s.planId||lastBusy!==s.busy&&$('#plan-dialog')?.open)renderPlan();
    lastPlan=s.planId;lastBusy=s.busy;
    const expired=s.expires&&Date.parse(s.expires)<=Date.now();$('#apply').disabled=s.busy||!s.plan?.canApply||expired;$('#expires').textContent=s.plan?expired?'Preview expired':'Preview expires at '+new Date(s.expires).toLocaleTimeString():'';
    if(s.result?.completed&&draft.length){draft=[];renderDraft();}
    document.querySelectorAll('form:not(#connection-edit-form):not(#restriction-form) button[type=submit],#preview-draft').forEach(b=>b.disabled=s.busy);
  }catch(error){$('#status').textContent='Disconnected';showError(error.message);}finally{setTimeout(poll,750);}
}
const planRequests=()=>CableFlowReview.requests(state.plan);
async function recheckPlan(requests){
  const before=planRequests();await post('preview',{wires:requests});
  draft=CableFlowReview.syncDraft(draft,before,requests);renderDraft();
  $('#plan-summary').textContent='Rechecking connections…';$('#plan-cost').textContent='…';
  document.querySelectorAll('#plan-dialog [data-edit-request],#plan-dialog [data-remove-request],#plan-dialog [data-route-request]').forEach(b=>b.disabled=true);
}
document.addEventListener('click',guard(async e=>{
  const b=e.target.closest('button,[data-section]');if(!b||b.disabled)return;
  if(b.dataset.view)setView(b.dataset.view);
  if(b.dataset.serverOrder!==undefined&&!state.busy){const next=!state.bottomUp;await post('server-order',{bottomUp:next});state.bottomUp=next;orderLabels();return;}
  if(b.dataset.workflow){document.querySelectorAll('[data-workflow]').forEach(n=>n.setAttribute('aria-pressed',String(n===b)));$('#template-workflow').hidden=b.dataset.workflow!=='template';$('#custom-workflow').hidden=b.dataset.workflow!=='custom';}
  if(b.dataset.editRule)openRestriction(b.dataset.editRule,b.dataset.blockedHolder);
  if(b.dataset.plane)selectSection(selectedSection,'',b.dataset.plane);
  if(b.dataset.scrollBank){
    const row=$('.hook-bank');
    scrollBanks(row.scrollLeft+Number(b.dataset.scrollBank)*(row.clientWidth-48));
  }
  if(b.dataset.hookRule)selectHook(b.dataset.hookRule);
  if(b.dataset.section)selectSection(b.dataset.section);if(b.dataset.lane)selectLane(b.dataset.lane);if(b.dataset.laneDefault)selectSection(selectedSection);
  if(b.id==='lane-inherit'){await post('rule',{id:selectedLane,inherit:true});delete state.rules[selectedLane];selectSection(selectedSection,selectedLane);}
  if(b.dataset.remove!==undefined){draft.splice(Number(b.dataset.remove),1);renderDraft();}
  if(b.dataset.editDraft!==undefined)window.CableFlowWorkspace?.editConnection('draft',Number(b.dataset.editDraft));
  if(b.dataset.editRequest!==undefined&&!state.busy)window.CableFlowWorkspace?.editConnection('plan',Number(b.dataset.editRequest));
  if(b.dataset.routeDraft!==undefined){
    const request=draft[Number(b.dataset.routeDraft)];
    openRoute(request,(via,exact,wire,pins)=>{
      Object.assign(request,pins);
      request.via=via;request.exactRoute=exact;
      draftRoutes.set(request,{revision,settings:state.routeSettings,wire});
      renderDraft();
    });
  }
  if(b.dataset.routeRequest!==undefined&&!state.busy){
    const i=Number(b.dataset.routeRequest),requests=planRequests(),row=CableFlowReview.rows(state.plan).find(r=>r.index===i);
    openRoute(requests[i],async(via,exact,wire,pins)=>{Object.assign(requests[i],pins);requests[i].via=via;requests[i].exactRoute=exact;await recheckPlan(requests);},row,b.hasAttribute('data-diagnose'));
  }
  if(b.id==='preview-draft')await post('preview',{wires:draft});
  if(b.dataset.removeRequest!==undefined&&!state.busy){const requests=planRequests();requests.splice(Number(b.dataset.removeRequest),1);await recheckPlan(requests);}
  if(b.id==='apply')await post('apply',{planId:state.planId});if(b.id==='cancel')await post('cancel');if(b.id==='rescan')await post('capture');
}));
document.addEventListener('submit',guard(async e=>{e.preventDefault();const f=e.target;if(f.id==='template-form'){const peerOverrides={};document.querySelectorAll('[data-peer]').forEach(s=>peerOverrides[s.dataset.peer]=s.value);await post('template',{referenceRack:f.referenceRack.value,targetRack:f.targetRack.value,peerOverrides});}if(f.id==='wire-form'){draft.push({a:f.aPort.value,b:f.bPort.value,referenceCable:f.reference.value?Number(f.reference.value):null,color:f.color.value,medium:f.medium.value,role:f.elements.role.value});renderDraft();}if(f.id==='rule-form'){const rule=readRule(f);const key=selectedLane||selectedSection;await post('rule',{id:key,rule});state.rules={...state.rules,[key]:rule};selectSection(selectedSection,selectedLane);}}));
$('#template-form').referenceRack.addEventListener('change',peerMapping);for(const end of ['a','b']){$('#wire-form')[end+'Device'].addEventListener('change',()=>populatePorts(end));$('#wire-form')[end+'Port'].addEventListener('change',populateStyles);}$('#wire-form').reference.addEventListener('change',styleSelected);$('#section-search').addEventListener('input',renderOverhead);
$('#wire-form').medium.addEventListener('change',populateStyles);
let lastPresets='';
function renderPresets(){
  const key=JSON.stringify(state.presets||[]);if(key===lastPresets)return;lastPresets=key;
  const select=$('#wire-form').preset,old=select.value;
  select.innerHTML=options([['','Custom'],...(state.presets||[]).map(p=>[p.id,p.name])],old);
  $('#preset-list').innerHTML=(state.presets||[]).map(p=>`<div class="preset-row"><button data-preset-edit="${esc(p.id)}">${esc(p.name)}<small>${esc(p.medium)} · ${esc(p.color)}</small></button><button data-preset-delete="${esc(p.id)}" aria-label="Delete ${esc(p.name)}">×</button></div>`).join('');
}
$('#wire-form').preset.addEventListener('change',()=>{const f=$('#wire-form'),p=state.presets.find(p=>p.id===f.preset.value);if(!p)return;f.medium.value=p.medium;f.reference.value='';populateStyles();f.color.value=p.color;f.elements.role.value=p.role||'Any';});
for(const name of ['color','medium'])$('#wire-form')[name].addEventListener('input',()=>$('#wire-form').preset.value='');
$('#preset-new').addEventListener('click',()=>{$('#preset-form').reset();$('#preset-form').elements.id.value='';$('#preset-form').elements.name.focus();});
$('#preset-form').color.addEventListener('input',()=>$('#preset-form').hex.value=$('#preset-form').color.value.toUpperCase());
$('#preset-form').hex.addEventListener('input',()=>{const f=$('#preset-form');if(/^#[0-9a-f]{6}$/i.test(f.hex.value))f.color.value=f.hex.value;});
document.addEventListener('click',guard(async e=>{const b=e.target.closest('button');if(!b)return;if(b.dataset.presetEdit){const p=state.presets.find(p=>p.id===b.dataset.presetEdit),f=$('#preset-form');f.elements.id.value=p.id;f.elements.name.value=p.name;f.medium.value=p.medium;f.color.value=p.color;f.hex.value=p.color;f.elements.role.value=p.role||'Any';f.elements.name.focus();}if(b.dataset.presetDelete)await post('preset-delete',{id:b.dataset.presetDelete});}));
$('#preset-form').addEventListener('submit',guard(async e=>{e.preventDefault();const f=e.target;await post('preset-save',{id:f.elements.id.value,name:f.elements.name.value,medium:f.medium.value,color:f.hex.value,role:f.elements.role.value});}));
$('#overhead-map').addEventListener('keydown',e=>{if(e.key==='Enter'||e.key===' '){const s=e.target.closest('[data-section]');if(s){e.preventDefault();selectSection(s.dataset.section);}}});
(async()=>{try{const r=await fetch('/cableflow/api/session');token=(await r.json()).token;await poll();}catch(error){showError(error.message);}})();
