// Replaces the original, which posted player events to Uken's Analog service
// (events.uken.com) and the Adjust attribution SDK. Both are dead endpoints for
// a studio that walked away in 2017, and neither belongs in a revival.
//
// The public surface is preserved so Main / JobUpgrade / ResearchTopic keep
// compiling. LogAdStart / LogAdResponse are gone: only the old AdsController
// called them.
public class AnalyticsController
{
    public static void SetLoggingPrevention(bool status) { }

    public static void LogJobUpgradePurchase(ResourceType jobName, JobUpgradeType upgradeType,
        float nextUpgradeValue, int upgradeLevel, float upgradeCost, ResourceType upgradeResource) { }

    public static void LogSkillStorePurchase(string storeName, int storeIncrement, string skillName,
        float upgradeCost, ResourceType upgradeResource) { }

    public static void LogResearchPurchase(string researchName, int researchIncrement,
        float upgradeCost, ResourceType upgradeResource) { }

    public static void LogCombat(CombatLog combatLog) { }

    public static void LogPrestige(int prestigeLevel, int prestigeCherries, int pastCherries) { }

    public static void LogProgressReset() { }

    public static void LogInstall() { }

    public static void LogAppOpen() { }

    public static void LogCombatUnlock() { }
}
