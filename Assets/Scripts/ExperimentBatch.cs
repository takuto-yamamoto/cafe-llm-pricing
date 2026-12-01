using System;
using System.Collections.Generic;
using UnityEngine;

// 複数の条件を自動で順番に回すための設定。
// CafeSimulation と同じGameObjectに付けると、Playを1回押すだけで
// 「条件A 1回目 → 条件B 1回目 → 条件A 2回目 …」と交互に全部回し、
// Logs/batch_日時.csv に1回1行のまとめを書き出す。
public class ExperimentBatch : MonoBehaviour
{
    [Serializable]
    public class Condition
    {
        public string label = "店長ENTJ×副店長ISTJ";
        public CafeSimulation.PersonaType manager = CafeSimulation.PersonaType.ENTJ;
        public CafeSimulation.PersonaType deputy = CafeSimulation.PersonaType.ISTJ;
    }

    [Tooltip("オフにすると、ふつうの1回だけの実行になる")]
    public bool runBatch = true;

    public List<Condition> conditions = new List<Condition>
    {
        new Condition { label = "店長ENTJ×副店長ISTJ", manager = CafeSimulation.PersonaType.ENTJ, deputy = CafeSimulation.PersonaType.ISTJ },
        new Condition { label = "店長ISTJ×副店長ENTJ", manager = CafeSimulation.PersonaType.ISTJ, deputy = CafeSimulation.PersonaType.ENTJ },
    };

    [Tooltip("各条件を何回ずつ回すか")]
    public int repetitions = 5;
    [Tooltip("n回目の乱数シード = baseSeed + n - 1（2条件で同じ値を使う）")]
    public int baseSeed = 1;
    [Tooltip("途中から再開するときに、何番目の実行から始めるか（1から）")]
    public int startFromRun = 1;

    [Header("バッチ中の速さ（演出を省いて速く回す）")]
    [Range(1f, 10f)] public float batchSimSpeed = 8f;
    public float batchBubbleSeconds = 0f;

    // シーンを読み込み直しても残る値
    public static int RunIndex = -1;
    public static string BatchId;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        RunIndex = -1;
        BatchId = null;
    }

    public bool Active => runBatch && conditions != null && conditions.Count > 0 && repetitions > 0;
    public int TotalRuns => conditions.Count * repetitions;

    public bool TryGetCurrent(out Condition cond, out int rep, out int runNumber)
    {
        if (RunIndex < 0)
        {
            RunIndex = Mathf.Max(0, startFromRun - 1);
            BatchId = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }
        cond = null; rep = 0; runNumber = 0;
        if (RunIndex >= TotalRuns) return false;
        cond = conditions[RunIndex % conditions.Count];
        rep = RunIndex / conditions.Count + 1;
        runNumber = RunIndex + 1;
        return true;
    }

    public void Advance() { RunIndex++; }
    public bool HasNext => RunIndex < TotalRuns;
}
