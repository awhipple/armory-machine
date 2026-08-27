# Armory & Machine — recovery scope report

Written 2026-07-09, after a full decompile + asset extraction of the archived
APK — **before anything had been built**. Kept as written, because it records
what was known and unknown at the start. Several of its open questions have
since been answered (the project does compile, road A was taken, and Uken
granted permission in July 2026); the README and `notes/KNOWN_ISSUES.md` are
the current picture.

## What the original is

| | |
|---|---|
| Package | `com.uken.armory` v1.2 (versionCode 21) |
| Built | 2017-12-12 · Unity **5.6.2p4** |
| Developer | Daybreak Industries (a Uken Games label) |
| Delisted | 2023-09-26 |
| Scripting backend | **Mono** (not IL2CPP) |
| Native libs | `armeabi-v7a`, `x86` — **no `arm64-v8a`** |
| minSdk / targetSdk | 19 / 25 |
| Source APK | Internet Archive, `apk_com.uken.armory`, sha256 `434bf3c0…` |

**Why it won't run on a Pixel Fold:** the Fold (Tensor G2) is 64-bit-only, and
the APK ships no arm64 library. Nothing else is wrong with it — targetSdk 25
clears Android 14–16's API-24 install floor. On any pre-Pixel-7 device the
archived APK installs and runs untouched.

## What we recovered

Everything. The decompile is clean (ILSpy, **0 errors**) and the assembly is
**not obfuscated** — original class, method, and field names throughout.

```
decompiled/        354 C# files · 29,698 lines
                   (262 files / 21,810 lines excluding vendor SDKs)
unity-project/     3 scenes · 305 ScriptableObjects · 76 sprites · 56 audio clips
```

ScriptableObject inventory — this is the game's entire content and balance:

| Type | Count | What it is |
|---|---|---|
| `SkillData` | 64 | combat skills |
| `JobData` | 55 | production recipes: inputs, rates, caps |
| `BattleOpponentData` | 46 | enemies |
| `LogData` | 19 | **the story text** |
| `EventUnlockData` | 14 | progression gates |
| `ResearchData` | 13 | upgrade tree |
| `BaseSkillData` | 12 | |
| `BattleStageData` | 9 | |
| `TabData` / `BattleTabData` | 12 | UI structure |
| `SkillStoreData` | 4 | |
| `ConstantData` | 1 | global tuning (`CONSTANTS.asset`) |
| `BattlePlayerData` | 1 | |

Values came through intact, e.g. `items/35- Upgrade Material.asset`:
`name: Upgrade Alloy`, `baseTime: 360`, `baseRate: 0.002777777`, full
`inputItems` recipe list, UI colors.

The `JobData` class carries `[CSVImportType]` / `[CSVImportMember]` attributes —
the original team authored balance in spreadsheets and imported it. We can
re-export the same way.

## Viability: high

Three things make this unusually tractable, and all three were in doubt before
we looked:

1. **Mono, not IL2CPP.** Managed assemblies decompile to near-original C#.
   IL2CPP would have meant reading compiled C++.
2. **Not obfuscated.** Real names, so the code is readable rather than a
   renaming puzzle.
3. **No backend.** The only network calls in the whole assembly are the Adjust
   attribution SDK and analytics posts to `events.uken.com/clicker-{dev,prod}/v1/events`.
   Saves are local (`SaveToDisk` / `LoadFromDisk`, `MainSaveState`). Nothing to
   reimplement, nothing that phones home to a dead server.

Point 3 is the whole ballgame. It is exactly what **Armory & Machine 2** lacked
— that game's servers went down 2022-04-04 and it can't get past its login
screen. A&M 1 is self-contained and therefore recoverable; A&M 2, realistically,
is not without reverse-engineering a protocol nobody has a spec for.

## Vendor code to strip before any rebuild

Dead weight, and none of it should ship in a revival:

- `com.adjust.sdk/*` — attribution SDK
- `Uken.Library.Analog.*`, `Uken.Core.Web.*` — analytics posting to `events.uken.com`
- `UnityEngine.Advertisements` — Unity Ads (`isAdJob` on `JobData` gates ad-watch jobs)
- `UnityEngine.Analytics`

⚠️ **`Resources/CONSTANTS.asset` carries Uken's analytics service credentials.**
They are not ours, they may still be valid, and they must never be committed or
published. This is why `.gitignore` excludes every derived directory.

## Two roads

**A. Rebuild as a Unity app (arm64).** Open the exported project, upgrade
5.6.2p4 → a modern LTS, strip vendor SDKs, build IL2CPP arm64. Highest fidelity;
you get the real game on the Fold. Cost: a Unity 5.6→6 upgrade is not free —
the UI system, `UnityEngine.Networking`, and the analytics hooks will all need
attention, and the 5.6-era `Resources.FindObjectsOfTypeAll` data loading pattern
may need reworking.

**B. Port to a web app.** Take the decompiled C# as the specification — it has
every formula, rate, and constant — and reimplement in TS/JS as a static PWA.
Higher up-front effort on the game loop and UI, but no Unity upgrade tax, runs
on the Fold and everything else forever, and would fold naturally into the dojo
as a tile. The extracted sprites/audio drop straight in.

Prior art for B is thin: [`justinbourb/theMachine`](https://github.com/justinbourb/theMachine)
is a hand-written JS clone covering roughly the first four progression
breakpoints (heat → tanks → workers → kilns/fluid). Unmaintained, and it was
guessed at rather than derived from the source. We have the actual numbers.

## Legal posture

We're rebuilding an abandoned, delisted app from a publicly archived binary.
For personal use this is uncontroversial. **Redistribution is a different
question** — the code, art, audio, and story are Uken/Daybreak's, and a public
re-release needs their permission regardless of it being free. That
conversation is deliberately deferred until we know a working build is even
possible. Nothing in this repo redistributes their work; `rebuild.sh` fetches
the binary from the Archive at run time.

## Open questions

- Does the exported project actually compile in a modern Unity? (Untested.)
- How much of `Main.cs` (58 KB, the largest file) is game loop vs. UI glue?
- Is offline/idle progression time-based and therefore easy to port (`AverageBuffer`,
  `ActionTimer` suggest yes)?
- Ad-gated content (`isAdJob`, `isPrestigeJob`) — what breaks if ads are removed?
