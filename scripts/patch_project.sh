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

# 8. Start-of-combat transition rendered as a plain black screen. StartTransition()
#    activates `overlay` but never resets its alpha, and the scene serializes it as
#    (0,0,0,1) -- opaque black over the whole VS/countdown sequence. The Animators
#    do run (their animation events fire the countdown chimes), so only an Animator
#    curve could have made it transparent, and none does after the export.
#
#    The code's own intent settles it: FadeOutOverlay() explicitly sets
#    overlay.color = Color.black BEFORE fading out, which is only meaningful if the
#    overlay was transparent during the transition. So start it transparent.
#    raycastTarget stays true, so tap-to-skip still works.
patch("BattleTransitionOverlayView.cs",
      "\t\tbackground.color = new Color(0f, 0f, 0f, 0f);",
      "\t\tbackground.color = new Color(0f, 0f, 0f, 0f);\n"
      "\t\toverlay.color = new Color(0f, 0f, 0f, 0f);",
      "start-of-combat overlay begins transparent (was opaque black)")
PY

echo "patch complete"
