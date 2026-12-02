(() => {
  'use strict';
  // The route editor has its own holder-aware camera. These cameras cover the
  // overview and overhead maps and survive refreshed SVG contents.
  for (const id of ['route-map', 'overhead-map']) {
    const svg = document.getElementById(id);
    if (!svg) continue;
    let box = {x:0,y:0,w:1000,h:550}, drag, suppressClick = false;
    const paint = () => svg.setAttribute('viewBox', `${box.x} ${box.y} ${box.w} ${box.h}`);
    const fit = () => { box = {x:0,y:0,w:1000,h:550}; paint(); };
    function zoom(factor, x=.5, y=.5) {
      const w = Math.max(100, Math.min(5000, box.w * factor)), h = w * 550 / 1000;
      box = {x:box.x+x*(box.w-w), y:box.y+y*(box.h-h), w, h}; paint();
    }
    svg.addEventListener('pointerdown', e => {
      if (e.button !== 0) return;
      drag = {x:e.clientX,y:e.clientY,box:{...box},moved:false,section:e.target.closest('[data-section]')?.dataset.section};
      svg.setPointerCapture(e.pointerId);
    });
    svg.addEventListener('pointermove', e => {
      if (!drag) return;
      const dx=e.clientX-drag.x,dy=e.clientY-drag.y;
      if (Math.hypot(dx,dy)>4) drag.moved=true;
      if (!drag.moved) return;
      const r=svg.getBoundingClientRect();
      // preserveAspectRatio meets the viewport; use one uniform scale.
      const scale=Math.min(r.width/drag.box.w,r.height/drag.box.h);
      box={...drag.box,x:drag.box.x-dx/scale,y:drag.box.y-dy/scale};paint();
    });
    svg.addEventListener('pointerup', e => {
      const previous=drag;suppressClick=!!previous?.moved;drag=null;
      if(svg.hasPointerCapture(e.pointerId))svg.releasePointerCapture(e.pointerId);
      if(previous?.section&&!previous.moved){suppressClick=true;selectSection(previous.section);}
    });
    svg.addEventListener('pointercancel',()=>{drag=null;suppressClick=false;});
    svg.addEventListener('click',e=>{if(suppressClick){suppressClick=false;e.preventDefault();e.stopImmediatePropagation();}},true);
    svg.addEventListener('wheel',e=>{
      e.preventDefault();const r=svg.getBoundingClientRect();
      const scale=Math.min(r.width/box.w,r.height/box.h),left=(r.width-box.w*scale)/2,top=(r.height-box.h*scale)/2;
      zoom(Math.exp(Math.max(-.4,Math.min(.4,e.deltaY/500))),(e.clientX-r.left-left)/(box.w*scale),(e.clientY-r.top-top)/(box.h*scale));
    },{passive:false});
    svg.addEventListener('keydown',e=>{
      if(e.target!==svg)return;
      if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(e.key)){
        e.preventDefault();const d=box.w*.08;
        box.x+=e.key==='ArrowRight'?d:e.key==='ArrowLeft'?-d:0;
        box.y+=e.key==='ArrowDown'?d:e.key==='ArrowUp'?-d:0;paint();
      }else if(['+','=','-','Home','0'].includes(e.key)){
        e.preventDefault();if(e.key==='Home'||e.key==='0')fit();else zoom(e.key==='-'?1.25:.8);
      }
    });
    document.querySelector(`[data-map-fit="${id}"]`)?.addEventListener('click',fit);
  }
})();
