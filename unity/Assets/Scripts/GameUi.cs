// The game's screens over the 3D café: choosing a way to play and a stake, searching for players,
// and at the table: scores, names over the players, the turn timer, your hand, and the round and match results.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class GameUi : MonoBehaviour
{
    /// The table stakes to choose from (the control room can change them: App.ApplyConfig).
    public static int[] Stakes = { 5000, 20000, 50000, 100000, 250000, 500000, 1000000 };
    static readonly string[] DominoModes = { "ffa2", "ffa3", "ffa4", "team" };
    static readonly Dictionary<string, string> ModeNames = new Dictionary<string, string>
    {
        ["ffa2"] = "فردي", ["ffa3"] = "٣ لاعبين", ["ffa4"] = "٤ لاعبين", ["team"] = "زوجي ٢ ضد ٢",
    };

    App app;
    Canvas canvas;
    RectTransform root;

    // picking a game: its ways to play, the stake, and quick match / with a friend / practice
    RectTransform picker, modeRow, friendPanel, diffRow; Text pickerTitle, stakeText, pickerNote; GameObject stakeRow;
    InputField codeInput;
    public string game = "domino", mode = "ffa2"; public int stakeIndex;
    // a room for friends, before the game starts
    RectTransform lobby, lobbySeats; Text lobbyCode, lobbyNote; GameObject startButton;
    string lobbyKey = "";

    // searching
    RectTransform queuePanel; Text queueText, queueSub; float botsAtLocal;

    // at the table
    RectTransform hud, handBar, endButtons, resultPanel, matchPanel;
    Text scoreText, roundText, turnText, resultTitle, resultSub, matchTitle, matchSub, payoutText;
    RawImage turnGlow; bool wasMyTurn; float turnPulseAt = -99;
    Image timerFill, turnChipBg; Text timerSecs; RectTransform turnChip, turnPill, roundPill; GameObject scoreBar;
    static Sprite ring, disc;
    /// A filled circle (the timer's dark face).
    public static Sprite Disc
    {
        get
        {
            if (disc != null) return disc;
            const int S = 96;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - S / 2f) * (x + 0.5f - S / 2f) + (y + 0.5f - S / 2f) * (y + 0.5f - S / 2f));
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(S / 2f - 0.5f - d + 0.5f) * 255));
                }
            t.SetPixels32(px); t.Apply();
            return disc = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
        }
    }
    int lastBeep = -1, timerFont = 20;
    public QuickChat chat;

    /// A chat bubble by the player who sent it: over their name, or above your timer for you.
    public void ShowEmote(TableView v, int seat, string k)
    {
        var tex = QuickChat.Emoji(k);
        if (tex == null) return;
        Vector2 at;
        if (RowOf(seat, out var rowAt)) at = rowAt;
        else if (seat == v.you) at = new Vector2(-root.rect.width / 2 + 104, -root.rect.height / 2 + 70);   // bottom left: clear of the turn timer and its hint
        else
        {
            int pos = System.Array.IndexOf(app.dominoTable.posToSeat, seat);
            if (OneOnOne(v) && !upright) at = new Vector2(((vsSeat[0] == seat) == Loc.En ? -1 : 1) * (VsW / 2 - 25), root.rect.height / 2 - 120);
            else if (pos <= 0 || !seatTagBg[pos].gameObject.activeSelf) at = new Vector2(0, root.rect.height / 2 - 110);
            else at = seatTagBg[pos].rectTransform.anchoredPosition + new Vector2(0, 40);
        }
        if (k.StartsWith("s_"))
        {
            // a sticker: the drawing itself, bigger, no bubble
            var st = Ui.Picture(root, "Sticker", tex).rectTransform;
            st.anchorMin = st.anchorMax = new Vector2(0.5f, 0.5f);
            st.sizeDelta = new Vector2(104, 104); st.anchoredPosition = at + new Vector2(0, 26);
            StartCoroutine(Pop(st));
            return;
        }
        bool words = QuickChat.Phrases.TryGetValue(k, out var ph);
        var bub = Ui.Box(root, "Bubble", new Color(1, 1, 1, 0.96f)).rectTransform;
        bub.anchorMin = bub.anchorMax = new Vector2(0.5f, 0.5f);
        bub.sizeDelta = new Vector2(words ? 160 : 56, 46); bub.anchoredPosition = at;
        var e = Ui.Picture(bub, "E", tex); e.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(36, 36), new Vector2(words ? 6 : 10, 0));
        if (words) Ui.Label(bub, Loc.En ? ph.en : ph.ar, 14, Ui.Ink, TextAnchor.MiddleCenter, Ui.Bold).rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(112, 40), new Vector2(-6, 0));
        StartCoroutine(Pop(bub));
    }

    System.Collections.IEnumerator Pop(RectTransform r)
    {
        var g = r.gameObject.AddComponent<CanvasGroup>(); g.blocksRaycasts = false;
        for (float t = 0; t < 2.8f; t += Time.deltaTime)
        {
            if (r == null) yield break;
            r.localScale = Vector3.one * (t < 0.2f ? Ui.Back(t / 0.2f) : 1);
            g.alpha = t > 2.3f ? 1 - (t - 2.3f) / 0.5f : 1;
            yield return null;
        }
        if (r != null) Destroy(r.gameObject);
    }
    RawImage viewIcon;
    /// The button shows the view you'd switch to.
    public void ShowViewIcon() { if (viewIcon != null) viewIcon.texture = Menus.Icon(Cafe.BoardView ? "scene" : "view"); }
    /// A thin circle, for the turn timer.
    static Sprite Ring
    {
        get
        {
            if (ring != null) return ring;
            const int S = 96; const float R = 44, W = 5.5f;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - S / 2f) * (x + 0.5f - S / 2f) + (y + 0.5f - S / 2f) * (y + 0.5f - S / 2f));
                    float a = Mathf.Clamp01(W / 2 - Mathf.Abs(d - (R - W / 2)) + 0.5f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            t.SetPixels32(px); t.Apply();
            return ring = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
        }
    }
    readonly Text[] seatTags = new Text[4];
    readonly Image[] seatTagBg = new Image[4];
    readonly RawImage[] seatCpu = new RawImage[4];
    // each player's title, under their name tag
    readonly RectTransform[] seatTitle = new RectTransform[4];
    readonly RawImage[] seatFace = new RawImage[4];
    RawImage soundButtonIcon;
    static void ShowSound(RawImage i) { if (i != null) i.texture = Menus.Icon(Sfx.SoundOn || Music.On || Music.CafeOn ? "sound" : "soundoff"); }
    /// The table's sound button follows changes made in Settings.
    public void RefreshSound() => ShowSound(soundButtonIcon);
    readonly string[] seatFaceKey = new string[4];
    readonly string[] seatTitleId = new string[4];
    readonly int[] seatTitleVer = new int[4];
    // the end of a match: play again with new people, the same people (rematch), or the tournament
    GameObject againButton, homeButton, rematchButton, shareButton; Text againText, rematchText;
    RectTransform rulesButton; Text rulesText;
    string rematchFor = ""; bool rematchGone; int rematchVotes, rematchNeed; bool rematchMine;
    string celebrated = "";
    Text endL, endR;
    GameObject rollButton, undoButton;
    // dominoes: draw from the boneyard's top or bottom (only while both ends are open; then the game draws for you)
    GameObject takeTop, takeBottom; string yardEndSeen = "";
    // under each side of the scores bar: what the player cards used to say (tiles left, the computer, a chess clock
    // and the pieces taken)
    readonly Image[] vsTag = new Image[2]; readonly Text[] vsTagText = new Text[2]; readonly RectTransform[] vsTagIcons = new RectTransform[2];
    readonly int[] vsSeat = { -1, -1 };
    readonly List<string>[] taken = { new List<string>(), new List<string>() }; int takenLead; string takenKeyUi = "";
    // your own order of your tiles (hold one and slide it along your hand)
    readonly List<int> handOrder = new List<int>();
    RawImage micIcon; Image micButton;

    void ToggleMic()
    {
        Sfx.Tap();
        var v = Voice.I; if (v == null) return;
        if (!v.Joined) StartCoroutine(JoinThenShow(v));
        else { v.SetMicMuted(!v.MicMuted); ShowMic(); app.Toast(Loc.T(v.MicMuted ? "الميك مقفول" : "الصوت شغال")); }
    }
    System.Collections.IEnumerator JoinThenShow(Voice v) { yield return v.Join(); ShowMic(); }
    public void ShowMic()
    {
        var v = Voice.I;
        bool on = v != null && v.Joined && !v.MicMuted;
        micIcon.texture = Menus.Icon(on ? "mic" : "micoff");
        micIcon.color = on ? Ui.Ink : Ui.GoldLight;
        if (micFace != null) micFace.color = on ? Ui.Gold : Ui.Navy; else micButton.color = on ? Ui.Gold : Ui.Navy;
    }
    string handKey = "";

    public void Build(App a)
    {
        app = a;
        canvas = Ui.MakeCanvas("Game", 20);
        canvas.gameObject.AddComponent<TallCanvas>();   // ludo is played upright
        root = Ui.Rect("Root", canvas.transform).Safe();
        stakeIndex = Mathf.Clamp(PlayerPrefs.GetInt("ahwa.stake", 0), 0, Stakes.Length - 1);
        BuildPicker(); BuildQueue(); BuildHud(); BuildLobby(); BuildIntro();
        picker.gameObject.SetActive(false); queuePanel.gameObject.SetActive(false); hud.gameObject.SetActive(false); lobby.gameObject.SetActive(false);
    }

    /* ---------- the players found: everyone's photo with VS between, for two seconds as the game starts ---------- */

    RectTransform intro; CanvasGroup introGroup; Text introTitle; string introFor;
    readonly RectTransform[] introAvatar = new RectTransform[4]; readonly RawImage[] introFace = new RawImage[4];
    readonly Text[] introName = new Text[4], introVs = new Text[3];

    void BuildIntro()
    {
        intro = Ui.Rect("Intro", root).Fill();
        introGroup = intro.gameObject.AddComponent<CanvasGroup>(); introGroup.blocksRaycasts = false; introGroup.interactable = false;
        var dim = Ui.Box(intro, "Dim", new Color(0, 0, 0, 0.62f), false); dim.rectTransform.Fill(-40); dim.raycastTarget = false;
        introTitle = Ui.Label(intro, "يلا نلعب!", 30, Ui.Gold, TextAnchor.MiddleCenter, Ui.Display);
        introTitle.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(500, 50), new Vector2(0, 108));
        introTitle.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
        for (int i = 0; i < 4; i++)
        {
            introFace[i] = Ui.Avatar(intro, "Player", 84, out introAvatar[i], out var ring);
            ring.rectTransform.Fill(-4);
            introName[i] = Ui.Label(intro, "", 16, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
            introName[i].gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            introName[i].resizeTextForBestFit = true; introName[i].resizeTextMinSize = 10; introName[i].resizeTextMaxSize = 16;
        }
        for (int i = 0; i < 3; i++)
        {
            var vs = Ui.Label(intro, "VS", 36, new Color(1f, 0.83f, 0.3f), TextAnchor.MiddleCenter, Ui.LatinBold);
            vs.fontStyle = FontStyle.BoldAndItalic;
            vs.gameObject.AddComponent<Outline>().effectColor = new Color(0.42f, 0.2f, 0f, 1f);
            vs.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
            introVs[i] = vs;
        }
        intro.gameObject.SetActive(false);
    }

    /// An online game (not practice, not watching) has just started: show who you're playing.
    void MaybeIntro(TableView v)
    {
        if (v.phase != "play" || v.id == introFor) return;
        introFor = v.id;
        if (app.Practicing || app.Watching || v.you < 0 || v.seats.Count < 2 || v.round > 1) return;
        for (int s = 0; s < v.seats.Count; s++) if (v.seats[s] == null) return;
        int n = Mathf.Min(4, v.seats.Count);
        bool en = Loc.En;
        float gap = n == 2 ? 230 : n == 3 ? 180 : 156;
        for (int k = 0; k < 4; k++)
        {
            bool on = k < n;
            introAvatar[k].gameObject.SetActive(on); introName[k].gameObject.SetActive(on);
            if (k < 3) introVs[k].gameObject.SetActive(k < n - 1);
            if (!on) continue;
            int seat = (v.you + k) % v.seats.Count;   // you first (where you start reading), then in turn order
            var st = v.seats[seat];
            float x = (k - (n - 1) / 2f) * gap * (en ? 1 : -1);
            float sz = n == 4 ? 68 : 84;   // (four in a row: a little smaller, room for the VS between)
            introAvatar[k].Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(sz, sz), new Vector2(x, 14));
            introName[k].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(gap - 20, 26), new Vector2(x, -46));
            introName[k].Set(NameOf(v, seat));
            introFace[k].texture = Menus.Face(st.ch); introFace[k].uvRect = new Rect(0, 0, 1, 1);
            Photo.Into(introFace[k], st.photo);
            if (k < n - 1) introVs[k].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(80, 50), new Vector2((k + 0.5f - (n - 1) / 2f) * gap * (en ? 1 : -1), 14));
        }
        introTitle.Set(Loc.T("يلا نلعب!") + "  ·  " + Loc.T(App.GameName(v.game)));
        StopCoroutine(nameof(PlayIntro)); StartCoroutine(nameof(PlayIntro));
    }

    System.Collections.IEnumerator PlayIntro()
    {
        intro.gameObject.SetActive(true); intro.SetAsLastSibling();
        Sfx.Chime();
        for (float t = 0; t < 0.25f; t += Time.unscaledDeltaTime) { introGroup.alpha = t / 0.25f; intro.localScale = Vector3.one * (0.92f + 0.08f * t / 0.25f); yield return null; }
        introGroup.alpha = 1; intro.localScale = Vector3.one;
        yield return new WaitForSecondsRealtime(1.8f);
        for (float t = 0; t < 0.4f; t += Time.unscaledDeltaTime) { introGroup.alpha = 1 - t / 0.4f; yield return null; }
        intro.gameObject.SetActive(false);
    }

    /* ---------- choosing the game ---------- */

    /// The ways to play each game (the server's modes) and their names.
    public static readonly Dictionary<string, (string mode, string name)[]> GameModes = new Dictionary<string, (string, string)[]>
    {
        ["domino"] = new[] { ("ffa2", "فردي"), ("ffa3", "٣ لاعبين"), ("ffa4", "٤ لاعبين"), ("team", "زوجي ٢ ضد ٢") },
        ["tawla"] = new[] { ("tawla", "عادة"), ("mahbousa", "محبوسة"), ("tawla31", "٣١"), ("gulbahar", "جلبهار") },
        ["chess"] = new[] { ("chess1", "دقيقة"), ("chess3", "٣ دقايق"), ("chess", "٥ دقايق"), ("chess10", "١٠ دقايق") },
        ["estimation"] = new[] { ("estimation", "٤ لاعبين") },
        ["ludo"] = new[] { ("ludo2", "٢ لاعبين"), ("ludo3", "٣ لاعبين"), ("ludo4", "٤ لاعبين"), ("ludoq2", "سريع ٢"), ("ludoq4", "سريع ٤"), ("ludom2", "ماستر ٢"), ("ludom4", "ماستر ٤") },
    };
    public static int Players(string mode) =>
        mode == "ffa3" || mode == "ludo3" ? 3 : mode == "estimation" || mode == "ffa4" || mode == "team" || mode.EndsWith("4") ? 4 : 2;

    // the picker's parts that move when a game has two rows of modes (ludo)
    RectTransform modeTrack, stakeRect, pickerHead; RawImage pickerIcon; Button stakeMinus, stakePlus;
    static readonly Color Primary = new Color32(0xc8, 0x26, 0x48, 0xff);

    /// A dialog's heading: an icon and a title, centred together.
    static RectTransform Heading(Transform parent, string icon, string title, int size, out Text text, out RawImage pic)
    {
        var head = Ui.Rect("Head", parent).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(320, 36), new Vector2(0, -9));
        text = Ui.Label(head, title, size, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
        text.rectTransform.Fill();
        text.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.6f);
        pic = Ui.Picture(head, "Icon", Menus.Icon(icon)); pic.color = Ui.Gold;
        pic.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26, 26), Vector2.zero);
        var bs = head.gameObject.AddComponent<Beside>(); bs.text = text; bs.icon = pic.rectTransform; bs.gap = 9;
        return head;
    }

    /// A dark inset track (behind a row of choices, or the stake).
    static Image Track(Transform parent, string name)
    {
        var t = Ui.Box(parent, name, new Color(0, 0, 0, 0.32f));
        Ui.Ring(t.transform, new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.18f));
        return t;
    }

    /// One choice in a track: gold when chosen (RefreshPicker), clear otherwise.
    static Button Segment(Transform parent, string label, int size, Action onClick)
    {
        var b = Ui.Button(parent, label, Color.clear, Ui.GoldLight, size, onClick);
        return b;
    }

    void BuildPicker()
    {
        // in the middle of the screen, clear of the buttons down the left and the games down the right
        var card = Ui.Card(root, "Picker");
        picker = card.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(400, 344), new Vector2(-40, -14));
        pickerHead = Heading(picker, "g_cards", "", 23, out pickerTitle, out pickerIcon);
        var x = Ui.Button(picker, "", new Color(1, 1, 1, 0.08f), Color.white, 10, () => { app.Unpick(); });
        ((RectTransform)x.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(32, 32), new Vector2(-9, -9));
        Ui.Picture(x.transform, "X", Menus.Icon("close")).rectTransform.Fill(8);
        Ui.Divider(picker, 330, -50);
        // the ways to play this game: a segmented track
        modeTrack = Track(picker, "ModeTrack").rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(376, 44), new Vector2(0, -58));
        modeRow = Ui.Rect("Modes", modeTrack).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(368, 36), new Vector2(0, -4));
        // the stake: (−) coin value (+)
        var sr = Track(picker, "Stake");
        stakeRect = sr.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 44), new Vector2(0, -110));
        stakeRow = sr.gameObject;
        stakeMinus = RoundButton(stakeRect, "−", 0, () => { Sfx.Tap(); stakeIndex = Mathf.Max(0, stakeIndex - 1); RefreshPicker(); });
        stakePlus = RoundButton(stakeRect, "+", 1, () => { Sfx.Tap(); stakeIndex = Mathf.Min(Stakes.Length - 1, stakeIndex + 1); RefreshPicker(); });
        var sv = Ui.Rect("Value", stakeRect).Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(190, 40), Vector2.zero);
        stakeText = Ui.Label(sv, "", 19, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
        stakeText.rectTransform.Fill();
        var coin = Ui.Picture(sv, "Coin", Menus.Icon("coin")); coin.color = Ui.Gold;
        coin.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(22, 22), Vector2.zero);
        var cb = sv.gameObject.AddComponent<Beside>(); cb.text = stakeText; cb.icon = coin.rectTransform;
        // how well the computer plays in practice
        diffRow = Ui.Rect("Level", picker).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(376, 32), new Vector2(0, -164));
        bool en = Loc.En;
        var dl = Ui.Label(diffRow, "مستوى الكمبيوتر", 12, new Color(1, 1, 1, 0.7f), en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Ui.Bold);
        dl.rectTransform.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(en ? 0 : 1, 0.5f), new Vector2(140, 28), new Vector2(en ? 22 : -22, 0));
        var dlIcon = Ui.Picture(diffRow, "Cpu", Menus.Icon("cpu")); dlIcon.color = new Color(1, 1, 1, 0.55f);
        dlIcon.rectTransform.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(16, 16), new Vector2(en ? 10 : -10, 0));
        Track(diffRow, "LevelTrack").rectTransform.Place(new Vector2(en ? 1 : 0, 0.5f), new Vector2(en ? 1 : 0, 0.5f), new Vector2(222, 32), Vector2.zero);
        string[] levels = { "سهل", "عادي", "صعب" };
        for (int i = 0; i < 3; i++)
        {
            int lv = i;
            var lb = Segment(diffRow, levels[i], 13, () => { Sfx.Tap(); OfflineGame.Level = lv; RefreshPicker(); });
            int k = en ? i : 2 - i;
            ((RectTransform)lb.transform).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(70, 26), new Vector2((en ? 154 : 0) + 4 + k * 72, 0));
            lb.name = "Level " + i;
        }
        // three ways to play: online now (the big one), with a friend, or practice against the computer
        var q = Ui.Button(picker, "لعب سريع", Ui.Gold, Ui.Ink, 21, () => { Sfx.Tap(); app.Quick(mode, Stakes[stakeIndex]); });
        ((RectTransform)q.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(360, 50), new Vector2(0, 84));
        Ui.Shine(q.transform, 0.2f); Ui.Ring(q.transform, new Color(1, 0.97f, 0.85f, 0.6f));
        Ui.WithIcon(q, "globe", Ui.Ink, 24);
        var f = Ui.Button(picker, "العب مع صاحبك", Primary, Color.white, 16, () => { Sfx.Tap(); friendPanel.gameObject.SetActive(true); });
        ((RectTransform)f.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(176, 42), new Vector2(en ? -92 : 92, 34));
        Ui.Shine(f.transform, 0.1f);
        Ui.WithIcon(f, "friends", Color.white, 20);
        var p = Ui.Button(picker, "تدريب", Menus.GlassColor, Ui.GoldLight, 16, () => { Sfx.Tap(); app.Practice(mode); });
        ((RectTransform)p.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(176, 42), new Vector2(en ? 92 : -92, 34));
        Ui.Glass(p.transform, 0.45f);
        Ui.WithIcon(p, "cpu", Ui.Gold, 20);
        pickerNote = Ui.Label(picker, "", 11, new Color(1, 1, 1, 0.6f));
        pickerNote.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(380, 20), new Vector2(0, 9));

        // with a friend: make a room (and send them its code), or type the code they sent you
        var fp = Ui.Card(picker, "Friend");
        friendPanel = fp.rectTransform; friendPanel.Fill();
        Heading(friendPanel, "friends", "العب مع صاحبك", 22, out _, out _);
        Ui.Divider(friendPanel, 330, -50);
        var mk = Ui.Button(friendPanel, "اعمل غرفة وابعت الكود", Ui.Gold, Ui.Ink, 17, () => { Sfx.Tap(); friendPanel.gameObject.SetActive(false); app.CreateRoom(mode, stakeIndex < 0 ? 0 : Stakes[stakeIndex]); });
        ((RectTransform)mk.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(340, 46), new Vector2(0, -64));
        Ui.Shine(mk.transform, 0.2f);
        Ui.WithIcon(mk, "share", Ui.Ink, 22);
        var free = Ui.Button(friendPanel, "غرفة ودية (من غير رهان)", Primary, Color.white, 15, () => { Sfx.Tap(); friendPanel.gameObject.SetActive(false); app.CreateRoom(mode, 0); });
        ((RectTransform)free.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(340, 40), new Vector2(0, -122));
        Ui.Shine(free.transform, 0.1f);
        Ui.WithIcon(free, "glass", Color.white, 20);
        // "or": a line each side of the words
        var or = Ui.Label(friendPanel, "أو ادخل بكود صاحبك", 13, Ui.GoldLight);
        or.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(200, 22), new Vector2(0, -178));
        Ui.Divider(friendPanel, 80, -189).rectTransform.anchoredPosition = new Vector2(-140, -189);
        Ui.Divider(friendPanel, 80, -189).rectTransform.anchoredPosition = new Vector2(140, -189);
        codeInput = CodeField(friendPanel);
        ((RectTransform)codeInput.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(206, 44), new Vector2(en ? -67 : 67, -208));
        var join = Ui.Button(friendPanel, "ادخل", Ui.Gold, Ui.Ink, 17, () => { Sfx.Tap(); var c = codeInput.text.Trim(); if (c.Length >= 4) { friendPanel.gameObject.SetActive(false); app.JoinRoom(c); } });
        ((RectTransform)join.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(124, 44), new Vector2(en ? 108 : -108, -208));
        Ui.Shine(join.transform, 0.2f);
        var back = Ui.Button(friendPanel, "رجوع", Menus.GlassColor, Ui.GoldLight, 15, () => { Sfx.Tap(); friendPanel.gameObject.SetActive(false); });
        ((RectTransform)back.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(130, 38), new Vector2(0, 14));
        Ui.Glass(back.transform, 0.45f);
        friendPanel.gameObject.SetActive(false);
    }

    /// The stake's round − and + (side 0: the start of the row as you read, 1: its end).
    Button RoundButton(RectTransform row, string label, int side, Action onClick)
    {
        var b = Ui.Button(row, label, Ui.Gold, Ui.Ink, 22, onClick);
        var img = b.GetComponent<Image>(); img.sprite = Disc; img.type = Image.Type.Simple;
        b.name = side == 0 ? "Minus" : "Plus";
        return b;
    }
    /// Puts the stake's − at the start of its row and + at the end (as you read).
    void PlaceStakeButtons()
    {
        bool en = Loc.En;
        ((RectTransform)stakeMinus.transform).Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(34, 34), new Vector2(en ? 23 : -23, 0));
        ((RectTransform)stakePlus.transform).Place(new Vector2(en ? 1 : 0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(34, 34), new Vector2(en ? -23 : 23, 0));
    }

    static InputField CodeField(Transform parent)
    {
        var bg = Ui.Box(parent, "Code", new Color32(0xfb, 0xf3, 0xe0, 0xff));
        bg.raycastTarget = true;
        Ui.Ring(bg.transform, new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.9f));
        var text = Ui.Label(bg.transform, "", 22, Ui.Ink, TextAnchor.MiddleCenter, Ui.Bold);
        text.rectTransform.Fill(6); text.raycastTarget = false; text.supportRichText = false;
        var hint = Ui.Label(bg.transform, "الكود", 16, new Color(0, 0, 0, 0.35f), TextAnchor.MiddleCenter, Ui.Body);
        hint.rectTransform.Fill(6);
        var f = bg.gameObject.AddComponent<InputField>();
        f.textComponent = text; f.placeholder = hint; f.characterLimit = 8;
        f.contentType = InputField.ContentType.Alphanumeric;
        f.onValueChanged.AddListener(v => { var low = v.ToLowerInvariant(); if (low != v) f.text = low; });
        return f;
    }

    public void ShowPicker(string g, string gameName)
    {
        game = g;
        if (!picker.gameObject.activeSelf) pickerIn = -0.35f;   // (a beat after the view starts to move)
        pickerOpen = true; picker.gameObject.SetActive(true);
        friendPanel.gameObject.SetActive(false);
        pickerTitle.Set(gameName);
        pickerIcon.texture = App.GameIconOf(g);
        var modes = GameModes[g];
        mode = PlayerPrefs.GetString("mode." + g, modes[0].mode);
        if (Array.FindIndex(modes, m => m.mode == mode) < 0) mode = modes[0].mode;
        for (int i = modeRow.childCount - 1; i >= 0; i--) Destroy(modeRow.GetChild(i).gameObject);
        // up to four in a row; a second row when there are more (ludo's classic, quick and master)
        const int PerRow = 4;
        int rows = (modes.Length + PerRow - 1) / PerRow;
        float extra = (rows - 1) * 38;
        picker.sizeDelta = new Vector2(400, 344 + extra);
        // on the right, under your card; the game's table fills the left (smaller only on a phone's short screen)
        float k_ = Mathf.Min(1f, (root.rect.height - 92) / (344 + extra));
        picker.localScale = Vector3.one * k_;
        picker.anchoredPosition = new Vector2(root.rect.width / 2 - 200 * k_ - 14, -root.rect.height / 2 + (344 + extra) * k_ / 2 + Mathf.Max(6, (root.rect.height - 92 - (344 + extra) * k_) / 2));
        pickerAt = picker.anchoredPosition; pickerSize = k_; MovePicker();
        modeTrack.sizeDelta = new Vector2(376, 44 + extra);
        modeRow.sizeDelta = new Vector2(368, 36 + extra);
        stakeRect.anchoredPosition = new Vector2(0, -110 - extra);
        diffRow.anchoredPosition = new Vector2(0, -164 - extra);
        PlaceStakeButtons();
        for (int i = 0; i < modes.Length; i++)
        {
            var m = modes[i].mode;
            int row = i / PerRow, inRow = Mathf.Min(PerRow, modes.Length - row * PerRow), col = i % PerRow;
            float w = (368f - (inRow - 1) * 4) / inRow;
            int k = Loc.En ? col : inRow - 1 - col;
            var b = Segment(modeRow, modes[i].name, 14, () => { Sfx.Tap(); mode = m; PlayerPrefs.SetString("mode." + game, m); RefreshPicker(); });
            ((RectTransform)b.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(w, 36), new Vector2(k * (w + 4), -row * 38));
            b.name = "Mode " + m;
        }
        pickerNote.Set(Loc.T("الرهان: كل لاعب يدفع، والفايز ياخد") + "  ·  " + Loc.T("التدريب ببلاش"));
        RefreshPicker();
    }
    public void ShowFriendPanel() { if (picker.gameObject.activeSelf) friendPanel.gameObject.SetActive(true); }
    /// Closed: it slides off to the right as the view pulls back (at once when a game opens).
    public void HidePicker()
    {
        pickerOpen = false; friendPanel.gameObject.SetActive(false);
        if (app.view != null || pickerIn <= 0) picker.gameObject.SetActive(false);
        MovePicker();
    }
    public bool PickerOpen => picker != null && pickerOpen;
    bool pickerOpen; float pickerIn; CanvasGroup pickerGroup; Vector2 pickerAt; float pickerSize = 1;

    void MovePicker()
    {
        if (!picker.gameObject.activeSelf) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 1 / 30f);
        pickerIn = Mathf.MoveTowards(pickerIn, pickerOpen ? 1 : 0, dt / (pickerOpen ? 0.42f : 0.24f));
        if (!pickerOpen && (pickerIn <= 0 || app.view != null)) { picker.gameObject.SetActive(false); return; }
        if (pickerGroup == null) pickerGroup = picker.gameObject.AddComponent<CanvasGroup>();
        float k = Mathf.Clamp01(pickerIn), e = pickerOpen ? Ui.Ease(k) : k * k;
        pickerGroup.alpha = Mathf.Clamp01(k * 1.8f); pickerGroup.blocksRaycasts = pickerOpen; pickerGroup.interactable = true;
        picker.anchoredPosition = pickerAt + new Vector2(150 * (1 - e), 0);
        picker.localScale = Vector3.one * pickerSize * Mathf.Lerp(0.94f, 1, e);
    }

    void RefreshPicker()
    {
        PlayerPrefs.SetInt("ahwa.stake", stakeIndex);
        foreach (Transform t in modeRow) Choose(t, t.name == "Mode " + mode);
        stakeText.Set(Loc.T("رهان ") + Short(Stakes[stakeIndex]));
        stakeMinus.interactable = stakeIndex > 0;
        stakePlus.interactable = stakeIndex < Stakes.Length - 1;
        foreach (Transform t in diffRow)
            if (t.name.StartsWith("Level ")) Choose(t, t.name == "Level " + OfflineGame.Level);
    }

    /// A choice in a track: the chosen one gold (on a small shadow), the rest clear.
    static void Choose(Transform t, bool on)
    {
        t.GetComponent<Image>().color = on ? Ui.Gold : Color.clear;
        t.GetComponentInChildren<Text>().color = on ? Ui.Ink : Ui.GoldLight;
        var sh = t.GetComponent<Shadow>(); if (sh == null) sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.35f); sh.effectDistance = new Vector2(0, -2); sh.enabled = on;
    }

    /* ---------- a room for friends ---------- */

    RectTransform lobbyChip, lobbyShare, lobbyLeave;
    void BuildLobby()
    {
        var card = Ui.Card(root, "Lobby");
        card.color = new Color32(0x8e, 0x18, 0x32, 0xfa);   // the table's burgundy
        lobby = card.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(440, 340), new Vector2(0, -10));
        Heading(lobby, "friends", "غرفة صحابك", 21, out _, out _);
        Ui.Divider(lobby, 360, -49);
        // the room's code in a chip (tap it to copy), and share it beside
        var chip = Ui.Button(lobby, "", new Color(0, 0, 0, 0.35f), Color.white, 10, () => { Sfx.Tap(); GUIUtility.systemCopyBuffer = app.view?.code ?? ""; app.Toast(Loc.T("الكود اتنسخ")); });
        lobbyChip = (RectTransform)chip.transform;
        Ui.Ring(chip.transform, new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.55f));
        lobbyCode = Ui.Label(chip.transform, "", 25, Color.white, TextAnchor.MiddleCenter, Ui.Display);
        var tag = Ui.Box(chip.transform, "Copy", new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.18f)); tag.raycastTarget = false;
        tag.name = "Copy";
        var tt = Ui.Label(tag.transform, "انسخ", 12, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold); tt.rectTransform.Fill(2);
        var share = Ui.Button(lobby, "شارك", Primary, Color.white, 16, () => { Sfx.Tap(); Share(app.view); });
        lobbyShare = (RectTransform)share.transform;
        Ui.Shine(share.transform, 0.1f);
        Ui.WithIcon(share, "share", Color.white, 20);
        // house rule for dominoes: with drawing (the usual) or the block game (من غير سحب); the host picks
        var rules = Ui.Button(lobby, "", Ui.Navy, Ui.GoldLight, 12, () =>
        {
            var v = app.view; if (v == null || v.game != "domino" || v.Me == null || !v.Me.host) return;
            Sfx.Tap(); app.Send(new Dictionary<string, object> { ["t"] = "setup", ["block"] = !v.block });
        });
        Ui.Ring(rules.transform, new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.35f));
        rulesButton = ((RectTransform)rules.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(180, 26), new Vector2(0, -104));
        rulesText = rules.GetComponentInChildren<Text>();
        lobbySeats = Ui.Rect("Seats", lobby).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(400, 160), new Vector2(0, -138));
        lobbyNote = Ui.Label(lobby, "", 12, new Color(1, 1, 1, 0.65f));
        lobbyNote.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(410, 20), new Vector2(0, 62));
        var st = Ui.Button(lobby, "ابدأ اللعب", Ui.Gold, Ui.Ink, 19, () => { Sfx.Tap(); app.StartRoom(); });
        ((RectTransform)st.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(220, 44), new Vector2(65, 12));
        Ui.Shine(st.transform, 0.2f); Ui.Ring(st.transform, new Color(1, 0.97f, 0.85f, 0.6f));
        startButton = st.gameObject;
        var lv = Ui.Button(lobby, "خروج", Ui.Navy, Ui.GoldLight, 15, () => { Sfx.Tap(); app.Leave(); });
        lobbyLeave = ((RectTransform)lv.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(120, 44), new Vector2(-115, 12));
        Ui.Glass(lv.transform, 0.45f);
        LayoutLobbyTop();
        Loc.Changed += LayoutLobbyTop;
    }

    /// The code chip and "share" in reading order (the code first), the copy tag at the chip's end.
    void LayoutLobbyTop()
    {
        bool en = Loc.En;
        lobbyChip.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(250, 42), new Vector2(en ? -65 : 65, -56));
        lobbyShare.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(120, 42), new Vector2(en ? 130 : -130, -56));
        var tag = (RectTransform)lobbyChip.Find("Copy");
        tag.Place(new Vector2(en ? 1 : 0, 0.5f), new Vector2(en ? 1 : 0, 0.5f), new Vector2(58, 28), new Vector2(en ? -7 : 7, 0));
        var c = lobbyCode.rectTransform; c.anchorMin = Vector2.zero; c.anchorMax = Vector2.one;
        c.offsetMin = new Vector2(en ? 8 : 70, 0); c.offsetMax = new Vector2(en ? -70 : -8, 0);
    }

    void RenderLobby(TableView v)
    {
        bool host = v.Me != null && v.Me.host;
        bool full = true;
        var key = new System.Text.StringBuilder(v.id + "|" + Loc.En);
        for (int i = 0; i < v.seats.Count; i++) { var s = v.seats[i]; key.Append(s == null ? "-" : s.name + s.bot + s.ch); if (s == null) full = false; }
        key.Append("|" + v.you);
        lobbyCode.text = string.Join(" ", (v.code ?? "").ToUpperInvariant().ToCharArray());
        bool rules = v.game == "domino";
        rulesButton.gameObject.SetActive(rules);
        // the card fits its seats (and the rules row, for dominoes)
        float seatsTop = rules ? 138 : 106;
        lobbySeats.anchoredPosition = new Vector2(0, -seatsTop);
        lobby.sizeDelta = new Vector2(440, seatsTop + v.seats.Count * 38 - 4 + 10 + 88);
        lobbyLeave.anchoredPosition = new Vector2(host ? -115 : 0, 12);
        rulesText.Set(Loc.T(v.block ? "من غير سحب" : "بالسحب") + (host ? "  ⇄" : ""));
        startButton.SetActive(host);
        startButton.GetComponent<Button>().interactable = full;
        lobbyNote.Set(host ? (full ? Loc.T("كله جاهز، ابدأ") : v.TeamCount == 2 && v.seats.Count == 4 ? Loc.T("صاحبك اللي تدعيه بيقعد قصادك ويبقى شريكك") : Loc.T("ابعت الكود لصحابك، أو حط الكمبيوتر مكانهم")) : Loc.T("مستنيين صاحب الغرفة يبدأ"));
        if (key.ToString() == lobbyKey) return;
        lobbyKey = key.ToString();
        for (int i = lobbySeats.childCount - 1; i >= 0; i--) Destroy(lobbySeats.GetChild(i).gameObject);
        for (int i = 0; i < v.seats.Count; i++)
        {
            var s = v.seats[i]; int seat = i;
            var row = Ui.Box(lobbySeats, "Seat", new Color(1, 1, 1, s == null ? 0.035f : 0.07f));
            row.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(400, 34), new Vector2(0, -i * 38));
            Ui.Ring(row.transform, new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, s == null ? 0.1f : s.host ? 0.4f : 0.2f));
            string name = s == null ? Loc.T("مكان فاضي…") : NameOf(v, i) + (s.bot ? "  ·  " + Loc.T("كمبيوتر") : "") + (s.host ? "  ·  " + Loc.T("صاحب الغرفة") : "");
            // team games: which side each seat plays for (partners sit opposite), and your partner's seat
            bool teamGame = v.TeamCount == 2 && v.seats.Count == 4;
            if (teamGame)
            {
                int team = i % 2;
                row.color = team == 0 ? new Color(0.85f, 0.55f, 0.2f, 0.18f) : new Color(0.25f, 0.55f, 0.85f, 0.18f);
                bool partner = v.you >= 0 && i != v.you && i % 2 == v.you % 2;
                name = (team == 0 ? Loc.T("فريق ١") : Loc.T("فريق ٢")) + "  ·  " + name + (partner ? "  ·  " + Loc.T("شريكك") : "");
            }
            var lt = Ui.Label(row.transform, name, 14, s == null ? new Color(1, 1, 1, 0.45f) : Color.white, Loc.En ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Ui.Bold);
            lt.rectTransform.Fill(10);
            // their photo (or their character's face) at the start of the row; an empty seat shows a faint figure
            var slot = Ui.Picture(row.transform, "Slot", Disc.texture); slot.color = new Color(0, 0, 0, 0.35f);
            slot.rectTransform.Place(new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(28, 28), new Vector2(Loc.En ? 20 : -20, 0));
            var pic = Ui.Picture(slot.transform, "Face", s != null ? Menus.Face(s.ch) : (Texture)Menus.Icon("user"));
            pic.rectTransform.Fill(s != null ? 1 : 6);
            if (s != null) Photo.Into(pic, s.photo); else pic.color = new Color(1, 1, 1, 0.3f);
            if (s != null && s.host)
            {
                var crown = Ui.Picture(slot.transform, "Crown", Menus.Icon("t_crown")); crown.color = Ui.Gold;
                crown.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(14, 14), new Vector2(0, 1));
            }
            if (Loc.En) lt.rectTransform.offsetMin = new Vector2(42, lt.rectTransform.offsetMin.y); else lt.rectTransform.offsetMax = new Vector2(-42, lt.rectTransform.offsetMax.y);
            if (s == null && host)
            {
                var b = Ui.Button(row.transform, "+ كمبيوتر", Ui.Navy, Color.white, 12, () => { Sfx.Tap(); app.AddBot(seat); });
                Ui.NavyDress(b.GetComponent<Image>());
                ((RectTransform)b.transform).Place(new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(100, 26), new Vector2(Loc.En ? -4 : 4, 0));
                Ui.WithIcon(b, "cpu", Ui.Gold, 15);
            }
            // an empty seat: sit there (in a team game, to play with the partner you want)
            if (s == null && v.you >= 0 && teamGame)
            {
                var sb = Ui.Button(row.transform, "اقعد هنا", new Color32(0xc8, 0x26, 0x48, 0xff), Color.white, 12, () => { Sfx.Tap(); app.Send(new Dictionary<string, object> { ["t"] = "sit", ["seat"] = (double)seat }); });
                ((RectTransform)sb.transform).Place(new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(84, 26), new Vector2(Loc.En ? (host ? -108 : -4) : (host ? 108 : 4), 0));
            }
        }
    }

    /// Android's share sheet with an invitation and the code (elsewhere: copy it).
    void Share(TableView v)
    {
        if (v == null || string.IsNullOrEmpty(v.code)) return;
        string link = app.net != null ? app.net.HttpBase + "/join/" + v.code.ToUpperInvariant() : "";
        string text = (Loc.En ? "Play Board Battles with me! Tap to join my table: " : "تعالى العب معايا بورد باتلز! دوس هنا وادخل ترابيزتي: ") + link
            + (Loc.En ? "\nRoom code: " : "\nكود الغرفة: ") + v.code.ToUpperInvariant();
        GUIUtility.systemCopyBuffer = v.code;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var intent = new AndroidJavaObject("android.content.Intent"))
            using (var cls = new AndroidJavaClass("android.content.Intent"))
            {
                intent.Call<AndroidJavaObject>("setAction", cls.GetStatic<string>("ACTION_SEND"));
                intent.Call<AndroidJavaObject>("setType", "text/plain");
                intent.Call<AndroidJavaObject>("putExtra", cls.GetStatic<string>("EXTRA_TEXT"), text);
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var chooser = cls.CallStatic<AndroidJavaObject>("createChooser", intent, "Board Battles"))
                    activity.Call("startActivity", chooser);
            }
            return;
        }
        catch (Exception e) { Debug.LogWarning("[share] " + e.Message); }
#elif UNITY_IOS && !UNITY_EDITOR
        IOS.BBiOS_Share(text, ""); return;
#endif
        app.Toast(Loc.T("الكود اتنسخ"));
    }

    public static string Short(long n) => n >= 1000000 ? (n / 1000000f).ToString("0.#") + "M" : n >= 1000 ? (n / 1000f).ToString("0.#") + "K" : n.ToString();

    /* ---------- searching ---------- */

    void BuildQueue()
    {
        var card = Ui.Card(root, "Queue");
        queuePanel = card.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(350, 196), Vector2.zero);
        // a gold arc going round while we look
        queueSpin = Ui.Picture(queuePanel, "Spin", Arc()); queueSpin.color = Ui.Gold;
        queueSpin.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(40, 40), new Vector2(0, -34));
        var ring = Ui.Picture(queuePanel, "Track", Arc(1f)); ring.color = new Color(1, 1, 1, 0.1f);
        ring.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(40, 40), new Vector2(0, -34));
        queueText = Ui.Label(queuePanel, "بندوّر على لاعبين…", 20, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
        queueText.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(330, 30), new Vector2(0, -60));
        queueSub = Ui.Label(queuePanel, "", 15, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
        queueSub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(330, 24), new Vector2(0, -92));
        var c = Ui.Button(queuePanel, "إلغاء", Menus.GlassColor, Ui.GoldLight, 16, () => app.CancelQueue());
        ((RectTransform)c.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(140, 40), new Vector2(0, 16));
        Ui.Glass(c.transform, 0.45f);
    }

    RawImage queueSpin;
    /// A ring, or the part of it (from the top, clockwise) that "part" says, fading towards its tail.
    static Texture2D Arc(float part = 0.3f)
    {
        const int S = 96; const float R = 44, W = 5;
        var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = x + 0.5f - S / 2f, dy = y + 0.5f - S / 2f, d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(W / 2 - Mathf.Abs(d - (R - W / 2)) + 0.5f);
                float ang = Mathf.Repeat(Mathf.Atan2(dx, dy) / (2 * Mathf.PI), 1);   // 0 at the top, going clockwise
                if (part < 1) a *= ang <= part ? 1 - ang / part * 0.85f : 0;
                px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        t.SetPixels32(px); t.Apply();
        return t;
    }

    public void ShowQueue(Dictionary<string, object> q)
    {
        if (q == null) { queuePanel.gameObject.SetActive(false); return; }
        queuePanel.gameObject.SetActive(true);
        double botsAt = q.Num("botsAt"), now = q.Num("now");
        botsAtLocal = botsAt > 0 ? Time.time + (float)((botsAt - now) / 1000.0) : -1;
        queueSub.Set($"{(int)q.Num("count")} / {(int)q.Num("need")}");
    }

    /* ---------- at the table ---------- */

    /* ---------- the table's frame: burgundy panels with gold edges, like the café's best tables ---------- */
    // the two sides' bar (one against one, or two teams)
    RectTransform vsBar; readonly Text[] vsName = new Text[2], vsScore = new Text[2];
    readonly RawImage[] vsFace = new RawImage[2]; readonly RectTransform[] vsAvatar = new RectTransform[2]; readonly string[] vsFaceKey = new string[2];
    RawImage vsCrown;
    // each player's card: status (online, the computer) and what they hold
    readonly Text[] seatStatus = new Text[4], seatCount = new Text[4];
    readonly Image[] seatDot = new Image[4]; readonly RawImage[] seatCountIcon = new RawImage[4];
    readonly GameObject[] seatHalo = new GameObject[4];
    public const float RailTop = 10, RailStep = 63, RailSize = 58;
    const float TimerSize = 52;

    // the scores bar, like a fight card: [photo] name [score] VS [score] name [photo]
    const float VsW = 440, VsH = 46, PanelW = 132, PanelH = 34, BoxW = 62, BoxH = 36, Lean = 8;
    readonly Dictionary<string, Texture2D> vsShapes = new Dictionary<string, Texture2D>();
    RawImage vsGlow;
    bool vsEn; bool vsLaid;

    void BuildVs()
    {
        // in the middle at the top, between "leave" and the round's pill
        vsBar = Ui.Rect("Vs", hud).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(VsW, 60), new Vector2(0, -6));
        for (int k = 0; k < 2; k++)
        {
            var side = Ui.Picture(vsBar, k == 0 ? "Us" : "Them", null);
            vsSidePic[k] = side;
            var sh = side.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.55f); sh.effectDistance = new Vector2(0, -3);
            vsName[k] = Ui.Label(vsBar, "", 16, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
            FitText.OneLine(vsName[k]);   // a long name gets smaller, never runs under the photo
            vsName[k].gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.6f);
            var box = Ui.Picture(vsBar, "Score", null);
            vsBoxPic[k] = box;
            var bsh = box.gameObject.AddComponent<Shadow>(); bsh.effectColor = new Color(0, 0, 0, 0.5f); bsh.effectDistance = new Vector2(0, -2.5f);
            vsScore[k] = Ui.Label(box.transform, "0", 26, Color.white, TextAnchor.MiddleCenter, Ui.LatinBold);
            vsScore[k].rectTransform.Fill(); vsScore[k].gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.55f);
            vsFace[k] = Ui.Avatar(vsBar, "Avatar", 50, out vsAvatar[k], out var ring);
            ring.rectTransform.Fill(-3);
        }
        // VS: big gold letters with a warm glow behind them
        vsGlow = Ui.Picture(vsBar, "Glow", Ui.Glow()); vsGlow.color = new Color(1f, 0.7f, 0.2f, 0.45f);
        vsGlow.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(86, 64), Vector2.zero);
        var vs = Ui.Label(vsBar, "VS", 30, new Color(1f, 0.83f, 0.3f), TextAnchor.MiddleCenter, Ui.LatinBold);
        vs.fontStyle = FontStyle.BoldAndItalic;
        vs.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(70, 50), new Vector2(0, 1));
        vs.gameObject.AddComponent<Outline>().effectColor = new Color(0.42f, 0.2f, 0f, 1f);
        var vsh = vs.gameObject.AddComponent<Shadow>(); vsh.effectColor = new Color(0, 0, 0, 0.7f); vsh.effectDistance = new Vector2(0, -3f);
        for (int k = 0; k < 2; k++)
        {
            var tg = Ui.NavyPanel(vsBar, "Tag" + k);
            tg.raycastTarget = false;
            vsTag[k] = tg;
            vsTagText[k] = Ui.Label(tg.transform, "", 11, new Color(0.88f, 0.92f, 1f), TextAnchor.MiddleLeft, Ui.Bold);
            vsTagIcons[k] = Ui.Rect("Taken", tg.transform);
            tg.gameObject.SetActive(false);
            int kk = k;
            var tap = vsAvatar[k].gameObject.AddComponent<Button>();
            tap.onClick.AddListener(() => { if (vsSeat[kk] >= 0 && app.view != null && vsSeat[kk] != app.view.you) { Sfx.Tap(); app.menus.OpenCardSeat(vsSeat[kk]); } });
        }
        vsCrown = Ui.Picture(vsBar, "Crown", Menus.Icon("t_crown")); vsCrown.color = new Color(1f, 0.82f, 0.28f);
        vsCrown.rectTransform.sizeDelta = new Vector2(24, 24);
        vsBar.gameObject.SetActive(false);
    }
    readonly RawImage[] vsSidePic = new RawImage[2], vsBoxPic = new RawImage[2];

    /// The panels' shapes: you (k 0) blue, them red; on the left half the ends lean like "/", on the right like "\".
    Texture2D VsShape(int k, bool leftHalf, bool box)
    {
        string key = k + (leftHalf ? "L" : "R") + (box ? "b" : "p");
        if (vsShapes.TryGetValue(key, out var t)) return t;
        float lean = leftHalf ? Lean : -Lean;
        Color gold = new Color32(0xe0, 0xae, 0x48, 0xff);
        if (box)
            t = k == 0 ? Ui.BarShape(BoxW, BoxH, lean, lean, false, false, new Color32(0x4a, 0x93, 0xff, 0xff), new Color32(0x0a, 0x3e, 0xc4, 0xff), new Color32(0xa8, 0xcc, 0xff, 0xff), 1.1f)
                       : Ui.BarShape(BoxW, BoxH, lean, lean, false, false, new Color32(0xff, 0x55, 0x74, 0xff), new Color32(0xb0, 0x0e, 0x2c, 0xff), new Color32(0xff, 0xb8, 0xc6, 0xff), 1.1f);
        else
            t = k == 0 ? Ui.BarShape(PanelW, PanelH, leftHalf ? 0 : lean, leftHalf ? lean : 0, leftHalf, !leftHalf, new Color32(0x1a, 0x3c, 0x80, 0xff), new Color32(0x08, 0x15, 0x34, 0xff), gold, 1.3f)
                       : Ui.BarShape(PanelW, PanelH, leftHalf ? 0 : lean, leftHalf ? lean : 0, leftHalf, !leftHalf, new Color32(0x6a, 0x16, 0x2c, 0xff), new Color32(0x2c, 0x07, 0x12, 0xff), gold, 1.3f);
        return vsShapes[key] = t;
    }

    /// Lays the bar out: you where you start reading (left in English, right in Arabic).
    void LayVs()
    {
        bool en = Loc.En;
        if (vsLaid && vsEn == en) return;
        vsLaid = true; vsEn = en;
        for (int k = 0; k < 2; k++)
        {
            bool leftHalf = (k == 0) == en;
            float d = leftHalf ? -1 : 1;
            vsSidePic[k].texture = VsShape(k, leftHalf, false);
            vsSidePic[k].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(PanelW, PanelH), new Vector2(d * (VsW / 2 - 26 - PanelW / 2 + 6), 0));
            vsBoxPic[k].texture = VsShape(k, leftHalf, true);
            vsBoxPic[k].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(BoxW, BoxH), new Vector2(d * (36 + BoxW / 2), 0));
            vsAvatar[k].Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(50, 50), new Vector2(d * (VsW / 2 - 25), 0));
            // the name between the photo and the score
            float inner = 36 + BoxW, outer = VsW / 2 - 50;
            vsName[k].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(outer - inner - 8, 30), new Vector2(d * (inner + outer) / 2, 0));
        }
    }

    /// The two sides: k 0 is you (or your team), drawn where you start reading (left in English, right in Arabic).
    void ShowVs(TableView v, int[] faceSeat, string[] names, int[] scores)
    {
        LayVs();
        bool en = Loc.En;
        for (int k = 0; k < 2; k++)
        {
            vsName[k].Set(names[k]);
            vsScore[k].text = scores[k].ToString();
            int seat = faceSeat[k];
            vsSeat[k] = seat;
            var st = seat >= 0 && seat < v.seats.Count ? v.seats[seat] : null;
            string key = st == null ? "-" : st.ch + "|" + st.photo;
            if (key != vsFaceKey[k])
            {
                vsFaceKey[k] = key;
                vsFace[k].texture = st == null ? Menus.Icon("user") : Menus.Face(st.ch); vsFace[k].uvRect = new Rect(0, 0, 1, 1);
                if (st != null) Photo.Into(vsFace[k], st.photo);
            }
        }
        // a crown, tilted, on whoever leads
        int lead = scores[0] > scores[1] ? 0 : scores[1] > scores[0] ? 1 : -1;
        vsCrown.gameObject.SetActive(lead >= 0);
        if (lead >= 0)
        {
            float d = (lead == 0) == en ? -1 : 1;
            vsCrown.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26, 26), new Vector2(d * (VsW / 2 - 12), 26));
            vsCrown.rectTransform.localRotation = Quaternion.Euler(0, 0, -d * 18);
        }
    }

    /// Two sides get the VS bar; three or four players each on their own get a slot each with VS between them;
    /// held upright, one bar of everyone's points.
    void ShowScores(bool two, bool many)
    {
        if (!upright)
        {
            // everyone is in the panel down the left
            vsBar.gameObject.SetActive(false); ffaBar.gameObject.SetActive(false); scoreBar.SetActive(false);
            panel.gameObject.SetActive(two || many);
            return;
        }
        panel.gameObject.SetActive(false);
        two &= !upright; many &= !upright;
        if (vsBar.gameObject.activeSelf != two) vsBar.gameObject.SetActive(two);
        if (ffaBar.gameObject.activeSelf != many) ffaBar.gameObject.SetActive(many);
        bool text = !two && !many;
        if (scoreBar.activeSelf != text) scoreBar.SetActive(text);
    }

    // three or four players: [photo name score] VS [photo name score] VS …
    const float FfaW = 540, SlotH = 48;
    RectTransform ffaBar; RawImage ffaCrown;
    readonly Image[] ffaSlot = new Image[4]; readonly Text[] ffaName = new Text[4], ffaScore = new Text[4];
    readonly RawImage[] ffaFace = new RawImage[4]; readonly RectTransform[] ffaAvatar = new RectTransform[4];
    readonly Text[] ffaVs = new Text[3]; readonly string[] ffaFaceKey = new string[4];

    void BuildFfa()
    {
        // all the room between "leave" and the round's pill
        ffaBar = Ui.Rect("Players", hud).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(FfaW, 60), new Vector2(-39, -6));
        for (int i = 0; i < 4; i++)
        {
            ffaSlot[i] = Ui.NavyPanel(ffaBar, "Player");
            ffaName[i] = Ui.Label(ffaSlot[i].transform, "", 13, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
            FitText.OneLine(ffaName[i]);
            ffaScore[i] = Ui.Label(ffaSlot[i].transform, "0", 20, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.LatinBold);
            ffaScore[i].gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.6f);
            ffaFace[i] = Ui.Avatar(ffaBar, "Avatar", 42, out ffaAvatar[i], out _);
        }
        for (int i = 0; i < 3; i++)
        {
            var vs = Ui.Label(ffaBar, "VS", 17, new Color(1f, 0.83f, 0.3f), TextAnchor.MiddleCenter, Ui.LatinBold);
            vs.fontStyle = FontStyle.BoldAndItalic;
            vs.gameObject.AddComponent<Outline>().effectColor = new Color(0.42f, 0.2f, 0f, 1f);
            vs.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.7f);
            ffaVs[i] = vs;
        }
        ffaCrown = Ui.Picture(ffaBar, "Crown", Menus.Icon("t_crown")); ffaCrown.color = new Color(1f, 0.82f, 0.28f);
        ffaBar.gameObject.SetActive(false);
    }

    /// Each player in a slot, you first (where you start reading), the others in turn order after you; a crown on
    /// whoever leads.
    void ShowFfa(TableView v)
    {
        int n = Mathf.Min(4, v.seats.Count), me = v.you >= 0 ? v.you : 0;
        bool en = Loc.En;
        const float vsW = 30;
        float slotW = (FfaW - (n - 1) * vsW) / n;
        int best = -1, bestScore = int.MinValue; bool tie = false;
        for (int k = 0; k < 4; k++)
        {
            bool on = k < n;
            ffaSlot[k].gameObject.SetActive(on); ffaAvatar[k].gameObject.SetActive(on);
            if (k < 3) ffaVs[k].gameObject.SetActive(k < n - 1);
            if (!on) continue;
            int seat = (me + k) % v.seats.Count;
            int score = v.scores.Count > seat ? v.scores[seat] : 0;
            if (score > bestScore) { bestScore = score; best = k; tie = false; } else if (score == bestScore) tie = true;
            // the slot's place, counted from where you start reading
            float left = -FfaW / 2 + k * (slotW + vsW);
            float cx = en ? left + slotW / 2 : -(left + slotW / 2);
            ffaSlot[k].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(slotW, SlotH), new Vector2(cx, 0));
            ffaSlot[k].color = seat == v.you ? new Color32(0x2a, 0x56, 0xc0, 0xff) : Ui.Navy;   // you: a brighter blue
            // the photo at the slot's start, the name over the score beside it
            float ax = cx + (en ? -slotW / 2 + 25 : slotW / 2 - 25);   // (inside the slot, clear of the VS)
            ffaAvatar[k].Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(42, 42), new Vector2(ax, 0));
            var nr = ffaName[k].rectTransform; nr.anchorMin = new Vector2(0, 0.5f); nr.anchorMax = Vector2.one;
            nr.offsetMin = new Vector2(en ? 50 : 5, -1); nr.offsetMax = new Vector2(en ? -5 : -50, -3);
            var sr = ffaScore[k].rectTransform; sr.anchorMin = Vector2.zero; sr.anchorMax = new Vector2(1, 0.56f);
            sr.offsetMin = new Vector2(en ? 50 : 5, 2); sr.offsetMax = new Vector2(en ? -5 : -50, 0);
            ffaName[k].Set(NameOf(v, seat));
            ffaScore[k].text = score.ToString();
            var st = v.seats[seat];
            string key = st == null ? "-" : st.ch + "|" + st.photo;
            if (key != ffaFaceKey[k])
            {
                ffaFaceKey[k] = key;
                ffaFace[k].texture = st == null ? Menus.Icon("user") : Menus.Face(st.ch); ffaFace[k].uvRect = new Rect(0, 0, 1, 1);
                if (st != null) Photo.Into(ffaFace[k], st.photo);
            }
            if (k < n - 1)
            {
                float vx = left + slotW + vsW / 2;
                ffaVs[k].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(vsW + 8, 30), new Vector2(en ? vx : -vx, 0));
            }
        }
        // a crown on the one in the lead (none while it's level)
        bool crown = best >= 0 && !tie && bestScore > 0;
        ffaCrown.gameObject.SetActive(crown);
        if (crown) ffaCrown.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(20, 20), ffaAvatar[best].anchoredPosition + new Vector2(0, 25));
    }

    void BuildSeatCard(int p)
    {
        bool en = Loc.En;
        var bg = Ui.NavyPanel(hud, "Seat" + p);
        bg.rectTransform.Place(new Vector2(0, 0), new Vector2(0.5f, 0.5f), new Vector2(160, 56), Vector2.zero);
        seatTagBg[p] = bg;
        // whose turn: a bright gold glow round the card
        var halo = Ui.Rect("Halo", bg.transform).Fill(-3);
        var h1 = Ui.Ring(halo, new Color(1f, 0.86f, 0.36f, 1f)); h1.sprite = Ui.RingThick;
        var h2 = Ui.Ring(halo, new Color(1f, 0.8f, 0.3f, 0.4f)); h2.sprite = Ui.RingThick; h2.rectTransform.Fill(-4);
        seatHalo[p] = halo.gameObject; halo.gameObject.SetActive(false);
        seatFace[p] = Ui.Avatar(bg.transform, "Avatar", 40, out var av, out _);
        av.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40, 40), new Vector2(en ? 27 : -27, 0));
        seatTags[p] = Ui.Label(bg.transform, "", 14, Color.white, en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Ui.Bold);
        var nt = seatTags[p].rectTransform; nt.anchorMin = new Vector2(0, 0.5f); nt.anchorMax = Vector2.one;
        nt.offsetMin = new Vector2(en ? 53 : 7, -2); nt.offsetMax = new Vector2(en ? -7 : -53, -3);
        seatTags[p].resizeTextForBestFit = true; seatTags[p].resizeTextMinSize = 9; seatTags[p].resizeTextMaxSize = 14;
        // online (a green dot), or the computer playing
        seatDot[p] = Ui.Box(bg.transform, "Dot", Ui.OnlineGreen); seatDot[p].sprite = Disc; seatDot[p].raycastTarget = false;
        seatDot[p].rectTransform.Place(new Vector2(en ? 0 : 1, 0.27f), new Vector2(0.5f, 0.5f), new Vector2(7, 7), new Vector2(en ? 57 : -57, 0));
        seatStatus[p] = Ui.Label(bg.transform, "", 10, Ui.OnlineGreen, en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, Ui.Bold);
        seatStatus[p].rectTransform.Place(new Vector2(en ? 0 : 1, 0.27f), new Vector2(en ? 0 : 1, 0.5f), new Vector2(56, 16), new Vector2(en ? 63 : -63, 0));
        seatStatus[p].resizeTextForBestFit = true; seatStatus[p].resizeTextMinSize = 7; seatStatus[p].resizeTextMaxSize = 10;
        // what they hold (tiles, cards) or their clock
        seatCount[p] = Ui.Label(bg.transform, "", 15, Color.white, en ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, Ui.LatinBold);
        seatCount[p].rectTransform.Place(new Vector2(en ? 1 : 0, 0.27f), new Vector2(en ? 1 : 0, 0.5f), new Vector2(30, 18), new Vector2(en ? -7 : 7, 0));
        seatCountIcon[p] = Ui.Picture(bg.transform, "Holds", Menus.Icon("t_domino")); seatCountIcon[p].color = new Color(1, 1, 1, 0.85f);
        seatCountIcon[p].rectTransform.Place(new Vector2(en ? 1 : 0, 0.27f), new Vector2(0.5f, 0.5f), new Vector2(13, 13), new Vector2(en ? -44 : 44, 0));
        seatCpu[p] = Ui.Picture(bg.transform, "Cpu", Menus.Icon("cpu")); seatCpu[p].color = new Color(1, 1, 1, 0.75f);
        seatCpu[p].rectTransform.Place(new Vector2(en ? 0 : 1, 0.27f), new Vector2(0.5f, 0.5f), new Vector2(11, 11), new Vector2(en ? 57 : -57, 0));
        // tap a player: their card (stats, add friend, mute, report)
        int pos = p;
        bg.gameObject.AddComponent<Button>().onClick.AddListener(() => { int seat = app.dominoTable.posToSeat[pos]; if (seat >= 0) { Sfx.Tap(); app.menus.OpenCardSeat(seat); } });
        bg.gameObject.SetActive(false);
    }

    /// The round buttons down the right (mic, chat, sound, drinks, stickers) and the panels they open: blue
    /// squares with gold edges, one under another below the round's pill.
    void RestyleRail()
    {
        string[] names = { "الميك", "شات", "الصوت", "مشروب", "ملصقات" };
        foreach (RectTransform r in hud)
        {
            if (r.anchorMin != Vector2.one || r.anchorMax != Vector2.one) continue;
            var sz = r.sizeDelta; var pos = r.anchoredPosition;
            if (sz == new Vector2(46, 46) && Mathf.Abs(pos.x + 12) < 0.5f)
            {
                int i = Mathf.RoundToInt((-pos.y - 44) / 52f);
                r.sizeDelta = new Vector2(RailSize, RailSize); r.anchoredPosition = new Vector2(-10, -RailTop - i * RailStep);
                // (the stickers' button has its name already: only its picture stays)
                foreach (var old in r.GetComponentsInChildren<Text>(true)) if (old.text.Length > 0) Destroy(old.gameObject);
                var pic = r.GetComponentInChildren<RawImage>(true);
                var face = Ui.RoundFace(r, Ui.Navy, 44);
                face.SetAsFirstSibling();
                if (r.gameObject == micButton.gameObject) micFace = face.Find("Disc").GetComponent<RawImage>();
                if (pic != null) { pic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), i == 4 ? new Vector2(32, 32) : new Vector2(24, 24), new Vector2(0, -22)); if (pic.color != Color.white) pic.color = Ui.GoldLight; }
                if (i >= 0 && i < names.Length)
                {
                    var t = Ui.Label(r, names[i], 10, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
                    t.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(60, 13), new Vector2(0, -45));
                    t.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
                    FitText.OneLine(t);
                }
            }
            else if (Mathf.Abs(pos.x + 64) < 0.5f)
            {
                int i = Mathf.Max(0, Mathf.RoundToInt((-pos.y - 44) / 52f));
                r.anchoredPosition = new Vector2(-10 - RailSize - 10, -RailTop - i * RailStep);
                var img = r.GetComponent<Image>(); if (img != null) Ui.NavyDress(img, new Color32(0x78, 0x13, 0x29, 0xff));
            }
        }
    }
    RawImage micFace;

    void BuildHud()
    {
        hud = Ui.Rect("Hud", root).Fill();
        var leave = Ui.Button(hud, "خروج", Ui.Navy, Color.white, 16, () => { Sfx.Tap(); app.AskLeave(); });
        ((RectTransform)leave.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(80, 38), new Vector2(12, -10));
        Ui.NavyDress(leave.GetComponent<Image>());

        // three or four players: everyone's points in one blue bar with a gold edge, in the middle at the top
        // (two sides get the VS bar instead)
        var sb = Ui.NavyPanel(hud, "Scores");
        sb.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(420, 40), new Vector2(0, -10));
        scoreText = Ui.Label(sb.transform, "", 17, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
        scoreText.rectTransform.Fill(8);
        // four players' names shrink to fit the bar instead of spilling over "leave"
        scoreText.horizontalOverflow = HorizontalWrapMode.Wrap; scoreText.verticalOverflow = VerticalWrapMode.Truncate;
        scoreText.resizeTextForBestFit = true; scoreText.resizeTextMinSize = 10; scoreText.resizeTextMaxSize = 17;
        scoreBar = sb.gameObject;
        // two sides (one against one, or two teams): a fight card's bar instead
        BuildVs();
        BuildFfa();
        BuildPanel();
        // the round and the stake: a pill top right
        var rpill = Ui.NavyPanel(hud, "RoundPill");
        roundPill = rpill.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(104, 38), new Vector2(96, -10));
        rpill.color = Color.clear; foreach (var o in rpill.GetComponents<Shadow>()) Destroy(o);
        for (int i = roundPill.childCount - 1; i >= 0; i--) Destroy(roundPill.GetChild(i).gameObject);
        roundText = Ui.Label(roundPill, "", 13, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        roundText.rectTransform.Fill(8);
        roundText.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.8f);
        roundText.rectTransform.offsetMin = new Vector2(2, 0); roundText.rectTransform.offsetMax = new Vector2(-2, 0);

        for (int p = 0; p < 4; p++) BuildSeatCard(p);

        // whose turn and the time left: a round timer on the left edge, clear of the board and the tiles, a ring
        // that runs down around the seconds, and a gold label under it saying whose turn it is
        turnChip = Ui.Rect("Turn", hud).Place(new Vector2(0, 0), new Vector2(0.5f, 0.5f), new Vector2(TimerSize, TimerSize), new Vector2(12 + TimerSize / 2, 12 + TimerSize / 2));
        var halo = Ui.Picture(turnChip, "Halo", Ui.Glow()); halo.color = new Color(0, 0, 0, 0.55f); halo.rectTransform.Fill(-14);
        // your turn starting: a gold glow that flares behind the timer
        turnGlow = Ui.Picture(turnChip, "Glow", Ui.Glow()); turnGlow.color = new Color(1f, 0.8f, 0.3f, 0f); turnGlow.rectTransform.Fill(-30);
        var discGo = new GameObject("Disc", typeof(RectTransform), typeof(Image));
        discGo.transform.SetParent(turnChip, false);
        turnChipBg = discGo.GetComponent<Image>(); turnChipBg.sprite = Disc; turnChipBg.raycastTarget = false;
        turnChipBg.rectTransform.Fill();
        var rim = Ui.Picture(turnChip, "Rim", Ring.texture); rim.color = new Color(0.85f, 0.65f, 0.28f, 1f);
        rim.rectTransform.Fill(-1);
        var track = Ui.Picture(turnChip, "Track", Ring.texture); track.color = new Color(1, 1, 1, 0.1f);
        track.rectTransform.Fill(4);
        var ringGo = new GameObject("Ring", typeof(RectTransform), typeof(Image));
        ringGo.transform.SetParent(turnChip, false);
        timerFill = ringGo.GetComponent<Image>();
        timerFill.sprite = Ring; timerFill.type = Image.Type.Filled; timerFill.fillMethod = Image.FillMethod.Radial360;
        timerFill.fillOrigin = (int)Image.Origin360.Top; timerFill.fillClockwise = false; timerFill.raycastTarget = false;
        timerFill.rectTransform.Fill(4);
        timerSecs = Ui.Label(turnChip, "", 20, Color.white, TextAnchor.MiddleCenter, Ui.LatinBold);
        timerSecs.rectTransform.Fill();
        timerSecs.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.7f);
        var pill = Ui.Box(turnChip, "Pill", Ui.Gold); pill.sprite = Ui.Bevel; pill.raycastTarget = false;
        var psh = pill.gameObject.AddComponent<Shadow>(); psh.effectColor = new Color(0, 0, 0, 0.5f); psh.effectDistance = new Vector2(0, -3);
        turnPill = pill.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(0, 0.5f), new Vector2(150, 32), new Vector2(8, 0));
        Ui.Shine(pill.transform, 0.22f); Ui.Ring(pill.transform, new Color(1, 0.96f, 0.8f, 0.7f));
        turnText = Ui.Label(pill.transform, "", 15, Ui.Ink, TextAnchor.MiddleCenter, Ui.Bold);
        turnText.rectTransform.Fill(6);
        FitText.OneLine(turnText);   // "Hajj Mahmoud's turn": smaller letters, one line
        handBar = Ui.Rect("Hand", hud).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(560, 86), new Vector2((Cafe.PanelSide - Cafe.RailSide) / 2, 6));

        // voice chat: turn the mic on (then tap to mute and unmute)
        var mic = Ui.Button(hud, "", new Color(0.24f, 0.035f, 0.075f, 0.85f), Color.white, 10, ToggleMic);
        ((RectTransform)mic.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(46, 46), new Vector2(-12, -44));
        micIcon = Ui.Picture(mic.transform, "Mic", Menus.Icon("micoff")); micIcon.rectTransform.Fill(9); micIcon.color = Ui.GoldLight;
        micButton = mic.GetComponent<Image>();

        // sound: one tap mutes everything (music, café sounds, game sounds); another brings back what was on.
        // Voice chat is not affected. (The same switches as in Settings.)
        RawImage soundIcon = null;
        var snd = Ui.Button(hud, "", new Color(0.24f, 0.035f, 0.075f, 0.85f), Color.white, 10, () =>
        {
            bool anyOn = Sfx.SoundOn || Music.On || Music.CafeOn;
            if (anyOn)
            {
                PlayerPrefs.SetInt("mute.was", (Sfx.SoundOn ? 1 : 0) | (Music.On ? 2 : 0) | (Music.CafeOn ? 4 : 0));
                Sfx.SoundOn = false; Music.On = false; Music.CafeOn = false;
            }
            else
            {
                int was = PlayerPrefs.GetInt("mute.was", 7); if (was == 0) was = 7;
                Sfx.SoundOn = (was & 1) != 0; Music.On = (was & 2) != 0; Music.CafeOn = (was & 4) != 0;
                Sfx.Tap();
            }
            ShowSound(soundIcon);
            app.Toast(Loc.T(anyOn ? "الصوت مقفول" : "الصوت رجع"));
        });
        ((RectTransform)snd.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(46, 46), new Vector2(-12, -148));
        soundIcon = Ui.Picture(snd.transform, "Sound", Menus.Icon("sound")); soundIcon.rectTransform.Fill(10); soundIcon.color = Ui.GoldLight;
        soundButtonIcon = soundIcon;
        ShowSound(soundIcon);

        // quick chat: phrases and emojis
        chat = gameObject.AddComponent<QuickChat>();
        chat.Build(app, hud);
        // a drink from the waiter, paid with coins
        gameObject.AddComponent<DrinkMenu>().Build(app, hud);

        // the view: the whole scene, or just the board from above
        var vb = Ui.Button(hud, "", new Color(0.24f, 0.035f, 0.075f, 0.85f), Color.white, 10, () =>
        {
            Sfx.Tap();
            app.cafe.SetView(!Cafe.BoardView); app.dominoTable.ApplyView(); ShowViewIcon();
            app.Toast(Loc.T(Cafe.BoardView ? "عرض اللوح بس" : "عرض كامل"));
        });
        ((RectTransform)vb.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(46, 46), new Vector2(-12, -96));
        vb.gameObject.SetActive(false);   // one view for everyone now: straight down on the board
        viewIcon = Ui.Picture(vb.transform, "View", Menus.Icon("view")); viewIcon.rectTransform.Fill(10); viewIcon.color = Ui.GoldLight;
        ShowViewIcon();

        // tawla and ludo: throw the dice
        var roll = Ui.Button(hud, "ارمي الزهر", Ui.Gold, Ui.Ink, 20, () => { app.boardGame.Roll(); });
        ((RectTransform)roll.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(188, 46), new Vector2(12, 9));   // in the corner, clear of the board
        roll.GetComponentInChildren<Text>().fontSize = 16; FitText.OneLine(roll.GetComponentInChildren<Text>());
        roll.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.4f);
        rollButton = roll.gameObject; rollButton.SetActive(false);
        // tawla: take back this turn's moves
        var undo = Ui.Button(hud, "رجّع", Ui.Panel, Ui.GoldLight, 17, () => app.boardGame.Undo());
        ((RectTransform)undo.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(188, 46), new Vector2(12, 9));
        Ui.NavyDress(undo.GetComponent<Image>(), Ui.Navy);
        undoButton = undo.gameObject; undoButton.SetActive(false);

        // dominoes, nothing fits: the boneyard's top and bottom ends, each with its tile (face down, or face up
        // once you've looked: the round's first draw only), "look" and "take"
        takeTop = TakeEnd("top"); takeBottom = TakeEnd("bottom");

        endButtons = Ui.Rect("Ends", hud).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(300, 40), new Vector2(0, 136));
        var bl = Ui.Button(endButtons, "شمال", Ui.Gold, Ui.Ink, 16, () => app.PlayEnd('L'));
        ((RectTransform)bl.transform).Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(140, 38), Vector2.zero);
        endL = bl.GetComponentInChildren<Text>();
        var br = Ui.Button(endButtons, "يمين", Ui.Gold, Ui.Ink, 16, () => app.PlayEnd('R'));
        ((RectTransform)br.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(140, 38), Vector2.zero);
        endR = br.GetComponentInChildren<Text>();
        endButtons.gameObject.SetActive(false);

        // the end of a round
        var rp = Ui.Box(hud, "Round", new Color(0.24f, 0.035f, 0.075f, 0.93f));
        Ui.NavyDress(rp, new Color32(0x8e, 0x18, 0x32, 0xfa));
        resultPanel = rp.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(380, 130), new Vector2(67, 30));
        resultTitle = Ui.Label(resultPanel, "", 22, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
        resultTitle.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(360, 34), new Vector2(0, -16));
        resultSub = Ui.Label(resultPanel, "", 15, Color.white);
        resultSub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(360, 60), new Vector2(0, -56));
        resultPanel.gameObject.SetActive(false);

        // the end of the match
        var mp = Ui.Box(hud, "Match", new Color(0.24f, 0.035f, 0.075f, 0.96f));
        Ui.NavyDress(mp, new Color32(0x8e, 0x18, 0x32, 0xfa));
        matchPanel = mp.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(400, 220), new Vector2(67, 4));
        matchTitle = Ui.Label(matchPanel, "", 26, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
        matchTitle.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 40), new Vector2(0, -16));
        // long names ("Hajj Mahmoud won the match") shrink to fit instead of running under the share button
        matchTitle.resizeTextForBestFit = true; matchTitle.resizeTextMinSize = 16; matchTitle.resizeTextMaxSize = 26;
        matchSub = Ui.Label(matchPanel, "", 15, Color.white);
        matchSub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(380, 30), new Vector2(0, -60));
        payoutText = Ui.Label(matchPanel, "", 20, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
        payoutText.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(380, 30), new Vector2(0, -96));
        var again = Ui.Button(matchPanel, "العب تاني", Ui.Gold, Ui.Ink, 17, () =>
        {
            // in the tournament: back to the bracket; otherwise a new game
            if (app.view != null && app.menus.IsTourneyTable(app.view.id)) { app.Leave(); app.menus.OpenTourney(); }
            else app.PlayAgain();
        });
        ((RectTransform)again.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(170, 44), new Vector2(90, 18));
        againButton = again.gameObject; againText = again.GetComponentInChildren<Text>();
        var home = Ui.Button(matchPanel, "خروج", Ui.Panel, Ui.GoldLight, 17, () => app.Leave());
        ((RectTransform)home.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(150, 44), new Vector2(-90, 18));
        homeButton = home.gameObject;
        // the same people again (matchmade games)
        var re = Ui.Button(matchPanel, "ماتش تاني معاهم", new Color32(0xc8, 0x26, 0x48, 0xff), Color.white, 15, () =>
        {
            if (rematchMine) return;
            Sfx.Tap(); rematchMine = true; app.Send(new Dictionary<string, object> { ["t"] = "rematch" }); ShowRematch();
        });
        ((RectTransform)re.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(150, 44), Vector2.zero);
        rematchButton = re.gameObject; rematchText = re.GetComponentInChildren<Text>();
        // share the result (a picture of it, with your invite link)
        var sh = Ui.Button(matchPanel, "", new Color(1, 1, 1, 0.1f), Color.white, 10, ShareResult);
        ((RectTransform)sh.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(38, 38), new Vector2(-8, -8));
        var shi = Ui.Picture(sh.transform, "Share", Menus.Icon("share")); shi.rectTransform.Fill(8); shi.color = Ui.GoldLight;
        shareButton = sh.gameObject;
        // after a win with coins: watch one ad and get the winnings again
        var db = Ui.Button(matchPanel, "", new Color32(0xc8, 0x26, 0x48, 0xff), Color.white, 14, () =>
        {
            Sfx.Tap();
            if (app.net == null || !app.net.Online) { app.Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
            app.Send(new Dictionary<string, object> { ["t"] = "adStart", ["double"] = true });
        });
        ((RectTransform)db.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(250, 34), new Vector2(0, -128));
        doubleButton = db.gameObject; doubleText = db.GetComponentInChildren<Text>();
        doubleButton.SetActive(false);
        matchPanel.gameObject.SetActive(false);
        RestyleRail();
    }

    /* ---------- ludo is played upright: the same buttons, laid out for a tall screen ---------- */

    bool upright;
    readonly List<(RectTransform r, Vector2 min, Vector2 max, Vector2 pivot, Vector2 size, Vector2 pos)> wide = new List<(RectTransform, Vector2, Vector2, Vector2, Vector2, Vector2)>();

    /// The screen turned (or the game made it turn): lay the game's buttons out for it.
    void Orient()
    {
        bool tall = TallCanvas.Upright;
        if (tall == upright || hud == null) return;
        upright = tall;
        // the sideways layout, as built, to go back to
        if (wide.Count == 0) foreach (RectTransform r in hud) wide.Add((r, r.anchorMin, r.anchorMax, r.pivot, r.sizeDelta, r.anchoredPosition));
        foreach (var w in wide) { w.r.anchorMin = w.min; w.r.anchorMax = w.max; w.r.pivot = w.pivot; w.r.sizeDelta = w.size; w.r.anchoredPosition = w.pos; }
        if (!tall) return;
        foreach (var w in wide)
        {
            if (w.min != Vector2.one || w.max != Vector2.one) continue;
            // the round buttons down the right side (mic, chat, sound, drinks, stickers) go in a row along the top
            if (w.size == new Vector2(RailSize, RailSize) && Mathf.Abs(w.pos.x + 14) < 0.5f)
            {
                int i = Mathf.RoundToInt((-w.pos.y - RailTop) / RailStep);
                w.r.sizeDelta = new Vector2(46, 46);
                w.r.anchoredPosition = new Vector2(-12 - 50 * i, -10);
            }
            // and their panels open under that row
            else if (Mathf.Abs(w.pos.x + 14 + RailSize + 10) < 0.5f) w.r.anchoredPosition = new Vector2(-12, -62);
        }
        // the scores: their own row under the buttons, the width of the screen; the game's name under them
        ((RectTransform)scoreText.transform.parent).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(420, 38), new Vector2(0, -62));
        roundPill.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 26), new Vector2(0, -102));
        // whose turn: bottom left; the dice: bottom, right of the middle
        turnChip.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(84, 84), new Vector2(40, 72));
        ((RectTransform)rollButton.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(170, 56), new Vector2(40, 26));
        ((RectTransform)undoButton.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(120, 46), new Vector2(40, 26));
    }

    public void ShowHud(bool on)
    {
        Orient();
        hud.gameObject.SetActive(on);
        if (!on) { HideDouble(); matchPanel.gameObject.SetActive(false); resultPanel.gameObject.SetActive(false); lobby.gameObject.SetActive(false); handKey = ""; lobbyKey = ""; }
        else ShowMic();
    }

    /* ---------- the end of a match: buttons, rematch, celebrating, sharing ---------- */

    void MatchEnded(TableView v, bool won)
    {
        bool tourney = app.menus.IsTourneyTable(v.id);
        bool canRematch = !app.Practicing && !tourney && !app.Watching;
        // a room with friends: playing again means the same friends in the same room (never strangers)
        bool room = v.isPrivate && canRematch;
        if (rematchFor != v.id) { rematchFor = v.id; rematchGone = false; rematchMine = false; rematchVotes = 0; rematchNeed = 0; }
        againButton.SetActive(!app.Watching && !room);   // an onlooker can only go home
        againText.Set(Loc.T(tourney ? "البطولة" : canRematch ? "لاعبين جداد" : "العب تاني"));
        // three buttons when a rematch is possible: leave · the same people · new people (a room: leave · again)
        var a = (RectTransform)againButton.transform; var h = (RectTransform)homeButton.transform;
        var rb = (RectTransform)rematchButton.transform;
        rb.anchoredPosition = new Vector2(0, 18);
        if (room) { h.anchoredPosition = new Vector2(Loc.En ? -90 : 90, 18); h.sizeDelta = new Vector2(150, 44); rb.anchoredPosition = new Vector2(Loc.En ? 90 : -90, 18); }
        else if (canRematch && !rematchGone) { h.anchoredPosition = new Vector2(Loc.En ? -128 : 128, 18); h.sizeDelta = new Vector2(110, 44); a.anchoredPosition = new Vector2(Loc.En ? 128 : -128, 18); a.sizeDelta = new Vector2(120, 44); }
        else { h.anchoredPosition = new Vector2(Loc.En ? -90 : 90, 18); h.sizeDelta = new Vector2(150, 44); a.anchoredPosition = new Vector2(Loc.En ? 90 : -90, 18); a.sizeDelta = new Vector2(170, 44); }
        rematchButton.SetActive(canRematch && !rematchGone);
        // the same people again is the big gold one when it's possible; new people then the quieter blue
        bool re = canRematch && !rematchGone;
        againButton.GetComponent<Image>().color = re ? Ui.Navy : Ui.Gold;
        againText.color = re ? Ui.GoldLight : Ui.Ink;
        rematchButton.GetComponent<Image>().color = Ui.Gold; rematchText.color = Ui.Ink;
        rb.sizeDelta = room ? new Vector2(170, 48) : new Vector2(150, 48);
        ShowRematch();
        if (celebrated != v.id + ":match")
        {
            celebrated = v.id + ":match";
            PlayerPrefs.SetInt("matchesDone", PlayerPrefs.GetInt("matchesDone", 0) + 1);   // (the starter pack is offered after the 3rd)
            // the winner's own celebration (a 'win' skin), seen by everyone at the table
            string style = null;
            if (v.match != null) for (int s = 0; s < v.seats.Count; s++) if (v.seats[s] != null && !v.seats[s].bot && v.TeamOf(s) == v.match.team) { style = v.seats[s].win; if (s == v.you) break; }
            if (won) { Celebrate(40, style); Growth.Won(); }
            else if (!string.IsNullOrEmpty(style) && style != "win_coins") Celebrate(26, style);
        }
    }

    void ShowRematch()
    {
        if (rematchText == null) return;
        string n = rematchNeed > 0 ? "  " + rematchVotes + "/" + rematchNeed : "";
        rematchText.Set(rematchMine ? Loc.T("مستنيهم") + n : Loc.T(app.view != null && app.view.isPrivate ? "العب تاني" : "ماتش تاني") + n);
    }

    /// The server: who asked for a rematch so far (and whether someone left).
    public void OnRematch(Dictionary<string, object> m)
    {
        var seats = m.Arr("seats");
        rematchVotes = seats != null ? seats.Count : 0; rematchNeed = (int)m.Num("need");
        if (m.Bool("gone") && !rematchGone) { rematchGone = true; app.Toast(Loc.T("حد من اللاعبين مشي")); if (app.view != null) MatchEnded(app.view, false); }
        else if (rematchVotes > 0 && !rematchMine) app.Toast(Loc.T("عايزين ماتش تاني معاك!"));
        ShowRematch();
    }

    /// A picture of the result with a line to go with it (and your invite link).
    void ShareResult()
    {
        var v = app.view; if (v == null || v.match == null) return;
        Sfx.Tap();
        bool won = v.you >= 0 && v.match.team == v.TeamOf(v.you);
        string game = Loc.T(App.GameNames.TryGetValue(v.game, out var gn) ? gn : "دومينو");
        string other = "";
        for (int i = 0; i < v.seats.Count; i++) if (i != v.you && v.seats[i] != null) { other = NameOf(v, i); break; }
        string score = string.Join("–", v.match.scores);
        string code = app.menus.MyCode;
        string link = Growth.InviteLink(code);
        string text = Loc.En
            ? (won ? "I beat " + other + " " + score + " at " + game + " in Board Battles! " : "What a game of " + game + " in Board Battles! ") + "Play with me (code " + code + ", 50K coins for you): " + link
            : (won ? "كسبت " + other + " " + score + " في ال" + game + " على بورد باتلز! " : "ماتش " + game + " جامد على بورد باتلز! ") + "تعالى العب معايا (كودي " + code + " وخد ٥٠ ألف كوين): " + link;
        app.StartCoroutine(Growth.ShareScreen(text, () => shareButton.SetActive(false), () => shareButton.SetActive(true)));
    }

    /// Coins raining down: a handful for a round, a shower for a match, more for a big win.
    public void Celebrate(int n, string style = null)
    {
        if (Perf.Saver) n = Mathf.Min(n, 14);
        style = string.IsNullOrEmpty(style) ? "win_coins" : style;
        if (style == "win_coins") Sfx.Coins(); else Sfx.Chime();
        var layer = Ui.Rect("Coins", root).Fill();
        layer.SetAsLastSibling();
        StartCoroutine(Rain(layer, n, style));
    }

    // one bit of a celebration: where it is, how it moves, how long it lives
    class Bit { public RectTransform r; public Graphic g; public Vector2 p, v; public float gravity, spin, delay, life, sway, phase; }

    /// A celebration: coins rain (the classic), confetti flutters, gold stars fall, fireworks burst, lanterns or balloons rise.
    System.Collections.IEnumerator Rain(RectTransform layer, int n, string style)
    {
        float W = root.rect.width, H = root.rect.height;
        var bits = new List<Bit>();
        Color[] party = { new Color(0.95f, 0.3f, 0.35f), new Color(0.3f, 0.75f, 0.45f), new Color(0.35f, 0.55f, 0.95f), Ui.Gold, new Color(0.9f, 0.45f, 0.85f), new Color(1f, 0.6f, 0.2f) };
        Bit Add(Texture tex, Color c, float size, bool round = true)
        {
            Graphic g;
            if (tex != null) { var pi = Ui.Picture(layer, "Bit", tex); pi.color = c; g = pi; }
            else { var bx = Ui.Box(layer, "Bit", c, round); bx.raycastTarget = false; g = bx; }
            g.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(size, size), new Vector2(0, H));
            var b = new Bit { r = g.rectTransform, g = g, life = 3.2f, phase = UnityEngine.Random.value * 6f };
            bits.Add(b); return b;
        }
        float R(float a, float b) => UnityEngine.Random.Range(a, b);
        switch (style)
        {
            case "win_confetti":
                for (int i = 0; i < n * 2; i++) { var b = Add(null, party[i % party.Length], R(7, 12), false); b.p = new Vector2(R(-W / 2, W / 2), H / 2 + 20); b.v = new Vector2(R(-30, 30), R(-60, 0)); b.gravity = 160; b.spin = R(4, 9); b.delay = R(0, 1.2f); b.sway = R(30, 70); b.life = 4f; }
                break;
            case "win_stars":
                for (int i = 0; i < n; i++) { var b = Add(Menus.Icon("t_star"), Color.Lerp(Ui.Gold, Color.white, R(0, 0.4f)), R(16, 30)); b.p = new Vector2(R(-W / 2, W / 2), H / 2 + 20); b.v = new Vector2(R(-20, 20), R(-40, 0)); b.gravity = 260; b.spin = R(1, 3); b.delay = R(0, 1f); }
                break;
            case "win_fireworks":
                for (int burst = 0; burst < 5; burst++)
                {
                    var at = new Vector2(R(-W * 0.35f, W * 0.35f), R(0, H * 0.3f)); var c = party[burst % party.Length]; float d = burst * 0.45f;
                    for (int i = 0; i < Mathf.Max(10, n / 3); i++) { float ang = i * Mathf.PI * 2 / Mathf.Max(10, n / 3); var b = Add(Menus.Icon("t_star"), c, R(8, 13)); b.p = at; b.v = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * R(140, 220); b.gravity = 120; b.delay = d; b.life = d + 1.6f; }
                }
                break;
            case "win_lanterns":
                for (int i = 0; i < Mathf.Max(8, n / 3); i++) { var b = Add(Menus.Icon("t_lantern"), party[(i * 2 + 3) % party.Length], R(26, 40)); b.p = new Vector2(R(-W / 2, W / 2), -H / 2 - 30); b.v = new Vector2(0, R(90, 150)); b.gravity = 0; b.sway = R(15, 30); b.delay = R(0, 1.4f); b.life = 4.5f; }
                break;
            case "win_royal":
                // a gold crown drops in the middle, then gold stars and coins burst out round it
                {
                    float D = H * 0.4f + 80, T = 1.1f; var cr = Add(Menus.Icon("t_crown"), new Color(1f, 0.84f, 0.3f), 120); cr.p = new Vector2(0, H * 0.5f + 80); cr.v = new Vector2(0, -2 * D / T); cr.gravity = -2 * D / (T * T); cr.life = 2.9f;   // slows to a stop just above the middle
                    for (int i = 0; i < Mathf.Max(18, n); i++)
                    {
                        float ang = i * Mathf.PI * 2 / Mathf.Max(18, n);
                        var b = Add(i % 3 == 0 ? Menus.Icon("coin") : Menus.Icon("t_star"), i % 3 == 0 ? Color.white : Color.Lerp(Ui.Gold, Color.white, R(0, 0.35f)), R(14, 24));
                        b.p = new Vector2(0, H * 0.08f); b.v = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * R(180, 300); b.gravity = 260; b.spin = i % 3 == 0 ? R(6, 12) : 0; b.delay = 0.9f + R(0, 0.25f); b.life = 3.8f;
                    }
                }
                break;
            case "win_balloons":
                for (int i = 0; i < Mathf.Max(10, n / 2); i++) { var b = Add(GameUi.Disc.texture, party[i % party.Length], R(26, 38)); b.r.sizeDelta = new Vector2(b.r.sizeDelta.x, b.r.sizeDelta.x * 1.2f); b.p = new Vector2(R(-W / 2, W / 2), -H / 2 - 30); b.v = new Vector2(0, R(110, 170)); b.sway = R(10, 25); b.delay = R(0, 1.2f); b.life = 4.2f; }
                break;
            default:   // coins
                for (int i = 0; i < n; i++) { var b = Add(Menus.Icon("coin"), Color.white, R(18, 30)); b.p = new Vector2(R(-W / 2, W / 2), H / 2 + 30); b.v = new Vector2(R(-40, 40), R(-60, 20)); b.gravity = 900; b.spin = R(6, 14); b.delay = R(0, 0.9f); b.life = 3.2f; }
                break;
        }
        foreach (var b in bits) b.r.anchoredPosition = new Vector2(0, H * 2);   // out of sight until its turn
        float end = 0; foreach (var b in bits) end = Mathf.Max(end, b.life);
        for (float t = 0; t < end && layer != null; t += Time.deltaTime)
        {
            foreach (var b in bits)
            {
                float k = t - b.delay; if (k < 0 || b.r == null) continue;
                var pos = b.p + b.v * k + new Vector2(0, -0.5f * b.gravity * k * k);
                if (b.sway > 0) pos.x += Mathf.Sin(k * 2.2f + b.phase) * b.sway;
                b.r.anchoredPosition = pos;
                if (b.spin > 0) b.r.localScale = new Vector3(Mathf.Cos(k * b.spin), 1, 1);
                float fade = Mathf.Clamp01((b.life - t) / 0.6f);
                var c = b.g.color; c.a = fade; b.g.color = c;
            }
            yield return null;
        }
        if (layer != null) Destroy(layer.gameObject);
    }

    GameObject doubleButton; Text doubleText;
    public void HideDouble() { if (doubleButton != null) doubleButton.SetActive(false); }
    public void ShowPayout(string kind, double delta, double twice = 0)
    {
        if (doubleButton != null)
        {
            if (!Ads.Offered) twice = 0;   // it's a rewarded ad: not for children
            doubleButton.SetActive(twice > 0);
            if (twice > 0) doubleText.Set("▶ " + Loc.T("إعلان") + ": " + Loc.T("ضاعف مكسبك") + "  +" + Short((long)twice));
        }
        if (delta > 0) Celebrate(Mathf.Clamp(16 + (int)(delta / 2500), 16, 80));
        payoutText.Set(delta > 0 ? "+" + Short((long)delta) + Loc.T(" عملة") : delta < 0 ? "−" + Short((long)-delta) + Loc.T(" عملة") : "");
        payoutText.color = delta >= 0 ? new Color(0.6f, 0.9f, 0.5f) : new Color(1f, 0.6f, 0.5f);
    }

    static readonly string[] CharAr = { "عم فتحي", "كابتن سامي", "زيكو", "منى", "ندى", "الحاج محمود" };
    static readonly string[] CharEn = { "Am Fathi", "Captain Samy", "Ziko", "Mona", "Nada", "Hajj Mahmoud" };
    /// Mona and Nada (and players who picked them) are spoken of as women.
    static bool Female(TableView v, int seat) => seat >= 0 && seat < v.seats.Count && v.seats[seat] != null && (v.seats[seat].ch == 3 || v.seats[seat].ch == 4);

    /// The game's sentences about a player, said the way people talk (you / him / her), in both languages.
    public static string Say(TableView v, int seat, string what)
    {
        bool you = seat == v.you, f = Female(v, seat);
        string n = NameOf(v, seat);
        if (Loc.En)
            switch (what)
            {
                case "turn": return you ? "Your turn" : n + "'s turn";
                case "pass": return you ? "You passed" : n + " passed";
                case "nomove": return you ? "You have no move" : n + " has no move";
                case "round": return you ? "You won the round!" : n + " won the round";
                case "match": return you ? "Congrats! You won the match" : n + " won the match";
            }
        switch (what)
        {
            case "turn": return you ? "دورك" : "دور " + n;
            case "pass": return you ? "قلت باص" : n + (f ? " قالت باص" : " قال باص");
            case "nomove": return you ? "مالكش لعب" : n + (f ? " مالهاش لعب" : " مالوش لعب");
            case "round": return you ? "كسبت الجولة!" : n + (f ? " كسبت الجولة" : " كسب الجولة");
            case "match": return you ? "مبروك! كسبت الماتش" : n + (f ? " كسبت الماتش" : " كسب الماتش");
        }
        return n;
    }
    static string TeamSay(bool mine, bool match) => Loc.En
        ? (mine ? (match ? "Congrats! Your team won the match" : "Your team won the round!") : (match ? "The other team won the match" : "The other team won the round"))
        : (mine ? (match ? "مبروك! فريقك كسب الماتش" : "فريقك كسب الجولة!") : (match ? "الفريق التاني كسب الماتش" : "الفريق التاني كسب الجولة"));

    /// A seat's name; computer players have none, so they go by their character (as in the web game).
    public static string NameOf(TableView v, int seat)
    {
        if (seat == v.you) return Loc.T("أنت");
        if (seat < 0 || seat >= v.seats.Count || v.seats[seat] == null) return "";
        var s = v.seats[seat];
        if (!string.IsNullOrEmpty(s.name)) return s.name;
        int ch = Mathf.Clamp(s.ch, 0, CharAr.Length - 1);
        return Loc.En ? CharEn[ch] : CharAr[ch];
    }

    // watching someone else's game: a banner with the way out
    RectTransform watchBanner;
    void ShowWatching(TableView v)
    {
        if (watchBanner == null)
        {
            var bg = Ui.Box(hud, "Watching", new Color(0.24f, 0.035f, 0.075f, 0.88f));
            Ui.NavyDress(bg, Ui.Navy);
            watchBanner = bg.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(300, 38), new Vector2((Cafe.PanelSide - Cafe.RailSide) / 2, -6));
            var eye = Ui.Picture(watchBanner, "Eye", Menus.Icon("view")); eye.color = Ui.Gold;
            eye.rectTransform.Place(new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(22, 22), new Vector2(Loc.En ? 10 : -10, 0));
            var t = Ui.Label(watchBanner, "بتتفرج", 14, Ui.Gold, TextAnchor.MiddleCenter, Ui.Bold);
            t.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(150, 34), new Vector2(Loc.En ? -20 : 20, 0));
            var x = Ui.Button(watchBanner, "خروج", Ui.Gold, Ui.Ink, 13, () => { Sfx.Tap(); app.Leave(); });
            ((RectTransform)x.transform).Place(new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(Loc.En ? 1 : 0, 0.5f), new Vector2(76, 30), new Vector2(Loc.En ? -4 : 4, 0));
        }
        watchBanner.gameObject.SetActive(app.Watching);
    }

    public void Render(TableView v, int sel, List<char> choose)
    {
        ShowWatching(v);
        MaybeIntro(v);
        // voice chat is for people: not in a practice game against the computer
        bool mic = !app.PracticeGame;
        if (micButton != null && micButton.gameObject.activeSelf != mic) micButton.gameObject.SetActive(mic);
        lobby.gameObject.SetActive(v.phase == "lobby");
        if (v.phase == "lobby") { RenderLobby(v); turnText.Set(""); rollButton.SetActive(false); undoButton.SetActive(false); }
        if (v.Board) { RenderBoard(v); return; }
        rollButton.SetActive(false); undoButton.SetActive(false);
        // scores: each player, or the two teams
        var parts = new List<string>();
        if (v.mode == "team")
        {
            int mine = v.you >= 0 ? v.TeamOf(v.you) : 0;
            parts.Add(Loc.T("فريقك ") + (v.scores.Count > mine ? v.scores[mine] : 0));
            parts.Add(Loc.T("هم ") + (v.scores.Count > 1 - mine ? v.scores[1 - mine] : 0));
        }
        else for (int s = 0; s < v.seats.Count; s++) parts.Add(NameOf(v, s) + " " + (v.scores.Count > s ? v.scores[s] : 0));
        scoreText.Set(string.Join("   ·   ", parts));
        TwoSides(v, v.mode == "team");
        roundText.Set(Loc.T("الجولة ") + v.round + Loc.T("  ·  إلى ") + v.target + (v.stake > 0 ? Loc.T("  ·  رهان ") + Short(v.stake) : ""));

        // whose turn
        string msg = "";
        if (v.phase == "play")
        {
            if (v.MyTurn) msg = choose != null && choose.Count > 1 ? Loc.T("اختار الطرف") : v.open >= 0 && v.line.Empty ? Loc.T("افتح بالـ ") + Domino.Tiles[v.open][0] + "|" + Domino.Tiles[v.open][1] : Loc.T("دورك");
            else if (v.turn >= 0) msg = Say(v, v.turn, "turn");
            if (v.last != null && v.last.t == "pass" && v.last.s != v.you && v.last.s >= 0) msg = Say(v, v.last.s, "pass");
        }
        turnText.Set(msg);

        // the two ends, when the chosen tile fits both
        bool two = sel >= 0 && choose != null && choose.Count > 1;
        endButtons.gameObject.SetActive(false);   // no buttons: tap the glowing spot on the table, or drag the tile there
        if (two) { endL.Set(Loc.T("شمال · ") + Domino.LeftVal(v.line)); endR.Set(Loc.T("يمين · ") + Domino.RightVal(v.line)); }

        Hand(v, sel);

        // round over / match over
        bool rend = v.phase == "rend" && v.result != null, mend = v.phase == "mend" && v.match != null;
        resultPanel.gameObject.SetActive(rend);
        if (rend)
        {
            var r = v.result;
            string title = r.winner < 0 ? Loc.T("تعادل، محدش سجّل") : v.mode == "team" ? TeamSay(v.you >= 0 && r.team == v.TeamOf(v.you), false) : Say(v, r.winner, "round");
            resultTitle.Set(title);
            resultSub.Set((r.blocked ? Loc.T("اللعبة مقفولة  ·  ") : "") + (r.points > 0 ? "+" + r.points + Loc.T(" نقطة") : ""));
        }
        matchPanel.gameObject.SetActive(mend);
        // a new match at the same table (a room's rematch): its end gets fresh buttons and its own celebration
        if (!mend && rematchFor == v.id) { rematchFor = ""; if (celebrated == v.id + ":match") celebrated = ""; }
        if (mend)
        {
            var m = v.match;
            bool won = v.you >= 0 && m.team == v.TeamOf(v.you);
            matchTitle.Set(m.team < 0 ? Loc.T("تعادل") : v.mode == "team" ? TeamSay(won, true) : Say(v, m.team, "match"));
            matchSub.Set(string.Join("  ·  ", m.scores));
            MatchEnded(v, won);
        }
        else if (rend && v.result != null && v.you >= 0 && v.result.team == v.TeamOf(v.you) && celebrated != v.id + ":" + v.round) { celebrated = v.id + ":" + v.round; Celebrate(12); }
    }

    static readonly Dictionary<string, string> BoardModeNames = new Dictionary<string, string>
    {
        ["tawla"] = "طاولة عادة", ["mahbousa"] = "محبوسة", ["tawla31"] = "٣١", ["gulbahar"] = "جلبهار",
        ["chess"] = "شطرنج", ["chess1"] = "شطرنج", ["chess3"] = "شطرنج", ["chess10"] = "شطرنج",
        ["ludo2"] = "لودو", ["ludo3"] = "لودو", ["ludo4"] = "لودو",
        ["estimation"] = "استيميشن",
        ["ludoq2"] = "لودو سريع", ["ludoq4"] = "لودو سريع", ["ludom2"] = "لودو ماستر", ["ludom4"] = "لودو ماستر",
    };

    /// Chess, tawla and ludo: names and scores, whose turn, the dice button, and the results.
    void RenderBoard(TableView v)
    {
        var parts = new List<string>();
        bool many = v.seats.Count > 2;
        for (int s = 0; s < v.seats.Count; s++)
        {
            var nm = NameOf(v, s);
            if (many && s != v.you) { int sp = nm.IndexOf(' '); if (sp > 0 && sp < nm.Length - 1) nm = nm.Substring(sp + 1); }   // "Hajj Mahmoud" → "Mahmoud"
            parts.Add(nm + " " + (v.scores.Count > s ? v.scores[s] : 0));
        }
        scoreText.Set(string.Join(many ? "  ·  " : "   ·   ", parts));
        TwoSides(v, false);
        string modeName = BoardModeNames.TryGetValue(v.mode, out var mn) ? Loc.T(mn) : v.mode;
        roundText.Set(v.game == "tawla" ? modeName + "  ·  " + Loc.T("إلى") + " " + v.target + (v.stake > 0 ? Loc.T("  ·  رهان ") + Short(v.stake) : "")
            : modeName + EstimationTable.HeadOf(v) + (v.stake > 0 ? Loc.T("  ·  رهان ") + Short(v.stake) : ""));
        string msg = "";
        if (v.phase == "play")
        {
            if (v.MyTurn) msg = app.boardGame.TurnHint() ?? Loc.T("دورك");
            else if (v.turn >= 0) msg = Say(v, v.turn, "turn");
            if (!v.MyTurn && v.last != null && v.last.t == "pass" && v.last.s >= 0 && v.last.s != v.you) msg = Say(v, v.last.s, "nomove");
        }
        turnText.Set(msg);
        rollButton.SetActive(app.boardGame.NeedsRoll());
        undoButton.SetActive(!app.boardGame.NeedsRoll() && app.boardGame.CanUndo);
        endButtons.gameObject.SetActive(false);
        if (handKey != "board") { handKey = "board"; for (int i = handBar.childCount - 1; i >= 0; i--) Destroy(handBar.GetChild(i).gameObject); }
        // a game ended (tawla plays several to a target; chess and ludo are one game)
        bool rend = v.phase == "rend" && v.endWinner >= -1 && v.raw != null && v.raw.Obj("result") != null, mend = v.phase == "mend" && v.match != null;
        resultPanel.gameObject.SetActive(rend);
        if (rend)
        {
            resultTitle.Set(v.endWinner < 0 ? Loc.T("تعادل") : Say(v, v.endWinner, "round"));
            resultSub.Set((v.endKind == "mars" ? Loc.T("مارس!") + "  ·  " : "") + (v.endPoints > 0 ? "+" + v.endPoints + Loc.T(" نقطة") : ""));
        }
        matchPanel.gameObject.SetActive(mend);
        // a new match at the same table (a room's rematch): its end gets fresh buttons and its own celebration
        if (!mend && rematchFor == v.id) { rematchFor = ""; if (celebrated == v.id + ":match") celebrated = ""; }
        if (mend)
        {
            var m = v.match;
            bool won = v.you >= 0 && m.team == v.TeamOf(v.you);
            string kind = (v.endKind == "checkmate" || v.endKind == "mate") ? Loc.T("كش مات") : v.endKind == "stalemate" ? Loc.T("بات (تعادل)") : v.endKind == "time" ? Loc.T("الوقت خلص") : "";
            matchTitle.Set(m.team < 0 ? Loc.T("تعادل") : Say(v, m.team, "match"));
            matchSub.Set((kind != "" ? kind + "  ·  " : "") + string.Join("  ·  ", m.scores));
            MatchEnded(v, won);
        }
    }

    /// The bar of two sides, when there are two: you (or your team) against the other player (or team).
    void TwoSides(TableView v, bool teams)
    {
        // the room still filling up: no score bar over empty seats
        if (v.phase == "lobby") { ShowScores(false, false); panel.gameObject.SetActive(false); if (scoreBar.activeSelf) scoreBar.SetActive(false); return; }
        bool two = teams || v.seats.Count == 2;
        ShowScores(two, !two && v.seats.Count > 2);
        if (!upright) return;
        if (!two) { if (!upright && v.seats.Count > 2) ShowFfa(v); return; }
        int me = v.you >= 0 ? v.you : 0;
        if (teams)
        {
            int mine = v.TeamOf(me), other = -1;
            for (int s = 0; s < v.seats.Count; s++) if (v.TeamOf(s) != mine) { other = s; break; }
            ShowVs(v, new[] { me, other }, new[] { Loc.T(v.you >= 0 ? "فريقك" : "فريق ١"), Loc.T(v.you >= 0 ? "هم" : "فريق ٢") },
                new[] { v.scores.Count > mine ? v.scores[mine] : 0, v.scores.Count > 1 - mine ? v.scores[1 - mine] : 0 });
        }
        else
        {
            int them = 1 - me;
            ShowVs(v, new[] { me, them }, new[] { NameOf(v, me), NameOf(v, them) },
                new[] { v.scores.Count > me ? v.scores[me] : 0, v.scores.Count > them ? v.scores[them] : 0 });
        }
    }

    readonly Dictionary<GameObject, (RawImage face, Image back, GameObject look, Text take)> takeParts = new Dictionary<GameObject, (RawImage, Image, GameObject, Text)>();
    GameObject TakeEnd(string from)
    {
        void Act(string t) { Sfx.Tap(); app.Send(new Dictionary<string, object> { ["t"] = "act", ["a"] = new Dictionary<string, object> { ["t"] = t, ["from"] = from } }); }
        var box = Ui.NavyPanel(hud, "Take " + from);
        var r = box.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.pivot = new Vector2(0, 0.5f); r.sizeDelta = new Vector2(182, 40);
        // the tile: face down until you look
        var back = Ui.Box(box.transform, "Tile", TileArt.Ivory); back.raycastTarget = false;
        back.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(52, 28), new Vector2(6, 0));
        var face = Ui.Picture(back.transform, "Face", null); face.rectTransform.Fill(2); face.raycastTarget = false;
        var q = Ui.Label(back.transform, "?", 15, new Color(0.45f, 0.4f, 0.32f), TextAnchor.MiddleCenter, Ui.LatinBold); q.rectTransform.Fill();
        var look = Ui.Button(box.transform, "شوف", new Color(1, 1, 1, 0.1f), Ui.GoldLight, 11, () => Act("peek"));
        ((RectTransform)look.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(56, 30), new Vector2(-64, 0));
        Ui.Ring(look.transform, new Color(1, 0.85f, 0.4f, 0.7f));
        FitText.OneLine(look.GetComponentInChildren<Text>());
        var take = Ui.Button(box.transform, from == "top" ? "▲ خد" : "▼ خد", Ui.Gold, Ui.Ink, 12, () => Act("draw"));
        ((RectTransform)take.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(56, 30), new Vector2(-5, 0));
        FitText.OneLine(take.GetComponentInChildren<Text>());
        box.gameObject.SetActive(false);
        takeParts[box.gameObject] = (face, back, look.gameObject, q);
        return box.gameObject;
    }

    /// Two players, one against the other (no teams): the scores bar says all there is about both.
    static bool OneOnOne(TableView v) => v.seats.Count == 2 && v.mode != "team" && v.phase != "lobby";

    /// Whose turn and the time left: a small timer in the bottom-left corner, "your turn" beside it (dominoes) or
    /// on top of it (a board, which comes close to that corner). Held upright, Orient() has placed them.
    void LayTurn(TableView v)
    {
        if (upright) return;
        // at the foot of the column: the timer, whose turn beside it; the dice (or "take it back") under them
        bool act = rollButton.activeSelf || undoButton.activeSelf;
        var want = new Vector2(12 + TimerSize / 2, (act ? 60 : 10) + TimerSize / 2);
        if (turnChip.anchoredPosition != want || turnChip.anchorMin != Vector2.zero || turnPill.sizeDelta.x != 130)
        {
            turnChip.anchorMin = turnChip.anchorMax = Vector2.zero; turnChip.sizeDelta = new Vector2(TimerSize, TimerSize);
            turnChip.anchoredPosition = want;
            turnPill.Place(new Vector2(1, 0.5f), new Vector2(0, 0.5f), new Vector2(130, 34), new Vector2(6, 0));
        }
    }

    /// Under each side of the scores bar (two players): the computer, someone coming back, tiles left, a chess
    /// clock and the pieces taken.
    void Tags(TableView v)
    {
        ShowPanel(v);
        if (!upright) return;
        bool on = OneOnOne(v) && !upright && vsBar.gameObject.activeSelf;
        for (int k = 0; k < 2; k++)
        {
            int seat = vsSeat[k];
            var st = on && seat >= 0 && seat < v.seats.Count ? v.seats[seat] : null;
            var parts = new List<string>();
            if (st != null)
            {
                if (st.bot) parts.Add(Loc.T("كمبيوتر"));
                else if (st.back > 0) parts.Add(Loc.T("بيرجع") + " " + Mathf.Max(0, Mathf.CeilToInt((float)((st.back - app.ServerNow()) / 1000))) + Loc.T("ث"));
                else if (st.away) parts.Add(Loc.T("الكمبيوتر بيلعب مكانه"));
                if (v.game == "domino" && seat != v.you) parts.Add(st.count + " " + Loc.T(st.count == 1 ? "حجر" : "حجارة"));
                if (v.Board && v.clocks != null) parts.Add("⏱ " + Clock(v, seat));
            }
            bool chessTaken = st != null && v.game == "chess" && taken[k].Count > 0;
            bool show = st != null && (parts.Count > 0 || chessTaken);
            if (vsTag[k].gameObject.activeSelf != show) vsTag[k].gameObject.SetActive(show);
            if (!show) continue;
            string txt = string.Join(" · ", parts);
            if (vsTagText[k].text != Arabic.Fix(txt)) vsTagText[k].Set(txt);
            // the size: the words, then the taken pieces (small, overlapping a little), then the lead ("+3")
            float tw = vsTagText[k].preferredWidth, iw = chessTaken ? 8 + taken[k].Count * 11 + 6 + (k == 0 ? (takenLead > 0 ? 22 : 0) : (takenLead < 0 ? 22 : 0)) : 0;
            float w = Mathf.Min(200, 16 + tw + iw);
            bool leftHalf = (k == 0) == Loc.En; float d = leftHalf ? -1 : 1;
            var r = vsTag[k].rectTransform;
            r.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(w, 20), new Vector2(d * (VsW / 2 - 50 - w / 2 + 10), 6));
            var tr = vsTagText[k].rectTransform; tr.anchorMin = new Vector2(0, 0); tr.anchorMax = new Vector2(0, 1); tr.pivot = new Vector2(0, 0.5f);
            tr.sizeDelta = new Vector2(tw + 2, 0); tr.anchoredPosition = new Vector2(8, 0);
            vsTagIcons[k].Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(iw, 18), new Vector2(8 + tw + 6, 0));
        }
        // the taken pieces themselves (redrawn only when they change)
        string key = string.Join("", taken[0]) + "|" + string.Join("", taken[1]) + "|" + takenLead;
        if (key == takenKeyUi) return;
        takenKeyUi = key;
        for (int k = 0; k < 2; k++)
        {
            var box = vsTagIcons[k];
            for (int i = box.childCount - 1; i >= 0; i--) Destroy(box.GetChild(i).gameObject);
            var list = taken[k];
            for (int i = 0; i < list.Count; i++)
            {
                var img = Ui.Picture(box, "Piece", BoardGame.PieceIcon(list[i])).rectTransform;
                img.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(17, 17), new Vector2(i * 11, 0));
            }
            int ahead = k == 0 ? takenLead : -takenLead;
            if (ahead > 0)
            {
                var a = Ui.Label(box, "+" + ahead, 11, new Color(0.5f, 0.9f, 0.55f), TextAnchor.MiddleLeft, Ui.LatinBold);
                a.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24, 18), new Vector2(list.Count * 11 + 8, 0));
            }
        }
    }

    /// Chess: the pieces each side has taken (k 0 you), and how far ahead you are on material.
    public void SetTaken(List<string> mine, List<string> theirs, int lead)
    {
        taken[0].Clear(); taken[0].AddRange(mine); taken[1].Clear(); taken[1].AddRange(theirs); takenLead = lead;
    }

    /// Dominoes, your turn and nothing fits: "take from the top" and "take from the bottom" by the boneyard's two
    /// ends, while both are open (once a drawn tile fits, that end is everybody's and the game draws for you).
    void Takes(TableView v)
    {
        bool need = v.game == "domino" && v.phase == "play" && v.MyTurn && !app.Watching && !v.block && v.yard > 0
                    && string.IsNullOrEmpty(v.yardEnd) && !Domino.CanPlay(v.line, v.hand) && !(v.open >= 0 && v.line.Empty);
        // the end just got set: say so once
        string ye = v.game == "domino" ? (v.id + ":" + v.round + ":" + (v.yardEnd ?? "")) : "";
        if (ye != yardEndSeen)
        {
            bool fresh = yardEndSeen.StartsWith(v.id + ":" + v.round + ":") && !string.IsNullOrEmpty(v.yardEnd);
            yardEndSeen = ye;
            if (fresh) app.Toast(Loc.T(v.yardEnd == "top" ? "أول حجر اتسحب من فوق: الدور ده كله السحب من فوق" : "أول حجر اتسحب من تحت: الدور ده كله السحب من تحت"), 3.5f);
        }
        var cam = app.cafe.cam;
        for (int k = 0; k < 2; k++)
        {
            var b = k == 0 ? takeTop : takeBottom;
            bool on = need && !(k == 1 && v.yard == 1);   // (one tile left: it's both ends; one box)
            if (b.activeSelf != on) b.SetActive(on);
            if (!on) continue;
            var sp = cam.WorldToScreenPoint(app.dominoTable.TakeSpot(k));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var local);
            // just right of the tile at that end (the tile is about 34 wide on the screen), on the floor beside the
            // table, clear of the tiles played
            ((RectTransform)b.transform).pivot = new Vector2(1, 0.5f);
            ((RectTransform)b.transform).anchoredPosition = local;
            // the tile: face up once you've looked at it
            var (face, back, look, q) = takeParts[b];
            int seen = k == 0 ? v.peekTop : v.peekBottom;
            if (seen >= 0 && seen < Domino.Tiles.Length)
            {
                var tex = TileArt.FaceTexture(Domino.Tiles[seen][0], Domino.Tiles[seen][1]);
                if (face.texture != tex) face.texture = tex;
                if (!face.enabled) face.enabled = true;
                if (q.enabled) q.enabled = false;
                // a tile that fits glows gold
                back.color = Domino.EndsFor(v.line, seen).Count > 0 ? new Color(1f, 0.93f, 0.62f) : TileArt.Ivory;
                if (look.activeSelf) look.SetActive(false);
            }
            else
            {
                if (face.enabled) face.enabled = false;
                if (!q.enabled) q.enabled = true;
                back.color = TileArt.Ivory;
                if (!look.activeSelf) look.SetActive(true);
            }
        }
        if (need) { var say = Loc.T("مفيش حجر يركب: اسحب"); if (turnText.text != Arabic.Fix(say)) turnText.Set(say); }
    }

    /// A chess clock: what's left for a seat now (it runs only for the player to move).
    string Clock(TableView v, int seat)
    {
        if (v.clocks == null || seat >= v.clocks.Count) return "";
        double left = v.clocks[seat] - (v.phase == "play" && v.turn == seat ? app.ServerNow() - v.now : 0);
        int sec = Mathf.Max(0, Mathf.CeilToInt((float)(left / 1000)));
        return (sec / 60) + ":" + (sec % 60).ToString("00");
    }

    void Hand(TableView v, int sel)
    {
        // your order: the tiles you've already placed stay where you put them; new ones (a draw, a new deal) go
        // where the game gave them
        handOrder.RemoveAll(id => !v.hand.Contains(id));
        foreach (var id in v.hand) if (!handOrder.Contains(id)) handOrder.Add(id);
        string key = string.Join(",", handOrder) + "|" + sel + "|" + v.MyTurn + "|" + v.line.L.Count + "," + v.line.R.Count + "," + v.line.f + "|" + v.open;
        if (key == handKey) return;
        handKey = key;
        for (int i = handBar.childCount - 1; i >= 0; i--) Destroy(handBar.GetChild(i).gameObject);
        int n = v.hand.Count;
        float room = root.rect.width - Cafe.PanelSide - Cafe.RailSide - 6, gap = n > 9 ? 5 : 8;
        float w = Mathf.Min(44, (room - (n - 1) * gap) / Mathf.Max(1, n)), h = w * 84f / 44f;
        float x0 = -(n * w + (n - 1) * gap) / 2 + w / 2;
        for (int i = 0; i < n; i++)
        {
            int id = handOrder[i];
            bool fits = v.MyTurn && (v.open >= 0 && v.line.Empty ? id == v.open : Domino.EndsFor(v.line, id).Count > 0);
            var bg = Ui.Box(handBar, "Tile", Color.white);
            bg.color = TileArt.Ivory;
            float lift = id == sel ? 22 : fits ? 8 : 0;
            bg.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(w, h), new Vector2(x0 + i * (w + gap), lift));
            var face = Ui.Picture(bg.transform, "Face", TileArt.FaceTexture(Domino.Tiles[id][0], Domino.Tiles[id][1]));
            face.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(h - 6 * w / 44f, w - 6 * w / 44f), Vector2.zero);
            face.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
            if (v.MyTurn && !fits) { bg.color = new Color(0.62f, 0.6f, 0.55f); face.color = new Color(0.65f, 0.65f, 0.65f); }
            // the tiles you can play glow gold
            if (fits || id == sel)
            {
                var e1 = Ui.Ring(bg.transform, new Color(1f, 0.84f, 0.3f, 1f)); e1.sprite = Ui.RingThick; e1.rectTransform.Fill(-2);
                var e2 = Ui.Ring(bg.transform, new Color(1f, 0.78f, 0.25f, 0.45f)); e2.sprite = Ui.RingThick; e2.rectTransform.Fill(-6);
            }
            var b = bg.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => app.TapTile(id));
            // drag it onto the table, next to the end it should go on; or along your hand, to sort your tiles
            var drag = bg.gameObject.AddComponent<UiDrag>();
            drag.home = handBar;
            drag.onHome = p => MoveInHand(id, p, x0, w + gap);
            if (fits)
            {
                drag.onDrop = p => app.DropTile(id, p);
                drag.onBegin = () => app.dominoTable.Hint(id);
                drag.onEnd = () => app.dominoTable.ClearHint();
            }
        }
    }

    /// A tile let go along your hand: it moves to the place it was dropped at.
    void MoveInHand(int id, Vector2 screen, float x0, float step)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(handBar, screen, null, out var local)) return;
        // (the hand bar's pivot is its bottom middle: x counts from the middle)
        float x = local.x + handBar.rect.width * (handBar.pivot.x - 0.5f);
        int to = Mathf.Clamp(Mathf.RoundToInt((x - x0) / step), 0, handOrder.Count - 1);
        int from = handOrder.IndexOf(id);
        if (from < 0 || from == to) return;
        handOrder.RemoveAt(from); handOrder.Insert(to, id);
        Sfx.Tap();
        handKey = "";
        app.RedrawTable();
    }

    void Update()
    {
        Orient();
        MovePicker();
        if (queuePanel.gameObject.activeSelf)
        {
            float left = botsAtLocal - Time.time;
            queueText.Set(left > 0 ? Loc.T("الكمبيوتر هيدخل يلعب بعد ") + Mathf.CeilToInt(left) + Loc.T(" ث") : Loc.T("بندوّر على لاعبين…"));
            queueSpin.rectTransform.localRotation = Quaternion.Euler(0, 0, Time.time * 300f);
        }
        var v = app.view;
        if (!hud.gameObject.activeSelf || v == null) return;
        // whose turn, and the time left
        float ms = (float)(v.turnEndsAt - app.ServerNow());
        bool timed = v.phase == "play" && v.turnMs > 0 && v.turnEndsAt > 0;
        turnChip.gameObject.SetActive(v.phase == "play" && !string.IsNullOrEmpty(turnText.text));
        timerFill.fillAmount = timed ? Mathf.Clamp01(ms / (float)v.turnMs) : 1;
        bool hurry = timed && ms < 5000;
        timerFill.color = hurry ? new Color(1f, 0.36f, 0.3f) : v.MyTurn ? new Color(0.24f, 0.9f, 0.36f) : new Color(0.55f, 0.75f, 1f, 0.9f);
        turnPill.gameObject.SetActive(!string.IsNullOrEmpty(turnText.text));
        int secs = timed ? Mathf.Max(0, Mathf.CeilToInt(ms / 1000f)) : -1;
        timerSecs.text = secs < 0 ? "" : secs < 100 ? secs.ToString() : secs / 60 + ":" + (secs % 60).ToString("00");
        int ts = secs >= 100 ? 15 : 20; if (timerFont != ts) { timerFont = ts; timerSecs.fontSize = ts; }
        // the last five seconds of your turn: a beep at five, a tick each second after
        if (v.MyTurn && secs >= 1 && secs <= 5 && secs != lastBeep) { if (secs == 5) { Sfx.Alert(); Sfx.Buzz(); } else Sfx.Tick(); }
        lastBeep = v.MyTurn ? secs : -1;
        timerSecs.color = hurry ? new Color(1f, 0.55f, 0.45f) : Color.white;
        turnChipBg.color = v.MyTurn ? new Color(0.22f, 0.03f, 0.065f, 0.97f) : new Color(0.13f, 0.02f, 0.04f, 0.9f);
        // your turn just started: a chime, a short buzz, and the timer pulses gold three times
        bool mine = v.MyTurn && v.phase == "play" && !app.Watching;
        if (mine && !wasMyTurn) { turnPulseAt = Time.time; Sfx.Chime(); Sfx.Buzz(); }
        wasMyTurn = mine;
        float pk = Time.time - turnPulseAt;
        float pulse = pk >= 0 && pk < 1.5f ? Mathf.Abs(Mathf.Sin(pk / 1.5f * Mathf.PI * 3)) * (1 - pk / 1.5f) : 0;
        if (turnGlow != null) turnGlow.color = new Color(1f, 0.8f, 0.3f, pulse * 0.85f);
        if (hurry && v.MyTurn) turnChip.localScale = Vector3.one * (1 + 0.04f * Mathf.Sin(Time.time * 12));
        else turnChip.localScale = Vector3.one * (1 + 0.12f * pulse);
        LayTurn(v);
        Tags(v);
        Takes(v);
        // names over the players
        var table = app.dominoTable;
        var cam = app.cafe.cam;
        for (int pos = 0; pos < 4; pos++)
        {
            int seat = table.posToSeat[pos];
            bool show = (pos > 0 || v.you < 0) && seat >= 0 && seat < v.seats.Count && v.seats[seat] != null && !OneOnOne(v) && upright;   // (sideways: the panel down the left says it all)
            seatTagBg[pos].gameObject.SetActive(show);
            if (!show) continue;
            var s = v.seats[seat];
            var sp = cam.WorldToScreenPoint(table.HeadOfSeat(seat));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var local);
            var rt = seatTagBg[pos].rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            // on screen, and clear of the top bar
            float halfH = root.rect.height / 2, halfW = root.rect.width / 2;
            local.y = Mathf.Min(local.y, halfH - 100); local.x = Mathf.Clamp(local.x, -halfW + 92, halfW - 154);   // clear of the scores bar, the screen edge and the mic / chat / sound buttons on the right
            // a board (ludo, chess, tawla) or the domino table fills the middle: the names go to the screen's sides
            // instead of over it, where they would hide tiles and catch the taps meant for the glowing spots
            if (!App.CardGame(v.game) && upright)
            {
                // held upright (ludo): two across the top under the scores, one at the bottom right (you are bottom left)
                if (pos == 3) local = new Vector2(-halfW + 96, halfH - 150);
                else if (pos == 2) local = new Vector2(v.seats.Count == 2 ? 0 : halfW - 96, halfH - 150);
                else if (pos == 1) local = new Vector2(halfW - 96, -halfH + 150);
            }
            else if (!App.CardGame(v.game))
            {
                if (pos == 2) local = new Vector2(-halfW + 94, halfH - 100);
                else if (pos == 1) local = new Vector2(halfW - 154, -halfH * 0.25f);
                else if (pos == 3) local = new Vector2(-halfW + 94, -halfH * 0.5f);
            }
            rt.anchoredPosition = local;
            // the name; under it, online (or the computer, or coming back), and the tiles or cards they hold (or their clock)
            seatTags[pos].Set(NameOf(v, seat));
            string status; Color sc;
            if (s.bot) { status = Loc.T("كمبيوتر"); sc = new Color(0.75f, 0.85f, 1f); }
            else if (s.back > 0) { status = Loc.T("بيرجع") + " " + Mathf.Max(0, Mathf.CeilToInt((float)((s.back - app.ServerNow()) / 1000))) + Loc.T("ث"); sc = new Color(1f, 0.75f, 0.35f); }
            else if (s.away) { status = Loc.T("الكمبيوتر بيلعب مكانه"); sc = new Color(1f, 0.75f, 0.35f); }
            else { status = Loc.T("أونلاين"); sc = Ui.OnlineGreen; }
            seatStatus[pos].Set(status); seatStatus[pos].color = sc;
            seatDot[pos].gameObject.SetActive(!s.bot); seatDot[pos].color = sc;
            seatCpu[pos].gameObject.SetActive(s.bot);
            bool clock = v.Board && v.clocks != null;
            seatCount[pos].text = clock ? Clock(v, seat) : v.Board ? "" : s.count.ToString();
            seatCountIcon[pos].gameObject.SetActive(!v.Board);
            if (seatCountIcon[pos].texture.name != (App.CardGame(v.game) ? "g_cards" : "t_domino")) seatCountIcon[pos].texture = Menus.Icon(App.CardGame(v.game) ? "g_cards" : "t_domino");
            if (clock) seatCount[pos].rectTransform.sizeDelta = new Vector2(48, 18);
            string fk = s.ch + "|" + s.photo;
            if (fk != seatFaceKey[pos])
            {
                seatFaceKey[pos] = fk;
                seatFace[pos].texture = Menus.Face(s.ch); seatFace[pos].uvRect = new Rect(0, 0, 1, 1);
                Photo.Into(seatFace[pos], s.photo);
            }
            string tid = s.bot ? null : s.title;
            if (tid != seatTitleId[pos] || seatTitleVer[pos] != Titles.Version || (seatTitle[pos] == null && !string.IsNullOrEmpty(tid)))
            {
                if (seatTitle[pos] != null) Destroy(seatTitle[pos].gameObject);
                seatTitleId[pos] = tid; seatTitleVer[pos] = Titles.Version;
                seatTitle[pos] = Titles.Badge(seatTagBg[pos].transform, tid, 10);
                if (seatTitle[pos] != null) seatTitle[pos].Place(new Vector2(0.5f, 0), new Vector2(0.5f, 1), seatTitle[pos].sizeDelta, new Vector2(0, -3));
            }
            bool active = v.phase == "play" && v.turn == seat;
            if (seatHalo[pos].activeSelf != active) seatHalo[pos].SetActive(active);
        }
    }
}
