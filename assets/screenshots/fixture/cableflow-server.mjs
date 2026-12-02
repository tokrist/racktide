import http from 'node:http';
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {makeWorld,makePlan,defaultPresets} from './cableflow-world.mjs';
const root=path.dirname(fileURLToPath(import.meta.url)),repo=path.resolve(root,'../../..');
const web=path.join(repo,'src/CableFlow/Planner/Web'),out=path.join(repo,'artifacts/cableflow-captures');
const world=makeWorld();let plan=null,planId='',sequence=0;
const rules={'spine-a':{media:['Fibre','QFibre'],customer:false,internal:true},'customer-lane':{media:['Fibre'],customer:true,internal:false}};
const names=new Set(['20-cableflow-planner.jpg','21-cableflow-wiring-preview.jpg','22-cableflow-route-editor.jpg','23-cableflow-overhead.jpg','24-cableflow-presets.jpg']);
const files=new Set(['index.html','app.js','style.css','route-editor.js']);
await fs.mkdir(out,{recursive:true});
const json=(res,value,code=200)=>{res.writeHead(code,{'Content-Type':'application/json'});res.end(JSON.stringify(value));};
http.createServer(async(req,res)=>{
 try{
  const url=new URL(req.url,'http://127.0.0.1:8193');res.setHeader('Cache-Control','no-store');
  if(req.headers.host!=='127.0.0.1:8193')return json(res,{error:'Loopback fixture only'},403);
  if(url.pathname==='/stage'){res.setHeader('Content-Type','text/html');return res.end('<!doctype html><title>CableFlow screenshot stage</title><style>body{margin:0;background:#18212c}iframe{display:block;width:1440px;height:1100px;border:0;color-scheme:dark}</style><iframe id="app" title="CableFlow" src="/"></iframe>');}
  if(url.pathname==='/export'){res.setHeader('Content-Type','text/html');return res.end('<!doctype html><title>Save screenshot</title><form method="post" action="/save-capture"><label>Filename<select name="name">'+[...names].map(n=>`<option>${n}</option>`).join('')+'</select></label><label>JPEG base64<textarea name="image"></textarea></label><button>Save screenshot</button></form>');}
  let raw='';if(req.method==='POST')for await(const chunk of req){raw+=chunk;if(raw.length>8_000_000)throw Error('Oversized request');}
  if(url.pathname==='/save-capture'&&req.method==='POST'){
   const form=new URLSearchParams(raw),name=form.get('name'),data=Buffer.from(form.get('image')||'','base64');
   if(!names.has(name)||data.length<1000||data.length>5_000_000||data[0]!==255||data[1]!==216)throw Error('Invalid capture');
   await fs.writeFile(path.join(out,name),data);res.setHeader('Content-Type','text/html');return res.end('<p>Screenshot saved.</p><a href="/export">Save another screenshot</a>');
  }
  if(url.pathname.startsWith('/api/')){
   const b=raw?JSON.parse(raw):{};
   if(url.pathname==='/api/session')return json(res,{token:'fictional-preview-only'});
   if(url.pathname==='/api/state')return json(res,{ready:true,busy:false,status:plan?'Wiring preview ready.':`Captured ${world.devices.length} devices and ${world.wires.length} cables.`,revision:1,...(url.searchParams.get('world')==='1'?{}:{world}),rules,presets:defaultPresets,orphanedRules:[],plan,planId,expires:plan?new Date(Date.now()+90_000).toISOString():null});
   if(url.pathname==='/api/capture')return json(res,{});
   if(url.pathname==='/api/template'||url.pathname==='/api/preview'){plan=makePlan(world,b.wires);planId='demo-'+(++sequence);return json(res,{});}
   return json(res,{error:'Screenshot fixture: game writes are disabled.'},403);
  }
  const name=url.pathname==='/'?'index.html':url.pathname.slice(1);
  if(!files.has(name)){res.writeHead(404);return res.end();}
  res.setHeader('Content-Type',name.endsWith('.html')?'text/html':name.endsWith('.js')?'application/javascript':'text/css');
  res.end(await fs.readFile(path.join(web,name)));
 }catch{json(res,{error:'Demo request failed'},400);}
}).listen(8193,'127.0.0.1',()=>console.log('CableFlow demo: http://127.0.0.1:8193/stage — no game connection; screenshots in artifacts/cableflow-captures'));
