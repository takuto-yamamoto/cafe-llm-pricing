using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// 人物1人分（客・店長・副店長で共通）。
// 移動、向き、アニメーション（歩く／立つ／座る）、頭上アイコン用の状態を持つ。
public class Customer : MonoBehaviour
{
    public enum Mood { None, Declined, Lost, Ordering }

    public static readonly List<Customer> All = new List<Customer>();

    public float speed = 3f;
    public float headHeight = 1.2f;

    Transform model;
    Vector3 modelBaseLocalPos;
    Animator animator;
    AnimationClip walkClip, idleClip, sitClip, currentClip;
    PlayableGraph graph;
    AnimationClipPlayable playable;
    bool moving;
    float bobPhase;

    Mood mood = Mood.None;
    float moodUntil;

    public Mood CurrentMood =>
        (mood != Mood.None && (moodUntil <= 0f || Time.time < moodUntil)) ? mood : Mood.None;

    public void Init(Transform model, Animator animator, AnimationClip walk, AnimationClip idle, AnimationClip sit)
    {
        this.model = model;
        modelBaseLocalPos = model != null ? model.localPosition : Vector3.zero;
        this.animator = animator;
        walkClip = walk; idleClip = idle; sitClip = sit;
        PlayClip(idleClip);
    }

    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }

    public void ShowMood(Mood m, float seconds)
    {
        mood = m;
        moodUntil = seconds > 0f ? Time.time + seconds : 0f;
    }

    public IEnumerator MoveTo(Vector3 target)
    {
        target.y = transform.position.y;
        moving = true;
        PlayClip(walkClip);
        while ((transform.position - target).sqrMagnitude > 0.0025f)
        {
            Face(target - transform.position);
            transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
            yield return null;
        }
        transform.position = target;
        moving = false;
        PlayClip(idleClip);
    }

    public void Face(Vector3 dir)
    {
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-6f) return;
        transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
    }

    public void Sit(Vector3 faceDir)
    {
        Face(faceDir);
        PlayClip(sitClip != null ? sitClip : idleClip);
    }

    public void StandIdle()
    {
        PlayClip(idleClip);
    }

    // 素材なし（箱の人）のときの色
    public void SetColor(Color c)
    {
        if (model == null) return;
        var r = model.GetComponent<Renderer>();
        if (r != null) r.material.color = c;
    }

    void PlayClip(AnimationClip clip)
    {
        if (animator == null || clip == null || clip == currentClip) return;
        if (graph.IsValid()) graph.Destroy();
        graph = PlayableGraph.Create("Person");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(graph, "Anim", animator);
        playable = AnimationClipPlayable.Create(graph, clip);
        output.SetSourcePlayable(playable);
        graph.Play();
        currentClip = clip;
    }

    void Update()
    {
        if (graph.IsValid() && currentClip != null && currentClip.length > 0f)
        {
            // ループ再生
            double t = playable.GetTime();
            if (t > currentClip.length) playable.SetTime(t % currentClip.length);
        }
        else if (model != null)
        {
            // アニメーションがないときは、歩くときに少し弾ませる
            if (moving)
            {
                bobPhase += Time.deltaTime * 12f;
                model.localPosition = modelBaseLocalPos + Vector3.up * Mathf.Abs(Mathf.Sin(bobPhase)) * 0.08f;
            }
            else
            {
                model.localPosition = modelBaseLocalPos;
            }
        }
    }
}
