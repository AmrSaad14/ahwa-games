// Quick chat at the table: a few friendly phrases and emojis (the server's emotes), shown as a bubble by the
// player who sent it, with their character reacting. In practice the computer players answer now and then.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class QuickChat : MonoBehaviour
{
    App app; RectTransform hud, panel;
    /// The phrases (Arabic and English) for the emotes that are words; the rest are just an emoji.
    public static readonly Dictionary<string, (string ar, string en)> Phrases = new Dictionary<string, (string, string)>
    {
        ["hi"] = ("أهلاً!", "Hello!"), ["nice"] = ("حلوة دي!", "Nice move!"), ["hurry"] = ("يلا بقى", "Hurry up"),
        ["gg"] = ("لعبة حلوة", "Good game"), ["oops"] = ("يا خسارة", "Oops"), ["think"] = ("استنى أفكر", "Let me think"),
    };
    static readonly string[] Words = { "hi", "nice", "hurry", "gg", "oops", "think" };
    static readonly string[] Faces = { "lol", "wow", "clap", "fire", "angry", "love" };
    /// Drawn Egyptian stickers (Resources/UI/Stickers), in their own panel.
    public static readonly string[] Stickers = { "s_yasater", "s_allem", "s_khalasna", "s_halawa", "s_afla", "s_hazz", "s_rakkez", "s_teesh" };
    /// The café sticker pack (bought in the shop: stickers_cafe), each with its phrase; locked until bought.
    public static readonly string[] CafeStickers = { "c_shay", "c_maalem", "c_dorak", "c_gada3", "c_feen", "c_ezzay" };
    RectTransform stickers;
    // how the computer answers in practice
    static readonly Dictionary<string, string[]> Replies = new Dictionary<string, string[]>
    {
        ["hi"] = new[] { "hi", "love" }, ["nice"] = new[] { "love", "clap" }, ["hurry"] = new[] { "think", "lol" }, ["gg"] = new[] { "gg", "clap" },
        ["oops"] = new[] { "lol", "oops" }, ["think"] = new[] { "hurry" }, ["lol"] = new[] { "lol" }, ["wow"] = new[] { "fire" },
        ["clap"] = new[] { "love" }, ["fire"] = new[] { "wow" }, ["angry"] = new[] { "lol", "oops" }, ["love"] = new[] { "love" },
        ["s_yasater"] = new[] { "s_hazz", "lol" }, ["s_allem"] = new[] { "s_yasater", "s_rakkez" }, ["s_khalasna"] = new[] { "s_rakkez", "think" }, ["s_halawa"] = new[] { "s_teesh", "love" },
        ["s_afla"] = new[] { "s_yasater", "s_teesh" }, ["s_hazz"] = new[] { "s_allem", "lol" }, ["s_rakkez"] = new[] { "s_khalasna", "lol" }, ["s_teesh"] = new[] { "s_halawa", "gg" },
        ["c_shay"] = new[] { "c_dorak", "lol" }, ["c_maalem"] = new[] { "clap", "c_ezzay" }, ["c_dorak"] = new[] { "think", "c_feen" }, ["c_gada3"] = new[] { "love", "gg" },
        ["c_feen"] = new[] { "hurry", "c_shay" }, ["c_ezzay"] = new[] { "lol", "c_maalem" },
    };
    float lastSent;

    public void Build(App a, RectTransform h)
    {
        app = a; hud = h;
        var b = Ui.Button(hud, "", new Color(0.24f, 0.035f, 0.075f, 0.85f), Color.white, 10, Toggle);
        ((RectTransform)b.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(46, 46), new Vector2(-12, -96));
        var ic = Ui.Picture(b.transform, "Chat", Menus.Icon("chat")); ic.rectTransform.Fill(10); ic.color = Ui.GoldLight;

        panel = Ui.Box(hud, "QuickChat", new Color(0.24f, 0.035f, 0.075f, 0.96f)).rectTransform;
        panel.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(300, 196), new Vector2(-64, -96));
        panel.gameObject.AddComponent<Outline>().effectColor = new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.45f);
        panel.GetComponent<Image>().raycastTarget = true;
        for (int i = 0; i < Words.Length; i++)
        {
            var k = Words[i];
            var w = Ui.Button(panel, Loc.En ? Phrases[k].en : Phrases[k].ar, new Color(1, 1, 1, 0.08f), Ui.GoldLight, 13, () => Send(k));
            ((RectTransform)w.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(140, 32), new Vector2(8 + (i % 2) * 146, -8 - (i / 2) * 38));
            w.name = "Word " + k;
        }
        for (int i = 0; i < Faces.Length; i++)
        {
            var k = Faces[i];
            var f = Ui.Button(panel, "", new Color(1, 1, 1, 0.06f), Color.white, 10, () => Send(k));
            ((RectTransform)f.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(44, 44), new Vector2(8 + i * 48, 8));
            var e = Ui.Picture(f.transform, "E", Emoji(k)); e.rectTransform.Fill(5);
        }
        panel.gameObject.SetActive(false);
        // the stickers: their own button (under the drinks) and panel
        var sb = Ui.Button(hud, "", new Color(0.24f, 0.035f, 0.075f, 0.85f), Color.white, 10, ToggleStickers);
        ((RectTransform)sb.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(46, 46), new Vector2(-12, -252));
        var si = Ui.Picture(sb.transform, "Sticker", Sticker("s_halawa")); si.rectTransform.Fill(3);
        // its name under the picture (the picture alone isn't clear to new players)
        si.rectTransform.offsetMin = new Vector2(6, 13); si.rectTransform.offsetMax = new Vector2(-6, -3);
        var sl = Ui.Label(sb.transform, "ملصقات", 9, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        sl.rectTransform.anchorMin = Vector2.zero; sl.rectTransform.anchorMax = new Vector2(1, 0);
        sl.rectTransform.offsetMin = new Vector2(1, 1); sl.rectTransform.offsetMax = new Vector2(-1, 14);
        FitText.OneLine(sl);
        stickers = Ui.Box(hud, "Stickers", new Color(0.24f, 0.035f, 0.075f, 0.96f)).rectTransform;
        stickers.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(300, 190), new Vector2(-64, -96));
        stickers.gameObject.AddComponent<Outline>().effectColor = new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.45f);
        stickers.GetComponent<Image>().raycastTarget = true;
        FillStickers();
        stickers.gameObject.SetActive(false);
        Loc.Changed += Relabel;
    }

    /// The sticker panel: the free stickers, then the café pack (locked, with a way to the shop, until bought).
    void FillStickers()
    {
        foreach (Transform c in stickers) Destroy(c.gameObject);
        var all = new List<string>(Stickers); all.AddRange(CafeStickers);
        bool have = Skins.Packs.Contains("stickers_cafe");
        for (int i = 0; i < all.Count; i++)
        {
            var k = all[i];
            bool locked = k.StartsWith("c_") && !have;
            var f = Ui.Button(stickers, "", new Color(1, 1, 1, 0.05f), Color.white, 10, () =>
            {
                stickers.gameObject.SetActive(false);
                if (locked) { Sfx.Tap(); app.Toast(Loc.T("الملصقات دي في المتجر: عروض ← ملصقات"), 3f); return; }
                Send(k);
            });
            ((RectTransform)f.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(54, 54), new Vector2(8 + (i % 5) * 58, -8 - (i / 5) * 58));
            var pic = Ui.Picture(f.transform, "S", Sticker(k)); pic.rectTransform.Fill(2);
            if (locked)
            {
                pic.color = new Color(1, 1, 1, 0.45f);
                var l = Ui.Picture(f.transform, "Shop", Menus.Icon("shop")); l.color = Ui.Gold;   // in the shop
                l.rectTransform.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(18, 18), new Vector2(-2, 2));
            }
        }
    }

    void Relabel()
    {
        if (panel == null) return;
        foreach (Transform t in panel)
            if (t.name.StartsWith("Word ")) { var k = t.name.Substring(5); t.GetComponentInChildren<Text>().Set(Loc.En ? Phrases[k].en : Phrases[k].ar); }
    }

    public static Texture2D Emoji(string k) => k.StartsWith("s_") ? Sticker(k) : Resources.Load<Texture2D>("UI/Emoji/" + k);
    /// A drawn sticker, with English words when the game is in English (tools/stickers/english.py makes them).
    public static Texture2D Sticker(string k) => (Loc.En ? Resources.Load<Texture2D>("UI/Stickers/" + k + "_en") : null) ?? Resources.Load<Texture2D>("UI/Stickers/" + k);

    void Toggle() { Sfx.Tap(); if (stickers != null) stickers.gameObject.SetActive(false); panel.gameObject.SetActive(!panel.gameObject.activeSelf); }
    void ToggleStickers() { Sfx.Tap(); panel.gameObject.SetActive(false); if (!stickers.gameObject.activeSelf) FillStickers(); stickers.gameObject.SetActive(!stickers.gameObject.activeSelf); }
    public void Hide() { if (panel != null) panel.gameObject.SetActive(false); if (stickers != null) stickers.gameObject.SetActive(false); }

    void Send(string k)
    {
        panel.gameObject.SetActive(false);
        if (Time.time - lastSent < 1.6f) return;   // not a flood
        lastSent = Time.time;
        Sfx.Tap();
        app.SendEmote(k);
    }

    /// In practice, a computer player answers sometimes.
    public IEnumerator BotReply(TableView v, string k)
    {
        if (v == null || Random.value > 0.65f) yield break;
        var bots = new List<int>();
        for (int s = 0; s < v.seats.Count; s++) if (s != v.you && v.seats[s] != null && v.seats[s].bot) bots.Add(s);
        if (bots.Count == 0 || !Replies.TryGetValue(k, out var opts)) yield break;
        yield return new WaitForSeconds(Random.Range(0.9f, 2f));
        app.ShowEmote(bots[Random.Range(0, bots.Count)], opts[Random.Range(0, opts.Length)]);
    }
}
