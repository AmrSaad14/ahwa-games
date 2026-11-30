// The status card a player shares from their own profile: a 1920 x 1080 picture (the same shape as the game),
// in English, with their picture, name, title, level, win rate, numbers, their games and their invite code.
// It goes out through the phone's share sheet (WhatsApp chats and Status, Facebook, Instagram, Telegram, …)
// with the invite link as text.
//
// The fixed parts (the frame, the gold box, the words that never change) are one picture made from the design
// (Resources/UI/StatusCard/bg.bytes, a JPEG read as it is, so nothing is lost to texture compression); the
// player's own parts are drawn over it on a canvas of its own, far from the café, filmed by its own camera into
// a picture, saved as a PNG and shared. Positions are the design's, in pixels from the top left.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public static class StatusCard
{
    const int W = 1920, H = 1080;
    static readonly Color Gold = new Color32(0xe9, 0xc4, 0x6a, 0xff), GoldHi = new Color32(0xff, 0xf1, 0xc1, 0xff),
        Ink = new Color32(0x08, 0x14, 0x34, 0xff), Ivory = new Color32(0xfb, 0xf3, 0xe2, 0xff), Win = new Color32(0x9b, 0xe8, 0x8c, 0xff),
        Code = new Color32(0xff, 0xe0, 0x8a, 0xff), Streak = new Color32(0xff, 0xb3, 0x6b, 0xff);
    static readonly string[] Games = { "domino", "tawla", "chess", "ludo", "estimation" };
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        { ["domino"] = "Dominoes", ["tawla"] = "Backgammon", ["chess"] = "Chess", ["ludo"] = "Ludo", ["estimation"] = "Estimation" };
    static readonly Dictionary<string, string> Icons = new Dictionary<string, string>
        { ["domino"] = "t_domino", ["tawla"] = "g_tawla", ["chess"] = "t_knight", ["ludo"] = "g_ludo", ["estimation"] = "g_cards" };
    static bool busy;
    static Font lora;
    static Font Lora => lora != null ? lora : (lora = Resources.Load<Font>("Fonts/LoraBold") ?? Ui.LatinBold);

    /// Makes the card from your profile card's data and opens the share sheet.
    public static void Share(Dictionary<string, object> card)
    {
        if (card == null || busy || App.I == null) return;
        App.I.StartCoroutine(Make(card));
    }

    static IEnumerator Make(Dictionary<string, object> c)
    {
        busy = true;
        App.I.Toast("Making your card…", 2f);
        var root = new GameObject("Status card");
        root.transform.position = new Vector3(0, -6000, 0);   // nowhere near the café's cameras
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        rt.Create();
        var camGo = new GameObject("Camera"); camGo.transform.SetParent(root.transform, false);
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Ink;
        cam.targetTexture = rt; cam.enabled = false; cam.nearClipPlane = 0.1f; cam.farClipPlane = 50;
        var canvasGo = new GameObject("Canvas", typeof(RectTransform)); canvasGo.transform.SetParent(root.transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 10;
        var scaler = canvasGo.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = 1;
        var top = (RectTransform)canvasGo.transform;
        Texture2D bg = null, ring = null, png = null;
        RawImage photo = null; Texture2D face = null;
        try
        {
            // the fixed design
            var raw = Resources.Load<TextAsset>("UI/StatusCard/bg");
            bg = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (raw != null) bg.LoadImage(raw.bytes);
            var back = Ui.Picture(top, "Design", bg); back.rectTransform.anchorMin = Vector2.zero; back.rectTransform.anchorMax = Vector2.one; back.rectTransform.offsetMin = back.rectTransform.offsetMax = Vector2.zero;

            // the picture (theirs, else their character), in the frame's rounded window
            var window = Ui.Box(top, "Window", Color.white); At(window.rectTransform, 211, 209, 330, 396);
            window.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            face = Menus.Face((int)c.Num("ch"));
            photo = Ui.Picture(window.transform, "Photo", face); photo.rectTransform.anchorMin = Vector2.zero; photo.rectTransform.anchorMax = Vector2.one;
            photo.rectTransform.offsetMin = photo.rectTransform.offsetMax = Vector2.zero;
            Cover(photo, face);
            string url = c.Str("photo");
            if (!string.IsNullOrEmpty(url)) Photo.Into(photo, url);

            Words(top, "Level " + Math.Max(1, (int)c.Num("level")), 28, Ink, 295, 580, 162, 58, TextAnchor.MiddleCenter);
            string nm = c.Str("name");
            bool arabicName = false; foreach (char ch in nm) if (ch >= '\u0600' && ch <= '\u06FF') { arabicName = true; break; }
            var name = Words(top, nm, 96, Gold, 96, 650, 560, 120, TextAnchor.MiddleCenter, arabicName ? Ui.Bold : Lora);   // a name in Arabic stays in Arabic letters
            name.gameObject.AddComponent<Shadow>().effectColor = new Color(0.16f, 0.02f, 0.04f, 1); name.GetComponent<Shadow>().effectDistance = new Vector2(0, -4);

            // their title, as a pill in its own colours
            var t = Titles.Get(c.Str("title"));
            if (t != null)
            {
                var probe = Words(top, t.en, 28, t.fg, 0, 0, 10, 10, TextAnchor.MiddleCenter, Ui.LatinBold);
                float tw = Mathf.Min(520, probe.preferredWidth + 64);
                UnityEngine.Object.Destroy(probe.gameObject);
                var edge = Ui.Box(top, "Title", t.border); At(edge.rectTransform, 376 - tw / 2, 782, tw, 66);
                var fill = Ui.Box(edge.transform, "Fill", Color.Lerp(t.bg0, t.bg1, 0.5f));
                fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one;
                fill.rectTransform.offsetMin = new Vector2(3, 3); fill.rectTransform.offsetMax = new Vector2(-3, -3);
                var tl = Words(edge.transform, t.en, 28, t.fg, 0, 0, tw, 66, TextAnchor.MiddleCenter);
                tl.rectTransform.anchorMin = Vector2.zero; tl.rectTransform.anchorMax = Vector2.one; tl.rectTransform.offsetMin = tl.rectTransform.offsetMax = Vector2.zero;
            }

            // the win rate: a gold arc round the ring, and the number
            int rate = Mathf.Clamp((int)c.Num("winRate"), 0, 100);
            ring = Ring(260, 22);
            var arc = new GameObject("Arc", typeof(RectTransform)).AddComponent<Image>();
            arc.transform.SetParent(top, false);
            arc.sprite = Sprite.Create(ring, new Rect(0, 0, ring.width, ring.height), new Vector2(0.5f, 0.5f));
            arc.type = Image.Type.Filled; arc.fillMethod = Image.FillMethod.Radial360; arc.fillOrigin = (int)Image.Origin360.Top; arc.fillClockwise = true;
            arc.fillAmount = rate / 100f; arc.color = Gold; arc.raycastTarget = false;
            At(arc.rectTransform, 740, 80, 260, 260);
            Words(top, rate + "%", 88, GoldHi, 762, 140, 216, 96, TextAnchor.MiddleCenter);

            // the four numbers (their labels are in the design)
            var since = DateTimeOffset.FromUnixTimeMilliseconds((long)c.Num("since")).ToLocalTime();
            Words(top, ((int)c.Num("games")).ToString("N0", CultureInfo.InvariantCulture), 46, Ivory, 1061, 164, 160, 58, TextAnchor.MiddleLeft);
            Words(top, ((int)c.Num("wins")).ToString("N0", CultureInfo.InvariantCulture), 46, Win, 1261, 164, 160, 58, TextAnchor.MiddleLeft);
            Words(top, Loc.Short((long)c.Num("bestWin")), 46, Ivory, 1461, 164, 160, 58, TextAnchor.MiddleLeft);
            Words(top, since.ToString("MMM yyyy", CultureInfo.InvariantCulture), 36, Ivory, 1661, 166, 160, 54, TextAnchor.MiddleLeft);

            // their games, the most played first
            var pg = c.Obj("perGame");
            var played = new List<(string g, Dictionary<string, object> r)>();
            foreach (var g in Games) { var r = pg?.Obj(g); if (r != null && r.Num("games") > 0) played.Add((g, r)); }
            played.Sort((a, b) => b.r.Num("games").CompareTo(a.r.Num("games")));
            if (played.Count == 0) Words(top, "No online games yet: be my first opponent", 30, new Color(1, 1, 1, 0.6f), 760, 470, 1060, 60, TextAnchor.MiddleLeft);
            for (int i = 0; i < played.Count && i < 5; i++)
            {
                var (g, r) = played[i];
                float y = 448 + 68 * i;
                var ic = Ui.Picture(top, "Icon", Menus.Icon(Icons[g])); ic.color = Gold; At(ic.rectTransform, 750, y + 10, 48, 48);
                Words(top, Names[g], 32, Ivory, 820, y + 10, 508, 48, TextAnchor.MiddleLeft);
                Words(top, ((int)r.Num("rating")).ToString(CultureInfo.InvariantCulture), 34, Gold, 1350, y + 8, 140, 51, TextAnchor.MiddleCenter);
                Words(top, (int)r.Num("wins") + " / " + (int)r.Num("games"), 28, new Color(Ivory.r, Ivory.g, Ivory.b, 0.8f), 1512, y + 13, 170, 42, TextAnchor.MiddleCenter);
                int run = (int)r.Num("streak");
                if (run >= 2)
                {
                    var fl = Ui.Picture(top, "Flame", Menus.Icon("t_flame")); fl.color = Streak; At(fl.rectTransform, 1716, y + 16, 34, 34);
                    Words(top, "×" + run, 28, Streak, 1752, y + 13, 70, 42, TextAnchor.MiddleLeft);
                }
                var line = Ui.Box(top, "Line", new Color(Gold.r, Gold.g, Gold.b, 0.15f), false); At(line.rectTransform, 740, y + 67, 1084, 1);
            }

            // the invite code in the gold box
            string code = App.I.menus != null ? App.I.menus.MyCode : "";
            Words(top, code.ToUpperInvariant(), 44, Code, 1531, 906, 265, 72, TextAnchor.MiddleCenter);
        }
        catch (Exception e) { Debug.LogWarning("[card] " + e.Message); }

        // their own picture: a moment to come in (it may already be here)
        float until = Time.realtimeSinceStartup + 3f;
        while (photo != null && !string.IsNullOrEmpty(c.Str("photo")) && photo.texture == face && Time.realtimeSinceStartup < until) yield return null;
        if (photo != null && photo.texture != face && photo.texture is Texture2D pt) Cover(photo, pt);
        yield return null;
        Canvas.ForceUpdateCanvases();
        yield return new WaitForEndOfFrame();

        string path = null;
        try
        {
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            png = new Texture2D(W, H, TextureFormat.RGB24, false);
            png.ReadPixels(new Rect(0, 0, W, H), 0, 0); png.Apply();
            RenderTexture.active = prev;
            path = Path.Combine(Application.temporaryCachePath, "board-battles-card.png");
            File.WriteAllBytes(path, png.EncodeToPNG());
        }
        catch (Exception e) { Debug.LogWarning("[card] " + e.Message); path = null; }
        finally
        {
            cam.targetTexture = null; rt.Release();
            UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(root);
            if (bg != null) UnityEngine.Object.Destroy(bg);
            if (ring != null) UnityEngine.Object.Destroy(ring);
            if (png != null) UnityEngine.Object.Destroy(png);
            busy = false;
        }
        string myCode = App.I.menus != null ? App.I.menus.MyCode : "";
        Growth.Share("Can you beat me on Board Battles? Join with my code " + myCode.ToUpperInvariant() + " and we both get 50K coins: " + Growth.InviteLink(myCode), path);
        Debug.Log("[card] shared " + (path ?? "(text only)"));
    }

    /// The design's box (pixels from the top left) for a piece of the card.
    static void At(RectTransform r, float x, float y, float w, float h)
    {
        r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
        r.sizeDelta = new Vector2(w, h); r.anchoredPosition = new Vector2(x, -y);
    }

    static Text Words(Transform parent, string s, int size, Color color, float x, float y, float w, float h, TextAnchor align, Font font = null)
    {
        var t = Ui.Label(parent, "", size, color, align, font ?? Ui.LatinBold);
        t.Set(s ?? "");
        At(t.rectTransform, x, y, w, h);
        return t;
    }

    /// Fill the frame without stretching (the middle of the picture).
    static void Cover(RawImage img, Texture tex)
    {
        if (img == null || tex == null) return;
        float frame = 330f / 396f, pic = (float)tex.width / Mathf.Max(1, tex.height);
        if (pic > frame) { float w = frame / pic; img.uvRect = new Rect((1 - w) / 2, 0, w, 1); }
        else { float h = pic / frame; img.uvRect = new Rect(0, (1 - h) / 2, 1, h); }
    }

    /// A white ring (soft edges), for the win-rate arc.
    static Texture2D Ring(int size, float thick)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        float c = (size - 1) / 2f, outer = size / 2f - 1, inner = outer - thick;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }
}
