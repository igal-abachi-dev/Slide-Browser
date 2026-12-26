# Slide Browser: implementation plan

*A minimalist visual browser. Powered by Blood.*

Windows 10/11 first, then Linux and macOS. C# + Avalonia 12 (Skia, GPU-composited) for the app, the Blood Browser engine as a separate process, CDP between them.

Written 26 December 2026 against Blood Browser 0.1.1. "Measured" means it was run on your PC (Ryzen 9 5900X, RTX 2070 SUPER, 3840-wide 60 Hz display at 200% scaling). Everything else is marked as upstream's claim, an assumption or a target.

---

## 1. Summary

| Question | Decision | Why |
|---|---|---|
| C# only, or C# + Rust? | **C# only** | The heavy work (layout, JS, raster) is already in the engine process, and PNG decoding is already native code inside Skia. Base64 costs about 0.1 ms per frame. Rust would add a second toolchain and an FFI layer with nothing slow to move into it. |
| Is WSL2 needed? | **No** | The engine is built and run natively on Windows. Its CDP server does not start on Windows yet; M1 adds that. |
| Main risk | **The engine's Windows server mode (M1)** | Without it there is no native Windows Slide. It goes first, with a go/no-go gate. |
| GPU / DirectX | **Yes, for our side** | Avalonia draws through ANGLE (OpenGL ES on Direct3D 11). Blood rasterizes pages on the CPU, and we upload the result as a texture. |
| Target frame rate | **60 fps at normal window sizes, up to 48 fps at 4K** | You accepted 48 at 4K, so v1 needs no scroll prediction. See section 3. |
| Audio and video | **Not needed for v1** | Your decision. The engine does not support them anyway. |

### Corrections to idea.md

1. **`blood-browser serve --cdp` does not work on Windows.** `pkg/app/main.blood` exits with "CDP and WebDriver servers are not available in the experimental Windows build". Confirmed by running it.
2. **GitHub release v0.1.1 has no Windows file.** A native exe does exist on npm as `@context-dot-dev/blood-browser-win32-x64@0.1.1-windows.0` (38 MB, command line only). It rendered Wikipedia, Hacker News and GitHub natively on your PC.
3. **CDP does not deliver raw pixels.** Frames are PNG, JPEG or WebP in base64 JSON, so "zero-copy" is not available without changing the engine. It is also not needed: decoding is cheap (section 3).
4. **The engine's screencast cannot reach 60 fps.** `cdp_screencast.blood` has a fixed 33 ms minimum gap (`CAST_GAP`). Measured: 23 to 27 fps while scrolling.
5. **Use PNG, not JPEG.** PNG is faster in both the engine and Skia, and it is lossless, so text stays sharp.

---

## 2. What Slide is, and is not

**v1 includes:** tabs, address/search bar, back/forward/reload/stop, live page with mouse, wheel, keyboard and text input, copy/paste, page zoom, find in page, new-tab links, JavaScript dialogs, downloads, crash recovery, light and dark themes, file upload, bookmarks, history, address suggestions, restored tabs, view source.

**v1 leaves out:** extensions, sync, accounts, password manager, built-in DevTools UI, and for bookmarks: folders, tags, a bar and import.

**Limits that come from the engine:**

| Limit | Effect on Slide |
|---|---|
| No audio or video | Accepted for v1. YouTube and similar sites show a player that does not play. |
| TLS and parsers are unaudited, and page processes are not a sandbox | Not for banking, important logins or untrusted pages. Shown once on first run. |
| Sites that block bots will block it | Some sites will show a challenge page |
| WPT 71% (testharness) and 67% (reftests), test262 99.4% (upstream, 26 Dec 2026) | JavaScript language support is strong. Layout and web APIs still have visible gaps. |
| CPU raster | Cost grows with pixel count, so 4K is the hard case |

### Is it faster and lighter than Chrome, Edge or Firefox?

| | Honest answer | Source |
|---|---|---|
| Download and disk | Much lighter: a 38 MB engine plus our shell, against 273 MB for headless Chromium | Measured / upstream |
| Start and small pages | Faster: 20 ms against 144 ms from launch to picture | Upstream, vs headless Chromium |
| Real pages with scripts | About 1.8 to 2.1x faster in bulk page processing | Upstream, vs headless Chromium |
| Smooth scrolling at 4K | **Slower engine.** Chrome rasterizes on the GPU and scrolls on a compositor thread. Accepted for v1; section 5.4 is the upgrade path. | Measured for Slide only |
| Site compatibility, media | **Clearly behind** | Upstream |

Nobody has benchmarked Slide against desktop Chrome, Edge or Firefox. M6 does that, and we claim nothing before then.

---

## 3. Frame rate: what we need and what we have

**Need:** 60 fps on a 60 Hz screen, a budget of 16.7 ms per frame. On a 120/144 Hz screen Avalonia follows the display, so UI and scroll motion can run faster while page content updates as fast as the engine allows. A still page should cost 0 fps.

### Avalonia + Skia (measured, native Windows)

A new full image uploaded and drawn on every frame, which is the worst case:

| Frame size | Rate | Upload + draw, median |
|---|---:|---:|
| 1280 x 800 | 56 fps | 0.38 ms |
| 1920 x 1200 | 60 fps | 0.58 ms |
| 3840 x 2000 | 56 fps | 1.52 ms |

The rate is capped by the 60 Hz display, not by the work. **Avalonia is not the bottleneck.** (Timing is CPU time on the render thread; GPU time was not measured.)

### Blood engine (measured, Linux build in WSL2)

Scroll, then capture one PNG, repeated for 2 seconds:

| Viewport | Pixels | Wikipedia | GitHub | MDN | Skia PNG decode | Skia JPEG decode |
|---|---|---:|---:|---:|---:|---:|
| 1280x800 @1x | 1.0 MP | 151 fps | 56 fps | 157 fps | 1.2 to 2.2 ms | 5.5 ms |
| 1280x800 @1.5x | 2.3 MP | 95 fps | 91 fps | 98 fps | 3.4 to 4.3 ms | 12 ms |
| 1920x1000 @2x (your maximized window) | 7.7 MP | 39 fps | 22 fps | 48 fps | 8.6 to 11.3 ms | 35 ms |

Also measured: 71 ms from launch to ready, 0.4 ms command round trip, 1 frame in 1.5 s on a still page.

These are capture rates over a pipe from WSL2. The native Windows server does not exist yet, so its numbers are unknown until M1.

**Conclusion:** 60 fps is realistic at normal window sizes once the 33 ms gap is lifted. At 4K the engine gives 22 to 48 fps. You accepted 48 as good enough, and light pages reach it. **Heavy pages do not: GitHub measured 22 fps.** The bar for v1 is therefore at least 35 fps on typical pages at 4K, and at least 20 on heavy ones. If heavy pages feel bad in use, section 5.4 is ready to add.

---

## 4. Architecture

```
+------------------------- slide.exe (C#, .NET 10, Avalonia 12) -------------------------+
|                                                                                        |
|  UI thread               Reader task             Decode task          Render thread    |
|  tabs, address bar  -->  WebSocket in/out   -->  base64 + PNG    -->  SKImage on GPU   |
|  input events            JSON routing            into pooled bitmap                    |
|                                                                                        |
+------------------------------------------+---------------------------------------------+
                                           |  CDP over WebSocket
                                           |  127.0.0.1, random port, random token
+------------------------------------------+---------------------------------------------+
|  blood-browser (patched)   front process: targets, cookies, downloads                  |
|                              |-- page process (tab 1)                                  |
|                              |-- page process (tab 2)   one crash = one dead tab       |
+----------------------------------------------------------------------------------------+
```

### Rules

1. **The UI thread never waits on the engine.** It sends and moves on; answers arrive as events.
2. **One WebSocket for the whole app**, with one CDP session per tab (`flatten: true`).
3. **Latest frame wins.** A newer frame replaces an undrawn one. There is no queue to fall behind on.
4. **Acknowledge after decode.** That makes the engine slow down to what we can show.
5. **Only the visible tab streams.** Hidden tabs run `Page.stopScreencast`.
6. **All CDP names live in `Engine/` and `Browser/`.** UI code never builds JSON.

### Why WebSocket and not a pipe

The engine's pipe mode uses file descriptors 3 and 4, which .NET cannot pass to a child and Windows polling cannot wait on. A loopback WebSocket is one code path on all three systems, using the built-in `ClientWebSocket`. The token goes through the `BLOOD_BROWSER_TOKEN` environment variable, never the command line.

### Ideas borrowed from Chromium and Firefox

From general knowledge of these projects; their source was not opened while writing this plan.

| Idea | Where it comes from | In Slide |
|---|---|---|
| Scroll without waiting for the page | Chromium `cc`, Firefox APZ | Optional after v1 (section 5.4) |
| Frame acknowledgement as backpressure | Chromium `viz` | Screencast ack after decode |
| Merge mouse moves to one per frame | Blink input handling | `InputSender` |
| Process per tab | Both | Already in Blood |
| Drop hidden tabs' pictures | Both | Keep only the last compressed frame |

---

## 5. Design of the main parts

### 5.1 `EngineHost`: start and watch the engine

- Command: `blood-browser serve --cdp --port=0 --no-first-page --allow-private-networks`. The last flag is needed because a token otherwise blocks `localhost` sites. `--allow-local-files` stays off.
- Read the port from the stderr line `DevTools listening on ws://...`.
- Windows: put the process in a Job Object with kill-on-close, so nothing is orphaned if Slide crashes.
- If the engine dies, restart it once and reopen the tabs' URLs. If it dies again within 10 seconds, show an error page with a Retry button.
- `SLIDE_CDP=ws://...` attaches to a running engine instead (tests and development).

### 5.2 `CdpConnection`: about 200 lines

- `Task<JsonElement> Send(method, params, sessionId)` with a dictionary of pending ids, plus an event callback per session.
- Source-generated `System.Text.Json`, with no reflection, so NativeAOT works.
- **Fast path:** for `Page.screencastFrame`, find the `data` value with `Utf8JsonReader` and decode base64 straight from the receive buffer. A 1 MB frame never becomes a C# `string`.
- Every command has a timeout. Closing the socket fails all pending commands.

### 5.3 `FramePump` and `Viewport`: engine to screen

1. The reader hands over the compressed frame and its metadata (scroll offset, size).
2. The decode task writes into one of 3 pooled `SKBitmap`s, then sends the ack.
3. The new frame is published with `Interlocked.Exchange`, and `InvalidateVisual` is posted once.
4. `Viewport.Render` adds an `ICustomDrawOperation`, which takes `ISkiaSharpApiLeaseFeature` and draws the image 1:1 in device pixels.
5. A bitmap returns to the pool only after the render thread has finished with it.

Resize: stretch the last frame at once, wait 60 ms, then send `Emulation.setDeviceMetricsOverride`. Page zoom uses the same call (`width / zoom`, `deviceScaleFactor * zoom`), so it reflows properly.

Do **not** reference SkiaSharp directly. Avalonia 12.2.2 brings 3.119.4; NuGet's newest is 4.x, and mixing them breaks the native library.

### 5.4 Optional, not in v1: smoother scrolling at 4K

Build this only if heavy pages at 4K feel slow in daily use. Try the first lever before the second.

**Lever 1, smaller raster while moving.** Restart the screencast with a lower `maxWidth` during motion, then take one sharp frame when it stops. This is a small change and has no jitter.

**Lever 2, `ScrollPredictor`:**

- On wheel: send the event **and** move the current image by the same distance on the next display frame.
- When a frame arrives, its `scrollOffsetY` says how much of the movement is included. Subtract that and keep the rest.
- Limit prediction to 25% of the viewport height, and fill the uncovered strip with the page's background color.
- Predict only when the wheel moves the main page. The hover probe (5.5) would report this, so inner scroll areas are left alone.
- **Known flaw:** sticky headers move with the page for a frame or two, then snap back.
- Done when it ends at the exact engine scroll position, with no drift after 1,000 random wheel events.

### 5.5 `InputSender`: screen to engine

| Avalonia event | CDP |
|---|---|
| Pointer moved | `mouseMoved`, at most one per display frame |
| Pointer pressed / released | `mousePressed` / `mouseReleased` with `clickCount`, never merged or dropped |
| Wheel | `mouseWheel`, deltas summed per frame |
| Key down / up | `rawKeyDown` / `keyUp` with `key`, `code`, `windowsVirtualKeyCode` |
| Text input, IME commit, paste | `Input.insertText` |

App shortcuts are handled first and are not sent to the page. Copy reads the selection with `Runtime.evaluate`.

**Hover probe:** one small script, at most 10 times a second and only after movement, run in an isolated world. It returns the cursor shape and the link under the pointer.

### 5.6 Tabs

- `Tab` holds id, session, URL, title, loading state, can-go-back/forward and the last compressed frame.
- State comes only from engine events (`Target.targetInfoChanged`, `Page.frameStartedLoading`, `Page.loadEventFired`...). The UI never guesses.
- Switching tabs shows the stored last frame at once, then goes live.
- `window.open` and `target=_blank` arrive as `Target.targetCreated` with an opener, and become a tab next to the opener.
- `Inspector.targetCrashed` shows a "This slide cracked" page. Reload creates a new target, because Blood cannot revive a crashed one.

### 5.7 `UrlInput`: address or search?

A pure function with table tests: explicit scheme, then `localhost` / IP / port, then a dotted host without spaces (adds `https://`), otherwise a search. `javascript:` and `file:` are refused. Default search engine: DuckDuckGo, one constant to change. If it challenges the engine as a bot, pick another in M4.

---

### 5.75 Protection

| Threat | v1 |
|---|---|
| Popups and pop-unders | Blocked unless a click or key press paid for them (M4) |
| Malicious downloads | Never opened by Slide; marked for SmartScreen; programs need a yes (M4) |
| Look-alike addresses | The real host is emphasized; text before `@` or after `\\` is never shown as the host |
| Ads and trackers | **Not blocked.** A host block list could be added later as an option (`Network.setBlockedURLs`); it needs a list with a suitable licence and updates |
| Phishing and malware sites | **No warning list.** It would mean sending addresses to a service or shipping and updating a large list |

Tests in `tests/Slide.Tests/Fuzz` fuzz every parser of outside text with fixed seeds, and run hostile pages against the real engine.

---

### 5.8 Local data: one SQLite file

History, bookmarks, open tabs and the download list live in `%LOCALAPPDATA%\Slide\slide.db`, through `Microsoft.Data.Sqlite` with its bundled SQLite (about 2 MB, the same version on every platform). Settings stay in their JSON file.

```sql
CREATE TABLE pages(id INTEGER PRIMARY KEY, url TEXT NOT NULL UNIQUE, title TEXT NOT NULL,
  visits INTEGER NOT NULL, last_visit INTEGER NOT NULL,       -- UTC seconds
  bookmarked INTEGER NOT NULL DEFAULT 0) STRICT;              -- history and bookmarks in one place
CREATE TABLE tabs(position INTEGER PRIMARY KEY, url TEXT NOT NULL, title TEXT NOT NULL,
  active INTEGER NOT NULL) STRICT;
CREATE TABLE downloads(id INTEGER PRIMARY KEY, url TEXT NOT NULL, path TEXT NOT NULL,
  bytes INTEGER NOT NULL, finished INTEGER) STRICT;
```

- **Search is `LIKE`, not FTS5.** Measured on the development PC with 100,000 pages: about 22 ms per query, 15 ms with an FTS5 trigram index, which took the file from 32 to 41 MB. Queries run off the UI thread. If it ever feels slow, add FTS5 with the `trigram` tokenizer: it finds text inside words, Hebrew included, from 3 characters up.
- `journal_mode=WAL`, `synchronous=NORMAL`, one writer, schema changes by `PRAGMA user_version`.
- **Deleting really deletes:** `secure_delete=ON`, and no "deleted" markers. Clearing history removes every page except bookmarks, whose visit data is zeroed.
- Never stored: passwords, form contents, or the `user:password@` part of an address. Cookies only if you turn on "keep me logged in" (below), and never in this file.

---

### 5.9 Staying up: many tabs, many days

Slide is for office, accounting and technical work: it must run for days with many tabs and not lose work.

**Measured** (`scripts/check-tabs.mjs`, 40 real pages open together): about 134 MB per live tab, 66% of one core with every tab left alone (some sites keep running scripts), an old tab still answers in 34 ms, and closing all returns to one 8 MB process. At that size a 16 GB PC holds some tens of live tabs, not hundreds (an estimate). The engine accepts `Page.setWebLifecycleState` and ignores it, and has no virtual time, so a tab cannot be frozen.

| Need | How |
|---|---|
| Many tabs | **Suspend** background tabs: close the page, keep address, title, scroll position and last picture; reload when shown. After a while unused, and sooner when the PC runs low on memory. |
| No lost work | Never suspend a tab that Slide has sent typing, a paste or a picked file since its document loaded, one reached by submitting a form, one that asks before being left, one a script opened or that has such a window, or anything while a download runs. As a second check ask the page whether any field differs from its default (`value !== defaultValue`, `checked`, `selected`); the `value` attribute does not show what was typed. A suspended tab says so. State a page keeps only in its own scripts, and the tab's back history, do not survive: the setting turns suspension off. |
| Typed text | Changed fields are read every 2 s into memory, never passwords or card numbers, and offered back after a crash or engine restart. Not written to disk: it does not survive Slide or the PC stopping. |
| Engine dies | Start it again and bring the tabs back, without being asked. Today Slide only says "restart Slide". |
| Heavy tabs | An amber line on the tab: faint from 256 MB of private memory, plain from 512 MB; the tooltip gives the number. Weighed every 5 s from the engine's list of page processes. |
| One runaway page | A per-process memory limit on the Job Object Slide already has (`JOB_OBJECT_LIMIT_PROCESS_MEMORY`; no engine change). Start high, about 2 GB, so that real web apps are not killed. That the engine then reports the tab as crashed is still to be tested. The engine has its own, lower limit: upstream 768 MB, which CNN, NYTimes and ynet passed while loading; patched to 2 GB (2026-12-26). |
| Days of use | A soak test that opens, navigates, closes and suspends for 72 hours, sampling memory, handles and CPU. A crash log kept on this PC, never sent anywhere. |

**Before relying on it for accounting:** the engine's security, TLS included, has not been audited, and heavy web apps may be slow or broken without a JIT. Test the actual apps first. Logins are lost whenever the engine restarts, unless "keep me logged in" is on.

---

### 5.10 Security and privacy (added 2026-12-26)

| What | How |
|---|---|
| Sandbox | With `BLOOD_BROWSER_SANDBOX=1` the engine starts page processes under a restricted, low-integrity token, with no child processes and no new executable code (`engine/patches/slide.c`). No fallback: if it cannot, the page does not start |
| Uploads | The sandbox cannot read the user's files, so `Browser/Uploads.cs` gives it a copy of each picked file |
| HTTPS first | `Browser/PageSession.Guard.cs` holds plain documents and answers with a redirect; failure asks before going on without HTTPS |
| Mixed content | Engine patch: plain requests from a secure page are sent over HTTPS |
| Third-party cookies | Engine patch, on by default; the setting applies at the next start |
| Tracking | `Browser/NavigationRules.cs` removes click-tracking parameters; `Sec-GPC` is sent |
| Ads | A built-in host list through `Network.setBlockedURLs`, with a switch per site |

**Not covered:** tabs are not walled off from each other; folders every account can read stay readable;
network access is not limited; the front process trusts its page processes; no revocation check; the
HSTS header is not read; no security audit.

## 6. UI and UX

The logo is the design system: **tabs are glass slides, and the blood drop is the live one.**

```
+--------------------------------------------------------------------------------+
| [● Wikipedia     x] [ Hacker News   x] [ GitHub   x]  +              _  []  X  |  36 px
|  <  >  R   [  en.wikipedia.org/wiki/Web_browser                         ]   =  |  40 px
|~~~~~~~~ 2 px crimson line while loading ~~~~~~~~                               |
|                                                                                |
|                             live page viewport                                 |
|                                                                                |
|  https://link-under-the-pointer                                                |
+--------------------------------------------------------------------------------+
```

- **Crimson has one job: "live".** It marks the active tab's drop (pulses while loading), the loading line and the focus ring. Nothing else is red; errors use amber.
- **Address bar:** shows host and path, with the host emphasized. Focus selects everything. `http://` shows "Not secure". `https://` shows **no padlock**, because the engine's TLS is unaudited.
- **Motion:** 120 ms ease-out for tab open/close and hover, off when the system asks for reduced motion.
- **Tabs** shrink to a minimum width, then scroll. Middle-click closes; drag reorders.
- **New tab:** the address bar, focused, on an empty glass background. No news, no tiles.
- **Accessibility:** every control has a name, a visible focus state and a keyboard path. Page content is not exposed to screen readers in v1, which is a real gap.

| Token | Dark | Light |
|---|---|---|
| Window | `#14171D` | `#F3F5F7` |
| Surface (active tab, address bar) | `#2B323E` | `#FFFFFF` |
| Text / muted | `#E8ECF1` / `#98A2B0` | `#14171D` / `#5A6472` |
| Glass edge | white 14% | black 10% |
| Live | `#F01E3C` | `#B80D25` |

Font: the system UI font (Segoe UI Variable on Windows 11). Corner radius: 8.

| Keys | Action | Keys | Action |
|---|---|---|---|
| Ctrl+T / Ctrl+W | New / close tab | Ctrl+L, F6 | Address bar |
| Ctrl+Shift+T | Reopen closed tab | Ctrl+R, F5 / Esc | Reload / stop |
| Ctrl+Tab, Ctrl+1..9 | Switch tab | Ctrl+F | Find in page |
| Alt+Left / Right | Back / forward | Ctrl +, -, 0 | Zoom |
| Ctrl+Shift+PageUp / PageDown | Move tab left / right |
| F10, Alt+F / Shift+F10 | Browser menu / page menu |
| Ctrl+D / Ctrl+H | Bookmark / history | Ctrl+J / Ctrl+U | Downloads / view source |

On macOS, Cmd replaces Ctrl.

---

## 7. Repository structure

```
Slide-Browser/
  plan.md  idea.md  README.md  Slide.slnx  Directory.Build.props
  branding/
  engine/
    engine.json            pinned upstream commit, compiler version and checksum
    patches/               apply.mjs + the two files it adds
    README.md              how to build and release it
  scripts/                 build-engine.ps1, check-engine.mjs, publish.ps1, check-window.ps1
  src/Slide/               one app project, output name: slide
    Program.cs  App.axaml(.cs)
    Engine/    EngineHost.cs  CdpConnection.cs  CdpTypes.cs
    Browser/   BrowserSession.cs  Tab.cs  UrlInput.cs  Settings.cs
    View/      Viewport.cs  FramePump.cs  FrameDrawOp.cs  InputSender.cs
    UI/        MainWindow.axaml(.cs)  TabStrip.axaml(.cs)  AddressBar.axaml(.cs)
               FindBar.axaml(.cs)  Theme.axaml  Icons.axaml
  tests/Slide.Tests/       Unit/  Ui/ (Avalonia.Headless)  Engine/ (real engine)  Pages/ (local HTML)
  tools/Slide.Bench/       fps, latency, memory, site check
  scripts/                 build, publish and check scripts
  docs/perf.md             measured numbers
```

**Size rules:** about 2,500 lines of C# for v1, no file over 300 lines, namespace `Slide.Browser`.

**Packages:** `Avalonia.Desktop` and `Avalonia.Themes.Simple` 12.2.2, and from M4 `Microsoft.Data.Sqlite`. For tests: `Avalonia.Headless.XUnit` 12.2.2 with `xunit.v3` 3.2.2 (it does not accept xunit 4). No ReactiveUI, no DI container, no MVVM framework: plain `INotifyPropertyChanged` with compiled bindings.

**Runtime:** .NET 10 (LTS), published with NativeAOT.

---

## 8. Milestones

Two tracks run side by side, so the engine port does not block the UI:

```
Engine:  M1 Windows server + 60 fps patch ----------+
Shell:   M0 skeleton -> M2 live page -> M3 input ---+-> M4 daily use -> M5 polish -> M6 ship
```

**Every milestone is done only when** the build has 0 warnings, all tests pass, no file exceeds 300 lines, and the measured numbers are written into `docs/perf.md`.

### M0. Skeleton

| Task | How |
|---|---|
| Solution | `Directory.Build.props` (nullable, warnings as errors), one app and one test project. No git or CI: the owner does all git work. |
| Window with theme | `MainWindow` with the client area extended into the title bar, tokens from section 6, static tabs |
| AOT check | Publish the empty window with NativeAOT now, not at the end |

**Done when**
- [x] `dotnet test` and `scripts/publish.ps1` pass locally
- [x] The AOT build opens a themed window; its size, startup time and memory are recorded as the baseline
- [ ] Snap layouts, resize, maximize and dragging work on Windows 11 at 100% and 200% scaling

### M1. Native Windows engine (highest risk)

| Task | How |
|---|---|
| Reproduce the build | Build the **unmodified** engine on this PC with the native Windows Blood 0.0.21 compiler (in `.tools/`) and Visual Studio `clang`: `--emit-ir`, then compile and link. |
| Patch 1: page process | `unix_pair` returns "not supported" on Windows. The page process connects back to the server over loopback and proves itself with a one-time secret. It is started with std's `spawn_io` and ended through a three-call C file. Slide puts the engine in a kill-on-close Job Object (M2), which its page processes inherit. |
| Patch 1: guards | Remove the Windows refusals in `main.blood`. Provide Windows versions or no-ops for `setrlimit`, `SIGPIPE`, `/dev/fd` listing and child reaping. Start with `--process-per-page` to avoid worker reuse. |
| Patch 2: frame rate | Make `CAST_GAP` a `minFrameInterval` parameter, and use the faster `delivery_png` encoder that screenshots already use |
| Script it | `scripts/build-engine.ps1` builds from the patched sources and records SHA-256 |

**Done when**
- [x] `blood-browser.exe serve --cdp` runs on Windows 11 without WSL (Windows 10 needs no separate test: your call, 2026-12-26)
- [x] Upstream's `tests/cdp/run.mjs` passes on Windows at the same rate as on Linux, or every difference is listed
- [x] 200 tabs opened and closed leave no process and no growing memory
- [x] Killing one page process leaves the other tabs alive
- [x] Screencast reaches at least 55 fps at 1280x800 @1.5x on the Wikipedia test page

**Go/no-go gate.** First prove one page process answering `Runtime.evaluate` on Windows. If that fails, choose between:
- **Plan B:** `slide.exe` starts the page processes itself and speaks the engine's internal framed protocol. This avoids porting the front process but still needs the page process to run on Windows, and cookie and target handling would move into C#.
- **Plan C:** ship Linux and macOS first and wait for upstream's Windows server.

### Lessons from an earlier Avalonia app

From the desktop toolkit comparison in `zodiac-modern/desktop`. Its numbers are for that app, not Slide.

| Lesson | Where it applies |
|---|---|
| Replacing a whole list re-creates every control. Applying only the changed rows took one step from 1479 to 597 ms. | **Done:** `TabStrip.Show` matches tabs by id and updates them in place (tested) |
| Avalonia falls back to CPU drawing without saying so. Check which graphics path is really in use. | **Done:** `GraphicsProbe` writes it to stderr; GPU on the development PC. `Slide.Bench` (M2) reports it too |
| Memory only means something summed over the app and its child processes. | **Done** in `scripts/check-window.ps1`. M6 uses the same count |
| "Window visible" is not "usable". | M6: time startup to the first painted page |
| Ship the C runtime beside the app, and check which DLLs load on a machine that lacks them. | M6: the engine is linked against the Visual C++ runtime |
| A Windows Sandbox file gives a repeatable clean-machine check. It may need a second PC. | M6 |
| Synthetic key packets do not behave like a real IME. | M3: IME and Hebrew are accepted by hand, not only by tests |
| Dialogs keep Tab inside, close on Escape and give focus back. | M4: in-tab dialogs |

### M2. Live page

| Task | How |
|---|---|
| `EngineHost`, `CdpConnection` | Sections 5.1 and 5.2 |
| `FramePump`, `Viewport`, `FrameDrawOp` | Section 5.3 |
| One tab, address bar, navigation | `Target.createTarget`, `attachToTarget`, `Page.navigate`, `Page.reload`, history commands |
| `UrlInput` | Section 5.7, with table tests |
| `Slide.Bench` | Scrolls a local page and reports fps, frame-time p50/p95 and memory |

**Done when**
- [x] Typing `example.com` shows the live page; back, forward, reload and stop work
- [x] Text is pixel-sharp at 100%, 150% and 200% (test compares the drawn viewport with the engine's own screenshot)
- [x] Resizing never shows a blank or permanently blurry page
- [x] A still page causes 0 redraws per second and about 0% CPU in `slide.exe`
- [x] Closing or killing Slide leaves no engine process

### M3. Interaction and smoothness

| Task | How |
|---|---|
| `InputSender` | Section 5.5, with recorded event-to-CDP tests |
| Hover probe | Cursor shape and link status text |
| Text | Keyboard layouts, dead keys, IME through Avalonia's text input client, clipboard |
| Form controls | Check how the engine draws an open `<select>` and date inputs. If it draws nothing, add a small Avalonia popup. |
| File upload | `Page.setInterceptFileChooserDialog`; on `Page.fileChooserOpened` show Avalonia's file picker and send the choice with `DOM.setFileInputFiles`. Only files you pick are ever sent, and cancel sends nothing. The server has both commands; neither is tried on Windows yet. |

**Done when**
- [x] On a local test page: click, double-click, drag-select, type, Tab between fields, submit, copy and paste all work, each with a test against the real engine
- [ ] Hebrew and one IME language can be typed into a field (Hebrew typed by hand by the owner, 2026-12-26; Japanese arrives in a test, no input method tried by hand)
- [ ] Scrolling: at least 55 fps at 1280x800 @1.5x. Maximized at 4K, at least 35 fps on Wikipedia and MDN and at least 20 on GitHub (normal size: 60 fps, the screen limit; 4K Wikipedia: 29 fps, accepted as good enough; MDN and GitHub not measured)
- [x] Click-to-visible-change is at most 50 ms median at 1280x800 @1.5x
- [x] After fast scrolling, the last picture shown matches the engine's final scroll position
- [x] A test page receives a picked file, several files for a `multiple` input, and nothing on cancel

### M4. Daily use

| Task | How |
|---|---|
| Tabs | Section 5.6: strip, reorder, reopen, popups, stop/start streaming |
| Dialogs | Alert, confirm, prompt and leave-page as an in-tab panel. The docs list `Page.handleJavaScriptDialog` as "Refused", so test it on day one. |
| Downloads | `Browser.setDownloadBehavior` to the Downloads folder. A list (Ctrl+J) with progress, cancel and show in folder. Never open files automatically. Mark each file as from the internet (Windows `Zone.Identifier`), so SmartScreen checks it when run, and ask before keeping a program or script (`.exe .msi .bat .cmd .ps1 .vbs .js .scr .lnk .iso`). |
| Popup blocker | The engine lets any script open any number of windows. Slide closes one that no click or key press in the last 5 s paid for, one window per press, and offers it behind "Popup blocked". |
| Find, zoom, context menu | Find by injected script; zoom per site; menu with open in new tab, copy, copy link, reload |
| Address suggestions | Visited pages (address, title, last visit, count) kept in one local file with a size limit. The address bar offers the best few matches, ranked by how often and how recently; arrows choose, Enter opens. |
| Autocomplete | A visited host that starts with what is typed is filled in, selected, so typing on replaces it |
| Search suggestions | From the chosen search engine, after the local matches. They send what is typed to that engine, so never for anything that is or may be an address (or holds `@`), and one setting turns them off. |
| Scrollbar | The engine draws none, so Slide lays a thin one over the right edge: the thumb follows the page and can be dragged. Only the thumb takes the pointer. The page itself only, not scrolling boxes inside it. |
| Menus | Browser menu: new and reopen slide, history, bookmarks, downloads, zoom, find, save as PDF, view source, settings, about. Right-click: link (open in new slide, copy address), image (open, copy address, save), selection (copy, search), field (cut, copy, paste, select all), and always back, forward, reload, select all, view source. |
| Restore tabs | Save the open tabs' addresses and order as they change, and open them again at the next start. Addresses only: no form contents or cookies. A tab loads when first shown. |
| Local data | Section 5.8. Build it first: suggestions, restored tabs, bookmarks and history all read it. |
| Bookmarks | A star in the address bar (Ctrl+D). Bookmarked pages rank first in suggestions and are listed in the history view. No folders. |
| History view | Ctrl+H: search, open, delete one, clear all. |
| Site info | A button at the left of the address bar with a neutral icon (never a padlock): HTTPS or not, how many cookies the site has, "clear this site's data", and the zoom level. No certificate details: the engine does not give them. |
| Crash and error pages | Crashed tab, no network, bad certificate. No "proceed anyway" button in v1. |
| Staying up | Section 5.9: suspend background tabs, restart a dead engine and restore tabs, memory limit per page process, local crash log |
| Keep me logged in | **Opt-in, off by default.** Save the cookies (`Storage.getCookies`) as they change and on exit, to their own file encrypted for your Windows account (DPAPI); put them back (`Network.setCookies`) at start and after an engine restart. Turning it off deletes the file, and "clear cookies" empties both. It does not protect against other programs running as you, and sites that keep their login in `localStorage` will still ask again. |

**Done when**
- [ ] 20 open tabs: switching shows the stored picture within 1 display frame and is live within 100 ms
- [x] `Page.crash` in one tab shows the crash page, and Reload recovers it
- [x] `target=_blank` and `window.open` open as tabs
- [x] Typing the start of a visited address or title suggests it, and clearing history removes it
- [x] Typing the start of a visited host completes it, and deleting stays deleted
- [x] Search suggestions appear for words; nothing that may be an address is sent
- [x] A long page has a scrollbar thumb that follows and drags; a short one has none
- [x] Every item in both menus does what it says, with a test
- [x] After a restart, or after killing Slide, the same tabs come back in the same order
- [x] One setting turns both off and deletes what was stored
- [x] A bookmark survives a restart and "clear all history"; a deleted page is gone from the file
- [x] The downloads list shows progress, and cancel stops the transfer
- [x] A downloaded file carries the internet mark, and a program is kept only after a yes
- [x] A window opened without a click or key press is blocked, and can be opened by choice
- [x] The published AOT app reads and writes the database
- [x] Killing the engine brings it and every tab back within 10 s, with no click
- [x] A page that eats memory crashes alone at the limit
- [ ] 100 tabs stay open on a 16 GB PC; suspended ones come back on their address and scroll position
- [x] A tab with typed input is never suspended
- [x] Site info shows the right cookie count, and clearing it logs the test site out
- [x] With "keep me logged in" on, a test site stays logged in across a restart and across a killed engine; off, it does not, and no cookie file exists
- [x] The cookie file holds no readable cookie name or value
- [x] Every shortcut in section 6 has a UI test
- [ ] You browse with it for a full day, and every problem found is filed (first tries by the owner went well, 2026-12-26)

### M5. Polish

| Task | How |
|---|---|
| Final visuals | Light and dark themes, motion, empty states, high-contrast check |
| Icon | **Done:** `src/Slide/Assets/slide.ico`, from `branding/logo-final.png` at 48 to 256 px, one drawn slide with its drop at 16 to 32 px. The cut-out `logo.png` is on the new-slide screen. |
| Settings | One JSON file and one small page: theme, search engine, download folder |
| View source | Ctrl+U: the page as it is now, after JavaScript (`DOM.getDocument`, `DOM.getOuterHTML`), as read-only searchable text. Not the server's original response. |
| First run | One screen: what Slide is, and what not to use it for |

**Done when**
- [x] Text contrast is at least 4.5:1 in both themes (automated check)
- [ ] The whole app works without a mouse
- [x] Screenshots at 100%, 150% and 200% reviewed and approved by you (owner, 2026-12-26)

### M6. Ship

| Task | How |
|---|---|
| Package | `scripts/package.ps1`: one Windows x64 zip with the AOT app, engine, licenses, `NOTICES.txt` and its SHA-256. No installer wizard. |
| Install | `scripts/install.ps1`, run by one PowerShell line from a release: download, check the SHA-256, unpack to `%LOCALAPPDATA%\Programs\Slide`, Start menu shortcut, no admin. Running it again updates; `-Uninstall` removes it and keeps the profile. |
| winget | After the first release, a manifest for the same zip, submitted by the owner. It adds no Start menu shortcut, so it comes second. |
| Signing | The files are unsigned, so SmartScreen warns on a browser download. A certificate costs money: the owner decides. |
| Linux, macOS | Later: the owner set them aside (2026-12-26). Same code with the patched engine; test the title bar, Cmd keys and signing |
| Site check | 50 public sites, 4 at a time: loads, not blank, title present, screenshot saved. Compare with Chrome by eye and list what fails. |
| Fair benchmark | Slide against Chrome, Edge and Firefox on this PC: startup, memory with 1 and 10 tabs, scroll smoothness, load time. Publish the losses too. |

**Done when**
- [x] It needs nothing that Windows 11 does not have: checked from the files it loads (a clean machine is not required, owner 2026-12-26) (`package.ps1` checks every import)
- [x] The performance budget below is met, or each miss is explained
- [x] A short soak test ends with no crash, no stuck tab and no steady growth in memory or handles (the 72-hour run was dropped, owner 2026-12-26; 3 minutes, 23 rounds, final build)
- [x] The web apps you work in daily have been tried, and what fails is listed (owner, 2026-12-26: tried, worked well, nothing to list)
- [x] The README states the engine's limits plainly

---

## 9. Performance budget

| Metric | Target | Measured (2026-12-26, final build) | Met |
|---|---|---|---|
| Window visible after launch | 400 ms | 278 ms (median of 5); about 800 ms on the first start after publishing | yes, except that first start |
| Engine ready | 150 ms | Server start 60 ms | yes |
| Page content, 2.3 MP | 60 fps | 60 fps through Slide, the screen limit | yes |
| Page content, 7.7 MP (4K) | 35 fps typical, 20 fps heavy pages | Wikipedia 29 fps, plain page 37 | **no** for typical pages |
| Idle page | 0 fps, about 0% CPU | Still pages are not redrawn; idle CPU 0 to 0.8% of a core | yes |
| Memory, shell with one tab | 150 MB | 211 MB, all processes | **no** |
| Unpacked size | 90 MB | 70 MB | yes |

Why the two misses:
- **4K:** pages are drawn on the CPU and each frame crosses the DevTools connection as a PNG. Which of
  the two dominates was not profiled. The owner accepted it as good enough.
- **Memory:** the target was a guess made before the app existed. It covers `slide.exe`, the engine's
  server, the page's own process and a spare one kept ready; Brave needs 169 MB and Edge 247 MB for
  the same page. The per-process split was not measured.

---

## 10. Tests

| Layer | What | Needs the engine |
|---|---|---|
| Unit | `UrlInput`, CDP routing, input mapping, port-line parsing | No |
| UI | Tabs, shortcuts, focus, themes with `Avalonia.Headless` and a fake CDP server | No |
| Engine | Navigate, click, type, dialog, popup, crash on local pages in `tests/.../Pages` | Yes |
| Bench | fps, latency, memory; fails on a 20% regression on the same machine | Yes |
| Public sites | The 50-site check, run by hand or nightly. It never blocks a merge, because sites change. | Yes |

Engine tests use only local pages, so they give the same result every time. Upstream's own WPT, test262 and Playwright results cover the engine; we do not repeat them.

---

## 11. Risks

| Risk | Chance | Response |
|---|---|---|
| Windows server port is harder than it looks | **High** | Goes first, has a gate, UI work continues without it, plans B and C |
| Upstream changes quickly (pre-alpha) | High | Pin the source zip by hash, keep patches small, update deliberately |
| 4K scrolling feels slow on heavy pages | Medium | Accepted for v1. Add section 5.4 if daily use shows it matters. |
| Malicious page exploits the engine | Medium | Clear warning, no local files, loopback + token, Job Object. Look at AppContainer after v1. |
| Logins are lost on restart | Certain in v1 | The engine saves profiles only without a token. Accepted for v1: every session is private. Revisit after a TLS audit. |

---

## 12. Working time

If I implement it, the shell milestones (M0, M2 to M5) are roughly 15 to 30 minutes of my working time each, including builds and tests, and excluding your review. M1 cannot be estimated honestly yet: how long the engine takes to build, and how many attempts the port needs, are both unknown. The reproduce-the-build task answers the first question.

## 13. First steps

1. M0: repository, solution, themed window, AOT baseline.
2. M1: reproduce the unmodified Windows engine build locally, then patch it.
3. M2 against the native engine from M1.

**Decisions for you**
- **Git:** decided. The owner does all git and GitHub actions; work happens in the local folder only.
- **Search engine:** DuckDuckGo unless you prefer another.
- **Logins:** v1 forgets cookies on exit. Say so if you need them kept.
