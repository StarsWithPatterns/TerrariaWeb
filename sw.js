// GitHub Pages cannot send the headers that WebAssembly threads need, so this worker
// adds them. It also caches the runtime, whose file names carry content hashes.
const CACHE = 'runtime-0ce3a34ba29b'; // replaced by tools/bundle.mjs
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', e => e.waitUntil((async () => {
  for (const key of await caches.keys()) if (key !== CACHE) await caches.delete(key);
  await self.clients.claim();
})()));

self.addEventListener('fetch', event => {
  const req = event.request;
  if (req.method !== 'GET' || new URL(req.url).origin !== location.origin) return;
  event.respondWith(respond(req));
});

async function respond(req) {
  const hashed = /\/_framework\/.+\.[a-z0-9]{10}\.(wasm|js|dat)$/.test(new URL(req.url).pathname);
  let res = hashed ? await caches.match(req, { cacheName: CACHE }) : undefined;
  if (!res) {
    res = await fetch(req);
    if (hashed && res.status === 200) {
      const copy = res.clone();
      caches.open(CACHE).then(c => c.put(req, copy)).catch(() => {});
    }
  }
  if (res.status === 0 || res.type === 'opaque') return res;
  const headers = new Headers(res.headers);
  headers.set('Cross-Origin-Opener-Policy', 'same-origin');
  headers.set('Cross-Origin-Embedder-Policy', 'require-corp');
  headers.set('Cross-Origin-Resource-Policy', 'same-origin');
  return new Response(res.body, { status: res.status, statusText: res.statusText, headers });
}
