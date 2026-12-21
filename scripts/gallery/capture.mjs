// Render only the two loopback fixtures, never a running game or a user profile.
import {chromium} from 'playwright';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {execFileSync} from 'node:child_process';
import fs from 'node:fs/promises';
import {once} from 'node:events';
import path from 'node:path';
import {captureConsole, captureCabling, captureSwap} from './views.mjs';

const root=path.resolve(import.meta.dirname,'../..');
const read=async file=>JSON.parse(await fs.readFile(path.join(root,file),'utf8'));
const catalog=await read('mods.json');
const gallery=await read('assets/screenshots/gallery.json');
const commit=execFileSync('git',['rev-parse','HEAD'],{cwd:root,encoding:'utf8'}).trim();
assert.match(commit,/^[0-9a-f]{40}$/);
const versions=Object.fromEntries(catalog.mods.map(m=>[m.id,m.version]));
const output=path.resolve(process.argv[2]||path.join(root,'artifacts/gallery'));
const targets=new Map(),files=[];
for(const mod of gallery.mods){
  assert(['console','swap','cableflow'].includes(mod.id));
  for(const name of mod.galleryFiles??mod.files){
    assert.match(name,/^\d\d-[a-z0-9-]+\.jpg$/);
    const number=parseInt(name,10);
    assert(!targets.has(number)&&mod.files.includes(name)&&!mod.retiredGalleryFiles?.includes(name));
    targets.set(number,{id:mod.id,name});
  }
}
await fs.mkdir(path.dirname(output),{recursive:true});
await fs.mkdir(output); // Refuse to mix a partial capture with older images.
for(const id of Object.keys(versions)){
  assert(['console','swap','cableflow'].includes(id));
  await fs.mkdir(path.join(output,id));
}

const fixedTime=Date.UTC(2026,0,1,14,30);
process.env.DEMO_FIXED_TIME=String(fixedTime);
process.env.DEMO_SNAPSHOT='snapshot.json';
process.env.DEMO_PORT='0';
process.env.CABLEFLOW_DEMO_PORT='0';
const servers=[];
async function listen(module){
  const {server}=await module;
  servers.push(server);
  if(!server.listening)await once(server,'listening');
  return 'http://127.0.0.1:'+server.address().port;
}
let browser;
try{
  const cable=await listen(import('../../assets/screenshots/fixture/cableflow-server.mjs'));
  const app=await listen(import('../../assets/screenshots/fixture/server.mjs'));
  // Repaint full tiles consistently, including tiny port borders after a hover.
  browser=await chromium.launch({channel:process.env.GALLERY_BROWSER||undefined,headless:true,
    args:['--disable-gpu','--disable-partial-raster','--num-raster-threads=1']});
  const context=await browser.newContext({colorScheme:'dark',locale:'en-GB',timezoneId:'UTC',
    reducedMotion:'reduce',serviceWorkers:'block'});
  const errors=[];
  await context.route('**/*',route=>{
    if([app,cable].includes(new URL(route.request().url()).origin))return route.continue();
    errors.push('Unexpected request outside demo servers');
    return route.abort();
  });
  const page=await context.newPage();
  page.setDefaultTimeout(12000);
  await page.clock.setFixedTime(fixedTime);
  page.on('pageerror',err=>errors.push(err.message));
  page.on('console',msg=>{if(msg.type()==='error')errors.push(msg.text())});
  page.on('response',res=>{if(!res.ok())errors.push(res.status()+' '+new URL(res.url()).pathname)});
  async function go(view,width,height){
    await page.goto('about:blank');
    await page.setViewportSize({width,height});
    if(view==='swap'){
      await page.goto(app+'/swap.html');
      await page.locator('#owned').waitFor();
      assert.equal(await page.locator('.demo').innerText(),'Demo');
      return;
    }
    await page.goto((view==='cabling'?cable:app)+'/#'+view);
    await page.locator('#connection.connected').waitFor();
    assert.equal(await page.locator('#connection').innerText(),'Demo');
    assert.equal(await page.locator('body > aside > small').innerText(),'Data Center · '+versions.console);
    assert(await page.locator('#mode-banner').isHidden());
    if(view==='cabling'){
      const planner=page.frameLocator('#cabling-workspace iframe');
      await planner.locator('[data-canvas-rack="rack-1"]').waitFor();
      return planner;
    }
    await page.locator('#content > *').first().waitFor();
  }
  async function shot(number){
    const target=targets.get(number);
    assert(target,'Unexpected or duplicate screenshot '+number);
    const {id,name}=target;
    await page.mouse.move(8,8);
    await page.evaluate(async()=>{
      await document.fonts.ready;
      await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve())));
    });
    assert(await page.evaluate(()=>document.body.scrollWidth<=innerWidth+2&&document.body.innerText.trim().length>40));
    assert.deepEqual(errors,[]);
    const jpeg=await page.screenshot({type:'jpeg',quality:94,animations:'disabled',
      fullPage:[1,3,4,9,10,14].includes(number)});
    assert(jpeg.length>10000&&jpeg.length<1048576&&jpeg.readUInt16BE()===0xffd8,name);
    const sha256=createHash('sha256').update(jpeg).digest('hex');
    assert(!files.some(f=>f.sha256===sha256),'Two views are identical: '+name);
    await fs.writeFile(path.join(output,id,name),jpeg,{flag:'wx'});
    files.push({id,name,sha256,size:jpeg.length});
    targets.delete(number);
    console.log(name,jpeg.length);
  }
  await captureConsole({page,go,shot});
  await captureCabling({page,go,shot});
  await captureSwap({page,go,shot});
  assert.deepEqual([...targets.keys()],[],'Missing gallery views');
  assert.deepEqual(errors,[]);
  // Only a complete, validated gallery gets a manifest.
  await fs.writeFile(path.join(output,'demo-gallery.json'),JSON.stringify({schema:1,commit,versions,files},null,2)+'\n');
}finally{
  await browser?.close();
  for(const server of servers){server.close();server.closeAllConnections();}
}
