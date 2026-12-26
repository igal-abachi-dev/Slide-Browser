# Measurements

PC: Ryzen 9 5900X, 32 GB, RTX 2070 SUPER, Windows 11, 3840-wide 60 Hz display at 200%.
Reproduce the app numbers with `scripts/publish.ps1` then `scripts/check-window.ps1`.

## M0 baseline (2026-12-26, NativeAOT win-x64, static window, no engine)

| Metric | Result | Budget |
|---|---:|---:|
| Published size | 36.4 MB (`slide.exe` 18.4 MB + Skia, HarfBuzz, ANGLE) | 90 MB with engine |
| Window visible, cold-ish start | 886 ms | 400 ms |
| Window visible, warm start | 460 ms (includes script polling) | 400 ms |
| Working set, 1200x800 | 89 MB (private 141 MB) | 150 MB |
| Working set, maximized 4K | 85 MB (private 250 MB) | |
| Idle CPU | 0 % | about 0 % |
| NativeAOT publish time | 31 s | |

Startup is over budget. Not investigated yet.

## M0 window checks

At 200% scaling: Windows reports minimize, maximize, close and title bar hit areas
correctly, and clicking each caption button works. **Not checked:** 100% and 150%
scaling, and the snap layouts flyout itself (it needs a real mouse hover).

## M1: the engine on Windows (2026-12-26, final patched build)

`node scripts/check-engine.mjs artifacts/engine/blood-browser.exe --tabs 200`: 16 of 16 pass.

| Metric | Result |
|---|---:|
| Engine size | 24.1 MB |
| Server start | 60 ms |
| Screencast, 1280x800 @1.5x, plain page | 123.5 fps |
| Screencast, 1280x800 @1.5x, Wikipedia | 84.7 fps |
| Tab open and close, one at a time, 200 times | 39 ms each |
| Memory after closing all | 11 MB, 1 process |
| Upstream DevTools tests (`tests/cdp/run.mjs`, connect) | 359 of 360 |

Scrolling sometimes runs at about 60 fps instead of 88, with or without a click. Cause unknown.
Before the relay fix it fell to 40 fps after a click followed by navigation.

## M2: Slide showing a live page (same day, NativeAOT)

| Metric | Result | Budget |
|---|---:|---:|
| Window visible | 685 ms | 400 ms |
| Working set with one page | 206 MB (private 259 MB), 5 processes | |
| Idle CPU | 0 % | about 0 % |

Scrolling through Slide, `tools/Slide.Bench`, 10 s each, display at 60 Hz and 200%:

| Page pixels | Page | fps | frame time p50 / p95 | memory |
|---|---|---:|---:|---:|
| 2560x1600 | local | 58.1 | 16.7 / 19.3 ms | 270 MB |
| 2560x1600 | Wikipedia | 49.1 | 16.7 / 33.7 ms | 382 MB |
| 3840x2000 (4K maximized) | local | 37.4 | 31.0 / 35.3 ms | 360 MB |
| 3840x2000 (4K maximized) | Wikipedia | **29.2** | 33.2 / 50.3 ms | 436 MB |

Under the first targets (35 fps on Wikipedia at 4K, 60 fps at normal sizes) but **accepted as good
enough** on 2026-12-26. Not profiled.

## Live tabs (sample, previous engine build, compiler running alongside)

`scripts/check-tabs.mjs`, 12 real pages open together: about 135 MB private per tab, 23 % of one
core with every tab left alone, 41 ms to picture an old tab, 8 MB after closing all.

## Live tabs, 40 pages (final engine, idle PC)

`node scripts/check-tabs.mjs artifacts/engine/blood-browser.exe --tabs 40`: the same 6 public
pages, repeated, all open at once. Engine only, not Slide.

| Metric | Result |
|---|---:|
| Loaded / failed | 40 / 0, 41 processes |
| Memory | 5352 MB private, 134 MB per tab |
| CPU with every tab left alone | 66 % of one core |
| Picture of the oldest / newest tab | 34 / 44 ms |
| After closing all | 1 process, 8 MB |

These are mostly light pages. Heavy web apps will take more.

## M3 targets, through Slide (2026-12-26, patched engine with cursor and selection)

`tools/Slide.Bench`; `--size` is in logical pixels, and this screen is at 200 %.

| Page pixels | Page | Result |
|---|---|---:|
| 1920x1200 | local, 40 clicks | click to changed picture: p50 17.5 ms, p95 25.4 ms |
| 3840x2400 | local, 40 clicks | p50 41.2 ms, p95 49.3 ms |
| 1920x1200 | Wikipedia, scrolling | 59.8 fps (screen limit 60), frame p95 17.4 ms |
| 3840x2000 | Wikipedia, scrolling | 28.9 fps, frame p95 50.9 ms |

Engine alone at 1280x800 @1.5x (`check-engine.mjs`, all checks pass): 124.5 fps plain page,
86.7 fps Wikipedia.

Published AOT app (`check-window.ps1`): window in 808 ms on the first launch after publishing and
306 ms on a later one (target 400 ms); GPU drawing; idle CPU 0.78 % of one core; 44 MB on disk
without the engine; 323 MB working set in 5 processes showing Wikipedia.

## M6: beside other browsers (2026-12-26)

`scripts/compare-browsers.ps1`, packaged Slide with the final engine. Chrome and Firefox are not
installed on this PC; Edge, Brave and Vivaldi all run Chrome's engine. Edge ran in guest mode.
Throwaway profiles; window time is the median of 5 launches; memory is the private working set of
all processes 30 s after starting with that many pages. One run of each, with the PC in ordinary use.

| Browser | Window shows | Memory, 1 page | Memory, 10 pages | Processes, 10 pages |
|---|---:|---:|---:|---:|
| Slide 1.0.0 | **313 ms** | 204 MB | **1301 MB** | 23 |
| Edge 159 | 369 ms | 247 MB | 840 MB | 25 |
| Brave 159 | 336 ms | 169 MB | 699 MB | 17 |
| Vivaldi 8.3 | 349 ms | 378 MB | 1002 MB | 19 |

Slide opens first and **uses the most memory with ten pages**: every page has a process of its own with
nothing shared. Suspending unused tabs (after 30 minutes) lowers this over a working day; that is not
in these figures. The one-page budget of 150 MB (plan section 9) is missed: 204 MB.

## Ad and tracker blocking (2026-12-26)

Engine alone, one run per cell, requests finished and bytes received in 20 s, memory of the page's
process at that point. The list is `src/Slide/Browser/AdBlock.cs` (148 domains).

| Page | Blocking | Requests | KB | Load event | Page memory |
|---|---|---:|---:|---:|---:|
| bbc.com/news | off | 178 | 3577 | 7648 ms | 411 MB |
| | **on** | 99 | 1936 | **1181 ms** | **204 MB** |
| edition.cnn.com | off | 601 | 9995 | 13626 ms | 1076 MB |
| | **on** | 103 | 7607 | **3703 ms** | **555 MB** |
| ynet.co.il | off | 741 | 17875 | none in 20 s | 1419 MB |
| | **on** | 334 | 11042 | **3765 ms** | 1174 MB |
| en.wikipedia.org | off | 48 | 535 | 1074 ms | 102 MB |
| | **on** | 43 | 316 | 799 ms | 97 MB |

Against public lists, on the requests of ten news-heavy pages (3284 requests): these 148 domains match
49 % of requests, the whole-domain rules of EasyList and EasyPrivacy (100,820 domains) match 52 %. The
gap is flattering to us: the last hosts in the list were added from this same recording.

## Sandbox and privacy defaults (2026-12-26, final build)

`check-engine.mjs` with `BLOOD_BROWSER_SANDBOX` off and on, alternated, two rounds each:

| Metric | Sandbox off | Sandbox on |
|---|---:|---:|
| Screencast, plain page, fps | 124.7 / 101.2 | 125.0 / 95.7 |
| Screencast, Wikipedia, fps | 91.0 / 63.2 | 86.7 / 62.7 |
| Tab open and close, ms each | 98 / 103 | 86 / 89 |

No difference beyond the spread between rounds.

`compare-browsers.ps1 -Only Slide`, packaged build with sandbox and ad blocking: window in 278 ms
(median of 5), 211 MB with one page, 1210 MB with ten, 13 processes.

Soak, final build, 3 minutes: 23 rounds, no crash or stuck tab; engine 39 to 141 MB between rounds with
no upward trend, app and tests 77 to 69 MB, handles 494 to 483.

## Memory by process (2026-12-26, packaged build)

Private working set 20 s after starting with one page. One run of each.

| Private memory | New slide | example.com | Wikipedia |
|---|---:|---:|---:|
| Slide window (`slide.exe`) | 60 MB | 74 MB | 104 MB |
| Blood server | 1 MB | 2 MB | 5 MB |
| Blood page process | 10 MB | 15 MB | 110 MB |
| **Total** | **71 MB** | **92 MB** | **220 MB** |

On Wikipedia, `DOTNET_gcConcurrent=0` and `DOTNET_GCConserveMemory=9` with a 4 MB gen0 did not
reduce `slide.exe` beyond the spread between runs (103 to 117 MB).
