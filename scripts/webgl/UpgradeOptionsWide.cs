using UnityEngine;
using Game.Extensions;

// Widescreen upgrades row (community request, 2026-07-16): show ALL of a job's
// upgrades on one line when they fit, instead of a 3-wide window with paging
// arrows.
//
// This is the `partial` other half of Uken's UpgradeOptionsView
// (patch_project.sh makes the class partial and swaps its three hardcoded 3s
// for VisibleSlots -- window size, scroll-position count, spacing divisor).
// The game's own spread-to-fill spacing formula is kept, just divided by the
// slot count, so the row keeps today's visual idiom; and when everything fits,
// scrollPositions computes to 0 and the existing arrow logic hides the arrows
// with no new UI code.
//
// The width is the platform gate: at phone width only 3 fit, so this computes
// 3 and the view behaves byte-for-byte like the original. No mobile check.
public partial class UpgradeOptionsView
{
	// The gap the fit test assumes between buttons -- the original scroller's
	// own spacing (scrollAmount 221 = 191 button + 30 gap).
	private const float UPGRADE_MIN_GAP = 30f;

	/// How many upgrade buttons this view should show at once: every one of
	/// them when the row is wide enough, never fewer than the original 3.
	/// Reads live sizes on every call -- the container's width isn't valid
	/// until a frame after Initialize (why the original defers
	/// RepositionUpgrades by 0.1s), so this must not be cached.
	/// Internal: the job panel's StatsView lays its columns out on the same
	/// slot grid and must read the same number (StatsViewWide.cs).
	internal int VisibleSlots
	{
		get
		{
			if (job == null)
			{
				return 3;
			}
			float width = base.gameObject.GetRectTransform().rect.width;
			float buttonWidth = upgradePrefab.GetRectTransform().rect.width;
			if (width <= 0f || buttonWidth <= 0f)
			{
				return 3;
			}
			int fit = Mathf.FloorToInt((width + UPGRADE_MIN_GAP) / (buttonWidth + UPGRADE_MIN_GAP));
			return Mathf.Clamp(job.GetTotalJobUpgrades(), 3, Mathf.Max(3, fit));
		}
	}
}
