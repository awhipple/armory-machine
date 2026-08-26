#!/usr/bin/env bash
# Fixes the decompiled project needs before Unity 6 will build+run it.
# Idempotent; run against unity-work/ after a fresh copy.
#
# Unity's own API updater (-accept-apiupdate) handles anything marked
# UnityUpgradable -- e.g. Application.CaptureScreenshot -> ScreenCapture.
# What's left here is (a) APIs Unity removed outright, and (b) Android-only
# calls that were never platform-guarded because the game only ever shipped
# to Android.
#
# The platform fixes use #if guards, not deletion, so an Android build from
# this same source keeps its original behavior.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WORK="$ROOT/unity-work"
SRC="$WORK/Assets/Scripts/Assembly-CSharp"
[[ -d $SRC ]] || { echo "no unity-work; run scripts/unity_import.sh --fresh"; exit 1; }

# --- ads + analytics: gone -------------------------------------------------
# SimpleCrossPromo throws "Platform not supported: WebGLPlayer" in Awake, and
# neither SDK belongs in a free revival. Replacing the two controllers with
# no-op stubs drops every reference, which lets the SDKs themselves be deleted.
cp "$ROOT/scripts/stubs/AdsController.cs"       "$SRC/AdsController.cs"
cp "$ROOT/scripts/stubs/AnalyticsController.cs" "$SRC/AnalyticsController.cs"
echo "  AdsController.cs / AnalyticsController.cs: replaced with no-op stubs"

# Deleting the scripts leaves Main.unity's SimpleCrossPromo GameObject holding
# missing script components, which Unity simply doesn't run. That's what we want.
for d in "$WORK/Assets/Plugins/Assembly-CSharp-firstpass/SimpleCrossPromo" \
         "$SRC/com"; do
  [[ -d $d ]] && { rm -rf "$d" "$d.meta"; echo "  removed $(basename "$d")/"; }
done
for f in "$WORK/Assets/Plugins/UnityEngine.Advertisements.Android.dll" \
         "$SRC/ExampleGUI.cs"; do
  [[ -f $f ]] && { rm -f "$f" "$f.meta"; echo "  removed $(basename "$f")"; }
done

# --- WebGL save persistence -------------------------------------------------
# persistentDataPath is MEMFS; nothing flushes it to IndexedDB for raw File.*
# writes. Drop in a .jslib exposing FS.syncfs (and a storage-persist request).
mkdir -p "$WORK/Assets/Plugins/WebGL"
cp "$ROOT/scripts/webgl/DojoSave.jslib" "$WORK/Assets/Plugins/WebGL/DojoSave.jslib"
echo "  plugin: DojoSave.jslib"

# Remote debug logging: ships this build's console (Unity Debug.* + uncaught JS)
# to a per-user sink on the gateway, so a phone-only crash that a release build
# hides as `undefined` can be read server-side. Self-disabling off the dojo and
# gated by the gateway's DOJO_REMOTE_LOG env flag -- safe to ship anywhere.
cp "$ROOT/scripts/webgl/DojoRemoteLog.jslib" "$WORK/Assets/Plugins/WebGL/DojoRemoteLog.jslib"
echo "  plugin: DojoRemoteLog.jslib"

# Save-file export/import for copies served OFF the dojo (GitHub Pages): the
# cloud rows hide there, and these give a public player a plain file download /
# restore instead. All logic lives in our files (this jslib + DojoCloudSave.cs +
# SettingsPopupViewCloud.cs) -- no new decompiled-source patches.
cp "$ROOT/scripts/webgl/DojoFileSave.jslib" "$WORK/Assets/Plugins/WebGL/DojoFileSave.jslib"
echo "  plugin: DojoFileSave.jslib"

# --- dojo cloud save --------------------------------------------------------
# Both files are 100% ours (no decompiled source), so they live in this repo and
# are simply copied in. SettingsPopupViewCloud.cs is the `partial` other half of
# the game's settings popup -- see patch 8 below, which adds the word `partial`
# and the three one-line calls that reach into it.
cp "$ROOT/scripts/webgl/DojoCloudSave.cs"           "$SRC/DojoCloudSave.cs"
cp "$ROOT/scripts/webgl/SettingsPopupViewCloud.cs"  "$SRC/SettingsPopupViewCloud.cs"
echo "  cloud save: DojoCloudSave.cs + SettingsPopupViewCloud.cs"
cp "$ROOT/scripts/webgl/DojoRemoteLog.cs"           "$SRC/DojoRemoteLog.cs"
echo "  remote log: DojoRemoteLog.cs"

# Combat hotkeys (community request): QWE/ASD fire the six loadout slots, with
# the key letters drawn on the buttons on desktop browsers only. Same pattern
# as the settings popup: all logic in our file, the decompiled class only gains
# the word `partial` (patch 13 below).
cp "$ROOT/scripts/webgl/BattleSkillsHotkeys.cs"     "$SRC/BattleSkillsHotkeys.cs"
echo "  combat hotkeys: BattleSkillsHotkeys.cs"

# Widescreen upgrades row: show all of a job's upgrades on one line when they
# fit (max is 5 in the game data). Our file provides VisibleSlots; patch 14
# makes the class partial and swaps its hardcoded 3s for it.
cp "$ROOT/scripts/webgl/UpgradeOptionsWide.cs"      "$SRC/UpgradeOptionsWide.cs"
cp "$ROOT/scripts/webgl/StatsViewWide.cs"           "$SRC/StatsViewWide.cs"
echo "  widescreen upgrades: UpgradeOptionsWide.cs + StatsViewWide.cs"

# Settings on a brand-new file: the SETTINGS button is unreachable until the
# nav menu unlocks (it lives on the Research page). Our watcher re-parents the
# real button to the bottom-right until then; patch 16 is the one-line install.
cp "$ROOT/scripts/webgl/EarlySettingsButton.cs"     "$SRC/EarlySettingsButton.cs"
echo "  early settings: EarlySettingsButton.cs"

# --- wide-screen canvas -----------------------------------------------------
# The canvas is designed for 720x1280 (portrait phone). Main.Awake() nudges
# CanvasScaler.matchWidthOrHeight to 0.6 whenever the aspect exceeds 0.7 -- a
# tweak that made sense for tablets (~0.75) and is badly wrong for anything
# wider. At 16:9 it weights toward WIDTH, inflating the UI so only ~63% of the
# design's height fits; the enemy health bar in combat falls off the bottom.
# Even a Fold unfolded (1.20) loses a quarter of the layout.
#
# match = 1 scales by HEIGHT, so the full 1280px design always fits. Phone
# portrait (0.45) never enters this branch, so nothing changes there.

# --- mouse wheel ------------------------------------------------------------
# All five ScrollRects ship Unity's default m_ScrollSensitivity: 1. The game was
# only ever driven by finger drags, so nobody noticed the wheel crawls. This
# affects the WHEEL ONLY -- drag/touch scrolling is untouched.
python3 - "$WORK/Assets/Scenes" <<'PY'
import pathlib, re, sys
SENS = 30
n = 0
for scene in pathlib.Path(sys.argv[1]).glob('*.unity'):
    t = scene.read_text(errors='ignore')
    new, k = re.subn(r'm_ScrollSensitivity: 1(?!\d)', f'm_ScrollSensitivity: {SENS}', t)
    if k:
        scene.write_text(new); n += k
print(f"  scroll: raised {n} ScrollRect sensitivity 1 -> {SENS} (mouse wheel only)" if n
      else "  scroll: already patched")
PY

# --- shaders ---------------------------------------------------------------
# AssetRipper's free edition exports every shader as a "//DummyShaderTextExporter"
# stub: opaque, untinted, no blending. FastUIMaterial (-> UI/Fast-Default) backs
# 234 of Main.unity's graphics, so the stub renders the whole game as gray blobs.
# Hand-written replacements live in scripts/shaders/.
SHADERS="$WORK/Assets/Shader"
for s in "$ROOT"/scripts/shaders/*.shader; do
  [[ -e $s ]] || continue
  name="$(basename "$s")"
  if [[ -f "$SHADERS/$name" ]]; then
    cp "$s" "$SHADERS/$name"          # keep the existing .meta (and its GUID)
    echo "  shader: replaced $name"
  else
    echo "  shader: $name has no counterpart in the export -- skipped" >&2
  fi
done

python3 - "$SRC" <<'PY'
import sys, pathlib, re
src = pathlib.Path(sys.argv[1])

def replace_body(path, signature, new_body, why):
    """Swap a method's body, matching braces from the signature line."""
    t = path.read_text()
    i = t.find(signature)
    if i < 0:
        print(f"  {path.name}: signature not found -- {why}", file=sys.stderr); sys.exit(1)
    open_i = t.find("{", i)
    depth, j = 0, open_i
    while j < len(t):
        if t[j] == "{": depth += 1
        elif t[j] == "}":
            depth -= 1
            if depth == 0: break
        j += 1
    current = t[open_i:j + 1]
    if current.strip() == new_body.strip():
        print(f"  {path.name}: already patched ({why})")
        return
    path.write_text(t[:open_i] + new_body + t[j + 1:])
    print(f"  {path.name}: {why}")

def patch(fname, old, new, why):
    p = src / fname
    t = p.read_text()
    if new in t:
        print(f"  {fname}: already patched ({why})")
        return
    if old not in t:
        print(f"  {fname}: PATTERN NOT FOUND -- {why}", file=sys.stderr)
        sys.exit(1)
    p.write_text(t.replace(old, new, 1))
    print(f"  {fname}: {why}")

# 1. Main.cs no longer references the cross-promo SDK once AdsController is a stub.
p = src / "Main.cs"
t = p.read_text()
if "using SimpleCrossPromo;\n" in t:
    p.write_text(t.replace("using SimpleCrossPromo;\n", "", 1))
    print("  Main.cs: dropped 'using SimpleCrossPromo'")
else:
    print("  Main.cs: already patched (SimpleCrossPromo using)")

# 1b. ...except for ShowSCPAd(), a debug console command that calls the SDK directly.
t = p.read_text()
scp = '''	[CommandHandler(Description = "Show SCP Ad")]
	public void ShowSCPAd()
	{
		Debug.Log("Showing SCP ad. Is Ready?");
		if (Advertisement.IsReady())
		{
			Debug.Log("Ad is ready, showing...");
			Advertisement.Show();
		}
		else
		{
			Debug.Log("Ad is not ready.");
		}
	}
'''
if scp in t:
    p.write_text(t.replace(scp, "", 1))
    print("  Main.cs: removed ShowSCPAd() debug command")
else:
    print("  Main.cs: already patched (ShowSCPAd)")

# 2. OSCHandler.Init() opens a UdpClient to 127.0.0.1:6666 -- the Opencoding
#    remote debug console. WebGL has no sockets, so this throws in Awake and
#    halts the program before the game ever starts.
patch("Main.cs",
      "\t\tOSCHandler.Instance.Init();",
      "#if !UNITY_WEBGL\n\t\tOSCHandler.Instance.Init();\n#endif",
      "guard OSCHandler.Init (no sockets in WebGL)")

# 3. AndroidNativeAudio is a JNI plugin, called unguarded from Start(). Skipping
#    the makePool/load calls also leaves androidSoundIds empty, which is exactly
#    what PlaySound() checks before routing to native audio -- so sound falls
#    back to the ordinary Unity AudioSource path.
patch("AudioController.cs",
      "\t\tAndroidNativeAudio.makePool(10);",
      "#if UNITY_ANDROID && !UNITY_EDITOR\n\t\tAndroidNativeAudio.makePool(10);\n#endif",
      "guard AndroidNativeAudio.makePool")

patch("AudioController.cs",
      "\t\t\t\tandroidSoundIds.Add(audioSource.gameObject.name, AndroidNativeAudio.load(audioSource.clip.name + \".wav\"));\n"
      "\t\t\t\tandroidSoundVolumes.Add(audioSource.gameObject.name, audioSource.volume);",
      "#if UNITY_ANDROID && !UNITY_EDITOR\n"
      "\t\t\t\tandroidSoundIds.Add(audioSource.gameObject.name, AndroidNativeAudio.load(audioSource.clip.name + \".wav\"));\n"
      "\t\t\t\tandroidSoundVolumes.Add(audioSource.gameObject.name, audioSource.volume);\n"
      "#endif",
      "guard AndroidNativeAudio.load")

# 4. The Analog analytics pipeline is dead (Main sets analog.Enabled = false), but
#    merely BUILDING an EventContext reads Uken.Core.Device.UserAgent, and
#    Device.Native unconditionally does `new NativeAndroid()` -> JNI -> throws
#    "Field currentActivity not found" and takes the game down on startup.
#    InitializeAnalog still has to create subroutineController; nothing else.
m = src / "Main.cs"
replace_body(m, "private void InitializeAnalog()",
             "{\n\t\tsubroutineController = new UkenSubroutineController();\n\t}",
             "gut InitializeAnalog (EventContext -> NativeAndroid JNI)")
replace_body(m, "private void RefreshAnalogEventContext()", "{\n\t}",
             "gut RefreshAnalogEventContext (same JNI path)")

# analogController is now never assigned; the one call site must tolerate null.
patch("Main.cs", "\t\tanalogController.DispatchBatch();",
      "\t\tanalogController?.DispatchBatch();",
      "null-guard analogController.DispatchBatch()")

# 5. WebGL save persistence. SaveManager writes into persistentDataPath, which in
#    WebGL is an in-memory FS mirrored to IndexedDB only when FS.syncfs runs.
#    Unity does that for PlayerPrefs, never for raw File.* writes.
patch("SaveManager.cs",
      "public static class SaveManager\n{\n\tprivate const string saveDirectory",
      "public static class SaveManager\n{\n"
      "#if UNITY_WEBGL && !UNITY_EDITOR\n"
      "\t[System.Runtime.InteropServices.DllImport(\"__Internal\")]\n"
      "\tprivate static extern void DojoSyncFS();\n\n"
      "\t[System.Runtime.InteropServices.DllImport(\"__Internal\")]\n"
      "\tprivate static extern void DojoPersistRequest();\n"
      "#endif\n\n"
      "\tpublic static void RequestPersistentStorage()\n\t{\n"
      "#if UNITY_WEBGL && !UNITY_EDITOR\n\t\tDojoPersistRequest();\n#endif\n\t}\n\n"
      "\tprivate const string saveDirectory",
      "SaveManager: FS.syncfs externs + RequestPersistentStorage")

patch("SaveManager.cs",
      "\t\t\tFile.Copy(text + \"GameSave.bin\", text + \"BackupGameSave.bin\", true);\n\t\t\treturn true;",
      "\t\t\tFile.Copy(text + \"GameSave.bin\", text + \"BackupGameSave.bin\", true);\n"
      "#if UNITY_WEBGL && !UNITY_EDITOR\n\t\t\tDojoSyncFS();\n#endif\n"
      "\t\t\treturn true;",
      "SaveManager: flush to IndexedDB after each save")

# 6. Offline progress double-credits in a browser. pausedDateTime is only stamped
#    in OnApplicationPause / OnApplicationQuit, and OnApplicationQuit never fires
#    on tab close -- so a stale stamp makes UpdateJobsForPausedTime re-credit time
#    you spent actively playing. Stamping it on every save bounds the error to
#    one autosave interval (60s).
patch("Main.cs",
      "\tpublic void SaveState()\n\t{\n\t\tMainSaveState saveState = new MainSaveState(",
      "\tpublic void SaveState()\n\t{\n\t\tpausedDateTime = DateTime.Now;\n\t\tMainSaveState saveState = new MainSaveState(",
      "stamp pausedDateTime on every save (offline-progress double-credit)")

# Ask the browser to keep our IndexedDB across storage pressure.
patch("Main.cs",
      "\t\tApplication.targetFrameRate = 30;",
      "\t\tApplication.targetFrameRate = 30;\n\t\tSaveManager.RequestPersistentStorage();",
      "request persistent storage at startup")

# 7. Wide-screen canvas: scale by height, not a width-leaning blend, so the whole
#    720x1280 design fits. See the note at the top of this script.
patch("Main.cs",
      "\t\t\tcomponent.matchWidthOrHeight = 0.6f;",
      "\t\t\tcomponent.matchWidthOrHeight = 1f;",
      "wide screens scale by height (was 0.6, clipped 37% at 16:9)")

# 8. Cloud save. dojo.whipple.ninja/armory/ and the installed PWA at
#    armory-app.whipple.ninja/armory/ are different ORIGINS, so IndexedDB gives
#    them different saves -- but one Cloudflare Access identity signs into both.
#    Two rows on the settings page upload/download GameSave.bin to a per-user slot
#    on the gateway (gateway/cloud_saves.py).
#
#    All of the logic lives in OUR files (DojoCloudSave.cs +
#    SettingsPopupViewCloud.cs, copied in above). Uken's SettingsPopupView only
#    gains the word `partial` and three calls, so nothing decompiled has to be
#    vendored into this repo. Nothing here is WebGL-only at compile time: on
#    Android Application.absoluteURL is empty, the probe reports Absent, and the
#    rows never appear.
patch("SettingsPopupView.cs",
      "public class SettingsPopupView : MonoBehaviour",
      "public partial class SettingsPopupView : MonoBehaviour",
      "SettingsPopupView: partial, so the cloud-save half can live in our own file")

patch("SettingsPopupView.cs",
      "\t\tresetProgressSection = CreateToggle(\"ResetProgressToggleSection\", \"Reset Progress\", "
      "ResetProgress, 3, RESET_PROGRESS_LABELS[resetGameTaps]);\n\t\tShowToggles();",
      "\t\tresetProgressSection = CreateToggle(\"ResetProgressToggleSection\", \"Reset Progress\", "
      "ResetProgress, 3, RESET_PROGRESS_LABELS[resetGameTaps]);\n"
      "\t\tInitializeCloudSaveRows();\n"
      "\t\tShowToggles();",
      "SettingsPopupView: build the two cloud-save rows")

# The dark-mode pass recolors only what it is explicitly told to; a row it never
# touches keeps its light-mode text against a black background.
patch("SettingsPopupView.cs",
      "\t\tdarkModeToggleSection.buttonView.SetButtonBGColor(buttonBgColor);\n"
      "\t\tdarkModeToggleSection.buttonView.SetButtonTextColor(buttonTextColor);",
      "\t\tdarkModeToggleSection.buttonView.SetButtonBGColor(buttonBgColor);\n"
      "\t\tdarkModeToggleSection.buttonView.SetButtonTextColor(buttonTextColor);\n"
      "\t\tSetCloudSaveColors(textColor, buttonBgColor, buttonTextColor);",
      "SettingsPopupView: theme the cloud-save rows too")

# Leaving the popup disarms a primed overwrite, exactly as it resets the RESET taps.
patch("SettingsPopupView.cs",
      "\tprivate void OnDisable()\n\t{\n\t\tShowToggles();\n\t\tResetProgressTaps();\n\t}",
      "\tprivate void OnDisable()\n\t{\n\t\tShowToggles();\n\t\tResetProgressTaps();\n\t\tResetCloudConfirms();\n\t}",
      "SettingsPopupView: disarm cloud-save confirms on close")

# A cloud download replaces GameSave.bin on disk and then reloads the page. The
# autosave timer must not write the old in-memory state over it in between.
#
# Anchored AFTER backupFileName, not before saveDirectory: patch 5's idempotency
# check looks for a contiguous run ending in `private const string saveDirectory`,
# and inserting above that line would split it, so re-running this script would
# report 5 as PATTERN NOT FOUND. Patches must never break an earlier patch's
# already-applied test.
patch("SaveManager.cs",
      "\tprivate const string backupFileName = \"BackupGameSave.bin\";",
      "\tprivate const string backupFileName = \"BackupGameSave.bin\";\n\n"
      "\t// Set while a cloud save is being written over the local one; the page reload\n"
      "\t// that follows is what actually loads it. See DojoCloudSave.DownloadRoutine.\n"
      "\tpublic static bool SuspendWrites;",
      "SaveManager: SuspendWrites flag")

patch("SaveManager.cs",
      "\tpublic static bool SaveToDisk(MainSaveState saveState)\n\t{\n"
      "\t\tBinaryFormatter binaryFormatter = new BinaryFormatter();",
      "\tpublic static bool SaveToDisk(MainSaveState saveState)\n\t{\n"
      "\t\tif (SuspendWrites)\n\t\t{\n\t\t\treturn false;\n\t\t}\n"
      "\t\tBinaryFormatter binaryFormatter = new BinaryFormatter();",
      "SaveManager: honour SuspendWrites (cloud download in progress)")

# 9. Save when the tab goes away. The autosave timer only fires every
#    SAVE_GAME_INTERVAL (60s), so closing or refreshing the tab discarded up to a
#    minute of progress -- and Unity's OnApplicationQuit never fires on a browser
#    tab close, which is why the original had nothing to fall back on. The page
#    listeners live in DojoSave.jslib; this just creates the object they address
#    and installs them once, at startup.
patch("Main.cs",
      "\t\tSaveManager.RequestPersistentStorage();",
      "\t\tSaveManager.RequestPersistentStorage();\n\t\tDojoCloudSave.EnsureInstalled();",
      "install save-on-hide (tab close / refresh / background)")

# 9b. Install remote debug logging. Appended AFTER patch 9's
#     DojoCloudSave.EnsureInstalled() line -- deliberately not before it: inserting
#     between patch 9's anchor and its inserted text would split patch 9's `new`
#     string, so patch 9 would no longer see itself as applied and would re-fire on
#     every in-place re-run (see "Things that look fine and aren't" in CLAUDE.md).
#     Appending after leaves patch 9's replacement intact, so both stay idempotent.
#     Still in Awake, one line later -- early enough to catch startup errors.
patch("Main.cs",
      "\t\tDojoCloudSave.EnsureInstalled();",
      "\t\tDojoCloudSave.EnsureInstalled();\n\t\tDojoRemoteLog.EnsureInstalled();",
      "install remote debug logging (right after cloud save, still in Awake)")

# 11. Washed-out screen on a new file (KNOWN_ISSUES "washed-out screen").
#     NavMenuView.Update() drives the full-screen page-transition overlay's
#     alpha over 0.4s. Main's startup coroutine hides the nav menu (until the
#     9-heat unlock) ~10 frames in -- Update() stops, and the overlay strands
#     at a partial alpha over everything. Slow 2017-phone init frames let the
#     fade finish in time; a fast browser doesn't. StartBattle() has the same
#     window. Clear the in-flight transition whenever the menu is disabled.
patch("NavMenuView.cs",
      "\tprivate void OnEnable()\n\t{\n\t\tTriggerFadeAnimation();\n\t}",
      "\tprivate void OnEnable()\n\t{\n\t\tTriggerFadeAnimation();\n\t}\n\n"
      "\tprivate void OnDisable()\n\t{\n"
      "\t\t// Update() stops with this object; never strand the overlay mid-fade.\n"
      "\t\tif (pageTransitionTimer != null)\n\t\t{\n"
      "\t\t\tpageTransitionTimer = null;\n"
      "\t\t\tglobalFadeLayer.gameObject.SetActive(false);\n"
      "\t\t}\n\t}",
      "NavMenuView: drop a frozen page transition on disable (washed-out new file)")

# 10. Record WHEN each save was written, in a sidecar next to it. The file's own
#     mtime can't carry this: File.SetLastWriteTimeUtc is silently a no-op on
#     Emscripten's filesystem, so a save restored from the cloud would keep the
#     mtime "now" and forever look newer than the copy it was cloned from.
#
#     Inserted BEFORE File.Copy on purpose -- patch 5's second half tests for a
#     contiguous run starting at that line, and splitting it would make this script
#     non-idempotent.
#
#     Guarded on StampSave's mere presence rather than patch()'s exact-text test:
#     patch 12b below rewrites this whole region (sidecar serialize), so on a
#     re-run against an already-patched tree the exact inserted text no longer
#     exists and patch() would wrongly report PATTERN NOT FOUND and abort.
if "DojoCloudSave.StampSave();" in (src / "SaveManager.cs").read_text():
    print("  SaveManager.cs: already patched (stamp each save with its write time)")
else:
    patch("SaveManager.cs",
          "\t\t\t\tbinaryFormatter.Serialize(serializationStream, saveState);\n\t\t\t}\n"
          "\t\t\tFile.Copy(text + \"GameSave.bin\"",
          "\t\t\t\tbinaryFormatter.Serialize(serializationStream, saveState);\n\t\t\t}\n"
          "\t\t\tDojoCloudSave.StampSave();\n"
          "\t\t\tFile.Copy(text + \"GameSave.bin\"",
          "SaveManager: stamp each save with its write time")

# 12. The combat freeze after the first boss (KNOWN_ISSUES top section).
#     BinaryFormatter cannot serialize ANY ItemWithQuantity on IL2CPP: its
#     itemData field is typed JobData, which is [Serializable] but derives from
#     ScriptableObject (which is not), and Unity 6's corlib eagerly validates a
#     serializable member type's full hierarchy even when the value is null. So
#     every battle result containing a drop made the whole save graph
#     unserializable; the escaped exception truncated GameSave.bin and, via
#     AttemptSave's unreset timer, killed every subsequent FixedUpdate below it
#     (all combat UI). Three layers, root cause first:
#
#     12a. Make ItemWithQuantity ISerializable. The corlib validates EVERY
#          mapped field's type when it builds a [Serializable] class's member
#          map -- dropping [Serializable] from JobData was tried first and only
#          changed which type name the exception carried. ISerializable bypasses
#          the field map entirely: write item+quantity only, read tolerantly so
#          streams from the original Android build (whose ItemWithQuantity
#          records DO carry an itemData member) still load.
patch("ItemWithQuantity.cs",
      "using System;\n\n"
      "[Serializable]\n"
      "public class ItemWithQuantity\n"
      "{\n"
      "\tpublic ResourceType item;\n\n"
      "\tpublic JobData itemData;\n\n"
      "\tpublic float quantity;\n\n"
      "\tpublic ItemWithQuantity(ResourceType item, float quantity)\n"
      "\t{\n"
      "\t\tthis.item = item;\n"
      "\t\tthis.quantity = quantity;\n"
      "\t}\n"
      "}",
      "using System;\n"
      "using System.Runtime.Serialization;\n\n"
      "[Serializable]\n"
      "public class ItemWithQuantity : ISerializable\n"
      "{\n"
      "\tpublic ResourceType item;\n\n"
      "\tpublic JobData itemData;\n\n"
      "\tpublic float quantity;\n\n"
      "\tpublic ItemWithQuantity(ResourceType item, float quantity)\n"
      "\t{\n"
      "\t\tthis.item = item;\n"
      "\t\tthis.quantity = quantity;\n"
      "\t}\n\n"
      "\t// dojo port: BinaryFormatter's corlib here eagerly validates every mapped\n"
      "\t// field's TYPE; itemData's type (JobData : ScriptableObject) can never pass,\n"
      "\t// so any instance in the save graph (battle drops) killed the whole save --\n"
      "\t// the 'frozen Crater Wall after the boss' bug. ISerializable bypasses the\n"
      "\t// field map: persist item+quantity only (itemData is a runtime asset cache),\n"
      "\t// and read tolerantly so original-Android streams still load.\n"
      "\tprotected ItemWithQuantity(SerializationInfo info, StreamingContext context)\n"
      "\t{\n"
      "\t\tforeach (SerializationEntry entry in info)\n"
      "\t\t{\n"
      "\t\t\tif (entry.Name == \"item\")\n"
      "\t\t\t{\n"
      "\t\t\t\titem = (ResourceType)Convert.ToInt32(entry.Value);\n"
      "\t\t\t}\n"
      "\t\t\telse if (entry.Name == \"quantity\")\n"
      "\t\t\t{\n"
      "\t\t\t\tquantity = Convert.ToSingle(entry.Value);\n"
      "\t\t\t}\n"
      "\t\t}\n"
      "\t}\n\n"
      "\tpublic void GetObjectData(SerializationInfo info, StreamingContext context)\n"
      "\t{\n"
      "\t\tinfo.AddValue(\"item\", (int)item);\n"
      "\t\tinfo.AddValue(\"quantity\", quantity);\n"
      "\t}\n"
      "}",
      "ItemWithQuantity: ISerializable (combat-freeze root cause)")

#     12b. A failed serialize must never truncate the good save again, and no
#          save failure may escape (the original catches IOException only).
patch("SaveManager.cs",
      "\t\ttry\n\t\t{\n"
      "\t\t\tusing (Stream serializationStream = File.Open(text + \"GameSave.bin\", FileMode.Create))\n"
      "\t\t\t{\n"
      "\t\t\t\tbinaryFormatter.Serialize(serializationStream, saveState);\n"
      "\t\t\t}\n"
      "\t\t\tDojoCloudSave.StampSave();\n",
      "\t\ttry\n\t\t{\n"
      "\t\t\t// Serialize to a sidecar first: FileMode.Create truncates before the\n"
      "\t\t\t// first byte, so a mid-serialize throw used to destroy the good save.\n"
      "\t\t\tusing (Stream serializationStream = File.Open(text + \"GameSave.bin.tmp\", FileMode.Create))\n"
      "\t\t\t{\n"
      "\t\t\t\tbinaryFormatter.Serialize(serializationStream, saveState);\n"
      "\t\t\t}\n"
      "\t\t\tFile.Copy(text + \"GameSave.bin.tmp\", text + \"GameSave.bin\", true);\n"
      "\t\t\tFile.Delete(text + \"GameSave.bin.tmp\");\n"
      "\t\t\tDojoCloudSave.StampSave();\n",
      "SaveManager: serialize via sidecar, never truncate the live save")

patch("SaveManager.cs",
      "\t\tcatch (IOException message)\n\t\t{\n"
      "\t\t\tDebug.Log(message);\n"
      "\t\t\tDebug.Log(\"GameSave.bin could not be saved!\");\n",
      "\t\tcatch (Exception message)\n\t\t{\n"
      "\t\t\tDebug.Log(message);\n"
      "\t\t\tDebug.Log(\"GameSave.bin could not be saved!\");\n",
      "SaveManager: catch Exception, not just IOException (SerializationException escaped)")

#     12c. AttemptSave runs mid-FixedUpdate; a throwing save that skipped the
#          timer reset re-threw every FixedUpdate forever (the actual freeze).
patch("Main.cs",
      "\t\tif (saveGameTimer >= SAVE_GAME_INTERVAL)\n\t\t{\n"
      "\t\t\tSaveState();\n"
      "\t\t\tsaveGameTimer = 0f;\n\t\t}",
      "\t\tif (saveGameTimer >= SAVE_GAME_INTERVAL)\n\t\t{\n"
      "\t\t\t// Reset BEFORE saving: this runs mid-FixedUpdate, and a throwing save\n"
      "\t\t\t// that skipped the reset would re-throw every FixedUpdate forever.\n"
      "\t\t\tsaveGameTimer = 0f;\n"
      "\t\t\tSaveState();\n\t\t}",
      "Main: reset the autosave timer before saving (freeze death-loop guard)")

# 13. Combat hotkeys. QWE/ASD map to the six loadout slots -- the grid the game
#     itself fixes at 3 per row x 2 rows, indices stable even across empty
#     slots. All logic lives in OUR BattleSkillsHotkeys.cs (copied in above);
#     the decompiled class gains only the word `partial`, same contract as
#     SettingsPopupView. Neither this class nor its base defines Update(), so
#     the partial adding one collides with nothing.
patch("BattlePlayerSkillsView.cs",
      "public class BattlePlayerSkillsView : BattleSkillsCollectionView<BattleSkillButton, BattleSkill>",
      "public partial class BattlePlayerSkillsView : BattleSkillsCollectionView<BattleSkillButton, BattleSkill>",
      "BattlePlayerSkillsView: partial, so the combat-hotkeys half can live in our own file")

# 14. Widescreen upgrades row. UpgradeOptionsView pages a hardcoded 3-wide
#     window with arrows; on a wide canvas the row easily fits every upgrade a
#     job has (max 5 in JobData). Swap the three 3s for VisibleSlots (defined
#     in our UpgradeOptionsWide.cs, copied in above): the window size, the
#     scroll-position count, and the spacing divisor. When all fit,
#     scrollPositions computes to 0 and the existing Update() arrow logic
#     hides both arrows by itself. At phone width VisibleSlots is 3, so
#     nothing changes there.
patch("UpgradeOptionsView.cs",
      "public class UpgradeOptionsView : MonoBehaviour",
      "public partial class UpgradeOptionsView : MonoBehaviour",
      "UpgradeOptionsView: partial, so VisibleSlots can live in our own file")

patch("UpgradeOptionsView.cs",
      "\t\tscrollPositions = Math.Max(job.GetTotalJobUpgrades() - 3, 0);",
      "\t\tscrollPositions = Math.Max(job.GetTotalJobUpgrades() - VisibleSlots, 0);",
      "UpgradeOptionsView: scroll positions from the computed window")

patch("UpgradeOptionsView.cs",
      "\t\t\tif (i >= currentScrollPosition && i < currentScrollPosition + 3)",
      "\t\t\tif (i >= currentScrollPosition && i < currentScrollPosition + VisibleSlots)",
      "UpgradeOptionsView: visibility window from the computed size")

patch("UpgradeOptionsView.cs",
      "\t\tfloat num = (width - width2 * 3f) / 3f;",
      "\t\tfloat slots = (float)VisibleSlots;\n"
      "\t\tfloat num = (width - width2 * slots) / slots;",
      "UpgradeOptionsView: spacing spreads over the computed window")

# RepositionUpgrades runs 0.1s after Initialize, when the rect width is finally
# valid -- so it must refresh what Initialize computed against a possibly-zero
# width, and re-apply the visibility window with the final slot count.
patch("UpgradeOptionsView.cs",
      "\t\t\trectTransform2.anchoredPosition = new Vector2(num2 + (rectTransform2.rect.width + num) * (float)i, rectTransform2.anchoredPosition.y);\n"
      "\t\t}\n"
      "\t}",
      "\t\t\trectTransform2.anchoredPosition = new Vector2(num2 + (rectTransform2.rect.width + num) * (float)i, rectTransform2.anchoredPosition.y);\n"
      "\t\t}\n"
      "\t\tscrollPositions = Math.Max(job.GetTotalJobUpgrades() - VisibleSlots, 0);\n"
      "\t\tHideAllHiddenUpgrades();\n"
      "\t}",
      "UpgradeOptionsView: refresh window + arrows once the width is real")

# 15. The stat columns above the upgrades row use the same spread-to-fill
#     formula, which is an intentional alignment (both formulas center item i
#     in slot i of an n-slot grid; pitch = width/n regardless of item width).
#     Patch 14 moved the buttons to a computed n, so the stats must follow or
#     the columns drift off the buttons on wide screens. StatSlots (our
#     StatsViewWide.cs) reads the sibling upgrade view's VisibleSlots.
patch("StatsView.cs",
      "public class StatsView : MonoBehaviour",
      "public partial class StatsView : MonoBehaviour",
      "StatsView: partial, so StatSlots can live in our own file")

patch("StatsView.cs",
      "\t\tstatColumnOffset = (width2 - width * 3f) / 3f;",
      "\t\tfloat slots = (float)StatSlots;\n"
      "\t\tstatColumnOffset = (width2 - width * slots) / slots;",
      "StatsView: columns align with the upgrade buttons' slot grid")

# 16. Settings on a brand-new file. Installed right before startupComplete:
#     after settingsButton.Initialize (the click action must be wired) and
#     after the save's unlocks were replayed (navMenu.activeSelf is the
#     "already past the unlock?" test). All logic in EarlySettingsButton.cs.
patch("Main.cs",
      "\t\tstartupComplete = true;",
      "\t\tDojoEarlySettings.Install(this);\n\t\tstartupComplete = true;",
      "Main: park the settings button on screen until the nav menu unlocks")

# 16b. ResearchController OWNS the settings button's active state: it syncs
#      SetActive(research page visible) at init AND on every view refresh.
#      Pre-nav that page is always hidden, so the sync forces a parked button
#      straight back off (found live: the parked button never showed). Both
#      sync sites must honor the parked flag. The line appears twice with
#      identical text, so this replaces every occurrence, not just the first.
p = src / "ResearchController.cs"
t = p.read_text()
old_line = "\t\tsettingsButtonView.gameObject.SetActive(base.gameObject.activeInHierarchy);"
new_line = "\t\tsettingsButtonView.gameObject.SetActive(base.gameObject.activeInHierarchy || DojoEarlySettings.Parked);"
if new_line in t:
    print("  ResearchController.cs: already patched (parked settings button survives the sync)")
elif old_line not in t:
    print("  ResearchController.cs: PATTERN NOT FOUND -- parked settings button", file=sys.stderr)
    sys.exit(1)
else:
    n = t.count(old_line)
    p.write_text(t.replace(old_line, new_line))
    print(f"  ResearchController.cs: parked settings button survives the visibility sync ({n} sites)")

# 17. Boost-zone indicator on wide layouts (Reddit report 2026-08-17, root
#     cause probe-measured 2026-08-26). BoostIndicatorView positions the drawn
#     QTE zone with FIXED pixel constants hand-tuned for the portrait bar
#     (~(minPosX+maxPosX) px wide). The bar itself stretches with the layout,
#     so on the desktop 960x600 canvas the zone draws at 13-17% of the bar
#     while the logical press window sits at its true spot (e.g. 50-60%) --
#     every press aimed at the drawn zone misses AND burns the one attempt
#     per cycle. Portrait (the only form factor Android ever had) measured
#     aligned. Scaling the whole mapping by actual/design bar width is
#     pixel-identical at k=1 (portrait unchanged) and corrects the stretch.
replace_body(src / "BoostIndicatorView.cs",
             "public void Initialize(float boostStart, float boostWidth)",
             """{
\t\tthis.boostStart = boostStart;
\t\tthis.boostWidth = boostWidth;
\t\t// The px constants are tuned for the portrait-width bar; the bar
\t\t// stretches on wide layouts. Scale the mapping with the real width so
\t\t// the drawn zone tracks the logical window (k == 1 on portrait).
\t\tfloat k = 1f;
\t\tRectTransform rectTransform = boostTransform.parent as RectTransform;
\t\tfloat designWidth = minPosX + maxPosX;
\t\tif (rectTransform != null && designWidth > 1f)
\t\t{
\t\t\tk = rectTransform.rect.width / designWidth;
\t\t}
\t\tfloat num = Mathf.Lerp(minPosX * k, maxPosX * k, boostStart);
\t\tfloat num2 = Mathf.Lerp(minWidth * k, maxWidth * k, boostWidth);
\t\tfloat x = Mathf.Min(maxWidth * k - num, minWidth * k + num2);
\t\tboostTransform.anchoredPosition = new Vector2(num, boostTransform.anchoredPosition.y);
\t\tboostTransform.sizeDelta = new Vector2(x, boostTransform.sizeDelta.y);
\t}""",
             "boost zone scales with the stretched bar (wide layouts)")

PY

echo "patch complete"
