// Buying with real money through Google Play: the season pass (299 EGP), the double-win boosts (49 and 89 EGP),
// the starter pack (35), the Andalusian skin set (129), the café stickers (29), the ad-free month and VIP (249).
// Google Play takes the payment (Plugins/Android/BBBilling.java); the app sends the purchase token to the
// server, which checks it with Google and credits it exactly once ("bought"); then the purchase is finished on
// the phone (consumed, or acknowledged for the subscription). Products are set up in the Play Console with
// these ids: season_pass, boost_win2x_5, boost_win2x_10, starter_pack, bundle_andalus, stickers_cafe (one-time,
// consumable), no_ads_monthly and vip_monthly (subscriptions). Coins are not sold.
// On the iPhone the App Store takes the payment (Plugins/iOS/BBStore.swift, StoreKit 2) with the same product ids;
// the token is "apple:<transactionId>" and Apple's signed transaction goes with it for the server to check.
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public static class Billing
{
    public const string NoAds = "no_ads_monthly", Vip = "vip_monthly";
    static bool Sub(string product) => product == NoAds || product == Vip;   // subscriptions (the rest are one-time and used up)
    static string uid;
    static readonly HashSet<string> sent = new HashSet<string>();

    /// Who is playing (the server's user id): purchases carry a tag made from it, so only this account is credited.
    public static void SetUser(string id)
    {
        bool first = string.IsNullOrEmpty(uid) && !string.IsNullOrEmpty(id);
        uid = id;
        if (first) Restore();   // anything paid for last time but not credited yet
    }
    /// The purchase's account mark on the iPhone: the same MD5 written as a UUID (StoreKit wants a UUID).
    static string Uuid() { var h = Tag(); return h.Substring(0, 8) + "-" + h.Substring(8, 4) + "-" + h.Substring(12, 4) + "-" + h.Substring(16, 4) + "-" + h.Substring(20); }
    static string Tag()
    {
        using (var md5 = MD5.Create())
        {
            var h = md5.ComputeHash(Encoding.UTF8.GetBytes(uid ?? ""));
            var sb = new StringBuilder(); foreach (var b in h) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    public static void Buy(string product)
    {
        var app = App.I;
        if (string.IsNullOrEmpty(uid)) { app?.Toast(Loc.T("استنى لحد ما تتصل بالسيرفر")); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
        try { using (var c = new AndroidJavaClass("com.ahwa.extras.BBBilling")) c.CallStatic("buy", Activity(), product, Sub(product), Tag()); }
        catch (System.Exception e) { Debug.Log("[billing] " + e.Message); app?.Toast(Loc.T("الشراء مش متاح دلوقتي")); }
#elif UNITY_IOS && !UNITY_EDITOR
        IOS.BBStore_Buy(product, Uuid());
#elif UNITY_WEBGL && !UNITY_EDITOR
        // the browser: purchases are made in the app, on the same account
        app?.Toast(Loc.T("الشراء من التطبيق: نزّله وادخل بنفس الحساب"), 4f);
        Application.OpenURL("https://play.google.com/store/apps/details?id=com.ahwa.boardbattles");
#else
        app?.Toast(Loc.T("الشراء من التطبيق على الموبايل بس"));
#endif
    }

    /// "Get my purchases back" (iPhone): anything paid and not yet credited, and the subscriptions in force.
    public static void RestoreNow() { if (!string.IsNullOrEmpty(uid)) Restore(); }

    static void Restore()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try { using (var c = new AndroidJavaClass("com.ahwa.extras.BBBilling")) c.CallStatic("restore", Activity()); }
        catch (System.Exception e) { Debug.Log("[billing] " + e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
        IOS.BBStore_Restore();
#endif
    }

    /// Google Play says it's paid: ask the server to check it and credit it.
    /// (iPhone: "product|apple:<id>|<Apple's signed transaction>".)
    public static void OnPurchase(string value)
    {
        int bar = value.IndexOf('|'); if (bar <= 0) return;
        string product = value.Substring(0, bar), token = value.Substring(bar + 1), jws = null;
        int bar2 = token.IndexOf('|');
        if (bar2 > 0) { jws = token.Substring(bar2 + 1); token = token.Substring(0, bar2); }
        Debug.Log("[billing] paid " + product);
        sent.Add(token);
        var m = new Dictionary<string, object> { ["t"] = "buy", ["product"] = product, ["token"] = token };
        if (jws != null) m["jws"] = jws;
        App.I?.Send(m);
    }

    /// A subscription seen again (each start, to keep its paid-until date current) is credited quietly.
    static bool Known(string token)
    {
        string key = "billing.done." + token.GetHashCode().ToString("x");
        if (PlayerPrefs.GetInt(key, 0) == 1) return true;
        PlayerPrefs.SetInt(key, 1); PlayerPrefs.Save();
        return false;
    }

    /// The server credited it: finish it on the phone, and say so.
    public static void OnBought(Dictionary<string, object> m)
    {
        string product = m.Str("product"), token = m.Str("token");
#if UNITY_ANDROID && !UNITY_EDITOR
        try { using (var c = new AndroidJavaClass("com.ahwa.extras.BBBilling")) c.CallStatic("finish", Activity(), token, !Sub(product)); }
        catch (System.Exception e) { Debug.Log("[billing] " + e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
        if (token.StartsWith("apple:")) IOS.BBStore_Finish(token.Substring(6));
#endif
        var app = App.I; if (app == null) return;
        if (Sub(product) && Known(token)) return;
        if (product == "season_pass") app.Toast(Loc.T("المميز اتفتح! الموسم كله بقى ليك"));
        else if (product == Vip) { FacebookEvents.Subscribe(product); Sfx.Chime(); app.Toast(Loc.T("أهلاً بيك في VIP! مفيش إعلانات، ومضاعف كوينز كل أسبوع في المخزن"), 4f); }
        else if (product == "starter_pack") { Sfx.Coins(); app.Toast(Loc.T("عرض البداية بقى بتاعك: الدومينو في مجموعتك والمضاعف في المخزن"), 4f); }
        else if (product.StartsWith("bundle_")) { Sfx.Coins(); app.Toast(Loc.T("الطقم بقى بتاعك! البسه من المخزن"), 4f); }
        else if (product.StartsWith("stickers_")) { Sfx.Coins(); app.Toast(Loc.T("الملصقات الجديدة بقت عندك على الترابيزة"), 4f); }
        else if (product.StartsWith("boost_")) { Sfx.Coins(); app.Toast(Loc.T("المضاعف اتحط في المخزن. شغّله من المتجر وقت ما تحب"), 4f); }
        else if (product == NoAds) { FacebookEvents.Subscribe(product); app.Toast(Loc.T("مفيش إعلانات خلاص، استمتع")); }
        else if (m.Num("coins") > 0) { app.Toast("+" + Loc.Short((long)m.Num("coins"))); Sfx.Coins(); }
    }

    public static void OnFailed(Dictionary<string, object> m)
    {
        string code = m.Str("code");
        Debug.Log("[billing] refused: " + code);
        App.I?.Toast(Loc.T(code == "purchases_off" ? "الشراء لسه مش شغال على السيرفر" : code == "purchase_pending" ? "الدفع لسه بيتأكد، هيوصلك أول ما يخلص" : "الشراء ما تمش، محدش خصم منك حاجة"));
    }

    public static void OnError(string code)
    {
        Debug.Log("[billing] " + code);
        if (code == "cancelled") return;
        App.I?.Toast(Loc.T(code == "pending" ? "الدفع لسه بيتأكد، هيوصلك أول ما يخلص" : code == "no_product" ? "المنتج ده لسه مش متاح في المتجر" : "الشراء مش متاح دلوقتي"));
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject Activity()
    {
        using (var p = new AndroidJavaClass("com.unity3d.player.UnityPlayer")) return p.GetStatic<AndroidJavaObject>("currentActivity");
    }
#endif
}
