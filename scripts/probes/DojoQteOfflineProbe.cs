// A PROBE, not shipped code. patch_project.sh does NOT copy this; nothing in the
// build references it. To use it:
//
//   cp scripts/probes/DojoQteOfflineProbe.cs unity-work/Assets/Scripts/Assembly-CSharp/
//   UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh        # detached! (see notes)
//   node scripts/probe_qte_offline.mjs
//   rm unity-work/Assets/Scripts/Assembly-CSharp/DojoQteOfflineProbe.cs*  # BEFORE any release build
//
// Purpose: reproduce two Reddit reports (2026-08-17) against the real build:
//
//   1. "QTE bonuses don't work" -- the job-boost press (JobButtonView.OnClick ->
//      Job.AttemptBoost while progress is inside GetBoostIndicator's window).
//      The probe fabricates a Fixed/Speed boost window on the LIVE Heat panel
//      (fresh save shows it), so the real button, indicator and bar are driven:
//        - QTE1: harness taps the real button once -> counts Button.onClick
//          fires (double-fire would burn the one-per-cycle attempt at t~0).
//        - QTE2: press in-window via jobButton.OnClick() -> must succeed.
//        - QTE3: press out-of-window next cycle -> consumed; in-window after ->
//          blocked (documents the one-attempt-per-cycle original design).
//        - QTE4: geometry truth: world-space fill edge vs indicator zone at
//          known progress values, plus the 0.2s fill-animation lag.
//
//   2. "12h away gives ~2h of progress" -- Main.UpdateJobsForPausedTime sims the
//      away-gap in <=1000 coarse steps; CanAutomateJob gates each step
//      all-or-nothing on a full step's inputs, and one all-idle pass breaks out.
//      The probe fabricates an automated chain, then credits the SAME state
//      three ways and compares gains:
//        - OFF1: one 12h gulp        (step ~43s)   <- what players get today
//        - OFF2: 12 x 1h gulps       (step ~3.6s)
//        - OFF3: 720 x 60s gulps     (step 0.5s)   <- ~live-granularity truth
//
// Output tagged [QOPROBE]; driven by scripts/probe_qte_offline.mjs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

public class DojoQteOfflineProbe : MonoBehaviour
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Boot()
	{
		GameObject go = new GameObject("DojoQteOfflineProbe");
		DontDestroyOnLoad(go);
		go.AddComponent<DojoQteOfflineProbe>();
	}

	private Main main;
	private bool announced;
	private int clickCount;
	private Job heat;
	private JobPanelView heatPanel;

	private static void Log(string s) { Debug.Log("[QOPROBE] " + s); }

	private static object GetF(object o, string name)
	{
		return o.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
	}

	private void Update()
	{
		if (announced) return;
		if (main == null) main = FindObjectOfType<Main>();
		if (main == null) return;
		bool started = (bool)GetF(main, "startupComplete");
		if (!started) return;
		announced = true;
		Log("ready");
		// Phone-friendly manual mode: opening the dev build with ?qteboost in
		// the URL fabricates the Heat boost window automatically, so the maintainer can
		// eyeball the QTE + success flash on an early file, no console needed.
		// (Dev-build-only file; never shipped.)
		if (Application.absoluteURL != null && Application.absoluteURL.Contains("qteboost"))
		{
			QteFabricate();
		}
	}

	private List<Job> Jobs() { return (List<Job>)GetF(main, "jobs"); }
	private Dictionary<ResourceType, Job> JobsByResource() { return (Dictionary<ResourceType, Job>)GetF(main, "jobsByResource"); }

	// ---------------------------------------------------------------- QTE ----

	// Fabricate a Fixed/Speed boost on the job the fresh save actually shows.
	public void QteFabricate()
	{
		try
		{
			JobPanelView[] panels = FindObjectsOfType<JobPanelView>();
			foreach (JobPanelView p in panels)
			{
				if (p.job != null && p.gameObject.activeInHierarchy && p.jobButton != null)
				{
					heatPanel = p;
					heat = p.job;
					break;
				}
			}
			if (heat == null) { Log("QTE ERROR no active job panel found"); return; }
			heat.boostData.type = JobBoostType.Fixed;
			heat.boostData.rewardType = JobBoostRewardType.Speed;
			heat.boostData.boostPosition = 0.5f;
			heat.boostData.boostWidth = 0.1f;
			heat.boostData.boostEffect = 0.5f;
			heat.boostUnlocked = true;
			// plenty of inputs + headroom on the output so the job can start
			foreach (JobRequirement req in heat.requirements)
			{
				main.resourceCollection.UpdateResourceQuantity(req.Resource, req.Quantity * 5f + 10f, trackTotal: false);
			}
			float cap = main.resourceCollection.GetResourceCap(heat.reward.Resource);
			float have = main.resourceCollection[heat.reward.Resource];
			if (have >= cap - 1f) main.resourceCollection.SetBaseResourceCap(heat.reward.Resource, have + 1000f);
			UnityEngine.EventSystems.EventTrigger trig = heatPanel.jobButton.GetComponent<UnityEngine.EventSystems.EventTrigger>();
			if (trig != null)
			{
				foreach (UnityEngine.EventSystems.EventTrigger.Entry entry in trig.triggers)
				{
					if (entry.eventID != UnityEngine.EventSystems.EventTriggerType.PointerClick) continue;
					entry.callback.AddListener(delegate
					{
						clickCount++;
						Log(string.Format("click #{0} t={1:F3} jobStarted={2} jobTime={3:F3} attempted={4}",
							clickCount, Time.realtimeSinceStartup, heat.jobStarted, heat.time, heat.boostAttemptedForCycle));
					});
				}
				Log("click hook installed on EventTrigger (" + trig.triggers.Count + " entries)");
			}
			else
			{
				Log("QTE note: no EventTrigger on jobButton (components: " + ComponentList(heatPanel.jobButton.gameObject) + ")");
			}
			Canvas canvas = heatPanel.jobButton.GetComponentInParent<Canvas>();
			Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;
			// Tap target = the button rect's CENTER (the pivot can sit on an edge).
			Vector3[] bc = new Vector3[4];
			((RectTransform)heatPanel.jobButton.transform).GetWorldCorners(bc);
			Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, (bc[0] + bc[2]) * 0.5f);
			Log(string.Format("fabricated job='{0}' rate={1:F2}s window=[0.50,0.60) btncenter {2:F0} {3:F0} screen {4} {5}",
				heat.Name, heat.GetProductionRate(), sp.x, sp.y, Screen.width, Screen.height));
		}
		catch (Exception e) { Log("QTE ERROR fabricate: " + e); }
	}

	private static string Chain(Transform tr)
	{
		string s = tr.name;
		for (Transform p = tr.parent; p != null && s.Length < 90; p = p.parent) s += "<" + p.name;
		return s;
	}

	private static string ComponentList(GameObject go)
	{
		Component[] cs = go.GetComponents<Component>();
		string s = "";
		foreach (Component c in cs) s += c.GetType().Name + " ";
		return s.Trim();
	}

	// After the harness's real tap: report whether the single tap burnt the
	// one-per-cycle attempt (the double-fire hypothesis).
	public void QteTapReport()
	{
		Log(string.Format("tapreport clicks={0} jobStarted={1} jobTime={2:F3} attempted={3}",
			clickCount, heat.jobStarted, heat.time, heat.boostAttemptedForCycle));
	}

	// Press in the window through the real button logic; then document the
	// one-attempt-per-cycle behavior on the next cycle.
	public void QtePressTests() { StartCoroutine(PressCo()); }

	private IEnumerator PressCo()
	{
		// -- QTE2: in-window press succeeds
		if (!heat.jobStarted)
		{
			heat.DoJob(0.01f, main.resourceCollection, heat.reward.Resource, JobsByResource());
		}
		Log("press2 setup jobStarted=" + heat.jobStarted);
		float rate = heat.GetProductionRate();
		heat.boostAttemptedForCycle = false;
		heat.time = 0.55f * rate;
		yield return null; // let JobButtonView.Update recompute canClick
		float before = heat.time;
		bool inTarget = heat.InBoostTarget();
		string labelNow = heatPanel.jobButton.label.text;
		heatPanel.jobButton.OnClick();
		bool jumped = heat.time > before + 0.01f;
		Log(string.Format("press2 inTarget={0} label='{1}' attempted={2} timeJump={3} ({4:F3}->{5:F3}) => {6}",
			inTarget, labelNow, heat.boostAttemptedForCycle, jumped, before, heat.time,
			(heat.boostAttemptedForCycle && jumped) ? "SUCCESS" : "FAIL"));

		// -- QTE3: burnt attempt blocks a later in-window press (original design)
		// (the press2 success may have completed the cycle; re-start if so)
		if (!heat.jobStarted) heat.DoJob(0.01f, main.resourceCollection, heat.reward.Resource, JobsByResource());
		heat.time = 0.1f * rate;
		heat.boostAttemptedForCycle = false;
		yield return null;
		heatPanel.jobButton.OnClick(); // out-of-window: consumes the attempt
		bool consumed = heat.boostAttemptedForCycle;
		heat.time = 0.55f * rate;
		yield return null;
		before = heat.time;
		bool canNow = heat.CanBoost();
		heatPanel.jobButton.OnClick();
		Log(string.Format("press3 earlyConsumed={0} canBoostInWindowAfter={1} timeJump={2} => {3}",
			consumed, canNow, heat.time > before + 0.01f,
			(consumed && !canNow) ? "ONE-SHOT-PER-CYCLE (original design)" : "unexpected"));
		Log("QTE PRESS DONE");
	}

	// World-space truth: does the drawn zone line up with the logical window,
	// and how far does the fill's 0.2s animation lag the logical progress?
	public void QteGeometry() { StartCoroutine(GeometryCo()); }

	private IEnumerator GeometryCo()
	{
		float rate = heat.GetProductionRate();
		if (!heat.jobStarted) heat.DoJob(0.01f, main.resourceCollection, heat.reward.Resource, JobsByResource());
		heat.boostAttemptedForCycle = true; // keep presses from interfering
		RectTransform fill = heatPanel.jobProgressSmall.fillImage.rectTransform;
		RectTransform zone = heatPanel.boostIndicator.boostTransform;
		yield return null;
		yield return null;
		if (!zone.gameObject.activeInHierarchy) Log("geom note: zone object inactive");

		Vector3[] c = new Vector3[4];
		// bar frame from the fill's parent (the bar interior the fill scales in)
		((RectTransform)fill.parent).GetWorldCorners(c);
		float barL = c[0].x, barR = c[2].x, barW = barR - barL;
		zone.GetWorldCorners(c);
		float zoneL = (c[0].x - barL) / barW, zoneR = (c[2].x - barL) / barW;
		Log(string.Format("geom zone drawn=[{0:F3},{1:F3}] logical=[0.500,0.600) barW={2:F0}wu", zoneL, zoneR, barW));
		// Frame check: are the zone and the fill measured in the same parent?
		Log("geom fill parent chain: " + Chain(fill) + " | zone parent chain: " + Chain(zone));
		RectTransform zp = (RectTransform)zone.parent;
		zp.GetWorldCorners(c);
		float zpL = c[0].x, zpW = c[2].x - c[0].x;
		zone.GetWorldCorners(c);
		Log(string.Format("geom zone in ITS OWN parent frame=[{0:F3},{1:F3}] (parent {2}, {3:F0}wu wide; anchored x={4:F1} w={5:F1})",
			(c[0].x - zpL) / zpW, (c[2].x - zpL) / zpW, zp.name, zpW, zone.anchoredPosition.x, zone.sizeDelta.x));

		foreach (float p in new float[] { 0.50f, 0.55f, 0.60f })
		{
			heat.time = p * rate;
			// hold the value across the settle time (DoJob isn't running it forward)
			float settle = 0.35f;
			while (settle > 0f) { settle -= Time.deltaTime; heat.time = p * rate; yield return null; }
			fill.GetWorldCorners(c);
			float edge = (c[2].x - barL) / barW;
			Log(string.Format("geom fill at progress {0:F2}: drawn edge={1:F3} delta={2:+0.000;-0.000}", p, edge, edge - p));
		}

		// animation lag: jump 0->0.55 and read the very next frame
		heat.time = 0f; yield return null; yield return null;
		heat.time = 0.55f * rate; yield return null;
		fill.GetWorldCorners(c);
		float lagEdge = (c[2].x - barL) / barW;
		Log(string.Format("geom lag: logical 0.550, next-frame drawn edge={0:F3} (fill anim {1:F2}s)", lagEdge, heatPanel.jobProgressSmall.fillAnimationTime));
		heat.time = 0f;
		Log("QTE GEOM DONE");
	}

	// ------------------------------------------------------------- OFFLINE ----

	private Dictionary<ResourceType, float> snapshot;
	private DateTime savedPaused;
	private float savedBoostTimer, savedBoostRecharge;

	public void OfflineRun() { StartCoroutine(OfflineCo()); }

	private void FabricateAutomation()
	{
		List<Job> jobs = Jobs();
		int n = Mathf.Min(4, jobs.Count);
		for (int i = 0; i < n; i++)
		{
			Job j = jobs[i];
			j.mode = JobPanelMode.Automated;
			j.workers = 2f;
			if (j.GetAutomationProductionModifier() <= 0f) j.baseAutomationRate = 1f;
			float rcap = -1f;
			try { rcap = main.resourceCollection.GetResourceCap(j.reward.Resource); } catch (Exception) { }
			Log(string.Format("auto job[{0}] '{1}' reqs={2} mod={3:F2} workerEff={4:F2} rewardCap={5:F0}",
				i, j.Name, j.requirements.Count, j.GetAutomationProductionModifier(), j.GetWorkerProductionEffect(), rcap));
		}
		// stocks at half cap so chains have both input and headroom
		// (GetResourceCap THROWS on types with no defined cap -- guard each)
		foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
		{
			if (t == ResourceType.None) continue;
			float cap;
			try { cap = main.resourceCollection.GetResourceCap(t); }
			catch (Exception) { continue; }
			if (cap <= 0f) continue;
			float cur = main.resourceCollection[t];
			main.resourceCollection.UpdateResourceQuantity(t, cap * 0.5f - cur, trackTotal: false);
		}
	}

	private void Snapshot()
	{
		snapshot = new Dictionary<ResourceType, float>();
		foreach (ResourceType t in Enum.GetValues(typeof(ResourceType)))
		{
			if (t == ResourceType.None) continue;
			snapshot[t] = main.resourceCollection[t];
		}
		savedPaused = main.pausedDateTime;
		savedBoostTimer = Main.speedBoostTimer;
		savedBoostRecharge = Main.speedBoostRechargeTimer;
	}

	private void Restore()
	{
		foreach (KeyValuePair<ResourceType, float> kv in snapshot)
		{
			float cur = main.resourceCollection[kv.Key];
			if (cur != kv.Value) main.resourceCollection.UpdateResourceQuantity(kv.Key, kv.Value - cur, trackTotal: false);
		}
		foreach (Job j in Jobs())
		{
			j.time = 0f; j.jobStarted = false; j.manualJobStart = false; j.boostAttemptedForCycle = false;
		}
		main.pausedDateTime = savedPaused;
		Main.speedBoostTimer = savedBoostTimer;
		Main.speedBoostRechargeTimer = savedBoostRecharge;
	}

	private string Gains()
	{
		string s = "";
		foreach (KeyValuePair<ResourceType, float> kv in snapshot)
		{
			float d = main.resourceCollection[kv.Key] - kv.Value;
			if (Mathf.Abs(d) > 0.01f) s += string.Format("{0}={1:+0.#;-0.#} ", kv.Key, d);
		}
		return (s == "") ? "(none)" : s;
	}

	private IEnumerator OfflineCo()
	{
		MethodInfo credit = typeof(Main).GetMethod("UpdateJobsForPausedTime", BindingFlags.NonPublic | BindingFlags.Instance);
		FabricateAutomation();
		Snapshot();

		// OFF1: one 12h gulp (what a returning player gets today)
		main.pausedDateTime = DateTime.Now.AddHours(-12.0);
		float t0 = Time.realtimeSinceStartup;
		credit.Invoke(main, null);
		Log(string.Format("OFF1 single 12h gulp ({0:F0}ms): {1}", (Time.realtimeSinceStartup - t0) * 1000f, Gains()));
		Restore();
		yield return null;

		// OFF2: 12 x 1h
		t0 = Time.realtimeSinceStartup;
		for (int i = 0; i < 12; i++)
		{
			main.pausedDateTime = DateTime.Now.AddHours(-1.0);
			credit.Invoke(main, null);
		}
		Log(string.Format("OFF2 12 x 1h gulps ({0:F0}ms): {1}", (Time.realtimeSinceStartup - t0) * 1000f, Gains()));
		Restore();
		yield return null;

		// OFF3: 720 x 60s (~live granularity: the sim's own 0.5s min step)
		t0 = Time.realtimeSinceStartup;
		for (int i = 0; i < 720; i++)
		{
			main.pausedDateTime = DateTime.Now.AddSeconds(-60.0);
			credit.Invoke(main, null);
			if (i % 60 == 59) yield return null;
		}
		Log(string.Format("OFF3 720 x 60s gulps ({0:F0}ms): {1}", (Time.realtimeSinceStartup - t0) * 1000f, Gains()));
		Restore();
		Log("OFFLINE DONE");
	}
}
