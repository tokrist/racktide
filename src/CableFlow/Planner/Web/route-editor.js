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
      for(let i=1;i<line.length;i++){const a=line[i-1],b=line[i],d=Math.hypot(a.x-b.x,a.y-b.y,a.z-b.z);if(d>.001&&d<=1.25)railSegments.push([a,b]);}
    }
  }
  return railSegments;
}
let laneWorld=null,laneForHolder=new Map();
function routeAllowed(h){
  if(laneWorld!==world){laneWorld=world;laneForHolder=new Map((world.lanes||[]).flatMap(l=>l.holders.map(h=>[h,l.id])));}
  const rule=state.rules?.[laneForHolder.get(h.id)]||state.rules?.[h.sectionId];
  return !rule||rule.media.includes(routeEdit.medium)&&(routeEdit.customer?rule.customer:rule.internal)&&(!rule.role||rule.role==='Any'||rule.role===(routeEdit.role||'Any'));
}
function routeHolders(){
  const layer=$('#route-layer').value,height=$('#route-height').value;
  return world.holders.filter(h=>(layer==='all'||layer==='overhead'&&!h.rackId||layer==='rack'&&routeEdit.racks.includes(h.rackId))&&(height==='all'||Math.abs(h.position.y-Number(height))<.026));
}
function routeHeights(){
  const layer=$('#route-layer').value,old=$('#route-height').value;
  const values=[...new Set(world.holders.filter(h=>layer==='all'||layer==='overhead'&&!h.rackId||layer==='rack'&&routeEdit.racks.includes(h.rackId)).map(h=>(Math.round(h.position.y*20)/20).toFixed(2)))].sort((a,b)=>Number(b)-Number(a));
  $('#route-height').innerHTML=options([['all','All heights'],...values.map(y=>[y,`${y} m`])],old);
}
function openRoute(request,save){
  const pp=ports(),nn=nodes(),a=pp.get(request.a),b=pp.get(request.b);
  if(!a||!b)throw Error('Choose both endpoint ports first.');
  const da=nn.get(a.deviceId),db=nn.get(b.deviceId);
  routeEdit={request,save,via:[...request.via||[]],medium:request.medium||a.medium,role:request.role||'Any',customer:da.kind==='customer'||db.kind==='customer',racks:[da.rackId,db.rackId].filter(Boolean)};
  $('#route-endpoints').textContent=`${portName(request.a)} → ${portName(request.b)} · ${routeEdit.medium}`;
  $('#route-layer').value='overhead';$('#route-mode').value=request.exactRoute?'exact':'auto';routeHeights();$('#route-dialog').showModal();requestAnimationFrame(fitRoute);
}
function fitRoute(){
  if(!routeEdit)return;
  const ps=[...world.racks.map(r=>r.position),...world.ports.filter(p=>p.id===routeEdit.request.a||p.id===routeEdit.request.b).map(p=>p.position)];
  const xs=ps.map(p=>p.x),ys=ps.map(p=>-p.z),x=Math.min(...xs)-1,y=Math.min(...ys)-1;
  let w=Math.max(2,Math.max(...xs)-x+1),h=Math.max(2,Math.max(...ys)-y+1);
  const ratio=Math.max(1,routeSvg().clientWidth)/Math.max(1,routeSvg().clientHeight);
  if(w/h<ratio)w=h*ratio;else h=w/ratio;
  routeBox={x,y,w,h};renderRoute();
}
function renderRoute(){
  if(!routeEdit||!routeBox)return;
  const {x,y,w,h}=routeBox,svg=routeSvg(),radius=w/Math.max(1,svg.clientWidth)*3,hh=new Map(world.holders.map(v=>[v.id,v]));
  svg.setAttribute('viewBox',`${x} ${y} ${w} ${h}`);
  const grid=new Set(),shown=[];
  // Cluster only the display. Clicking at any zoom still resolves an actual
  // holder, and zooming exposes the individual hooks.
  for(const hook of routeHolders()){
    const p=hook.position;if(p.x<x||p.x>x+w||-p.z<y||-p.z>y+h)continue;
    const key=`${Math.floor((p.x-x)/(radius*3))},${Math.floor((-p.z-y)/(radius*3))}`;
    if(!grid.has(key)){grid.add(key);shown.push(hook);}
  }
  let html=`<path class="route-rail" d="${routeRails().filter(([a])=>$('#route-height').value==='all'||Math.abs(a.y-Number($('#route-height').value))<.026).map(([a,b])=>`M${a.x},${-a.z}L${b.x},${-b.z}`).join(' ')}"/>`;
  html+=world.racks.map(r=>`<g><rect class="rack" x="${r.position.x-.3}" y="${-r.position.z-.4}" width=".6" height=".8"/>${svg.clientWidth/w>28?`<text x="${r.position.x}" y="${-r.position.z}" font-size="${radius*3}" text-anchor="middle" dominant-baseline="central">${esc(r.name)}</text>`:''}</g>`).join('');
  html+=shown.map(v=>`<circle class="route-hook ${routeAllowed(v)?'allowed':'blocked'}" cx="${v.position.x}" cy="${-v.position.z}" r="${radius}" data-hook="${esc(v.id)}" tabindex="0" role="button" aria-label="Holder X ${v.position.x.toFixed(2)}, Y ${v.position.y.toFixed(2)}, Z ${v.position.z.toFixed(2)}"/>`).join('');
  const points=[ports().get(routeEdit.request.a).position,...routeEdit.via.map(id=>hh.get(id)?.position),ports().get(routeEdit.request.b).position].filter(Boolean);
  html+=`<polyline class="route-guide" points="${points.map(p=>`${p.x},${-p.z}`).join(' ')}"/>`;
  routeEdit.via.forEach((id,i)=>{const hook=hh.get(id);if(hook)html+=`<g class="route-waypoint"><circle cx="${hook.position.x}" cy="${-hook.position.z}" r="${radius*2.4}"/><text x="${hook.position.x}" y="${-hook.position.z}" font-size="${radius*3}" text-anchor="middle" dominant-baseline="central">${i+1}</text></g>`;});
  for(const [id,label] of [[routeEdit.request.a,'A'],[routeEdit.request.b,'B']]){const p=ports().get(id).position;html+=`<g class="route-endpoint"><circle cx="${p.x}" cy="${-p.z}" r="${radius*2.4}"/><text x="${p.x}" y="${-p.z}" font-size="${radius*3}" text-anchor="middle" dominant-baseline="central">${label}</text></g>`;}
  svg.innerHTML=html;
  $('#route-stops').innerHTML=routeEdit.via.map((id,i)=>{const v=hh.get(id),s=world.sections.find(s=>s.id===v?.sectionId);return `<li>${esc(s?.name||'Missing holder')} · X ${v?.position.x.toFixed(2)??'-'} / Y ${v?.position.y.toFixed(2)??'-'} / Z ${v?.position.z.toFixed(2)??'-'} <button data-stop-up="${i}" ${i===0?'disabled':''} aria-label="Move waypoint ${i+1} earlier">↑</button> <button data-stop-remove="${i}" aria-label="Remove waypoint ${i+1}">×</button></li>`;}).join('');
  $('#route-hint').textContent=routeEdit.via.length?`${routeEdit.via.length} required waypoints. Review will validate the connecting paths.`:'Automatic route. No required waypoints.';
  $('#route-undo').disabled=routeEdit.via.length===0;
}
function addRouteHook(id){
  const hook=world.holders.find(h=>h.id===id);if(!hook)return;
  if(!routeAllowed(hook)){$('#route-hint').textContent='This section forbids the selected medium or cable class.';return;}
  if(routeEdit.via.includes(id))return;
  if(routeEdit.via.length>=64){$('#route-hint').textContent='Use at most 64 waypoints.';return;}
  routeEdit.via.push(id);renderRoute();
}
$('#route-layer').addEventListener('change',()=>{routeHeights();renderRoute();});
$('#route-height').addEventListener('change',renderRoute);
$('#route-fit').addEventListener('click',fitRoute);
$('#route-undo').addEventListener('click',()=>{routeEdit.via.pop();renderRoute();});
$('#route-reset').addEventListener('click',()=>{routeEdit.via=[];renderRoute();});
$('#route-close').addEventListener('click',()=>$('#route-dialog').close());
$('#route-dialog').addEventListener('close',()=>{routeEdit=null;routeDrag=null;});
$('#route-save').addEventListener('click',guard(async()=>{const {save,via}=routeEdit,exact=$('#route-mode').value==='exact';if(exact&&!via.length){$('#route-hint').textContent='Mark at least one real holder, or select automatic routing.';return;}await save([...via],exact);$('#route-dialog').close();}));
$('#route-stops').addEventListener('click',e=>{const b=e.target.closest('button');if(!b)return;if(b.dataset.stopRemove!==undefined)routeEdit.via.splice(Number(b.dataset.stopRemove),1);if(b.dataset.stopUp!==undefined){const i=Number(b.dataset.stopUp);[routeEdit.via[i-1],routeEdit.via[i]]=[routeEdit.via[i],routeEdit.via[i-1]];}renderRoute();});
routeSvg().addEventListener('pointerdown',e=>{if(e.button!==0)return;routeDrag={x:e.clientX,y:e.clientY,box:{...routeBox},moved:false,hook:e.target.closest('[data-hook]')?.dataset.hook};routeSvg().setPointerCapture(e.pointerId);});
routeSvg().addEventListener('pointermove',e=>{if(!routeDrag)return;const dx=e.clientX-routeDrag.x,dy=e.clientY-routeDrag.y;if(Math.hypot(dx,dy)>4)routeDrag.moved=true;if(routeDrag.moved){const b=routeSvg().getBoundingClientRect();routeBox={...routeDrag.box,x:routeDrag.box.x-dx/b.width*routeBox.w,y:routeDrag.box.y-dy/b.height*routeBox.h};renderRoute();}});
routeSvg().addEventListener('pointerup',e=>{const drag=routeDrag;routeDrag=null;if(routeSvg().hasPointerCapture(e.pointerId))routeSvg().releasePointerCapture(e.pointerId);if(drag&&!drag.moved&&drag.hook)addRouteHook(drag.hook);});
routeSvg().addEventListener('pointercancel',()=>routeDrag=null);
routeSvg().addEventListener('wheel',e=>{e.preventDefault();const bounds=routeSvg().getBoundingClientRect(),atX=(e.clientX-bounds.left)/bounds.width,atY=(e.clientY-bounds.top)/bounds.height,factor=Math.exp(Math.max(-1,Math.min(1,e.deltaY/500))),width=Math.max(.5,Math.min(150,routeBox.w*factor)),height=width*routeBox.h/routeBox.w;routeBox={x:routeBox.x+atX*(routeBox.w-width),y:routeBox.y+atY*(routeBox.h-height),w:width,h:height};renderRoute();},{passive:false});
routeSvg().addEventListener('keydown',e=>{if(e.key==='Enter'||e.key===' '){const hook=e.target.closest('[data-hook]');if(hook){e.preventDefault();addRouteHook(hook.dataset.hook);}}});
