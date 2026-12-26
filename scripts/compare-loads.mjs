// Cold load times of the same pages in Slide's engine and in other installed Chromium browsers.
// Every load is a new tab with the cache off; the figure is navigation to the load event, median of three.
// Usage: node scripts/compare-loads.mjs [path\to\blood-browser.exe]
// The other browsers run with a throwaway profile in a real window. Only processes started here are stopped.
import { spawn, execFileSync } from 'node:child_process';
import { mkdtempSync, existsSync, readFileSync, rmSync } from 'node:fs';
import { resolve, dirname, join } from 'node:path';
import { tmpdir } from 'node:os';

const PAGES = [
  'https://en.wikipedia.org/wiki/Web_browser', 'https://news.ycombinator.com/',
  'https://developer.mozilla.org/en-US/docs/Web/API', 'https://github.com/context-dot-dev/blood-browser',
  'https://www.bbc.com/news', 'https://example.com/',
];
const EXE = resolve(process.argv[2] ?? 'artifacts/engine/blood-browser.exe');
const sleep = ms => new Promise(r => setTimeout(r, ms));

const appPath = name => {
  for (const hive of ['HKLM', 'HKCU']) {
    try {
      const out = execFileSync('reg', ['query', `${hive}\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths\\${name}`, '/ve'],
        { stdio: ['ignore', 'pipe', 'ignore'] }).toString();
      const path = /REG_SZ\s+"?([^"\r\n]+)/.exec(out)?.[1];
      if (path && existsSync(path)) return path;
    } catch { /* not installed */ }
  }
};

async function connect(address, headers) {
  const ws = new WebSocket(address, headers ? { headers } : undefined);
  await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = () => fail(new Error('websocket refused')); });
  let next = 0;
  const waiting = new Map(), listeners = new Set();
  ws.onmessage = event => {
    const message = JSON.parse(event.data);
    if (message.id) { waiting.get(message.id)?.(message); waiting.delete(message.id); }
    else for (const listener of [...listeners]) listener(message);
  };
  const call = (method, params = {}, sessionId) => new Promise((ok, fail) => {
    const id = ++next;
    const timer = setTimeout(() => { waiting.delete(id); fail(new Error(method + ' timed out')); }, 45000);
    waiting.set(id, m => { clearTimeout(timer); m.error ? fail(new Error(m.error.message)) : ok(m.result); });
    ws.send(JSON.stringify({ id, method, params, sessionId }));
  });
  return { call, listeners, close: () => ws.close() };
}

async function startEngine() {
  const token = 'loads-' + Math.random().toString(36).slice(2) + Date.now().toString(36);
  const child = spawn(EXE, ['serve', '--cdp', '--port=0', '--no-first-page'],
    { env: { ...process.env, BLOOD_BROWSER_TOKEN: token, BLOOD_BROWSER_ZONEINFO: join(dirname(EXE), 'zoneinfo') }, stdio: ['ignore', 'pipe', 'pipe'] });
  let log = '';
  const address = await new Promise((ok, fail) => {
    const read = data => { log += data; const found = /DevTools listening on (ws:\/\/\S+)/.exec(log); if (found) ok(found[1]); };
    child.stderr.on('data', read);
    child.stdout.on('data', read);
    child.on('exit', code => fail(new Error(`engine exited with ${code}`)));
  });
  const cdp = await connect(address, { Authorization: 'Bearer ' + token });
  return { ...cdp, stop: async () => { cdp.close(); child.kill(); } };
}

async function startChromium(path) {
  const profile = mkdtempSync(join(tmpdir(), 'slide-loads-'));
  const child = spawn(path, ['--remote-debugging-port=0', `--user-data-dir=${profile}`, '--no-first-run',
    '--no-default-browser-check',
    // Edge signs a new profile into the Windows account by itself. Guest mode signs into nothing.
    ...(/msedge/i.test(path) ? ['--guest'] : []), 'about:blank'], { stdio: 'ignore' });
  const file = join(profile, 'DevToolsActivePort');
  for (let i = 0; i < 200 && !existsSync(file); i++) await sleep(100);
  await sleep(1000);
  const [port, path2] = readFileSync(file, 'utf8').split('\n');
  const cdp = await connect(`ws://127.0.0.1:${port}${path2.trim()}`);
  return {
    ...cdp,
    stop: async () => {
      await cdp.call('Browser.close').catch(() => {});
      cdp.close();
      await sleep(2000);
      if (child.exitCode === null) child.kill();
      try { rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 500 }); } catch { /* left in temp */ }
    },
  };
}

async function load(browser, url) {
  const { targetId } = await browser.call('Target.createTarget', { url: 'about:blank' });
  try {
    const { sessionId } = await browser.call('Target.attachToTarget', { targetId, flatten: true });
    await browser.call('Page.enable', {}, sessionId);
    await browser.call('Network.enable', {}, sessionId);
    await browser.call('Network.setCacheDisabled', { cacheDisabled: true }, sessionId).catch(() => {});
    await browser.call('Emulation.setDeviceMetricsOverride', { width: 1280, height: 800, deviceScaleFactor: 1, mobile: false }, sessionId);
    const loaded = new Promise(ok => {
      const timer = setTimeout(() => ok(null), 30000);
      const listener = m => {
        if (m.method !== 'Page.loadEventFired' || m.sessionId !== sessionId) return;
        clearTimeout(timer); browser.listeners.delete(listener); ok(Date.now() - began);
      };
      browser.listeners.add(listener);
    });
    const began = Date.now();
    await browser.call('Page.navigate', { url }, sessionId);
    return await loaded;
  } catch { return null; }
  finally { await browser.call('Target.closeTarget', { targetId }).catch(() => {}); }
}

const browsers = [['Slide engine', startEngine]];
for (const name of ['msedge.exe', 'chrome.exe', 'brave.exe', 'vivaldi.exe']) {
  const path = appPath(name);
  if (path) browsers.push([name.replace('.exe', ''), () => startChromium(path)]);
}

const table = [];
for (const [name, open] of browsers) {
  const row = { browser: name };
  try {
    const browser = await open();
    for (const url of PAGES) {
      const times = [];
      for (let i = 0; i < 3; i++) {
        const t = await load(browser, url);
        if (t !== null) times.push(t);
        else if (i === 0) break; // No load event in 30 s: not worth waiting twice more.
      }
      times.sort((a, b) => a - b);
      row[new URL(url).hostname.replace('www.', '')] = times.length ? times[Math.floor(times.length / 2)] : '-';
      const seen = Object.values(row).slice(1);
      if (seen.length === 2 && seen.every(v => v === '-')) break;
    }
    await browser.stop();
  } catch (e) { row.error = e.message.slice(0, 60); }
  table.push(row);
  console.log('measured', JSON.stringify(row));

}
console.log('\nmilliseconds to the load event, cold, median of 3');
console.table(table);
