// Explicit UI fixture server. Does not read game files, load the mod or contact the game.
import http from 'node:http';
import fs from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
import {currentCustomerRoute,supportsPower} from './Web/ui.js';
const root=path.dirname(fileURLToPath(import.meta.url));
const port=Number(process.env.RACKPILOT_QA_PORT||8179);
const racks=[{id:1,name:'R01',scene:'Main Hall',x:0,z:0},{id:2,name:'R02',scene:'Main Hall',x:3,z:0},{id:3,name:'R03',scene:'Main Hall',x:6,z:0}].map(r=>({...r,slots:Array.from({length:42},(_,i)=>({index:41-i,uid:r.id*100+41-i,y:42-i,used:false}))}));
const devices=[];
function add(id,name,kind,rackId,u,height,ip='',customerId=-1,serverType=-1,status='on'){
  const d={id,name,kind,rackId,u,height,row:43-u-height,slot:u-1,handle:devices.length+1,ip,customerId,serverType,appId:0,status};devices.push(d);
  for(let i=d.row;i<d.row+height;i++)if(racks[rackId-1].slots[i])racks[rackId-1].slots[i].used=true;
}
add('fw-1','Edge Firewall','firewall',1,40,2);add('rt-1','Core Router','router',1,36,2);add('sw-1','Core Switch 01','switch',1,32,1);add('sw-2','Access Switch 02','switch',2,42,1);add('sw-3','Access Switch 03','switch',3,42,1);
for(let r=1;r<=3;r++)for(let n=0;n<4;n++)add(`srv-${r}-${n}`,`${r===1?'Atlas':r===2?'Nimbus':'Orion'} System X ${n+1}`,'server',r,27-n*4,2,n===3?'':`10.${r}.0.${n+2}`,r,0,r===3&&n===2?'broken':'on');
devices.push({id:'cb-1',name:'Atlas Digital',kind:'Customer',customerId:1},{id:'cb-2',name:'Nimbus Cloud',kind:'Customer',customerId:2},{id:'cb-3',name:'Orion Labs',kind:'Customer',customerId:3});
const customers=['Atlas Digital','Nimbus Cloud','Orion Labs'].map((name,i)=>({id:i+1,name,scopes:[{appId:0,vlan:101+i,cidr:`10.${i+1}.0.0/27`,serverType:0,capacity:29}]}));
let linkId=1;const links=[];const link=(source,target)=>links.push({id:linkId++,source,target,speed:100});
link('cb-1','fw-1');link('cb-2','fw-1');link('cb-3','fw-1');link('fw-1','rt-1');link('rt-1','sw-1');link('sw-1','sw-2');link('sw-1','sw-3');
for(const d of devices.filter(d=>d.kind==='server'))link('sw-'+d.rackId,d.id);
const routers=[{id:'rt-1',name:'Core Router',asn:65001,subnets:[{vlan:110,cidr:'172.16.10.0/27'}],routes:[{id:1,sourceVlan:110,sourceIp:'172.16.10.0/27',targetVlan:101,targetIp:'10.1.0.0/27'}]}];
const firewalls=[{id:'fw-1',name:'Edge Firewall',clusterIp:'',rules:[{index:0,port:0,source:'10.1.0.0/27',destination:'0.0.0.0/0',networkPort:443,protocol:'Both',bidirectional:true,allow:true},{index:1,port:1,source:'0.0.0.0/0',destination:'10.2.0.0/27',networkPort:22,protocol:'TCP',bidirectional:false,allow:false}]}];
const ports=devices.filter(d=>['router','firewall','switch'].includes(d.kind)).flatMap(d=>Array.from({length:8},(_,port)=>({deviceId:d.id,port,deniedVlans:port===7?[101,102]:[]})));
const started=Date.now();
for(const [i,d]of devices.entries()){d.kind=d.kind.toLowerCase();d.model=d.name;d.color=d.kind==='server'?(i%2?'#e5bf51':'#5899d0'):'#b6c8dd';d.remainingSeconds=d.handle?3600*(i%3===0?2:i%3===1?10:48):-1;d.ratedSeconds=72*3600;d.lifetimeStatus=d.status==='broken'||d.remainingSeconds/d.ratedSeconds<=.1?'critical':d.remainingSeconds/d.ratedSeconds<=.25?'warning':'healthy';d.vlan=d.customerId>=0?100+d.customerId:null;d.placementSource='fixture';}
for(const l of links){l.media=l.id%3===0?'QFibre':l.id%3===1?'UTP':'Fibre';l.speedGbps=l.media==='UTP'?1:l.media==='Fibre'?10:25;l.currentGbps=.002;l.sourcePort=l.id%8;l.targetPort=0;l.lengthMeters=3.4;}
for(const p of ports){const l=links.find(l=>l.source===p.deviceId&&l.sourcePort===p.port);p.mode='deny';p.vlans=p.deniedVlans;p.deniedCount=p.vlans.length;p.peerId=l?.target;p.cableId=l?.id;p.media=l?.media||'Unknown';p.speedGbps=l?.speedGbps||1;p.role=l?(devices.find(d=>d.id===l.target)?.kind==='server'?'access':'uplink'):'unused';p.expectedVlan=p.role==='access'?devices.find(d=>d.id===l.target).vlan:null;p.automatic=p.role==='access';if(p.expectedVlan){p.mode='allow';p.vlans=[p.expectedVlan];p.deniedCount=4093;}}
const state=process.env.RACKPILOT_QA_SNAPSHOT?JSON.parse(await fs.readFile(process.env.RACKPILOT_QA_SNAPSHOT,'utf8')):{version:'0.2.3',ready:true,stamp:'fixture',scene:'Main Hall',racks,devices,customers,routers,firewalls,ports,links,vlans:customers.map(c=>({id:100+c.id,name:c.name})),paused:false};
let pending=null;
const server=http.createServer(async(req,res)=>{
  try{
    const url=new URL(req.url,'http://127.0.0.1:8179');res.setHeader('Cache-Control','no-store');
    if(url.pathname.startsWith('/api/')){
      res.setHeader('Content-Type','application/json; charset=utf-8');let body='';for await(const part of req)body+=part;const b=body?JSON.parse(body):{};
      let output;
      if(url.pathname==='/api/session')output={token:'fixture-only',instance:'fixture',mode:'demo',version:'0.2.0'};
      else if(url.pathname==='/api/snapshot')output={...state,devices:state.devices.map(d=>({...d,remainingSeconds:d.remainingSeconds<0?-1:Math.max(0,d.remainingSeconds-Math.floor((Date.now()-started)/1000))}))};
      else if(['/api/server/power','/api/device/power'].includes(url.pathname)){
        const target=state.devices.find(d=>d.id===b.deviceId&&supportsPower(d));
        if(!target||typeof b.on!=='boolean'||(target.status==='broken'&&b.on))throw new Error('Invalid fixture power command.');
        const status=b.on?'on':'off';target.status=status;state.stamp+='-power';output={ok:true,status,changed:true,message:b.on?'Device turned on.':'Device turned off.'};
      }
      else if(url.pathname==='/api/allocate/preview'){
        const target=state.devices.find(d=>d.id===b.serverId),chosen=state.customers.find(c=>c.id===b.customerId),scope=chosen?.scopes?.[0];
        if(b.ip&&state.devices.some(d=>d.kind==='server'&&d.id!==b.serverId&&d.ip===b.ip))throw new Error('This IP address is already assigned to another server, including powered-off servers.');
        const route=currentCustomerRoute(b.serverId,{...state,devices:state.devices.map(d=>d===target?{...d,customerId:b.customerId}:d)});
        const allocation={serverId:b.serverId,customerId:b.customerId,ip:b.ip||`10.${b.customerId}.0.5`,appId:0,vlan:scope?.vlan??100+b.customerId,routed:false,subnet:scope?.cidr??`10.${b.customerId}.0.0/27`,ports:[80,443],skipped:3,path:route.route?.path||[]};
        output={ticket:'fixture',summary:{type:'allocation',allocation,before:{ip:target?.ip||'',customerId:target?.customerId??-1}}};pending={...b,allocation};
      }else if(url.pathname==='/api/change/preview'){
        const target=state.devices.find(d=>d.id===b.deviceId);
        output={ticket:'fixture',summary:b.operation==='server.unassign'?{type:'unassignment',title:'Remove assignment',device:target.name,before:{ip:target.ip,customerId:target.customerId},after:{automaticAccessPorts:state.ports.filter(p=>p.peerId===target.id&&p.automatic)}}:{type:'rule',title:b.operation,device:target?.name,before:{message:'Current fixture settings'},after:b}};pending=b;
      }
      else if(url.pathname==='/api/apply'){
        if(pending?.allocation){const d=state.devices.find(d=>d.id===pending.serverId);d.ip=pending.allocation.ip;d.customerId=pending.customerId;d.appId=0;d.vlan=pending.allocation.vlan;state.stamp+='-allocation';}
        if(pending?.operation==='server.unassign'){const d=state.devices.find(d=>d.id===pending.deviceId);d.ip='';d.customerId=-1;d.appId=-1;d.vlan=null;state.stamp+='-unassign';}
        if(pending?.operation==='cable.media'){const l=state.links.find(l=>l.id===pending.cableId);l.media=pending.medium==='automatic'?'Unknown':pending.medium;l.mediaSource=pending.medium==='automatic'?'missing':'user';state.stamp+='-media';}
        output={ok:true,message:'Fixture operation completed. The game was not changed.'};pending=null;
      }else{res.statusCode=404;output={error:'Unknown fixture endpoint'};}
      res.end(JSON.stringify(output));return;
    }
    const file=({'/':'index.html','/index.html':'index.html','/app.js':'app.js','/ui.js':'ui.js','/layout.js':'layout.js','/columns.js':'columns.js','/theme.js':'theme.js','/topology.js':'topology.js','/style.css':'style.css','/brand.png':'brand.png','/favicon.ico':'favicon.ico'})[url.pathname];
    if(!file){res.writeHead(404);res.end();return;}
    res.setHeader('Content-Type',file.endsWith('.js')?'application/javascript':file.endsWith('.css')?'text/css':file.endsWith('.png')?'image/png':file.endsWith('.ico')?'image/x-icon':'text/html; charset=utf-8');
    res.end(await fs.readFile(path.join(root,'Web',file)));
  }catch{res.writeHead(500,{'Content-Type':'application/json; charset=utf-8'});res.end(JSON.stringify({error:'Preview request failed.'}));}
});
server.listen(port,'127.0.0.1',()=>console.log(`RackPilot UI QA: http://127.0.0.1:${server.address().port}/ (explicit demo data)`));
