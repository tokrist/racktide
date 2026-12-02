import http from 'node:http';
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const root=path.dirname(fileURLToPath(import.meta.url));
const port=Number(process.env.DEMO_PORT||8191),file=process.env.DEMO_SNAPSHOT||'snapshot.json';
const state=JSON.parse(await fs.readFile(path.join(root,file),'utf8'));
const allowed=new Set(await fs.readdir(path.join(root,'Web')));
const {currentCustomerRoute}=await import('./Web/ui.js');
http.createServer(async(req,res)=>{
 try{
  const url=new URL(req.url,'http://127.0.0.1');res.setHeader('Cache-Control','no-store');
  if(url.pathname.startsWith('/api/')){
   res.setHeader('Content-Type','application/json');let body='';for await(const chunk of req)body+=chunk;const b=body?JSON.parse(body):{};
   if(url.pathname==='/api/session')return res.end(JSON.stringify({token:'demo-only',instance:file,mode:'demo',version:'0.2.11'}));
   if(url.pathname==='/api/snapshot')return res.end(JSON.stringify(state));
   if(url.pathname==='/api/allocate/preview'){
    const target=state.devices.find(d=>d.id===b.serverId),customer=state.customers.find(c=>c.id===b.customerId);
    const scope=customer.scopes[0],ip=b.ip||(customer.id===1?'10.20.0.5':'10.40.0.5');
    const route=currentCustomerRoute(b.serverId,state).route;
    return res.end(JSON.stringify({ticket:'demo-only',summary:{type:'allocation',allocation:{serverId:target.id,customerId:customer.id,ip,appId:0,vlan:customer.id===1?1120:1240,routed:true,subnet:customer.id===1?'10.20.0.0/27':'10.40.0.0/27',ports:[80,443],skipped:3,path:route?.path||[],graph:route?.graph},before:{ip:target.ip,customerId:target.customerId}}}));
   }
   res.writeHead(403);return res.end(JSON.stringify({error:'This screenshot fixture does not apply changes.'}));
  }
  const name=url.pathname==='/'?'index.html':decodeURIComponent(url.pathname.slice(1));
  const base=name==='swap.html'?root:path.join(root,'Web');
  if(name!=='swap.html'&&!allowed.has(name)){res.writeHead(404);return res.end();}
  res.setHeader('Content-Type',name.endsWith('.html')?'text/html':name.endsWith('.js')?'application/javascript':name.endsWith('.css')?'text/css':name.endsWith('.png')?'image/png':'image/x-icon');
  const bytes=await fs.readFile(path.join(base,name));
  res.end(name==='style.css'&&file.startsWith('cabling-')?bytes.toString('utf8').replace('height:1150px;min-height:1150px','height:620px;min-height:620px'):bytes);
 }catch{res.writeHead(500,{'Content-Type':'application/json'});res.end(JSON.stringify({error:'Demo request failed.'}));}
}).listen(port,'127.0.0.1',()=>console.log(`Screenshot fixture: http://127.0.0.1:${port}/ — ${file}`));
