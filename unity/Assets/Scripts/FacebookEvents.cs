// Meta (Facebook) app events for measuring ads (Plugins/Android/BBFacebook.java). Installs, first opens and Google
// Play purchases are logged by the SDK itself; these are the game's own milestones. Builds without a Facebook
// client token have the SDK off and every call here does nothing. Nothing personal goes with an event: no name,
// no email, no player id.
using UnityEngine;

public static class FacebookEvents
{
    /// The first-game guide was finished.
    public static void Tutorial() => Log("tutorial", "", 0);
    /// Signed in with an account (google, apple, playgames).
    public static void Registration(string method) => Log("registration", string.IsNullOrEmpty(method) ? "google" : method, 0);
    /// A new player level.
    public static void Level(int level) => Log("level", level.ToString(), 0);
    /// A monthly title won (the id of the title).
    public static void Achievement(string id) => Log("achievement", id ?? "", 0);
    /// The ad-free subscription started.
    public static void Subscribe(string product) => Log("subscribe", product ?? "", 0);
    /// Coins spent on a skin (its id and price).
    public static void Spend(string skin, double coins) => Log("spend", skin ?? "", coins);

    static void Log(string kind, string text, double value)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (App.Recording) return;
        try
        {
            using (var p = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var a = p.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var c = new AndroidJavaClass("com.ahwa.extras.BBFacebook"))
                c.CallStatic("log", a, kind, text, value);
        }
        catch (System.Exception e) { Debug.Log("[facebook] " + e.Message); }
#else
        Debug.Log("[facebook] " + kind + " " + text + " " + value);
#endif
    }
}
