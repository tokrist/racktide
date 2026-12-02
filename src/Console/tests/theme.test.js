import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import vm from 'node:vm';
const source=await fs.readFile(new URL('../Web/theme.js',import.meta.url),'utf8');
function boot(dark,saved){
  const events={},mediaEvents={},controlEvents={},control={checked:false,addEventListener:(name,fn)=>controlEvents[name]=fn},root={dataset:{}};
  const media={matches:dark,addEventListener:(name,fn)=>mediaEvents[name]=fn};
  const storage=new Map(saved?[['rackpilot.theme',saved]]:[]);
  vm.runInNewContext(source,{matchMedia:()=>media,document:{documentElement:root,querySelector:()=>control,addEventListener:(name,fn)=>events[name]=fn},localStorage:{getItem:key=>storage.get(key),setItem:(key,value)=>storage.set(key,value)}});
  events.DOMContentLoaded();
  return {root,control,storage,system(value){media.matches=value;mediaEvents.change();},choose(value){control.checked=value;controlEvents.change();}};
}
test('theme follows system changes until the user overrides it',()=>{
  const page=boot(false);assert.equal(page.root.dataset.theme,'light');page.system(true);assert.equal(page.root.dataset.theme,'dark');
  page.choose(false);page.system(true);assert.equal(page.root.dataset.theme,'light');assert.equal(page.storage.get('rackpilot.theme'),'light');
});
test('saved light and dark overrides survive a different Windows theme',()=>{
  assert.equal(boot(true,'light').root.dataset.theme,'light');assert.equal(boot(false,'dark').root.dataset.theme,'dark');
  assert.equal(boot(true,'invalid').root.dataset.theme,'dark');
});
