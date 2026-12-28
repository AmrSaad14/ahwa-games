// Building blocks for the game's screens, made in code (no hand-made prefabs): panels with rounded
// corners, text in the café's fonts (Arabic shaped), buttons and images.
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class Ui
{
    public static readonly Color Gold = new Color32(0xff, 0xc2, 0x3e, 0xff);
    public static readonly Color GoldLight = new Color32(0xff, 0xe3, 0xa0, 0xff);
    public static readonly Color Ink = new Color32(0x2b, 0x12, 0x00, 0xff);
    public static readonly Color Panel = new Color32(0x6a, 0x10, 0x24, 0xf0);   // burgundy: the game's panels and dark buttons
    public static readonly Color Bordeaux = new Color32(0x4a, 0x0b, 0x16, 0xff);

    static Font body, bold, display;
    public static Font Body => body ??= Load("Fonts/PlexArabic");
    public static Font Bold => bold ??= Load("Fonts/PlexArabicBold");
    public static Font Display => display ??= Load("Fonts/ReemKufi");
    static Font latin, latinBold;
    /// Poppins, the web page's font (English text only: it has no Arabic letters).
    public static Font Latin => latin ??= Load("Fonts/PoppinsMedium");
    public static Font LatinBold => latinBold ??= Load("Fonts/PoppinsBold");
    static Font Load(string path)
    {
        var f = Resources.Load<Font>(path);
        if (f == null) { Debug.LogWarning("[ui] missing font " + path); f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
        return f;
    }

    public static Canvas MakeCanvas(string name, int order)
    {
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = order;
        var s = go.GetComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(844, 390);   // a phone held sideways
        // Expand: the canvas is never smaller than 844 × 390 in either direction, so on screens less wide than a
        // phone (tablets, 16:9 phones, split screen) everything shrinks a little instead of running into each other
        s.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        return c;
    }

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    /// Anchors a rect: anchor min/max in 0..1, then size and offset from the anchor point.
    public static RectTransform Place(this RectTransform r, Vector2 anchor, Vector2 pivot, Vector2 size, Vector2 pos)
    {
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.sizeDelta = size;
        r.anchoredPosition = pos;
        return r;
    }

    /// Keeps a full-screen rect inside the screen's safe area (clear of camera holes, notches and rounded corners).
    public static RectTransform Safe(this RectTransform r) { r.Fill(); r.gameObject.AddComponent<SafeArea>(); return r; }

    public static RectTransform Fill(this RectTransform r, float inset = 0)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
        return r;
    }

    static Sprite rounded;
    /// A white rounded rectangle, sliced so it stretches to any size.
    public static Sprite Rounded
    {
        get
        {
            if (rounded != null) return rounded;
            const int S = 64, R = 24;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(R - x - 0.5f, x + 0.5f - (S - R))), dy = Mathf.Max(0, Mathf.Max(R - y - 0.5f, y + 0.5f - (S - R)));
                    float a = Mathf.Clamp01(R - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            rounded = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
            return rounded;
        }
    }

    static Sprite ring;
    /// The outline of a rounded rectangle (a thin line), sliced so it stretches to any size.
    public static Sprite RoundedRing
    {
        get
        {
            if (ring != null) return ring;
            return ring = MakeRing(2.2f);
        }
    }
    static Sprite ringThick;
    /// The thicker gold edge of the table's panels.
    public static Sprite RingThick => ringThick ??= MakeRing(4.6f);
    static Sprite MakeRing(float W)
    {
        {
            const int S = 64, R = 24;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(R - x - 0.5f, x + 0.5f - (S - R))), dy = Mathf.Max(0, Mathf.Max(R - y - 0.5f, y + 0.5f - (S - R)));
                    float d = R - Mathf.Sqrt(dx * dx + dy * dy);          // how far inside the edge
                    float a = Mathf.Clamp01(d + 0.5f) * Mathf.Clamp01(W - d + 0.5f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
        }
    }

    /* ---------- the table's look: burgundy panels with a gold edge (the scores, the players, the buttons) ---------- */
    public static readonly Color Navy = new Color32(0x98, 0x1a, 0x36, 0xff);       // (multiplies Deep: bright at the top, deep below)
    /// The lobby's colour (the café, its menus and dialogs): burgundy, shaded like the table's panels.
    public static readonly Color Lobby = new Color32(0x90, 0x18, 0x33, 0xff), LobbySheet = new Color32(0x86, 0x16, 0x2f, 0xff);
    public static readonly Color NavyRed = new Color32(0xb4, 0x22, 0x40, 0xff);
    public static readonly Color GoldEdge = new Color32(0xd9, 0xa6, 0x47, 0xff);
    public static readonly Color OnlineGreen = new Color32(0x3e, 0xd6, 0x5e, 0xff);
    static Sprite deep;
    /// A panel's face that runs from bright at the top to deep at the bottom (multiplied by its colour).
    public static Sprite Deep => deep ??= Shaded(y => Mathf.Lerp(0.4f, 1f, Mathf.Pow(Mathf.Clamp01(y), 0.85f)));

    /// A burgundy panel: shaded, a faint shine on top, a gold edge, standing on a shadow.
    public static Image NavyPanel(Transform parent, string name, Color? tint = null)
    {
        var img = Box(parent, name, tint ?? Navy);
        NavyDress(img);
        return img;
    }
    /// Gives a box (or button) the burgundy panel's look.
    public static void NavyDress(Image img, Color? tint = null)
    {
        img.sprite = Deep; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f;
        if (tint != null) img.color = tint.Value;
        Shadow keep = null;
        foreach (var o in img.GetComponents<Shadow>()) { if (o is Outline) UnityEngine.Object.Destroy(o); else keep = o; }
        if (keep == null) keep = img.gameObject.AddComponent<Shadow>();
        keep.effectColor = new Color(0, 0, 0, 0.55f); keep.effectDistance = new Vector2(0, -3);
        
        var r = Ring(img.transform, GoldEdge); r.sprite = RingThick; r.name = "Edge";
    }

    /// A bar-shaped picture drawn at its exact size (w × h canvas units): each end straight, slanted (lean: how far
    /// its top sits to the right of its bottom) or round; filled top to bottom from one colour to another, with a
    /// line of `edge` round it and a faint highlight under the top edge. (The scores bar's panels and boxes.)
    public static Texture2D BarShape(float w, float h, float leanL, float leanR, bool roundL, bool roundR, Color top, Color bottom, Color edge, float edgeW)
    {
        const float K = 3f;   // pixels per unit
        int W = Mathf.CeilToInt(w * K), H = Mathf.CeilToInt(h * K);
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[W * H];
        float mL = Mathf.Abs(leanL) / 2 * K, mR = Mathf.Abs(leanR) / 2 * K, r = H / 2f, ew = edgeW * K;
        float cosL = 1 / Mathf.Sqrt(1 + (leanL / h) * (leanL / h)), cosR = 1 / Mathf.Sqrt(1 + (leanR / h) * (leanR / h));
        for (int y = 0; y < H; y++)
        {
            float fy = y + 0.5f, v = fy / H;
            float left, right;
            if (roundL) { float dy = fy - r; left = r - Mathf.Sqrt(Mathf.Max(0, r * r - dy * dy)); }
            else left = mL + leanL * K * (v - 0.5f);
            if (roundR) { float dy = fy - r; right = W - r + Mathf.Sqrt(Mathf.Max(0, r * r - dy * dy)); }
            else right = W - mR + leanR * K * (v - 0.5f);
            var fill = Color.Lerp(bottom, top, v);
            for (int x = 0; x < W; x++)
            {
                float fx = x + 0.5f;
                float dl = (fx - left) * (roundL ? 1 : cosL), dr = (right - fx) * (roundR ? 1 : cosR);
                if (roundL && fx < r) { float dx = fx - r, dy = fy - r; dl = r - Mathf.Sqrt(dx * dx + dy * dy); }
                if (roundR && fx > W - r) { float dx = fx - (W - r), dy = fy - r; dr = r - Mathf.Sqrt(dx * dx + dy * dy); }
                float d = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(fy, H - fy));   // how far inside the shape
                float a = Mathf.Clamp01(d + 0.5f);
                if (a <= 0) { px[y * W + x] = new Color32(0, 0, 0, 0); continue; }
                var c = fill;
                if (d < ew) c = Color.Lerp(edge, fill, Mathf.Clamp01(d - ew + 0.5f));
                else if (H - fy < ew + 2.2f * K) c = Color.Lerp(c, Color.white, 0.14f);   // the shine under the top edge
                c.a *= a;
                px[y * W + x] = c;
            }
        }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    static Texture2D circleRing;
    /// A round picture (a player's photo) in a gold ring, in a box of the given size (place the box: `box`).
    public static RawImage Avatar(Transform parent, string name, float size, out RectTransform box, out RawImage ringImg)
    {
        box = Rect(name, parent); box.sizeDelta = new Vector2(size, size);
        var holder = new GameObject("Mask", typeof(RectTransform), typeof(Image), typeof(Mask));
        holder.transform.SetParent(box, false);
        var hi = holder.GetComponent<Image>(); hi.sprite = GameUi.Disc; hi.raycastTarget = false;
        holder.GetComponent<Mask>().showMaskGraphic = false;
        ((RectTransform)holder.transform).Fill();
        var back = Box(holder.transform, "Back", new Color32(0x4a, 0x0b, 0x19, 0xff), false); back.rectTransform.Fill(); back.raycastTarget = false;
        var face = Picture(holder.transform, "Face", null); face.rectTransform.Fill();
        if (circleRing == null)
        {
            const int S = 128; const float W = 9f, R = 63f;
            circleRing = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - S / 2f) * (x + 0.5f - S / 2f) + (y + 0.5f - S / 2f) * (y + 0.5f - S / 2f));
                    float a = Mathf.Clamp01(W / 2 - Mathf.Abs(d - (R - W / 2)) + 0.5f);
                    // lit from above: lighter gold at the top of the ring
                    float l = Mathf.Lerp(0.78f, 1.15f, (y + 0.5f) / S);
                    px[y * S + x] = new Color32((byte)Mathf.Clamp(255 * l, 0, 255), (byte)Mathf.Clamp(255 * l, 0, 255), (byte)Mathf.Clamp(255 * l, 0, 255), (byte)(a * 255));
                }
            circleRing.SetPixels32(px); circleRing.Apply();
        }
        // the ring sits outside the mask, over the photo's edge
        ringImg = Picture(box, "Ring", circleRing); ringImg.color = GoldEdge;
        ringImg.rectTransform.Fill(-2);
        return face;
    }

    /// A rounded rectangle shaded top to bottom (multiplied by the colour): shade(y) gives the brightness at
    /// height y (0 bottom … 1 top) of the 64-pixel picture; sliced like Rounded.
    static Sprite Shaded(Func<float, float> shade)
    {
        const int S = 64, R = 24;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
        {
            byte v = (byte)(Mathf.Clamp01(shade((y + 0.5f) / S)) * 255);
            for (int x = 0; x < S; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(R - x - 0.5f, x + 0.5f - (S - R))), dy = Mathf.Max(0, Mathf.Max(R - y - 0.5f, y + 0.5f - (S - R)));
                float a = Mathf.Clamp01(R - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                px[y * S + x] = new Color32(v, v, v, (byte)(a * 255));
            }
        }
        t.SetPixels32(px); t.Apply();
        return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R));
    }

    static Sprite bevel, soft;
    /// A button's face: lit from above, a little darker towards the bottom, with a darker lip along the bottom
    /// edge, so it reads as something to press.
    public static Sprite Bevel => bevel ??= Shaded(y => y < 0.07f ? 0.6f : Mathf.Lerp(0.8f, 1f, Mathf.SmoothStep(0, 1, (y - 0.2f) / 0.6f)));
    /// A panel's face: a gentle shade from the top (lighter) to the bottom.
    public static Sprite Soft => soft ??= Shaded(y => Mathf.Lerp(0.72f, 1f, y));

    /// A gold hairline round a box (the game's frame for panels and glass buttons).
    public static Image Ring(Transform box, Color color)
    {
        var r = Rect("Ring", box); r.Fill();
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = RoundedRing; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f;
        img.color = color; img.raycastTarget = false;
        return img;
    }

    /// Dark glass: a faint shine over the top half, and a gold hairline round it.
    public static void Glass(Transform box, float ring = 0.5f)
    {
        // (now the blue panels' look: a shaded face and a gold edge)
        var img = box.GetComponent<Image>();
        if (img != null) { img.sprite = Deep; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f; }
        var r = Ring(box, GoldEdge); r.sprite = RingThick;
    }

    /// A shine over the top half of a box (under its icon and words).
    public static Image Shine(Transform box, float alpha)
    {
        var g = Box(box, "Shine", new Color(1, 1, 1, alpha));
        g.raycastTarget = false;
        g.rectTransform.anchorMin = new Vector2(0, 0.5f); g.rectTransform.anchorMax = Vector2.one;
        g.rectTransform.offsetMin = new Vector2(2, 0); g.rectTransform.offsetMax = new Vector2(-2, -2);
        g.transform.SetAsFirstSibling();
        return g;
    }

    /// The game's dialog card: deep brown, shaded, with a gold frame and a soft shadow under it.
    public static Image Card(Transform parent, string name)
    {
        var img = Box(parent, name, LobbySheet);   // (the lobby's dialogs: the picker, a friends' room, the wait)
        img.sprite = Deep; img.raycastTarget = true;
        var sh = img.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.5f); sh.effectDistance = new Vector2(0, -6);
        var edge = Ring(img.transform, GoldEdge); edge.sprite = RingThick;
        Mosaic(img.transform);
        return img;
    }

    /// The picture of the new look (Resources/UI/New).
    public static Texture2D New(string name) => Resources.Load<Texture2D>("UI/New/" + name);

    /// The inlaid band (pearl stars in dark wood) along the top edge of a dialog, inside its rounded corners.
    public static void Mosaic(Transform card)
    {
        var tex = New("strip");
        if (tex == null) return;
        var holder = Rect("Mosaic", card); holder.anchorMin = new Vector2(0, 1); holder.anchorMax = Vector2.one; holder.pivot = new Vector2(0.5f, 1);
        holder.offsetMin = new Vector2(12, -11); holder.offsetMax = new Vector2(-12, 0);
        var pic = Picture(holder, "Band", tex); pic.rectTransform.Fill();
        tex.wrapMode = TextureWrapMode.Repeat;
        holder.gameObject.AddComponent<Band>().pic = pic;
    }

    static Texture2D roundFace;
    /// A round button: a shaded disc in a gold ring at the top of the button's box; the words go under it.
    public static RectTransform RoundFace(Transform button, Color face, float size, float top = 0)
    {
        var own = button.GetComponent<Image>();
        if (own != null) { own.color = new Color(1, 1, 1, 0); foreach (var s in button.GetComponents<Shadow>()) UnityEngine.Object.Destroy(s); }
        if (roundFace == null)
        {
            const int S = 128; const float R = 63f;
            roundFace = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = x + 0.5f - S / 2f, dy = y + 0.5f - S / 2f, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float v = Mathf.Lerp(0.42f, 1f, Mathf.Pow((y + 0.5f) / S, 0.9f));
                    byte b = (byte)(v * 255);
                    px[y * S + x] = new Color32(b, b, b, (byte)(Mathf.Clamp01(R - d + 0.5f) * 255));
                }
            roundFace.SetPixels32(px); roundFace.Apply();
        }
        var r = Rect("Face", button).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(size, size), new Vector2(0, -top));
        var shade = Picture(r, "Shade", roundFace); shade.color = new Color(0, 0, 0, 0.45f); shade.rectTransform.Fill(); shade.rectTransform.anchoredPosition = new Vector2(0, -2.5f);
        var f = Picture(r, "Disc", face.maxColorComponent > 0.95f && face.g > 0.7f ? GameUi.Disc.texture : roundFace); f.color = face; f.rectTransform.Fill();   // (gold stays bright all over)
        if (circleRing == null) { Avatar(r, "Tmp", 8, out var tmp, out _); UnityEngine.Object.Destroy(tmp.gameObject); }
        var ringImg = Picture(r, "Ring", circleRing); ringImg.color = GoldEdge; ringImg.rectTransform.Fill(-1);
        return r;
    }

    static Texture2D line;
    /// A thin gold line fading out at both ends (between a dialog's title and its content).
    public static RawImage Divider(Transform parent, float width, float y)
    {
        if (line == null)
        {
            line = new Texture2D(128, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[128];
            for (int x = 0; x < 128; x++) { float u = Mathf.Abs(x / 127f * 2 - 1), a = 1 - u * u * (3 - 2 * u); px[x] = new Color32(255, 255, 255, (byte)(a * 255)); }
            line.SetPixels32(px); line.Apply();
        }
        var d = Picture(parent, "Divider", line);
        d.color = new Color(Gold.r, Gold.g, Gold.b, 0.45f);
        d.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(width, 1.2f), new Vector2(0, y));
        return d;
    }

    /// An icon beside a button's label (before it as you read: left in English, right in Arabic), the pair
    /// centred together; follows the label when its text or the language changes.
    public static RawImage WithIcon(UnityEngine.UI.Button b, string icon, Color color, float size = 22)
    {
        var t = b.GetComponentInChildren<Text>();
        var ic = Picture(b.transform, "Icon", Resources.Load<Texture2D>("UI/Icons/" + icon)); ic.color = color;
        ic.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(size, size), Vector2.zero);
        var bs = b.gameObject.AddComponent<Beside>(); bs.text = t; bs.icon = ic.rectTransform;
        return ic;
    }

    public static Image Box(Transform parent, string name, Color color, bool round = true)
    {
        var r = Rect(name, parent);
        var img = r.gameObject.AddComponent<Image>();
        img.color = color;
        if (round) { img.sprite = Rounded; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f; }
        return img;
    }

    public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, Font font = null)
    {
        var r = Rect("Text", parent);
        var t = r.gameObject.AddComponent<Text>();
        t.font = font ?? Body;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        t.text = Arabic.Fix(Loc.T(text));
        Loc.Track(t, text);   // changes language with the rest
        r.gameObject.AddComponent<FitText>();   // stays inside its box: wraps, then shrinks
        return t;
    }

    public static void Set(this Text t, string text) { Loc.Untrack(t); t.text = Arabic.Fix(text); }

    public static RawImage Tinted(this RawImage img, Color c) { img.color = c; return img; }
    public static RawImage Picture(Transform parent, string name, Texture tex)
    {
        var r = Rect(name, parent);
        var img = r.gameObject.AddComponent<RawImage>();
        img.texture = tex;
        img.raycastTarget = false;
        return img;
    }

    public static UnityEngine.UI.Button Button(Transform parent, string label, Color bg, Color fg, int size, Action onClick)
    {
        var img = Box(parent, "Button", bg);
        img.sprite = Bevel;
        var b = img.gameObject.AddComponent<UnityEngine.UI.Button>();
        var colors = b.colors; colors.pressedColor = new Color(0.8f, 0.8f, 0.8f); colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f); colors.fadeDuration = 0.08f; b.colors = colors;
        img.gameObject.AddComponent<Press>();
        // solid buttons stand on a small shadow (a see-through one would show its shadow through itself)
        if (bg.a > 0.9f) { var sh = img.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.4f); sh.effectDistance = new Vector2(0, -2.5f); }
        b.onClick.AddListener(() => onClick?.Invoke());
        var t = Label(img.transform, label, size, fg, TextAnchor.MiddleCenter, Bold);
        t.rectTransform.Fill();
        return b;
    }

    /// A soft round glow (for the splash), white at the centre fading out.
    public static Texture2D Glow(int size = 128)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
                float a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
            }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    /// A soft shade, dark at the left edge fading to nothing at the right (smoothly): behind the home screen's
    /// button columns, so they read clearly over the café.
    static Texture2D fade;
    public static Texture2D Fade
    {
        get
        {
            if (fade != null) return fade;
            fade = new Texture2D(128, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[128];
            for (int x = 0; x < 128; x++) { float u = x / 127f, a = 1 - u * u * (3 - 2 * u); px[x] = new Color32(0, 0, 0, (byte)(a * 255)); }
            fade.SetPixels32(px); fade.Apply();
            return fade;
        }
    }

    /// The splash background: bordeaux, brighter in the middle.
    public static Texture2D Radial(Color inner, Color mid, Color outer, int size = 256)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size - 0.5f, dy = (y + 0.5f) / size - 0.58f;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx * 0.7f + dy * dy) * 2f);
                px[y * size + x] = d < 0.45f ? Color.Lerp(inner, mid, d / 0.45f) : Color.Lerp(mid, outer, (d - 0.45f) / 0.55f);
            }
        t.SetPixels(px); t.Apply();
        return t;
    }

    /// Light rays from the centre (rotating behind the splash emblem).
    public static Texture2D Rays(int size = 512, int count = 16)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx) / (Mathf.PI * 2) * count;
                float ray = (ang - Mathf.Floor(ang)) < 0.27f ? 1f : 0f;
                float fade = Mathf.Clamp01(1 - r) * Mathf.Clamp01(r * 6);
                px[y * size + x] = new Color32(255, 210, 122, (byte)(ray * fade * 26));
            }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    public static float Ease(float t) { t = Mathf.Clamp01(t); return 1 - Mathf.Pow(1 - t, 3); }
    /// Overshoots a little before settling (a "pop").
    public static float Back(float t) { t = Mathf.Clamp01(t); const float c = 1.9f; return 1 + (c + 1) * Mathf.Pow(t - 1, 3) + c * Mathf.Pow(t - 1, 2); }
}

/// Fits its rect to Screen.safeArea, and again whenever the screen turns or changes size.
public class SafeArea : MonoBehaviour
{
    Rect done; Vector2Int size;
    void OnEnable() { Fit(); }
    void Update() { if (Screen.safeArea != done || size.x != Screen.width || size.y != Screen.height) Fit(); }
    void Fit()
    {
        var r = (RectTransform)transform; var a = Screen.safeArea;
        done = a; size = new Vector2Int(Screen.width, Screen.height);
        if (Screen.width <= 0 || Screen.height <= 0) return;
        r.anchorMin = new Vector2(a.xMin / Screen.width, a.yMin / Screen.height);
        r.anchorMax = new Vector2(a.xMax / Screen.width, a.yMax / Screen.height);
        r.offsetMin = r.offsetMax = Vector2.zero;
    }
}

/// Keeps the inlaid band's pattern the right shape whatever the width of its dialog.
public class Band : MonoBehaviour
{
    public RawImage pic; float w = -1;
    void LateUpdate()
    {
        var r = ((RectTransform)transform).rect;
        if (pic == null || r.height <= 0 || Mathf.Abs(r.width - w) < 0.5f) return;
        w = r.width; pic.uvRect = new Rect(0, 0, Mathf.Max(1, Mathf.Round(w / (r.height * 420f / 74f))), 1);
    }
}

/// A button sinks a little under your finger, and springs back.
public class Press : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    float target = 1, now = 1; Selectable sel;
    void Awake() { sel = GetComponent<Selectable>(); }
    public void OnPointerDown(PointerEventData e) { if (sel == null || sel.interactable) target = 0.94f; }
    public void OnPointerUp(PointerEventData e) { target = 1; }
    public void OnPointerExit(PointerEventData e) { target = 1; }
    void OnDisable() { if (now != 1) { now = target = 1; transform.localScale = Vector3.one; } }
    void Update()
    {
        if (now == target) return;
        now = Mathf.MoveTowards(now, target, Time.unscaledDeltaTime * (target < 1 ? 1.2f : 0.6f));
        transform.localScale = Vector3.one * now;
    }
}

/// Keeps an icon just before a label (see Ui.WithIcon), the two centred together in the label's box.
public class Beside : MonoBehaviour
{
    public Text text; public RectTransform icon; public float gap = 7;
    string last; bool en; int size = -1; float baseX = float.NaN;
    void LateUpdate()
    {
        if (text == null || icon == null) return;
        if (ReferenceEquals(text.text, last) && en == Loc.En && size == text.fontSize) return;
        last = text.text; en = Loc.En; size = text.fontSize;
        var tr = text.rectTransform;
        if (float.IsNaN(baseX)) baseX = tr.anchoredPosition.x;
        float w = Mathf.Min(text.preferredWidth, Mathf.Max(0, tr.rect.width - icon.sizeDelta.x - gap));
        float iw = icon.sizeDelta.x, half = (w + gap + iw) / 2, shift = (iw + gap) / 2;
        icon.gameObject.SetActive(!string.IsNullOrEmpty(last));
        tr.anchoredPosition = new Vector2(baseX + (en ? shift : -shift), tr.anchoredPosition.y);
        // the label's centre in the button (its box may not be centred, e.g. the big button's upper part)
        float cx = (tr.anchorMin.x + tr.anchorMax.x) / 2 - 0.5f;
        var pr = ((RectTransform)transform).rect;
        icon.anchoredPosition = new Vector2(cx * pr.width + baseX + (en ? -half + iw / 2 : half - iw / 2), icon.anchoredPosition.y);
    }
}
