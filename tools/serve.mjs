// Serves dist/ the way GitHub Pages does: under /TerrariaWeb/ and without isolation headers.
import { createServer } from 'node:http';
import { createReadStream, statSync } from 'node:fs';
import { extname, join, normalize } from 'node:path';
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css', '.wasm': 'application/wasm', '.json': 'application/json' };
const base = '/TerrariaWeb/', port = Number(process.argv[2] ?? 8080);
createServer((req, res) => {
  let path = decodeURIComponent(new URL(req.url, 'http://x').pathname);
  if (!path.startsWith(base)) { res.writeHead(302, { location: base }); return res.end(); }
  path = normalize(path.slice(base.length) || 'index.html');
  if (path.startsWith('..')) { res.writeHead(403); return res.end(); }
  const file = join('dist', path);
  try {
    const size = statSync(file).size;
    res.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream', 'content-length': size, 'cache-control': 'no-cache' });
    createReadStream(file).pipe(res);
  } catch { res.writeHead(404); res.end('not found'); }
}).listen(port, '127.0.0.1', () => console.log(`http://127.0.0.1:${port}${base}`));
