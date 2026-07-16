using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Combat hotkeys: Q W E / A S D fire the six loadout slots. A community ask --
// on desktop the skill buttons are far apart, and combat is the one part of the
// game that wants fast repeated input.
//
// This is the `partial` other half of Uken's BattlePlayerSkillsView (the in-
// battle grid; patch_project.sh adds the word `partial` there and nothing else).
// The layout this maps is fixed by the game itself: MAX_SLOTS = 6 (PlayerSkills)
// rendered 3 per row (BattleSkillsCollectionView), row-major in slot order, and
// empty slots keep their index in `buttons` -- so key i always means slot i,
// mirroring the physical key rows. NOTE: this is why the dojo debug-speed key
// is backtick, not D (DojoFileSave.jslib) -- D is slot 6.
//
// Scoping is structural, not checked: this component's Update only runs while
// the skills grid is active in the hierarchy, and NavMenuView / CombatView-
// Controller SetActive(false) the whole battle view whenever the player is on
// another page or the stage-select screen. No key can fire a skill you can't
// see. Firing goes through BattleSkillButton.OnClick(), byte-for-byte the tap
// path: click sound, UseSkill validation (cooldown/ammo), cooldown reset only
// on success.
//
// The key letters are drawn in each button's top-left corner, but only where a
// keyboard is plausible: Application.isMobilePlatform is true in mobile
// browsers on WebGL, and phones keep the untouched original look. The keys
// themselves stay bound everywhere -- without a keyboard they are inert.
//
// This file also clamps the grid's WIDTH. The scene's "Skills" container is
// stretch-anchored edge-to-edge, which on a phone (the only screen this game
// ever shipped to) is the 720-wide design minus insets -- but the canvas
// scales by height, so a 16:9 desktop window stretches the same container to
// ~2200 reference px and scatters the three columns across the screen. Cap it
// at the phone-design width, centered, whenever it comes out wider.
public partial class BattlePlayerSkillsView
{
	// The design width the grid was laid out for: the 720x1280 reference canvas
	// minus the BattlePlayer panel's 40px of insets. Phones land at or under
	// this, so they are never touched.
	private const float GRID_MAX_WIDTH = 680f;

	private static readonly KeyCode[] HOTKEYS =
	{
		KeyCode.Q, KeyCode.W, KeyCode.E,   // top row:    slots 1 2 3
		KeyCode.A, KeyCode.S, KeyCode.D,   // bottom row: slots 4 5 6
	};

	private static readonly string[] HOTKEY_LABELS = { "Q", "W", "E", "A", "S", "D" };

	// The buttons list this component last labeled. Initialize() replaces the
	// list wholesale each battle, so reference identity is the rebuild signal.
	private List<BattleSkillButton> hotkeyLabeledButtons;

	private void Update()
	{
		if (buttons == null)
		{
			return;
		}
		ClampGridWidth();
		EnsureHotkeyLabels();
		int n = Mathf.Min(buttons.Count, HOTKEYS.Length);
		for (int i = 0; i < n; i++)
		{
			if (buttons[i] != null && Input.GetKeyDown(HOTKEYS[i]))
			{
				buttons[i].OnClick();
			}
		}
	}

	/// Re-anchor the grid to a centered fixed-width column when the stretch
	/// anchors hand it more than the phone-design width. Checked every frame
	/// (it is two float reads): once clamped the anchors are a point, so the
	/// rect can never exceed the cap again -- the check only fires after a
	/// too-wide first frame or a live window resize. The buttons lay themselves
	/// out against this rect's left/center/right anchors, so they follow
	/// automatically; nothing else in the scene is anchored to "Skills".
	private void ClampGridWidth()
	{
		RectTransform rectTransform = (RectTransform)base.transform;
		if (rectTransform.rect.width <= GRID_MAX_WIDTH)
		{
			return;
		}
		rectTransform.anchorMin = new Vector2(0.5f, rectTransform.anchorMin.y);
		rectTransform.anchorMax = new Vector2(0.5f, rectTransform.anchorMax.y);
		rectTransform.sizeDelta = new Vector2(GRID_MAX_WIDTH, rectTransform.sizeDelta.y);
		rectTransform.anchoredPosition = new Vector2(0f, rectTransform.anchoredPosition.y);
	}

	/// Stamp each button with its key letter, once per battle. Runs on the first
	/// Update after Initialize() built the grid (Initialize is synchronous, so
	/// the list is always complete by then), and being added last, the label
	/// renders above the cooldown/casting fills.
	private void EnsureHotkeyLabels()
	{
		if (Application.isMobilePlatform)
		{
			return;   // no keyboard, no clutter -- phones keep the original look
		}
		if (object.ReferenceEquals(hotkeyLabeledButtons, buttons))
		{
			return;
		}
		hotkeyLabeledButtons = buttons;
		for (int i = 0; i < buttons.Count && i < HOTKEY_LABELS.Length; i++)
		{
			BattleSkillButton battleSkillButton = buttons[i];
			if (battleSkillButton == null)
			{
				continue;
			}
			// Clone the button's own name Text so font and color (both themes --
			// dark mode never recolors these buttons) always match, then shrink
			// it into the corner.
			Text label = Object.Instantiate(battleSkillButton.skillName, battleSkillButton.transform);
			label.gameObject.name = "Hotkey Label";
			label.text = HOTKEY_LABELS[i];
			label.fontSize = 22;
			label.resizeTextForBestFit = false;
			label.alignment = TextAnchor.UpperLeft;
			label.raycastTarget = false;
			Color color = label.color;
			label.color = new Color(color.r, color.g, color.b, 0.55f);
			RectTransform rectTransform = label.rectTransform;
			rectTransform.anchorMin = new Vector2(0f, 1f);
			rectTransform.anchorMax = new Vector2(0f, 1f);
			rectTransform.pivot = new Vector2(0f, 1f);
			rectTransform.sizeDelta = new Vector2(44f, 30f);
			rectTransform.anchoredPosition = new Vector2(10f, -8f);
		}
	}
}
