// The players' panel down the left of the table: everyone in the game, a row each: photo, name, the computer or
// online (or their title), how many tiles they hold (or their clock), and their points. The one whose turn it is
// has a gold row. Nothing else stands there, and nothing of it reaches the board.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class GameUi
{
    const float PanelWide = 188, PanelTop = 56;
    RectTransform panel;
    class Row
    {
        public RectTransform box, takenBox; public Image back; public GameObject gold, line; public RawImage face, crown; public string faceKey = "";
        public Text name, sub, score, count; public RectTransform badge; public string badgeKey = ""; public int seat = -1; public Image tint; public bool clock;
    }
    readonly Row[] rows = new Row[4];
    string panelTaken = "";

    void BuildPanel()
    {
        var p = Ui.NavyPanel(hud, "Panel", new Color32(0x12, 0x5e, 0x60, 0xff));
        p.raycastTarget = true;
        panel = p.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(PanelWide, 120), new Vector2(12, -PanelTop));
        for (int i = 0; i < 4; i++)
        {
            var r = rows[i] = new Row();
            var b = Ui.Box(panel, "Row" + i, Color.clear);
            r.box = b.rectTransform; r.back = b;
            r.tint = Ui.Box(r.box, "Team", Color.clear); r.tint.raycastTarget = false; r.tint.rectTransform.Fill(1);
            var g = Ui.Box(r.box, "Turn", new Color(1f, 0.78f, 0.3f, 0.26f)); g.raycastTarget = false; g.rectTransform.Fill();
            var edge = Ui.Ring(g.transform, Ui.Gold); edge.sprite = Ui.RingThick;
            r.gold = g.gameObject; r.gold.SetActive(false);
            var ln = Ui.Box(r.box, "Line", new Color(1, 1, 1, 0.13f), false); ln.raycastTarget = false; r.line = ln.gameObject;
            ln.rectTransform.anchorMin = new Vector2(0, 1); ln.rectTransform.anchorMax = Vector2.one; ln.rectTransform.offsetMin = new Vector2(8, 0); ln.rectTransform.offsetMax = new Vector2(-8, 1);
            r.face = Ui.Avatar(r.box, "Face", 40, out var av, out _); av.name = "Avatar";
            r.name = Ui.Label(r.box, "", 14, Color.white, TextAnchor.MiddleRight, Ui.Bold); FitText.OneLine(r.name);
            r.sub = Ui.Label(r.box, "", 10, new Color(0.78f, 0.93f, 0.89f), TextAnchor.MiddleRight, Ui.Bold); FitText.OneLine(r.sub);
            r.score = Ui.Label(r.box, "", 21, Ui.GoldLight, TextAnchor.MiddleCenter, Ui.LatinBold); FitText.OneLine(r.score);
            r.count = Ui.Label(r.box, "", 11, new Color(0.88f, 0.96f, 0.94f), TextAnchor.MiddleCenter, Ui.Bold); FitText.OneLine(r.count);
            r.crown = Ui.Picture(r.box, "Crown", Menus.Icon("t_crown")); r.crown.color = Ui.Gold;
            r.takenBox = Ui.Rect("Taken", r.box);
            var row = r;
            b.gameObject.AddComponent<Button>().onClick.AddListener(() => { if (row.seat >= 0 && app.view != null && row.seat != app.view.you) { Sfx.Tap(); app.menus.OpenCardSeat(row.seat); } });
        }
        panel.gameObject.SetActive(false);
    }

    /// Just right of a player's row (where their chat bubble comes out), from the screen's middle.
    bool RowOf(int seat, out Vector2 at)
    {
        at = Vector2.zero;
        if (panel == null || !panel.gameObject.activeSelf) return false;
        foreach (var r in rows)
            if (r != null && r.seat == seat && r.box.gameObject.activeSelf)
            {
                float y = root.rect.height / 2 - PanelTop + r.box.anchoredPosition.y - r.box.sizeDelta.y / 2;
                at = new Vector2(-root.rect.width / 2 + 12 + PanelWide + 86, y);
                return true;
            }
        return false;
    }

    void ShowPanel(TableView v)
    {
        if (panel == null || !panel.gameObject.activeSelf || upright) return;
        int n = Mathf.Min(4, v.seats.Count), me = v.you >= 0 ? v.you : 0;
        bool en = Loc.En, team = v.mode == "team" && n == 4, chess = v.game == "chess";
        // you, then the others in turn order; in teams you and your partner, then the other two
        var order = team ? new[] { me, (me + 2) % 4, (me + 1) % 4, (me + 3) % 4 } : null;
        float rowH = n == 2 ? (chess ? 74 : 60) : 51, y = -5;
        int best = -1, top = int.MinValue; bool tie = false;
        for (int s = 0; s < v.scores.Count; s++) { if (v.scores[s] > top) { top = v.scores[s]; best = s; tie = false; } else if (v.scores[s] == top) tie = true; }
        for (int i = 0; i < 4; i++)
        {
            var r = rows[i]; bool on = i < n;
            if (r.box.gameObject.activeSelf != on) r.box.gameObject.SetActive(on);
            if (!on) { r.seat = -1; continue; }
            int seat = order != null ? order[i] : (me + i) % v.seats.Count;
            r.seat = seat;
            var st = v.seats[seat];
            r.box.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(PanelWide - 10, rowH), new Vector2(0, y));
            y -= rowH + 2;
            if (r.line.activeSelf != (i > 0)) r.line.SetActive(i > 0);
            r.tint.color = !team ? Color.clear : i < 2 ? new Color(0.25f, 0.95f, 0.75f, 0.1f) : new Color(1f, 0.35f, 0.3f, 0.14f);
            bool turn = v.phase == "play" && v.turn == seat;
            if (r.gold.activeSelf != turn) r.gold.SetActive(turn);
            float mid = chess && n == 2 ? 9 : 0, d = en ? 1 : -1;
            var av = (RectTransform)r.box.Find("Avatar");
            float size = n == 2 ? 44 : 38;
            av.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(size, size), new Vector2(d * (size / 2 + 6), mid));
            string key = st == null ? "-" : st.ch + "|" + st.photo;
            if (key != r.faceKey)
            {
                r.faceKey = key;
                r.face.texture = st == null ? Menus.Icon("user") : Menus.Face(st.ch);
                r.face.uvRect = st == null || !string.IsNullOrEmpty(st.photo) ? new Rect(0, 0, 1, 1) : new Rect(0, 0.2f, 1, 0.8f);
                if (st != null) Photo.Into(r.face, st.photo);
            }
            // the name over what they are; the points at the other end, over what they hold
            float textW = PanelWide - 10 - size - 14 - 46;
            var side = en ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            r.name.alignment = side; r.sub.alignment = side;
            var a0 = new Vector2(en ? 0 : 1, 0.5f);
            r.name.rectTransform.Place(a0, new Vector2(en ? 0 : 1, 0.5f), new Vector2(textW, 20), new Vector2(d * (size + 12), mid + 9));
            r.sub.rectTransform.Place(a0, new Vector2(en ? 0 : 1, 0.5f), new Vector2(textW, 15), new Vector2(d * (size + 12), mid - 9));
            var a1 = new Vector2(en ? 1 : 0, 0.5f);
            string nm = seat == v.you ? Loc.T("إنت") : NameOf(v, seat);
            Put(r.name, nm);
            string sub; Color sc = new Color(0.78f, 0.93f, 0.89f);
            if (st == null) sub = "";
            else if (st.back > 0 && !st.bot) { sub = Loc.T("بيرجع") + " " + Mathf.Max(0, Mathf.CeilToInt((float)((st.back - app.ServerNow()) / 1000))) + Loc.T("ث"); sc = new Color(1f, 0.75f, 0.35f); }
            else if (st.away && !st.bot) { sub = Loc.T("الكمبيوتر بيلعب مكانه"); sc = new Color(1f, 0.75f, 0.35f); }
            else if (st.bot) sub = Loc.T("كمبيوتر");
            else { sub = Loc.T("أونلاين"); sc = Ui.OnlineGreen; }
            // their title takes that line (not the computer's, nor while they are coming back)
            string tid = st == null || st.bot || st.back > 0 || st.away ? null : st.title;
            string bk = tid + "|" + Titles.Version;
            if (bk != r.badgeKey)
            {
                r.badgeKey = bk;
                if (r.badge != null) Destroy(r.badge.gameObject);
                r.badge = string.IsNullOrEmpty(tid) ? null : Titles.Badge(r.box, tid, 9);
            }
            if (r.badge != null)
            {
                r.badge.Place(a0, new Vector2(en ? 0 : 1, 0.5f), r.badge.sizeDelta, new Vector2(d * (size + 10), mid - 10));
                r.badge.localScale = Vector3.one * Mathf.Min(1f, textW / Mathf.Max(1f, r.badge.sizeDelta.x));
                sub = "";
            }
            Put(r.sub, sub); r.sub.color = sc;
            int t = team ? v.TeamOf(seat) : seat;
            bool shown = !team || i % 2 == 0;   // (a team's points once, on its first row)
            string hold = v.clocks != null && v.Board ? Clock(v, seat) : v.game == "domino" && st != null ? st.count + " " + Loc.T(st.count == 1 ? "حجر" : "حجارة") : "";
            string pts = shown && v.scores.Count > t ? v.scores[t].ToString() : "";
            bool clock = v.clocks != null && v.Board;
            if (r.score.text != pts) r.score.text = pts;
            Put(r.count, hold);
            if (r.clock != clock) { r.clock = clock; r.count.fontSize = clock ? 14 : 11; }
            bool alone = hold == "" || pts == "";
            r.score.rectTransform.Place(a1, new Vector2(en ? 1 : 0, 0.5f), new Vector2(46, 26), new Vector2(-d * 3, mid + (alone ? 0 : 8)));
            r.count.rectTransform.Place(a1, new Vector2(en ? 1 : 0, 0.5f), new Vector2(46, 16), new Vector2(-d * 3, mid + (alone ? 0 : -11)));
            bool lead = !tie && top > 0 && best == t && shown;
            if (r.crown.gameObject.activeSelf != lead) r.crown.gameObject.SetActive(lead);
            if (lead) r.crown.rectTransform.Place(new Vector2(en ? 0 : 1, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(17, 17), new Vector2(d * (size / 2 + 6), mid + size / 2 - 1));
            r.takenBox.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(PanelWide - 22, 18), new Vector2(6, 3));
        }
        var want = new Vector2(PanelWide, 8 - y - 5);
        if (panel.sizeDelta != want) panel.sizeDelta = want;
        PanelTaken(chess && n == 2);
    }

    static void Put(Text t, string s) { if (t.name == "P|" + s) return; t.name = "P|" + s; t.Set(s); }

    /// Chess: the pieces each side has taken, along the foot of its row, and who is ahead.
    void PanelTaken(bool on)
    {
        string key = on ? string.Join("", taken[0]) + "|" + string.Join("", taken[1]) + "|" + takenLead + "|" + Loc.En : "-";
        if (key == panelTaken) return;
        panelTaken = key;
        for (int k = 0; k < 2; k++)
        {
            var box = rows[k].takenBox;
            for (int i = box.childCount - 1; i >= 0; i--) Destroy(box.GetChild(i).gameObject);
            if (!on) continue;
            var list = taken[k];
            float step = Mathf.Min(11f, 128f / Mathf.Max(1, list.Count));
            for (int i = 0; i < list.Count; i++)
                Ui.Picture(box, "Piece", BoardGame.PieceIcon(list[i])).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(17, 17), new Vector2(i * step, 0));
            int ahead = k == 0 ? takenLead : -takenLead;
            if (ahead > 0)
                Ui.Label(box, "+" + ahead, 11, new Color(0.55f, 1f, 0.7f), TextAnchor.MiddleLeft, Ui.LatinBold).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24, 18), new Vector2(list.Count * step + 8, 0));
        }
    }
}
