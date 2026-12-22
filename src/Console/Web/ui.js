export const kindName = k => ({server:'Server',switch:'Switch',router:'Router',firewall:'Firewall',patchpanel:'Patch panel',equipment:'Equipment',customer:'Customer',internet:'Internet'})[k] || k;
export const plural = (k,n=2) => n===1?kindName(k).toLowerCase():({switch:'switches',patchpanel:'patch panels',equipment:'equipment'})[k] || kindName(k).toLowerCase()+'s';
export const family = n => ['System X','RISC','Mainframe','GPU'][n] ?? 'Unknown';
export const assigned = ip => !!ip && ip !== '0.0.0.0';

// View the panel from the cable side, as in Cabling. Work in socket pitches
// so the CSS can resize the chassis without ever wrapping a bank of ports.
export function portPanelLayout(ports){
  const points=ports.filter(({socket:s})=>s&&[s.x,s.y,s.z].every(Number.isFinite));
  const face=points.reduce((sum,p)=>sum+p.socket.z,0)<0?1:-1;
  const dx=(a,b)=>Math.abs(a.socket.x-b.socket.x);
  const dy=(a,b)=>Math.abs(a.socket.y-b.socket.y);
  // Coincident transforms occur on logical ports of some modded devices.
  // Keep both addresses selectable instead of stacking their hit targets.
  const placed=points.filter(a=>!points.some(b=>a!==b&&Math.max(dx(a,b),dy(a,b))<.0005));
  const unplaced=ports.filter(p=>!placed.includes(p));
  if(!placed.length)return {sockets:[],unplaced,columns:0,rows:0};

  let pitchY=Infinity,pitchX=Infinity;
  for(const a of placed)for(const b of placed){
    if(a!==b)pitchY=Math.min(pitchY,Math.max(dx(a,b),dy(a,b)));
  }
  // Only neighbours whose vertical hit areas intersect need X clearance.
  for(const a of placed)for(const b of placed){
    if(a!==b&&dy(a,b)<pitchY)pitchX=Math.min(pitchX,dx(a,b));
  }
  if(!Number.isFinite(pitchX))pitchX=pitchY;
  function axis(coordinate,pitch){
    const sorted=placed.slice().sort((a,b)=>coordinate(a)-coordinate(b));
    const positions=new Map();
    let last=coordinate(sorted[0]),offset=0;
    for(const p of sorted){
      const next=coordinate(p),gap=(next-last)/pitch;
      // Shorten wide empty spaces between banks while preserving small offsets.
      offset+=gap<=1.5?gap:Math.min(4,1.5+Math.log2(gap/1.5));
      positions.set(p,offset);last=next;
    }
    return {positions,size:offset+1};
  }
  const x=axis(p=>face*p.socket.x,pitchX),y=axis(p=>-p.socket.y,pitchY);
  const sockets=placed.map(port=>({port,x:x.positions.get(port),y:y.positions.get(port)}));
  return {sockets,unplaced,columns:x.size,rows:y.size};
}
export function duplicateAddresses(devices){const counts=new Map();for(const d of devices)if(d.kind==='server'&&assigned(d.ip)){const key=d.ip.split('.').map(Number).join('.');counts.set(key,(counts.get(key)||0)+1);}return new Set([...counts].filter(([,n])=>n>1).map(([ip])=>ip));}
export const lifeState = d => d.status==='broken'?'broken':!(d.ratedSeconds>0||d.remainingSeconds>=0)?'unknown':d.remainingSeconds<=0?'critical':d.ratedSeconds>0&&d.remainingSeconds/d.ratedSeconds<=.15?'warning':'healthy';
export function rackBaseY(rack){
  if(Number.isFinite(rack?.y))return rack.y;
  const ys=(rack?.slots||[]).map(s=>s?.y).filter(Number.isFinite);
  return ys.length?Math.min(...ys):0;
}
export function rackFloors(racks,gap=2.5){
  const ys=(racks||[]).map(rackBaseY).filter(Number.isFinite).sort((a,b)=>a-b);
  if(!ys.length)return [{id:'f1',index:1,label:'Floor 1',base:0,min:-Infinity,max:Infinity}];
  const groups=[[ys[0]]];
  for(let i=1;i<ys.length;i++){
    if(ys[i]-groups.at(-1).at(-1)>gap)groups.push([ys[i]]);
    else groups.at(-1).push(ys[i]);
  }
  const bases=groups.map(g=>g.reduce((s,v)=>s+v,0)/g.length);
  return bases.map((base,i)=>{
    const min=i===0?-Infinity:Math.min(base-.2,Math.max((bases[i-1]+base)/2,base-.8));
    const max=i===bases.length-1?Infinity:Math.min(bases[i+1]-.2,Math.max((base+bases[i+1])/2,bases[i+1]-.8));
    return {id:`f${i+1}`,index:i+1,label:`Floor ${i+1}`,base,min,max};
  });
}
export function rackFloor(rack,floors){
  if(!floors?.length)return {id:'f1',index:1,label:'Floor 1',base:0,min:-Infinity,max:Infinity};
  const y=rackBaseY(rack);
  return floors.find(f=>y>=f.min&&y<f.max)||floors.at(-1);
}
export function floorLayout(racks){
  if(!racks.length)return {width:160,height:80,nodes:[],dividers:[]};
  const levels=values=>values.slice().sort((a,b)=>a-b).reduce((out,v)=>{if(!out.length||v-out.at(-1)>.04)out.push(v);return out;},[]);
  // Wide empty aisles separate rooms. Compress each room's rows independently
  // so a staggered DMZ cannot introduce empty rows in the main hall.
  const w=60,h=44,pad=12,top=24,pitch=.805,rooms=[],dividers=[],positions=new Map();
  for(const r of racks.slice().sort((a,b)=>a.x-b.x)){
    if(!rooms.length||r.x-rooms.at(-1).at(-1).x>6*pitch)rooms.push([]);
    rooms.at(-1).push(r);
  }
  const nearest=(values,v)=>values.reduce((best,x,i)=>Math.abs(v-x)<Math.abs(v-values[best])?i:best,0);
  const main=rooms.reduce((a,b)=>a.length>=b.length?a:b),reference=levels(main.map(r=>r.z)).reverse();
  let left=pad,bottom=0;
  for(const room of rooms){
    if(left>pad){dividers.push(left+36);left+=72;}
    const xs=levels(room.map(r=>r.x)),zs=levels(room.map(r=>r.z)).reverse();
    const offset=nearest(reference,zs[0]),columns=[left];
    for(let i=1;i<xs.length;i++)columns.push(columns.at(-1)+Math.min(w+12,(xs[i]-xs[i-1])*w/pitch));
    const rowEnd=new Map();
    for(const r of room){
      const py=top+(offset+nearest(zs,r.z))*(h+8),px=Math.max(rowEnd.get(py)??left,columns[nearest(xs,r.x)]);
      positions.set(r,{px,py,w,h});rowEnd.set(py,px+w);bottom=Math.max(bottom,py+h);
    }
    left=Math.max(...rowEnd.values());
  }
  return {width:left+pad,height:bottom+20,dividers,nodes:racks.map(r=>({...r,...positions.get(r)}))};
}
export function mountFloorPlan(root,{camera:initial,onCamera=()=>{}}={}){
  const svg=root.querySelector('.floor-svg'),world=svg.querySelector('.floor-world');
  const content={width:Number(svg.dataset.width),height:Number(svg.dataset.height)};
  let camera=initial?{...initial}:{x:0,y:0,scale:1,manual:false},width=0,height=0,drag=null,suppressClick=false,paintFrame=0;
  const events=new AbortController(),signal=events.signal;
  const fitScale=()=>Math.min(1,width/content.width,height/content.height);
  const paint=()=>{
    if(paintFrame)return;
    paintFrame=requestAnimationFrame(()=>{paintFrame=0;
    world.setAttribute('transform',`translate(${camera.x} ${camera.y}) scale(${camera.scale})`);
    onCamera({...camera});
    });
  };
  const fit=()=>{camera={x:(width-content.width*fitScale())/2,y:(height-content.height*fitScale())/2,scale:fitScale(),manual:false};paint();};
  const zoom=(factor,x=width/2,y=height/2)=>{
    const scale=Math.max(Math.min(.25,fitScale()),Math.min(4,camera.scale*factor)),ratio=scale/camera.scale;
    camera={x:x-(x-camera.x)*ratio,y:y-(y-camera.y)*ratio,scale,manual:true};paint();
  };
  const resize=()=>{
    const next=svg.getBoundingClientRect();if(!next.width||!next.height)return;
    const previous={width,height};width=next.width;height=next.height;svg.setAttribute('viewBox',`0 0 ${width} ${height}`);
    if(!camera.manual)fit();else{if(previous.width){camera.x+=(width-previous.width)/2;camera.y+=(height-previous.height)/2;}paint();}
  };
  const finish=event=>{
    if(!drag||event.pointerId!==drag.id)return;
    const ended=drag;drag=null;suppressClick=ended.moved;root.classList.remove('floor-dragging');
    if(ended.capture.hasPointerCapture(ended.id))ended.capture.releasePointerCapture(ended.id);
  };
  svg.addEventListener('pointerdown',event=>{
    if(event.button!==0||event.isPrimary===false||drag)return;
    suppressClick=false;
    // Capture on the rack itself so a stationary click still activates it.
    const capture=event.target.closest('.floor-rack')||svg;
    drag={id:event.pointerId,x:event.clientX,y:event.clientY,camera:{...camera},moved:false,capture};
    capture.setPointerCapture(event.pointerId);
  },{signal});
  svg.addEventListener('pointermove',event=>{
    if(!drag||event.pointerId!==drag.id)return;
    const dx=event.clientX-drag.x,dy=event.clientY-drag.y;
    if(!drag.moved&&Math.hypot(dx,dy)<5)return;
    drag.moved=true;event.preventDefault();root.classList.add('floor-dragging');
    camera={...drag.camera,x:drag.camera.x+dx,y:drag.camera.y+dy,manual:true};paint();
  },{signal});
  for(const name of ['pointerup','pointercancel','lostpointercapture'])svg.addEventListener(name,finish,{signal});
  svg.addEventListener('click',event=>{if(suppressClick&&event.detail!==0){suppressClick=false;event.preventDefault();event.stopPropagation();}},{capture:true,signal});
  svg.addEventListener('wheel',event=>{
    if(drag||event.ctrlKey||event.metaKey)return;
    event.preventDefault();const bounds=svg.getBoundingClientRect();
    zoom(Math.exp(-Math.max(-200,Math.min(200,event.deltaY))*.002),event.clientX-bounds.left,event.clientY-bounds.top);
  },{passive:false,signal});
  svg.addEventListener('keydown',event=>{
    if(event.target!==svg)return;
    const step=event.shiftKey?100:30,delta=new Map([['ArrowLeft',[step,0]],['ArrowRight',[-step,0]],['ArrowUp',[0,step]],['ArrowDown',[0,-step]]]).get(event.key);
    if(delta){event.preventDefault();camera={...camera,x:camera.x+delta[0],y:camera.y+delta[1],manual:true};paint();}
    else if(event.key==='Home'){event.preventDefault();fit();}
    else if(['+','=','-'].includes(event.key)){event.preventDefault();zoom(event.key==='-'?1/1.2:1.2);}
  },{signal});
  svg.addEventListener('focusin',event=>{
    const rack=event.target.closest('.floor-rack');if(!rack||!rack.matches(':focus-visible'))return;
    const view=svg.getBoundingClientRect(),box=rack.getBoundingClientRect(),pad=8;
    const dx=box.left<view.left+pad?view.left+pad-box.left:box.right>view.right-pad?view.right-pad-box.right:0;
    const dy=box.top<view.top+pad?view.top+pad-box.top:box.bottom>view.bottom-pad?view.bottom-pad-box.bottom:0;
    if(dx||dy){camera={...camera,x:camera.x+dx,y:camera.y+dy,manual:true};paint();}
  },{signal});
  root.querySelectorAll('[data-floor-control]').forEach(button=>button.addEventListener('click',()=>{
    if(button.dataset.floorControl==='fit')fit();else zoom(button.dataset.floorControl==='in'?1.2:1/1.2);
  },{signal}));
  const observer=new ResizeObserver(resize);observer.observe(svg);resize();
  return {camera:()=>({...camera}),interacting:()=>drag!==null,destroy(){if(paintFrame)cancelAnimationFrame(paintFrame);paintFrame=0;onCamera({...camera});events.abort();observer.disconnect();if(drag?.capture.hasPointerCapture(drag.id))drag.capture.releasePointerCapture(drag.id);drag=null;root.classList.remove('floor-dragging');}};
}
export function duration(seconds) {
  if (!Number.isFinite(seconds)) return 'Unknown';
  if (seconds <= 0) return 'Expired';
  const s=Math.floor(seconds), d=Math.floor(s/86400), h=Math.floor(s%86400/3600), m=Math.floor(s%3600/60);
  return d ? `${d}d ${h}h` : h ? `${h}h ${m}m` : m ? `${m}m ${s%60}s` : `${s}s`;
}
export function rate(gbps) {
  if (!Number.isFinite(gbps) || gbps<0) return 'Unknown';
  if (gbps===0) return '0 bps';
  const value=gbps>=1000?gbps/1000:gbps>=1?gbps:gbps>=.001?gbps*1000:gbps*1e6;
  const unit=gbps>=1000?'Tbps':gbps>=1?'Gbps':gbps>=.001?'Mbps':'Kbps';
  return `${Number(value.toPrecision(4))} ${unit}`;
}
export const allows = (policy,vlan) => policy.mode==='allow' ? policy.vlans.includes(vlan) : !policy.vlans.includes(vlan);
export function moveVlan(policy,vlan,allowed) {
  const values=new Set(policy.vlans);
  if ((policy.mode==='allow')===allowed) values.add(vlan); else values.delete(vlan);
  return {...policy,vlans:[...values].sort((a,b)=>a-b),automatic:false};
}
export { topology } from './layout.js';
export const compatibleSnapshotVersion = version => /^(?:0\.(?:2|3)|1\.2)\.\d+$/.test(String(version));
export function canReuseSnapshot(previous,next,loadedVersion){
  return !!previous?.instance&&previous.instance===next.instance&&
    Number.isSafeInteger(next.snapshotVersion)&&loadedVersion===next.snapshotVersion&&
    previous.consoleKey===next.consoleKey&&previous.cablingAvailable===next.cablingAvailable;
}
export const isSanDevice = device => device?.kind==='equipment' && Array.isArray(device.details) && device.details.some(x=>x.startsWith('Device ID:'));
export const supportsPower = device => ['server','switch','router','firewall'].includes(device?.kind) || isSanDevice(device);

export function powerState(device={}) {
  if(device.status==='broken')return {value:'broken',label:'Broken'};
  if(device.status==='on')return {value:'on',label:'On'};
  if(device.status==='off')return {value:'off',label:'Off'};
  if(['customer','internet'].includes(device.kind))return {value:'external',label:'External'};
  if(device.kind==='patchpanel')return {value:'passive',label:'Passive'};
  return {value:'unknown',label:'Unknown'};
}

export function allocationRoute(allocation,snapshot) {
  const devices=new Map((snapshot.devices||[]).map(d=>[d.id,d]));
  const customers=new Map((snapshot.customers||[]).map(c=>[c.id,c]));
  const nodes=(allocation.graph?.nodes||allocation.path||[]).map(hop=>{
    const native=devices.get(hop.id),external=native?.kind==='customer'||String(hop.id).startsWith('Base_');
    const observed=Number(hop.observedAt)>Number(snapshot.capturedAt||0)?{...native,...hop}:native;
    const customerId=external?(native?.customerId>=0?native.customerId:allocation.customerId):null;
    const kind=external?'customer':native?.kind||'equipment';
    return {...native,...hop,kind,customerId,status:observed?.status,remainingSeconds:observed?.remainingSeconds,ratedSeconds:observed?.ratedSeconds,name:external?(customers.get(customerId)?.name||'Customer'):(native?.name||hop.name||hop.id),power:powerState({...observed,kind})};
  });
  const connections=allocation.graph?.edges||nodes.slice(1).map((node,i)=>({source:nodes[i].id,target:node.id}));
  const edges=connections.map(edge=>({...edge,links:(snapshot.links||[]).filter(l=>edge.linkIds?edge.linkIds.includes(l.id):
    l.source===edge.source&&l.target===edge.target||l.source===edge.target&&l.target===edge.source).sort((a,b)=>a.id-b.id)}));
  return {nodes,edges};
}

function physicalBranches(serverId,roots,snapshot,scope){
  const source=roots[0],rootIds=new Set(roots),devices=new Map(snapshot.devices.map(d=>[d.id,d]));
  const allowed=id=>{const d=devices.get(id);return d&&(id===serverId||rootIds.has(id)||!['server','customer','internet'].includes(d.kind));};
  const alias=id=>rootIds.has(id)?source:id,bundles=new Map();
  for(const l of snapshot.links||[]){
    if(!allowed(l.source)||!allowed(l.target))continue;
    const [a,b]=[alias(l.source),alias(l.target)].sort();if(a===b)continue;
    const key=JSON.stringify([a,b]);if(!bundles.has(key))bundles.set(key,{a,b,linkIds:[]});bundles.get(key).linkIds.push(l.id);
  }
  const edges=[...bundles.values()],adjacent=new Map();
  edges.forEach((e,i)=>{for(const [a,b]of [[e.a,e.b],[e.b,e.a]]){if(!adjacent.has(a))adjacent.set(a,[]);adjacent.get(a).push({peer:b,edge:i});}});
  // Only biconnected blocks on the customer-to-server block-tree path belong
  // to a simple physical route. This excludes dangling racks and side loops
  // without enumerating exponentially many combinations of redundant paths.
  const discovered=new Map(),low=new Map(),stack=[],blocks=[];let tick=0;
  function visit(id,parent=-1){
    discovered.set(id,++tick);low.set(id,tick);
    for(const {peer,edge}of adjacent.get(id)||[]){
      if(!discovered.has(peer)){
        stack.push(edge);visit(peer,edge);low.set(id,Math.min(low.get(id),low.get(peer)));
        if(low.get(peer)>=discovered.get(id)){const block=[];let next;do{next=stack.pop();block.push(next);}while(next!==edge);blocks.push(block);}
      }else if(edge!==parent&&discovered.get(peer)<discovered.get(id)){stack.push(edge);low.set(id,Math.min(low.get(id),discovered.get(peer)));}
    }
  }
  visit(source);
  const tree=new Map(),join=(a,b)=>{if(!tree.has(a))tree.set(a,[]);tree.get(a).push(b);};
  blocks.forEach((block,i)=>{const ids=new Set(block.flatMap(e=>[edges[e].a,edges[e].b]));for(const id of ids){join('b:'+i,'n:'+id);join('n:'+id,'b:'+i);}});
  const start='n:'+source,end='n:'+serverId,queue=[start],previous=new Map([[start,null]]);
  for(let i=0;i<queue.length&&!previous.has(end);i++)for(const peer of tree.get(queue[i])||[])if(!previous.has(peer)){previous.set(peer,queue[i]);queue.push(peer);}
  if(!previous.has(end))return {nodes:[],edges:[]};
  const keep=new Set();for(let at=end;at!==null;at=previous.get(at))if(at.startsWith('b:'))for(const edge of blocks[Number(at.slice(2))])keep.add(edge);
  const kept=[...keep].sort((a,b)=>a-b).map(i=>edges[i]),ids=new Set(kept.flatMap(e=>[e.a,e.b]));
  const depth=new Map([[source,0]]),pending=[source];
  for(let i=0;i<pending.length;i++)for(const e of kept){const peer=e.a===pending[i]?e.b:e.b===pending[i]?e.a:null;if(peer&&peer!==serverId&&!depth.has(peer)){depth.set(peer,depth.get(pending[i])+1);pending.push(peer);}}
  depth.set(serverId,Math.max(...depth.values())+1);
  const translated=[...ids].some(id=>snapshot.routers?.some(r=>r.id===id&&r.routes?.length));
  const nodes=[...ids].map(id=>({id,name:devices.get(id)?.name||id,depth:depth.get(id),incomingVlan:id===source||!translated?scope?.vlan??null:null,outgoingVlan:id===serverId?devices.get(id)?.vlan??null:id===source||!translated?scope?.vlan??null:null})).sort((a,b)=>a.depth-b.depth||a.name.localeCompare(b.name,undefined,{numeric:true})||a.id.localeCompare(b.id));
  return {nodes,edges:kept.map(e=>depth.get(e.a)<=depth.get(e.b)?{source:e.a,target:e.b,linkIds:e.linkIds}:{source:e.b,target:e.a,linkIds:e.linkIds})};
}

export function currentCustomerRoute(serverId,snapshot) {
  const devices=new Map((snapshot.devices||[]).map(d=>[d.id,d])),server=devices.get(serverId);
  if(!server||server.kind!=='server')return {message:'Server is unavailable.'};
  if(!(server.customerId>=0))return {message:'Assign a customer to display its route.'};
  const roots=[...devices.values()].filter(d=>d.kind==='customer'&&d.customerId===server.customerId).map(d=>d.id).sort();
  if(!roots.length)return {message:'The customer connection is unavailable in the current topology.'};
  const adjacent=new Map([...devices.keys()].map(id=>[id,new Set()]));
  for(const link of snapshot.links||[]){adjacent.get(link.source)?.add(link.target);adjacent.get(link.target)?.add(link.source);}
  function find(powered){
    const queue=[...roots],previous=new Map(roots.map(id=>[id,null]));
    for(let i=0;i<queue.length;i++){
      const id=queue[i];if(id===serverId){const path=[];for(let at=id;at!==null;at=previous.get(at))path.unshift(at);return path;}
      if(devices.get(id)?.kind==='server')continue;
      const peers=[...(adjacent.get(id)||[])].sort((a,b)=>a.localeCompare(b));
      for(const peer of peers){const d=devices.get(peer);if(!d||previous.has(peer)||d.kind==='customer'||d.kind==='internet'||powered&&['off','broken'].includes(d.status))continue;previous.set(peer,id);queue.push(peer);}
    }
    return null;
  }
  const powered=find(true),path=powered||find(false);
  if(!path)return {message:'No physical route connects this customer to the server.'};
  const customer=(snapshot.customers||[]).find(c=>c.id===server.customerId),scope=customer?.scopes?.find(s=>s.appId===server.appId);
  let vlan=scope?.vlan??null;
  const steps=path.map(id=>{
    const before=vlan,router=(snapshot.routers||[]).find(r=>r.id===id);
    // The browser does not reproduce the game's IP/VLAN translation engine.
    // Only native allocation previews supply verified translation results.
    if(router?.routes?.length)vlan=null;
    const current=id===serverId&&server.vlan!=null?server.vlan:vlan;
    return {id,name:devices.get(id)?.name,incomingVlan:before,outgoingVlan:current};
  });
  return {route:{serverId,customerId:server.customerId,ip:server.ip,path:steps,graph:physicalBranches(serverId,roots,snapshot,scope)},message:powered?'':'This physical route contains powered-off or broken devices.'};
}

export function physicalRouteLayout(route,width){
  const nodeHeight=110,levels=[...new Set(route.nodes.map(n=>n.depth))].sort((a,b)=>a-b),positions=new Map();
  const widest=Math.max(1,...levels.map(depth=>route.nodes.filter(n=>n.depth===depth).length));width=Math.max(560,width,widest*200+(widest-1)*100+24);
  let nextY=8;
  levels.forEach((depth,row)=>{
    const layer=route.nodes.filter(n=>n.depth===depth),gap=layer.length>1?Math.min(120,width/(layer.length*3)):0,w=Math.min(300,(width-24-gap*(layer.length-1))/layer.length),total=w*layer.length+gap*(layer.length-1);
    const center=n=>{const parents=route.edges.filter(e=>e.target===n.id&&positions.has(e.source)).map(e=>positions.get(e.source));return parents.length?parents.reduce((sum,p)=>sum+p.x+p.w/2,0)/parents.length:width/2;};
    layer.sort((a,b)=>center(a)-center(b)||a.name.localeCompare(b.name,undefined,{numeric:true}));
    if(row)nextY+=nodeHeight+(route.edges.filter(e=>layer.some(n=>n.id===e.target)).length>2?140:94);
    layer.forEach((n,i)=>positions.set(n.id,{x:(width-total)/2+i*(w+gap),y:nextY,w,h:nodeHeight}));
  });
  const edges=route.edges.map(e=>{
    const a=positions.get(e.source),b=positions.get(e.target),same=a.y===b.y;
    const x1=a.x+a.w/2,x2=b.x+b.w/2,y1=a.y+a.h+2,y2=same?b.y+b.h+2:b.y-7,mid=same?y1+50:(y1+y2)/2;
    return {d:`M${x1} ${y1} C${x1} ${mid},${x2} ${mid},${x2} ${y2}`,arrow:same?'':`${x2},${y2} ${x2-4},${y2-8} ${x2+4},${y2-8}`,labelX:(x1+x2)/2+12,labelY:mid-10,anchor:'start'};
  });
  return {width,height:levels.length?nextY+nodeHeight+8:0,positions:route.nodes.map(n=>positions.get(n.id)),edges};
}

export function routeLayout(count,width) {
  width=Math.max(280,width);const columns=width>=960?3:width>=620?2:1,nodeHeight=110,gap=160,rowGap=88;
  const nodeWidth=columns===1?Math.min(280,width-20):(width-gap*(columns-1))/columns;
  const positions=Array.from({length:count},(_,i)=>{const row=Math.floor(i/columns),column=row%2?columns-1-i%columns:i%columns;
    return {x:columns===1?(width-nodeWidth)/2:column*(nodeWidth+gap),y:8+row*(nodeHeight+rowGap),w:nodeWidth,h:nodeHeight,column};});
  const edges=positions.slice(1).map((b,i)=>{
    const a=positions[i];let x1,y1,x2,y2,anchor='middle',labelX,labelY;
    if(a.y===b.y){const right=b.x>a.x;x1=right?a.x+a.w:a.x;x2=right?b.x-6:b.x+b.w+6;y1=y2=a.y+76;labelX=(x1+x2)/2;labelY=y1-30;}
    else{x1=x2=a.x+a.w/2;y1=a.y+a.h+2;y2=b.y-6;anchor=columns>1&&a.column===columns-1?'end':'start';labelX=x1+(anchor==='end'?-12:12);labelY=(y1+y2)/2-10;}
    const dx=x2-x1,dy=y2-y1,length=Math.hypot(dx,dy)||1,ux=dx/length,uy=dy/length;
    return {d:`M${x1} ${y1} L${x2} ${y2}`,arrow:`${x2},${y2} ${x2-ux*8-uy*4},${y2-uy*8+ux*4} ${x2-ux*8+uy*4},${y2-uy*8-ux*4}`,labelX,labelY,anchor};
  });
  const rows=Math.ceil(count/columns);
  return {width,height:rows?rows*nodeHeight+(rows-1)*rowGap+16:0,positions,edges};
}
export function routeVlanLabel(node){
  const incoming=node.incomingVlan,outgoing=node.outgoingVlan;
  if(incoming!=null)return `VLAN ${incoming}${outgoing!=null&&outgoing!==incoming?' → '+outgoing:''}`;
  if(outgoing!=null)return 'VLAN '+outgoing;
  return ['switch','router','firewall'].includes(node.kind)?'Trunk':'—';
}
export function navigationPage(hash){
  const name=String(hash??'').replace(/^#/,'');
  return ['racks','topology','cabling','devices','ipam','rules','ports','lifetime'].includes(name)?name:'racks';
}
