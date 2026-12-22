import test from 'node:test';
import assert from 'node:assert/strict';
import {duration,rate,allows,moveVlan,topology,assigned,floorLayout,rackFloors,rackFloor,mountFloorPlan,compatibleSnapshotVersion,canReuseSnapshot,lifeState,powerState,supportsPower,isSanDevice,allocationRoute,routeLayout,physicalRouteLayout,currentCustomerRoute,duplicateAddresses,routeVlanLabel} from '../Web/ui.js';
import {edgeCurve,gridCable,cableRate,bundleRate,mediumLabel,placeCableLabels,routeOrthogonalCable,placeCableTooltip} from '../Web/topology.js';
import {denseTopology} from './topology-fixtures.js';
import {portPanelLayout} from '../Web/ui.js';

test('switch face preserves socket banks, vertical pairs and native addresses',()=>{
  const ports=[.17,.15,.07,-.15].flatMap((x,i)=>[.008,-.008].map((y,j)=>({
    port:i*2+j,socket:{x,y,z:.35,kind:i===3?'SFP':'RJ45'}
  }))).reverse();
  const {sockets,unplaced}=portPanelLayout(ports);
  assert.equal(unplaced.length,0);
  const at=n=>sockets.find(s=>s.port.port===n);
  assert.equal(at(0).x,at(1).x);
  assert.ok(at(0).y<at(1).y);
  assert.ok(at(4).x-at(2).x>at(2).x-at(0).x);
  assert.ok(at(6).x>at(4).x);
  assert.equal(at(6).port.socket.kind,'SFP');
  const opposite=ports.map(p=>({...p,socket:{...p.socket,x:-p.socket.x,z:-.35}}));
  assert.deepEqual(portPanelLayout(opposite).sockets.map(s=>s.x),sockets.map(s=>s.x));
});

test('modded panels keep uneven and staggered rows individually selectable',()=>{
  const ports=Array.from({length:60},(_,i)=>({port:i,socket:{
    x:i<48 ? .218-Math.floor(i/2)*.0135 : -.109-Math.floor((i-48)/2)*.0205,
    y:(i%2?-1:1)*(i<48 ? .006 : .005),z:.35
  }}));
  const {sockets,columns,rows}=portPanelLayout(ports);
  assert.equal(sockets.length,60);
  for(const a of sockets){
    assert.ok(a.x>=0&&a.x+1<=columns&&a.y>=0&&a.y+1<=rows);
    for(const b of sockets)if(a!==b)assert.ok(Math.max(Math.abs(a.x-b.x),Math.abs(a.y-b.y))>=.9999);
  }
});

test('unavailable or coincident anchors stay separate from the physical positions',()=>{
  const at=(port,x)=>({port,socket:{x,y:0,z:.2}});
  const ports=[at(0,.1),at(1,.1),{port:2},at(3,NaN),at(4,-.08)];
  const panel=portPanelLayout(ports);
  assert.deepEqual(panel.unplaced.map(p=>p.port),[0,1,2,3]);
  assert.deepEqual(panel.sockets,[{port:ports[4],x:0,y:0}]);
  assert.deepEqual(portPanelLayout([{port:5}]).unplaced,[{port:5}]);
});
import {sameTopology,topologyOverview,compactTopology} from '../Web/layout.js';
test('rack overview preserves physical cable IDs, offline servers and explicit expansion',()=>{
  const {devices,links}=denseTopology(31,20);
  const view=topologyOverview(devices,links),summaries=view.devices.filter(d=>d.isRackSummary);
  assert.equal(summaries.length,20);
  assert.deepEqual(view.links.map(l=>l.id),links.map(l=>l.id));
  for(const l of view.links){const original=links.find(x=>x.id===l.id);assert.equal(l.physicalSource,original.source);assert.equal(l.physicalTarget,original.target);}
  const summary=summaries[0],expanded=topologyOverview(devices,links,{expandedRacks:new Set([String(summary.rackId)])});
  for(const id of summary.deviceIds)assert(expanded.devices.some(d=>d.id===id));
  assert.equal(expanded.devices.some(d=>d.id===summary.id),false);
  const offline=devices.find(d=>d.kind==='server'&&d.status==='off');
  assert(summaries.some(s=>s.deviceIds.includes(offline.id)));
  assert.deepEqual(topologyOverview(devices,links,{mode:'devices'}),{devices,links});
});
test('compact rack overview wraps large networks without overlapping equipment or foreign racks',()=>{
  const overlap=(a,b)=>a.x+a.w>b.x+.01&&b.x+b.w>a.x+.01&&a.y+a.h>b.y+.01&&b.y+b.h>a.y+.01;
  for(let seed=1;seed<=12;seed++){
    const raw=denseTopology(seed,24),view=topologyOverview(raw.devices,raw.links),graph=compactTopology(topology(view.devices,view.links));
    assert(graph.width<2000);assert(new Set(graph.rackGroups.map(g=>g.y)).size>1);
    for(let i=0;i<graph.nodes.length;i++)for(const other of graph.nodes.slice(i+1))assert(!overlap(graph.nodes[i],other),`node collision ${seed}: ${graph.nodes[i].id}/${other.id}`);
    for(let i=0;i<graph.rackGroups.length;i++)for(const other of graph.rackGroups.slice(i+1))assert(!overlap(graph.rackGroups[i],other));
    for(const n of graph.nodes)for(const g of graph.rackGroups)if(![...g.members,...g.access].includes(n.id))assert(!overlap(n,g),`foreign rack collision ${seed}: ${n.id}/${g.id}`);
    assert.deepEqual(graph.edges.flatMap(e=>e.links.map(l=>l.id)).sort((a,b)=>a-b),raw.links.map(l=>l.id).sort((a,b)=>a-b));
  }
});
test('SAN 1.2 releases retain the existing snapshot contract',()=>{for(const v of ['0.2.0','0.2.1','0.2.99','0.3.0','1.2.0','1.2.1','1.2.99'])assert.equal(compatibleSnapshotVersion(v),true);for(const v of ['0.1.9','0.4.0','1.1.0','1.3.0','2.0.0',null,'0.2.invalid','1.2.invalid'])assert.equal(compatibleSnapshotVersion(v),false);});
test('polls reuse only the loaded snapshot from the same instance and settings',()=>{
  const session={instance:'one',snapshotVersion:3,consoleKey:'F7',cablingAvailable:true};
  assert.ok(canReuseSnapshot(session,{...session},3));
  assert.ok(!canReuseSnapshot(null,session,3));
  assert.ok(!canReuseSnapshot(session,session,2));
  for(const change of [{instance:'two'},{snapshotVersion:4},{snapshotVersion:undefined},{consoleKey:'F8'},{cablingAvailable:false}]){
    assert.ok(!canReuseSnapshot(session,{...session,...change},3));
  }
});

test('floor-plan drag coalesces fast pointer events and cancels pending paint on teardown',()=>{
  const saved={requestAnimationFrame:globalThis.requestAnimationFrame,cancelAnimationFrame:globalThis.cancelAnimationFrame,ResizeObserver:globalThis.ResizeObserver};
  const frames=new Map(),handlers=new Map();let sequence=0,writes=0,transform='',captured=false;
  globalThis.requestAnimationFrame=fn=>{frames.set(++sequence,fn);return sequence;};globalThis.cancelAnimationFrame=id=>frames.delete(id);
  globalThis.ResizeObserver=class{observe(){}disconnect(){}};
  const world={setAttribute(name,value){if(name==='transform'){writes++;transform=value;}}};
  const svg={dataset:{width:'1600',height:'800'},querySelector:()=>world,getBoundingClientRect:()=>({width:800,height:400}),setAttribute(){},addEventListener:(name,fn)=>handlers.set(name,fn),closest:()=>null,setPointerCapture(){captured=true;},hasPointerCapture:()=>captured,releasePointerCapture(){captured=false;}};
  const root={querySelector:()=>svg,querySelectorAll:()=>[],classList:{add(){},remove(){}}};
  const flush=()=>{const pending=[...frames.values()];frames.clear();for(const fn of pending)fn();};
  try{
    const view=mountFloorPlan(root);flush();assert.equal(writes,1);
    handlers.get('pointerdown')({button:0,pointerId:1,clientX:0,clientY:0,target:svg});
    for(let i=1;i<=100;i++)handlers.get('pointermove')({pointerId:1,clientX:i,clientY:i/2,preventDefault(){}});
    assert.equal(view.interacting(),true);assert.equal(writes,1);assert.equal(frames.size,1);
    flush();assert.equal(writes,2);assert.equal(transform,'translate(100 50) scale(0.5)');
    handlers.get('pointerup')({pointerId:1});assert.equal(view.interacting(),false);
    handlers.get('wheel')({deltaY:10,clientX:0,clientY:0,preventDefault(){}});assert.equal(frames.size,1);
    view.destroy();assert.equal(frames.size,0);
  }finally{Object.assign(globalThis,saved);}
});

test('allocation route resolves customer names, parallel cable media and live power independently of the preview',()=>{
  const allocation={customerId:0,path:[{id:'Base_1',name:'Base_1',incomingVlan:238,outgoingVlan:238},{id:'r',name:'old router',incomingVlan:238,outgoingVlan:500},{id:'s',name:'Server',incomingVlan:500,outgoingVlan:500}]};
  const snapshot={customers:[{id:0,name:'Bermuda Triangle Backup'}],devices:[{id:'Base_1',kind:'customer',customerId:0,status:'unknown'},{id:'r',kind:'router',name:'Core router',status:'off'},{id:'s',kind:'server',name:'Server',status:'on'}],links:[{id:2,source:'r',target:'Base_1',media:'QFibre',speedGbps:400,currentGbps:.2},{id:1,source:'Base_1',target:'r',media:'QFibre',speedGbps:400,currentGbps:.3},{id:3,source:'r',target:'s',media:'UTP',speedGbps:10,currentGbps:1}]};
  const route=allocationRoute(allocation,snapshot);
  assert.equal(route.nodes[0].name,'Bermuda Triangle Backup');assert.equal(route.nodes[0].power.value,'external');
  assert.equal(route.nodes[1].name,'Core router');assert.equal(route.nodes[1].power.value,'off');assert.equal(route.nodes[1].outgoingVlan,500);
  assert.deepEqual(route.edges[0].links.map(l=>l.id),[1,2]);assert.equal(bundleRate(route.edges[0].links),'500 Mbps / 800 Gbps');
  assert.equal(route.edges[1].links[0].media,'UTP');
  snapshot.devices[1].status='on';snapshot.links[0].currentGbps=1;
  const refreshed=allocationRoute(allocation,snapshot);assert.equal(refreshed.nodes[1].power.value,'on');assert.equal(bundleRate(refreshed.edges[0].links),'1.3 Gbps / 800 Gbps');
  snapshot.links=[];assert.equal(allocationRoute(allocation,snapshot).edges[0].links.length,0);
});

test('power indicators distinguish unavailable, passive and broken devices without assuming power is on',()=>{
  assert.equal(powerState({status:'on'}).label,'On');assert.equal(powerState({status:'off'}).label,'Off');
  assert.equal(powerState({status:'broken'}).value,'broken');assert.equal(powerState({kind:'patchpanel'}).label,'Passive');
  assert.equal(powerState({kind:'router'}).value,'unknown');assert.equal(powerState({kind:'customer'}).value,'external');
  const sanBox={kind:'equipment',status:'on',details:['Disks: 12 / 12','Device ID: box-1']};
  assert.equal(isSanDevice(sanBox),true);assert.equal(supportsPower(sanBox),true);
  assert.equal(isSanDevice({kind:'equipment',details:[]}),false);assert.equal(supportsPower({kind:'equipment'}),false);
});

test('duplicate address warnings include powered-off servers and normalize IPv4 text',()=>{
  const devices=[{kind:'server',ip:'69.4.15.6',status:'on'},{kind:'server',ip:'069.004.015.006',status:'off'},{kind:'server',ip:'69.4.15.7'},{kind:'server',ip:'0.0.0.0'},{kind:'server',ip:'0.0.0.0'},{kind:'switch',ip:'69.4.15.7'}];
  assert.deepEqual([...duplicateAddresses(devices)],['69.4.15.6']);
});

test('allocation previews use fresh native power observations until a newer snapshot arrives',()=>{
  const allocation={path:[{id:'s',observedAt:200,status:'off',remainingSeconds:50,ratedSeconds:100}]},snapshot={capturedAt:100,devices:[{id:'s',kind:'server',name:'Server',status:'on',remainingSeconds:60,ratedSeconds:100}]};
  assert.equal(allocationRoute(allocation,snapshot).nodes[0].power.value,'off');assert.equal(allocationRoute(allocation,snapshot).nodes[0].remainingSeconds,50);
  snapshot.capturedAt=300;assert.equal(allocationRoute(allocation,snapshot).nodes[0].power.value,'on');assert.equal(allocationRoute(allocation,snapshot).nodes[0].remainingSeconds,60);
});

test('assigned server details show the live customer path without creating an allocation or forwarding through another server',()=>{
  const snapshot={devices:[{id:'c',kind:'customer',customerId:0},{id:'a',kind:'switch',status:'off'},{id:'b',kind:'switch',status:'on'},{id:'bridge',kind:'server',status:'on'},{id:'s',kind:'server',status:'on',customerId:0,ip:'10.0.0.2',appId:1,vlan:238}],customers:[{id:0,name:'Customer',scopes:[{appId:1,vlan:238}]}],links:[['c','a'],['a','s'],['c','b'],['b','s'],['c','bridge'],['bridge','s']].map(([source,target],id)=>({id,source,target})),routers:[]};
  const original=JSON.stringify(snapshot),view=currentCustomerRoute('s',snapshot);
  assert.deepEqual(view.route.path.map(p=>p.id),['c','b','s']);assert.equal(view.message,'');assert.equal(view.route.ip,'10.0.0.2');assert.equal(view.route.path[0].incomingVlan,238);assert.equal(JSON.stringify(snapshot),original);
  snapshot.devices.find(d=>d.id==='b').status='off';const blocked=currentCustomerRoute('s',snapshot);assert.ok(blocked.route);assert.match(blocked.message,/powered-off/);
  snapshot.links=snapshot.links.filter(l=>l.source==='bridge'||l.target==='bridge');assert.equal(currentCustomerRoute('s',snapshot).route,undefined);
  snapshot.devices.find(d=>d.id==='s').customerId=-1;assert.match(currentCustomerRoute('s',snapshot).message,/Assign a customer/);
});

test('route connectors preserve hop order and keep every node within narrow and wide dialogs',()=>{
  for(const width of [280,390,620,960,1048]){
    const layout=routeLayout(11,width);assert.equal(layout.edges.length,10);
    for(let i=0;i<layout.positions.length;i++){
      const a=layout.positions[i];assert.ok(a.x>=0&&a.x+a.w<=layout.width+.001&&a.y+a.h<=layout.height);
      for(const b of layout.positions.slice(i+1))assert.ok(a.x+a.w<=b.x||b.x+b.w<=a.x||a.y+a.h<=b.y||b.y+b.h<=a.y);
    }
    assert.ok(layout.edges.every(e=>e.d.includes(' L')&&Number.isFinite(e.labelX)&&Number.isFinite(e.labelY)));
  }
});

test('customer routes retain both wall connectors and server NIC paths while excluding dangling side loops and other servers',()=>{
  const devices=[{id:'c1',kind:'customer',customerId:0},{id:'c2',kind:'customer',customerId:0},...['a','b','f1','f2','r1','r2','x','y','dead1','dead2'].map(id=>({id,kind:id.startsWith('f')?'firewall':id.startsWith('r')?'router':'switch',name:id,status:id==='b'?'off':'on',remainingSeconds:900,ratedSeconds:3600})),{id:'s',kind:'server',customerId:0,vlan:238,appId:1,status:'on'},{id:'other',kind:'server',customerId:0}];
  const pairs=[['c1','a'],['c2','b'],['a','f1'],['a','f2'],['b','f1'],['b','f2'],['f1','r1'],['f2','r2'],['r1','x'],['r2','y'],['x','s'],['y','s'],['f1','dead1'],['dead1','dead2'],['dead2','f1'],['a','other'],['other','s']];
  const snapshot={devices,links:pairs.map(([source,target],id)=>({id,source,target,media:'UTP',speedGbps:1,currentGbps:0})),customers:[{id:0,name:'Customer',scopes:[{appId:1,vlan:238}]}],routers:[]};
  snapshot.links.push({...snapshot.links[10],id:99});const before=JSON.stringify(snapshot),view=currentCustomerRoute('s',snapshot),route=allocationRoute(view.route,snapshot);
  assert.equal(route.nodes.filter(n=>n.kind==='customer').length,1);assert.ok(route.nodes.some(n=>n.id==='b'&&n.power.value==='off'));
  assert.ok(!route.nodes.some(n=>['dead1','dead2','other'].includes(n.id)));
  assert.deepEqual(route.edges.filter(e=>e.target==='s').map(e=>e.source).sort(),['x','y']);
  assert.deepEqual(route.edges.flatMap(e=>e.links).map(l=>l.id).sort((a,b)=>a-b),[0,1,2,3,4,5,6,7,8,9,10,11,99]);
  assert.equal(route.nodes.find(n=>n.id==='a').remainingSeconds,900);assert.equal(JSON.stringify(snapshot),before);
  for(const width of [280,560,1048]){const layout=physicalRouteLayout(route,width);for(let i=0;i<layout.positions.length;i++){const a=layout.positions[i];assert.ok(a.x>=0&&a.x+a.w<=layout.width&&a.y+a.h<=layout.height);for(const b of layout.positions.slice(i+1))assert.ok(a.x+a.w<=b.x||b.x+b.w<=a.x||a.y+a.h<=b.y||b.y+b.h<=a.y);}assert.equal(layout.edges.length,route.edges.length);}
  snapshot.devices.find(n=>n.id==='a').remainingSeconds=100;assert.equal(allocationRoute(currentCustomerRoute('s',snapshot).route,snapshot).nodes.find(n=>n.id==='a').remainingSeconds,100);
});

test('physical alternate paths do not claim a VLAN translation was verified',()=>{
  const snapshot={devices:[{id:'c',kind:'customer',customerId:0},{id:'r',kind:'router',name:'Router',status:'on'},{id:'s',kind:'server',customerId:0,appId:0,vlan:500,status:'on'}],links:[{id:1,source:'c',target:'r'},{id:2,source:'r',target:'s'}],customers:[{id:0,scopes:[{appId:0,vlan:238}]}],routers:[{id:'r',routes:[{sourceVlan:238,targetVlan:500}]}]};
  const route=allocationRoute(currentCustomerRoute('s',snapshot).route,snapshot);assert.equal(route.nodes.find(n=>n.id==='r').outgoingVlan,null);assert.equal(route.nodes.find(n=>n.id==='s').outgoingVlan,500);
});
test('live status, naming and bandwidth updates do not reset topology positions',()=>{
  const devices=[{id:'a',kind:'switch',name:'A',rackId:1,u:10},{id:'b',kind:'server',name:'B',rackId:1,u:9}],links=[{id:1,source:'a',target:'b',sourcePort:0,targetPort:0}];
  const renamed=devices.map(d=>({...d,name:d.name+' new',status:'on',ip:'10.0.0.2'}));
  assert.ok(sameTopology({devices,links},{devices:renamed,links:links.map(l=>({...l,currentGbps:10,media:'Fibre'}))}));
  assert.ok(!sameTopology({devices,links},{devices:renamed,links},'A'));
  assert.ok(!sameTopology({devices,links},{devices,links:[]}));
});
test('floor plan keeps rack order and compact aisles without overlaps',()=>{const f=floorLayout([{id:1,x:0,z:0},{id:2,x:.805,z:0},{id:3,x:3,z:0}]);assert.ok(f.nodes[0].px+f.nodes[0].w<=f.nodes[1].px);assert.ok(f.nodes[2].px-f.nodes[1].px>f.nodes[1].px-f.nodes[0].px);assert.ok(f.nodes.every(n=>n.px+n.w<=f.width));});
test('floor plan shows the first row at the bottom without reversing its left-to-right order',()=>{
  const plan=floorLayout([{id:449,x:-16.161,z:-14.52},{id:450,x:-15.356,z:-14.52},{id:453,x:-16.161,z:-12.52},{id:457,x:-16.161,z:-10.52}]),byId=new Map(plan.nodes.map(n=>[n.id,n]));
  assert.ok(byId.get(449).py>byId.get(453).py&&byId.get(453).py>byId.get(457).py);
  assert.ok(byId.get(449).px<byId.get(450).px);assert.equal(byId.get(449).px,byId.get(457).px);
  assert.ok(plan.nodes.every(n=>n.py>=0&&n.py+n.h<=plan.height));
});
test('a remote staggered room has independent rows on the same floor',()=>{
  const hall=[0,2,4,6].flatMap(z=>[0,.805,3.2].map(x=>({x,z})));
  const remote=[{x:14,z:3.71},{x:14.8,z:3.72},{x:17,z:1.55},{x:14,z:-2}];
  const before=floorLayout(hall),after=floorLayout([...hall,...remote]);
  assert.deepEqual(after.nodes.slice(0,hall.length),before.nodes);
  assert.equal(after.dividers.length,1);
  assert.ok(after.nodes.slice(hall.length).every(n=>n.px>after.dividers[0]&&n.py+n.h<=after.height));
  assert.equal(after.nodes.at(-4).py,after.nodes.at(-3).py);
  assert.ok(after.nodes.at(-4).px+60<=after.nodes.at(-3).px);
  assert.deepEqual(floorLayout([...remote,...hall]).nodes.slice(remote.length),before.nodes);
});
test('rack floor clustering separates stacked floors while preserving single-floor saves',()=>{
  const single=[{id:1,x:16.25,z:-14.52,slots:[{y:1.07},{y:3.12}]},{id:2,x:17.05,z:-14.52,slots:[{y:1.07},{y:3.12}]}];
  assert.equal(rackFloors(single).length,1);
  assert.equal(rackFloor(single[0],rackFloors(single)).id,'f1');
  const stacked=[
    {id:1,x:16.25,z:-14.52,slots:[{y:1.07},{y:3.12}]},
    {id:2,x:17.05,z:-14.52,slots:[{y:1.07},{y:3.12}]},
    {id:3,x:16.25,z:-14.52,slots:[{y:6.07},{y:8.12}]}
  ];
  const fls=rackFloors(stacked);
  assert.equal(fls.length,2);
  assert.equal(rackFloor(stacked[0],fls).id,'f1');
  assert.equal(rackFloor(stacked[1],fls).id,'f1');
  assert.equal(rackFloor(stacked[2],fls).id,'f2');
  const firstPlan=floorLayout(stacked.filter(r=>rackFloor(r,fls).id==='f1'));
  const secondPlan=floorLayout(stacked.filter(r=>rackFloor(r,fls).id==='f2'));
  assert.equal(firstPlan.nodes.length,2);
  assert.equal(secondPlan.nodes.length,1);
  assert.equal(rackFloors([]).length,1);
});
test('capacities use readable units',()=>{assert.equal(rate(1),'1 Gbps');assert.equal(rate(.2),'200 Mbps');assert.equal(rate(25),'25 Gbps');assert.equal(rate(.00001),'10 Kbps');});
test('countdowns and unassigned IPs',()=>{assert.equal(duration(0),'Expired');assert.equal(duration(3661),'1h 1m');assert.equal(duration(60),'1m 0s');assert.equal(assigned('0.0.0.0'),false);});
test('VLAN click and drag semantics in both modes',()=>{for(const mode of ['allow','deny']){let p={mode,vlans:[]};p=moveVlan(p,784,true);assert.equal(allows(p,784),true);p=moveVlan(p,784,false);assert.equal(allows(p,784),false);assert.equal(p.automatic,false);}});
test('topology keeps physical server endpoints and groups only parallel cables',()=>{
  const devices=[{id:'c',name:'Customer',kind:'customer'},{id:'s1',name:'Core',kind:'switch'},{id:'s2',name:'Access',kind:'switch',rackId:1,rackName:'R15'},{id:'a',name:'Server A',kind:'server',rackId:1,rackName:'R15'},{id:'b',name:'Server B',kind:'server',rackId:1,rackName:'R15'}],links=[{source:'c',target:'s1'},{source:'s1',target:'s2'},{source:'s1',target:'s2'},{source:'s2',target:'a'},{source:'s2',target:'b'}];
  const g=topology(devices,links),m=new Map(g.nodes.map(n=>[n.id,n]));assert.ok(m.get('s1').y<m.get('s2').y);assert.ok(m.get('s2').y<m.get('a').y);assert.equal(g.nodes.length,5);assert.equal(g.edges.find(e=>e.a==='s1'&&e.b==='s2').links.length,2);assert.ok(g.edges.some(e=>e.b==='a'));assert.ok(!g.nodes.some(n=>n.kind==='rack'));assert.equal(g.rackGroups[0].members.length,2);assert.equal(m.get('s2').rackName,'R15');assert.equal(topology(devices,links,{query:'R15'}).nodes.length,4);assert.deepEqual(topology(devices,links,{query:'no-match'}).nodes,[]);
});
test('expanded cables retain parallel orthogonal lanes inside their device faces',()=>{
  const a={x:0,y:0,w:214,h:60};
  for(const x of [0,200]){
    const b={x,y:200,w:214,h:60},lines=Array.from({length:12},(_,i)=>edgeCurve(a,b,(i-5.5)*14,{},1));
    assert.ok(lines.every(c=>c.d.includes(' L')&&!c.d.includes(' C')));
    assert.ok(lines.every(c=>c.x1>=a.x&&c.x1<=a.x+a.w&&c.x2>=b.x&&c.x2<=b.x+b.w));
    assert.ok(lines.every(c=>c.x2-c.x1===x&&c.y1===60&&c.y2===200));
    assert.equal(new Set(lines.map(c=>c.x1)).size,12);
  }
  assert.equal(cableRate({currentGbps:.2,speedGbps:25}),'200 Mbps / 25 Gbps');assert.equal(mediumLabel({media:'Unknown',connector:'SFP'}),'SFP · type not saved');
});

test('clear cables retain the same orthogonal style before, during and after expansion',()=>{
  for(const [x,y]of [[0,200],[200,200],[200,0],[-100,200]])for(const amount of [0,.2,.7,1]){
    const shape=edgeCurve({x:0,y:0,w:214,h:60},{x,y,w:214,h:60},14*amount,{},amount);
    assert.ok(!/[CQ]/.test(shape.d));assert.ok(shape.routed);
    for(let i=1;i<shape.points.length;i++){const a=shape.points[i-1],b=shape.points[i];assert.ok(a.x===b.x||a.y===b.y,'No diagonal segment may appear during expansion');}
  }
});

test('cable tooltip stays near the pointer and flips within all viewport corners',()=>{
  const bounds={width:800,height:500},size={width:200,height:60};
  for(const anchor of [{x:400,y:250},{x:8,y:8},{x:792,y:8},{x:8,y:492},{x:792,y:492}]){
    const box=placeCableTooltip(anchor,size,bounds);
    assert.ok(box.x>=8&&box.y>=8&&box.x+size.width<=792&&box.y+size.height<=492);
    const dx=Math.max(box.x-anchor.x,0,anchor.x-box.x-size.width),dy=Math.max(box.y-anchor.y,0,anchor.y-box.y-size.height);
    assert.ok(dx<=12&&dy<=12,'Tooltip remains adjacent instead of searching far-away label slots');
  }
});
test('bundle bandwidth sums every physical cable and preserves missing measurements',()=>{
  assert.equal(bundleRate(Array.from({length:12},()=>({currentGbps:.2,speedGbps:400}))),'2.4 Gbps / 4.8 Tbps');
  assert.equal(bundleRate([{currentGbps:0,speedGbps:400},{currentGbps:0,speedGbps:400}]),'0 bps / 800 Gbps');
  assert.equal(bundleRate([{currentGbps:0,speedGbps:400},{currentGbps:null,speedGbps:400}]),'Unknown / 800 Gbps');
});
test('redundant firewall uplinks stay above both firewalls without an external root',()=>{
  const kinds={topA:'switch',topB:'switch',aggA:'switch',aggB:'switch',upA:'switch',upB:'switch',fwA:'firewall',fwB:'firewall',rtA:'router',rtB:'router',downA:'switch',downB:'switch',endA:'switch',endB:'switch'};
  const devices=Object.entries(kinds).map(([id,kind])=>({id,kind,name:id}));
  const pairs=[['topA','aggA'],['topB','aggB'],['aggA','upA'],['aggB','upB'],['upA','fwA'],['upB','fwA'],['upA','fwB'],['upB','fwB'],['fwA','rtA'],['fwB','rtB'],['rtA','downA'],['rtB','downA'],['rtA','downB'],['rtB','downB'],['downA','endA'],['downB','endB']];
  const links=pairs.map(([source,target],id)=>({id,source,target}));links.push({id:99,source:'rtA',target:'fwA'});
  const g=topology(devices,links),m=new Map(g.nodes.map(n=>[n.id,n]));
  assert.equal(m.get('topA').depth,0);assert.equal(m.get('topB').depth,0);assert.equal(m.get('upA').depth,m.get('upB').depth);
  for(const id of ['fwA','fwB']){
    assert.ok(m.get('upA').y<m.get(id).y&&m.get('upB').y<m.get(id).y);
    assert.deepEqual(g.edges.filter(e=>e.b===id).map(e=>e.a).sort(),['upA','upB']);
  }
  assert.equal(g.edges.find(e=>e.a==='fwA'&&e.b==='rtA').links.length,2);
  const centers=[['topA','topB'],['aggA','aggB'],['upA','upB'],['fwA','fwB'],['rtA','rtB'],['downA','downB'],['endA','endB']].map(ids=>ids.reduce((sum,id)=>sum+m.get(id).x+m.get(id).w/2,0)/ids.length);
  assert.ok(Math.max(...centers)-Math.min(...centers)<1,'A redundant spine remains centered instead of drifting right at each tier');
  const externalDevices=[...devices,{id:'customer',kind:'customer',name:'Customer'}],externalLinks=[...links,{id:100,source:'customer',target:'topA'}];
  const withCustomer=topology(externalDevices,externalLinks),em=new Map(withCustomer.nodes.map(n=>[n.id,n]));
  for(const [a,b]of [['topA','topB'],['aggA','aggB'],['upA','upB'],['fwA','fwB'],['rtA','rtB']])assert.equal(em.get(a).depth,em.get(b).depth,`One external cable cannot fold the redundant ${a}/${b} branch`);
  const shuffled=topology(externalDevices.slice().reverse(),externalLinks.slice().reverse());
  assert.deepEqual(shuffled.nodes.map(n=>[n.id,n.x,n.y]).sort(),withCustomer.nodes.map(n=>[n.id,n.x,n.y]).sort());
  const filtered=topology(devices,links,{query:'fw'}),fm=new Map(filtered.nodes.map(n=>[n.id,n]));
  assert.equal(filtered.nodes.length,6);
  for(const id of ['fwA','fwB']){
    assert.ok(fm.get('upA').y<fm.get(id).y&&fm.get('upB').y<fm.get(id).y);
    assert.deepEqual(filtered.edges.filter(e=>e.b===id).map(e=>e.a).sort(),['upA','upB']);
  }
  assert.ok(fm.get('fwA').y<fm.get('rtA').y&&fm.get('fwB').y<fm.get('rtB').y);
  const positioned=g.nodes.map(n=>[n.id,n.depth]);assert.deepEqual(topology(devices,links.map(l=>({...l,source:l.target,target:l.source}))).nodes.map(n=>[n.id,n.depth]),positioned);
});
test('disconnected racks and shared server links keep separate devices inside non-overlapping bounds',()=>{
  const devices=[{id:'a',kind:'switch',name:'A',rackId:1},{id:'b',kind:'switch',name:'B',rackId:1},...Array.from({length:6},(_,i)=>({id:'s'+i,kind:'server',name:'Server '+i,rackId:1,rackName:'R1',u:40-i*3})),{id:'c',kind:'switch',name:'C'},{id:'d',kind:'switch',name:'D'}];
  const links=[...Array.from({length:6},(_,i)=>[{id:i*2,source:'a',target:'s'+i},{id:i*2+1,source:'b',target:'s'+i}]).flat(),{id:20,source:'c',target:'d'}];
  const graph=topology(devices,links),m=new Map(graph.nodes.map(n=>[n.id,n]));
  assert.equal(m.get('a').depth,m.get('b').depth);assert.equal(graph.edges.length,13);
  for(const node of graph.nodes){assert.ok(Number.isFinite(node.x)&&Number.isFinite(node.y));assert.ok(node.x>=0&&node.x+node.w<=graph.width);for(const peer of graph.nodes)if(node.id!==peer.id)assert.ok(node.x+node.w<=peer.x||peer.x+peer.w<=node.x||node.y+node.h<=peer.y||peer.y+peer.h<=node.y);}
  assert.ok(m.get('a').y<m.get('s0').y&&m.get('b').y<m.get('s0').y);
});
test('expiry and broken status take precedence over warning percentages',()=>{assert.equal(lifeState({remainingSeconds:1,ratedSeconds:100,status:'on'}),'warning');assert.equal(lifeState({remainingSeconds:0,ratedSeconds:100,status:'on'}),'critical');assert.equal(lifeState({remainingSeconds:70,ratedSeconds:100,status:'broken'}),'broken');assert.equal(lifeState({remainingSeconds:16,ratedSeconds:100,status:'on'}),'healthy');assert.equal(lifeState({remainingSeconds:15,ratedSeconds:100,status:'on'}),'warning');});

test('one customer node retains both wall connectors and every physical cable without merging namesakes',()=>{
  const devices=[{id:'wall-b',name:'Customer',kind:'customer',customerId:0},{id:'wall-a',name:'Customer',kind:'customer',customerId:0},{id:'wall-c',name:'Customer',kind:'customer',customerId:1},{id:'a',kind:'switch',name:'A'},{id:'b',kind:'switch',name:'B'}];
  const links=[{id:1,source:'wall-a',target:'a'},{id:2,source:'wall-b',target:'b'},{id:3,source:'wall-c',target:'b'}],before=JSON.stringify({devices,links}),g=topology(devices,links);
  assert.equal(g.nodes.filter(n=>n.kind==='customer').length,2);
  const customer=g.nodes.find(n=>n.customerId===0);assert.deepEqual(customer.members,['wall-a','wall-b']);
  assert.deepEqual(g.edges.filter(e=>e.a===customer.id||e.b===customer.id).map(e=>e.a===customer.id?e.b:e.a).sort(),['a','b']);
  assert.deepEqual(g.edges.flatMap(e=>e.links).map(l=>l.id).sort(),[1,2,3]);assert.equal(JSON.stringify({devices,links}),before);
  assert.ok(!sameTopology({devices,links},{devices:devices.map(d=>({...d,customerId:2})),links}));
});

test('partially cabled redundant access switches stay by their servers instead of jumping to the customer tier',()=>{
  const kinds={customer:'customer',core:'switch',fw:'firewall',rt:'router',distribution:'switch',accessA:'switch',accessB:'switch',orphan:'switch',serverA:'server',serverB:'server'};
  const devices=Object.entries(kinds).map(([id,kind])=>({id,kind,name:id,rackId:['accessA','accessB','orphan','serverA','serverB'].includes(id)?1:2,rackName:'R1',u:kind==='server'?10:20}));
  const links=[['customer','core'],['core','fw'],['fw','rt'],['rt','distribution'],['distribution','accessA'],['accessA','serverA'],['accessB','serverA'],['orphan','serverB']].map(([source,target],id)=>({id,source,target}));
  const check=edges=>{const g=topology(devices,edges),m=new Map(g.nodes.map(n=>[n.id,n]));assert.equal(m.get('accessA').depth,m.get('accessB').depth);assert.ok(m.get('accessB').y>m.get('rt').y&&m.get('accessB').y<m.get('serverA').y);assert.equal(g.edges.flatMap(e=>e.links).length,edges.length);for(const n of g.nodes)for(const p of g.nodes)if(n!==p)assert.ok(n.x+n.w<=p.x||p.x+p.w<=n.x||n.y+n.h<=p.y||p.y+p.h<=n.y);};
  check(links);check([...links,{id:20,source:'distribution',target:'accessB'}]);check(links);
});

test('rack fan-out reserves room between the aggregation devices and rack titles',()=>{
  const devices=[{id:'c',name:'Customer',kind:'customer'},{id:'core',name:'Core',kind:'switch'},{id:'a',name:'Access',kind:'switch',rackId:1,rackName:'R1'},{id:'s',name:'Server',kind:'server',rackId:1,rackName:'R1'}];
  const g=topology(devices,[['c','core'],['core','a'],['a','s']].map(([source,target],id)=>({id,source,target}))),m=new Map(g.nodes.map(n=>[n.id,n]));
  assert.ok(g.rackGroups[0].y-(m.get('core').y+m.get('core').h)>=190);
  assert.ok(m.get('s').y>m.get('a').y+m.get('a').h);
});

test('topology retains powered-off, broken and uncabled equipment without adding connections',()=>{
  const devices=[{id:'customer',kind:'customer',name:'Customer',customerId:0},{id:'empty-wall',kind:'customer',name:'Unused wall',customerId:1},{id:'access',kind:'switch',name:'Access',status:'off',rackId:1,rackName:'R1'},{id:'server',kind:'server',name:'Server',status:'on',rackId:1,rackName:'R1'},...Array.from({length:13},(_,i)=>({id:'isolated-'+i,name:'Spare '+i,kind:i%2?'server':'switch',status:i===0?'broken':'off',rackId:2+Math.floor(i/5),rackName:'R'+(2+Math.floor(i/5))}))];
  const links=[{id:1,source:'customer',target:'access'},{id:2,source:'access',target:'server'}],g=topology(devices,links);
  assert.equal(g.nodes.length,devices.length-1);assert.equal(g.edges.length,2);
  assert.equal(g.nodes.find(n=>n.id==='access').status,'off');assert.equal(g.nodes.find(n=>n.id==='isolated-0').status,'broken');
  assert.equal(g.rackGroups.filter(r=>r.isolated).length,3);
  for(const n of g.nodes){assert.ok(n.x>=0&&n.y>=0&&n.x+n.w<=g.width&&n.y+n.h<=g.height);for(const p of g.nodes)if(n!==p)assert.ok(n.x+n.w<=p.x||p.x+p.w<=n.x||n.y+n.h<=p.y||p.y+p.h<=n.y);}
  assert.deepEqual(topology(devices,links,{query:'Spare 12'}).nodes.map(n=>n.id),['isolated-12']);
});

test('power changes preserve topology layout while uncabled placement changes its structure',()=>{
  const devices=[{id:'a',kind:'switch',name:'Access',status:'on',rackId:1},{id:'s',kind:'server',name:'Server',status:'off',rackId:1},{id:'u',kind:'switch',name:'Unconnected',status:'off',rackId:2}],links=[{id:1,source:'a',target:'s'}];
  const switched=devices.map(d=>({...d,status:d.status==='off'?'on':'off'}));
  assert.ok(sameTopology({devices,links},{devices:switched,links}));
  assert.deepEqual(topology(devices,links).nodes.map(n=>[n.id,n.x,n.y]),topology(switched,links).nodes.map(n=>[n.id,n.x,n.y]));
  assert.ok(!sameTopology({devices,links},{devices:devices.slice(0,2),links}));
  assert.ok(!sameTopology({devices,links},{devices:devices.map(d=>d.id==='u'?{...d,rackId:3}:d),links}));
});

test('bandwidth labels avoid devices, rack headings and previously placed labels',()=>{
  const obstacles=[{x:0,y:0,w:300,h:60},{x:0,y:240,w:500,h:38}],candidates=[{x:10,y:30},{x:10,y:250},{x:10,y:100},{x:10,y:130},{x:170,y:100}];
  const boxes=placeCableLabels(Array.from({length:3},()=>({w:140,h:18,candidates})),obstacles);
  const overlaps=(a,b)=>a.x+a.w>b.x&&b.x+b.w>a.x&&a.y+a.h>b.y&&b.y+b.h>a.y;
  for(const box of boxes)assert.ok(obstacles.every(o=>!overlaps(box,o)));
  for(let i=0;i<boxes.length;i++)for(const other of boxes.slice(i+1))assert.ok(!overlaps(boxes[i],other));
});

test('crowded cable labels find free space after every preferred position is occupied',()=>{
  const obstacles=[{x:0,y:20,w:600,h:60},{x:0,y:220,w:600,h:38}];
  const items=Array.from({length:40},(_,i)=>({w:100+(i%5)*15,h:18,candidates:[{x:10+(i%4)*120,y:110}]}));
  const boxes=placeCableLabels(items,obstacles),overlaps=(a,b)=>a.x+a.w>b.x&&b.x+b.w>a.x&&a.y+a.h>b.y&&b.y+b.h>a.y;
  for(let i=0;i<boxes.length;i++){assert.ok(Number.isFinite(boxes[i].x)&&boxes[i].x>=0&&boxes[i].y>=0);assert.ok(obstacles.every(o=>!overlaps(boxes[i],o)));assert.ok(boxes.slice(0,i).every(o=>!overlaps(boxes[i],o)),`label ${i} overlaps an earlier label`);}
});

test('rack outlines identify server-facing ToR switches, not terminal transit switches or spares',()=>{
  const {devices,links}=denseTopology(1,4),g=topology(devices,links),m=new Map(g.nodes.map(n=>[n.id,n]));
  assert.ok(g.nodes.some(n=>n.id.endsWith('-leaf')));
  for(const group of g.rackGroups){
    assert.ok(group.members.length,'A rack outline needs observed servers');
    for(const id of group.access){const n=m.get(id);assert.equal(n.kind,'switch');assert.ok(links.some(l=>{const peer=l.source===id?m.get(l.target):l.target===id?m.get(l.source):null;return peer?.kind==='server'&&peer.rackId===n.rackId;}));}
    assert.ok(group.access.every(id=>!id.endsWith('-leaf')&&!id.endsWith('-spare')));
  }
});

test('dense networks keep every rack member inside its outline without device or group collisions',()=>{
  const overlaps=(a,b)=>a.x+a.w>b.x+.01&&b.x+b.w>a.x+.01&&a.y+a.h>b.y+.01&&b.y+b.h>a.y+.01;
  for(let seed=1;seed<=8;seed++){
    const {devices,links}=denseTopology(seed,8+seed),g=topology(devices,links),m=new Map(g.nodes.map(n=>[n.id,n]));
    for(const group of g.rackGroups){
      const members=new Set([...group.members,...group.access]);
      for(const id of members){const n=m.get(id);assert.ok(n.x>=group.x&&n.x+n.w<=group.x+group.w&&n.y>=group.y+34&&n.y+n.h<=group.y+group.h,`seed ${seed}: ${id} escapes ${group.name}`);}
      for(const n of g.nodes)if(!members.has(n.id))assert.ok(!overlaps(n,group),`seed ${seed}: ${n.id} overlaps unrelated ${group.name}`);
    }
    for(let i=0;i<g.nodes.length;i++){const n=g.nodes[i];assert.ok(n.x>=0&&n.y>=0&&n.x+n.w<=g.width&&n.y+n.h<=g.height);assert.ok(g.nodes.slice(i+1).every(p=>!overlaps(n,p)),`seed ${seed}: ${n.id} overlaps another device`);}
    for(let i=0;i<g.rackGroups.length;i++)assert.ok(g.rackGroups.slice(i+1).every(p=>!overlaps(g.rackGroups[i],p)));
    assert.equal(g.edges.flatMap(e=>e.links).length,links.length);
    assert.deepEqual(topology(devices.slice().reverse(),links.slice().reverse()).nodes.map(n=>[n.id,n.x,n.y]).sort(),g.nodes.map(n=>[n.id,n.x,n.y]).sort());
  }
});

test('ToR grouping works across uneven branches, meshes and switches without rack placement',()=>{
  const devices=[{id:'wall',kind:'customer',name:'External'},{id:'core',kind:'switch',name:'Core'},...['a','b','c','d'].map((id,i)=>({id,kind:'switch',name:id,rackId:i===3?null:i===0?1:2,rackName:i===0?'One':'Two'})),{id:'server1',kind:'server',name:'Server one',rackId:1,rackName:'One'},{id:'server2',kind:'server',name:'Server two',rackId:2,rackName:'Two'}];
  const pairs=[['wall','core'],['core','a'],['a','server1'],['core','b'],['b','c'],['c','server2'],['b','d'],['d','core']];
  const links=pairs.map(([source,target],id)=>({id,source,target})),g=topology(devices,links),m=new Map(g.nodes.map(n=>[n.id,n]));
  assert.deepEqual(g.rackGroups.flatMap(r=>r.access).sort(),['a','c']);
  assert.equal(g.edges.length,links.length);
  for(const group of g.rackGroups)for(const id of [...group.members,...group.access]){const n=m.get(id);assert.ok(n.x>=group.x&&n.x+n.w<=group.x+group.w&&n.y>=group.y+34&&n.y+n.h<=group.y+group.h);}
  for(let i=0;i<g.nodes.length;i++)for(const p of g.nodes.slice(i+1)){const n=g.nodes[i];assert.ok(n.x+n.w<=p.x||p.x+p.w<=n.x||n.y+n.h<=p.y||p.y+p.h<=n.y);}
  const mesh=topology(devices.filter(d=>d.kind==='switch'),links.filter(l=>!['wall','server1','server2'].includes(l.source)&&!['wall','server1','server2'].includes(l.target)));
  assert.equal(mesh.rackGroups.length,0);assert.equal(mesh.nodes.length,5);
});

const crossesInterior=(a,b,r)=>a.x===b.x
  ?a.x>r.x+1e-6&&a.x<r.x+r.w-1e-6&&Math.max(a.y,b.y)>r.y+1e-6&&Math.min(a.y,b.y)<r.y+r.h-1e-6
  :a.y>r.y+1e-6&&a.y<r.y+r.h-1e-6&&Math.max(a.x,b.x)>r.x+1e-6&&Math.min(a.x,b.x)<r.x+r.w-1e-6;
function assertSafeRoute(points,start,end,obstacles){
  assert.ok(points,'A clear route must exist');assert.deepEqual(points[0],{x:start.x,y:start.y});assert.deepEqual(points.at(-1),{x:end.x,y:end.y});
  for(let i=1;i<points.length;i++){assert.ok(points[i].x===points[i-1].x||points[i].y===points[i-1].y);assert.ok(obstacles.every(r=>!crossesInterior(points[i-1],points[i],r)),`Segment ${i} crosses equipment or a foreign rack`);}
}
test('large networks keep every cable and route bundles around other cabinets',()=>{
  const raw=denseTopology(13,44);
  for(const mode of ['racks','devices']){
    const data=topologyOverview(raw.devices,raw.links,{mode});
    const g=compactTopology(topology(data.devices,data.links,{adaptive:true})),m=new Map(g.nodes.map(n=>[n.id,n]));
    assert.ok(g.grid);assert.equal(g.nodes.length,data.devices.length);
    assert.deepEqual(g.edges.flatMap(e=>e.links.map(l=>l.id)).sort((a,b)=>a-b),raw.links.map(l=>l.id));
    for(const [i,e]of g.edges.entries()){
      const a=m.get(e.a),b=m.get(e.b),half=(e.links.length-1)/2;
      assert.equal(a.connections[e.from],i);assert.equal(b.connections[e.to],i);
      const obstacles=g.nodes.concat(g.rackGroups.filter((_,k)=>k!==a.group&&k!==b.group));
      for(const lane of new Set([0,-half,half])){
        const {points}=gridCable(a,b,g.rackGroups,e,i,lane);
        assert.ok([a.x,a.x+a.w].includes(points[0].x)&&[b.x,b.x+b.w].includes(points.at(-1).x));
        assertSafeRoute(points,points[0],points.at(-1),obstacles);
      }
    }
  }
  const focus=topology(raw.devices,raw.links,{query:'rack-1-server-0',adaptive:true});
  assert.ok(!focus.grid);assert.equal(focus.nodes.length,3);assert.equal(focus.edges.length,2);
});
test('live topology accepts reordered rates but invalidates changed sockets and peers',()=>{
  const raw=denseTopology(5,2),devices=raw.devices.slice().reverse(),links=raw.links.slice().reverse().map(l=>({...l,currentGbps:4}));
  assert.ok(sameTopology(raw,{devices,links}));
  links[0].sourcePort=99;assert.ok(!sameTopology(raw,{devices,links}));
  delete links[0].sourcePort;links[0].target='another';assert.ok(!sameTopology(raw,{devices,links}));
});
test('cable routing goes around an unrelated tall rack instead of cutting through its servers',()=>{
  const obstacles=[{x:500,y:0,w:214,h:60},{x:0,y:900,w:214,h:60},{x:0,y:200,w:600,h:500}],start={x:607,y:60,dy:1},end={x:107,y:900,dy:-1},before=JSON.stringify(obstacles);
  const route=routeOrthogonalCable(start,end,obstacles);assertSafeRoute(route,start,end,obstacles);assert.ok(route.some(p=>p.x>=610));assert.equal(JSON.stringify(obstacles),before);
  assert.deepEqual(routeOrthogonalCable(start,end,obstacles.slice().reverse()),route);
});
test('each expanded cable retains its own physical endpoint without crossing other device faces',()=>{
  const obstacles=[{x:0,y:0,w:214,h:60},{x:0,y:300,w:214,h:60},{x:0,y:140,w:214,h:60}];
  for(let lane=0;lane<12;lane++){const offset=(lane-5.5)*14,start={x:107+offset,y:60,dy:1},end={x:107+offset,y:300,dy:-1};assertSafeRoute(routeOrthogonalCable(start,end,obstacles),start,end,obstacles);}
  assert.equal(routeOrthogonalCable({x:20,y:10},{x:200,y:300},[{x:0,y:0,w:100,h:100}]),null);
});
test('generated redundant networks can route every cable bundle around foreign rack and device interiors',()=>{
  for(const seed of [3,7,9]){
    const data=denseTopology(seed,5),g=topology(data.devices,data.links),m=new Map(g.nodes.map(n=>[n.id,n]));
    for(const edge of g.edges){
      const a=m.get(edge.a),b=m.get(edge.b),start={x:a.x+a.w/2,y:b.y<a.y?a.y:a.y+a.h,dy:b.y<a.y?-1:1},end={x:b.x+b.w/2,y:a.y>=b.y?b.y+b.h:b.y,dy:a.y>=b.y?1:-1};
      const foreign=g.rackGroups.filter(r=>![...r.members,...r.access].some(id=>id===a.id||id===b.id)),obstacles=[...g.nodes,...foreign];
      assertSafeRoute(routeOrthogonalCable(start,end,obstacles),start,end,obstacles);
    }
  }
});
test('route labels show trunks without inventing a verified VLAN translation',()=>{
  for(const kind of ['switch','router','firewall'])assert.equal(routeVlanLabel({kind,incomingVlan:null,outgoingVlan:null}),'Trunk');
  assert.equal(routeVlanLabel({kind:'server'}),'—');
  assert.equal(routeVlanLabel({kind:'router',incomingVlan:238,outgoingVlan:100}),'VLAN 238 → 100');
  assert.equal(routeVlanLabel({kind:'switch',incomingVlan:238}),'VLAN 238');
});
