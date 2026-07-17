using UnityEngine;

// Settings on a brand-new file (community request, 2026-07-16). The SETTINGS
// button lives at the bottom of the Research page's scroll content, and the
// whole nav menu -- Research tab included -- only unlocks at the first heat
// threshold. Until then a fresh file has NO way to open settings (sound,
// dark mode, save import).
//
// Fix: while the nav menu is still locked, RE-PARENT the real button to the
// bottom-right of the always-active game area -- where the nav bar will later
// appear -- and put it back the moment the nav menu unlocks. Moving the real
// button (instead of cloning it) keeps everything wired for free: its click
// action (Initialize ran just before Install in Main's startup), its popup
// portal, and ToggleDarkMode's recoloring, which addresses the component
// wherever it lives.
//
// Install is called from Main's startup coroutine right before
// startupComplete, i.e. AFTER the save's unlocks were replayed -- so
// navMenu.gameObject.activeSelf already says whether this file is past the
// unlock, and a normal save never sees any of this. Battles also deactivate
// the nav menu, but combat is unreachable pre-nav and the watcher destroys
// itself at the first unlock, so it can never re-park the button later.
public static class DojoEarlySettings
{
	/// True while the button is parked on the main screen. ResearchController
	/// syncs the button's active state to the research page's visibility on
	/// every view refresh (that page is ALWAYS hidden pre-nav, so the sync
	/// switches an unpatched parked button straight back off); patch 16b makes
	/// both sync sites honor this flag.
	public static bool Parked;

	public static void Install(Main main)
	{
		if (main == null || main.navMenu == null || main.settingsButton == null)
		{
			return;
		}
		if (main.navMenu.gameObject.activeSelf)
		{
			return;   // past the unlock; the button stays on the Research page
		}
		DojoEarlySettingsWatcher watcher = main.settingsButton.gameObject.AddComponent<DojoEarlySettingsWatcher>();
		watcher.Park(main);
		Debug.Log("[dojo] early settings button parked (nav menu still locked)");
	}
}

public class DojoEarlySettingsWatcher : MonoBehaviour
{
	private Main main;

	private Transform originalParent;
	private int originalSiblingIndex;
	private Vector2 originalAnchorMin;
	private Vector2 originalAnchorMax;
	private Vector2 originalPivot;
	private Vector2 originalAnchoredPosition;
	private Vector2 originalSizeDelta;

	public void Park(Main main)
	{
		this.main = main;
		RectTransform rectTransform = (RectTransform)base.transform;
		originalParent = rectTransform.parent;
		originalSiblingIndex = rectTransform.GetSiblingIndex();
		originalAnchorMin = rectTransform.anchorMin;
		originalAnchorMax = rectTransform.anchorMax;
		originalPivot = rectTransform.pivot;
		originalAnchoredPosition = rectTransform.anchoredPosition;
		originalSizeDelta = rectTransform.sizeDelta;
		// The nav menu's parent hosts the bar on every page, so it is active the
		// whole session; appending last also draws the button above page content.
		rectTransform.SetParent(main.navMenu.transform.parent, worldPositionStays: false);
		rectTransform.anchorMin = new Vector2(1f, 0f);
		rectTransform.anchorMax = new Vector2(1f, 0f);
		rectTransform.pivot = new Vector2(1f, 0f);
		rectTransform.anchoredPosition = new Vector2(-15f, 15f);
		rectTransform.sizeDelta = originalSizeDelta;
		// ResearchController has already synced the button off by now (its page
		// is hidden); flag first so its next sync leaves us alone, then wake the
		// button up -- an inactive GameObject also never runs this watcher.
		DojoEarlySettings.Parked = true;
		base.gameObject.SetActive(true);
		DumpState("parked");
	}

	private void OnDestroy()
	{
		// Covers both the normal restore and a scene teardown (Reset Progress
		// reloads the scene; statics survive it).
		DojoEarlySettings.Parked = false;
	}

	private int frames;

	/// Diagnostic: the park is asserted headlessly, but "parked" and "visible"
	/// are different claims -- log where the button actually ended up.
	private void DumpState(string when)
	{
		System.Text.StringBuilder sb = new System.Text.StringBuilder("[dojo] early settings ");
		sb.Append(when);
		sb.Append(": activeInHierarchy=").Append(base.gameObject.activeInHierarchy);
		sb.Append(" worldPos=").Append(base.transform.position.ToString("F1"));
		sb.Append(" scale=").Append(base.transform.lossyScale.ToString("F2"));
		for (Transform t = base.transform; t != null; t = t.parent)
		{
			sb.Append(" | ").Append(t.name);
			if (!t.gameObject.activeSelf)
			{
				sb.Append("(OFF)");
			}
		}
		Debug.Log(sb.ToString());
	}

	private void Update()
	{
		if (main == null || main.navMenu == null)
		{
			Object.Destroy(this);
			return;
		}
		if (++frames == 90)
		{
			DumpState("state@90f");
		}
		if (!main.navMenu.gameObject.activeSelf)
		{
			return;   // still locked; keep the button parked
		}
		RectTransform rectTransform = (RectTransform)base.transform;
		rectTransform.SetParent(originalParent, worldPositionStays: false);
		rectTransform.SetSiblingIndex(originalSiblingIndex);
		rectTransform.anchorMin = originalAnchorMin;
		rectTransform.anchorMax = originalAnchorMax;
		rectTransform.pivot = originalPivot;
		rectTransform.anchoredPosition = originalAnchoredPosition;
		rectTransform.sizeDelta = originalSizeDelta;
		Debug.Log("[dojo] early settings button restored to the Research page (nav menu unlocked)");
		Object.Destroy(this);
	}
}
