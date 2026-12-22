import http from 'node:http';
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import './prepare.mjs';
import {makeWorld,makePlan,defaultPresets} from './cableflow-world.mjs';
const root=path.dirname(fileURLToPath(import.meta.url)),repo=path.resolve(root,'../../..');
const web=path.join(repo,'src/CableFlow/Planner/Web'),out=path.join(repo,'artifacts/cableflow-captures');
const consoleWeb=path.join(root,'Web');
const consoleFiles=new Set(await fs.readdir(consoleWeb));
const snapshot=JSON.parse(await fs.readFile(path.join(root,'snapshot.json'),'utf8'));
const catalog=JSON.parse(await fs.readFile(path.join(repo,'mods.json'),'utf8'));
snapshot.version=catalog.mods.find(mod=>mod.id==='console').version;
const world=makeWorld();let plan=null,planId='',sequence=0;
const rules={'spine-a':{media:['Fibre','QFibre'],customer:false,internal:true},'customer-lane':{media:['Fibre'],customer:true,internal:false}};
for(const [i,preset] of defaultPresets.filter(p=>['Fibre','QFibre'].includes(p.medium)).entries()){
 for(const lane of [i+1,12-i]){
  rules['demo-lane:spine-a/'+lane]={media:[preset.medium],role:preset.role,customer:false,internal:true,sameSide:true};
 }
}
const names=new Set(['20-cableflow-planner.jpg','21-cableflow-wiring-preview.jpg','22-cableflow-route-editor.jpg','23-cableflow-overhead.jpg','24-cableflow-presets.jpg','25-cableflow-console.jpg','26-cableflow-ports.jpg','27-cableflow-lanes.jpg','28-cableflow-review.jpg','29-cableflow-presets.jpg']);
const files=new Set(['index.html','app.js','style.css','review.js','route-editor.js','map-view.js','workspace.js','overhead-map.js']);
await fs.mkdir(out,{recursive:true});
const json=(res,value,code=200)=>{res.writeHead(code,{'Content-Type':'application/json'});res.end(JSON.stringify(value));};
export const server=http.createServer(async(req,res)=>{
 try{
  const url=new URL(req.url,'http://127.0.0.1:8193');res.setHeader('Cache-Control','no-store');
  if(req.headers.host!=='127.0.0.1:'+server.address().port)return json(res,{error:'Loopback fixture only'},403);
  if(url.pathname==='/stage'){res.setHeader('Content-Type','text/html');return res.end('<!doctype html><title>CableFlow screenshot stage</title><style>body{margin:0;background:#18212c}iframe{display:block;width:1440px;height:1100px;border:0;color-scheme:dark}</style><iframe id="app" title="RackTide Console" src="/#cabling"></iframe>');}
  if(url.pathname==='/export'){res.setHeader('Content-Type','text/html');return res.end('<!doctype html><title>Save screenshot</title><form method="post" action="/save-capture"><label>Filename<select name="name">'+[...names].map(n=>`<option>${n}</option>`).join('')+'</select></label><label>JPEG base64<textarea name="image"></textarea></label><button>Save screenshot</button></form>');}
  let raw='';if(req.method==='POST')for await(const chunk of req){raw+=chunk;if(raw.length>8_000_000)throw Error('Oversized request');}
  if(url.pathname==='/save-capture'&&req.method==='POST'){
   const form=new URLSearchParams(raw),name=form.get('name'),data=Buffer.from(form.get('image')||'','base64');
   if(!names.has(name)||data.length<1000||data.length>5_000_000||data[0]!==255||data[1]!==216)throw Error('Invalid capture');
   await fs.writeFile(path.join(out,name),data);res.setHeader('Content-Type','text/html');return res.end('<p>Screenshot saved.</p><a href="/export">Save another screenshot</a>');
  }
  if(url.pathname==='/api/session')return json(res,{token:'fictional-console-only',mode:'demo',instance:'console-cabling-demo',version:snapshot.version,cablingAvailable:true});
  if(url.pathname==='/api/snapshot')return json(res,snapshot);
  if(url.pathname.startsWith('/api/'))return json(res,{error:'Screenshot fixture: game writes are disabled.'},403);
  const cablingPath=url.pathname.startsWith('/cableflow/')?url.pathname.slice('/cableflow'.length):null;
  if(cablingPath?.startsWith('/api/')){
   const b=raw?JSON.parse(raw):{};
   if(cablingPath==='/api/session')return json(res,{token:'fictional-preview-only'});
   if(cablingPath==='/api/rule'){if(b.inherit)delete rules[b.id];else rules[b.id]=b.rule;return json(res,{ok:true});}
   if(cablingPath==='/api/state')return json(res,{ready:true,busy:false,status:plan?'Wiring preview ready.':`Captured ${world.devices.length} devices and ${world.wires.length} cables.`,revision:1,...(url.searchParams.get('world')==='1'?{}:{world}),rules,presets:defaultPresets,orphanedRules:[],plan,planId,expires:plan?new Date((Number(process.env.DEMO_FIXED_TIME)||Date.now())+90_000).toISOString():null});
   if(cablingPath==='/api/capture')return json(res,{});
   // The demo's distribution pair is shared by the source and target racks.
   if(cablingPath==='/api/template-peers')return json(res,{});
   if(cablingPath==='/api/route-preview')return json(res,{wire:makePlan(world,[b.wire]).wires[0]});
   if(cablingPath==='/api/template'||cablingPath==='/api/preview'){plan=makePlan(world,b.wires);planId='demo-'+(++sequence);return json(res,{});}
   return json(res,{error:'Screenshot fixture: game writes are disabled.'},403);
  }
  const name=(cablingPath??url.pathname)==='/'?'index.html':(cablingPath??url.pathname).slice(1);
  if(!(cablingPath?files:consoleFiles).has(name)){res.writeHead(404);return res.end();}
  res.setHeader('Content-Type',name.endsWith('.html')?'text/html':name.endsWith('.js')?'application/javascript':'text/css');
  res.end(await fs.readFile(path.join(cablingPath?web:consoleWeb,name)));
 }catch{json(res,{error:'Demo request failed'},400);}
}).listen(Number(process.env.CABLEFLOW_DEMO_PORT||8193),'127.0.0.1',()=>console.log(`CableFlow demo http://127.0.0.1:${server.address().port}/stage`));
