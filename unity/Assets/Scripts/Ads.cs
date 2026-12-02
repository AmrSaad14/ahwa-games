// Ads through Unity LevelPlay (Plugins/Android/BBAds.java): an interstitial after a game when you play again, and the same skippable
// ad for coins (watched to the end: the coins). Ads may be personalised (players are 16 and over) and are closable
// after 5 seconds (see BBAds.java). The game id and ad units come from Resources/AdsConfig.json (written at build time
// from the UNITY_ADS_* settings; test ads until UNITY_ADS_TEST is 0). No game id: no ads. Off the phone there are no
// real ads: the game's own short spot stands in for the coins ad, and the interstitial is skipped.
using System;
using System.Collections.Generic;
using UnityEngine;

public static class Ads
{
    static bool started;
    static Action interDone;
    static Action<bool> rewardDone;
    static bool earned;

    public static bool Available
    {
        get
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            return started;
#else
            return false;
#endif
        }
    }

    /// Ads are offered at all: everywhere but the browser.
    public static bool Offered
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return false;
#else
            return true;
#endif
        }
    }

    public static void Begin()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (started) return;
        try
        {
            var cfg = Resources.Load<TextAsset>("AdsConfig");
            var d = cfg != null ? Json.Parse(cfg.text) as Dictionary<string, object> : null;
            string game = d?.Str("game") ?? "", inter = d?.Str("interstitial") ?? "", reward = d?.Str("rewarded") ?? "";
            bool test = d == null || d.Bool("test");
            if (string.IsNullOrEmpty(game)) { Debug.Log("[ads] no LevelPlay app key in this build: ads are off"); return; }
            using (var c = new AndroidJavaClass("com.ahwa.ads.BBAds")) c.CallStatic("init", "Board Battles", game, inter, reward, test);
            started = true;
            Debug.Log("[ads] started");
        }
        catch (Exception e) { Debug.Log("[ads] not available: " + e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
        if (started) return;
        // the iPhone: Apple's tracking question first (once), then LevelPlay with the iPhone app's own key and ad units
        if (IOS.BBiOS_TrackingState() == 0 && !askedTracking) { askedTracking = true; IOS.BBiOS_AskTracking(); return; }   // OnTracking starts the ads
        var cfg = Resources.Load<TextAsset>("AdsConfig");
        var d = cfg != null ? Json.Parse(cfg.text) as Dictionary<string, object> : null;
        string game = d?.Str("iosGame") ?? "", inter = d?.Str("iosInterstitial") ?? "", reward = d?.Str("iosRewarded") ?? "";
        if (string.IsNullOrEmpty(game)) { Debug.Log("[ads] no LevelPlay iPhone app key in this build: ads are off"); return; }
        started = IOS.BBAds_Init(game, inter, reward);
        Debug.Log("[ads] " + (started ? "started" : "not in this build: " + IOS.BBAds_LastError()));
#endif
    }
#if UNITY_IOS && !UNITY_EDITOR
    static bool askedTracking;
#endif
    /// The tracking question was answered (iPhone): the ads start now, personalised only when allowed.
    public static void OnTracking(string status) { Debug.Log("[ads] tracking " + status); Begin(); }

    /// Players where the law asks for it (EU, UK) can change their ad privacy choice from Settings.
    public static bool PrivacyOptionsRequired
    {
        get
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var c = new AndroidJavaClass("com.ahwa.ads.BBAds")) return c.CallStatic<bool>("privacyOptionsRequired"); }
            catch (Exception) { }
#endif
            return false;
        }
    }
    public static void ShowPrivacyOptions() => Call("showPrivacyOptions");

    static bool Call(string method, params object[] args)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try { using (var c = new AndroidJavaClass("com.ahwa.ads.BBAds")) c.CallStatic(method, args); return true; }
        catch (Exception e) { Debug.Log("[ads] " + method + ": " + e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
        if (method == "showInterstitial") { IOS.BBAds_ShowInterstitial(); return true; }
        if (method == "showRewarded") { IOS.BBAds_ShowRewarded(); return true; }
#endif
        return false;
    }

    /// One full-screen ad in every `Every` games (the control room sets it; 0: none): the 1st game shows it, the
    /// 2nd doesn't, the 3rd does… A game finished or left counts. The count is kept across restarts.
    public static int Every = 2;
    public static void BetweenGames(Action done)
    {
        int n = PlayerPrefs.GetInt("ads.games", 0);
        PlayerPrefs.SetInt("ads.games", n + 1); PlayerPrefs.Save();
        bool show = Every > 0 && n % Every == 0;
        Debug.Log($"[ads] game {n + 1}: {(show ? "an ad" : "no ad")} (1 in {Every})");
        if (show) Interstitial(done); else done?.Invoke();
    }

    /// The between-games ad, then `done` (straight away when there is no ad to show).
    public static void Interstitial(Action done)
    {
        if (!Available || !Call("showInterstitial")) { done?.Invoke(); return; }
        interDone = done;
        Sfx.Pause(true);
    }

    /// The rewarded video; `done(true)` if it was watched to the end.
    public static void Rewarded(string userId, string ticket, Action<bool> done)
    {
        if (!Available || !Call("showRewarded", userId ?? "", ticket ?? "")) { done?.Invoke(false); return; }
        earned = false; rewardDone = done; Unavailable = false;
        Sfx.Pause(true);
    }

    /// The last ad couldn't be shown at all (not loaded, or the network said no), and why.
    public static bool Unavailable { get; private set; }
    public static string LastError
    {
        get
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var c = new AndroidJavaClass("com.ahwa.ads.BBAds")) return c.CallStatic<string>("lastError"); }
            catch (Exception) { }
#elif UNITY_IOS && !UNITY_EDITOR
            return IOS.BBAds_LastError();
#endif
            return "";
        }
    }

    /// From Java, through App.OnAdEvent.
    public static void OnEvent(string e)
    {
        Debug.Log("[ads] " + e);
        switch (e)
        {
            case "inter_closed":
                Sfx.Pause(false);
                var d = interDone; interDone = null; d?.Invoke();
                break;
            case "reward_earned": earned = true; break;
            case "reward_closed":
            case "reward_unavailable":
                if (e == "reward_unavailable") Unavailable = true;
                Sfx.Pause(false);
                var r = rewardDone; rewardDone = null; r?.Invoke(e == "reward_closed" && earned);
                break;
        }
    }
}
