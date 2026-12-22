import {rate,kindName,powerState} from './ui.js';
const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
export const mediumLabel=l=>l.media==='Unknown'?(l.connector==='SFP'?'SFP · type not saved':'Type not saved'):l.media;
export const cableRate=l=>`${rate(l.currentGbps)} / ${rate(l.speedGbps)}`;
export function bundleRate(links){
  const sum=key=>links.every(l=>Number.isFinite(l[key])&&l[key]>=0)?links.reduce((total,l)=>total+l[key],0):NaN;
  return cableRate({currentGbps:sum('currentGbps'),speedGbps:sum('speedGbps')});
}
const segmentHits=(a,b,r)=>a.x===b.x
  ?a.x>r.x+1e-7&&a.x<r.x+r.w-1e-7&&Math.max(a.y,b.y)>r.y+1e-7&&Math.min(a.y,b.y)<r.y+r.h-1e-7
  :a.y>r.y+1e-7&&a.y<r.y+r.h-1e-7&&Math.max(a.x,b.x)>r.x+1e-7&&Math.min(a.x,b.x)<r.x+r.w-1e-7;

export function routeOrthogonalCable(start,end,obstacles,{padding=10,maxVisits=30000}={}){
  const boxes=obstacles.map(r=>({x:r.x-padding,y:r.y-padding,w:r.w+padding*2,h:r.h+padding*2}));
  const first={x:start.x,y:start.y+(start.dy??1)*padding},last={x:end.x,y:end.y+(end.dy??-1)*padding};
  const inside=p=>boxes.some(r=>p.x>r.x+1e-7&&p.x<r.x+r.w-1e-7&&p.y>r.y+1e-7&&p.y<r.y+r.h-1e-7);
  if(inside(first)||inside(last))return null;
  const xs=[...new Set([first.x,last.x,...boxes.flatMap(r=>[r.x,r.x+r.w])])].sort((a,b)=>a-b);
  const ys=[...new Set([first.y,last.y,...boxes.flatMap(r=>[r.y,r.y+r.h])])].sort((a,b)=>a-b);
  xs.unshift(xs[0]-20);xs.push(xs.at(-1)+20);ys.unshift(ys[0]-20);ys.push(ys.at(-1)+20);
  const nx=xs.length,startVertex=ys.indexOf(first.y)*nx+xs.indexOf(first.x),endVertex=ys.indexOf(last.y)*nx+xs.indexOf(last.x);
  const point=vertex=>({x:xs[vertex%nx],y:ys[Math.floor(vertex/nx)]});
  const heap=[],cost=new Map([[startVertex*3,0]]),previous=new Map(),clear=new Map();let serial=0,visited=0;
  const push=(id,g)=>{const p=point(Math.floor(id/3)),entry={id,g,f:g+Math.abs(p.x-last.x)+Math.abs(p.y-last.y),serial:serial++};let i=heap.length;heap.push(entry);while(i){const parent=(i-1)>>1;if(heap[parent].f<entry.f||heap[parent].f===entry.f&&heap[parent].serial<entry.serial)break;heap[i]=heap[parent];i=parent;}heap[i]=entry;};
  const pop=()=>{const result=heap[0],tail=heap.pop();if(heap.length){let i=0;while(i*2+1<heap.length){let child=i*2+1;if(child+1<heap.length&&(heap[child+1].f<heap[child].f||heap[child+1].f===heap[child].f&&heap[child+1].serial<heap[child].serial))child++;if(tail.f<heap[child].f||tail.f===heap[child].f&&tail.serial<heap[child].serial)break;heap[i]=heap[child];i=child;}heap[i]=tail;}return result;};
  push(startVertex*3,0);
  while(heap.length&&visited++<maxVisits){
    const current=pop();if(current.g!==cost.get(current.id))continue;
    const vertex=Math.floor(current.id/3),direction=current.id%3,p=point(vertex);
    if(vertex===endVertex){
      const points=[];for(let id=current.id;id!==undefined;id=previous.get(id))points.push(point(Math.floor(id/3)));
      points.reverse();points.unshift({x:start.x,y:start.y});points.push({x:end.x,y:end.y});
      const compact=[];for(const p of points){if(compact.at(-1)?.x===p.x&&compact.at(-1)?.y===p.y)continue;while(compact.length>1){const a=compact.at(-2),b=compact.at(-1);if((a.x===b.x&&b.x===p.x)||(a.y===b.y&&b.y===p.y))compact.pop();else break;}compact.push(p);}return compact;
    }
    const x=vertex%nx,y=Math.floor(vertex/nx);
    for(const [dx,dy]of [[-1,0],[1,0],[0,-1],[0,1]]){
      const ix=x+dx,iy=y+dy;if(ix<0||ix>=nx||iy<0||iy>=ys.length)continue;
      const next=iy*nx+ix,q=point(next),key=vertex<next?vertex+':'+next:next+':'+vertex;
      if(!clear.has(key))clear.set(key,!boxes.some(r=>segmentHits(p,q,r)));
      if(!clear.get(key))continue;
      const nextDirection=dx?1:2,id=next*3+nextDirection,g=current.g+Math.abs(p.x-q.x)+Math.abs(p.y-q.y)+(direction&&direction!==nextDirection?24:0);
      if(g>=(cost.get(id)??Infinity))continue;cost.set(id,g);previous.set(id,current.id);push(id,g);
    }
  }
  return null;
}

function routeShape(points){
  let d=`M${points[0].x} ${points[0].y}`,length=0;
  for(let i=1;i<points.length;i++){d+=` L${points[i].x} ${points[i].y}`;length+=Math.abs(points[i].x-points[i-1].x)+Math.abs(points[i].y-points[i-1].y);}
  let half=length/2,center=points[0];for(let i=1;i<points.length;i++){const a=points[i-1],b=points[i],span=Math.abs(b.x-a.x)+Math.abs(b.y-a.y);if(half<=span){center={x:a.x+(b.x-a.x)*half/(span||1),y:a.y+(b.y-a.y)*half/(span||1)};break;}half-=span;}
  return {d,x:center.x,y:center.y,x1:points[0].x,y1:points[0].y,x2:points.at(-1).x,y2:points.at(-1).y,routed:true,points};
}

export function placeCableLabels(items,obstacles){
  const occupied=obstacles.slice(),gap=6;
  const overlaps=(a,b)=>a.x+a.w+gap>b.x&&b.x+b.w+gap>a.x&&a.y+a.h+gap>b.y&&b.y+b.h+gap>a.y;
  return items.map(item=>{
    const candidates=(item.candidates.length?item.candidates:[{x:4,y:4}]).map(p=>({x:Math.max(4,p.x),y:Math.max(4,p.y),w:item.w,h:item.h}));
    let best=candidates.find(box=>occupied.every(o=>!overlaps(box,o)));
    if(!best){
      // Preferred curve samples can all be occupied in a dense fan-out.
      // Merge the forbidden vertical intervals at each candidate X, then
      // choose the nearest free boundary instead of accepting an overlap.
      let distance=Infinity;
      for(const box of candidates){
        const intervals=occupied.filter(o=>box.x+box.w+gap>o.x&&o.x+o.w+gap>box.x).map(o=>[o.y-box.h-gap,o.y+o.h+gap]).sort((a,b)=>a[0]-b[0]);
        const merged=[];
        for(const interval of intervals){const last=merged.at(-1);if(last&&interval[0]<last[1])last[1]=Math.max(last[1],interval[1]);else merged.push(interval.slice());}
        const hit=merged.find(([from,to])=>box.y>from&&box.y<to);
        const positions=hit?[hit[0],hit[1]].filter(y=>y>=4):[box.y];
        for(const y of positions)if(Math.abs(y-box.y)<distance&&occupied.every(o=>!overlaps({...box,y},o))){distance=Math.abs(y-box.y);best={...box,y};}
      }
      best??={...candidates[0],y:Math.max(4,...occupied.map(o=>o.y+o.h))+gap+1};
    }
    occupied.push(best);return best;
  });
}
export function edgeCurve(a,b,offset=0,anchors={},expansion=0){
  const x1=(anchors.sourceX??a.x+a.w/2)+offset,x2=(anchors.targetX??b.x+b.w/2)+offset,y1=anchors.sourceY??a.y+a.h,y2=anchors.targetY??(a.y===b.y?b.y+b.h:b.y);
  const mid=a.y===b.y?y1+95:(y1+y2)/2;
  return routeShape([{x:x1,y:y1},{x:x1,y:mid},{x:x2,y:mid},{x:x2,y:y2}]);
}
export function placeCableTooltip(anchor,size,bounds){
  const gap=12,margin=8;
  const x=anchor.x+gap+size.width<=bounds.width-margin?anchor.x+gap:anchor.x-gap-size.width;
  const y=anchor.y+gap+size.height<=bounds.height-margin?anchor.y+gap:anchor.y-gap-size.height;
  return {x:Math.max(margin,Math.min(bounds.width-size.width-margin,x)),y:Math.max(margin,Math.min(bounds.height-size.height-margin,y))};
}
const color=l=>({UTP:'#6f9ac2',Fibre:'#bd92ed',QFibre:'#edb263',FC:'#76c9a0'})[l.media]||'#9daab9';
const locationOf=n=>n.rackName?`${n.rackName} · U${n.u}${n.height>1?'–'+(n.u+n.height-1):''}`:n.handle?'Unracked':kindName(n.kind);
const powerOf=n=>n.isRackSummary||['customer','internet','patchpanel'].includes(n.kind)?null:powerState(n);
const nodeSubtitle=n=>n.isRackSummary?n.summaryLabel:n.ip||kindName(n.kind);
const powerDescription=p=>p.value==='on'?'Powered on':p.value==='off'?'Powered off':p.label;
const nodeDescription=n=>n.isRackSummary?`${n.name} · ${n.summaryLabel} · Expand servers`:`${n.name} · ${locationOf(n)}${powerOf(n)?' · '+powerDescription(powerOf(n)):''}`;
const nodePower=n=>{const p=powerOf(n);return p?`<g class="node-power power-${p.value}" data-node-power="${p.value}" transform="translate(${n.w-62},44)" aria-label="${powerDescription(p)}"><path class="node-power-icon" d="M0 -11V-5 M-3.5 -8.5A5 5 0 1 0 3.5 -8.5"/><text x="9" y="0">${p.label}</text></g>`:'';};
const nodeMarkup=n=>`<g class="graph-node ${esc(n.kind)} ${n.isRackSummary?'rack-summary':''}" data-action="graph-node" data-id="${esc(n.id)}" role="button" tabindex="0" aria-label="${esc(nodeDescription(n))}" transform="translate(${n.x},${n.y})"><rect width="${n.w}" height="${n.h}" rx="6"/><text class="node-name" x="12" y="23">${esc(n.name.length>29?n.name.slice(0,27)+'…':n.name)}</text><text class="node-sub" x="12" y="44">${esc(nodeSubtitle(n))}</text>${nodePower(n)}<title>${esc(nodeDescription(n))}</title></g>`;
function updateFace(element,n){
  element.querySelector('.node-name').textContent=n.name.length>29?n.name.slice(0,27)+'…':n.name;
  element.querySelector('.node-sub').textContent=nodeSubtitle(n);
  element.setAttribute('aria-label',nodeDescription(n));element.querySelector('title').textContent=nodeDescription(n);
  const indicator=element.querySelector('[data-node-power]'),p=powerOf(n);
  if(p&&indicator?.dataset.nodePower!==p.value){indicator?.remove();element.insertAdjacentHTML('beforeend',nodePower(n));}
}

// Large networks have regular rack cells. Attach the cables to the sides of
// the two columns, then follow the free vertical and horizontal aisles.
export function gridCable(a,b,groups,edge,index,lane=0){
  const local=a.group===b.group,inside=local&&a.column!==b.column;
  const offset=lane*Math.min(9,22/Math.max(1,edge.links.length-1));
  function socket(n,slot){
    const g=groups[n.group],side=(n.column?1:-1)*(inside?-1:1);
    const y=n.y+10+40*(slot+.5)/n.connections.length+offset*.65;
    const x=n.x+(side===1?n.w:0);
    const track=inside?g.x+g.w/2:side===1?g.x+g.w:g.x;
    const bend=local?(index%9-4)*3:side*(16+index%31);
    return [{x,y},{x:track+bend+offset,y}];
  }
  const [start,left]=socket(a,edge.from),[end,right]=socket(b,edge.to);
  const y=Math.min(groups[a.group].y,groups[b.group].y)-22-index%60+offset;
  return routeShape(local?[start,left,right,end]:[start,left,{x:left.x,y},{x:right.x,y},right,end]);
}

// Keep the full graph for search, live updates and cable inspection. Only
// mount detail for the viewport plus a margin, reusing it for small pans.
function mountGridScene(scene,graph,nodes,tooltip){
  const groups=graph.rackGroups,edges=graph.edges;
  let windowBox,overview,active=null,traceTarget=null,camera,width,height;
  const faces=new Map(),paths=new Map(),tiles=new Map();
  scene.classList.add('rack-grid-scene');
  const svg=(root,markup)=>root.insertAdjacentHTML('beforeend',markup);
  const shape=(i,lane=0)=>{
    const e=edges[i];
    return gridCable(nodes.get(e.a),nodes.get(e.b),groups,e,i,lane).d;
  };
  const endpoints=e=>nodes.get(e.a).name+' ↔ '+nodes.get(e.b).name;
  const groupBox=g=>`<rect x="${g.x}" y="${g.y}" width="${g.w}" height="${g.h}" rx="12"/>`;
  function showTip(){
    if(!active)return;
    const {index,line}=active,e=edges[index],link=line==null?null:e.links[line];
    const label=link?'#'+link.id+' · '+mediumLabel(link):e.links.length+' cables';
    tooltip.firstElementChild.textContent=endpoints(e);
    tooltip.lastElementChild.textContent=label+' · '+(link?cableRate(link):bundleRate(e.links));
    tooltip.hidden=false;
  }
  function moveTip(event){
    if(!active)return;
    const rect=scene.ownerSVGElement.getBoundingClientRect();
    const point=event.type==='focusin'?nodes.get(edges[active.index].a):null;
    const lastPointer=point?{x:camera.x+point.x*camera.scale,y:camera.y+point.y*camera.scale}:{x:event.clientX-rect.left,y:event.clientY-rect.top};
    const p=placeCableTooltip(lastPointer,{width:tooltip.offsetWidth,height:tooltip.offsetHeight},{width,height});
    tooltip.style.left=p.x+'px';tooltip.style.top=p.y+'px';
  }
  function trace(target){
    if(traceTarget===target)return;
    traceTarget=target;
    scene.classList.toggle('tracing',!!target);
    for(const el of scene.querySelectorAll('.peer'))el.classList.remove('peer');
    if(!target)return;
    if(!overview){
      for(const i of nodes.get(target.dataset.id).connections)paths.get(i)?.classList.add('peer');
      return;
    }
    const group=Number(target.dataset.group),peers=new Set();
    for(const n of groups[group].items)for(const i of n.connections){
      const e=edges[i],peer=nodes.get(e.a===n.id?e.b:e.a);
      if(peer.group!==group)peers.add(peer.group);
    }
    for(const id of peers)tiles.get(id)?.classList.add('peer');
  }
  function clear(){
    trace(null);
    if(!active)return;
    const root=paths.get(active.index);
    root?.classList.remove('expanded');
    root?.querySelectorAll('.cable-line').forEach(el=>el.remove());
    active=null;tooltip.hidden=true;
  }
  function inspect(event){
    const target=event.target.closest('[data-edge]');
    if(!target){if(active)clear();trace(event.target.closest('.graph-node,.grid-tile'));return;}
    const i=Number(target.dataset.edge),e=edges[i];
    if(active?.index!==i){
      clear();
      active={index:i};
      if(e.links.length>1){
        const half=(e.links.length-1)/2;
        svg(target,e.links.map((link,j)=>{
          const d=shape(i,j-half);
          return `<g class="cable-line" role="button" tabindex="0" aria-label="Cable ${link.id}" data-action="cable" data-line="${j}" data-id="${link.id}"><path class="cable-path" stroke="${color(link)}" d="${d}"/><path class="cable-hit" d="${d}"/></g>`;
        }).join(''));
        target.classList.add('expanded');
      }
    }
    const line=event.target.closest('[data-line]')?.dataset.line??(e.links.length===1?0:null);
    if(active.line!==line){active.line=line;showTip();}
    moveTip(event);
  }
  scene.addEventListener('pointerover',inspect);
  scene.addEventListener('focusin',inspect);
  scene.addEventListener('pointermove',moveTip);
  scene.addEventListener('pointerleave',clear);
  scene.addEventListener('focusout',event=>{if(!event.relatedTarget?.closest?.('[data-edge]'))clear();});
  function draw(view,w,h,force=false){
    camera=view;width=w;height=h;
    const scale=view.scale,x=-view.x/scale,y=-view.y/scale,right=x+w/scale,bottom=y+h/scale;
    const small=scale<.48;
    if(!force&&small===overview&&x>=windowBox.x&&right<=windowBox.right&&y>=windowBox.y&&bottom<=windowBox.bottom)return;
    clear();overview=small;
    const margin=180/scale;
    windowBox={x:x-margin,right:right+margin,y:y-margin,bottom:bottom+margin};
    const visible=n=>n.x+n.w>windowBox.x&&n.x<windowBox.right&&n.y+n.h>windowBox.y&&n.y<windowBox.bottom;
    const racks=groups.filter(g=>visible(small?{...g,h:g.tileHeight}:g));
    faces.clear();paths.clear();tiles.clear();
    if(small){
      // At fit scale even a single device name can cover several racks.
      scene.innerHTML=racks.map(g=>`<g class="graph-rack-group grid-tile" role="button" tabindex="0" data-action="topology-focus" data-id="${esc(g.id)}" data-group="${g.items[0].group}" aria-label="Focus ${esc(g.name)}">${groupBox({...g,h:g.tileHeight})}<text text-anchor="middle" x="${g.x+g.w/2}" y="${g.y+g.tileHeight/2}" dominant-baseline="central" style="font-size:${Math.min(g.tileHeight*.6,660/Math.max(4,g.name.length))}px">${esc(g.name)}</text></g>`).join('');
      for(const el of scene.querySelectorAll('.grid-tile'))tiles.set(Number(el.dataset.group),el);
      return;
    }
    const onscreen=graph.nodes.filter(visible),indices=new Set();
    for(const n of onscreen)for(const i of n.connections)indices.add(i);
    const backgrounds=racks.map(g=>`<g class="graph-rack-group" data-rack-group="${esc(g.id)}">${groupBox(g)}<text x="${g.x+24}" y="${g.y+30}">${esc(g.name)} · ${g.items.reduce((sum,n)=>sum+(n.deviceIds?.length||1),0)} devices</text></g>`).join('');
    const lines=Array.from(indices,i=>{
      const e=edges[i],one=e.links.length===1,d=shape(i);
      return `<g class="graph-connection" role="button" tabindex="0" data-edge="${i}" aria-label="${esc(endpoints(e))}" data-action="${one?'cable':'bundle'}" data-id="${e.links[0].id}" data-index="${i}"><path class="bundle-path" d="${d}" stroke="${color(e.links[0])}"/><path class="bundle-hit" d="${d}"/></g>`;
    }).join('');
    scene.innerHTML=backgrounds+lines+onscreen.map(nodeMarkup).join('');
    for(const el of scene.querySelectorAll('.graph-node'))faces.set(el.dataset.id,el);
    for(const el of scene.querySelectorAll('[data-edge]'))paths.set(Number(el.dataset.edge),el);
  }
  function move(n){
    clear();
    faces.get(n.id)?.setAttribute('transform',`translate(${n.x},${n.y})`);
    for(const i of n.connections){
      const path=paths.get(i);if(!path)continue;
      const d=shape(i);path.firstElementChild.setAttribute('d',d);path.lastElementChild.setAttribute('d',d);
    }
  }
  function update(links,devices){
    const fresh=new Map(links.map(l=>[l.id,l]));
    for(const d of devices){
      const n=nodes.get(d.id);if(!n)continue;
      if(n.name===d.name&&n.status===d.status&&n.summaryLabel===d.summaryLabel&&n.ip===d.ip&&n.height===d.height)continue;
      Object.assign(n,{name:d.name,status:d.status,summaryLabel:d.summaryLabel,ip:d.ip,height:d.height});
      const face=faces.get(n.id);if(face)updateFace(face,n);
    }
    edges.forEach((e,i)=>{
      const old=e.links[0].media;
      for(let j=0;j<e.links.length;j++)e.links[j]=fresh.get(e.links[j].id)??e.links[j];
      if(old!==e.links[0].media)paths.get(i)?.firstElementChild.setAttribute('stroke',color(e.links[0]));
    });
    if(active){
      paths.get(active.index)?.querySelectorAll('.cable-line').forEach((el,j)=>el.firstElementChild.setAttribute('stroke',color(edges[active.index].links[j])));
      showTip();
    }
  }
  return {draw,move,update,clear};
}

export function mountTopology(viewport,graph,{camera:initial,initialRack=null}={}){
  const nodeMap=new Map(graph.nodes.map(n=>[n.id,n])),panel=viewport.closest('.panel');
  let camera=initial?{...initial}:{x:0,y:0,scale:1},width=1,height=1,drag=null,frame=0,destroyed=false,suppressClickUntil=0,labelStamp='',labelBoxes=[],routingEpoch=0,tooltipEdge=null;
  const adjacent=graph.grid?null:new Map(graph.nodes.map(n=>[n.id,[]]));
  if(!graph.grid)graph.edges.forEach((e,i)=>{adjacent.get(e.a).push({peer:e.b,index:i});adjacent.get(e.b).push({peer:e.a,index:i});});
  function curveFor(e,i,lane=0,expansion=0){
    const a=nodeMap.get(e.a),b=nodeMap.get(e.b);
    const attach=(id,index,side)=>{
      const node=nodeMap.get(id),peers=adjacent.get(id).filter(p=>(nodeMap.get(p.peer).y<node.y?'top':'bottom')===side).sort((p,q)=>nodeMap.get(p.peer).x-nodeMap.get(q.peer).x||p.index-q.index);
      const slotWidth=(node.w-28)/Math.max(1,peers.length),rank=Math.max(0,peers.findIndex(p=>p.index===index));
      return {x:node.x+14+slotWidth*(rank+.5),y:side==='top'?node.y:node.y+node.h,dy:side==='top'?-1:1,slotWidth};
    };
    const source=attach(e.a,i,b.y<a.y?'top':'bottom'),target=attach(e.b,i,a.y>b.y||a.y===b.y?'bottom':'top');
    const spacing=Math.min(14,source.slotWidth*.85/Math.max(1,e.links.length-1),target.slotWidth*.85/Math.max(1,e.links.length-1));
    const ordinary=()=>edgeCurve(a,b,lane*spacing*expansion,{sourceX:source.x,sourceY:source.y,targetX:target.x,targetY:target.y},expansion);
    // Keep dragging responsive. Replan against all settled obstacles on release.
    if(drag?.node)return ordinary();
    const stamp=JSON.stringify([routingEpoch,a.x,a.y,b.x,b.y]);
    if(e.routingStamp!==stamp){
      const unrelated=graph.rackGroups.filter(g=>![...g.members,...g.access].some(id=>id===e.a||id===e.b));
      const obstacles=[...graph.nodes,...unrelated],others=obstacles.filter(n=>n.id!==e.a&&n.id!==e.b),spread=(e.links.length-1)/2*spacing;
      const bounds={x:Math.min(source.x,target.x)-spread-10,y:Math.min(source.y,target.y)-10,w:Math.abs(target.x-source.x)+spread*2+20,h:Math.abs(target.y-source.y)+(a.y===b.y?115:20)};
      e.routingStamp=stamp;e.routes=new Map();e.unroutable=false;e.routed=others.some(r=>bounds.x+bounds.w>r.x&&r.x+r.w>bounds.x&&bounds.y+bounds.h>r.y&&r.y+r.h>bounds.y);e.routingObstacles=obstacles;
    }
    if(!e.routed)return ordinary();
    const key=expansion>0?lane:'center';
    if(!e.routes.has(key)){
      const offset=expansion>0?lane*spacing:0,start={...source,x:source.x+offset},end={...target,x:target.x+offset};
      const points=routeOrthogonalCable(start,end,e.routingObstacles)||routeOrthogonalCable(start,end,e.routingObstacles,{padding:2});
      e.routes.set(key,points?routeShape(points):null);
    }
    const route=e.routes.get(key);
    if(route)return route;
    // Overlapping manually dragged faces can make a connection unroutable.
    // Show its endpoint stubs instead of inventing a path through equipment.
    e.unroutable=true;return {d:`M${source.x} ${source.y}v${source.dy*8} M${target.x} ${target.y}v${target.dy*8}`,x:(source.x+target.x)/2,y:(source.y+target.y)/2,x1:source.x,y1:source.y,x2:target.x,y2:target.y,routed:true,points:[]};
  }
  const reduced=matchMedia('(prefers-reduced-motion: reduce)').matches;
  const sceneMarkup=()=>{
    const groups=graph.rackGroups.map(g=>`<g class="graph-rack-group" data-rack-group="${esc(g.id)}"><rect x="${g.x}" y="${g.y}" width="${g.w}" height="${g.h}" rx="10"/><text x="${g.x+16}" y="${g.y+25}">${esc(g.name)}${g.isolated?' · Unconnected':g.members.length?' · '+g.members.reduce((sum,id)=>sum+(nodeMap.get(id)?.deviceIds?.length||1),0)+' servers':''}</text></g>`).join('');
    const edges=graph.edges.map((e,i)=>{
      const curve=curveFor(e,i);e.amount=0;
      const lines=e.links.map(l=>`<g class="cable-line" data-action="cable" data-id="${l.id}" role="button" tabindex="-1" aria-label="Cable ${l.id}"><path class="cable-path" d="${curve.d}" stroke="${color(l)}"/><path class="cable-hit" d="${curve.d}"/></g>`).join('');
      return `<g class="graph-connection ${e.links.length===1?'single':''}" data-edge="${i}" data-action="${e.links.length===1?'cable':'bundle'}" ${e.links.length===1?`data-id="${e.links[0].id}"`:`data-index="${i}"`} role="button" tabindex="0" aria-label="${esc(nodeMap.get(e.a).name+' to '+nodeMap.get(e.b).name+', '+e.links.length+(e.links.length===1?' cable':' cables'))}"><path class="bundle-path" d="${curve.d}" stroke="${color(e.links[0])}"/>${e.links.length>1?`<g class="bundle-annotation" data-summary-edge="${i}"><path class="bundle-leader"/><text class="bundle-summary" x="${curve.x+12}" y="${curve.y-6}" data-bundle-rate="${i}">${esc(bundleRate(e.links))}</text></g>`:''}<path class="bundle-area"/><path class="bundle-hit" d="${curve.d}"/>${lines}</g>`;
    }).join('');
    const nodes=graph.nodes.map(nodeMarkup).join('');
    return groups+edges+nodes+'<g class="graph-summaries"></g>';
  };
  viewport.innerHTML=graph.nodes.length?`<svg class="topology-svg" aria-label="Physical cable connections between devices"><g class="graph-scene">${graph.grid?'':sceneMarkup()}</g></svg>`:'<div class="empty">No matching devices.</div>';
  const svg=viewport.querySelector('svg'),scene=viewport.querySelector('.graph-scene');
  const routingNote=document.createElement('div');routingNote.className='routing-note';routingNote.setAttribute('role','status');routingNote.hidden=true;routingNote.textContent='Some connections need more space. Move overlapping devices apart.';viewport.append(routingNote);
  const updateRoutingNote=()=>routingNote.hidden=!graph.edges.some(e=>e.unroutable);
  const cableTooltip=document.createElement('div');cableTooltip.className='graph-cable-tooltip';cableTooltip.setAttribute('role','tooltip');cableTooltip.hidden=true;cableTooltip.innerHTML='<div data-cable-medium></div><strong data-cable-rate></strong>';viewport.append(cableTooltip);
  const grid=graph.grid?mountGridScene(scene,graph,nodeMap,cableTooltip):null;
  const summaries=scene?.querySelector('.graph-summaries');
  // Later cable paths must never paint over an earlier bandwidth label.
  scene?.querySelectorAll('.bundle-annotation').forEach(label=>summaries.append(label));
  const labelObstacles=()=>[...graph.nodes.map(n=>({x:n.x,y:n.y,w:n.w,h:n.h})),...graph.rackGroups.map(g=>({x:g.x,y:g.y,w:g.w,h:38}))];
  function layoutBundleLabels(){
    const texts=[...viewport.querySelectorAll('.bundle-summary')],stamp=JSON.stringify([graph.nodes.map(n=>[n.x,n.y]),texts.map(t=>t.textContent)]);
    if(stamp===labelStamp)return;labelStamp=stamp;
    const items=texts.map(text=>{
      const path=scene.querySelector(`[data-edge="${text.dataset.bundleRate}"] .bundle-path`),length=path.getTotalLength(),w=text.getComputedTextLength()+8,candidates=[],samples=[.5,.4,.6,.3,.7,.2,.8].map(t=>path.getPointAtLength(length*t));
      for(const dy of [0,-26,26,-52,52,-78,78])for(const p of samples)for(const x of [p.x+12,p.x-w-12])candidates.push({x:Math.max(4,Math.min(graph.width-w-4,x)),y:p.y-20+dy});
      return {text,w,h:18,candidates,samples};
    });
    labelBoxes=placeCableLabels(items,labelObstacles());
    items.forEach((item,i)=>{
      const box=labelBoxes[i];item.text.setAttribute('x',box.x+4);item.text.setAttribute('y',box.y+14);
      const anchor=item.samples.slice().sort((a,b)=>Math.hypot(a.x-box.x-box.w/2,a.y-box.y-box.h/2)-Math.hypot(b.x-box.x-box.w/2,b.y-box.y-box.h/2))[0];
      const x=Math.max(box.x,Math.min(box.x+box.w,anchor.x)),y=Math.max(box.y,Math.min(box.y+box.h,anchor.y));
      item.text.parentNode.querySelector('.bundle-leader').setAttribute('d',Math.hypot(x-anchor.x,y-anchor.y)>30?`M${anchor.x} ${anchor.y} L${x} ${y}`:'');
    });
    graph.edges.forEach((e,i)=>{if(e.activeCable&&tooltipEdge===i)positionTooltip(i,curveFor(e,i,e.links.findIndex(l=>l.id===e.activeCable)-(e.links.length-1)/2,e.amount));});
  }
  function positionTooltip(i,curve){
    if(tooltipEdge!==i||cableTooltip.hidden)return;
    const pointer=graph.edges[i].pointer,rect=viewport.getBoundingClientRect();
    const anchor=pointer?{x:pointer.x-rect.left,y:pointer.y-rect.top}:{x:camera.x+curve.x*camera.scale,y:camera.y+curve.y*camera.scale};
    const box=placeCableTooltip(anchor,{width:cableTooltip.offsetWidth,height:cableTooltip.offsetHeight},{width,height});
    cableTooltip.style.left=box.x+'px';cableTooltip.style.top=box.y+'px';
  }
  function hideTooltip(i){if(tooltipEdge===i){tooltipEdge=null;cableTooltip.hidden=true;}}
  function draw(){if(!scene)return;grid?.draw(camera,width,height);viewport.classList.toggle("graph-zoomed-out",camera.scale<.6);scene.setAttribute('transform',`translate(${camera.x} ${camera.y}) scale(${camera.scale})`);viewport.dataset.scale=camera.scale.toFixed(4);const readout=panel.querySelector('[data-graph-scale]');if(readout)readout.textContent=Math.round(camera.scale*100)+'%';if(tooltipEdge!==null){const e=graph.edges[tooltipEdge];positionTooltip(tooltipEdge,curveFor(e,tooltipEdge,e.links.findIndex(l=>l.id===e.activeCable)-(e.links.length-1)/2,e.amount));}}
  function fit(){if(grid){camera.scale=Math.max(.001,Math.min(1,(width-32)/graph.width,(height-32)/graph.height));camera.x=(width-graph.width*camera.scale)/2;camera.y=(height-graph.height*camera.scale)/2;draw();return;}const routePoints=graph.edges.flatMap(e=>[...(e.routes?.values()||[])].filter(Boolean).flatMap(r=>r.points||[])).map(p=>({...p,w:0,h:0})),boxes=[...graph.nodes,...labelBoxes,...routePoints],left=Math.min(0,...boxes.map(b=>b.x)),top=Math.min(0,...boxes.map(b=>b.y)),w=Math.max(graph.width,...boxes.map(b=>b.x+b.w))-left,h=Math.max(graph.height,...boxes.map(b=>b.y+b.h))-top;camera.scale=Math.max(.045,Math.min(1.15,(width-64)/w,(height-64)/h));camera.x=(width-w*camera.scale)/2-left*camera.scale;camera.y=(height-h*camera.scale)/2-top*camera.scale;draw();}
  function focusRack(id){
    const group=graph.rackGroups.find(g=>String(g.id)===String(id));
    const items=group?[group]:graph.nodes.filter(n=>String(n.rackId)===String(id));
    if(!items.length)return false;
    const left=Math.min(...items.map(n=>n.x))-40,top=Math.min(...items.map(n=>n.y))-100;
    const w=Math.max(...items.map(n=>n.x+n.w))-left+40,h=Math.max(...items.map(n=>n.y+n.h))-top+40;
    camera.scale=Math.max(grid ? .7 : .35,Math.min(1.15,(width-64)/w,(height-64)/h));
    camera.x=(width-w*camera.scale)/2-left*camera.scale;
    const space=(height-h*camera.scale)/2;
    camera.y=(grid?Math.max(0,space):space)-top*camera.scale;
    draw();return true;
  }
  function zoom(factor,x=width/2,y=height/2){const next=Math.max(grid?Math.min(.045,(width-32)/graph.width,(height-32)/graph.height):.045,Math.min(2.5,camera.scale*factor)),ratio=next/camera.scale;camera.x=x-(x-camera.x)*ratio;camera.y=y-(y-camera.y)*ratio;camera.scale=next;draw();}
  function resize(){const box=viewport.getBoundingClientRect();const first=width===1;width=box.width;height=box.height;if(svg)svg.setAttribute('viewBox',`0 0 ${width} ${height}`);if(first&&!initial){if(initialRack==null||!focusRack(initialRack))fit();}else draw();}
  function paintEdge(e,i){
    const root=scene.querySelector(`[data-edge="${i}"]`),center=curveFor(e,i),hit=curveFor(e,i,0,e.amount),half=(e.links.length-1)/2;
    root.querySelector('.bundle-hit').setAttribute('d',hit.d);root.querySelector('.bundle-path').setAttribute('d',center.d);
    root.dataset.routed=String(!!center.routed);root.dataset.routingStatus=e.unroutable?'blocked':'clear';root.setAttribute('title',e.unroutable?'Move overlapping devices apart to route this connection.':'');
    const left=curveFor(e,i,-half,e.amount),right=curveFor(e,i,half,e.amount);
    root.querySelector('.bundle-area').setAttribute('d',center.routed?'':`M${left.x1-5} ${left.y1} L${right.x1+5} ${right.y1} L${right.x2+5} ${right.y2} L${left.x2-5} ${left.y2} Z`);
    root.querySelector('.bundle-path').style.opacity=center.routed?String(.85*(1-e.amount)):'';
    root.querySelectorAll('.cable-line').forEach((line,j)=>{const c=curveFor(e,i,j-half,e.amount);line.querySelectorAll('path').forEach(p=>p.setAttribute('d',c.d));line.querySelector('.cable-path').style.opacity=center.routed?String(e.amount*(e.activeCable===e.links[j].id?1:.85)):'';if(e.activeCable===e.links[j].id)positionTooltip(i,c);});
  }
  function selectCable(e,i,event){
    if(drag)return;
    if(event?.type.startsWith('pointer')&&Number.isFinite(event.clientX))e.pointer={x:event.clientX,y:event.clientY};
    else if(event?.type==='focusin')e.pointer=null;
    const root=scene.querySelector(`[data-edge="${i}"]`),line=root.querySelector('.cable-line:hover')||root.querySelector('.cable-line:focus-within'),previous=e.activeCable;
    e.activeCable=line?Number(line.dataset.id):null;if(!line){hideTooltip(i);return;}
    const link=e.links.find(l=>l.id===e.activeCable);if(!link)return;
    tooltipEdge=i;cableTooltip.hidden=false;cableTooltip.querySelector('[data-cable-medium]').textContent=`#${link.id} · ${mediumLabel(link)}`;
    const speed=cableTooltip.querySelector('[data-cable-rate]');speed.dataset.cableRate=link.id;speed.textContent=cableRate(link);
    if(previous!==e.activeCable)paintEdge(e,i);
    else positionTooltip(i,curveFor(e,i,e.links.indexOf(link)-(e.links.length-1)/2,e.amount));
  }
  function expand(e,i,open){
    clearTimeout(e.closeTimer);if(e.animation)cancelAnimationFrame(e.animation);
    const root=scene.querySelector(`[data-edge="${i}"]`);root.classList.toggle('expanded',open);root.querySelectorAll('.cable-line').forEach(n=>n.setAttribute('tabindex',open||e.links.length===1?'0':'-1'));
    scene.querySelector(`[data-summary-edge="${i}"]`)?.classList.toggle('expanded',open);
    const start=e.amount,target=open?1:0,at=performance.now();
    const animate=now=>{if(destroyed)return;const t=reduced?1:Math.min(1,(now-at)/190);e.amount=start+(target-start)*(1-Math.pow(1-t,3));paintEdge(e,i);if(t<1)e.animation=requestAnimationFrame(animate);};
    animate(at);
  }
  const edgeListeners=[];
  if(!grid)graph.edges.forEach((e,i)=>{const root=scene?.querySelector(`[data-edge="${i}"]`);if(!root)return;const select=event=>selectCable(e,i,event),enter=event=>{expand(e,i,true);select(event);},leave=event=>{select(event);e.closeTimer=setTimeout(()=>{if(!root.matches(':focus-within,:hover')){expand(e,i,false);hideTooltip(i);}},170);};root.addEventListener('pointerenter',enter);root.addEventListener('pointerleave',leave);root.addEventListener('focusin',enter);root.addEventListener('focusout',leave);root.addEventListener('pointerover',select);root.addEventListener('pointerout',select);root.addEventListener('pointermove',select);edgeListeners.push([root,enter,leave,select]);});
  function updateEdges(){graph.edges.forEach(paintEdge);layoutBundleLabels();updateRoutingNote();}
  function onDown(event){if(event.button!==0||!svg)return;if(tooltipEdge!==null)hideTooltip(tooltipEdge);const node=event.target.closest('.graph-node');drag={id:event.pointerId,x:event.clientX,y:event.clientY,camera:{...camera},node:node?nodeMap.get(node.dataset.id):null,moved:false};if(drag.node)drag.origin={x:drag.node.x,y:drag.node.y};}
  function onMove(event){if(!drag||drag.id!==event.pointerId)return;const dx=event.clientX-drag.x,dy=event.clientY-drag.y;if(!drag.moved&&Math.hypot(dx,dy)<5)return;drag.moved=true;if(!viewport.hasPointerCapture(event.pointerId))viewport.setPointerCapture(event.pointerId);viewport.classList.add('dragging');if(drag.node){drag.node.x=drag.origin.x+dx/camera.scale;drag.node.y=drag.origin.y+dy/camera.scale;if(grid){grid.move(drag.node);return;}const node=scene.querySelector(`[data-id="${CSS.escape(drag.node.id)}"].graph-node`);node.setAttribute('transform',`translate(${drag.node.x},${drag.node.y})`);if(!frame)frame=requestAnimationFrame(()=>{frame=0;updateEdges();});}else{camera.x=drag.camera.x+dx;camera.y=drag.camera.y+dy;draw();}}
  function onUp(event){if(!drag||drag.id!==event.pointerId)return;const replan=drag.moved&&drag.node;if(drag.moved)suppressClickUntil=performance.now()+250;drag=null;if(replan&&grid)grid.draw(camera,width,height,true);else if(replan){routingEpoch++;labelStamp='';graph.edges.forEach(e=>e.unroutable=false);updateEdges();}viewport.classList.remove('dragging');if(viewport.hasPointerCapture(event.pointerId))viewport.releasePointerCapture(event.pointerId);}
  function onClick(event){if(performance.now()<suppressClickUntil){event.preventDefault();event.stopPropagation();}}
  function onWheel(event){event.preventDefault();const box=viewport.getBoundingClientRect();zoom(Math.exp(-Math.max(-120,Math.min(120,event.deltaY))*.0025),event.clientX-box.left,event.clientY-box.top);}
  function onKey(event){if(event.target!==viewport)return;const delta=70;if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(event.key)){event.preventDefault();camera.x+=event.key==='ArrowLeft'?delta:event.key==='ArrowRight'?-delta:0;camera.y+=event.key==='ArrowUp'?delta:event.key==='ArrowDown'?-delta:0;draw();}else if(['+','=','-','Home','0'].includes(event.key)){event.preventDefault();if(['Home','0'].includes(event.key))fit();else zoom(event.key==='-'?.8:1.25);}}
  function onControl(event){const control=event.target.closest('[data-graph-control]');if(!control)return;const action=control.dataset.graphControl;if(action==='fit')fit();else zoom(action==='in'?1.25:.8);}
  const observer=new ResizeObserver(resize);observer.observe(viewport);
  viewport.addEventListener('pointerdown',onDown);viewport.addEventListener('pointermove',onMove);viewport.addEventListener('pointerup',onUp);viewport.addEventListener('pointercancel',onUp);viewport.addEventListener('click',onClick,true);viewport.addEventListener('wheel',onWheel,{passive:false});viewport.addEventListener('keydown',onKey);panel.addEventListener('click',onControl);resize();
  function update(links,devices=[]){
    if(grid)return grid.update(links,devices);
    const deviceRows=new Map(devices.map(d=>[d.id,d]));
    for(const n of graph.nodes){
      const row=deviceRows.get(n.id)||n.members.map(id=>deviceRows.get(id)).find(Boolean);if(!row)continue;
      Object.assign(n,{name:row.name,ip:row.ip,rackName:row.rackName,u:row.u,height:row.height,status:row.status,summaryLabel:row.summaryLabel});
      const element=scene.querySelector(`[data-id="${CSS.escape(n.id)}"].graph-node`);
      updateFace(element,n);
    }
    const fresh=new Map(links.map(l=>[l.id,l]));for(const [i,e]of graph.edges.entries()){e.links=e.links.map(l=>fresh.get(l.id)||l);const root=scene.querySelector(`[data-edge="${i}"]`);root.querySelector(".bundle-path").setAttribute("stroke",color(e.links[0]));for(const line of root.querySelectorAll(".cable-line")){const link=fresh.get(Number(line.dataset.id));if(link)line.querySelector(".cable-path").setAttribute("stroke",color(link));}const active=e.links.find(l=>l.id===e.activeCable);if(active&&tooltipEdge===i)cableTooltip.querySelector("[data-cable-medium]").textContent=`#${active.id} · ${mediumLabel(active)}`;}viewport.querySelectorAll('[data-cable-rate]').forEach(n=>{const l=fresh.get(Number(n.dataset.cableRate));if(l)n.textContent=cableRate(l);});viewport.querySelectorAll('[data-bundle-rate]').forEach(n=>n.textContent=bundleRate(graph.edges[Number(n.dataset.bundleRate)].links));layoutBundleLabels();updateRoutingNote();
  }

  if(!grid){updateEdges();update(graph.edges.flatMap(e=>e.links));}
  if(!grid&&!initial&&(initialRack==null||!focusRack(initialRack)))fit();
  return {update,focusRack,camera:()=>({...camera}),destroy(){destroyed=true;observer.disconnect();cancelAnimationFrame(frame);graph.edges.forEach(e=>{clearTimeout(e.closeTimer);cancelAnimationFrame(e.animation);});for(const [root,enter,leave,select]of edgeListeners){root.removeEventListener('pointerenter',enter);root.removeEventListener('pointerleave',leave);root.removeEventListener('focusin',enter);root.removeEventListener('focusout',leave);root.removeEventListener('pointerover',select);root.removeEventListener('pointerout',select);root.removeEventListener('pointermove',select);}viewport.removeEventListener('pointerdown',onDown);viewport.removeEventListener('pointermove',onMove);viewport.removeEventListener('pointerup',onUp);viewport.removeEventListener('pointercancel',onUp);viewport.removeEventListener('click',onClick,true);viewport.removeEventListener('wheel',onWheel);viewport.removeEventListener('keydown',onKey);panel.removeEventListener('click',onControl);}};
}
