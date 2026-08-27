# Public release (GitHub Pages + armory-machine.whipple.ninja)

Uken granted permission (July 2026) to re-release the game publicly, free.
The public copy is served by GitHub Pages behind the custom domain
`armory-machine.whipple.ninja`.

## Repo layout: one repo, two branches (2026-08-27)

`github.com/awhipple/armory-machine` is public and holds both halves:

| branch | what | checkout |
|---|---|---|
| `main` | **this project** — pipeline, patches, notes. The repo's front page. | this checkout |
| `gh-pages` | the **built site** only, what Pages serves | wherever `$ARMORY_PAGES_DIR` points |

Releases (Windows offline zip + web zip) hang off the repo, not a branch.

Before this, the source was local-only and `main` was the site; the site's
whole publish history moved to `gh-pages` untouched, so nothing was lost.
Switching branches is a Pages setting:
`gh api -X PUT repos/awhipple/armory-machine/pages -f 'source[branch]=gh-pages' -f 'source[path]=/'`.

## What "public release" changes — and what it doesn't

- **Nothing derived from the binary is tracked on `main`.** Still true, still
  the rule. `gh-pages` is the deliberate, permission-backed exception: it
  holds only the built WebGL artifact (plus CNAME/README), no APK, no
  decompiled C#, no extracted assets.
- **One artifact, two hosts.** The dojo (`dojo.whipple.ninja/armory`) and the
  public site serve the *same* `dist/webgl`. Nothing is stripped for the
  public copy — the build already carries no dojo address, and every
  dojo-only feature probes its own origin and self-disables on a 404:
  - **Cloud save** rows hide; the **save-file DOWNLOAD/UPLOAD** rows appear in
    their place (Settings), so public players can back up / move their save.
  - **Remote debug logging** goes quiet for the page load.
  - `cloud_save_test.mjs`'s NO-DOJO run asserts all of this headlessly.

## Every release (dojo first, public on approval)

The GitHub Pages copy is a **public release, not a mirror** (policy set
2026-07-14). Updates land on the dojo first, get verified there, and only then
is the public push made as a separate, deliberate step.

```bash
./scripts/unity_build_webgl.sh    # build
./scripts/publish.sh              # DOJO ONLY -- live immediately, verify here
# ... verify on the dojo, then approve:
./scripts/publish.sh --public     # pages commit + push = the public release
```

Never run `--public` (or push the pages checkout) without the maintainer's approval.
Both sides still serve the same artifact — the public step releases exactly
the build that was verified on the dojo.

## One-time setup (done; kept for a rebuild)

1. **Create the public GitHub repo** (`awhipple/armory-machine`) and wire the
   checkouts to it — source on `main`, site on `gh-pages`:
   ```bash
   git push -u origin main
   git worktree add ../armory-machine-pages gh-pages   # set ARMORY_PAGES_DIR to it
   git -C ../armory-machine-pages push -u origin gh-pages
   ```
2. **GitHub → repo Settings → Pages:** Source "Deploy from a branch", branch
   `gh-pages`, folder `/ (root)`. Then set **Custom domain** =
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

The maintainer's own save note: the public origin is a *third* origin (dojo, installed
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

## Web (self-host) build — GitHub Release asset

`./scripts/package_web.sh` zips `dist/webgl` as
`dist/web/armory-machine-webgl-<hash>.zip` (~19 MB) with a README that tells
the downloader the one thing they will otherwise get wrong: it needs an HTTP
server, because Unity's loader fetches and `file://` forbids that. For
archivists who want the *game*, not a Windows binary.

## Publishing the artifacts

Both zips go on **one GitHub Release** of the repo, tag `build-<hash>` — the
same wasm hash the site is serving, so an artifact is always traceable to a
web release. Same rule as `--public`: the maintainer approves each one. Part of the
cycle, after `publish.sh --public`:

```bash
./scripts/package_desktop.sh --test
./scripts/package_web.sh
gh release create build-<hash> \
  dist/desktop/ArmoryAndMachine-windows-x64-<hash>.zip \
  dist/web/armory-machine-webgl-<hash>.zip \
  -R awhipple/armory-machine --latest \
  --title "Armory & Machine — <date> build" --notes-file <notes>
```

(The first desktop-only release used the tag `desktop-<hash>`; `build-<hash>`
replaced it once the web zip joined.)

The exe is unsigned (SmartScreen "unknown publisher" — documented in the
in-zip README.txt and the release notes). Saves live in
`%AppData%\Armory & Machine`, a fourth origin; the save-file rows bridge it
to the web/dojo copies like any other.
