<p align="center">
  <img src="https://armory-machine.whipple.ninja/banner.png" alt="Armory &amp; Machine" width="100%">
</p>

# Armory & Machine — browser revival

**Armory & Machine** is a 2017 incremental game by Daybreak Industries, a Uken
Games label. It was delisted from Google Play in 2023, and its APK ships only
32-bit native libraries — so it won't install on the 64-bit-only phones that
became the norm from the Pixel 7 generation onward.

This repository is the **pipeline that brings it back**: it reconstructs the
game from the archived APK, imports it into Unity 6, patches what a browser
breaks, and builds it for WebGL.

**Play it now: <https://armory-machine.whipple.ninja>** — no build required.
Republished free, **with Uken's permission**.

---

## Setup

Everything machine-specific lives in one untracked file. Before running any
script in here:

```bash
cp .env.example .env
```

Then edit it if you need to. Every key is optional and commented — the scripts
auto-detect what they can and tell you exactly which setting is missing when
they can't. Nothing else in this repository assumes a directory layout, so
`.env` is the only place your paths go.

| key | when you need it |
|---|---|
| `UNITY_BIN` · `UNITY_VERSION` | building, if Unity isn't where the Hub installs it by default |
| `PLAYWRIGHT_ROOT` | running the headless suites against a Playwright you already have |
| `ARMORY_PAGES_DIR` | publishing the site — a checkout of the `gh-pages` branch |
| `PROGRESS_DIR` | optional; a build-progress file for a shell statusline |

`.env` is gitignored, and should stay that way.

## What's in this repo — and what isn't

**Not here:** the game. No APK, no decompiled C#, no sprites, audio, scenes or
balance data, no build output. All of that is Uken/Daybreak's copyrighted work
and none of it has ever been committed (see `.gitignore`). The export also
contains third-party service credentials that are nobody's to publish, which is
a second reason nothing derived from the binary is tracked.

**Here:** everything *around* the game — the extraction pipeline, the patch set
that makes a Unity 5.6 Android project build on Unity 6 for the web, the
replacement shaders, the ad/analytics stubs, the WebGL save layer, the test
harnesses, and the notes.

It's the same shape as a source port that asks you to supply your own game
files: `rebuild.sh` fetches the APK from the Internet Archive **on your
machine**, and everything downstream is generated locally.

## How it works

```
   archived APK  ──►  ILSpy          ──►  354 C# files, 0 errors, unobfuscated
   (Internet          AssetRipper    ──►  3 scenes · 305 ScriptableObjects
    Archive)                              · 76 sprites · 56 audio clips
        │
        ▼
   Unity 6 import  ──►  patch_project.sh  ──►  WebGL build  ──►  dist/webgl
                        · removed 5.6 APIs        (headless,
                        · Android-only calls       batchmode)
                        · ads/analytics stubbed
                        · 14 replacement shaders
                        · browser save layer
```

Three properties of the original made this tractable, and all three were in
doubt at the start: it used the **Mono** scripting backend (so the assembly
decompiles to near-original C# rather than IL2CPP's compiled C++), it was **not
obfuscated** (real class, method and field names throughout), and it has **no
backend** — the only network code was ad attribution and analytics. Nothing
phones home to a dead server. `notes/SCOPE.md` is the full recovery audit.

The patches are deliberately narrow and idempotent. Platform differences are
fixed with `#if` guards rather than deletion, so an Android build from the same
reconstructed source keeps its original behavior.

## Build it yourself

You need a Linux or macOS shell (on Windows, WSL) and:

| | |
|---|---|
| **Unity `6000.0.79f1`** with the **WebGL** module | free via Unity Hub → Installs → Archive |
| A Unity license | **Personal is free** and sufficient — see below |
| `dotnet-sdk-8.0` | for ILSpy (`ilspycmd` is installed automatically) |
| `unzip`, `curl`, `python3` | |
| `xvfb` | Linux only; used to run the editor headlessly |

```bash
./rebuild.sh                     # fetch APK (sha256-checked) → decompile → export
./scripts/unity_import.sh --fresh   # copy to unity-work/, patch, import, compile
./scripts/unity_build_webgl.sh      # → unity-work/build/webgl
./scripts/publish_webgl.sh          # → dist/webgl (icons, PWA tags, cache-busting)
```

Then serve `dist/webgl` over HTTP (any static server — it must be HTTP, not
`file://`; Unity's loader uses `fetch`).

The Unity binary is found at the Hub's default location for your OS. Override
with `UNITY_BIN=/path/to/Unity`, or pick a different editor with
`UNITY_VERSION=6000.x.yyfz`.

### About the Unity license

There's no seat to buy: a **Unity Personal** license is free for individuals and
companies under Unity's revenue threshold, and it can build this project.

The one piece that can't be fully automated is *activating* it. Unity's
`-username`/`-password` batch activation is a Pro feature, so Personal has to be
activated once by signing in through Unity Hub. After that the license is cached
and every command above runs headlessly; the cache has a 30-day offline validity
that a Hub sign-in refreshes. For CI, [GameCI](https://game.ci) documents the
manual `.alf` → `.ulf` activation flow that makes a Personal license work in
GitHub Actions.

So: the build is reproducible by anyone, but it is not *unattended* from a cold
machine — one interactive sign-in, once.

### Don't want to build?

You don't have to. Published builds live on the
[**Releases**](https://github.com/awhipple/armory-machine/releases) page:

- **Windows offline build** (`ArmoryAndMachine-windows-x64-<hash>.zip`) — the
  same WebGL build wrapped in a minimal Electron shell, no installer, no
  network. Unzip and run. Built for an archivist who asked for a copy that
  outlives the website.
- **Web build** (`armory-machine-webgl-<hash>.zip`) — `dist/webgl` itself. Drop
  it behind any static web server, or self-host it.

`<hash>` is the content hash of the build's `webgl.wasm`, so every artifact
traces back to the exact web release it came from.

## Repository map

| Path | What it is |
|---|---|
| `rebuild.sh` | APK → decompiled C# + exported Unity project |
| `scripts/patch_project.sh` | **the patch set** — every change made to the reconstructed project |
| `scripts/unity_import.sh` · `unity_build_webgl.sh` · `CIBuild.cs` | headless import + WebGL build |
| `scripts/publish_webgl.sh` · `publish_pages.sh` · `publish.sh` | build → servable site (icons, manifest, per-file cache busting) |
| `scripts/webgl/` | our own C# / jslib: browser save persistence, save file export/import, cloud save, widescreen UI |
| `scripts/shaders/` | replacement shaders (the originals ship compiled, GLSL-less) |
| `scripts/stubs/` | no-op ad + analytics controllers |
| `scripts/electron/` · `package_desktop.sh` | the offline desktop wrapper, packaged without wine |
| `scripts/*_test.mjs` · `probe_*.mjs` · `probes/` | headless Playwright suites and in-engine probes |
| `scripts/offline_sim.py` | a faithful Python port of the idle economy, for reasoning about balance |
| `notes/` | recovery audit, gameplay model, known issues, release procedure |
| `CLAUDE.md` | the long-form engineering log: every non-obvious decision and trap |

`notes/KNOWN_ISSUES.md` is worth reading before "fixing" anything that looks
broken — several things that look like bugs are faithful to the original.

The site itself lives on the [`gh-pages`](https://github.com/awhipple/armory-machine/tree/gh-pages)
branch: built artifact only, nothing else.

## Where help would actually help

[`CONTRIBUTING.md`](CONTRIBUTING.md) has the rules and the traps. If you're
looking for somewhere to start:

**Play it and report what's wrong.** This is genuinely the most valuable thing,
and it needs no setup at all. SwiftShader can't render this game's UI, so
*nothing about appearance can be verified headlessly* — every visual fix in this
repo was ultimately confirmed by a human looking at a screen. Unusual screen
shapes are especially useful: the QTE bug fixed in August 2026 worked on phones
and was broken on desktop for months. And if you still own a device that runs the
original APK, A/B comparisons against it are worth more than anything else here.

**Audit the stand-in shaders.** Nine of the original shaders couldn't be
recovered and are neutral replacements, so any `material.SetFloat("_Thing", …)`
whose property they don't declare is silently doing nothing — no error, no
warning, just a missing effect. Grep the C# for `SetFloat`/`SetInt`, check each
property exists. That method has already found two real bugs; there are more.

**Rebuild a missing effect.** The title screen's glowing red **O**, the circular
timer's arc sweep, and the flip-text digit animation are visibly absent — the
originals shipped compiled, with nothing left to restore from. Open an issue
before writing one: these are authorship rather than restoration, and the
project's bar is "recognizable and natural."

**Something small.** `Uken/Core/FileEncryption.AndroidPersistentPath()` still
makes a JNI call that should be `#if UNITY_ANDROID` guarded. It's dead code, it's
tidy work, and it's a complete first pull request.

`notes/KNOWN_ISSUES.md` is the real backlog. Note that its "deliberate non-fixes"
section is load-bearing: some of what looks broken is the 2017 original.

## License

Two separate things are involved here, and they have different owners.

**The game** — its code, art, audio, music and story — belongs to Uken Games /
Daybreak Industries, and none of it is in this repository. In July 2026 Uken
granted permission to re-release it publicly, free of charge; the website and
the release artifacts exist under that permission. It covers this
republication and nothing broader — no part of Uken's work is relicensed here,
and the original APK shouldn't be redistributed.

**This project** — the pipeline, the patch set, the replacement shaders and
stubs, the C# and JavaScript written for the browser build, the tests, the
notes — is MIT licensed. See [LICENSE](LICENSE). That applies to what's tracked
in this repository, not to anything the scripts download or generate on your
machine.
