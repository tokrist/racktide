const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');

const source=fs.readFileSync(path.join(__dirname,'../Planner/Web/route-editor.js'),'utf8');
function editor(){
  const calls=[],updates=[],timers=new Set();
  const element={value:'auto',open:true,addEventListener(){},close(){this.open=false;}};
  const context=vm.createContext({
    AbortController,guard:fn=>fn,$:()=>element,
    setTimeout(fn){timers.add(fn);return fn;},
    clearTimeout(fn){timers.delete(fn);},
    requestJson(endpoint,body,signal){
      return new Promise(resolve=>calls.push({endpoint,body,signal,resolve}));
    },
    record:(result,pending=false)=>updates.push({result,pending})
  });
  const api=vm.runInContext(source+`
    showRoutePreview=record;fitRoute=()=>{};
    routeEdit={request:{a:'port-a',b:'port-b'},via:[],revision:3,settings:1,planId:'review'};
    ({edit:routeEdit,redraw:redrawEditedRoute,invalidate:invalidateRoute});
  `,context);
  function runTimer(){
    assert.equal(timers.size,1);
    const [fn]=timers;timers.delete(fn);return fn();
  }
  return {...api,runTimer,timers,element,calls,updates};
}

test('Preview labels use the physical ends, even for an old route outside the candidate bank',()=>{
  const row={addEventListener(){}},mode={value:'auto',addEventListener(){}};
  const labels={panel:'5',eligible:'A4',foreign:'A7'};
  const context=vm.createContext({
    world:{},guard:fn=>fn,$:id=>id==='#route-pins'?row:id==='#route-mode'?mode:{addEventListener(){}},
    CableFlowHooks:{get:(_,id)=>labels[id]&&{label:labels[id]}}
  });
  const render=vm.runInContext(source+`
    routeEdit={ends:[{key:'startHook',name:'Start',ids:['panel']},{key:'endHook',name:'End',ids:['eligible']}],
      holders:new Map([['guide',{rackId:'r'}]])};
    holders=>{routeEdit.wire={holders};renderEndpointPins()}
  `,context);
  render(['panel','eligible','foreign','guide']);
  assert.match(row.innerHTML,/Start hook · Auto 5/);
  assert.match(row.innerHTML,/End hook · Auto A7/);
  render(['panel','eligible','guide']);
  assert.match(row.innerHTML,/End hook · Auto A4/);
  render(['panel','eligible','clip','guide']);
  assert.match(row.innerHTML,/End hook · No numbered hook/);
  mode.value='exact';
  render(['guide','eligible','panel']);
  assert.match(row.innerHTML,/Start hook · A4/);
  assert.match(row.innerHTML,/End hook · 5/);
  assert.doesNotMatch(row.innerHTML,/data-pick-end/);
});

test('Rapid waypoint edits debounce and late responses cannot overwrite a newer route',async()=>{
  const q=editor();
  q.redraw();
  q.edit.via.push('a');q.redraw();
  const first=q.runTimer();
  q.edit.via.push('b');q.redraw();
  assert(q.calls[0].signal.aborted);
  assert(q.updates.at(-1).pending);
  const last=q.runTimer();
  assert.equal(q.calls[0].endpoint,'route-preview');
  assert.deepEqual([...q.calls[0].body.wire.via],['a']);
  assert.deepEqual([...q.calls[1].body.wire.via],['a','b']);
  assert.equal(q.calls[1].body.planId,'review');
  q.calls[1].resolve({wire:'latest'});await last;
  q.calls[0].resolve({wire:'stale'});await first;
  assert.deepEqual(q.updates.filter(x=>!x.pending),[{result:{wire:'latest'},pending:false}]);
});

test('A new capture, rule change or replaced review invalidates pending route edits',async()=>{
  const current={ready:true,revision:3,routeSettings:1,planId:'review'};
  for(const change of [{ready:false},{revision:4},{routeSettings:2},{planId:'other'}]){
    const q=editor();q.redraw();const pending=q.runTimer();
    q.invalidate(current);assert(q.element.open);
    q.invalidate({...current,...change});
    assert(!q.element.open);assert(q.calls[0].signal.aborted);
    q.calls[0].resolve({wire:'old'});await pending;
    assert(q.updates.every(x=>x.pending));
  }
});

test('Exact mode without any holders clears the old path without asking the planner',()=>{
  const q=editor();
  q.redraw();q.element.value='exact';q.redraw();
  assert.equal(q.timers.size,0);
  assert.match(q.updates.at(-1).result.error,/exact route/);
});

test('The route editor targets the effective rule and clears it on a new preview',()=>{
  const elements=new Map();
  function $(selector){
    if(!elements.has(selector))elements.set(selector,{
      addEventListener(type,fn){this[type]=fn;},classList:{toggle(){}},setAttribute(){}
    });
    return elements.get(selector);
  }
  const edits=[];
  const show=vm.runInNewContext(source+`
    renderStops=renderLaneList=renderRoute=()=>{};
    routeEdit={holders:new Map([['clip',{position:{x:1,y:3,z:2}}]])};
    showRoutePreview;
  `,{$,guard:fn=>fn,describeRestriction:(_,error)=>error,openRestriction:(...args)=>edits.push(args)});
  const button=$('#route-rule');
  for(const ruleId of ['lane-id','piece-id','hook-id']){
    show({problem:{kind:'class',holder:'clip',ruleId,reached:[]}});
    assert.equal(button.hidden,false);
    button.click();
    assert.deepEqual(edits.at(-1),[ruleId,'clip']);
  }
  show({problem:{kind:'gap',holder:'clip',reached:[]}});
  assert.equal(button.hidden,true);
  show({},true);
  assert.equal(button.hidden,true);
});

test('Preview submits both end pins, clears one independently and excludes both in exact mode',()=>{
  const q=editor();
  Object.assign(q.edit,{startHook:'first',endHook:'last',via:['middle']});
  q.redraw();q.runTimer();
  const wires=()=>q.calls.at(-1).body.wire;
  assert.equal(wires().startHook,'first');
  assert.equal(wires().endHook,'last');
  q.edit.startHook=null;q.redraw();q.runTimer();
  assert.equal(wires().startHook,null);
  assert.equal(wires().endHook,'last');
  q.element.value='exact';q.redraw();q.runTimer();
  assert.equal(wires().endHook,null);
  assert.deepEqual([...wires().via],['middle']);
});
