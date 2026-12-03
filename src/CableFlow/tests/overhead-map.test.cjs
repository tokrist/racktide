const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const geometry=vm.runInNewContext(fs.readFileSync(require('node:path').join(__dirname,'../Planner/Web/overhead-map.js'),'utf8')+';CableFlowMapGeometry');
const lanes=Array.from({length:13},(_,i)=>({id:'lane-'+(i+1),sectionId:'tray',name:'Lane '+(i+1),points:[{x:0,y:i===0||i===12?3.18:3.35,z:i*.08},{x:3,y:i===0||i===12?3.18:3.35,z:i*.08}]}));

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
