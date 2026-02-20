using UnityEngine;
using UnityEngine.Advertisements;

public class AdManager : MonoBehaviour, IUnityAdsInitializationListener, IUnityAdsLoadListener, IUnityAdsShowListener
{
    private string gameId = "6029577";
    private bool testMode = false;
    private string bannerAdUnitId = "Banner_Android";
    private string rewardedAdUnitId = "Rewarded_Android";

    void Start()
    {
        Advertisement.Initialize(gameId, testMode, this);
    }

    public void OnInitializationComplete()
    {
        Debug.Log("Unity Ads initialization complete.");
        ShowBanner();
        LoadRewardedAd();
    }

    public void OnInitializationFailed(UnityAdsInitializationError error, string message)
    {
        Debug.LogError($"Unity Ads Initialization Failed: {error} - {message}");
    }

    // BANNER AD METHODS
    public void ShowBanner()
    {
        Advertisement.Banner.SetPosition(BannerPosition.BOTTOM_CENTER);
        Advertisement.Banner.Load(bannerAdUnitId, new BannerLoadOptions
        {
            loadCallback = OnBannerLoaded,
            errorCallback = OnBannerError
        });
    }

    void OnBannerLoaded()
    {
        Debug.Log("Banner loaded successfully.");
        Advertisement.Banner.Show(bannerAdUnitId);
    }

    void OnBannerError(string message)
    {
        Debug.LogError($"Banner Error: {message}");
        Invoke(nameof(ShowBanner), 5f);
    }

    public void HideBanner()
    {
        Advertisement.Banner.Hide();
    }

    // REWARDED AD METHODS
    public void LoadRewardedAd()
    {
        Advertisement.Load(rewardedAdUnitId, this);
    }

    public void ShowRewardedAd()
    {
        Advertisement.Show(rewardedAdUnitId, this);
    }

    // IUnityAdsLoadListener callbacks
    public void OnUnityAdsAdLoaded(string placementId)
    {
        Debug.Log($"Ad Loaded: {placementId}");
    }

    public void OnUnityAdsFailedToLoad(string placementId, UnityAdsLoadError error, string message)
    {
        Debug.LogError($"Ad Failed to Load: {placementId} - {error} - {message}");

        if (placementId == rewardedAdUnitId)
        {
            Invoke(nameof(LoadRewardedAd), 5f);
        }
    }

    // IUnityAdsShowListener callbacks
    public void OnUnityAdsShowComplete(string placementId, UnityAdsShowCompletionState showCompletionState)
    {
        if (placementId == rewardedAdUnitId && showCompletionState == UnityAdsShowCompletionState.COMPLETED)
        {
            GiveRewardToPlayer();
        }
        LoadRewardedAd(); // Load next ad
    }

    public void OnUnityAdsShowFailure(string placementId, UnityAdsShowError error, string message)
    {
        Debug.LogError($"Ad Show Failed: {placementId} - {error} - {message}");
        LoadRewardedAd();
    }

    public void OnUnityAdsShowStart(string placementId)
    {
        Debug.Log($"Ad Show Start: {placementId}");
    }

    public void OnUnityAdsShowClick(string placementId)
    {
        Debug.Log($"Ad Clicked: {placementId}");
    }

    // Reward logic
    private void GiveRewardToPlayer()
    {
        // Add your reward here:
        // PlayerPrefs.SetInt("Coins", PlayerPrefs.GetInt("Coins") + 100);

        Debug.Log("Player received reward!");
    }

    
}