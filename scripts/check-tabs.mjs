// How many tabs can be open at once: keeps real pages open together and watches what they cost.
// (check-engine.mjs opens and closes them one at a time, which finds leaks, not limits.)
// Usage: node scripts/check-tabs.mjs [path\to\blood-browser.exe] [--tabs N] [--keep-free GB]
// Loads public sites. Stops by itself before the PC runs short of memory. Windows only.
import { spawn, execFileSync } from 'node:child_process';
import { resolve, basename, dirname, join } from 'node:path';
import { freemem, totalmem } from 'node:os';

const args = process.argv.slice(2);
const option = (name, fallback) => {
  const at = args.indexOf(name);
  return at >= 0 ? Number(args.splice(at, 2)[1]) : fallback;
};
const TABS = option('--tabs', 40), KEEP_FREE = option('--keep-free', 4) * 2 ** 30;
const EXE = resolve(args[0] ?? 'artifacts/engine/blood-browser.exe');
const PAGES = [
  'https://en.wikipedia.org/wiki/Web_browser',
  'https://developer.mozilla.org/en-US/docs/Web/API',
  'https://news.ycombinator.com/',
  'https://github.com/context-dot-dev/blood-browser',
  'https://www.bbc.com/news',
  'https://example.com/',
];
const TOKEN = 'tabs-' + Math.random().toString(36).slice(2) + Date.now().toString(36);
const sleep = ms => new Promise(r => setTimeout(r, ms));
const MB = bytes => Math.round(bytes / 1e6);

const processes = () => execFileSync('powershell.exe', ['-NoProfile', '-Command',
  `Get-Process -Name '${basename(EXE, '.exe')}' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq '${EXE.replaceAll("'", "''")}' } | ForEach-Object { "$($_.Id) $($_.WorkingSet64) $($_.PrivateMemorySize64) $([int64]$_.TotalProcessorTime.TotalMilliseconds)" }`])
  .toString().split(/\r?\n/).filter(Boolean).map(l => l.split(' ').map(Number));
const totals = () => {
  const all = processes();
  const sum = i => all.reduce((n, p) => n + p[i], 0);
  return { count: all.length, working: sum(1), own: sum(2), cpu: sum(3) };
};

const engine = spawn(EXE, ['serve', '--cdp', '--port=0', '--no-first-page'],
  { env: { ...process.env, BLOOD_BROWSER_TOKEN: TOKEN, BLOOD_BROWSER_ZONEINFO: join(dirname(EXE), 'zoneinfo') }, stdio: ['ignore', 'pipe', 'pipe'] });
let log = '';
const address = await new Promise((ok, fail) => {
  const read = data => { log += data; const found = /DevTools listening on (ws:\/\/\S+)/.exec(log); if (found) ok(found[1]); };
  engine.stderr.on('data', read);
  engine.stdout.on('data', read);
  engine.on('exit', code => fail(new Error(`engine exited with ${code}:\n${log}`)));
});
const ws = new WebSocket(address, { headers: { Authorization: 'Bearer ' + TOKEN } });
await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = () => fail(new Error('websocket refused')); });
let next = 0;
const waiting = new Map(), listeners = new Set();
ws.onmessage = event => {
  const message = JSON.parse(event.data);
  if (message.id) { waiting.get(message.id)?.(message); waiting.delete(message.id); }
  else for (const listener of [...listeners]) listener(message);
};
const call = (method, params = {}, sessionId, ms = 30000) => new Promise((ok, fail) => {
  const id = ++next;
  const timer = setTimeout(() => { waiting.delete(id); fail(new Error(method + ' timed out')); }, ms);
  waiting.set(id, m => { clearTimeout(timer); m.error ? fail(new Error(m.error.message)) : ok(m.result); });
  ws.send(JSON.stringify({ id, method, params, sessionId }));
});

const tabs = [];
let failed = 0;
try {
  console.log(`PC: ${MB(totalmem())} MB, ${MB(freemem())} MB free. Aiming for ${TABS} tabs, stopping under ${MB(KEEP_FREE)} MB free.`);
  for (let i = 0; i < TABS; i++) {
    if (freemem() < KEEP_FREE) { console.log(`stopped at ${tabs.length} tabs: ${MB(freemem())} MB free`); break; }
    try {
      const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
      const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
      await call('Page.enable', {}, sessionId);
      await call('Emulation.setDeviceMetricsOverride', { width: 1280, height: 800, deviceScaleFactor: 1.5, mobile: false }, sessionId);
      const loaded = new Promise(ok => {
        const timer = setTimeout(ok, 20000);
        const listener = m => { if (m.method === 'Page.loadEventFired' && m.sessionId === sessionId) { clearTimeout(timer); listeners.delete(listener); ok(); } };
        listeners.add(listener);
      });
      await call('Page.navigate', { url: PAGES[i % PAGES.length] }, sessionId);
      await loaded;
      tabs.push({ targetId, sessionId });
    } catch (e) { failed++; console.log(`tab ${i + 1}: ${e.message}`); }
    if (tabs.length && tabs.length % 5 === 0) {
      const now = totals();
      console.log(`${String(tabs.length).padStart(4)} tabs  ${now.count} processes  ${MB(now.own)} MB private  ${MB(now.working)} MB working set  ${MB(freemem())} MB free`);
    }
  }

  await sleep(5000);
  const before = totals();
  await sleep(10000);
  const after = totals();
  console.log(`open            ${tabs.length} tabs, ${failed} failed to load, ${after.count} processes`);
  console.log(`memory          ${MB(after.own)} MB private, ${MB(after.own / Math.max(tabs.length, 1))} MB per tab`);
  console.log(`idle CPU        ${((after.cpu - before.cpu) / 10000 * 100).toFixed(1)} % of one core, all tabs left alone`);
  for (const [name, tab] of [['oldest', tabs[0]], ['newest', tabs.at(-1)]]) {
    if (!tab) continue;
    const t0 = performance.now();
    await call('Page.captureScreenshot', { format: 'png' }, tab.sessionId);
    console.log(`${name} tab     picture in ${(performance.now() - t0).toFixed(0)} ms`);
  }
  for (const tab of tabs) await call('Target.closeTarget', { targetId: tab.targetId }).catch(() => {});
  await sleep(2000);
  const left = totals();
  console.log(`closed          ${left.count} processes, ${MB(left.own)} MB private`);
} finally {
  ws.close();
  engine.kill();
}
