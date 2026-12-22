import {kindName,plural,family,assigned,duration,rate,allows,moveVlan,topology,floorLayout,rackFloors,rackFloor,mountFloorPlan,compatibleSnapshotVersion,canReuseSnapshot,lifeState,powerState,supportsPower,allocationRoute,routeLayout,physicalRouteLayout,currentCustomerRoute,duplicateAddresses,navigationPage,routeVlanLabel,portPanelLayout} from './ui.js';
import {mountTopology,mediumLabel,cableRate,bundleRate,placeCableLabels} from './topology.js';
import {sameTopology,topologyOverview,compactTopology} from './layout.js';
import {enhanceColumnTables} from './columns.js';
const $=(s,r=document)=>r.querySelector(s);
const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const pages={racks:'Racks',topology:'Topology',cabling:'Cabling',devices:'Devices',ipam:'Customers & IPAM',rules:'Network rules',ports:'VLAN ports',lifetime:'Lifetime'};
let state,session,pollBusy=false,sessionAt=0,lastError='',mainStamp='',query='',expanded=false,preview,graph,portEditor;
let modalDevice=null,modalTab='general',toastTimer,graphView;
let floorViews=[];
const floorCameras=new Map();
let selectedFloor='all';
let ruleDeviceId=null,rulesTab='subnets',portDeviceId=null;
const settingsSearch={rules:'',ports:''};
const powerBusy=new Set();
let topologyMode='racks';
let topologyFocus=null,pendingRackFocus=null;
const expandedRacks=new Set();
let byDevice=new Map(),byCustomer=new Map(),byRack=new Map(),rackItems=new Map();
let graphInput=null,graphRevision=0;
const graphInventory=links=>topologyOverview(graphInput.devices,links,{mode:topologyMode,expandedRacks,query});
function refreshGraphInput(){
  const next={devices:state.devices.map(d=>({...d,rackName:rack(d.rackId)?.name,customerName:customer(d.customerId)?.name})),links:state.links};
  if(!sameTopology(graphInput,next,query))graphRevision++;
  graphInput=next;
  return graphRevision;
}
const page=()=>navigationPage(location.hash);
const actual=()=>state?.devices.filter(d=>d.handle)??[];
const servers=()=>actual().filter(d=>d.kind==='server');
const device=id=>byDevice.get(id);
const customer=id=>byCustomer.get(Number(id));
const rack=id=>byRack.get(Number(id));
const titleOf=id=>device(id)?.name||id||'—';
const place=d=>rack(d.rackId)?`${rack(d.rackId).name} · U${d.u}${d.height>1?'–'+(d.u+d.height-1):''}`:'Unracked';
const btn=(label,action,attrs='',cls='')=>`<button class="button ${cls}" data-action="${action}" ${attrs}>${label}</button>`;
const options=(values,current)=>values.map(([id,label])=>`<option value="${esc(id)}" ${String(id)===String(current)?'selected':''}>${esc(label)}</option>`).join('');
const select=(label,name,values,value,extra='')=>`<label class="field">${label}<select name="${name}" ${extra}>${options(values,value)}</select></label>`;
const field=(label,name,value='',type='text',extra='')=>`<label class="field">${label}<input name="${name}" type="${type}" value="${esc(value)}" ${extra}></label>`;
const row=(action,attrs,body)=>`<tr tabindex="0" role="button" data-action="${action}" ${attrs}>${body}</tr>`;
const badge=(label,cls='')=>`<span class="badge ${cls}">${esc(label)}</span>`;
const powerLabel=p=>(['external','passive'].includes(p.value)?'':'<span aria-hidden="true">⏻</span> ')+p.label;
const hasAssignment=d=>d.customerId>=0||d.appId>=0||assigned(d.ip);
const removeAssignmentButton=d=>d.kind==='server'&&hasAssignment(d)?btn('Remove assignment','unassign',`data-id="${esc(d.id)}" ${state.readOnly?'disabled':''}`,'danger'):'';
const powerControl=d=>{if(!supportsPower(d))return status(d);const p=powerState(d);return `<button type="button" class="power-state power-${p.value} power-toggle" data-action="device-power" data-power-control data-id="${esc(d.id)}" data-on="${d.status!=='on'}" title="${d.status==='on'?'Turn off':'Turn on'} ${esc(d.name)}" aria-label="${d.status==='on'?'Turn off':'Turn on'} ${esc(d.name)}" ${state.readOnly||d.status==='broken'||powerBusy.has(d.id)?'disabled':''}>${powerLabel(p)}</button>`;};
const status=d=>{const p=powerState(d);return `<span class="power-state power-${p.value}" data-power="${esc(d.id||'')}" title="${p.value==='on'?'Powered on':p.value==='off'?'Powered off':p.label}">${powerLabel(p)}</span>`;};
const table=(head,body)=>`<div class="table-wrap"><table><thead><tr>${head.map(h=>`<th>${h}</th>`).join('')}</tr></thead><tbody>${body||`<tr><td colspan="${head.length}" class="empty">No records.</td></tr>`}</tbody></table></div>`;
const panel=(title,body,actions='')=>`<div class="panel"><div class="panel-head"><h2>${title}</h2>${actions}</div>${body}</div>`;
const hasLife=d=>d.ratedSeconds>0||d.remainingSeconds>=0;
const life=d=>hasLife(d)||d.status==='broken'?`<span class="life ${lifeState(d)}" data-life="${esc(d.id)}" title="${d.status==='broken'?'Broken device':'Remaining service life'}">${d.status==='broken'?'💥':'<i></i>'}<span>${d.status==='broken'?'Broken':duration(d.remainingSeconds)}</span></span>`:'';
const ipText=d=>assigned(d.ip)?d.ip:'No IP assigned';
const sanTb=gb=>gb>=1000?(+(gb/1000).toFixed(2))+' TB':gb+' GB';
function formatSanDetail(line){
  if(typeof line!=='string'||!line.startsWith('Assigned: '))return line;
  const sep=line.indexOf(' — ');if(sep<0)return line;
  const items=line.slice(sep+3).split(', ').map(part=>{
    const idx=part.lastIndexOf(': ');if(idx<0)return {label:part,text:part};
    const id=part.slice(0,idx),val=part.slice(idx+2),label=titleOf(id);
    return {label,text:`${label}: ${val}`};
  }).sort((a,b)=>a.label.localeCompare(b.label,undefined,{numeric:true}));
  return line.slice(0,sep+3)+items.map(x=>x.text).join(', ');
}
function sanBlock(d){const s=d.san;if(!s)return '';const ro=state.readOnly?'disabled':'';
  const sorted=[...s.servers].sort((a,b)=>titleOf(a.id).localeCompare(titleOf(b.id),undefined,{numeric:true}));
  const rows=sorted.map(v=>`<tr><td>${esc(titleOf(v.id))}</td><td>${v.reachable?v.speedGbit+' Gbps':'no SAN path'}</td><td>${v.reachable?v.paths:'—'}</td><td>${sanTb(v.assignedGB)}</td><td>${sanTb(v.maxGB)}</td><td><input class="san-tb" type="number" min="0" step="0.25" value="${v.assignedGB/1000}" data-server="${esc(v.id)}" aria-label="TB for ${esc(titleOf(v.id))}" ${ro}> TB ${btn('Assign','san-assign',`data-id="${esc(d.id)}" data-server="${esc(v.id)}" ${ro}`)}</td></tr>`).join('');
  return `<h3 class="route-heading">SAN storage</h3><p class="muted">Capacity ${sanTb(s.capacityGB)} · assigned ${sanTb(s.assignedGB)} · free ${sanTb(Math.max(0,s.capacityGB-s.assignedGB))}. Fill by link speed gives each server 1 TB per Gbps of its SAN link, while capacity lasts. Save in the game to keep changes.</p>${table(['Server','Link','Paths','Assigned','Max','Set'],rows)}<div class="san-actions">${btn('Fill by link speed','san-fill',`data-id="${esc(d.id)}" ${ro}`)} ${btn('Release all','san-clear',`data-id="${esc(d.id)}" ${ro}`,'danger')}</div>`;}
function sanFillPlan(d){const s=d.san;let pool=s.capacityGB-s.servers.filter(v=>!v.reachable).reduce((a,v)=>a+v.assignedGB,0);
  return s.servers.filter(v=>v.reachable).sort((a,b)=>titleOf(a.id).localeCompare(titleOf(b.id),undefined,{numeric:true})).map(v=>{const gb=Math.max(0,Math.min(v.speedGbit*1000,pool));pool-=gb;return {serverId:v.id,gb};});}
let sanBusy=false;
async function sanApply(boxId,assignments,question){if(sanBusy)return;if(!assignments.length)throw new Error('No servers to change.');if(question&&!confirm(question))return;
  sanBusy=true;document.querySelectorAll('#modal [data-action^="san-"]').forEach(b=>b.disabled=true);
  try{const result=await api('san/assign',{boxId,assignments});await poll();const box=device(boxId);if(box&&result.san)box.san=result.san;if($('#modal').open&&modalDevice===boxId)openDevice(boxId,modalTab);toast(result.auditWarning||result.message,!!result.auditWarning);}
  finally{sanBusy=false;document.querySelectorAll('#modal [data-action^="san-"]').forEach(b=>b.disabled=!!state?.readOnly);}}
async function api(path,body){
  const res=await fetch('/api/'+path,{method:body===undefined?'GET':'POST',cache:'no-store',headers:body===undefined?{}:{'Content-Type':'application/json','X-RackPilot-Token':session?.token||''},body:body===undefined?undefined:JSON.stringify(body),signal:AbortSignal.timeout(20000)});
  const data=await res.json();if(!res.ok||data.error)throw new Error(data.error||`HTTP ${res.status}`);return data;
}
function toast(message,error=false){clearTimeout(toastTimer);$('#toast').textContent=message;$('#toast').className=error?'error':'';$('#toast').hidden=false;toastTimer=setTimeout(()=>$('#toast').hidden=true,7000);}
// Only the packaged WebView exposes display controls. Ordinary browser tabs
// keep their own shortcuts and do not receive host messages.
const displayHost=window.chrome?.webview;
let displayMode='',hostVisible=true;
const consoleKey=()=>session?.consoleKey??'F7';
function displayKey(event){
  if(!displayMode||!hostVisible||event.defaultPrevented||event.isComposing||event.altKey||event.ctrlKey||event.shiftKey||event.metaKey)return;
  if(event.key==='Escape'){
    const doc=event.target.ownerDocument||document;
    if(displayMode!=='overlay'||doc.querySelector('dialog[open], [aria-expanded="true"].column-filter')||
      event.target.matches?.('select, input[type="search"]:not(:placeholder-shown)'))return;
  }else if(event.key!==consoleKey()&&!(event.key==='F9'&&session?.cablingAvailable))return;
  event.preventDefault();
  if(event.repeat)return;
  if(event.key==='F9'&&consoleKey()!=='F9')location.hash='cabling';
  else displayHost.postMessage('hide');
}
if(displayHost){
  displayHost.addEventListener('message',({data})=>{
    if(!['overlay','window'].includes(data?.display))return;
    const wasHidden=!hostVisible;
    hostVisible=data.visible;
    document.documentElement.toggleAttribute('data-console-hidden',!hostVisible);
    displayMode=data.display;
    $('#console-display').hidden=false;
    $('#return-game').hidden=displayMode!=='overlay';
    document.querySelectorAll('[data-display]').forEach(button=>button.setAttribute('aria-pressed',String(button.dataset.display===displayMode)));
    if(data.error)toast(data.error,true);
    if(data.cabling)location.hash='cabling';
    if(wasHidden&&hostVisible)poll();
  });
  document.querySelectorAll('[data-display]').forEach(button=>button.addEventListener('click',()=>displayHost.postMessage(button.dataset.display)));
  $('#return-game').addEventListener('click',()=>displayHost.postMessage('hide'));
  window.addEventListener('keydown',displayKey);
  displayHost.postMessage('ready');
}
let loadedSnapshot=null;
async function poll(periodic=false){
  if(pollBusy||!hostVisible)return;pollBusy=true;
  let unchanged=false;
  try{
    if(periodic||!session||Date.now()-sessionAt>900){
      const next=await api('session');
      if(session?.instance&&next.instance!==session.instance){
        mainStamp='';loadedSnapshot=null;preview=null;floorViews.forEach(view=>view.destroy());floorViews=[];floorCameras.clear();$('#cabling-workspace').replaceChildren();
      }
      if(next.requestedPage==='cabling'&&next.navigationRevision>0&&next.navigationRevision!==session?.navigationRevision)location.hash='cabling';
      unchanged=periodic&&!!state&&!lastError&&canReuseSnapshot(session,next,loadedSnapshot);
      session=next;sessionAt=Date.now();
      if(unchanged)return;
    }
    const data=await api('snapshot');if(!compatibleSnapshotVersion(data.version))throw new Error('The UI and game mod versions are incompatible. Install the matching RackTide Console package and restart the game.');
    if(!Array.isArray(data.devices)||!Array.isArray(data.racks))throw new Error('Invalid game snapshot.');
    state=data;loadedSnapshot=session.snapshotVersion;lastError='';
    byDevice=new Map(data.devices.map(d=>[d.id,d]));
    byCustomer=new Map((data.customers||[]).map(c=>[c.id,c]));
    byRack=new Map(data.racks.map(r=>[r.id,r]));
    rackItems=new Map(data.racks.map(r=>[r.id,[]]));
    for(const d of data.devices)if(d.handle)rackItems.get(d.rackId)?.push(d);
  }catch(e){lastError=e.message;}finally{pollBusy=false;if(!unchanged)render();}
}
function render(){
  if(displayHost){
    const key=consoleKey(),cap=$('#return-game kbd');
    if(cap.textContent!==key){
      cap.textContent=key;cap.hidden=key==='None';
      $('#return-game').title=cap.hidden?'Back to game':'Back to game ('+key+')';
    }
  }
  const p=page();document.body.classList.toggle('topology-page',p==='topology');$('#page-title').textContent=pages[p];document.querySelectorAll('nav a').forEach(a=>a.classList.toggle('active',a.hash==='#'+p));
  document.body.classList.toggle('cabling-page',p==='cabling');
  const cabling=$('#cabling-workspace');cabling.hidden=p!=='cabling';$('#stats').hidden=p==='cabling';
  if(p==='cabling'){
    if(session?.cablingAvailable){
      if(!cabling.querySelector('iframe')){
        const frame=document.createElement('iframe');
        frame.src='/cableflow/';
        frame.title='CableFlow cabling planner';
        if(displayHost)frame.addEventListener('load',()=>frame.contentWindow.addEventListener('keydown',displayKey));
        cabling.replaceChildren(frame);
      }
    }
    else cabling.innerHTML='<div class="empty panel">Install RackTide CableFlow and restart the game to use Cabling. <a href="https://steamcommunity.com/sharedfiles/filedetails/?id=3849340673" target="_blank" rel="noopener">Steam Workshop ↗</a></div>';
  }
  $('#connection').textContent=lastError?'Disconnected':state?.ready?'Connected to game':'Waiting for a saved game';$('#connection').className=lastError?'disconnected':state?.ready?'connected':'';
  const messages=[session?.mode==='demo'?'UI TEST — isolated fixture data; this page does not change the game.':'',lastError?`Automatic reconnect: ${lastError}`:'',state?.readOnlyReason,state?.policyError].filter(Boolean);
  $('#mode-banner').hidden=!messages.length;$('#mode-banner').textContent=messages.join(' ');
  if(p==='cabling'){graphView?.destroy();graphView=null;$('#content').innerHTML='';mainStamp='';return;}
  if(!state?.ready){graphView?.destroy();graphView=null;floorViews.forEach(view=>view.destroy());floorViews=[];$('#stats').innerHTML='';$('#content').innerHTML='<div class="empty panel">Load your saved game. RackTide Console connects automatically.</div>';mainStamp='';return;}
  if(p==='racks'&&floorViews.some(view=>view.interacting()))return;
  if(p!=='topology')graphInput=null;
  metrics();const stamp=JSON.stringify([p,p==='topology'?refreshGraphInput():state.stamp,query,expanded,selectedFloor,topologyMode,[...expandedRacks].sort()]);
  let rebuilt=false;
  const editingSettings=document.activeElement?.matches('[data-settings-filter]')||p==='ports'&&document.activeElement?.closest('#port-workspace');
  if(stamp!==mainStamp&&!editingSettings){
    rebuilt=true;
    const camera=p==='topology'&&mainStamp&&JSON.parse(mainStamp)[2]===query?graphView?.camera():null;
    const wasGrid=graph?.grid;
    graphView?.destroy();graphView=null;floorViews.forEach(view=>view.destroy());floorViews=[];
    mainStamp=stamp;$('#content').innerHTML=renderPage(p);
    if(p==='topology'){
      const fallback=graph.height>1800?graph.nodes.find(n=>n.kind==='firewall')?.rackId??graph.rackGroups[0]?.id:null;
      const initialRack=pendingRackFocus??graph.matchRack??(query?null:topologyFocus)??fallback;
      graphView=mountTopology($('#graph-viewport'),graph,{camera:wasGrid===graph.grid?camera:null,initialRack});
      pendingRackFocus=null;
    }else{
      graph=null;
      if(p==='racks')floorViews=[...document.querySelectorAll('.floorplan')].map(root=>mountFloorPlan(root,{camera:floorCameras.get(root.dataset.scene),onCamera:camera=>floorCameras.set(root.dataset.scene,camera)}));
    }
  }
  updateLive(rebuilt);enhanceColumnTables($('#content'),p);if(rebuilt&&p==='ports'&&portEditor?.inline&&!$('#modal').open)paintVlanLists();
}
function renderPage(p){
  switch(p){
    case 'topology':return renderTopology();
    case 'devices':return renderDevices();
    case 'ipam':return renderIpam();
    case 'rules':return renderRules();
    case 'ports':return renderPorts();
    case 'lifetime':return renderLifetime();
    default:return renderRacks();
  }
}
function metrics(){
  const counts=new Map();for(const d of actual())counts.set(d.kind,(counts.get(d.kind)||0)+1);
  const breakdown=[...counts].map(([k,n])=>`${n} ${plural(k,n)}`).join(' · ');
  const lives=actual().filter(d=>hasLife(d)||d.status==='broken'),critical=lives.filter(d=>lifeState(d)==='critical').length,warning=lives.filter(d=>lifeState(d)==='warning').length,broken=lives.filter(d=>lifeState(d)==='broken').length,next=lives.filter(d=>d.remainingSeconds>0&&d.status!=='broken').sort((a,b)=>a.remainingSeconds-b.remainingSeconds)[0];
  const metric=(label,value,detail,action='',attrs='')=>`<${action?'button':'div'} class="stat" ${action?`data-action="${action}" ${attrs}`:''}><span>${label}</span><strong>${value}</strong><small>${detail}</small></${action?'button':'div'}>`;
  const countsHtml=`<span class="eol-counts"><span class="eol-count broken" title="${broken} broken devices" aria-label="${broken} broken devices">💥 ${broken}</span><span class="eol-separator" aria-hidden="true">/</span><span class="eol-count critical" title="${critical} expired devices" aria-label="${critical} expired devices">🚨 ${critical}</span><span class="eol-separator" aria-hidden="true">/</span><span class="eol-count warning" title="${warning} devices at 15% life or less" aria-label="${warning} devices at 15% life or less"><span class="warning-symbol">⚠️</span> ${warning}</span></span>`;
  const html=metric('Racks',state.racks.length,`${state.racks.reduce((n,r)=>n+r.slots.filter(s=>s.used).length,0)} occupied U`)+metric('Devices',actual().length,esc(breakdown),'navigate','data-page="devices"')+metric('Assigned IPs',`${servers().filter(d=>assigned(d.ip)).length} / ${servers().length}`,`${state.customers.length} customers`,'navigate','data-page="ipam"')+metric('EOL',countsHtml,next?`Next: ${duration(next.remainingSeconds)}`:'No active countdown','navigate','data-page="lifetime"');
  if($('#stats').innerHTML!==html)$('#stats').innerHTML=html;
}
function updateLive(rebuilt=false){
  document.querySelectorAll('[data-life]').forEach(el=>{const d=device(el.dataset.life);if(d){const life=lifeState(d),cls='life '+life,html=`${d.status==='broken'?'💥':'<i></i>'}<span>${d.status==='broken'?'Broken':duration(d.remainingSeconds)}</span>`;if(el.className!==cls)el.className=cls;if(el.innerHTML!==html)el.innerHTML=html;const card=el.closest('.rack-device');if(card&&card.dataset.liveLife!==life){for(const value of ['healthy','warning','critical','broken'])card.classList.toggle('eol-'+value,life===value);card.dataset.liveLife=life;}}});
  document.querySelectorAll('[data-countdown]').forEach(el=>{const d=device(el.dataset.countdown);if(d)el.textContent=duration(d.remainingSeconds);});
  if(graphView&&!rebuilt)graphView.update(state.links,graphInventory([]).devices);
  document.querySelectorAll('dialog [data-cable-rate]').forEach(n=>{const l=state.links.find(l=>l.id===Number(n.dataset.cableRate));if(l)n.textContent=cableRate(l);});
  document.querySelectorAll('[data-power]').forEach(el=>{
    const d=device(el.dataset.power);if(!d)return;
    const p=powerState(d);if(el.classList.contains('power-'+p.value))return;
    el.className=`power-state power-${p.value}`;el.title=p.value==='on'?'Powered on':p.value==='off'?'Powered off':p.label;el.innerHTML=powerLabel(p);
  });
  document.querySelectorAll('[data-action="device-power"]').forEach(el=>{
    const d=device(el.dataset.id);if(!d)return;
    const p=powerState(d),title=(d.status==='on'?'Turn off ':'Turn on ')+d.name;
    if(!el.classList.contains('power-'+p.value)){el.dataset.on=String(d.status!=='on');el.className='power-state power-'+p.value+' power-toggle';el.innerHTML=powerLabel(p);}
    if(el.title!==title){el.title=title;el.setAttribute('aria-label',title);}
    const disabled=!!state.readOnly||d.status==='broken'||powerBusy.has(d.id);
    if(el.disabled!==disabled)el.disabled=disabled;
  });
  paintAllocationRoute();
}
function renderRacks(){
  const floors=rackFloors(state.racks),multiFloor=floors.length>1;
  if(!multiFloor||(selectedFloor!=='all'&&!floors.some(f=>f.id===selectedFloor)))selectedFloor='all';
  const visibleFloors=selectedFloor==='all'?floors:floors.filter(f=>f.id===selectedFloor);
  const scenes=[...new Set(state.racks.map(r=>r.scene))],q=query.trim().toLowerCase(),matches=r=>r.name.toLowerCase().includes(q);
  const onFloor=r=>selectedFloor==='all'||rackFloor(r,floors).id===selectedFloor;
  const overview=scenes.flatMap(s=>visibleFloors.map(fl=>{
    const list=state.racks.filter(r=>r.scene===s&&(!multiFloor||rackFloor(r,floors).id===fl.id));
    if(!list.length)return '';
    const f=floorLayout(list),camKey=multiFloor?`${s}|${fl.id}`:s,caption=multiFloor?`${s} · ${fl.label} · Floor plan`:`${s} · Floor plan`;
    return `<div class="floorplan" data-scene="${esc(camKey)}"><div class="floor-caption"><span>${esc(caption)}</span><div class="floor-controls"><button type="button" class="button" data-floor-control="out" aria-label="Zoom out floor plan">−</button><button type="button" class="button" data-floor-control="in" aria-label="Zoom in floor plan">+</button><button type="button" class="button" data-floor-control="fit">Fit view</button></div></div><svg class="floor-svg" data-width="${f.width}" data-height="${f.height}" viewBox="0 0 ${f.width} ${f.height}" tabindex="0" role="group" aria-label="${esc(caption)}. Drag to pan, wheel to zoom. Arrow keys pan, Home fits the view."><g class="floor-world">${f.dividers.map(x=>`<path class="floor-divider" d="M${x} 16V${f.height-16}" stroke="var(--line)" stroke-dasharray="6 6" stroke-width="2" pointer-events="none"/>`).join('')}${f.nodes.map(r=>`<g class="floor-rack ${q?(matches(r)?'search-match':'search-dim'):''}" data-action="rack" data-id="${r.id}" role="button" tabindex="0" aria-label="Go to ${esc(r.name)}" transform="translate(${r.px},${r.py})"><rect width="${r.w}" height="${r.h}" rx="2"/><path d="M0 ${r.h-4}H${r.w}"/><text x="${r.w/2}" y="${r.h/2+5}">${esc(r.name.length>8?r.name.slice(0,7)+'…':r.name)}</text><title>${esc(r.name)}${multiFloor?' · '+esc(fl.label):''} · X ${r.x} / Z ${r.z}</title></g>`).join('')}<text class="floor-axis" x="0" y="${f.height-3}">X →</text><text class="floor-axis" x="0" y="12">Z ↑</text></g></svg></div>`;
  })).join('');
  const floorButtons=multiFloor?`<div class="topology-modes" role="group" aria-label="Floor filter">${[['all','All floors'],...floors.map(f=>[f.id,f.label])].map(([id,label])=>btn(label,'rack-floor',`data-floor="${esc(id)}" aria-pressed="${selectedFloor===id}"`,selectedFloor===id?'active':'')).join('')}</div>`:'';
  const cards=state.racks.filter(r=>onFloor(r)&&matches(r)).map(r=>{
    const fl=rackFloor(r,floors),units=r.slots.length,items=rackItems.get(r.id),verified=items.filter(d=>!d.placementConflict&&!d.placementIssue),issues=items.filter(d=>d.placementConflict||d.placementIssue),used=r.slots.filter(s=>s.used).length;
    const cells=r.slots.map((s,i)=>`<span class="u-cell" style="grid-row:${i+1}">${units-i}</span><span class="slot-cell" style="grid-row:${i+1}"></span>`).join('');
    const hardware=verified.map(d=>`<div class="rack-device ${esc(d.kind)}" data-action="device" data-id="${esc(d.id)}" style="grid-row:${d.row+1}/span ${d.height};--device-color:${/^#[0-9a-f]{6}$/i.test(d.color)?d.color:'#d8dee5'}" title="${esc(d.name)} · ${esc(place(d))}">${life(d)}<span class="rack-title">${powerControl(d)}<button type="button" class="rack-name rack-open" data-action="device" data-id="${esc(d.id)}">${esc(d.name)}</button></span>${d.kind==='server'?`<span class="rack-customer">${esc(customer(d.customerId)?.name||'-')}</span><span class="rack-ip">${esc(ipText(d))}</span>`:''}</div>`).join('');
    return `<article class="rack-card" id="rack-${r.id}"><header><div class="rack-header-name"><h2>${esc(r.name)}</h2><small>${esc(r.scene)}${multiFloor?' · '+esc(fl.label):''} · ${units} U</small></div><div class="rack-header-stats"><span>${Math.round(used/Math.max(1,units)*100)}%</span><small class="rack-power-summary">${items.filter(d=>d.status==='on').length} On · ${items.filter(d=>d.status==='off').length} Off${items.some(d=>d.status==='broken')?' · '+items.filter(d=>d.status==='broken').length+' Broken':''}</small></div></header><div class="rack-rail" style="grid-template-rows:repeat(${units},22px)">${cells}${hardware}</div>${issues.length?`<div class="placement-issues"><strong>Placement needs verification</strong>${issues.map(d=>btn(esc(d.name),'device',`data-id="${esc(d.id)}"`,'text-button')).join('')}</div>`:''}<footer><span>${items.length} devices · ${units-used} free U</span><span>X ${r.x} / Z ${r.z}</span></footer></article>`;
  }).join('');
  return panel('Rack overview',overview,`<div class="rack-overview-controls">${floorButtons}<input type="search" class="search rack-search" id="rack-search" value="${esc(query)}" placeholder="Search racks…" aria-label="Search racks" autocomplete="off"></div>`)+`<div class="legend"><span class="warning"><span class="warning-symbol">⚠️</span> ≤15% lifetime</span><span class="critical">🚨 Expired</span><span>💥 Broken</span></div><div class="rack-grid">${cards||'<div class="empty panel">No matching racks.</div>'}</div>`;
}
const deviceHead=(withLife=false)=>['Device','Type','Size','Customer','IP address','Location',withLife?'EOL countdown':'Status'];
function deviceRows(items,withLife=false){const duplicates=duplicateAddresses(state.devices);return items.map(d=>row('device',`data-id="${esc(d.id)}"`,`<td data-filter-value="${esc(d.name+' '+kindName(d.kind)+' '+(d.model||''))}"><strong>${esc(d.name)}</strong><small>${esc(d.model||kindName(d.kind))}</small></td><td>${esc(d.kind==='server'?family(d.serverType):kindName(d.kind))}</td><td data-sort-value="${esc(d.height||'')}">${d.height>0?esc(d.height+' U'):'—'}</td><td data-column-value="${esc(customer(d.customerId)?.name||'-')}">${esc(customer(d.customerId)?.name||'-')}</td><td class="mono" data-column-value="${esc(assigned(d.ip)?d.ip:'')}">${esc(assigned(d.ip)?d.ip:'—')}${duplicates.has((d.ip||'').split('.').map(Number).join('.'))?'<small class="critical" title="This address is assigned to multiple servers">Duplicate IP</small>':''}</td><td>${esc(place(d))}</td><td data-column-value="${esc(withLife?(d.status==='broken'?'Broken':duration(d.remainingSeconds)):powerState(d).label)}" data-sort-value="${esc(withLife?d.remainingSeconds:powerState(d).label)}">${withLife?life(d):powerControl(d)}</td>`)).join('');}
function renderDevices(){
  const items=actual();
  return panel(`${items.length} devices`,table(deviceHead(),deviceRows(items)));
}
function renderLifetime(){
  const items=actual().filter(d=>hasLife(d)||d.status==='broken').sort((a,b)=>a.remainingSeconds-b.remainingSeconds);
  return panel('Remaining service life',table(deviceHead(true),deviceRows(items,true)))+'<p class="muted">Yellow: 15% life or less. Red: expired. Black: broken. Countdown follows game time and pauses with the game.</p>';
}
function renderIpam(){
  const rows=state.customers.map(c=>{const owned=servers().filter(s=>s.customerId===c.id);return row('customer',`data-id="${c.id}"`,`<td><strong>${esc(c.name)}</strong></td><td>${owned.length}</td><td>${owned.filter(d=>assigned(d.ip)).length}</td><td>${c.scopes.map(s=>`${esc(s.cidr)} · VLAN ${s.vlan}`).join('<br>')}</td>`);}).join('');
  const routes=state.routers.flatMap(r=>r.routes.map(x=>row('rule-info',`data-id="${esc(r.id)}" data-type="route" data-index="${x.id}"`,`<td>${esc(r.name)}</td><td>VLAN ${x.sourceVlan}<small>${esc(x.sourceIp||'Entire VLAN')}</small></td><td>VLAN ${x.targetVlan}<small>${esc(x.targetIp||'Entire VLAN')}</small></td>`))).join('');
  return panel('Customers',table(['Customer','Servers','Assigned IPs','Contract networks'],rows))+panel('VLAN translations',table(['Router','Source','Target'],routes));
}
function portSummary(p){return p.mode==='allow'?`Allow ${p.vlans.length?p.vlans.join(', '):'none'}`:p.vlans.length?`Block ${p.vlans.join(', ')}`:'Allow all VLANs';}
function deviceChooser(items,selected,section){
  const search=settingsSearch[section].trim().toLowerCase();
  return `<aside class="settings-nav panel" aria-label="${section==='rules'?'Network rule':'VLAN port'} devices"><div class="settings-nav-search"><input type="search" class="search" data-settings-filter="${section}" value="${esc(settingsSearch[section])}" placeholder="Find device…" aria-label="Find ${section==='rules'?'network rule':'VLAN port'} device"></div><div class="settings-device-list">${items.map(d=>`<button type="button" class="device-choice ${d.id===selected?'active':''}" data-action="${section}-device" data-id="${esc(d.id)}" data-search="${esc((d.name+' '+kindName(d.kind)+' '+place(d)).toLowerCase())}" aria-pressed="${d.id===selected}" ${search&&!(d.name+' '+kindName(d.kind)+' '+place(d)).toLowerCase().includes(search)?'hidden':''}><strong>${esc(d.name)}</strong><small>${kindName(d.kind)} · ${esc(place(d))}</small></button>`).join('')}</div></aside>`;
}
function renderPorts(){
  const items=actual().filter(d=>state.ports.some(p=>p.deviceId===d.id));
  const d=items.find(d=>d.id===portDeviceId)||items[0];if(!d)return '<div class="empty panel">No configurable ports.</div>';
  portDeviceId=d.id;if(!portEditor?.inline||portEditor.id!==d.id)initPortEditor(d.id,0,true);
  const ports=state.ports.filter(p=>p.deviceId===d.id),editor=portEditorMarkup();
  return `<div class="settings-layout">${deviceChooser(items,d.id,'ports')}<section class="panel settings-detail"><div class="panel-head"><div><h2>${esc(d.name)}</h2><p class="muted">${ports.length} ports · ${ports.filter(p=>p.peerId).length} connected · ${ports.filter(p=>p.role==='access').length} server · ${ports.filter(p=>p.role==='uplink').length} trunk</p></div></div><div id="port-workspace" class="settings-body">${editor.body}<div class="editor-actions">${editor.actions}</div></div></section></div>`;
}
function renderRules(){
  const items=actual().filter(d=>state.routers.some(r=>r.id===d.id)||state.firewalls.some(f=>f.id===d.id));
  const d=items.find(d=>d.id===ruleDeviceId)||items[0];if(!d)return '<div class="empty panel">No routers or firewalls in this saved game.</div>';ruleDeviceId=d.id;
  const r=state.routers.find(r=>r.id===d.id),f=state.firewalls.find(f=>f.id===d.id);let body,actions,tabs='';
  if(r){
    tabs=`<div class="settings-tabs" role="group" aria-label="Router rule type">${btn('Subnets · '+r.subnets.length,'rules-tab','data-tab="subnets"',rulesTab==='subnets'?'active':'')}${btn('VLAN translations · '+r.routes.length,'rules-tab','data-tab="translations"',rulesTab==='translations'?'active':'')}</div>`;
    if(rulesTab==='translations'){
      body=table(['Source VLAN / network','Target VLAN / network'],r.routes.map(x=>row('rule-info',`data-type="route" data-id="${esc(r.id)}" data-index="${x.id}"`,`<td>VLAN ${x.sourceVlan}<small>${esc(x.sourceIp||'Entire VLAN')}</small></td><td>VLAN ${x.targetVlan}<small>${esc(x.targetIp||'Entire VLAN')}</small></td>`)).join(''));
      actions=btn('Add translation','route-form',`data-id="${esc(r.id)}"`,'primary');
    }else{
      body=table(['VLAN','Network'],r.subnets.map(s=>row('rule-info',`data-type="subnet" data-id="${esc(r.id)}" data-vlan="${s.vlan}"`,`<td>${s.vlan}</td><td class="mono">${esc(s.cidr)}</td>`)).join(''));
      actions=btn('Add subnet','subnet-form',`data-id="${esc(r.id)}"`,'primary');
    }
  }else{
    body=table(['Action','Source','Destination','Protocol / port','Direction'],f.rules.map(x=>row('rule-info',`data-type="firewall" data-id="${esc(f.id)}" data-index="${x.index}"`,`<td>${badge(x.allow?'ALLOW':'DENY',x.allow?'healthy':'critical')}<small>${x.port<0?'All ports':'Port '+(x.port+1)}</small></td><td>${esc(x.source||'Any address')}</td><td>${esc(x.destination||'Any address')}</td><td>${esc(x.protocol)} / ${x.networkPort||'any'}</td><td>${x.bidirectional?'Both ways':'One way'}</td>`)).join(''));
    actions=btn('Add firewall rule','firewall-form',`data-id="${esc(f.id)}"`,'primary');
  }
  return `<div class="settings-layout">${deviceChooser(items,d.id,'rules')}<section class="panel settings-detail"><div class="panel-head"><div><h2>${esc(d.name)}</h2><p class="muted">${kindName(d.kind)}${r?' · ASN '+r.asn:''} · ${esc(place(d))}</p></div>${actions}</div>${tabs}${body}</section></div>`;
}
function renderTopology(){
  const inventory=graphInventory(state.links);graph=topology(inventory.devices,inventory.links,{query,adaptive:true});if(topologyMode==='racks')compactTopology(graph);
  const rackIds=new Set(graph.nodes.filter(n=>n.rackId!=null).map(n=>String(n.rackId)));
  const navigator=`<aside class="graph-rack-nav" aria-label="Focus rack"><h3>Focus rack</h3><input type="search" id="graph-rack-search" class="search" placeholder="Find rack…" aria-label="Find rack to focus"><div class="graph-rack-list">${state.racks.filter(r=>rackIds.has(String(r.id))).sort((a,b)=>a.name.localeCompare(b.name,undefined,{numeric:true})).map(r=>`<button type="button" class="graph-rack-choice" data-action="topology-focus" data-id="${r.id}" data-rack-name="${esc(r.name.toLowerCase())}" aria-pressed="${String(topologyFocus)===String(r.id)}"><strong>${esc(r.name)}</strong><small>${rackItems.get(r.id).length} devices</small></button>`).join('')}</div></aside>`;
  return panel('Physical topology',`<div class="toolbar topology-toolbar"><input id="search" class="search" value="${esc(query)}" placeholder="Find device, IP, customer or rack" aria-label="Topology search"><div class="topology-modes" role="group" aria-label="Topology detail">${btn('Rack overview','topology-mode','data-mode="racks" aria-pressed="'+(topologyMode==='racks')+'"',topologyMode==='racks'?'active':'')}${btn('All devices','topology-mode','data-mode="devices" aria-pressed="'+(topologyMode==='devices')+'"',topologyMode==='devices'?'active':'')}${expandedRacks.size?btn('Collapse racks','topology-collapse'):''}</div><div class="graph-controls" aria-label="Topology view controls"><button class="button" data-graph-control="out" aria-label="Zoom out">−</button><output data-graph-scale>100%</output><button class="button" data-graph-control="in" aria-label="Zoom in">+</button><button class="button" data-graph-control="fit">Fit view</button></div></div><div class="topology-workspace">${navigator}<div id="graph-viewport" class="graph-viewport" role="region" tabindex="0" aria-label="Interactive topology. Select a rack to expand its servers. Drag to pan, wheel to zoom. Arrow keys pan; plus and minus zoom; Home fits the view."></div></div>`);
}
function modal(title,subtitle,body,footer=''){
  $('#modal-content').innerHTML=`<div class="modal-header"><div><h2 id="modal-title">${esc(title)}</h2><p>${esc(subtitle)}</p></div><button class="close" data-action="close" aria-label="Close">×</button></div><div class="modal-body" tabindex="0">${body}</div><div class="modal-footer">${footer||btn('Close','close')}</div>`;
  if(!$('#modal').open)$('#modal').showModal();
  enhanceColumnTables($('#modal'),'modal:'+title+'|'+subtitle);
}
const detail=(label,value)=>`<div class="detail"><span>${label}</span><strong>${esc(value??'—')}</strong></div>`;
function openDevice(id,tab='general'){
  const d=device(id);if(!d)return;modalDevice=id;modalTab=tab;
  const ports=state.ports.filter(p=>p.deviceId===id),connections=state.links.filter(l=>l.source===id||l.target===id);
  const tabs=`<div class="tabs">${['general','connections',...(ports.length?['ports']:[])].map(t=>btn(t[0].toUpperCase()+t.slice(1),'device-tab',`data-tab="${t}"`,t===tab?'active':'')).join('')}</div>`;
  let body='';
  if(tab==='connections'&&d.kind==='server')body='<h3 class="route-heading">Customer route</h3><div id="device-route" data-server="'+esc(id)+'"></div>';
  else if(tab==='connections')body=table(['Neighbor','Local port','Remote port','Cable','Medium','Capacity'],connections.map(l=>{
    const source=l.source===id,peer=source?l.target:l.source,local=source?l.sourcePort:l.targetPort,remote=source?l.targetPort:l.sourcePort;
    let peerLabel=titleOf(peer),remotePort=remote;
    if(device(peer)?.kind==='patchpanel'){
      let cur=peer;const seen=new Set([id,peer]);
      while(device(cur)?.kind==='patchpanel'){
        const next=state.links.find(x=>(x.source===cur&&!seen.has(x.target))||(x.target===cur&&!seen.has(x.source)));
        if(!next)break;
        const nId=next.source===cur?next.target:next.source,nPort=next.source===cur?next.targetPort:next.sourcePort;
        seen.add(nId);cur=nId;
        if(device(cur)?.kind!=='patchpanel'){peerLabel=`${titleOf(cur)} (via ${titleOf(peer)})`;remotePort=nPort;break;}
      }
    }
    return row('cable',`data-id="${l.id}"`,`<td>${esc(peerLabel)}</td><td>${local==null?'—':local+1}</td><td>${remotePort==null?'—':remotePort+1}</td><td>#${l.id}</td><td>${esc(l.media)}</td><td>${rate(l.speedGbps)}</td>`);
  }).join(''));
  else if(tab==='ports')body=portPanel(ports,id)+table(['Port','Connected device','Medium / capacity','Role','VLAN policy'],ports.map(p=>row('ports',`data-id="${esc(id)}" data-port="${p.port}"`,`<td>${p.port+1}</td><td>${esc(titleOf(p.peerId))}</td><td>${esc(portMedium(p))}</td><td>${portRole(p)}</td><td>${esc(portSummary(p))}${p.automatic&&p.role==='access'?'<small>Automatic</small>':''}</td>`)).join(''));
  else body=`<div class="details-grid">${detail('Location',place(d))}${detail('Customer',customer(d.customerId)?.name||'-')}${detail('IP address',ipText(d))}${detail('VLAN',d.vlan||'—')}${detail('Model',d.model||kindName(d.kind))}${detail('Hardware family',d.serverType>=0?family(d.serverType):kindName(d.kind))}<div class="detail"><span>Status</span>${powerControl(d)}</div><div class="detail"><span>EOL countdown</span>${hasLife(d)?life(d):'—'}</div>${detail('Rated service life',d.ratedSeconds?duration(d.ratedSeconds):'—')}${detail('Physical connections',connections.length)}${d.rackId?detail('Mount source',d.placementSource):''}</div>${(d.details||[]).length?`<h3 class="route-heading">Details</h3><ul class="san-details">${d.details.map(x=>`<li>${esc(formatSanDetail(x))}</li>`).join('')}</ul>`:''}${sanBlock(d)}${d.placementIssue||d.placementConflict?`<div class="notice warning">${esc(d.placementIssue||'The game reports overlapping mount positions. This device is listed separately until its physical placement can be verified.')}</div>`:''}`;
  modal(d.name,`${kindName(d.kind)} · ${id}`,tabs+body,btn('Close','close')+removeAssignmentButton(d)+(d.kind==='server'?btn('Assign customer & IP','allocate',`data-id="${esc(id)}"`,state.readOnly?'':'primary'):ports.length?btn('Manage VLAN ports','ports',`data-id="${esc(id)}"`):''));
  paintAllocationRoute();
}
function openCustomer(id){const c=customer(id);if(!c)return;modal(c.name,`Customer ${c.id}`,table(['Network','VLAN','Family','Capacity'],c.scopes.map(s=>row('scope',`data-id="${c.id}" data-app="${s.appId}"`,`<td>${esc(s.cidr)}</td><td>${s.vlan}</td><td>${family(s.serverType)}</td><td>${s.capacity}</td>`)).join(''))+table(deviceHead(),deviceRows(servers().filter(d=>d.customerId===c.id))));}
function openCable(id){const l=state.links.find(l=>l.id===Number(id));if(!l)return;const typeForm=l.media==='Unknown'||l.mediaSource==='user'?`<form id="cable-media-form" data-cable="${l.id}"><p class="muted">The game save has no reliable cable type. Record a known type here; the physical cable is unchanged.</p>${select('Cable type','medium',[['automatic','Automatic detection'],['UTP','UTP'],['Fibre','Fibre'],['QFibre','QFibre / QSFP'],['FC','FC / Fibre Channel']],l.mediaSource==='user'?l.media:'automatic')}<div id="form-error" role="alert"></div><button class="button" type="submit" ${state.readOnly?'disabled':''}>Review cable type</button></form>`:'';modal('Cable #'+l.id,`${mediumLabel(l)} · ${rate(l.speedGbps)}`,`<div class="details-grid">${detail('Source',titleOf(l.source))}${detail('Source location',place(device(l.source)||{}))}${detail('Source port',l.sourcePort==null?'—':l.sourcePort+1)}${detail('Target',titleOf(l.target))}${detail('Target location',place(device(l.target)||{}))}${detail('Target port',l.targetPort==null?'—':l.targetPort+1)}${detail('Medium',mediumLabel(l))}${detail('Type source',({game:'Game metadata',user:'Recorded by you',reel:'Cable reel',missing:'Not retained in the game save'})[l.mediaSource]||'Game metadata')}${detail('Capacity',rate(l.speedGbps))}<div class="detail"><span>Current / maximum</span><strong data-cable-rate="${l.id}">${cableRate(l)}</strong></div>${detail('Length',l.lengthMeters+' m')}${detail('LACP group',l.lacpGroup??'None')}</div>${typeForm}`,btn('Source device','device',`data-id="${esc(l.source)}"`)+btn('Target device','device',`data-id="${esc(l.target)}"`)+btn('Close','close'));}
function openBundle(index){
  const e=graph?.edges[Number(index)];if(!e)return;
  const title=id=>graph.nodes.find(n=>n.id===id)?.name||titleOf(id);
  const end=(id,port)=>esc(titleOf(id))+(port==null?'':' · P'+(port+1));
  modal('Cable connections',`${title(e.a)} ↔ ${title(e.b)}`,table(['Cable','Source / port','Target / port','Medium','Current / maximum'],
    e.links.map(l=>row('cable',`data-id="${l.id}"`,`<td>#${l.id}</td><td>${end(l.physicalSource??l.source,l.sourcePort)}</td><td>${end(l.physicalTarget??l.target,l.targetPort)}</td><td>${esc(mediumLabel(l))}</td><td data-cable-rate="${l.id}">${cableRate(l)}</td>`)).join('')));
}
function allocationForm(id){
  const d=device(id);if(!d||d.kind!=='server')return;const selected=customer(d.customerId);
  modal('Assign customer & IP',d.name,`<form id="allocate-form" data-server="${esc(id)}"><div class="form-grid"><div class="field full customer-combobox"><label for="customer-search">Customer</label><input id="customer-search" role="combobox" aria-autocomplete="list" aria-controls="customer-options" aria-expanded="false" autocomplete="off" placeholder="Search customers…" value="${esc(selected?.name||'')}" required><input type="hidden" name="customerId" id="customer-choice-value" value="${selected?.id??''}"><div id="customer-options" role="listbox" aria-label="Customers" class="customer-options" hidden></div></div><div class="full">${field('IP address','ip','','text','placeholder="Automatic if left blank" autocomplete="off" spellcheck="false"')}</div><div class="notice full">Leave the IP address blank to find the first free address, or enter a specific address. Both are checked against every server and the game’s subnet, hardware, VLAN translation and firewall rules.</div></div><div id="form-error" role="alert"></div></form>`,btn('Cancel','device',`data-id="${esc(id)}"`)+removeAssignmentButton(d)+`<button class="button primary" type="submit" form="allocate-form" ${state.readOnly?'disabled':''}>Review assignment</button>`);
}
function paintCustomerChoices(){
  const input=$('#customer-search'),list=$('#customer-options');if(!input||!list)return;
  const q=input.value.trim().toLowerCase(),items=state.customers.filter(c=>c.name.toLowerCase().includes(q)).sort((a,b)=>a.name.localeCompare(b.name,undefined,{numeric:true}));
  list.innerHTML=items.map((c,i)=>`<button type="button" role="option" id="customer-option-${c.id}" aria-selected="${i===0}" data-action="choose-customer" data-id="${c.id}"><strong>${esc(c.name)}</strong><small>${esc(c.scopes.map(s=>s.cidr+' · VLAN '+s.vlan).join(' / '))}</small></button>`).join('')||'<p class="muted">No matching customers.</p>';
  list.hidden=false;input.setAttribute('aria-expanded','true');if(items.length)input.setAttribute('aria-activedescendant','customer-option-'+items[0].id);else input.removeAttribute('aria-activedescendant');
}
function chooseCustomer(id){const c=customer(id),input=$('#customer-search');if(!c||!input)return;input.value=c.name;$('#customer-choice-value').value=c.id;input.setCustomValidity('');input.focus({preventScroll:true});$('#customer-options').hidden=true;input.setAttribute('aria-expanded','false');input.removeAttribute('aria-activedescendant');}
function ruleInfo(type,id,index,vlan){
  const r=state.routers.find(r=>r.id===id),f=state.firewalls.find(f=>f.id===id);let data,title,edit,remove;
  if(type==='route'){data=r?.routes.find(x=>x.id===Number(index));title='VLAN translation';edit='route-form';remove='route-delete';}
  else if(type==='subnet'){data=r?.subnets.find(s=>s.vlan===Number(vlan));title='Router subnet';remove='subnet-delete';}
  else{data=f?.rules.find(x=>x.index===Number(index));title='Firewall rule';edit='firewall-form';remove='firewall-delete';}
  if(!data)return;
  modal(title,titleOf(id),`<div class="details-grid">${Object.entries(data).map(([k,v])=>detail(k.replace(/([A-Z])/g,' $1'),v===''?'Any / entire VLAN':String(v))).join('')}</div>`,btn('Close','close')+(edit?btn('Edit',edit,`data-id="${esc(id)}" data-index="${index}"`):'')+btn('Delete',remove,`data-id="${esc(id)}" data-index="${index}" data-vlan="${vlan}"`,'danger'));
}
function ruleForm(type,id,index){
  const portOptions=state.ports.filter(p=>p.deviceId===id).map(p=>[p.port,`Port ${p.port+1}`]);let title,operation,body;
  if(type==='firewall'){
    const r=state.firewalls.find(f=>f.id===id)?.rules.find(x=>x.index===Number(index));title=r?'Edit firewall rule':'Add firewall rule';operation=r?'firewall.edit':'firewall.add';
    body=select('Physical port','port',[[-1,'All ports'],...portOptions],r?.port??-1)+select('Action','allow',[[true,'Allow'],[false,'Deny']],r?.allow??true)+field('Source IP / CIDR','source',r?.source||'','text','placeholder="Any address"')+field('Destination IP / CIDR','destination',r?.destination||'','text','placeholder="Any address"')+select('Protocol','protocol',[['TCP','TCP'],['UDP','UDP'],['Both','TCP + UDP']],r?.protocol||'Both')+field('Network port · 0 = any','networkPort',r?.networkPort??0,'number','min="0" max="65535" required')+`<label class="check full"><input name="bidirectional" type="checkbox" ${r?.bidirectional!==false?'checked':''}>Bidirectional</label>`;
  }else if(type==='route'){
    const r=state.routers.find(r=>r.id===id)?.routes.find(x=>x.id===Number(index));title=r?'Edit VLAN translation':'Add VLAN translation';operation=r?'router.route.edit':'router.route.add';
    body=field('Source VLAN','sourceVlan',r?.sourceVlan||'','number','min="1" max="4094" required')+field('Target VLAN','targetVlan',r?.targetVlan||'','number','min="1" max="4094" required')+field('Source IP / CIDR','sourceIp',r?.sourceIp||'','text','placeholder="Entire VLAN"')+field('Target IP / CIDR','targetIp',r?.targetIp||'','text','placeholder="Entire VLAN"')+'<p class="notice full">Translations also affect routers in the same ASN.</p>';
  }else{title='Add router subnet';operation='router.subnet.add';body=field('VLAN','vlan','','number','min="1" max="4094" required')+field('Network CIDR','cidr','','text','placeholder="10.0.1.0/24" required');}
  modal(title,titleOf(id),`<form id="rule-form" data-id="${esc(id)}" data-operation="${operation}" data-index="${index??''}"><div class="form-grid">${body}</div><div id="form-error" role="alert"></div></form>`,btn('Cancel','close')+`<button class="button primary" form="rule-form" ${state.readOnly?'disabled':''}>Review change</button>`);
}
function paintAllocationRoute(){
  const host=$('#allocation-route')||$('#device-route');if(!host||!state)return;
  if(host.closest('details:not([open])'))return;
  const live=host.id==='device-route',current=live?currentCustomerRoute(host.dataset.server,state):null,a=live?current.route:preview?.summary?.allocation;
  if(!a){host.textContent=current?.message||'Route is unavailable.';host.className='muted route-empty';delete host.dataset.signature;return;}
  host.className='';
  const route=allocationRoute(a,state),layout=live?physicalRouteLayout(route,host.clientWidth||980):routeLayout(route.nodes.length,host.clientWidth||980),byId=new Map(route.nodes.map(n=>[n.id,n]));
  const signature=JSON.stringify([Math.round(layout.width),route,current?.message]);if(host.dataset.signature===signature)return;
  const focused=document.activeElement?.closest('[data-route-index]')?.dataset.routeIndex;
  const edges=route.edges.map((edge,i)=>{
    const position=layout.edges[i],types=[...new Set(edge.links.map(mediumLabel))],medium=types.join(' + ')||'Cable data unavailable';
    const color=types.length===1?({UTP:'#6f9ac2',Fibre:'#bd92ed',QFibre:'#edb263',FC:'#76c9a0'})[edge.links[0]?.media]||'#9daab9':'#9daab9';
    const capacity=edge.links.length?bundleRate(edge.links):'Unknown / Unknown',label=(edge.links.length>1?edge.links.length+' × ':'')+medium;
    return `<g class="route-connection"><title>${esc(byId.get(edge.source).name+' → '+byId.get(edge.target).name+' · '+label+' · '+capacity)}</title><path d="${position.d}" stroke="${color}" class="route-cable"/>${position.arrow?`<polygon points="${position.arrow}" fill="${color}"/>`:''}<g class="route-edge-label"><text y="0" class="route-cable-type">${esc(label)}</text><text y="19" class="route-cable-speed">${esc(capacity)}</text></g></g>`;
  }).join('');
  const nodes=route.nodes.map((node,i)=>{
    const p=layout.positions[i],vlan=routeVlanLabel(node);
    const attrs=node.kind==='customer'?`data-action="customer" data-id="${node.customerId}"`:device(node.id)?`data-action="device" data-id="${esc(node.id)}"`:'';
    return `<li style="left:${p.x}px;top:${p.y}px;width:${p.w}px;height:${p.h}px"><${attrs?'button':'div'} ${attrs} class="route-node" data-route-index="${i}" title="${esc(node.name)}"><strong class="route-node-name">${esc(node.name)}</strong><span class="route-node-meta">${kindName(node.kind)} · ${esc(vlan)}</span><span class="route-node-state">${status({id:node.id,kind:node.kind,status:node.power.value})}${hasLife(node)||node.status==='broken'?`<span class="route-node-eol">EOL ${life(node)}</span>`:''}</span></${attrs?'button':'div'}></li>`;
  }).join('');
  host.dataset.signature=signature;
  host.innerHTML=`${current?.message?`<p class="notice warning">${esc(current.message)}</p>`:''}<div class="route-graph-wrap"><div class="route-canvas" style="width:${layout.width}px;height:${layout.height}px"><svg class="route-connectors" viewBox="0 0 ${layout.width} ${layout.height}" aria-hidden="true">${edges}</svg><ol class="route-nodes" aria-label="${live?'All physical connections':'Verified route'} from customer to server">${nodes}</ol></div></div>`;
  const labels=[...host.querySelectorAll('.route-edge-label')].map(label=>{
    const path=label.parentNode.querySelector('path'),length=path.getTotalLength(),w=Math.max(...[...label.children].map(t=>t.getComputedTextLength()))+8,candidates=[];
    for(const t of [.5,.3,.7,.15,.85]){const p=path.getPointAtLength(length*t);for(const dy of [0,-40,40,-20,20])for(const x of [p.x+12,p.x-w-12])candidates.push({x:Math.max(4,Math.min(layout.width-w-4,x)),y:p.y-28+dy});}
    return {label,w,h:36,candidates};
  });
  const boxes=placeCableLabels(labels,layout.positions);labels.forEach((item,i)=>item.label.setAttribute('transform',`translate(${boxes[i].x+4} ${boxes[i].y+13})`));
  if(focused!=null)host.querySelector(`[data-route-index="${Number(focused)}"]`)?.focus({preventScroll:true});
}
function showPreview(data){
  preview=data;const s=data.summary;let body;
  if(s.type==='allocation'){
    const a=s.allocation;body=`<div class="big-ip">${esc(a.ip)}</div><div class="notice">Pending assignment. Apply the change to update the running game, then save in the game to persist it.</div><div class="details-grid">${detail('Server',titleOf(a.serverId))}${detail('Subnet',a.subnet)}${detail('Current customer',customer(s.before?.customerId)?.name||'-')}${detail('Proposed customer',customer(a.customerId)?.name)}${detail('Current IP address',s.before?.ip||'No IP assigned')}${detail('Proposed IP address',a.ip)}${detail('Customer VLAN',a.vlan)}</div><details class="route-preview-details"><summary>Validated path</summary><div id="allocation-route"></div><p>Application ports checked: ${a.ports.join(', ')} (TCP + UDP).</p></details>`;
  }else if(s.type==='unassignment')body=`<div class="details-grid">${detail('Server',s.device)}${detail('Customer',customer(s.before.customerId)?.name||'-')}${detail('IP address',s.before.ip||'No IP assigned')}${detail('After removal','- · No IP assigned')}</div><p>The customer and IP assignment will be removed. ${s.after.automaticAccessPorts.length} automatic access ports will block all VLANs until reassigned.</p>`;
  else body=`<div class="diff-grid"><div><h3>Current</h3><pre>${esc(JSON.stringify(s.before,null,2)??'None')}</pre></div><div><h3>Proposed</h3><pre>${esc(JSON.stringify(s.after,null,2)??'Delete')}</pre></div></div>`;
  if(s.routerScope)body=`<div class="notice"><strong>${s.routerScope.asn>0?`ASN ${esc(s.routerScope.asn)}`:'This router'} · ${s.routerScope.routers.length} router${s.routerScope.routers.length===1?'':'s'}</strong><p>${s.routerScope.routers.map(id=>esc(titleOf(id))).join(', ')}</p><p>Adding or editing applies once to each router. Deleting also removes the first matching translation from the ASN peers.</p></div>`+body;
  modal(s.type==='allocation'?'Review assignment':s.title||'Review change',s.type==='allocation'?titleOf(s.allocation.serverId)+' · Pending change':s.device||'Apply to the running game',body+'<p class="muted">This preview expires after 60 seconds. Configuration is checked again before applying.</p>',btn('Cancel','close')+btn(s.type==='unassignment'?'Remove assignment':'Apply change','apply','',s.type==='unassignment'?'power-stop':'primary'));
  paintAllocationRoute();
}
function initPortEditor(id,selected=0,inline=false){
  const ports=state.ports.filter(p=>p.deviceId===id);if(!ports.length)return;
  const p=ports.find(p=>p.port===Number(selected))||ports[0];portEditor={id,inline,selected:new Set([p.port]),anchor:p.port,draft:{mode:p.mode,vlans:[...p.vlans],automatic:p.automatic&&p.role==='access'},search:''};
}
function openPorts(id,selected=0){initPortEditor(id,selected);paintPorts();}
function portEditorMarkup(){return paintPorts(true);}
function portHost(){return portEditor?.inline?$('#port-workspace'):$('#modal-content');}
const portRole=p=>p.role==='access'?'Server':p.role==='uplink'?'Trunk':'Free';
function portMedium(p){
  return [p.socket?.kind,p.media!=='Unknown'&&p.media,p.speedGbps>0&&rate(p.speedGbps)].filter(Boolean).join(' · ')||'—';
}
function portPanel(ports,id,selected){
  const {sockets,unplaced,columns,rows}=portPanelLayout(ports);
  const socketButton=(p,position='')=>{
    const label=['Port '+(p.port+1),portRole(p),p.peerId&&titleOf(p.peerId),portMedium(p)].filter(Boolean).join(' · ');
    const action=selected?`data-action="select-port" aria-pressed="${selected.has(p.port)}"`:`data-action="ports" data-id="${esc(id)}"`;
    return `<button type="button" class="port-socket ${esc(p.role)}" data-kind="${esc(p.socket?.kind)}" ${action} data-port="${p.port}" aria-label="${esc(label)}" title="${esc(label)}" ${position}><span>${p.port+1}</span></button>`;
  };
  const face=sockets.length?`<div class="port-scroll"><div class="port-chassis" style="--columns:${columns};--rows:${rows}">
    <div class="port-plane">${sockets.map(({port,x,y})=>socketButton(port,`style="--x:${x};--y:${y}"`)).join('')}</div>
  </div></div>`:'';
  const fallback=unplaced.length?`<div class="unplaced-ports"><small>Physical position unavailable</small>${unplaced.map(p=>socketButton(p)).join('')}</div>`:'';
  return `<div class="port-panel" role="group" aria-label="Device ports">
    <div class="port-key"><strong>${esc(device(id)?.model||'')}</strong>
      <span class="access">Server</span><span class="uplink">Trunk</span><span class="unused">Free</span>
    </div>${face}${fallback}
    <div class="port-hint">${selected?`<strong>${selected.size} selected</strong><span>Ctrl to toggle · Shift for a range</span>`:'Select a port to review its VLAN policy'}</div>
  </div>`;
}
function paintPorts(markupOnly=false){
  const e=portEditor,ports=state.ports.filter(p=>p.deviceId===e.id),selected=ports.filter(p=>e.selected.has(p.port)),expected=[...new Set(selected.map(p=>p.expectedVlan))];
  const canAuto=selected.length>0&&selected.every(p=>p.role==='access')&&expected.length===1&&!!expected[0];
  if(!canAuto)e.draft.automatic=false;
  if(e.draft.automatic){e.draft.mode='allow';e.draft.vlans=[expected[0]];}
  const selectedRows=table(['Port','Connected device','Media / capacity','Current policy'],selected.map(p=>row('device',`data-id="${esc(p.peerId||e.id)}"`,`<td>${p.port+1}</td><td>${esc(titleOf(p.peerId))}</td><td>${esc(portMedium(p))}</td><td>${esc(portSummary(p))}</td>`)).join(''));
  const body=`${portPanel(ports,e.id,e.selected)}${selectedRows}<div class="port-editor"><div class="toolbar">${canAuto?`<label class="check"><input id="automatic-policy" type="checkbox" ${e.draft.automatic?'checked':''}>Follow server VLAN ${expected[0]}</label>`:''}<select id="policy-mode" aria-label="Policy mode" ${e.draft.automatic?'disabled':''}>${options([['allow','Allow selected VLANs only'],['deny','Block selected VLANs only']],e.draft.mode)}</select></div><div id="vlan-editor"></div></div><div id="form-error" role="alert"></div>`;
  const actions=btn('Review policy','review-policy',state.readOnly||!selected.length?'disabled':'','primary');
  if(markupOnly)return {body,actions};
  const offset=portHost()?.querySelector('.port-scroll')?.scrollLeft;
  if(e.inline&&$('#port-workspace'))$('#port-workspace').innerHTML=body+`<div class="editor-actions">${actions}</div>`;
  else modal('VLAN ports',titleOf(e.id),body,btn('Close','close')+actions);
  paintVlanLists();enhanceColumnTables(portHost(),'port-editor');
  const scroller=portHost()?.querySelector('.port-scroll');
  if(scroller&&offset)scroller.scrollLeft=offset;
}
function vlanUniverse(){
  const e=portEditor,values=new Map((state.vlans||[]).map(v=>[v.id,v.name]));for(const v of e.draft.vlans)if(!values.has(v))values.set(v,'');
  const search=e.search.trim().toLowerCase();if(/^\d+$/.test(search)){const id=Number(search);if(id>=1&&id<=4094&&!values.has(id))values.set(id,'');}
  return [...values].filter(([id,name])=>!search||`${id} ${name}`.toLowerCase().includes(search)).sort((a,b)=>a[0]-b[0]);
}
function paintVlanLists(){
  const e=portEditor,editor=portHost()?.querySelector('#vlan-editor');if(!editor)return;
  const values=vlanUniverse(),chips=allow=>values.filter(([id])=>allows(e.draft,id)===allow).map(([id,name])=>`<button class="vlan-chip" draggable="${!e.draft.automatic}" data-action="move-vlan" data-vlan="${id}" data-allow="${!allow}" ${e.draft.automatic?'disabled':''}><strong>VLAN ${id}</strong><small>${esc(name||'Unnamed VLAN')}</small></button>`).join('');
  const denied=e.draft.mode==='allow'?4094-e.draft.vlans.length:e.draft.vlans.length;
  editor.innerHTML=`<input id="vlan-search" class="search" value="${esc(e.search)}" placeholder="Find VLAN or customer…" aria-label="VLAN search"><p class="muted">${4094-denied} allowed · ${denied} blocked · Click or drag to move</p><div class="vlan-lists"><div class="vlan-list" data-drop-allow="true"><h3>Allowed</h3><div>${chips(true)||'<p class="muted">No matching VLANs.</p>'}</div></div><div class="vlan-list" data-drop-allow="false"><h3>Blocked</h3><div>${chips(false)||'<p class="muted">No matching VLANs.</p>'}</div></div></div>`;
}
async function requestPreview(path,body){try{showPreview(await api(path,body));}catch(e){if($('#form-error'))$('#form-error').textContent=e.message;else toast(e.message,true);}}
function jumpRack(id){const target=rack(id);if(target&&selectedFloor!=='all'){const floors=rackFloors(state.racks),fl=rackFloor(target,floors).id;if(selectedFloor!==fl){selectedFloor=fl;mainStamp='';}}if(page()!=='racks'){query='';location.hash='racks';render();}else if(!document.getElementById('rack-'+id)){query='';render();}$('#modal').close();const el=document.getElementById('rack-'+id);el?.scrollIntoView({behavior:matchMedia('(prefers-reduced-motion: reduce)').matches?'instant':'smooth',block:'start'});el?.classList.add('highlight');setTimeout(()=>el?.classList.remove('highlight'),2500);}
document.addEventListener('click',async event=>{
  const el=event.target.closest('[data-action]');if(!el||el.disabled)return;
  const {action,id,index}=el.dataset;
  try{
    if(action==='close'){$('#modal').close();preview=null;}
    else if(action==='navigate'){location.hash=el.dataset.page;}
    else if(action==='topology-mode'){topologyMode=el.dataset.mode==='devices'?'devices':'racks';mainStamp='';render();}
    else if(action==='topology-collapse'){expandedRacks.clear();mainStamp='';render();}
    else if(action==='topology-focus'){if(graphView?.focusRack(id)){topologyFocus=id;document.querySelectorAll('.graph-rack-choice').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.id===id)));}}
    else if(action==='rack')jumpRack(id);
    else if(action==='rack-floor'){selectedFloor=el.dataset.floor||'all';mainStamp='';render();}
    else if(action==='device')openDevice(id);
    else if(action==='rules-device'){ruleDeviceId=id;mainStamp='';render();}
    else if(action==='rules-tab'){rulesTab=el.dataset.tab;mainStamp='';render();}
    else if(action==='ports-device'){portDeviceId=id;initPortEditor(id,0,true);mainStamp='';render();}
    else if(action==='choose-customer')chooseCustomer(id);
    else if(action==='device-power'){
      if(powerBusy.has(id))return;powerBusy.add(id);el.disabled=true;updateLive();
      try{const result=await api('device/power',{deviceId:id,on:el.dataset.on==='true'});const d=device(id);if(d)d.status=result.status;if(page()!=='topology')mainStamp='';render();if($('#modal').open&&modalDevice===id)openDevice(id,modalTab);toast(result.auditWarning||result.message,!!result.auditWarning);}
      finally{powerBusy.delete(id);updateLive();}
    }
    else if(action==='device-tab')openDevice(modalDevice,el.dataset.tab);
    else if(action==='san-assign'){const input=[...document.querySelectorAll('#modal .san-tb')].find(x=>x.dataset.server===el.dataset.server);const tb=Number(input?.value);if(!input||input.value===''||!Number.isFinite(tb)||tb<0)throw new Error('Enter the size in TB, zero or more.');await sanApply(id,[{serverId:el.dataset.server,gb:Math.round(tb*1000)}]);}
    else if(action==='san-fill'){const d=device(id);if(!d?.san)return;const plan=sanFillPlan(d);await sanApply(id,plan,'Assign storage by link speed?\n'+plan.map(p=>`${titleOf(p.serverId)}: ${sanTb(p.gb)}`).join('\n'));}
    else if(action==='san-clear'){const d=device(id);if(!d?.san)return;const list=d.san.servers.filter(v=>v.assignedGB>0).map(v=>({serverId:v.id,gb:0}));await sanApply(id,list,`Release all storage on ${d.name} (${list.length} servers)?`);}
    else if(action==='unassign')await requestPreview('change/preview',{operation:'server.unassign',deviceId:id});
    else if(action==='customer')openCustomer(id);
    else if(action==='scope'){const s=customer(id)?.scopes.find(s=>s.appId===Number(el.dataset.app));if(s)modal('Contract network',customer(id).name,`<div class="details-grid">${detail('Network',s.cidr)}${detail('VLAN',s.vlan)}${detail('Hardware family',family(s.serverType))}${detail('Capacity',s.capacity)}</div>`);}
    else if(action==='cable')openCable(id);
    else if(action==='bundle')openBundle(index);
    else if(action==='graph-node'){const n=graph.nodes.find(n=>n.id===id);if(n?.isRackSummary){expandedRacks.add(String(n.rackId));topologyFocus=n.rackId;pendingRackFocus=n.rackId;mainStamp='';render();}else if(n?.kind==='customer'&&n.customerId>=0)openCustomer(n.customerId);else if(n?.kind==='rack')jumpRack(id.slice(5));else openDevice(id);}
    else if(action==='allocate')allocationForm(id);
    else if(action==='rule-info')ruleInfo(el.dataset.type,id,index,el.dataset.vlan);
    else if(action.endsWith('-form'))ruleForm(action.replace('-form',''),id,index);
    else if(action.endsWith('-delete')){const type=action.replace('-delete','');await requestPreview('change/preview',{deviceId:id,operation:type==='subnet'?'router.subnet.delete':type==='route'?'router.route.delete':'firewall.delete',index:Number(index),routeId:Number(index),vlan:Number(el.dataset.vlan)});}
    else if(action==='ports')openPorts(id,el.dataset.port);
    else if(action==='select-port'){
      const e=portEditor,n=Number(el.dataset.port);
      if(event.shiftKey){for(const p of state.ports)if(p.deviceId===e.id&&p.port>=Math.min(e.anchor,n)&&p.port<=Math.max(e.anchor,n))e.selected.add(p.port);}
      else if(event.ctrlKey||event.metaKey){if(e.selected.has(n))e.selected.delete(n);else e.selected.add(n);e.anchor=n;}
      else{e.selected=new Set([n]);e.anchor=n;const p=state.ports.find(p=>p.deviceId===e.id&&p.port===n);e.draft={mode:p.mode,vlans:[...p.vlans],automatic:p.automatic&&p.role==='access'};}
      paintPorts();
      portHost().querySelector(`[data-action="select-port"][data-port="${n}"]`)?.focus({preventScroll:true});
    }else if(action==='move-vlan'){portEditor.draft=moveVlan(portEditor.draft,Number(el.dataset.vlan),el.dataset.allow==='true');paintVlanLists();}
    else if(action==='review-policy'){const e=portEditor;await requestPreview('change/preview',{operation:'port.policy',deviceId:e.id,ports:[...e.selected],...e.draft});}
    else if(action==='apply'){
      if(!preview)return;el.disabled=true;
      try{const result=await api('apply',{ticket:preview.ticket});preview=null;$('#modal').close();toast(result.message||'Applied.');mainStamp='';await poll();}
      catch(e){toast(e.message,true);el.disabled=false;}
    }
  }catch(e){toast(e.message,true);}
});
document.addEventListener('focusin',event=>{if(event.target.id==='customer-search')paintCustomerChoices();});
document.addEventListener('toggle',event=>{if(event.target.matches?.('.route-preview-details')&&event.target.open)paintAllocationRoute();},true);
document.addEventListener('pointerdown',event=>{if(!event.target.closest('.customer-combobox')&&$('#customer-options')){$('#customer-options').hidden=true;$('#customer-search').setAttribute('aria-expanded','false');}});
document.addEventListener('keydown',event=>{
  if(event.target.id==='customer-search'){
    const input=event.target,list=$('#customer-options');
    if(['ArrowDown','ArrowUp'].includes(event.key)){
      event.preventDefault();if(list.hidden)paintCustomerChoices();const items=[...list.querySelectorAll('[role="option"]')];if(!items.length)return;
      let index=items.findIndex(o=>o.getAttribute('aria-selected')==='true');index=(index+(event.key==='ArrowDown'?1:-1)+items.length)%items.length;
      items.forEach((o,i)=>o.setAttribute('aria-selected',String(i===index)));input.setAttribute('aria-activedescendant',items[index].id);items[index].scrollIntoView({block:'nearest'});return;
    }
    if(event.key==='Enter'&&!list.hidden){event.preventDefault();const item=list.querySelector('[aria-selected="true"]');if(item)chooseCustomer(item.dataset.id);return;}
    if(event.key==='Escape'&&!list.hidden){event.preventDefault();event.stopPropagation();list.hidden=true;input.setAttribute('aria-expanded','false');return;}
  }
  if(event.target.id==='rack-search'&&event.key==='Enter'){event.preventDefault();const q=query.trim().toLowerCase(),found=state.racks.find(r=>r.name.toLowerCase()===q)||state.racks.find(r=>r.name.toLowerCase().includes(q));if(found)jumpRack(found.id);return;}const el=event.target.closest('tr[data-action],g[data-action],.rack-device[data-action]');if(el&&event.target===el&&['Enter',' '].includes(event.key)){event.preventDefault();el.dispatchEvent(new MouseEvent('click',{bubbles:true}));}
});
document.addEventListener('submit',async event=>{
  const form=event.target;if(!['allocate-form','rule-form','cable-media-form'].includes(form.id))return;event.preventDefault();
  const button=document.querySelector(`button[form="${form.id}"]`)||form.querySelector('button[type="submit"]');button.disabled=true;
  try{
    const data=Object.fromEntries(new FormData(form));
    if(form.id==='allocate-form'){
      if(data.customerId===''||!customer(data.customerId)){$('#form-error').textContent='Choose a customer from the list.';return;}
      await requestPreview('allocate/preview',{serverId:form.dataset.server,customerId:Number(data.customerId),ip:(data.ip||'').trim()});
    }
    else if(form.id==='cable-media-form')await requestPreview('change/preview',{operation:'cable.media',cableId:Number(form.dataset.cable),medium:data.medium});
    else{
      for(const key of ['port','networkPort','sourceVlan','targetVlan','vlan'])if(key in data)data[key]=Number(data[key]);
      data.allow=data.allow==='true';data.bidirectional=form.elements.bidirectional?.checked||false;data.operation=form.dataset.operation;data.deviceId=form.dataset.id;
      if(form.dataset.index!==''){data.index=Number(form.dataset.index);data.routeId=Number(form.dataset.index);}
      await requestPreview('change/preview',data);
    }
  }finally{if(button.isConnected)button.disabled=false;}
});
document.addEventListener('input',event=>{
  const el=event.target;
  if(el.dataset.settingsFilter){settingsSearch[el.dataset.settingsFilter]=el.value;const q=el.value.trim().toLowerCase();el.closest('.settings-nav').querySelectorAll('.device-choice').forEach(button=>button.hidden=!button.dataset.search.includes(q));}
  else if(el.id==='search'||el.id==='rack-search'){const pos=el.selectionStart,id=el.id;query=el.value;render();const next=document.getElementById(id);next?.focus({preventScroll:true});next?.setSelectionRange(pos,pos);}
  else if(el.id==='vlan-search'){const pos=el.selectionStart;portEditor.search=el.value;paintVlanLists();const input=portHost().querySelector('#vlan-search');input.focus();input.setSelectionRange(pos,pos);}
  else if(el.id==='customer-search'){const matches=state.customers.filter(c=>c.name.toLowerCase()===el.value.trim().toLowerCase());$('#customer-choice-value').value=matches.length===1?matches[0].id:'';el.setCustomValidity(matches.length===1?'':'Choose a customer from the list.');paintCustomerChoices();}
});
document.addEventListener('change',event=>{
  const el=event.target;
  if(el.id==='kind-filter'){kindFilter=el.value;render();}else if(el.id==='customer-filter'){customerFilter=el.value;render();}
  else if(el.id==='expanded'){expanded=el.checked;render();}
  else if(el.id==='automatic-policy'){portEditor.draft.automatic=el.checked;paintPorts();}
  else if(el.id==='policy-mode'){const blocked=new Set(portEditor.draft.vlans),old=portEditor.draft.mode;portEditor.draft={mode:el.value,automatic:false,vlans:old===el.value?[...blocked]:Array.from({length:4094},(_,i)=>i+1).filter(v=>!blocked.has(v))};paintVlanLists();}
});
document.addEventListener('dragstart',event=>{const el=event.target.closest('[data-vlan]');if(!el||portEditor?.draft.automatic){event.preventDefault();return;}event.dataTransfer.setData('text/plain',el.dataset.vlan);event.dataTransfer.effectAllowed='move';});
document.addEventListener('dragover',event=>{if(event.target.closest('[data-drop-allow]')&&!portEditor?.draft.automatic){event.preventDefault();event.dataTransfer.dropEffect='move';}});
document.addEventListener('drop',event=>{const target=event.target.closest('[data-drop-allow]');if(!target||portEditor?.draft.automatic)return;event.preventDefault();const vlan=Number(event.dataTransfer.getData('text/plain'));if(Number.isInteger(vlan)&&vlan>=1&&vlan<=4094){portEditor.draft=moveVlan(portEditor.draft,vlan,target.dataset.dropAllow==='true');paintVlanLists();}});
window.addEventListener('hashchange',()=>{query='';mainStamp='';render();});
window.addEventListener('focus',()=>poll());
window.addEventListener('resize',paintAllocationRoute);
poll();setInterval(()=>{if(!document.hidden)poll(true);},1000);

document.addEventListener('input',event=>{if(event.target.id==='graph-rack-search'){const q=event.target.value.trim().toLowerCase();document.querySelectorAll('.graph-rack-choice').forEach(b=>b.hidden=!b.dataset.rackName.includes(q));}});
