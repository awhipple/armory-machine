using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

// Cloud save for the dojo. Uploads / downloads GameSave.bin to a per-user slot
// so one player's progress follows them between `dojo.whipple.ninja/armory/` and
// the installed PWA at `armory-app.whipple.ninja/armory/` -- two ORIGINS, and so
// two separate IndexedDB stores, but one Cloudflare Access identity behind them.
//
// Three properties this file exists to guarantee:
//
// 1. NO DOJO ADDRESS IS EVER BAKED IN. The endpoint is derived at runtime from
//    Application.absoluteURL, so the same build can be published anywhere (e.g.
//    GitHub Pages) without disclosing where the dojo lives. The gateway keeps the
//    app's base path on the installable subdomain too, so `<dir>/cloud` resolves
//    correctly from BOTH origins with no host check.
//
// 2. IT NO-OPS OFF THE DOJO. `Probe()` treats a 404 or any non-JSON answer as
//    "no dojo here" and reports Absent; the settings rows then hide themselves
//    entirely. This also covers Android, where absoluteURL is empty.
//
// 3. A DEAD ACCESS SESSION IS NOT MISTAKEN FOR "NO DOJO". An expired Cloudflare
//    Access session answers our XHR with a cross-origin redirect to its login
//    page, which the browser refuses to let us read -- surfacing as a transport
//    failure with responseCode 0, NOT a 404. That reports Unreachable and asks
//    the player to reload, rather than silently hiding the feature on the very
//    host where it is supposed to work.
//
// Timestamps are "when the game wrote this save", never "when it was uploaded",
// so the two sides can be compared to catch an overwrite of newer data. The
// server takes ours via X-Save-Mtime; after a download we stamp the local file
// with the cloud's time so the two rows agree instead of the fresh copy looking
// newer than the thing it was copied from.
public class DojoCloudSave : MonoBehaviour
{
	public enum State
	{
		Probing,      // asking
		Absent,       // no dojo behind this origin -- hide the UI
		Unreachable,  // dojo, but we can't talk to it (usually: signed out)
		Ready,        // usable; cloudExists/cloudSavedAt are meaningful
		Busy          // an upload/download is in flight
	}

	private const string STORE_MARKER = "dojo-cloud-save";
	private const int TIMEOUT_SECONDS = 30;

	// Mirrors cloud_saves.py's response document. JsonUtility needs a flat class.
	[Serializable]
	private class CloudMeta
	{
		public string store;
		public int version;
		public bool exists;
		public long savedAt;
		public long size;
	}

	private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private static DojoCloudSave instance;

	public State state = State.Probing;
	public bool cloudExists;
	public long cloudSavedAt;
	public string message = "";

	public static DojoCloudSave Instance
	{
		get
		{
			if (instance == null)
			{
				GameObject gameObject = new GameObject("DojoCloudSave");
				UnityEngine.Object.DontDestroyOnLoad(gameObject);
				instance = gameObject.AddComponent<DojoCloudSave>();
			}
			return instance;
		}
	}

#if UNITY_WEBGL && !UNITY_EDITOR
	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoReloadAfterSync();

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoInstallUnloadSave();

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoInstallFileSave(string savePath, string stampPath);

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoExportSaveFile(string savePath, string fileName);

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoImportSaveFile();

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoInstallDebugKey();

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern void DojoInstallFocusHooks();
#else
	private static void DojoReloadAfterSync()
	{
	}

	private static void DojoInstallUnloadSave()
	{
	}

	private static void DojoInstallFileSave(string savePath, string stampPath)
	{
	}

	private static void DojoExportSaveFile(string savePath, string fileName)
	{
	}

	private static void DojoImportSaveFile()
	{
	}

	private static void DojoInstallDebugKey()
	{
	}

	private static void DojoInstallFocusHooks()
	{
	}
#endif

	// --- save on tab close / refresh / background ---------------------------
	//
	// Called once from Main.Awake. Creates the GameObject that the page's unload
	// listeners SendMessage into, then installs them. Nothing here is cloud
	// related -- it lives in this file only because this is the object the page
	// already knows how to address by name.

	private static bool unloadHookInstalled;

	public static void EnsureInstalled()
	{
		// Reading Instance creates the GameObject the listeners address by name.
		if (Instance != null && !unloadHookInstalled)
		{
			unloadHookInstalled = true;
			DojoInstallUnloadSave();
			// Defines window.__dojoApplySaveImport with the FS paths baked in, so
			// both the file picker and the headless test can restore a save file.
			DojoInstallFileSave(SavePath, StampPath);
			ParseDebugSpeed();
			DojoInstallDebugKey();
			DojoInstallFocusHooks();
		}
	}

	// --- focus/visibility (PUBLIC: background-tab audio + offline credit) -----
	//
	// Both invoked from DojoSave.jslib's focus hooks. See the comment there for
	// why a browser needs these at all (no visibility callback in this build,
	// runInBackground=1).

	// The mute has an opt-OUT: "Background Audio" on the settings page (web
	// only, off by default). One player asked for pinned-tab silence
	// (2026-07-16, the mute); another asked for the opposite -- the machinery
	// droning from a background tab as lo-fi ambience (2026-08-07). Conflicting
	// requests, so it's a per-player pref, and the mute stays the default.
	// What "on" actually delivers: a hidden tab's main loop is frozen, but
	// WebAudio keeps playing, so already-running loops (the job hum) carry on;
	// a visible-but-unfocused window simulates normally and sounds fully.

	private const string BG_AUDIO_PREF = "DojoBackgroundAudio";

	public static bool BackgroundAudioEnabled
	{
		get { return PlayerPrefs.GetInt(BG_AUDIO_PREF, 0) != 0; }
	}

	/// Instance + int so the settings row and the headless test share one entry
	/// point (SendMessage'able, the UploadNow/DownloadNow contract).
	public void SetBackgroundAudio(int enabled)
	{
		PlayerPrefs.SetInt(BG_AUDIO_PREF, (enabled != 0) ? 1 : 0);
		PlayerPrefs.Save();
		if (enabled != 0)
		{
			AudioListener.volume = 1f;   // lift a background-mute already in effect
		}
		Debug.Log("[dojo] background audio " + ((enabled != 0) ? "on" : "off"));
	}

	// One "kept" line per background stint, not one per event -- a single tab
	// switch fires both blur and visibilitychange, and remote logging ships
	// every line.
	private static bool bgAudioKeptLogged;

	/// Mute while the tab is hidden or the window unfocused. Deliberately NOT
	/// the game's own mute (Main.audioMuted, a per-play check the player owns
	/// via settings) -- AudioListener.volume is a separate channel nothing else
	/// in this game touches, so the two never clobber each other.
	public void SetAudioFocus(int focused)
	{
		if (focused == 0 && BackgroundAudioEnabled)
		{
			if (!bgAudioKeptLogged)
			{
				bgAudioKeptLogged = true;
				Debug.Log("[dojo] audio kept (background audio on)");
			}
			return;
		}
		bgAudioKeptLogged = false;
		float target = (focused != 0) ? 1f : 0f;
		if (AudioListener.volume != target)
		{
			AudioListener.volume = target;
			Debug.Log((focused != 0) ? "[dojo] audio unmuted (tab focused)"
				: "[dojo] audio muted (tab backgrounded)");
		}
	}

	/// The tab just came back from hidden, where the main loop was frozen and
	/// no time passed for the game. SaveOnHide stamped Main.pausedDateTime at
	/// the moment of hiding, so driving the game's own OnApplicationPause(false)
	/// -- the Android background-return path -- credits exactly the hidden gap
	/// through UpdateJobsForPausedTime (real Job.DoJob steps: caps, prestige and
	/// boost multipliers all honored). Its startupComplete/jobs guards make this
	/// a no-op during boot.
	public void CreditHiddenTime()
	{
		if (SaveManager.SuspendWrites)
		{
			return;   // an import/download is mid-flight; a reload is imminent
		}
		Main main = UnityEngine.Object.FindAnyObjectByType<Main>();
		if (main == null)
		{
			return;
		}
		double hiddenSeconds = (DateTime.Now - main.pausedDateTime).TotalSeconds;
		main.gameObject.SendMessage("OnApplicationPause", false, SendMessageOptions.DontRequireReceiver);
		Debug.Log("[dojo] tab return: crediting ~" + hiddenSeconds.ToString("F0")
			+ "s spent hidden via the pause path");
	}

	// --- debug speed (DOJO ONLY) ---------------------------------------------
	//
	// For chasing bugs players report: open the game with ?speed=N (1..1000) and
	// every time-based mechanic runs N times faster. It drives the game's OWN
	// knob -- Main.runtimeSpeedModifier, the same thing Uken's SetGlobalSpeed
	// debug command set -- so the sim's cap-throttling (CanAutomateJob scales any
	// step that would overshoot a resource cap) behaves exactly as designed and
	// numbers cannot climb past their caps. The worker bar is a job like any
	// other, so it speeds up with the rest.
	//
	// The gate is the cloud probe: the speed applies only once state == Ready,
	// which only ever happens on the dojo. On GitHub Pages the probe reports
	// Absent and the parameter is refused -- this must never work publicly.

	private const float DEBUG_SPEED_MAX = 1000f;

	private static float debugSpeed;   // 0 = off

	private Main debugSpeedTarget;

	/// Parse ?speed=N from the page URL. Called once from EnsureInstalled.
	private static void ParseDebugSpeed()
	{
		string url = Application.absoluteURL;
		if (string.IsNullOrEmpty(url))
		{
			return;
		}
		int q = url.IndexOf('?');
		if (q < 0)
		{
			return;
		}
		string[] parts = url.Substring(q + 1).Split(new char[2] { '&', '#' });
		for (int i = 0; i < parts.Length; i++)
		{
			if (parts[i].StartsWith("speed=") && float.TryParse(parts[i].Substring(6), out float s))
			{
				SetSpeedInternal(s, "url");
			}
			if (parts[i] == "qteboost")
			{
				qteBoostRequested = true;
			}
		}
	}

	/// SendMessage("DojoCloudSave", "SetSpeed", n) -- devtools / test entry point.
	public void SetSpeed(float speed)
	{
		SetSpeedInternal(speed, "SendMessage");
	}

	public static bool DebugSpeedOn => debugSpeed > 0f;

	public static float DebugSpeedValue => debugSpeed;

	/// The interactive entry point: the page's backtick key (DojoFileSave.jslib
	/// SendMessages here; was D until D became combat hotkey slot 6). Toggles
	/// x100 on/off. A "secret developer option" by Aaron's choice -- no settings
	/// row, keyboard only, so in practice it's a desktop-dojo tool (?speed=
	/// still works anywhere a URL bar exists).
	public void ToggleDebugSpeed()
	{
		if (state != State.Ready)
		{
			if (!debugSpeedRefusalLogged)
			{
				debugSpeedRefusalLogged = true;
				Debug.Log("[dojo] debug speed refused (no dojo behind this origin)");
			}
			return;
		}
		if (debugSpeed > 0f)
		{
			debugSpeed = 0f;
			// Update() only asserts while active; the off-switch must restore.
			if (debugSpeedTarget != null)
			{
				debugSpeedTarget.runtimeSpeedModifier = 1f;
			}
			Debug.Log("[dojo] debug speed OFF");
		}
		else
		{
			SetSpeedInternal(100f, "toggle");
		}
	}

	private static void SetSpeedInternal(float speed, string via)
	{
		debugSpeed = Mathf.Clamp(speed, 1f, DEBUG_SPEED_MAX);
		if (speed <= 1f)
		{
			debugSpeed = 0f;   // speed=1/0 turns it off
		}
		Debug.Log("[dojo] debug speed requested x" + debugSpeed + " (" + via
			+ "); applies only if the dojo answers the probe");
	}

	/// Keep the modifier asserted while active: Main is recreated by scene
	/// reloads (Reset Progress) with the default modifier, so a one-shot set
	/// would silently wear off. Refusal off the dojo is logged once so the
	/// public build's behavior is observable in tests.
	private static bool debugSpeedRefusalLogged;

	// ---- ?qteboost: dojo-only QTE tester (player-report verification) -------
	//
	// The boost QTE only exists on late-game Ammo jobs, so verifying a QTE fix
	// needs either progression or this: open the game with ?qteboost and the
	// FIRST visible job (Heat on a fresh file) gets a Fixed/Speed boost window
	// at 50-60% of its cycle. Same dojo gate as debug speed: applies only once
	// the cloud probe says Ready, refused with a log line on the public copy.
	// It mutates the CURRENT file (boost data on that job, small resource
	// grant) -- a tester's tool for throwaway files, not a player feature.

	private static bool qteBoostRequested;

	private static bool qteBoostDone;

	private static bool qteBoostRefusalLogged;

	private void TryFabricateQteDemo()
	{
		JobPanelView[] panels = UnityEngine.Object.FindObjectsOfType<JobPanelView>();
		JobPanelView target = null;
		for (int i = 0; i < panels.Length; i++)
		{
			if (panels[i].job != null && panels[i].gameObject.activeInHierarchy && panels[i].jobButton != null)
			{
				target = panels[i];
				break;
			}
		}
		if (target == null)
		{
			return; // UI not up yet; retry next frame
		}
		Main main = UnityEngine.Object.FindAnyObjectByType<Main>();
		if (main == null || main.resourceCollection == null)
		{
			return;
		}
		Job job = target.job;
		job.boostData.type = JobBoostType.Fixed;
		job.boostData.rewardType = JobBoostRewardType.Speed;
		job.boostData.boostPosition = 0.5f;
		job.boostData.boostWidth = 0.1f;
		job.boostData.boostEffect = 0.5f;
		job.boostUnlocked = true;
		try
		{
			foreach (JobRequirement req in job.requirements)
			{
				main.resourceCollection.UpdateResourceQuantity(req.Resource, req.Quantity * 5f + 10f, trackTotal: false);
			}
			float cap = main.resourceCollection.GetResourceCap(job.reward.Resource);
			if (main.resourceCollection[job.reward.Resource] >= cap - 1f)
			{
				main.resourceCollection.UpdateResourceCap(job.reward.Resource, 1000f);
			}
		}
		catch (Exception e)
		{
			Debug.Log("[dojo] qte demo: resource top-up skipped (" + e.GetType().Name + ")");
		}
		qteBoostDone = true;
		Debug.Log("[dojo] qte demo: boost window on '" + job.Name + "' at 50-60% (dojo only)");
	}

	private void Update()
	{
		if (qteBoostRequested && !qteBoostDone)
		{
			if (state == State.Ready)
			{
				TryFabricateQteDemo();
			}
			else if (state == State.Absent && !qteBoostRefusalLogged)
			{
				qteBoostRefusalLogged = true;
				Debug.Log("[dojo] qte demo refused (no dojo behind this origin)");
			}
		}
		if (debugSpeed <= 0f)
		{
			return;
		}
		if (state != State.Ready)
		{
			if (state == State.Absent && !debugSpeedRefusalLogged)
			{
				debugSpeedRefusalLogged = true;
				Debug.Log("[dojo] debug speed refused (no dojo behind this origin)");
			}
			return;
		}
		if (debugSpeedTarget == null)
		{
			debugSpeedTarget = UnityEngine.Object.FindAnyObjectByType<Main>();
			if (debugSpeedTarget == null)
			{
				return;
			}
		}
		if (debugSpeedTarget.runtimeSpeedModifier != debugSpeed)
		{
			debugSpeedTarget.runtimeSpeedModifier = debugSpeed;
			Debug.Log("[dojo] debug speed x" + debugSpeed + " ACTIVE (dojo only)");
		}
	}

	/// Route a note from the page's JS layer through Debug.Log, so it reaches
	/// the remote debug sink (which hears Unity logs and window.onerror, but
	/// NOT plain console.log from our jslibs -- a gap that hid the import
	/// failure of 2026-07-16). SendMessage("DojoCloudSave", "RemoteNote", msg).
	public void RemoteNote(string msg)
	{
		Debug.Log("[dojo] " + msg);
	}

	/// The page is going away (closed, refreshed, or backgrounded on a phone).
	/// Autosave only runs every SAVE_GAME_INTERVAL, so without this you lose
	/// whatever happened since the last tick. Invoked from DojoSave.jslib.
	public void SaveOnHide()
	{
		if (SaveManager.SuspendWrites)
		{
			return;   // a cloud save is being written over this one; do not undo it
		}
		Main main = UnityEngine.Object.FindAnyObjectByType<Main>();
		if (main != null)
		{
			main.SaveState();   // SaveToDisk -> DojoSyncFS, so it reaches IndexedDB
			Debug.Log("[dojo] save-on-hide: saved");
		}
	}

	// --- local save ---------------------------------------------------------

	public static string SavePath => Application.persistentDataPath + "/GameSave.bin";

	/// Sidecar holding the save's logical write time in epoch ms.
	///
	/// The file's own mtime cannot carry this: File.SetLastWriteTimeUtc is silently
	/// a NO-OP on Emscripten's filesystem (verified by cloud_save_test.mjs, which
	/// caught a restored save still stamped "now"). Without a stamp we could never
	/// say "this save is FROM yesterday" about a file written a second ago, so a
	/// freshly downloaded copy would forever look newer than the cloud copy it came
	/// from, and re-downloading would nag for a confirmation it did not need.
	public static string StampPath => Application.persistentDataPath + "/GameSave.stamp";

	/// Record when the save on disk was written. Called from SaveManager.SaveToDisk
	/// on every save, and by the download path with the CLOUD copy's time.
	public static void StampSave()
	{
		WriteStamp((long)(DateTime.UtcNow - Epoch).TotalMilliseconds);
	}

	public static void WriteStamp(long epochMs)
	{
		try
		{
			File.WriteAllText(StampPath, epochMs.ToString());
		}
		catch
		{
			// A missing stamp just falls back to the file's mtime. Never fail a save.
		}
	}

	/// Epoch ms of when the local save was written, or 0 if there isn't one.
	/// Prefers the sidecar; falls back to mtime for saves that predate it.
	public static long LocalSavedAt()
	{
		try
		{
			if (!File.Exists(SavePath))
			{
				return 0L;
			}
			if (File.Exists(StampPath) && long.TryParse(File.ReadAllText(StampPath).Trim(), out long stamped)
				&& stamped > 0L)
			{
				return stamped;
			}
			return (long)(File.GetLastWriteTimeUtc(SavePath) - Epoch).TotalMilliseconds;
		}
		catch
		{
			return 0L;
		}
	}

	public static string FormatStamp(long epochMs)
	{
		if (epochMs <= 0L)
		{
			return "unknown";
		}
		DateTime local = Epoch.AddMilliseconds(epochMs).ToLocalTime();
		return (local.Year == DateTime.Now.Year)
			? local.ToString("MMM d, h:mm tt")
			: local.ToString("MMM d yyyy, h:mm tt");
	}

	// --- endpoint -----------------------------------------------------------

	/// The cloud endpoint as a sibling of the page we were served from. Returns
	/// null when there is no page URL at all (editor / Android), which is what
	/// makes this whole feature self-disabling off the web.
	private static string Endpoint()
	{
		string url = Application.absoluteURL;
		if (string.IsNullOrEmpty(url))
		{
			return null;
		}
		int cut = url.IndexOfAny(new char[2] { '?', '#' });
		if (cut >= 0)
		{
			url = url.Substring(0, cut);
		}
		// A directory URL with no trailing slash ("/armory") would otherwise have
		// its last segment stripped as if it were a filename.
		if (!url.EndsWith("/"))
		{
			string last = url.Substring(url.LastIndexOf('/') + 1);
			if (last.IndexOf('.') < 0)
			{
				url += "/";
			}
		}
		int slash = url.LastIndexOf('/');
		if (slash < 0)
		{
			return null;
		}
		return url.Substring(0, slash + 1) + "cloud";
	}

	// --- public API ---------------------------------------------------------

	public void Refresh(Action done)
	{
		if (state == State.Busy)
		{
			return;
		}
		// Absent is a page-load-permanent verdict: either there is no page URL at
		// all, or this origin already answered the probe with "no dojo here". The
		// server cannot grow the route mid-session, so re-probing would only flash
		// "checking..." over the file rows every time the popup opens off the dojo.
		if (state == State.Absent)
		{
			if (done != null)
			{
				done();
			}
			return;
		}
		StartCoroutine(ProbeRoutine(done));
	}

	public void Upload(Action<bool, string> done)
	{
		StartCoroutine(UploadRoutine(done));
	}

	public void Download(Action<bool, string> done)
	{
		StartCoroutine(DownloadRoutine(done));
	}

	// Parameterless entry points so the page can drive the feature via
	// unityInstance.SendMessage("DojoCloudSave", "UploadNow") -- which is how
	// scripts/cloud_save_test.mjs exercises the upload/download paths headlessly.
	// SwiftShader cannot render this UI, so the buttons themselves are untappable
	// in a browser we control. The settings rows use the callback forms above.
	public void UploadNow()
	{
		Upload(null);
	}

	public void DownloadNow()
	{
		Download(null);
	}

	// --- save file export/import (the off-dojo path) ------------------------
	//
	// Where no dojo answers (GitHub Pages), the cloud rows hide and the settings
	// page offers a plain file download/upload instead. Export hands GameSave.bin
	// to the browser as a download; import picks a file, overwrites the local
	// save, and reloads -- the same suspend-writes + flush + reload contract as a
	// cloud download. None of this touches `state`: these work regardless of the
	// probe's verdict, the settings rows just only show them when it is Absent.

	public void ExportToFile(Action<bool, string> done)
	{
		StartCoroutine(ExportRoutine(done));
	}

	/// Opens the browser's file picker. On a successful restore the page reloads,
	/// so there is no success callback; a cancelled picker is a no-op.
	public void ImportFromFile()
	{
		DojoImportSaveFile();
	}

	// SendMessage entry points for cloud_save_test.mjs, mirroring UploadNow/
	// DownloadNow: SwiftShader can't render the buttons, so the test drives the
	// feature by name.
	public void ExportNow()
	{
		ExportToFile(null);
	}

	public void ImportNow()
	{
		ImportFromFile();
	}

	/// The page is about to overwrite GameSave.bin with an imported file and then
	/// reload. Invoked from DojoFileSave.jslib before it writes.
	public void SuspendForImport()
	{
		SaveManager.SuspendWrites = true;
		Debug.Log("[dojo] file import: autosave writes suspended");
	}

	/// The import failed after writes were suspended; let the game save again.
	public void ResumeAfterFailedImport()
	{
		SaveManager.SuspendWrites = false;
	}

	private IEnumerator ExportRoutine(Action<bool, string> done)
	{
		// Never export a stale autosave: force the live game to write first,
		// exactly as Upload does.
		Main main = UnityEngine.Object.FindAnyObjectByType<Main>();
		if (main != null)
		{
			main.SaveState();
		}
		yield return null;

		long savedAt = LocalSavedAt();
		if (savedAt <= 0L || !File.Exists(SavePath))
		{
			Finish(done, false, "Nothing saved on this device yet");
			yield break;
		}
		DateTime local = Epoch.AddMilliseconds(savedAt).ToLocalTime();
		string fileName = "ArmoryMachine-" + local.ToString("yyyyMMdd-HHmm") + ".bin";
		DojoExportSaveFile(SavePath, fileName);
		Finish(done, true, "Downloaded");
	}

	// --- coroutines ---------------------------------------------------------

	private IEnumerator ProbeRoutine(Action done)
	{
		string endpoint = Endpoint();
		if (endpoint == null)
		{
			state = State.Absent;
			if (done != null)
			{
				done();
			}
			yield break;
		}
		state = State.Probing;
		using (UnityWebRequest request = UnityWebRequest.Get(endpoint))
		{
			request.timeout = TIMEOUT_SECONDS;
			yield return request.SendWebRequest();
			ApplyResponse(request);
		}
		Debug.Log("[dojo] cloud probe: state=" + state + " exists=" + cloudExists
			+ " cloudSavedAt=" + cloudSavedAt + " localSavedAt=" + LocalSavedAt());
		if (done != null)
		{
			done();
		}
	}

	private IEnumerator UploadRoutine(Action<bool, string> done)
	{
		state = State.Busy;

		// Never upload a stale autosave: force the live game to write first.
		Main main = UnityEngine.Object.FindAnyObjectByType<Main>();
		if (main != null)
		{
			main.SaveState();
		}
		yield return null;

		byte[] bytes = null;
		try
		{
			bytes = File.ReadAllBytes(SavePath);
		}
		catch
		{
			bytes = null;
		}
		if (bytes == null || bytes.Length == 0)
		{
			state = State.Ready;
			Finish(done, false, "Nothing to upload");
			yield break;
		}

		long savedAt = LocalSavedAt();
		using (UnityWebRequest request = UnityWebRequest.Put(Endpoint() + "/save", bytes))
		{
			request.SetRequestHeader("Content-Type", "application/octet-stream");
			request.SetRequestHeader("X-Save-Mtime", savedAt.ToString());
			request.timeout = TIMEOUT_SECONDS;
			yield return request.SendWebRequest();
			bool ok = request.result == UnityWebRequest.Result.Success;
			if (ok)
			{
				// A successful PUT answers with the same metadata document as the probe,
				// so this refreshes the cloud timestamp without a second round trip.
				ApplyResponse(request);
			}
			else
			{
				// A failed upload says nothing about whether the store is there; keep the
				// rows usable and let the message explain. A later Refresh() reclassifies.
				state = State.Ready;
			}
			Debug.Log("[dojo] cloud upload: ok=" + ok + " bytes=" + bytes.Length
				+ " savedAt=" + savedAt + " code=" + request.responseCode);
			Finish(done, ok, ok ? "Uploaded" : ErrorText(request));
		}
	}

	private IEnumerator DownloadRoutine(Action<bool, string> done)
	{
		state = State.Busy;
		byte[] data = null;
		// When these bytes were saved, straight from the response. Preferred over our
		// own cloudSavedAt, which may predate an upload from the player's other
		// device since the last probe.
		long servedSavedAt = 0L;
		using (UnityWebRequest request = UnityWebRequest.Get(Endpoint() + "/save"))
		{
			request.timeout = TIMEOUT_SECONDS;
			yield return request.SendWebRequest();
			if (request.result != UnityWebRequest.Result.Success)
			{
				state = State.Ready;
				Finish(done, false, ErrorText(request));
				yield break;
			}
			data = request.downloadHandler.data;
			long.TryParse(request.GetResponseHeader("X-Save-Mtime") ?? "", out servedSavedAt);
		}
		if (data == null || data.Length == 0)
		{
			state = State.Ready;
			Finish(done, false, "Cloud save was empty");
			yield break;
		}

		// From here the local save is being replaced. Stop the autosave timer from
		// writing the old in-memory state over what we are about to put on disk;
		// the page reload below is what actually loads it.
		SaveManager.SuspendWrites = true;
		string failure = null;
		try
		{
			File.WriteAllBytes(SavePath, data);
			// Adopt the cloud copy's own save time, so the device does not immediately
			// look NEWER than the save it was just handed. This has to go through the
			// stamp sidecar: SetLastWriteTimeUtc does nothing on Emscripten's FS.
			long stamp = (servedSavedAt > 0L) ? servedSavedAt : cloudSavedAt;
			if (stamp > 0L)
			{
				WriteStamp(stamp);
			}
			// BackupGameSave.bin is deliberately left alone: until the next autosave
			// it still holds the save this download replaced, which is the only undo
			// a player has if they pull the wrong copy down.
		}
		catch (Exception ex)
		{
			failure = ex.Message;
		}
		if (failure != null)
		{
			SaveManager.SuspendWrites = false;
			state = State.Ready;
			Finish(done, false, "Could not write save");
			yield break;
		}
		Debug.Log("[dojo] cloud save restored (" + data.Length + " bytes); reloading");
		DojoReloadAfterSync();
	}

	// --- helpers ------------------------------------------------------------

	private void Finish(Action<bool, string> done, bool ok, string text)
	{
		if (done != null)
		{
			done(ok, text);
		}
	}

	/// Classify a probe/PUT response into the three outcomes the UI cares about.
	private void ApplyResponse(UnityWebRequest request)
	{
		if (request.result == UnityWebRequest.Result.Success)
		{
			string contentType = request.GetResponseHeader("Content-Type") ?? "";
			if (contentType.IndexOf("json", StringComparison.OrdinalIgnoreCase) < 0)
			{
				// A 200 that isn't JSON is somebody else's page (a host's catch-all,
				// an SPA fallback). Not us.
				state = State.Absent;
				return;
			}
			CloudMeta meta = null;
			try
			{
				meta = JsonUtility.FromJson<CloudMeta>(request.downloadHandler.text);
			}
			catch
			{
				meta = null;
			}
			if (meta == null || meta.store != STORE_MARKER)
			{
				state = State.Absent;
				return;
			}
			cloudExists = meta.exists;
			cloudSavedAt = meta.savedAt;
			message = "";
			state = State.Ready;
			return;
		}
		if (request.responseCode == 404L)
		{
			state = State.Absent;   // served from somewhere with no dojo behind it
			return;
		}
		state = State.Unreachable;
		// The page only rendered because Access let it through, so reaching here on
		// the dojo means the session lapsed under a long-open tab -- which an idle
		// game left running for days will do. Never mistake this for "no dojo".
		if (request.responseCode == 0L)
		{
			// No HTTP status at all: the request never completed as far as the page
			// could see. Overwhelmingly this is Access bouncing us to its login page
			// on another origin, which CORS then hides from us.
			message = "sign in again, then reload";
		}
		else if (request.responseCode == 401L || request.responseCode == 403L)
		{
			// Access answers an XHR with 401 rather than a redirect in some configs.
			message = "sign in again, then reload";
		}
		else
		{
			message = "error " + request.responseCode;
		}
	}

	private string ErrorText(UnityWebRequest request)
	{
		if (request.responseCode == 0L || request.responseCode == 401L || request.responseCode == 403L)
		{
			return "Signed out — reload";
		}
		if (request.responseCode == 413L)
		{
			return "Save too large";
		}
		return "Failed (" + request.responseCode + ")";
	}
}
