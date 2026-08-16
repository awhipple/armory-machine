# Public release (GitHub Pages + armory-machine.whipple.ninja)

Uken gave Aaron permission (July 2026) to re-release the game publicly, free.
The public copy is served by GitHub Pages from the **separate, public** repo
checkout at `~/projects/armory-machine-pages`, behind the custom domain
`armory-machine.whipple.ninja`.

## What "public release" changes — and what it doesn't

- **This repo stays private and stays clean.** "Nothing derived from the
  binary is tracked in git" still holds HERE. The pages repo is the deliberate,
  permission-backed exception: it holds only the built WebGL artifact (plus
  CNAME/README), no source, no APK, no decompiled C#.
- **One artifact, two hosts.** The dojo (`dojo.whipple.ninja/armory`) and the
  public site serve the *same* `dist/webgl`. Nothing is stripped for the
  public copy — the build already carries no dojo address, and every
  dojo-only feature probes its own origin and self-disables on a 404:
  - **Cloud save** rows hide; the **save-file DOWNLOAD/UPLOAD** rows appear in
    their place (Settings), so public players can back up / move their save.
  - **Remote debug logging** goes quiet for the page load.
  - `cloud_save_test.mjs`'s NO-DOJO run asserts all of this headlessly.

## Every release (dojo first, public on approval)

The GitHub Pages copy is a **public release, not a mirror** (Aaron,
2026-07-14). Updates land on the dojo first; Aaron verifies them there, then
approves the public push as a separate, deliberate step.

```bash
./scripts/unity_build_webgl.sh    # build
./scripts/publish.sh              # DOJO ONLY -- live immediately, verify here
# ... Aaron verifies on the dojo, then approves:
./scripts/publish.sh --public     # pages commit + push = the public release
```

Never run `--public` (or push the pages checkout) without Aaron's approval.
Both sides still serve the same artifact — the public step releases exactly
the build that was verified on the dojo.

## One-time setup (Aaron)

1. **Create the public GitHub repo** (suggested: `awhipple/armory-machine`)
   and wire the local checkout to it:
   ```bash
   cd ~/projects/armory-machine-pages
   git remote add origin git@github.com:awhipple/armory-machine.git
   git push -u origin main
   ```
2. **GitHub → repo Settings → Pages:** Source "Deploy from a branch", branch
   `main`, folder `/ (root)`. Then set **Custom domain** =
   `armory-machine.whipple.ninja` and, once the certificate is issued,
   check **Enforce HTTPS**.
3. **Cloudflare DNS (whipple.ninja zone):** add
   `CNAME  armory-machine  →  awhipple.github.io`, **DNS-only (gray cloud)**.
   Gray at least until GitHub's certificate issues (the orange-cloud proxy can
   break GitHub's domain validation); it can stay gray permanently — GitHub
   serves HTTPS itself.
4. **Check Cloudflare Access doesn't cover the hostname.** The dojo's Access
   apps are per-hostname (`dojo.whipple.ninja`, per-app subdomains), so a new
   subdomain should be open by default — but confirm no wildcard app catches
   `armory-machine.whipple.ninja`, or the public site will demand a login.
5. **Verify:** the site loads at <https://armory-machine.whipple.ninja>; the
   in-game Settings page shows the save-file rows (not the cloud rows); a
   save survives a reload.

## Installability

The public site is an installable PWA with the original name and icon.
`publish_pages.sh` adds `manifest.webmanifest`, the install `<head>` tags and a
no-op `sw.js` to the **pages checkout only** — `dist/webgl` must stay
manifest-free, because on the dojo the `/admin/apps` injector supplies the
manifest and an earlier `<link rel="manifest">` of ours would win (that was the
original reason `publish_webgl.sh` ships none). Everything in the manifest is
origin-relative, so nothing dojo-shaped leaks into the public artifact.
Installing the public site creates a save on *its* origin, like any other.

## Save semantics on the public origin

Saves are IndexedDB, origin-scoped — a public player's save lives in their
browser and nowhere else. The save-file rows are their only backup/transfer
path. An imported file adopts its own `lastModified` as the save's logical
time (the stamp sidecar), so the "which copy is newer" confirms keep working.
There is no cloud slot off the dojo, by design.

Aaron's own save note: the public origin is a *third* origin (dojo, installed
PWA, public site each have their own local save). Cloud save bridges the first
two; a save file bridges any of them.

## Desktop (offline) build — GitHub Release asset

For archivists / offline play (first asked for by a player, 2026-08-15): the
released `dist/webgl` wrapped in a minimal Electron shell
(`scripts/electron/`, common `main.cjs` — a custom `app://` protocol serves
the build, because Unity's loader fetch()es and file:// forbids that; missing
paths 404 like GitHub Pages, so cloud save / remote logging self-disable
identically to the public site).

```bash
./scripts/package_desktop.sh --test   # headless boot check (xvfb + linux
                                      # electron), then the Windows zip
# -> dist/desktop/ArmoryAndMachine-windows-x64-<hash>.zip
```

No wine anywhere: the prebuilt Electron win64 runtime is downloaded (cached in
`tools/electron-cache/`), our app dropped into `resources/app`, and the
renamed exe stamped (icon + version strings) with `resedit` (pure-JS PE
editing). `<hash>` is the wasm content hash from `dist/webgl/index.html`, so
every zip is traceable to the exact web release it wraps.

**Publishing** = a GitHub Release on the pages repo, tag `desktop-<hash>`,
the zip as the asset. Same rule as `--public`: Aaron approves each one. Part
of the release cycle: after `publish.sh --public`, run the packager and

```bash
gh release create desktop-<hash> dist/desktop/ArmoryAndMachine-*.zip \
  -R awhipple/armory-machine --latest \
  --title "Windows offline build (<date>)" --notes-file <notes>
```

The exe is unsigned (SmartScreen "unknown publisher" — documented in the
in-zip README.txt and the release notes). Saves live in
`%AppData%\Armory & Machine`, a fourth origin; the save-file rows bridge it
to the web/dojo copies like any other.
