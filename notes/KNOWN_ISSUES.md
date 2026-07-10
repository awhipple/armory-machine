# Known issues

Open defects and deliberate non-fixes, with the research already done so nobody
repeats it. Read `../CLAUDE.md` first.

---

## 🔴 OPEN: dark mode leaves a lot of text black

**Symptom (Aaron, on a real GPU).** With dark mode on, much of the app's text
stays black on a now-black background and is unreadable — he specifically named
"the rates that show how fast you gain a material when automated" and "other text
across the app." Separately, the **log page shows nothing at all** in dark mode,
and tapping does not reveal it.

### What has been PROVEN (don't re-investigate these)

`ToggleDarkMode()` runs to completion and throws nothing. Verified by building a
dev build with the theme forced on at startup and reading the console:

```
[PROBE] ToggleDarkMode: isDarkMode=True jobPanelDict=55 logMsgs=0
[PROBE] job RP automateDetails texts=4 color0=RGBA(0.902, 0.902, 0.902, 1.000)
```

So: all 55 job panels are in `jobPanelDict`, the loop completes, and
`automateDetails` children really do get `MAIN_TEXT_COLOR` (0.902, near-white).
**The theme code works.** An early-exception theory was tested and disproved.

Also ruled out:

- **Not a shader problem.** Log text and `mainBackground` both use
  `FastUIMaterial` → our hand-written `UI/Fast-Default`, not a stand-in.
- **No null serialized refs.** `mainBackground` (2703), `navMenu` (2499),
  `researchController` (2163), `logView` (2133), `NavMenuView.fadeLayer` (799,
  and its GameObject *does* carry an `Image`) are all non-null.
- **The log's ancestry has no background of its own** — `Logs < LogPage < Content
  < Viewport < Scroll View < GameController`, and `Viewport`'s image is
  `(1,1,1,0)`. Whatever is behind the log is `mainBackground` ("BG"), which the
  theme *does* set to black.

### Palette facts

| | light (`DefaultUIColor`) | dark (`DarkModeUIColor`) |
|---|---|---|
| `MainBGColor` | 0.831 gray | **black** |
| `LogTextColor` | `Color.black` | 0.902 near-white |
| `AutomateDetailsTextColor` | 0.267 dark | 0.902 near-white |
| `EnabledButtonColor` | — | **0.831 (light)** |
| `EnabledButtonTextColor` | — | 0.125 (dark) |

Note the last two: in dark mode buttons stay *light* with dark text. That's
intentional and explains why buttons remain readable.

### The leading hypothesis

`ToggleDarkMode()` only recolors an explicit list of things. Text components it
**never touches** keep their serialized (light-mode) colors, and the theme
simultaneously turns their backgrounds black. Concretely, the loop does:

```csharp
item.Value.detailsView.detailsBG.color = uIColor.MainBGColor;   // -> black
Text[] c = item.Value.automateDetails.GetComponentsInChildren<Text>();
for (...) c[k].color = uIColor.AutomateDetailsTextColor;         // -> near-white
```

`detailsView`'s **own** labels (`Item Cap`, `Production Time`, `Production
Volume`, …) are not under `automateDetails`, so they are never recolored while
`detailsBG` behind them goes black. Same shape of bug likely explains the log:
`UpgradeButtonView.enabledTextColor` / `disabledTextColor` are also untouched.

If true, this is a **latent bug in the original game**, not something the port
introduced — which would explain why nobody at Uken caught it. Worth confirming
against a real Android build before "fixing" it.

### Exactly how to reproduce and debug

1. Force the theme on without needing a click — in `unity-work/.../Main.cs`,
   after `Application.targetFrameRate = 30;` add:
   ```csharp
   PlayerPrefs.SetInt(DARK_MODE_PREF_KEY, 1);
   ```
   (`Main` reads that pref near the end of its startup coroutine and calls
   `ToggleDarkMode()`.)
2. Add probes inside `ToggleDarkMode()` before the `combatViewController` line.
3. `UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh` — a **release** build
   reports unhandled exceptions as literally `undefined`.
4. `node scripts/webgl_console.mjs unity-work/build/webgl-dev 35`
5. **Restore `Main.cs` afterwards** (`cp /tmp/Main.cs.bak` or re-run
   `scripts/unity_import.sh --fresh`). Never ship a probe.

### Next step

Enumerate every `Text` under a `JobPanelView` and diff it against the set
`ToggleDarkMode()` recolors. Then decide *with Aaron* whether to extend the
recolor (a change to the original's behavior) or leave it. His bar is
"recognizable and natural," and he explicitly parked this.

🚫 **You cannot verify this yourself.** SwiftShader won't render this UI headless.
Aaron is the only instrument for appearance.

---

## 🟡 Deliberate non-fixes (original behavior — do not "repair")

**The log masks your history until you tap it.** `LogOverlay` is an opaque
`Image` that `UpdateLogPositions()` splices into the sibling order right after
your last *seen* entry, so it covers older entries while the new one draws on
top. `FadeOutOverlay` is wired to an `EventTrigger` with `eventID: 4`
(`PointerClick`) — you tap it and it dissolves over ~1s. Confirmed original.

**The "New log available." toast covers the newest entry.** `NotificationPanelView`
is an Animator-driven toast on a 3s cooldown (`LOG_NOTIFICATION_COOLDOWN`) that
hides itself in `OnAnimationComplete()`. Nothing hides it when you change pages.
It has a `SkipAnimation()` wired to a click, so tapping dismisses it. Changing
this would be a design decision, not a repair.

**`??????` rows** in upgrade panels are the game's own locked-content
placeholders.

---

## 🟡 Fidelity ceiling: 12 shaders are stand-ins, not reconstructions

AssetRipper's free edition exports only opaque stubs (`ShaderExportMode:
Decompile` is premium). Every stub's `Properties` block carried **no custom
inputs**, so the original effects lived entirely in UV math, vertex data and
`_Time`. Nothing survives to rebuild them from.

- `UI/Fast-Default` — hand-written, correct. Backs 234 of 267 graphics.
- `Unlit/StaticShader` — hand-written **reconstruction** (animated monochrome
  noise). Authorship, not restoration. Aaron approved provisionally; the fallback
  if it distracts is to make those quads match the background.
- The other 12 — neutral stand-ins with correct UI semantics and no effect.

**Visibly missing:** the title screen's glowing red **O**
(`TitleLightShader` / `TitleLightHaloShader`, clearly present in
`armory-reference/title_screen.png`), the circular timer's arc sweep, the
flip-text digit animation. Ask Aaron before inventing replacements.

---

## 🟡 Save + install: origin scoping

`GameSave.bin` lives in IndexedDB, which is **origin-scoped**.

- Today the game runs at `dojo.whipple.ninja/armory/` and saves there.
- Making it installable via `/admin/apps` mints **`armory-app.whipple.ninja`** —
  a different origin with an empty save. Aaron has accepted this for now.
- **Android treats every path on one origin as the same installed app**, which is
  precisely why the dojo's installable feature uses a subdomain. Shipping our own
  manifest at `/armory/` does *not* produce a separate home-screen app. (Aaron
  corrected an earlier wrong assumption of mine here.)
- `publish_webgl.sh` therefore ships **no** manifest and no `apple-mobile-*` meta:
  the gateway's `installable_pwa.inject()` splices its generated manifest before
  `</head>`, and a link of ours would appear earlier and win.
- The registry's PWA name comes from the app's **label**, which is now
  `"Armory & Machine"`. The `key` stays `armory` — renaming it would drop every
  user's grant in `app_access.json`.

**Migration, when wanted:** `GameSave.bin` is a `BinaryFormatter` blob at
`Application.persistentDataPath`. An export/import (download the bytes, upload
them on the other origin) is a small amount of code and is the right way to move
a save across origins.

`navigator.storage.persist()` returns `false` on a low-engagement profile.
Eviction insurance only; not a daily concern.

---

## 🟢 Minor / cosmetic

- **`Uken/Core/FileEncryption.AndroidPersistentPath()`** still makes an
  `AndroidJavaClass` JNI call inside a `try/catch`. Nothing calls
  `PrivatePersistentPath()`, so it's dead — but it should be `#if UNITY_ANDROID`
  guarded for tidiness.
- **`Component at index 2 could not be loaded ... 'Main Camera'. Removing it.`**
  Harmless import warning.
- **Missing scripts on `SimpleCrossPromo`, `VideoContent`, `StarRating`,
  `EndCardContent`** — the deleted ad SDK's objects. Intentional.
- **`FMOD failed to initialize the output device`** — headless has no audio.

---

## ✅ Fixed (kept here so nobody re-diagnoses them)

- **Everything gray.** `UI/Fast-Default` was an opaque stub; this UI's colors come
  from vertex tint.
- **Black blob beside the heat bar.** The heat readout — 14 `Text` components use
  `FlipTextMaterial`, and Unity's font atlas keeps glyphs in the **alpha** channel
  over black RGB, so an opaque stub painted a solid black rectangle.
- **Red squares in the upgrade row.** `StaticMaterial` graphics whose vertex
  colors (`2x pure red@a=1`) were shader *parameters*, not colors.
- **Saves evaporating.** `FS.syncfs()` is never called by Unity for raw `File.*`
  writes into `persistentDataPath`.
- **Offline progress double-crediting.** `pausedDateTime` was stamped only in
  `OnApplicationPause`/`OnApplicationQuit`, and quit never fires on tab close.
- **Glacial mouse wheel.** All five `ScrollRect`s shipped Unity's default
  `m_ScrollSensitivity: 1`. Now 30 (wheel only — touch drag is a separate path).
- **Combat UI cut off / no enemy health bar.** `Main.Awake()` set
  `CanvasScaler.matchWidthOrHeight = 0.6` for any aspect > 0.7 — a tablet tweak
  (~0.75) that is badly wrong at 16:9, weighting toward width so only **63%** of
  the 720x1280 design height fit. Even a Fold unfolded (1.20) lost 26%. Now `1f`
  (scale by height). Phone portrait (0.45) never enters that branch.
