// A PROBE, not shipped code. patch_project.sh does NOT copy this; nothing in the
// build references it. To use it:
//
//   cp scripts/probes/DojoBattleProbe.cs unity-work/Assets/Scripts/Assembly-CSharp/
//   UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh
//   node scripts/webgl_console.mjs unity-work/build/webgl-dev 55
//   rm unity-work/Assets/Scripts/Assembly-CSharp/DojoBattleProbe.cs*   # BEFORE any release build
//
// Purpose: reproduce the Tutorial ("Crater" stage, opponent "Crater Wall") battle
// FREEZE and capture the real exception a release WebGL build hides as `undefined`.
//
// v1 drove the sim/view start DIRECTLY (ChooseNextOpponent/StartBattle/StartNewBattle)
// and found it CLEAN -- no managed exception. So this v2 drives the FULL real path
// including the Animator transition that v1 bypassed:
//     grant the stage cost (Item4 x1), then main.OnStageSelect("Crater")
// which runs battleTransitionOverlay.StartTransition -> (countdown animation) ->
// BattleTransitionEndAnimationBehaviour.OnStateExit -> Main.StartBattle ->
// combatViewController.StartNewBattle(). An exception crossing that native Animator
// boundary in IL2CPP is the leading suspect for the whole-runtime abort.
//
// The per-second heartbeat distinguishes two failure modes:
//   * currentBattle flips to "set" then a crash/abort follows  -> crash on transition-complete
//   * currentBattle stays NULL for the whole window            -> the transition never
//     completes (OnStateExit never fires) i.e. a STUCK transition, which by itself
//     matches "no health bar / nothing happening / locked".
using System;
using System.Collections;
using UnityEngine;

public class DojoBattleProbe : MonoBehaviour
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Install()
	{
		GameObject go = new GameObject("DojoBattleProbe");
		DontDestroyOnLoad(go);
		go.AddComponent<DojoBattleProbe>();
	}

	private bool ran;

	private void Start()
	{
		Application.logMessageReceived += (msg, stack, type) =>
		{
			if (type == LogType.Exception)
			{
				Debug.LogError("[BATTLEPROBE] UNCAUGHT EXCEPTION: " + msg + "\n" + stack);
			}
		};
		StartCoroutine(RunWhenReady());
	}

	private IEnumerator RunWhenReady()
	{
		Main main = null;
		float waited = 0f;
		while (waited < 60f)
		{
			main = UnityEngine.Object.FindObjectOfType<Main>();
			if (main != null && main.battleController != null
				&& main.combatViewController != null && main.player != null
				&& main.resourceCollection != null && !ran)
			{
				break;
			}
			yield return new WaitForSeconds(0.5f);
			waited += 0.5f;
		}
		if (main == null || main.battleController == null)
		{
			Debug.LogError("[BATTLEPROBE] Main never became ready after " + waited + "s");
			yield break;
		}
		yield return new WaitForSeconds(3f);
		ran = true;

		// Grant the stage cost so StartBattle's affordability check passes.
		// Tutorial "Crater": cost = 1 of ResourceType 7 (= Item4).
		try
		{
			main.resourceCollection.UpdateResourceQuantity((ResourceType)7, 1000f);
			Debug.Log("[BATTLEPROBE] granted Item4 x1000; balance=" + main.resourceCollection[(ResourceType)7]);
		}
		catch (Exception e) { LogEx("grant cost", e); }

		Debug.Log("[BATTLEPROBE] calling Main.OnStageSelect(\"Crater\") -- FULL transition path");
		try
		{
			main.OnStageSelect("Crater");
			Debug.Log("[BATTLEPROBE] OnStageSelect returned (transition started)");
		}
		catch (Exception e) { LogEx("OnStageSelect", e); yield break; }

		// Heartbeat: watch the transition complete (currentBattle becomes set) and
		// whether combat keeps ticking. If currentBattle stays null -> stuck transition.
		for (int s = 1; s <= 20; s++)
		{
			yield return new WaitForSeconds(1f);
			var cb = main.battleController.GetCurrentBattle();
			string state = (cb == null) ? "currentBattle=NULL (transition not complete)"
				: ("currentBattle=SET complete=" + cb.BattleComplete
					+ " oppAlive=" + (cb.GetOpponent() != null && cb.GetOpponent().Alive)
					+ " playerAlive=" + (cb.GetPlayer() != null && cb.GetPlayer().Alive));
			bool combatPageActive = main.combatViewController != null
				&& main.combatViewController.battleView != null
				&& main.combatViewController.battleView.gameObject.activeInHierarchy;
			Debug.Log("[BATTLEPROBE] t=" + s + "s  " + state + "  battleViewActive=" + combatPageActive);
		}
		Debug.Log("[BATTLEPROBE] DONE.");
	}

	private static void LogEx(string where, Exception e)
	{
		Exception real = (e is System.Reflection.TargetInvocationException && e.InnerException != null)
			? e.InnerException : e;
		Debug.LogError("[BATTLEPROBE] EXCEPTION at " + where + " => "
			+ real.GetType().Name + ": " + real.Message);
		Debug.LogError("[BATTLEPROBE] STACK:\n" + real);
	}
}
