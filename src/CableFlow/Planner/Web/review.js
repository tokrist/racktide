'use strict';
// Review every input, including a rejected connection with no priced wire yet.
const CableFlowReview=(()=>{
  const same=(a,b)=>a.a===b.a&&a.b===b.b;
  const copy=r=>({...r,via:[...r.via||[]]});
  function requests(plan){return (plan.requests||plan.wires.map(w=>({a:w.a,b:w.b,color:w.color,medium:w.medium,referenceCable:w.referenceCable,via:w.via,exactRoute:w.exactRoute,role:w.role}))).map(copy);}
  function rows(plan){
    const inputs=requests(plan),used=new Set();
    return inputs.map((request,index)=>{
      const review=plan.reviews?.find(r=>r.requestIndex===index);
      let wireIndex=review?.wireIndex;
      if(!review)wireIndex=plan.wires.findIndex((w,i)=>!used.has(i)&&same(w,request));
      const wire=Number.isInteger(wireIndex)&&wireIndex>=0?plan.wires[wireIndex]:null;if(wire)used.add(wireIndex);
      const prefix=request.a+' ↔ '+request.b+': ';
      const error=review?.error||(!wire?(plan.errors||[]).find(e=>e.startsWith(prefix))?.slice(prefix.length):'')||'';
      const skipped=review?.skipped||!wire&&!error&&(plan.skipped||[]).some(e=>e.startsWith(prefix));
      return {request,index,wire,error,skipped,problem:review?.problem||null};
    }).filter(row=>!row.skipped);
  }
  function effective(world,request){
    const ref=world.wires.find(w=>w.id===request.referenceCable),a=world.ports.find(p=>p.id===request.a),b=world.ports.find(p=>p.id===request.b);
    return {medium:request.medium??ref?.medium??(a&&(a.moduleId>=0||a.family<0)?a.medium:b?.medium),color:request.color??ref?.color??'#0000FF',role:request.role??'Any'};
  }
  function compatibleMedia(world,request){
    const carries=(p,m)=>p&&(p.family<0||p.moduleId>=0?p.medium===m:world.modules.some(s=>s.family===p.family&&s.medium===m));
    const a=world.ports.find(p=>p.id===request.a),b=world.ports.find(p=>p.id===request.b);
    return ['UTP','Fibre','QFibre','FC'].filter(m=>carries(a,m)&&carries(b,m));
  }
  function edit(world,request,patch){
    const result={...copy(request),medium:patch.medium,color:patch.color,role:patch.role};
    // A reference carries its own medium and speed requirement. Keep explicit
    // waypoints, but do not retain an incompatible reference after a type edit.
    const reference=world.wires.find(w=>w.id===request.referenceCable);
    if(result.medium!==effective(world,request).medium&&reference?.medium!==result.medium)result.referenceCable=null;
    return result;
  }
  function syncDraft(draft,before,after){
    return draft.flatMap(r=>before.some(old=>same(old,r))?after.filter(next=>same(next,r)).slice(0,1).map(copy):[copy(r)]);
  }
  return {requests,rows,effective,compatibleMedia,edit,syncDraft};
})();
