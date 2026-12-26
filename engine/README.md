# Slide's engine

[Blood Browser](https://github.com/context-dot-dev/blood-browser) (MIT) at a pinned commit, plus a
few patches. Its source and binaries are not stored in this repository: the build script downloads
the source and applies our changes to it.

Upstream's Windows build has no DevTools server (`serve --cdp`), which Slide needs. Ours does.

## Build (Windows x64)

You need:

- Visual Studio 2022 or 2026 with **Desktop development with C++** and **C++ Clang tools**
- Node.js, PowerShell 7
- 32 GB of RAM (the compiler peaked at 16 GB), 3 GB of disk and 20 to 30 minutes

```powershell
scripts/build-engine.ps1
```

The result is in `artifacts/engine`, a folder that runs on its own:

| File | What |
|---|---|
| `blood-browser.exe` | the engine |
| `vcruntime140.dll` | the Visual C++ runtime, for PCs without it |
| `zoneinfo/` | IANA time zone data, which Windows does not have |
| `licenses/`, `SHA256SUMS.txt` | what a release needs |

Set `BLOOD_CC` to use a `clang.exe` from somewhere else.

## What the script does

1. Downloads the Blood compiler named in `engine.json` into `.tools` and checks its SHA-256.
2. Downloads the pinned source into `engine/work` and runs `patches/apply.mjs` on it.
3. Fetches the engine's packages and lowers the whole program to LLVM IR:

   ```powershell
   $env:BLOOD_CC = '<path to clang.exe>'
   $env:BLOOD_QUERY_V2_COLD = '1'
   blood pkg fetch
   blood build app.main --emit-ir --target x86_64-pc-windows-msvc -o out/ir
   ```

   This writes about 280 `.ll` files, a `MANIFEST.txt` with the compiler flags, and `bootstrap.ps1`.
4. Adds two C files to the manifest (`native-src: roots.c 1`, `native-src: slide.c 1`), adds
   `-lcrypt32 -ladvapi32` to the link line, and runs `bootstrap.ps1`. It compiles everything in
   parallel with clang and links with lld.

We emit IR instead of building directly because the two C files have to be linked in: `roots.c`
(upstream's, reads Windows' trusted certificates) and `slide.c` (ours, ends a page process).

## The patches

| What | Why |
|---|---|
| `patches/platform.blood` | A page process connects back over loopback with a one-time secret. Windows cannot hand a child a socket pair as Linux does. |
| `patches/slide.c` | Ends a page process by id, and starts it in a sandbox. |
| With `BLOOD_BROWSER_SANDBOX=1`, page processes run under a restricted, low-integrity token | They cannot read or change the user's files, start programs, read the engine's memory or make new executable code. Files to upload must be somewhere the sandbox can read. |
| Plain-HTTP requests from an HTTPS page are sent over HTTPS | Upstream ran scripts fetched in the clear on secure pages. |
| With `BLOOD_BROWSER_BLOCK_THIRD_PARTY_COOKIES=1`, another site's cookies are neither sent nor set | Upstream has no such setting. |
| `std.os.Libc` added wherever `Sys` is asked for | std's Windows socket calls need it. |
| Screencast `minFrameInterval` (4 to 1000 ms) and a faster PNG encoder | Upstream sends at most about 30 frames a second. |
| Zone data is read from the folder in `BLOOD_BROWSER_ZONEINFO` | Windows has no `/usr/share/zoneinfo`. |
| The user agent, `navigator.platform` and client hints say Windows | A Linux label on a Windows PC gets Linux downloads, and mixed answers look odd to sites. |
| Output moves to a relay only when a page really asks to stay | Upstream moved it on any navigation from a clicked page, which halved the frame rate of that tab. |
| Events queued while a page is left are kept | A page that read cookies or made a synchronous request as it was left lost the next page's body, which showed as a blank page. |
| A page is stopped at 2 GB of memory instead of 768 MB | Past the limit all of a page's scripts died without a word. CNN, The New York Times and ynet got there while loading. |
| `SystemInfo.getProcessInfo` names the process of each page | Upstream answers with an empty list. Slide marks the tabs that use much memory. |
| `caret_web.blood` and `caret_paint.blood`: a text cursor and selections, sent in the screencast | The engine drew no cursor and no selection in fields, long field text did not scroll, and highlights were missing from the live picture. |

Not available on Windows: the `run`, `agent`, MCP, `worker` and WebDriver modes, and reuse of a used
page process. Web workers inside pages do work.

`apply.mjs` checks that every line it replaces is there, so a changed upstream fails at that step
and not with a wrong build. To move to a newer upstream, change `commit` in `engine.json`, run the
build, fix what `apply.mjs` reports, then run the checks.

## idea

Why This Pipeline Takes ~20–35 Minutes & 14 GB RAM

• BLOOD_QUERY_V2_COLD = '1': Forces a complete, uncached cold query graph evaluation across the entire browser dependency tree so every single module is lowered cleanly into the ~280 .ll files from scratch.
• Why bootstrap.ps1 Will Be Much Faster: Once blood build finishes flushing out/ir and MANIFEST.txt, step 4 compiles those ~280 .ll files plus roots.c and slide.c in parallel across all your CPU cores via clang and lld, which typically wraps up in 1–3 minutes.

Why Your Patch Set Looks Solid for Avalonia

• Loopback Handshake (platform.blood + slide.c): Replacing Unix socketpair IPC with an authenticated loopback handshake and explicit Windows process termination (TerminateProcess / job object cleanup) solves the exact multi-process isolation gaps on Windows.
• Screencast Frame Rate (minFrameInterval + Faster PNG): Dropping the floor from ~33 ms (30 fps) down to 4 ms (up to 250 fps) and speeding up PNG encoding directly eliminates CDP viewport lag when streaming frames into an Avalonia WriteableBitmap or Skia canvas.



## Check it

```powershell
node scripts/check-engine.mjs artifacts/engine/blood-browser.exe
```

Upstream's `tests/cdp/run.mjs` scores 359 of 360 on this build. The one difference: a test that opens
a `file://` page gets `net::ERR_BLOCKED_BY_CLIENT`. Not yet checked whether Linux does the same.

## Using it

The engine starts every page in UTC and US English, on every system. A client sets this for each
tab with `Emulation.setTimezoneOverride`, `Emulation.setLocaleOverride` and
`Emulation.setUserAgentOverride` (`acceptLanguage`). Set `BLOOD_BROWSER_ZONEINFO` to the
`zoneinfo` folder first. Slide does both (`src/Slide/Engine/SystemRegion.cs`).

## Releasing a binary

The licences allow it. Zip `artifacts/engine` and attach it to a
GitHub release; keep it out of the repository. Say that it is an unofficial, patched build and
that upstream's security has not been independently audited. `THIRD-PARTY.md` lists what is in it.
