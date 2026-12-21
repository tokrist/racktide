const test=require('node:test'),assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path'),vm=require('node:vm');
const review=vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../Planner/Web/review.js'),'utf8')+';CableFlowReview');
const world={ports:[{id:'a',family:0,moduleId:-1,medium:'Fibre'},{id:'b',family:0,moduleId:7,medium:'Fibre'}],modules:[{id:7,family:0,medium:'Fibre'},{id:9,family:1,medium:'QFibre'},{id:100,family:0,medium:'UTP'}],wires:[]};

test('FC sockets expose only FC in cable editing',()=>{
  const san={...world,ports:[{id:'hba',family:-1,moduleId:-1,medium:'FC'},{id:'switch',family:-1,moduleId:-1,medium:'FC'}]};
  assert.deepEqual(Array.from(review.compatibleMedia(san,{a:'hba',b:'switch'})),['FC']);
  assert.deepEqual(Array.from(review.compatibleMedia({...san,ports:[san.ports[0],{...san.ports[1],medium:'Fibre'}]},{a:'hba',b:'switch'})),[]);
});
const bad={a:'a',b:'b',medium:'UTP',color:'#0000FF',role:'Backup',via:['h1','h2'],exactRoute:true};
test('diagnostic belongs only to its rejected row and never becomes a draft route',()=>{
  const problem={kind:'gap',reached:['h1'],holder:'h1'};
  const p={requests:[{a:'x',b:'y'},bad],wires:[],reviews:[{requestIndex:1,error:'Gap',problem},{requestIndex:0,skipped:true}]};
  const rows=review.rows(p);
  assert.equal(rows.length,1);assert.equal(rows[0].index,1);assert.equal(rows[0].problem,problem);
  const next=review.requests(p)[1];
  assert.equal(next.problem,undefined);assert.deepEqual(Array.from(next.via),['h1','h2']);
});
const plan={requests:[bad],wires:[],errors:['a ↔ b: The ports cannot carry the selected cable medium.'],skipped:[],reviews:[{requestIndex:0,wireIndex:null,error:'The ports cannot carry the selected cable medium.'}]};
test('a rejected cable remains an editable review row with its original endpoints and route',()=>{
  const rows=review.rows(plan);assert.equal(rows.length,1);assert.equal(rows[0].index,0);assert.equal(rows[0].request.medium,'UTP');assert.equal(rows[0].wire,null);assert.match(rows[0].error,/selected cable medium/);
  assert.deepEqual(Array.from(rows[0].request.via),['h1','h2']);assert.equal(rows[0].request.exactRoute,true);
});
test('a zero-wire preview from the older service still exposes its failed request',()=>{
  const rows=review.rows({...plan,reviews:null});assert.equal(rows.length,1);assert.match(rows[0].error,/selected cable medium/);
});
test('mixed valid, failed and skipped requests retain their own indices',()=>{
  const wire={a:'c',b:'d',medium:'Fibre',color:'#00FF00'};
  const mixed={requests:[bad,wire,{a:'e',b:'f'}],wires:[wire],errors:['bad'],skipped:['e ↔ f: already connected.'],reviews:[{requestIndex:0,error:'bad'},{requestIndex:1,wireIndex:0},{requestIndex:2,skipped:true}]};
  const rows=review.rows(mixed);assert.equal(rows.length,2);assert.equal(rows[0].index,0);assert.equal(rows[1].index,1);assert.equal(rows[1].wire,wire);
});
test('an installed optical module excludes UTP and QSFP; empty compatible cages use the purchasable catalog',()=>{
  assert.deepEqual(Array.from(review.compatibleMedia(world,bad)),['Fibre']);
  const empty={...world,ports:world.ports.map(p=>({...p,moduleId:-1}))};assert.deepEqual(Array.from(review.compatibleMedia(empty,bad)),['UTP','Fibre']);
});
test('RJ45 modules inside SFP cages remain copper-only',()=>{
  const copper={...world,ports:world.ports.map(p=>({...p,moduleId:101,medium:'UTP'}))};assert.deepEqual(Array.from(review.compatibleMedia(copper,bad)),['UTP']);
});
test('changing type clears an incompatible reference while preserving exact route and endpoints',()=>{
  const original={...bad,referenceCable:12};const edited=review.edit(world,original,{medium:'Fibre',color:'#00C2FF',role:'Backup'});
  assert.equal(edited.referenceCable,null);assert.equal(edited.a,'a');assert.equal(edited.b,'b');assert.equal(edited.exactRoute,true);assert.deepEqual(Array.from(edited.via),['h1','h2']);assert.equal(original.medium,'UTP');
});
test('color and role edits on the same type retain the reference',()=>{
  const edited=review.edit(world,{...bad,referenceCable:12},{medium:'UTP',color:'#FF0000',role:'Primary'});assert.equal(edited.referenceCable,12);
});
test('correcting a wrong type back to the reference type retains its learned route',()=>{
  const known={...world,wires:[{id:12,medium:'Fibre',color:'#00FF00'}]};
  const edited=review.edit(known,{...bad,referenceCable:12},{medium:'Fibre',color:'#00FF00',role:'Primary'});assert.equal(edited.referenceCable,12);
});
test('editing or removing a reviewed connection updates its draft without losing unrelated drafts',()=>{
  const other={a:'x',b:'y',via:['other']},fixed={...bad,medium:'Fibre'};
  const edited=review.syncDraft([bad,other],[bad],[fixed]);assert.equal(edited[0].medium,'Fibre');assert.equal(edited[1].a,'x');assert.notEqual(edited[0].via,bad.via);
  const removed=review.syncDraft([bad,other],[bad],[]);assert.equal(removed.length,1);assert.equal(removed[0].a,'x');
});
test('an empty corrected plan contains no ghost failed row',()=>{
  assert.equal(review.rows({requests:[],reviews:[],wires:[],errors:[],skipped:[]}).length,0);
});
