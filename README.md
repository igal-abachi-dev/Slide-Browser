<p align="center">
  <img src="src/Slide/Assets/logo.png" alt="Slide Browser logo" width="150">
</p>

<h1 align="center">Slide Browser</h1>

<p align="center">
  A minimalist, native browser for work, built with C# and Avalonia.<br>
  <em>Powered by Blood.</em>
</p>

# Slide-Browser
A minimalistic fast modern browser , built with C#(native aot) &amp; Avalonia(skia), powered by Blood headless browser via CDP(Chrome DevTools Protocol)

![Slide Browser window](docs/screenshot.png)

Slide is a small, quiet browser: tabs, an address bar and the page.
 It is a native app over
[Blood Browser](https://github.com/context-dot-dev/blood-browser), a browser engine written in the
Blood language, with no Chromium, WebView2 or Gecko inside. It runs on 64-bit Windows 11.

## Install

Windows 11, 64-bit. Paste this into PowerShell:

```powershell
irm https://github.com/igal-abachi-dev/Slide-Browser/releases/latest/download/install.ps1 | iex
```

It downloads the latest release, checks its SHA-256, unpacks it to `%LOCALAPPDATA%\Programs\Slide`
and adds **Slide Browser** to the Start menu. No administrator rights and nothing else to install.

- **Update:** close Slide and run the same line again.
- **Remove:** Windows Settings, Installed apps, Slide Browser. Your profile (`%LOCALAPPDATA%\Slide`) stays.
- **By hand:** download `Slide-win-x64.zip` from **Releases**, unpack it anywhere and run `slide.exe`.

The files are not signed with a certificate, so Windows may warn before running a copy downloaded
by hand. The checksum catches a damaged download; it does not prove who built the release.


![Slide Browser window 2](docs/browser-about.png)

## Is it for you?

**Good for** reading, documentation and everyday work sites. Try your own sites first, especially
sign-ins through another site and file upload.

**Not for**
- banking or other high-value logins: the engine has had no independent security audit and does not
  check whether a certificate was revoked
- anonymity: sites can tell the engine apart from common browsers
- web development: there are no developer tools and no JIT compiler
- anyone who needs sync, saved passwords, extensions, audio or video

## Features

**Browsing**
- Tabs you can reorder, reopen and close with a middle click; new-tab links open as tabs
- Popups are blocked: a page gets a new window only for your click or key press, and you can still open it
- Address bar that searches too, emphasizes the site's host name and marks plain `http` as "Not secure"
- Find in page, per-site zoom, context menu, copy and paste, file upload, save as PDF
- A thin scroll bar, and a site button: HTTPS or not, stored cookies, clear the site's data
- Settings: theme, search engine (DuckDuckGo by default), download folder, memory and privacy
- Downloads with progress and cancel; nothing is ever opened automatically, programs are kept only
  after you say so, and files are marked as coming from the internet
- View source: the page as it is after its scripts have run

**Security and privacy, on by default**
- **Sandboxed pages:** the processes that run pages cannot read or change the files in your user
  profile, start programs, read the engine's memory or create new executable code
- **Uploads:** a page gets a copy of the files you pick, and nothing else
- **HTTPS first:** plain addresses are tried over HTTPS. Slide opens one without it only when you press
  "Continue without HTTPS", and warns if your history shows that the site used HTTPS before. Intranet
  names, IP numbers and unusual ports are left as they are
- What a secure page asks for over plain HTTP is fetched over HTTPS
- Third-party cookies are blocked, with a setting to allow them
- Tracking parameters (`utm_*`, `fbclid`, `gclid` and others) are removed from addresses, and sites are
  told not to sell or share your data (Global Privacy Control)
- Ads and trackers are not fetched, with a switch for each site and a setting

**Your data stays on your PC**
- History, bookmarks and address suggestions in one local file; clearing really deletes
- Search suggestions send the words you type to your search engine, never addresses, and can be turned off
- Address suggestions and completion from the pages you have visited
- Open tabs come back after a restart
- "Keep me logged in" (Windows) is off unless you turn it on; cookies are then encrypted for your user account
- A crash log that stays on this PC and leaves web addresses out
- No accounts, sync or telemetry

**Made to stay up**
- Each page runs in its own process, so one crashed page does not take the others with it
- A tab holding much memory gets an amber line along its foot (faint from 256 MB, plain from 512 MB),
  and its tooltip says how much, so you know which to close
- Background tabs left unused are suspended to save memory and CPU, sooner when memory runs short,
  never one with something you typed
- What you typed in a form can be put back after a crash (never passwords or card numbers)
- Each page has a memory limit (2 GB in the engine, a 4 GB backstop from Windows), so a runaway page ends alone
- If the engine stops, Slide starts it again and restores your tabs

**Look and feel**
- Tabs as glass slides; a crimson drop marks the live one
- Light and dark themes, keyboard access throughout, motion off when your system asks for it

## Limits

Read these before you rely on Slide. They come from the engine.

- **Security has not been independently audited.** The engine's TLS and parsers are unreviewed. Do not
  use Slide for banking or other high-value logins, or for sites you do not trust.
- **The sandbox is narrower than Chrome's.** It keeps a hijacked page out of your user profile, but not
  out of folders that every account on the PC can read (often true of a `D:` drive). It does not wall
  one tab off from another or limit network access, and the engine's main process trusts what page
  processes tell it.
- **Certificate revocation is not checked,** and the HSTS header is not read.
- **No audio or video.**
- **Some sites will not work.** JavaScript support is strong, but layout and web APIs have gaps,
  and sites that block automated browsers may show a challenge.
- **Heavy web apps are slower** than in Chrome or Firefox: there is no JIT compiler, and pages are
  drawn on the CPU. Large 4K windows are the hardest case.
- **Page content is not exposed to screen readers.**
- **No list of phishing or malware sites.** Ad blocking uses a short built-in list of servers, not a
  full filter list.
- **A suspended tab loses its back history** and anything the page held only in its scripts. Suspension
  can be turned off in Settings.

## Keyboard shortcuts

`slide.exe https://example.com https://news.ycombinator.com` opens those addresses, each in its own tab.

| Keys | Action | Keys | Action |
|---|---|---|---|
| Ctrl+T, Ctrl+W | New tab, close tab | Ctrl+L, F6 | Address bar |
| Ctrl+Shift+T | Reopen closed tab | Ctrl+R, F5 / Esc | Reload / stop |
| Ctrl+Tab, Ctrl+1..9 | Switch tab | Ctrl+F | Find in page |
| Alt+Left, Alt+Right | Back, forward | Ctrl +, -, 0 | Zoom |
| Ctrl+D, Ctrl+H | Bookmark, history | Ctrl+J, Ctrl+U | Downloads, view source |
| Ctrl+Shift+O, Ctrl+P | Bookmarks, save as PDF | Ctrl+, | Settings |
| Ctrl+Shift+PageUp, PageDown | Move the tab left, right | | |
| F10, Alt+F | Browser menu | Shift+F10 | Menu for the focused link or field |

## Measured

One PC (Ryzen 9 5900X, RTX 2070 SUPER, Windows 11, 4K display at 200%, 60 Hz), 26 December 2026.

| Browser | Window shows | Memory, 1 page | Memory, 10 pages |
|---|---:|---:|---:|
| **Slide** | **278 ms** | 211 MB | 1210 MB |
| Edge 159 | 369 ms | 247 MB | 840 MB |
| Brave 159 | 336 ms | **169 MB** | **699 MB** |
| Vivaldi 8.3 | 349 ms | 378 MB | 1002 MB |

Slide opens first and uses the most memory with ten pages, because nothing is shared between its page
processes. The other browsers were measured earlier the same day. Memory is all of a browser's
processes, 30 seconds after starting.

| Also | Result |
|---|---:|
| Scrolling Wikipedia, 1920x1200 pixels | 60 fps, the screen's limit |
| Scrolling Wikipedia, 4K maximized | 29 fps |
| Click to changed picture, 1920x1200 | 18 ms median |
| Release download | 32 MB zip, 70 MB unpacked |
| Cost of the sandbox | none that could be measured |

### Where the memory goes

Task Manager shows several processes. The small Blood process is the engine's server; each page runs in
a second one, which is the large one.

| Private memory | New slide | example.com | Wikipedia |
|---|---:|---:|---:|
| Slide window (`slide.exe`) | 60 MB | 74 MB | 104 MB |
| Blood server | 1 MB | 2 MB | 5 MB |
| Blood page process | 10 MB | 15 MB | 110 MB |
| **Total** | **71 MB** | **92 MB** | **220 MB** |

- **The page:** most likely its content, scripts, images and drawing buffers at the screen's scaling
  (200% here). It grows with the page.
- **The window:** most likely Avalonia, Skia and the graphics driver, plus full-size pictures of the
  page. It was not broken down further, and .NET garbage collector settings made no difference.
- **Many tabs** are what adds up. A tab left unused for 30 minutes is suspended, which frees its page
  process.

How these were taken, and more of them: [docs/perf.md](docs/perf.md).

## How it works

```
 Slide (C#, Avalonia, Native AOT)          Blood Browser engine
 +-----------------------------+   CDP    +------------------------+
 | tabs, address bar, viewport | <------> | server                 |
 | decode frames, draw on GPU  |  frames  | sandboxed page process |
 +-----------------------------+          +------------------------+
```

Slide starts the engine, talks to it over the Chrome DevTools Protocol, receives pictures of the
page and draws them pixel for pixel with Avalonia and Skia. Each page has its own process. When
Slide closes, the engine goes with it.


## Architecture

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

Design notes are in [plan.md](plan.md)

## Engine fixes

Besides bringing the DevTools server to Windows, our patches change these things in Blood Browser (at
the pinned version). Apart from the sandbox they are not specific to Windows, but they have been built
for Windows only.

| Problem in the engine | What we changed |
|---|---|
| The live picture stream (screencast) was held to about 30 frames a second | The client sets the frame interval, and pictures use a faster PNG encoder |
| After a click that led to another page, the tab scrolled at half the frame rate from then on | Output is relayed only when a page really asks to stay |
| A page that read cookies or made a synchronous request while being left could make the next page come up blank | Events queued during that time are kept |
| Large pages (news sites among them) stopped running their scripts, silently, at 768 MB of memory | A page is stopped at 2 GB instead |
| Page processes ran with all of your rights | On Windows they start under a restricted, low-integrity token: your files are out of reach, and they can start no program and make no new executable code |
| A secure page ran scripts it had fetched over plain HTTP | Such requests are sent over HTTPS |
| Another site's cookies were always sent and stored | They can be blocked, and Slide blocks them unless you allow them |
| No text cursor or selection in fields, long field text did not scroll, and highlights were missing from the live picture | The engine draws them and sends them in the screencast |

The patches are in [engine/patches](engine/patches).

---

slice browser has 2 blood processes:
blood-browser.exe serve --cdp --port=0 --no-first-page --allow-private-networks

and each tab has its own:
blood-browser.exe __cdp-pool-page

## Build from source (Windows x64)

You need:

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Visual Studio 2022 or 2026 with **Desktop development with C++** and **C++ Clang tools**
- [PowerShell 7](https://github.com/PowerShell/PowerShell) and [Node.js](https://nodejs.org)
- To build the engine: 32 GB of RAM (the compiler peaked at 16 GB) and 20 to 30 minutes

Run these from the repository root in PowerShell 7:

| To | Run | Takes |
|---|---|---|
| Build the engine (once, and after changing `engine\patches`) | `scripts\build-engine.ps1` | 20 to 30 minutes |
| Build and start Slide | `.\run.cmd` | about a minute the first time |
| Rebuild after changing the app | `.\run.cmd rebuild` | about a minute |
| Package a release | `scripts\package.ps1` | 1 to 2 minutes |

`package.ps1` builds the app itself, adds the engine already in `artifacts\engine` and writes the release
files to `artifacts\release`. After changing the engine, run `build-engine.ps1` first.

To publish a release, attach the three files in `artifacts\release` to it under the same names:
`Slide-win-x64.zip`, `Slide-win-x64.zip.sha256` and `install.ps1`.

Slide looks for the engine in `SLIDE_ENGINE`, then beside its own executable, then in
`artifacts\engine`.

This repository holds no engine source or binaries, only a pinned version, a small set of patches
and the build script. See [engine/README.md](engine/README.md).

## Development

```powershell
dotnet build Slide.slnx                 # warnings are errors
dotnet test tests/Slide.Tests           # engine tests are skipped until the engine is built
scripts\publish.ps1                     # Native AOT build into artifacts\win-x64
scripts\check-window.ps1                # checks the real window: hit areas, GPU, memory, idle CPU
node scripts/check-engine.mjs artifacts/engine/blood-browser.exe
node scripts/check-tabs.mjs artifacts/engine/blood-browser.exe --tabs 40
dotnet run -c Release --project tools/Slide.Bench    # scroll frame rate
```

| Path | What |
|---|---|
| `src/Slide/UI` | Views, palette, icons, styles |
| `src/Slide/Browser` | Tabs, page sessions, address parsing, settings |
| `src/Slide/Engine` | Engine process and DevTools connection |
| `src/Slide/Data` | History, bookmarks, open tabs and cookies kept on this PC |
| `src/Slide/View` | Decoding and drawing the page |
| `tests/Slide.Tests` | xUnit tests with headless Avalonia |
| `tools/Slide.Bench` | Scroll benchmark |
| `engine` | Engine patches and pinned versions |

Design notes are in [plan.md](plan.md), measured performance in [docs/perf.md](docs/perf.md) and
contribution rules in [AGENTS.md](AGENTS.md).

## License

Slide is under the [BSD 3-Clause License](LICENSE).

## Credits

Built on [Blood Browser](https://github.com/context-dot-dev/blood-browser) (MIT), the
[Blood compiler](https://github.com/anomalyco/blood), [Avalonia](https://avaloniaui.net) and
[Skia](https://skia.org). Releases include the licences of everything they ship.
