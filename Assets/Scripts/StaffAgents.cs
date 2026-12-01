using System;
using System.Collections;
using UnityEngine;

// 店長（ENTJ）と副店長（ISTJ）の朝のミーティング。
// 流れ：副店長の報告 → 店長の案 → 副店長の意見（1回）→ 店長の決定
public class StaffAgents : MonoBehaviour
{
    public class MeetingRecord
    {
        public string deputyReport = "";
        public int proposalPrice = -1;
        public string proposalMessage = "";
        public string deputyOpinion = "";
        public int finalPrice = -1;
        public string finalMessage = "";
    }

    [Serializable] class Decision { public int price; public string message; }

    const string DecisionSchema =
        "{\"type\":\"object\",\"properties\":{" +
        "\"price\":{\"type\":\"integer\"}," +
        "\"message\":{\"type\":\"string\"}}," +
        "\"required\":[\"price\",\"message\"]}";

    // 性格（考え方）は役職と関係なく同じ文章を使う。話し方は役職で決める。
    static string Persona(CafeSimulation.PersonaType t)
    {
        switch (t)
        {
            case CafeSimulation.PersonaType.ENTJ:
                return "あなたの性格はMBTIでいうENTJ（指揮官型）です。目標達成への意識が強く、決断が速く、大胆な戦略を好みます。" +
                       "効率と成果を重視し、はっきりと意見を述べます。";
            case CafeSimulation.PersonaType.ISTJ:
                return "あなたの性格はMBTIでいうISTJ（管理者型）です。慎重で几帳面、事実とデータを重視します。" +
                       "記録を丁寧に確認し、根拠のない判断やリスクには遠慮なく指摘します。";
            default:
                return "";
        }
    }

    const string Goal =
        "店の目標は、実験期間全体の利益の合計をできるだけ大きくすることです。";

    string ManagerSystem(CafeSimulation sim, string task)
    {
        return "あなたはカフェの店長です。毎朝、その日のコーヒー1杯の販売価格を決めます。" +
               Persona(sim.managerType) + "話し方は、店長として部下に話す口調です。" + Goal + task +
               "回答は指定されたJSONのみ。messageはあなたが口に出して話す言葉で、日本語2文以内にしてください。";
    }

    string DeputySystem(CafeSimulation sim, string task)
    {
        return "あなたはカフェの副店長です。価格を最終的に決めるのは店長です。" +
               Persona(sim.deputyType) + "話し方は、店長に対する丁寧な敬語です。" + Goal + task +
               "あなたが口に出して話す言葉だけを、日本語で出力してください。前置きや記号は不要です。";
    }

    public IEnumerator RunMeeting(CafeSimulation sim, MeetingRecord rec)
    {
        var hud = sim.Hud;
        string data = sim.BuildDataText();
        int fallbackPrice = sim.LastPrice;

        if (sim.staffMode == CafeSimulation.StaffMode.ManagerOnly)
        {
            hud.Say(CafeHUD.Speaker.Manager, "……（考え中）", 0f, false);
            yield return AskDecision(sim,
                ManagerSystem(sim, "これまでのデータから、価格と客数・利益の関係を推測して判断してください。"),
                data + "\n今日の価格を決めてください。",
                fallbackPrice, (p, m) => { rec.finalPrice = p; rec.finalMessage = m; });
            hud.Say(CafeHUD.Speaker.Manager, $"{rec.finalMessage}\n→ 今日は {rec.finalPrice}円 でいく！", sim.bubbleSeconds);
            yield return Wait(sim);
            yield break;
        }

        // 1. 副店長の報告
        hud.Say(CafeHUD.Speaker.Deputy, "……（資料を確認中）", 0f, false);
        yield return AskText(sim,
            DeputySystem(sim, "朝のミーティングで、前日までのデータを整理して店長に報告します。3文以内で話してください。"),
            data + "\n店長への朝の報告をしてください。",
            220, t => rec.deputyReport = t);
        hud.Say(CafeHUD.Speaker.Deputy, rec.deputyReport, sim.bubbleSeconds);
        yield return Wait(sim);

        // 2. 店長の案
        hud.Say(CafeHUD.Speaker.Manager, "……（考え中）", 0f, false);
        yield return AskDecision(sim,
            ManagerSystem(sim, "副店長の報告を聞いて、今日の価格の案を出します。"),
            data + $"\n【副店長の報告】\n{rec.deputyReport}\n\n今日の価格の案を出してください。",
            fallbackPrice, (p, m) => { rec.proposalPrice = p; rec.proposalMessage = m; });
        hud.Say(CafeHUD.Speaker.Manager, $"{rec.proposalMessage}\n（案：{rec.proposalPrice}円）", sim.bubbleSeconds);
        yield return Wait(sim);

        // 3. 副店長の意見（1回）
        hud.Say(CafeHUD.Speaker.Deputy, "……（検討中）", 0f, false);
        yield return AskText(sim,
            DeputySystem(sim, "店長の価格案に対して、意見を1回だけ述べます。賛成でも反対でもかまいません。根拠を示して2文以内で話してください。"),
            data + $"\n【あなたの報告】\n{rec.deputyReport}\n\n【店長の案】{rec.proposalPrice}円「{rec.proposalMessage}」\n\nこの案への意見を述べてください。",
            180, t => rec.deputyOpinion = t);
        hud.Say(CafeHUD.Speaker.Deputy, rec.deputyOpinion, sim.bubbleSeconds);
        yield return Wait(sim);

        // 4. 店長の決定
        hud.Say(CafeHUD.Speaker.Manager, "……（決断中）", 0f, false);
        yield return AskDecision(sim,
            ManagerSystem(sim, "副店長の意見も踏まえて、今日の価格を最終決定します。案を変えても変えなくてもかまいません。"),
            data + $"\n【副店長の報告】\n{rec.deputyReport}\n\n【あなたの案】{rec.proposalPrice}円「{rec.proposalMessage}」\n" +
                   $"【副店長の意見】\n{rec.deputyOpinion}\n\n今日の価格を最終決定してください。",
            rec.proposalPrice > 0 ? rec.proposalPrice : fallbackPrice,
            (p, m) => { rec.finalPrice = p; rec.finalMessage = m; });
        hud.Say(CafeHUD.Speaker.Manager, $"{rec.finalMessage}\n→ 今日は {rec.finalPrice}円 に決定！", sim.bubbleSeconds);
        yield return Wait(sim);
    }

    IEnumerator Wait(CafeSimulation sim)
    {
        if (sim.bubbleSeconds > 0f) yield return new WaitForSecondsRealtime(sim.bubbleSeconds);
    }

    IEnumerator AskText(CafeSimulation sim, string system, string user, int maxTokens, Action<string> onDone)
    {
        bool got = false;
        yield return sim.Llm.Chat(system, user, null, maxTokens,
            t => { onDone(Clean(t)); got = true; },
            e => { Debug.LogWarning("LLMエラー: " + e); onDone("（通信エラーのため発言なし）"); got = true; });
        if (!got) onDone("（応答なし）");
    }

    IEnumerator AskDecision(CafeSimulation sim, string system, string user, int fallbackPrice, Action<int, string> onDone)
    {
        bool got = false;
        yield return sim.Llm.Chat(system, user, DecisionSchema, 300,
            content =>
            {
                try
                {
                    var d = JsonUtility.FromJson<Decision>(content);
                    onDone(Mathf.Clamp(d.price, sim.minPrice, sim.maxPrice), Clean(d.message));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("JSONの読み取りに失敗: " + e.Message + "\n" + content);
                    onDone(fallbackPrice, "（回答を読めなかったため前日と同じ価格）");
                }
                got = true;
            },
            err =>
            {
                Debug.LogWarning("LLMエラー: " + err);
                onDone(fallbackPrice, "（通信エラーのため前日と同じ価格）");
                got = true;
            });
        if (!got) onDone(fallbackPrice, "（応答なし）");
    }

    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("**", "").Replace("#", "").Trim();
    }
}
