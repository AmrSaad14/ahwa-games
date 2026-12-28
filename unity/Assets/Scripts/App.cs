// Board Battles in Unity: starts by itself (no scene setup needed), shows the splash, builds the café,
// connects to the game server, puts the home menu over the café floor, and runs the domino game.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public class App : MonoBehaviour
{
    public static App I;
    public Net net;
    public Cafe cafe;
    public DominoTable dominoTable;
    public GameUi game;
    public Menus menus;
    public BoardGame boardGame;
    public EstimationTable estimationTable;
    /// The card game (estimation): drawn flat over the table, its computer players on the server.
    public static bool CardGame(string g) => g == "estimation";
    public Voice voice;
    public TableView view;
    Dictionary<string, object> user;
    double serverOffset;            // server clock minus ours (ms)
    int sel = -1; List<char> choose;
    string lastMode = "ffa2"; int lastStake;
    bool searching;
    int tilesOnTable;
    string leftTableId = "";
    OfflineGame offline;
    string reportedPractice = "";
    bool boardDragging, boardPinched; Vector2 boardDragFrom;            // a practice game played on the phone, with no server

    // the home menu
    Canvas ui, toastCanvas;
    Text nameText, coinsText, statusText, toastText, levelText;
    GameObject levelBox;
    RectTransform playNow, meCard, pillsRoot, gamesRow, firstHint, xpFill;
    RawImage playGlow, playIcon; Text playSub;
    readonly Dictionary<string, (RectTransform r, Text t, RawImage dot)> pills = new Dictionary<string, (RectTransform, Text, RawImage)>();
    readonly Dictionary<string, int> playing = new Dictionary<string, int>();
    /// Your card on the home screen (name, coins, level): the friends and collection buttons sit in it too.
    public RectTransform MeCard => meCard;
    /// The first-open look round the café is on (nothing pops up over it).
    public bool Touring { get; private set; }
    CanvasGroup homeGroup, toastGroup;
    float toastUntil;

    /// The games on the home list: the café's five tables.
    public static readonly string[] HomeGames = { "domino", "tawla", "chess", "ludo", "estimation" };
    public static readonly Dictionary<string, string> GameNames = new Dictionary<string, string>
    {
        ["domino"] = "دومينو", ["tawla"] = "طاولة", ["chess"] = "شطرنج", ["ludo"] = "لودو", ["estimation"] = "استيميشن",
    };

    /// A game's name (older games, no longer offered, by their own name).
    public static string GameName(string g) => g != null && GameNames.TryGetValue(g, out var n) ? n : g == "basra" ? "بصرة" : g == "tarneeb" ? "طرنيب" : g == "konkan" ? "كونكان" : g ?? "";

    /// Test mode (GitHub's desktop build, "-shots"): records the run as video frames plus a few stills, then quits.
    public static readonly bool Recording = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-shots") >= 0;
    /// Store film ("-shots -storefilm"): the store listing's gameplay video, recorded at 30 frames a second
    /// (StoreFilmRun): the café, then real games of dominoes, tawla, chess and ludo against the computer.
    public static readonly bool StoreFilm = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-storefilm") >= 0;
    public static int RecordFps => StoreFilm ? 30 : 12;
    static string ShotDir => Path.Combine(Directory.GetCurrentDirectory(), "shots");
    // a still is a copy of the video frame it was asked on (Unity takes one screenshot per frame)
    static readonly List<(int frame, string name)> stills = new List<(int, string)>();
    /// A still of this moment. Past the video's length (the frames stop), the screen is captured on its own instead.
    public static void Still(string name)
    {
        if (I == null) return;
        if (Loc.En) ArabicCheck(name);
        if (I.frame < RecordFps * 330 && !QuickShots) stills.Add((I.frame, name));   // (taken from the film later; quick shots: no film)
        else ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, name));
    }
    int frame; bool recordOn = true;

    /// Test runs: in English, every piece of text on screen that is still in Arabic goes to the log ("[ar-in-en]"),
    /// with where it is, so nothing is missed (players' own names aside).
    public static void ArabicCheck(string where)
    {
        foreach (var t in FindObjectsByType<Text>(FindObjectsSortMode.None))
            if (t.isActiveAndEnabled && HasArabic(t.text)) Debug.Log("[ar-in-en] " + where + " | " + PathOf(t.transform) + " | " + t.text.Replace("\n", " "));
        foreach (var m in FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
            if (m.gameObject.activeInHierarchy && HasArabic(m.text)) Debug.Log("[ar-in-en] " + where + " | " + PathOf(m.transform) + " | " + m.text);
    }
    static bool HasArabic(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        foreach (char c in s) if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\uFB50' && c <= '\uFEFC')) return true;
        return false;
    }
    static string PathOf(Transform t) { var p = t.name; for (var q = t.parent; q != null && p.Length < 120; q = q.parent) p = q.name + "/" + p; return p; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (I != null) return;
        var go = new GameObject("Board Battles");
        DontDestroyOnLoad(go);
        go.AddComponent<App>();
    }

    void Awake()
    {
        I = this;
        CrashReport.Begin();   // (did the game close by itself last time?)
        gameObject.AddComponent<Updater>();   // the forced update (Play's in-app update, or the server's minimum)
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        // either way round in landscape: the game turns with the phone (camera on the left or the right)
        Screen.autorotateToLandscapeLeft = true; Screen.autorotateToLandscapeRight = true;
        Screen.autorotateToPortrait = false; Screen.autorotateToPortraitUpsideDown = false;
        Screen.orientation = ScreenOrientation.AutoRotation;
        TurnWithPhone();
        QualitySettings.shadowDistance = 60;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowResolution = ShadowResolution.High;
        QualitySettings.antiAliasing = 4;            // smooth edges
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
        // recording: game time steps a fixed amount per frame however slow the test machine draws, so the video plays smoothly
        if (Recording) { if (!QuickShots) Time.captureFramerate = RecordFps; Directory.CreateDirectory(Path.Combine(ShotDir, "frames")); }   // (quick shots: real time, no film)
    }

    void LateUpdate()
    {
        if (Recording && recordOn && frame < RecordFps * 330) ScreenCapture.CaptureScreenshot(Path.Combine(ShotDir, "frames", $"f{frame++:D4}.png"));
    }

    IEnumerator Start()
    {
        var splash = gameObject.AddComponent<Splash>();
        splash.Show();
        yield return null;   // let the splash draw its first frame before the heavy loading

        float tBuild = Time.realtimeSinceStartup;
        // load the big pieces (the room, the table, the six regulars) in the background while the splash plays;
        // once loaded, the building below finds them at once instead of freezing the screen
        var loads = new List<ResourceRequest> { Resources.LoadAsync<GameObject>("Art/cafe"), Resources.LoadAsync<GameObject>("Art/MainTable") };
        if (!Perf.Lowest) foreach (var n in DominoTable.CharNames) loads.Add(Resources.LoadAsync<GameObject>("People/" + n));   // the cheapest phones skip them
        var kept = new List<Object>();
        foreach (var r in loads) { while (!r.isDone) { splash.Progress(0.75f * Loaded(loads)); yield return null; } kept.Add(r.asset); }
        Debug.Log($"[app] assets loaded in {Time.realtimeSinceStartup - tBuild:0.0} s");
        cafe = new GameObject("Cafe").AddComponent<Cafe>();
        splash.Progress(0.8f);
        yield return cafe.BuildSteps();
        splash.Progress(0.95f);
        Debug.Log($"[app] café built in {Time.realtimeSinceStartup - tBuild:0.0} s");
        Perf.Apply();
        Music.Begin();
        yield return null;
        dominoTable = new GameObject("Domino").AddComponent<DominoTable>();
        dominoTable.Init(cafe);
        dominoTable.Show(false);
        boardGame = gameObject.AddComponent<BoardGame>();
        boardGame.Init(this);
        estimationTable = gameObject.AddComponent<EstimationTable>();
        estimationTable.Init(this);
        voice = gameObject.AddComponent<Voice>();
        voice.Init(this);
        BuildHome();
        menus = gameObject.AddComponent<Menus>();
        menus.Build(this, homeGroup.GetComponent<RectTransform>());
        Loc.Changed += () => { SetStatus(net != null && net.Online); if (user != null) ShowXp(user); Redraw(); SendPushToken(); myTitleId = null; ShowMyTitle(); };
        game = gameObject.AddComponent<GameUi>();
        game.Build(this);

        FreshInstall = string.IsNullOrEmpty(PlayerPrefs.GetString("ahwa.token", ""));   // no saved sign-in on this phone
        SetNewbie(FreshInstall && !Recording && !AdFilm.Any && PlayerPrefs.GetInt("home.played", 0) == 0);
        net = new Net();
        net.OnMessage += OnMessage;
        net.OnOnline += SetStatus;
        net.OnReplaced += () => Toast(Loc.T("حسابك اتفتح على موبايل تاني"), 6f);
        if (!AdFilm.Any)   // filming the advert: no server, no ads, nothing popping up over the café
        {
            net.Start();
            Push.Begin();
            Growth.CheckReferrer();
        }

        splash.Ready();
        while (!splash.Opened) yield return null;
        cafe.Entrance();
        if (AdFilm.On) { gameObject.AddComponent<AdFilm>().Begin(this); yield break; }
        if (AdFilm.Salon) { gameObject.AddComponent<AdSalon>().Begin(this); yield break; }
        // a new player's first open: a short look round the café first, then the home screen
        if (newbie && !Recording)
        {
            Touring = true;
            Toast(Loc.T("أهلاً بيك في القهوة!"), 3f);
            yield return cafe.Tour();
            Touring = false;
            if (user != null) menus?.OnUser(user);   // what waited for the tour to end (the sign-in offer)
        }
        StartCoroutine(FadeIn(homeGroup, 0.6f));
        Ads.Begin();

        Perf.LogMemory("home");
        if (Recording) StartCoroutine(StoreFilm ? StoreFilmRun() : QuickShots ? QuickGameShots() : Shots());
    }

    /// A practice game against the computer is running on the phone.
    public bool Practicing => offline != null;
    /// A practice game against the computer (on the phone, or the card game's on the server): no drinks, no stakes.
    public bool PracticeGame => offline != null || serverPractice;
    bool serverPractice;
    /// The first-game guide: an easy practice game of dominoes with hints, for a new player (its reward once).
    bool guided; int guideHints;

    /// The first practice game of each game teaches it, a step on each of your first turns.
    static readonly Dictionary<string, string[]> Guides = new Dictionary<string, string[]>
    {
        ["domino"] = new[] { "دورك! دوس على حجر بينوّر عشان تلعبه", "الحجر لازم رقمه يكون زي رقم طرف من الطرفين", "مفيش حجر يركب؟ اسحب من الكومة", "اللي يخلّص حجارته الأول يكسب نقط الباقيين" },
        ["tawla"] = new[] { "دورك! دوس على الزهر عشان ترمي", "دوس على قشاط بينوّر، وبعدين على المكان اللي عايز تروحه", "قشاط لوحده ممكن يتضرب: خلّي قشاطين مع بعض عشان تحميهم", "لما تجمّع قشاطك كله في آخر ربع، طلّعه برة. اللي يطلّع الأول يكسب" },
        ["chess"] = new[] { "دورك! دوس على قطعة من قطعك عشان تشوف هتروح فين", "دوس على مربع من اللي بينوّروا عشان تحرّك القطعة", "خلّي بالك على الملك: لو اتحاصر من غير مهرب تبقى كش مات", "كل لاعب ليه ساعة: لو وقتك خلص تخسر" },
        ["estimation"] = new[] { "اطلب كام لمّة هتاخدها وإيه الطرنيب (♣ ♦ ♥ ♠ صن)، أو قول باص", "اللي طلب أعلى بيبدأ، والباقيين يقولوا كل واحد هياخد كام: المجموع ماينفعش يبقى ١٣", "لازم تنزل من نفس النوع اللي نزل الأول لو معاك. الورق اللي ينفع ينزل واقف", "خد بالظبط اللي قلته عشان تكسب نقط. بعد ٥ أدوار الأعلى نقط يكسب" },
        ["ludo"] = new[] { "دورك! دوس على الزهر عشان ترمي", "لازم تجيب ٦ عشان تطلّع قطعة من البيت", "دوس على القطعة اللي عايز تحرّكها", "لو وقفت على قطعة منافس بترجّعها البيت. وصّل قطعك الأربعة الأول عشان تكسب" },
    };
    int guideStep; string guideGame;
    void GameGuide(TableView v)
    {
        // practice on the phone, or a card game (those practise on the server) played just for fun
        if (v == null || (offline == null && !(CardGame(v.game) && v.stake == 0)) || !Guides.TryGetValue(v.game, out var steps)) return;
        if (UnityEngine.PlayerPrefs.GetInt("guide." + v.game, 0) == 1) return;
        if (guideGame != v.id) { guideGame = v.id; guideStep = 0; }
        if (guideStep >= steps.Length) return;
        Toast(Loc.T(steps[guideStep++]), 4.5f);
        if (guideStep >= steps.Length && CardGame(v.game)) { PlayerPrefs.SetInt("guide." + v.game, 1); PlayerPrefs.Save(); }
    }
    public void StartGuide()
    {
        guided = true; guideHints = 0;
        OfflineGame.Level = 0;
        PlayerPrefs.SetInt("guideOffered", 1);
        Practice("ffa2");
    }
    /// Ends a practice game (a tournament match or a friend's room is waiting).
    public void StopPractice() { offline = null; if (view != null) ExitGame(); }
    bool pumping;   // the table message being handled comes from the practice game, not the server

    /// One tap from the friends list: a room for the two of you (in the game you play most) and an invitation.
    public void InviteFriend(string id, string game = null)
    {
        if (!CanPlayOnline()) return;
        if (net == null || !net.Online) { Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
        if (offline != null) StopPractice();
        string g = game ?? LastGame;
        string mode = PlayerPrefs.GetString("mode." + g, GameUi.GameModes[g][0].mode);
        Send(new Dictionary<string, object> { ["t"] = "invite", ["id"] = id, ["mode"] = mode });
        Toast(Loc.T("الدعوة اتبعتت، استنى صاحبك في الغرفة"));
    }

    // called from Java (BBExtras): who invited this install, and the review card closing
    public void OnReferrer(string value) => Growth.OnReferrer(value);
    public void OnReview(string value) { Debug.Log("[review] " + value); }
    /// Your picture from the phone's photo picker (BBPhotoPick.java): a small square JPEG, sent to the server.
    public void OnPhotoPicked(string value)
    {
        if (string.IsNullOrEmpty(value)) return;   // they changed their mind
        if (value == "error") { Toast(Loc.T("الصورة دي مش هينفع، جرّب صورة تانية")); return; }
        Send(new Dictionary<string, object> { ["t"] = "photo", ["jpeg"] = value });
        Toast(Loc.T("صورتك اتحطت"));
    }
    public void OnPurchase(string value) => Billing.OnPurchase(value);
    public void OnBillingError(string value) => Billing.OnError(value);

    void SetStatus(bool on) { RefreshPlayNow(); statusText.Set(on ? Loc.T("متصل") : Loc.T("جاري الاتصال…")); statusText.color = on ? new Color(0.55f, 0.85f, 0.5f) : Ui.GoldLight; }

    public static double LocalMs() => (System.DateTime.UtcNow - new System.DateTime(1970, 1, 1)).TotalMilliseconds;
    public double ServerNow() => LocalMs() + serverOffset;

    void Update()
    {
        net?.Pump();
        PumpOffline();
        if (playNow != null)
        {
            // the big button steps aside while a game's choices are open (they have their own "quick play")
            bool showPlay = game == null || (!game.PickerOpen && near < 0.4f);
            playIn = showPlay ? Mathf.MoveTowards(playIn, 1, Mathf.Min(Time.unscaledDeltaTime, 1 / 30f) / 0.32f) : 0;
            if (playNow.gameObject.activeSelf != showPlay) { playNow.gameObject.SetActive(showPlay); if (playGlow != null) playGlow.gameObject.SetActive(showPlay); }
        }
        if (playNow != null && view == null)
        {
            float beat = Mathf.Sin(Time.time * 3.2f);
            playNow.localScale = Vector3.one * (1 + 0.035f * beat) * Mathf.LerpUnclamped(0.6f, 1, Ui.Back(playIn));
            if (playGlow != null) { playGlow.color = new Color(1f, 0.75f, 0.3f, 0.32f + 0.2f * beat); playGlow.rectTransform.localScale = Vector3.one * (1 + 0.07f * beat); }
            if (newbie && firstHint != null) firstHint.anchoredPosition = new Vector2(PlayX, 92 + 5 * Mathf.Abs(Mathf.Sin(Time.time * 2.6f)));
        }
        UpdatePills();
        HomePicture();
        if (Input.GetKeyDown(KeyCode.Escape) && menus != null && menus.IsOpen) { menus.Close(); return; }   // Android's back button
        if (menus != null && menus.IsOpen) return;
        if (toastGroup != null) toastGroup.alpha = Mathf.MoveTowards(toastGroup.alpha, Time.time < toastUntil ? 1 : 0, Time.deltaTime * 4);
        // at a game: on the board's top edge (never over the tiles played); elsewhere a little above the middle
        if (toastGroup != null)
        {
            var tr = (RectTransform)toastGroup.transform; var tc = (RectTransform)toastCanvas.transform;
            var want = view != null && view.phase != "lobby" ? new Vector2((Cafe.PanelSide - Cafe.RailSide) / 2, tc.rect.height / 2 - 27) : new Vector2(0, 60);
            if (tr.anchoredPosition != want) tr.anchoredPosition = want;
        }
        // at a game, a touch counts when the finger lifts: two fingers on the screen are a zoom, never a move
        if (Input.touchCount >= 2) boardPinched = true;
        if (boardDragging && Input.GetMouseButtonUp(0))
        {
            boardDragging = false;
            if (view != null && !boardPinched && cafe != null && cafe.ready)
            {
                Vector2 up = Input.mousePosition;
                if (view.Board)
                {
                    // chess, tawla, ludo: the board works out what you tapped; dragged somewhere else, the piece goes there
                    boardGame.Tap(boardDragFrom);
                    if ((up - boardDragFrom).magnitude > Screen.height * 0.04f) boardGame.Drop(up);
                }
                else if ((up - boardDragFrom).magnitude < Screen.height * 0.04f)
                {
                    // at the table: a glowing spot picks the end for the chosen tile
                    var ray = cafe.cam.ScreenPointToRay(boardDragFrom);
                    if (Physics.Raycast(ray, out var hit, 200f))
                    {
                        var g = hit.collider.GetComponent<GhostEnd>();
                        if (g != null) PlayEnd(g.end);
                    }
                }
            }
        }
        // on the café floor: a tap on a table picks its game; a tap anywhere else (not a drag or a pinch) zooms back
        // out to the whole café
        if (view == null && cafe != null && cafe.ready && homeTapping)
        {
            if (Input.touchCount >= 2) homeTapPinched = true;
            if (Input.GetMouseButtonUp(0))
            {
                homeTapping = false;
                Vector2 up = Input.mousePosition;
                if (!homeTapPinched && (up - homeTapFrom).magnitude < Screen.height * 0.04f)
                {
                    var t = TableUnder(homeTapFrom);
                    if (t != null) Pick(t);
                    else if (picked != null) Unpick();
                }
            }
        }
        if (Touring) return;   // (a tap only cuts the first look round short)
        if (cafe == null || !cafe.ready || !Input.GetMouseButtonDown(0) || OverUi()) return;
        if (view != null)
        {
            boardDragFrom = Input.mousePosition; boardDragging = true; boardPinched = Input.touchCount >= 2;
            return;
        }
        homeTapFrom = Input.mousePosition; homeTapping = true; homeTapPinched = Input.touchCount >= 2;
    }
    Vector2 homeTapFrom; bool homeTapping, homeTapPinched;

    /// Back to the whole café: the game's choices close and the camera pulls out.
    public void Unpick()
    {
        picked = null;
        game.HidePicker();
        cafe.Focus(null);
        Sfx.Tap();
    }

    /// Is the finger (or mouse) on a button or panel? On a phone each touch has its own pointer id, so the plain
    /// check (the mouse's) is never true there and taps on menus went through to the café behind them.
    static float Loaded(List<ResourceRequest> l) { float p = 0; foreach (var r in l) p += r.progress; return p / Mathf.Max(1, l.Count); }

    static bool OverUi()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null) return false;
        if (es.IsPointerOverGameObject()) return true;
        for (int i = 0; i < Input.touchCount; i++) if (es.IsPointerOverGameObject(Input.GetTouch(i).fingerId)) return true;
        return false;
    }

    void OnApplicationQuit() { CrashReport.SetMark(false); net?.Stop(); }

    /// Back in the app (after a call, the home screen…): reconnect right away; the server puts you back in your game.
    void OnApplicationPause(bool paused) { CrashReport.SetMark(!paused); if (!paused) { net?.Resume(); if (upright != 1) TurnWithPhone(); } }

    /* ---------- push reminders (Push.cs) ---------- */

    // called from Java (BBPush / BBMessagingService) on this object, "Board Battles"
    public void OnPushToken(string token) { Push.Token = token; Debug.Log("[push] token ready"); SendPushToken(); }
    public void OnPushError(string e) { Debug.Log("[push] " + e); }
    public void OnAdEvent(string e) => Ads.OnEvent(e);
    // the iPhone's own answers (Plugins/iOS/BBNative.mm)
    public void OnTracking(string status) => Ads.OnTracking(status);
    public void OnAuthLink(string url) { if (!string.IsNullOrEmpty(url)) menus?.OpenLink(url); }
    public void OnAppleSignIn(string value) => menus?.OnAppleSignIn(value);
    public void OnMic(string value) { Debug.Log("[voice] microphone " + (value == "1" ? "allowed" : "refused")); }
    string sentPushToken;
    void SendPushToken()
    {
        if (string.IsNullOrEmpty(Push.Token) || net == null || !net.Online || user == null) return;
        string key = Push.Token + (Loc.En ? "en" : "ar");
        if (key == sentPushToken) return;
        sentPushToken = key;
        net.Send(new Dictionary<string, object> { ["t"] = "pushToken", ["token"] = Push.Token, ["lang"] = Loc.En ? "en" : "ar", ["platform"] = Push.Token.StartsWith("apns:") ? "ios" : "android" });
    }

    void OnMessage(Dictionary<string, object> m)
    {
        menus?.OnMessage(m);
        switch (m.Str("t"))
        {
            case "config":
                ApplyConfig(m);
                break;
            case "welcome":
                guestsOnline = m.Bool("guestsOnline");
                ApplyConfig(m.Obj("config"));
                voice.ice.Clear();
                foreach (var o in m.Arr("ice") ?? new List<object>()) if (o is Dictionary<string, object> d) voice.ice.Add(d);
                sentPushToken = null;   // (a new connection, maybe a different account)
                CrashReport.Flush(this);
                goto case "user";
            case "user":
                user = m.Obj("user");
                SendPushToken();
                if (user != null)
                {
                    nameText.Set(user.Str("name"));
                    coinsText.text = ((long)user.Num("coins")).ToString("N0");
                    if (user.Num("level") > 0) { levelBox.SetActive(true); levelText.Set(Loc.T("مستوى") + " " + (int)user.Num("level")); ShowXp(user); }
                    // someone who has played before (a new phone, the app's data cleared, an account they signed in to)
                    // gets the whole café at once
                    if (newbie && (SignedIn || user.Num("level") > 1 || user.Num("games") > 0 || user.Num("xp") > 0)) { PlayedOnce(); SetNewbie(false); }
                    var ev = user.Obj("event");
                    cafe.Ramadan = ev != null && ev.Str("kind") == "ramadan";
                    RefreshPlayNow();
                    ShowMyTitle();
                    menus?.OnUser(user);
                    Debug.Log($"[app] signed in as {user.Str("name")} with {user.Num("coins")} coins");
                }
                break;
            case "lobby":
                playing.Clear();
                var pl = m.Obj("playing");
                if (pl != null) foreach (var kv in pl) playing[kv.Key] = (int)System.Convert.ToDouble(kv.Value);
                break;
            case "rtc":
                voice.OnSignal((int)m.Num("from", -1), m.Obj("data"));
                break;
            case "queue":
                searching = m.TryGetValue("mode", out var md) && md is string;
                game.ShowQueue(searching ? m : null);
                break;
            case "table":
                var vm = m.Obj("view");
                if (vm == null) break;
                var v = TableView.Parse(vm);
                if (v.id == leftTableId) break;   // a late message from a table you just left: it doesn't pull you back in
                Watching = m.Bool("watch");      // someone else's game, as an onlooker
                // a table from the server (a tournament match, a friend's room) ends a practice game on the phone
                if (!pumping && offline != null) { offline = null; view = null; }
                if (view == null || view.id != v.id) Debug.Log($"[app] table {v.game} {v.mode} {v.phase} {v.id.Substring(0, Mathf.Min(6, v.id.Length))} (was {(view == null ? "none" : view.game + " " + view.id.Substring(0, Mathf.Min(6, view.id.Length)))})");
                serverOffset = v.now - LocalMs();
                if (view == null) EnterGame();
                // the choice of end only lasts while it's still your turn and the tile is still in hand
                if (!v.MyTurn || !v.hand.Contains(sel)) { sel = -1; choose = null; }
                // a tile going down clacks; your turn chimes (and buzzes the phone)
                int tilesNow = v.line.Empty ? 0 : 1 + v.line.L.Count + v.line.R.Count;
                if (view != null && tilesNow > tilesOnTable) Sfx.Slap();
                if (v.MyTurn && v.phase == "play" && (view == null || !view.MyTurn)) { Sfx.Chime(); Sfx.Buzz(); }   // no tips during a game
                tilesOnTable = tilesNow;
                cafe.SetGameKind(v.game);   // each board framed its own way
                Upright(false);   // every game, ludo too, is played with the phone sideways
                view = v;
                Redraw();
                break;
            case "left":
                Debug.Log("[app] left the table" + (view != null ? " (" + view.game + " " + view.phase + ")" : ""));
                if (Watching) { Watching = false; ExitGame(); break; }
                if (view != null && view.phase == "mend") { view = null; break; }   // the result stays up until you choose
                ExitGame();
                break;
            case "emote":
                ShowEmote((int)m.Num("seat", -1), m.Str("k"));
                break;
            case "served":
            {
                // someone at the table ordered a drink: the waiter brings it to their place
                int seat = (int)m.Num("seat", -1); string k = m.Str("k");
                if (view == null || seat < 0 || seat >= view.seats.Count || string.IsNullOrEmpty(k)) break;
                dominoTable.Serve(seat, k);
                var who = view.seats[seat];
                if (seat == view.you) Toast(Loc.T("الجرسون جايبلك") + " " + Skins.Name(k));
                else if (who != null) Toast(who.name + " " + Loc.T("طلب") + " " + Skins.Name(k));
                break;
            }
            case "doubled":
                // the ad after a win was watched: the winnings again
                Sfx.Coins(); Sfx.Chime();
                Toast(Loc.T("اتضاعف مكسبك!") + "  +" + Loc.Short((long)m.Num("coins")) + " " + Loc.T("كوين"), 3f);
                game.HideDouble();
                break;
            case "payout":
                game.ShowPayout(m.Str("kind"), m.Num("delta"), m.Num("double"));
                if (m.Num("boost") > 0)
                {
                    // a double-win boost was on: the winnings again
                    Sfx.Coins(); Sfx.Chime();
                    int bl = (int)m.Num("boostLeft");
                    Toast("×2  +" + Loc.Short((long)m.Num("boost")) + " " + Loc.T("كوين") + "  ·  " + (bl > 0 ? (Loc.En ? bl + " matches left" : "فاضل " + bl + " ماتشات") : Loc.T("المضاعف خلص")), 3.5f);
                }
                break;
            case "vipGift":
                Sfx.Chime();
                Toast(Loc.T("VIP: مضاعف الكوينز بتاع الأسبوع ده في المخزن"), 3.5f);
                break;
            case "boostOn":
                Sfx.Chime();
                Toast(Loc.T("المضاعف شغّال! الكوينز اللي تكسبها هتتضاعف") + "  ·  " + (int)m.Num("left") + " " + Loc.T("ماتشات"), 3.5f);
                break;
            case "bought":
                Billing.OnBought(m);
                break;
            case "buyFailed":
                Billing.OnFailed(m);
                break;
            case "titles":
                // the titles catalog (designs), from the server; the dashboard can change it any time
                Titles.Set(m.Arr("list"));
                myTitleId = null; ShowMyTitle();
                break;
            case "titleWon":
            {
                var t = Titles.Get(m.Str("id"));
                if (t != null) FacebookEvents.Achievement(t.id);
                if (t != null && view == null && menus != null) menus.ShowCard(Loc.T("مبروك!"), Loc.T("بقيت") + " «" + t.Name + "» " + Loc.T("الشهر ده كله"), t.id, true);
                else if (t != null) Toast(Loc.T("مبروك! بقيت") + " «" + t.Name + "» " + Loc.T("الشهر ده كله"), 8f);
                Sfx.Coins();
                break;
            }
            case "mustUpdate":
                // this version is below the minimum the dashboard set: the update dialog
                Updater.Need();
                break;
            case "notice":
                // a message from the team (the dashboard): a notice, a gift, maintenance
                Toast(m.Str("text"), 7f);
                Sfx.Chime();
                break;
            case "err":
                if (m.Str("code") == "banned")
                {
                    var why = m.Str("reason");
                    Toast(Loc.T("حسابك اتقفل") + (string.IsNullOrEmpty(why) ? "" : ": " + why), 12f);
                    net?.Stop();   // no reconnecting
                    break;
                }
                if (m.Str("code") == "sign_in_required")
                {
                    if (searching) CancelQueue();
                    menus?.AskSignIn(lastMode);
                    break;
                }
                if (menus != null && menus.OnError(m.Str("code"))) break;
                errorsSeen++;
                Debug.Log("[app] error " + m.Str("code"));
                Toast(ErrorText(m.Str("code")));
                break;
        }
    }

    int errorsSeen;
    static string ErrorText(string code)
    {
        switch (code)
        {
            case "maintenance": return Loc.T("السيرفر في صيانة دلوقتي، ارجع كمان شوية");
            case "play_games_failed": return Loc.T("ماقدرناش ندخلك بـ Play Games، جرّب تاني");
            case "play_games_off": return Loc.T("الدخول بـ Play Games مش متاح دلوقتي");
            case "game_off": return Loc.T("اللعبة دي مقفولة شوية، جرّب لعبة تانية");
            case "update": Updater.Need(); return Loc.T("لازم تحدّث عشان تكمل لعب");
            case "not_enough_coins": return Loc.T("رصيدك مش كفاية للرهان ده");
            case "drink_no_coins": return Loc.T("رصيدك مش كفاية للمشروب ده");
            case "not_your_turn": return Loc.T("مش دورك");
            case "room_not_found": return Loc.T("مفيش غرفة بالكود ده");
            case "seats_empty": return Loc.T("لسه في أماكن فاضية");
            case "room_full": return Loc.T("الغرفة مليانة");
            case "player_short": return Loc.T("حد من اللاعبين رصيده مش كفاية");
            case "must_roll": return Loc.T("ارمي الزهر الأول");
            case "must_open": return Loc.T("لازم تفتح بأكبر دوش معاك");
            case "choose_end": return Loc.T("اختار هتحطها في أنهي ناحية");
            case "can_play": return Loc.T("معاك حجر ينفع، العبه");
            case "must_draw": return Loc.T("اسحب من الكوم الأول");
            case "no_draw": return Loc.T("مفيش سحب في الغرفة دي");
            case "already_rolled": return Loc.T("انت رميت الزهر خلاص");
            case "must_move": return Loc.T("لسه عندك لعب، حرّك");
            case "not_playing": case "no_tile": case "bad_action": return Loc.T("الحركة دي مش هينفع دلوقتي");
            case "must_follow": return Loc.T("لازم تنزل من نفس النوع");
            case "call_higher": case "bad_call": return Loc.T("اطلب أعلى أو قول باص");
            case "not_13": return Loc.T("إنت الأخير: المجموع ماينفعش يبقى ١٣");
            case "bad_est": case "not_in_hand": case "game_over": return Loc.T("الحركة دي مش هينفع دلوقتي");
            case "illegal_move": return Loc.T("الحجر ده مش هينفع هنا");
            case "bad_photo": return Loc.T("الصورة دي مش هينفع، جرّب صورة تانية");
            case "photo_sign_in": return Loc.T("سجّل دخولك الأول عشان تحط صورتك");
            default: return Loc.T("حصلت مشكلة: ") + code;
        }
    }

    void EnterGame()
    {
        CrashReport.At("game " + (view != null ? view.mode : "?"));
        searching = false;
        game.ShowQueue(null);
        game.HidePicker();
        homeGroup.alpha = 0; homeGroup.blocksRaycasts = false;
        if (newbie) PlayedOnce();   // the rest of the café opens when this first game ends
        cafe.SetGame(true);
        Music.Home(false);
        dominoTable.Show(true);
        game.ShowHud(true);
    }

    /// Every game and the café are played with the phone sideways, either way round (ludo was upright once:
    /// the switch stays for that, unused).
    /// (The test build on a computer turns its window instead, to take the screenshots.)
    static int upright = -1;
    public static void Upright(bool on)
    {
        if (upright == (on ? 1 : 0)) return;
        upright = on ? 1 : 0;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        if (on) Screen.orientation = ScreenOrientation.Portrait;
        else if (I != null) I.StartCoroutine(I.Sideways());
#elif !UNITY_WEBGL
        if (Recording) Screen.SetResolution(on ? 406 : 1280, 720, false);
#endif
    }

    /// Android: asks the phone to follow its own sensor between the two sideways positions (camera on the left or on the
    /// right), whatever its auto-rotate button says.
    static void TurnWithPhone()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                act.Call("setRequestedOrientation", 6);   // ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
        }
        catch (System.Exception e) { Debug.Log("[app] turning with the phone: " + e.Message); }
#endif
    }

    /// Back to sideways: first one way round, then free to turn with the phone again.
    IEnumerator Sideways()
    {
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        yield return null; yield return null;
        if (upright != 1) { Screen.orientation = ScreenOrientation.AutoRotation; yield return null; yield return null; TurnWithPhone(); }
    }

    /// Your move in a practice board game, made by the computer (filming the advert's game footage).
    public void AutoMove()
    {
        if (offline is OfflineBoard b) { var a = b.AutoMine(); if (a != null) Send(new Dictionary<string, object> { ["t"] = "act", ["a"] = a }); }
    }

    /// The home menu out of sight (filming the advert).
    public void HideHome() { homeGroup.alpha = 0; homeGroup.blocksRaycasts = false; }

    public void ExitGame()
    {
        CrashReport.At("home");
        offline = null; serverPractice = false;
        view = null; sel = -1; choose = null;
        game.ShowHud(false);
        dominoTable.Show(false);
        boardGame.Show(false);
        estimationTable.Hide();
        toastUntil = 0;   // a game's hint doesn't stay up over the café
        voice.Leave(); voice.Sync(null);
        cafe.SetGame(false);
        picked = null; cafe.Focus(null);
        Upright(false);
        Music.Home(true);
        homeGroup.alpha = 1; homeGroup.blocksRaycasts = true;
        if (newbie && PlayerPrefs.GetInt("home.played", 0) == 1) { SetNewbie(false); Toast(Loc.T("القهوة كلها مفتوحة ليك دلوقتي!"), 3.5f); }
        RefreshPlayNow();
    }

    public void RedrawTable() => Redraw();
    void Redraw()
    {
        if (view == null) return;
        voice.Sync(view);
        if (CardGame(view.game))
        {
            dominoTable.Set(view, -1, null); boardGame.Show(false);
            estimationTable.Render(view);
            game.Render(view, -1, null);
            return;
        }
        estimationTable.Hide();
        if (view.Board) { dominoTable.Set(view, -1, null); boardGame.Set(view); game.Render(view, -1, null); return; }
        dominoTable.Set(view, sel, choose);
        game.Render(view, sel, choose);
    }

    public void Send(Dictionary<string, object> m)
    {
        var t = m.Str("t");
        if (offline != null && SendOffline(t, m)) return;
        if (t != "act" && t != "ping" && t != "lobby") Debug.Log("[app] send " + t + (m.TryGetValue("mode", out var md) ? " " + md : ""));
        net?.Send(m);
    }

    /* ---------- actions ---------- */

    /* ---------- what the control room sets for the app ---------- */
    /// Games switched off in the control room (no online or server games of them for now).
    public static readonly HashSet<string> GamesOff = new HashSet<string>();
    /// The control room's part of the settings: ads between games, games off, the table stakes and the wheel's prizes.
    void ApplyConfig(Dictionary<string, object> c)
    {
        if (c == null) return;
        Ads.Every = (int)c.Num("adEvery", 2);
        GamesOff.Clear();
        foreach (var g in c.Arr("gamesOff") ?? new List<object>()) GamesOff.Add(g as string ?? "");
        var st = c.Arr("stakes");
        if (st != null && st.Count > 0) { var a = new int[st.Count]; for (int i = 0; i < a.Length; i++) a[i] = System.Convert.ToInt32(st[i]); GameUi.Stakes = a; }
        var wh = c.Arr("wheel");
        if (wh != null && wh.Count == Menus.WheelCoins.Length) for (int i = 0; i < wh.Count; i++) Menus.WheelCoins[i] = System.Convert.ToInt64(wh[i]);
    }

    /// The game played last (dominoes at first, or when that game is no longer offered or is switched off).
    public static string LastGame
    {
        get { var g = PlayerPrefs.GetString("lastGame", "domino"); return GameUi.GameModes.ContainsKey(g) && !GamesOff.Contains(g) ? g : "domino"; }
    }

    string picked; float playIn = 1;
    void Pick(string g)
    {
        if (!GameUi.GameModes.ContainsKey(g)) return;
        if (GamesOff.Contains(g)) { Sfx.Tap(); Toast(Loc.T("اللعبة دي مقفولة شوية، جرّب لعبة تانية")); return; }
        PlayerPrefs.SetString("lastGame", g);
        if (g == picked && game.PickerOpen) return;   // already showing this game's choices
        picked = g;
        cafe.Focus(g);
        RefreshPlayNow();
        game.ShowPicker(g, Loc.T(GameNames[g]));
        // the big button steps aside at once (not a frame later, in Update)
        if (playNow != null) { playNow.gameObject.SetActive(false); if (playGlow != null) playGlow.gameObject.SetActive(false); }
    }

    public static Texture2D GameIconOf(string g) => GameIcon(g);
    static Texture2D GameIcon(string g)
    {
        switch (g)
        {
            case "domino": return Menus.Icon("t_domino");
            case "tawla": return Menus.Icon("g_tawla");
            case "chess": return Menus.Icon("t_knight");
            case "ludo": return Menus.Icon("g_ludo");
            default: return Menus.Icon("g_cards");
        }
    }

    /// The big button: the game you played last, online when you can (a guest plays the computer on the phone).
    bool PlayOnline => (SignedIn || guestsOnline) && net != null && net.Online;
    RectTransform playBadge; Text playTitle;
    /// The big button's badge goes where you start reading (left in English, right in Arabic), the words beside it.
    void LayoutPlayNow()
    {
        if (playBadge == null) return;
        bool en = Loc.En;
        playBadge.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(46, 46), new Vector2(en ? 32 : -32, 0));
        var t = playTitle.rectTransform;
        t.anchorMin = new Vector2(0, 0.38f); t.anchorMax = Vector2.one;
        t.offsetMin = new Vector2(en ? 58 : 8, 0); t.offsetMax = new Vector2(en ? -8 : -58, -2);
        var u = playSub.rectTransform;
        u.anchorMin = Vector2.zero; u.anchorMax = new Vector2(1, 0.42f);
        u.offsetMin = new Vector2(en ? 58 : 8, 4); u.offsetMax = new Vector2(en ? -8 : -58, 0);
    }

    void RefreshPlayNow()
    {
        if (playSub == null) return;
        if (playIcon != null) playIcon.texture = GameIcon(LastGame);
        playSub.Set(Loc.T(GameNames[LastGame]) + "  ·  " + Loc.T(PlayOnline ? "أونلاين" : "ضد الكمبيوتر"));
    }

    bool launching;
    /// The big button's game, from a menu (the monthly prize's "play now").
    public void PlayNowFromMenus() => PlayNow();
    void PlayNow()
    {
        if (launching) return;
        Sfx.Tap();
        string g = LastGame;
        var modes = GameUi.GameModes[g];
        string mode = PlayerPrefs.GetString("mode." + g, modes[0].mode);
        if (System.Array.FindIndex(modes, m => m.mode == mode) < 0) mode = modes[0].mode;
        // signed in: straight into an online game (real people, the computer fills empty seats after a few
        // seconds); a guest plays the computer on the phone
        bool online = PlayOnline;
        StartCoroutine(Launch(g, () =>
        {
            if (online) Quick(mode, GameUi.Stakes[Mathf.Clamp(PlayerPrefs.GetInt("ahwa.stake", 0), 0, GameUi.Stakes.Length - 1)]);
            else Practice(mode);
        }));
    }

    /// The camera glides over to the game's table first, then the game opens.
    IEnumerator Launch(string g, System.Action go)
    {
        launching = true;
        if (cafe != null && cafe.ready && !Recording && cafe.focus != g)
        {
            picked = g; game.HidePicker();
            cafe.Focus(g);
            for (float t = 0; t < 0.7f; t += Time.deltaTime) yield return null;
        }
        launching = false;
        if (view == null) go();
    }

    /// A new player's first visit: the café with only the big button (and one hint) until the first game.
    bool newbie;
    void SetNewbie(bool on)
    {
        newbie = on;
        if (gamesRow != null) gamesRow.gameObject.SetActive(!on);
        if (pillsRoot != null) pillsRoot.gameObject.SetActive(!on);
        if (firstHint != null) firstHint.gameObject.SetActive(on);
        menus?.Simple(on);
    }
    void PlayedOnce()
    {
        if (PlayerPrefs.GetInt("home.played", 0) == 1) return;
        PlayerPrefs.SetInt("home.played", 1); PlayerPrefs.Save();
    }

    /// Your level's bar: how far from this level to the next (the server's levels: 50 × L × (L − 1) experience).
    void ShowXp(Dictionary<string, object> u)
    {
        if (xpFill == null || u == null) return;
        double xp = u.Num("xp"); int lv = Mathf.Max(1, (int)u.Num("level"));
        double from = 50.0 * lv * (lv - 1), to = 50.0 * (lv + 1) * lv;
        float f = Mathf.Clamp01((float)((xp - from) / System.Math.Max(1, to - from)));
        // Arabic fills from the right
        xpFill.anchorMin = new Vector2(Loc.En ? 0 : 1 - f, 0); xpFill.anchorMax = new Vector2(Loc.En ? f : 1, 1);
        xpFill.offsetMin = xpFill.offsetMax = Vector2.zero;
    }

    /// The tables' name tags over the café floor, each where its table is on the screen, with the number playing.
    float lobbyAskAt = -100;
    CanvasGroup pillsGroup, gamesGroup;
    // the home screen's café: a picture of the room with a table for every game, over the 3D room, which then isn't
    // drawn at all (a cooler phone). Tap a table: the view moves in to it (its own close picture fades in).
    RawImage homePicture; int cafeMask; float near; string nearGame;
    const float RoomShape = 1.5f;   // the pictures' width to height
    /// Each table in the picture (0..1 from the bottom left): its middle, half its width, its near edge and the top of
    /// whoever sits at it. (tools/newlook/lobby.py prints them.)
    static readonly Dictionary<string, (Vector2 at, float half, float foot, float head)> Places = new Dictionary<string, (Vector2, float, float, float)>
    {
        ["domino"] = (new Vector2(0.312f, 0.372f), 0.115f, 0.245f, 0.585f), ["tawla"] = (new Vector2(0.688f, 0.372f), 0.115f, 0.245f, 0.575f),
        ["chess"] = (new Vector2(0.249f, 0.634f), 0.085f, 0.575f, 0.775f), ["ludo"] = (new Vector2(0.5f, 0.638f), 0.085f, 0.579f, 0.76f), ["estimation"] = (new Vector2(0.751f, 0.634f), 0.085f, 0.575f, 0.765f),
    };
    Rect roomView = new Rect(0, 0, 1, 1);

    static Rect Cover(float a, float middle) => a > RoomShape ? new Rect(0, Mathf.Clamp(middle - RoomShape / a / 2, 0, 1 - RoomShape / a), 1, RoomShape / a) : new Rect((1 - a / RoomShape) / 2, 0, a / RoomShape, 1);

    /// The way in to each table: two pictures taken from camera places on the way and the close one, each as the part of
    /// the room's picture it covers (matched on the table itself, tools/newlook/fit.py), so the table never slips from
    /// one picture to the next and the whole move reads as one camera.
    static readonly Dictionary<string, Rect[]> Way = new Dictionary<string, Rect[]>
    {
        ["domino"] = new[] { new Rect(0.0635f, 0.0604f, 0.8138f, 0.8153f), new Rect(0.1039f, 0.116f, 0.6516f, 0.6574f), new Rect(0.1319f, 0.169f, 0.5019f, 0.5163f) },
        ["tawla"] = new[] { new Rect(0.2207f, 0.0604f, 0.8138f, 0.8153f), new Rect(0.3827f, 0.116f, 0.6516f, 0.6574f), new Rect(0.5101f, 0.169f, 0.5019f, 0.5163f) },
        ["chess"] = new[] { new Rect(0.0593f, 0.2186f, 0.7647f, 0.7158f), new Rect(0.0938f, 0.3895f, 0.5608f, 0.4806f), new Rect(0.1161f, 0.5251f, 0.3699f, 0.2805f) },
        ["ludo"] = new[] { new Rect(0.1671f, 0.2206f, 0.7569f, 0.7147f), new Rect(0.283f, 0.3929f, 0.5509f, 0.4786f), new Rect(0.3687f, 0.5292f, 0.3683f, 0.2781f) },
        ["estimation"] = new[] { new Rect(0.268f, 0.2186f, 0.7647f, 0.7158f), new Rect(0.4644f, 0.3895f, 0.5608f, 0.4806f), new Rect(0.62f, 0.5251f, 0.3699f, 0.2805f) }
    };
    readonly RawImage[] wayPics = new RawImage[3]; readonly EdgeFade[] wayEdges = new EdgeFade[3];
    float nearAim, nearSpeed, homeShow, nearSince; string wayGame;

    /// How big the view is at a point of the way in (0 the whole room, 1 at the table): each step shrinks it by the same
    /// part, which the eye reads as an even speed, about the one spot that doesn't move.
    static Rect Along(Rect from, Rect to, float e)
    {
        float kx = to.width / from.width, ky = to.height / from.height;
        float fx = (to.x - from.x * kx) / (1 - kx), fy = (to.y - from.y * ky) / (1 - ky);
        float x = Mathf.Pow(kx, e), y = Mathf.Pow(ky, e);
        return new Rect(fx + (from.x - fx) * x, fy + (from.y - fy) * y, from.width * x, from.height * y);
    }

    void HomePicture()
    {
        if (homePicture == null || cafe == null || !cafe.ready || cafe.cam == null) return;
        bool on = view == null && !Touring && !AdFilm.Any && !cafe.FixedShot && homeGroup.alpha > 0.01f;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 1 / 30f);   // (a slow frame never skips part of the move)
        // a game opening: the table's picture gives way to the real table; and after a game, the other way round
        homeShow = Mathf.MoveTowards(homeShow, on ? 1 : 0, dt / 0.35f);
        if (Touring || AdFilm.Any || cafe.FixedShot || (view != null && near < 0.5f)) homeShow = 0;
        bool draw = homeShow > 0;
        if (homePicture.gameObject.activeSelf != draw) homePicture.gameObject.SetActive(draw);
        if (cafeMask == 0) cafeMask = cafe.cam.cullingMask;
        int mask = on && homeShow >= 1 ? 0 : cafeMask;
        if (cafe.cam.cullingMask != mask) cafe.cam.cullingMask = mask;
        if (view != null)
        {
            // (when it ends, the view starts at that game's table and pulls back to the whole café)
            string g = Modes.GameOf(view.mode);
            if (!draw && g != null && Way.ContainsKey(g)) { nearGame = g; near = nearAim = 1; nearSpeed = 0; }
        }
        if (!draw)
        {
            if (view == null) { near = nearAim = nearSpeed = 0; }
            foreach (var w in wayPics) if (w != null && w.gameObject.activeSelf) w.gameObject.SetActive(false);
            return;
        }
        float a = Screen.width / (float)Mathf.Max(1, Screen.height);
        if (on)
        {
            // in to the picked table and back out: it gathers speed, and lands softly; a change of mind half way just turns it
            if (picked != null && picked != nearGame && Places.ContainsKey(picked) && (near < 0.02f || nearGame == null)) nearGame = picked;
            bool there = picked != null && picked == nearGame;
            nearAim = Mathf.MoveTowards(nearAim, there ? 1 : 0, dt / 0.42f);
            near = Mathf.SmoothDamp(near, nearAim, ref nearSpeed, 0.12f, 20f, dt);
            if (Mathf.Abs(near - (there ? 1 : 0)) < 0.0015f && nearAim == (there ? 1 : 0)) near = nearAim;
        }
        nearSince = near > 0.98f ? nearSince + dt : 0;
        var whole = Cover(a, 0.56f);
        roomView = whole;
        bool way = nearGame != null && near > 0 && Way.ContainsKey(nearGame);
        Rect[] legs = way ? Way[nearGame] : null;
        if (way)
        {
            var full = Cover(a, 0.5f); var last = legs[2];
            var to = new Rect(last.x + full.x * last.width, last.y + full.y * last.height, full.width * last.width, full.height * last.height);
            // at the table the view keeps breathing a little, and moves in a touch more as the real game opens
            float hold = Mathf.Clamp01(nearSince / 1.5f); hold = hold * hold * (3 - 2 * hold);
            float close = 0.012f * hold * (1 - Mathf.Cos(nearSince * 0.6f)) + (on ? 0 : 0.06f * (1 - homeShow));
            roomView = Along(whole, to, near);
            var c = roomView.center; roomView.size *= 1 - close; roomView.center = c;
        }
        homePicture.uvRect = roomView;
        homePicture.color = new Color(1, 1, 1, Mathf.Min(homeShow, homeGroup.alpha > 0 || !on ? 1 : 0));
        if (way && wayGame != nearGame)
        {
            wayGame = nearGame;
            wayPics[0].texture = Ui.New("w_" + nearGame + "_1"); wayPics[1].texture = Ui.New("w_" + nearGame + "_2"); wayPics[2].texture = Ui.New("t_" + nearGame);
        }
        // each picture of the way fades in (from its middle outward) while the view comes down to what it shows
        int top = -1; float before = 0;
        for (int i = 0; i < 3; i++)
        {
            bool show = false;
            if (way)
            {
                float fills = i == 2 ? 1 : Mathf.Log(legs[i].width) / Mathf.Log(legs[2].width);
                float k = Mathf.Clamp01((near - Mathf.Lerp(before, fills, 0.12f)) / ((fills - before) * 0.88f)); before = fills;
                k = k * k * (3 - 2 * k);
                show = k > 0.002f && wayPics[i].texture != null;
                if (show)
                {
                    var r = wayPics[i].rectTransform; var u = legs[i];
                    r.anchorMin = new Vector2((u.x - roomView.x) / roomView.width, (u.y - roomView.y) / roomView.height);
                    r.anchorMax = new Vector2((u.xMax - roomView.x) / roomView.width, (u.yMax - roomView.y) / roomView.height);
                    r.offsetMin = r.offsetMax = Vector2.zero;
                    wayPics[i].color = new Color(1, 1, 1, k * homeShow);
                    wayEdges[i].Set(0.16f * (1 - k));
                    if (k >= 1 && i == 2) top = i;
                }
            }
            if (wayPics[i].gameObject.activeSelf != show) wayPics[i].gameObject.SetActive(show);
        }
        // (the pictures wholly covered by the last one aren't drawn)
        if (top == 2) { homePicture.color = Color.clear; wayPics[0].gameObject.SetActive(false); wayPics[1].gameObject.SetActive(false); }
    }

    /// The table under a tap on the room (the table itself, or whoever sits at it), or null.
    string TableUnder(Vector2 screen)
    {
        if (near > 0.05f || newbie) return null;
        var q = new Vector2(roomView.x + screen.x / Mathf.Max(1, Screen.width) * roomView.width, roomView.y + screen.y / Mathf.Max(1, Screen.height) * roomView.height);
        string best = null; float bd = float.MaxValue;
        foreach (var kv in Places)
        {
            var p = kv.Value;
            if (Mathf.Abs(q.x - p.at.x) > p.half * 1.2f || q.y < p.at.y - 0.16f || q.y > p.head) continue;
            float d = (q - p.at).sqrMagnitude;
            if (d < bd) { bd = d; best = kv.Key; }
        }
        return best;
    }

    /// Every table's name under it, with how many are playing that game now.
    void UpdatePills()
    {
        if (pillsRoot == null || cafe == null || !cafe.ready) return;
        bool show = view == null && !newbie && !Touring && near < 0.35f && homeGroup.alpha > 0.5f && homePicture != null && homePicture.gameObject.activeSelf;
        if (show && net != null && net.Online && Time.time - lobbyAskAt > 20f) { lobbyAskAt = Time.time; Send(new Dictionary<string, object> { ["t"] = "lobby" }); }
        // (the names and the games' buttons go as the view moves in, and come back as it pulls out)
        float here = 1 - Mathf.Clamp01(near / 0.3f); here = here * here * (3 - 2 * here);
        if (pillsGroup == null) { pillsGroup = pillsRoot.gameObject.AddComponent<CanvasGroup>(); gamesGroup = gamesRow.gameObject.AddComponent<CanvasGroup>(); }
        pillsGroup.alpha = here; pillsGroup.blocksRaycasts = here > 0.9f;
        gamesGroup.alpha = here; gamesGroup.blocksRaycasts = here > 0.9f;
        float step = Mathf.Min(50, (homeRoot.rect.height - 138) / HomeGames.Length);
        gamesRow.sizeDelta = new Vector2(56, step * HomeGames.Length); gamesRow.anchoredPosition = new Vector2(-12 + 70 * (1 - here), 4);
        for (int i = 0; i < gamesRow.childCount; i++) ((RectTransform)gamesRow.GetChild(i)).anchoredPosition = new Vector2(0, -i * step);
        foreach (var kv in pills)
        {
            var (r, t, dot) = kv.Value;
            if (!show || !Places.TryGetValue(kv.Key, out var p)) { if (r.gameObject.activeSelf) r.gameObject.SetActive(false); continue; }
            var sp = new Vector2((p.at.x - roomView.x) / roomView.width * Screen.width, (p.foot - roomView.y) / roomView.height * Screen.height);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(pillsRoot, sp, null, out var lp)) { r.gameObject.SetActive(false); continue; }
            lp.y = Mathf.Max(lp.y, -pillsRoot.rect.height / 2 + 20);
            if (!r.gameObject.activeSelf) r.gameObject.SetActive(true);
            r.anchoredPosition = lp;
            r.localScale = Vector3.one * (1 + 0.02f * Mathf.Sin(Time.unscaledTime * 2.2f + p.at.x * 9));
            playing.TryGetValue(kv.Key, out int n);
            string want = Loc.T(GameNames[kv.Key]) + (n > 0 ? "  ·  " + n + " " + Loc.T("بيلعبوا") : "");
            if (t.name != want)
            {
                t.name = want; t.Set(want);
                float w = Mathf.Max(92, t.preferredWidth + (n > 0 ? 40 : 30));
                r.sizeDelta = new Vector2(w, 29);
                dot.gameObject.SetActive(n > 0);
                dot.rectTransform.Place(new Vector2(Loc.En ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(8, 8), new Vector2(Loc.En ? 13 : -13, 0));
                t.rectTransform.offsetMin = new Vector2(n > 0 && Loc.En ? 16 : 0, 0); t.rectTransform.offsetMax = new Vector2(n > 0 && !Loc.En ? -16 : 0, 0);
            }
        }
    }

    /// A real account (Google, Apple, phone or Play Games): online games need one; guests play the computer.
    public bool SignedIn => user != null && (!string.IsNullOrEmpty(user.Str("google")) || !string.IsNullOrEmpty(user.Str("apple"))
        || !string.IsNullOrEmpty(user.Str("phone")) || user.Bool("playGames") || user.Bool("facebook") || !string.IsNullOrEmpty(user.Str("email")));
    /// False (and asks the player to sign in) when online play needs an account they don't have yet.
    bool guestsOnline;   // the server lets guests play online too (test servers)
    /// This phone had no saved account when the game opened (a new install, or the app's data was cleared).
    public bool FreshInstall { get; private set; }
    public bool GuestsOnline => guestsOnline;
    public bool CanPlayOnline(string mode = null)
    {
        if (SignedIn || user == null || guestsOnline) return true;
        menus?.AskSignIn(mode ?? lastMode);
        return false;
    }

    public void Quick(string mode, int stake)
    {
        if (!CanPlayOnline(mode)) return;
        if (offline != null) { offline = null; if (view != null) ExitGame(); }
        if (net == null || !net.Online) { Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
        if (user != null && user.Num("coins") < stake) { Toast(Loc.T("رصيدك مش كفاية للرهان ده")); return; }
        lastMode = mode; lastStake = stake; serverPractice = false;
        Send(new Dictionary<string, object> { ["t"] = "quick", ["mode"] = mode, ["stake"] = (double)stake });
        searching = true;
        game.ShowQueue(new Dictionary<string, object> { ["count"] = 1.0, ["need"] = (double)GameUi.Players(mode), ["botsAt"] = 0.0, ["now"] = 0.0 });
    }

    /// A free game against the computer, starting at once (no stake, no rating). It runs on the phone itself,
    /// so it works without the server (Offline/*.cs).
    public void Practice(string mode)
    {
        // the first practice game of each game starts with a short guide
        string g = Modes.GameOf(mode);
        lastMode = mode; lastStake = 0;
        if (view != null) Leave();
        if (searching) CancelQueue();
        if (CardGame(g))
        {
            // the card games' computer players live on the server: practice there (needs the connection)
            if (net == null || !net.Online) { Toast(Loc.T("ألعاب الورق محتاجة نت عشان تتلعب")); return; }
            offline = null; serverPractice = true;
            Send(new Dictionary<string, object> { ["t"] = "practice", ["mode"] = mode, ["level"] = OfflineGame.Level == 0 ? "easy" : OfflineGame.Level == 2 ? "hard" : "normal" });
            return;
        }
        string name = user != null ? user.Str("name") : "";
        int ch = user != null ? (int)user.Num("ch", 0) : 0;
        try { offline = OfflineGame.Create(mode, name, ch); }
        catch (System.Exception e) { Debug.LogException(e); Toast(Loc.T("حصلت مشكلة: ") + e.Message); offline = null; return; }
        Debug.Log("[app] practice " + mode + " on the phone");
        PumpOffline();
    }

    /// Runs the practice game's timers and computer players, and shows its table when it changed.
    void PumpOffline()
    {
        if (offline == null) return;
        try
        {
            offline.Tick();
            if (!offline.dirty) return;
            offline.dirty = false;
            // through JSON, so the view has exactly the shape (and number types) of a server message
            var vm = Json.Parse(Json.Write(offline.View())) as Dictionary<string, object>;
            pumping = true;
            try { OnMessage(new Dictionary<string, object> { ["t"] = "table", ["view"] = vm }); } finally { pumping = false; }
            // a finished practice game earns a little experience (when connected)
            if (view != null && view.phase == "mend" && view.match != null && view.id != reportedPractice)
            {
                reportedPractice = view.id;
                bool won = view.you >= 0 && view.match.team == view.TeamOf(view.you);
                if (net != null && net.Online) net.Send(new Dictionary<string, object> { ["t"] = "practiceDone", ["game"] = view.game, ["won"] = won });
                // the first practice game of each game had its guide: not again
                UnityEngine.PlayerPrefs.SetInt("guide." + view.game, 1); UnityEngine.PlayerPrefs.Save();
                // the first-game guide is done: its reward (once, the server checks)
                if (guided && net != null && net.Online) { guided = false; net.Send(new Dictionary<string, object> { ["t"] = "tutorialDone" }); FacebookEvents.Tutorial(); }
            }
        }
        catch (System.Exception e) { Debug.LogException(e); }
    }

    /// Messages for the practice game stay on the phone; the rest (shop, leaderboard, account) go to the server.
    bool SendOffline(string t, Dictionary<string, object> m)
    {
        switch (t)
        {
            case "act":
                string err = null;
                try { err = offline.Act(m.Obj("a")); }
                catch (System.Exception e) { Debug.LogException(e); err = "bad_action"; }
                if (err != null) { Debug.Log("[app] practice move refused: " + err); OnMessage(new Dictionary<string, object> { ["t"] = "err", ["code"] = err }); }
                PumpOffline();
                return true;
            case "leave":
                offline = null;
                return true;
            case "voice": case "rtc": case "start": case "bot": case "kick": case "setup": case "cancel":
                return true;
        }
        return false;
    }

    /// A room for friends: you get a code to send them; 0 is a friendly game with no stake.
    public void CreateRoom(string mode, int stake)
    {
        if (!CanPlayOnline(mode)) return;
        if (offline != null) { offline = null; if (view != null) ExitGame(); }
        if (net == null || !net.Online) { Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
        if (stake > 0 && user != null && user.Num("coins") < stake) { Toast(Loc.T("رصيدك مش كفاية للرهان ده")); return; }
        Send(new Dictionary<string, object> { ["t"] = "create", ["mode"] = mode, ["target"] = 0.0, ["stake"] = (double)stake });
    }
    public void JoinRoom(string code)
    {
        if (!CanPlayOnline()) return;
        if (net == null || !net.Online) { Toast(Loc.T("مش متصل بالسيرفر لسه")); return; }
        Send(new Dictionary<string, object> { ["t"] = "join", ["code"] = code });
    }
    public void AddBot(int seat) => Send(new Dictionary<string, object> { ["t"] = "bot", ["seat"] = (double)seat });
    public void StartRoom() => Send(new Dictionary<string, object> { ["t"] = "start" });

    public void CancelQueue()
    {
        Send(new Dictionary<string, object> { ["t"] = "cancel" });
        searching = false;
        game.ShowQueue(null);
    }

    /// Watching a friend's game or a tournament match (not playing in it).
    public bool Watching { get; private set; }
    public void Watch(string pid = null, string table = null)
    {
        var m = new Dictionary<string, object> { ["t"] = "watch" };
        if (pid != null) m["pid"] = pid; if (table != null) m["table"] = table;
        Send(m);
    }

    /// "Leave" during an online match: first say what it costs (the match and the stake, to the other side).
    public void AskLeave()
    {
        var v = view;
        bool live = v != null && !Practicing && !Watching && v.you >= 0 && (v.phase == "play" || v.phase == "rend");
        if (!live) { Leave(); return; }
        int sides = Modes.Sides(v.mode);
        string others = "";
        for (int i = 0; i < v.seats.Count; i++) if (i != v.you && v.seats[i] != null && (sides != 2 || TeamOf(v.mode, i) != TeamOf(v.mode, v.you))) others += (others.Length > 0 ? "، " : "") + GameUi.NameOf(v, i);
        string coins = v.stake > 0 ? Loc.Short(v.stake) + " " + Loc.T("كوين") : "";
        string text = sides == 2
            ? Loc.T("لو خرجت دلوقتي هتخسر الماتش") + (coins != "" ? " " + Loc.T("و") + " " + coins : "") + "، " + Loc.T("و") + " " + others + " " + Loc.T("هيكسب") + (coins != "" ? " " + Loc.T("الكوينز") : "") + "."
            : Loc.T("لو خرجت دلوقتي هتخسر الماتش") + (coins != "" ? " " + Loc.T("و") + " " + coins : "") + "، " + Loc.T("والكمبيوتر هيكمل مكانك") + ".";
        menus.Confirm(Loc.T("تخرج من الماتش؟"), text, Loc.T("اخرج وخسّر"), Loc.T("كمّل اللعب"), Leave);
    }
    static int TeamOf(string mode, int seat) => mode == "team" ? seat % 2 : seat;

    public void Leave()
    {
        if (Watching) { Watching = false; if (view != null) leftTableId = view.id; Send(new Dictionary<string, object> { ["t"] = "unwatch" }); ExitGame(); return; }
        if (view != null) leftTableId = view.id;
        bool finished = view != null && view.phase == "mend";
        bool played = view != null && view.you >= 0;
        if (view != null && !finished) Send(new Dictionary<string, object> { ["t"] = "leave" });
        ExitGame();
        // a game finished or left counts towards the ad between games (one game in every two by default)
        if (played && !AdFree() && !Recording) Ads.BetweenGames(null);
    }
    bool AdFree() => user != null && user.Num("adFreeUntil") > LocalMs();

    public void PlayAgain()
    {
        if (view != null && view.phase == "mend") Send(new Dictionary<string, object> { ["t"] = "leave" });
        ExitGame();
        // an ad between games (not for players on the ad-free plan), then the next game
        bool adFree = AdFree();
        System.Action next = () => { if (lastStake == 0) Practice(lastMode); else Quick(lastMode, lastStake); };
        if (adFree || Recording) next(); else Ads.BetweenGames(next);
    }

    public void TapTile(int id)
    {
        var v = view;
        if (v == null || !v.MyTurn) return;
        if (sel == id) { sel = -1; choose = null; Redraw(); return; }
        if (v.open >= 0 && v.line.Empty && id != v.open) { Toast(Loc.T("افتح بالـ ") + Domino.Tiles[v.open][0] + "|" + Domino.Tiles[v.open][1]); return; }
        var ends = Domino.EndsFor(v.line, id);
        if (ends.Count == 0) { Toast(Loc.T("الحجر ده مش هيركب")); return; }
        if (ends.Count == 1) { Play(id, ends[0]); return; }
        // both ends show the same number: either way is the same move, so play it on the shorter arm
        if (Domino.LeftVal(v.line) == Domino.RightVal(v.line)) { Play(id, v.line.L.Count <= v.line.R.Count ? 'L' : 'R'); return; }
        sel = id; choose = ends;
        Redraw();
    }

    /// A tile dragged from your hand and let go over the table: it goes on the end it was dropped nearest to.
    public void DropTile(int id, Vector2 screen)
    {
        var v = view;
        if (v == null || !v.MyTurn) return;
        if (v.open >= 0 && v.line.Empty && id != v.open) { Toast(Loc.T("افتح بالـ ") + Domino.Tiles[v.open][0] + "|" + Domino.Tiles[v.open][1]); return; }
        var ends = Domino.EndsFor(v.line, id);
        if (ends.Count == 0) { Toast(Loc.T("الحجر ده مش هيركب")); return; }
        if (ends.Count == 1) { Play(id, ends[0]); return; }
        char best = dominoTable.NearestEnd(v.line, id, ends, screen);
        Play(id, best);
    }

    public void PlayEnd(char e)
    {
        if (sel < 0 || choose == null || !choose.Contains(e)) return;
        Play(sel, e);
    }

    void Play(int id, char e)
    {
        sel = -1; choose = null;
        var a = new Dictionary<string, object> { ["t"] = "play", ["id"] = (double)id };
        if (e != 'C') a["e"] = e.ToString();
        Send(new Dictionary<string, object> { ["t"] = "act", ["a"] = a });
        Redraw();
    }

    /* ---------- the home menu ---------- */

    /// Quick chat: your emote goes to the table (in practice it stays here, and the computer may answer).
    public void SendEmote(string k)
    {
        if (view == null) return;
        if (offline != null) { ShowEmote(view.you, k); StartCoroutine(game.chat.BotReply(view, k)); return; }
        Send(new Dictionary<string, object> { ["t"] = "emote", ["k"] = k });
    }

    public void ShowEmote(int seat, string k)
    {
        if (view == null || seat < 0) return;
        if (seat < view.seats.Count && view.seats[seat] != null && seat != view.you && Menus.IsMuted(view.seats[seat].pid)) return;   // you muted them
        game.ShowEmote(view, seat, k);
        var who = dominoTable.CharAtSeat(seat);
        if (who != null && who.gameObject.activeInHierarchy) { if (k == "gg" || k == "clap" || k == "love" || k == "fire") who.Win(); else who.Gesture(who.transform.position + who.Forward * 2f + Vector3.up * 3f); }
    }

    /// The title you wear, under your level on the home screen.
    RectTransform myTitle, homeRoot; string myTitleId;
    void ShowMyTitle()
    {
        string id = user?.Str("title");
        if (id == myTitleId && myTitle != null) return;
        if (myTitle != null) Destroy(myTitle.gameObject);
        myTitle = null; myTitleId = id;
        if (string.IsNullOrEmpty(id) || homeRoot == null) return;
        myTitle = Titles.Badge(homeRoot, id, 11);
        if (myTitle == null) { myTitleId = null; return; }
        myTitle.Place(new Vector2(1, 1), new Vector2(1, 1), myTitle.sizeDelta, new Vector2(-14, -88));
        myTitle.gameObject.AddComponent<Button>().onClick.AddListener(() => { Sfx.Tap(); menus?.OpenCollection(6); });
        myTitle.Find("Edge").GetComponent<Image>().raycastTarget = true;
    }

    public void Toast(string s) => Toast(s, 2.6f);
    public void Toast(string s, float seconds)
    {
        toastText.Set(s);
        toastUntil = Time.time + seconds;
    }

    void BuildHome()
    {
        ui = Ui.MakeCanvas("Home", 10);
        var root = Ui.Rect("Home", ui.transform).Safe();
        homeRoot = root;
        homeGroup = root.gameObject.AddComponent<CanvasGroup>();
        homeGroup.alpha = 0;

        // the new café picture behind everything (its own canvas, under the buttons)
        var backCanvas = Ui.MakeCanvas("Home picture", 5);
        homePicture = Ui.Picture(backCanvas.transform, "Cafe", Ui.New("lobby")); homePicture.rectTransform.Fill();
        homePicture.gameObject.SetActive(false);
        for (int i = 0; i < 3; i++)
        {
            wayPics[i] = Ui.Picture(backCanvas.transform, "Way " + (i + 1), null); wayEdges[i] = wayPics[i].gameObject.AddComponent<EdgeFade>();
            wayPics[i].gameObject.SetActive(false);
        }

        // soft shades behind the button columns (left and right) and the top bar, so they stand out from the café
        void Shade(Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size, float turn, float alpha)
        {
            var sh = Ui.Picture(ui.transform, "Shade", Ui.Fade);
            sh.raycastTarget = false; sh.color = new Color(0.07f, 0.01f, 0.02f, alpha);
            var r = sh.rectTransform; r.SetParent(root, false); r.SetAsFirstSibling();
            r.anchorMin = anchorMin; r.anchorMax = anchorMax; r.pivot = pivot; r.sizeDelta = size; r.anchoredPosition = Vector2.zero;
            r.localRotation = Quaternion.Euler(0, 0, turn);
        }
        Shade(new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(150, 0), 0, 0.55f);          // left
        Shade(new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 0.5f), new Vector2(170, 0), 180, 0.42f);       // right (turned round)
        // (the bottom: a band across, turned to fade upward, behind the big button and the games)
        var low = Ui.Picture(root, "ShadeBottom", Ui.Fade);
        low.raycastTarget = false; low.color = new Color(0.07f, 0.01f, 0.02f, 0.75f);
        low.rectTransform.SetAsFirstSibling();
        low.rectTransform.anchorMin = low.rectTransform.anchorMax = new Vector2(0.5f, 0);
        low.rectTransform.pivot = new Vector2(0, 0.5f); low.rectTransform.anchoredPosition = Vector2.zero;
        low.rectTransform.sizeDelta = new Vector2(170, 4000); low.rectTransform.localRotation = Quaternion.Euler(0, 0, 90);
        // (the top: a band across, turned to fade downward)
        var top = Ui.Picture(root, "ShadeTop", Ui.Fade);
        top.raycastTarget = false; top.color = new Color(0.07f, 0.01f, 0.02f, 0.6f);
        top.rectTransform.SetAsFirstSibling();
        top.rectTransform.anchorMin = new Vector2(0.5f, 1); top.rectTransform.anchorMax = new Vector2(0.5f, 1);
        top.rectTransform.pivot = new Vector2(0, 0.5f); top.rectTransform.anchoredPosition = Vector2.zero;
        top.rectTransform.sizeDelta = new Vector2(110, 4000); top.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);

        // the logo, top left
        var logo = Ui.Picture(root, "Logo", Resources.Load<Texture2D>("UI/Logo"));
        logo.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(66, 77), new Vector2(8, -4));

        // you: your card, top right: name and coins, your level and how far to the next, your friends and collection
        var me = Ui.Box(root, "Me", Ui.Panel);
        me.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(230, 72), new Vector2(-14, -10));
        meCard = me.rectTransform;
        Ui.NavyDress(me, Ui.Lobby);
        // tap yourself: your own player card
        me.gameObject.AddComponent<Button>().onClick.AddListener(() => { Sfx.Tap(); menus?.OpenMyCard(); });
        nameText = Ui.Label(me.transform, "…", 15, Color.white, TextAnchor.MiddleRight, Ui.Bold);
        nameText.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 0.5f), new Vector2(120, 30), new Vector2(-12, -20));
        var coin = Ui.Box(me.transform, "Coin", Ui.Gold);
        coin.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(18, 18), new Vector2(12, -20));
        coinsText = Ui.Label(me.transform, "—", 15, Ui.GoldLight, TextAnchor.MiddleLeft, Ui.Bold);
        coinsText.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(80, 30), new Vector2(36, -20));
        // your level, and a bar filling up to the next one
        var lvRow = Ui.Rect("Level", me.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(150, 24), new Vector2(-8, 5));
        var lv = Ui.Box(lvRow, "Badge", Ui.Gold);
        lv.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(60, 20), Vector2.zero);
        levelText = Ui.Label(lv.transform, "", 11, Ui.Ink, TextAnchor.MiddleCenter, Ui.Bold); levelText.rectTransform.Fill();
        var bar = Ui.Box(lvRow, "Bar", new Color(0, 0, 0, 0.4f));
        bar.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(78, 8), new Vector2(-66, 0));
        xpFill = Ui.Box(bar.transform, "Fill", Ui.Gold).rectTransform;
        xpFill.anchorMin = Vector2.zero; xpFill.anchorMax = new Vector2(0, 1); xpFill.offsetMin = xpFill.offsetMax = Vector2.zero;
        levelBox = lvRow.gameObject; levelBox.SetActive(false);

        // connection
        statusText = Ui.Label(root, "جاري الاتصال…", 11, Ui.GoldLight, TextAnchor.MiddleRight);
        statusText.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(200, 18), new Vector2(-16, -114));

        // the tables' names floating over the café floor, with how many people play each game right now
        pillsRoot = Ui.Rect("Tables", root); pillsRoot.Fill(); pillsRoot.SetSiblingIndex(4);   // over the shades, under everything else
        foreach (var g in HomeGames)
        {
            var pill = Ui.NavyPanel(pillsRoot, "Pill " + g, new Color32(0x8e, 0x18, 0x32, 0xff));
            var pg = g; pill.gameObject.AddComponent<Button>().onClick.AddListener(() => { Sfx.Tap(); Pick(pg); });
            pill.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(90, 22), Vector2.zero);
            var dot = Ui.Picture(pill.transform, "Live", GameUi.Disc.texture); dot.color = new Color(0.4f, 0.9f, 0.45f);
            var t = Ui.Label(pill.transform, GameNames[g], 15, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.Bold);
            Destroy(t.GetComponent<FitText>());
            t.rectTransform.Fill();
            pills[g] = (pill.rectTransform, t, dot);
            pill.gameObject.SetActive(false);
        }

        // the five games, round buttons up the right side from the bottom (or tap a table in the café)
        gamesRow = Ui.Rect("Games", root).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(56, 250), new Vector2(-12, 4));
        for (int i = 0; i < HomeGames.Length; i++)
        {
            var g = HomeGames[i];
            Menus.GameButton(gamesRow, GameIcon(g), GameNames[g], () => { Sfx.Tap(); Pick(g); }).name = "Game " + g;
        }

        // the one big button: straight into a game (the last one you played), with a soft glow breathing behind it
        playGlow = Ui.Picture(root, "Glow", Ui.Glow(96)); playGlow.color = new Color(1f, 0.75f, 0.3f, 0.45f);
        playGlow.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(320, 150), new Vector2(PlayX, 46));
        var now = Ui.Button(root, "العب دلوقتي", Ui.Gold, Ui.Ink, 25, PlayNow);
        ((RectTransform)now.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(PlayW, 66), new Vector2(PlayX, 9));
        // a shine over the top half, a light rim, and the game it starts in a round badge at the front
        // burgundy with a gold edge like the lobby's panels, a little brighter (it's the main button); the game it starts in a
        // gold badge at the front
        GoldDress(now.GetComponent<Image>());
        var badge = Ui.Picture(now.transform, "Badge", GameUi.Disc.texture); badge.color = new Color32(0x78, 0x13, 0x29, 0xff);
        playBadge = badge.rectTransform;
        playIcon = Ui.Picture(badge.transform, "Icon", GameIcon(LastGame)); playIcon.color = Ui.GoldLight;
        playIcon.rectTransform.Fill(10);
        playTitle = now.GetComponentInChildren<Text>();
        playSub = Ui.Label(now.transform, "", 12, new Color(0.17f, 0.07f, 0f, 0.9f), TextAnchor.MiddleCenter, Ui.Bold);
        LayoutPlayNow();
        Loc.Changed += LayoutPlayNow;
        playNow = (RectTransform)now.transform;
        // a new player's first visit: one hint, over the one button
        firstHint = Ui.Label(root, "دوس هنا وابدأ أول لعبة!", 15, Color.white, TextAnchor.MiddleCenter, Ui.Bold).rectTransform;
        firstHint.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(320, 24), new Vector2(PlayX, 90));
        firstHint.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.7f);
        firstHint.gameObject.SetActive(false);
        RefreshPlayNow();

        // toasts, over everything
        toastCanvas = Ui.MakeCanvas("Toast", 50);
        toastCanvas.gameObject.AddComponent<TallCanvas>();
        var toast = Ui.Box(toastCanvas.transform, "Toast", new Color32(0x8e, 0x18, 0x32, 0xfa));
        Ui.NavyDress(toast);
        toast.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(380, 40), new Vector2(0, 60));
        toastGroup = toast.gameObject.AddComponent<CanvasGroup>(); toastGroup.alpha = 0; toastGroup.blocksRaycasts = false;
        toastText = Ui.Label(toast.transform, "", 15, Color.white, TextAnchor.MiddleCenter, Ui.Bold);
        toastText.rectTransform.Fill(6);
    }

    // the home screen's cards and big button, in canvas units (the button's middle, from the left)
    const float PlayW = 184, PlayX = 0;   // (in the middle, between the two front tables)
    /// The gold button: bright at the top, a darker lip, a pale edge, standing on a shadow.
    static void GoldDress(Image img)
    {
        img.sprite = Ui.Bevel; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f; img.color = new Color32(0xff, 0xb5, 0x2e, 0xff);
        Ui.Shine(img.transform, 0.1f);
        var r = Ui.Ring(img.transform, new Color32(0xff, 0xf0, 0xc0, 0xff)); r.sprite = Ui.RingThick;
    }

    static IEnumerator FadeIn(CanvasGroup g, float d)
    {
        for (float t = 0; t < d; t += Time.deltaTime) { g.alpha = t / d; yield return null; }
        g.alpha = 1;
    }


    /* ---------- the store listing's gameplay video ("-shots -storefilm") ---------- */

    readonly List<string> filmMarks = new List<string>();
    void FilmMark(string what) { filmMarks.Add(frame + " " + what); Debug.Log("[film] " + frame + " " + what); }

    /// Real play only, as App Store previews require: a few seconds of the café, then each game against the
    /// computer (the moves are the game's own: the first tile that fits, the board games' auto move). Loading and
    /// waits for the server aren't recorded; each part is marked in film.txt for the cut. No coin stakes and no
    /// wheel (practice games, the prize and the wheel off), as on the iPhone.
    IEnumerator StoreFilmRun()
    {
        recordOn = false;
        // the store page's language ("-filmlang en" for the English page, Arabic otherwise)
        Loc.Set(AdFilm.Arg("-filmlang", "ar") == "en");
        float r0 = Time.realtimeSinceStartup;
        while ((net == null || !net.Online) && Time.realtimeSinceStartup - r0 < 120) yield return null;
        Debug.Log("[film] online=" + (net != null && net.Online) + " english=" + Loc.En);
        yield return new WaitForSeconds(2.5f);
        // the café and the home screen
        FilmMark("cafe"); recordOn = true;
        yield return new WaitForSeconds(3.5f);
        recordOn = false;
        foreach (var (mode, want, secs) in new[] { ("ffa2", "domino", 8f), ("mahbousa", "tawla", 7f), ("chess", "chess", 6f), ("ludo2", "ludo", 6f) })
        {
            if (view != null) Leave();
            yield return new WaitForSeconds(0.8f);
            Practice(mode);
            float w0 = Time.realtimeSinceStartup;
            while ((view == null || view.game != want) && Time.realtimeSinceStartup - w0 < 40) yield return null;
            if (view == null || view.game != want) { Debug.Log("[film] no " + want + " game"); continue; }
            yield return new WaitForSeconds(1.6f);   // (the deal settles, not recorded)
            FilmMark(want); recordOn = true;
            float s0 = Time.time;
            while (Time.time - s0 < secs && view != null && view.phase == "play")
            {
                if (view.MyTurn)
                {
                    yield return new WaitForSeconds(0.55f);
                    if (view == null || !view.MyTurn) continue;
                    if (view.Board) boardGame.AutoMove();
                    else
                    {
                        int pick = -1; char end = ' ';
                        foreach (var id in view.hand)
                        {
                            if (view.open >= 0 && view.line.Empty && id != view.open) continue;
                            var ends = Domino.EndsFor(view.line, id);
                            if (ends.Count > 0) { pick = id; end = ends[0]; break; }
                        }
                        if (pick >= 0) Play(pick, end);
                        else if (view.yard > 0 && string.IsNullOrEmpty(view.yardEnd))
                            Send(new Dictionary<string, object> { ["t"] = "act", ["a"] = new Dictionary<string, object> { ["t"] = "draw", ["from"] = "top" } });
                    }
                    yield return new WaitForSeconds(0.35f);
                }
                yield return null;
            }
            recordOn = false;
            FilmMark("end-" + want);
        }
        if (view != null) Leave();
        yield return new WaitForSeconds(1.5f);
        FilmMark("home"); recordOn = true;
        yield return new WaitForSeconds(3f);
        recordOn = false;
        FilmMark("done");
        try { File.WriteAllLines(Path.Combine(ShotDir, "film.txt"), filmMarks); } catch (System.Exception e) { Debug.Log("[film] " + e.Message); }
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }

    /* ---------- test recording ---------- */

    /// "-quickshots": only the screens that changed most, fast: the home screen, then a game against the computer
    /// of dominoes (one against one), chess, backgammon and ludo, a few pictures each; then the player quits.
    static readonly bool QuickShots = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quickshots") >= 0;
    IEnumerator QuickGameShots()
    {
        recordOn = false;   // (no film: the film's own capture each frame would take the place of these pictures)
        yield return new WaitForSeconds(2f);
        menus.FakeRace(); yield return new WaitForSeconds(1.5f); Still("q0-home.png");
        Loc.Set(true); menus.FakeRace(); yield return new WaitForSeconds(1f); Still("q0-home-en.png");
        Loc.Set(false); yield return new WaitForSeconds(0.5f);
        foreach (var (open, name) in new (System.Action, string)[] { (() => menus.OpenWheel(), "wheel"), (() => { menus.OpenPrizeRace(); menus.FakeRace(); }, "race"), (() => menus.OpenRewards(), "rewards"), (() => menus.OpenSettings(), "settings"), (() => menus.OpenShop(0), "shop"), (() => menus.OpenSeason(), "season") })
        { open(); yield return new WaitForSeconds(0.9f); Still("q0-" + name + ".png"); yield return new WaitForSeconds(0.4f); menus.Close(); menus.Close(); yield return new WaitForSeconds(0.3f); }
        Pick("domino"); yield return new WaitForSeconds(1.2f); Still("q0-picker.png"); yield return new WaitForSeconds(0.4f); Unpick(); yield return new WaitForSeconds(1.5f);
        foreach (var zg in new[] { "chess", "tawla" })
        {
            Pick(zg);
            foreach (var at in new[] { 0.25f, 0.5f, 0.75f, 0.93f }) { while (near < at) yield return null; Still("q0-zoom-" + zg + "-" + (int)(at * 100) + ".png"); yield return null; }
            yield return new WaitForSeconds(1f); Still("q0-zoom-" + zg + "-in.png"); yield return new WaitForSeconds(0.3f);
            Unpick(); while (near > 0.5f) yield return null; Still("q0-zoom-" + zg + "-out.png"); yield return new WaitForSeconds(1.5f);
        }
        Pick("domino"); yield return new WaitForSeconds(0.5f); Unpick(); yield return new WaitForSeconds(0.4f);
        foreach (var (mode, want, tag) in new[] { ("ffa2", "domino", "domino"), ("ffa4", "domino", "four"), ("estimation", "estimation", "estimation"), ("chess", "chess", "chess"), ("mahbousa", "tawla", "backgammon"), ("ludo2", "ludo", "ludo") })
        {
            if (view != null) Leave();
            yield return new WaitForSeconds(0.6f);
            Practice(mode);
            float t0 = Time.time;
            while ((view == null || view.game != want) && Time.time - t0 < 20) yield return null;
            if (view == null || view.game != want) { Debug.Log("[shots] no " + tag + " game"); continue; }
            yield return new WaitForSeconds(2.5f);
            Still($"q-{tag}-1.png");
            float played = 0; int shot = 2; bool tookShot = false;
            while (played < 26f && view != null && view.phase == "play")
            {
                if (view.MyTurn)
                {
                    yield return new WaitForSeconds(0.8f);
                    if (view == null || !view.MyTurn) continue;
                    if (view.Board) boardGame.AutoMove();
                    else
                    {
                        int pick = -1; char end = ' ';
                        foreach (var id in view.hand)
                        {
                            if (view.open >= 0 && view.line.Empty && id != view.open) continue;
                            var ends = Domino.EndsFor(view.line, id);
                            if (ends.Count > 0) { pick = id; end = ends[0]; break; }
                        }
                        if (pick >= 0) Play(pick, end);
                        else if (view.yard > 0 && string.IsNullOrEmpty(view.yardEnd))
                        {
                            // nothing fits: the two "take" buttons by the boneyard's ends
                            if (!tookShot)
                            {
                                tookShot = true; yield return new WaitForSeconds(0.6f); Still("q-domino-take.png");
                                foreach (var side in new[] { "bottom", "top" }) Send(new Dictionary<string, object> { ["t"] = "act", ["a"] = new Dictionary<string, object> { ["t"] = "peek", ["from"] = side } });
                                yield return new WaitForSeconds(0.8f); Still("q-domino-look.png");
                            }
                            Send(new Dictionary<string, object> { ["t"] = "act", ["a"] = new Dictionary<string, object> { ["t"] = "draw", ["from"] = Random.value < 0.5f ? "top" : "bottom" } });
                        }
                        yield return new WaitForSeconds(0.4f);
                    }
                }
                if (played > 8f * (shot - 1) && shot <= 3) { Still($"q-{tag}-{shot}.png"); shot++; }
                played += Time.deltaTime;
                yield return null;
            }
        }
        if (view != null) Leave();
        yield return new WaitForSeconds(1f);
        Debug.Log("[shots] quick shots done");
        Application.Quit();
    }

    /// The café, moving in on the tables, then (when the server answers) a real game of dominoes against
    /// the computer, playing the first tile that fits each turn; waits for the server aren't recorded.
    IEnumerator Shots()
    {
        yield return new WaitForSeconds(2.5f);
        Still("3-cafe.png");
        // close-ups of the regulars
        int n = 0;
        foreach (var p in cafe.Regulars())
        {
            if (p.Head == null) continue;
            var face = p.Head.position + Vector3.up * 0.55f;
            var fwd = p.Forward;
            var f2 = (face - p.transform.position); f2.y = 0;
            cafe.Shot(face + fwd * 3.2f + Vector3.up * 0.35f + Vector3.Cross(Vector3.up, fwd) * 0.8f, face);
            yield return new WaitForSeconds(0.25f);
            Still($"p{n++}-{p.name}.png");
            yield return new WaitForSeconds(0.8f);
        }
        // and two of them from further back, the whole body
        foreach (var p in cafe.Regulars())
        {
            var mid = p.transform.position + Vector3.up * 4.2f;
            var pf = p.Forward; var pr = Vector3.Cross(Vector3.up, pf);
            cafe.Shot(mid + (pr * 0.6f + Vector3.up * 0.15f + pf).normalized * 9.5f, mid);
            yield return new WaitForSeconds(0.25f);
            Still($"b-{p.name}.png");
            yield return new WaitForSeconds(0.2f);
        }
        cafe.Shot(null);
        yield return new WaitForSeconds(1.5f);
        Pick("ludo");
        yield return new WaitForSeconds(2.5f);
        Pick("domino");
        yield return new WaitForSeconds(3f);
        Still("4-picker.png");
        // the free server can take a while to wake up
        recordOn = false;
        float t0 = Time.realtimeSinceStartup;
        while ((net == null || !net.Online) && Time.realtimeSinceStartup - t0 < 120) yield return null;
        Debug.Log("[app] online=" + (net != null && net.Online) + " after " + (Time.realtimeSinceStartup - t0) + " s");
        if (net != null && net.Online)
        {
            // the menus, in Arabic and then in English
            recordOn = true;
            Pick("domino"); game.HidePicker();
            yield return new WaitForSeconds(0.6f);
            Still("m0-home.png");
            // the café floor: the tables' tags, the rewards, a first visit, and the café at other times of day
            Unpick(); yield return new WaitForSeconds(1.6f); Still("m0a-cafe-tags.png");
            menus.OpenRewards(); yield return new WaitForSeconds(0.8f); Still("m0b-rewards.png"); menus.Close();
            SetNewbie(true); yield return new WaitForSeconds(0.5f); Still("m0c-first-visit.png"); SetNewbie(false);
            // the first-open look round the café
            homeGroup.alpha = 0; StartCoroutine(cafe.Tour());
            yield return new WaitForSeconds(1.9f); Still("m0i-tour-door.png");
            yield return new WaitForSeconds(2.4f); Still("m0j-tour-sign.png");
            yield return new WaitForSeconds(6.5f); homeGroup.alpha = 1;
            cafe.ForceHour = 2.5f; yield return new WaitForSeconds(1.5f); Still("m0d-night.png");
            cafe.ForceHour = 9f; yield return new WaitForSeconds(1.5f); Still("m0e-morning.png");
            cafe.ForceHour = 17.6f; yield return new WaitForSeconds(1.5f); Still("m0f-sunset.png");
            cafe.Ramadan = true; cafe.ForceHour = 21f; yield return new WaitForSeconds(1.5f); Still("m0g-ramadan.png");
            cafe.Ramadan = false; cafe.ForceHour = -1;
            // the cheapest phones' level: how the café looks, and what it takes in memory
            Perf.Choose(Perf.Lowest0); yield return new WaitForSeconds(1.5f); Still("m0h-lowest.png"); Perf.LogMemory("lowest");
            Perf.Choose(-1); yield return new WaitForSeconds(1f); Perf.LogMemory("back to auto");
            Pick("domino"); game.HidePicker(); yield return new WaitForSeconds(0.6f);
            menus.OpenDaily(); yield return new WaitForSeconds(0.8f); Still("d1-daily.png");
            Send(new Dictionary<string, object> { ["t"] = "daily" }); yield return new WaitForSeconds(1.2f); Still("d2-daily-got.png");
            menus.Close();
            menus.ShowSeasonPromo(); yield return new WaitForSeconds(0.8f); Still("x17-season-promo.png");
            // the monthly money prize: the banner, the promo, the race, claiming it (made-up players)
            menus.Close(); menus.FakeRace(); yield return new WaitForSeconds(1.2f); Still("p0-home-prize.png");
            menus.ShowPrizePromo(); menus.FakeRace(); yield return new WaitForSeconds(0.8f); Still("p1-prize-promo.png");
            menus.OpenPrizeRace(); menus.FakeRace(); yield return new WaitForSeconds(0.8f); Still("p2-prize-race.png");
            menus.FakeClaim(); yield return new WaitForSeconds(0.8f); Still("p3-prize-claim.png");
            menus.Close();
            menus.OpenMissions(); yield return new WaitForSeconds(0.8f); Still("x1-missions.png");
            menus.OpenSeason(); yield return new WaitForSeconds(0.8f); Still("x2-season.png");
            menus.OpenFriends(); yield return new WaitForSeconds(1.2f); Still("x3-friends.png");
            menus.OpenTourney(); yield return new WaitForSeconds(1.2f); Still("x4-tourney.png");
            menus.OpenMyCard(); yield return new WaitForSeconds(1.2f); Still("x5-card.png");
            menus.OpenCollection(6); yield return new WaitForSeconds(0.8f); Still("x13-titles.png");
            menus.OpenShop(6); yield return new WaitForSeconds(0.8f); Still("x15-shop-win.png");
            for (int ok = 0; ok < 4; ok++) { menus.OfferKind = ok; menus.OpenShop(7); yield return new WaitForSeconds(0.8f); Still("x15b-shop-offers-" + ok + ".png"); }
            menus.OfferKind = 0;
            menus.ShowStarterPromo(); yield return new WaitForSeconds(0.8f); Still("x15e-starter-promo.png");
            menus.OpenShop(8); yield return new WaitForSeconds(0.8f); Still("x15c-shop-inventory.png");
            menus.InvKind = 3; menus.OpenShop(8); yield return new WaitForSeconds(0.8f); Still("x15d-inventory-dice.png"); menus.InvKind = 0;
            game.Celebrate(30, "win_fireworks"); yield return new WaitForSeconds(0.9f); Still("x16-fireworks.png");
            // the shop's 3D previews
            foreach (var id in new[] { "tawla_pharaoh", "pieces_gold", "tiles_ebony", "felt_royal" }) { menus.OpenPreview(id); yield return new WaitForSeconds(1.2f); Still($"x18-preview-{id}.png"); }
            menus.Close();
            menus.ShopGame = 1; menus.OpenShop(1); yield return new WaitForSeconds(0.8f); Still("x6-shop-boards-tawla.png");
            menus.ShopGame = 2; menus.OpenShop(1); yield return new WaitForSeconds(0.8f); Still("x7-shop-boards-chess.png");
            menus.ShopGame = 1; menus.OpenShop(2); yield return new WaitForSeconds(0.8f); Still("x8-shop-checkers.png");
            menus.ShopGame = 2; menus.OpenShop(2); yield return new WaitForSeconds(0.8f); Still("x9-shop-pieces.png");
            menus.ShopGame = 0; menus.OpenShop(1); yield return new WaitForSeconds(0.8f); Still("x10-shop-domino-board.png");
            menus.OpenShop(3); yield return new WaitForSeconds(0.8f); Still("x11-shop-dice.png");
            menus.OpenCollection(0); yield return new WaitForSeconds(0.8f); Still("x12-collection.png");
            menus.Close();
            menus.OpenSettings(); yield return new WaitForSeconds(0.8f); Still("m1-settings.png");
            menus.ShotWelcome(); yield return new WaitForSeconds(0.8f); Still("m1b-welcome-signin.png"); menus.Close();
            menus.OpenShop(0); yield return new WaitForSeconds(0.8f); Still("m2-shop-coins.png");
            menus.OpenShop(1); yield return new WaitForSeconds(0.8f); Still("m3-shop-tiles.png");
            menus.OpenLeaders(0); yield return new WaitForSeconds(2.5f); Still("m4-leaders.png");
            menus.OpenLeaders(1); yield return new WaitForSeconds(2f); Still("m4b-leaders-country.png");
            menus.OpenLeaders(2); yield return new WaitForSeconds(2f); Still("m4c-leaders-gov.png");
            menus.OpenLeaders(3); yield return new WaitForSeconds(2f); Still("m4d-leaders-titles.png");
            menus.OpenHowTo(0); yield return new WaitForSeconds(0.8f); Still("m5-howto.png");
            menus.Close();
            menus.WatchAd(); yield return new WaitForSeconds(1.5f); Still("m6-ad.png");
            yield return new WaitForSeconds(5f); Still("m7-ad-reward.png");
            Loc.Set(true); yield return new WaitForSeconds(0.8f); Still("m8-home-en.png");
            menus.ShotWelcome(); yield return new WaitForSeconds(0.8f); Still("m8b-welcome-signin-en.png"); menus.Close();
            menus.OpenMyCard(); yield return new WaitForSeconds(1.2f); Still("x14-card-en.png");
            menus.OpenShop(1); yield return new WaitForSeconds(0.8f); Still("m9-shop-en.png");
            menus.OpenHowTo(0); yield return new WaitForSeconds(0.8f); Still("m10-howto-en.png");
            menus.OpenSettings(); yield return new WaitForSeconds(0.8f); Still("m11-settings-en.png"); menus.OpenSupport(); yield return new WaitForSeconds(0.8f); Still("m12-support-en.png");
            // every other panel in English, looked over for Arabic left behind (the log, no pictures)
            menus.OpenRewards(); yield return new WaitForSeconds(0.7f); ArabicCheck("en-rewards");
            menus.OpenDaily(); yield return new WaitForSeconds(0.7f); ArabicCheck("en-daily");
            menus.OpenMissions(); yield return new WaitForSeconds(0.7f); ArabicCheck("en-missions");
            menus.OpenSeason(); yield return new WaitForSeconds(0.7f); ArabicCheck("en-season");
            menus.OpenFriends(); yield return new WaitForSeconds(1f); ArabicCheck("en-friends");
            menus.OpenTourney(); yield return new WaitForSeconds(1f); ArabicCheck("en-tourney");
            menus.OpenWheel(); yield return new WaitForSeconds(0.7f); ArabicCheck("en-wheel");
            menus.OpenPrizes(); yield return new WaitForSeconds(0.7f); ArabicCheck("en-prizes");
            menus.OpenEvent(); yield return new WaitForSeconds(0.7f); ArabicCheck("en-event");
            for (int lt = 0; lt < 4; lt++) { menus.OpenLeaders(lt); yield return new WaitForSeconds(1.2f); ArabicCheck("en-leaders-" + lt); }
            for (int ct = 0; ct < 7; ct++) { menus.OpenCollection(ct); yield return new WaitForSeconds(0.5f); ArabicCheck("en-collection-" + ct); }
            for (int sg = 0; sg < 3; sg++) for (int st = 0; st < 7; st++) { menus.ShopGame = sg; menus.OpenShop(st); yield return new WaitForSeconds(0.4f); ArabicCheck("en-shop-" + sg + "-" + st); }
            menus.ShopGame = 0;
            for (int ht = 0; ht < 5; ht++) { menus.OpenHowTo(ht); yield return new WaitForSeconds(0.4f); ArabicCheck("en-howto-" + ht); }
            menus.OpenPreview("tawla_pharaoh"); yield return new WaitForSeconds(1f); ArabicCheck("en-preview");
            menus.Close(); Unpick(); yield return new WaitForSeconds(1f); ArabicCheck("en-cafe"); Pick("domino"); game.HidePicker();
            menus.Close(); Loc.Set(false);
            // the café's five tables, then estimation against the computer (it runs on the server): pass or call,
            // say a number, play the cards that may be played
            game.HidePicker(); cafe.Focus(null); yield return new WaitForSeconds(2.5f); Still("e0-cafe.png");
            Loc.Set(true);   // estimation in English: its call panel, scores and messages are looked over too
            Pick("estimation"); yield return new WaitForSeconds(2.5f); Still("e1-picker.png");
            Practice("estimation");
            t0 = Time.realtimeSinceStartup;
            while ((view == null || view.game != "estimation") && Time.realtimeSinceStartup - t0 < 30) yield return null;
            Debug.Log("[test] estimation: " + (view == null ? "no table" : view.game + " " + view.phase));
            if (view != null && view.game == "estimation")
            {
                float pe = 0; int lastVe = -1; var phases = new HashSet<string>();
                while (pe < 45f && view != null && view.phase != "mend")
                {
                    var g = view.estimation;
                    if (g != null && view.MyTurn && view.v != lastVe)
                    {
                        lastVe = view.v;
                        yield return new WaitForSeconds(1.1f);
                        pe += 1.1f;
                        g = view?.estimation;
                        if (view == null || g == null || !view.MyTurn) continue;
                        string ph = g.Str("phase");
                        if (phases.Add(ph)) Still("e2-" + ph + ".png");
                        var ok = TableView.IntList(g.Arr(ph == "est" ? "estOptions" : "legal"));
                        var a = ph == "call" ? new Dictionary<string, object> { ["t"] = "call", ["n"] = 0 }
                            : ph == "est" ? new Dictionary<string, object> { ["t"] = "est", ["n"] = ok.Count > 0 ? ok[0] : 0 }
                            : new Dictionary<string, object> { ["t"] = "card", ["id"] = ok.Count > 0 ? ok[0] : -1 };
                        Send(new Dictionary<string, object> { ["t"] = "act", ["a"] = a });
                    }
                    pe += Time.deltaTime;
                    yield return null;
                }
                Still("e3-estimation-later.png");
                if (errorsSeen > 0) Debug.Log("[test] estimation: " + errorsSeen + " errors");
                Leave();
                yield return new WaitForSeconds(1f);
            }
            Loc.Set(false);
            recordOn = false;
            Practice("team");      // practice runs on the phone: no server needed
            t0 = Time.realtimeSinceStartup;
            while (view == null && Time.realtimeSinceStartup - t0 < 90) yield return null;
            recordOn = true;
            if (view != null)
            {
                Debug.Log("[app] at the table: " + view.mode + " seats " + view.seats.Count);
                float played = 0;
                int lastV = -1;
                while (played < 22f && view != null)
                {
                    if (view.MyTurn && view.v != lastV)
                    {
                        lastV = view.v;
                        yield return new WaitForSeconds(1.2f);
                        if (view == null || !view.MyTurn) continue;
                        foreach (var id in view.hand)
                        {
                            var ends = Domino.EndsFor(view.line, id);
                            if (view.open >= 0 && view.line.Empty && id != view.open) continue;
                            if (ends.Count == 0) continue;
                            if (ends.Count > 1) { TapTile(id); yield return new WaitForSeconds(1.2f); Still("6-choose.png"); PlayEnd(ends[0]); }
                            else Play(id, ends[0]);
                            break;
                        }
                    }
                    if (played > 8 && played < 8.1f) Still("5-domino.png");
                    played += Time.deltaTime;
                    yield return null;
                }
                SendEmote("nice"); yield return new WaitForSeconds(2.2f); Still("q-chat.png");
                Still("7-later.png");
                yield return new WaitForSeconds(2.5f); Still("v-board-view.png");
                Debug.Log("[test] board view: players shown " + (dominoTable.CharAtSeat(1) != null && dominoTable.CharAtSeat(1).gameObject.activeSelf));
                yield return new WaitForSeconds(0.6f);
                yield return new WaitForSeconds(0.5f);
            }
            Loc.Set(true);   // the board games in English (screenshots for the store in both languages)
            // the board games, each a practice game against the computer, played by the test for a while
            foreach (var (mode, tag) in new[] { ("tawla", "tawla"), ("chess", "chess"), ("ludo4", "ludo"), ("mahbousa", "mahbousa") })
            {
                // the board games in some of the new skins (mahbousa stays classic, to compare)
                Skins.Force.Clear();
                if (tag == "tawla") { Skins.Force["tawla"] = "tawla_pharaoh"; Skins.Force["checkers"] = "checkers_gold"; Skins.Force["dice"] = "dice_emerald"; }
                // (chess in its classic look: the walnut and maple board, boxwood and ebony pieces everyone starts with)
                if (tag == "ludo") Skins.Force["dice"] = "dice_pharaoh";
                recordOn = false;
                if (view != null) Leave();
                yield return new WaitForSeconds(0.5f);
                Practice(mode);
                float tw = Time.realtimeSinceStartup;
                string want = tag == "mahbousa" ? "tawla" : tag;
                while ((view == null || view.game != want) && Time.realtimeSinceStartup - tw < 30) yield return null;
                if (view == null || view.game != want) { Debug.Log("[app] no " + tag + " game (have " + (view == null ? "none" : view.game) + ")"); continue; }
                recordOn = true;
                Debug.Log("[app] playing " + tag);
                yield return new WaitForSeconds(1.2f);
                Still($"g-{tag}-1.png");
                float playedB = 0; int shotN = 2;
                while (playedB < 16f && view != null)
                {
                    if (view.MyTurn) { yield return new WaitForSeconds(0.7f); boardGame.AutoMove(); yield return new WaitForSeconds(0.5f); }
                    if (playedB > 5f * (shotN - 1) && shotN <= 3) { Still($"g-{tag}-{shotN}.png"); shotN++; }
                    playedB += Time.deltaTime;
                    yield return null;
                }
            }
            Loc.Set(false);
            // every other way to play, each for a few seconds (not filmed): the log says whether it plays
            foreach (var mode in new[] { "ffa2", "ffa3", "ffa4", "tawla31", "gulbahar", "chess1", "chess3", "chess10", "ludo2", "ludo3", "ludoq2", "ludoq4", "ludom2", "ludom4" })
            {
                recordOn = false;
                if (view != null) Leave();
                yield return new WaitForSeconds(0.3f);
                Practice(mode);
                float tm = Time.realtimeSinceStartup;
                while ((view == null || view.mode != mode) && Time.realtimeSinceStartup - tm < 10) yield return null;
                if (view == null || view.mode != mode) { Debug.Log("[test] " + mode + ": NO GAME"); continue; }
                int v0 = view.v, mine = 0;
                bool sawOther = false;
                // one against one at the domino table: the scores bar with its tags, the boneyard's line, the timer
                if (mode == "ffa2") { recordOn = true; yield return new WaitForSeconds(2.5f); Still("g-domino-1v1.png"); recordOn = false; }
                for (float t = 0; t < 4f && view != null; t += Time.deltaTime)
                {
                    if (view.turn >= 0 && view.turn != view.you) sawOther = true;
                    if (view.MyTurn)
                    {
                        if (view.Board) boardGame.AutoMove();
                        else foreach (var id in view.hand)
                        {
                            var ends = Domino.EndsFor(view.line, id);
                            if ((view.open >= 0 && view.line.Empty && id != view.open) || ends.Count == 0) continue;
                            Play(id, ends[0]); break;
                        }
                        mine++;
                        yield return new WaitForSeconds(0.4f);
                    }
                    yield return null;
                }
                Debug.Log($"[test] {mode}: ok, {view?.seats.Count} seats, phase {view?.phase}, {(view != null ? view.v - v0 : 0)} updates, my moves {mine}, computer played {sawOther}");
            }
            // a room for friends: the lobby with its code
            recordOn = false;
            if (view != null) Leave();
            yield return new WaitForSeconds(0.5f);
            CreateRoom("ffa4", 0);
            float tl = Time.realtimeSinceStartup;
            while (view == null && Time.realtimeSinceStartup - tl < 20) yield return null;
            recordOn = true;
            yield return new WaitForSeconds(1.0f);
            Still("r-lobby.png");
            if (view != null) { AddBot(1); yield return new WaitForSeconds(0.6f); Still("r-lobby-bot.png"); }
            yield return new WaitForSeconds(0.4f);
            // the ways into a game, looked over in both languages: the picker, playing with a friend, waiting for players
            if (view != null) Leave();
            yield return new WaitForSeconds(1.5f);
            Loc.Set(false);
            Pick("domino"); yield return new WaitForSeconds(2.5f); Still("u1-picker-ar.png");
            game.ShowFriendPanel(); yield return new WaitForSeconds(0.6f); Still("u2-friend-ar.png");
            Pick("ludo"); yield return new WaitForSeconds(2.5f); Still("u3-picker-ludo-ar.png");
            game.ShowQueue(new Dictionary<string, object> { ["count"] = 1.0, ["need"] = 4.0, ["botsAt"] = 0.0, ["now"] = 0.0 });
            yield return new WaitForSeconds(0.6f); Still("u4-queue-ar.png"); game.ShowQueue(null);
            game.HidePicker(); cafe.Focus(null); yield return new WaitForSeconds(2.5f); Still("u5-home-ar.png");
            Loc.Set(true);
            Pick("tawla"); yield return new WaitForSeconds(2.5f); Still("u6-picker-en.png");
            game.ShowFriendPanel(); yield return new WaitForSeconds(0.6f); Still("u7-friend-en.png");
            game.HidePicker(); cafe.Focus(null); yield return new WaitForSeconds(2.5f); Still("u8-home-en.png");
            Loc.Set(false);
        }
        Debug.Log("[app] recording done, frames=" + frame);
        yield return null; yield return null;
        foreach (var (f, name) in stills)
        {
            var src = Path.Combine(ShotDir, "frames", $"f{Mathf.Min(f, frame - 1):D4}.png");
            try { File.Copy(src, Path.Combine(ShotDir, name), true); } catch (System.Exception e) { Debug.Log("[app] still " + name + ": " + e.Message); }
        }
        offline = null;
        Application.Quit();
        // the desktop test player sometimes hangs while shutting down: make sure it ends
        yield return new WaitForSecondsRealtime(5);
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    static int Stakes0() => GameUi.Stakes[0];
}
