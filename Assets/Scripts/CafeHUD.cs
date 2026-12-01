using System.Collections.Generic;
using UnityEngine;

// 画面表示（発表用）。1920x1080 を基準に、どの画面サイズでも同じ見た目に拡大縮小する。
// レイアウト：左の列＝今日の状況・正解との比較／右の列＝日ごとの利益・今日の決定／下＝ミーティングの記録
// 真ん中（およそ横960px）を店のために空けておく。Hキーで表示のオン・オフ。
public class CafeHUD : MonoBehaviour
{
    public enum Speaker { Manager, Deputy }

    [Header("レイアウト（1920x1080基準のピクセル）")]
    public float columnWidth = 440f;
    public float margin = 20f;
    public float logHeight = 190f;
    public bool showHud = true;
    public bool showResults = true;

    class Bubble { public string text; public float until; }
    readonly Dictionary<Speaker, Bubble> bubbles = new Dictionary<Speaker, Bubble>();
    readonly List<string> log = new List<string>();

    CafeSimulation sim;
    CafeVisuals vis;
    float scale = 1f;

    GUIStyle titleSt, textSt, smallSt, bubbleSt, pillSt, logSt, bigSt, numSt;

    static readonly Color Panel = new Color(0.08f, 0.07f, 0.06f, 0.80f);
    static readonly Color Accent = new Color(0.95f, 0.75f, 0.35f);
    static readonly Color Good = new Color(0.35f, 0.8f, 0.45f);
    static readonly Color Bad = new Color(0.9f, 0.35f, 0.3f);
    static readonly Color ManagerColor = new Color(0.18f, 0.24f, 0.5f);
    static readonly Color DeputyColor = new Color(0.15f, 0.42f, 0.3f);

    public void Init(CafeSimulation s, CafeVisuals v) { sim = s; vis = v; }

    public string Name(Speaker who)
    {
        var t = who == Speaker.Manager ? sim.managerType : sim.deputyType;
        string role = who == Speaker.Manager ? "店長" : "副店長";
        return t == CafeSimulation.PersonaType.None ? role : $"{role}（{t}）";
    }

    // seconds <= 0 なら次のSayまで表示し続ける
    public void Say(Speaker who, string text, float seconds, bool addToLog = true)
    {
        bubbles[who] = new Bubble { text = text, until = seconds > 0f ? Time.unscaledTime + seconds + 1.5f : 0f };
        if (addToLog)
        {
            log.Add($"{Name(who)}：{text.Replace("\n", " ")}");
            if (log.Count > 60) log.RemoveAt(0);
        }
    }

    public void ClearBubbles() { bubbles.Clear(); }

    void EnsureStyles()
    {
        if (titleSt != null) return;
        titleSt = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, wordWrap = true };
        titleSt.normal.textColor = Accent;
        textSt = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true };
        textSt.normal.textColor = Color.white;
        numSt = new GUIStyle(textSt) { fontSize = 30, fontStyle = FontStyle.Bold };
        smallSt = new GUIStyle(textSt) { fontSize = 16 };
        bigSt = new GUIStyle(textSt) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        bubbleSt = new GUIStyle(GUI.skin.label) { fontSize = 20, wordWrap = true, padding = new RectOffset(14, 14, 10, 10) };
        bubbleSt.normal.textColor = new Color(0.12f, 0.1f, 0.08f);
        pillSt = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(8, 8, 3, 3), wordWrap = false };
        pillSt.normal.textColor = Color.white;
        logSt = new GUIStyle(textSt) { fontSize = 18 };
    }

    void OnGUI()
    {
        if (sim == null || vis == null || !sim.Ready) return;

        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.H) { showHud = !showHud; e.Use(); }
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.R) { showResults = !showResults; e.Use(); }

        EnsureStyles();
        scale = Screen.height / 1080f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float vw = Screen.width / scale, vh = 1080f;

        DrawWorldLabels(vw);
        if (!showHud) return;

        float y = margin;
        y = DrawStatusPanel(margin, y, columnWidth) + 12f;
        DrawAnswerPanel(margin, y, columnWidth);

        float rx = vw - margin - columnWidth;
        y = DrawProfitChart(rx, margin, columnWidth) + 12f;
        DrawDecisionPanel(rx, y, columnWidth);

        DrawLog(vw, vh);
        DrawBanner(vw);

        if (sim.Finished && showResults) DrawResults(vw, vh);
    }

    // ---------- 実験終了後の結果画面（Rキーで表示／非表示） ----------
    void DrawResults(float vw, float vh)
    {
        Fill(new Rect(0, 0, vw, vh), new Color(0f, 0f, 0f, 0.55f));
        float w = Mathf.Min(1500f, vw - 80f), h = 860f;
        var r = new Rect(vw / 2 - w / 2, vh / 2 - h / 2, w, h);
        Fill(r, new Color(0.10f, 0.09f, 0.08f, 0.97f));
        Fill(new Rect(r.x, r.y, r.width, 6), Accent);

        string cond = $"{sim.storeSize}（{sim.Seats}席）／{sim.ConditionLabel}／情報 {sim.infoLevel}／{sim.History.Count}日間" +
                      (string.IsNullOrEmpty(sim.BatchLabel) ? "" : $"\n{sim.BatchLabel}");
        var tst = new GUIStyle(titleSt) { fontSize = 36 };
        GUI.Label(new Rect(r.x + 40, r.y + 28, w - 80, 48), "実験結果", tst);
        GUI.Label(new Rect(r.x + 40, r.y + 80, w - 80, 50), cond, smallSt);

        // 左：価格の推移
        var chart = new Rect(r.x + 40, r.y + 130, w * 0.58f, h - 210);
        DrawPriceChart(chart);

        // 右：数字のまとめ
        float x = chart.xMax + 40, y = r.y + 130, iw = r.xMax - 40 - x;
        var last = sim.History[sim.History.Count - 1];
        y = Metric(x, y, iw, "最終価格", $"{last.price}円", $"正解 {sim.OptimalPrice}円（{sim.BandMin}〜{sim.BandMax}円）");
        y = Metric(x, y, iw, "正解付近に着いた日", sim.ReachedDay > 0 ? $"{sim.ReachedDay}日目" : "到達せず", "最大利益の97%以内に初めて入った日");
        y = Metric(x, y, iw, "達成率", $"{sim.Achievement * 100f:F0}%",
            $"毎日正解の価格だった場合の平均利益の合計 {sim.BestPossibleTotal:N0}円 に対して");
        y = Metric(x, y, iw, "実際の利益合計", $"{sim.TotalProfit:N0}円", $"取り損ね（リグレット）合計 {sim.CumulativeRegret:N0}円");
        y = Metric(x, y, iw, "満席で帰った客", $"{sim.TotalLost}人", $"販売 {sim.TotalServed}杯に対して");
        if (sim.ProposalCount > 0)
            Metric(x, y, iw, "店長の案が修正された日", $"{sim.ProposalChangedCount} / {sim.ProposalCount}日",
                $"うち副店長の意見で値下げしたのは {sim.ProposalLoweredCount}日");

        string foot = "Rキーでこの画面を閉じる／Hキーで表示を消す" +
                      (string.IsNullOrEmpty(sim.ResultImagePath) ? "" : "　　画像を保存しました：Logsフォルダ");
        GUI.Label(new Rect(r.x + 40, r.yMax - 44, w - 80, 28), foot, smallSt);
    }

    float Metric(float x, float y, float w, string label, string value, string note)
    {
        var lst = new GUIStyle(smallSt); lst.normal.textColor = new Color(1f, 1f, 1f, 0.7f);
        var vst = new GUIStyle(numSt) { fontSize = 34 }; vst.normal.textColor = Accent;
        GUI.Label(new Rect(x, y, w, 24), label, lst);
        GUI.Label(new Rect(x, y + 22, w, 44), value, vst);
        float nh = H(note, smallSt, w);
        GUI.Label(new Rect(x, y + 66, w, nh), note, smallSt);
        return y + 66 + nh + 16;
    }

    void DrawPriceChart(Rect area)
    {
        Fill(area, new Color(1f, 1f, 1f, 0.04f));
        GUI.Label(new Rect(area.x + 12, area.y + 8, area.width, 30), "価格の推移", new GUIStyle(titleSt) { fontSize = 22 });

        var plot = new Rect(area.x + 70, area.y + 54, area.width - 96, area.height - 110);
        float minP = sim.minPrice, maxP = sim.maxPrice;
        float Y(float p) => plot.y + plot.height * (1f - (p - minP) / (maxP - minP));
        int n = Mathf.Max(1, sim.days);
        float slot = plot.width / n;
        float X(int day) => plot.x + slot * (day - 0.5f);

        // 正解の範囲（帯）と正解の線
        Fill(Rect.MinMaxRect(plot.x, Y(sim.BandMax), plot.xMax, Y(sim.BandMin)), new Color(0.95f, 0.75f, 0.35f, 0.18f));
        float oy = Y(sim.OptimalPrice);
        for (float lx = plot.x; lx < plot.xMax; lx += 16f) Fill(new Rect(lx, oy - 1.5f, 9f, 3f), Accent);

        // 目盛り
        for (int p = sim.minPrice; p <= sim.maxPrice; p += 200)
        {
            Fill(new Rect(plot.x, Y(p), plot.width, 1), new Color(1, 1, 1, 0.12f));
            GUI.Label(new Rect(area.x + 8, Y(p) - 11, 60, 22), $"{p}円", smallSt);
        }
        for (int d = 1; d <= n; d++)
        {
            if (d != 1 && d % 5 != 0) continue;
            GUI.Label(new Rect(X(d) - 14, plot.yMax + 6, 50, 22), $"{d}日", smallSt);
        }

        // 実際の価格（階段状の線）と店長の案（青い点）
        var hist = sim.History;
        var priceColor = Color.white;
        for (int i = 0; i < hist.Count; i++)
        {
            var hd = hist[i];
            float x = X(hd.day), y = Y(hd.price);
            Fill(new Rect(x - slot / 2f, y - 2, slot, 4), priceColor);
            if (i > 0)
            {
                float py = Y(hist[i - 1].price);
                Fill(new Rect(x - slot / 2f - 1, Mathf.Min(py, y) - 2, 3, Mathf.Abs(py - y) + 4), priceColor);
            }
            Fill(new Rect(x - 6, y - 6, 12, 12), hd.inBand ? Good : priceColor);

            if (hd.meeting != null && hd.meeting.proposalPrice > 0 && hd.meeting.proposalPrice != hd.price)
            {
                float qy = Y(hd.meeting.proposalPrice);
                Fill(new Rect(x - 5, qy - 5, 10, 10), new Color(0.45f, 0.6f, 1f));
                Fill(new Rect(x - 1, Mathf.Min(qy, y), 2, Mathf.Abs(qy - y)), new Color(0.45f, 0.6f, 1f, 0.5f));
            }
        }

        // 凡例
        float ly = area.yMax - 30, lx2 = plot.x;
        Fill(new Rect(lx2, ly + 8, 22, 4), priceColor); GUI.Label(new Rect(lx2 + 28, ly - 2, 140, 24), "決定した価格", smallSt);
        Fill(new Rect(lx2 + 170, ly + 4, 12, 12), Good); GUI.Label(new Rect(lx2 + 188, ly - 2, 140, 24), "正解付近の日", smallSt);
        Fill(new Rect(lx2 + 320, ly + 4, 10, 10), new Color(0.45f, 0.6f, 1f)); GUI.Label(new Rect(lx2 + 336, ly - 2, 200, 24), "店長の案（修正前）", smallSt);
        Fill(new Rect(lx2 + 520, ly + 2, 22, 14), new Color(0.95f, 0.75f, 0.35f, 0.4f)); GUI.Label(new Rect(lx2 + 548, ly - 2, 200, 24), "正解の範囲", smallSt);
    }

    // ---------- 3D空間の上に出す表示 ----------
    void DrawWorldLabels(float vw)
    {
        if (ToGui(vis.SignPos, out var sp)) Pill(sp, vis.cafeName, new Color(0.12f, 0.33f, 0.25f), 1.15f);
        if (ToGui(vis.MenuPos, out var mp)) Pill(mp, $"コーヒー {sim.Price}円", new Color(0.15f, 0.15f, 0.15f), 1.05f);

        foreach (var c in Customer.All)
        {
            var mood = c.CurrentMood;
            if (mood == Customer.Mood.None) continue;
            if (!ToGui(c.transform.position + Vector3.up * (c.headHeight + 0.3f), out var p)) continue;
            switch (mood)
            {
                case Customer.Mood.Declined: Pill(p, "高い…", new Color(0.35f, 0.35f, 0.4f, 0.85f), 0.9f); break;
                case Customer.Mood.Lost: Pill(p, "満席…", Bad, 0.9f); break;
                case Customer.Mood.Ordering: Pill(p, "注文", new Color(0.55f, 0.35f, 0.2f, 0.95f), 0.9f); break;
            }
        }

        DrawStaff(Speaker.Manager, vis.Manager, -1f, vw);
        DrawStaff(Speaker.Deputy, vis.Deputy, 1f, vw);
    }

    void DrawStaff(Speaker who, Customer staff, float side, float vw)
    {
        if (staff == null) return;
        Vector3 head = staff.transform.position + Vector3.up * (staff.headHeight + 0.15f);
        if (!ToGui(head, out var p)) return;
        var color = who == Speaker.Manager ? ManagerColor : DeputyColor;
        Pill(new Vector2(p.x + side * 55f, p.y), Name(who), color, 0.95f);

        if (!bubbles.TryGetValue(who, out var b)) return;
        if (b.until > 0f && Time.unscaledTime > b.until) return;

        const float w = 440f;
        var content = new GUIContent(b.text);
        float h = bubbleSt.CalcHeight(content, w);
        float x = Mathf.Clamp(p.x - w / 2f + side * 150f, margin, vw - w - margin);
        float y = Mathf.Max(margin, p.y - h - 34f);
        var r = new Rect(x, y, w, h);
        Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), color);
        Fill(r, new Color(1f, 0.99f, 0.96f, 0.97f));
        GUI.Label(r, content, bubbleSt);
    }

    // ---------- 左：今日の状況と損益分岐点 ----------
    float DrawStatusPanel(float x0, float y0, float w)
    {
        float pad = 16f, iw = w - pad * 2f;
        float x = x0 + pad;
        // まず高さを測ってから背景を描く
        string title = $"{vis.cafeName}　{sim.storeSize}（{sim.Seats}席）";
        string l1 = $"{sim.Day}日目 / 全{sim.days}日　　{sim.ClockText}";
        string l3 = $"固定費 {sim.FixedCost:N0}円/日　変動費 {sim.variableCostPerCup}円/杯";
        string l4 = $"通行人 {sim.Passersby}　入らず {sim.Declined}　来店 {sim.Arrivals}";
        string l5 = $"販売 {sim.Served}杯　満席で帰った {sim.Lost}人";
        string l6 = $"売上 {sim.Revenue:N0}円";
        float be = sim.BreakevenCups;
        string beMsg = sim.Served >= be
            ? $"損益分岐点（{be:F1}杯）を突破！"
            : $"損益分岐点 {be:F1}杯まで あと {Mathf.CeilToInt(be - sim.Served)}杯";

        var batchSt = new GUIStyle(smallSt); batchSt.normal.textColor = Accent;
        float h = pad
            + H(title, titleSt, iw) + 4
            + (string.IsNullOrEmpty(sim.BatchLabel) ? 0f : H(sim.BatchLabel, batchSt, iw) + 4)
            + H(l1, textSt, iw)
            + H("今日の価格", numSt, iw) + 4
            + H(l3, smallSt, iw) + 8
            + H(l4, textSt, iw) + H(l5, textSt, iw) + 8
            + H(l6, textSt, iw) + 8
            + 26 + 8 + H(beMsg, smallSt, iw) + pad;

        Fill(new Rect(x0, y0, w, h), Panel);
        float y = y0 + pad;
        y = Line(x, y, iw, title, titleSt) + 4;
        if (!string.IsNullOrEmpty(sim.BatchLabel)) y = Line(x, y, iw, sim.BatchLabel, batchSt) + 4;
        y = Line(x, y, iw, l1, textSt);

        // 価格は大きく
        var priceSt = new GUIStyle(numSt); priceSt.normal.textColor = Color.white;
        float ph = H("今日の価格", numSt, iw);
        GUI.Label(new Rect(x, y, 160, ph), "今日の価格", textSt);
        GUI.Label(new Rect(x + 130, y - 4, iw - 130, ph), $"{sim.Price}円", priceSt);
        y += ph + 4;

        y = Line(x, y, iw, l3, smallSt) + 8;
        y = Line(x, y, iw, l4, textSt);
        y = Line(x, y, iw, l5, textSt) + 8;

        int profit = sim.ProfitNow;
        float lh = H(l6, textSt, iw);
        GUI.Label(new Rect(x, y, iw, lh), l6, textSt);
        var pst = new GUIStyle(textSt) { fontStyle = FontStyle.Bold };
        pst.normal.textColor = profit >= 0 ? Good : Bad;
        GUI.Label(new Rect(x + 200, y, iw - 200, lh), $"利益 {profit:N0}円", pst);
        y += lh + 8;

        // 損益分岐点バー
        float max = Mathf.Max(be * 1.8f, sim.Served + 5f, 10f);
        var bar = new Rect(x, y, iw, 26);
        Fill(bar, new Color(1f, 1f, 1f, 0.12f));
        Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(sim.Served / max), bar.height), sim.Served >= be ? Good : Bad);
        float bx = bar.x + bar.width * Mathf.Clamp01(be / max);
        Fill(new Rect(bx - 2, bar.y - 6, 4, bar.height + 12), Accent);
        y += 26 + 8;
        Line(x, y, iw, beMsg, smallSt);
        return y0 + h;
    }

    // ---------- 左：正解との比較 ----------
    void DrawAnswerPanel(float x0, float y0, float w)
    {
        if (!sim.showAnswerOnScreen) return;
        float pad = 16f, iw = w - pad * 2f, x = x0 + pad;
        string t = "正解との比較（店長たちには秘密）";
        string a = $"正解の価格　{sim.OptimalPrice}円\n（{sim.BandMin}〜{sim.BandMax}円なら最大利益の97%以上）";
        string b = $"今の価格での平均利益　{sim.ExpectedProfitNow:N0}円\n最大　{sim.OptimalProfit:N0}円";
        string c = $"累計の取り損ね　{sim.CumulativeRegret:N0}円";
        string d = $"正解付近に着いた日　{(sim.ReachedDay > 0 ? sim.ReachedDay + "日目" : "まだ")}";
        float h = pad + H(t, titleSt, iw) + 6 + H(a, textSt, iw) + 6 + H(b, textSt, iw) + 6 + H(c, textSt, iw) + H(d, textSt, iw) + pad;
        Fill(new Rect(x0, y0, w, h), Panel);
        float y = y0 + pad;
        var ts = new GUIStyle(titleSt) { fontSize = 20 };
        y = Line(x, y, iw, t, ts) + 6;
        y = Line(x, y, iw, a, textSt) + 6;
        y = Line(x, y, iw, b, textSt) + 6;
        y = Line(x, y, iw, c, textSt);
        Line(x, y, iw, d, textSt);
    }

    // ---------- 右：日ごとの利益 ----------
    float DrawProfitChart(float x0, float y0, float w)
    {
        const float h = 320f;
        var r = new Rect(x0, y0, w, h);
        Fill(r, Panel);
        GUI.Label(new Rect(r.x + 16, r.y + 12, w - 32, 34), "日ごとの利益", titleSt);

        var plot = new Rect(r.x + 62, r.y + 58, r.width - 80, r.height - 100);
        var hist = sim.History;
        float maxV = Mathf.Max(1000f, sim.showAnswerOnScreen ? sim.OptimalProfit * 1.15f : 0f);
        float minV = 0f;
        foreach (var hh in hist) { maxV = Mathf.Max(maxV, hh.profit * 1.1f); minV = Mathf.Min(minV, hh.profit * 1.1f); }
        float span = Mathf.Max(1f, maxV - minV);
        float Y(float v) => plot.y + plot.height * (1f - (v - minV) / span);

        Fill(new Rect(plot.x, Y(0), plot.width, 2), new Color(1, 1, 1, 0.5f));
        GUI.Label(new Rect(r.x + 6, Y(maxV) - 10, 56, 22), $"{maxV / 1000f:F0}千", smallSt);
        GUI.Label(new Rect(r.x + 6, Y(0) - 10, 56, 22), "0", smallSt);
        if (minV < 0) GUI.Label(new Rect(r.x + 6, Y(minV) - 14, 56, 22), $"{minV / 1000f:F0}千", smallSt);

        int n = Mathf.Max(1, sim.days);
        float slot = plot.width / n;
        for (int i = 0; i < hist.Count; i++)
        {
            var d = hist[i];
            float bx = plot.x + slot * i + slot * 0.15f;
            float top = Y(Mathf.Max(0, d.profit)), bottom = Y(Mathf.Min(0, d.profit));
            Fill(new Rect(bx, top, slot * 0.7f, Mathf.Max(2f, bottom - top)), d.profit >= 0 ? Good : Bad);
            if (d.inBand && sim.showAnswerOnScreen) Fill(new Rect(bx, top - 8, slot * 0.7f, 4), Accent);
        }
        for (int d = 1; d <= n; d++)
        {
            if (d != 1 && d % 5 != 0) continue;
            GUI.Label(new Rect(plot.x + slot * (d - 1), plot.yMax + 4, 50, 22), $"{d}日", smallSt);
        }

        if (sim.showAnswerOnScreen)
        {
            float oy = Y(sim.OptimalProfit);
            for (float lx = plot.x; lx < plot.xMax; lx += 16f) Fill(new Rect(lx, oy, 9f, 3f), Accent);
            // 凡例はタイトルの右に置いて線と重ならないようにする
            Fill(new Rect(r.xMax - 200, r.y + 26, 22, 3), Accent);
            var st = new GUIStyle(smallSt); st.normal.textColor = Accent;
            GUI.Label(new Rect(r.xMax - 172, r.y + 15, 170, 24), "正解での平均利益", st);
        }
        return y0 + h;
    }

    // ---------- 右：今日の決定 ----------
    void DrawDecisionPanel(float x0, float y0, float w)
    {
        var m = sim.TodayMeeting;
        if (m == null || sim.Day < 2) return;
        float pad = 16f, iw = w - pad * 2f, x = x0 + pad;
        string t = $"{sim.Day}日目の価格の決め方";
        string body;
        int prev = sim.PreviousPrice;
        if (m.proposalPrice > 0)
            body = $"前日 {prev}円\n→ 店長の案 {m.proposalPrice}円\n→ 副店長の意見\n→ 決定 {(m.finalPrice > 0 ? m.finalPrice + "円" : "…")}";
        else
            body = $"前日 {prev}円\n→ 決定 {(m.finalPrice > 0 ? m.finalPrice + "円" : "…")}";
        float h = pad + H(t, titleSt, iw) + 6 + H(body, textSt, iw) + pad;
        Fill(new Rect(x0, y0, w, h), Panel);
        float y = y0 + pad;
        y = Line(x, y, iw, t, new GUIStyle(titleSt) { fontSize = 20 }) + 6;
        Line(x, y, iw, body, textSt);
    }

    // ---------- 下：ミーティングの記録（折り返して全文表示） ----------
    void DrawLog(float vw, float vh)
    {
        if (log.Count == 0) return;
        float x0 = margin, w = vw - margin * 2f;
        var r = new Rect(x0, vh - logHeight - margin, w, logHeight);
        Fill(r, Panel);
        GUI.Label(new Rect(r.x + 16, r.y + 8, 400, 30), "ミーティングの記録", new GUIStyle(titleSt) { fontSize = 20 });

        float top = r.y + 40, bottom = r.yMax - 8, iw = w - 32;
        // 新しいものから下に詰めて、入るだけ表示する
        float y = bottom;
        var shown = new List<(string text, float h)>();
        for (int i = log.Count - 1; i >= 0; i--)
        {
            float h = logSt.CalcHeight(new GUIContent(log[i]), iw);
            if (y - h < top) break;
            y -= h + 2;
            shown.Add((log[i], h));
        }
        shown.Reverse();
        y = top; // 上から詰めて表示
        foreach (var s in shown)
        {
            GUI.Label(new Rect(r.x + 16, y, iw, s.h), s.text, logSt);
            y += s.h + 2;
        }
    }

    void DrawBanner(float vw)
    {
        if (string.IsNullOrEmpty(sim.Banner)) return;
        var content = new GUIContent(sim.Banner);
        float w = bigSt.CalcSize(content).x + 60f;
        var r = new Rect(vw / 2 - w / 2, margin, w, 56);
        Fill(r, new Color(0.95f, 0.75f, 0.35f, 0.95f));
        var st = new GUIStyle(bigSt); st.normal.textColor = new Color(0.15f, 0.1f, 0.05f);
        GUI.Label(r, content, st);
    }

    // ---------- 道具 ----------
    static float H(string text, GUIStyle st, float width) => st.CalcHeight(new GUIContent(text), width);

    static float Line(float x, float y, float width, string text, GUIStyle st)
    {
        float h = H(text, st, width);
        GUI.Label(new Rect(x, y, width, h), text, st);
        return y + h;
    }

    bool ToGui(Vector3 world, out Vector2 p)
    {
        p = Vector2.zero;
        var cam = Camera.main;
        if (cam == null) return false;
        var s = cam.WorldToScreenPoint(world);
        if (s.z < 0) return false;
        p = new Vector2(s.x / scale, (Screen.height - s.y) / scale);
        return true;
    }

    void Pill(Vector2 center, string text, Color bg, float size)
    {
        var st = new GUIStyle(pillSt) { fontSize = Mathf.RoundToInt(pillSt.fontSize * size) };
        var c = new GUIContent(text);
        var sz = st.CalcSize(c);
        var r = new Rect(center.x - sz.x / 2f, center.y - sz.y / 2f, sz.x, sz.y);
        Fill(r, bg);
        GUI.Label(r, c, st);
    }

    static void Fill(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }
}
