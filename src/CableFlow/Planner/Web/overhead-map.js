const CableFlowMapGeometry=(() => {
  const project=p=>({x:p.x*20,y:-p.z*20});
  function spine(box){
    const c={x:box.x+box.w/2,y:box.y+box.h/2};
    if(box.w<.01&&box.h<.01)return [{x:c.x-.3,y:c.y},{x:c.x+.3,y:c.y}];
    return box.w>=box.h?[{x:box.x,y:c.y},{x:box.x+box.w,y:c.y}]:[{x:c.x,y:box.y},{x:c.x,y:box.y+box.h}];
  }
  function lanePoints(lane){
    const pts=lane.points.map(project);
    if(pts.length&&pts.every(p=>Math.hypot(p.x-pts[0].x,p.y-pts[0].y)<.01))return [{x:pts[0].x-.3,y:pts[0].y},{x:pts[0].x+.3,y:pts[0].y}];
    return pts;
  }
  function distance(p,a,b){const dx=b.x-a.x,dy=b.y-a.y,t=Math.max(0,Math.min(1,((p.x-a.x)*dx+(p.y-a.y)*dy)/(dx*dx+dy*dy||1)));return (p.x-a.x-t*dx)**2+(p.y-a.y-t*dy)**2;}
  function hit(items,p,tolerance,points){
    let best=null,closest=tolerance*tolerance;
    for(const item of items){const line=points(item);for(let i=1;i<line.length;i++){const d=distance(p,line[i-1],line[i]);if(d<=closest){closest=d;best=item;}}}
    return best;
  }
  // The overview height is a section filter. Inspection must retain every
  // captured clip lane of the selected piece. Connector chains remain routing
  // geometry, but are no longer exported as selectable parallel lanes.
  const lanes=(world,section)=>(world?.lanes||[]).filter(l=>l.sectionId===section);
  const validColor=c=>/^#[0-9a-f]{6}$/i.test(c||'');
  function colors(rule,presets,observed=[]){
    // Role alone cannot choose a color: Fibre Primary is green, QSFP Primary
    // is pink. Ambiguous/shared rules show actual captured cable colors.
    const reserved=rule?.role&&rule.role!=='Any';
    const choices=reserved?presets.filter(p=>p.role===rule.role&&rule.media?.includes(p.medium)).map(p=>p.color):[];
    const configured=[...new Set(choices.filter(validColor).map(c=>c.toUpperCase()))];
    return configured.length===1?configured:[...new Set(observed.filter(validColor).map(c=>c.toUpperCase()))];
  }
  function observedColors(world){
    const laneByHolder=new Map((world.lanes||[]).flatMap(l=>l.holders.map(h=>[h,l.id]))),result=new Map();
    for(const wire of world.wires||[])for(const id of new Set(wire.holders.map(h=>laneByHolder.get(h)).filter(Boolean))){
      if(!result.has(id))result.set(id,new Set());if(validColor(wire.color))result.get(id).add(wire.color.toUpperCase());
    }
    return result;
  }
  return {project,spine,lanePoints,hit,lanes,colors,observedColors};
})();
if(typeof document!=='undefined')(() => {
  'use strict';
  const svg=$('#wiring-canvas'),panel=svg.closest('.canvas-surface');
  const toolbar=document.createElement('div');toolbar.className='overhead-controls';
  toolbar.innerHTML='<label>Height<select id="overhead-height" aria-label="Overhead height"></select></label><span id="overhead-count"></span><button id="overhead-zoom-out" aria-label="Zoom out overhead map">−</button><button id="overhead-zoom-in" aria-label="Zoom in overhead map">+</button>';
  document.querySelector('.canvas-toolbar .canvas-controls').before(toolbar);
  const tip=document.createElement('div');tip.className='overhead-tooltip';tip.hidden=true;panel.append(tip);
  let captured,models=[],heights=[],height=null,allModels=[],camera={x:0,y:0,s:1},size={w:1,h:1},home,drag,returnCamera=null,hovered='',sectionRows=new Map(),observedColors=new Map();
  const point=CableFlowMapGeometry.project;
  const bounds=points=>({x:Math.min(...points.map(p=>p.x)),y:Math.min(...points.map(p=>p.y)),w:Math.max(...points.map(p=>p.x))-Math.min(...points.map(p=>p.x)),h:Math.max(...points.map(p=>p.y))-Math.min(...points.map(p=>p.y))});
  function prepare(){
    if(captured===world)return false;captured=world;
    observedColors=CableFlowMapGeometry.observedColors(world);
    const sections=new Map(world.sections.filter(s=>s.overhead).map(s=>[s.id,s])),holders=world.holders.filter(h=>!h.rackId&&sections.has(h.sectionId)),bins=new Map(),bySection=new Map();
    for(const h of holders){const key=(Math.round(h.position.y*10)/10).toFixed(1);bins.set(key,(bins.get(key)||0)+1);if(!bySection.has(h.sectionId))bySection.set(h.sectionId,[]);bySection.get(h.sectionId).push(h.position);}
    heights=[...bins].filter(([,n])=>n>=Math.max(3,holders.length*.01)).sort((a,b)=>Number(a[0])-Number(b[0]));
    height=[...bins].sort((a,b)=>b[1]-a[1])[0]?.[0]??'all';
    const hh=new Map(world.holders.map(h=>[h.id,h])),rails=typeof routeRails==='function'?routeRails():[];
    allModels=[...sections.values()].map(s=>{const points=bySection.get(s.id)||[],set=new Set(points);return {...s,holders:points,segments:[...rails.filter(([a,b])=>set.has(a)&&set.has(b)),...world.edges.flatMap(e=>{const a=hh.get(e.a),b=hh.get(e.b);return a?.sectionId===s.id&&b?.sectionId===s.id?[[a.position,b.position]]:[];})]};});
    updateHeights();return true;
  }
  function updateHeights(){
    const values=[...heights];if(height!=='all'&&!values.some(([h])=>h===height))values.push([height,0]);
    $('#overhead-height').innerHTML=options([...(selectedSection?[['piece','All piece lanes']]:[]),['all','All heights'],...values.map(([h])=>[h,h+' m'])],selectedSection?'piece':height);
    $('#overhead-height').disabled=!!selectedSection;
  }
  function filter(){
    const allowed=p=>height==='all'||Math.abs(p.y-Number(height))<=.08;
    models=allModels.flatMap(s=>{const visible=p=>s.id===selectedSection||allowed(p),holders=s.holders.filter(visible),segments=s.segments.filter(([a,b])=>visible(a)&&visible(b)).map(pair=>pair.map(point));if(!holders.length)return [];const points=holders.map(point);return [{...s,points,segments,box:bounds(points)}];});
    sectionRows=new Map(models.map(s=>[s.id,s]));
    const points=[...models.flatMap(s=>s.points),...world.racks.map(r=>point(r.position)),...world.devices.filter(d=>!d.rackId).map(d=>point(d.position))];home=points.length?bounds(points):world.racks.length?bounds(world.racks.map(r=>point(r.position))):{x:0,y:0,w:100,h:100};
    $('#overhead-count').textContent=`${models.length} physical sections`;
  }
  // Holders fill the width of a tray. At overview scale, draw its centreline
  // instead of stacking every parallel holder row into an opaque rectangle.
  // Detailed geometry remains available for the selected section on zoom-in;
  // this representation never changes the planner's physical routing graph.
  function paths(s,detail=false){
    const segments=detail?s.segments:[CableFlowMapGeometry.spine(s.box)];
    return segments.map(([a,b])=>`M${a.x} ${a.y}L${b.x} ${b.y}`).join(' ');
  }
  function lanePath(lane){return CableFlowMapGeometry.lanePoints(lane).map((p,i)=>`${i?'L':'M'}${p.x} ${p.y}`).join(' ');}
  function detailedLanes(){return CableFlowMapGeometry.lanes(world,selectedSection);}
  function render(){
    if(!world)return;const changed=prepare();filter();updateHeights();
    const ui=window.CableFlowWorkspace?.selection()||{entities:[]},source=ports().get(ui.a)?.deviceId,destination=ports().get(ui.b)?.deviceId;
    const rackMarkup=ui.entities.map(r=>{
      const p=point(r.position),dev=world.devices.filter(d=>d.rackId===r.id||'@'+d.id===r.id),match=!ui.search||(r.name+' '+dev.map(d=>d.name+' '+d.model).join(' ')).toLowerCase().includes(ui.search);
      const from=r.id===ui.reference||dev.some(d=>d.id===source),to=r.id===ui.target||dev.some(d=>d.id===destination);
      return `<g class="map-rack ${from?'source':''} ${to?'target':''} ${!selectedSection&&r.id===ui.selectedRack?'inspected':''} ${r.external?'external':''} ${match?'':'dim'}" data-canvas-rack="${esc(r.id)}" role="button" tabindex="0" aria-label="Select ${esc(r.name)}"><rect x="${p.x-7}" y="${p.y-9}" width="14" height="18" rx="1"/><text x="${p.x}" y="${p.y+1}">${esc(r.name.length>9?r.name.slice(0,8)+'…':r.name)}</text><title>${esc(r.name)} · ${dev.length} devices</title></g>`;
    }).join('');
    const pp=ports(),hh=new Map(world.holders.map(h=>[h.id,h]));
    const wires=draft.length?draft:state.plan?.wires||[];
    const wireMarkup=wires.map(w=>{const a=pp.get(w.a),b=pp.get(w.b);if(!a||!b)return '';const path=[a.position,...(w.holders||w.via||[]).map(id=>hh.get(id)?.position).filter(Boolean),b.position].map(point);return `<path class="map-planned-wire ${draft.length?'draft':''}" stroke="${esc(/^#[0-9a-f]{6}$/i.test(w.color)?w.color:'#8ab9f2')}" d="${path.map((p,i)=>`${i?'L':'M'}${p.x} ${p.y}`).join(' ')}"/>`;}).join('');
    const pieceMarkup=models.map(piece=>{const match=!ui.search||(piece.name+' '+piece.position.x.toFixed(2)+' '+piece.position.z.toFixed(2)).toLowerCase().includes(ui.search),d=paths(piece);return `<g class="physical-overhead ${piece.id===selectedSection?'selected':''} ${match?'':'dim'}" data-physical-section="${esc(piece.id)}" role="button" tabindex="0" aria-label="Inspect overhead ${esc(piece.name)}"><path class="overhead-hit" d="${d}"/><path class="overhead-spine" d="${d}"/><title>${esc(piece.name)}</title></g>`;}).join('');
    svg.innerHTML=`<g class="overhead-world">${pieceMarkup}${wireMarkup}${rackMarkup}<g class="overhead-lanes">${detailedLanes().map(l=>{
      const d=lanePath(l),rule=state.rules?.[l.id]||state.rules?.[l.sectionId],colors=CableFlowMapGeometry.colors(rule,state.presets||[],[...observedColors.get(l.id)||[]]),strokes=colors.length?colors:['#8AB9F2'];
      return `<g class="physical-lane ${l.id===selectedLane?'selected':''}" data-physical-lane="${esc(l.id)}" role="button" tabindex="0" aria-label="Select ${esc(l.name)}"><path class="lane-hit" d="${d}"/>${strokes.map((color,i)=>`<path class="lane-line" data-lane-color="${color}" ${strokes.length>1?`stroke-dasharray="8 ${8*(strokes.length-1)}" stroke-dashoffset="${-i*8}"`:''} d="${d}"/>`).join('')}<text x="${point(l.points.at(-1)).x}" y="${point(l.points.at(-1)).y}" dy="-0.8em">${esc(l.name.replace('Lane ',''))}</text><title>${esc(l.name)}${colors.length?' · '+colors.join(' / '):''}</title></g>`;
    }).join('')}</g></g>`;
    // Apply validated colors through CSSOM, compatible with style-src 'self'.
    // Serialized inline style attributes are blocked by the native host CSP.
    svg.querySelectorAll('.lane-line[data-lane-color]').forEach(p=>p.style.setProperty('--lane-color',p.dataset.laneColor));
    $('#canvas-wire-count').textContent=wires.length?`${wires.length} ${draft.length?'draft':'previewed'} cable${wires.length===1?'':'s'}`:'';
    window.CableFlowWorkspace?.showOverhead(!!selectedSection);
    if(changed)fit();else draw();
  }
  function draw(){
    svg.querySelector('.overhead-world')?.setAttribute('transform',`translate(${camera.x} ${camera.y}) scale(${camera.s})`);
    svg.querySelectorAll('.physical-overhead').forEach(g=>g.classList.toggle('hovered',g.dataset.physicalSection===hovered));
    svg.querySelectorAll('.physical-lane text').forEach(t=>t.style.fontSize=(12/camera.s)+'px');
    $('#canvas-scale').textContent=Math.round(camera.s*100)+'%';svg.querySelectorAll('.map-rack text').forEach(t=>{t.style.fontSize=(Math.min(12,Math.max(7,camera.s*5))/camera.s)+'px';t.style.visibility=camera.s<.9?'hidden':'';});
    const laneGroup=svg.querySelector('.overhead-lanes');if(laneGroup)laneGroup.style.display=selectedSection?'':'none';
  }
  function frame(box,max=8,pad=20,min=30){const w=Math.max(min,box.w)+pad*2,h=Math.max(min,box.h)+pad*2;camera.s=Math.max(.15,Math.min(max,(size.w-30)/w,(size.h-30)/h));camera.x=(size.w-w*camera.s)/2-(box.x-pad)*camera.s;camera.y=(size.h-h*camera.s)/2-(box.y-pad)*camera.s;draw();}
  function fit(){if(home)frame(home);}
  function zoom(factor,x=size.w/2,y=size.h/2){const next=Math.max(.15,Math.min(40,camera.s*factor)),r=next/camera.s;camera.x=x-(x-camera.x)*r;camera.y=y-(y-camera.y)*r;camera.s=next;draw();}
  function focus(id){
    if(!returnCamera)returnCamera={...camera,height};prepare();let model=sectionRows.get(id);
    if(!model){const original=allModels.find(s=>s.id===id);if(!original?.holders.length)return;const bins=new Map();for(const p of original.holders){const h=(Math.round(p.y*10)/10).toFixed(1);bins.set(h,(bins.get(h)||0)+1);}height=[...bins].sort((a,b)=>b[1]-a[1])[0][0];updateHeights();render();model=sectionRows.get(id);}
    if(model)frame(model.box,32,8,1);
  }
  function clear(restore=true){const saved=returnCamera;returnCamera=null;selectedSection='';selectedLane='';hovered='';tip.hidden=true;$('#section-title').textContent='Select an overhead piece';$('#section-editor').replaceChildren();window.CableFlowWorkspace?.showOverhead(false);if(restore&&saved){height=saved.height;updateHeights();}render();if(restore){if(saved){camera={x:saved.x,y:saved.y,s:saved.s};draw();}else fit();}}
  function nearest(x,y){
    return CableFlowMapGeometry.hit(models,{x:(x-camera.x)/camera.s,y:(y-camera.y)/camera.s},7/camera.s,s=>CableFlowMapGeometry.spine(s.box));
  }
  function nearestLane(x,y){
    return CableFlowMapGeometry.hit(detailedLanes(),{x:(x-camera.x)/camera.s,y:(y-camera.y)/camera.s},7/camera.s,CableFlowMapGeometry.lanePoints);
  }
  svg.addEventListener('pointerdown',e=>{if(e.button!==0)return;drag={x:e.clientX,y:e.clientY,camera:{...camera},moved:false,lane:e.target.closest('[data-physical-lane]')?.dataset.physicalLane,rack:e.target.closest('[data-canvas-rack]')?.dataset.canvasRack};tip.hidden=true;svg.setPointerCapture(e.pointerId);});
  svg.addEventListener('pointermove',e=>{
    const r=svg.getBoundingClientRect();if(drag){const dx=e.clientX-drag.x,dy=e.clientY-drag.y;if(Math.hypot(dx,dy)>4)drag.moved=true;if(drag.moved){camera={...drag.camera,x:drag.camera.x+dx,y:drag.camera.y+dy};draw();}return;}
    const lane=nearestLane(e.clientX-r.left,e.clientY-r.top),row=lane||nearest(e.clientX-r.left,e.clientY-r.top),id=lane?.sectionId||row?.id||'';if(hovered!==id){hovered=id;draw();}tip.hidden=!row;
    if(row){const rule=state.rules?.[row.id]||state.rules?.[row.sectionId];tip.textContent=row.name+' · '+(rule?rule.media.join(' / ')||'Blocked':'All cable media')+(lane?' · '+(rule?[rule.customer?'Customer':'',rule.internal?'Non-customer':''].filter(Boolean).join(' / '):'All cables'):'');tip.style.left=Math.max(8,Math.min(panel.clientWidth-300,e.clientX-panel.getBoundingClientRect().left+14))+'px';tip.style.top=Math.max(8,e.clientY-panel.getBoundingClientRect().top-50)+'px';}
  });
  svg.addEventListener('pointerleave',()=>{hovered='';tip.hidden=true;draw();});
  svg.addEventListener('pointerup',e=>{const before=drag;drag=null;if(svg.hasPointerCapture(e.pointerId))svg.releasePointerCapture(e.pointerId);if(before&&!before.moved){if(before.lane){selectLane(before.lane);return;}const r=svg.getBoundingClientRect(),lane=nearestLane(e.clientX-r.left,e.clientY-r.top);if(lane){selectLane(lane.id);return;}if(before.rack&&!selectedSection){window.CableFlowWorkspace?.pickRack(before.rack);return;}const row=nearest(e.clientX-r.left,e.clientY-r.top);if(row){selectSection(row.id);focus(row.id);}}});
  svg.addEventListener('pointercancel',()=>drag=null);
  svg.addEventListener('wheel',e=>{e.preventDefault();const r=svg.getBoundingClientRect();zoom(Math.exp(Math.max(-.4,Math.min(.4,-e.deltaY/500))),e.clientX-r.left,e.clientY-r.top);},{passive:false});
  svg.addEventListener('keydown',e=>{const rack=e.target.closest('[data-canvas-rack]')?.dataset.canvasRack;if(rack&&(e.key==='Enter'||e.key===' ')){e.preventDefault();window.CableFlowWorkspace?.pickRack(rack);return;}const lane=e.target.closest('[data-physical-lane]')?.dataset.physicalLane;if(lane&&(e.key==='Enter'||e.key===' ')){e.preventDefault();selectLane(lane);return;}const id=e.target.closest('[data-physical-section]')?.dataset.physicalSection;if(id&&(e.key==='Enter'||e.key===' ')){e.preventDefault();selectSection(id);focus(id);return;}if(e.target!==svg)return;if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(e.key)){e.preventDefault();camera.x+=e.key==='ArrowLeft'?60:e.key==='ArrowRight'?-60:0;camera.y+=e.key==='ArrowUp'?60:e.key==='ArrowDown'?-60:0;draw();}else if(['+','=','-','Home','0'].includes(e.key)){e.preventDefault();if(e.key==='Home'||e.key==='0')fit();else zoom(e.key==='-'?.8:1.25);}});
  document.addEventListener('click',e=>{const b=e.target.closest('button[data-section]');if(b)focus(b.dataset.section);if(e.target.closest('[data-map-fit="overhead-map"]'))fit();});
  $('#overhead-height').addEventListener('change',e=>{height=e.target.value;render();fit();});$('#overhead-zoom-in').addEventListener('click',()=>zoom(1.25));$('#overhead-zoom-out').addEventListener('click',()=>zoom(.8));
  new ResizeObserver(()=>{const r=svg.getBoundingClientRect();if(!r.width||!r.height||r.width===size.w&&r.height===size.h)return;size={w:r.width,h:r.height};svg.setAttribute('viewBox',`0 0 ${size.w} ${size.h}`);if(selectedSection)focus(selectedSection);else fit();}).observe(svg);
  document.addEventListener('keydown',e=>{if(e.key==='Escape'&&view==='wiring'&&selectedSection&&!document.querySelector('dialog[open]')){e.preventDefault();e.stopPropagation();clear();svg.focus({preventScroll:true});}});
  window.CableFlowOverhead={render,focus,clear,fit,zoom};if(world)render();
})();
