// Ads for Board Battles through Unity LevelPlay (mediation): for every ad, the networks connected on the LevelPlay
// dashboard (ironSource Ads, Unity Ads, and later AdMob or Meta) bid, and the best paying one shows. Two ad units:
// an interstitial between games, and a rewarded video for coins. The game is for players 16 and over, so ads may be
// personalised (the app is "not child-directed" on LevelPlay; the advertising ID is in the manifest).
// The game calls these from C# (Scripts/Ads.cs); results come back as UnitySendMessage("Board Battles", "OnAdEvent", …):
//   inter_closed          the interstitial is gone (shown, or there was none to show)
//   reward_earned         the player watched the rewarded video to the end
//   reward_closed         the rewarded video is gone (earned or not)
//   reward_unavailable    no rewarded video could be shown
package com.ahwa.ads;

import android.app.Activity;

import com.unity3d.mediation.LevelPlay;
import com.unity3d.mediation.LevelPlayAdError;
import com.unity3d.mediation.LevelPlayAdInfo;
import com.unity3d.mediation.LevelPlayConfiguration;
import com.unity3d.mediation.LevelPlayInitError;
import com.unity3d.mediation.LevelPlayInitListener;
import com.unity3d.mediation.LevelPlayInitRequest;
import com.unity3d.mediation.interstitial.LevelPlayInterstitialAd;
import com.unity3d.mediation.interstitial.LevelPlayInterstitialAdListener;
import com.unity3d.mediation.rewarded.LevelPlayReward;
import com.unity3d.mediation.rewarded.LevelPlayRewardedAd;
import com.unity3d.mediation.rewarded.LevelPlayRewardedAdListener;
import com.unity3d.player.UnityPlayer;

public class BBAds {
    static String go = "Board Battles", interId = "", rewardId = "", appKey = "", lastError = "";
    static boolean started, initializing, testMode, earned;
    static LevelPlayInterstitialAd inter;
    static LevelPlayRewardedAd reward;

    static void send(String what) { try { UnityPlayer.UnitySendMessage(go, "OnAdEvent", what); } catch (Throwable ignored) { } }
    static void fail(String why) { lastError = why; send("error:" + why); }

    /** Why the last ad couldn't load or start (shown to the player with "not ready", to find the cause). */
    public static String lastError() { return lastError; }

    /** key: the LevelPlay app key; interstitialId / rewardedId: the two ad unit ids from the LevelPlay dashboard. */
    public static void init(String gameObject, String key, String interstitialId, String rewardedId, boolean test) {
        go = gameObject; appKey = key == null ? "" : key; interId = interstitialId == null ? "" : interstitialId;
        rewardId = rewardedId == null || rewardedId.isEmpty() ? interId : rewardedId; testMode = test;
        start();
    }

    static void start() {
        if (started || initializing) return;
        if (appKey.isEmpty()) { fail("no app key"); return; }
        initializing = true;
        final Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> {
            try {
                LevelPlayInitRequest req = new LevelPlayInitRequest.Builder(appKey).build();
                LevelPlay.init(a.getApplicationContext(), req, new LevelPlayInitListener() {
                    public void onInitSuccess(LevelPlayConfiguration c) {
                        started = true; initializing = false; lastError = "";
                        a.runOnUiThread(() -> { makeAds(); loadInter(); loadReward(); });
                    }
                    public void onInitFailed(LevelPlayInitError e) { initializing = false; fail("init " + e); }
                });
            } catch (Throwable t) { initializing = false; fail(String.valueOf(t)); }
        });
    }

    static void makeAds() {
        if (inter == null && !interId.isEmpty()) {
            inter = new LevelPlayInterstitialAd(interId);
            inter.setListener(new LevelPlayInterstitialAdListener() {
                public void onAdLoaded(LevelPlayAdInfo i) { }
                public void onAdLoadFailed(LevelPlayAdError e) { lastError = "load " + e; }
                public void onAdDisplayed(LevelPlayAdInfo i) { }
                public void onAdDisplayFailed(LevelPlayAdError e, LevelPlayAdInfo i) { send("inter_closed"); loadInter(); }
                public void onAdClicked(LevelPlayAdInfo i) { }
                public void onAdClosed(LevelPlayAdInfo i) { send("inter_closed"); loadInter(); }
                public void onAdInfoChanged(LevelPlayAdInfo i) { }
            });
        }
        if (reward == null && !rewardId.isEmpty()) {
            reward = new LevelPlayRewardedAd(rewardId);
            reward.setListener(new LevelPlayRewardedAdListener() {
                public void onAdLoaded(LevelPlayAdInfo i) { }
                public void onAdLoadFailed(LevelPlayAdError e) { lastError = "load " + e; }
                public void onAdDisplayed(LevelPlayAdInfo i) { earned = false; }
                public void onAdDisplayFailed(LevelPlayAdError e, LevelPlayAdInfo i) { lastError = "show " + e; send("reward_unavailable"); loadReward(); }
                public void onAdClicked(LevelPlayAdInfo i) { }
                public void onAdRewarded(LevelPlayReward r, LevelPlayAdInfo i) { if (!earned) { earned = true; send("reward_earned"); } }
                public void onAdClosed(LevelPlayAdInfo i) { send("reward_closed"); loadReward(); }
                public void onAdInfoChanged(LevelPlayAdInfo i) { }
            });
        }
    }

    /** LevelPlay asks for consent through the networks' own flows where needed: no separate settings button. */
    public static boolean privacyOptionsRequired() { return false; }
    public static void showPrivacyOptions() { }

    static void loadInter() { try { if (started && inter != null && !inter.isAdReady()) inter.loadAd(); } catch (Throwable t) { lastError = "load " + t; } }
    static void loadReward() { try { if (started && reward != null && !reward.isAdReady()) reward.loadAd(); } catch (Throwable t) { lastError = "load " + t; } }

    public static boolean interstitialReady() { try { return started && inter != null && inter.isAdReady(); } catch (Throwable t) { return false; } }
    public static boolean rewardedReady() { try { return started && reward != null && reward.isAdReady(); } catch (Throwable t) { return false; } }

    public static void showInterstitial() {
        final Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> {
            if (!interstitialReady()) { send("inter_closed"); loadInter(); return; }
            try { inter.showAd(a); } catch (Throwable t) { lastError = "show " + t; send("inter_closed"); loadInter(); }
        });
    }

    /** The rewarded video (the coins come from the server once the game reports it watched, with its ticket). */
    public static void showRewarded(final String userId, final String ticket) {
        // not loaded yet (just started, or the last load failed): start (again) and wait for it up to ten seconds
        if (!rewardedReady()) {
            start(); loadReward();
            final android.os.Handler h = new android.os.Handler(android.os.Looper.getMainLooper());
            final long until = System.currentTimeMillis() + 10_000;
            h.post(new Runnable() { @Override public void run() {
                if (rewardedReady()) { showRewardedNow(); return; }
                if (System.currentTimeMillis() > until) { send("reward_unavailable"); return; }
                h.postDelayed(this, 400);
            } });
            return;
        }
        showRewardedNow();
    }

    static void showRewardedNow() {
        final Activity a = UnityPlayer.currentActivity;
        a.runOnUiThread(() -> {
            if (!rewardedReady()) { send("reward_unavailable"); loadReward(); return; }
            try { earned = false; reward.showAd(a); } catch (Throwable t) { lastError = "show " + t; send("reward_unavailable"); loadReward(); }
        });
    }
}
