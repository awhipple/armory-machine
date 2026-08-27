# armory-machine — agent quick-orient

Reviving **Armory & Machine**, a 2017 idle game by Daybreak Industries (a Uken
Games label), as a browser build.

*The dojo*, throughout these notes, is the maintainer's private self-hosted
server, where the game runs alongside the public site. Dojo-only features probe
their own origin at runtime and disappear everywhere else, so none of it reaches
the public build.

Read this before touching anything. This file is the map.

- **`notes/KNOWN_ISSUES.md`** — open defects (dark mode), deliberate non-fixes,
  the fidelity ceiling, and the save/install origin trap. **Read it before
  "fixing" anything that looks broken** — several things that look like bugs are
  the original's behavior, and the dark-mode investigation is already half done.
- `notes/SCOPE.md` — the original recovery audit.
- `notes/GAMEPLAY.md` — the simulation model.
- `notes/PUBLIC_RELEASE.md` — the public GitHub Pages copy
  (`armory-machine.whipple.ninja`): the dual-publish loop, the one-time
  domain/repo setup, and what does (and doesn't) change off the dojo.

---

## What this project is

The game (`com.uken.armory` v1.2, versionCode 21) was **delisted from Google Play
on 2023-09-26**, six years after its last update. It also cannot install on a
modern phone: the APK ships `armeabi-v7a` + `x86` native libs and **no
`arm64-v8a`**, and the Pixel 7 generation onward (Tensor G2, incl. Pixel Fold) is
64-bit-only. The maintainer owns the game and wants to play it again.

We recovered it from the Internet Archive's copy of the APK, decompiled it,
imported it into Unity 6, fixed what a browser broke, and now serve it at
`dojo.whipple.ninja/armory`.

**Status: playable.** Boots, renders, simulates the original economy, saves
persist across reloads.

### Why this was even possible

Three things, all of which were in doubt at the start:

1. **Mono scripting backend, not IL2CPP** — `Assembly-CSharp.dll` decompiles to
   near-original C#.
2. **Not obfuscated** — real class, method and field names throughout.
3. **No backend.** The only network code was the Adjust SDK and analytics posts
   to `events.uken.com`. Saves are local disk.

Point 3 is the whole ballgame. It's exactly what **Armory & Machine 2** lacked —
that game's servers went down 2022-04-04 and it can't get past its login screen.

### Legal posture

We rebuilt an abandoned, delisted app from a publicly archived binary. **The
code, art, audio and story are Uken/Daybreak's.** In July 2026 Uken gave the maintainer
**permission to re-release it publicly, free** — so alongside the
Access-whitelisted dojo mount there is now a public copy on GitHub Pages at
`armory-machine.whipple.ninja`. See `notes/PUBLIC_RELEASE.md` for the
dual-publish loop and the one-time setup.

**Nothing derived from the binary is tracked on `main`.** Not the APK, not
the decompiled C#, not the extracted assets, not the build. `rebuild.sh`
regenerates all of it from the Archive. Keep it that way. The `gh-pages`
branch is the deliberate, permission-backed exception: it holds the built
artifact only.

### This repo is PUBLIC (2026-08-27)

`github.com/awhipple/armory-machine`, one repo, two branches:

| branch | what | checkout |
|---|---|---|
| `main` | this project — pipeline, patches, notes, `CLAUDE.md` | this checkout |
| `gh-pages` | the built site Pages serves | wherever `$ARMORY_PAGES_DIR` points |

Plus **Releases** — a `build-<wasm-hash>` release per public build carrying the
Windows offline zip and the web zip, so nobody has to own Unity to get the game.

Consequences to hold in mind while editing:
- **Everything you write here is public**, including these notes. That's fine
  and deliberate (they're the interesting part), but no secrets, ever, and no
  hostname/token that isn't already public.
- **`README.md` is the front page**, `CLAUDE.md` is the long-form log. Keep the
  README aimed at a stranger; put the war stories here.
- **Don't hard-code paths into `$HOME`.** Anything that differs between
  machines goes in the untracked `.env` (`.env.example` is the tracked
  template, loaded by `scripts/lib/env.sh` and `env.mjs`); `scripts/lib/unity.sh`
  finds the editor and `headless` only reaches for xvfb where it exists.
  Someone else's machine has to be able to run this.
- MIT (`LICENSE`) covers this project's own tooling; the scope note there
  spells out that the game belongs to Uken and isn't relicensed.

---

## The pipeline

Four scripts, in order. Each is idempotent and safe to re-run.

```bash
./rebuild.sh                  # APK from Internet Archive -> decompiled/ + unity-project/
./scripts/unity_import.sh     # copy to unity-work/, patch, import into Unity 6 (compile check)
./scripts/unity_build_webgl.sh   # -> unity-work/build/webgl
./scripts/publish.sh          # DOJO ONLY (dist/webgl, live instantly).
                              # --public additionally commits + pushes the
                              # GitHub Pages checkout = THE public release —
                              # only after the maintainer verifies on the dojo and
                              # approves (see policy below).
```

**Release policy (maintainer, 2026-07-14): dojo first.** `publish.sh` alone ships
only the dojo; `--public` is the public release and needs the maintainer's explicit
approval after they verify the fixes on the dojo. Both hosts serve one
identical artifact (`notes/PUBLIC_RELEASE.md`) — the dojo-only features (cloud
save, remote log, debug speed) probe their own origin at runtime and
self-disable off the dojo, so nothing is stripped for the public copy.

**Optional fifth step — offline Windows zip** (`scripts/package_desktop.sh
--test`): wraps the released `dist/webgl` in the Electron shell at
`scripts/electron/` and, on the maintainer's approval, ships as a GitHub Release
asset (tag `build-<hash>`, alongside the web zip). Full recipe + rationale:
`notes/PUBLIC_RELEASE.md` § "Desktop (offline) build".

`unity_import.sh --fresh` discards `unity-work/` and re-copies from the pristine
export. Do that if the working copy gets into a weird state; it costs a full
(slow) reimport. **Run it twice** — the first pass fails with
`Application.CaptureScreenshot is obsolete`, Unity's API updater rewrites the file
during that pass, and the second compiles clean.

### What each directory is

| Path | Tracked | What |
|---|---|---|
| `apk/` | no | the archived APK, sha-pinned (`notes/apk.sha256`) |
| `extracted/` | no | managed assemblies pulled out of the APK |
| `decompiled/` | no | ILSpy output. **Read-only reference.** 354 files, ~29.7k lines |
| `unity-project/` | no | AssetRipper's pristine export. **Never edit.** |
| `unity-work/` | no | the working copy Unity builds. Patched, disposable |
| `derived/` | no | `extract_data.py` output: the game database as JSON |
| `dist/webgl` | no | the published build; gateway mount root |
| `scripts/` | **yes** | the pipeline |
| `notes/` | **yes** | SCOPE.md, GAMEPLAY.md (logs are gitignored) |

`patch_project.sh` is the single place all source modifications live. It runs
from `unity_import.sh` after the fresh copy. **Never hand-edit `unity-work/` and
expect it to survive** — put the change in `patch_project.sh`.

---

## Toolchain (versions this project is built against)

- **.NET SDK 8.0** (apt) + **ilspycmd 9.1.0.7988** (`~/.dotnet/tools`).
  ilspycmd 8.x targets net6 and will fail; pin 9.x.
- **AssetRipper 1.3.14** — a local web app, not a CLI. Start it headless
  (`--headless --port 9111`), drive it over HTTP (`POST /LoadFile`,
  `POST /Export/UnityProject`); it has an `/openapi.json`.
- **Unity 6000.0.79f1** with the **WebGL module** (~14 GB). Found at the Hub's
  default install location, or wherever `UNITY_BIN` in `.env` points.
- **Unity Personal license, activated.** Free under a $200k trailing-12-month
  threshold. Entitlement lives at
  `~/.config/unity3d/Unity/licenses/UnityEntitlementLicense.xml` and includes
  `com.unity.editor.headless`.

### Unity gotchas, learned the hard way

- **Everything runs headless**: `xvfb-run -a Unity -batchmode -nographics -quit`.
  No desktop needed.
- **Manual (.alf/.ulf) activation is dead for Personal licenses**, and
  `-username`/`-password` is Pro-only. Personal can only be activated by signing
  in to the Unity Hub GUI **on this machine**. Copying a Windows-activated
  `.ulf` in doesn't work either — Unity binds it to the hostname.
  If the license ever lapses: launch `~/unity-tools/launch-hub-gui.sh` (renders on
  the maintainer's Windows desktop via WSLg), click Sign in, and because the Linux Hub
  can't handle its own `unityhub://` redirect, have them paste the blank
  redirect page's URL back so you can run `unityhub "unityhub://..."`.
- Builds: **first WebGL build ~8 min** (IL2CPP + Emscripten). Incremental
  shader-only rebuilds are **~10 s**.
- `unity_build_webgl.sh` gates its artifact report on the exit code. A stale
  `build/webgl` dir otherwise reads as success.
- `UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh` produces a development build
  (`FullWithStacktrace`) into `build/webgl-dev`. **A release WebGL build reports
  an unhandled managed exception as literally `undefined`.** When something dies
  at runtime with no message, build dev and read the real exception. This is the
  single most useful debugging move in this project.

---

## The five things a browser broke

All fixed in `patch_project.sh`. The platform ones are `#if`-guarded rather than
deleted, so **the same source still builds a correct Android APK**.

1. `UnityEngine.Analytics.SetUserId` was removed by Unity. Six calls, deleted.
2. `OSCHandler.Init()` opens a `UdpClient` to `127.0.0.1:6666` (Opencoding's
   remote debug console). **WebGL has no sockets.** → `#if !UNITY_WEBGL`.
3. `AudioController.Start()` calls `AndroidNativeAudio.makePool()`, a JNI plugin.
   → `#if UNITY_ANDROID && !UNITY_EDITOR`. Skipping it also leaves
   `androidSoundIds` empty, which is exactly what `PlaySound()` checks before
   routing to native audio — so sound falls back to Unity's `AudioSource` and
   still works.
4. `SimpleCrossPromo.Advertisement.Initialize()` throws *"Platform not supported:
   WebGLPlayer"*. Deleted along with all monetization (below).
5. **The subtle one.** `Main.InitializeAnalog()` constructs an `EventContext`;
   its ctor reads `Uken.Core.Device.UserAgent`; `Device.Native` unconditionally
   does `new NativeAndroid()` → JNI → throws. So even though the original devs
   had already disabled analytics (`analog.Enabled = false`), merely *building*
   the context was fatal. `InitializeAnalog()` is now one line (the
   `UkenSubroutineController` the game actually uses).

### Ads and analytics are gone — keep them gone

`AdsController` and `AnalyticsController` are no-op stubs (`scripts/stubs/`).
With the last references dropped we deleted the `SimpleCrossPromo` sources,
`UnityEngine.Advertisements.Android.dll`, `com/adjust/sdk/`, Adjust's
`ExampleGUI`, and `Main.ShowSCPAd()`. `Main.unity`'s `SimpleCrossPromo`
GameObject now holds missing scripts, which Unity doesn't run. `CIBuild.cs` also
disables Unity's own crash reporting, analytics and performance reporting.

**`JobData.isAdJob` rewards are granted immediately** rather than gated on a
rewarded video. The ad was the monetization, not the content. The maintainer approved;
`scripts/stubs/AdsController.cs` is a two-line change if they change their mind.

For the record: Uken's API keys do **not** appear in the build, and the Analog
pipeline was already dead (`analog.Enabled = false`).

---

## Shaders — the big fidelity caveat

**AssetRipper's free edition cannot export shaders.** `ShaderExportMode:
Decompile` is a premium feature; the free tier emits `//DummyShaderTextExporter`
stubs — opaque, no alpha blend, no vertex-color tint, no stencil.

This game's UI is mostly plain quads whose color comes from **vertex tint**, and
`FastUIMaterial` (→ `UI/Fast-Default`) backs **234 of the 267** custom-material
graphics in `Main.unity`. So the stub grayed out the entire game while leaving
layout, hit-targets, audio and text intact. Every one of the 15 shaders is a stub
in the export.

`scripts/shaders/` holds our replacements. `patch_project.sh` copies them over
the export **in place, reusing the existing `.meta`**, so material GUID
references keep resolving.

- **`UI_Fast-Default.shader`** — hand-written, standard Unity UI semantics.
  The single most important file in the project's appearance.

🔴 **`_TextureSampleAdd` is mandatory in any shader that can back a `Text`.** A UI
`Text`'s texture is the font atlas, which is **Alpha8**: the glyph lives in the
alpha channel and its RGB is zero. Unity sets `_TextureSampleAdd` to `(1,1,1,0)`
per draw whenever the bound texture has no colour channels, so the standard
`(tex2D(_MainTex, uv) + _TextureSampleAdd) * IN.color` recovers `color.rgb` with
the glyph's alpha. Our replacements originally omitted the term, so **every Text
on `FastUIMaterial` or a stand-in drew pure black no matter what colour the game
set.** On this game's light-gray background black text looks correct, which is why
it hid for so long. It did *not* look correct on the black combat curtain (the
white countdown, invisible) or in dark mode (text recoloured to near-white, still
drawn black). One missing term, two long-standing "🔴 OPEN" bugs. It is now in
`UI_Fast-Default.shader` and in `gen_ui_shaders.py`'s template.
- **`Unlit_StaticShader.shader`** — hand-written **reconstruction**: animated
  monochrome noise. Six graphics use `StaticMaterial` with no sprite and no C#
  driving them; their vertex colors (`4x black@a=0.697`, `2x pure red@a=1`) are
  shader *parameters*, not colors. A flat stand-in painted two solid red squares
  in the upgrade row. This one is **authorship, not restoration.**
- **The other 12** — generated by `scripts/gen_ui_shaders.py` from the pristine
  export's real shader names. They are neutral stand-ins: correct UI semantics,
  none of the original effect.

⚠️ **`gen_ui_shaders.py` has a `SKIP` set** (`UI_Fast-Default`,
`Unlit_StaticShader`, `UI_Particles_Hidden`). Re-running it must not clobber the
hand-written files. `UI_Particles_Hidden` is meant to draw nothing; its stub is
harmless.

**What's permanently lost:** the bespoke motion — the circular timer's arc sweep,
the title's red halo glow (visible in the store screenshot), the flip-text
digit animation. Every stub's `Properties` block carried *no custom inputs*, so
those effects lived entirely in UV math, vertex data and `_Time`. Nothing
survives to rebuild them from. Reimplementing is authorship. The bar is **"recognizable and natural,"**
not pixel-perfect — check before inventing.

---

## Save persistence (browser-specific)

`SaveManager` writes `GameSave.bin` + `BackupGameSave.bin` via `BinaryFormatter`
into `Application.persistentDataPath`. In WebGL that's an in-memory Emscripten FS
mirrored to IndexedDB **only when `FS.syncfs()` runs**. Unity does that for
`PlayerPrefs` and never for raw `File.*` writes, and its flush-on-quit is useless
because `OnApplicationQuit` doesn't fire on tab close.

- `scripts/webgl/DojoSave.jslib` exposes `DojoSyncFS()`, `DojoPersistRequest()`,
  `DojoInstallUnloadSave()` and `DojoReloadAfterSync()`.
- `SaveManager` calls `DojoSyncFS()` after every successful write (WebGL only).
- `Main.Awake` calls `SaveManager.RequestPersistentStorage()` and
  `DojoCloudSave.EnsureInstalled()`.

**Save on tab close.** Autosave only ticks every `SAVE_GAME_INTERVAL` (60 s), so
closing or refreshing the tab discarded up to a minute of play.
`DojoInstallUnloadSave()` listens for `visibilitychange`→hidden — the last moment
a browser reliably runs script, since `beforeunload`/`unload` are simply never
delivered when a mobile browser kills a backgrounded tab — plus `pagehide` as a
desktop backstop, and `SendMessage`s `DojoCloudSave.SaveOnHide`. That routes
through the normal `SaveState()`, so it stamps `pausedDateTime` correctly too.

**Offline-progress fix.** `pausedDateTime` was stamped only in
`OnApplicationPause`/`OnApplicationQuit`. Since quit never fires in a browser, a
stale stamp made `UpdateJobsForPausedTime()` re-credit time the player spent
*actively playing* as though they'd been away. It's now stamped on **every save**,
bounding the error to one autosave interval (60 s).

**`GameSave.stamp`** sits beside the save and holds its logical write time in
epoch ms. It exists because **`File.SetLastWriteTimeUtc` is silently a no-op on
Emscripten's filesystem** (found by `cloud_save_test.mjs`, which caught a restored
save still stamped "now"). Without it, a save pulled from the cloud would keep the
mtime "now" and forever outrank the copy it was cloned from.
`DojoCloudSave.LocalSavedAt()` prefers the stamp, falling back to mtime for saves
written before it existed.

`navigator.storage.persist()` returns `false` on a low-engagement profile. Not a
daily concern; it's eviction insurance.

---

## Cloud save

IndexedDB is **origin-scoped**, so `dojo.whipple.ninja/armory/` and the installed
PWA at `armory-app.whipple.ninja/armory/` hold *different* saves — while one
Cloudflare Access identity signs into both. Two rows on the game's SETTINGS page
push and pull `GameSave.bin` to a per-user slot on the gateway
(`~/projects/dojo/gateway/cloud_saves.py`; `GET/PUT /armory/cloud/save`).

- **`scripts/webgl/DojoCloudSave.cs`** — probe, upload, download, save-on-hide.
- **`scripts/webgl/SettingsPopupViewCloud.cs`** — the two rows. A `partial` half of
  Uken's `SettingsPopupView`, so **no decompiled source is vendored into this
  repo**: `patch_project.sh` adds only the word `partial` and three one-line calls.

Three properties any change here must preserve:

1. **No dojo address is ever baked in.** The endpoint is derived at runtime from
   `Application.absoluteURL` as a sibling `cloud` path. The gateway preserves the
   app's base path on the installable subdomain too, so one relative URL resolves
   from both origins with no host check.
2. **It no-ops off the dojo.** A 404, or any non-JSON answer, means "no dojo" and
   the rows hide themselves entirely — which is what makes this build safe to
   serve from GitHub Pages. Android is unaffected for free: `absoluteURL` is empty
   there, so the probe never runs. Absent is page-load-permanent: `Refresh()`
   never re-probes out of it (the route can't appear mid-session), so the public
   site doesn't flash "checking..." on every Settings open.
3. **A dead Access session is NOT "no dojo".** The page only rendered because
   Access let it through, so a later failure means the session lapsed under a
   long-open tab — which an idle game will do. Access answers an XHR with a
   cross-origin redirect (surfacing as `responseCode == 0`) *or* a 401; both must
   say "sign in again, then reload" rather than hiding the feature on the one host
   where it is supposed to work.

**Confirmation.** A tap goes straight through *unless* it would destroy the newer
of the two copies; then the row restates what is about to be lost and the button
becomes `YES`. Two-tap, reusing the game's own `RESET / YOU SURE? / SUPER SURE?`
idiom rather than inventing a modal. Arming resets whenever the popup closes.

**Timestamps mean "when the game wrote this save", never "when it was uploaded"** —
otherwise a freshly downloaded save outranks the cloud copy it came from. The
client sends `X-Save-Mtime` on PUT and the gateway echoes it on GET, so a download
stamps itself with the time *those bytes* were saved, which may be newer than
anything this device last probed.

A download **overwrites the local save and reloads the page.** The reload is what
loads it, and it stops the 60 s autosave from writing the old in-memory state back
over the file (see `SaveManager.SuspendWrites`). `BackupGameSave.bin` is
deliberately left alone: until the next autosave it still holds the save the
download replaced — the only undo a player has if they pull down the wrong copy.

**Save-file row.** Every browser copy also gets ONE file row — label "Save
file", two half-width buttons on the same line: **EXPORT** hands `GameSave.bin`
to the browser as `ArmoryMachine-<yyyyMMdd-HHmm>.bin` (forcing a save first,
like upload), **IMPORT** opens a file picker and restores the chosen file
through the same suspend-writes → overwrite → stamp → flush → reload path as a
cloud download, adopting the file's `lastModified` as the save's logical time.
IMPORT two-tap confirms when a local save exists (EXPORT hides for that beat so
the long confirm text fits). The IMPORT button is a runtime clone of the row's
own button — the prefab's TouchArea EventTrigger remaps to the clone on
Instantiate. On the public site (probe = Absent) the row sits alone in slot 5;
on the dojo it sits BELOW the cloud rows (5/6) in slot 7. Web builds also
insert a **Background Audio** row in slot 1 (under Toggle Sound; the original
Dark Mode/Credits/Reset rows shift to 2/3/4) — see "Background-tab contract"
below. The popup was drawn for six 80px rows (toggles area 540px; slot 6 pokes
~20px out — the maintainer saw it), so `SizePopupForRows()` sets its height FROM THE
LIVE ROW COUNT (base + 80 per row past six: 8 rows on the dojo, 6 on the
public site, original 4 on Android untouched) — computed, not a one-shot
stretch, so the next added row can't reintroduce the overflow. The row diagram
lives at the top of `SettingsPopupViewCloud.cs`. Vocabularies are deliberately disjoint — cloud buttons say
**TO CLOUD / FROM CLOUD**, file buttons say **EXPORT / IMPORT** — because a
draft that said UPLOAD/DOWNLOAD on both pairs was genuinely confusing. Lives in
`DojoFileSave.jslib` + the same two C# files; on Android none of it appears.
The picker path can't be driven headlessly, so `cloud_save_test.mjs` feeds bytes
through `window.__dojoApplySaveImport` — the exact function the picker calls.

---

## Debug speed mode (DOJO ONLY)

For chasing player-reported bugs without waiting on real time: **press backtick
(`` ` ``)** (desktop) to toggle every time-based mechanic 100x faster, or open
the game with `?speed=N` (1–1000). A "secret developer option" by design — no
settings UI. It drives the game's own knob (`Main.runtimeSpeedModifier`, what
Uken's `SetGlobalSpeed` console command set), so the sim's cap-throttling
behaves as designed and resources cannot climb past their caps; the worker bar
is a job like the rest and speeds up with them. Combat runs on its own
unscaled clock. (The key was originally D; it moved to backtick when D became
combat hotkey slot 6 — see "Combat hotkeys" below.)

**The gate is the cloud probe**: the speed only ever applies when
`DojoCloudSave.state == Ready`, which only the dojo can produce. On GitHub
Pages the key and the parameter are refused (`cloud_save_test.mjs` asserts
both the on-dojo activation and the off-dojo refusal). Lives in
`DojoCloudSave.cs` (`SetSpeed`/`ToggleDebugSpeed`) + the keydown listener in
`DojoFileSave.jslib`. The modifier is re-asserted every frame while active
(scene reloads recreate `Main` with the default), and toggling off restores 1.

## Combat hotkeys + skill-grid width clamp (PUBLIC, desktop)

Community request (2026-07-16): **Q W E / A S D fire the six combat loadout
slots.** The mapping mirrors the game's own fixed layout — `MAX_SLOTS = 6`
(`PlayerSkills`), rendered 3 per row (`BattleSkillsCollectionView`), row-major,
and empty slots keep their index in `buttons`, so key *i* is always slot *i*.
All logic lives in `scripts/webgl/BattleSkillsHotkeys.cs`, the `partial` other
half of `BattlePlayerSkillsView` (same contract as the settings popup: the
decompiled file gains only the word `partial`, patch 13). Firing goes through
`BattleSkillButton.OnClick()` — the exact tap path, validation included — and
scoping is structural: the component's `Update` only runs while the battle
view is active, so no key fires from another page or the stage-select screen.

Key letters are drawn top-left on each button by cloning the button's own
`skillName` Text (fonts/colors stay right in both themes — dark mode never
recolors these buttons). **Labels are desktop-only** (`Application.
isMobilePlatform` is true in mobile browsers on WebGL); the keys themselves
are bound everywhere and simply inert without a keyboard. This is a PUBLIC
feature — nothing dojo-gated about it.

The same file clamps the grid width: the scene's "Skills" container is
stretch-anchored edge-to-edge, and since the canvas scales by height, a 16:9
desktop stretched it to ~2200 reference px (buttons scattered across the
screen — the maintainer's report). `ClampGridWidth()` re-anchors it to a centered
680-px column (the 720 phone design minus the panel's insets) whenever it
measures wider; phones measure at/under the cap and are never touched.

**Headless coverage gap:** no automated test enters a battle, so the hotkey
firing, labels, and clamp are verified by eye on the dojo (a dev-build probe
via `battle_transition_probe.mjs` is the pattern if this ever needs
automation). What IS asserted: D no longer touches debug speed, and backtick
does (`cloud_save_test.mjs`).

## Widescreen upgrades row (PUBLIC, desktop-by-width)

Community request (2026-07-16): the job-details upgrade scroller pages a
hardcoded 3-wide window with arrows; on a wide canvas the row fits every
upgrade a job has (max 5 in `JobData` — 19 jobs have 4, 15 have 5), so show
them all on one line. `scripts/webgl/UpgradeOptionsWide.cs` (partial of
`UpgradeOptionsView`, patch 14) provides `VisibleSlots` — how many buttons fit
the container's live width, clamped to `[3, total]` — and the patch swaps the
class's three hardcoded 3s for it (window size, scroll-position count, spacing
divisor). The game's own spread-to-fill spacing is kept; when everything fits,
`scrollPositions` computes to 0 and the existing arrow logic hides the arrows
itself. **The width is the platform gate**: at phone width 3 fit, so phones
behave byte-for-byte as before — no mobile check anywhere. Note
`RepositionUpgrades` runs 0.1 s after `Initialize` because the rect width
isn't valid until then; the patch refreshes `scrollPositions` + the visibility
window there, and `VisibleSlots` is deliberately never cached. Not headlessly
verifiable (SwiftShader) — needs eyes on the dojo.

**The stat columns follow the same grid (patch 15).** `StatsView` lays its
columns out with the same spread-to-fill formula, and that is an intentional
alignment: the formula centers item *i* in slot *i* of an n-slot grid
(pitch = width/n, independent of item width), so stats sat exactly over the
buttons when both used n=3. `StatsViewWide.cs` (partial) gives `StatsView` a
`StatSlots` that reads the sibling upgrade view's `VisibleSlots` (via
`GetComponentInParent<JobPanelView>` — Stats lives under the panel's Details
subtree), so the two grids can never disagree. Init order is safe:
`upgradeOptions.Initialize` runs before `statsView.Initialize` in
`JobPanelView.Initialize`, and both repositioners fire 0.1 s later reading
live values.

## Early settings button (PUBLIC): settings reachable on a brand-new file

Community request (2026-07-16): the SETTINGS button lives at the bottom of the
Research page's scroll content, and the nav menu (Research tab included) only
unlocks at the first heat threshold — so a fresh file had NO way to open
settings. `scripts/webgl/EarlySettingsButton.cs` **re-parents the real
button** (not a clone) to the bottom-right of the always-active game area —
where the nav bar will later appear — while the nav menu is locked, and a
watcher component on the button restores it (parent, sibling index, full rect)
the frame the nav menu activates, then destroys itself. Moving the real button
keeps its click action, popup portal, and `ToggleDarkMode` recoloring wired
for free. Patch 16 installs it right before `startupComplete = true` in
Main's startup — after `settingsButton.Initialize` (click wired) and after
the save's unlocks replay, so `navMenu.gameObject.activeSelf` is the "already
past the unlock?" test and normal saves never see any of this. Battles also
deactivate the nav menu, but combat is unreachable pre-nav and the watcher is
gone after the first unlock, so it can never re-park. `cloud_save_test.mjs`
asserts the park on a fresh boot; the restore needs 9 heat of real play —
the maintainer's eyes.

**Gotcha (cost one live round-trip): `ResearchController` OWNS the button's
active state** — it syncs `SetActive(research page visible)` at init and on
every view refresh, which forced the parked button straight back off (and a
component on an inactive object never runs `Update`, so the watcher stalled
too). Patch 16b makes both sync sites honor `DojoEarlySettings.Parked`;
`Park()` flags first, then activates the button. The watcher logs an
ancestor/visibility dump at park and at frame 90 (`webgl_console.mjs` shows
it) — check `activeInHierarchy=True` there before assuming a park regression
is positional.

## Background-tab contract (PUBLIC): audio mute + hidden-time credit

Player question (2026-07-16): can the game live in a pinned tab for long
sessions? What the browser actually does to this build: a **hidden** tab's
main loop freezes entirely (Unity WebGL is rAF-driven and browsers stop rAF),
while a **visible-but-unfocused** window keeps running normally
(`runInBackground: 1`). The engine registers **no visibilitychange callback**
(verified in the built framework.js — the only two listeners are ours) and
`OnApplicationPause` never fires on WebGL, so before this fix the hidden hours
were simply LOST: no simulation, no offline credit, until a page (re)load ran
`UpdateJobsForPausedTime`.

Fix, in `DojoSave.jslib` (`DojoInstallFocusHooks`) + `DojoCloudSave.cs`:

- **Hidden → visible credits the gap.** Save-on-hide already stamps
  `Main.pausedDateTime` at the moment of hiding; on return,
  `CreditHiddenTime()` drives `Main.OnApplicationPause(false)` via
  `GameObject.SendMessage` — the game's own Android background-return path —
  so `UpdateJobsForPausedTime` replays the gap with real `Job.DoJob` steps
  (caps, prestige, boosts all honored). Credit fires ONLY on hidden→visible;
  mere focus loss leaves the loop running and crediting there would
  double-count. A pinned tab now behaves exactly like closing and reopening.
- **Audio mutes while backgrounded** (player request): hidden OR unfocused →
  `AudioListener.volume = 0`, restored on return. Deliberately not
  `Main.audioMuted` (the player-owned settings mute, a per-play check) — the
  two channels can't clobber each other. WebAudio otherwise keeps playing from
  a frozen hidden tab.
- **The mute has a player opt-out: "Background Audio"** (settings slot 1, web
  only, OFF by default). A second player asked for the exact opposite of the
  mute — the machinery droning from a background tab as lo-fi ambience
  (r/incremental_games, 2026-08-07) — so it's a per-player pref, not a
  behavior change. `SetAudioFocus` skips the mute when the
  `DojoBackgroundAudio` PlayerPref is on; the jslib hook still always reports
  raw focus. What "on" delivers: already-playing loops (the job hum) keep
  sounding from a hidden tab (WebAudio outlives the frozen main loop; no NEW
  one-shots fire there), and a visible-but-unfocused window sounds fully.
  Hidden-time credit is unaffected either way. Note the in-game quiet-hum
  behavior is SEPARATE and original: `Job.cs` fades the hum to 0.3 (and the
  complete-ding to 0.1) when that job's in-game tab isn't on screen — design,
  not a bug.

Both are PUBLIC features, asserted headlessly in `cloud_save_test.mjs` (the
hooks read `document.hidden`/`hasFocus()`, so the test overrides those and
dispatches the events; the opt-out is driven through `SetBackgroundAudio`,
the same entry point the settings row calls).

## Remote debug logging

The maintainer plays on a phone, where devtools aren't reachable, and a **release WebGL
build reports an unhandled managed exception as `undefined`.** So a crash they hit
live is otherwise invisible. This feature ships the build's console to the dojo so
it can be read **server-side, after the fact**.

- **`scripts/webgl/DojoRemoteLog.cs`** subscribes to `Application.logMessageReceived`
  (every `Debug.*` line with its stack) and **`DojoRemoteLog.jslib`** hooks
  `window.onerror` + `unhandledrejection` (the JS/wasm layer — this is what still
  catches a native abort when the managed layer only says `undefined`). Lines are
  buffered, batched, and POSTed to a sibling `debug-log` path; a final flush on
  `visibilitychange`/`pagehide` uses `sendBeacon`. `Main.Awake` calls
  `DojoRemoteLog.EnsureInstalled()` (right after `DojoCloudSave.EnsureInstalled`).
- It reuses the cloud-save contract exactly: **no dojo address baked in** (endpoint
  derived from `Application.absoluteURL`), and it **self-disables** — off the web,
  or when the server 404s, the client stops for that page load. Safe to ship
  anywhere. Nothing here can throw into the game.
- **The on/off switch is the gateway env flag `DOJO_REMOTE_LOG`**, not the client.
  A shipped build always *offers* logs; the server decides whether to keep them, so
  logging can be turned off later with **no rebuild** — clear the flag in
  `~/projects/dojo/gateway/.env` and restart the gateway. Gateway side is
  `gateway/debug_logs.py` (`POST /armory/debug-log`, Access-scoped, write-only,
  size-capped), wired next to `cloud_saves.route` in `gateway.py`.
- **Reading the logs:** they land in
  `~/projects/dojo/gateway/debug_logs/<app>/<user-hash>/<YYYY-MM-DD>.jsonl` (one
  JSON line per entry; `_who.txt` in each user dir maps the hash → email). Grep for
  `"level":"Error"` / `"JSError"` around the crash time. Gitignored runtime data.

---

## Verification — and its hard limit

`node scripts/webgl_console.mjs <build-dir> [seconds]` serves a build to headless
Chromium (SwiftShader) and dumps the console. This reproduces **runtime errors**
faithfully and is how every crash in this project was found. Use it before asking
the maintainer to look.

### SwiftShader DOES rasterize — read the back buffer, don't screenshot

This file used to say "SwiftShader will not render this game's UI; you cannot
verify appearance yourself." **That is wrong, and it cost two sessions.** What
fails is capturing the canvas from the *browser* side (Unity runs WebGL with
`preserveDrawingBuffer: false`, so `page.screenshot()` / `toDataURL()` come back
blank). The GPU is rasterizing the whole time.

Read the frame from **inside Unity** instead:

```csharp
yield return new WaitForEndOfFrame();
Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();   // 960x600 here
Color32[] px = shot.GetPixels32();                             // count bright pixels
```

That is how the missing `_TextureSampleAdd` was proven rather than argued: with
the countdown at full alpha the back buffer held **451 bright pixels before the
fix and 4013 after**, same scene, same animation. `scripts/probes/` keeps the
throwaway `MonoBehaviour` that does it (a `[RuntimeInitializeOnLoadMethod]`
self-installs a `DojoProbe` GameObject you can reach with
`unityInstance.SendMessage`); `scripts/battle_transition_probe.mjs` drives it.

You still can't judge *taste* — layout, whether a colour looks right, whether an
effect reads as the original. **The maintainer remains the only instrument for that.** But
"is this drawn at all?" is now a measurement, not a guess. Take the measurement.

Playwright is resolved by `scripts/lib/playwright.mjs`: `$PLAYWRIGHT_ROOT`
(set in `.env`) first, then this repo's own `node_modules`. On this machine it
comes from the dojo's `gateway/.verify-tools`.

`node scripts/cloud_save_test.mjs <build-dir>` is the end-to-end test for the cloud
save and save-on-hide. It runs the build twice: once served at `/` with nothing
answering `cloud` (the GitHub Pages case — asserts the feature reports `Absent` and
throws nothing), and once at `/armory/` behind a **mock of `cloud_saves.py`**, where
it uploads, marks the cloud copy newer, downloads it back, and checks the game
reloads onto the restored save with the cloud's timestamp adopted. Because
SwiftShader can't render the buttons, it drives `DojoCloudSave` through
`unityInstance.SendMessage` (`UploadNow` / `DownloadNow`) — which is what those two
otherwise-unused methods are for. It needs no Cloudflare Access session. **Run it
after touching anything under `scripts/webgl/`.**

Save persistence is testable end-to-end: launch a *persistent* browser profile,
wait past the 60 s autosave, reload, and assert the log contains neither
`Save file could not be found` nor `Generating New User`.

---

## Dojo wiring

Served as a **static app**: one entry in `gateway/static_apps.py` (gitignored),
`mount: /armory`, `root: ~/projects/armory-machine/dist/webgl`, `icon: cog`.

- Static apps are read at **import time**, so adding one **requires a gateway
  restart** — `~/projects/dojo/gateway/restart.sh`, then `smoke.sh`. (Sandbox
  apps are hot-read from a JSON registry; static apps are not.)
- No `gateway.py` edit needed. Routing, index tile and per-user access key are
  all derived from that one dict.
- `dist/` is a *published copy*, not a checkout — `unity-work/` is disposable, so
  never point the mount at it.
- The `armory` key won't be in `app_access.json` until granted; navigate to the
  URL directly, or use Dev mode on `/admin`.

**Build caching.** The gateway serves static code assets `no-store`, so without
help this ~19 MB of wasm+data would re-download (and the wasm recompile) on
*every* open. `publish_webgl.sh` stamps each heavy Build URL with a per-file
content hash (`webgl.wasm.unityweb?v=<hash>`), and the gateway serves any
`?v=`-stamped asset `immutable` (see `dojo/gateway/CLAUDE.md` → `static_files.py`).
So a repeat open re-downloads **only the files that changed since last visit**,
and Chrome reuses the compiled wasm. `index.html` stays `no-store`, so it always
carries the current hashes — publishing a new build is picked up immediately, with
no stale-cache risk (a changed file is a different URL). What this does *not*
remove is the engine boot itself (unpacking `.data` into the heap, building the
scene) — that is inherent to WebGL and runs every open regardless.

Read `~/projects/dojo/gateway/CLAUDE.md` before touching the gateway.

---

## Reference material

Ground truth for what the game *should* look like — the original Play listing
screenshots, archived alongside the APK:

- `armory-reference/title_screen.png` — black, logo, a
  **glowing red O** (that's `TitleLightShader`, now a neutral stand-in).
- `armory-reference/gameplay_early.jpg` — the exact early
  state: dark `Heat` button, `5/15` bar, white `ENABLE AUTOMATION` button with a
  border, dark top bar with flame/fuel/trophy tabs and a `5/5` wrench, dark `LOG`
  panel with white caps text.

The **light-gray body is correct**, not a bug. White buttons with dark text are
the real style. Only two usable screenshots survive; there is no reference for
the mid/late game. A gameplay video on YouTube, or sideloading the original APK
onto any pre-Pixel-7 Android device, would give a live oracle.

Archive item: `https://archive.org/details/apk_com.uken.armory`

---

## Things that look like bugs and aren't

- **The log screen hides old entries until you tap.** `FadeOutOverlay` is wired to
  an `EventTrigger` with `eventID: 4` (`PointerClick`). `logOverlay` is a
  background-colored rect spliced into the sibling order right after the last old
  entry, so it masks history while the new entry draws above it. Original design.
- **`??????` rows** in upgrade panels are the game's own locked-content
  placeholders.
- **`Component at index 2 could not be loaded ... 'Main Camera'. Removing it.`** —
  harmless import warning.
- **Missing scripts on `SimpleCrossPromo`, `VideoContent`, `StarRating`,
  `EndCardContent`** — those are the ad SDK's objects. Intentional.
- **`FMOD failed to initialize the output device`** — headless has no audio device.

## Things that look fine and aren't

- `Resources.FindObjectsOfTypeAll` returning data in a *player* build looks
  impossible. It works because `Main.Awake()` calls `Resources.LoadAll("")` first.
  Don't "fix" that.
- `analog.Enabled = false` did not prevent the analytics crash — see #5 above.
- `File.SetLastWriteTimeUtc` **appears** to work and silently does nothing on
  Emscripten's FS. Hence `GameSave.stamp`. Don't "simplify" it back to mtime.
- A patch whose insertion point splits an *earlier* patch's replacement text makes
  `patch_project.sh` non-idempotent: `patch()` decides "already applied" by
  searching for that exact `new` string, so the earlier patch then reports
  `PATTERN NOT FOUND` and the script exits 1 on every re-run. Insert around such
  blocks, never through them.

---

## Reddit reports 2026-08-17: QTE boost + offline gains (fixes staged, unverified in-engine)

Two player reports, both investigated to root cause. The QTE-feedback fix is
in the tree but **NOT built or released** (Unity license lapsed — see Open
work); the offline one is WONTFIX by decision.

- **"QTE bonuses don't work." ROOT CAUSE probe-measured 2026-08-26, two
  layers, both ours to fix:**
  1. **The drawn zone is at the wrong place on wide layouts** (the primary
     bug for desktop players): `BoostIndicatorView` positions the zone with
     fixed px constants tuned for the portrait bar, while the bar itself
     stretches — on the desktop 960×600 canvas the zone draws at 13–17% of
     the bar when the logical window is at 50–60%. Pressing at the drawn zone
     always misses AND burns the one-per-cycle attempt. Portrait measured
     aligned (Android never saw wide). Fix = patch 17 (`patch_project.sh`):
     scale the mapping by actual/design bar width — pixel-identical (k=1) on
     portrait, correct on stretch.
  2. **Success feedback was invisible**: all three success effects are
     `_Animate` shader params our stand-in shaders ignored (boostEffect flash
     quad, fill pulse), plus `BoostSuccess` at volume 0.05 and Volume-type
     boosts paying only at cycle end. Fix: minimal `_Animate` support in
     `Unlit_BoostProgressBarShader` + `Unlit_ProgressBarShader` (no-op at 0).
  The mechanic itself is probe-verified working (in-window press through the
  real button logic succeeds; one-shot-per-cycle is original design). The
  probe's real-tap test never landed a hit (raycast question, unresolved) —
  the double-fire hypothesis is unmeasured but no longer needed to explain
  the report; do NOT add a forgiveness guard without measuring first.
- **"12h away gives ~2h of progress." WONTFIX — original behavior, the maintainer's
  call (2026-08-17): "I don't want to change original game behavior."**
  Root cause understood and measured: `Main.UpdateJobsForPausedTime` sims the
  gap in ≤1000 steps (43s ticks for 12h); `CanAutomateJob` is all-or-nothing
  per tick and the economy runs huge inputs against tiny caps (Zinc eats 1000
  Heat, Heat caps at 15), so chained jobs starve at coarse ticks — on Android
  originally too. Verified numerically with `scripts/offline_sim.py`
  (faithful port over the real job data, repeatable; 5-seed avg): offline 12h
  produced ZERO Shells/Powder/Steel Bolts, 8% Cell, 20% Tanks, 69% end-chain
  ammo vs live; a 20000-step ceiling would restore 0.9–1.1×. That one-line
  change (num/1000 → num/20000) was staged as patch 17 and **deliberately
  reverted** — if this ever gets revisited, the sim + this note are the whole
  case. Player-facing answer: matches the original game.
- **Verification probe ready**: `scripts/probes/DojoQteOfflineProbe.cs` +
  `scripts/probe_qte_offline.mjs` (real-tap burn test, in-window press via the
  real button path, world-space zone/fill geometry, and the three-way offline
  credit comparison in-engine). Run it on a dev build BEFORE releasing these
  fixes, then delete the probe from unity-work.

## Open work

See `notes/KNOWN_ISSUES.md` for the detail. Headlines:

- **Unity license lapsed 2026-08-17** (`LicenseGroupOfflineValidityPeriodIsExpired`,
  Hub signed out — `firstTimeUser: true`). All builds exit 198 until the maintainer does
  the 2-minute Hub sign-in (procedure above, § Toolchain). Dropping
  `-nographics` does NOT help (batchmode still needs the headless entitlement).
- ~~The 2026-08-17/26 QTE fixes~~ — **RELEASED PUBLICLY 2026-08-26** (the maintainer
  verified on the dojo; pages 96e0d34, wasm 8d71dfb838e3). The interim
  `?qteboost` tester was stripped before the public build (pattern in git:
  e4ccda7 / reverted ffb1080). Both artifacts shipped 2026-08-27 as release
  `build-8d71dfb838e3`.

- **Dark mode leaves much text black** (PARKED by the maintainer). `ToggleDarkMode()`
  provably runs clean; the text it never recolors is the suspect. Half the
  investigation is already written up — read it before starting.
- **Effect shaders.** 12 neutral stand-ins. The title halo and circular timer are
  the most visible losses. Ask before inventing.
- **Android arm64 APK.** Same project, different build target + the Android
  module. The `#if` guards mean it should mostly just work, and would give a
  durable-save, full-fidelity reference build — and a live oracle for visuals we
  currently can't verify. Delivery would be a sideload.
- **Cloud-save AND save-file rows are unverified visually.** The logic is tested
  end-to-end (`cloud_save_test.mjs`) but nobody has *seen* either pair of rows on
  the settings page. They are appended below Reset Progress at `-80px` each; the
  container stretches, so they should fit, but only the maintainer can confirm. The file
  rows additionally need a real-browser check that the download lands and the
  picker opens (headless can only drive the code path, not the browser chrome).
- **The 2026-08-07 settings relayout is unverified visually too**: the
  Background Audio row in slot 1, the shifted originals (2/3/4), the cloud/file
  rows at 5/6/7, and the computed popup height (8 rows on the dojo). Logic
  asserted headlessly; the layout needs the maintainer's eyes on dojo AND public.
- ~~Save migration across origins~~ — **done.** Cloud save is the migration path:
  upload on one origin, download on the other.

## Also true, and easy to get wrong

- **Never touch `productName`.** Unity derives the WebGL `persistentDataPath`
  from `companyName + productName`; renaming it moves the save. `publish_webgl.sh`
  rewrites only `<title>`.
- **`publish_webgl.sh` ships no manifest.** The dojo's `/admin/apps` flow injects
  a generated one before `</head>`; ours would appear earlier and win. The PWA
  name comes from the app's **label** in `static_apps.py` (`"Armory & Machine"`).
  The **`key` must stay `armory`** — it's the grant key in `app_access.json`.
  **The PUBLIC copy is the exception:** `publish_pages.sh` adds a
  `manifest.webmanifest` + install tags + no-op `sw.js` to the *pages checkout
  only* (its own origin, no injector to conflict with), so the GitHub Pages site
  installs with the original name and icon. Never add these to `dist/webgl`.
- **Android treats all paths on one origin as one installed app.** That's why the
  dojo mints a subdomain. Serving a manifest at `/armory/` does not create a
  separate home-screen app.
- `scripts/make_icons.py` fetches the ORIGINAL app icon from the Internet Archive
  at publish time. Uken's art — never committed.

## Working agreements

- The maintainer tests visuals; you test runtime. Say plainly when you can't verify.
- Long builds: write `~/.claude/progress/<name>` (see `scripts/build_progress.sh`)
  rather than posting progress to chat. Chat gets start / finish / errors.
- Commit locally. **Don't push** — the maintainer pushes.
- Keep `patch_project.sh` idempotent and self-explaining. It is the only record
  of what we changed and why.
