// Registra o service worker (instalação como app e página offline amigável).
if ('serviceWorker' in navigator) {
    window.addEventListener('load', () => navigator.serviceWorker.register('/sw.js').catch(() => { /* PWA é opcional */ }));
}
