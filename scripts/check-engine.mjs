// Acceptance checks for the engine's DevTools server (plan.md, milestone M1).
// Usage: node scripts/check-engine.mjs [path\to\blood-browser.exe] [--tabs N]
import { spawn, execFileSync } from 'node:child_process';
import { resolve, basename } from 'node:path';

const args = process.argv.slice(2);
const tabsAt = args.indexOf('--tabs');
const TABS = tabsAt >= 0 ? Number(args.splice(tabsAt, 2)[1]) : 30;
const EXE = resolve(args[0] ?? 'artifacts/engine/blood-browser.exe');
const TOKEN = 'check-' + Math.random().toString(36).slice(2) + Date.now().toString(36);
const sleep = ms => new Promise(r => setTimeout(r, ms));
const failures = [];
const check = (name, ok, detail = '') => {
  console.log(`${ok ? 'ok  ' : 'FAIL'} ${name}${detail ? '  ' + detail : ''}`);
  if (!ok) failures.push(name);
};

const processes = () => process.platform !== 'win32' ? [] : execFileSync('powershell.exe', ['-NoProfile', '-Command',
  `Get-CimInstance Win32_Process -Filter "Name='${basename(EXE)}'" | ForEach-Object { "$($_.ProcessId) $($_.ParentProcessId) $($_.WorkingSetSize)" }`])
  .toString().split(/\r?\n/).filter(Boolean).map(l => l.split(' ').map(Number));

const started = performance.now();
const engine = spawn(EXE, ['serve', '--cdp', '--port=0', '--no-first-page', '--allow-private-networks'],
  { env: { ...process.env, BLOOD_BROWSER_TOKEN: TOKEN }, stdio: ['ignore', 'pipe', 'pipe'] });
let log = '';
const address = await new Promise((ok, fail) => {
  const timer = setTimeout(() => fail(new Error('no address after 20 s:\n' + log)), 20000);
  const read = data => {
    log += data;
    const found = /DevTools listening on (ws:\/\/\S+)/.exec(log);
    if (found) { clearTimeout(timer); ok(found[1]); }
  };
  engine.stderr.on('data', read);
  engine.stdout.on('data', read);
  engine.on('exit', code => fail(new Error(`engine exited with ${code}:\n${log}`)));
});
check('server starts', true, `${(performance.now() - started).toFixed(0)} ms`);

const ws = new WebSocket(address, { headers: { Authorization: 'Bearer ' + TOKEN } });
await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = () => fail(new Error('websocket refused')); });
let next = 0;
const waiting = new Map(), listeners = new Set();
ws.onmessage = event => {
  const message = JSON.parse(event.data);
  if (message.id) {
    const w = waiting.get(message.id);
    waiting.delete(message.id);
    message.error ? w?.[1](new Error(message.error.message)) : w?.[0](message.result);
  } else for (const listener of [...listeners]) listener(message);
};
const call = (method, params = {}, sessionId, ms = 15000) => new Promise((ok, fail) => {
  const id = ++next;
  const timer = setTimeout(() => { waiting.delete(id); fail(new Error(method + ' timed out')); }, ms);
  waiting.set(id, [v => { clearTimeout(timer); ok(v); }, e => { clearTimeout(timer); fail(e); }]);
  ws.send(JSON.stringify({ id, method, params, sessionId }));
});
const event = (method, sessionId, ms = 30000) => new Promise((ok, fail) => {
  const timer = setTimeout(() => { listeners.delete(listener); fail(new Error('no ' + method)); }, ms);
  const listener = m => {
    if (m.method === method && (!sessionId || m.sessionId === sessionId)) {
      clearTimeout(timer); listeners.delete(listener); ok(m.params);
    }
  };
  listeners.add(listener);
});

async function openTab() {
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId);
  return { targetId, sessionId };
}
async function go(tab, url) {
  const loaded = event('Page.loadEventFired', tab.sessionId);
  const result = await call('Page.navigate', { url }, tab.sessionId);
  if (result.errorText) throw new Error(result.errorText);
  await loaded;
}
const evaluate = async (tab, expression) =>
  (await call('Runtime.evaluate', { expression, returnByValue: true }, tab.sessionId)).result.value;
const dataUrl = html => 'data:text/html;base64,' + Buffer.from(html).toString('base64');

try {
  const tab = await openTab();
  check('script runs', await evaluate(tab, '6 * 7') === 42);

  await go(tab, dataUrl(`<title>form</title><input id=i style="position:absolute;left:10px;top:10px;width:200px;height:30px">
    <button id=b style="position:absolute;left:10px;top:60px;width:100px;height:30px" onclick="document.title='clicked'">go</button>`));
  const mouse = (type, x, y) => call('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 }, tab.sessionId);
  await mouse('mousePressed', 40, 75); await mouse('mouseReleased', 40, 75);
  check('click reaches the page', await evaluate(tab, 'document.title') === 'clicked');
  await mouse('mousePressed', 30, 25); await mouse('mouseReleased', 30, 25);
  await call('Input.insertText', { text: 'שלום slide' }, tab.sessionId);
  check('typing reaches the page', await evaluate(tab, 'i.value') === 'שלום slide');

  await go(tab, 'https://example.com');
  check('https page loads', await evaluate(tab, 'document.title') === 'Example Domain');

  const shot = Buffer.from((await call('Page.captureScreenshot', { format: 'png' }, tab.sessionId)).data, 'base64');
  check('screenshot is a PNG', shot.readUInt32BE(0) === 0x89504e47, `${(shot.length / 1024).toFixed(0)} KB`);

  // Scrolling under the screencast.
  await call('Emulation.setDeviceMetricsOverride', { width: 1280, height: 800, deviceScaleFactor: 1.5, mobile: false }, tab.sessionId);
  async function scrolling(url) {
    await go(tab, url);
    let frames = 0;
    const count = m => {
      if (m.method !== 'Page.screencastFrame') return;
      frames++;
      call('Page.screencastFrameAck', { sessionId: m.params.sessionId }, tab.sessionId).catch(() => {});
    };
    listeners.add(count);
    await call('Page.startScreencast', { format: 'png', maxFramesInFlight: 3, minFrameInterval: 4 }, tab.sessionId);
    await sleep(500);
    const first = frames, t0 = performance.now();
    // 125 wheel events a second. Windows timers are too coarse to ask for that with a sleep,
    // and a frame only comes when the page moves, so a slow wheel would cap the rate. For the same
    // reason the page is scrolled down and back each second: at an end it would stand still.
    for (let next = t0; performance.now() - t0 < 4000;) {
      if (performance.now() >= next) {
        next += 8;
        call('Input.dispatchMouseEvent', { type: 'mouseWheel', x: 300, y: 400, deltaX: 0,
          deltaY: Math.floor((performance.now() - t0) / 1000) % 2 ? -30 : 30 }, tab.sessionId).catch(() => {});
      }
      await new Promise(setImmediate);
    }
    const fps = (frames - first) / ((performance.now() - t0) / 1000);
    await call('Page.stopScreencast', {}, tab.sessionId);
    listeners.delete(count);
    return fps;
  }
  const tall = `<body style="margin:0;font:16px sans-serif">` + Array.from({ length: 300 }, (_, i) =>
    `<p style="margin:0;padding:8px 40px;background:hsl(${i * 7} 60% 92%)">${i} The quick brown fox jumps over the lazy dog.</p>`).join('');
  for (const [name, url] of [['a plain page', dataUrl(tall)], ['Wikipedia', 'https://en.wikipedia.org/wiki/Web_browser']]) {
    const fps = await scrolling(url);
    check(`screencast at least 55 fps at 1280x800 @1.5x on ${name}`, fps >= 55, `${fps.toFixed(1)} fps`);
  }

  // One page process dying must not take the others with it.
  const other = await openTab();
  const gone = event('Inspector.targetCrashed', other.sessionId, 10000).then(() => true, () => false);
  call('Page.crash', {}, other.sessionId, 3000).catch(() => {});
  check('crash is reported', await gone);
  check('other tab survives the crash', await evaluate(tab, '1 + 1') === 2);
  await call('Target.closeTarget', { targetId: other.targetId }).catch(() => {});

  // A page process killed from outside, as by the task manager.
  const children = () => processes().filter(p => p[1] === engine.pid).map(p => p[0]);
  const earlier = children();
  const victim = await openTab();
  await evaluate(victim, '1');
  const own = children().filter(pid => !earlier.includes(pid));
  if (own.length === 1) {
    const died = event('Inspector.targetCrashed', victim.sessionId, 10000).then(() => true, () => false);
    process.kill(own[0]);
    check('a killed page process is reported', await died);
    check('other tab survives the kill', await evaluate(tab, '2 + 2') === 4);
    await call('Target.closeTarget', { targetId: victim.targetId }).catch(() => {});
  } else check('a killed page process is reported', false, `could not tell which process is the tab's: ${own.length} new`);

  // Many tabs, opened and closed.
  await call('Target.closeTarget', { targetId: tab.targetId });
  await sleep(500);
  const before = processes().length;
  const churn = performance.now();
  let opened = 0;
  for (let i = 0; i < TABS; i++) {
    const t = await openTab();
    if (await evaluate(t, `${i}`) === i) opened++;
    await call('Target.closeTarget', { targetId: t.targetId });
  }
  await sleep(1500);
  const after = processes();
  check(`${TABS} tabs open and close`, opened === TABS, `${((performance.now() - churn) / TABS).toFixed(0)} ms each`);
  check('closed tabs leave no processes', after.length <= Math.max(before, 3), `${before} before, ${after.length} after`);
  check('engine memory stays small', after.reduce((sum, p) => sum + p[2], 0) < 300e6,
    `${(after.reduce((sum, p) => sum + p[2], 0) / 1e6).toFixed(0)} MB in ${after.length} processes`);
} catch (error) {
  check('run completes', false, error.message);
  if (log.trim()) console.log(log.trim().split('\n').slice(-10).join('\n'));
} finally {
  ws.close();
  engine.kill();
  await sleep(1500);
  const left = processes();
  check('killing the server leaves no engine process', left.length === 0, left.length ? `${left.length} left` : '');
  for (const [pid] of left) try { process.kill(pid); } catch {}
}
console.log(failures.length ? `\n${failures.length} failed` : '\nall passed');
process.exit(failures.length ? 1 : 0);
