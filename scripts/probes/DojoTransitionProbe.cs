// A PROBE, not shipped code. patch_project.sh does NOT copy this; nothing in the
// build references it. To use it:
//
//   cp scripts/probes/DojoTransitionProbe.cs \
//      unity-work/Assets/Scripts/Assembly-CSharp/
//   UNITY_BUILD_DEV=1 ./scripts/unity_build_webgl.sh
//   node scripts/battle_transition_probe.mjs unity-work/build/webgl-dev
//   rm unity-work/Assets/Scripts/Assembly-CSharp/DojoTransitionProbe.cs*   # BEFORE any release build
//
// It drives the start-of-combat transition without needing a real battle, and
// answers the three questions this project keeps asking about a missing visual:
//
//   1. Did the Animator states actually run, and did the alphas reach 1?
//   2. Is the graphic in the canvas's render list -- cull, absoluteDepth (draw
//      order), material, font atlas, world corners -- and is anything on top?
//   3. Did the GPU actually put pixels on screen? (Yes, you CAN measure this:
//      ScreenCapture.CaptureScreenshotAsTexture after WaitForEndOfFrame reads the
//      back buffer. Browser-side screenshots come back blank because Unity runs
//      WebGL with preserveDrawingBuffer:false -- that is NOT the same as
//      "SwiftShader doesn't render".)
//
// Question 3 is what finally found the missing _TextureSampleAdd: 451 bright
// pixels before the shader fix, 4013 after, with identical scene state.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class DojoTransitionProbe : MonoBehaviour
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Install()
	{
		GameObject go = new GameObject("DojoProbe");
		DontDestroyOnLoad(go);
		go.AddComponent<DojoTransitionProbe>();
	}

	public void Run()
	{
		StartCoroutine(RunRoutine());
	}

	/// Everything the render layer knows about a Graphic. `absoluteDepth` is the
	/// actual draw order within the canvas -- higher draws later, i.e. on top.
	private static void DumpGraphic(string label, MaskableGraphic g)
	{
		if (g == null) { Debug.Log("[PROBE] " + label + " = NULL"); return; }
		CanvasRenderer cr = g.canvasRenderer;
		Material m = g.materialForRendering;
		Text tx = g as Text;
		string font = (tx == null) ? "-"
			: ((tx.font == null) ? "NULL-FONT" : tx.font.name + " chars=" + tx.cachedTextGenerator.characterCount);
		Vector3[] corners = new Vector3[4];
		g.rectTransform.GetWorldCorners(corners);
		Debug.Log("[PROBE] " + label
			+ " activeEnabled=" + g.isActiveAndEnabled
			+ " colorA=" + g.color.a.ToString("F2")
			+ " crAlpha=" + cr.GetAlpha().ToString("F2")
			+ " cull=" + cr.cull
			+ " depth=" + cr.absoluteDepth
			+ " shader=" + ((m == null) ? "NULL" : m.shader.name)
			+ " canvas=" + ((g.canvas == null) ? "NULL" : g.canvas.name)
			+ " font=" + font
			+ " corners=" + corners[0].ToString("F0") + ".." + corners[2].ToString("F0"));
	}

	private IEnumerator RunRoutine()
	{
		BattleTransitionOverlayView view = Object.FindAnyObjectByType<BattleTransitionOverlayView>();
		if (view == null)
		{
			Debug.Log("[PROBE] no BattleTransitionOverlayView");
			yield break;
		}
		Transform t = view.transform;
		Text three = t.Find("Text/ThreeText").GetComponent<Text>();
		Text two = t.Find("Text/TwoText").GetComponent<Text>();
		Text one = t.Find("Text/OneText").GetComponent<Text>();
		Text fight = t.Find("Text/GoText").GetComponent<Text>();
		RectTransform ready = (RectTransform)t.Find("Text/GetReadyText");

		// Mimic StartTransition() minus the opponent text (no battle state needed).
		view.overlay.gameObject.SetActive(true);
		view.background.gameObject.SetActive(true);
		view.versusAnimator.gameObject.SetActive(true);
		view.skipText.gameObject.SetActive(true);
		view.textContainer.SetActive(true);
		view.skipText.color = new Color(1f, 1f, 1f, 0f);
		view.background.color = new Color(0f, 0f, 0f, 0f);
		view.animator.SetTrigger("Start");
		view.versusAnimator.SetTrigger("Start");
		view.incomingAnimator.SetTrigger("Start");

		yield return null;
		// Control group: texts elsewhere in the scene that are on screen right now.
		int shown = 0;
		foreach (Text ctl in Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
		{
			if (shown >= 2) break;
			if (!ctl.isActiveAndEnabled || ctl.color.a < 0.5f || string.IsNullOrEmpty(ctl.text)) continue;
			if (ctl.transform.IsChildOf(view.transform)) continue;
			DumpGraphic("CONTROL:" + ctl.name, ctl);
			shown++;
		}
		Transform gc = view.transform.parent;
		string sibs = "";
		for (int i = 0; i < gc.childCount; i++)
		{
			Transform c = gc.GetChild(i);
			sibs += i + ":" + c.name + (c.gameObject.activeSelf ? "" : "(off)") + "  ";
		}
		Debug.Log("[PROBE] " + gc.name + " children: " + sibs);

		string[] states = {
			"BattleTransitionOverlayAnimationFadeIn",
			"BattleTransitionOverlayAnimationDrop",
			"Pause",
			"BattleTransitionOverlayAnimationCount",
			"BattleTransitionOverlayAnimationFight",
			"BattleTransitionOverlayAnimationFadeOut",
			"Idle",
		};
		HashSet<string> seen = new HashSet<string>();
		Dictionary<string, int> frames = new Dictionary<string, int>();

		float maxThree = 0f, maxTwo = 0f, maxOne = 0f, maxFight = 0f, minReadyY = 99999f;
		bool sampled = false;
		float t0 = Time.time;
		while (Time.time - t0 < 9f)
		{
			// Sample the render state at the moment the countdown is fully opaque --
			// the instant the maintainer says they see nothing.
			if (!sampled && three.color.a > 0.9f)
			{
				sampled = true;
				Debug.Log("[PROBE] --- sampled while ThreeText alpha=1 ---");
				DumpGraphic("Overlay", view.overlay);
				DumpGraphic("Background", view.background);
				DumpGraphic("GetReadyText", (Text)ready.GetComponent<Text>());
				DumpGraphic("ThreeText", three);
				DumpGraphic("VersusText", t.Find("VersusText/VersusText").GetComponent<Text>());

				// Anything drawn at a HIGHER depth than the countdown is on top of it.
				int floor = three.canvasRenderer.absoluteDepth;
				Debug.Log("[PROBE] --- graphics drawn ABOVE ThreeText (depth>" + floor + ") ---");
				int above = 0;
				foreach (MaskableGraphic g in Object.FindObjectsByType<MaskableGraphic>(FindObjectsSortMode.None))
				{
					if (!g.isActiveAndEnabled) continue;
					int d = g.canvasRenderer.absoluteDepth;
					if (d <= floor) continue;
					above++;
					Debug.Log("[PROBE]   ABOVE " + g.name + " depth=" + d
						+ " colorA=" + g.color.a.ToString("F2")
						+ " crAlpha=" + g.canvasRenderer.GetAlpha().ToString("F2")
						+ " cull=" + g.canvasRenderer.cull
						+ " shader=" + (g.materialForRendering == null ? "NULL" : g.materialForRendering.shader.name)
						+ " parent=" + (g.transform.parent == null ? "-" : g.transform.parent.name));
				}
				Debug.Log("[PROBE] --- " + above + " graphics above the countdown ---");
				Texture atlas = three.mainTexture;
				Debug.Log("[PROBE] fontAtlas=" + (atlas == null ? "NULL" : atlas.name + " " + atlas.width + "x" + atlas.height)
					+ " colorMask=" + three.materialForRendering.GetFloat("_ColorMask"));

				// Read the actual back buffer. The UI graph says the countdown is drawn
				// white on black; this says what the GPU really rasterized.
				yield return new WaitForEndOfFrame();
				Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
				int bright = 0, nonBlack = 0, total = shot.width * shot.height;
				Color32[] px = shot.GetPixels32();
				for (int i = 0; i < px.Length; i++)
				{
					if (px[i].r > 180 && px[i].g > 180 && px[i].b > 180) bright++;
					if (px[i].r > 24 || px[i].g > 24 || px[i].b > 24) nonBlack++;
				}
				Debug.Log("[PROBE] backbuffer " + shot.width + "x" + shot.height
					+ " brightPx=" + bright + " nonBlackPx=" + nonBlack + " total=" + total);
				Destroy(shot);
			}
			maxThree = Mathf.Max(maxThree, three.color.a);
			maxTwo = Mathf.Max(maxTwo, two.color.a);
			maxOne = Mathf.Max(maxOne, one.color.a);
			maxFight = Mathf.Max(maxFight, fight.color.a);
			minReadyY = Mathf.Min(minReadyY, ready.anchoredPosition.y);
			AnimatorStateInfo si = view.animator.GetCurrentAnimatorStateInfo(0);
			foreach (string s in states)
			{
				if (si.IsName(s))
				{
					seen.Add(s);
					frames[s] = (frames.ContainsKey(s) ? frames[s] : 0) + 1;
				}
			}
			yield return null;
		}

		string ran = "";
		foreach (string s in states)
		{
			if (seen.Contains(s)) ran += s.Replace("BattleTransitionOverlayAnimation", "") + "(" + frames[s] + "f) ";
		}
		Debug.Log("[PROBE] statesRan= " + ran);
		Debug.Log("[PROBE] maxAlpha three=" + maxThree.ToString("F2") + " two=" + maxTwo.ToString("F2")
			+ " one=" + maxOne.ToString("F2") + " fight=" + maxFight.ToString("F2")
			+ " getReadyMinY=" + minReadyY.ToString("F0"));
		Debug.Log("[PROBE] done");
	}
}
