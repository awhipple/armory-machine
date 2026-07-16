// The stat columns in a job's details are laid out with the SAME
// spread-to-fill formula as the upgrade buttons below them -- and that is an
// intentional alignment: the formula centers item i in slot i of an n-slot
// grid (pitch = width/n, independent of the item's own width), so with both
// views on n=3 the columns sat exactly over the buttons.
//
// The widescreen upgrades row (UpgradeOptionsWide.cs) changed the buttons' n
// to "all of them when they fit", so the stats must use the same n or the
// columns drift off the buttons on wide screens. This is the `partial` other
// half of Uken's StatsView; patch 15 makes the class partial and swaps its
// hardcoded 3 for StatSlots. On phones both compute 3 and nothing changes.
public partial class StatsView
{
	/// The slot count the sibling upgrades row is using -- the two views live
	/// on the same job panel (Stats sits under the panel's Details subtree).
	/// 3, the original grid, if there is no panel to align with.
	private int StatSlots
	{
		get
		{
			JobPanelView panel = GetComponentInParent<JobPanelView>(includeInactive: true);
			if (panel == null || panel.upgradeOptions == null)
			{
				return 3;
			}
			return panel.upgradeOptions.VisibleSlots;
		}
	}
}
