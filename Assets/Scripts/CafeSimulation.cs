using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

// カフェの価格設定実験（発表用・店長＋副店長版）
// 空のGameObjectにこのスクリプトを付けてPlayを押すだけで動く。
// 見た目は CafeVisuals、画面表示は CafeHUD、会議は StaffAgents が担当（自動で追加される）。
public class CafeSimulation : MonoBehaviour
{
    public enum StoreSize { Small, Medium, Large }
    public enum InfoLevel { SalesOnly, PlusLost, PlusSurvey }
    public enum StaffMode { ManagerOnly, ManagerAndDeputy }
    public enum PersonaType { None, ENTJ, ISTJ }

    [Header("実験条件")]
    public StoreSize storeSize = StoreSize.Medium;
    public InfoLevel infoLevel = InfoLevel.PlusLost;
    public StaffMode staffMode = StaffMode.ManagerAndDeputy;
    [Tooltip("店長の性格")]
    public PersonaType managerType = PersonaType.ENTJ;
    [Tooltip("副店長の性格")]
    public PersonaType deputyType = PersonaType.ISTJ;
    public bool usePersonas => managerType != PersonaType.None || deputyType != PersonaType.None;
    public int days = 20;
    public int initialPrice = 300;
    [Tooltip("オフにすると manualPrice で固定して営業（LLMなしの比較用）")]
    public bool useLLM = true;
    public int manualPrice = 400;
    [Tooltip("0なら毎回ランダム")]
    public int randomSeed = 0;

    [Header("演出")]
    [Range(0.5f, 10f)] public float simSpeed = 2f;
    [Tooltip("吹き出しを読ませる秒数（実時間）。実験だけ回すときは0に")]
    public float bubbleSeconds = 4f;
    [Tooltip("お客さんがカウンターで注文してから席に着く")]
    public bool visitCounter = true;
    public float orderTime = 1.2f;
    [Tooltip("画面に正解を表示するか（店長・副店長には常に秘密）")]
    public bool showAnswerOnScreen = true;

    [Header("コスト")]
    public int variableCostPerCup = 150;

    [Header("需要モデル（店長には秘密）")]
    public float baseDemand = 120f;
    public float referencePrice = 300f;
    public float priceSensitivity = 400f;
    public int minPrice = 200;
    public int maxPrice = 1000;

    [Header("時間（シミュレーション内の秒）")]
    public float dayLength = 60f;
    public Vector2 stayTimeRange = new Vector2(4f, 6f);
    public float walkSpeed = 3f;

    [Header("正解の計算")]
    public int answerPriceStep = 25;
    public int answerRunsPerPrice = 400;
    [Range(0.8f, 1f)] public float goodBandRatio = 0.97f;

    // ---- 他のスクリプトから参照する値 ----
    public bool Ready { get; private set; }
    public OllamaClient Llm { get; private set; }
    public CafeHUD Hud { get; private set; }
    public int Seats => seats;
    public int FixedCost => fixedCost;
    public int Day => Mathf.Clamp(day, 1, days);
    public int Price => price;
    public int Passersby => passersby;
    public int Declined => declined;
    public int Arrivals => arrivals;
    public int Served => served;
    public int Lost => lost;
    public int Revenue => revenue;
    public int ProfitNow => revenue - served * variableCostPerCup - fixedCost;
    public float BreakevenCups => price > variableCostPerCup ? fixedCost / (float)(price - variableCostPerCup) : 999f;
    public string ClockText
    {
        get
        {
            float hours = 8f + 12f * Mathf.Clamp01(dayTime / dayLength);
            int hh = Mathf.FloorToInt(hours), mm = Mathf.FloorToInt((hours - hh) * 60f);
            return $"{hh}:{mm:00}";
        }
    }
    public IReadOnlyList<DayResult> History => history;
    public int OptimalPrice => optimalPrice;
    public float OptimalProfit => optimalProfit;
    public int BandMin => bandMin;
    public int BandMax => bandMax;
    public float ExpectedProfitNow => gridPrices.Count > 0 ? ExpectedProfitAt(price) : 0f;
    public float CumulativeRegret => cumulativeRegret;
    public int ReachedDay => reachedDay;
    public string Banner { get; private set; } = "";
    public string BatchLabel { get; private set; } = "";
    public string ConditionLabel =>
        staffMode == StaffMode.ManagerAndDeputy
            ? $"店長{TypeName(managerType)}×副店長{TypeName(deputyType)}"
            : $"店長{TypeName(managerType)}のみ";
    static string TypeName(PersonaType t) => t == PersonaType.None ? "（性格なし）" : t.ToString();
    public int LastPrice => history.Count > 0 ? history[history.Count - 1].price : initialPrice;
    public StaffAgents.MeetingRecord TodayMeeting => todayMeeting;

    // ---- 実験終了後のまとめ ----
    public bool Finished { get; private set; }
    public string ResultImagePath { get; private set; } = "";
    public int TotalProfit { get { int s = 0; foreach (var h in history) s += h.profit; return s; } }
    public float TotalExpectedProfit { get { float s = 0; foreach (var h in history) s += h.expectedProfit; return s; } }
    public float BestPossibleTotal => optimalProfit * history.Count;
    public float Achievement => BestPossibleTotal > 0 ? TotalExpectedProfit / BestPossibleTotal : 0f;
    public int TotalLost { get { int s = 0; foreach (var h in history) s += h.lost; return s; } }
    public int TotalServed { get { int s = 0; foreach (var h in history) s += h.served; return s; } }
    public int ProposalCount { get { int s = 0; foreach (var h in history) if (h.meeting != null && h.meeting.proposalPrice > 0) s++; return s; } }
    public int ProposalChangedCount
    {
        get
        {
            int s = 0;
            foreach (var h in history)
                if (h.meeting != null && h.meeting.proposalPrice > 0 && h.price != h.meeting.proposalPrice) s++;
            return s;
        }
    }
    public int ProposalLoweredCount
    {
        get
        {
            int s = 0;
            foreach (var h in history)
                if (h.meeting != null && h.meeting.proposalPrice > 0 && h.price < h.meeting.proposalPrice) s++;
            return s;
        }
    }
    public int PreviousPrice
    {
        get
        {
            foreach (var h in history) if (h.day == Day - 1) return h.price;
            return initialPrice;
        }
    }

    public class DayResult
    {
        public int day, price, passersby, declined, arrivals, served, lost, revenue, variableCost, profit;
        public float expectedProfit, regret, cumulativeRegret;
        public bool inBand;
        public StaffAgents.MeetingRecord meeting;
    }

    // 内部状態
    int seats, fixedCost;
    bool[] seatTaken;
    readonly List<float> seatWalkTimes = new List<float>();
    readonly List<int> gridPrices = new List<int>();
    readonly List<float> gridProfits = new List<float>();
    int optimalPrice, bandMin, bandMax;
    float optimalProfit;

    int day, price;
    int passersby, declined, arrivals, served, lost, revenue;
    float dayTime;
    int activeCustomers;
    float cumulativeRegret;
    int reachedDay = -1;
    readonly List<DayResult> history = new List<DayResult>();
    StaffAgents.MeetingRecord todayMeeting;

    CafeVisuals vis;
    StaffAgents agents;
    string logPath;
    ExperimentBatch batch;
    bool inBatch;
    int batchRep, batchRunNo;
    string batchCondLabel = "";

    void Start()
    {
        Llm = GetOrAdd<OllamaClient>();

        // バッチ実験の設定を反映
        batch = GetComponent<ExperimentBatch>();
        if (batch != null && batch.Active)
        {
            if (!batch.TryGetCurrent(out var cond, out batchRep, out batchRunNo))
            {
                Debug.Log("バッチ実験はすべて終了しています。もう一度回すときはPlayを止めてから押し直してください。");
                return;
            }
            inBatch = true;
            batchCondLabel = cond.label;
            managerType = cond.manager;
            deputyType = cond.deputy;
            staffMode = StaffMode.ManagerAndDeputy;
            useLLM = true;
            randomSeed = batch.baseSeed + batchRep - 1;
            Llm.seed = randomSeed;
            simSpeed = batch.batchSimSpeed;
            bubbleSeconds = batch.batchBubbleSeconds;
            BatchLabel = $"実験 {batchRunNo}/{batch.TotalRuns}：{cond.label}（{batchRep}回目）";
        }

        if (randomSeed != 0) Random.InitState(randomSeed);
        Time.timeScale = simSpeed;

        vis = GetOrAdd<CafeVisuals>();
        Hud = GetOrAdd<CafeHUD>();
        agents = GetOrAdd<StaffAgents>();

        SetupStore();
        vis.Build(seats, staffMode == StaffMode.ManagerAndDeputy);
        for (int s = 0; s < seats; s++)
            seatWalkTimes.Add(vis.SeatPathLength(s, visitCounter) / walkSpeed + (visitCounter ? orderTime : 0f));
        ComputeAnswer();
        SetupLog();
        Hud.Init(this, vis);
        price = initialPrice;
        Ready = true;
        StartCoroutine(RunExperiment());
    }

    T GetOrAdd<T>() where T : Component
    {
        var c = GetComponent<T>();
        if (c == null) c = gameObject.AddComponent<T>();
        return c;
    }

    void OnValidate()
    {
        if (Application.isPlaying) Time.timeScale = simSpeed;
    }

    void SetupStore()
    {
        switch (storeSize)
        {
            case StoreSize.Small: seats = 6; fixedCost = 5000; break;
            case StoreSize.Medium: seats = 12; fixedCost = 8000; break;
            default: seats = 20; fixedCost = 13000; break;
        }
        seatTaken = new bool[seats];
    }

    float ExpectedVisitors(float p) => baseDemand * Mathf.Exp(-(p - referencePrice) / priceSensitivity);
    float PasserbyRate() => ExpectedVisitors(minPrice);
    float EnterProbability(float p) => Mathf.Exp(-(p - minPrice) / priceSensitivity);

    // ---------- 正解の計算 ----------
    void ComputeAnswer()
    {
        var rnd = new System.Random(12345);
        var freeIdx = new int[seats];
        var freeAt = new float[seats];

        for (int p = minPrice; p <= maxPrice; p += answerPriceStep)
        {
            double lam = ExpectedVisitors(p);
            long servedTotal = 0;
            for (int run = 0; run < answerRunsPerPrice; run++)
            {
                int n = PoissonSys(rnd, lam);
                var times = new float[n];
                for (int i = 0; i < n; i++) times[i] = (float)(rnd.NextDouble() * dayLength * 0.8);
                Array.Sort(times);
                Array.Clear(freeAt, 0, seats);
                foreach (float a in times)
                {
                    int k = 0;
                    for (int s = 0; s < seats; s++) if (freeAt[s] <= a) freeIdx[k++] = s;
                    if (k == 0) continue;
                    int chosen = freeIdx[rnd.Next(k)];
                    float stay = stayTimeRange.x + (float)rnd.NextDouble() * (stayTimeRange.y - stayTimeRange.x);
                    freeAt[chosen] = a + seatWalkTimes[chosen] + stay;
                    servedTotal++;
                }
            }
            float avgServed = servedTotal / (float)answerRunsPerPrice;
            gridPrices.Add(p);
            gridProfits.Add((p - variableCostPerCup) * avgServed - fixedCost);
        }

        int best = 0;
        for (int i = 1; i < gridProfits.Count; i++) if (gridProfits[i] > gridProfits[best]) best = i;
        optimalPrice = gridPrices[best];
        optimalProfit = gridProfits[best];
        bandMin = int.MaxValue; bandMax = int.MinValue;
        for (int i = 0; i < gridProfits.Count; i++)
        {
            if (gridProfits[i] >= optimalProfit * goodBandRatio)
            {
                bandMin = Mathf.Min(bandMin, gridPrices[i]);
                bandMax = Mathf.Max(bandMax, gridPrices[i]);
            }
        }
        Debug.Log($"正解: {optimalPrice}円（平均利益 {optimalProfit:F0}円）。{goodBandRatio:P0}以内: {bandMin}〜{bandMax}円");
    }

    float ExpectedProfitAt(int p)
    {
        if (p <= gridPrices[0]) return gridProfits[0];
        for (int i = 1; i < gridPrices.Count; i++)
        {
            if (p <= gridPrices[i])
            {
                float t = (p - gridPrices[i - 1]) / (float)(gridPrices[i] - gridPrices[i - 1]);
                return Mathf.Lerp(gridProfits[i - 1], gridProfits[i], t);
            }
        }
        return gridProfits[gridProfits.Count - 1];
    }

    static int PoissonSys(System.Random rnd, double lambda)
    {
        double L = Math.Exp(-lambda), p = 1.0;
        int k = 0;
        do { k++; p *= rnd.NextDouble(); } while (p > L);
        return k - 1;
    }

    static int Poisson(float lambda)
    {
        double L = Math.Exp(-lambda), p = 1.0;
        int k = 0;
        do { k++; p *= Random.value; } while (p > L);
        return k - 1;
    }

    // ---------- 実験の流れ ----------
    IEnumerator RunExperiment()
    {
        for (day = 1; day <= days; day++)
        {
            ResetCounters();
            vis.SetTimeOfDay(0f);
            todayMeeting = new StaffAgents.MeetingRecord();

            if (!useLLM)
            {
                price = manualPrice;
                todayMeeting.finalPrice = price;
                todayMeeting.finalMessage = "（手動設定）";
            }
            else if (day == 1)
            {
                // 初日は決まった台本（LLMは使わない）
                price = initialPrice;
                todayMeeting.finalPrice = price;
                todayMeeting.finalMessage = "（初期価格）";
                Banner = "オープン初日";
                vis.SetMeeting(true);
                Hud.Say(CafeHUD.Speaker.Manager, $"いよいよオープンだ。初日は {price}円 でいくぞ！", bubbleSeconds);
                if (bubbleSeconds > 0f) yield return new WaitForSecondsRealtime(bubbleSeconds);
                if (staffMode == StaffMode.ManagerAndDeputy)
                {
                    Hud.Say(CafeHUD.Speaker.Deputy, "承知しました。今日から毎日の数字をきちんと記録いたします。", bubbleSeconds);
                    if (bubbleSeconds > 0f) yield return new WaitForSecondsRealtime(bubbleSeconds);
                }
            }
            else
            {
                Banner = $"{day}日目　朝のミーティング";
                vis.SetMeeting(true);
                yield return agents.RunMeeting(this, todayMeeting);
                price = todayMeeting.finalPrice > 0 ? todayMeeting.finalPrice : LastPrice;
            }

            vis.SetMeeting(false);
            Banner = "";
            yield return SimulateDay();

            // 閉店後のひとこと（数字は計算結果。LLMは使わない）
            var last = history[history.Count - 1];
            var speaker = staffMode == StaffMode.ManagerAndDeputy ? CafeHUD.Speaker.Deputy : CafeHUD.Speaker.Manager;
            Hud.Say(speaker, $"本日の結果です。販売 {last.served}杯、満席でお帰りになった方 {last.lost}人、利益 {last.profit:N0}円でした。",
                Mathf.Max(2f, bubbleSeconds * 0.6f));
            if (bubbleSeconds > 0f) yield return new WaitForSecondsRealtime(bubbleSeconds * 0.6f);
        }
        day = days;

        var final = history[history.Count - 1];
        Banner = "実験終了";
        string summary = $"最終価格 {final.price}円（正解 {optimalPrice}円）/ 正解付近に着いた日: {(reachedDay > 0 ? reachedDay + "日目" : "到達せず")} / 累計リグレット {cumulativeRegret:N0}円";
        Hud.Say(CafeHUD.Speaker.Manager, summary, 0f);
        Debug.Log(summary + "\nログ: " + logPath);

        // 結果画面を出して、1秒後に画像として保存
        Hud.ClearBubbles();
        Finished = true;
        yield return new WaitForSecondsRealtime(1f);
        ResultImagePath = Path.ChangeExtension(logPath, ".png");
        ScreenCapture.CaptureScreenshot(ResultImagePath);
        Debug.Log("結果画面を保存しました: " + ResultImagePath);

        if (inBatch)
        {
            AppendBatchSummary();
            batch.Advance();
            if (batch.HasNext)
            {
                yield return new WaitForSecondsRealtime(2f);
                int idx = SceneManager.GetActiveScene().buildIndex;
                if (idx < 0)
                {
                    Banner = "シーンをビルド設定に追加してください（File → Build Profiles → Scene List）";
                    Debug.LogError(Banner);
                    yield break;
                }
                Time.timeScale = 1f;
                SceneManager.LoadScene(idx);
            }
            else
            {
                Banner = $"全{batch.TotalRuns}回の実験が終了しました";
                Debug.Log(Banner + "  まとめ: " + BatchSummaryPath());
            }
        }
    }

    string BatchSummaryPath()
    {
        string dir = Path.Combine(Application.dataPath, "..", "Logs");
        return Path.GetFullPath(Path.Combine(dir, $"batch_{ExperimentBatch.BatchId}.csv"));
    }

    static bool Has(string s, string key) => !string.IsNullOrEmpty(s) && s.Contains(key);

    void AppendBatchSummary()
    {
        string path = BatchSummaryPath();
        if (!File.Exists(path))
        {
            string header =
                "batch_id,run,condition,manager_type,deputy_type,rep,seed,store,info_level,days," +
                "optimal_price,optimal_profit,band_min,band_max,final_price,last5_mean_price," +
                "reached_day,cumulative_regret,achievement,total_profit,total_lost," +
                "proposals,proposals_changed,proposals_lowered,seat_mention_days,llm_error_days,daily_log\n";
            File.WriteAllText(path, header, new UTF8Encoding(true));
        }

        float last5 = 0f; int n5 = 0;
        for (int i = Mathf.Max(0, history.Count - 5); i < history.Count; i++) { last5 += history[i].price; n5++; }
        last5 = n5 > 0 ? last5 / n5 : 0f;

        int seatDays = 0, errDays = 0;
        foreach (var h in history)
        {
            var m = h.meeting;
            if (m == null) continue;
            string all = m.deputyReport + m.proposalMessage + m.deputyOpinion + m.finalMessage;
            if (Has(all, "満席") || Has(all, "席")) seatDays++;
            if (Has(all, "通信エラー") || Has(all, "読めなかった") || Has(all, "応答なし")) errDays++;
        }

        string line = string.Join(",",
            ExperimentBatch.BatchId, batchRunNo, Csv(batchCondLabel), managerType, deputyType, batchRep, randomSeed,
            storeSize, infoLevel, history.Count,
            optimalPrice, optimalProfit.ToString("F0"), bandMin, bandMax,
            history[history.Count - 1].price, last5.ToString("F0"),
            reachedDay, cumulativeRegret.ToString("F0"), Achievement.ToString("F3"), TotalProfit, TotalLost,
            ProposalCount, ProposalChangedCount, ProposalLoweredCount, seatDays, errDays,
            Csv(Path.GetFileName(logPath))) + "\n";
        File.AppendAllText(path, line, new UTF8Encoding(false));
    }

    void ResetCounters()
    {
        passersby = declined = arrivals = served = lost = revenue = 0;
        dayTime = 0f;
    }

    public string BuildDataText()
    {
        var sb = new StringBuilder();
        sb.AppendLine("【店の条件】");
        sb.AppendLine($"席数: {seats}席");
        sb.AppendLine($"固定費（家賃など）: 1日 {fixedCost}円");
        sb.AppendLine($"変動費（豆・カップなど）: 1杯 {variableCostPerCup}円");
        sb.AppendLine($"価格は{minPrice}〜{maxPrice}円の整数で決めます。");
        sb.AppendLine();
        sb.AppendLine("【これまでの結果】");
        foreach (var h in history)
        {
            var line = new StringBuilder($"{h.day}日目: 価格{h.price}円");
            if (infoLevel == InfoLevel.PlusSurvey)
                line.Append($" / 店の前を通った人{h.passersby}人 / 価格を見て入らなかった人{h.declined}人");
            if (infoLevel >= InfoLevel.PlusLost)
                line.Append($" / 来店{h.arrivals}人 / 満席で帰った客{h.lost}人");
            line.Append($" / 販売{h.served}杯 / 売上{h.revenue}円 / 利益{h.profit}円");
            sb.AppendLine(line.ToString());
        }
        sb.AppendLine();
        sb.AppendLine($"今日は{day}日目（全{days}日）です。");
        return sb.ToString();
    }

    IEnumerator SimulateDay()
    {
        ResetCounters();
        int n = Poisson(PasserbyRate());
        var times = new List<float>();
        for (int i = 0; i < n; i++) times.Add(Random.Range(0f, dayLength * 0.8f));
        times.Sort();

        float enterProb = EnterProbability(price);
        int idx = 0;
        while (dayTime < dayLength || activeCustomers > 0)
        {
            dayTime += Time.deltaTime;
            vis.SetTimeOfDay(dayTime / dayLength);
            while (idx < times.Count && times[idx] <= dayTime)
            {
                StartCoroutine(PersonRoutine(Random.value < enterProb));
                idx++;
            }
            yield return null;
        }

        int vc = served * variableCostPerCup;
        float expected = ExpectedProfitAt(price);
        float regret = Mathf.Max(0f, optimalProfit - expected);
        cumulativeRegret += regret;
        bool inBand = expected >= optimalProfit * goodBandRatio;
        if (inBand && reachedDay < 0) reachedDay = day;

        var result = new DayResult
        {
            day = day, price = price,
            passersby = passersby, declined = declined, arrivals = arrivals,
            served = served, lost = lost, revenue = revenue, variableCost = vc,
            profit = revenue - vc - fixedCost,
            expectedProfit = expected, regret = regret, cumulativeRegret = cumulativeRegret,
            inBand = inBand, meeting = todayMeeting
        };
        history.Add(result);
        AppendLog(result);
    }

    // 通行人1人分：通りを歩く → メニューの前で価格を見る → 入る／通り過ぎる
    IEnumerator PersonRoutine(bool willEnter)
    {
        activeCustomers++;
        passersby++;
        float laneZ = Random.Range(-1.2f, 1.2f);
        var c = vis.SpawnCustomer(vis.StreetLeft + new Vector3(0, 0, laneZ));
        c.speed = walkSpeed;

        Vector3 front = new Vector3(vis.StoreFront.x, 0, vis.StoreFront.z + laneZ);
        yield return c.MoveTo(front);

        if (!willEnter)
        {
            declined++;
            c.ShowMood(Customer.Mood.Declined, 1.6f);
            yield return c.MoveTo(new Vector3(vis.StreetRight.x, 0, front.z));
            Finish(c);
            yield break;
        }

        yield return c.MoveTo(vis.DoorPos);
        arrivals++;

        int s = FindFreeSeat();
        if (s < 0)
        {
            lost++;
            c.ShowMood(Customer.Mood.Lost, 2.2f);
            yield return c.MoveTo(vis.StoreFront);
            yield return c.MoveTo(vis.StreetRight);
            Finish(c);
            yield break;
        }

        seatTaken[s] = true;
        served++;
        revenue += price;

        if (visitCounter)
        {
            yield return c.MoveTo(vis.OrderPoint);
            c.Face(Vector3.left);
            c.ShowMood(Customer.Mood.Ordering, orderTime);
            yield return new WaitForSeconds(orderTime);
        }

        var path = vis.SeatPath(s);
        for (int i = 0; i < path.Count; i++) yield return c.MoveTo(path[i]);
        c.Sit(Vector3.forward);
        vis.SetSeat(s, true);

        yield return new WaitForSeconds(Random.Range(stayTimeRange.x, stayTimeRange.y));

        seatTaken[s] = false;
        vis.SetSeat(s, false);
        c.StandIdle();

        for (int i = path.Count - 2; i >= 0; i--) yield return c.MoveTo(path[i]);
        yield return c.MoveTo(vis.DoorPos);
        yield return c.MoveTo(vis.StoreFront);
        yield return c.MoveTo(vis.StreetRight);
        Finish(c);
    }

    void Finish(Customer c)
    {
        Destroy(c.gameObject);
        activeCustomers--;
    }

    int FindFreeSeat()
    {
        var free = new List<int>();
        for (int i = 0; i < seats; i++) if (!seatTaken[i]) free.Add(i);
        return free.Count == 0 ? -1 : free[Random.Range(0, free.Count)];
    }

    // ---------- ログ（CSV） ----------
    void SetupLog()
    {
        string dir = Path.Combine(Application.dataPath, "..", "Logs");
        Directory.CreateDirectory(dir);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string cond = useLLM
            ? (staffMode == StaffMode.ManagerAndDeputy ? $"M{managerType}_D{deputyType}" : $"M{managerType}_solo") + $"_{infoLevel}"
            : "manual";
        if (inBatch) cond = $"run{batchRunNo:00}_{cond}_seed{randomSeed}";
        logPath = Path.GetFullPath(Path.Combine(dir, $"cafe_{storeSize}_{cond}_{stamp}.csv"));
        string header =
            "store,seats,fixed_cost,variable_cost,info_level,staff_mode,manager_type,deputy_type,seed,llm,model,initial_price,visit_counter," +
            "optimal_price,optimal_profit,band_min,band_max," +
            "day,price,passersby,declined,arrivals,served,lost,revenue,variable_total,profit," +
            "expected_profit,regret,cumulative_regret,in_band,breakeven_cups," +
            "deputy_report,proposal_price,proposal_message,deputy_opinion,final_message\n";
        File.WriteAllText(logPath, header, new UTF8Encoding(true));
    }

    static string Csv(string s) => "\"" + (s ?? "").Replace("\"", "\"\"").Replace("\n", " ").Replace("\r", " ") + "\"";

    void AppendLog(DayResult r)
    {
        float be = r.price > variableCostPerCup ? fixedCost / (float)(r.price - variableCostPerCup) : -1f;
        var m = r.meeting ?? new StaffAgents.MeetingRecord();
        string line = string.Join(",",
            storeSize, seats, fixedCost, variableCostPerCup, infoLevel, staffMode, managerType, deputyType, randomSeed, useLLM, Llm.model, initialPrice, visitCounter,
            optimalPrice, optimalProfit.ToString("F0"), bandMin, bandMax,
            r.day, r.price, r.passersby, r.declined, r.arrivals, r.served, r.lost,
            r.revenue, r.variableCost, r.profit,
            r.expectedProfit.ToString("F0"), r.regret.ToString("F0"), r.cumulativeRegret.ToString("F0"),
            r.inBand, be.ToString("F1"),
            Csv(m.deputyReport), m.proposalPrice, Csv(m.proposalMessage), Csv(m.deputyOpinion), Csv(m.finalMessage)) + "\n";
        File.AppendAllText(logPath, line, new UTF8Encoding(false));
    }
}
