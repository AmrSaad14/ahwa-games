// The domino game in 3D: the big table in the middle of the café, the players in their chairs around it,
// the line of play laid out like at a real table, opponents' tiles standing on edge facing them,
// the boneyard in a corner and a gold ring in front of whoever's turn it is.
using System.Collections.Generic;
using UnityEngine;

public class DominoTable : MonoBehaviour
{
    public const float TS = 0.62f;            // one layout unit in the world (a tile is 2 long)
    public const float T = 6f;                // half the side of the table
    const float SEAT_R = T + 1.5f;
    // the green mat (half sizes): with its inlaid frame, and the cloth inside it
    public const float MatX = 8.8f, MatZ = 4.7f, FieldX = 7.8f, FieldZ = 3.72f;
    const float YardX = 7.0f, YTS = 0.5f;     // the boneyard's column on the cloth, and its tiles' size
    float XMax = 5.7f / TS;                   // the line turns here: a clear gap before the boneyard
    float fit = 1f;                           // the tiles' size: big while the line is short, a step smaller when it needs the room
    static readonly float[] Fits = { 1.55f, 1.38f, 1.22f, 1.1f, 1f, 0.92f, 0.84f, 0.76f, 0.68f };
    public static readonly string[] CharNames = { "AmFathi", "CaptainSami", "Ziko", "Mona", "Nada", "HajjMahmoud" };

    Cafe cafe;
    Vector3 C, F, R, U = Vector3.up;          // table centre, toward you, to your right, up
    GameObject table;
    Transform lineG, propsG, ghostG;
    GameObject ring;
    readonly Person[] chars = new Person[4];
    readonly int[] charCh = { -1, -1, -1, -1 };
    readonly string[] charHat = new string[4];
    readonly GameObject[] drinks = new GameObject[4];
    readonly string[] drinkId = new string[4];
    GameObject felt; string feltId;
    Vector3 lastNewAt;   // where the newest tile on the table lies (the one a winner slams down)
    readonly GameObject[] chairs = new GameObject[4];
    public readonly int[] posToSeat = { -1, -1, -1, -1 };
    readonly HashSet<int> known = new HashSet<int>();
    readonly Dictionary<int, float> dropAt = new Dictionary<int, float>();
    // the boneyard's line: how long it was when dealt, how many left from its bottom, the last draw seen
    string yardDeal = ""; int yardStart, yardBottomGone, yardSeenK = -1;
    readonly Vector3[] yardEnds = new Vector3[2];   // where its top (0) and bottom (1) tiles lie now
    public int YardCount { get; private set; }
    TableView view;
    string viewKey = "", resultKey = "";
    public int sel = -1;
    public List<char> choose;

    public void Init(Cafe c)
    {
        cafe = c;
        C = Vector3.zero;
        F = c.Front; R = Vector3.Cross(U, -F);
        var prefab = Resources.Load<GameObject>("Art/MainTable");
        if (prefab != null) { table = Instantiate(prefab, C, Quaternion.identity); table.name = "MainTable"; table.SetActive(false); }
        // a lamp hanging over the game table
        if (table != null)
        {
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.type = LightType.Point; lamp.color = new Color(1f, 0.8f, 0.55f); lamp.intensity = 1.7f; lamp.range = 22f;
            lamp.shadows = LightShadows.None;
            lamp.transform.SetParent(table.transform, false);
            lamp.transform.position = C + Vector3.up * 9f + F * 1.5f;
        }
        lineG = new GameObject("Line").transform;
        propsG = new GameObject("Props").transform;
        ghostG = new GameObject("Ghosts").transform;
        ring = MakeRing();
        ring.SetActive(false);
    }

    public Vector3 SeatPoint(int pos) => pos == 0 ? C + F * SEAT_R : pos == 1 ? C - R * SEAT_R : pos == 2 ? C - F * SEAT_R : C + R * SEAT_R;
    /// The places round the table for you and the players after you in turn order (0 you, 1 your left, 2 across,
    /// 3 your right). Dominoes go round to the right, as in the café: the player on your left plays before you and
    /// the one on your right after you.
    static int[] PositionsFor(int n, bool toRight) => n == 2 ? new[] { 0, 2 }
        : n == 3 ? (toRight ? new[] { 0, 3, 1 } : new[] { 0, 1, 3 })
        : toRight ? new[] { 0, 3, 2, 1 } : new[] { 0, 1, 2, 3 };

    /// Where a point of the layout (tile units) is on the table.
    Vector3 At(float x, float y, float lift = 0) => C + R * (x * TS * fit) + F * (y * TS * fit) + U * (TileArt.H * TS / 2 + 0.02f + lift);
    /// Which of these ends a tile dropped at a screen point is closest to (where it would land on each).
    public char NearestEnd(Domino.Line line, int id, List<char> ends, Vector2 screen)
    {
        char best = ends[0]; float bd = float.MaxValue;
        var cam = cafe.cam;
        foreach (var e in ends)
        {
            var g = Domino.Preview(line, id, e, XMax);
            Vector3 sp = cam.WorldToScreenPoint(At(g.x, g.y));
            float d = (new Vector2(sp.x, sp.y) - screen).sqrMagnitude;
            if (d < bd) { bd = d; best = e; }
        }
        return best;
    }

    Quaternion Along(float ang)
    {
        var dir = R * Mathf.Cos(ang) + F * Mathf.Sin(ang);
        return Quaternion.LookRotation(Vector3.Cross(dir, U), U);
    }

    Renderer[] tableParts;
    public void Show(bool on)
    {
        if (table != null)
        {
            table.SetActive(on);
            // the old table's own wood stays out of the picture: the new top is drawn instead
            if (tableParts == null) tableParts = table.GetComponentsInChildren<Renderer>(true);
            foreach (var r in tableParts) if (r != null) r.enabled = false;
        }
        NewTable.Show(on);
        lineG.gameObject.SetActive(on); propsG.gameObject.SetActive(on); ghostG.gameObject.SetActive(on);
        if (!on)
        {
            ring.SetActive(false);
            for (int p = 0; p < 4; p++) { SetChar(p, -1, null); SetDrink(p, null); }
            if (felt != null) { Destroy(felt); felt = null; feltId = null; }
            view = null; viewKey = ""; known.Clear(); dropAt.Clear(); yardDeal = "";
        }
    }

    public void Set(TableView v, int sel, List<char> choose)
    {
        bool newRound = view == null || view.round != v.round || view.id != v.id;
        if (newRound) { known.Clear(); dropAt.Clear(); yardDeal = ""; }
        view = v; this.sel = sel; this.choose = choose;
        Seat();
        // the cloth on your table (your own choice, from the shop or the season pass)
        NewTable.ShowMat(v.game == "domino", Look.MyFelt, F);
        Rebuild();
    }

    void Seat()
    {
        var v = view;
        var chs = new[] { -1, -1, -1, -1 };
        var hats = new string[4]; var drinkIds = new string[4];
        for (int i = 0; i < 4; i++) posToSeat[i] = -1;
        int n = v.seats.Count, bas = v.you >= 0 ? v.you : 0;
        var list = PositionsFor(n, v.game == "domino");
        for (int k = 0; k < n && k < list.Length; k++)
        {
            int seat = (bas + k) % n, pos = list[k];
            posToSeat[pos] = seat;
            var s = v.seats[seat];
            // you are the camera: your own chair stays empty so nothing blocks your view
            if (s != null && !(pos == 0 && v.you >= 0)) { chs[pos] = s.ch; hats[pos] = s.hat; }
            if (s != null && v.phase != "lobby") drinkIds[pos] = !string.IsNullOrEmpty(s.served) ? s.served : string.IsNullOrEmpty(s.drink) ? "drink_tea" : s.drink;
        }
        for (int p = 0; p < 4; p++) { SetChar(p, chs[p], hats[p]); SetDrink(p, drinkIds[p]); }
    }

    /// The drink by a place at the table: on the player's right, clear of their tiles.
    void SetDrink(int pos, string id)
    {
        if (drinkId[pos] == id || (serving[pos] != null && serving[pos] == id)) return;   // (the waiter is bringing that one)
        drinkId[pos] = id;
        if (drinks[pos] != null) { Destroy(drinks[pos]); drinks[pos] = null; }
        if (id == null || table == null) return;
        if (pos != 0 && !served.Contains(pos)) return;   // (yours, and any glass the waiter brought: the board stays clear)
        drinks[pos] = Look.Drink(id, table.transform, DrinkSpot(pos), view != null && view.game == "tawla" ? 0.75f : 1.1f);
    }

    /* ---------- the waiter ---------- */

    readonly string[] serving = new string[4];
    readonly HashSet<int> served = new HashSet<int>();
    Vector3 DrinkSpot(int pos)
    {
        // on the wood beside the board: under the mat's left corner (dominoes), or right of the board
        string g = view != null ? view.game : "domino";
        float k = pos == 0 ? 0 : 1.15f;
        if (g == "domino") return C - R * (MatX - 0.7f - k) + F * (MatZ + 0.95f);
        float hx = g == "tawla" ? 5.6f : g == "ludo" ? 6.1f : 5.4f, hz = g == "tawla" ? 3.8f : hx;
        return g == "tawla" ? C - R * (hx - 0.6f - k) + F * (hz + 0.7f) : C + R * (hx + 1f) + F * (hz - 1f - k);
    }

    /// A drink someone ordered: the waiter's tray comes in from that player's side of the table, sets the glass
    /// down at their place (taking the old glass away) and goes back. Everyone at the table sees it.
    public void Serve(int seat, string id)
    {
        int pos = System.Array.IndexOf(posToSeat, seat);
        if (pos < 0 || table == null) return;
        serving[pos] = id; served.Add(pos);
        StartCoroutine(ServeRun(pos, id));
    }

    System.Collections.IEnumerator ServeRun(int pos, string id)
    {
        var spot = DrinkSpot(pos);
        var toP = (SeatPoint(pos) - C); toP.y = 0; toP.Normalize();
        var right = Vector3.Cross(toP, U);
        // the tray: a round metal plate, with the waiter's hand under it and the glass on it
        var tray = new GameObject("Waiter tray");
        tray.transform.SetParent(table.transform, true);
        var plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(plate.GetComponent<Collider>());
        plate.transform.SetParent(tray.transform, false);
        plate.transform.localScale = new Vector3(3.2f, 0.06f, 3.2f);
        plate.GetComponent<Renderer>().sharedMaterial = Art.Mat(new Color(0.8f, 0.76f, 0.68f), 0.75f, 0.85f);   // a brass tray
        var hand = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        Destroy(hand.GetComponent<Collider>());
        hand.transform.SetParent(tray.transform, false);
        hand.transform.localScale = new Vector3(0.75f, 3.2f, 0.75f);
        hand.transform.localRotation = Quaternion.FromToRotation(Vector3.up, toP);
        hand.transform.localPosition = toP * 3.4f + Vector3.down * 0.45f;
        hand.GetComponent<Renderer>().sharedMaterial = Art.Mat(new Color(0.96f, 0.94f, 0.9f), 0.3f);   // the waiter's white sleeve
        var glass = Look.Drink(id, tray.transform, tray.transform.position, 1.25f);
        if (glass == null) { Destroy(tray); serving[pos] = null; SetDrink(pos, id); yield break; }
        glass.transform.localPosition = Vector3.up * 0.05f;
        // in from beyond the table edge on the player's side, a little to their right
        Vector3 from = spot + toP * 16f + right * 2f + U * 3.2f, over = spot + U * 1.6f, down = spot + U * 0.02f;
        float t = 0;
        Sfx.Tap();
        while (t < 1f) { t += Time.deltaTime / 0.9f; tray.transform.position = Vector3.Lerp(from, over, Ease(t)) + U * Mathf.Sin(t * Mathf.PI) * 0.8f; yield return null; }
        // the old glass goes, the new one comes down onto the table
        if (drinks[pos] != null) { Destroy(drinks[pos]); drinks[pos] = null; }
        t = 0;
        while (t < 1f) { t += Time.deltaTime / 0.35f; tray.transform.position = Vector3.Lerp(over, down, Ease(t)); yield return null; }
        glass.transform.SetParent(table.transform, true);
        glass.transform.position = spot;
        drinks[pos] = glass; drinkId[pos] = id; serving[pos] = null;
        Sfx.Clack();
        // the empty tray goes back the way it came
        var back0 = tray.transform.position;
        t = 0;
        while (t < 1f) { t += Time.deltaTime / 0.7f; tray.transform.position = Vector3.Lerp(back0, from, Ease(t)); yield return null; }
        Destroy(tray);
    }
    static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

    void SetChar(int pos, int ch, string hat)
    {
        if (charCh[pos] == ch && charHat[pos] == hat) return;
        if (chars[pos] != null) { Destroy(chars[pos].gameObject); chars[pos] = null; }
        if (chairs[pos] != null) { Destroy(chairs[pos]); chairs[pos] = null; }
        charCh[pos] = ch; charHat[pos] = hat;
        if (ch < 0 || ch >= CharNames.Length) return;
        var at = SeatPoint(pos);
        chairs[pos] = cafe.MakeChair(at, C);
        var p = Person.Make(CharNames[ch], at);
        if (p == null) return;
        p.reach = SEAT_R - T + 0.55f;
        p.Face(C);
        Look.Hat(p, ch, hat);
        chars[pos] = p;
        ApplyView();
    }

    /// Board-only view: the players (and their chairs) step out of the picture.
    public void ApplyView()
    {
        bool show = false;   // the board is seen from above: the players step out of the picture (their name tags stay)
        for (int p = 0; p < 4; p++)
        {
            if (chars[p] != null) chars[p].gameObject.SetActive(show);
            if (chairs[p] != null) chairs[p].SetActive(show);
        }
    }

    public Person CharAtSeat(int seat) { int pos = System.Array.IndexOf(posToSeat, seat); return pos >= 0 ? chars[pos] : null; }
    public Vector3 HeadOfSeat(int seat)
    {
        int pos = System.Array.IndexOf(posToSeat, seat);
        if (pos < 0) return C;
        var c = chars[pos];
        if (c != null && c.Head != null) return c.Top + U * 0.45f;   // just above the head (and hat)
        return C + (SeatPoint(pos) - C) * 0.8f + U * 0.5f;
    }

    static void Clear(Transform t) { for (int i = t.childCount - 1; i >= 0; i--) Destroy(t.GetChild(i).gameObject); }

    void Rebuild()
    {
        var v = view;
        Clear(lineG); Clear(propsG); Clear(ghostG);
        // the glow for a dragged tile follows the table as it is now (a new tile, no longer your turn: gone)
        if (UiDrag.Active == null || v == null || !v.MyTurn || !v.hand.Contains(hintId)) ClearHint();
        else if (hintId >= 0) Hint(hintId);
        ring.SetActive(false);
        if (v == null || v.phase == "lobby") return;
        if (v.Board) { TurnAndCheers(v); return; }   // chess, tawla, ludo: their board is drawn by BoardGame
        float now = Time.time;
        // the biggest tiles with which the whole line (and one more tile at either end) stays on the cloth
        List<Domino.Placement> laid = null;
        foreach (var f in Fits)
        {
            fit = f; XMax = 5.75f / (TS * f);
            laid = Domino.LayoutLine(v.line, XMax);
            bool ok = true;
            foreach (var pl in laid)
            {
                float c = Mathf.Abs(Mathf.Cos(pl.ang)), s = Mathf.Abs(Mathf.Sin(pl.ang));
                if ((Mathf.Abs(pl.y) + s + c * 0.5f) * TS * f > FieldZ - 0.25f || (Mathf.Abs(pl.x) + c + s * 0.5f) * TS * f > YardX - 0.7f) { ok = false; break; }
            }
            if (ok) break;
        }
        foreach (var pl in laid)
        {
            var m = TileArt.Make(pl.a, pl.b);
            m.transform.SetParent(lineG, false);
            m.transform.localScale = Vector3.one * TS * fit;
            m.transform.SetPositionAndRotation(At(pl.x, pl.y), Along(pl.ang));
            if (!known.Contains(pl.id))
            {
                known.Add(pl.id); lastNewAt = At(pl.x, pl.y);
                if ((v.last != null && v.last.t == "play" && v.last.id == pl.id) || v.phase == "rend" || v.phase == "mend") dropAt[pl.id] = now;
            }
            if (dropAt.TryGetValue(pl.id, out var d) && now - d < 0.6f) m.AddComponent<Drop>().from = U * 1.2f;
        }
        if (sel >= 0 && choose != null)
            foreach (var e in choose)
            {
                var g = Domino.Preview(v.line, sel, e, XMax);
                var m = new GameObject("Ghost " + e);
                m.transform.SetParent(ghostG, false);
                m.AddComponent<MeshFilter>().sharedMesh = TileArt.Body;
                m.AddComponent<MeshRenderer>().sharedMaterial = TileArt.GhostMat;
                m.transform.localScale = Vector3.one * TS * fit * 1.06f;
                m.transform.SetPositionAndRotation(At(g.x, g.y, 0.02f), Along(g.ang));
                var col = m.AddComponent<BoxCollider>(); col.size = new Vector3(TileArt.W, TileArt.H * 3, TileArt.D);
                m.AddComponent<GhostEnd>().end = e;
            }
        // the others' tiles, face down in a row on their side of the inlaid frame, their picture beside them: how many
        // each still holds, at a glance
        for (int pos = 1; pos < 4; pos++)
        {
            int seat = posToSeat[pos];
            if (seat < 0 || seat >= v.seats.Count || v.seats[seat] == null) continue;
            int n = v.seats[seat].count;
            bool across = pos == 2;
            const float HS = 0.42f;   // smaller than the tiles played
            float room = across ? 7.5f : 2 * MatZ - 2.6f, pit = Mathf.Min(0.47f, room / Mathf.Max(1, n - 1)), wide = (n - 1) * pit;
            // (across: a little left of the middle, clear of the "draw" button on the right)
            Vector3 mid = across ? C - F * (MatZ - 0.5f) - R * 1.4f : C + R * ((MatX - 0.5f) * (pos == 3 ? 1 : -1)) + F * 0.45f;
            var step = across ? R : F;
            for (int i = 0; i < n; i++)
            {
                var t = TileArt.Make(0, 0, false);
                t.transform.SetParent(propsG, false);
                t.transform.localScale = Vector3.one * HS;
                t.transform.SetPositionAndRotation(mid + step * (i * pit - wide / 2) + U * (TileArt.H * HS / 2 + 0.03f), Along(across ? Mathf.PI / 2 : 0));
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = BackMat;
            }
            Portrait(v.seats[seat].ch, mid - step * (wide / 2 + 0.95f), v.phase == "play" && v.turn == seat);
        }
        // the boneyard: face down in one straight line along the right of the table, its top far from you and its
        // bottom near you; you draw from either end (until a drawn tile fits: then everybody uses that end)
        string deal = v.id + ":" + v.round;
        if (deal != yardDeal || v.yard > yardStart - yardBottomGone) { yardDeal = deal; yardStart = v.yard; yardBottomGone = 0; yardSeenK = v.last != null ? v.last.k : -1; }
        if (v.last != null && v.last.t == "draw" && v.last.k != yardSeenK) { yardSeenK = v.last.k; if (v.last.yardFrom == "bottom") yardBottomGone++; }
        yardBottomGone = Mathf.Clamp(yardBottomGone, 0, Mathf.Max(0, yardStart - v.yard));
        YardCount = v.yard;
        if (v.yard > 0)
        {
            float pitch = Mathf.Min(0.58f, (2 * FieldZ - 0.75f) / Mathf.Max(1, yardStart - 1)), len = (yardStart - 1) * pitch;
            bool pick = v.MyTurn && v.phase == "play" && !Domino.CanPlay(v.line, v.hand) && v.you >= 0;
            for (int j = yardBottomGone; j < yardBottomGone + v.yard; j++)
            {
                var at = C + R * YardX + F * (len / 2 - j * pitch) + U * (TileArt.H * YTS / 2 + 0.02f);
                var t = TileArt.Make(0, 0, false);
                t.transform.SetParent(propsG, false);
                t.transform.localScale = Vector3.one * YTS;
                t.transform.SetPositionAndRotation(at, Along(0));
                bool bottom = j == yardBottomGone, top = j == yardBottomGone + v.yard - 1;
                if (top) yardEnds[0] = at; if (bottom) yardEnds[1] = at;
                // the end(s) you can draw from now glow gold under the tile
                bool can = (top && v.yardEnd != "bottom") || (bottom && v.yardEnd != "top");
                if (pick && can) Glow(at, t.transform.rotation);
            }
        }
        TurnAndCheers(v);
        // someone just played: their hand goes out to the tile
        if (v.last != null && v.last.t == "play" && v.last.k.ToString() != viewKey)
        {
            viewKey = v.last.k.ToString();
            var who = CharAtSeat(v.last.s);
            foreach (var pl in Domino.LayoutLine(v.line, XMax)) if (pl.id == v.last.id && who != null) who.Gesture(At(pl.x, pl.y));
        }
    }

    /// The gold ring in front of whoever's turn it is; at the end of a round the winners cheer, the others sulk.
    void TurnAndCheers(TableView v)
    {
        if (v.phase == "play" && v.turn >= 0)
        {
            int pos = System.Array.IndexOf(posToSeat, v.turn);
            if (pos >= 0)
            {
                var dir = (SeatPoint(pos) - C).normalized;
                ring.transform.position = C + dir * (T - 0.6f) + U * 0.02f;
                ring.SetActive(false);   // (the players' panel shows whose turn it is)
            }
        }
        string rk = v.phase == "rend" || v.phase == "mend" ? v.id + ":" + v.round + ":" + v.phase : "";
        if (rk != "" && rk != resultKey)
        {
            resultKey = rk;
            int wt = v.phase == "mend" && v.match != null ? v.match.team : v.Board ? v.endWinner : v.result != null ? v.result.team : -1;
            // dominoes: whoever went out slams the last tile down (and the table shakes), then everyone reacts
            int slammer = !v.Board && v.result != null && !v.result.blocked ? v.result.winner : -1;
            if (slammer >= 0 && v.last != null)
            {
                var spot = lastNewAt;
                var who = CharAtSeat(slammer);
                if (who != null) who.Slam(spot);
                StartCoroutine(SlamThen(v, wt, slammer, who != null ? 0.55f : 0.05f));
            }
            else React(v, wt, -1);
        }
    }

    System.Collections.IEnumerator SlamThen(TableView v, int wt, int slammer, float delay)
    {
        yield return new WaitForSeconds(delay);
        Sfx.Slam(); Sfx.Buzz();
        cafe.Shake(0.22f);
        yield return new WaitForSeconds(0.5f);
        React(v, wt, slammer);
    }

    void React(TableView v, int wt, int skip)
    {
        for (int seat = 0; seat < v.seats.Count; seat++)
        {
            var who = CharAtSeat(seat);
            if (who == null || wt < 0) continue;
            if (v.TeamOf(seat) == wt) who.Win(); else who.Lose();
        }
    }

    static Material backMat, edgeOn, edgeOff;
    /// The back of the tiles the others hold: deep red, so they never look like the boneyard's.
    static Material BackMat => backMat != null ? backMat : backMat = Art.Mat(new Color(0.62f, 0.07f, 0.11f), 0.45f);
    static readonly Dictionary<int, Material> faceMats = new Dictionary<int, Material>();

    /// A small picture of a player lying on the frame, in a gold edge (brighter on their turn).
    void Portrait(int ch, Vector3 at, bool turn)
    {
        if (!faceMats.TryGetValue(ch, out var m) || m == null)
        {
            m = Art.Mat(Color.white, 0.1f, 0, Menus.Face(ch));
            m.mainTextureScale = new Vector2(1, 0.8f); m.mainTextureOffset = new Vector2(0, 0.2f);
            faceMats[ch] = m;
        }
        var flat = Quaternion.LookRotation(-F, U) * Quaternion.Euler(90, 0, 0);
        var edge = Art.Sheet("Edge", propsG, turn ? 1.04f : 0.94f, turn ? 1.04f : 0.94f, Vector3.zero, turn ? (edgeOn != null ? edgeOn : edgeOn = Art.Mat(new Color(1f, 0.8f, 0.25f), 0.3f)) : (edgeOff != null ? edgeOff : edgeOff = Art.Mat(new Color(0.75f, 0.52f, 0.2f), 0.3f)));
        edge.transform.SetPositionAndRotation(at + U * 0.03f, flat);
        var pic = Art.Sheet("Face", propsG, 0.82f, 0.82f, Vector3.zero, m);
        pic.transform.SetPositionAndRotation(at + U * 0.04f, flat);
    }

    /// Where the "draw" buttons go: on the mat's inlaid frame, above and below the boneyard (their right ends).
    public Vector3 TakeSpot(int k) => C + R * (MatX - 0.1f) + F * ((MatZ - 0.45f) * (k == 0 ? -1 : 1));
    /// Where the boneyard's top (0) or bottom (1) tile lies now.
    public Vector3 YardEnd(int k) => yardEnds[k];

    /// A soft gold edge under a tile on the table.
    void Glow(Vector3 at, Quaternion rot)
    {
        var g = new GameObject("Glow");
        g.transform.SetParent(propsG, false);
        var mesh = new Mesh();
        float hx = TileArt.W * YTS / 2 + 0.12f, hz = TileArt.D * YTS / 2 + 0.09f;
        mesh.SetVertices(new List<Vector3> { new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz) });
        var tri = new List<int> { 0, 2, 1, 0, 3, 2 };
        mesh.SetTriangles(tri, 0); mesh.RecalculateNormals();
        if (mesh.normals[0].y < 0) { tri.Reverse(); mesh.SetTriangles(tri, 0); mesh.RecalculateNormals(); }
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = TileArt.Make(TileArt.Clear, new Color(1f, 0.8f, 0.3f, 0.85f));
        g.transform.SetPositionAndRotation(at - U * (TileArt.H * YTS / 2 - 0.01f), rot);
    }

    GameObject MakeRing()
    {
        var go = new GameObject("TurnRing");
        var mesh = new Mesh();
        const int seg = 48; float r0 = 0.75f, r1 = 1.05f;
        var vs = new List<Vector3>(); var tr = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2 / seg;
            var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            vs.Add(d * r0); vs.Add(d * r1);
            if (i < seg) { int b = i * 2; tr.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 }); }
        }
        mesh.SetVertices(vs); mesh.SetTriangles(tr, 0); mesh.RecalculateNormals();
        // face up whichever way the triangles turned
        if (mesh.normals[0].y < 0) { tr.Reverse(); mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); }
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mat = TileArt.Make(TileArt.Clear, new Color(1f, 0.81f, 0.43f, 0.75f));
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// While you drag a tile from your hand: the spots where it fits glow on the table (gone when you let go).
    Transform hintG;
    public void Hint(int id)
    {
        if (hintG == null) hintG = new GameObject("Hints").transform;
        Clear(hintG);
        hintId = id;
        var v = view;
        if (v == null || id < 0 || !v.MyTurn) return;
        if (v.open >= 0 && v.line.Empty && id != v.open) return;
        foreach (var e in Domino.EndsFor(v.line, id))
        {
            var g = Domino.Preview(v.line, id, e, XMax);
            var m = new GameObject("Hint " + e);
            m.transform.SetParent(hintG, false);
            m.AddComponent<MeshFilter>().sharedMesh = TileArt.Body;
            m.AddComponent<MeshRenderer>().sharedMaterial = TileArt.GhostMat;
            m.transform.localScale = Vector3.one * TS * fit * 1.06f;
            m.transform.SetPositionAndRotation(At(g.x, g.y, 0.02f), Along(g.ang));
        }
    }
    int hintId = -1;
    public void ClearHint() { hintId = -1; if (hintG != null) Clear(hintG); }

    void Update()
    {
        // the spots where your tile can go pulse gold
        // a glow with no finger dragging its tile (a drag that ended unseen): gone
        if (hintG != null && hintG.childCount > 0 && UiDrag.Active == null) ClearHint();
        if ((ghostG != null && ghostG.childCount > 0) || (hintG != null && hintG.childCount > 0))
            TileArt.GhostMat.color = new Color(1f, 0.82f, 0.32f, 0.42f + Mathf.Sin(Time.time * 6f) * 0.22f);
        if (ring.activeSelf) { var c = ring.GetComponent<MeshRenderer>().sharedMaterial; c.color = new Color(1f, 0.81f, 0.43f, 0.45f + Mathf.Sin(Time.time * 3f) * 0.25f); }
    }
}

/// A tile that was just played drops onto the table.
public class Drop : MonoBehaviour
{
    public Vector3 from;
    Vector3 to; float t;
    void Start() { to = transform.position; transform.position = to + from; }
    void Update()
    {
        t += Time.deltaTime / 0.35f;
        float k = Mathf.Clamp01(t); k = 1 - (1 - k) * (1 - k);
        transform.position = Vector3.Lerp(to + from, to, k);
        if (t >= 1) Destroy(this);
    }
}

/// A glowing spot where the chosen tile can go (tap it to play there).
public class GhostEnd : MonoBehaviour { public char end; }
