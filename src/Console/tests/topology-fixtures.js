// Deterministic, fictional networks: no rack names or IDs from a user's save.
export function denseTopology(seed=1,racks=12){
  let value=seed;const random=()=>((value=(value*1664525+1013904223)>>>0)/2**32);
  const devices=[],links=[];
  const add=(id,kind,rackId=null)=>{const n={id,kind,name:`${kind} ${id}`,rackId,rackName:rackId===null?'':`Cabinet ${rackId}`,status:random()<.2?'off':'on',u:47,handle:devices.length+1};devices.push(n);return id;};
  const wire=(a,b,count=2)=>{for(let i=0;i<count;i++){const reverse=random()<.5;links.push({id:links.length+1,source:reverse?b:a,target:reverse?a:b,media:'Fibre',speedGbps:25,currentGbps:.9});}};
  const roots=[add('external-a','customer'),add('external-b','customer')];
  let previous=roots;
  for(const [tier,kind]of ['switch','firewall','router','switch'].entries()){
    const next=[add(`tier-${tier}-a`,kind),add(`tier-${tier}-b`,kind)];
    for(const a of previous)for(const b of next)wire(a,b);previous=next;
  }
  for(let rack=0;rack<racks;rack++){
    const rackId=seed*100+rack,access=[add(`rack-${rack}-a`,'switch',rackId),add(`rack-${rack}-b`,'switch',rackId)];
    for(const [i,a]of access.entries())if(!(rack%3===0&&i===1))for(const p of previous)wire(p,a);
    const count=1+Math.floor(random()*10);
    for(let i=0;i<count;i++){const server=add(`rack-${rack}-server-${i}`,'server',rackId);devices.at(-1).u=40-i*3;for(const a of access)wire(a,server,1);}
    // A terminal network switch is not necessarily a server-facing ToR.
    const leaf=add(`rack-${rack}-leaf`,'switch',rackId);wire(previous[rack%2],leaf);
    if(rack%4===0){add(`rack-${rack}-spare`,'switch',rackId);add(`rack-${rack}-uncabled-server`,'server',rackId);}
  }
  return {devices,links};
}
