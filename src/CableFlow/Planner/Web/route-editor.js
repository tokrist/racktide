'use strict';
let routeEdit=null,routeBox=null,routeDrag=null;
let railWorld=null,railSegments=[];
const routeSvg=()=>$('#route-editor');
function routeRails(){
  if(railWorld===world)return railSegments;railWorld=world;railSegments=[];
  for(const axis of ['x','z']){
    const other=axis==='x'?'z':'x',groups=new Map();
    for(const h of world.holders){if(h.rackId)continue;const p=h.position,key=`${h.sectionId}/${Math.round(p.y/.02)}/${Math.round(p[other]/.015)}`;if(!groups.has(key))groups.set(key,[]);groups.get(key).push(p);}
    for(const line of groups.values()){
      line.sort((a,b)=>a[axis]-b[axis]);
      // Draw a continuous run once instead of a separate SVG stroke for each hook.
      for(let i=1,start=0;i<=line.length;i++){
        const a=line[i-1],b=line[i];
        if(b&&Math.hypot(a.x-b.x,a.y-b.y,a.z-b.z)<=1.25)continue;
        if(a[axis]-line[start][axis]>.001)railSegments.push([line[start],a]);
        start=i;
      }
    }
  }
  return railSegments;
}
let laneWorld=null,laneForHolder,laneInfo,sectionNames;
function indexRouteLanes(){
  if(laneWorld===world)return;
  laneWorld=world;laneForHolder=new Map();laneInfo=new Map();
  sectionNames=new Map(world.sections.map(s=>[s.id,s.name]));
  for(const lane of world.lanes||[]){
    laneInfo.set(lane.id,lane);
    for(const id of lane.holders)laneForHolder.set(id,lane.id);
  }
}
function routeAllowed(h){
  if(routeEdit.issue?.restrictedHolder===h.id)return false;
  const rule=state.rules?.[h.id]||state.rules?.[laneForHolder.get(h.id)]||state.rules?.[h.sectionId];
  return !rule||rule.media.includes(routeEdit.medium)&&(routeEdit.customer?rule.customer:rule.internal)&&(!rule.role||rule.role==='Any'||rule.role===(routeEdit.role||'Any'));
}
function routeHolders(){
  const layer=$('#route-layer').value,height=$('#route-height').value;
  if(routeEdit.filter!==layer+height){
    routeEdit.filter=layer+height;
    routeEdit.visible=world.holders.filter(h=>(layer==='all'||layer==='overhead'&&!h.rackId||layer==='rack'&&routeEdit.racks.includes(h.rackId))&&(height==='all'||Math.abs(h.position.y-Number(height))<.026));
  }
  return routeEdit.visible;
}
function routeHeights(){
  const layer=$('#route-layer').value,old=$('#route-height').value;
  const values=[...new Set(world.holders.filter(h=>layer==='all'||layer==='overhead'&&!h.rackId||layer==='rack'&&routeEdit.racks.includes(h.rackId)).map(h=>(Math.round(h.position.y*20)/20).toFixed(2)))].sort((a,b)=>Number(b)-Number(a));
  $('#route-height').innerHTML=options([['all','All heights'],...values.map(y=>[y,`${y} m`])],old);
}
function endpointPins(edit){
  if($('#route-mode').value==='exact')return {startHook:null,endHook:null};
  return {startHook:edit.startHook||null,endHook:edit.endHook||null};
}
// Read the actual transition to the overhead. An eligible hook in the
// middle of the route is not the drop, even if it is the only candidate.
function endpointHook(edit,key){
  const path=edit.wire?.holders||[],from=key==='startHook';
  for(let i=0;i<path.length;i++){
    const id=path[from?i:path.length-1-i];
    if(!edit.holders.get(id)?.rackId)return CableFlowHooks.get(world,id);
  }
}
function renderEndpointPins(){
  const edit=routeEdit,row=$('#route-pins');
  const exact=$('#route-mode').value==='exact';
  $('#route-layer').disabled=$('#route-height').disabled=!!edit.picking;
  $('#route-save').disabled=!edit.wire||!!edit.picking;
  row.innerHTML=(edit.ends||[]).map(({key,name,ids})=>{
    const actual=endpointHook(edit,key);
    if(exact||!ids.length)return actual?'<span>'+name+' hook · '+actual.label+'</span>':'';
    const pin=edit[key],requested=pin&&CableFlowHooks.get(world,pin);
    const label=edit.wire?(actual?.label||'No numbered hook'):(requested?.label||'');
    const automatic=!pin&&(!edit.wire||actual);
    return '<div><button data-pick-end="'+key+'" aria-pressed="'+(edit.picking===key)+'">'+name+
      ' hook · '+(automatic?'Auto ':'')+label+'</button>'+
      (pin?'<button data-unpin="'+key+'" aria-label="Reset '+name+' hook">Auto</button>':'')+'</div>';
  }).join('')+(edit.picking?'<span>Pick a numbered hook on the map or select Fit to cancel.</span>':'');
  row.hidden=!row.innerHTML;
}
function stopPicking(){
  const edit=routeEdit;
  if(!edit?.picking)return;
  edit.picking=null;
  $('#route-layer').value=edit.previousLayer;routeHeights();
  $('#route-height').value=edit.previousHeight;
  renderEndpointPins();
}
function pickEnd(key,id){
  const edit=routeEdit;
  edit[key]=id;stopPicking();edit.moved=false;
  redrawEditedRoute();
}
$('#route-pins').addEventListener('click',e=>{
  const b=e.target.closest('button');
  if(!b||!routeEdit)return;
  if(b.dataset.unpin){pickEnd(b.dataset.unpin,null);return;}
  const key=b.dataset.pickEnd,edit=routeEdit;
  if(edit.picking===key){fitRoute();return;}
  if(!edit.picking){
    edit.previousLayer=$('#route-layer').value;
    edit.previousHeight=$('#route-height').value;
  }
  edit.picking=key;edit.moved=true;
  const {ids,rackId}=edit.ends.find(end=>end.key===key);
  const points=ids.map(id=>edit.holders.get(id).position);
  const rack=rackId&&world.racks.find(r=>r.id===rackId);
  if(rack)points.push(rack.position);
  $('#route-layer').value='overhead';routeHeights();
  $('#route-height').value=(Math.round(points[0].y*20)/20).toFixed(2);
  renderEndpointPins();frameRoute(points,rack ? .5 : .12);
});
function pinMarkers(radius){
  const edit=routeEdit,key=edit.picking;
  if(!key)return '';
  const end=edit.ends.find(e=>e.key===key);
  const selected=endpointHook(edit,key)?.id||edit[key];
  const hooks=end.ids.map(id=>CableFlowHooks.get(world,id));
  let r=radius*5;
  for(let i=1;i<hooks.length;i++){
    const p=hooks[i-1].position,q=hooks[i].position;
    r=Math.min(r,Math.hypot(p.x-q.x,p.z-q.z)*.46);
  }
  return hooks.map(({id,position:p,label})=>{
    return '<g class="pin-marker" data-pin="'+esc(id)+'" tabindex="0" role="button" aria-label="'+
      end.name+' hook '+label+'" aria-pressed="'+(selected===id)+'" transform="translate('+p.x+' '+(-p.z)+')">'+
      '<circle r="'+r+'"/><text text-anchor="middle" dominant-baseline="central" font-size="'+r*.8+'">'+label+'</text></g>';
  }).join('');
}
function openRoute(request,save,review=null,diagnose=false){
  indexRouteLanes();
  const pp=ports(),nn=nodes(),a=pp.get(request.a),b=pp.get(request.b);
  if(!a||!b)throw Error('Choose both endpoint ports first.');
  const da=nn.get(a.deviceId),db=nn.get(b.deviceId),style=review?.wire||CableFlowReview.effective(world,request);
  const local=da.rackId&&da.rackId===db.rackId;
  const ends=local||style.medium==='FC'?[]:[['startHook','Start',da],['endHook','End',db]]
    .map(([key,name,d])=>({key,name,rackId:d.rackId,ids:CableFlowHooks.candidates(world,d)}));
  routeEdit={request,save,ends,startHook:request.startHook,endHook:request.endHook,via:[...request.via||[]],medium:style.medium,role:style.role,customer:da.kind==='customer'||db.kind==='customer',
    racks:[da.rackId,db.rackId].filter(Boolean),holders:new Map(world.holders.map(h=>[h.id,h])),
    planId:review?state.planId:null,revision,settings:state.routeSettings??0};
  $('#route-endpoints').textContent=portName(request.a)+' → '+portName(request.b)+' · '+style.medium;
  $('#route-mode').value=request.exactRoute?'exact':'auto';
  $('#route-layer').value=diagnose?'all':'overhead';
  routeHeights();$('#route-height').value='all';
  routeBox=null;
  $('#route-dialog').showModal();
  // A reviewed wire already contains the actual ordered holder IDs.
  if(review)showRoutePreview(review);
  else redrawEditedRoute(true);
  if(diagnose&&routeEdit.issue)focusIssue();else fitRoute();
}
function routeProblem(problem,error){
  if(!problem)return null;
  const point=routeEdit.holders.get(problem.holder)?.position||ports().get(problem.port)?.position;
  if(!point)return null;
  const restriction=['medium','class','role','side'].includes(problem.kind);
  const path=problem.reached.map(id=>routeEdit.holders.get(id)?.position).filter(Boolean);
  $('#route-reason').textContent=describeRestriction(problem,error);
  $('#route-reached').hidden=!path.length;
  const label=restriction?'Rule restriction':problem.kind==='endpoint'?'Missing entry':'Path stops here';
  $('#route-marker').textContent=label+' · '+point.y.toFixed(2)+' m';
  $('#route-diagnosis').classList.toggle('restriction',restriction);
  return {point,path,restriction,ruleId:problem.ruleId,restrictedHolder:restriction?problem.holder:null};
}
function showRoutePreview({wire=null,problem=null,error=''},pending=false){
  const edit=routeEdit;
  edit.issue=routeProblem(problem,error);
  $('#route-rule').hidden=!edit.issue?.ruleId;
  edit.wire=wire;
  if(wire)edit.role=wire.role;
  $('#route-help').hidden=!!edit.issue;
  $('#route-diagnosis').hidden=!edit.issue;
  $('#route-dialog').setAttribute('aria-busy',String(pending));
  const hint=$('#route-hint');
  hint.classList.toggle('route-error',!!error&&!edit.issue);
  const count=(n,label)=>n+' '+label+(n===1?'':'s');
  hint.textContent=pending?'Calculating route…':edit.issue?.ruleId?'Edit the blocking rule or choose another path.':edit.issue?'Choose another holder or change the cable.':
    error||(!wire?'No route available.':(wire.holders.length?count(wire.holders.length,'holder'):'Direct connection')+' · up to '+wire.length.toFixed(2)+' m · '+count(edit.via.length,'waypoint'));
  renderEndpointPins();renderStops();renderLaneList();renderRoute();
}
function renderLaneList(){
  const edit=routeEdit,list=$('#route-lanes');
  edit.steps=[];
  for(const id of edit.wire?.holders||[]){
    const lane=laneForHolder.get(id);
    if(!lane)continue;
    const step=edit.steps.at(-1),point=edit.holders.get(id).position;
    if(step?.lane===lane)step.points.push(point);
    else edit.steps.push({lane,points:[point]});
  }
  list.hidden=!edit.steps.length;
  list.innerHTML=edit.steps.map(({lane,points},index)=>{
    const info=laneInfo.get(lane),p=points[0],name=sectionNames.get(info.sectionId)||'Overhead';
    const title=name+' · X '+p.x.toFixed(2)+' / Y '+p.y.toFixed(2)+' / Z '+p.z.toFixed(2);
    return '<button type="button" data-route-step="'+index+'" title="'+esc(title)+'" aria-label="Focus '+esc(title+' · '+info.name)+'"><span>'+(index+1)+'</span> '+esc(info.name)+'</button>';
  }).join('');
}
$('#route-lanes').addEventListener('click',event=>{
  const button=event.target.closest('button[data-route-step]');
  if(!button||!routeEdit)return;
  stopPicking();
  routeEdit.moved=true;
  $('#route-layer').value='overhead';routeHeights();$('#route-height').value='all';
  frameRoute(routeEdit.steps[Number(button.dataset.routeStep)].points,.32);
});
function cancelRoutePreview(){
  clearTimeout(routeEdit?.timer);
  routeEdit?.controller?.abort();
}
function redrawEditedRoute(initial=false){
  cancelRoutePreview();
  const edit=routeEdit,controller=new AbortController();
  edit.controller=controller;
  const wire={...edit.request,...endpointPins(edit),via:[...edit.via],exactRoute:$('#route-mode').value==='exact'};
  if(wire.exactRoute&&!wire.via.length){showRoutePreview({error:'Mark the holders in order for an exact route.'});return;}
  showRoutePreview({},true);
  edit.timer=setTimeout(async()=>{
    let preview;
    try{
      preview=await requestJson('route-preview',{revision:edit.revision,routeSettings:edit.settings,planId:edit.planId,wire},controller.signal);
    }catch(error){preview={error:error.message};}
    if(controller.signal.aborted||routeEdit!==edit)return;
    showRoutePreview(preview);
    if(!edit.moved)fitRoute();
  },initial?0:150);
}
function focusIssue(){
  if(!routeEdit?.issue)return;
  $('#route-layer').value='all';routeHeights();$('#route-height').value='all';
  const p=routeEdit.issue.point,svg=routeSvg();
  const w=Math.min(8,Math.max(3,svg.clientWidth/170)),h=w*svg.clientHeight/Math.max(1,svg.clientWidth);
  routeBox={x:p.x-w/2,y:-p.z-h/2,w,h};renderRoute();
}
function problemOverlay(issue,radius){
  const p=issue.point,x=p.x,y=-p.z,r=radius*3;
  const path=issue.path.length?[ports().get(routeEdit.request.a).position,...issue.path]:[];
  const end=path.at(-1);
  const points=path.map(v=>`${v.x},${-v.z}`).join(' ');
  // Keep the marker visible on top of clustered hooks, even for vertical gaps.
  return `<g class="route-problem ${issue.restriction?'restriction':''}">
    ${end?`<polyline class="reached" points="${points}"/><circle class="reached-end" cx="${end.x}" cy="${-end.z}" r="${radius*1.7}"/>`:''}
    ${end&&issue.restriction?`<line class="restricted-edge" x1="${end.x}" y1="${-end.z}" x2="${x}" y2="${y}"/>`:''}
    <g transform="translate(${x} ${y})"><circle r="${r*1.6}" class="problem-halo"/><circle r="${r}"/>
    <path d="M0 ${-r*.5}V${r*.06} M0 ${r*.5}v.0001"/></g></g>`;
}
$('#route-rule').addEventListener('click',guard(()=>openRestriction(routeEdit?.issue?.ruleId,routeEdit?.issue?.restrictedHolder)));
$('#route-focus').addEventListener('click',focusIssue);
function fitRoute(){
  if(!routeEdit||!world)return;
  stopPicking();
  const ps=routePoints();
  if(routeEdit.issue)ps.push(...routeEdit.issue.path,routeEdit.issue.point);
  frameRoute(ps,1);
}
function routePoints(){
  const {request,wire,via,holders}=routeEdit;
  return [ports().get(request.a).position,...(wire?.holders||via).map(id=>holders.get(id)?.position),ports().get(request.b).position].filter(Boolean);
}
function frameRoute(ps,padding){
  const xs=ps.map(p=>p.x),ys=ps.map(p=>-p.z),x=Math.min(...xs),y=Math.min(...ys);
  const dx=Math.max(...xs)-x,dy=Math.max(...ys)-y;
  let w=dx+padding*2,h=dy+padding*2;
  const ratio=Math.max(1,routeSvg().clientWidth)/Math.max(1,routeSvg().clientHeight);
  if(w/h<ratio)w=h*ratio;else h=w/ratio;
  routeBox={x:x+(dx-w)/2,y:y+(dy-h)/2,w,h};renderRoute();
}
function renderStops(){
  const hh=routeEdit.holders;
  $('#route-stops').innerHTML=routeEdit.via.map((id,i)=>{const v=hh.get(id),s=world.sections.find(s=>s.id===v?.sectionId);return `<li>${esc(s?.name||'Missing holder')} · X ${v?.position.x.toFixed(2)??'-'} / Y ${v?.position.y.toFixed(2)??'-'} / Z ${v?.position.z.toFixed(2)??'-'} <button data-stop-up="${i}" ${i===0?'disabled':''} aria-label="Move waypoint ${i+1} earlier">↑</button> <button data-stop-remove="${i}" aria-label="Remove waypoint ${i+1}">×</button></li>`;}).join('');
  $('#route-undo').disabled=routeEdit.via.length===0;
}
function renderRoute(){
  if(!routeEdit||!routeBox||!world)return;
  const {x,y,w,h}=routeBox,svg=routeSvg(),radius=w/Math.max(1,svg.clientWidth)*3,hh=routeEdit.holders;
  svg.setAttribute('viewBox',`${x} ${y} ${w} ${h}`);
  const grid=new Set(),shown=[];
  // Cluster only the display. Clicking at any zoom still resolves an actual
  // holder, and zooming exposes the individual hooks.
  for(const hook of routeHolders()){
    const p=hook.position;if(p.x<x||p.x>x+w||-p.z<y||-p.z>y+h)continue;
    const spacing=radius*(w>18?5:3);
    const key=`${Math.floor((p.x-x)/spacing)},${Math.floor((-p.z-y)/spacing)}`;
    if(!grid.has(key)){grid.add(key);shown.push(hook);}
  }
  const routeFloors=typeof CableFlowMapGeometry==='object'&&CableFlowMapGeometry.floors?CableFlowMapGeometry.floors(world):[];
  const routeHeight=$('#route-height').value,routeFloor=routeFloors.length>1&&routeHeight!=='all'?CableFlowMapGeometry.floorForY(routeFloors,Number(routeHeight))?.id||'all':'all';
  const visibleRacks=world.racks.filter(r=>!routeFloors.length||routeFloor==='all'||CableFlowMapGeometry.onFloor(routeFloors,routeFloor,r.position.y));
  const rails=routeRails().filter(([a,b])=>(routeHeight==='all'||Math.abs(a.y-Number(routeHeight))<.026)&&
    Math.max(a.x,b.x)>=x&&Math.min(a.x,b.x)<=x+w&&Math.max(-a.z,-b.z)>=y&&Math.min(-a.z,-b.z)<=y+h);
  let html=`<path class="route-rail" d="${rails.map(([a,b])=>`M${a.x},${-a.z}L${b.x},${-b.z}`).join(' ')}"/>`;
  html+=visibleRacks.map(r=>{
    const {width,depth}=CableFlowHooks.footprint(world,r);
    const label=svg.clientWidth/w*width>Math.max(28,r.name.length*6);
    return `<g transform="translate(${r.position.x} ${-r.position.z})"><rect class="rack" transform="rotate(${r.yaw||0})"
      x="${-width/2}" y="${-depth/2}" width="${width}" height="${depth}" rx=".03" fill-opacity=".26"/>
      <title>${esc(r.name)}</title>${label?`<text font-size="${radius*3}" text-anchor="middle" dominant-baseline="central">${esc(r.name)}</text>`:''}</g>`;
  }).join('');
  html+=shown.map(v=>`<circle class="route-hook ${routeAllowed(v)?'allowed':'blocked'}" cx="${v.position.x}" cy="${-v.position.z}" r="${radius}" data-hook="${esc(v.id)}" tabindex="0" role="button" aria-label="Holder X ${v.position.x.toFixed(2)}, Y ${v.position.y.toFixed(2)}, Z ${v.position.z.toFixed(2)}"/>`).join('');
  if(routeEdit.wire){
    const points=routePoints().map(p=>p.x+','+(-p.z)).join(' ');
    const color=/^#[0-9a-f]{6}$/i.test(routeEdit.wire.color)?routeEdit.wire.color:'#8ab9f2';
    html+='<g class="route-preview"><polyline class="route-outline" points="'+points+'"/><polyline stroke="'+color+'" points="'+points+'"/></g>';
  }
  routeEdit.via.forEach((id,i)=>{const hook=hh.get(id);if(hook)html+=`<g class="route-waypoint"><circle cx="${hook.position.x}" cy="${-hook.position.z}" r="${radius*2.4}"/><text x="${hook.position.x}" y="${-hook.position.z}" font-size="${radius*3}" text-anchor="middle" dominant-baseline="central">${i+1}</text></g>`;});
  for(const [id,label] of [[routeEdit.request.a,'A'],[routeEdit.request.b,'B']]){const p=ports().get(id).position;html+=`<g class="route-endpoint"><circle cx="${p.x}" cy="${-p.z}" r="${radius*2.4}"/><text x="${p.x}" y="${-p.z}" font-size="${radius*3}" text-anchor="middle" dominant-baseline="central">${label}</text></g>`;}
  if(routeEdit.issue)html+=problemOverlay(routeEdit.issue,radius);
  svg.innerHTML=html+pinMarkers(radius);
}
function addRouteHook(id){
  const hook=routeEdit?.holders.get(id);if(!hook||routeEdit.picking)return;
  if(!routeAllowed(hook)){
    $('#route-hint').textContent=hook.connector&&routeEdit.wire?.holders.includes(id)?
      'Automatic rack drop only. This support cannot be a waypoint.':
      'Check the cable type, class, role and rack side for this holder.';
    return;
  }
  if(routeEdit.via.includes(id))return;
  if(routeEdit.via.length>=64){$('#route-hint').textContent='Use at most 64 waypoints.';return;}
  routeEdit.via.push(id);redrawEditedRoute();
}
$('#route-layer').addEventListener('change',()=>{routeHeights();renderRoute();});
$('#route-height').addEventListener('change',renderRoute);
$('#route-fit').addEventListener('click',()=>{routeEdit.moved=false;fitRoute();});
$('#route-mode').addEventListener('change',()=>{stopPicking();routeEdit.moved=false;redrawEditedRoute();});
$('#route-undo').addEventListener('click',()=>{routeEdit.via.pop();redrawEditedRoute();});
$('#route-reset').addEventListener('click',()=>{stopPicking();routeEdit.via=[];routeEdit.startHook=routeEdit.endHook=null;routeEdit.moved=false;$('#route-mode').value='auto';redrawEditedRoute();});
$('#route-close').addEventListener('click',()=>$('#route-dialog').close());
function invalidateRoute(s){
  if(!routeEdit||s.ready&&s.revision===routeEdit.revision&&(s.routeSettings??0)===routeEdit.settings&&(!routeEdit.planId||s.planId===routeEdit.planId))return;
  cancelRoutePreview();
  $('#route-dialog').close();
  routeEdit=null;routeDrag=null;
}
$('#route-dialog').addEventListener('close',()=>{if(!$('#route-dialog').open){cancelRoutePreview();routeEdit=null;routeDrag=null;}});
routeSvg().addEventListener('wheel',()=>{routeEdit.moved=true;},{passive:true});
routeSvg().addEventListener('pointerdown',()=>{routeEdit.moved=true;});
$('#route-save').addEventListener('click',guard(async()=>{
  if(!routeEdit?.wire)return;
  const {save,via,wire}=routeEdit;
  await save([...via],$('#route-mode').value==='exact',wire,endpointPins(routeEdit));
  $('#route-dialog').close();
}));
$('#route-stops').addEventListener('click',e=>{const b=e.target.closest('button');if(!b)return;if(b.dataset.stopRemove!==undefined)routeEdit.via.splice(Number(b.dataset.stopRemove),1);if(b.dataset.stopUp!==undefined){const i=Number(b.dataset.stopUp);[routeEdit.via[i-1],routeEdit.via[i]]=[routeEdit.via[i],routeEdit.via[i-1]];}redrawEditedRoute();});
routeSvg().addEventListener('pointerdown',e=>{if(e.button!==0)return;routeDrag={x:e.clientX,y:e.clientY,box:{...routeBox},moved:false,pin:e.target.closest('[data-pin]')?.dataset.pin,hook:e.target.closest('[data-hook]')?.dataset.hook};routeSvg().setPointerCapture(e.pointerId);});
routeSvg().addEventListener('pointermove',e=>{if(!routeDrag)return;const dx=e.clientX-routeDrag.x,dy=e.clientY-routeDrag.y;if(Math.hypot(dx,dy)>4)routeDrag.moved=true;if(routeDrag.moved){const b=routeSvg().getBoundingClientRect();routeBox={...routeDrag.box,x:routeDrag.box.x-dx/b.width*routeBox.w,y:routeDrag.box.y-dy/b.height*routeBox.h};const {x,y,w,h}=routeBox;routeSvg().setAttribute('viewBox',`${x} ${y} ${w} ${h}`);}});
routeSvg().addEventListener('pointerup',e=>{const drag=routeDrag;routeDrag=null;if(routeSvg().hasPointerCapture(e.pointerId))routeSvg().releasePointerCapture(e.pointerId);if(drag?.moved)renderRoute();else if(drag?.pin&&routeEdit.picking)pickEnd(routeEdit.picking,drag.pin);else if(drag?.hook)addRouteHook(drag.hook);});
routeSvg().addEventListener('pointercancel',()=>{routeDrag=null;renderRoute();});
routeSvg().addEventListener('wheel',e=>{e.preventDefault();const bounds=routeSvg().getBoundingClientRect(),atX=(e.clientX-bounds.left)/bounds.width,atY=(e.clientY-bounds.top)/bounds.height,factor=Math.exp(Math.max(-1,Math.min(1,e.deltaY/500))),width=Math.max(.5,Math.min(150,routeBox.w*factor)),height=width*routeBox.h/routeBox.w;routeBox={x:routeBox.x+atX*(routeBox.w-width),y:routeBox.y+atY*(routeBox.h-height),w:width,h:height};renderRoute();},{passive:false});
routeSvg().addEventListener('keydown',e=>{if(e.key==='Enter'||e.key===' '){const pin=e.target.closest('[data-pin]');if(pin&&routeEdit.picking){e.preventDefault();pickEnd(routeEdit.picking,pin.dataset.pin);return;}const hook=e.target.closest('[data-hook]');if(hook){e.preventDefault();addRouteHook(hook.dataset.hook);}}});
