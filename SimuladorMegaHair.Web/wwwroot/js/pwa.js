(() => {
 let promptEvent;
 const ios = /iPad|iPhone|iPod/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
 const standalone = () => matchMedia('(display-mode: standalone)').matches || navigator.standalone === true;
 function show() {
   if (standalone() || (!ios && !promptEvent) || !document.body || document.querySelector('.mh-install')) return;
   const b = document.createElement('button'); b.type = 'button'; b.className = 'mh-install'; b.textContent = 'Instalar simulador';
   b.addEventListener('click', async () => {
     if (promptEvent) { const event = promptEvent; promptEvent = null; await event.prompt(); const result = await event.userChoice; if (result.outcome === 'accepted') b.remove(); else b.remove(); }
     else if (ios) alert('No Safari, toque em Compartilhar, depois em Adicionar à Tela de Início e confirme em Adicionar. Se disponível, ative Abrir como App.');
   }); document.body.appendChild(b);
 }
 window.addEventListener('beforeinstallprompt', e => { e.preventDefault(); promptEvent = e; show(); });
 window.addEventListener('appinstalled', () => { promptEvent = null; document.querySelector('.mh-install')?.remove(); });
 function init() { show(); if ('serviceWorker' in navigator && window.isSecureContext) navigator.serviceWorker.register('/sw.js', {updateViaCache:'none'}).catch(e => console.warn('PWA:',e)); }
 if (document.readyState === 'complete') init(); else window.addEventListener('load',init,{once:true});
})();
