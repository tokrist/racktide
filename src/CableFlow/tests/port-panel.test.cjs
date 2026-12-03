const test=require('node:test'),assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path'),vm=require('node:vm');
const geometry=vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../Planner/Web/workspace.js'),'utf8')+';CableFlowPortGeometry');
const device={position:{x:10,y:2,z:5}},port=(i,x,y,z=-.3)=>({id:'p'+i,index:i,position:{x:10+x,y:2+y,z:5+z},panelPosition:{x,y,z}});
test('column-major native ports stay in their physical rows and retain bank gaps',()=>{
  const ps=[port(0,-.18,.02),port(1,-.18,0),port(2,-.16,.02),port(3,-.16,0),port(4,-.08,.02),port(5,-.08,0),port(6,.16,.02)];
  const l=geometry.layout(ps,device);const p=id=>l.ports.find(p=>p.port.index===id);
  assert.equal(p(0).x,p(1).x);assert.equal(p(0).y,p(2).y);assert(p(0).y<p(1).y);
  assert(p(4).x-p(2).x>3*(p(2).x-p(0).x));assert(p(6).x-p(4).x>p(4).x-p(2).x);
});
test('an opposite-facing prefab is viewed from its own front',()=>{
  const l=geometry.layout([port(0,-.1,0,.3),port(1,.1,0,.3)],device);
  assert(l.ports[0].x>l.ports[1].x);
});
test('rotated legacy captures use the rack transform without mirroring',()=>{
  const local=[port(0,-.1,.02),port(1,.1,0)];
  const old=local.map(p=>{const q=p.panelPosition;return {...p,panelPosition:null,position:{x:10+q.z,y:2+q.y,z:5-q.x}};});
  const a=geometry.layout(local,device),b=geometry.layout(old,device,{yaw:90});
  assert(Math.abs(a.ports[0].x-b.ports[0].x)<.00001);assert(Math.abs(a.ports[1].y-b.ports[1].y)<.00001);
});
test('modded 96-port six-row layouts retain every native anchor and identity',()=>{
  const ps=Array.from({length:96},(_,i)=>port(i,(i%16)*.02,-Math.floor(i/16)*.02));
  const l=geometry.layout(ps.reverse(),device);assert.equal(l.ports.length,96);assert.equal(new Set(l.ports.map(p=>p.x+':'+p.y)).size,96);
  assert(l.ports.every(p=>p.x>=0&&p.x<l.width&&p.y>=0&&p.y<l.height));
});
test('empty equipment still has a finite panel viewport',()=>{
  const l=geometry.layout([],device);assert.equal(l.ports.length,0);assert(l.width>0&&l.height>0);
});
