const names=new Intl.Collator(undefined,{numeric:true});
const compare=(a,b)=>names.compare(a.name,b.name)||a.id.localeCompare(b.id);
const external=n=>n.kind==='customer'||n.kind==='internet';
const equipment=n=>!external(n);

export function topologyOverview(devices,links,{expandedRacks=new Set(),query='',mode='racks'}={}){
  if(mode==='devices')return {devices,links};
  const racks=new Map(),alias=new Map(),output=[];
  const q=query.trim().toLowerCase();
  for(const d of devices){
    if(d.kind!=='server'||d.rackId==null||expandedRacks.has(String(d.rackId))||q&&`${d.name} ${d.ip||''} ${d.customerName||''}`.toLowerCase().includes(q)){output.push(d);continue;}
    if(!racks.has(d.rackId))racks.set(d.rackId,[]);racks.get(d.rackId).push(d);
    alias.set(d.id,'rack-summary:'+d.rackId);
  }
  for(const [id,members]of racks){
    const first=members[0],on=members.filter(d=>d.status==='on').length,off=members.filter(d=>d.status==='off').length,broken=members.filter(d=>d.status==='broken').length;
    output.push({id:'rack-summary:'+id,name:first.rackName||'Rack '+id,kind:'server',rackId:id,rackName:first.rackName,u:0,isRackSummary:true,deviceIds:members.map(d=>d.id),summaryLabel:`${members.length} servers · ${on} On / ${off} Off${broken?' / '+broken+' Broken':''}`,customerName:members.map(d=>d.customerName||'').join(' ')});
  }
  // Retain every physical cable ID and its true endpoints for inspection. Only
  // the diagram endpoints change; expanded racks recover the original records.
  return {devices:output,links:links.map(l=>({...l,physicalSource:l.source,physicalTarget:l.target,source:alias.get(l.source)||l.source,target:alias.get(l.target)||l.target})).filter(l=>l.source!==l.target)};
}

export function compactTopology(graph){
  if(graph.grid||!graph.rackGroups.length)return graph;
  const grouped=new Set(graph.rackGroups.flatMap(g=>[...g.members,...g.access]));
  const core=graph.nodes.filter(n=>!grouped.has(n.id));
  const levels=[...new Set(core.map(n=>n.depth))].sort((a,b)=>a-b);
  const columns=3,gap=32,groupWidth=Math.max(246,...graph.rackGroups.map(g=>g.w));
  const width=Math.max(800,Math.min(columns,graph.rackGroups.length)*(groupWidth+gap)+gap,Math.min(6,core.length)*250+40);
  let y=40;
  for(const depth of levels){
    const layer=core.filter(n=>n.depth===depth).sort((a,b)=>a.x-b.x||compare(a,b));
    for(let i=0;i<layer.length;i+=6){
      const row=layer.slice(i,i+6);row.forEach((n,j)=>{n.x=(width-row.length*250)/2+j*250+18;n.y=y;});y+=140;
    }
  }
  y+=180;
  const nodes=new Map(graph.nodes.map(n=>[n.id,n]));
  for(let i=0;i<graph.rackGroups.length;i+=columns){
    let height=0;
    graph.rackGroups.slice(i,i+columns).forEach((group,j)=>{
      const x=gap+j*(groupWidth+gap),dx=x-group.x,dy=y-group.y;
      for(const id of [...group.members,...group.access]){const n=nodes.get(id);if(n){n.x+=dx;n.y+=dy;}}
      group.x=x;group.y=y;height=Math.max(height,group.h);
    });
    y+=height+140;
  }
  graph.width=width;graph.height=y;return graph;
}

// A live snapshot usually changes rates/power only. Compare the placement inputs
// directly, falling back to keyed lookup when the game enumerates in a new order.
export function sameTopology(previous,current,query=''){
  if(!previous||previous.devices.length!==current.devices.length||previous.links.length!==current.links.length)return false;
  function sameRows(before,after,matches){
    let index;
    return after.every((row,i)=>{
      if(before[i].id===row.id)return matches(before[i],row);
      index??=new Map(before.map(r=>[r.id,r]));
      const old=index.get(row.id);
      return !!old&&matches(old,row);
    });
  }
  return sameRows(previous.devices,current.devices,(a,b)=>a.kind===b.kind&&a.rackId===b.rackId&&a.u===b.u&&
      (a.kind!=='customer'||a.customerId===b.customerId)&&a.rackName===b.rackName&&
      (!query||a.name===b.name&&a.ip===b.ip&&a.customerName===b.customerName))&&
    sameRows(previous.links,current.links,(a,b)=>a.source===b.source&&a.target===b.target&&a.sourcePort===b.sourcePort&&a.targetPort===b.targetPort);
}

// For large networks, put whole racks in a grid with routing space on both
// sides of each column and above each row. No graph-wide obstacle search.
function rackGrid(nodes,edges){
  const racks=new Map(),unracked=[];
  for(const n of nodes.values()){
    if(n.rackId==null){unracked.push(n);continue;}
    if(!racks.has(n.rackId))racks.set(n.rackId,{id:n.rackId,name:n.rackName||'Rack '+n.rackId,items:[]});
    racks.get(n.rackId).items.push(n);
  }
  const groups=[...racks.values()].sort((a,b)=>names.compare(a.name,b.name));
  unracked.sort(compare);
  for(let i=0;i<unracked.length;i+=16)groups.push({id:'outside-'+i,name:'Unracked',items:unracked.slice(i,i+16)});
  // Keep the tallest cabinets together instead of leaving a full row of
  // empty space under every short neighbor of an unusually dense rack.
  groups.sort((a,b)=>Math.floor(b.items.length/10)-Math.floor(a.items.length/10));
  const step=688,columns=Math.ceil(Math.sqrt((groups.length*180+nodes.size*48)*1.95/step));
  let y=104;
  for(let i=0;i<groups.length;i+=columns){
    const row=groups.slice(i,i+columns);
    row.forEach((g,j)=>{
      g.x=64+j*step;g.y=y;g.w=560;g.h=48+Math.ceil(g.items.length/2)*96;
      g.items.sort((a,b)=>(b.u||0)-(a.u||0)||compare(a,b));
      g.items.forEach((n,k)=>{
        n.x=g.x+34+(k%2)*278;n.y=g.y+56+Math.floor(k/2)*96;
        n.group=i+j;n.column=k%2;n.connections=[];
      });
    });
    const height=Math.max(...row.map(g=>g.h));
    for(const g of row)g.tileHeight=height;
    y+=height+104;
  }
  edges.forEach((e,i)=>{
    const a=nodes.get(e.a),b=nodes.get(e.b);
    e.from=a.connections.length;e.to=b.connections.length;
    a.connections.push(i);b.connections.push(i);
  });
  return {grid:true,nodes:[...nodes.values()],edges,rackGroups:groups,width:columns*step,height:y};
}

export function topology(devices,links,{query='',adaptive=false}={}) {
  // A customer can have multiple physical wall connectors. Keep the native cable
  // endpoints intact while drawing one customer with all of its connections.
  const nodes=new Map(),aliases=new Map(),customers=new Map(),bundles=new Map();
  const connected=new Set(links.flatMap(l=>[l.source,l.target]));
  for(const d of devices.slice().sort((a,b)=>a.id.localeCompare(b.id))){
    if(!equipment(d)&&!connected.has(d.id))continue;
    const key=d.kind==='customer'&&Number.isInteger(d.customerId)&&d.customerId>=0?d.customerId:null;
    const existing=key===null?null:customers.get(key);
    if(existing){existing.members.push(d.id);aliases.set(d.id,existing.id);}
    else{const node={...d,members:[d.id],w:214,h:60};nodes.set(d.id,node);aliases.set(d.id,d.id);if(key!==null)customers.set(key,node);}
  }
  for(const link of links){
    const source=aliases.get(link.source),target=aliases.get(link.target);
    if(!nodes.has(source)||!nodes.has(target)||source===target)continue;
    const [a,b]=[source,target].sort(),key=JSON.stringify([a,b]);
    if(!bundles.has(key))bundles.set(key,{a,b,links:[]});bundles.get(key).links.push(link);
  }
  let edges=[...bundles.values()].sort((a,b)=>a.a.localeCompare(b.a)||a.b.localeCompare(b.b));
  const adjacent=new Map([...nodes.keys()].map(id=>[id,[]]));
  for(const e of edges){adjacent.get(e.a).push(e.b);adjacent.get(e.b).push(e.a);e.links.sort((a,b)=>a.id-b.id);}
  const largeNetwork=adaptive&&(nodes.size>180||edges.length>260);
  if(largeNetwork&&!query)return rackGrid(nodes,edges);
  const isolated=[...nodes.values()].filter(n=>!adjacent.get(n.id).length);
  const components=[],seen=new Set();
  for(const first of [...nodes.values()].sort(compare)){
    if(seen.has(first.id)||!adjacent.get(first.id).length)continue;
    const component=[],pending=[first.id];seen.add(first.id);
    for(let i=0;i<pending.length;i++){const id=pending[i];component.push(nodes.get(id));for(const peer of adjacent.get(id))if(!seen.has(peer)){seen.add(peer);pending.push(peer);}}
    components.push(component);
  }
  const depth=new Map();
  function distances(seeds,allowed){
    const result=new Map(seeds.map(id=>[id,0])),pending=[...seeds];
    for(let i=0;i<pending.length;i++)for(const peer of adjacent.get(pending[i]))if(allowed(peer)&&!result.has(peer)){result.set(peer,result.get(pending[i])+1);pending.push(peer);}
    return result;
  }
  for(const component of components){
    const network=component.filter(n=>n.kind!=='server'),networkIds=new Set(network.map(n=>n.id));
    const routers=network.filter(n=>n.kind==='router'),firewalls=network.filter(n=>n.kind==='firewall');
    if(routers.length&&firewalls.length){
      // Distance to the firewall boundary aligns both redundant upstream chains,
      // including a chain with no external cable attached yet.
      const up=distances(firewalls.map(n=>n.id),id=>networkIds.has(id)&&nodes.get(id).kind!=='router');
      const boundary=Math.max(0,...up.values());
      for(const [id,d]of up)depth.set(id,external(nodes.get(id))?0:boundary-d);
      const down=distances(routers.map(n=>n.id),id=>networkIds.has(id)&&!up.has(id));
      for(const [id,d]of down)depth.set(id,boundary+1+d);
    }
    const remaining=[];
    for(const first of network.slice().sort(compare)){
      if(depth.has(first.id))continue;
      if(remaining.some(s=>s.has(first.id)))continue;
      const segment=distances([first.id],id=>networkIds.has(id)&&!depth.has(id));
      const ids=[...segment.keys()],sources=ids.filter(id=>external(nodes.get(id)));
      if(sources.length){for(const [id,d]of distances(sources,id=>segment.has(id)))depth.set(id,d);continue;}
      remaining.push(segment);
    }
    for(const segment of remaining){
      const ids=[...segment.keys()];
      const access=ids.filter(id=>adjacent.get(id).some(peer=>nodes.get(peer).kind==='server'));
      const anchors=access.length?access:ids.filter(id=>['router','firewall'].includes(nodes.get(id).kind));
      if(anchors.length){
        const d=distances(anchors,id=>segment.has(id)),max=Math.max(...d.values());
        // An access switch with an unfinished uplink is not an upstream root.
        // Shared server NICs align its drawing with the other access switches;
        // they never become invented switch-to-switch cable connections.
        const peers=access.flatMap(id=>adjacent.get(id).filter(peer=>nodes.get(peer).kind==='server').flatMap(server=>adjacent.get(server))).filter(id=>depth.has(id));
        const end=peers.length?Math.max(...peers.map(id=>depth.get(id))):Math.max(max,...network.filter(n=>depth.has(n.id)).map(n=>depth.get(n.id)));
        for(const [id,value]of d)depth.set(id,end-value);
      }
      else for(const [id,d]of segment)depth.set(id,d);
    }
  }
  if(query){
    const q=query.toLowerCase(),matches=new Set([...nodes.values()].filter(n=>`${n.name} ${n.ip||''} ${n.rackName||''} ${n.customerName||''} ${n.kind}`.toLowerCase().includes(q)).map(n=>n.id)),visible=new Set(matches);
    for(const e of edges){if(matches.has(e.a))visible.add(e.b);if(matches.has(e.b))visible.add(e.a);}
    for(const [id]of nodes)if(!visible.has(id))nodes.delete(id);
    edges=edges.filter(e=>nodes.has(e.a)&&nodes.has(e.b));
    if(largeNetwork&&(nodes.size>48||edges.length>60)){
      const grid=rackGrid(nodes,edges);
      const first=grid.nodes.find(n=>n.rackName?.toLowerCase()===q)||nodes.get(matches.values().next().value);
      grid.matchRack=grid.rackGroups[first?.group]?.id;
      return grid;
    }
  }
  const visibleComponents=components.map(c=>c.filter(n=>nodes.has(n.id))).filter(c=>c.length).sort((a,b)=>Number(b.some(n=>n.kind==='firewall'))-Number(a.some(n=>n.kind==='firewall'))||compare(a.slice().sort(compare)[0],b.slice().sort(compare)[0]));
  const rackGroups=[];let offset=30,height=300;
  for(const component of visibleComponents){
    const network=component.filter(n=>n.kind!=='server'),levels=[...new Set(network.map(n=>depth.get(n.id)))].sort((a,b)=>a-b),layers=levels.map(level=>network.filter(n=>depth.get(n.id)===level).sort(compare));
    // A terminal switch may be a distribution leaf, an unused uplink or a
    // spare. Only observed server attachments in the same rack identify ToR.
    const rackAccess=network.filter(n=>n.kind==='switch'&&n.rackId!=null&&adjacent.get(n.id).some(id=>nodes.get(id)?.kind==='server'&&nodes.get(id).rackId===n.rackId));
    const byRack=new Map();for(const n of [...component.filter(n=>n.kind==='server'),...rackAccess]){const key=n.rackId??'unracked';if(!byRack.has(key))byRack.set(key,{id:key,name:n.rackName||(n.rackId!=null?'Rack '+n.rackId:'Unracked servers'),members:[],access:[]});byRack.get(key)[n.kind==='server'?'members':'access'].push(n);}
    const groups=[...byRack.values()].sort((a,b)=>a.name.localeCompare(b.name,undefined,{numeric:true}));
    groups.forEach(group=>group.w=Math.max(group.members.length>1?490:246,group.access.length*250+26));
    const groupWidth=groups.reduce((sum,g)=>sum+g.w+20,0)-20;
    const width=Math.max(300,...layers.map(l=>l.length*250+40),groupWidth+32);
    const rowY=[];let nextY=40;
    layers.forEach((layer,row)=>{
      // Reserve a cable fan-out band above rack headers and access switches.
      if(row>0&&layer.some(n=>rackAccess.includes(n)))nextY+=180;
      rowY[row]=nextY;
      layer.forEach((n,i)=>{n.depth=row;n.x=width/2+(i-(layer.length-1)/2)*250-n.w/2;n.y=nextY;});
      nextY+=116;
    });
    const anchors=new Map();let groupX=(width-groupWidth)/2;
    groups.forEach(group=>{
      group.x=groupX;groupX+=group.w+20;
      const last=group.access.length?Math.max(...group.access.map(n=>n.depth)):layers.length-1;
      const serverY=(rowY[last]??40)+116;
      group.y=group.access.length?Math.min(...group.access.map(n=>n.y))-38:serverY-38;
      group.members.sort((a,b)=>(b.u||0)-(a.u||0)||compare(a,b));
      group.members.forEach((n,j)=>{n.x=group.x+16+(j%2)*244;n.y=serverY+Math.floor(j/2)*92;n.depth=last+1;});
      group.h=Math.max(group.y+108,...group.members.map(n=>n.y+n.h+16),...group.access.map(n=>n.y+n.h+16))-group.y;
      group.access.sort(compare).forEach((n,j)=>anchors.set(n.id,group.x+group.w/2+(j-(group.access.length-1)/2)*250-n.w/2));
    });
    function pack(layer,targets){
      const row=layer.slice().sort((a,b)=>targets.get(a.id)-targets.get(b.id)||compare(a,b));
      const fixed=row.filter(n=>anchors.has(n.id));
      fixed.forEach(n=>n.x=anchors.get(n.id));
      const blocked=groups.filter(g=>row.some(n=>n.y+n.h>g.y&&n.y<g.y+g.h)).map(g=>({x:g.x,w:g.w}));
      if(fixed.length||blocked.length){
        // Rack anchors are constraints, not suggestions. Moving them to make
        // room for an unrelated switch detaches the node from its outline.
        for(const n of row.filter(n=>!anchors.has(n.id))){
          const target=targets.get(n.id),candidates=[Math.max(16,target),16,...blocked.flatMap(o=>[o.x-n.w-36,o.x+o.w+36])];
          n.x=candidates.filter(x=>x>=16&&blocked.every(o=>x+n.w+36<=o.x||x>=o.x+o.w+36)).sort((a,b)=>Math.abs(a-target)-Math.abs(b-target)||a-b)[0];
          blocked.push({x:n.x,w:n.w});
        }
        return;
      }
      // Distribute collision corrections equally. Pushing only to the right
      // makes every redundant tier drift farther sideways on each layout pass.
      const blocks=[];
      row.forEach((n,i)=>{
        blocks.push({first:i,last:i,sum:targets.get(n.id)-i*250,count:1});
        while(blocks.length>1){const b=blocks.at(-1),a=blocks.at(-2);if(a.sum/a.count<=b.sum/b.count)break;blocks.splice(-2,2,{first:a.first,last:b.last,sum:a.sum+b.sum,count:a.count+b.count});}
      });
      for(const block of blocks)for(let i=block.first;i<=block.last;i++)row[i].x=block.sum/block.count+i*250;
      const excess=Math.max(0,(row.at(-1)?.x??0)+214-(width-16));
      row.forEach(n=>n.x-=excess);
      const shift=Math.max(0,16-(row[0]?.x??16));row.forEach(n=>n.x+=shift);
    }
    for(let pass=0;pass<6;pass++){
      for(const row of [layers.slice().reverse(),layers].flat()){
        const targets=new Map(row.map(n=>{const peers=adjacent.get(n.id).filter(id=>nodes.has(id)).map(id=>nodes.get(id)).filter(p=>p.depth!==n.depth);return[n.id,anchors.get(n.id)??(peers.length?peers.reduce((sum,p)=>sum+p.x+p.w/2,0)/peers.length-n.w/2:n.x)];}));
        pack(row,targets);
      }
    }
    for(const n of component){n.x+=offset;height=Math.max(height,n.y+n.h+50);}
    for(const group of groups){group.x+=offset;rackGroups.push({...group,members:group.members.map(n=>n.id),access:group.access.map(n=>n.id)});height=Math.max(height,group.y+group.h+20);}
    offset+=Math.max(width,...component.map(n=>n.x-offset+n.w+16))+80;
  }
  // Uncabled equipment remains visible without inventing network connections.
  // Pack it by rack below the connected components rather than creating a
  // separate, full-width component for every offline device.
  const isolatedRacks=new Map();
  for(const n of isolated.filter(n=>nodes.has(n.id))){
    const key=(n.kind==='server'?'servers:':'equipment:')+(n.rackId??'unracked');
    if(!isolatedRacks.has(key))isolatedRacks.set(key,{id:'unconnected:'+key,name:n.rackName||(n.rackId!=null?'Rack '+n.rackId:'Unracked'),items:[]});
    isolatedRacks.get(key).items.push(n);
  }
  const shelves=[...isolatedRacks.values()].sort((a,b)=>a.name.localeCompare(b.name,undefined,{numeric:true}));
  let graphWidth=Math.max(300,offset-50);
  if(shelves.length){
    graphWidth=Math.max(graphWidth,Math.min(3,shelves.length)*530+40);
    const columns=Math.max(1,Math.floor((graphWidth-40)/530));
    let shelfY=components.length?height+40:40;
    for(let i=0;i<shelves.length;i+=columns){
      let rowHeight=0;
      for(const [j,g]of shelves.slice(i,i+columns).entries()){
        g.items.sort((a,b)=>(b.u||0)-(a.u||0)||compare(a,b));
        const x=30+j*530,w=g.items.length>1?490:246,h=34+Math.ceil(g.items.length/2)*86;
        g.items.forEach((n,k)=>Object.assign(n,{x:x+16+(k%2)*244,y:shelfY+44+Math.floor(k/2)*86,depth:0}));
        // Keep uncabled equipment visible and compact, but do not imply that
        // an unattached switch is ToR just because it has a rack position.
        if(g.items.some(n=>n.kind==='server'))rackGroups.push({id:g.id,name:g.name,x,y:shelfY,w,h,isolated:true,members:g.items.map(n=>n.id),access:[]});
        rowHeight=Math.max(rowHeight,h);
      }
      shelfY+=rowHeight+24;
    }
    height=Math.max(height,shelfY+20);
  }
  for(const e of edges)if(nodes.get(e.a).depth>nodes.get(e.b).depth)[e.a,e.b]=[e.b,e.a];
  return {nodes:[...nodes.values()],edges,width:graphWidth,height,rackGroups};
}
