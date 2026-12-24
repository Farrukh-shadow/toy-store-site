(() => {
 const key='scp-toy-store-theme', root=document.documentElement;
 const saved=localStorage.getItem(key);
 root.dataset.theme=saved==='dark'||saved==='light'?saved:'light';
 function label(){const b=document.getElementById('themeToggle');if(!b)return;const dark=root.dataset.theme==='dark';b.textContent=dark?'☀ Светлая тема':'☾ Тёмная тема';b.setAttribute('aria-label',dark?'Включить светлую тему':'Включить тёмную тему');b.setAttribute('aria-pressed',String(dark));}
 function init(){const host=document.querySelector('.header-actions')||document.querySelector('.header-main')||document.querySelector('.welcome-screen');if(!host||document.getElementById('themeToggle'))return;const b=document.createElement('button');b.type='button';b.id='themeToggle';b.className='theme-toggle';b.addEventListener('click',()=>{root.dataset.theme=root.dataset.theme==='dark'?'light':'dark';localStorage.setItem(key,root.dataset.theme);label();});host.appendChild(b);label();}
 if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',init);else init();
})();
