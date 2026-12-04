/* Service worker do PWA. Blazor Server precisa de conexão (SignalR + IA), então NÃO há modo offline do simulador:
   o worker só acelera os arquivos estáticos e mostra uma página amigável quando a internet cai. */
const VERSAO = 'mh-v4';
const OFFLINE = '/offline.html';
const PRECACHE = [OFFLINE, '/css/app.css', '/css/tokens.css', '/css/editorial.css', '/css/espelho-camera.css', '/images/logo_tati.png', '/images/pwa/icon-192.png'];

self.addEventListener('install', e => { e.waitUntil(caches.open(VERSAO).then(c => Promise.allSettled(PRECACHE.map(path => c.add(path)))).then(() => self.skipWaiting())); });
self.addEventListener('activate', e => {
    e.waitUntil(caches.keys().then(ks => Promise.all(ks.filter(k => k.startsWith('mh-v') && k !== VERSAO).map(k => caches.delete(k)))).then(() => self.clients.claim()));
});

const estatico = u => /^\/(css|js|images)\//.test(u.pathname) || /\.(?:woff2?|ttf)$/.test(u.pathname);

self.addEventListener('fetch', e => {
    const req = e.request, url = new URL(req.url);
    if (req.method !== 'GET' || url.origin !== location.origin) return;                 // fontes do Google e API ficam com o navegador
    if (url.pathname.startsWith('/_blazor') || url.pathname.startsWith('/_framework') || url.pathname.startsWith('/midia-simulacao')) return;
    if (req.mode === 'navigate') {                                                       // páginas: sempre rede; se cair, aviso offline
        e.respondWith(fetch(req).catch(() => caches.match(OFFLINE).then(r => r || new Response('Sem conexão. Tente novamente.', {status:503,headers:{'Content-Type':'text/plain; charset=utf-8'}}))));
        return;
    }
    if (estatico(url)) {                                                                 // estáticos: cache + atualiza em segundo plano
        e.respondWith(caches.open(VERSAO).then(async c => {
            const hit = await c.match(req);
            const rede = fetch(req, {cache:'no-cache'}).then(r => { if (r.ok) c.put(req, r.clone()); return r; }).catch(() => hit);
            return (await rede) || hit || Response.error();
        }));
    }
});
