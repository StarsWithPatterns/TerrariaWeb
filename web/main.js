import { readZip, writeZip } from './zip.js';

const $ = id => document.getElementById(id);
const show = id => { for (const s of document.querySelectorAll('main > section')) s.hidden = s.id !== id; };
const mb = n => `${Math.round(n / 1048576).toLocaleString()} MB`;
const storage = () => navigator.storage.getDirectory();
let running = false, save = () => {};

function fail(title, text) {
  console.error(title, text);
  document.body.classList.remove('playing');
  $('error-title').textContent = title;
  $('error-text').textContent = text;
  show('error');
}

// ---- isolation -------------------------------------------------------------------
async function isolate() {
  if (!('serviceWorker' in navigator)) throw new Error('This browser blocks service workers (private windows often do), so the game cannot run here.');
  const reg = await navigator.serviceWorker.register('./sw.js', { updateViaCache: 'none' });
  await reg.update().catch(() => {}); // offline is fine
  const next = reg.installing ?? reg.waiting;
  if (next) await new Promise(done => {
    const check = () => { if (next.state === 'activated' || next.state === 'redundant') done(); };
    next.addEventListener('statechange', check);
    check();
  });
  await navigator.serviceWorker.ready;
  if (crossOriginIsolated) { sessionStorage.removeItem('isolating'); return true; }
  const tries = Number(sessionStorage.getItem('isolating') ?? 0);
  if (tries >= 3) throw new Error('This browser did not allow the page to be isolated, which WebAssembly threads require. Try a current version of Chrome or Edge.');
  sessionStorage.setItem('isolating', tries + 1);
  location.reload();
  return false;
}

// ---- choosing files --------------------------------------------------------------
const wanted = p => /^(Terraria\.exe|OpenNAT\.dll|Content\/.+)$/i.test(p);
const canonical = p => p.replace(/^terraria\.exe$/i, 'Terraria.exe').replace(/^opennat\.dll$/i, 'OpenNAT.dll').replace(/^content\//i, 'Content/');

async function* walk(dir, prefix = '') {
  for await (const [name, h] of dir.entries()) {
    if (h.kind === 'file') yield { path: prefix + name, handle: h };
    else if (prefix || /^content$/i.test(name)) yield* walk(h, `${prefix}${name}/`);
  }
}

async function chooseFolder() {
  if (!window.showDirectoryPicker) return $('folder').click();
  let dir;
  try { dir = await showDirectoryPicker({ id: 'game', mode: 'read' }); } catch (e) { if (e.name === 'AbortError') return; throw e; }
  progress('Reading the folder…');
  const found = [];
  for await (const f of walk(dir)) if (wanted(f.path)) found.push(f);
  await importGame(await Promise.all(found.map(async f => ({ path: canonical(f.path), file: await f.handle.getFile() }))));
}

function fromInput(list) {
  return [...list].map(file => ({ path: file.webkitRelativePath.split('/').slice(1).join('/'), file }))
    .filter(f => wanted(f.path)).map(f => ({ ...f, path: canonical(f.path) }));
}

async function importGame(files) {
  const has = p => files.some(f => f.path === p);
  if (!has('Terraria.exe') || !has('Content/Wave Bank.xwb') || !files.some(f => f.path.startsWith('Content/Images/')))
    return fail('That is not the Terraria folder', 'Choose the folder that directly contains Terraria.exe and the Content folder.');
  const size = files.reduce((n, f) => n + f.file.size, 0);
  await navigator.storage.persist?.();
  const { quota = Infinity, usage = 0 } = await navigator.storage.estimate();
  if (quota - usage < size) return fail('Not enough browser storage', `The game needs ${mb(size)}, but this browser allows ${mb(quota - usage)} more. Free some disk space and try again.`);
  const root = await storage();
  await root.removeEntry('game', { recursive: true }).catch(() => {});
  localStorage.removeItem('installed');
  await copyIn('game', files, 'Copying to this browser');
  localStorage.setItem('installed', JSON.stringify({ size, at: Date.now() }));
  await home();
}

function copyIn(into, files, label) {
  return new Promise((resolve, reject) => {
    const w = new Worker('./import-worker.js');
    const end = f => { w.terminate(); f(); };
    w.onmessage = ({ data }) => {
      if (data.error) end(() => reject(new Error(data.error)));
      else if (data.finished) end(resolve);
      else progress(`${label}: ${mb(data.done)} of ${mb(data.total)}`, data.done / (data.total || 1));
    };
    w.onerror = e => end(() => reject(new Error(e.message)));
    w.postMessage({ into, files });
  });
}

function progress(text, value) {
  show('busy');
  $('busy-text').textContent = text;
  if (value === undefined) $('busy-bar').removeAttribute('value'); else $('busy-bar').value = value;
}

// ---- saves -----------------------------------------------------------------------
async function exportSaves() {
  const files = [];
  const read = async (dir, prefix) => {
    for await (const [name, h] of dir.entries())
      if (h.kind === 'directory') { if (name !== 'Trash') await read(h, `${prefix}${name}/`); }
      else files.push({ path: prefix + name, data: new Uint8Array(await (await h.getFile()).arrayBuffer()) });
  };
  try { await read(await (await (await storage()).getDirectoryHandle('saves')).getDirectoryHandle('Terraria'), ''); } catch { /* nothing saved yet */ }
  if (!files.length) return note('There are no saves in this browser yet.');
  const a = document.createElement('a');
  a.href = URL.createObjectURL(writeZip(files));
  a.download = `saves-${new Date().toISOString().slice(0, 10)}.zip`;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 60000);
}

async function importSaves(list) {
  const files = [];
  for (const f of list) {
    if (/\.zip$/i.test(f.name)) files.push(...await readZip(f));
    else if (/\.plr$/i.test(f.name)) files.push({ path: `Players/${f.name}`, file: f });
    else if (/\.wld$/i.test(f.name)) files.push({ path: `Worlds/${f.name}`, file: f });
  }
  if (!files.length) return note('Choose .plr, .wld or a backup .zip.');
  await navigator.storage.persist?.();
  await copyIn('saves', files.map(f => ({ ...f, path: `Terraria/${f.path}` })), 'Adding saves');
  await home();
  note(`Added ${files.length} file${files.length === 1 ? '' : 's'}.`);
}

/** Lists what is stored, so it is clear what would survive closing the browser. */
async function listSaves() {
  const rows = [];
  for (const [folder, end, kind] of [['Players', '.plr', 'Character'], ['Worlds', '.wld', 'World']]) {
    try {
      let dir = await storage();
      for (const part of ['saves', 'Terraria', folder]) dir = await dir.getDirectoryHandle(part);
      for await (const [name, h] of dir.entries())
        if (h.kind === 'file' && name.endsWith(end)) rows.push([`${kind}: ${name.slice(0, -4).replaceAll('_', ' ')}`, (await h.getFile()).lastModified]);
    } catch (e) { if (e.name !== 'NotFoundError') throw e; }
  }
  $('save-list').replaceChildren(...rows.map(cells => {
    const li = document.createElement('li');
    for (const c of cells) li.append(Object.assign(document.createElement('span'), { textContent: typeof c === 'number' ? new Date(c).toLocaleString([], { dateStyle: 'medium', timeStyle: 'short' }) : c }));
    return li;
  }));
  $('export').disabled = !rows.length;
  $('kept').textContent = (rows.length ? 'Characters, worlds and settings stay here after you close the browser. ' : 'No characters or worlds yet. They will appear here once you play. ')
    + (await navigator.storage.persisted?.() ? '' : 'This browser may clear them if the disk gets full. ')
    + 'Clearing site data deletes them, so download a backup now and then.';
}

const note = text => { $('note').textContent = text; };

async function removeGame() {
  if (!confirm('Remove the copied game files from this browser? Your saves here stay, and your own Terraria folder is not touched.')) return;
  progress('Removing…');
  localStorage.removeItem('installed');
  await (await storage()).removeEntry('game', { recursive: true }).catch(() => {});
  await home();
}

// ---- settings --------------------------------------------------------------------
const settings = { scale: '100', fps: '0', effects: '', autosave: '1', sharp: true, ...JSON.parse(localStorage.getItem('settings') ?? '{}') };
for (const name of Object.keys(settings)) {
  const el = $(`set-${name}`), key = el.type === 'checkbox' ? 'checked' : 'value';
  el[key] = settings[name];
  el.onchange = () => { settings[name] = el[key]; localStorage.setItem('settings', JSON.stringify(settings)); };
}

/** The game refuses pictures under 800x600 or over 1920x1200, so scale within that and keep the page's shape. */
function pictureSize() {
  const w = innerWidth, h = innerHeight;
  const k = Math.max(Math.min(settings.scale / 100, 1920 / w, 1200 / h), 800 / w, 600 / h);
  return [Math.round(w * k), Math.round(h * k)];
}

// ---- running ---------------------------------------------------------------------
async function play() {
  // Two tabs writing the same saves would damage them. The lock lasts as long as the page.
  const alone = await new Promise(done => navigator.locks.request('play', { ifAvailable: true }, lock => { done(!!lock); return lock && new Promise(() => {}); }));
  if (!alone) return fail('Already playing', 'The game is open in another tab. Close that one first.');
  await navigator.storage.persist?.();
  progress('Loading the runtime…');
  const { dotnet } = await import('./_framework/dotnet.js');
  const canvas = $('canvas');
  const runtime = await dotnet
    .withModuleConfig({ canvas, onDownloadResourceProgress: (n, all) => progress('Loading the runtime…', n / all) })
    .create();
  runtime.setModuleImports('host', {
    status: text => progress(text),
    fail,
    openUrl: url => { if (/^https?:\/\//.test(url)) window.open(url, '_blank', 'noopener'); },
    setClipboard: text => { navigator.clipboard?.writeText(text).catch(() => {}); },
  });
  const { TerrariaWeb: { Program: host } } = await runtime.getAssemblyExports('TerrariaWeb.Loader');
  await runtime.runMain();

  progress('Preparing your copy of the game…');
  await host.Prepare(new URLSearchParams(location.search).get('trace') ?? '');
  progress('Starting…');
  running = true;
  addEventListener('paste', e => host.Paste(e.clipboardData.getData('text')));
  document.body.classList.add('playing');
  canvas.focus();
  canvas.classList.toggle('sharp', settings.sharp);
  await host.Start();
  await host.Configure(settings.effects, Number(settings.fps));

  // The game itself only saves every 10 minutes and on "Save & Exit", so a closed tab would lose a lot.
  save = () => host.Save();
  if (Number(settings.autosave)) setInterval(() => { if (!document.hidden) save(); }, settings.autosave * 60000);

  const fit = () => host.Resize(...pictureSize());
  let settle;
  addEventListener('resize', () => { clearTimeout(settle); settle = setTimeout(fit, 200); });
  fit();

  window.frames_ = { count: 0, ms: 0 };
  const gap = Number(settings.fps) && 1000 / settings.fps;
  let due = 0;
  const frame = async () => {
    const t = performance.now();
    if (gap) {
      if (t < due - 4) return requestAnimationFrame(frame);
      due = Math.max(due + gap, t);
    }
    let more;
    try { more = await host.Frame(); } catch (e) { running = false; return fail('The game stopped', String(e?.stack ?? e)); }
    window.frames_.count++; window.frames_.ms += performance.now() - t;
    if (more) return requestAnimationFrame(frame);
    running = false;
    location.reload();
  };
  requestAnimationFrame(frame);
  // The page had focus before the game was listening, so tell it now or it ignores the keyboard.
  requestAnimationFrame(() => dispatchEvent(new FocusEvent('focus')));
}

// Keys the browser would act on itself. Printable keys must pass, or no text is typed.
const gameKeys = /^(Tab|Escape|Backspace|Arrow.*|Page.*|Home|End|Alt|F([1-9]|10))$/;
addEventListener('keydown', e => { if (running && (gameKeys.test(e.key) || (e.ctrlKey && /^[sdfgp]$/i.test(e.key)))) e.preventDefault(); });
// Save as soon as the player looks away or starts to close the tab.
document.addEventListener('visibilitychange', () => { if (running && document.hidden) save(); });
addEventListener('beforeunload', e => { if (running) { save(); e.preventDefault(); } });
addEventListener('contextmenu', e => { if (running) e.preventDefault(); });

// ---- start -----------------------------------------------------------------------
async function home() {
  let info = JSON.parse(localStorage.getItem('installed') ?? 'null');
  if (info) try { await (await (await storage()).getDirectoryHandle('game')).getFileHandle('Terraria.exe'); } catch { info = null; }
  $('files').textContent = info ? `Terraria (${mb(info.size)})` : 'none yet';
  $('play').disabled = $('remove').disabled = !info;
  $('choose').classList.toggle('primary', !info);
  note('');
  await listSaves();
  show('home');
}
function pick(tab) {
  for (const t of document.querySelectorAll('[role=tab]')) {
    const on = t === tab;
    t.setAttribute('aria-selected', on);
    t.tabIndex = on ? 0 : -1;
    $(t.getAttribute('aria-controls')).hidden = !on;
  }
}
for (const t of document.querySelectorAll('[role=tab]')) {
  t.onclick = () => pick(t);
  t.onkeydown = e => { if (/^Arrow(Left|Right)$/.test(e.key)) { const o = t.nextElementSibling ?? t.previousElementSibling; pick(o); o.focus(); } };
}
const run = (title, f) => async (...a) => { try { await f(...a); } catch (e) { fail(title, String(e?.message ?? e)); } };
$('choose').onclick = run('Import failed', chooseFolder);
$('folder').onchange = run('Import failed', async e => { progress('Reading the folder…'); await importGame(fromInput(e.target.files)); e.target.value = ''; });
$('play').onclick = run('The game could not start', play);
$('export').onclick = run('Backup failed', exportSaves);
$('add-saves').onclick = () => $('saves').click();
$('saves').onchange = run('Adding saves failed', async e => { await importSaves(e.target.files); e.target.value = ''; });
$('remove').onclick = run('Removing failed', removeGame);
$('back').onclick = () => location.reload();

run('This browser is not supported', async () => { if (await isolate()) await home(); })();
