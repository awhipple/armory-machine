# Contributing

This project is a **build pipeline**, not a game repo. It reconstructs Armory &
Machine from the archived APK on your own machine and patches the result into
something Unity 6 can build for the web. That shape is deliberate — it's what
makes the project publishable at all — and it drives most of the rules below.

Bug reports are welcome from anyone who plays the game. Code contributions are
welcome too, with the caveats here.

## The hard rules

**1. Nothing derived from the original binary gets committed.** Not the APK,
not decompiled C#, not extracted sprites, audio, scenes or ScriptableObjects,
not a build. `.gitignore` covers the directories the pipeline generates; please
don't work around it. A PR that adds any of it will be closed on sight, however
useful the change attached to it is.

**2. Don't paste decompiled game code into issues or pull requests.** Quote the
smallest thing you need to make a point — a method name, a field, a line — the
way you would in a bug report about closed-source software. Don't paste whole
classes, and don't attach game files.

Your own **save file** is not covered by either rule; attaching one to a bug
report is fine and often the fastest way to reproduce something.

**3. Every change to the game's source goes in `scripts/patch_project.sh`.**
`unity-work/` is a disposable working copy — `unity_import.sh --fresh` deletes
and recreates it, and any hand-edit you made there vanishes. If it isn't in the
patch script, it doesn't exist.

Patches must be **idempotent** (the script is re-run constantly) and should use
`#if` platform guards rather than deleting Android-only code, so an Android
build from the same reconstructed source still behaves like the original.

## Getting a build running

`cp .env.example .env` first — that file is the only place this repo keeps a
path that differs between machines, and every key in it is optional and
commented. The README has the full build sequence. Two things it's worth
repeating:

- **`unity_import.sh --fresh` needs to be run twice the first time.** The first
  pass fails on `Application.CaptureScreenshot is obsolete`; Unity's API updater
  rewrites the file during that pass, and the second pass compiles clean.
- **Unity Personal has to be activated interactively once** (Hub sign-in) before
  any of the headless commands work. `-username`/`-password` batch activation is
  a Pro feature.

Expect the first full run to take a while: the export is large and the initial
Unity import is slow.

## Testing

```bash
npm i playwright && npx playwright install chromium   # once
node scripts/cloud_save_test.mjs unity-work/build/webgl
```

(Already have Playwright somewhere else? Point `PLAYWRIGHT_ROOT` at it in
`.env` instead of installing a second copy.)

That's the release suite (46 checks). It runs the build twice: once with no
cloud-save backend answering — the public site's situation — and once against a
mock of one. The point is asserting that the features which depend on that
backend disappear cleanly rather than erroring when it isn't there.

**Pass the build directory explicitly.** It defaults to `webgl-dev`, and a green
run against a dev build tells you nothing about the artifact you're shipping.

`scripts/webgl_console.mjs <dir> <seconds>` boots any build headlessly and dumps
everything it says — the first thing to reach for when something breaks. The
`scripts/probes/` MonoBehaviours plus their driver scripts are for questions the
console can't answer; each probe's header explains its own use.

## Things that look harmless and are not

- **Changing `productName` or `companyName`** moves Unity's WebGL
  `persistentDataPath` and orphans every existing player's save. Don't, without
  a migration.
- **Release builds report unhandled managed exceptions as literally
  `undefined`.** If you're chasing a crash, build with `UNITY_BUILD_DEV=1` or
  you'll be reading nothing.
- **Never ship a probe.** Anything copied into
  `unity-work/Assets/Scripts/Assembly-CSharp/` from `scripts/probes/` must be
  removed before a release build.
- **`dist/webgl` must ship no web manifest** — the two publish paths inject
  their own, and an earlier one in `<head>` wins. See the comments in
  `publish_webgl.sh` and `publish_pages.sh`.
- **Stand-in shaders silently swallow properties.** Nine of the original shaders
  couldn't be recovered and are neutral replacements. If C# calls
  `material.SetFloat("_Whatever", …)` and `_Whatever` isn't declared in the
  shader, the effect is simply gone, with no error anywhere. Two real bugs were
  found exactly this way.

## What we can't check, and where you can help most

SwiftShader can't render this game's UI, so **nothing about appearance can be
verified headlessly.** Everything in this repo that touches how the game *looks*
was ultimately confirmed by a human with a real GPU looking at it.

That makes the most valuable contribution the least technical one: **play it and
report what's wrong.** Particularly if you have a phone or a screen shape that
isn't a maximized desktop browser window. The QTE bug fixed in August 2026 was
invisible on phones and broken on desktop for months, because the bonus zone was
drawn with fixed pixel offsets on a bar that stretches.

If you still have a device that can run the original APK (anything pre-Pixel-7),
A/B comparisons against it are worth a great deal and nobody else can make them.

## Fidelity vs. improvement

Some things that look like bugs are the original's behavior, faithfully
reproduced. `notes/KNOWN_ISSUES.md` has a "deliberate non-fixes" section, and a
few open items are latent bugs that shipped in the 2017 game.

The project's bar is **"recognizable and natural"** — not pixel-perfect, but not
redesigned either. If your change makes the game *better* than the original
rather than *more like* it, say so in the PR and let the maintainer make that
call. It's a judgment question, not a code-review question, and flagging it
costs you nothing.

## Pull requests

- One concern per PR. Small is easy to say yes to.
- Say what you verified and how. "Ran the suite against a release build" and
  "looked at it on a 390×844 phone" are both good; neither is assumed.
- Docs live in three places by audience: `README.md` for strangers,
  `CONTRIBUTING.md` (this file) for contributors, `CLAUDE.md` and `notes/` for
  the long-form engineering log. Put war stories in the last of those.

## Reporting bugs

Use the issue form — it asks for the build hash, your browser, and your window
size, because layout-dependent bugs are common here and unreproducible without
them.

The build hash is in the page source of any copy of the game: search for
`webgl.wasm.unityweb?v=` and copy the twelve characters after it. On the Windows
build it's in the exe's file properties, and in `README.txt` beside it.
