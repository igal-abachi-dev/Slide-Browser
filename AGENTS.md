# Slide Browser

A minimalist visual browser. C# + Avalonia 12 (Skia) app over the Blood Browser engine
(separate process, Chrome DevTools Protocol). Windows 10/11 first, then Linux and macOS.

`plan.md` is the design and the milestones. `docs/perf.md` holds measured numbers.

## Rules

- **No git actions and no GitHub workflows.** The owner does all of that. No commits,
  branches, pushes, forks or issues. Work on local files only.
- No Rust, no WebView, no Chromium. No MVVM framework, ReactiveUI or DI container.
- Do not reference SkiaSharp directly: use the version Avalonia brings.
- Source files stay under 300 lines. The app stays NativeAOT-clean: no reflection,
  source-generated JSON, compiled bindings.
- Builds have 0 warnings (warnings are errors).
- Claim only what was run or measured. Write numbers into `docs/perf.md`.

## Commands (PowerShell, from the repo root)

| Task | Command |
|---|---|
| Build | `dotnet build Slide.slnx` |
| Test | `dotnet test tests/Slide.Tests` |
| Run | `run.cmd` (`run.cmd rebuild` after changing the app), or `dotnet run --project src/Slide` |
| Publish (AOT) | `scripts/publish.ps1` |
| Build the engine (20 min) | `scripts/build-engine.ps1` |
| Check the engine | `node scripts/check-engine.mjs artifacts/engine/blood-browser.exe` |
| Check many live tabs | `node scripts/check-tabs.mjs artifacts/engine/blood-browser.exe --tabs 40` |
| Check the real window | `scripts/check-window.ps1` (`-Maximized`) |
| Release files | `scripts/package.ps1` (`-SkipPublish`), into `artifacts/release` |
| Check 50 public sites | `node scripts/check-sites.mjs` (look through `artifacts/sites`) |
| Measure scrolling | `dotnet run -c Release --project tools/Slide.Bench` |

## Layout

| Path | What |
|---|---|
| `src/Slide/UI` | AXAML views, palette, icons, styles |
| `src/Slide/Browser` | Tabs, address-or-search, settings |
| `src/Slide/Data` | What is kept on this PC: SQLite history, bookmarks, tabs; the cookie file |
| `src/Slide/Engine` | Engine process and DevTools connection |
| `src/Slide/View` | What draws the page |
| `tests/Slide.Tests` | xunit.v3 3.2.2 (not 4.x) with Avalonia.Headless |
| `engine/` | See `engine/README.md` |
| `.tools/` | Downloaded Blood compiler. Local only, safe to delete. |

Namespace `Slide.Browser`; executable `slide`. Crimson (`LiveBrush`) means "live" only.
