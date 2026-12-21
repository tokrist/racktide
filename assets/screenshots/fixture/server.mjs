import http from 'node:http';
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const root=path.dirname(fileURLToPath(import.meta.url));
const port=Number(process.env.DEMO_PORT||8191),file=process.env.DEMO_SNAPSHOT||'snapshot.json';
const state=JSON.parse(await fs.readFile(path.join(root,file),'utf8'));
const catalog=JSON.parse(await fs.readFile(path.join(root,'../../../mods.json'),'utf8'));
state.version=catalog.mods.find(mod=>mod.id==='console').version;
// Fictional two-row access switch, viewed from the cable side. The VLAN
// example needs actual socket anchors instead of the legacy port list.
if(file==='snapshot.json'){
 const access=state.devices.find(d=>d.id==='access-a');
 access.model='16 × RJ45 + 4 × SFP';
 state.ports=state.ports.filter(p=>p.deviceId!==access.id||p.port<20);
 for(const p of state.ports.filter(p=>p.deviceId===access.id)){
  const source=p.port;
  p.port=source<4?source+16:source>=16?source-16:source;
  const optical=p.port>=16, col=optical?14+p.port%2:p.port%8+Math.floor(p.port%8/4)*2;
  const row=optical?Math.floor((p.port-16)/2):Math.floor(p.port/8);
  p.socket={x:col*.018,y:-row*.018,z:-.2,kind:optical?'SFP':'RJ45'};
  if(!optical)continue;
  const link=state.links.find(l=>l.id===p.cableId);
  link.targetPort=p.port;
  for(const entry of [link,...state.ports.filter(port=>port.cableId===p.cableId)]){
   entry.media='Fibre';entry.speedGbps=10;
  }
 }
}
const allowed=new Set(await fs.readdir(path.join(root,'Web')));
const {currentCustomerRoute}=await import('./Web/ui.js');
export const server=http.createServer(async(req,res)=>{
 try{
  const url=new URL(req.url,'http://127.0.0.1');res.setHeader('Cache-Control','no-store');
  if(url.pathname.startsWith('/api/')){
   res.setHeader('Content-Type','application/json');let body='';for await(const chunk of req)body+=chunk;const b=body?JSON.parse(body):{};
   if(url.pathname==='/api/session')return res.end(JSON.stringify({token:'demo-only',instance:file,mode:'demo',version:state.version}));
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
  res.end(await fs.readFile(path.join(base,name)));
 }catch{res.writeHead(500,{'Content-Type':'application/json'});res.end(JSON.stringify({error:'Demo request failed.'}));}
}).listen(port,'127.0.0.1',()=>console.log(`Screenshot fixture http://127.0.0.1:${server.address().port}/`));
