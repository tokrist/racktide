const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const geometry=vm.runInNewContext(fs.readFileSync(require('node:path').join(__dirname,'../Planner/Web/overhead-map.js'),'utf8')+';CableFlowMapGeometry');
const lanes=Array.from({length:13},(_,i)=>({id:'lane-'+(i+1),sectionId:'tray',name:'Lane '+(i+1),points:[{x:0,y:i===0||i===12?3.18:3.35,z:i*.08},{x:3,y:i===0||i===12?3.18:3.35,z:i*.08}]}));

const hooks=vm.runInNewContext(fs.readFileSync(require('node:path').join(__dirname,'../Planner/Web/overhead-map.js'),'utf8')+';CableFlowHooks');

test('Panel numbers follow physical order, retain lane inheritance and ignore other pieces',()=>{
  const keys=['p1','p2','p3','p4','p5','p6'];
  const w={hooks:{panels:{panel:keys}},lanes:[{id:'row',holders:keys}],
    holders:keys.map((id,i)=>({id,sectionId:'bar',position:{x:-i/10,y:3.1,z:0},localPosition:{x:0,y:0,z:i/10}})).reverse()};
  const bar=hooks.layout(w,'bar');
  assert.equal(bar.items.size,6);
  assert.equal(bar.items.get('p6').label,'1');
  assert.equal(bar.items.get('p1').label,'6');
  assert.equal(hooks.layout(w,'elsewhere').items.size,0);
  const rules={bar:'piece',row:'lane',p1:'point'};
  assert.equal(hooks.rule(hooks.get(w,'p1'),rules),'point');
  assert.equal(hooks.rule(hooks.get(w,'p2'),rules),'lane');
  delete rules.p1;delete rules.row;
  assert.equal(hooks.rule(hooks.get(w,'p1'),rules),'piece');
  assert.deepEqual([...hooks.candidates(w,{id:'panel'})],keys);
});

test('Rack hooks pair across a real gap only and exclude rack-side guides',()=>{
  const holder=(id,x,z)=>({id,sectionId:'tray',connector:true,position:{x,y:3.18,z}});
  const crossings=[1,3,4].map(n=>({id:'crossing:'+n,a:'a'+n,b:'b'+n}));
  const w={hooks:{crossings,racks:{rack:[{frame:'a1',guide:'side'}]}},holders:[holder('a1',0,0),holder('b1',0,.8),
    holder('a2',.2,0),holder('b2',.25,.8),holder('a3',.9,0),holder('b3',.9,.8),holder('a4',2,0),holder('b4',2,.8),
    {...holder('side',0,0),rackId:'rack'}]};
  const tray=hooks.layout(w,'tray');
  assert.equal(tray.pairs.length,3);
  assert.equal(tray.items.get('b3').label,'B3');
  assert.equal(hooks.get(w,'side'),undefined);
  assert.deepEqual([...hooks.candidates(w,{rackId:'rack'})],['a1']);
  assert.equal(hooks.crossing(w,'crossing:3').label,'A3 ↔ B3');
  assert.equal(hooks.crossing(w,'a3'),undefined);
  assert.equal(tray.byId.get('a3'),tray.byId.get('b3'));
  assert.equal(hooks.layout({...w,hooks:{crossings:[]}},'tray').pairs.length,0);
});

test('Crossing status intersects both hook rules, inherited rules and the selected cable',()=>{
  const pair={id:'ab',a:{id:'a',label:'A1',sectionId:'tray'},b:{id:'b',label:'B1',sectionId:'tray'}};
  const status=(rules,filter={},regulated=false)=>hooks.availability(pair,rules,regulated,filter).state;
  const all={media:['UTP','Fibre','QFibre'],customer:true,internal:true,role:'Any'};
  const rules={tray:{...all,media:['Fibre']},ab:{...all,role:'Primary',customer:false}};
  assert.equal(hooks.policyLabel(rules.ab),'UTP / Fibre / QFibre · Non-customer · Primary');
  assert.equal(hooks.policyLabel({...all,internal:false,role:'Backup',media:['UTP']}),'UTP · Customer · Backup');
  assert.equal(hooks.policyLabel({...all,media:[]}),'Blocked');
  assert.equal(status({}),'open');
  assert.equal(status(rules),'limited');
  assert.equal(status(rules,{media:'Fibre',role:'Primary',category:'internal'}),'open');
  for(const filter of [{role:'Backup'},{role:'Any'},{media:'UTP'},{category:'customer'}])
    assert.equal(status(rules,filter),'blocked');
  assert.equal(status({...rules,a:{...all,role:'Backup'}}),'blocked');
  assert.equal(status({...rules,b:{...all,media:[]}}),'blocked');
  assert.equal(status({ab:all},{},true),'lanes');
});

test('Opposing racks and a shared drop stay attached to the right bank after rotation',()=>{
  for(const vertical of [false,true]){
    const pos=(x,z)=>vertical?{x:z,y:3.18,z:-x}:{x,y:3.18,z};
    const racks=['L1','L2','R1'].map((id,i)=>({id,name:id,position:pos([-.4,.4,0][i],i===2?.8:-.8)}));
    const holders=['a','b'].flatMap(bank=>[-.2,0,.2].map((x,i)=>({id:bank+i,sectionId:'t',connector:true,
      position:pos(x,bank==='a'?-.4:.4)})));
    const layout=hooks.layout({racks,holders:holders.reverse(),hooks:{
      racks:{L1:[{frame:'a0'},{frame:'a1'}],L2:[{frame:'a1'}],R1:[{frame:'b1'}]},
      crossings:[{id:'ab',a:'b1',b:'a1'}]}},'t');
    assert.deepEqual([...layout.byId.get('a1').racks].map(r=>r.id).sort(),['L1','L2','R1']);
    const bands=hooks.rackBands(layout);
    assert.equal(bands.length,3);
    assert.ok(bands.every(b=>b.vertical===vertical&&b.midpoint===0));
    const first=bands.find(b=>b.rack.id==='L1');
    assert.equal(first.shell.x+first.shell.w/2,-8);
    assert.equal(first.shell.y+first.shell.h/2,vertical? -16:16);
    const [a,b]=first.corners;
    assert.equal(b.x-a.x,vertical?20:16);
    assert.equal(b.y-a.y,vertical?16:20);
    assert.equal(bands.find(b=>b.rack.id==='L1').right,bands.find(b=>b.rack.id==='L2').left);
  }
});

test('Rack silhouettes follow rotated physical guides independently of hook spacing',()=>{
  const rack={id:'R',yaw:90,position:{x:1,y:0,z:2}};
  const w={racks:[rack],holders:[{rackId:'R',position:{x:1.4,y:3,z:2.33}},
    {rackId:'other',position:{x:1.5,y:3,z:3.88}}]};
  const f=hooks.footprint(w,rack);
  assert.ok(Math.abs(f.width-.8)<1e-6&&Math.abs(f.depth-1)<1e-6);
});

test('inspection retains all exported clip lanes and excludes other pieces',()=>{
  const found=geometry.lanes({lanes:[...lanes,{...lanes[0],id:'other',sectionId:'other'}]},'tray');
  assert.equal(found.length,13);
  assert.equal(found[0].id,'lane-1');assert.equal(found.at(-1).id,'lane-13');
});
test('lane colors distinguish all four Fibre and QSFP roles using saved presets',()=>{
  const presets=[['Fibre','Primary','#00FF00'],['Fibre','Backup','#00C2FF'],['QFibre','Primary','#FF00D4'],['QFibre','Backup','#FFC300']].map(([medium,role,color])=>({medium,role,color}));
  for(const preset of presets){
    const result=geometry.colors({media:[preset.medium],role:preset.role},presets,['#123456']);
    assert.deepEqual(Array.from(result),[preset.color]);
  }
  assert.deepEqual(Array.from(geometry.colors({media:['Fibre','QFibre'],role:'Primary'},presets,['#00ff00','#FF00D4'])),['#00FF00','#FF00D4']);
  assert.deepEqual(Array.from(geometry.colors({media:['Fibre'],role:'Primary'},[],[])),[]);
  assert.deepEqual(Array.from(geometry.colors(null,presets,['not-a-color','<script>','#00ff00'])),['#00FF00']);
});
test('shared lanes retain exact observed colors without coloring unused rows',()=>{
  const world={lanes:[{id:'one',holders:['h1','h2']},{id:'empty',holders:['h3']}],wires:[{holders:['h1','h2'],color:'#00ff00'},{holders:['h2'],color:'#00C2FF'}]};
  const observed=geometry.observedColors(world);
  assert.deepEqual(Array.from(observed.get('one')),['#00FF00','#00C2FF']);assert.equal(observed.has('empty'),false);
  assert.deepEqual(Array.from(geometry.colors({role:'Any'},[],Array.from(observed.get('one')))),['#00FF00','#00C2FF']);
});
test('first and last lane are hit at their line and endpoints at every zoom',()=>{
  for(const zoom of [.5,1,8,32])for(const lane of [lanes[0],lanes[12]]){
    const [a,b]=geometry.lanePoints(lane);
    for(const p of [a,b,{x:(a.x+b.x)/2,y:a.y}])assert.equal(geometry.hit(lanes,p,7/zoom,geometry.lanePoints)?.id,lane.id);
  }
});
test('nearby parallel lines select the closest lane',()=>{
  const p=geometry.project({x:1,y:3.35,z:5*.08+.01});
  assert.equal(geometry.hit(lanes,p,7,geometry.lanePoints)?.id,'lane-6');
});
test('a vertical or single-anchor lane has the same visible and hittable segment',()=>{
  for(const points of [[{x:4,y:3,z:2}],[{x:4,y:3,z:2},{x:4,y:4,z:2}]]){
    const lane={id:'vertical',points},[a,b]=geometry.lanePoints(lane);
    assert(b.x>a.x);assert.equal(a.y,b.y);
    assert.equal(geometry.hit([lane],a,.01,geometry.lanePoints)?.id,lane.id);
    assert.equal(geometry.hit([lane],b,.01,geometry.lanePoints)?.id,lane.id);
  }
});
test('overview hits the drawn centreline instead of the full tray rectangle',()=>{
  const tray={id:'tray',box:{x:0,y:0,w:100,h:40}},points=s=>geometry.spine(s.box);
  assert.equal(geometry.hit([tray],{x:50,y:20},7,points)?.id,'tray');
  assert.equal(geometry.hit([tray],{x:50,y:1},7,points),null);
});
test('overview spine follows the long axis and remains hittable when projected to a point',()=>{
  for(const box of [{x:2,y:4,w:100,h:5},{x:2,y:4,w:5,h:100},{x:2,y:4,w:0,h:0}]){
    const [a,b]=geometry.spine(box);assert(Math.hypot(a.x-b.x,a.y-b.y)>0);
    const piece={id:'piece',box};assert.equal(geometry.hit([piece],{x:(a.x+b.x)/2,y:(a.y+b.y)/2},1,s=>geometry.spine(s.box))?.id,'piece');
  }
});
test('multi-floor detection separates stacked floors and their overhead heights',()=>{
  const single={racks:[{id:'r1',position:{x:16,y:1,z:-14}}],holders:[{id:'h1',rackId:null,position:{x:16,y:3.4,z:-14}}],devices:[{id:'c1',rackId:null,position:{x:0,y:2.2,z:-18}}]};
  assert.equal(geometry.floors(single).length,1);
  assert.equal(geometry.onFloor(geometry.floors(single),'f1',3.4),true);

  const two={
    racks:[{id:'r1',position:{x:16.25,y:1.0,z:-14.52}},{id:'r2',position:{x:16.25,y:6.0,z:-14.52}}],
    holders:[{id:'h1',rackId:null,position:{x:16,y:3.4,z:-14}},{id:'h2',rackId:null,position:{x:16,y:8.4,z:-14}}],
    devices:[{id:'c1',rackId:null,position:{x:0,y:2.2,z:-18}}]
  };
  const fls=geometry.floors(two);
  assert.equal(fls.length,2);
  assert.equal(fls[0].id,'f1');assert.equal(fls[1].id,'f2');
  assert.equal(geometry.onFloor(fls,'f1',1.0),true);
  assert.equal(geometry.onFloor(fls,'f1',2.2),true);
  assert.equal(geometry.onFloor(fls,'f1',3.4),true);
  assert.equal(geometry.onFloor(fls,'f1',6.0),false);
  assert.equal(geometry.onFloor(fls,'f1',8.4),false);
  assert.equal(geometry.onFloor(fls,'f2',6.0),true);
  assert.equal(geometry.onFloor(fls,'f2',8.4),true);
  assert.equal(geometry.onFloor(fls,'f2',1.0),false);
  assert.equal(geometry.onFloor(fls,'f2',2.2),false);
  assert.equal(geometry.onFloor(fls,'all',1.0),true);
  assert.equal(geometry.onFloor(fls,'all',8.4),true);
  assert.equal(geometry.floorForY(fls,8.4).id,'f2');
  assert.equal(geometry.floorForY(fls,3.4).id,'f1');
});
test('overhead trays on an empty second floor still create a second floor entry',()=>{
  const emptyUpper={
    racks:[{id:'r1',position:{x:16,y:1.0,z:-14}}],
    holders:[{id:'h1',rackId:null,position:{x:16,y:3.4,z:-14}},{id:'h2',rackId:null,position:{x:16,y:8.4,z:-14}}]
  };
  const fls=geometry.floors(emptyUpper);
  assert.equal(fls.length,2);
  assert.equal(geometry.onFloor(fls,'f2',8.4),true);
  assert.equal(geometry.onFloor(fls,'f2',3.4),false);
});
test('a vertical riser cannot average two ceilings into a phantom floor',()=>{
  const point=(id,y,sectionId)=>({id,rackId:null,sectionId,position:{x:0,y,z:0}});
  const holders=[point('lower',3.4,'lower'),point('upper',8.4,'upper'),
    ...Array.from({length:9},(_,i)=>point('riser-'+i,3.9+i*.5,'riser'))];
  const racks=[{id:'lower-rack',position:{x:0,y:1,z:0}}];
  for(const world of [
    {racks,holders:holders.map(({sectionId,...h})=>h)},
    {racks,holders,sections:['lower','upper','riser'].map(id=>({id,overhead:true}))},
    {racks,holders:holders.map(h=>h.sectionId==='riser'?{...h,connector:true}:h)}
  ]){
    const floors=geometry.floors(world);
    assert.equal(floors.length,2);
    assert.equal(geometry.floorForY(floors,3.4).id,'f1');
    assert.equal(geometry.floorForY(floors,8.4).id,'f2');
  }
});
