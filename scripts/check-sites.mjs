// Loads public sites in the engine, four at a time: does each load, show something and have a title?
// Saves a screenshot of each and results.json. Look through the pictures: a number cannot say "it looks right".
// Usage: node scripts/check-sites.mjs [path\to\blood-browser.exe] [--out folder] [--only text]
import { spawn } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { resolve, dirname, join } from 'node:path';

const SITES = `
google.com duckduckgo.com bing.com en.wikipedia.org/wiki/Web_browser he.wikipedia.org
github.com stackoverflow.com news.ycombinator.com developer.mozilla.org/en-US/docs/Web/API learn.microsoft.com
microsoft.com apple.com amazon.com ebay.com aliexpress.com
youtube.com reddit.com x.com linkedin.com facebook.com
bbc.com/news cnn.com nytimes.com theguardian.com reuters.com
office.com outlook.live.com docs.google.com dropbox.com notion.so
slack.com zoom.us trello.com atlassian.com gitlab.com
npmjs.com pypi.org nuget.org hub.docker.com avaloniaui.net
ynet.co.il walla.co.il gov.il globes.co.il xe.com
quickbooks.intuit.com xero.com paypal.com stripe.com openstreetmap.org
`.trim().split(/\s+/);

const args = process.argv.slice(2);
const option = (name, fallback) => {
  const at = args.indexOf(name);
  return at >= 0 ? args.splice(at, 2)[1] : fallback;
};
const OUT = resolve(option('--out', 'artifacts/sites')), ONLY = option('--only', '');
const EXE = resolve(args[0] ?? 'artifacts/engine/blood-browser.exe');
const TOKEN = 'sites-' + Math.random().toString(36).slice(2) + Date.now().toString(36);
const sleep = ms => new Promise(r => setTimeout(r, ms));
mkdirSync(OUT, { recursive: true });

let engine, ws, next = 0, restarts = -1;
const waiting = new Map(), listeners = new Set();

async function start() {
  restarts++;
  engine = spawn(EXE, ['serve', '--cdp', '--port=0', '--no-first-page'],
    { env: { ...process.env, BLOOD_BROWSER_TOKEN: TOKEN, BLOOD_BROWSER_ZONEINFO: join(dirname(EXE), 'zoneinfo') }, stdio: ['ignore', 'pipe', 'pipe'] });
  let log = '';
  const address = await new Promise((ok, fail) => {
    const read = data => { log += data; const found = /DevTools listening on (ws:\/\/\S+)/.exec(log); if (found) ok(found[1]); };
    engine.stderr.on('data', read);
    engine.stdout.on('data', read);
    engine.on('exit', code => fail(new Error(`engine exited with ${code}:\n${log}`)));
  });
  ws = new WebSocket(address, { headers: { Authorization: 'Bearer ' + TOKEN } });
  await new Promise((ok, fail) => { ws.onopen = ok; ws.onerror = () => fail(new Error('websocket refused')); });
  ws.onmessage = event => {
    const message = JSON.parse(event.data);
    if (message.id) { waiting.get(message.id)?.(message); waiting.delete(message.id); }
    else for (const listener of [...listeners]) listener(message);
  };
}

const call = (method, params = {}, sessionId, ms = 20000) => new Promise((ok, fail) => {
  const id = ++next;
  const timer = setTimeout(() => { waiting.delete(id); fail(new Error(method + ' timed out')); }, ms);
  waiting.set(id, m => { clearTimeout(timer); m.error ? fail(new Error(method + ': ' + m.error.message)) : ok(m.result); });
  ws.send(JSON.stringify({ id, method, params, sessionId }));
});

// What the page shows: its words, open shadow trees included, and how much of it is drawn things.
const LOOK = `(() => {
  let text = 0, things = 0;
  const walk = root => { for (const e of root.querySelectorAll('*')) {
    if (e.shadowRoot) walk(e.shadowRoot);
    if (/^(IMG|SVG|CANVAS|VIDEO|INPUT|BUTTON)$/i.test(e.tagName)) things++;
    for (const n of e.childNodes) if (n.nodeType === 3 && !/^(SCRIPT|STYLE|NOSCRIPT)$/.test(e.tagName)) text += n.textContent.trim().length;
  } };
  walk(document);
  return { title: document.title, text, things, url: location.href, start: (document.body?.innerText ?? '').replace(/\\s+/g, ' ').slice(0, 160) };
})()`;

async function visit(site, index) {
  const result = { site };
  const name = `${String(index + 1).padStart(2, '0')}-${site.replace(/[^a-z0-9]+/gi, '_').slice(0, 40)}.png`;
  let targetId;
  try {
    ({ targetId } = await call('Target.createTarget', { url: 'about:blank' }));
    const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
    await call('Page.enable', {}, sessionId);
    await call('Emulation.setDeviceMetricsOverride', { width: 1280, height: 800, deviceScaleFactor: 1, mobile: false }, sessionId);
    const began = Date.now();
    const loaded = new Promise(ok => {
      const timer = setTimeout(() => ok(false), 30000);
      const listener = m => { if (m.method === 'Page.loadEventFired' && m.sessionId === sessionId) { clearTimeout(timer); listeners.delete(listener); ok(true); } };
      listeners.add(listener);
    });
    const went = await call('Page.navigate', { url: 'https://' + site }, sessionId, 35000);
    if (went.errorText) result.error = went.errorText;
    else {
      result.loaded = await loaded;
      result.seconds = Math.round((Date.now() - began) / 100) / 10;
      await sleep(3000); // Pages that build themselves after load.
      const seen = await call('Runtime.evaluate', { expression: LOOK, returnByValue: true }, sessionId);
      // A page that is busy or broken may not answer the question; its picture still says something.
      if (seen.result?.value) Object.assign(result, seen.result.value);
      else result.unread = seen.exceptionDetails?.exception?.description ?? seen.exceptionDetails?.text ?? JSON.stringify(seen.result);
      const shot = await call('Page.captureScreenshot', { format: 'png' }, sessionId, 30000);
      const png = Buffer.from(shot.data, 'base64');
      writeFileSync(join(OUT, name), png);
      Object.assign(result, { picture: name, bytes: png.length });
    }
  } catch (e) { result.error = e.message; }
  if (targetId) await call('Target.closeTarget', { targetId }).catch(() => {});
  return result;
}

// Blank: next to no words and nothing drawn, or a picture that packs down to one flat colour.
const verdict = r => r.error ? 'error' : r.unread ? 'could not be read' : (r.text < 40 && r.things < 3) || r.bytes < 9000 ? 'blank'
  : !r.title ? 'no title' : !r.loaded ? 'load never ended' : 'ok';

await start();
const list = SITES.filter(s => s.includes(ONLY));
const results = [];
for (let at = 0; at < list.length; at += 4) {
  if (engine.exitCode !== null) await start();
  const four = await Promise.all(list.slice(at, at + 4).map((site, i) => visit(site, SITES.indexOf(site))));
  for (const r of four) {
    r.verdict = verdict(r);
    results.push(r);
    console.log(`${r.verdict.padEnd(16)} ${r.site.padEnd(42)} ${r.seconds ?? '-'} s  ${r.text ?? '-'} chars  ${r.error ?? r.title ?? ''}`.slice(0, 170));
  }
}
ws.close();
engine.kill();
writeFileSync(join(OUT, 'results.json'), JSON.stringify(results, null, 1));
const count = v => results.filter(r => r.verdict === v).length;
console.log(`\n${results.length} sites: ${count('ok')} ok, ${count('blank')} blank, ${count('error')} error, ` +
  `${count('could not be read')} could not be read, ${count('no title')} without a title, ${count('load never ended')} never finished loading; engine restarts ${restarts}`);
console.log(`Pictures and results.json in ${OUT}`);
