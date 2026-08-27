# Known issues

Open defects and deliberate non-fixes, with the research already done so nobody
repeats it. Read `../CLAUDE.md` first.

---

## ✅ FIXED (public, 2026-07-14): combat freeze after the first boss — the save system could not serialize battle drops

> **Status:** fix applied (patch_project.sh #12a–c), verified with the probe
> (all controls OK, round-trip CORRECT, every battle's save serializes through
> the full wall→wall→dingo→wall→wall sequence — the dingo's drops persist for
> the first time on this port). The maintainer verified on the dojo; **public release
> pushed** (pages commit 659c259, wasm ?v=62a0289a0791). Affected players
> recover automatically: their backup save is intact and the fixed build stops
> re-truncating the main one.

**The forum reports** (multiple users, Chrome + Opera GX, public release): beat
the Crater boss (Aggressive Dingo), then the next Crater Wall fight is frozen
from its first frame — the wall does nothing, skills don't respond, nothing is
clickable, and reloading rolls their progress back so they can never get past
it. The maintainer could never reproduce it (they test with debug speed x100 — see "why"
below).

### Root cause — reproduced 100% deterministically, twice, headlessly

**On this port, `BinaryFormatter` cannot serialize ANY `ItemWithQuantity`
instance — even a freshly constructed one whose `itemData` is null:**

```
[FREEZEPROBE] CONTROL bare ItemWithQuantity: FAIL SerializationException:
  Type 'UnityEngine.ScriptableObject' ... is not marked as serializable.
```

`ItemWithQuantity.itemData` is typed `JobData`. `JobData` is `[Serializable]`
(the only ScriptableObject subclass in the game that is) **and** derives from
`ScriptableObject`, which is not serializable. Unity 6's IL2CPP corlib eagerly
validates the member type's whole inheritance chain while building the class
metadata — a null value doesn't save you. The 2017 Android original ran the
**Mono** backend, which did not do this eager check: latent there, fatal here.
This is why static analysis kept coming up empty — no code path ever assigns
`itemData` into the save graph; the *type declaration alone* is the poison.

### The failure chain (each step verified unless marked *)

1. Win against ANY opponent that drops items → `BattleResult.drops` is
   non-empty → stored as that stage's `lastBattleResult` → the save graph is
   now unserializable until the NEXT battle ends and replaces it. Crater Wall
   drops nothing; **the Aggressive Dingo is the first dropping enemy a new
   player ever fights** — that's why it presents exactly there.
2. The battle-end `SaveState()` throws. `SaveManager.SaveToDisk` catches
   `IOException` only, so the `SerializationException` escapes, uncaught,
   from inside `FixedUpdate`. (Reproduced; also captured 7× from the maintainer's own
   sessions by the gateway remote debug-log sink, 2026-07-14 — the crash a
   release build reports as `undefined`.)
3. The failed save has already truncated `GameSave.bin` (`FileMode.Create`
   precedes the throw; the backup copy line is never reached). Backup keeps
   the last good save.
4. The 60 s autosave (`Main.AttemptSave`, called mid-`FixedUpdate`) fires
   while the poisoned result is still in place. It throws BEFORE
   `saveGameTimer = 0`, so the timer never resets → **every subsequent
   `FixedUpdate` throws at the same spot, forever**. Everything below
   `AttemptSave` in `FixedUpdate` is dead from then on — which is ALL the
   combat view updates (`combatViewController.UpdateViews`, equipment/
   loadout/stats views, tab alerts). Everything above still runs: the battle
   sim, jobs, and (independently) input events and Animators. (*presentation
   inferred from code order; the exception itself and its persistence through
   the whole post-boss wall fight are reproduced.)
5. Presentation: production screens look ~normal, so the death loop starts
   silently while the player reads the post-boss log/unlocks. When they tap
   FIGHT, the versus animation plays (Animator), the battle genuinely starts
   (sim), and the combat screen never draws an update: enemy motionless,
   attacks do nothing visible, "can't click anything" (nav is hidden during
   combat). At 1x speed the tutorial wall fight outlasts 60 s anyway, so even
   going straight back in doesn't dodge the autosave.
6. Reload: truncated main save fails to load → backup restores pre-boss state
   → replay the dingo → re-poison → stuck loop. Matches "unable to get past
   this point" exactly.

**Why the maintainer can't repro:** debug speed x100 finishes the next battle well
inside the 60 s autosave window, so the poisoned `lastBattleResult` is
replaced before the autosave ever lands on it. He only ever got the harmless
one-shot battle-end exceptions — invisible in a release build. Browser choice
is irrelevant (mechanism is backend-level, not browser-level).

**Scope is wider than the tutorial:** every post-tutorial opponent drops
something, so ANY player who wins a fight and then idles >60 s without
finishing another battle enters the death loop, and their next combat is
frozen. Early players just hit it first and hardest at the dingo. This also
means no WebGL save written after a dropping win has ever contained the drops
list — the save always failed — so there are no compatibility worries about
existing WebGL saves containing `ItemWithQuantity` records.

### The probe (rerun this to verify the fix)

`scripts/probes/DojoFreezeProbe.cs` (NOT shipped; not in patch_project.sh):
plays Crater Wall ×2 → Aggressive Dingo → Crater Wall ×2 through the real
`OnStageSelect` path and, after every step, rebuilds the exact `MainSaveState`
the game would save, test-serializes it, and on failure bisects piece by piece
down to the failing element. Controls prove the type-level failure.

```
cp scripts/probes/DojoFreezeProbe.cs unity-work/Assets/Scripts/Assembly-CSharp/
UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh     # detached (10-min bash cap!)
node scripts/webgl_console.mjs unity-work/build/webgl-dev 150
rm unity-work/Assets/Scripts/Assembly-CSharp/DojoFreezeProbe.cs*   # before ANY release build
```

Expected after the fix: all five battles' audits print `test-serialize OK`
and the CONTROL lines print OK; before the fix, the dingo's after-win audit
and both battle-4 audits FAIL.

### The fix (patch_project.sh #12, three layers)

1. **Root cure: `ItemWithQuantity` implements `ISerializable`** — persist
   `item` + `quantity` only and read tolerantly (original-Android streams,
   whose ItemWithQuantity records DO carry an `itemData` member, still load;
   the tolerant ctor just skips it). ISerializable bypasses the field map
   entirely, which is the only thing that works here: **removing
   `[Serializable]` from `JobData` was tried first and only changed the
   exception's type name** — this corlib eagerly validates EVERY mapped
   field's type, serializable-attributed or not, null value or not. Don't
   re-try attribute games.
2. **Harden `SaveManager.SaveToDisk`:** catch `Exception`, not just
   `IOException`, and serialize to `GameSave.bin.tmp` + copy over, so a
   failed serialize can never truncate the real save again — for every
   future poison, not just this one. (Verified: with only this layer in
   place, the dingo-win save failed *quietly* — logged, no truncation, no
   death loop — and the next battle's save recovered.)
3. **Harden `Main.AttemptSave`:** reset `saveGameTimer` BEFORE saving so one
   throwing save can never kill every subsequent `FixedUpdate` again.

Affected players recover on their own once the fixed build ships: their
backup save is intact, and the fixed serializer stops re-truncating the main
one.

---

## 🟠 MOSTLY FIXED (needs the maintainer's eyes): dark mode leaves a lot of text black

> **Root cause found 2026-07-09 while fixing the combat countdown: the missing
> `_TextureSampleAdd` in `UI/Fast-Default`.** Every `Text` on `FastUIMaterial`
> rendered RGB=0 — *pure black, whatever colour the game set*. That is exactly the
> reported symptom, and it explains the paradox recorded below: `ToggleDarkMode()`
> provably sets the text to near-white (0.902) and the text still looked black.
> The shader now honours the colour. See `../CLAUDE.md` § Shaders.
>
> **What this should fix:** every text the theme *does* recolour — the automation
> rates, the log page (`LogTextColor` → 0.902), research labels.
>
> **What it does NOT fix:** the leading hypothesis below is still true and still
> a latent bug in the ORIGINAL game. `ToggleDarkMode()` never touches
> `detailsView`'s own labels (`Item Cap`, `Production Time`, …) or
> `UpgradeButtonView`'s text colours, so those keep their serialized *light-mode*
> colours — previously that was invisible (everything drew black anyway), and now
> they will render genuinely dark-on-black. Extending the recolour is a change to
> the original's behaviour: **decide with the maintainer before doing it.**
>
> Status is 🟠 not ✅ because only the maintainer can look. Turn dark mode on and report
> which text is now readable and which is still dark.

**Symptom (maintainer, on a real GPU).** With dark mode on, much of the app's text
stays black on a now-black background and is unreadable — they specifically named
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

- ~~**Not a shader problem.** Log text and `mainBackground` both use
  `FastUIMaterial` → our hand-written `UI/Fast-Default`, not a stand-in.~~
  **This was the mistake.** "Hand-written, not a stand-in" was taken to mean
  "correct". It was hand-written *and wrong*: it dropped `_TextureSampleAdd`.
  Being ours is not evidence of being right — a lesson worth keeping.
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
`ToggleDarkMode()` recolors. Then decide *with the maintainer* whether to extend the
recolor (a change to the original's behavior) or leave it. His bar is
"recognizable and natural," and they explicitly parked this.

🚫 **You cannot verify this yourself.** SwiftShader won't render this UI headless.
The maintainer is the only instrument for appearance.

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

## 🟠 FIXED IN CODE (needs the maintainer's eyes): "New log" indicator white-on-white in dark mode

Reported by a public player (2026-07-14, day one of the release). The "new log"
notification on the NAV BAR's Log button — `Page.shaderAnim`, a sprite-less quad
stretched over the button, activated by `PlayNotificationAnimation()` until you
visit the page — was backed by `NavBarHighlightShader`, one of the neutral
stand-ins. The stand-in drew the quad as a flat light-gray block (vertex tint
0.397 × white): invisible enough in light mode, but in dark mode the near-white
button label sat on it. The *toast* ("New log available.") was investigated and
is fine — `ToggleDarkMode()` recolors it via `NotificationPanelView.SetColor`,
its animations key only position/active, and it draws on `FastUIMaterial`.

Reconstructed (authorship — the original effect is lost) as a slowly pulsing
INVERTED frame around the button edge: `Blend OneMinusDstColor` like
FlipTextShader, so it reads on both themes by construction and never covers the
label. In `gen_ui_shaders.py`'s SKIP set. Only the maintainer can judge whether it looks
"recognizable and natural"; tune the frame width / pulse rate in
`scripts/shaders/Unlit_NavBarHighlightShader.shader` if it distracts.

---

## 🟠 BUILT (needs the maintainer's eyes): combat hotkeys (QWE/ASD) + skill-grid width clamp

Community request (2026-07-16). Q W E / A S D fire combat loadout slots 1–6;
the key letters render top-left on each button **on desktop browsers only**
(phones look unchanged). The same change clamps the stretch-anchored "Skills"
container to a centered 680-px column so a wide desktop window no longer
scatters the three button columns across the screen. The dojo debug-speed key
moved **D → backtick** to make room (D is slot 6).

All in `scripts/webgl/BattleSkillsHotkeys.cs` (partial of
`BattlePlayerSkillsView`) — see CLAUDE.md § Combat hotkeys. **Nothing headless
enters a battle**, so what needs eyes on the dojo: letters legible and placed
right (top-left, 55% alpha, both themes), keys firing the right slots, grid
width feeling right on desktop, phone genuinely untouched, and backtick still
toggling ×100.

---

## 🟠 BUILT (needs the maintainer's eyes): background-tab audio mute + hidden-time credit

Player question/request (2026-07-16): long sessions in a pinned tab, and sound
should stop when the tab isn't focused. Was actually broken worse than asked:
a hidden tab froze the game (rAF stops) and the hidden hours were LOST — no
offline credit until a reload. Now: hidden→visible drives the game's own
`OnApplicationPause(false)` path (offline credit, like closing/reopening), and
audio mutes whenever the tab is hidden or the window unfocused. Both public,
headlessly asserted (`cloud_save_test.mjs`); see CLAUDE.md § Background-tab
contract. Eyes-on check: park the tab a few minutes, come back — resources
jumped and sound cut/restored cleanly.

---

## 🟠 BUILT (needs the maintainer's eyes): widescreen upgrades row (all upgrades, no arrows)

Community request (2026-07-16). On a wide window the job-details upgrade row
now shows ALL of a job's upgrades (max 5) spread across the width, and the
paging arrows hide themselves; phones keep the original 3-wide window +
arrows because only 3 fit there. See CLAUDE.md § Widescreen upgrades row.
Eyes-on check (desktop dojo): open a 5-upgrade job's details (e.g. Grenade,
Musket Ball) — one row of 5, no arrows, spacing sane against the panel above;
then narrow the browser window before opening details — arrows return. Phone:
unchanged. If the spread spacing looks too airy, the knob is the spacing
divisor (patch 14) / `UPGRADE_MIN_GAP` in `UpgradeOptionsWide.cs`.

Follow-up (maintainer, same day): the stat columns above the row use the same
spread formula on purpose — column i sits over button i. They now read the
upgrade row's slot count (patch 15 + `StatsViewWide.cs`) so the alignment
holds in every mode. Eyes-on: stat columns line up with the first three
buttons on desktop AND on phone.

---

## 🟠 BUILT (needs the maintainer's eyes): settings button on a brand-new file

Community request (2026-07-16). A fresh file couldn't open settings at all
(the button lives on the Research page; nav unlocks at the first heat
threshold). The real button now parks at the bottom-right of the screen until
the nav menu unlocks, then snaps back to its normal Research-page spot. See
CLAUDE.md § Early settings button. Eyes-on: new file (or Reset Progress) →
SETTINGS bottom-right, opens the popup, dark mode recolors it; grind to the
nav unlock → button disappears from the corner and is back at the bottom of
Research. Existing saves: nothing visible changes.

---

## 🟠 FIXED IN CODE (needs the maintainer's retry): file import silently discarded — premature reload on a slow IndexedDB flush

Live, 2026-07-16 evening: the maintainer exported their far-along save, reset to test the
early settings button, then couldn't import the file back — three attempts,
still the fresh game. Remote-sink forensics: every attempt reloaded at +4.2s,
i.e. `DojoReloadAfterSync`'s flat 4s fallback fired with `FS.syncfs` still
pending, and the reload discarded the imported bytes; a save-on-hide in the
same window didn't persist either (his browser was stalling IndexedDB write
transactions). All invisible because the jslib logged via `console.*`, which
the remote sink can't hear.

Fixes (430f2fd): reload only on a CONFIRMED flush (retry at 8s, give up
loudly at 30s); every autosave flush reports failed/slow through the new
`RemoteNote` (jslib → `Debug.Log` → sink); the import path narrates its
write. Headless: their actual file round-trips, flush confirms in ~140ms.

If an import still fails after this: suspect another same-origin game tab
holding the IndexedDB lock — close ALL armory tabs, reopen one, retry. The
sink now shows exactly which step stalls.

---

## ✅ FIXED: end-of-combat wipe  ·  ✅ FIXED: start-of-combat text

**End of combat.** `BattleEndOverlayView` animates `_MosaicDivisionFactor` from
300 down: `divisionFactor = (1 - animationCurve.Evaluate(t)) * 300`. The property
is therefore BOTH the cell count and the progress — coverage is recoverable as
`1 - factor/300`. `Unlit/EndBattleMosaic` now implements a block dissolve on that
contract: per-cell hash flips opaque as coverage grows, blocks growing as the
factor falls. The stand-in had ignored the property and painted flat black.

Note the quad is sprite-less and texture-less with vertex colour `(0,0,0,1)` —
here the colour genuinely IS a colour, unlike `StaticShader` where the vertex
colour was a shader parameter. Don't confuse the two.

**Start of combat — ✅ FIXED (shader, not animation).** Root cause: our
`UI/Fast-Default` omitted **`_TextureSampleAdd`**, so every `Text` on
`FastUIMaterial` rendered RGB=0 — pure black. `GET READY`, `3 2 1`, `FIGHT!`,
`INCOMING...` and the opponent name were all being drawn, in the right place, at
full alpha, in black **on a black curtain**. See `../CLAUDE.md` § Shaders.

Measured, not argued: with the countdown at alpha 1, an in-engine back-buffer
readback held **451 bright pixels before the fix and 4013 after** — same scene,
same animation, only the shader changed.

Everything below is what was ruled out on the way, kept so nobody re-treads it.

⚠️ **Two hypotheses that were WRONG — do not revive them.**

1. *"The text's alpha is driven to 0 at runtime."* It is not. A probe reports
   `maxAlpha three=1.00 two=1.00 one=1.00 fight=1.00`, and `getReadyMinY=100`
   (it drops exactly where it should). The animation was never the problem.
2. *"The `exitTime: 0` on `Count→Fight` / `Fight→FadeOut` / `FadeOut→Idle` makes
   those states transition out instantly, so the countdown never plays."* It
   looks damning — those clips carry the three `CountdownChime` events and
   `FightSting` — but it is false. A probe shows every state running for a sane
   number of frames: `FadeIn(6f) Drop(36f) Pause(9f) Count(49f) Fight(25f)
   FadeOut(1f)`. Unity does not take an exit-time-0 transition on the entry
   frame. **The controller is fine. Don't "fix" it.**

Also verified sound at the time (all clean, don't re-check): the three
`AnimatorController`s are intact with correct states/transitions/triggers; every
clip's curves and `m_ClipBindingConstant` bind correctly; the fonts (`Panton W01
SemiBold`/`ExtraBold`) are shared with text that renders elsewhere; nothing draws
above the countdown that isn't transparent (`absoluteDepth` ascends Overlay 24 →
Background 25 → GetReadyText 26 → ThreeText 29 → VersusText 31); no `CanvasGroup`,
no `RectMask2D`, `cull=False` throughout.

What has been established:

- **The Animators run.** `CountdownChime` / `TextWoosh` / `TextCrash` are
  *animation events*; the maintainer hears them over the black screen.
- **The clips survived the export, correctly targeted.** e.g. FadeIn drives
  `m_Color.a` on paths `Background` and `Overlay`; `…AnimationCount` drives
  `m_Color.a` on `Text/OneText`, `Text/TwoText`, `Text/ThreeText`.
- **Draw order** under `BattleTransitionOverlay` is
  `Overlay → Background → Text → VersusText → SkipText`. Later siblings draw on
  top, so **`Overlay` is the bottom child and never covered the text.** (An
  earlier "fix" that started `overlay` transparent was based on the opposite,
  wrong, assumption. It was reverted — `FadeIn` overwrites that alpha anyway.)
- **No `CanvasGroup`** anywhere in the subtree.
- `StartTransition()` activates all five: `overlay`, `background`,
  `versusAnimator.gameObject`, `skipText`, `textContainer`.
- `GetReadyText` is serialized at **alpha 1** and uses `FastUIMaterial` (our good
  shader), so it ought to be visible on the black the instant the container
  activates. It is not.

So either something *above* `BattleTransitionOverlay` is covering it (its siblings
under `GameController`, in order: `BG`, `Scroll View`, **`BattleTransitionOverlay`**,
`PopupPortal`, `BattleEndOverlay`, `LoadingOverlay` — the last three draw on top),
or an AnimatorController state is holding the text at alpha 0 (a lost transition
would leave the default state pinned, while its clip's *events* still fire).

Additionally established this session (do not re-check):

- **`BattleTransitionOverlayAnimator.controller` is intact** — it declares a
  `Start` trigger (type 9), 7 states, 8 transitions and a default state. So the
  trigger fires and the clips play, which is consistent with hearing the chimes.
- **Nothing draws over it.** Its later siblings under `GameController` are
  `PopupPortal` (Image alpha 0), `BattleEndOverlay` (its `BG` is
  `SetActive(false)` in `Awake`) and `LoadingOverlay` (serialized inactive).
- **No `CanvasGroup`** anywhere in the `BattleTransitionOverlay` subtree.
- The speculative "start `overlay` transparent" patch was **reverted**. It rested
  on a wrong reading of the draw order — `Overlay` is the BOTTOM child and never
  covered the text — and `FadeIn` overwrites that alpha anyway.

Conclusion: the text's alpha is being driven to 0 at runtime. Only a probe build
will say by what.

**Next step: a probe build.** In `StartTransition()`, log the runtime state:

```csharp
Debug.Log($"[PROBE] overlay a={overlay.color.a} bg a={background.color.a} " +
          $"textContainer={textContainer.activeInHierarchy} " +
          $"getReady a={/* find the Text */0} " +
          $"loadingOverlayActive={Main.??}");
```

plus `Debug.Log` in `Update()` for a few frames. Build with `UNITY_BUILD_DEV=1`
and read it with `scripts/webgl_console.mjs`. Then check whether `PopupPortal`,
`BattleEndOverlay` or `LoadingOverlay` is active during the transition — those
three are the only things that draw above it.

---

## ✅ FIXED: combat cooldown had no visual

`BattleFillTimer` drives the skill-button cooldown entirely through shader
properties, on materials `TimerMaterial.fillTimer` / `TimerMaterial.circularTimer`:

```csharp
image.material.SetInt("_FillAxis", 0 or 1);
image.material.SetInt("_InvertFill", (int)timerDirection);
image.material.SetFloat("_CompletionPercentage", fillPercent);
image.material.SetInt("_FillComplete", (time <= 0f) ? 1 : 0);
```

The stand-ins had none of those properties, so every `SetFloat` landed on
nothing: the logic ran, the mask never drew. `Unlit/FillTimerShader` (linear) and
`Unlit/CircularTimerShader` (radial sweep from 12 o'clock) are now reconstructed
against that exact contract. Both are in `gen_ui_shaders.py`'s `SKIP` set.

> **Every runtime shader property in the game** (`grep -rE '\.Set(Float|Int)\("'`):
> `_LightColor` ×6 (JobLight/TitleLight), `_MosaicDivisionFactor` ×3,
> `_InvertFill` ×3, `_Animate` ×3 (boost button/bar), `_FillAxis` ×2,
> `_CompletionPercentage` ×2, `_FillComplete` ×1, `_CurrentScale` ×1.
> Still unimplemented: **`_LightColor`** (job lights, and the glowing red **O** on
> the title screen), **`_Animate`** (boost button + bar), **`_CurrentScale`**.
> Each is a stand-in silently swallowing its input. `_MosaicDivisionFactor`,
> `_CompletionPercentage`, `_FillComplete`, `_InvertFill` and `_FillAxis` are done.
>
> **This grep is the tool:** any `material.SetFloat/SetInt` whose property is
> absent from the shader is a silent no-op, and a visual you will eventually
> notice missing.

---

## 🟡 Fidelity ceiling: 9 shaders are stand-ins, not reconstructions

AssetRipper's free edition exports only opaque stubs (`ShaderExportMode:
Decompile` is premium). Every stub's `Properties` block carried **no custom
inputs**, so the original effects lived entirely in UV math, vertex data and
`_Time`. Nothing survives to rebuild them from.

- `UI/Fast-Default` — hand-written, correct. Backs 234 of 267 graphics.
- `Unlit/StaticShader` — hand-written **reconstruction** (animated monochrome
  noise). Authorship, not restoration. The maintainer approved provisionally; the fallback
  if it distracts is to make those quads match the background.
- `Unlit/FillTimerShader`, `Unlit/CircularTimerShader`, `Unlit/EndBattleMosaic` —
  reconstructed against the exact property contracts `BattleFillTimer.cs` and
  `BattleEndOverlayView.cs` drive. Not guesses.
- The other 9 — neutral stand-ins with correct UI semantics and no effect.

**How to tell a stand-in is silently swallowing input:** grep the C# for
`material.SetFloat/SetInt` and check the property exists in the shader. That is
how the cooldown and mosaic bugs were found, and it will find the rest.

**Visibly missing:** the title screen's glowing red **O**
(`TitleLightShader` / `TitleLightHaloShader`, clearly present in
`armory-reference/title_screen.png`), the circular timer's arc sweep, the
flip-text digit animation. Ask the maintainer before inventing replacements.

---

## ✅ Save + install: origin scoping — SOLVED by cloud save

`GameSave.bin` lives in IndexedDB, which is **origin-scoped**.

- The game runs at `dojo.whipple.ninja/armory/` and saves there.
- Making it installable via `/admin/apps` mints **`armory-app.whipple.ninja`** —
  a different origin with an empty save.
- **The fix, shipped:** cloud save (see `../CLAUDE.md` § Cloud save). Both origins
  sit behind the same Cloudflare Access identity, so the gateway stores one save
  per *user*, not per origin. Upload on one, download on the other. The old plan
  below (hand-rolled export/import) is superseded.
- **Android treats every path on one origin as the same installed app**, which is
  precisely why the dojo's installable feature uses a subdomain. Shipping our own
  manifest at `/armory/` does *not* produce a separate home-screen app. (the maintainer
  corrected an earlier wrong assumption of mine here.)
- `publish_webgl.sh` therefore ships **no** manifest and no `apple-mobile-*` meta:
  the gateway's `installable_pwa.inject()` splices its generated manifest before
  `</head>`, and a link of ours would appear earlier and win.
- The registry's PWA name comes from the app's **label**, which is now
  `"Armory & Machine"`. The `key` stays `armory` — renaming it would drop every
  user's grant in `app_access.json`.

**Still true after cloud save:** the two origins have separate *local* saves. The
cloud slot is the bridge, not a merge. Downloading overwrites; there is no
three-way reconcile, by design (the confirm exists precisely because a human has
to make that call).

`navigator.storage.persist()` returns `false` on a low-engagement profile.
Eviction insurance only; not a daily concern.

---

## ✅ FIXED: closing or refreshing the tab lost up to 60 s of progress

Reported by the maintainer: "sometimes I lose save data locally, like if I close the window
or hit refresh."

Autosave fires every `SAVE_GAME_INTERVAL` (60 s) and **that was the only trigger**.
`OnApplicationQuit`, which the original relied on for Android, is documented as
never firing on a browser tab close.

Now `DojoSave.jslib`'s `DojoInstallUnloadSave()` (installed from `Main.Awake` via
`DojoCloudSave.EnsureInstalled()`) listens for:

- **`visibilitychange` → hidden** — the last moment a browser reliably runs script,
  and the only one that survives a mobile browser killing a backgrounded tab.
- **`pagehide`** — desktop backstop for reload / close.

Both `SendMessage` into `DojoCloudSave.SaveOnHide`, which calls the game's normal
`SaveState()` (so `pausedDateTime` is stamped correctly for offline progress) and
then `DojoSyncFS()` flushes MEMFS to IndexedDB.

Covered by `cloud_save_test.mjs`, which dispatches a real `visibilitychange` and
asserts the save on disk was rewritten with a fresh timestamp.

⚠️ `beforeunload`/`unload` were deliberately **not** used: they are never delivered
on mobile tab kills, which is the case that loses the most progress. The autosave
interval itself is untouched — lowering it would also shrink the bounded
`pausedDateTime` error, but nobody asked for that and it's game-constant data
(`ReferenceDataManager`), not code.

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
- **Bar readouts ("5/15") near-invisible.** `ProgressBarView` stores the number
  as **dark-gray (`0.257`), right-aligned, drawn on top of an equally dark track
  (`0.192`)** and *never* recolors it in code (`ProgressBarView.cs:208` sets only
  the text; only "Complex"-themed jobs override the color, `JobPanelView.cs:254`).
  So the whiteness lived entirely in the lost `FlipTextShader`, whose neutral
  stand-in rendered the dark-gray literally → dark-on-dark. The name "Flip" + a
  dark stored color + the need to stay legible when the fill sweeps under the
  right-aligned number all point to a **background invert**: each glyph draws as
  the photographic negative of whatever's behind it (`Blend OneMinusDstColor
  OneMinusSrcAlpha`, fragment rgb==alpha==coverage). Reconstructed in
  `scripts/shaders/Unlit_FlipTextShader.shader` (the maintainer chose the invert over a
  fixed light color). This is authorship — the digit-*flip animation* is still
  lost, only legibility is restored. ⚠️ The shader is now in `gen_ui_shaders.py`'s
  SKIP set; don't let a regen clobber it.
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


---

## ✅ FIXED: washed-out screen on a new file until the nav menu appears (9 heat)

**Symptom (maintainer, 2026-07-14).** On a **new save**, the whole interface looks
faded / low-contrast, "like there's a shader in front of it". The instant the
bottom tab bar appears (first time you reach 9 heat), everything snaps crisp.
Almost certainly the same phenomenon as the earlier PWA-at-launch report
(previously logged here uninvestigated; "switching to the research tab and back
cleared it" fits — a tab switch restarts the transition below and lets it finish).

**Root cause: the page-transition overlay freezes mid-fade.** It IS a gray
translucent layer over everything — `FadeOverlay` (scene GO 498,
`navMenu.globalFadeLayerImage`), full-viewport under `Content`, color 0.831 gray,
`raycastTarget` off (which is why the game stays clickable under it). Mechanics:

1. `NavMenuView.Start()` (frame 1, NavMenu starts active in the scene) calls
   `ChangeToPage` → `TriggerGlobalFadeAnimation()`: activates `FadeOverlay` and
   starts a **0.4 s** `PageTransitionTimer`. The overlay's alpha is driven **per
   frame from `NavMenuView.Update()`** via `transitionCurve` (α=1 until
   FillPercent 0.2, then eases 1→0); on completion Update deactivates the overlay.
2. `Main`'s startup coroutine, ~10 `WaitForEndOfFrame`s later, calls
   `navMenu.gameObject.SetActive(false)` (nav menu hidden until 9 heat).
   `NavMenuView.Update()` **stops running**, but `FadeOverlay` is NOT a child of
   NavMenu — it stays active, **frozen at whatever partial alpha the curve last
   wrote**. That's the wash.
3. Nothing re-enables NavMenu on a new file until the 9-heat research unlock
   (`ResearchUnlockUI.ApplyUnlock`, `JobRevealModule.NavMenu`). The moment it
   does, `Update()` resumes, the timer completes in ≤0.4 s, the overlay is
   deactivated → crisp. Existing saves never show it (visibly) because
   `InitializeResearchUnlocks()` replays the unlock a few frames after the
   SetActive(false), so the fade finishes ~0.4 s later.

**Is it the original's behavior?** The code is byte-for-byte the original's —
the port didn't add it. But it's a **timing race the original likely masked**:
the freeze only happens if <0.4 s of `deltaTime` accumulates before the startup
coroutine hides the menu (~10 frames). On 2017 phones those init frames
(CreateJobs / LoadState / panel creation) were slow, so the fade completed in
time; in a fast browser at 60 fps, 10 frames ≈ 0.17 s → frozen at high alpha.
So: latent original bug, exposed by the port. Not an intended look.

**Fix (the maintainer approved, shipped 2026-07-14 to both hosts).** `patch_project.sh`
patch 11 adds an `OnDisable()` to `NavMenuView` that nulls the in-flight
`pageTransitionTimer` and deactivates `globalFadeLayer`. Covers the other freeze
window too (`StartBattle()` hides the nav menu mid-game). Original *intent*
preserved (the overlay is a 0.4 s transition flash, never meant to persist).

**Verified headlessly** (playwright + SwiftShader, fresh profile = new save,
screenshot 30 s in): under headless's fast frames the overlay strands at
**full** alpha — the old build's whole content area is a flat 212-gray sheet.
Dark UI bars read luminance ~101 (washed, ≈32 % gray film at typical desktop
timing) on the old build vs ~49 (crisp, true color) on the fixed one; whites
232 → 242. No page errors.

---

## 🟡 Reported, not yet investigated (handed to another session)


- ✅ **The installed app's home-screen icon** (was an orange disc with a black
  square, not the monogram). Confirmed and fixed in the dojo, not here:
  `installable_pwa.svg_icon()` assumed every icon was a Lucide glyph on a 24×24
  viewBox and scaled by `glyph_px/24`, so our 128×128 full-bleed raster was drawn
  ~13× too large at offset (96,96) — only its dark top-left corner landed on the
  orange tile gradient. `svg_raster` can't rasterize an `<image>` either, so the
  PNG variants (which iOS's apple-touch-icon uses, and Chrome often prefers) fell
  back to the dojo torii. The gateway now recognises *artwork* icons and uses them
  full-bleed, untinted. See `dojo/gateway/CLAUDE.md` → `installable_pwa.py`.

  ⚠️ **Android caches an installed PWA's icon.** The fix won't appear on an
  already-installed shortcut — remove it from the home screen and re-install from
  `armory-app.whipple.ninja` (or `/admin/apps`).

---

## 📌 Pipeline gotcha

`scripts/unity_import.sh --fresh` needs **two passes**. The first fails with
`Application.CaptureScreenshot is obsolete`; Unity's API updater rewrites the file
in place during that pass and the second compiles clean.

Long builds must be launched **detached** (`setsid nohup … &`) — a foreground Bash
tool call is capped at 10 minutes and its timeout SIGTERMs Unity (`unity exit=143`,
"no artifact"). Drive the statusline bar with `scripts/build_progress.sh` instead
of watching it.
