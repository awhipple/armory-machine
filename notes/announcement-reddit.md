# r/incremental_games post draft

**Title:**
Armory & Machine (Uken's 2017 idle game, delisted in 2023) is playable again —
rebuilt for the browser, re-released free with Uken's permission

**Body:**

---

**TL;DR:** Armory & Machine was delisted from Google Play in 2023 and its APK
can't even be installed on modern phones. I rebuilt it to run in the browser,
and Uken gave their permission to re-release it free:
**https://armory-machine.whipple.ninja**

**The game.** A minimalist sci-fi idle from 2017: generate Heat, feed The
Machine, automate jobs with workers, climb a research tree, and fight the
occasional battle. Black-and-white UI, one glowing red O. If you played the
sequel (Armory & Machine 2 — the one whose servers died in 2022 and left it
stuck at a login screen forever), this is where that world started.

**Why it disappeared.** Last updated 2017, quietly delisted September 2023.
Even sideloading is dead: the APK ships 32-bit native libs only, and
Pixel 7-era phones onward are 64-bit-only, so it literally cannot install.
The original had no server backend at all — which is the only reason a
revival was possible when the sequel's wasn't.

**What I did.** Recovered the APK from the Internet Archive, decompiled it
(it's Mono and unobfuscated, so it comes back as near-original C#), imported
it into Unity 6, and fixed everything a browser breaks. Ads and analytics are
stripped entirely — the rewards that used to sit behind rewarded videos are
just granted. The tool that exports the assets can't export shaders, so the
UI shaders are hand-rewritten; most of the game's look survives.

**Saves.** Local to your browser — no account, no tracking, nothing phones
home. The Settings page has save-file DOWNLOAD/UPLOAD rows so you can back
up your progress or move it between devices. Offline progress works. You can
also install it as an app (Add to Home Screen / the install button in
desktop Chrome) with the original icon.

**Honest caveats.** A few of the original visual effects are gone for good —
the exported shader stubs carried nothing to rebuild them from — so a couple
of animations are approximations or missing (the title screen's red halo,
for one). Dark mode has some quirks that turned out to be bugs in the
original. If you hit anything broken, tell me here — fixes are easy to ship
now.

The game is Uken's work, not mine — code, art, audio, story. I just wanted
to play it again, asked, and they were kind enough to say yes. Thanks, Uken.

---

Notes for posting (not part of the body):
- Flair as a game/release post per current sub rules; engage in comments.
- The permission line is the credibility anchor — keep it prominent.
- Possible comment-section extras if asked: ~19 MB first load, then cached;
  works in mobile + desktop browsers; wide screens supported.
