using System;

// Replaces the original, which drove Unity Ads + the SimpleCrossPromo SDK.
// SimpleCrossPromo throws "Platform not supported: WebGLPlayer" during Awake
// and halts the program; neither SDK belongs in a free, non-commercial build.
//
// JobData.isAdJob gates some jobs behind a rewarded-video watch. The ad was the
// monetization, not the content, so the reward is granted immediately.
public class AdsController
{
    private readonly Action onComplete;

    public bool IsAdReady => true;

    public AdsController(Action onComplete, Action onSkipped, Action onFailed)
    {
        this.onComplete = onComplete;
    }

    public void ShowRewardedAd()
    {
        onComplete?.Invoke();
    }

    public void CheckForReadyAds()
    {
    }
}
