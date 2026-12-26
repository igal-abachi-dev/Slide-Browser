// Slide's changes to Blood Browser, applied to a fresh copy of its sources.
// Usage: node engine/patches/apply.mjs <blood-browser source folder>
// Every edit names the text it replaces and how often, so an upstream change fails here, loudly.
import { copyFileSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(process.argv[2] ?? '');
const app = join(root, 'pkg', 'app');
const read = file => readFileSync(join(app, file), 'utf8').replaceAll('\r\n', '\n');
const write = (file, text) => writeFileSync(join(app, file), text);

function edit(file, pairs) {
  let text = read(file);
  for (const [from, to, count = 1] of pairs) {
    const found = text.split(from).length - 1;
    if (found !== count) throw new Error(`${file}: expected ${count}, found ${found} of: ${from.slice(0, 90)}`);
    text = text.split(from).join(to);
  }
  write(file, text);
}

// 1. A DevTools server on Windows.

copyFileSync(join(here, 'platform.blood'), join(app, 'platform.blood'));
copyFileSync(join(here, 'slide.c'), join(root, 'packaging', 'windows', 'slide.c'));

edit('worker.blood', [
  ['Sys.read(0, mut into[at..])?', 'fd_read(PAGE_FD, mut into[at..])?'],
  ['Sys.send(0, bytes[at..], MSG_NOSIGNAL)?', 'fd_send(PAGE_FD, bytes[at..], MSG_NOSIGNAL)?'],
  ['priv fn worker_limits(hard: u64) needs { Sys } {\n',
   'priv fn worker_limits(hard: u64) needs { Sys } {\n    // Windows has none of these; its Job Object is the limit there.\n    if std.os.target() is .Windows { return }\n'],
  ['    fn resolve_root(der: [u8]) -> i32 = "blood_windows_chain";\n',
   '    fn resolve_root(der: [u8]) -> i32 = "blood_windows_chain";\n    @target(os: "windows")\n    fn slide_kill(pid: u32) -> i32 = "slide_kill";\n    @target(os: "windows")\n    fn slide_spawn(args: [u8], env: [u8]) -> i32 = "slide_spawn";\n'],
]);
edit('package.blood', [['"blood_windows_chain", ', '"blood_windows_chain", "slide_kill", "slide_spawn", ']]);
edit('cdp_cycle.blood', [
  ['Sys.recv(0, mut line.buf.slice_mut(0, 16384), MSG_DONTWAIT)', 'page_recv_now(mut line.buf.slice_mut(0, 16384))'],
  ['Sys.read(0, mut buf.slice_mut(0, 16384))', 'fd_read(PAGE_FD, mut buf.slice_mut(0, 16384))'],
  ['let _ = Sys.shutdown(0, 2)', 'fd_shutdown(PAGE_FD)'],
  ['std.sys.Poll.register(mut poller, 0, ', 'std.sys.Poll.register(mut poller, PAGE_FD, '],
]);
edit('cdp_front.blood', [
  ['if pipe { Sys.write(fd, bytes)? } else { Sys.send(fd, bytes, MSG_NOSIGNAL | MSG_DONTWAIT)? }',
   'if pipe { fd_write(fd, bytes)? } else { fd_send(fd, bytes, MSG_NOSIGNAL | MSG_DONTWAIT)? }'],
  ['prepared ?? spawn_page("", ["blood-browser", mode], f.env)?', 'prepared ?? spawn_own_page(["blood-browser", mode], f.env)?'],
]);
edit('cdp_pool.blood', [
  ['spawn_page("", ["blood-browser", POOL_PAGE_ARG], f.env) ?? return', 'spawn_own_page(["blood-browser", POOL_PAGE_ARG], f.env) ?? return'],
  // A used page process isn't parked on Windows: it can't prove it is clean.
  ['    if f.cfg.process_per_page || f.cfg.tool_policy.enabled || f.quit || f.spares.len() >= MAX_SPARES { return false }\n',
   '    if std.os.target() is .Windows { return false }\n    if f.cfg.process_per_page || f.cfg.tool_policy.enabled || f.quit || f.spares.len() >= MAX_SPARES { return false }\n'],
]);

// The server's other calls on its sockets and children, wherever they are.
const calls = [
  [/let _ = Sys\.close\(([^()]+)\)/g, 'fd_close($1)'],
  [/let _ = std\.sys\.ProcSys\.kill\(([^()]+), 9\)/g, 'child_kill($1)'],
  [/std\.sys\.ProcSys\.wait\(/g, 'child_wait('],
  [/Sys\.recv\(/g, 'fd_recv('],
  [/Sys\.read\(/g, 'fd_read('],
];
for (const file of ['cdp_front.blood', 'cdp_pool.blood', 'cdp_target.blood']) {
  let text = read(file);
  for (const [pattern, to] of calls) text = text.replace(pattern, to);
  const left = text.match(/\bSys\.(close|recv|read|send|write|shutdown)\(|std\.sys\.ProcSys\.(kill|wait)\(/g);
  if (left) throw new Error(`${file}: still has ${left}`);
  write(file, text);
}

edit('main.blood', [
  [`            if std.os.target() is .Windows { std.sys.Stdio.eprintln("blood-browser: CDP pages are not available in the experimental Windows build"); return 2 }
            return cdp_page_main(web.WindowSeed.empty())`,
   `            if std.os.target() is .Windows && !connect_wire() { return 2 }
            return cdp_page_main(web.WindowSeed.empty())`],
  [`            if std.os.target() is .Windows { std.sys.Stdio.eprintln("blood-browser: pool pages are not available in the experimental Windows build"); return 2 }
            let seed`, `            if std.os.target() is .Windows && !connect_wire() { return 2 }
            let seed`],
  [`if std.os.target() is .Windows { std.sys.Stdio.eprintln("blood-browser: CDP and WebDriver servers are not available in the experimental Windows build"); return 2 }`,
   `if std.os.target() is .Windows && wants_driver(args) { std.sys.Stdio.eprintln("blood-browser: the WebDriver server is not available in the experimental Windows build"); return 2 }`],
]);

// std's Windows socket calls need `std.os.Libc`. Whoever calls a function that needs `Sys` holds `Sys`
// too, so adding it wherever `Sys` is asked for is complete.
let widened = 0;
for (const file of readdirSync(app).filter(f => f.endsWith('.blood') && !f.includes('test'))) {
  const text = read(file);
  const next = text.replace(/needs \{([^}]*)\}/g, (all, list) => {
    if (!/(^|[\s,])Sys\s*(,|$)/.test(list) || list.includes('std.os.Libc')) return all;
    widened++;
    return `needs { std.os.Libc, ${list.trim()} }`;
  });
  if (next !== text) write(file, next);
}

// 2. Time zones. Windows has no zone database, so the client says where one is.

edit('../net/protocol.blood', [['    pub font_config: str = ""\n', '    pub font_config: str = ""\n    pub zone_dir: str = ""\n']]);
edit('../netio/files.blood', [['        if c.home.is_empty() { c.home = std.sys.Env.var("USERPROFILE") ?? "" }\n',
  '        if c.home.is_empty() { c.home = std.sys.Env.var("USERPROFILE") ?? "" }\n        if c.zone_dir.is_empty() { c.zone_dir = std.sys.Env.var("BLOOD_BROWSER_ZONEINFO") ?? "" }\n']]);
edit('../netio/io.blood', [[`        .ReadFile { id, path } => {
            match move (try std.sys.Fs.read_regular_bounded(path, 268435456)) {`,
`        .ReadFile { id, path } => {
            let zones = "/usr/share/zoneinfo/"
            let from = if std.os.target() is .Windows && !io.config.zone_dir.is_empty() && path.starts_with(zones) {
                std.path.join(io.config.zone_dir, base.own(path[zones.len()..path.len()]))
            } else { path.clone() }
            match move (try std.sys.Fs.read_regular_bounded(from, 268435456)) {`]]);

// 3. A Windows build says it is on Windows, everywhere a page or a site can look, so that no two
// answers disagree. It still names itself.

edit('../net/identity.blood', [
  ['{ "MacIntel" } else { "Linux x86_64" }', '{ "MacIntel" } else if std.os.target() is .Windows { "Win32" } else { "Linux x86_64" }'],
  ['} else {\n    "Mozilla/5.0 (X11; Linux x86_64)',
   '} else if std.os.target() is .Windows {\n    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/151.0.0.0 Safari/537.36 blood-browser/0.1"\n} else {\n    "Mozilla/5.0 (X11; Linux x86_64)'],
]);
edit('../engine/web/win_navigator.blood', [['ua_text(rt,"platform","Linux")',
  'ua_text(rt,"platform",if std.os.target() is .Windows { "Windows" } else { "Linux" })']]);
edit('bidi_hints.blood', [['put_header(mut headers,"Sec-CH-UA-Platform","\\"Linux\\"")',
  'put_header(mut headers,"Sec-CH-UA-Platform",if std.os.target() is .Windows { "\\"Windows\\"" } else { "\\"Linux\\"" })']]);

// 4. Scrolling stays fast after a click. A navigation from a clicked page moved all later output to a
// relay (two more threads for each message) in case the page asked to stay, which halved the frame
// rate of that tab for good. It now moves only when the page does ask.

edit('cdp_nav.blood', [
  [`        // The page may stop here for a prompt: what was said so far has to be out. Pages nobody touched
        // can't, and sending from here costs the page two more threads for each later message (web.Relay).
        if c.touched && p.host.tools.out is .Some(s) { send_out(mut c, s.tx) }
`, ''],
  ['control_leave(c, mut p, frame)', 'control_leave(mut c, mut p, frame)'],
  ['control_leave(c,mut p,frame)', 'control_leave(mut c,mut p,frame)'],
]);
edit('control_window.blood', [
  ['priv fn control_leave(c: Cdp,', 'priv fn control_leave(mut c: Cdp,'],
  ['    web.ask_dialog(mut p.host,"beforeunload",',
   '    // A prompt is now certain: what was said so far has to be out before it.\n    if p.host.tools.out is .Some(s) { send_out(mut c, s.tx) }\n    web.ask_dialog(mut p.host,"beforeunload",'],
]);

// 5. A faster screencast: the client may set the frame interval, and pictures use the quick PNG encoder.

edit('cdp_screencast.blood', [
  ['    every: u64 = 1\n', '    every: u64 = 1\n    /// Pictures are at least this far apart.\n    gap: u64 = CAST_GAP\n'],
  ['every: std.f64.max(1.0, j_num(v, "everyNthFrame", 1.0)).to_u64(), ',
   'every: std.f64.max(1.0, j_num(v, "everyNthFrame", 1.0)).to_u64(), gap: (std.f64.clamp(j_num(v, "minFrameInterval", 33.0), 4.0, 1000.0) * 1000000.0).to_u64(), '],
  ['if x.waiting >= x.most || now < x.at + CAST_GAP { continue }', 'if x.waiting >= x.most || now < x.at + x.gap { continue }'],
  ['        cast_one(mut c, mut p, i, marks)\n    }\n    now + CAST_GAP\n',
   '        cast_one(mut c, mut p, i, marks)\n    }\n    let next = CAST_GAP\n    for x in c.casts { next = std.num.min(next, x.gap) }\n    now + next\n'],
  ['image.png_encode(img)? } } catch', 'delivery_png(raster.Bitmap { w: img.w, h: img.h, px: std.mem.take(mut img.pixels) }, false)? } } catch'],
]);
// 6. A page that read cookies, or made a synchronous request, while it was left lost the next document's body.

edit('cdp_nav.blood', [["    p.host.backlog = move backlog\n    let done = head.clone()\n",
  "    // Leaving the old document runs its handlers, and one that waits on the network (reading\n    // document.cookie does) queues what comes meanwhile, the new document's body included. Keep it.\n    let arrived = std.mem.take(mut p.host.backlog)\n    p.host.backlog = move backlog\n    for e in move arrived { p.host.backlog.push(move e) }\n    let done = head.clone()\n"]]);

// 7. A text cursor and selection in fields, and a screencast that sends them.

copyFileSync(join(here, 'caret_web.blood'), join(root, 'pkg', 'engine', 'web', 'slide_caret.blood'));
copyFileSync(join(here, 'caret_paint.blood'), join(root, 'pkg', 'paint', 'slide_caret.blood'));
edit('cdp_screencast.blood', [
  ['    let h = std.bytes.Bytes.new()\n    for d in 0u32..p.host.documents() {', '    let h = std.bytes.Bytes.new()\n    p.slide_snapshot()\n    for d in 0u32..p.host.documents() {'],
  ['        h.push_u32_le(p.host.view.images.len().to_u32())\n', '        h.push_u32_le(p.host.view.images.len().to_u32())\n        p.host.slide_marks(mut h)\n'],
]);
edit('../engine/web/page_render.blood', [
  ['    h.pictures.editors.clear()\n', '    h.pictures.editors.clear()\n    h.pictures.caret = slide_caret(h)\n'],
]);
edit('../paint/images.blood', [
  ['    pub editors: Map<u32,str> = Map.new()\n', '    pub editors: Map<u32,str> = Map.new()\n    /// The text cursor and selection of the focused node, set by the page.\n    pub caret: Option<Caret> = .None\n'],
]);
edit('../paint/controls.blood', [
  ['    if label.is_empty() && !button && !select {\n', '    let typed = base.own(label)\n    if label.is_empty() && !button && !select {\n'],
  ['    if !label.is_empty() && !area.is_empty() {\n        clip_rect(mut p,snap(area,v.scale))\n        if textarea {\n            draw_editor(',
   '    let mine: Option<Caret> = if textarea || input && !button && !file && !picker { field_caret(v.images, n.ix) } else { .None }\n    if (!label.is_empty() || mine.is_some()) && !area.is_empty() {\n        clip_rect(mut p,snap(area,v.scale))\n        let wraps = !is_word(attr(d,n,"wrap"),"off")\n        if mine is .Some(c) { area = field_scrolled(mut db,ts,typed,area,textarea,wraps,c) }\n        if label.is_empty() {} else if textarea {\n            draw_editor('],
  ['            } else { paint_label(mut p,mut db,ts,layout.label_case(ts,label),area,y,color,button) }\n        }\n    }\n',
   '            } else { paint_label(mut p,mut db,ts,layout.label_case(ts,label),area,y,color,button) }\n        }\n        if mine is .Some(c) { field_marks(mut p,mut db,ts,typed,area,textarea,wraps,c) }\n    }\n'],
]);
edit('../paint/text.blood', [
  ['    if ts.shadows.len() > 0 { text_shadows(', '    if v.images.caret is .Some(c) && box.node.is_some() && c.node == box.node.ix { editing_caret(mut p,fr,box,run,c.at,x,band.0,band.1,color) }\n    if ts.shadows.len() > 0 { text_shadows('],
]);

// 8. A page is stopped at 2 GB, not 768 MB: past it all its scripts die without a word, and large
// news and office pages get there. Reclaiming memory still starts from upstream's own figure.
edit('../engine/js/call.blood', [
  ['pub const PAGE_LIMIT: u64 = 805_306_368\n',
   'pub const PAGE_LIMIT: u64 = 805_306_368\n/// Slide: where a page is stopped.\npub const PAGE_CEILING: u64 = 2_147_483_648\n'],
  ['rt.read_rss = read_limit(std.perf.rss_bytes() ?? 0,PAGE_LIMIT,rt.read_rss)',
   'rt.read_rss = read_limit(std.perf.rss_bytes() ?? 0,PAGE_CEILING,rt.read_rss)'],
  ['    let limit = if rt.asked { rt.read_rss } else { PAGE_LIMIT }\n    if resident(mut rt, bytes)',
   '    let limit = if rt.asked { rt.read_rss } else { PAGE_CEILING }\n    if resident(mut rt, bytes)'],
  ['priv fn weigh(mut rt: Runtime) fails { Throw } {\n    let limit = if rt.asked { rt.read_rss } else { PAGE_LIMIT }',
   'priv fn weigh(mut rt: Runtime) fails { Throw } {\n    let limit = if rt.asked { rt.read_rss } else { PAGE_CEILING }'],
]);

// 9. Which process holds each page, so the client can say which tab is heavy. Upstream answers with
// an empty list.
edit('cdp_target.blood', [[
  '        "SystemInfo.getProcessInfo" => "{\\"processInfo\\":[]}"\n',
  ['        "SystemInfo.getProcessInfo" => {',
    '            let rows: Vec<str> = []',
    '            for t in 0..f.targets.len() {',
    '                if f.targets[t].live && f.targets[t].pid > 0 && sees(f, f.sessions[s].peer, f.targets[t].ctx) {',
    '                    rows.push("{\\"type\\":\\"renderer\\",\\"id\\":' + '$' + '{f.targets[t].pid},\\"cpuTime\\":0,\\"targetId\\":\\"' + '$' + '{f.targets[t].id}\\"}")',
    '                }',
    '            }',
    '            "{\\"processInfo\\":[' + '$' + '{std.text.join(rows, ",")}]}"',
    '        }',
    ''].join('\n'),
]]);

// 10. A secure page asks for nothing over plain HTTP. Upstream sends it as written, so anyone on the
//     network can rewrite a script that then runs inside the HTTPS page. The address is upgraded; a server
//     without HTTPS then fails, which is what Chrome does with scripts.
edit('../netio/exchange.blood', [[
  '    let ji = j.to_u64()\n    let scheme = io.jobs[ji].url.scheme.clone()\n',
  ['    let ji = j.to_u64()',
    '    io.jar.strict = io.config.block_third_party_cookies',
    '    if io.jobs[ji].req.dest != .Document && io.jobs[ji].url.scheme == "http" && !is_trustworthy(io.jobs[ji].url)',
    '        && io.jobs[ji].page is .Some(secure_page) && secure_page.scheme == "https" {',
    '        if (try std.url.parse("https://' + '$' + '{io.jobs[ji].url.text[7..]}")).ok() is .Some(upgraded) { io.jobs[ji].url = upgraded }',
    '    }',
    '    let scheme = io.jobs[ji].url.scheme.clone()',
    ''].join('\n'),
]]);

// 11. Third-party cookies can be refused, as Brave does: a request to another site than the page's own
//     then neither sends nor keeps its ordinary cookies. Partitioned cookies still work. Off unless asked.
edit('../netio/jar.blood', [
  ['pub struct Jar { priv list: Vec<Cookie> }', 'pub struct Jar { priv list: Vec<Cookie>, pub strict: bool = false }'],
  ['        if rel == .Cross && c.same_site != "None" && (!nav || c.same_site == "Strict") { continue }\n',
    '        if rel == .Cross && c.same_site != "None" && (!nav || c.same_site == "Strict") { continue }\n        if jar.strict && rel == .Cross && !nav && c.partition == "" { continue }\n'],
  ['    if c.same_site != "None" && rel == .Cross && !nav { return }\n',
    '    if c.same_site != "None" && rel == .Cross && !nav { return }\n    if jar.strict && rel == .Cross && !nav && c.partition == "" { return }\n'],
]);
edit('../net/protocol.blood', [['    pub zone_dir: str = ""\n', '    pub zone_dir: str = ""\n    pub block_third_party_cookies: bool = false\n']]);
edit('../netio/files.blood', [[
  '        if c.zone_dir.is_empty() { c.zone_dir = std.sys.Env.var("BLOOD_BROWSER_ZONEINFO") ?? "" }\n',
  '        if c.zone_dir.is_empty() { c.zone_dir = std.sys.Env.var("BLOOD_BROWSER_ZONEINFO") ?? "" }\n        if (std.sys.Env.var("BLOOD_BROWSER_BLOCK_THIRD_PARTY_COOKIES") ?? "") == "1" { c.block_third_party_cookies = true }\n',
]]);

console.log(`patched: ${widened} permission lists widened`);
