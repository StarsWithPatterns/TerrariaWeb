// Assembles dist/ from web/ and the published runtime, applying two fixes to the
// generated runtime scripts. usage: node tools/bundle.mjs
import { createHash } from 'node:crypto';
import { cpSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
const out = 'dist', fw = `${out}/_framework`;
rmSync(out, { recursive: true, force: true });
cpSync('web', out, { recursive: true });
cpSync('src/Loader/bin/Release/net10.0/publish/wwwroot/_framework', fw, { recursive: true });
writeFileSync(`${out}/.nojekyll`, '');

function fix(pattern, from, to) {
  const [name, extra] = readdirSync(fw).filter(f => pattern.test(f));
  if (!name || extra) throw new Error(`expected exactly one file matching ${pattern}`);
  const text = readFileSync(`${fw}/${name}`, 'utf8');
  if (!text.includes(from)) throw new Error(`${name}: expected text not found: ${from}`);
  writeFileSync(`${fw}/${name}`, text.replace(from, () => to));
  console.log('fixed', name);
}
// The WASMFS createPath needs an existing parent directory.
fix(/^dotnet\.runtime\..*\.js$/, 'FS_createPath("/","usr/share",!0,!0)', 'FS_createPath("/usr","share",!0,!0)');
// Hand the canvas to the thread that runs managed code.
fix(/^dotnet\.native\.(?!worker).*\.js$/, 'var offscreenCanvases = {};',
  'var offscreenCanvases = {};if(globalThis.window&&!window.canvasMoved){transferredCanvasNames=[".canvas"];window.canvasMoved=true;}');

// The edits above change files without changing their hashed names, so the service
// worker's cache is keyed on the actual contents.
const digest = createHash('sha256');
for (const f of readdirSync(fw).sort()) digest.update(f).update(readFileSync(`${fw}/${f}`));
const sw = readFileSync(`${out}/sw.js`, 'utf8');
writeFileSync(`${out}/sw.js`, sw.replace('BUILD_ID', digest.digest('hex').slice(0, 12)));
