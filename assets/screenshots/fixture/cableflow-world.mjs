// Fictional data for the Console-hosted CableFlow 3.0 web application.
// No game snapshots, accounts, saves or workstation inventory are used.
export function makeWorld(){
 const v=(x,y,z)=>({x,y,z});
 const racks=Array.from({length:8},(_,i)=>({id:`rack-${i+1}`,name:`R${101+i}`,position:v(i%4*2.4,0,i<4?0:4.8),yaw:0}));
 racks.push({id:'rack-core',name:'R001',position:v(9.6,0,2.4),yaw:0});
 const devices=[],ports=[],holders=[],sections=[],edges=[],wires=[];
 function device(id,name,kind,model,rackId,position,medium='QFibre',count=8){
  devices.push({id,name,kind,model,rackId,position,serverType:kind==='server'?1:-1});
  for(let i=0;i<count;i++)ports.push({id:`${id}/p${i+1}`,deviceId:id,index:i,medium,family:medium==='UTP'?0:3,moduleId:medium==='UTP'?0:30,speed:medium==='UTP'?.2:80,cableId:-1,position:v(position.x,position.y,position.z)});
 }
 for(const [i,r] of racks.entries()){
  if(i===8)break;
  device(`sw-${i+1}-a`,`${r.name}-U47-SW #01`,'switch','16 x SFP+',r.id,v(r.position.x,2,r.position.z));
  device(`sw-${i+1}-b`,`${r.name}-U46-SW #02`,'switch','16 x SFP+',r.id,v(r.position.x+.15,1.9,r.position.z));
  for(let j=0;j<2;j++)device(`srv-${i+1}-${j+1}`,`${r.name}-U${43-j*7}-SYS #0${j+1}`,'server','System X 7U',r.id,v(r.position.x,1.5-j*.4,r.position.z),'UTP',2);
 }
 device('core-a','R001-U43-SW #01','switch','36 x QSFP+','rack-core',v(9.6,2,2.4));
 device('core-b','R001-U42-SW #02','switch','36 x QSFP+','rack-core',v(9.75,1.9,2.4));
 device('customer','Nimbus Archive','customer','Wall panel',null,v(-1.6,1.5,2.4),'Fibre',2);
 function rail(id,name,a,b){
  sections.push({id,name,position:v((a.x+b.x)/2,2.8,(a.z+b.z)/2),overhead:true});
  const steps=Math.ceil(Math.hypot(b.x-a.x,b.z-a.z)/.4),ids=[];
  for(let i=0;i<=steps;i++){const hook=`${id}/${i}`;holders.push({id:hook,rackId:null,sectionId:id,position:v(a.x+(b.x-a.x)*i/steps,2.8,a.z+(b.z-a.z)*i/steps)});ids.push(hook);if(i)edges.push({a:ids[i-1],b:hook});}
  return ids;
 }
 rail('spine-a','North overhead · Primary',v(0,2.8,1.2),v(9.6,2.8,1.2));
 rail('spine-b','South overhead · Backup',v(0,2.8,3.6),v(9.6,2.8,3.6));
 rail('cross-west','West cross aisle',v(0,2.8,1.2),v(0,2.8,3.6));
 rail('cross-centre','Centre cross aisle',v(4.8,2.8,1.2),v(4.8,2.8,3.6));
 rail('cross-east','Distribution cross aisle',v(9.6,2.8,1.2),v(9.6,2.8,3.6));
 rail('customer-lane','Customer wall leads',v(-1.2,2.8,1.2),v(-1.2,2.8,3.6));
 for(const r of racks){
  sections.push({id:`hooks-${r.id}`,name:`${r.name} rear cable rail`,position:r.position,overhead:false});
  for(let i=0;i<4;i++)holders.push({id:`${r.id}/h${i}`,rackId:r.id,sectionId:`hooks-${r.id}`,position:v(r.position.x,.8+i*.55,r.position.z)});
 }
 function existing(id,a,b,medium,color,speed,path=[]){wires.push({id,a,b,medium,color,speed,holders:path,direct:false});for(const p of ports)if(p.id===a||p.id===b)p.cableId=id;}
 existing(101,'sw-1-a/p1','core-a/p1','QFibre','#FF00D4',80,['spine-a/0','spine-a/12','spine-a/24']);
 existing(102,'sw-1-b/p1','core-b/p1','QFibre','#FFC300',80,['cross-west/0','spine-b/12','spine-b/24']);
 for(let i=0;i<2;i++){
  existing(103+i*2,`srv-1-${i+1}/p1`,`sw-1-a/p${i+2}`,'UTP','#FF0000',.2);
  existing(104+i*2,`srv-1-${i+1}/p2`,`sw-1-b/p${i+2}`,'UTP','#0000FF',.2);
 }
 for(const p of ports){if(p.deviceId.startsWith('sw-')&&p.index>0){p.medium='UTP';p.speed=.2;p.family=-1;p.moduleId=-1;}}
 // Three fictional parallel holder rows in the north piece demonstrate lane
 // policies. These values never come from a player's inventory.
 for(const offset of [-.16,.16])for(const h of holders.filter(h=>h.sectionId==='spine-a'&&!h.id.includes('parallel'))){holders.push({...h,id:h.id+'/parallel'+offset,position:{...h.position,z:h.position.z+offset}});}
 const lanes=[];
 for(const section of sections.filter(s=>s.overhead)){
  const hs=holders.filter(h=>h.sectionId===section.id),axis=Math.max(...hs.map(h=>h.position.x))-Math.min(...hs.map(h=>h.position.x))>=Math.max(...hs.map(h=>h.position.z))-Math.min(...hs.map(h=>h.position.z))?'x':'z',other=axis==='x'?'z':'x',rows=new Map();
  for(const h of hs){const k=h.position[other].toFixed(2);if(!rows.has(k))rows.set(k,[]);rows.get(k).push(h);}
  let number=0;for(const row of rows.values()){row.sort((a,b)=>a.position[axis]-b.position[axis]);const n=++number;lanes.push({id:'demo-lane:'+section.id+'/'+n,sectionId:section.id,name:'Lane '+n,holders:row.map(h=>h.id),points:row.map(h=>h.position)});}
 }
 return {scene:'Demo Hall',racks,devices,ports,holders,sections,lanes,edges,wires,modules:[{id:30,family:3,medium:'QFibre',speed:80,price:160}],cablePrices:{UTP:.5,Fibre:2,QFibre:4}};
}
export const defaultPresets=[
 ['cat6-primary','CAT6E Primary','UTP','#FF0000'],['cat6-backup','CAT6E Backup','UTP','#0000FF'],
 ['fibre-primary','FIBER Primary','Fibre','#00FF00'],['fibre-backup','FIBER Backup','Fibre','#00C2FF'],
 ['qsfp-primary','QSFP Primary','QFibre','#FF00D4'],['qsfp-backup','QSFP Backup','QFibre','#FFC300']
].map(([id,name,medium,color])=>({id,name,medium,color,role:id.includes('backup')?'Backup':'Primary'}));
export function makePlan(world,requests){
 const target=requests||[
  {a:'sw-5-a/p1',b:'core-a/p2',medium:'QFibre',color:'#FF00D4',via:['spine-b/12','cross-east/3']},
  {a:'sw-5-b/p1',b:'core-b/p2',medium:'QFibre',color:'#FFC300',via:['cross-centre/0','spine-a/24']},
  {a:'srv-5-1/p1',b:'sw-5-a/p2',medium:'UTP',color:'#FF0000'},
  {a:'srv-5-1/p2',b:'sw-5-b/p2',medium:'UTP',color:'#0000FF'},
  {a:'srv-5-2/p1',b:'sw-5-a/p3',medium:'UTP',color:'#FF0000'},
  {a:'srv-5-2/p2',b:'sw-5-b/p3',medium:'UTP',color:'#0000FF'}
 ];
 const planned=target.map((r,i)=>({...r,role:r.role||(/ff00d4|ff0000/i.test(r.color)?'Primary':'Backup'),customer:false,holders:r.via||[],via:r.via||[],modules:r.medium==='QFibre'?[{portId:r.a,type:30,price:160}]:[],length:r.medium==='QFibre'?14.8+i*1.6:1.8+i*.1,cableCost:r.medium==='QFibre'?59.2+i*6.4:1.2,speed:r.medium==='QFibre'?80:.2,exactRoute:!!r.exactRoute}));
 return {worldHash:'fictional-world',rulesHash:'fictional-rules',wires:planned,skipped:['Existing R101 reference wiring'],errors:[],requests:target,cost:planned.reduce((sum,w)=>sum+w.cableCost+w.modules.reduce((v,m)=>v+m.price,0),0),canApply:true};
}
