// The home screen's menus, over the café: the shop, the leaderboard, how to play, settings (sound, vibration,
// language, account), the "watch an ad for 5,000 coins" button, the language switch and Google sign-in.
// Everything talks to the same server as the web app: lb, buySkin / equipSkin, adStart / adWatched,
// ticket (Google), logout.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class Menus : MonoBehaviour
{
    App app;
    Canvas canvas;
    RectTransform open;                 // the panel showing now (null: none)
    Action refreshOpen;                 // redraws it (new data, new language)
    Text adText, langText, signText, coinsText;
    GameObject signChip;
    Dictionary<string, object> user;
    bool googleOn = true, appleOn, facebookOn;
    string pendingTicket;
    // the monthly prizes: what a winner gets, and the chip that shows when you won one
    int prizeEgp = 1000; bool prizeOn = true;
    GameObject prizeChip; Text prizeChipText;
    RectTransform eventChip; RawImage eventIcon; Text eventText;
    bool seasonPromoShown;
    InputField walletField;

    // the leaderboard currently asked for
    string lbGame = "domino"; List<object> lbRows; Dictionary<string, object> lbMe;
    int shopTab, howTab, lbTab;
    bool adShowing;

    static readonly Color Card = new Color(1, 1, 1, 0.06f);
    static readonly Color Sheet = new Color32(0x4a, 0x10, 0x20, 0xf8);   // the menus' sheets: burgundy (the lobby's colour)

    public static Texture2D Icon(string name) => Resources.Load<Texture2D>("UI/Icons/" + name);

    /* ---------- the home screen's buttons ---------- */

    public void Build(App a, RectTransform home)
    {
        app = a;
        canvas = Ui.MakeCanvas("Menus", 40);

        // everything but the big button, the sign-in chip and your card: hidden on a new player's first visit
        extras = Ui.Rect("Extras", home); extras.Fill();
        // down the left side: the rewards (today's, the missions, the season, in one place) and the shop
        var rail = Ui.Rect("Rail", extras).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(64, 290), new Vector2(10, -80));
        railButtons.Add(rewardsButton = RailButton(rail, 0, "gift", "المكافآت", OpenRewards)); rewardsDot = Dot(rewardsButton);
        // (your daily streak: a flame with its days, on the rewards button)
        streakBadge = Ui.Box(rewardsButton, "Streak", new Color32(0x4a, 0x10, 0x20, 0xf0)).rectTransform;
        streakBadge.Place(new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(34, 18), new Vector2(4, -4));
        var fl = Ui.Picture(streakBadge, "Flame", Icon("t_flame")); fl.color = new Color32(0xff, 0x8a, 0x2a, 0xff);
        fl.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(13, 13), new Vector2(3, 0));
        streakText = Ui.Label(streakBadge, "", 10, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
        streakText.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(20, 18), new Vector2(-1, 0));
        streakBadge.gameObject.SetActive(false);
        railButtons.Add(RailButton(rail, 1, "shop", "المتجر", () => OpenShop(0)));
        // the season pass: right under the shop, gold and glowing so it stands apart from the glass buttons
        railButtons.Add(seasonButton = SeasonRailButton(rail, 2)); seasonDot = Dot(seasonButton.GetChild(seasonButton.childCount - 1) as RectTransform);
        // the month's money prize: a countdown under the season (then, for a few days, last month's winner)
        PrizeRailButton(rail, 3);
        // the rewards' own buttons are kept out of sight: their red dots light the rewards button and its rows
        var kept = Ui.Rect("Kept", extras); kept.gameObject.SetActive(false);
        dailyDot = Dot(RailButton(kept, 0, "gift", "يومي", OpenDaily));
        missionsDot = Dot(RailButton(kept, 1, "target", "المهام", OpenMissions));
        // your collection: a small button in your card, top right
        var card = app.MeCard;
        meButtons[0] = MeButton(card, 0, "chest", () => OpenCollection(0));
        BuildWheelButton(extras);
        // along the top, beside the logo: the tournament, the leaderboard, how to play, settings
        var top = Ui.Rect("Top", extras).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(300, 54), new Vector2(82, -8));
        topButtons.Add(tourneyButton = TopButton(top, 0, "cup", "البطولة", () => OpenTourney())); tourneyDot = Dot(tourneyButton);
        topButtons.Add(TopButton(top, 1, "trophy", "المتصدرين", () => OpenLeaders(0)));
        topButtons.Add(TopButton(top, 2, "help", "طريقة اللعب", () => OpenHowTo(0)));
        topButtons.Add(TopButton(top, 3, "settings", "الإعدادات", OpenSettings));
        // your friends, right there to invite to a game
        topButtons.Add(friendsButton = TopButton(top, 4, "friends", "صحابك", OpenFriends)); friendsDot = Dot(friendsButton);
        // the monthly prize: shown when you won one (to give your Vodafone Cash number), or one is on its way
        var prize = Tile(extras, "trophy", "جايزتك", new Color32(0xc0, 0x1f, 0x2a, 0xf0), Color.white, () => { Sfx.Tap(); OpenPrizes(); }, out prizeChipText);
        prizeChip = prize.gameObject; prizeChip.SetActive(false);
        // an event on (Ramadan, Eid…): a banner at the top with what's special
        var evb = Ui.Button(extras, "", new Color32(0x3a, 0x1c, 0x66, 0xf0), Ui.Gold, 13, () => { Sfx.Tap(); OpenEvent(); });
        eventChip = ((RectTransform)evb.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 38), new Vector2(0, -112));
        evb.gameObject.AddComponent<Outline>().effectColor = new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.6f);
        eventIcon = Ui.Picture(eventChip, "Icon", Icon("t_lantern")); eventIcon.color = Ui.Gold;
        eventIcon.rectTransform.Place(new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(24, 24), new Vector2(Loc.En ? 10 : -10, 0));
        eventText = evb.GetComponentInChildren<Text>(); eventText.rectTransform.offsetMin = new Vector2(30, 0); eventText.rectTransform.offsetMax = new Vector2(-30, 0);
        eventChip.gameObject.SetActive(false);

        // along the top, left of your name and coins: watch an ad, sign in, language
        var ad = Tile(extras, "video", "+2K", new Color32(0xc8, 0x26, 0x48, 0xf0), Color.white, WatchAd, out adText);
#if UNITY_WEBGL && !UNITY_EDITOR
        ad.gameObject.SetActive(false);   // no video ads in the browser (they are in the app)
#endif
        adRect = ad; prizeRect = prize; homeRect = home;
        // (the language is changed in Settings only)
        // signing in: a gold button in the game's own style (Google, Apple, phone or e-mail are chosen after it)
        var sign = Tile(home, "user", "دخول", Ui.Lobby, Color.white, SignIn, out signText);
        signChip = sign.gameObject;
        LayoutTop();

        Loc.Changed += () => { refreshOpen?.Invoke(); };
        Application.deepLinkActivated += OnLink;
        if (!string.IsNullOrEmpty(Application.absoluteURL)) OnLink(Application.absoluteURL);
    }

    /// A red dot in the corner of a button: something is waiting there.
    // the home screen's buttons, so a section the dashboard switched off can be hidden and the rest close up
    readonly List<RectTransform> railButtons = new List<RectTransform>(), topButtons = new List<RectTransform>();
    RectTransform seasonButton, tourneyButton, friendsButton;
    /// The tournament section and the season pass, as the server says (the dashboard switches them).
    public bool TourneyOn { get; private set; } = true;
    public bool SeasonOn { get; private set; } = true;

    void ApplyFeatures(Dictionary<string, object> f)
    {
        TourneyOn = f == null || f.Bool("tourney");
        SeasonOn = f == null || f.Bool("season");
        seasonButton.gameObject.SetActive(SeasonOn);
        tourneyButton.gameObject.SetActive(TourneyOn);
        int k = 0;
        foreach (var b in railButtons) if (b.gameObject.activeSelf) b.anchoredPosition = new Vector2(0, -(k++) * (Btn.y + 4));
        k = 0;
        foreach (var b in topButtons) if (b.gameObject.activeSelf) b.anchoredPosition = new Vector2((k++) * (Btn.x + 4), 0);
    }

    static GameObject Dot(RectTransform b)
    {
        var dot = Ui.Picture(b, "Dot", GameUi.Disc.texture);
        dot.color = new Color32(0xe5, 0x3b, 0x3b, 0xff);
        dot.rectTransform.Place(new Vector2(1, 1), new Vector2(0.5f, 0.5f), new Vector2(14, 14), new Vector2(-6, -6));
        dot.gameObject.SetActive(false);
        return dot.gameObject;
    }

    /// A small square button in your card on the home screen (bottom left of it).
    RectTransform MeButton(RectTransform card, int i, string icon, Action onClick)
    {
        var b = Ui.Button(card, "", new Color(1, 1, 1, 0.08f), Ui.GoldLight, 10, () => { Sfx.Tap(); onClick(); });
        var r = ((RectTransform)b.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(30, 26), new Vector2(8 + i * 34, 4));
        var ic = Ui.Picture(r, "Icon", Icon(icon)); ic.color = Ui.Gold;
        ic.rectTransform.Fill(4);
        return r;
    }

    RectTransform extras, rewardsButton, streakBadge; GameObject rewardsDot; Text streakText; bool simple;
    readonly RectTransform[] meButtons = new RectTransform[2];
    /// A new player's first visit: only the big button, until the first game is played.
    public void Simple(bool on)
    {
        simple = on;
        if (extras != null) extras.gameObject.SetActive(!on);
        UpdatePrizeBanner();
        foreach (var b in meButtons) if (b != null) b.gameObject.SetActive(!on);
    }

    /// Your daily streak (days in a row you collected the daily reward), on the rewards button.
    int StreakDays()
    {
        var d = user?.Obj("daily");
        if (d == null) return 0;
        int day = (int)d.Num("day");
        return d.Bool("ready") ? day - 1 : day;
    }
    void UpdateRewards()
    {
        if (rewardsDot == null) return;
        rewardsDot.SetActive(dailyDot.activeSelf || missionsDot.activeSelf);   // (the season has its own button and dot)
        int st = StreakDays();
        streakBadge.gameObject.SetActive(st >= 2);
        if (st >= 2) streakText.text = st.ToString();
    }

    /// One place for what's waiting for you: today's reward (with your streak), the missions, the season.
    public void OpenRewards()
    {
        Panel(Loc.T("المكافآت"), out var body, new Vector2(470, SeasonOn ? 292 : 222));
        refreshOpen = OpenRewards;
        int row = 0;
        void Row(string icon, string title, string sub, bool dot, Action go, int streak = 0)
        {
            var b = Ui.Button(body, "", Card, Color.white, 10, () => { Sfx.Tap(); go(); });
            var r = ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(430, 62), new Vector2(0, -row++ * 70));
            b.gameObject.AddComponent<Outline>().effectColor = new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, dot ? 0.7f : 0.25f);
            bool en = Loc.En;
            var ic = Ui.Picture(r, "Icon", Icon(icon)); ic.color = Ui.Gold;
            ic.rectTransform.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(34, 34), new Vector2(en ? 32 : -32, 0));
            var t = Ui.Label(r, title, 17, Color.white, en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Ui.Bold);
            t.rectTransform.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(en ? 0 : 1, 0.5f), new Vector2(250, 26), new Vector2(en ? 62 : -62, 11));
            var u = Ui.Label(r, sub, 12, Ui.GoldLight, en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            u.rectTransform.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(en ? 0 : 1, 0.5f), new Vector2(290, 20), new Vector2(en ? 62 : -62, -12));
            if (streak >= 2)
            {
                var f = Ui.Picture(r, "Flame", Icon("t_flame")); f.color = new Color32(0xff, 0x8a, 0x2a, 0xff);
                f.rectTransform.Place(new Vector2(en ? 1 : 0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(24, 24), new Vector2(en ? -62 : 62, 0));
                var n = Ui.Label(r, streak.ToString(), 18, new Color32(0xff, 0xb0, 0x5a, 0xff), TextAnchor.MiddleCenter, Ui.Bold);
                n.rectTransform.Place(new Vector2(en ? 1 : 0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(30, 26), new Vector2(en ? -38 : 38, 0));
            }
            if (dot) { var d = Dot(r); d.SetActive(true); }
        }
        var daily = user?.Obj("daily");
        bool ready = daily != null && daily.Bool("ready");
        int st = StreakDays();
        Row("gift", "الجايزة اليومية", ready ? "جايزة النهارده مستنياك" : st >= 2 ? st + " " + Loc.T("أيام ورا بعض، كمّل بكرة") : "ارجع بكرة لجايزة أكبر", dailyDot.activeSelf, OpenDaily, st);
        Row("target", "المهام", "خلّص مهام النهارده واكسب كوينز", missionsDot.activeSelf, OpenMissions);
    }

    /// The home screen's dark glass buttons (with Ui.Glass: a shine and a gold hairline).
    public static readonly Color GlassColor = Ui.Lobby;   // the lobby's buttons: burgundy (multiplies the shaded face)

    /// Every square button on the home screen has this size (the top row, the left side, the ones by your card).
    static readonly Vector2 Btn = new Vector2(56, 52);

    /// A square button by your card at the top right (sign in, an ad for coins, your prize): the same size and
    /// look as the others; LayoutTop puts the ones showing in a row.
    RectTransform Tile(RectTransform parent, string icon, string label, Color bg, Color fg, Action onClick, out Text text)
    {
        var b = Ui.Button(parent, "", bg, fg, 10, () => { onClick(); });
        var r = ((RectTransform)b.transform).Place(new Vector2(1, 1), new Vector2(1, 1), Btn, new Vector2(-252, -8));
        Ui.RoundFace(b.transform, bg, 38);
        var ic = Ui.Picture(r, "Icon", Icon(icon)); ic.color = fg;
        ic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(20, 20), new Vector2(0, -9));
        text = Ui.Label(r, label, 9, fg, TextAnchor.MiddleCenter, Ui.Bold);
        text.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(Btn.x + 6, 14), new Vector2(0, -1)); Edge(text);
        FitText.OneLine(text);
        return r;
    }

    RectTransform TopButton(RectTransform row, int i, string icon, string label, Action onClick)
    {
        var b = Ui.Button(row, "", GlassColor, Ui.GoldLight, 10, () => { Sfx.Tap(); onClick(); });
        var r = ((RectTransform)b.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(Btn.x, Btn.y), new Vector2(i * (Btn.x + 4), 0));
        Ui.RoundFace(b.transform, GlassColor, 38);
        var ic = Ui.Picture(r, "Icon", Icon(icon)); ic.color = Ui.GoldLight;
        ic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(20, 20), new Vector2(0, -9));
        var t = Ui.Label(r, label, 9, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        t.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(62, 14), new Vector2(0, -1)); Edge(t);
        return r;
    }

    RectTransform RailButton(RectTransform rail, int i, string icon, string label, Action onClick)
    {
        var b = Ui.Button(rail, "", GlassColor, Ui.GoldLight, 10, () => { Sfx.Tap(); onClick(); });
        var r = ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(Btn.x, Btn.y), new Vector2(0, -i * (Btn.y + RailGap)));
        Ui.RoundFace(b.transform, GlassColor, 38);
        var ic = Ui.Picture(r, "Icon", Icon(icon)); ic.color = Ui.GoldLight;
        ic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(20, 20), new Vector2(0, -9));
        var t = Ui.Label(r, label, 9, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        t.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(Btn.x + 6, 14), new Vector2(0, -1)); Edge(t);
        return r;
    }
    /// One of the five games' buttons on the lobby's right side: like the rail on the left, its name under it.
    public static RectTransform GameButton(RectTransform col, Texture2D icon, string label, Action onClick)
    {
        var b = Ui.Button(col, "", GlassColor, Ui.GoldLight, 10, () => onClick());
        var r = ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(Btn.x, 50), Vector2.zero);
        Ui.RoundFace(b.transform, GlassColor, 36);
        var ic = Ui.Picture(r, "Icon", icon); ic.color = Ui.GoldLight;
        ic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(22, 22), new Vector2(0, -7));
        var t = Ui.Label(r, label, 9, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(Btn.x + 14, 14), new Vector2(0, -35)); Edge(t);
        return r;
    }
    const float RailGap = 6;
    /// Words that lie straight on the café's picture: bigger, white, with a dark edge.
    static void Edge(Text t) { t.fontSize = 10; t.color = Color.white; var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.08f, 0.005f, 0.02f, 0.95f); o.effectDistance = new Vector2(1, -1); FitText.OneLine(t); }

    // the season button's glow (pulses) and its days-left tag
    RawImage seasonGlow; Text seasonDays;

    /// The season pass's button on the left rail: a gold face with a burgundy icon, a soft pulsing glow behind it,
    /// and a small tag with the days left in the season. Its last child is the button (the red dot goes on it).
    RectTransform SeasonRailButton(RectTransform rail, int i)
    {
        var holder = Ui.Rect("Season", rail).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(Btn.x, Btn.y), new Vector2(0, -i * (Btn.y + RailGap)));
        seasonGlow = Ui.Picture(holder, "Glow", Ui.Glow(128)); seasonGlow.color = new Color(1f, 0.78f, 0.3f, 0.5f);
        seasonGlow.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Btn.x + 40, Btn.y + 40), Vector2.zero);
        seasonGlow.raycastTarget = false;
        var b = Ui.Button(holder, "", Ui.Gold, Ui.Ink, 10, () => { Sfx.Tap(); OpenSeason(); });
        var r = ((RectTransform)b.transform); r.Fill();
        Ui.RoundFace(b.transform, Ui.Gold, 38);
        var ic = Ui.Picture(r, "Icon", Icon("pass")); ic.color = Ui.Ink;
        ic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(18, 18), new Vector2(0, -5));
        var t = Ui.Label(r, "الموسم", 9, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        t.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(Btn.x + 6, 14), new Vector2(0, -1)); Edge(t);
        // days left: a small line inside the button, under its name
        var tag = Ui.Rect("Days", r).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(46, 12), new Vector2(0, 13));
        var dark = Ui.Box(tag, "Dark", new Color(0, 0, 0, 0.62f)); dark.raycastTarget = false; dark.rectTransform.Fill();
        seasonDays = Ui.Label(tag, "", 8, Color.white, TextAnchor.MiddleCenter, Ui.Bold); seasonDays.rectTransform.Fill();
        FitText.OneLine(seasonDays);
        tag.gameObject.SetActive(false);
        return holder;
    }

    /// The days-left tag on the season button, from the season's end time.
    void UpdateSeasonButton()
    {
        if (seasonGlow != null) { var c = seasonGlow.color; c.a = 0.28f + 0.22f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f)); seasonGlow.color = c; }
        if (seasonDays == null) return;
        double end = user?.Obj("season") != null ? user.Obj("season").Num("endsAt") : 0;
        var tag = seasonDays.transform.parent.gameObject;
        if (end <= 0) { if (tag.activeSelf) tag.SetActive(false); return; }
        int days = Mathf.Max(0, Mathf.CeilToInt((float)((end - App.LocalMs()) / 86_400_000.0)));
        string s = Loc.En ? days + (days == 1 ? " day" : " days") : days + " يوم";
        if (seasonDays.text != s) seasonDays.text = s;
        if (!tag.activeSelf) tag.SetActive(true);
    }

    Button Chip(RectTransform parent, string icon, string label, Vector2 pos, float w, Color bg, Color fg, Action onClick)
    {
        var b = Ui.Button(parent, "", bg, fg, 14, onClick);
        var r = ((RectTransform)b.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(w, 40), pos);
        var ic = Ui.Picture(r, "Icon", Icon(icon)); ic.color = icon == "google" ? Color.white : fg;
        ic.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(22, 22), new Vector2(9, 0));
        var t = b.GetComponentInChildren<Text>();
        t.Set(Loc.T(label));
        Loc.Track(t, label);
        t.rectTransform.offsetMin = new Vector2(30, 0);
        return b;
    }

    /* ---------- what the server says ---------- */

    public void OnUser(Dictionary<string, object> u)
    {
        user = u;
        bool signed = !string.IsNullOrEmpty(u.Str("google")) || !string.IsNullOrEmpty(u.Str("apple")) || !string.IsNullOrEmpty(u.Str("phone")) || !string.IsNullOrEmpty(u.Str("email")) || u.Bool("playGames") || u.Bool("facebook");
        signChip.SetActive(!signed);
        ApplyFeatures(u.Obj("features"));
        LayoutTop();
        // the event on now: its limited skins in the shop, and the banner
        var ev = u.Obj("event");
        Skins.EventKind = ev?.Str("kind");
        eventChip.gameObject.SetActive(ev != null);
        if (ev != null)
        {
            eventIcon.texture = Icon(ev.Str("kind") == "eid" ? "t_crescent" : "t_lantern");
            double sp = ev.Num("spMult", 1);
            eventText.Set((Loc.En ? ev.Str("en") : ev.Str("ar")) + (sp > 1 ? "  ·  " + Loc.T("نقط الموسم") + " ×" + sp : ""));
        }
        var pz = u.Obj("prize");
        // (not on the iPhone: App Store rule 5.3, real-money prizes beside paid items)
        if (pz != null) { prizeOn = pz.Bool("on") && Application.platform != RuntimePlatform.IPhonePlayer && !App.StoreFilm; prizeEgp = (int)pz.Num("egp", prizeEgp); }
        UpdatePrizeBanner(); AskRace();
        // a prize to claim (or one on its way): the red chip on the home screen
        int waiting = 0, coming = 0;
        foreach (var o in u.Arr("prizes") ?? new List<object>()) if (o is Dictionary<string, object> p) { if (p.Str("status") == "unclaimed") waiting++; else if (p.Str("status") == "pending") coming++; }
        prizeChip.SetActive(waiting + coming > 0);
        prizeChipText.Set(Loc.T(waiting > 0 ? "جايزتك" : "جايزتك جاية"));
        int left = (int)u.Num("adsLeft");
        adReward = (long)u.Num("adReward", adReward);
        adText.Set(left > 0 ? AdLabel : Loc.T("إعلان") + " 0");
        adRect.gameObject.SetActive(Ads.Offered);   // children see no ads (Age.cs)
        LayoutTop();
        var eq = u.Obj("equip");
        Skins.SetUser(u);
        Billing.SetUser(u.Str("id"));
        TileArt.SetSkin(Skins.Worn("tiles"));
        Look.MyFelt = Skins.Worn("felt");
        var d = u.Obj("daily");
        bool ready = d != null && d.Bool("ready");
        dailyDot.SetActive(ready);
        UpdateDots();
        UpdateWheelDot();
        // a friend's invite code from Google Play (or a link) waiting: credit them, once the account is new
        // a new player: the first-game guide, offered once (an easy game of dominoes with hints, and a gift)
        // once a session, on the home screen with nothing else open: the season pass, for players who don't have it
        // a new install with no saved account: offer to sign in (and get an existing account back) once
        if (app.FreshInstall && !welcomeAsked && !app.SignedIn && !IsOpen && !app.Touring && app.view == null && !App.Recording && !AdFilm.Any) { welcomeAsked = true; AskSignIn(null, true); }
        // (both cards are for signed-in players only: a guest sees neither)
        if (app.SignedIn && !seasonPromoShown && SeasonOn && dailyShown && u.Num("adFreeUntil") > App.LocalMs() && !IsOpen && app.view == null && !App.Recording && !AdFilm.Any && u.Obj("season") != null && !u.Obj("season").Bool("premium")) { seasonPromoShown = true; ShowSeasonPromo(); }
        if (Growth.PendingCode != null && u.Bool("canRefer")) { app.Send(new Dictionary<string, object> { ["t"] = "referral", ["code"] = Growth.PendingCode }); Growth.PendingCode = null; }
        // the starter pack: offered on the home screen after a new player's 3rd match, and once more after the 10th
        if (!Skins.Packs.Contains("starter_pack") && !IsOpen && app.view == null && !App.Recording && !AdFilm.Any && (dailyShown || !app.SignedIn))
        {
            int done = PlayerPrefs.GetInt("matchesDone", 0), shown = PlayerPrefs.GetInt("starterShown", 0);
            if (done >= 3 && shown == 0 || done >= 10 && shown == 1) { PlayerPrefs.SetInt("starterShown", shown + 1); ShowStarterPromo(); return; }
        }
        // once a day when the game opens: the monthly prize (then the daily rewards when it closes)
        if (MaybeShowPrizePromo()) return;
        // each time the game opens, the daily rewards first (collect today's, or see when tomorrow's comes),
        // then the season pass card when it's closed
        if (app.SignedIn && !dailyShown && app.view == null && !IsOpen && !App.Recording) { dailyShown = true; OpenDaily(); return; }
        // then the lucky wheel with today's free spin, then (once a session) the no-ads plan
        if (!simple && MaybeShowWheel(u)) return;
        if (!simple && MaybeShowNoAdsPromo(u)) return;
        refreshOpen?.Invoke();
    }

    public void OnMessage(Dictionary<string, object> m)
    {
        OnMessageMore(m);
        JoinAnswered(m);
        switch (m.Str("t"))
        {
            case "welcome":
                var login = m.Obj("login");
                if (login != null) { googleOn = login.Bool("google"); appleOn = login.Bool("apple"); facebookOn = login.Bool("facebook"); }
                OnLoginPlayGames(login);   // (which sign-ins the server offers; Play Games only when chosen)
                // the connection dropped while the video played: tell the new one (the old message was lost)
                if (pendingAd != null) app.Send(new Dictionary<string, object> { ["t"] = "adWatched", ["ticket"] = pendingAd });
                if (pendingTicket != null) { var tk = pendingTicket; pendingTicket = null; ticketAt = Time.realtimeSinceStartup; app.Send(new Dictionary<string, object> { ["t"] = "ticket", ["ticket"] = tk }); }
                if (pendingJoin != null) StartCoroutine(JoinSoon());
                StartCoroutine(PlaceSoon());   // the governorate from the phone's location, when it's due (allowed before)
                break;
            case "placed": OnPlaced(m.Str("result")); break;
            case "signedIn":
                ticketAt = -1;
                if (pendingJoin != null) StartCoroutine(JoinSoon());   // signed in for a friend's invite: into the room now
                FacebookEvents.Registration(m.Str("via"));
                app.Toast(Loc.T(m.Str("via") == "apple" ? "أهلاً! اتسجلت بحساب أبل" : m.Str("via") == "facebook" ? "أهلاً! اتسجلت بفيسبوك" : m.Str("via") == "playgames" ? "أهلاً! اتسجلت بـ Play Games" : "أهلاً! اتسجلت بحساب جوجل"));
                if (open != null) Close();
                Sfx.Coins();
                break;
            case "bonus":
                // today's reward was collected (or, on an older server, given as you connected)
                dailyGot = (long)m.Num("coins"); dailyGotDay = (int)m.Num("streak", 1);
                Sfx.Coins(); Sfx.Buzz();
                app.Toast("+" + dailyGot.ToString("N0") + " " + Loc.T("عملة"));
                if (refreshDaily != null && refreshOpen == refreshDaily) refreshOpen(); else if (!IsOpen && app.view == null) OpenDaily();
                break;
            case "xp":
                if (m.Bool("levelUp")) { FacebookEvents.Level((int)m.Num("level")); Growth.LevelUp((int)m.Num("level")); app.Toast(Loc.T("مستوى جديد!") + "  " + Loc.T("مستوى") + " " + (int)m.Num("level")); Sfx.Coins(); }
                else app.Toast("+" + (int)m.Num("gained") + " XP");
                break;
            case "monthlyPrize":
                if (app.view == null) ShowCard(Loc.T("مبروك!"), Loc.T("جيت المركز") + " " + (int)m.Num("rank") + " " + Loc.T("في الترتيب الشهر اللي فات") + "  ·  +" + Loc.Short((long)m.Num("coins")) + " " + Loc.T("كوين"), null, true);
                else app.Toast(Loc.T("مبروك! جيت المركز") + " " + (int)m.Num("rank") + "  +" + Loc.Short((long)m.Num("coins")));
                Sfx.Coins(); Sfx.Buzz();
                break;
            case "weeklyPrize":
                if (app.view == null) ShowCard(Loc.T("مبروك!"), Loc.T("جيت المركز") + " " + (int)m.Num("rank") + " " + Loc.T("في ترتيب الأسبوع") + "  ·  +" + Loc.Short((long)m.Num("coins")) + " " + Loc.T("كوين"), null, true);
                else app.Toast(Loc.T("مبروك! جيت المركز") + " " + (int)m.Num("rank") + "  +" + Loc.Short((long)m.Num("coins")));
                Sfx.Coins(); Sfx.Buzz();
                break;
            case "rank": OnRank(m); break;
            case "titleBoard": OnTitleBoard(m); break;
            case "adTicket":
            {
                string ticket = m.Str("ticket"); bool ssv = m.Bool("ssv");
                if (Ads.Available)
                {
                    // a real rewarded video; the coins come from the server once it is watched (Unity Ads tells the server
                    // itself when server-side verification is on)
                    adShowing = true;
                    Ads.Rewarded(user?.Str("id"), ticket, watched =>
                    {
                        adShowing = false;
                        if (!watched)
                        {
                            if (!Ads.Unavailable) { app.Toast(Loc.T("كمّل الإعلان للآخر عشان تاخد الكوينز")); return; }
                            string why = Ads.LastError;
                            app.Toast(Loc.T("الإعلان مش جاهز، جرّب تاني") + (string.IsNullOrEmpty(why) ? "" : "  (" + why + ")"), 5f);
                            return;
                        }
                        if (!ssv) SendAdWatched(ticket);
                    });
                }
                else if (ssv) app.Toast(Loc.T("الإعلان مش جاهز، جرّب تاني"));
                else StartCoroutine(PlayAd(ticket));   // off the phone: the game's own short spot
                break;
            }
            case "supportSent":
                app.Toast(Loc.T("وصلتنا رسالتك، شكراً! هنرد عليك قريب"));
                Sfx.Chime();
                break;
            case "prizeRace":
                OnRace(m);
                break;
            case "prizeClaimed":
                app.Toast(L("وصلنا رقمك! الجايزة هتوصلك خلال ٢٤ ساعة", "We got your number! The prize will reach you within 24 hours"), 6f);
                Sfx.Coins(); Sfx.Buzz();
                break;
            case "prizeWon":
                // you were the best of a game last month: the money, and where to put your number
                {
                    var tt = Titles.List.Find(x => x.monthly == m.Str("game"));
                    string head = Loc.T("كسبت") + " " + Money((int)m.Num("egp")) + " " + Loc.T("جنيه") + "!";
                    string how = L("انت الأول في سباق الشهر! دوس على «جايزتك» واكتب رقم فودافون كاش أو إنستاباي، والفلوس توصلك خلال ٢٤ ساعة", "You finished first in the monthly race! Tap \"Your prize\" and enter a Vodafone Cash or InstaPay number: the money arrives within 24 hours");
                    if (app.view == null) ShowCard(head, (tt != null ? tt.Name + ". " : "") + how, tt?.id, true, head + " " + (tt != null ? tt.Name : L("جايزة الشهر في بورد باتلز", "the monthly prize in Board Battles")));
                    else app.Toast(head + " ★", 6f);
                    Sfx.Coins();
                }
                break;
            case "adReward":
                pendingAd = null;
                app.Toast("+" + ((long)m.Num("coins")).ToString("N0") + " " + Loc.T("عملة"));
                Sfx.Coins();
                break;
            case "wheelResult": WheelResult(m); break;
            case "govPrize":
                Sfx.Coins(); Sfx.Chime();
                ShowCard(Loc.T("محافظتك كسبت!"), GovName(m.Str("gov")) + " " + Loc.T("كانت محافظة الأسبوع") + "\n+" + Loc.Short((long)m.Num("coins")) + " " + Loc.T("كوين"), null, false);
                break;
            case "leagueRewards":
            {
                long total = 0; var parts = new List<string>();
                foreach (var o in m.Arr("rows") ?? new List<object>()) if (o is Dictionary<string, object> r) { total += (long)r.Num("coins"); parts.Add(Loc.T(App.GameName(r.Str("game"))) + ": " + LeagueName(r.Str("league"))); }
                Sfx.Coins(); Sfx.Chime();
                ShowCard(Loc.T("خلص الموسم!"), string.Join("  ·  ", parts) + "\n" + Loc.T("جايزة الدوري") + ": +" + Loc.Short(total) + " " + Loc.T("كوين"), null, false);
                break;
            }
            case "wheelAd":
                pendingAd = null;
                if (user != null && m.Obj("wheel") != null) user["wheel"] = m.Obj("wheel");
                Sfx.Chime();
                refreshOpen?.Invoke(); UpdateWheelDot();
                break;
            case "skinAd":
                pendingAd = null;
                if (m.Bool("won")) { app.Toast(Loc.T("مبروك! السكين بقى بتاعك") + ": " + Skins.Name(m.Str("skin")), 4f); Sfx.Coins(); Sfx.Buzz(); }
                else app.Toast(Skins.Name(m.Str("skin")) + "  ▶ " + (int)m.Num("n") + "/" + (int)m.Num("need"));
                break;
            case "invitePushed":
                app.Toast(Loc.T("صاحبك مش في اللعبة، بعتناله إشعار. استنى في الغرفة"), 4f);
                break;
        }
    }

    public bool OnError(string code)
    {
        switch (code)
        {
            case "ad_limit": pendingAd = null; app.Toast(Loc.T("خلصت إعلانات النهارده، تعالى بكرة")); return true;
            case "wheel_not_ready": wheelSpinning = false; refreshOpen?.Invoke(); return true;
            case "wheel_done": app.Toast(Loc.T("تعالى بكرة للفّة ببلاش")); return true;
            case "wheel_ready": refreshOpen?.Invoke(); return true;
            case "ticket_expired": app.Toast(Loc.T("انتهت مهلة تسجيل الدخول، جرّب تاني")); return true;
            case "sign_in_first": app.Toast(Loc.T("سجّل دخول الأول عشان تقدر تسحب")); return true;
            case "bad_wallet": app.Toast(Loc.T("اكتب رقم فودافون صحيح يبدأ بـ 010")); return true;
            case "bad_phone": app.Toast(L("اكتب رقم موبايل مصري صحيح (010، 011، 012 أو 015)", "Enter a valid Egyptian mobile number (010, 011, 012 or 015)")); return true;
            case "prize_gone": app.Toast(Loc.T("الجايزة دي مش متاحة")); return true;
            case "prize_waiting": app.Toast(Loc.T("رقمك وصلنا، الجايزة في الطريق")); return true;
            case "bad_amount": app.Toast(Loc.T("المبلغ مش مظبوط")); return true;
            case "slow_down": app.Toast(Loc.T("استنى شوية وجرّب تاني")); return true;
            case "support_empty": app.Toast(Loc.T("اكتب رسالتك الأول")); return true;
            case "chat_muted": app.Toast(Loc.T("الشات مقفول عندك شوية بسبب بلاغات")); return true;
            case "double_gone": app.Toast(Loc.T("العرض ده خلص")); return true;
            case "mission_not_done": app.Toast(Loc.T("لسه المهمة مخلصتش")); return true;
            case "already_claimed": app.Toast(Loc.T("خدتها خلاص")); return true;
            case "tier_locked": app.Toast(Loc.T("لسه موصلتش للمستوى ده")); return true;
            case "season_off": app.Toast(Loc.T("الموسم مش متاح دلوقتي")); return true;
            case "tourney_off": app.Toast(Loc.T("البطولات مش متاحة دلوقتي")); return true;
            case "not_playing": app.Toast(Loc.T("مش بيلعب دلوقتي")); return true;
            case "not_watchable": app.Toast(Loc.T("الماتش ده مينفعش تتفرج عليه")); return true;
            case "in_game": app.Toast(Loc.T("إنت في ماتش دلوقتي")); return true;
            case "group_not_found": app.Toast(Loc.T("الشلة مش موجودة")); return true;
            case "group_full": app.Toast(Loc.T("الشلة مليانة")); return true;
            case "too_many_groups": app.Toast(Loc.T("إنت في ٥ شلل خلاص")); return true;
            case "not_member": app.Toast(Loc.T("مش في الشلة دي")); return true;
            case "bad_title": app.Toast(Loc.T("اللقب ده مش عندك")); return true;
            case "not_premium": app.Toast(Loc.T("افتح الموسم المميز الأول")); return true;
            case "already_premium": app.Toast(Loc.T("الموسم المميز مفتوح عندك")); return true;
            case "tourney_started": app.Toast(Loc.T("البطولة بدأت خلاص")); return true;
            case "no_match": app.Toast(Loc.T("مفيش ماتش ليك دلوقتي")); return true;
            case "bad_code": app.Toast(Loc.T("الكود ده مش صحيح")); return true;
            case "already_referred": app.Toast(Loc.T("دخلت كود صاحبك قبل كده")); return true;
            case "too_late": app.Toast(Loc.T("كود الدعوة للاعبين الجداد بس")); return true;
            case "friend_self": app.Toast(Loc.T("ده كودك انت")); return true;
            case "friend_not_found": app.Toast(Loc.T("مفيش لاعب بالكود ده")); return true;
            case "friend_offline": app.Toast(Loc.T("صاحبك مش متصل دلوقتي")); return true;
            case "rematch_coins": app.Toast(Loc.T("حد رصيده مش كفاية للماتش تاني")); return true;
            case "not_owned": app.Toast(Loc.T("لسه مش معاك")); return true;
            case "skin_ad_limit": app.Toast(Loc.T("خلصت إعلانات السكينز النهارده، تعالى بكرة")); return true;
            case "owned": app.Toast(Loc.T("السكين ده معاك خلاص")); return true;
            case "not_on_sale": app.Toast(Loc.T("السكين ده مش متاح دلوقتي")); return true;
        }
        return false;
    }

    /* ---------- panels ---------- */

    RectTransform Panel(string title, out RectTransform body, Vector2? size = null)
    {
        // (only takes the open panel away: what comes after a closed panel (the daily rewards after the prize,
        // the season card after the daily rewards) is for when the player closes it, not when another replaces it)
        Shut();
        var root = Ui.Rect("Panel", canvas.transform).Fill();
        var back = Ui.Box(root, "Backdrop", new Color(0, 0, 0, 0.62f), false);
        back.rectTransform.Fill();
        back.gameObject.AddComponent<Button>().onClick.AddListener(Close);
        var sz = size ?? new Vector2(640, 340);
        var sheet = Ui.Box(root, "Sheet", Sheet);
        sheet.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), sz, new Vector2(0, -6));
        Ui.NavyDress(sheet, Ui.LobbySheet);   // burgundy, shaded, with the gold edge and the inlaid band
        Ui.Mosaic(sheet.transform);
        sheet.raycastTarget = true;
        var t = Ui.Label(sheet.transform, title, 20, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
        t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(400, 34), new Vector2(0, -12));
        var x = Ui.Button(sheet.transform, "", new Color(1, 1, 1, 0.08f), Color.white, 10, Close);
        ((RectTransform)x.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(34, 34), new Vector2(-8, -8));
        var xi = Ui.Picture(x.transform, "X", Icon("close")); xi.rectTransform.Fill(9);
        body = Ui.Rect("Body", sheet.transform);
        body.anchorMin = Vector2.zero; body.anchorMax = Vector2.one; body.offsetMin = new Vector2(16, 14); body.offsetMax = new Vector2(-16, -48);
        open = root;
        StartCoroutine(Pop(sheet.rectTransform));
        return root;
    }

    static IEnumerator Pop(RectTransform r)
    {
        for (float t = 0; t < 0.18f; t += Time.unscaledDeltaTime) { if (r == null) yield break; r.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, Ui.Back(t / 0.18f)); yield return null; }
        if (r != null) r.localScale = Vector3.one;
    }

    public void Close()
    {
        // the daily rewards were up when the game opened: the season pass card comes next
        bool afterDaily = refreshOpen != null && refreshOpen == refreshDaily && !seasonPromoShown;
        // the monthly prize was up when the game opened: the daily rewards come next
        bool afterPrize = prizePromoUp;
        Shut();
        if (afterPrize && !dailyShown && user != null && app.SignedIn && app.view == null) { dailyShown = true; OpenDaily(); return; }
        if (afterDaily && user != null && app.SignedIn) StartCoroutine(SeasonAfterDaily());
    }
    public bool IsOpen => open != null;

    /// Takes the open panel away, and nothing more.
    void Shut()
    {
        if (open != null) Destroy(open.gameObject);
        open = null; refreshOpen = null; raceRefresh = null; prizePromoUp = false;
        SkinPreview.Hide();
    }

    /// A row of tabs across the top of a panel body; returns the area under them.
    RectTransform Tabs(RectTransform body, string[] labels, int sel, Action<int> pick)
    {
        float w = Mathf.Min(150, (body.rect.width > 0 ? body.rect.width : 600) / labels.Length - 6);
        for (int i = 0; i < labels.Length; i++)
        {
            int k = Loc.En ? i : labels.Length - 1 - i;   // Arabic reads right to left: the first tab on the right
            int idx = i;
            var b = Ui.Button(body, labels[i], i == sel ? Ui.Gold : new Color(1, 1, 1, 0.07f), i == sel ? Ui.Ink : Ui.GoldLight, labels.Length >= 7 ? 12 : 14, () => { Sfx.Tap(); pick(idx); });
            var bt = b.GetComponentInChildren<Text>(); bt.rectTransform.offsetMin = new Vector2(4, 0); bt.rectTransform.offsetMax = new Vector2(-4, 0);
            FitText.OneLine(bt);   // a long label gets smaller inside its tab, always on one line
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(w, 30), new Vector2((k - (labels.Length - 1) / 2f) * (w + 6), 0));
        }
        var area = Ui.Rect("Area", body);
        area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one; area.offsetMin = Vector2.zero; area.offsetMax = new Vector2(0, -38);
        return area;
    }

    /// A list that scrolls up and down.
    static RectTransform Scroll(RectTransform parent, float spacing = 6)
    {
        var view = Ui.Box(parent, "View", new Color(0, 0, 0, 0.001f), false);
        view.rectTransform.Fill();
        view.gameObject.AddComponent<RectMask2D>();
        var content = Ui.Rect("Content", view.transform);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
        content.offsetMin = content.offsetMax = Vector2.zero;
        var lay = content.gameObject.AddComponent<VerticalLayoutGroup>();
        lay.spacing = spacing; lay.childControlHeight = true; lay.childControlWidth = true; lay.childForceExpandHeight = false; lay.childForceExpandWidth = true;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = view.gameObject.AddComponent<ScrollRect>();
        sr.viewport = view.rectTransform; sr.content = content; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 20;
        return content;
    }

    /// The ludo colour you like (-1 any): the account's, else what this phone remembers.
    public static int LudoColor(Dictionary<string, object> user)
    {
        if (user != null && user.ContainsKey("ludoColor")) return (int)user.Num("ludoColor", -1);
        return PlayerPrefs.GetInt("ludo.color", -1);
    }
    static RectTransform Row(RectTransform list, float h, Color? bg = null)
    {
        var r = bg.HasValue ? Ui.Box(list, "Row", bg.Value).rectTransform : Ui.Rect("Row", list);
        r.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
        return r;
    }

    /// Placed from the reading side: from the right in Arabic, from the left in English.
    static RectTransform At(RectTransform r, float fromStart, float width, float height)
    {
        float s = Loc.En ? 1 : -1;
        return r.Place(new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(width, height), new Vector2(s * fromStart, 0));
    }
    static TextAnchor StartAlign => Loc.En ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;

    /* ---------- settings ---------- */

    bool deleteArmed, welcomeAsked;
    public void OpenSettings()
    {
        deleteArmed = false;
        Panel(Loc.T("الإعدادات"), out var body, new Vector2(560, 330));
        var area = Ui.Rect("Area", body); area.Fill();
        refreshOpen = () =>
        {
            foreach (Transform c in area) Destroy(c.gameObject);
            var list = Scroll(area, 8);
            Toggle(list, "الصوت", Sfx.SoundOn, v => { Sfx.SoundOn = v; if (v) Sfx.Tap(); app.game?.RefreshSound(); });
            Toggle(list, "الموسيقى", Music.On, v => { Music.On = v; app.game?.RefreshSound(); });
            Toggle(list, "أصوات القهوة", Music.CafeOn, v => { Music.CafeOn = v; app.game?.RefreshSound(); });
            Toggle(list, "الاهتزاز", Sfx.VibrateOn, v => { Sfx.VibrateOn = v; if (v) Sfx.Buzz(); });
            // the graphics: automatic (the phone decides and adjusts), or a level the player picks
            var qr = Row(list, 44, Card);
            At(Ui.Label(qr, "الرسوم", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 120, 40);
            var qBtns = new List<Image>();
            string[] qNames = { "تلقائي", "موفّرة", "متوسطة", "عالية" };
            int[] qLevels = { -1, Perf.Saver1, Perf.Balanced2, Perf.High3 };
            for (int qi = 0; qi < qNames.Length; qi++)
            {
                int lvl = qLevels[qi], idx = qi;
                bool on = Perf.Chosen == lvl;
                var qb = Ui.Button(qr, qNames[qi], on ? Ui.Gold : new Color(1, 1, 1, 0.08f), on ? Ui.Ink : Ui.GoldLight, 13, () =>
                {
                    Sfx.Tap(); Perf.Choose(lvl);
                    for (int j = 0; j < qBtns.Count; j++) { qBtns[j].color = j == idx ? Ui.Gold : new Color(1, 1, 1, 0.08f); qBtns[j].GetComponentInChildren<Text>().color = j == idx ? Ui.Ink : Ui.GoldLight; }
                    if (lvl == Perf.High3 && Perf.Detected < Perf.Balanced2) app.Toast(Loc.T("الرسوم العالية ممكن تبقى تقيلة على موبايلك"));
                });
                At((RectTransform)qb.transform, 140 + qi * 92, 86, 32);
                qBtns.Add(qb.GetComponent<Image>());
            }
            // the country and governorate you play for: from the phone (its settings and rough location), not picked
            var cr = Row(list, 44, Card);
            At(Ui.Label(cr, "بلدك", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 160, 40);
            var cv = Ui.Label(cr, "", 14, Ui.GoldLight, Loc.En ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, Ui.Bold);
            cv.Set(CountryName(user?.Str("country")) ?? Loc.T("مش معروف لسه")); FitText.OneLine(cv);
            cv.rectTransform.Place(new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(240, 40), new Vector2(Loc.En ? -14 : 14, 0));
            var gr = Row(list, 44, Card);
            At(Ui.Label(gr, "محافظتك", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 160, 40);
            var gv = Ui.Label(gr, "", 14, Ui.GoldLight, Loc.En ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, Ui.Bold);
            gv.Set(placing ? Loc.T("بندوّر على محافظتك…") : GovLine()); FitText.OneLine(gv); govLabel = gv;
            gv.rectTransform.Place(new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(220, 40), new Vector2(Loc.En ? -128 : 128, 0));
            // change it from where you are now (the same 60 days as always)
            var gb = Ui.Button(gr, "من موقعي", Ui.Gold, Ui.Ink, 13, GovFromSettings);
            FitText.OneLine(gb.GetComponentInChildren<Text>());
            ((RectTransform)gb.transform).Place(new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(104, 32), new Vector2(Loc.En ? -14 : 14, 0));
            // your colour in ludo (kept on the server for online games, and on the phone for practice)
            var lc = Row(list, 44, Card);
            At(Ui.Label(lc, "لونك في اللودو", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 160, 40);
            int cur = LudoColor(user);
            var chips = new List<Image>();
            for (int c = -1; c < 4; c++)
            {
                int col = c;
                var b = Ui.Button(lc, c < 0 ? "أي" : "", c < 0 ? new Color(1, 1, 1, 0.1f) : LudoBoard.Colors[c], Ui.GoldLight, 12, () =>
                {
                    Sfx.Tap();
                    PlayerPrefs.SetInt("ludo.color", col); PlayerPrefs.Save();
                    if (user != null) user["ludoColor"] = (double)col;
                    app.Send(new Dictionary<string, object> { ["t"] = "setLudoColor", ["color"] = col });
                    for (int i = 0; i < chips.Count; i++) chips[i].GetComponent<Outline>().enabled = i == col + 1;
                });
                At((RectTransform)b.transform, 200 + (c + 1) * 46, 38, 32);
                var ol = b.gameObject.AddComponent<Outline>(); ol.effectColor = Color.white; ol.effectDistance = new Vector2(3, 3); ol.enabled = c == cur;
                chips.Add(b.GetComponent<Image>());
            }
            // prayer-time notifications (Cairo times), kept on the server so they follow the account
            if (user != null && user.ContainsKey("prayerPush"))
                Toggle(list, "تذكير بمواعيد الصلاة", user.Bool("prayerPush"), v => { user["prayerPush"] = v; app.Send(new Dictionary<string, object> { ["t"] = "prayerPush", ["on"] = v }); });
            // language
            var lr = Row(list, 44, Card);
            At(Ui.Label(lr, "اللغة", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 160, 40);
            var ar = Ui.Button(lr, "العربية", !Loc.En ? Ui.Gold : new Color(1, 1, 1, 0.08f), !Loc.En ? Ui.Ink : Ui.GoldLight, 14, () => Loc.Set(false));
            var en = Ui.Button(lr, "English", Loc.En ? Ui.Gold : new Color(1, 1, 1, 0.08f), Loc.En ? Ui.Ink : Ui.GoldLight, 14, () => Loc.Set(true));
            At((RectTransform)ar.transform, 280, 100, 32); At((RectTransform)en.transform, 384, 100, 32);
            // the account
            var acc = Row(list, 96, Card);
            var t = Ui.Label(acc, "الحساب", 16, Color.white, StartAlign, Ui.Bold);
            t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(480, 26), new Vector2(0, -8));
            string g = user?.Str("google"), ap = user?.Str("apple"), ph = user?.Str("phone"), em = user?.Str("email");
            string who = !string.IsNullOrEmpty(g) ? g : !string.IsNullOrEmpty(ap) ? ap : !string.IsNullOrEmpty(em) ? em : !string.IsNullOrEmpty(ph) ? ph : user != null && user.Bool("playGames") ? "Play Games" : user != null && user.Bool("facebook") ? "Facebook" : null;
            var note = Ui.Label(acc, "", 13, Ui.GoldLight, StartAlign);
            note.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(480, 22), new Vector2(0, -34));
            if (string.IsNullOrEmpty(who))
            {
                note.Set(Loc.T("بتلعب كضيف. سجّل عشان فلوسك وتقدمك يتحفظوا."));
                // Google, Play Games, Facebook (and Apple): the choice opens from here
                var b = Ui.Button(acc, "سجّل دخولك", Ui.Gold, Ui.Ink, 14, SignIn);
                ((RectTransform)b.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(220, 32), new Vector2(0, 6));
            }
            else
            {
                note.Set(Loc.T("متسجل بـ") + " " + who);
                var b = Ui.Button(acc, "تسجيل الخروج", new Color(1, 1, 1, 0.08f), Ui.GoldLight, 14, () => { Sfx.Tap(); AskLogout(); });
                ((RectTransform)b.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(180, 32), new Vector2(0, 6));
            }
            // a new player: the friend code of who invited you (you both get 50K after your first game)
            if (user != null && user.Bool("canRefer"))
            {
                var rr = Row(list, 44, Card);
                At(Ui.Label(rr, "كود الدعوة", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 150, 40);
                var f = Field(rr, Loc.T("كود صاحبك"), 14, false);
                At((RectTransform)f.transform, 170, 140, 32);
                f.characterLimit = 8;
                var go = Ui.Button(rr, "تأكيد", Ui.Gold, Ui.Ink, 14, () => { Sfx.Tap(); var c = f.text.Trim(); if (c.Length >= 4) app.Send(new Dictionary<string, object> { ["t"] = "referral", ["code"] = c }); });
                At((RectTransform)go.transform, 320, 90, 32);
            }
            // help: a message straight to the team
            var sup = Row(list, 44, Card);
            At(Ui.Label(sup, "الدعم الفني", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 200, 40);
            var sb = Ui.Button(sup, "كلّمنا", Ui.Gold, Ui.Ink, 14, OpenSupport);
            At((RectTransform)sb.transform, 384, 100, 32);
            // the privacy policy and the terms (pages on the server), and deleting your account
            string web = app.net != null ? app.net.HttpBase : "https://qimma-labs.com/boardbattles";
            var lg = Row(list, 44, Card);
            At(Ui.Label(lg, "الخصوصية والشروط", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 200, 40);
            var pv = Ui.Button(lg, "الخصوصية", new Color(1, 1, 1, 0.08f), Ui.GoldLight, 14, () => { Sfx.Tap(); Application.OpenURL(web + "/privacy"); });
            var tm = Ui.Button(lg, "الشروط", new Color(1, 1, 1, 0.08f), Ui.GoldLight, 14, () => { Sfx.Tap(); Application.OpenURL(web + "/terms"); });
            At((RectTransform)pv.transform, 280, 100, 32); At((RectTransform)tm.transform, 384, 100, 32);
            if (Ads.PrivacyOptionsRequired)
            {
                var adp = Row(list, 44, Card);
                At(Ui.Label(adp, "خصوصية الإعلانات", 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 200, 40);
                var apb = Ui.Button(adp, "غيّر", new Color(1, 1, 1, 0.08f), Ui.GoldLight, 14, () => { Sfx.Tap(); Ads.ShowPrivacyOptions(); });
                At((RectTransform)apb.transform, 384, 100, 32);
            }
            var del = Row(list, 44, Card);
            At(Ui.Label(del, "امسح حسابي", 16, new Color(1f, 0.6f, 0.55f), StartAlign, Ui.Bold).rectTransform, 14, 200, 40);
            var dl = Ui.Button(del, "امسح", new Color32(0xe0, 0x2a, 0x2a, 0xff), Color.white, 14, () => { Sfx.Tap(); AskDelete(); });
            At((RectTransform)dl.transform, 334, 150, 32);
            var ver = Row(list, 22);
            Ui.Label(ver, "Board Battles  ·  " + Application.version, 11, new Color(1, 1, 1, 0.4f)).rectTransform.Fill();
            var by = Row(list, 20);
            Ui.Label(by, "Powered by Qimma Labs  ·  2027", 11, new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.7f), TextAnchor.MiddleCenter, Ui.Bold).rectTransform.Fill();
        };
        refreshOpen();
    }

    /* ---------- the daily reward ---------- */

    static readonly long[] Streak = { 5_000, 8_000, 12_000, 18_000, 25_000, 35_000, 50_000 };

    GameObject dailyDot;
    bool dailyShown, dailyAsking;
    long dailyGot; int dailyGotDay;
    Action refreshDaily;
    Text dailyCountdown; long dailyNextAt;

    IEnumerator SeasonAfterDaily()
    {
        yield return new WaitForSeconds(0.35f);
        var s = user?.Obj("season");
        if (!seasonPromoShown && SeasonOn && s != null && !s.Bool("premium") && !IsOpen && app.view == null && !App.Recording && !AdFilm.Any) { seasonPromoShown = true; ShowSeasonPromo(); }
    }

    static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// The daily reward: a track of seven days that grows for each day in a row you come back. Today's card
    /// waits for you to collect it; once collected it counts down to tomorrow's.
    public void OpenDaily()
    {
        // the daily reward is for signed-in players (a guest is asked to sign in first)
        if (!app.SignedIn && !App.Recording) { AskSignIn(null, false, "سجّل دخولك عشان تاخد مكافأة كل يوم"); return; }
        Panel(Loc.T("مكافأة النهارده"), out var body, new Vector2(660, 312));
        var area = Ui.Rect("Area", body); area.Fill();
        refreshDaily = refreshOpen = () =>
        {
            foreach (Transform c in area) Destroy(c.gameObject);
            dailyCountdown = null;
            var d = user?.Obj("daily");
            bool online = app.net != null && app.net.Online && user != null;
            int day = d != null ? Mathf.Max(1, (int)d.Num("day", 1)) : Mathf.Max(1, dailyGotDay);
            bool ready = d != null ? d.Bool("ready") : false;
            bool collected = d != null ? !ready : dailyGot > 0;
            long coins = d != null ? (long)d.Num("coins") : Streak[Mathf.Clamp(day, 1, 7) - 1];
            dailyNextAt = d != null ? (long)d.Num("nextAt") : 0;
            if (!collected && !ready) dailyAsking = false;
            int today = Mathf.Clamp(day, 1, 7);

            Ui.Label(area, Loc.T("ارجع كل يوم والمكافأة تكبر") + "  ·  " + Loc.T("يوم") + " " + day, 14, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold).rectTransform
                .Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(620, 24), new Vector2(0, 0));
            RectTransform nowCard = null;
            for (int i = 0; i < 7; i++)
            {
                int k = Loc.En ? i : 6 - i;
                bool past = i + 1 < today, now = i + 1 == today;
                bool got = past || (now && collected);
                var bg = now && !collected ? new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.95f) : got ? new Color(0.18f, 0.42f, 0.23f, 0.92f) : Card;
                var c = Ui.Box(area, "Day", bg).rectTransform;
                c.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(80, now ? 126 : 110), new Vector2((k - 3) * 87, now ? -34 : -42));
                if (now) { nowCard = c; c.gameObject.AddComponent<Outline>().effectColor = new Color(1, 0.95f, 0.7f, 0.9f); }
                var ink = now && !collected ? Ui.Ink : Ui.GoldLight;
                Ui.Label(c, Loc.T("يوم") + " " + (i + 1), 12, ink, TextAnchor.MiddleCenter, Ui.Bold).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(78, 20), new Vector2(0, -6));
                // the reward grows: one coin, then a little pile, then a big one
                int pile = i < 2 ? 1 : i < 5 ? 2 : 3;
                for (int p = 0; p < pile; p++)
                {
                    float sz = now ? 34 : 28;
                    var ci = Ui.Picture(c, "Coin", Icon("coin"));
                    ci.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(sz, sz), new Vector2((p - (pile - 1) / 2f) * 12, 4 + p % 2 * 5));
                    if (got && !now) ci.color = new Color(1, 1, 1, 0.55f);
                }
                if (got)
                {
                    var tick = Ui.Label(c, Loc.T("اتاخدت"), 11, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
                    tick.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(78, 18), new Vector2(0, -20));
                }
                Ui.Label(c, Loc.Short(Streak[i]), now ? 17 : 14, now && !collected ? Ui.Ink : Color.white, TextAnchor.MiddleCenter, Ui.Bold).rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(78, 22), new Vector2(0, 7));
            }
            if (day > 7)
                Ui.Label(area, Loc.T("من يوم ٧ وطالع: 50K كل يوم"), 12, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter).rectTransform
                    .Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(600, 18), new Vector2(0, 52));

            Button b;
            if (!online)
            {
                b = Ui.Button(area, Loc.T("جاري الاتصال…"), new Color(1, 1, 1, 0.1f), Ui.GoldLight, 16, () => Sfx.Tap());
            }
            else if (ready)
            {
                b = Ui.Button(area, dailyAsking ? "…" : Loc.T("خد") + " +" + Loc.Short(coins), Ui.Gold, Ui.Ink, 18, () =>
                {
                    if (dailyAsking) return;
                    Sfx.Tap(); dailyAsking = true;
                    app.Send(new Dictionary<string, object> { ["t"] = "daily" });
                    refreshOpen?.Invoke();
                });
                if (nowCard != null) StartCoroutine(Pulse(nowCard));
            }
            else
            {
                b = Ui.Button(area, "", new Color(1, 1, 1, 0.1f), Ui.GoldLight, 15, () => { Sfx.Tap(); Close(); });
                dailyCountdown = b.GetComponentInChildren<Text>();
                TickDaily();
            }
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(300, 44), new Vector2(0, 2));
            if (dailyGot > 0 && nowCard != null)
            {
                // just collected: the card pops and the coins rise from it
                StartCoroutine(Pop(nowCard));
                var plus = Ui.Label(area, "+" + Loc.Short(dailyGot), 26, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
                plus.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f);
                plus.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(160, 36), nowCard.anchoredPosition + new Vector2(0, -20));
                StartCoroutine(Rise(plus));
                dailyGot = 0; dailyAsking = false;
            }
        };
        refreshOpen();
    }

    void TickDaily()
    {
        if (dailyCountdown == null) return;
        long left = Math.Max(0, dailyNextAt - NowMs()) / 1000;
        if (left <= 0) { dailyCountdown.Set(Loc.T("المكافأة جاهزة!")); return; }
        dailyCountdown.Set(Loc.T("المكافأة الجاية بعد") + "  " + (left / 3600).ToString("0") + ":" + (left / 60 % 60).ToString("00") + ":" + (left % 60).ToString("00"));
    }

    RectTransform adRect, prizeRect, homeRect;
    float lastWidth;
    /// The chips along the top: on a wide phone the sign-in chip sits beside the ad chip; on a narrower screen
    /// (16:9, tablets) that would cover "How to play" and "Settings", so the ad chip drops to a second row.
    void LayoutTop()
    {
        if (homeRect == null || adRect == null) return;
        lastWidth = homeRect.rect.width;
        // the square buttons by your card, right to left: sign in, the ad, your prize (the ones showing)
        float x = -252;
        foreach (var r in new[] { (RectTransform)signChip.transform, adRect, prizeRect })
        {
            if (!r.gameObject.activeSelf) continue;
            r.anchoredPosition = new Vector2(x, -8);
            x -= Btn.x + 4;
        }
    }

    float dailyTick;
    void Update()
    {
        if (homeRect != null && Mathf.Abs(homeRect.rect.width - lastWidth) > 1) LayoutTop();
        bannerTick += Time.unscaledDeltaTime;
        if (bannerTick > 1f) { bannerTick = 0; UpdatePrizeBanner(); }
        UpdateRewards();
        UpdateSeasonButton();
        if (dailyCountdown == null) return;
        dailyTick += Time.unscaledDeltaTime;
        if (dailyTick < 0.5f) return;
        dailyTick = 0; TickDaily();
    }

    static IEnumerator Pulse(RectTransform r)
    {
        for (float t = 0; r != null; t += Time.unscaledDeltaTime) { r.localScale = Vector3.one * (1 + 0.04f * Mathf.Sin(t * 5)); yield return null; }
    }

    static IEnumerator Rise(Text t)
    {
        var r = t.rectTransform; var from = r.anchoredPosition;
        for (float k = 0; k < 1.4f; k += Time.unscaledDeltaTime)
        {
            if (t == null) yield break;
            r.anchoredPosition = from + new Vector2(0, 60 * Ui.Ease(k / 1.4f));
            var c = t.color; c.a = k < 1 ? 1 : 1 - (k - 1) / 0.4f; t.color = c;
            yield return null;
        }
        if (t != null) Destroy(t.gameObject);
    }

    /* ---------- contact support ---------- */

    public void OpenSupport()
    {
        if (app.net == null || !app.net.Online) { app.Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
        Panel(Loc.T("الدعم الفني"), out var body, new Vector2(560, 330));
        refreshOpen = null;
        Ui.Label(body, "اكتب مشكلتك أو اقتراحك وهنرد عليك في أقرب وقت", 14, Ui.GoldLight, TextAnchor.MiddleCenter).rectTransform
            .Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(520, 24), new Vector2(0, 0));
        var msg = Field(body, "رسالتك…", 15, true);
        ((RectTransform)msg.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(520, 130), new Vector2(0, -30));
        var contact = Field(body, "إيميلك أو رقمك (اختياري)", 14, false);
        ((RectTransform)contact.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(520, 38), new Vector2(0, -168));
        contact.text = user?.Str("google") ?? "";
        var send = Ui.Button(body, "ابعت", Ui.Gold, Ui.Ink, 17, () =>
        {
            Sfx.Tap();
            var text = msg.text.Trim();
            if (text.Length < 3) { app.Toast(Loc.T("اكتب رسالتك الأول")); return; }
            app.Send(new Dictionary<string, object> { ["t"] = "support", ["text"] = text, ["contact"] = contact.text.Trim(), ["app"] = "android " + Application.version + (Loc.En ? " en" : " ar") });
            Close();
        });
        ((RectTransform)send.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(180, 40), new Vector2(0, 0));
    }

    static InputField Field(Transform parent, string hintText, int size, bool multi)
    {
        var bg = Ui.Box(parent, "Field", new Color(1, 1, 1, 0.94f));
        bg.raycastTarget = true;
        var text = Ui.Label(bg.transform, "", size, Ui.Ink, multi ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft, Ui.Body);
        text.rectTransform.Fill(8); text.raycastTarget = false; text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
        var hint = Ui.Label(bg.transform, hintText, size, new Color(0, 0, 0, 0.38f), multi ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft, Ui.Body);
        hint.rectTransform.Fill(8);
        var f = bg.gameObject.AddComponent<InputField>();
        f.textComponent = text; f.placeholder = hint;
        f.lineType = multi ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
        f.characterLimit = multi ? 2000 : 120;
        return f;
    }

    void SetView(bool board)
    {
        Sfx.Tap();
        if (app.cafe != null) app.cafe.SetView(board);
        app.dominoTable?.ApplyView(); app.game?.ShowViewIcon();
        refreshOpen?.Invoke();
    }

    void Toggle(RectTransform list, string label, bool on, Action<bool> set)
    {
        var r = Row(list, 44, Card);
        At(Ui.Label(r, label, 16, Color.white, StartAlign, Ui.Bold).rectTransform, 14, 200, 40);
        Button b = null;
        b = Ui.Button(r, on ? "تشغيل" : "إيقاف", on ? Ui.Gold : new Color(1, 1, 1, 0.08f), on ? Ui.Ink : Ui.GoldLight, 14, () =>
        {
            on = !on; set(on);
            b.GetComponent<Image>().color = on ? Ui.Gold : new Color(1, 1, 1, 0.08f);
            var t = b.GetComponentInChildren<Text>(); t.Set(Loc.T(on ? "تشغيل" : "إيقاف")); t.color = on ? Ui.Ink : Ui.GoldLight;
        });
        At((RectTransform)b.transform, 384, 100, 32);
    }

    /* ---------- monthly prizes: Vodafone Cash for the best player of each game ---------- */

    public void OpenPrizes()
    {
        Panel(L("جايزة الشهر", "Monthly prize"), out var body, new Vector2(660, 360));
        refreshOpen = () =>
        {
            foreach (Transform c in body) Destroy(c.gameObject);
            bool signed = user != null && (!string.IsNullOrEmpty(user.Str("google")) || !string.IsNullOrEmpty(user.Str("apple")) || !string.IsNullOrEmpty(user.Str("phone")) || !string.IsNullOrEmpty(user.Str("email")) || user.Bool("facebook"));
            // how it works
            var top = Ui.Box(body, "How", Card).rectTransform;
            top.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(600, 50), new Vector2(0, 0));
            At(Ui.Picture(top, "Cup", Icon("trophy")).rectTransform, 12, 30, 30).GetComponent<RawImage>().color = Ui.Gold;
            var how = Ui.Label(top, "", 13, Ui.Gold, StartAlign, Ui.Bold);
            how.Set(prizeOn ? L("كل شهر، الأول في سباق الشهر بيكسب " + Money(prizeEgp) + " جنيه على فودافون كاش أو إنستاباي، بتوصل خلال ٢٤ ساعة من كتابة الرقم", "Every month the first of the monthly race wins " + Money(prizeEgp) + " EGP by Vodafone Cash or InstaPay, within 24 hours of entering the number") : L("جايزة الشهر متوقفة دلوقتي", "The monthly prize is paused right now"));
            how.horizontalOverflow = HorizontalWrapMode.Wrap; how.resizeTextForBestFit = true; how.resizeTextMinSize = 9; how.resizeTextMaxSize = 13;
            At(how.rectTransform, 50, 540, 44);

            var listArea = Ui.Rect("List", body); listArea.anchorMin = Vector2.zero; listArea.anchorMax = Vector2.one; listArea.offsetMin = new Vector2(0, 26); listArea.offsetMax = new Vector2(0, -58);
            var rows = Scroll(listArea, 6);
            var mine = user?.Arr("prizes") ?? new List<object>();
            if (mine.Count == 0)
            {
                var none = Row(rows, 60);
                var nl = Ui.Label(none, "", 14, Ui.GoldLight); nl.Set(L("لسه مكسبتش جايزة. العب أونلاين واطلع الأول في سباق الشهر!", "No prize yet. Play online and finish first in the monthly race!")); nl.rectTransform.Fill(6);
                var rb = Ui.Button(Row(rows, 44, new Color(0, 0, 0, 0)), "", Ui.Gold, Ui.Ink, 15, () => { Sfx.Tap(); OpenPrizeRace(); });
                ((RectTransform)rb.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(200, 40), Vector2.zero);
                rb.GetComponentInChildren<Text>().Set(L("شوف السباق", "See the race"));
            }
            foreach (var o in mine)
            {
                if (!(o is Dictionary<string, object> p)) continue;
                string st = p.Str("status"), game = p.Str("game");
                int id = (int)p.Num("id"), egp = (int)p.Num("egp");
                bool open = st == "unclaimed";
                var row = Row(rows, open ? 172 : 40, open ? new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.16f) : Card);
                var what = Ui.Label(row, "", 15, Color.white, StartAlign, Ui.Bold);
                var tt = Titles.List.Find(x => x.monthly == game);
                what.Set(Money(egp) + " " + Loc.T("جنيه") + "  ·  " + (tt != null ? tt.Name : game == "all" ? L("جايزة الشهر", "Monthly prize") : game) + "  ·  " + p.Str("month"));
                what.rectTransform.Place(new Vector2(Loc.En ? 0 : 1, 1), new Vector2(Loc.En ? 0 : 1, 1), new Vector2(420, 36), new Vector2(Loc.En ? 12 : -12, -2));
                string stText = st == "pending" ? L("بيتحول خلال ٢٤ ساعة · ", "Paying within 24h · ") + p.Str("phone") : st == "paid" ? Loc.T("اتحولت") + " ✓" : st == "rejected" ? Loc.T("اترفضت") : st == "expired" ? Loc.T("انتهى وقتها") : Loc.T("اكتب رقمك");
                var stl = Ui.Label(row, "", 13, st == "paid" ? new Color(0.5f, 0.95f, 0.5f) : st == "rejected" || st == "expired" ? new Color(1f, 0.55f, 0.5f) : Ui.Gold, Loc.En ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, Ui.Bold);
                stl.Set(stText);
                stl.rectTransform.Place(new Vector2(Loc.En ? 1 : 0, 1), new Vector2(Loc.En ? 1 : 0, 1), new Vector2(170, 36), new Vector2(Loc.En ? -10 : 10, -2));
                if (!open) continue;
                if (!string.IsNullOrEmpty(p.Str("note"))) { var nt = Ui.Label(row, "", 11, new Color(1f, 0.7f, 0.6f), TextAnchor.MiddleCenter); nt.Set(p.Str("note")); nt.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(580, 16), new Vector2(0, -34)); }
                if (!signed)
                {
                    var hint = Ui.Label(row, "سجّل دخول الأول عشان نقدر نحولك الجايزة", 13, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
                    hint.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(330, 40), new Vector2(Loc.En ? -120 : 120, 8));
                    var sb = Ui.Button(row, "تسجيل الدخول بجوجل", Color.white, Ui.Ink, 14, SignIn);
                    ((RectTransform)sb.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(210, 40), new Vector2(Loc.En ? 180 : -180, 8));
                    continue;
                }
                // how to be paid: Vodafone Cash (010) or InstaPay (any Egyptian mobile)
                string method = PlayerPrefs.GetString("wallet.method", "vf");
                var field = WalletField(row);
                ((RectTransform)field.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(300, 42), new Vector2(Loc.En ? -90 : 90, 8));
                var vfB = Ui.Button(row, "", Card, Color.white, 14, null); var ipB = Ui.Button(row, "", Card, Color.white, 14, null);
                ((RectTransform)vfB.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(200, 34), new Vector2(Loc.En ? -104 : 104, 86));
                ((RectTransform)ipB.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(200, 34), new Vector2(Loc.En ? 104 : -104, 86));
                vfB.GetComponentInChildren<Text>().Set(L("فودافون كاش", "Vodafone Cash")); ipB.GetComponentInChildren<Text>().Set(L("إنستاباي", "InstaPay"));
                var vfRing = Ui.Ring(vfB.transform, Ui.Gold); var ipRing = Ui.Ring(ipB.transform, Ui.Gold);
                var hintText = field.placeholder as Text;
                void Pick(string m)
                {
                    method = m;
                    vfRing.enabled = m == "vf"; ipRing.enabled = m == "instapay";
                    vfB.GetComponent<Image>().color = m == "vf" ? new Color(0.9f, 0.1f, 0.1f, 0.55f) : Card;
                    ipB.GetComponent<Image>().color = m == "instapay" ? new Color(0.36f, 0.18f, 0.56f, 0.75f) : Card;
                    if (hintText != null) hintText.Set(m == "vf" ? L("رقم فودافون كاش 010xxxxxxxx", "Vodafone Cash number 010xxxxxxxx") : L("رقم موبايلك على إنستاباي 01xxxxxxxxx", "Your InstaPay mobile 01xxxxxxxxx"));
                }
                vfB.onClick.AddListener(() => { Sfx.Tap(); Pick("vf"); });
                ipB.onClick.AddListener(() => { Sfx.Tap(); Pick("instapay"); });
                Pick(method);
                // a phone number is personal data: only from a grown-up (Google Play's Families policy, COPPA)
                var adult = Ui.Button(row, "☐ " + Loc.T("عندي ١٨ سنة أو أكتر، أو ولي أمري بيكتب الرقم"), new Color(1, 1, 1, 0.06f), Color.white, 11, null);
                ((RectTransform)adult.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(580, 22), new Vector2(0, 54));
                bool grown = false;
                var adultText = adult.GetComponentInChildren<Text>();
                adult.onClick.AddListener(() => { Sfx.Tap(); grown = !grown; adultText.Set((grown ? "☑ " : "☐ ") + Loc.T("عندي ١٨ سنة أو أكتر، أو ولي أمري بيكتب الرقم")); });
                var go = Ui.Button(row, "ابعت الرقم", Ui.Gold, Ui.Ink, 16, () =>
                {
                    Sfx.Tap();
                    if (!grown) { app.Toast(Loc.T("الجوايز الفلوس لازم يستلمها حد عنده ١٨ سنة أو ولي الأمر")); return; }
                    var phone = field.text.Trim();
                    if (phone.Length < 10) { app.Toast(method == "vf" ? Loc.T("اكتب رقم فودافون صحيح يبدأ بـ 010") : L("اكتب رقم موبايل مصري صحيح", "Enter a valid Egyptian mobile number")); return; }
                    PlayerPrefs.SetString("wallet", phone); PlayerPrefs.SetString("wallet.method", method);
                    app.Send(new Dictionary<string, object> { ["t"] = "prizeClaim", ["id"] = (double)id, ["phone"] = phone, ["method"] = method });
                });
                ((RectTransform)go.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(150, 42), new Vector2(Loc.En ? 160 : -160, 8));
            }
            var terms = Ui.Label(body, "", 10, new Color(1, 1, 1, 0.5f), TextAnchor.MiddleCenter);
            terms.Set(L("١٨+ وساكن في مصر · الاشتراك ببلاش ومفيش مشتريات بتفرق · جوجل وأبل مش راعيين للجايزة", "18+, living in Egypt · free to enter, purchases don't count · Google and Apple are not sponsors"));
            terms.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(600, 20), new Vector2(0, 2));
        };
        refreshOpen();
    }

    static InputField WalletField(Transform parent)
    {
        var bg = Ui.Box(parent, "Wallet", new Color(1, 1, 1, 0.94f));
        bg.raycastTarget = true;
        var text = Ui.Label(bg.transform, "", 19, Ui.Ink, TextAnchor.MiddleCenter, Ui.Bold);
        text.rectTransform.Fill(6); text.raycastTarget = false; text.supportRichText = false;
        var hint = Ui.Label(bg.transform, "رقم فودافون كاش 010xxxxxxxx", 14, new Color(0, 0, 0, 0.38f), TextAnchor.MiddleCenter, Ui.Body);
        hint.rectTransform.Fill(6);
        var f = bg.gameObject.AddComponent<InputField>();
        f.textComponent = text; f.placeholder = hint; f.characterLimit = 14;
        f.contentType = InputField.ContentType.IntegerNumber;
        f.keyboardType = TouchScreenKeyboardType.PhonePad;
        f.text = PlayerPrefs.GetString("wallet", "");
        return f;
    }

    /* ---------- the shop ---------- */

    // coins are not sold: the shop's first tab is free coins (a rewarded ad); coins also come from games, the daily
    // reward, missions, the season track and tournaments
    long adReward = 2_000;
    // a watched ad the server hasn't paid for yet. While the video plays the game is paused and Android often drops
    // the connection, so "adWatched" is sent once it is back (and again after a reconnect, until the reward arrives).
    string pendingAd;
    void SendAdWatched(string ticket) { pendingAd = ticket; StartCoroutine(AdWatchedWhenOnline(ticket)); }
    IEnumerator AdWatchedWhenOnline(string ticket)
    {
        for (float t = 0; t < 60f && pendingAd == ticket && !(app.net != null && app.net.Open); t += 0.25f)
        {
            if (t == 0) app.net?.Resume();
            yield return new WaitForSecondsRealtime(0.25f);
        }
        if (pendingAd == ticket) app.Send(new Dictionary<string, object> { ["t"] = "adWatched", ["ticket"] = ticket });
    }
    string AdLabel => Loc.T("إعلان") + " +" + Loc.Short(adReward);   // clearly an ad (Families policy)

    // the shop's skin tabs: boards and pieces each for dominoes, tawla and chess; then dice, hats, drinks
    static readonly string[] GameTabs = { "دومينو", "طاولة", "شطرنج" };
    static readonly string[] BoardCats = { "felt", "tawla", "chess" }, PieceCats = { "tiles", "checkers", "pieces" };
    int shopGame, invTab, invGame;
    public int ShopGame { set => shopGame = value; }
    static string CatOf(int tab, int game) => tab == 0 ? BoardCats[game] : tab == 1 ? PieceCats[game] : tab == 2 ? "dice" : tab == 3 ? "hat" : tab == 4 ? "drink" : "win";

    public void OpenShop(int tab)
    {
        shopTab = tab; Track("shop_open");
        Panel(Loc.T("المتجر"), out var body, new Vector2(700, 372));
        refreshOpen = () =>
        {
            foreach (Transform c in body) Destroy(c.gameObject);
            var area = Tabs(body, new[] { "كوينز ببلاش", "ترابيزات", "قطع", "زهر", "طربوش", "مشروب", "احتفال", "عروض", "المخزن" }, shopTab, i => { shopTab = i; refreshOpen(); });
            // your coins, bottom corner; your collection, the other corner
            var have = Ui.Label(area, Loc.T("رصيدك") + ": " + ((long)(user?.Num("coins") ?? 0)).ToString("N0"), 13, Ui.GoldLight, StartAlign, Ui.Bold);
            have.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(640, 20), new Vector2(0, -6));
            var mine = Ui.Button(area, Loc.T("مجموعتي"), new Color(1, 1, 1, 0.08f), Ui.Gold, 12, () => { Sfx.Tap(); Close(); OpenCollection(shopTab >= 1 && shopTab <= 6 ? shopTab - 1 : 0); });
            ((RectTransform)mine.transform).Place(new Vector2(Loc.En ? 1 : 0, 0), new Vector2(Loc.En ? 1 : 0, 0), new Vector2(110, 24), new Vector2(Loc.En ? -60 : 60, -4));
            var row = Ui.Rect("Cards", area); row.anchorMin = Vector2.zero; row.anchorMax = Vector2.one; row.offsetMin = new Vector2(0, 22); row.offsetMax = Vector2.zero;
            if (shopTab == 0 && Ads.Offered)
            {
                // free coins: watch an ad (coins can't be bought)
                int left = (int)(user?.Num("adsLeft") ?? 0);
                var c = ShopCard(row, 0, 1);
                c.sizeDelta = new Vector2(320, c.sizeDelta.y);
                var vi = Ui.Picture(c, "Icon", Icon("video")); vi.color = Ui.Gold; vi.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(50, 50), new Vector2(0, -14));
                Ui.Label(c, Loc.T("شوف إعلان وخد") + " " + Loc.Short(adReward) + " " + Loc.T("كوين"), 18, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 30), new Vector2(0, -70));
                Ui.Label(c, Loc.T("فاضلك النهارده") + ": " + left, 12, Ui.GoldLight, TextAnchor.MiddleCenter).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 20), new Vector2(0, -96));
                BuyButton(c, left > 0 ? Loc.T("شوف الإعلان") : Loc.T("خلصت إعلانات النهارده"), left > 0 ? Ui.Gold : new Color(1, 1, 1, 0.1f), left > 0 ? Ui.Ink : Ui.GoldLight, () => { if (left > 0) WatchAd(); else app.Toast(Loc.T("خلصت إعلانات النهارده، تعالى بكرة")); });
            }
            else if (shopTab <= 6)
            {
                int t = shopTab - 1;
                if (t <= 1) row = GameSwitch(row, shopGame, g => { shopGame = g; refreshOpen(); });
                string cat = CatOf(t, shopGame);
                var items = new List<Skins.Def>(Skins.Of(cat)).FindAll(Skins.OnSale);
                for (int i = 0; i < items.Count; i++) SkinCard(ShopCard(row, i, items.Count), items[i], false);
                var note = Ui.Label(area, Loc.T(Note(cat)), 11, new Color(1, 1, 1, 0.55f));
                note.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(460, 16), new Vector2(0, 14));
            }
            else if (shopTab == 7) DrawOffers(row);
            else DrawInventory(row);
        };
        refreshOpen();
    }

    /// A card of a set width in a row of `n` (the offers and the inventory: wider than the skin cards).
    static RectTransform WideCard(RectTransform row, int i, int n, float w)
    {
        const float Gap = 12;
        int k = Loc.En ? i : n - 1 - i;
        var c = Ui.Box(row, "Card", Card).rectTransform;
        c.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(w, 186), new Vector2((k - (n - 1) / 2f) * (w + Gap), 0));
        return c;
    }
    static Text CardText(RectTransform c, string text, int size, Color color, float y, float h, bool bold = false)
    {
        var l = Ui.Label(c, text, size, color, TextAnchor.MiddleCenter, bold ? Ui.Bold : null);
        l.horizontalOverflow = HorizontalWrapMode.Wrap;
        l.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(c.sizeDelta.x - 16, h), new Vector2(0, y));
        return l;
    }

    // the offers' kinds: memberships (and the starter pack), the double-win boosts, skin sets, sticker packs
    static readonly string[] OfferKinds = { "VIP", "مضاعفات", "أطقم", "ملصقات" };
    int offerKind;
    public int OfferKind { set => offerKind = value; }
    /// Opens the shop's Offers on one kind (0 VIP and starter, 1 doublers, 2 sets, 3 stickers).
    public void OpenOffers(int kind) { offerKind = kind; OpenShop(7); }

    /// A row of small skin or sticker pictures across a card, its top at `y`.
    void PictureRow(RectTransform c, IList<Texture> pics, IList<Color> tints, float size, float y)
    {
        for (int i = 0; i < pics.Count; i++)
        {
            int k = Loc.En ? i : pics.Count - 1 - i;
            var p = Ui.Picture(c, "Pic", pics[i]); p.color = tints[i];
            p.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(size, size), new Vector2((k - (pics.Count - 1) / 2f) * (size + 6), y));
        }
    }
    static string Egp(int n) => n + " " + Loc.T("ج.م");

    /// Offers on Google Play: VIP, the no-ads plan and the starter pack; the double-win boosts (49 EGP for 5
    /// matches, 89 for 10); themed skin sets; sticker packs.
    void DrawOffers(RectTransform row)
    {
        row = Chips(row, OfferKinds, offerKind, 110, i => { offerKind = i; refreshOpen(); });
        if (offerKind == 1)
        {
            var packs = new[] { ("boost_win2x_5", 5, 49), ("boost_win2x_10", 10, 89) };
            for (int i = 0; i < packs.Length; i++)
            {
                var (id, matches, egp) = packs[i];
                var c = WideCard(row, i, 2, 250);
                BoostIcon(c, 50, new Vector2(0, -10));
                CardText(c, Loc.T("ضاعف كوينز المكسب"), 16, Ui.Gold, -64, 24, true);
                CardText(c, Loc.En ? "for " + matches + " matches" : "لمدة " + (matches == 5 ? "٥" : "١٠") + " ماتشات", 13, Color.white, -88, 20);
                CardText(c, Loc.T("كل ماتش تكسبه عليه كوينز بيتضاعف"), 11, new Color(1, 1, 1, 0.6f), -110, 30);
                BuyButton(c, Egp(egp), Ui.Gold, Ui.Ink, () => Billing.Buy(id));
            }
            return;
        }
        if (offerKind == 2)
        {
            // the Andalusian set: a table, tiles, dice and checkers that match, and that coins can't buy
            string[] set = { "felt_andalus", "tiles_andalus", "dice_andalus", "checkers_andalus" };
            bool have = Skins.Packs.Contains("bundle_andalus");
            var c = WideCard(row, 0, 1, 440);
            var pics = new List<Texture>(); var tints = new List<Color>();
            foreach (var id in set) { pics.Add(Skins.Picture(id, out var t)); tints.Add(t); }
            PictureRow(c, pics, tints, 58, -10);
            CardText(c, Loc.T("الطقم الأندلسي"), 17, Ui.Gold, -74, 24, true);
            CardText(c, Loc.T("ترابيزة ودومينو وزهر وقشاط على نفس الذوق، مش بتتشترى بالكوينز"), 12, Color.white, -98, 34);
            if (have) BuyButton(c, Loc.T("عندك الطقم ده"), new Color(1, 1, 1, 0.1f), Ui.GoldLight, () => Sfx.Tap());
            else BuyButton(c, Egp(129), Ui.Gold, Ui.Ink, () => Billing.Buy("bundle_andalus"));
            return;
        }
        if (offerKind == 3)
        {
            // the café sticker pack: six drawn stickers, each with its phrase
            bool have = Skins.Packs.Contains("stickers_cafe");
            var c = WideCard(row, 0, 1, 440);
            var pics = new List<Texture>(); var tints = new List<Color>();
            foreach (var k in QuickChat.CafeStickers) { pics.Add(QuickChat.Sticker(k)); tints.Add(Color.white); }
            PictureRow(c, pics, tints, 62, -8);
            CardText(c, Loc.T("ملصقات القهوة"), 17, Ui.Gold, -76, 24, true);
            CardText(c, Loc.T("٦ ملصقات جديدة بكلام القهوة تبعتها وانت بتلعب"), 12, Color.white, -100, 30);
            if (have) BuyButton(c, Loc.T("عندك الملصقات دي"), new Color(1, 1, 1, 0.1f), Ui.GoldLight, () => Sfx.Tap());
            else BuyButton(c, Egp(29), Ui.Gold, Ui.Ink, () => Billing.Buy("stickers_cafe"));
            return;
        }
        // VIP, the no-ads plan, and (until bought) the starter pack
        bool starter = !Skins.Packs.Contains("starter_pack");
        int n = starter ? 3 : 2, at = 0;
        if (starter)
        {
            var c = WideCard(row, at++, n, 204);
            var pic = Ui.Picture(c, "Tiles", Skins.Picture("tiles_latte", out var tt)); pic.color = tt;
            pic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(64, 40), new Vector2(-22, -14));
            BoostIcon(c, 40, new Vector2(34, -12));
            CardText(c, Loc.T("عرض البداية"), 16, Ui.Gold, -64, 24, true);
            CardText(c, Loc.T("دومينو حصري + مضاعف كوينز ×٢ لـ ٥ ماتشات"), 12, Color.white, -88, 34);
            CardText(c, Loc.T("مرة واحدة بس"), 11, new Color(1, 1, 1, 0.6f), -122, 16);
            BuyButton(c, Egp(35), Ui.Gold, Ui.Ink, () => Billing.Buy("starter_pack"));
        }
        {
            var c = WideCard(row, at++, n, 204);
            var vi = Ui.Picture(c, "Icon", Icon("t_crown")); vi.color = Ui.Gold; vi.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(44, 44), new Vector2(0, -12));
            CardText(c, "VIP", 18, Ui.Gold, -62, 26, true);
            CardText(c, Loc.T("من غير إعلانات، ومضاعف كوينز كل أسبوع، وشارة VIP جنب اسمك"), 12, Color.white, -88, 50);
            if (Skins.Vip)
            {
                var d = System.DateTimeOffset.FromUnixTimeMilliseconds((long)Skins.VipUntil).ToLocalTime();
                BuyButton(c, Loc.T("مفعّل لحد") + " " + d.Day + "/" + d.Month, new Color(1, 1, 1, 0.1f), Ui.GoldLight, () => Sfx.Tap());
            }
            else BuyButton(c, Egp(249) + " / " + Loc.T("شهر"), Ui.Gold, Ui.Ink, () => Billing.Buy(Billing.Vip));
        }
        {
            // the no-ads plan: 199 EGP a month on Google Play (a subscription, cancelled any time in Google Play)
            var c = WideCard(row, at++, n, 204);
            var vi = Ui.Picture(c, "Icon", Icon("video")); vi.color = Ui.GoldLight; vi.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(40, 40), new Vector2(0, -14));
            CardText(c, "بدون إعلانات", 16, Ui.Gold, -64, 24, true);
            CardText(c, Application.platform == RuntimePlatform.IPhonePlayer ? "مفيش إعلانات بين الأدوار لمدة شهر، وبيتجدد كل شهر. تقدر تلغيه في أي وقت من إعدادات الآيفون" : "مفيش إعلانات بين الأدوار لمدة شهر، وبيتجدد كل شهر. تقدر تلغيه في أي وقت من جوجل بلاي", 11, Color.white, -88, 52);
            double until = user != null ? user.Num("adFreeUntil") : 0;
            if (until > App.LocalMs())
            {
                var d = System.DateTimeOffset.FromUnixTimeMilliseconds((long)until).ToLocalTime();
                BuyButton(c, Loc.T("مفعّل لحد") + " " + d.Day + "/" + d.Month, new Color(1, 1, 1, 0.1f), Ui.GoldLight, () => Sfx.Tap());
            }
            else BuyButton(c, "199 " + Loc.T("ج.م") + " / " + Loc.T("شهر"), Ui.Gold, Ui.Ink, () => Billing.Buy(Billing.NoAds));
        }
        // the iPhone: the subscriptions' terms and privacy policy under them, and getting purchases back (App Store rules)
        if (Application.platform == RuntimePlatform.IPhonePlayer || App.Recording)
        {
            string web = app.net != null ? app.net.HttpBase : "https://qimma-labs.com/boardbattles";
            var links = new (string, Action)[] {
                ("الشروط", () => Application.OpenURL(web + "/terms")),
                ("الخصوصية", () => Application.OpenURL(web + "/privacy")),
                ("رجّع مشترياتي", () => { Billing.RestoreNow(); app.Toast(Loc.T("بندوّر على مشترياتك…")); }),
            };
            for (int i = 0; i < links.Length; i++)
            {
                var (label, go) = links[i];
                int k = Loc.En ? i : links.Length - 1 - i;
                var b = Ui.Button(row, label, new Color(1, 1, 1, 0.06f), Ui.GoldLight, 12, () => { Sfx.Tap(); go(); });
                ((RectTransform)b.transform).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(130, 26), new Vector2((k - 1) * 140, -112));
            }
        }
    }

    // the inventory's kinds: the boosts, then your skins kind by kind (pick the one to play with)
    static readonly string[] InvKinds = { "مضاعفات", "ترابيزات", "قطع", "زهر", "طربوش", "مشروب", "احتفال" };
    int invKind;
    public int InvKind { set => invKind = value; }

    /// A row of small chips across the top of `row`; returns the space under them.
    RectTransform Chips(RectTransform row, string[] labels, int sel, float w, Action<int> pick)
    {
        for (int i = 0; i < labels.Length; i++)
        {
            int k = Loc.En ? i : labels.Length - 1 - i, idx = i;
            var b = Ui.Button(row, labels[i], i == sel ? Ui.Gold : new Color(1, 1, 1, 0.06f), i == sel ? Ui.Ink : new Color(1, 1, 1, 0.7f), 12, () => { Sfx.Tap(); pick(idx); });
            var bt = b.GetComponentInChildren<Text>(); if (bt != null) FitText.OneLine(bt);
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(w, 24), new Vector2((k - (labels.Length - 1) / 2f) * (w + 6), 0));
        }
        var rest = Ui.Rect("Below", row); rest.anchorMin = Vector2.zero; rest.anchorMax = Vector2.one; rest.offsetMin = Vector2.zero; rest.offsetMax = new Vector2(0, -28);
        return rest;
    }

    /// The inventory: boosts you keep until you switch them on, and your skins of each kind, to pick the one you
    /// play with (two dice? choose which one rolls).
    void DrawInventory(RectTransform row)
    {
        row = Chips(row, InvKinds, invKind, 84, i => { invKind = i; refreshOpen(); });
        if (invKind > 0)
        {
            int t = invKind - 1;
            if (t <= 1) row = GameSwitch(row, invGame, g => { invGame = g; refreshOpen(); });
            string cat = CatOf(t, invGame);
            var have = new List<Skins.Def>(Skins.Of(cat)).FindAll(d => Skins.Owns(d.id));
            for (int i = 0; i < have.Count; i++) SkinCard(ShopCard(row, i, have.Count), have[i], true);
            if (have.Count <= 1)
            {
                var hint = Ui.Label(row, Loc.T("لما يبقى عندك أكتر من واحد، اختار هنا اللي تلعب بيه"), 11, new Color(1, 1, 1, 0.55f));
                hint.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(600, 16), new Vector2(0, -2));
            }
            return;
        }
        var b = user?.Obj("boosts")?.Obj("win2x");
        int owned = b != null ? (int)b.Num("owned") : 0, left = b != null ? (int)b.Num("left") : 0;
        var c = WideCard(row, 0, 2, 300);
        BoostIcon(c, 50, new Vector2(0, -10));
        CardText(c, Loc.T("ضاعف كوينز المكسب"), 16, Ui.Gold, -64, 24, true);
        CardText(c, Loc.T("عندك") + ": " + owned + "  ·  " + Loc.T("كل واحد ٥ ماتشات"), 13, Color.white, -88, 20);
        CardText(c, left > 0 ? Loc.T("شغّال دلوقتي، فاضل") + " " + left + " " + Loc.T("ماتشات") : Loc.T("بيضاعف الكوينز اللي تكسبها في الماتشات اللي عليها رهان"), 11, left > 0 ? new Color(0.55f, 0.9f, 0.6f) : new Color(1, 1, 1, 0.6f), -110, 30);
        if (owned > 0) BuyButton(c, Loc.T("شغّله"), Ui.Gold, Ui.Ink, () => app.Send(new Dictionary<string, object> { ["t"] = "useBoost", ["kind"] = "win2x" }));
        else BuyButton(c, Loc.T("هات من العروض"), new Color(1, 1, 1, 0.1f), Ui.Gold, () => { shopTab = 7; offerKind = 1; refreshOpen(); });
        // your skins live in your collection
        var k = WideCard(row, 1, 2, 300);
        var ci = Ui.Picture(k, "Icon", Icon("chest")); ci.color = Ui.Gold; ci.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(48, 48), new Vector2(0, -10));
        CardText(k, Loc.T("مجموعتي"), 16, Ui.Gold, -64, 24, true);
        int mine = 0, total = 0; foreach (var d in Skins.All) { total++; if (Skins.Owns(d.id)) mine++; }
        CardText(k, Loc.T("كل مجموعتك") + " " + mine + " / " + total, 13, Color.white, -88, 20);
        BuyButton(k, Loc.T("افتح مجموعتي"), new Color(1, 1, 1, 0.1f), Ui.Gold, () => { Close(); OpenCollection(0); });
    }

    /// Your collection: every skin you have (the classic ones too), kind by kind, to wear with a tap.
    public void OpenCollection(int tab)
    {
        invTab = Mathf.Clamp(tab, 0, 6);
        Panel(Loc.T("مجموعتي"), out var body, new Vector2(700, 372));
        refreshOpen = () =>
        {
            foreach (Transform c in body) Destroy(c.gameObject);
            var area = Tabs(body, new[] { "ترابيزات", "قطع", "زهر", "طربوش", "مشروب", "احتفال", "ألقاب" }, invTab, i => { invTab = i; refreshOpen(); });
            if (invTab == 6) { DrawMyTitles(area); return; }
            var row = Ui.Rect("Cards", area); row.anchorMin = Vector2.zero; row.anchorMax = Vector2.one; row.offsetMin = new Vector2(0, 22); row.offsetMax = Vector2.zero;
            if (invTab <= 1) row = GameSwitch(row, invGame, g => { invGame = g; refreshOpen(); });
            string cat = CatOf(invTab, invGame);
            var all = new List<Skins.Def>(Skins.Of(cat));
            var have = all.FindAll(d => Skins.Owns(d.id));
            for (int i = 0; i < have.Count; i++) SkinCard(ShopCard(row, i, have.Count), have[i], true);
            // how many of this kind you have, all kinds together, and the way to the shop for the rest
            int total = 0, mineAll = 0; foreach (var d in Skins.All) { total++; if (Skins.Owns(d.id)) mineAll++; }
            var count = Ui.Label(area, Loc.T("عندك") + " " + have.Count + " / " + all.Count + "   ·   " + Loc.T("كل مجموعتك") + " " + mineAll + " / " + total, 13, Ui.GoldLight, StartAlign, Ui.Bold);
            count.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(640, 20), new Vector2(0, -6));
            var shop = Ui.Button(area, Loc.T("المتجر"), Ui.Gold, Ui.Ink, 12, () => { Sfx.Tap(); Close(); shopGame = invGame; OpenShop(invTab <= 5 ? invTab + 1 : 0); });
            ((RectTransform)shop.transform).Place(new Vector2(Loc.En ? 1 : 0, 0), new Vector2(Loc.En ? 1 : 0, 0), new Vector2(110, 24), new Vector2(Loc.En ? -60 : 60, -4));
        };
        refreshOpen();
    }

    /// Your titles: wear one (it shows under your name for everyone), or none.
    void DrawMyTitles(RectTransform area)
    {
        var mine = user?.Arr("titles") ?? new List<object>();
        string worn = user?.Str("title");
        var how = Ui.Label(area, "", 11, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter);
        how.Set(Loc.T("الألقاب بتيجي من البطولات والإدارة، وأحسن لاعب في كل لعبة كل شهر بياخد لقب «لاعب الشهر»"));
        how.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(640, 18), new Vector2(0, -4));
        var listArea = Ui.Rect("List", area); listArea.anchorMin = Vector2.zero; listArea.anchorMax = Vector2.one; listArea.offsetMin = new Vector2(0, 20); listArea.offsetMax = Vector2.zero;
        var have = new List<Dictionary<string, object>>();
        foreach (var o in mine) if (o is Dictionary<string, object> d && Titles.Get(d.Str("id")) != null) have.Add(d);
        if (have.Count == 0)
        {
            Ui.Label(listArea, "لسه معندكش ألقاب", 15, Ui.GoldLight).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(600, 30), new Vector2(0, -40));
            // what the monthly titles look like: something to play for
            int k = 0;
            foreach (var t in Titles.List)
            {
                if (string.IsNullOrEmpty(t.monthly)) continue;
                var b = Titles.Badge(listArea, t.id, 12);
                b.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), b.sizeDelta, new Vector2(((k % 2) - 0.5f) * 250, -100 - (k / 2) * 40));
                k++;
            }
            return;
        }
        var list = Scroll(listArea, 4);
        foreach (var d in have)
        {
            string id = d.Str("id");
            bool on = id == worn;
            var row = Row(list, 44, on ? new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.18f) : Card);
            var b = Titles.Badge(row, id, 13);
            At(b, 12, b.sizeDelta.x, b.sizeDelta.y);
            double until = d.Num("until");
            if (until > 0)
            {
                var u = DateTimeOffset.FromUnixTimeMilliseconds((long)until).ToLocalTime();
                var ul = Ui.Label(row, "", 11, new Color(1, 1, 1, 0.55f), StartAlign);
                ul.Set(Loc.T("لحد") + " " + u.ToString("dd/MM/yyyy"));
                At(ul.rectTransform, 24 + b.sizeDelta.x, 140, 28);
            }
            var btn = Ui.Button(row, on ? "اقلعه" : "البسه", on ? new Color(1, 1, 1, 0.1f) : Ui.Gold, on ? Ui.GoldLight : Ui.Ink, 13, () =>
            {
                Sfx.Tap();
                app.Send(new Dictionary<string, object> { ["t"] = "wearTitle", ["id"] = on ? null : id });
            });
            ((RectTransform)btn.transform).Place(new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(110, 32), new Vector2(Loc.En ? -8 : 8, 0));
        }
    }

    /// Dominoes · tawla · chess, above the cards; returns the space left for them.
    RectTransform GameSwitch(RectTransform row, int sel, Action<int> pick)
    {
        for (int i = 0; i < GameTabs.Length; i++)
        {
            int k = Loc.En ? i : GameTabs.Length - 1 - i, idx = i;
            var b = Ui.Button(row, GameTabs[i], i == sel ? Ui.Gold : new Color(1, 1, 1, 0.06f), i == sel ? Ui.Ink : new Color(1, 1, 1, 0.7f), 12, () => { Sfx.Tap(); pick(idx); });
            ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(96, 24), new Vector2((k - 1) * 102, 0));
        }
        var rest = Ui.Rect("Below", row); rest.anchorMin = Vector2.zero; rest.anchorMax = Vector2.one; rest.offsetMin = Vector2.zero; rest.offsetMax = new Vector2(0, -26);
        return rest;
    }

    static string Note(string cat) => cat == "felt" ? "ترابيزة الدومينو بتبان ليك وانت بتلعب" : cat == "tawla" ? "الطاولة بتبان ليك وانت بتلعب" : cat == "chess" ? "رقعة الشطرنج بتبان ليك وانت بتلعب"
        : cat == "tiles" ? "قطع الدومينو اللي في إيدك وعلى الترابيزة" : cat == "checkers" ? "قشاط الطاولة بتاعك" : cat == "pieces" ? "عساكر الشطرنج بتاعتك"
        : cat == "dice" ? "الزهر في الطاولة واللودو" : cat == "win" ? "احتفالك بيظهر لكل اللي على الترابيزة لما تكسب" : cat == "hat" ? "الطربوش بيبان لكل اللي على الترابيزة (للرجالة)" : "المشروب بيبان قدامك لكل اللي على الترابيزة";

    /// One skin's card: its picture and name, and wear / worn / buy / from the season.
    void SkinCard(RectTransform c, Skins.Def s, bool collection)
    {
        float w = c.sizeDelta.x;
        var pic = Ui.Picture(c, "Look", Skins.Picture(s.id, out var tint)); pic.color = tint;
        var size = s.cat == "tiles" ? new Vector2(Mathf.Min(96, w - 12), Mathf.Min(48, (w - 12) / 2)) : new Vector2(Mathf.Min(64, w - 16), Mathf.Min(64, w - 16));
        pic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), size, new Vector2(0, s.cat == "tiles" ? -26 : -12));
        // see it in 3D first: a small button over the picture (and the picture itself) opens it turning slowly
        if (SkinPreview.Has(s.cat))
        {
            var see = Ui.Button(c, "3D", new Color(0, 0, 0, 0.55f), Ui.Gold, 11, () => { Sfx.Tap(); OpenPreview(s, collection); });
            ((RectTransform)see.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(30, 20), new Vector2(-4, -4));
            pic.raycastTarget = true;
            pic.gameObject.AddComponent<Button>().onClick.AddListener(() => { Sfx.Tap(); OpenPreview(s, collection); });
        }
        bool owned = Skins.Owns(s.id), wearing = Skins.Worn(s.cat) == s.id;
        // not yours yet: it can also be won by watching ads (a second button above the price)
        int adsNeed = owned || collection ? 0 : Skins.AdsFor(s);
        var nm = Ui.Label(c, Loc.T(s.name), 13, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
        nm.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(w - 4, adsNeed > 0 ? 24 : 36), new Vector2(0, adsNeed > 0 ? -86 : -96));
        nm.horizontalOverflow = HorizontalWrapMode.Wrap;
        if (adsNeed > 0) FitText.OneLine(nm);   // one line, smaller if long (two lines ran under the ad button)
        if (adsNeed > 0 && Ads.Offered)
        {
            int have = Skins.AdsWatched(s.id);
            var ab = Ui.Button(c, "▶ " + Loc.T("إعلان") + " " + have + "/" + adsNeed, new Color32(0xc8, 0x26, 0x48, 0xff), Color.white, 12, () => { Sfx.Tap(); WatchSkinAd(s.id); });
            ((RectTransform)ab.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(w - 16, 26), new Vector2(0, 44));
            // how far along: a thin bar under the label
            if (have > 0)
            {
                var bar = Ui.Box(ab.transform, "Bar", Ui.Gold); bar.raycastTarget = false;
                bar.rectTransform.anchorMin = new Vector2(0, 0); bar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(have / (float)adsNeed), 0);
                bar.rectTransform.offsetMin = Vector2.zero; bar.rectTransform.offsetMax = new Vector2(0, 3);
            }
        }
        if (s.ev != null)
        {
            var tag = Ui.Label(c, Loc.T(s.ev == "ramadan" ? "عرض رمضان" : "عرض العيد"), 10, new Color(1f, 0.75f, 0.35f), TextAnchor.MiddleCenter, Ui.Bold);
            tag.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(w - 8, 14), new Vector2(0, -2));
        }
        if (s.pack != null)
        {
            var tag = Ui.Label(c, Loc.T(s.pack == "starter_pack" ? "عرض البداية" : "طقم"), 10, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
            tag.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(w - 8, 14), new Vector2(0, -2));
        }
        if (s.pass)
        {
            var tag = Ui.Label(c, Loc.T("الموسم"), 10, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
            tag.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(w - 8, 14), new Vector2(0, -2));
        }
        if (wearing) BuyButton(c, Loc.T("متلبس"), new Color(1, 1, 1, 0.1f), Ui.GoldLight, null);
        else if (owned) BuyButton(c, Loc.T("البس"), new Color32(0xc8, 0x26, 0x48, 0xff), Color.white, () => app.Send(new Dictionary<string, object> { ["t"] = "equipSkin", ["id"] = s.id }));
        else if (s.pass) BuyButton(c, Loc.T("من الموسم"), new Color(1, 1, 1, 0.08f), Ui.Gold, () => { Close(); OpenSeason(); });
        else if (s.pack != null) BuyButton(c, Loc.T("من العروض"), new Color(1, 1, 1, 0.08f), Ui.Gold, () => { Close(); OpenOffers(s.pack == "starter_pack" ? 0 : 2); });
        else BuyButton(c, Loc.Short(s.price), Ui.Gold, Ui.Ink, () =>
        {
            if ((user?.Num("coins") ?? 0) < s.price) { app.Toast(Loc.T("رصيدك مش كفاية")); return; }
            app.Send(new Dictionary<string, object> { ["t"] = "buySkin", ["id"] = s.id }); FacebookEvents.Spend(s.id, s.price); Sfx.Coins();
        }, true);
    }

    /// A skin in 3D, turning slowly, with its price (or "wear") under it and a way back to where you were.
    /// (the test run's screenshots)
    public void OpenPreview(string id) { var d = Skins.Get(id); if (d != null) OpenPreview(d, false); }
    void OpenPreview(Skins.Def s, bool collection)
    {
        int tab = shopTab;
        Panel(Loc.T(s.name), out var body, new Vector2(560, 352));
        var rt = SkinPreview.Show(s);
        if (rt != null)
        {
            var view = Ui.Picture(body, "Preview", rt);
            view.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(448, 280), new Vector2(0, -2));
        }
        var back = Ui.Button(body, Loc.T("رجوع"), new Color(1, 1, 1, 0.1f), Ui.GoldLight, 14, () => { Sfx.Tap(); if (collection) OpenCollection(0); else OpenShop(tab); });
        ((RectTransform)back.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(120, 34), new Vector2(4, 0));
        bool owned = Skins.Owns(s.id), wearing = Skins.Worn(s.cat) == s.id;
        if (wearing || owned || s.pass) return;
        var buy = Ui.Button(body, Loc.Short(s.price), Ui.Gold, Ui.Ink, 15, () =>
        {
            Sfx.Tap();
            if ((user?.Num("coins") ?? 0) < s.price) { app.Toast(Loc.T("رصيدك مش كفاية")); return; }
            app.Send(new Dictionary<string, object> { ["t"] = "buySkin", ["id"] = s.id }); FacebookEvents.Spend(s.id, s.price); Sfx.Coins();
        });
        ((RectTransform)buy.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(140, 34), new Vector2(-4, 0));
        var ci = Ui.Picture(buy.transform, "Coin", Icon("coin")); ci.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 18), new Vector2(10, 0));
    }

    static RectTransform ShopCard(RectTransform row, int i, int n)
    {
        const float Gap = 10;
        float W = Mathf.Min(122, (660f - (n - 1) * Gap) / Mathf.Max(1, n));
        int k = Loc.En ? i : n - 1 - i;
        var c = Ui.Box(row, "Card", Card).rectTransform;
        c.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(W, 176), new Vector2((k - (n - 1) / 2f) * (W + Gap), 4));
        return c;
    }

    static void BuyButton(RectTransform card, string label, Color bg, Color fg, Action onClick, bool coin = false)
    {
        var b = Ui.Button(card, label, bg, fg, 14, () => { Sfx.Tap(); onClick?.Invoke(); });
        var r = ((RectTransform)b.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(card.sizeDelta.x - 16, 32), new Vector2(0, 8));
        if (onClick == null) b.interactable = false;
        if (coin)
        {
            // the coin on the left, the price beside it (narrow cards: a smaller coin, the text kept clear of it)
            bool narrow = card.sizeDelta.x < 100;
            var ci = Ui.Picture(r, "Coin", Icon("coin")); ci.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(narrow ? 14 : 18, narrow ? 14 : 18), new Vector2(narrow ? 5 : 8, 0));
            var t = b.GetComponentInChildren<Text>();
            if (t != null) { t.rectTransform.offsetMin = new Vector2(narrow ? 18 : 22, t.rectTransform.offsetMin.y); if (narrow) t.fontSize = 13; }
        }
    }

    static readonly Dictionary<string, Texture2D> diceArt = new Dictionary<string, Texture2D>();
    static Texture2D DiceArt(Color face, Color pip)
    {
        string key = face.ToString() + pip;
        if (diceArt.TryGetValue(key, out var t)) return t;
        const int S = 96; const float R = 18;
        t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        Vector2[] pips = { new Vector2(28, 28), new Vector2(68, 28), new Vector2(48, 48), new Vector2(28, 68), new Vector2(68, 68) };
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(R - x, x - (S - 1 - R))), dy = Mathf.Max(0, Mathf.Max(R - y, y - (S - 1 - R)));
                float a = Mathf.Clamp01(R - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                var c = face * (0.9f + 0.1f * (1 - y / (float)S));
                foreach (var p in pips) { float d = Vector2.Distance(new Vector2(x, y), p); c = Color.Lerp(c, pip, Mathf.Clamp01(8.5f - d)); }
                c.a = a; px[y * S + x] = c;
            }
        t.SetPixels(px); t.Apply();
        diceArt[key] = t;
        return t;
    }

    /* ---------- the leaderboard: Menus.Ranks.cs ---------- */

    /* ---------- how to play ---------- */

    static readonly string[][] HowAr =
    {
        new[] {
            "• كل لاعب بياخد ٧ أحجار، والباقي في النُّص (البنك).",
            "• في دورك حط حجر رقمه زي أحد طرفي الخط.",
            "• مفيش حجر يركب؟ اسحب من البنك، ولو خلص قول باص.",
            "• أول واحد يخلّص أحجاره يكسب الجولة.",
            "• بياخد مجموع النقط اللي في إيد التانيين.",
            "• لو اللعبة اتقفلت، الأقل نقط في إيده يكسب.",
            "• أول من يوصل للهدف (١٠١ مثلاً) يكسب المباراة والرهان.",
        },
        new[] {
            "• كل لاعب عنده ١٥ قشاط بيلفّوا عكس بعض.",
            "• ارمي الزهرين وحرّك قشاطاتك بعدد كل زهرة.",
            "• الدُّش (زهرين زي بعض) بيتلعب ٤ مرات.",
            "• القشاط لوحده في خانة ممكن يتضرب ويرجع للأول.",
            "• مينفعش تنزل في خانة فيها قشاطين أو أكتر للخصم.",
            "• لما كل قشاطاتك توصل بيتك، ابدأ تطلّعهم برّه.",
            "• أول واحد يطلّع الـ ١٥ يكسب.",
        },
        new[] {
            "• الأبيض يبدأ، وكل لاعب يحرّك قطعة واحدة في دوره.",
            "• العسكري لقدّام، والحصان على شكل L.",
            "• الفيل بالوِرب، والطابية مستقيم، والوزير الاتنين.",
            "• الملك خطوة واحدة في أي اتجاه.",
            "• كِش ملك: الملك مهدد ولازم تحميه.",
            "• كِش مات: الملك مهدد ومفيش مهرب، والمباراة خلصت.",
            "• التبييت والأخذ في المرور مسموحين.",
        },
        new[] {
            "• كل لاعب عنده ٤ قطع في البيت.",
            "• لازم ستة عشان تطلّع قطعة على الطريق.",
            "• حرّك قطعة بعدد الزهر، والستة بتديك دور زيادة.",
            "• لو نزلت على قطعة خصم بترجّعها بيتها.",
            "• الخانات المعلّمة بنجمة آمنة.",
            "• أول من يدخّل قطعه الأربعة النُّص يكسب.",
        },
        new[] {
            "• ٤ لاعبين، كل واحد لنفسه، و١٣ ورقة لكل واحد.",
            "• الطلب: اطلب من ٤ لـ ١٣ لمّة بطرنيب (♣ ♦ ♥ ♠ وأعلاهم صن: من غير طرنيب)، أو قول باص.",
            "• كل طلب لازم يكون أعلى: لمّات أكتر، أو نفس العدد بطرنيب أعلى.",
            "• الباقيين يقولوا كل واحد هياخد كام. المجموع ماينفعش يبقى ١٣.",
            "• لازم تنزل من نفس النوع لو معاك. أعلى طرنيب ياخد اللمّة، وإلا أعلى ورقة من النوع اللي نزل.",
            "• جبت بالظبط اللي قلته: ١٠ + عددهم (والطالب ١٠ زيادة). غلطت: بيتخصم الفرق.",
            "• بعد ٥ أدوار، الأعلى نقط يكسب.",
        },
    };
    static readonly string[][] HowEn =
    {
        new[] {
            "• Everyone gets 7 tiles; the rest stay in the boneyard.",
            "• On your turn, play a tile that matches an end of the line.",
            "• Nothing fits? Draw from the boneyard, or pass when it's empty.",
            "• The first to play all their tiles wins the round,",
            "  scoring the pips left in everyone else's hands.",
            "• A blocked game goes to the lightest hand.",
            "• First to the target (say 101) wins the match and the stake.",
        },
        new[] {
            "• Each player has 15 checkers moving in opposite directions.",
            "• Roll two dice and move by each die.",
            "• Doubles are played four times.",
            "• A single checker can be hit and sent back to the start.",
            "• You can't land on a point held by 2+ enemy checkers.",
            "• Once all your checkers are home, bear them off.",
            "• The first to bear off all 15 wins.",
        },
        new[] {
            "• White moves first; one piece per turn.",
            "• Pawns move forward, knights jump in an L.",
            "• Bishops go diagonally, rooks straight, the queen both.",
            "• The king moves one square in any direction.",
            "• Check: your king is attacked and must be saved.",
            "• Checkmate: no way out — the game is over.",
            "• Castling and en passant are allowed.",
        },
        new[] {
            "• Everyone has 4 pieces in their base.",
            "• Roll a six to bring a piece out onto the track.",
            "• Move by the die; a six gives you another roll.",
            "• Land on an opponent to send it back to its base.",
            "• Star squares are safe.",
            "• The first to get all 4 pieces home wins.",
        },
        new[] {
            "• 4 players, each on their own, 13 cards each.",
            "• The call: 4 to 13 tricks with a trump (♣ ♦ ♥ ♠, highest no trump), or pass.",
            "• Each call must be higher: more tricks, or as many with a higher trump.",
            "• The others say how many tricks they'll take. The total can't be 13.",
            "• Follow suit if you can. The highest trump takes the trick, else the highest of the suit led.",
            "• Take exactly what you said: 10 + that many (the caller 10 more). Miss: lose the difference.",
            "• After 5 deals, the highest score wins.",
        },
    };

    public void OpenHowTo(int tab)
    {
        howTab = tab;
        Panel(Loc.T("طريقة اللعب"), out var body, new Vector2(600, 340));
        refreshOpen = () =>
        {
            foreach (Transform c in body) Destroy(c.gameObject);
            var area = Tabs(body, new[] { "دومينو", "طاولة", "شطرنج", "لودو", "استيميشن" }, howTab, i => { howTab = i; refreshOpen(); });
            var list = Scroll(area, 2);
            foreach (var line in (Loc.En ? HowEn : HowAr)[howTab])
            {
                var r = Row(list, 30);
                var t = Ui.Label(r, line, 15, Color.white, StartAlign);
                t.rectTransform.Fill(8);
            }
        };
        refreshOpen();
    }

    /* ---------- watch an ad ---------- */

    public void WatchAd()
    {
        Sfx.Tap();
        if (adShowing || !Ads.Offered) return;
        if (app.net == null || !app.net.Online) { app.Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
        if (user != null && user.Num("adsLeft") <= 0) { app.Toast(Loc.T("خلصت إعلانات النهارده، تعالى بكرة")); return; }
        app.Send(new Dictionary<string, object> { ["t"] = "adStart" });
    }

    /// An ad towards a skin: watch enough and it's yours (signed-in players: the progress is kept on the account).
    public void WatchSkinAd(string skin)
    {
        if (adShowing || !Ads.Offered) return;
        if (!app.SignedIn && !App.Recording) { AskSignIn(null, false, "سجّل دخولك عشان تكسب السكينز بالإعلانات"); return; }
        if (app.net == null || !app.net.Online) { app.Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
        if (user != null && user.ContainsKey("skinAdsLeft") && user.Num("skinAdsLeft") <= 0) { app.Toast(Loc.T("خلصت إعلانات السكينز النهارده، تعالى بكرة")); return; }
        app.Send(new Dictionary<string, object> { ["t"] = "adStart", ["skin"] = skin });
    }

    /// The video ad. Until an ad network is set up for this version, the game shows its own five-second
    /// spot; when it ends, the server pays (one reward per ticket, ten a day).
    IEnumerator PlayAd(string ticket)
    {
        adShowing = true;
        var root = Ui.Rect("Ad", canvas.transform).Fill();
        var bg = Ui.Picture(root, "Bg", Ui.Radial(new Color32(0x7a, 0x14, 0x24, 0xff), new Color32(0x4a, 0x0b, 0x16, 0xff), new Color32(0x1c, 0x06, 0x09, 0xff)));
        bg.rectTransform.Fill(); bg.raycastTarget = true;
        var tag = Ui.Box(root, "Tag", new Color(0, 0, 0, 0.5f)); tag.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(70, 26), new Vector2(12, -12));
        Ui.Label(tag.transform, "إعلان", 13, Color.white, TextAnchor.MiddleCenter, Ui.Bold).rectTransform.Fill();
        var logo = Ui.Picture(root, "Logo", Resources.Load<Texture2D>("UI/Logo"));
        logo.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(180, 210), new Vector2(0, 40));
        Ui.Label(root, "العب بورد باتلز مع أصحابك", 20, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(600, 30), new Vector2(0, -88));
        Ui.Label(root, "دومينو · طاولة · شطرنج · لودو", 15, Ui.GoldLight).rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(600, 24), new Vector2(0, -116));
        var count = Ui.Label(root, "", 14, Color.white, TextAnchor.MiddleRight, Ui.Bold);
        count.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(240, 26), new Vector2(-14, -12));
        for (float t = 5f; t > 0; t -= Time.deltaTime)
        {
            count.Set(Loc.T("المكافأة بعد") + " " + Mathf.CeilToInt(t));
            logo.rectTransform.localScale = Vector3.one * (1 + Mathf.Sin(Time.time * 3) * 0.03f);
            yield return null;
        }
        SendAdWatched(ticket);
        count.Set(Loc.T("+٥٬٠٠٠ عملة"));
        yield return new WaitForSeconds(0.9f);
        Destroy(root.gameObject);
        adShowing = false;
    }

    /* ---------- Google sign-in ---------- */

    /// A new player types the code of the friend who invited them: you both get 50K after your first game.
    public void AskReferral()
    {
        Panel(Loc.T("كود الدعوة"), out var body, new Vector2(440, 220));
        refreshOpen = null;
        var t = Ui.Label(body, "", 14, Ui.GoldLight); t.Set(Loc.T("اكتب كود صاحبك اللي دعاك، وانتو الاتنين هتاخدوا ٥٠ ألف كوين بعد أول دور تلعبه"));
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(400, 44), new Vector2(0, -2));
        var f = Field(body, Loc.T("كود صاحبك"), 18, false); f.characterLimit = 8;
        ((RectTransform)f.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(220, 44), new Vector2(0, -60));
        var go = Ui.Button(body, "تأكيد", Ui.Gold, Ui.Ink, 16, () =>
        {
            Sfx.Tap(); var c = f.text.Trim();
            if (c.Length < 4) { app.Toast(Loc.T("اكتب الكود صح")); return; }
            app.Send(new Dictionary<string, object> { ["t"] = "referral", ["code"] = c }); Close();
        });
        ((RectTransform)go.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(200, 44), new Vector2(0, 8));
    }

    /// Sign out (this phone starts again as a guest; signing in with the same account brings everything back).
    public void AskLogout() => Confirm(Loc.T("تسجيل الخروج"), Loc.T("هتخرج من حسابك على الموبايل ده. حسابك وكوينزك محفوظين، وترجعلهم لما تسجل دخول تاني بنفس الحساب."),
        Loc.T("اخرج"), Loc.T("خليني"), () => { app.Send(new Dictionary<string, object> { ["t"] = "logout" }); app.Toast(Loc.T("خرجت من حسابك")); });
    /// Delete the account for good (Google Play's rule: from inside the app too).
    public void AskDelete() => Confirm(Loc.T("امسح حسابي"), Loc.T("الحساب والكوينز والسكينز والتقدم هيتمسحوا خالص ومش هيرجعوا."),
        Loc.T("امسح نهائي"), Loc.T("لأ"), () => { app.Send(new Dictionary<string, object> { ["t"] = "delete" }); app.Toast(Loc.T("اتمسح حسابك. بدأت من جديد كضيف")); });

    /// A yes/no question: the risky choice in red, the safe one in gold.
    public void Confirm(string title, string text, string yes, string no, Action onYes)
    {
        Panel(title, out var body, new Vector2(460, 240));
        refreshOpen = null;
        var t = Ui.Label(body, "", 16, Color.white, TextAnchor.MiddleCenter); t.Set(text);
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(420, 96), new Vector2(0, -4));
        var y = Ui.Button(body, yes, new Color(0.62f, 0.16f, 0.16f, 1), Color.white, 16, () => { Sfx.Tap(); Close(); onYes?.Invoke(); });
        ((RectTransform)y.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(190, 46), new Vector2(Loc.En ? -102 : 102, 8));
        var n = Ui.Button(body, no, Ui.Gold, Ui.Ink, 16, () => { Sfx.Tap(); Close(); });
        ((RectTransform)n.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(190, 46), new Vector2(Loc.En ? 102 : -102, 8));
    }

    /// Online games need an account: Google, Play Games or Facebook (and Apple when the server has it). A new
    /// player sees this first and can also go on as a guest; elsewhere it can offer a game against the computer.
    public void AskSignIn(string mode, bool welcome = false, string why = null)
    {
        Sfx.Tap();
        bool bottom = welcome || !string.IsNullOrEmpty(mode);
        int n = ProviderCount;
        float step = n >= 4 ? 44 : 48;
        Panel(Loc.T(why ?? (welcome ? "أهلاً! عندك حساب؟" : "سجّل دخولك عشان تلعب أونلاين")), out var body, new Vector2(440, 104 + step * n + (bottom ? 44 : 0)));
        refreshOpen = null;
        var t = Ui.Label(body, "", 13, Ui.GoldLight); t.Set(Loc.T(welcome ? "سجّل دخول بنفس الحساب وكل كوينزك وتقدمك يرجعوا، أو اعمل حساب جديد عشان تلعب أونلاين" : "اللعب أونلاين مع ناس حقيقية محتاج حساب، وكوينزك وصورتك وتقدمك بيتحفظوا"));
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(400, 40), new Vector2(0, -2));
        float y = Providers(body, -46, step);
        if (welcome)
        {
            // no account for now: everything still works, and the account can be made later from Settings
            var gu = Ui.Button(body, "كمّل كضيف", new Color(1, 1, 1, 0.08f), Ui.GoldLight, 14, () => { Sfx.Tap(); Close(); });
            ((RectTransform)gu.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 36), new Vector2(0, y - 2));
        }
        else if (!string.IsNullOrEmpty(mode))
        {
            var p = Ui.Button(body, "العب ضد الكمبيوتر دلوقتي", Ui.Panel, Ui.GoldLight, 14, () => { Sfx.Tap(); Close(); app.Practice(mode); });
            ((RectTransform)p.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 36), new Vector2(0, y - 2));
        }
    }

    /// The "Sign in" chip (and Settings): the same choice of accounts.
    void SignIn()
    {
        Sfx.Tap();
        int n = ProviderCount;
        if (n == 1) { SignInWith("google"); return; }
        float step = n >= 4 ? 44 : 48;
        Panel(Loc.T("سجّل دخولك"), out var body, new Vector2(420, 96 + step * n));
        refreshOpen = null;
        Ui.Label(body, "عشان كوينزك وتقدمك يتحفظوا وتلعب من أي موبايل", 13, Ui.GoldLight).rectTransform
            .Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(390, 22), new Vector2(0, -2));
        Providers(body, -34, step);
    }

    int ProviderCount => 1 + (PgShown ? 1 : 0) + (FbShown ? 1 : 0) + (AppleShown ? 1 : 0);
    /// Sign in with Apple: on the iPhone always (Apple's own sheet), elsewhere when the server has the web sign-in.
    bool AppleShown => appleOn || Application.platform == RuntimePlatform.IPhonePlayer;
    bool shotAll;   // test pictures: every button, whatever the test server has
    bool PgShown => PlayGamesOn || shotAll;
    bool FbShown => facebookOn || shotAll;
    /// Test pictures: the new player's sign-in card with all its buttons.
    public void ShotWelcome() { shotAll = true; try { AskSignIn(null, true); } finally { shotAll = false; } }

    /// The account buttons, top to bottom from y: Google, Play Games, Facebook, Apple. Returns the y under them.
    float Providers(RectTransform body, float y, float step)
    {
        float h = step - 8;
        RectTransform Add(string text, Color bg, Color fg, string icon, Action go, bool white = false)
        {
            var b = Ui.Button(body, text, bg, fg, 16, () => { Sfx.Tap(); if (open != null) Close(); go(); });
            var r = ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, h), new Vector2(0, y));
            if (icon != null)
            {
                var ic = Ui.Picture(r, icon, Icon(icon)); if (white) ic.color = Color.white;
                ic.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(22, 22), new Vector2(12, 0));
            }
            y -= step;
            return r;
        }
        Add("كمّل بجوجل", Color.white, Ui.Ink, "google", () => SignInWith("google"));
        if (PgShown) Add("كمّل بـ Play Games", new Color(0.004f, 0.53f, 0.37f), Color.white, "t_dice", () => StartCoroutine(PlayGamesIn(true)), true);
        if (FbShown) Add("كمّل بفيسبوك", new Color32(0x18, 0x77, 0xf2, 0xff), Color.white, "facebook", () => SignInWith("facebook"));
        if (AppleShown) Add("كمّل بأبل", Color.black, Color.white, null, () => SignInWith("apple")).gameObject.AddComponent<Outline>().effectColor = new Color(1, 1, 1, 0.35f);
        return y;
    }

    /// The provider's page opens in the browser; the server sends the player back with a one-time ticket
    /// (the app link ahwagames://auth?ticket=…), handled in OnLink.
    void SignInWith(string provider)
    {
        Sfx.Tap();
        if (provider == "google" && !googleOn) { app.Toast(Loc.T("تسجيل الدخول بجوجل مش متاح على السيرفر ده")); return; }
#if UNITY_IOS && !UNITY_EDITOR
        if (provider == "apple") { IOS.BBiOS_AppleSignIn(); return; }
#endif
        if (provider == "apple" && !appleOn) { app.Toast(Loc.T("تسجيل الدخول بأبل مش متاح على السيرفر ده")); return; }
        if (provider == "facebook" && !facebookOn) { app.Toast(Loc.T("تسجيل الدخول بفيسبوك مش متاح على السيرفر ده")); return; }
        if (app.net == null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
        // the web version: the sign-in page opens in this tab and comes back to the game with ?ticket=…
        WebGo(app.net.HttpBase + "/auth/" + provider + "/start?to=web");
#elif UNITY_IOS && !UNITY_EDITOR
        // the iPhone: the page opens in a sign-in sheet over the game and closes itself on the app link
        IOS.BBiOS_OpenAuth(app.net.HttpBase + "/auth/" + provider + "/start?to=app", "ahwagames");
#else
        Application.OpenURL(app.net.HttpBase + "/auth/" + provider + "/start?to=app");
#endif
    }
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void BBWeb_Go(string url);
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void BBWeb_CleanUrl();
    static void WebGo(string url) { BBWeb_Go(url); }
#endif

    IEnumerator SendTicketSoon()
    {
        yield return new WaitForSeconds(1.2f);
        if (pendingTicket != null && app.net != null && app.net.Open && user != null)
        {
            app.Send(new Dictionary<string, object> { ["t"] = "ticket", ["ticket"] = pendingTicket }); pendingTicket = null; ticketAt = Time.realtimeSinceStartup;
        }
        // otherwise the next "welcome" sends it
    }

    // A friend's invite (the WhatsApp link, or the install it led to): the room code is kept until we are really in
    // that room, so it survives what used to lose it: the app opening from cold, the connection coming back after the
    // app was in the background, signing in first (a guest can't play online), or a message lost on a dying socket.
    string pendingJoin; float pendingJoinUntil, ticketAt = -1; bool joining;
    public void QueueJoin(string code)
    {
        pendingJoin = code.Trim().ToLowerInvariant(); pendingJoinUntil = Time.realtimeSinceStartup + 600;
        if (app.net != null && app.net.Online && user != null) StartCoroutine(JoinSoon());
    }
    IEnumerator JoinSoon()
    {
        if (joining) yield break;
        joining = true;
        yield return new WaitForSeconds(0.5f);
        // a sign-in just sent (back from the sign-in page): wait for it instead of asking to sign in again
        while (ticketAt > 0 && Time.realtimeSinceStartup - ticketAt < 15) yield return null;
        joining = false;
        string code = pendingJoin;
        if (code == null) yield break;
        if (Time.realtimeSinceStartup > pendingJoinUntil || (app.view != null && app.view.code == code)) { pendingJoin = null; yield break; }
        if (app.net == null || !app.net.Online || user == null) yield break;   // the next "welcome" tries again
        app.JoinRoom(code);
        // no answer (the message went into a connection that was closing): try once more a little later
        yield return new WaitForSeconds(6f);
        if (pendingJoin == code && app.net != null && app.net.Online && (app.view == null || app.view.code != code) && (app.SignedIn || app.GuestsOnline)) app.JoinRoom(code);
    }
    /// The server answered the join: in the room (or it can't be joined), so the invite is done.
    void JoinAnswered(Dictionary<string, object> m)
    {
        if (pendingJoin == null) return;
        string t = m.Str("t");
        if (t == "table") { var v = m.Obj("view"); if (v != null && v.Str("code", "") == pendingJoin) pendingJoin = null; }
        else if (t == "err") { var c = m.Str("code"); if (c == "room_not_found" || c == "in_progress" || c == "room_full" || c == "full" || c == "not_enough_coins") pendingJoin = null; }
    }
    /// The iPhone's sign-in page came back with the app link (BBNative.mm).
    public void OpenLink(string url) => OnLink(url);

    /// The iPhone's own Sign in with Apple sheet answered: "<identity token>|<first name>", or "error:<why>".
    public void OnAppleSignIn(string value)
    {
        if (string.IsNullOrEmpty(value) || value.StartsWith("error:"))
        {
            if (value != "error:cancelled") app.Toast(Loc.T("تسجيل الدخول بأبل ما تمش"));
            return;
        }
        int bar = value.IndexOf('|');
        string token = bar > 0 ? value.Substring(0, bar) : value, name = bar > 0 ? value.Substring(bar + 1) : "";
        app.Send(new Dictionary<string, object> { ["t"] = "appleToken", ["idToken"] = token, ["name"] = name });
    }

    void OnLink(string url)
    {
        if (string.IsNullOrEmpty(url)) return;
        // a "Play with me" link: into the friend's room as soon as we're connected
        if (url.StartsWith("ahwagames://join"))
        {
            int c = url.IndexOf("code=", StringComparison.Ordinal);
            if (c < 0) return;
            var code = Uri.UnescapeDataString(url.Substring(c + 5).Split('&')[0]).Trim();
            if (code.Length < 4) return;
            Debug.Log("[menus] invite link");
            QueueJoin(code);
            return;
        }
        // the web version: back from signing in, the page's own address carries ?ticket=…
        bool web = url.StartsWith("http") && (url.Contains("?ticket=") || url.Contains("&ticket="));
#if UNITY_WEBGL && !UNITY_EDITOR
        if (web) { try { BBWeb_CleanUrl(); } catch { } }
#endif
        if (!web && !url.StartsWith("ahwagames://auth")) return;
        int q = url.IndexOf("ticket=", StringComparison.Ordinal);
        if (q < 0) return;
        var ticket = Uri.UnescapeDataString(url.Substring(q + 7).Split('&')[0]);
        // coming back from the browser, the app reconnects (Net.Resume): keep the ticket and send it once the
        // connection is settled, so it is never sent into a socket that is just being closed
        pendingTicket = ticket;
        StartCoroutine(SendTicketSoon());
    }
}
