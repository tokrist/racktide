import test from 'node:test';
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import {navigationPage} from '../Web/ui.js';

test('navigation accepts known pages and rejects prototype property names',()=>{
  for(const name of ['racks','topology','devices','ipam','rules','ports','lifetime'])assert.equal(navigationPage('#'+name),name);
  for(const name of ['constructor','__proto__','toString','valueOf','hasOwnProperty','unknown',''])assert.equal(navigationPage('#'+name),'racks');
});

test('malformed preview requests return a stable error without exception details',async t=>{
  const child=spawn(process.execPath,[fileURLToPath(new URL('../preview.mjs',import.meta.url))],{env:{...process.env,RACKPILOT_QA_PORT:'0'},stdio:['ignore','pipe','pipe']});
  t.after(()=>child.kill());
  const url=await new Promise((resolve,reject)=>{
    let output='';const timer=setTimeout(()=>reject(new Error('Preview did not start.')),10000);
    child.once('error',error=>{clearTimeout(timer);reject(error);});
    child.once('exit',code=>{clearTimeout(timer);reject(new Error('Preview exited before listening: '+code));});
    child.stdout.on('data',bytes=>{output+=bytes.toString();const found=output.match(/http:\/\/127\.0\.0\.1:[0-9]+\//);if(found){clearTimeout(timer);resolve(found[0]);}});
  });
  const session=await fetch(url+'api/session');assert.equal(session.status,200);
  const response=await fetch(url+'api/allocate/preview',{method:'POST',headers:{'Content-Type':'application/json'},body:'{malformed-json'});
  assert.equal(response.status,500);
  assert.deepEqual(await response.json(),{error:'Preview request failed.'});
});
