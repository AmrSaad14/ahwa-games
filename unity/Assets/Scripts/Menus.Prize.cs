// The monthly money prize (server/hub.ts monthlyPrize, /prize-rules): one player a month, the first of the month's
// prize race, wins EGP by Vodafone Cash or InstaPay, paid within 24 hours of giving the number.
//   the banner    on the home screen, under the top row: the prize, days left, your place (tap: the race)
//   the promo     once a day when the game opens: how it works in three steps, where you stand
//   the race      the month's leaders, your row, what you need to be first, how it's paid, last month's winner
// Points come only from matchmade online games (3 a win, 1 a game); rooms with friends, the computer and anything
// bought never count. Every screen says it: 18+, living in Egypt, the official rules, Google and Apple aren't sponsors.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class Menus
{
    Dictionary<string, object> race;          // the last "prizeRace" from the server
    float raceAskedAt = -999;
    Action raceRefresh;                       // redraws the open promo or race with new numbers
    bool prizePromoShown, prizePromoUp;   // (up: the promo is the open panel; closing it brings the daily rewards)

    static string L(string ar, string en) => Loc.En ? en : ar;
    static readonly Color PrizeRed = new Color32(0x9a, 0x1c, 0x30, 0xff);

    string RulesUrl => (app.net != null ? app.net.HttpBase : "https://qimma-labs.com/boardbattles") + "/prize-rules";

    /// Asks the server for the race (at most every 30 seconds unless forced).
    void AskRace(bool force = false)
    {
        if (!prizeOn || app.net == null || !app.net.Online || App.Recording) return;
        if (!force && Time.realtimeSinceStartup - raceAskedAt < 30) return;
        raceAskedAt = Time.realtimeSinceStartup;
        app.Send(new Dictionary<string, object> { ["t"] = "prizeRace" });
    }

    void OnRace(Dictionary<string, object> m)
    {
        race = m;
        UpdatePrizeBanner();
        raceRefresh?.Invoke();
    }

    double PrizeEndsAt => race != null ? race.Num("endsAt") : user?.Obj("prize")?.Num("endsAt") ?? 0;
    int PrizeMinGames => (int)(race != null ? race.Num("minGames", 30) : user?.Obj("prize")?.Num("minGames", 30) ?? 30);
    int MyRaceRank => (int)(race?.Obj("me")?.Num("rank") ?? 0);

    string TimeLeft(bool longForm)
    {
        double left = PrizeEndsAt - App.LocalMs();
        if (left <= 0) return L("بيخلص النهارده", "ends today");
        int d = (int)(left / 86_400_000), h = (int)(left % 86_400_000 / 3_600_000), mi = (int)(left % 3_600_000 / 60_000);
        if (!longForm) return d > 0 ? L("باقي " + d + " يوم", d + (d == 1 ? " day" : " days") + " left") : L("باقي " + h + " ساعة", h + "h left");
        return Loc.En ? $"{d}d {h:00}:{mi:00}" : $"{d} يوم {h:00}:{mi:00}";
    }

    static string Money(int egp) => egp.ToString("#,0");

    /* ---------- the button on the home screen's left rail, under the season ---------- */

    RectTransform prizeHolder; RawImage prizeIcon, prizeGlow; Text prizeLine1, prizeLine2;

    /// Red with a gold edge and a soft glow: the prize and a live countdown to the month's end; for the first
    /// days of a month, last month's winner instead. Tap: the race (and last month's winner in it).
    void PrizeRailButton(RectTransform rail, int i)
    {
        var holder = Ui.Rect("Prize", rail).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(Btn.x, Btn.y), new Vector2(0, -i * (Btn.y + RailGap)));
        prizeHolder = holder;
        prizeGlow = Ui.Picture(holder, "Glow", Ui.Glow(128)); prizeGlow.color = new Color(1f, 0.72f, 0.25f, 0.45f); prizeGlow.raycastTarget = false;
        prizeGlow.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Btn.x + 34, Btn.y + 34), Vector2.zero);
        var b = Ui.Button(holder, "", PrizeRed, Color.white, 10, () => { Sfx.Tap(); OpenPrizeRace(); });
        var r = (RectTransform)b.transform; r.Fill();
        Ui.RoundFace(b.transform, new Color32(0xe0, 0x2c, 0x44, 0xff), 38);
        prizeIcon = Ui.Picture(r, "Icon", Icon("trophy")); prizeIcon.color = Ui.Gold;
        prizeIcon.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(18, 18), new Vector2(0, -5));
        prizeLine1 = Ui.Label(r, "", 9, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        prizeLine1.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(Btn.x + 6, 13), new Vector2(0, 0));
        prizeLine1.color = Color.white; prizeLine1.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0.06f, 0.06f, 0.95f);
        FitText.OneLine(prizeLine1);
        var cd = Ui.Box(r, "Count", new Color(0, 0, 0, 0.62f)); cd.raycastTarget = false;
        cd.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(Btn.x - 6, 12), new Vector2(0, 13));
        prizeLine2 = Ui.Label(cd.transform, "", 8, Color.white, TextAnchor.MiddleCenter, Ui.LatinBold);
        prizeLine2.rectTransform.Fill(1);
        FitText.OneLine(prizeLine2);
        holder.gameObject.SetActive(false);
    }

    float bannerTick;
    /// Every second: the countdown, or (the first three days of a month) the winner of the month before.
    void UpdatePrizeBanner()
    {
        if (prizeHolder == null) return;
        bool show = prizeOn && !simple && PrizeEndsAt > 0;
        if (prizeHolder.gameObject.activeSelf != show) prizeHolder.gameObject.SetActive(show);
        if (!show) return;
        // right under the season (or in its place when there's no season)
        int i = seasonButton != null && seasonButton.gameObject.activeSelf ? 3 : 2;
        var want = new Vector2(0, -i * (Btn.y + RailGap));
        if (prizeHolder.anchoredPosition != want) prizeHolder.anchoredPosition = want;
        var c = prizeGlow.color; c.a = 0.25f + 0.2f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.1f)); prizeGlow.color = c;
        var w = race?.Obj("winner");
        bool winner = w != null && !string.IsNullOrEmpty(w.Str("name")) && DateTime.Now.Day <= 3;
        string l1, l2;
        if (winner) { l1 = L("الفايز", "Winner"); l2 = w.Str("name"); }
        else
        {
            l1 = Money(prizeEgp) + L(" ج.م", " EGP");
            double left = Math.Max(0, PrizeEndsAt - App.LocalMs());
            int d = (int)(left / 86_400_000), h = (int)(left % 86_400_000 / 3_600_000), mi = (int)(left % 3_600_000 / 60_000), se = (int)(left % 60_000 / 1000);
            l2 = d > 0 ? (Loc.En ? $"{d}d {h:00}:{mi:00}" : $"{d}ي {h:00}:{mi:00}") : $"{h:00}:{mi:00}:{se:00}";
        }
        var tex = Icon(winner ? "t_crown" : "trophy");
        if (prizeIcon.texture != tex) prizeIcon.texture = tex;
        if (prizeLine1.text != Arabic.Fix(l1)) prizeLine1.Set(l1);
        if (prizeLine2.text != Arabic.Fix(l2)) prizeLine2.Set(l2);
    }

    /* ---------- the promo when the game opens ---------- */

    /// Once a day, when the game opens on the home screen: the prize, how to win it, where you stand.
    bool MaybeShowPrizePromo()
    {
        if (!prizeOn || prizePromoShown || simple || IsOpen || app.view != null || App.Recording || AdFilm.Any) return false;
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (PlayerPrefs.GetString("prizePromoDay", "") == today) return false;
        prizePromoShown = true;
        PlayerPrefs.SetString("prizePromoDay", today); PlayerPrefs.Save();
        ShowPrizePromo();
        return true;
    }

    public void ShowPrizePromo()
    {
        Panel("", out var body, new Vector2(780, 362));
        body.offsetMax = new Vector2(-16, -14);
        AskRace(true);
        bool en = Loc.En;
        // the prize itself: a red panel on the side you start reading from
        var hero = Ui.Box(body, "Hero", PrizeRed).rectTransform;
        hero.anchorMin = new Vector2(en ? 0 : 1, 0); hero.anchorMax = new Vector2(en ? 0 : 1, 1); hero.pivot = new Vector2(en ? 0 : 1, 0.5f);
        hero.sizeDelta = new Vector2(236, 0); hero.anchoredPosition = Vector2.zero;
        Ui.NavyDress(hero.GetComponent<Image>(), PrizeRed);
        var glow = Ui.Picture(hero, "Glow", Ui.Glow(256)); glow.color = new Color(1f, 0.8f, 0.35f, 0.35f); glow.raycastTarget = false;
        glow.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(260, 260), new Vector2(0, 40));
        var cup = Ui.Picture(hero, "Cup", Icon("trophy")); cup.color = Ui.Gold;
        cup.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(86, 86), new Vector2(0, -22));
        var amt = Ui.Label(hero, "", 46, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold); amt.Set(Money(prizeEgp));
        amt.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(220, 56), new Vector2(0, -116));
        amt.gameObject.AddComponent<Shadow>().effectColor = new Color(0.35f, 0.18f, 0, 0.9f);
        var per = Ui.Label(hero, "", 17, Color.white, TextAnchor.MiddleCenter, Ui.Bold); per.Set(L("جنيه كل شهر", "EGP every month"));
        per.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(220, 26), new Vector2(0, -172));
        var one = Ui.Box(hero, "One", new Color(0, 0, 0, 0.35f)).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(190, 28), new Vector2(0, -208));
        Ui.Ring(one, Ui.Gold);
        var ot = Ui.Label(one, "", 13, Color.white, TextAnchor.MiddleCenter, Ui.Bold); ot.Set(L("للأول بس · لاعب واحد", "First place only · one winner")); ot.rectTransform.Fill(4);
        var pay = Ui.Label(hero, "", 12, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold); pay.Set("Vodafone Cash · InstaPay");
        pay.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(220, 20), new Vector2(0, 16));

        // how it works, and where you stand
        var col = Ui.Rect("Col", body);
        col.anchorMin = Vector2.zero; col.anchorMax = Vector2.one;
        col.offsetMin = new Vector2(en ? 252 : 0, 0); col.offsetMax = new Vector2(en ? 0 : -252, 0);
        var anchor = en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
        float side = en ? 0 : 1;
        Text Line(string s, int size, Color c, Font f, float y, float h, float inset = 0)
        {
            var t = Ui.Label(col, "", size, c, anchor, f); t.Set(s);
            t.rectTransform.anchorMin = new Vector2(0, 1); t.rectTransform.anchorMax = new Vector2(1, 1); t.rectTransform.pivot = new Vector2(0.5f, 1);
            t.rectTransform.offsetMin = new Vector2(en ? inset : 44, -y - h); t.rectTransform.offsetMax = new Vector2(en ? -44 : -inset, -y);
            return t;
        }
        Line(L("جايزة الشهر", "The monthly prize"), 28, Ui.Gold, Ui.Display, 0, 38);
        Line(L("اطلع الأول في سباق الشهر وخد " + Money(prizeEgp) + " جنيه. الاشتراك ببلاش.", "Finish first in the month's race and win " + Money(prizeEgp) + " EGP. Free to enter."), 13, Color.white, Ui.Bold, 38, 20);
        string[,] steps = {
            { L("العب ماتشات أونلاين", "Play online matches"), L("«العب دلوقتي» والبطولات: ٣ نقط للمكسب ونقطة لكل دور. الأوض الخاصة والكمبيوتر مش بيتحسبوا.", "Play now and tournaments: 3 points a win, 1 a game. Rooms with friends and the computer don't count.") },
            { L("اطلع الأول في آخر الشهر", "Be first at the end of the month"), L("لازم " + PrizeMinGames + " ماتش على الأقل. الكوينز والمشتريات مش بتزود نقط.", "At least " + PrizeMinGames + " matches. Coins and purchases add no points.") },
            { L("اكتب رقمك واستلم خلال ٢٤ ساعة", "Enter your number, get paid within 24 hours"), L("على فودافون كاش أو إنستاباي، بعد ما يجيلك إشعار يوم ١ في الشهر.", "By Vodafone Cash or InstaPay, after you're notified on the 1st.") },
        };
        for (int i = 0; i < 3; i++)
        {
            float y = 64 + i * 50;
            var row = Ui.Box(col, "Step", new Color(1, 1, 1, 0.05f)).rectTransform;
            row.anchorMin = new Vector2(0, 1); row.anchorMax = new Vector2(1, 1); row.pivot = new Vector2(0.5f, 1);
            row.offsetMin = new Vector2(0, -y - 44); row.offsetMax = new Vector2(0, -y);
            var n = Ui.Picture(row, "N", GameUi.Disc.texture); n.color = Ui.Gold;
            n.rectTransform.Place(new Vector2(side, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(28, 28), new Vector2(en ? 22 : -22, 0));
            var nt = Ui.Label(n.transform, (i + 1).ToString(), 14, Ui.Ink, TextAnchor.MiddleCenter, Ui.Bold); nt.rectTransform.Fill();
            var h = Ui.Label(row, "", 14, Color.white, anchor, Ui.Bold); h.Set(steps[i, 0]);
            h.rectTransform.anchorMin = new Vector2(0, 0.5f); h.rectTransform.anchorMax = new Vector2(1, 1);
            h.rectTransform.offsetMin = new Vector2(en ? 44 : 10, 0); h.rectTransform.offsetMax = new Vector2(en ? -10 : -44, -2);
            var u = Ui.Label(row, "", 11, new Color(1, 1, 1, 0.78f), anchor); u.Set(steps[i, 1]);
            u.rectTransform.anchorMin = new Vector2(0, 0); u.rectTransform.anchorMax = new Vector2(1, 0.5f);
            u.rectTransform.offsetMin = new Vector2(en ? 44 : 10, 2); u.rectTransform.offsetMax = new Vector2(en ? -10 : -44, 0);
        }
        // three numbers: time left, your place, the leader's points (filled in when the race arrives)
        var stats = new Text[3];
        string[] keys = { L("باقي على النهاية", "Time left"), L("ترتيبك دلوقتي", "Your place"), L("الأول دلوقتي", "Leader") };
        for (int i = 0; i < 3; i++)
        {
            int k = en ? i : 2 - i;
            var box = Ui.Box(col, "Stat", new Color(0, 0, 0, 0.28f)).rectTransform;
            box.anchorMin = new Vector2(k / 3f, 1); box.anchorMax = new Vector2((k + 1) / 3f, 1); box.pivot = new Vector2(0.5f, 1);
            box.offsetMin = new Vector2(i == 0 ? 0 : 3, -260); box.offsetMax = new Vector2(i == 2 ? 0 : -3, -218);
            var kt = Ui.Label(box, "", 10, new Color(1, 1, 1, 0.65f), TextAnchor.MiddleCenter); kt.Set(keys[i]);
            kt.rectTransform.anchorMin = new Vector2(0, 0.55f); kt.rectTransform.anchorMax = Vector2.one; kt.rectTransform.offsetMin = kt.rectTransform.offsetMax = Vector2.zero;
            stats[i] = Ui.Label(box, "", 15, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
            stats[i].rectTransform.anchorMin = Vector2.zero; stats[i].rectTransform.anchorMax = new Vector2(1, 0.6f); stats[i].rectTransform.offsetMin = stats[i].rectTransform.offsetMax = Vector2.zero;
        }
        void Fill()
        {
            if (stats[0] == null) return;
            stats[0].Set(TimeLeft(true));
            var me = race?.Obj("me");
            int rank = me != null ? (int)me.Num("rank") : 0, games = me != null ? (int)me.Num("games") : 0;
            stats[1].Set(rank > 0 ? "#" + rank : games > 0 ? L(games + " / " + PrizeMinGames + " ماتش", games + " / " + PrizeMinGames + " games") : L("لسه ما بدأتش", "not started"));
            var rows = race?.Arr("rows");
            var lead = rows != null && rows.Count > 0 ? rows[0] as Dictionary<string, object> : null;
            stats[2].Set(lead != null ? L((int)lead.Num("points") + " نقطة", (int)lead.Num("points") + " pts") : "—");
        }
        Fill();
        // (its numbers refresh in place when the race arrives; the panel isn't rebuilt with each update)
        prizePromoUp = true;
        refreshOpen = Fill;
        raceRefresh = Fill;
        // play now, or see the race
        var play = Ui.Button(col, "العب دلوقتي", Ui.Gold, Ui.Ink, 17, () => { Sfx.Tap(); Shut(); app.PlayNowFromMenus(); });
        var pr = ((RectTransform)play.transform); pr.anchorMin = pr.anchorMax = new Vector2(side, 0); pr.pivot = new Vector2(side, 0);
        pr.sizeDelta = new Vector2(170, 42); pr.anchoredPosition = new Vector2(0, 22);
        var see = Ui.Button(col, "شوف السباق", new Color(1, 1, 1, 0.06f), Ui.GoldLight, 15, () => { Sfx.Tap(); OpenPrizeRace(); });
        var sr = ((RectTransform)see.transform); sr.anchorMin = sr.anchorMax = new Vector2(side, 0); sr.pivot = new Vector2(side, 0);
        sr.sizeDelta = new Vector2(140, 42); sr.anchoredPosition = new Vector2(en ? 180 : -180, 22);
        Ui.Ring(sr, Ui.Gold);
        var rules = Ui.Button(col, "", new Color(0, 0, 0, 0), new Color(1, 1, 1, 0.6f), 10, () => { Sfx.Tap(); Application.OpenURL(RulesUrl); });
        var rr = ((RectTransform)rules.transform); rr.anchorMin = new Vector2(0, 0); rr.anchorMax = new Vector2(1, 0); rr.pivot = new Vector2(0.5f, 0);
        rr.offsetMin = new Vector2(0, 0); rr.offsetMax = new Vector2(0, 18);
        var rt = rules.GetComponentInChildren<Text>(); rt.alignment = anchor;
        rt.Set(L("١٨+ وساكن في مصر · القواعد الرسمية · جوجل وأبل مش راعيين للجايزة", "18+, living in Egypt · Official rules · Google and Apple are not sponsors"));
        FitText.OneLine(rt);
    }

    /* ---------- the race ---------- */

    public void OpenPrizeRace()
    {
        Panel(L("سباق جايزة الشهر · " + Money(prizeEgp) + " ج.م", "Monthly prize race · " + Money(prizeEgp) + " EGP"), out var body, new Vector2(800, 366));
        AskRace(true);
        bool en = Loc.En;
        var anchor = en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
        // the leaders on the side you start reading from, the facts on the other
        var list = Ui.Rect("List", body);
        list.anchorMin = new Vector2(en ? 0 : 0.37f, 0); list.anchorMax = new Vector2(en ? 0.63f : 1, 1);
        list.offsetMin = Vector2.zero; list.offsetMax = Vector2.zero;
        var info = Ui.Rect("Info", body);
        info.anchorMin = new Vector2(en ? 0.65f : 0, 0); info.anchorMax = new Vector2(en ? 1 : 0.35f, 1);
        info.offsetMin = Vector2.zero; info.offsetMax = Vector2.zero;

        void Draw()
        {
            if (list == null) return;
            foreach (Transform c in list) Destroy(c.gameObject);
            foreach (Transform c in info) Destroy(c.gameObject);
            var rows = race?.Arr("rows") ?? new List<object>();
            var me = race?.Obj("me");
            if (race == null)
            {
                Ui.Label(list, "", 14, Ui.GoldLight).Set(L("بنجيب السباق…", "Loading the race…"));
            }
            else if (rows.Count == 0)
            {
                var e = Ui.Label(list, "", 14, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
                e.Set(L("لسه محدش لعب " + PrizeMinGames + " ماتش الشهر ده. العب واطلع الأول!", "Nobody has played " + PrizeMinGames + " matches this month yet. Play and take the lead!"));
                e.rectTransform.Fill(10); e.rectTransform.offsetMin = new Vector2(10, 52);
            }
            int shown = Mathf.Min(rows.Count, 7);
            float y = 0;
            for (int i = 0; i < shown; i++)
            {
                var r = (Dictionary<string, object>)rows[i];
                bool mine = r.Bool("me");
                RaceRow(list, y, i + 1, r.Str("name"), (int)r.Num("ch"), r.Str("photo"), (int)r.Num("games"), (int)r.Num("wins"), (int)r.Num("points"), i == 0, mine);
                y += i == 0 ? 38 : 33;
            }
            // you, always, pinned along the foot of the dialog: your place (or not ranked yet), games, wins and points
            if (race != null) MyRaceRow(list, me);

            // the facts: time left, what you need, how it works, how it's paid, last month's winner
            float iy = 0;
            RectTransform Box(float h)
            {
                var b = Ui.Box(info, "Box", new Color(0, 0, 0, 0.26f)).rectTransform;
                b.anchorMin = new Vector2(0, 1); b.anchorMax = new Vector2(1, 1); b.pivot = new Vector2(0.5f, 1);
                b.offsetMin = new Vector2(0, -iy - h); b.offsetMax = new Vector2(0, -iy);
                iy += h + 6;
                return b;
            }
            Text Txt(RectTransform b, string s, int size, Color c, Font f, float top, float h)
            {
                var t = Ui.Label(b, "", size, c, anchor, f); t.Set(s);
                t.rectTransform.anchorMin = new Vector2(0, 1); t.rectTransform.anchorMax = new Vector2(1, 1); t.rectTransform.pivot = new Vector2(0.5f, 1);
                t.rectTransform.offsetMin = new Vector2(10, -top - h); t.rectTransform.offsetMax = new Vector2(-10, -top);
                return t;
            }
            var b1 = Box(50);
            Txt(b1, L("باقي على النهاية", "Time left"), 11, new Color(1, 1, 1, 0.7f), Ui.Body, 4, 16);
            Txt(b1, TimeLeft(true), 18, Ui.GoldLight, Ui.Bold, 20, 26);
            var lead = rows.Count > 0 ? rows[0] as Dictionary<string, object> : null;
            int myPts = me != null ? (int)me.Num("points") : 0, myGames = me != null ? (int)me.Num("games") : 0, myRank = me != null ? (int)me.Num("rank") : 0;
            var b2 = Box(50);
            string need = myRank == 1 ? L("انت الأول دلوقتي! حافظ على مكانك", "You're first! Keep it up")
                : myGames < PrizeMinGames ? L("فاضلك " + (PrizeMinGames - myGames) + " ماتش عشان تدخل الترتيب", (PrizeMinGames - myGames) + " more matches to get ranked")
                : lead != null ? L("محتاج " + ((int)lead.Num("points") - myPts + 1) + " نقطة عشان تبقى الأول", ((int)lead.Num("points") - myPts + 1) + " more points to be first") : "";
            Txt(b2, L("مكانك", "Where you stand"), 11, new Color(1, 1, 1, 0.7f), Ui.Body, 4, 16);
            Txt(b2, need, 13, Color.white, Ui.Bold, 20, 26);
            var b3 = Box(84);
            Txt(b3, L("إزاي بتكسب", "How to win"), 12, Ui.GoldLight, Ui.Bold, 4, 18);
            var how = Txt(b3, L("ماتشات أونلاين بس (العب دلوقتي والبطولات): ٣ نقط للمكسب ونقطة لكل دور. " + PrizeMinGames + " ماتش على الأقل. الكوينز والمشتريات مش بتزود نقط.",
                "Online matchmade games only (Play now, tournaments): 3 points a win, 1 a game. At least " + PrizeMinGames + " matches. Coins and purchases add no points."), 11, Color.white, Ui.Body, 22, 58);
            how.horizontalOverflow = HorizontalWrapMode.Wrap;
            var b4 = Box(58);
            Txt(b4, L("الاستلام خلال ٢٤ ساعة", "Paid within 24 hours"), 12, Ui.GoldLight, Ui.Bold, 4, 18);
            var pay = Txt(b4, L("الأول بيكتب رقم فودافون كاش أو إنستاباي في اللعبة، والفلوس توصل خلال ٢٤ ساعة.", "The winner enters a Vodafone Cash or InstaPay number in the game; the money arrives within 24 hours."), 11, Color.white, Ui.Body, 22, 32);
            pay.horizontalOverflow = HorizontalWrapMode.Wrap;
            var w = race?.Obj("winner");
            var rules = Ui.Button(info, "", new Color(1, 1, 1, 0.06f), Ui.GoldLight, 11, () => { Sfx.Tap(); Application.OpenURL(RulesUrl); });
            var rr = (RectTransform)rules.transform; rr.anchorMin = new Vector2(0, 1); rr.anchorMax = new Vector2(1, 1); rr.pivot = new Vector2(0.5f, 1);
            rr.offsetMin = new Vector2(0, -iy - 26); rr.offsetMax = new Vector2(0, -iy);
            var rt = rules.GetComponentInChildren<Text>();
            rt.Set((w != null ? L("فايز " + w.Str("month") + ": " + w.Str("name") + " · ", w.Str("month") + " winner: " + w.Str("name") + " · ") : "") + L("القواعد الرسمية · ١٨+ · جوجل وأبل مش راعيين", "Official rules · 18+ · not sponsored by Google or Apple"));
            FitText.OneLine(rt);
        }
        raceRefresh = Draw;
        refreshOpen = Draw;
        Draw();
    }

    void MyRaceRow(RectTransform list, Dictionary<string, object> me)
    {
        bool en = Loc.En;
        int games = me != null ? (int)me.Num("games") : 0, wins = me != null ? (int)me.Num("wins") : 0, points = me != null ? (int)me.Num("points") : 0, rank = me != null ? (int)me.Num("rank") : 0;
        bool ranked = rank > 0 && games >= PrizeMinGames;
        const float H = 40;
        var line = Ui.Box(list, "Line", new Color(1, 1, 1, 0.14f), false).rectTransform;
        line.anchorMin = Vector2.zero; line.anchorMax = new Vector2(1, 0); line.offsetMin = new Vector2(6, H + 6); line.offsetMax = new Vector2(-6, H + 7);
        var row = Ui.Box(list, "Me", new Color(0.12f, 0.62f, 0.5f, 0.75f)).rectTransform;
        row.anchorMin = Vector2.zero; row.anchorMax = new Vector2(1, 0); row.pivot = new Vector2(0.5f, 0); row.offsetMin = Vector2.zero; row.offsetMax = new Vector2(0, H);
        var edge = Ui.Ring(row, Ui.Gold); edge.sprite = Ui.RingThick;
        float s = en ? 1 : -1, a = en ? 0 : 1;
        // the place: a gold badge with the number, or "not ranked"
        var badge = Ui.Box(row, "Rank", ranked ? Ui.Gold : new Color(0, 0, 0, 0.42f)).rectTransform;
        badge.Place(new Vector2(a, 0.5f), new Vector2(a, 0.5f), new Vector2(70, 26), new Vector2(s * 7, 0));
        var r = Ui.Label(badge, "", ranked ? 15 : 11, ranked ? Ui.Ink : Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold); r.rectTransform.Fill(3);
        r.Set(ranked ? "#" + rank : L("مش مصنّف", "Unranked")); FitText.OneLine(r);
        var face = Ui.Picture(row, "Face", Face((int)(user?.Num("ch") ?? 0))); Photo.Into(face, user?.Str("photo"));
        face.rectTransform.Place(new Vector2(a, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(H - 9, H - 9), new Vector2(s * 98, 0));
        var nm = Ui.Label(row, "", 14, Color.white, en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Ui.Bold); nm.Set(L("انت", "You"));
        nm.rectTransform.anchorMin = Vector2.zero; nm.rectTransform.anchorMax = Vector2.one;
        nm.rectTransform.offsetMin = new Vector2(en ? 121 : 215, 0); nm.rectTransform.offsetMax = new Vector2(en ? -215 : -121, 0);
        FitText.OneLine(nm);
        var gw = Ui.Label(row, "", 11, new Color(1, 1, 1, 0.92f), TextAnchor.MiddleCenter, Ui.Bold); gw.Set(L(games + " ماتش · " + wins + " مكسب", games + " games · " + wins + " wins"));
        gw.rectTransform.Place(new Vector2(1 - a, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(124, H), new Vector2(-s * 146, 0)); FitText.OneLine(gw);
        var p = Ui.Label(row, "", 16, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold); p.Set(points + L(" نقطة", points == 1 ? " point" : " points"));
        p.rectTransform.Place(new Vector2(1 - a, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(76, H), new Vector2(-s * 42, 0)); FitText.OneLine(p);
    }

    void RaceRow(RectTransform list, float y, int rank, string name, int ch, string photo, int games, int wins, int points, bool first, bool mine)
    {
        bool en = Loc.En;
        float h = first ? 34 : 29;
        var bg = first ? new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.22f) : mine ? new Color(0.18f, 0.49f, 0.29f, 0.45f) : new Color(1, 1, 1, 0.05f);
        var row = Ui.Box(list, "Row", bg).rectTransform;
        row.anchorMin = new Vector2(0, 1); row.anchorMax = new Vector2(1, 1); row.pivot = new Vector2(0.5f, 1);
        row.offsetMin = new Vector2(0, -y - h); row.offsetMax = new Vector2(0, -y);
        if (first) Ui.Ring(row, Ui.Gold);
        float s = en ? 1 : -1, a = en ? 0 : 1;
        var r = Ui.Label(row, "", 14, first ? Ui.Gold : Color.white, TextAnchor.MiddleCenter, Ui.Bold); r.Set(rank.ToString());
        r.rectTransform.Place(new Vector2(a, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(30, h), new Vector2(s * 18, 0));
        var face = Ui.Picture(row, "Face", Face(ch)); Photo.Into(face, photo);
        face.rectTransform.Place(new Vector2(a, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(h - 6, h - 6), new Vector2(s * 50, 0));
        var nm = Ui.Label(row, "", 13, Color.white, en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Ui.Bold); nm.Set(name);
        nm.rectTransform.anchorMin = new Vector2(0, 0); nm.rectTransform.anchorMax = new Vector2(1, 1);
        nm.rectTransform.offsetMin = new Vector2(en ? 70 : 190, 0); nm.rectTransform.offsetMax = new Vector2(en ? -190 : -70, 0);
        FitText.OneLine(nm);
        var gw = Ui.Label(row, "", 10, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter); gw.Set(L(games + " ماتش · " + wins + " مكسب", games + " games · " + wins + " wins"));
        gw.rectTransform.Place(new Vector2(1 - a, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(110, h), new Vector2(-s * 118, 0));
        FitText.OneLine(gw);
        var p = Ui.Label(row, "", 15, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold); p.Set(points.ToString());
        p.rectTransform.Place(new Vector2(1 - a, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(50, h), new Vector2(-s * 32, 0));
    }

    /// Screenshots: the race with made-up players (App.Recording).
    public void FakeRace()
    {
        var rows = new List<object>();
        string[] names = { "الحاج محمود", "منى", "زيكو", "كابتن سامي", "ندى", "عم فتحي", "أبو يوسف" };
        for (int i = 0; i < names.Length; i++)
            rows.Add(new Dictionary<string, object> { ["rank"] = (double)(i + 1), ["name"] = names[i], ["ch"] = (double)i, ["points"] = (double)(412 - i * 31), ["games"] = (double)(162 - i * 12), ["wins"] = (double)(83 - i * 6), ["me"] = false });
        race = new Dictionary<string, object>
        {
            ["endsAt"] = (double)(App.LocalMs() + 24.3 * 86_400_000), ["egp"] = 1000.0, ["minGames"] = 30.0, ["on"] = true, ["rows"] = rows,
            ["me"] = new Dictionary<string, object> { ["rank"] = 17.0, ["points"] = 139.0, ["games"] = 52.0, ["wins"] = 29.0 },
            ["winner"] = new Dictionary<string, object> { ["name"] = "أبو يوسف", ["month"] = "2026-11" },
        };
        prizeOn = true; prizeEgp = 1000;
        UpdatePrizeBanner();
        raceRefresh?.Invoke();
    }

    /// Screenshots: a won prize waiting for the number (the user's own list and sign-in are put back after).
    public void FakeClaim()
    {
        if (user == null) return;
        var keep = new Dictionary<string, object>(user);
        user["prizes"] = new List<object> { new Dictionary<string, object> { ["id"] = 1.0, ["month"] = "2026-11", ["game"] = "all", ["egp"] = 1000.0, ["status"] = "unclaimed" } };
        user["google"] = "shot";
        OpenPrizes();
        user = keep;
    }
}
