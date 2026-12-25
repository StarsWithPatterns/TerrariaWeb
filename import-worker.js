// Copies the chosen files into this site's private browser storage. Nothing is uploaded.
// Small assets go into one archive (assets.pak + assets.idx): browser storage is very
// slow with thousands of separate files.
const packed = p => /^Content\/.+\.xnb$/i.test(p);
let done = 0, total = 0, last = 0;
function report(force) {
  const now = performance.now();
  if (force || now - last > 100) { last = now; postMessage({ done, total }); }
}

async function open(root, path) {
  const parts = path.split('/'), name = parts.pop();
  let dir = root;
  for (const p of parts) dir = await dir.getDirectoryHandle(p, { create: true });
  const out = await (await dir.getFileHandle(name, { create: true })).createSyncAccessHandle();
  out.truncate(0);
  return out;
}
function write(out, chunk, at) {
  if (out.write(chunk, { at }) !== chunk.length) throw new Error('Browser storage is full.');
  done += chunk.length;
  report();
}
async function copy(root, { path, file }) {
  const out = await open(root, path);
  try {
    const step = 8 << 20;
    for (let at = 0; at < file.size; at += step) write(out, new Uint8Array(await file.slice(at, at + step).arrayBuffer()), at);
    out.flush();
  } finally { out.close(); }
}
async function pack(root, files) {
  const out = await open(root, 'assets.pak');
  let index = '', at = 0;
  try {
    const batch = 64;
    for (let i = 0; i < files.length; i += batch) {
      const group = files.slice(i, i + batch);
      const data = await Promise.all(group.map(f => f.file.arrayBuffer()));
      const joined = new Uint8Array(data.reduce((n, d) => n + d.byteLength, 0));
      let o = 0;
      data.forEach((d, k) => {
        joined.set(new Uint8Array(d), o);
        index += `${at + o}\t${d.byteLength}\t${group[k].path}\n`;
        o += d.byteLength;
      });
      write(out, joined, at);
      at += joined.length;
    }
    out.flush();
  } finally { out.close(); }
  const idx = await open(root, 'assets.idx');
  try { idx.write(new TextEncoder().encode(index), { at: 0 }); idx.flush(); } finally { idx.close(); }
}

onmessage = async ({ data }) => {
  try {
    const root = await (await navigator.storage.getDirectory()).getDirectoryHandle(data.into, { create: true });
    total = data.files.reduce((n, f) => n + f.file.size, 0);
    const small = data.files.filter(f => packed(f.path));
    if (small.length) await pack(root, small);
    for (const f of data.files) if (!packed(f.path)) await copy(root, f);
    report(true);
    postMessage({ finished: true });
  } catch (e) { postMessage({ error: String(e?.message ?? e) }); }
};
