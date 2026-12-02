(() => {
  const system=matchMedia('(prefers-color-scheme: dark)');
  let override;
  try {const saved=localStorage.getItem('rackpilot.theme');if(saved==='light'||saved==='dark')override=saved;}catch{}
  const paint=()=>{
    const theme=override||(system.matches?'dark':'light');
    document.documentElement.dataset.theme=theme;
    const control=document.querySelector('#theme-switch');
    if(control){control.checked=theme==='dark';control.title=override?'Saved theme preference':'Following Windows theme';}
  };
  paint();
  system.addEventListener('change',()=>{if(!override)paint();});
  document.addEventListener('DOMContentLoaded', () => {
    const control=document.querySelector('#theme-switch');paint();
    control.addEventListener('change',()=>{
      override=control.checked?'dark':'light';paint();
      try{localStorage.setItem('rackpilot.theme',override);}catch{}
    });
  });
})();
