import {rate,kindName,powerState} from './ui.js';
const esc=v=>String(v??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
export const mediumLabel=l=>l.media==='Unknown'?(l.connector==='SFP'?'SFP · type not saved':'Type not saved'):l.media;
export const cableRate=l=>`${rate(l.currentGbps)} / ${rate(l.speedGbps)}`;
export function bundleRate(links){
  const sum=key=>links.every(l=>Number.isFinite(l[key])&&l[key]>=0)?links.reduce((total,l)=>total+l[key],0):NaN;
  return cableRate({currentGbps:sum('currentGbps'),speedGbps:sum('speedGbps')});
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
  const c1x=x1+(x2-x1)/3*expansion,c2x=x2-(x2-x1)/3*expansion,c1y=mid+((y1+(y2-y1)/3)-mid)*expansion,c2y=mid+((y2-(y2-y1)/3)-mid)*expansion;
  return {d:expansion===1?`M${x1} ${y1} L${x2} ${y2}`:`M${x1} ${y1} C${c1x} ${c1y},${c2x} ${c2y},${x2} ${y2}`,x:(x1+3*c1x+3*c2x+x2)/8,y:(y1+3*c1y+3*c2y+y2)/8,x1,y1,x2,y2};
}
const color=l=>({UTP:'#6f9ac2',Fibre:'#bd92ed',QFibre:'#edb263'})[l.media]||'#9daab9';
const locationOf=n=>n.rackName?`${n.rackName} · U${n.u}${n.height>1?'–'+(n.u+n.height-1):''}`:n.handle?'Unracked':kindName(n.kind);
const powerOf=n=>['customer','internet','patchpanel'].includes(n.kind)?null:powerState(n);
const powerDescription=p=>p.value==='on'?'Powered on':p.value==='off'?'Powered off':p.label;
const nodeDescription=n=>`${n.name} · ${locationOf(n)}${powerOf(n)?' · '+powerDescription(powerOf(n)):''}`;
const nodePower=n=>{const p=powerOf(n);return p?`<g class="node-power power-${p.value}" data-node-power="${p.value}" transform="translate(${n.w-62},44)" aria-label="${powerDescription(p)}"><path class="node-power-icon" d="M0 -11V-5 M-3.5 -8.5A5 5 0 1 0 3.5 -8.5"/><text x="9" y="0">${p.label}</text></g>`:'';};
export function mountTopology(viewport,graph,{camera:initial}={}){
  const nodeMap=new Map(graph.nodes.map(n=>[n.id,n])),panel=viewport.closest('.panel');
  let camera=initial?{...initial}:{x:0,y:0,scale:1},width=1,height=1,drag=null,frame=0,destroyed=false,suppressClickUntil=0,labelStamp='',labelBoxes=[];
  const adjacent=new Map(graph.nodes.map(n=>[n.id,[]]));
  graph.edges.forEach((e,i)=>{adjacent.get(e.a).push({peer:e.b,index:i});adjacent.get(e.b).push({peer:e.a,index:i});});
  function curveFor(e,i,lane=0,expansion=0){
    const a=nodeMap.get(e.a),b=nodeMap.get(e.b);
    const attach=(id,index,side)=>{
      const node=nodeMap.get(id),peers=adjacent.get(id).filter(p=>(nodeMap.get(p.peer).y<node.y?'top':'bottom')===side).sort((p,q)=>nodeMap.get(p.peer).x-nodeMap.get(q.peer).x||p.index-q.index);
      const slotWidth=(node.w-28)/Math.max(1,peers.length),rank=Math.max(0,peers.findIndex(p=>p.index===index));
      return {x:node.x+14+slotWidth*(rank+.5),y:side==='top'?node.y:node.y+node.h,slotWidth};
    };
    const source=attach(e.a,i,b.y<a.y?'top':'bottom'),target=attach(e.b,i,a.y>b.y||a.y===b.y?'bottom':'top');
    const spacing=Math.min(14,source.slotWidth*.85/Math.max(1,e.links.length-1),target.slotWidth*.85/Math.max(1,e.links.length-1));
    return edgeCurve(a,b,lane*spacing*expansion,{sourceX:source.x,sourceY:source.y,targetX:target.x,targetY:target.y},expansion);
  }
  const reduced=matchMedia('(prefers-reduced-motion: reduce)').matches;
  const sceneMarkup=()=>{
    const groups=graph.rackGroups.map(g=>`<g class="graph-rack-group" data-rack-group="${esc(g.id)}"><rect x="${g.x}" y="${g.y}" width="${g.w}" height="${g.h}" rx="10"/><text x="${g.x+16}" y="${g.y+25}">${esc(g.name)}${g.isolated?' · Unconnected':g.members.length?' · '+g.members.length+' servers':''}</text></g>`).join('');
    const edges=graph.edges.map((e,i)=>{
      const curve=curveFor(e,i);e.amount=0;
      const lines=e.links.map(l=>`<g class="cable-line" data-action="cable" data-id="${l.id}" role="button" tabindex="-1" aria-label="Cable ${l.id}"><path class="cable-path" d="${curve.d}" stroke="${color(l)}"/><path class="cable-hit" d="${curve.d}"/></g>`).join('');
      return `<g class="graph-connection ${e.links.length===1?'single':''}" data-edge="${i}" data-action="${e.links.length===1?'cable':'bundle'}" ${e.links.length===1?`data-id="${e.links[0].id}"`:`data-index="${i}"`} role="button" tabindex="0" aria-label="${esc(nodeMap.get(e.a).name+' to '+nodeMap.get(e.b).name+', '+e.links.length+(e.links.length===1?' cable':' cables'))}"><path class="bundle-path" d="${curve.d}" stroke="${color(e.links[0])}"/>${e.links.length>1?`<g class="bundle-annotation" data-summary-edge="${i}"><path class="bundle-leader"/><text class="bundle-summary" x="${curve.x+12}" y="${curve.y-6}" data-bundle-rate="${i}">${esc(bundleRate(e.links))}</text></g>`:''}<path class="bundle-area"/><path class="bundle-hit" d="${curve.d}"/>${lines}<g class="cable-label" data-label-edge="${i}"><rect x="0" y="-27" width="200" height="51" rx="4"/><text x="100" y="-10" data-cable-medium></text><text x="100" class="cable-speed" y="10" data-cable-rate></text></g></g>`;
    }).join('');
    const nodes=graph.nodes.map(n=>`<g class="graph-node ${esc(n.kind)}" data-action="graph-node" data-id="${esc(n.id)}" role="button" tabindex="0" aria-label="${esc(nodeDescription(n))}" transform="translate(${n.x},${n.y})"><rect width="${n.w}" height="${n.h}" rx="6"/><text class="node-name" x="12" y="23">${esc(n.name.length>29?n.name.slice(0,27)+'…':n.name)}</text><text class="node-sub" x="12" y="44">${esc(n.ip||kindName(n.kind))}</text>${nodePower(n)}<title>${esc(nodeDescription(n))}</title></g>`).join('');
    return groups+edges+nodes+'<g class="graph-summaries"></g><g class="graph-overlays"></g>';
  };
  viewport.innerHTML=graph.nodes.length?`<svg class="topology-svg" aria-label="Physical cable connections between devices"><g class="graph-scene">${sceneMarkup()}</g></svg>`:'<div class="empty">No matching devices.</div>';
  const svg=viewport.querySelector('svg'),scene=viewport.querySelector('.graph-scene');
  const overlay=scene?.querySelector('.graph-overlays');
  const summaries=scene?.querySelector('.graph-summaries');
  // Later cable paths must never paint over an earlier bandwidth label.
  scene?.querySelectorAll('.bundle-annotation').forEach(label=>summaries.append(label));
  scene?.querySelectorAll('.cable-label').forEach(label=>overlay.append(label));
  const labelFor=i=>scene.querySelector(`[data-label-edge="${i}"]`);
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
    graph.edges.forEach((e,i)=>{if(e.activeCable)positionTooltip(i,curveFor(e,i,0,e.amount));});
  }
  function positionTooltip(i,curve){
    const candidates=[];
    for(const dy of [-27,-86,32,-145,91])for(const x of [curve.x+12,curve.x-212])candidates.push({x,y:curve.y+dy});
    const [box]=placeCableLabels([{w:200,h:51,candidates}],[...labelObstacles(),...labelBoxes]);
    labelFor(i).setAttribute('transform',`translate(${box.x} ${box.y+27})`);
  }
  function draw(){if(!scene)return;scene.setAttribute('transform',`translate(${camera.x} ${camera.y}) scale(${camera.scale})`);viewport.dataset.scale=camera.scale.toFixed(4);const readout=panel.querySelector('[data-graph-scale]');if(readout)readout.textContent=Math.round(camera.scale*100)+'%';}
  function fit(){const boxes=[...graph.nodes,...labelBoxes],left=Math.min(0,...boxes.map(b=>b.x)),top=Math.min(0,...boxes.map(b=>b.y)),w=Math.max(graph.width,...boxes.map(b=>b.x+b.w))-left,h=Math.max(graph.height,...boxes.map(b=>b.y+b.h))-top;camera.scale=Math.max(.045,Math.min(1.15,(width-64)/w,(height-64)/h));camera.x=(width-w*camera.scale)/2-left*camera.scale;camera.y=(height-h*camera.scale)/2-top*camera.scale;draw();}
  function zoom(factor,x=width/2,y=height/2){const next=Math.max(.045,Math.min(2.5,camera.scale*factor)),ratio=next/camera.scale;camera.x=x-(x-camera.x)*ratio;camera.y=y-(y-camera.y)*ratio;camera.scale=next;draw();}
  function resize(){const box=viewport.getBoundingClientRect();const first=width===1;width=box.width;height=box.height;if(svg)svg.setAttribute('viewBox',`0 0 ${width} ${height}`);if(first&&!initial)fit();else draw();}
  function paintEdge(e,i){
    const root=scene.querySelector(`[data-edge="${i}"]`),center=curveFor(e,i),hit=curveFor(e,i,0,e.amount),half=(e.links.length-1)/2;
    root.querySelector('.bundle-hit').setAttribute('d',hit.d);root.querySelector('.bundle-path').setAttribute('d',center.d);
    const left=curveFor(e,i,-half,e.amount),right=curveFor(e,i,half,e.amount);
    root.querySelector('.bundle-area').setAttribute('d',`M${left.x1-5} ${left.y1} L${right.x1+5} ${right.y1} L${right.x2+5} ${right.y2} L${left.x2-5} ${left.y2} Z`);
    root.querySelectorAll('.cable-line').forEach((line,j)=>{const c=curveFor(e,i,j-half,e.amount);line.querySelectorAll('path').forEach(p=>p.setAttribute('d',c.d));if(e.activeCable===e.links[j].id)positionTooltip(i,c);});
  }
  function selectCable(e,i){
    const root=scene.querySelector(`[data-edge="${i}"]`),line=root.querySelector('.cable-line:hover')||root.querySelector('.cable-line:focus-within'),label=labelFor(i);
    e.activeCable=line?Number(line.dataset.id):null;label.classList.toggle('visible',!!line);
    const link=e.links.find(l=>l.id===e.activeCable);if(!link)return;
    label.querySelector('[data-cable-medium]').textContent=`#${link.id} · ${mediumLabel(link)}`;
    const speed=label.querySelector('[data-cable-rate]');speed.dataset.cableRate=link.id;speed.textContent=cableRate(link);paintEdge(e,i);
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
  graph.edges.forEach((e,i)=>{const root=scene?.querySelector(`[data-edge="${i}"]`);if(!root)return;const select=()=>selectCable(e,i),enter=()=>{expand(e,i,true);select();},leave=()=>{select();e.closeTimer=setTimeout(()=>{if(!root.matches(':focus-within,:hover')){expand(e,i,false);labelFor(i).classList.remove('visible');}},170);};root.addEventListener('pointerenter',enter);root.addEventListener('pointerleave',leave);root.addEventListener('focusin',enter);root.addEventListener('focusout',leave);root.addEventListener('pointerover',select);root.addEventListener('pointerout',select);edgeListeners.push([root,enter,leave,select]);});
  function updateEdges(){graph.edges.forEach(paintEdge);layoutBundleLabels();}
  function onDown(event){if(event.button!==0||!svg)return;const node=event.target.closest('.graph-node');drag={id:event.pointerId,x:event.clientX,y:event.clientY,camera:{...camera},node:node?nodeMap.get(node.dataset.id):null,moved:false};if(drag.node)drag.origin={x:drag.node.x,y:drag.node.y};}
  function onMove(event){if(!drag||drag.id!==event.pointerId)return;const dx=event.clientX-drag.x,dy=event.clientY-drag.y;if(!drag.moved&&Math.hypot(dx,dy)<5)return;drag.moved=true;if(!viewport.hasPointerCapture(event.pointerId))viewport.setPointerCapture(event.pointerId);viewport.classList.add('dragging');if(drag.node){drag.node.x=drag.origin.x+dx/camera.scale;drag.node.y=drag.origin.y+dy/camera.scale;const node=scene.querySelector(`[data-id="${CSS.escape(drag.node.id)}"].graph-node`);node.setAttribute('transform',`translate(${drag.node.x},${drag.node.y})`);if(!frame)frame=requestAnimationFrame(()=>{frame=0;updateEdges();});}else{camera.x=drag.camera.x+dx;camera.y=drag.camera.y+dy;draw();}}
  function onUp(event){if(!drag||drag.id!==event.pointerId)return;if(drag.moved)suppressClickUntil=performance.now()+250;drag=null;viewport.classList.remove('dragging');if(viewport.hasPointerCapture(event.pointerId))viewport.releasePointerCapture(event.pointerId);}
  function onClick(event){if(performance.now()<suppressClickUntil){event.preventDefault();event.stopPropagation();}}
  function onWheel(event){event.preventDefault();const box=viewport.getBoundingClientRect();zoom(Math.exp(-Math.max(-120,Math.min(120,event.deltaY))*.0025),event.clientX-box.left,event.clientY-box.top);}
  function onKey(event){if(event.target!==viewport)return;const delta=70;if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(event.key)){event.preventDefault();camera.x+=event.key==='ArrowLeft'?delta:event.key==='ArrowRight'?-delta:0;camera.y+=event.key==='ArrowUp'?delta:event.key==='ArrowDown'?-delta:0;draw();}else if(['+','=','-','Home','0'].includes(event.key)){event.preventDefault();if(['Home','0'].includes(event.key))fit();else zoom(event.key==='-'?.8:1.25);}}
  function onControl(event){const control=event.target.closest('[data-graph-control]');if(!control)return;const action=control.dataset.graphControl;if(action==='fit')fit();else zoom(action==='in'?1.25:.8);}
  const observer=new ResizeObserver(resize);observer.observe(viewport);
  viewport.addEventListener('pointerdown',onDown);viewport.addEventListener('pointermove',onMove);viewport.addEventListener('pointerup',onUp);viewport.addEventListener('pointercancel',onUp);viewport.addEventListener('click',onClick,true);viewport.addEventListener('wheel',onWheel,{passive:false});viewport.addEventListener('keydown',onKey);panel.addEventListener('click',onControl);resize();
  function update(links,devices=[]){
    const deviceRows=new Map(devices.map(d=>[d.id,d]));
    for(const n of graph.nodes){
      const row=deviceRows.get(n.id)||n.members.map(id=>deviceRows.get(id)).find(Boolean);if(!row)continue;
      Object.assign(n,{name:row.name,ip:row.ip,rackName:row.rackName,u:row.u,height:row.height,status:row.status});
      const element=scene.querySelector(`[data-id="${CSS.escape(n.id)}"].graph-node`);
      element.querySelector('.node-name').textContent=n.name.length>29?n.name.slice(0,27)+'…':n.name;
      element.querySelector('.node-sub').textContent=n.ip||kindName(n.kind);
      element.setAttribute('aria-label',nodeDescription(n));element.querySelector('title').textContent=nodeDescription(n);
      const indicator=element.querySelector('[data-node-power]'),p=powerOf(n);
      if(p&&indicator?.dataset.nodePower!==p.value){indicator?.remove();element.insertAdjacentHTML('beforeend',nodePower(n));}
    }
    const fresh=new Map(links.map(l=>[l.id,l]));for(const [i,e]of graph.edges.entries()){e.links=e.links.map(l=>fresh.get(l.id)||l);const root=scene.querySelector(`[data-edge="${i}"]`);root.querySelector(".bundle-path").setAttribute("stroke",color(e.links[0]));for(const line of root.querySelectorAll(".cable-line")){const link=fresh.get(Number(line.dataset.id));if(link)line.querySelector(".cable-path").setAttribute("stroke",color(link));}const active=e.links.find(l=>l.id===e.activeCable);if(active)labelFor(i).querySelector("[data-cable-medium]").textContent=`#${active.id} · ${mediumLabel(active)}`;}viewport.querySelectorAll('[data-cable-rate]').forEach(n=>{const l=fresh.get(Number(n.dataset.cableRate));if(l)n.textContent=cableRate(l);});viewport.querySelectorAll('[data-bundle-rate]').forEach(n=>n.textContent=bundleRate(graph.edges[Number(n.dataset.bundleRate)].links));layoutBundleLabels();
  }

  update(graph.edges.flatMap(e=>e.links));
  if(!initial)fit();
  return {update,camera:()=>({...camera}),destroy(){destroyed=true;observer.disconnect();cancelAnimationFrame(frame);graph.edges.forEach(e=>{clearTimeout(e.closeTimer);cancelAnimationFrame(e.animation);});for(const [root,enter,leave,select]of edgeListeners){root.removeEventListener('pointerenter',enter);root.removeEventListener('pointerleave',leave);root.removeEventListener('focusin',enter);root.removeEventListener('focusout',leave);root.removeEventListener('pointerover',select);root.removeEventListener('pointerout',select);}viewport.removeEventListener('pointerdown',onDown);viewport.removeEventListener('pointermove',onMove);viewport.removeEventListener('pointerup',onUp);viewport.removeEventListener('pointercancel',onUp);viewport.removeEventListener('click',onClick,true);viewport.removeEventListener('wheel',onWheel);viewport.removeEventListener('keydown',onKey);panel.removeEventListener('click',onControl);}};
}
