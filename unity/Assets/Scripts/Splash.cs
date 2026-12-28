// The opening splash for Board Battles, which is its loading screen too: the five games' pieces on the inlaid table with
// the café's lamps glowing behind (Resources/UI/New/splash, drawn by tools/newlook/splash.py), the crest putting itself
// together (shield, domino, die, crown, ribbon), and along the foot a gold bar a die rolls on, with the percentage and
// a tip. Everything keeps to the picture, whatever the phone's shape. It opens onto the café when it's ready.
// In the web version the page's own loading screen stays up instead (one intro, not two): the game sends it its
// progress and tells it when the café is ready (Plugins/WebGL/BBSocket.jslib).
using UnityEngine;
using UnityEngine.UI;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

public class Splash : MonoBehaviour
{
    const float MinTime = 2.6f;
    static readonly Color Cream = new Color32(0xf6, 0xea, 0xd0, 0xff);

    static readonly string[] Tips =
    {
        "«العب دلوقتي» بيلاقيلك ترابيزة في ثواني.",
        "خش بجوجل عشان كوينزك ومستواك يفضلوا معاك على أي جهاز.",
        "العب مع صحابك: افتح أوضة وابعتلهم الكود.",
        "المهام اليومية بتديك كوينز زيادة كل يوم.",
        "اطلع في الترتيب واكسب لقب لاعب الشهر في محافظتك.",
        "لفّ العجلة واكسب جايزة مجانية.",
    };

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void BBWeb_Progress(float p);
    [DllImport("__Internal")] static extern void BBWeb_Ready();
#endif

    Canvas canvas;
    Camera splashCam;
    CanvasGroup group, footGroup;
    RectTransform root, picture, logo, barFill, die, sweep;
    RectTransform shield, domino, dieLayer, crown, ribbon;
    RawImage pictureImg, glowImg, dice;
    readonly RawImage[] steam = new RawImage[5];
    readonly RawImage[] lamps = new RawImage[4], motes = new RawImage[20], sparks = new RawImage[16];
    Text pct, what, tip;
    float t0, readyAt = -1, openAt = -1, shown;
    bool shots, web, setting;
    int shot, tipAt;

    public bool Opened => openAt >= 0;
    public void Ready() { if (readyAt < 0) readyAt = Time.time; }
    /// How much of the loading is done (0..1): the bar follows it.
    float progress = -1;
    public void Progress(float p) { progress = Mathf.Max(progress, Mathf.Clamp01(p)); }

    public void Show()
    {
        shots = App.Recording;
#if UNITY_WEBGL && !UNITY_EDITOR
        web = true;
        t0 = Time.time;
        return;   // the page's loading screen is the splash
#endif
        // its own camera: until the café's camera exists nothing else draws, and some phones show black
        var cg = new GameObject("SplashCam", typeof(Camera));
        cg.transform.SetParent(transform, false);
        splashCam = cg.GetComponent<Camera>();
        splashCam.clearFlags = CameraClearFlags.SolidColor; splashCam.backgroundColor = new Color32(0x1c, 0x04, 0x0a, 0xff);
        splashCam.cullingMask = 0; splashCam.depth = -100;
        canvas = Ui.MakeCanvas("Splash", 100);
        root = Ui.Rect("Splash", canvas.transform).Fill();
        group = root.gameObject.AddComponent<CanvasGroup>();
        Ui.Picture(root, "Under", Texture2D.whiteTexture).Tinted(new Color32(0x1c, 0x04, 0x0a, 0xff)).rectTransform.Fill();

        // the picture (3:2), its lamps breathing
        pictureImg = Ui.Picture(root, "Picture", Ui.New("splash"));
        picture = pictureImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(900, 600), Vector2.zero);
        // the two dice drop from behind the crest and bounce on the table: a small film laid exactly over their part of the
        // picture (5 × 4 frames, 30 a second; it ends as the picture itself is)
        var film = Ui.New("splash_dice");
        if (film != null)
        {
            dice = Ui.Picture(picture, "Dice", film);
            var dr = dice.rectTransform; dr.anchorMin = new Vector2(0.375f, 1 - 0.74f); dr.anchorMax = new Vector2(0.575f, 1 - 0.50f); dr.offsetMin = dr.offsetMax = Vector2.zero;
        }
        var soft = Ui.Glow();
        for (int i = 0; i < steam.Length; i++) { steam[i] = Ui.Picture(picture, "Steam", soft); steam[i].color = Color.clear; }
        for (int i = 0; i < Lamp.Length; i++)
        {
            lamps[i] = Ui.Picture(picture, "Lamp", soft);
            lamps[i].rectTransform.Place(new Vector2(Lamp[i].x, 1 - Lamp[i].y), new Vector2(0.5f, 0.5f), new Vector2(190, 190), Vector2.zero);
        }
        // darker along the top and the foot, where the words are
        Shade(new Vector2(0, 0), new Vector2(1, 0.46f), 90, 0.92f);
        Shade(new Vector2(0, 0.72f), Vector2.one, -90, 0.45f);
        // warm dust drifting up in the light
        for (int i = 0; i < motes.Length; i++) { motes[i] = Ui.Picture(root, "Mote", soft); motes[i].color = Color.clear; }

        // the crest, in its five parts (each drawn on the same 600 × 700 sheet, turning about its own middle)
        glowImg = Ui.Picture(root, "Glow", soft); glowImg.color = Color.clear;
        logo = Ui.Rect("Logo", root);
        shield = Part("Shield", 300, 380); domino = Part("DominoLayer", 218, 365); dieLayer = Part("DieLayer", 380, 420);
        crown = Part("Crown", 300, 165); ribbon = Part("Ribbon", 300, 590);
        // a glint that crosses the finished shield now and then
        var mask = Ui.Picture(logo, "Glint", Resources.Load<Texture2D>("UI/Shield")); mask.rectTransform.Fill();
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        var strip = Ui.Picture(mask.transform, "Strip", soft); strip.color = new Color(1f, 0.95f, 0.8f, 0.5f);
        sweep = strip.rectTransform; sweep.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(70, 420), new Vector2(-300, 0)); sweep.localRotation = Quaternion.Euler(0, 0, -24);
        for (int i = 0; i < sparks.Length; i++) { sparks[i] = Ui.Picture(root, "Spark", soft); sparks[i].color = Color.clear; }

        // along the foot: the line, the bar, what's happening and the percentage, a tip
        var foot = Ui.Rect("Foot", root).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(560, 100), new Vector2(0, 3));
        footGroup = foot.gameObject.AddComponent<CanvasGroup>(); footGroup.alpha = 0;
        bool en = Loc.En;
        Font font = en ? Ui.Latin : Ui.Body, bold = en ? Ui.LatinBold : Ui.Bold;
        var mid = new Vector2(0.5f, 0.5f);
        var tag = Ui.Label(foot, "القهوة المصرية على ترابيزتك", 17, Ui.GoldLight, TextAnchor.MiddleCenter, bold);
        tag.rectTransform.Place(mid, mid, new Vector2(520, 26), new Vector2(0, 34));
        tag.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);

        var bar = Ui.Box(foot, "Bar", new Color(0, 0, 0, 0.6f));
        bar.rectTransform.Place(mid, mid, new Vector2(BarW, 14), new Vector2(0, 10));
        var edge = Ui.Ring(bar.transform, Ui.Gold); edge.sprite = Ui.RingThick;
        var track = Ui.Rect("Track", bar.transform).Fill(3);
        var fill = Ui.Box(track, "Fill", Ui.Gold);
        barFill = fill.rectTransform;
        barFill.anchorMin = Vector2.zero; barFill.anchorMax = new Vector2(0.03f, 1); barFill.offsetMin = barFill.offsetMax = Vector2.zero;
        var light = Ui.Box(barFill, "Light", new Color(1f, 0.97f, 0.8f, 0.55f)).rectTransform;
        light.anchorMin = new Vector2(0, 0.55f); light.anchorMax = new Vector2(1, 0.9f); light.offsetMin = new Vector2(2, 0); light.offsetMax = new Vector2(-2, 0);
        // the die that rolls along the bar's end
        var dieImg = Ui.Picture(track, "Die", Resources.Load<Texture2D>("UI/DieLayer"));
        dieImg.uvRect = new Rect(272 / 600f, 1 - 520 / 700f, 218 / 600f, 202 / 700f);
        die = dieImg.rectTransform.Place(new Vector2(0, 0.5f), mid, new Vector2(28, 26), Vector2.zero);

        var dim = new Color(Cream.r, Cream.g, Cream.b, 0.9f);
        what = Ui.Label(foot, "بنجهّز القهوة…", 12, dim, en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, font);
        what.rectTransform.Place(mid, mid, new Vector2(240, 18), new Vector2((en ? -1 : 1) * (BarW / 2 - 124), -10));
        pct = Ui.Label(foot, "0%", 13, Ui.GoldLight, en ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, bold);
        pct.rectTransform.Place(mid, mid, new Vector2(80, 18), new Vector2((en ? 1 : -1) * (BarW / 2 - 44), -10));
        tip = Ui.Label(foot, Tips[Random.Range(0, Tips.Length)], 12, dim, TextAnchor.MiddleCenter, bold);
        tip.rectTransform.Place(mid, mid, new Vector2(540, 20), new Vector2(0, -32));
        tipAt = 0;

        t0 = Time.time;
        Update();
    }

    const float BarW = 400;
    // the lamps in the picture (parts of its width and height, from the top left)
    static readonly Vector2[] Lamp = { new Vector2(0.084f, 0.266f), new Vector2(0.289f, 0.29f), new Vector2(0.729f, 0.297f), new Vector2(0.92f, 0.242f) };
    static readonly Color[] LampColor = { new Color(1f, 0.72f, 0.42f), new Color(0.35f, 1f, 0.85f), new Color(1f, 0.72f, 0.42f), new Color(1f, 0.5f, 0.42f) };

    RectTransform Part(string tex, float x, float y)
    {
        var r = Ui.Picture(logo, tex, Resources.Load<Texture2D>("UI/" + tex)).rectTransform;
        // (fills the crest, but turns and grows about the part's own middle)
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.pivot = new Vector2(x / 600f, 1 - y / 700f);
        r.offsetMin = r.offsetMax = Vector2.zero;
        return r;
    }

    void Shade(Vector2 min, Vector2 max, float turn, float dark)
    {
        // (the soft shade is dark at its left edge: turned, it's dark at the foot or the top)
        var box = Ui.Rect("Shade", root); box.anchorMin = min; box.anchorMax = max; box.offsetMin = box.offsetMax = Vector2.zero;
        var img = Ui.Picture(box, "Dark", Ui.Fade); img.color = new Color(0, 0, 0, dark);
        img.gameObject.AddComponent<TurnedFill>().turn = turn;
    }

    /// The picture covers the whole screen whatever its shape (its foot kept, the wall above cut first), and the crest
    /// sits in the free space above the dice, sized with it.
    void Fit(float t)
    {
        var r = root.rect; if (r.width <= 0 || r.height <= 0) return;
        float w = Mathf.Max(r.width, r.height * 1.5f), h = w / 1.5f;
        float y = r.height / 2 + 0.77f * (h - r.height) - h / 2;
        picture.sizeDelta = new Vector2(w, h); picture.anchoredPosition = new Vector2(0, y);
        picture.localScale = Vector3.one * (1.10f - 0.08f * Ui.Ease(Mathf.Clamp01(t / 7f)));
        float lh = 0.365f * h; lh = Mathf.Min(lh, r.height * 0.54f);
        float ly = Mathf.Min(y + h * (0.5f - 0.405f), r.height / 2 - lh / 2 - 4);
        logo.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(lh * 6 / 7f, lh), new Vector2(0, ly + 3f * Mathf.Sin(t * 1.9f) * Seg(t, 1.6f, 2.4f)));
        glowImg.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.one * lh * 2.3f, new Vector2(0, ly));
    }

    static float Seg(float t, float a, float b) => Mathf.Clamp01((t - a) / (b - a));

    void Update()
    {
        float t = Time.time - t0;
        if (web) { WebUpdate(t); return; }
        if (canvas == null) return;

        Fit(t);
        float inn = Ui.Ease(Seg(t, 0f, 0.7f));
        pictureImg.color = new Color(1, 1, 1, inn);
        for (int i = 0; i < lamps.Length; i++) { var c = LampColor[i]; c.a = inn * (0.30f + 0.10f * Mathf.Sin(t * (1.1f + 0.23f * i) + i * 1.7f)); lamps[i].color = c; }
        if (dice != null)
        {
            int fr = Mathf.Clamp((int)((t - 1.15f) * 30), 0, 19);
            dice.uvRect = new Rect(fr % 5 / 5f, 1 - (fr / 5 + 1) / 4f, 0.2f, 0.25f);
            dice.color = new Color(1, 1, 1, inn); dice.enabled = t < 1.15f + 20 / 30f;
        }
        // steam curling up from the glass of tea
        for (int i = 0; i < steam.Length; i++)
        {
            float k = Mathf.Repeat(t / 3.2f + i / (float)steam.Length, 1f);
            steam[i].color = new Color(1f, 0.96f, 0.9f, inn * 0.20f * Mathf.Sin(k * Mathf.PI));
            steam[i].rectTransform.Place(new Vector2(0.915f, 1 - 0.475f), new Vector2(0.5f, 0.5f), new Vector2(26 + 40 * k, 44 + 46 * k), new Vector2(7 * Mathf.Sin(k * 6f + i), 86 * k));
        }
        glowImg.color = new Color(0.16f, 0.01f, 0.04f, 0.85f * Ui.Ease(Seg(t, 0.1f, 0.6f)));   // (a dark halo, so the crest stands off the lit window)

        // the crest puts itself together: the shield, the domino from the left, the die tumbling in, the crown drops, the ribbon opens
        float H = logo.rect.height;
        void Pose(RectTransform part, float k, Vector2 from, float turn, float s0)
        {
            float b = Ui.Back(k);
            part.localScale = Vector3.one * (k <= 0 ? 0 : Mathf.LerpUnclamped(s0, 1, b));
            part.anchoredPosition = from * H * (1 - Ui.Ease(k)); part.localRotation = Quaternion.Euler(0, 0, turn * (1 - Ui.Ease(k)));
        }
        Pose(shield, Seg(t, 0.15f, 0.60f), Vector2.zero, 0, 0.3f);
        Pose(domino, Seg(t, 0.50f, 0.95f), new Vector2(-1.1f, 0.15f), 160, 0.8f);
        Pose(dieLayer, Seg(t, 0.68f, 1.13f), new Vector2(1.1f, 0.25f), -300, 0.8f);
        Pose(crown, Seg(t, 0.98f, 1.36f), new Vector2(0, 0.55f), 0, 1.3f);
        float rk = Seg(t, 1.10f, 1.50f);
        ribbon.localScale = new Vector3(rk <= 0 ? 0 : Mathf.LerpUnclamped(0.1f, 1, Ui.Back(rk)), rk <= 0 ? 0 : 1, 1);
        float gl = Mathf.Repeat(t - 1.7f, 3.6f) / 0.9f;
        sweep.anchoredPosition = new Vector2(Mathf.Lerp(-H * 0.7f, H * 0.7f, t < 1.7f ? 0 : Mathf.Clamp01(gl)), 0); sweep.sizeDelta = new Vector2(H * 0.24f, H * 1.7f);

        // sparks when the crown lands
        for (int i = 0; i < sparks.Length; i++)
        {
            float k = Seg(t, 1.2f, 2.0f + 0.25f * (i % 3)); float ang = Mathf.PI * (0.02f + 0.96f * i / (sparks.Length - 1)), far = H * (0.42f + 0.22f * ((i * 7) % 5) / 4f) * Ui.Ease(k);
            float size = H * (0.05f + 0.03f * ((i * 3) % 4) / 3f);
            sparks[i].color = new Color(1f, 0.86f, 0.45f, k <= 0 || k >= 1 ? 0 : 1 - k);
            sparks[i].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.one * size, logo.anchoredPosition + new Vector2(Mathf.Cos(ang) * far * 1.25f, H * 0.24f + Mathf.Sin(ang) * far - H * 0.35f * k * k));
        }
        // the dust: each mote on its own slow path up
        var area = root.rect;
        for (int i = 0; i < motes.Length; i++)
        {
            float life = 6f + (i * 37 % 11) * 0.45f, k = Mathf.Repeat(t / life + (i * 0.618f) % 1f, 1f), x = (i * 0.381966f) % 1f;
            motes[i].color = new Color(1f, 0.82f, 0.5f, inn * 0.55f * Mathf.Sin(k * Mathf.PI));
            motes[i].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.one * (4 + i * 5 % 7), new Vector2((x - 0.5f) * area.width + 14 * Mathf.Sin(t * 0.7f + i), (-0.35f + 0.8f * k) * area.height));
        }
        footGroup.alpha = Ui.Ease(Seg(t, 0.35f, 0.9f));

        // the bar: follows the loading, creeping along meanwhile; full when the café is ready
        float creep = 0.9f * (1 - Mathf.Exp(-t * 0.5f));
        float target = readyAt < 0 ? Mathf.Max(creep * 0.5f, progress) : 1f;
        float p = Mathf.Max(0.03f, Mathf.Lerp(barFill.anchorMax.x, target, readyAt < 0 ? 0.12f : 0.25f));
        barFill.anchorMax = new Vector2(p, 1);
        die.anchorMin = die.anchorMax = new Vector2(p, 0.5f); die.localRotation = Quaternion.Euler(0, 0, -p * 1440f);
        int shownPct = Mathf.RoundToInt(p * 100);
        if (shownPct != (int)shown) { shown = shownPct; pct.Set(shownPct + "%"); }
        if (!setting && p >= 0.9f) { setting = true; what.Set(Loc.T("بنرصّ الترابيزات…")); }

        // a new tip every few seconds
        int ti = (int)(t / 4.2f);
        if (ti != tipAt) { tipAt = ti; if (ti > 0) tip.Set(Loc.T(Tips[(Random.Range(0, Tips.Length))])); }

        if (shots && shot == 0 && t > 1.25f) { shot++; App.Still("1-splash-clash.png"); }
        if (shots && shot == 1 && t > 2.5f) { shot++; App.Still("2-splash.png"); }

        // open onto the café
        if (openAt < 0 && readyAt >= 0 && t >= MinTime && (!shots || shot >= 2)) openAt = Time.time + 0.3f;
        if (openAt >= 0 && Time.time > openAt)
        {
            float o = Mathf.Clamp01((Time.time - openAt) / 0.6f);
            group.alpha = 1 - Ui.Ease(o);
            group.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.14f, Ui.Ease(o));
            group.blocksRaycasts = false;
            if (o >= 1) { Destroy(canvas.gameObject); canvas = null; if (splashCam != null) Destroy(splashCam.gameObject); }
        }
        if (t > 90f && openAt < 0) openAt = Time.time;   // never stuck on the splash
    }

    /// The web version: the page shows the loading; the game only says how far it is and when it's ready.
    void WebUpdate(float t)
    {
        if (openAt >= 0) return;
#if UNITY_WEBGL && !UNITY_EDITOR
        try { BBWeb_Progress(readyAt >= 0 ? 1f : Mathf.Max(0, progress)); } catch { }
#endif
        if ((readyAt >= 0 && t >= 0.2f) || t > 90f)
        {
            openAt = Time.time;
#if UNITY_WEBGL && !UNITY_EDITOR
            try { BBWeb_Ready(); } catch { }
#endif
        }
    }
}

/// Fills its parent with the picture turned a quarter round (so its width runs along the parent's height).
public class TurnedFill : MonoBehaviour
{
    public float turn;
    void LateUpdate()
    {
        var p = ((RectTransform)transform.parent).rect;
        var r = (RectTransform)transform; r.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(p.height, p.width), Vector2.zero);
        r.localRotation = Quaternion.Euler(0, 0, turn);
    }
}
