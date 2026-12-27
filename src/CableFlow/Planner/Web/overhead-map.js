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
  function clusterY(values,gap=2.5){
    const sorted=values.filter(Number.isFinite).sort((a,b)=>a-b);
    if(!sorted.length)return [];
    const groups=[[sorted[0]]];
    for(let i=1;i<sorted.length;i++){
      if(sorted[i]-groups.at(-1).at(-1)>gap)groups.push([sorted[i]]);
      else groups.at(-1).push(sorted[i]);
    }
    return groups.map(g=>g.reduce((s,v)=>s+v,0)/g.length);
  }
  function floors(world){
    const bases=clusterY((world?.racks||[]).map(r=>r.position?.y));
    // Infer new floors from horizontal tray pieces, not from every anchor.
    // A vertical riser must not join two ceiling levels into one average.
    const sections=new Map((world?.sections||[]).map(s=>[s.id,s])),pieces=new Map(),loose=new Map(),levels=[];
    for(const h of world?.holders||[]){
      const p=h.position;if(h.rackId||h.connector||!p||![p.x,p.y,p.z].every(Number.isFinite))continue;
      if(h.sectionId&&sections.has(h.sectionId)){
        if(!sections.get(h.sectionId).overhead)continue;
        if(!pieces.has(h.sectionId))pieces.set(h.sectionId,[]);pieces.get(h.sectionId).push(p);
      }else{
        // Older/partial snapshots lack section metadata. Collapse the interior
        // of a dense vertical column while retaining its two ceiling endpoints.
        const key=Math.round(p.x/.02)+','+Math.round(p.z/.02);
        if(!loose.has(key))loose.set(key,[]);loose.get(key).push(p.y);
      }
    }
    for(const points of pieces.values()){
      const xs=points.map(p=>p.x),ys=points.map(p=>p.y).sort((a,b)=>a-b),zs=points.map(p=>p.z);
      const vertical=ys.at(-1)-ys[0],horizontal=Math.hypot(Math.max(...xs)-Math.min(...xs),Math.max(...zs)-Math.min(...zs));
      if(vertical>Math.max(.5,horizontal))continue;
      levels.push(ys[Math.floor(ys.length/2)]);
    }
    for(const values of loose.values()){
      const ys=[...new Set(values)].sort((a,b)=>a-b);let start=0;
      for(let i=1;i<=ys.length;i++)if(i===ys.length||ys[i]-ys[i-1]>.75){
        const run=ys.slice(start,i);start=i;
        if(run.at(-1)-run[0]>2.5)levels.push(run[0],run.at(-1));else levels.push(...run);
      }
    }
    const oh=clusterY(levels);
    for(const oy of oh)if(!bases.some(b=>oy>=b-.5&&oy<=b+3.8))bases.push(oy-2.3);
    if(!bases.length)bases.push(...clusterY((world?.devices||[]).filter(d=>!d.rackId).map(d=>d.position?.y)));
    bases.sort((a,b)=>a-b);
    return bases.map((base,i)=>{
      const min=i===0?-Infinity:Math.min(base-.2,Math.max((bases[i-1]+base)/2,base-.8));
      const max=i===bases.length-1?Infinity:Math.min(bases[i+1]-.2,Math.max((base+bases[i+1])/2,bases[i+1]-.8));
      return {id:`f${i+1}`,index:i+1,label:`Floor ${i+1}`,base,min,max};
    });
  }
  function floorForY(floorList,y){
    if(!floorList?.length||!Number.isFinite(y))return null;
    return floorList.find(f=>y>=f.min&&y<f.max)||floorList.at(-1);
  }
  function onFloor(floorList,floorId,y){
    if(!floorId||floorId==='all'||!floorList||floorList.length<2)return true;
    const f=floorList.find(x=>x.id===floorId);
    return !f||!Number.isFinite(y)||(y>=f.min&&y<f.max);
  }
  return {project,spine,lanePoints,hit,lanes,colors,observedColors,floors,floorForY,onFloor};
})();
// Cache physical anchors by capture. Only group the currently inspected piece.
// Display numbers never become policy or route identifiers.
const CableFlowHooks=(()=>{
  let capture,sections,points,lanes,layouts;
  function index(w){
    if(capture===w)return;
    capture=w;sections=new Map();points=new Map();lanes=new Map();layouts=new Map();
    const bars=new Set(w.hooks?.barHolders||Object.values(w.hooks?.panels||{}).flat());
    for(const lane of w.lanes||[])for(const id of lane.holders)if(bars.has(id))lanes.set(id,lane);
    for(const h of w.holders){
      if(h.rackId||(!h.connector&&!bars.has(h.id)))continue;
      points.set(h.id,h);
      if(!sections.has(h.sectionId))sections.set(h.sectionId,[]);
      sections.get(h.sectionId).push(h);
    }
  }
  function layout(w,id){
    index(w);
    if(layouts.has(id))return layouts.get(id);
    const all=sections.get(id)||[],rows=new Map(),items=new Map(),pairs=[];
    const pos=h=>h.localPosition||h.position;
    const span=k=>Math.max(...all.map(h=>pos(h)[k]))-Math.min(...all.map(h=>pos(h)[k]));
    const axis=span('x')>=span('z')?'x':'z',cross=axis==='x'?'z':'x';
    for(const h of all){
      const p=pos(h),key=Math.round(p.y/.015)+'/'+Math.round(p[cross]/.015);
      if(!rows.has(key))rows.set(key,[]);
      rows.get(key).push(h);
    }
    const banks=Array.from(rows.values()).sort((a,b)=>pos(a[0]).y-pos(b[0]).y||pos(a[0])[cross]-pos(b[0])[cross]);
    banks.forEach((bank,i)=>{
      // Read numbers left to right (or top to bottom) on the plan.
      const span=k=>Math.max(...bank.map(h=>h.position[k]))-Math.min(...bank.map(h=>h.position[k]));
      const at=span('x')>=span('z')?h=>h.position.x:h=>-h.position.z;
      bank.sort((a,b)=>at(a)-at(b)||a.id.localeCompare(b.id));
      bank.forEach((h,j)=>{
        const label=(banks.length>1?String.fromCharCode(65+i):'')+(j+1);
        items.set(h.id,{...h,label,name:'Hook '+label,lane:lanes.get(h.id)});
      });
      if(!i)return;
      for(const h of bank){
        const mate=banks[i-1].find(m=>Math.abs(pos(m)[axis]-pos(h)[axis])<.001);
        if(!mate)continue;
        const p=h.position,q=mate.position;
        if(Math.abs(p.y-q.y)<.001&&Math.hypot(p.x-q.x,p.z-q.z)<=1.25)pairs.push([p,q]);
      }
    });
    const data={items,banks,pairs};
    layouts.set(id,data);return data;
  }
  function get(w,id){
    index(w);const h=points.get(id);
    return h&&layout(w,h.sectionId).items.get(id);
  }
  function rule(h,rules){
    return rules?.[h.id]||rules?.[h.lane?.id]||rules?.[h.sectionId];
  }
  function candidates(w,d){
    return d.rackId?(w.hooks?.racks?.[d.rackId]||[]).map(drop=>drop.frame):w.hooks?.panels?.[d.id]||[];
  }
  return {layout,get,rule,candidates};
})();
if(typeof document!=='undefined')(() => {
  'use strict';
  const svg=$('#wiring-canvas'),panel=svg.closest('.canvas-surface');
  const toolbar=document.createElement('div');toolbar.className='overhead-controls';
  toolbar.innerHTML='<label id="overhead-floor-wrap" hidden>Floor<select id="overhead-floor" aria-label="Floor"></select></label><label>Height<select id="overhead-height" aria-label="Overhead height"></select></label><span id="overhead-count"></span><button id="overhead-zoom-out" aria-label="Zoom out overhead map">−</button><button id="overhead-zoom-in" aria-label="Zoom in overhead map">+</button>';
  document.querySelector('.canvas-toolbar .canvas-controls').before(toolbar);
  const tip=document.createElement('div');tip.className='overhead-tooltip';tip.hidden=true;panel.append(tip);
  let captured,models=[],heights=[],allBins=[],floorList=[],floor='all',height=null,allModels=[],camera={x:0,y:0,s:1},size={w:1,h:1},home,drag,returnCamera=null,hovered='',sectionRows=new Map(),observedColors=new Map();
  const point=CableFlowMapGeometry.project;
  const bounds=points=>({x:Math.min(...points.map(p=>p.x)),y:Math.min(...points.map(p=>p.y)),w:Math.max(...points.map(p=>p.x))-Math.min(...points.map(p=>p.x)),h:Math.max(...points.map(p=>p.y))-Math.min(...points.map(p=>p.y))});
  const onActiveFloor=y=>CableFlowMapGeometry.onFloor(floorList,floor,y);
  function computeHeights(resetHeight=false){
    const visibleBins=allBins.filter(([h])=>onActiveFloor(Number(h)));
    const total=visibleBins.reduce((s,[,n])=>s+n,0);
    heights=visibleBins.filter(([,n])=>n>=Math.max(3,total*.01)).sort((a,b)=>Number(a[0])-Number(b[0]));
    if(resetHeight||(height!=='all'&&!visibleBins.some(([h])=>h===height))){
      height=[...visibleBins].sort((a,b)=>b[1]-a[1])[0]?.[0]??'all';
    }
  }
  function updateFloors(){
    const wrap=$('#overhead-floor-wrap'),sel=$('#overhead-floor');
    wrap.hidden=floorList.length<2;
    if(floorList.length<2)return;
    sel.innerHTML=options([...floorList.map(f=>[f.id,f.label]),['all','All floors']],floor);
    sel.disabled=!!selectedSection;
  }
  function prepare(){
    if(captured===world)return false;captured=world;
    observedColors=CableFlowMapGeometry.observedColors(world);
    floorList=CableFlowMapGeometry.floors(world);
    if(floorList.length<2)floor='all';
    else if(floor!=='all'&&!floorList.some(f=>f.id===floor))floor=floorList[0].id;
    else if(floor==='all'&&!height)floor=floorList[0].id;
    const sections=new Map(world.sections.filter(s=>s.overhead).map(s=>[s.id,s])),holders=world.holders.filter(h=>!h.rackId&&sections.has(h.sectionId)),bins=new Map(),bySection=new Map();
    for(const h of holders){const key=(Math.round(h.position.y*10)/10).toFixed(1);bins.set(key,(bins.get(key)||0)+1);if(!bySection.has(h.sectionId))bySection.set(h.sectionId,[]);bySection.get(h.sectionId).push(h.position);}
    allBins=[...bins];
    computeHeights(height===null);
    const hh=new Map(world.holders.map(h=>[h.id,h])),rails=typeof routeRails==='function'?routeRails():[];
    allModels=[...sections.values()].map(s=>{const points=bySection.get(s.id)||[],set=new Set(points);return {...s,holders:points,segments:[...rails.filter(([a,b])=>set.has(a)&&set.has(b)),...world.edges.flatMap(e=>{const a=hh.get(e.a),b=hh.get(e.b);return a?.sectionId===s.id&&b?.sectionId===s.id?[[a.position,b.position]]:[];})]};});
    updateFloors();updateHeights();return true;
  }
  function updateHeights(){
    const values=[...heights];if(height!=='all'&&!values.some(([h])=>h===height))values.push([height,0]);
    const sample=selectedSection&&(hookView?CableFlowHooks.layout(world,selectedSection).banks[0]?.[0].position:detailedLanes()[0]?.points[0]);
    const detail=sample?sample.y.toFixed(1)+' m':hookView?'Hooks':'Lanes';
    $('#overhead-height').innerHTML=options([...(selectedSection?[['piece',detail]]:[]),['all','All heights'],...values.map(([h])=>[h,h+' m'])],selectedSection?'piece':height);
    $('#overhead-height').disabled=!!selectedSection;
  }
  function filter(){
    const allowed=p=>onActiveFloor(p.y)&&(height==='all'||Math.abs(p.y-Number(height))<=.08);
    models=allModels.flatMap(s=>{const visible=p=>s.id===selectedSection||allowed(p),holders=s.holders.filter(visible),segments=s.segments.filter(([a,b])=>visible(a)&&visible(b)).map(pair=>pair.map(point));if(!holders.length)return [];const points=holders.map(point);return [{...s,points,segments,box:bounds(points)}];});
    sectionRows=new Map(models.map(s=>[s.id,s]));
    const visibleRacks=world.racks.filter(r=>onActiveFloor(r.position.y)),visibleExt=world.devices.filter(d=>!d.rackId&&onActiveFloor(d.position.y));
    const points=[...models.flatMap(s=>s.points),...visibleRacks.map(r=>point(r.position)),...visibleExt.map(d=>point(d.position))];home=points.length?bounds(points):visibleRacks.length?bounds(visibleRacks.map(r=>point(r.position))):world.racks.length?bounds(world.racks.map(r=>point(r.position))):{x:0,y:0,w:100,h:100};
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
  function detailedLanes(){return hookView?[]:CableFlowMapGeometry.lanes(world,selectedSection);}
  function hookMarkup(){
    if(!hookView||!selectedSection)return '';
    const {items,banks,pairs}=CableFlowHooks.layout(world,selectedSection);
    const line=([p,q])=>'M'+point(p).x+' '+point(p).y+'L'+point(q).x+' '+point(q).y;
    const runs=banks.map(row=>line([row[0].position,row.at(-1).position])).join(' ');
    const links=pairs.length?'<path class="hook-pairs" d="'+pairs.map(line).join(' ')+'"/>':'';
    return '<g class="hook-detail">'+links+'<path class="hook-bar" d="'+runs+'"/>'+
      Array.from(items.values(),h=>{
        const {x,y}=point(h.position),rule=CableFlowHooks.rule(h,state.rules);
        const style=rule&&!rule.media.length?'closed':state.rules?.[h.id]?'custom':'';
        return '<g transform="translate('+x+' '+y+')" class="physical-hook '+style+'" data-physical-hook="'+esc(h.id)+
          '" role="button" tabindex="0" aria-label="Select '+h.name+'" aria-pressed="'+(selectedLane===h.id)+'">'+
          '<circle/><text text-anchor="middle" dominant-baseline="central">'+h.label+'</text></g>';
      }).join('')+'</g>';
  }
  function scaleHooks(){
    const detail=svg.querySelector('.hook-detail');
    if(!detail)return;
    const {banks}=CableFlowHooks.layout(world,selectedSection);
    let spacing=Infinity;
    for(const row of banks)for(let i=1;i<row.length;i++){
      const p=point(row[i-1].position),q=point(row[i].position);
      spacing=Math.min(spacing,Math.hypot(p.x-q.x,p.y-q.y)*camera.s);
    }
    const radius=Math.min(16,Math.max(3,spacing*.44));
    const compact=radius<(banks.length>1?12:9);
    detail.classList.toggle('compact',compact);
    for(const circle of detail.querySelectorAll('circle'))circle.setAttribute('r',radius/camera.s);
    const labels=detail.querySelectorAll('text');
    let n=0;
    for(const bank of banks){
      const a=point(bank[0].position),b=point(bank.at(-1).position);
      const vertical=Math.abs(a.x-b.x)<Math.abs(a.y-b.y);
      const stride=spacing<10?Math.ceil(28/spacing):1;
      bank.forEach((hook,i)=>{
        const label=labels[n++],side=i%2===0?-1:1;
        label.style.fontSize=(compact?11:Math.min(radius*.86,12))/camera.s+'px';
        label.style.visibility=compact&&i%stride!==0&&hook.id!==selectedLane?'hidden':'';
        label.setAttribute('x',vertical&&compact?side*22/camera.s:0);
        label.setAttribute('y',!vertical&&compact?side*19/camera.s:0);
      });
    }
  }
  function focusHook(hook){
    const p=point(hook.position),x=p.x*camera.s+camera.x,y=p.y*camera.s+camera.y;
    if(svg.querySelector('.hook-detail.compact')||x<20||y<20||x>size.w-20||y>size.h-20){
      camera.s=Math.max(camera.s,32);camera.x=size.w/2-p.x*camera.s;camera.y=size.h/2-p.y*camera.s;draw();
    }
  }
  function render(){
    if(!world)return;const changed=prepare();filter();updateFloors();updateHeights();
    const ui=window.CableFlowWorkspace?.selection()||{entities:[]},source=ports().get(ui.a)?.deviceId,destination=ports().get(ui.b)?.deviceId;
    const rackMarkup=ui.entities.filter(r=>onActiveFloor(r.position.y)).map(r=>{
      const p=point(r.position),dev=world.devices.filter(d=>d.rackId===r.id||'@'+d.id===r.id),match=!ui.search||(r.name+' '+dev.map(d=>d.name+' '+d.model).join(' ')).toLowerCase().includes(ui.search);
      const from=r.id===ui.reference||dev.some(d=>d.id===source),to=r.id===ui.target||dev.some(d=>d.id===destination);
      return `<g class="map-rack ${from?'source':''} ${to?'target':''} ${!selectedSection&&r.id===ui.selectedRack?'inspected':''} ${r.external?'external':''} ${match?'':'dim'}" data-canvas-rack="${esc(r.id)}" role="button" tabindex="0" aria-label="Select ${esc(r.name)}"><rect x="${p.x-7}" y="${p.y-9}" width="14" height="18" rx="1"/><text x="${p.x}" y="${p.y+1}">${esc(r.name.length>9?r.name.slice(0,8)+'…':r.name)}</text><title>${esc(r.name)} · ${dev.length} devices</title></g>`;
    }).join('');
    const pp=ports(),hh=new Map(world.holders.map(h=>[h.id,h]));
    const wires=draft.length?draft.map(draftWire):state.plan?.wires||[];
    const wireMarkup=wires.map(w=>{const a=pp.get(w.a),b=pp.get(w.b);if(!a||!b)return '';if(!onActiveFloor(a.position.y)&&!onActiveFloor(b.position.y))return '';const path=[a.position,...(w.holders||w.via||[]).map(id=>hh.get(id)?.position).filter(Boolean),b.position].map(point);return `<path class="map-planned-wire ${draft.length?'draft':''}" stroke="${esc(/^#[0-9a-f]{6}$/i.test(w.color)?w.color:'#8ab9f2')}" d="${path.map((p,i)=>`${i?'L':'M'}${p.x} ${p.y}`).join(' ')}"/>`;}).join('');
    const pieceMarkup=models.filter(piece=>!hookView||piece.id!==selectedSection).map(piece=>{const match=!ui.search||(piece.name+' '+piece.position.x.toFixed(2)+' '+piece.position.z.toFixed(2)).toLowerCase().includes(ui.search),d=paths(piece);return `<g class="physical-overhead ${piece.id===selectedSection?'selected':''} ${match?'':'dim'}" data-physical-section="${esc(piece.id)}" role="button" tabindex="0" aria-label="Inspect overhead ${esc(piece.name)}"><path class="overhead-hit" d="${d}"/><path class="overhead-spine" d="${d}"/><title>${esc(piece.name)}</title></g>`;}).join('');
    svg.innerHTML=`<g class="overhead-world">${pieceMarkup}${wireMarkup}${rackMarkup}<g class="overhead-lanes">${detailedLanes().map(l=>{
      const d=lanePath(l),rule=state.rules?.[l.id]||state.rules?.[l.sectionId],colors=CableFlowMapGeometry.colors(rule,state.presets||[],[...observedColors.get(l.id)||[]]),strokes=colors.length?colors:['#8AB9F2'];
      return `<g class="physical-lane ${l.id===selectedLane?'selected':''}" data-physical-lane="${esc(l.id)}" role="button" tabindex="0" aria-label="Select ${esc(l.name)}"><path class="lane-hit" d="${d}"/>${strokes.map((color,i)=>`<path class="lane-line" data-lane-color="${color}" ${strokes.length>1?`stroke-dasharray="8 ${8*(strokes.length-1)}" stroke-dashoffset="${-i*8}"`:''} d="${d}"/>`).join('')}<text x="${point(l.points.at(-1)).x}" y="${point(l.points.at(-1)).y}" dy="-0.8em">${esc(l.name.replace('Lane ',''))}</text><title>${esc(l.name)}${colors.length?' · '+colors.join(' / '):''}</title></g>`;
    }).join('')}</g>${hookMarkup()}</g>`;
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
    scaleHooks();
    const laneGroup=svg.querySelector('.overhead-lanes');if(laneGroup)laneGroup.style.display=selectedSection?'':'none';
  }
  function frame(box,max=8,pad=20,min=30){const w=Math.max(min,box.w)+pad*2,h=Math.max(min,box.h)+pad*2;camera.s=Math.max(.15,Math.min(max,(size.w-30)/w,(size.h-30)/h));camera.x=size.w/2-(box.x+box.w/2)*camera.s;camera.y=size.h/2-(box.y+box.h/2)*camera.s;draw();}
  function fit(){if(selectedSection)focus(selectedSection);else if(home)frame(home);}
  function zoom(factor,x=size.w/2,y=size.h/2){const next=Math.max(.15,Math.min(40,camera.s*factor)),r=next/camera.s;camera.x=x-(x-camera.x)*r;camera.y=y-(y-camera.y)*r;camera.s=next;draw();}
  function focus(id){
    if(!returnCamera)returnCamera={...camera,height,floor};prepare();let model=sectionRows.get(id);
    if(!model){const original=allModels.find(s=>s.id===id);if(!original?.holders.length)return;if(floorList.length>1&&!onActiveFloor(original.holders[0].y)){floor=CableFlowMapGeometry.floorForY(floorList,original.holders[0].y)?.id||'all';computeHeights(false);updateFloors();}const bins=new Map();for(const p of original.holders){const h=(Math.round(p.y*10)/10).toFixed(1);bins.set(h,(bins.get(h)||0)+1);}height=[...bins].sort((a,b)=>b[1]-a[1])[0][0];updateHeights();render();model=sectionRows.get(id);}
    if(model&&hookView){
      const hooks=[...CableFlowHooks.layout(world,id).items.values()];
      if(hooks.length){frame(bounds(hooks.map(h=>point(h.position))),40,2,1);return;}
    }
    if(model)frame(model.box,32,8,1);
  }
  function clear(restore=true){const saved=returnCamera;returnCamera=null;hookView=false;selectedSection='';selectedLane='';hovered='';tip.hidden=true;$('#section-title').textContent='Select an overhead piece';$('#section-editor').replaceChildren();window.CableFlowWorkspace?.showOverhead(false);if(restore&&saved){floor=saved.floor??floor;computeHeights(false);height=saved.height;updateFloors();updateHeights();}render();if(restore){if(saved){camera={x:saved.x,y:saved.y,s:saved.s};draw();}else fit();}}
  function nearest(x,y){
    return CableFlowMapGeometry.hit(models,{x:(x-camera.x)/camera.s,y:(y-camera.y)/camera.s},7/camera.s,s=>CableFlowMapGeometry.spine(s.box));
  }
  function nearestLane(x,y){
    return CableFlowMapGeometry.hit(detailedLanes(),{x:(x-camera.x)/camera.s,y:(y-camera.y)/camera.s},7/camera.s,CableFlowMapGeometry.lanePoints);
  }
  svg.addEventListener('pointerdown',e=>{if(e.button!==0)return;drag={x:e.clientX,y:e.clientY,camera:{...camera},moved:false,hook:e.target.closest('[data-physical-hook]')?.dataset.physicalHook,lane:e.target.closest('[data-physical-lane]')?.dataset.physicalLane,rack:e.target.closest('[data-canvas-rack]')?.dataset.canvasRack};tip.hidden=true;svg.setPointerCapture(e.pointerId);});
  svg.addEventListener('pointermove',e=>{
    const r=svg.getBoundingClientRect();if(drag){const dx=e.clientX-drag.x,dy=e.clientY-drag.y;if(Math.hypot(dx,dy)>4)drag.moved=true;if(drag.moved){camera={...drag.camera,x:drag.camera.x+dx,y:drag.camera.y+dy};draw();}return;}
    const hook=e.target.closest('[data-physical-hook]')?.dataset.physicalHook;
    const lane=hook?CableFlowHooks.get(world,hook):nearestLane(e.clientX-r.left,e.clientY-r.top),row=lane||nearest(e.clientX-r.left,e.clientY-r.top),id=lane?.sectionId||row?.id||'';if(hovered!==id){hovered=id;draw();}tip.hidden=!row;
    if(row){const rule=CableFlowHooks.rule(row,state.rules);tip.textContent=row.name+' · '+(rule?rule.media.join(' / ')||'Blocked':'All cable media')+(lane?' · '+(rule?[rule.customer?'Customer':'',rule.internal?'Non-customer':''].filter(Boolean).join(' / '):'All cables'):'')+(rule?.role&&rule.role!=='Any'?' · '+rule.role:'');tip.style.left=Math.max(8,Math.min(panel.clientWidth-300,e.clientX-panel.getBoundingClientRect().left+14))+'px';tip.style.top=Math.max(8,e.clientY-panel.getBoundingClientRect().top-50)+'px';}
  });
  svg.addEventListener('pointerleave',()=>{hovered='';tip.hidden=true;draw();});
  svg.addEventListener('pointerup',e=>{const before=drag;drag=null;if(svg.hasPointerCapture(e.pointerId))svg.releasePointerCapture(e.pointerId);if(before&&!before.moved){if(before.hook){selectHook(before.hook);return;}if(before.lane){selectLane(before.lane);return;}const r=svg.getBoundingClientRect(),lane=nearestLane(e.clientX-r.left,e.clientY-r.top);if(lane){selectLane(lane.id);return;}if(before.rack&&!selectedSection){window.CableFlowWorkspace?.pickRack(before.rack);return;}const row=nearest(e.clientX-r.left,e.clientY-r.top);if(row){selectSection(row.id);focus(row.id);}}});
  svg.addEventListener('pointercancel',()=>drag=null);
  svg.addEventListener('wheel',e=>{e.preventDefault();const r=svg.getBoundingClientRect();zoom(Math.exp(Math.max(-.4,Math.min(.4,-e.deltaY/500))),e.clientX-r.left,e.clientY-r.top);},{passive:false});
  svg.addEventListener('keydown',e=>{const hook=e.target.closest('[data-physical-hook]')?.dataset.physicalHook;if(hook&&(e.key==='Enter'||e.key===' ')){e.preventDefault();selectHook(hook);svg.querySelector('.physical-hook[aria-pressed=true]')?.focus({preventScroll:true});return;}const rack=e.target.closest('[data-canvas-rack]')?.dataset.canvasRack;if(rack&&(e.key==='Enter'||e.key===' ')){e.preventDefault();window.CableFlowWorkspace?.pickRack(rack);return;}const lane=e.target.closest('[data-physical-lane]')?.dataset.physicalLane;if(lane&&(e.key==='Enter'||e.key===' ')){e.preventDefault();selectLane(lane);return;}const id=e.target.closest('[data-physical-section]')?.dataset.physicalSection;if(id&&(e.key==='Enter'||e.key===' ')){e.preventDefault();selectSection(id);focus(id);return;}if(e.target!==svg)return;if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(e.key)){e.preventDefault();camera.x+=e.key==='ArrowLeft'?60:e.key==='ArrowRight'?-60:0;camera.y+=e.key==='ArrowUp'?60:e.key==='ArrowDown'?-60:0;draw();}else if(['+','=','-','Home','0'].includes(e.key)){e.preventDefault();if(e.key==='Home'||e.key==='0')fit();else zoom(e.key==='-'?.8:1.25);}});
  document.addEventListener('click',e=>{const b=e.target.closest('button[data-section]');if(b)focus(b.dataset.section);if(e.target.closest('[data-map-fit="overhead-map"]'))fit();});
  $('#overhead-floor').addEventListener('change',e=>{floor=e.target.value;computeHeights(true);updateHeights();render();fit();});
  $('#overhead-height').addEventListener('change',e=>{height=e.target.value;render();fit();});$('#overhead-zoom-in').addEventListener('click',()=>zoom(1.25));$('#overhead-zoom-out').addEventListener('click',()=>zoom(.8));
  new ResizeObserver(()=>{const r=svg.getBoundingClientRect();if(!r.width||!r.height||r.width===size.w&&r.height===size.h)return;size={w:r.width,h:r.height};svg.setAttribute('viewBox',`0 0 ${size.w} ${size.h}`);if(selectedSection)focus(selectedSection);else fit();}).observe(svg);
  document.addEventListener('keydown',e=>{if(e.key==='Escape'&&view==='wiring'&&selectedSection&&!document.querySelector('dialog[open]')){e.preventDefault();e.stopPropagation();clear();svg.focus({preventScroll:true});}});
  window.CableFlowOverhead={render,focus,focusHook,clear,fit,zoom};if(world)render();
})();
