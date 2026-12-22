import assert from 'node:assert/strict';

export async function captureConsole({page,go,shot}){
  const click=selector=>page.locator(selector).first().click();
  const button=name=>page.getByRole('button',{name}).first().click();
  await go('racks',1460,1120);
  const height=await page.evaluate(()=>document.documentElement.scrollHeight);
  if(height<2500)await page.setViewportSize({width:1460,height:height+4});
  for(let n=0;n<6;n++)await click('[data-floor-control=in]');
  await shot(1);

  await go('topology',1460,1420);
  await button('All devices');
  await click('[data-graph-control=fit]');
  await page.locator('#graph-viewport svg text').first().waitFor();
  await shot(2);

  await go('devices',1440,1480);
  await shot(3);
  await page.setViewportSize({width:1440,height:875});
  await button('Filter Type');
  await button('Clear filter');
  for(const name of ['RISC','System X'])await page.locator('.column-choice:visible').filter({hasText:name}).click();
  await button('Done');
  assert.equal(await page.locator('tr[data-action=device]:visible').count(),6);
  await shot(4);

  await page.setViewportSize({width:1440,height:945});
  await click('tr[data-id="srv-1"]');
  await shot(5);
  await button(/Assign customer/);
  await page.locator('input[name=ip]').fill('10.20.0.5');
  await click('#modal h2');
  await shot(7);
  await button(/Review assignment/);
  await page.locator('#modal').getByText('Apply change',{exact:true}).waitFor();
  await shot(8);

  await go('ipam',1440,1030);
  await shot(9);
  await go('rules',1440,925);
  await click('[data-action="rules-device"][data-id="fw-a"]');
  await shot(10);
  await click('[data-action="rules-device"][data-id="router-a"]');
  await button(/VLAN translations/);
  await click('[data-type=route][data-id="router-a"]');
  await button(/^Edit/);
  await shot(11);

  await go('ports',1360,1200);
  await click('[data-action="ports-device"][data-id="access-a"]');
  const panel=page.locator('#port-workspace .port-panel');
  assert.equal(await panel.locator('.port-socket[data-kind=RJ45]').count(),16);
  assert.equal(await panel.locator('.port-socket[data-kind=SFP]').count(),4);
  await panel.locator('[data-port="4"]').click();
  await shot(12);
  await go('lifetime',1440,1510);
  await shot(14);
}

export async function captureCabling({page,go,shot}){
  const f=await go('cabling',1560,1050);
  const click=selector=>f.locator(selector).first().click();
  const rack=n=>f.locator('[data-canvas-rack="rack-'+n+'"]').press('Enter');
  await rack(1);
  await click('#visual-reference');
  await click('[data-equipment="sw-1-a"] summary');
  await shot(30);
  await click('[data-open-panel="sw-1-a"]');
  await f.locator('[data-panel-port="sw-1-a/p18"]').hover();
  assert.equal(await f.locator('#port-panel [data-panel-port]').count(),20);
  await shot(26);
  await page.keyboard.press('Escape');
  await f.locator('[data-physical-section="spine-a"]').press('Enter');
  await click('[data-lane="demo-lane:spine-a/10"]');
  assert.equal(await f.locator('[data-physical-lane]').count(),12);
  await shot(27);
  await click('[data-view=presets]');
  await click('[data-preset-edit=qsfp-primary]');
  assert.equal(await f.locator('[data-preset-edit]').count(),8);
  await shot(29);
  await click('[data-view=wiring]');
  await rack(5);
  await click('#visual-copy-target');
  await click('#visual-review-template');
  await f.locator('#plan-dialog[open] [data-route-request="5"]:enabled').waitFor();
  assert.match(await f.locator('#plan-cost').innerText(),/449[.,]10/);
  await shot(28);
  await click('[data-route-request="0"]');
  await f.locator('#route-dialog[open] #route-stops li').first().waitFor();
  const path=f.locator('#route-editor .route-preview polyline[stroke]');
  assert.equal(await path.getAttribute('stroke'),'#FF00D4');
  assert.equal(await path.evaluate(line=>line.points.numberOfItems),5);
  assert.equal(await f.locator('#route-lanes [data-route-step]').count(),1);
  await shot(22);
  await click('#route-undo');
  await f.locator('#route-dialog[aria-busy="false"] #route-save:enabled').waitFor();
  assert.equal(await path.evaluate(line=>line.points.numberOfItems),4);
  await click('#route-close');
  await click('[data-dismiss=plan-dialog]');
  await rack(5);
  await click('[data-canvas="fit"]');
  await f.locator('.map-planned-wire').first().waitFor({state:'attached'});
  await shot(25);
}

export async function captureSwap({page,go,shot}){
  // The native IMGUI example is maintained in the isolated HTML fixture.
  await go('swap',1280,720);
  await page.locator('.spare-option').first().waitFor();
  await shot(15);
  await page.locator('#buy').click();
  await page.locator('#purchase').waitFor();
  await shot(16);
  await page.locator('#review').click();
  await page.locator('#replace').waitFor();
  await shot(17);
}
