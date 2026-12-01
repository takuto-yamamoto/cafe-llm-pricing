using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// カフェの見た目（店内・通り・人物・ライト・カメラ）を担当。
// Inspectorの枠に3D素材をドラッグすると差し替わり、空のままなら箱で代用する。
public class CafeVisuals : MonoBehaviour
{
    [Header("家具（Kenney Furniture Kit などをドラッグ）")]
    public GameObject tablePrefab;
    public GameObject chairPrefab;
    public GameObject coffeeMachinePrefab;
    public GameObject plantPrefab;
    [Tooltip("奥の壁ぎわに並べる飾り（本棚、ランプなど）")]
    public GameObject[] decorPrefabs;

    [Header("家具の大きさ・向きの調整")]
    public float tableHeight = 0.75f;
    public float chairHeight = 0.9f;
    public float plantHeight = 1.2f;
    public float coffeeMachineHeight = 0.45f;
    [Tooltip("カウンターの高さ。キャラクターが隠れるときは低くする")]
    public float counterHeight = 0.75f;
    public float decorHeight = 1.4f;
    [Tooltip("椅子がテーブルを向いていないときに 90 / 180 / 270 などを入れる")]
    public float chairYawOffset = 0f;
    public float tableYawOffset = 0f;
    public float coffeeMachineYawOffset = 0f;

    [Header("人物（Kenney Mini Characters などをドラッグ）")]
    public GameObject[] customerPrefabs;
    public GameObject managerPrefab;
    public GameObject deputyPrefab;
    public float personHeight = 1.1f;
    [Tooltip("人物が後ろ向きに歩くときは 180 を入れる")]
    public float characterYawOffset = 0f;
    [Tooltip("人物のFBXの中にあるアニメーション（空でも動く）")]
    public AnimationClip walkClip;
    public AnimationClip idleClip;
    public AnimationClip sitClip;

    [Header("演出")]
    public string cafeName = "Café LLM";
    [Tooltip("朝のミーティング中、カメラが店長と副店長に寄る")]
    public bool meetingCloseUp = true;
    [Tooltip("営業中、カメラがゆっくり左右に揺れる")]
    public bool slowSwing = false;
    public float swingSpeed = 6f;

    [Header("カメラ（Play中に数値を動かすと、その場で反映される）")]
    [Tooltip("見下ろす角度。大きいほど真上から")]
    [Range(20f, 85f)] public float cameraPitch = 50f;
    [Tooltip("店の横幅が画面の何割を占めるか。大きいほど寄る")]
    [Range(0.3f, 1f)] public float storeScreenWidth = 0.5f;
    [Tooltip("カメラの注目点を左右にずらす")]
    public float cameraOffsetX = 0f;
    [Tooltip("カメラの注目点を手前（マイナス）／奥（プラス）にずらす")]
    public float cameraOffsetZ = -3f;
    [Tooltip("ミーティング中のカメラ")]
    public float meetingDistance = 6.5f;
    [Range(0f, 70f)] public float meetingPitch = 32f;
    [Range(-120f, 0f)] public float meetingYaw = -60f;

    // ---- シミュレーションに渡す位置 ----
    public Vector3 DoorPos { get; private set; }
    public Vector3 OrderPoint { get; private set; }
    public Vector3 StoreFront { get; private set; }
    public Vector3 StreetLeft { get; private set; }
    public Vector3 StreetRight { get; private set; }
    public Vector3 SignPos { get; private set; }
    public Vector3 MenuPos { get; private set; }
    public Customer Manager { get; private set; }
    public Customer Deputy { get; private set; }

    readonly List<List<Vector3>> seatPaths = new List<List<Vector3>>(); // 入口側から席まで
    readonly List<GameObject> cups = new List<GameObject>();
    readonly List<Renderer> fallbackTables = new List<Renderer>();
    readonly List<Light> roomLights = new List<Light>();

    Transform root;
    Light sun;
    Camera cam;
    float storeW, storeD;
    Vector3 staffCenter;
    bool meeting;
    float swingAngle;

    static readonly Color WoodFloor = new Color(0.72f, 0.55f, 0.38f);
    static readonly Color TileFloor = new Color(0.86f, 0.84f, 0.80f);
    static readonly Color Wall = new Color(0.95f, 0.91f, 0.84f);
    static readonly Color WallTrim = new Color(0.36f, 0.25f, 0.18f);
    static readonly Color CounterWood = new Color(0.35f, 0.22f, 0.14f);
    static readonly Color CounterTop = new Color(0.93f, 0.93f, 0.92f);
    static readonly Color Sidewalk = new Color(0.78f, 0.77f, 0.74f);
    static readonly Color Road = new Color(0.32f, 0.33f, 0.35f);
    static readonly Color SignGreen = new Color(0.12f, 0.33f, 0.25f);

    public float SeatPathLength(int s, bool viaCounter)
    {
        var path = new List<Vector3> { DoorPos };
        if (viaCounter) path.Add(OrderPoint);
        path.AddRange(seatPaths[s]);
        float d = 0f;
        for (int i = 1; i < path.Count; i++) d += Vector3.Distance(path[i - 1], path[i]);
        return d;
    }

    public IReadOnlyList<Vector3> SeatPath(int s) => seatPaths[s];

    // ---------- 店の組み立て ----------
    public void Build(int seats, bool withDeputy)
    {
        const int cols = 4;
        const float sp = 2.5f, counterZone = 4f, margin = 1f, wallH = 1.2f, t = 0.2f;
        int rows = Mathf.CeilToInt(seats / (float)cols);
        float W = counterZone + 2f * margin + cols * sp;
        float D = rows * sp + 4f;
        float xL = -W / 2f;

        root = new GameObject("Cafe").transform;

        // 床
        Box("Floor", new Vector3(0, -0.05f, 0), new Vector3(W, 0.1f, D), WoodFloor);
        Box("CounterFloor", new Vector3(xL + counterZone / 2f, -0.04f, 0), new Vector3(counterZone, 0.1f, D), TileFloor);

        // 壁（低めにして中が見えるようにする）
        float doorX = xL + counterZone + margin + 0.5f;
        float doorW = 2f;
        Box("WallBack", new Vector3(0, wallH / 2, D / 2), new Vector3(W, wallH, t), Wall);
        Box("WallLeft", new Vector3(xL, wallH / 2, 0), new Vector3(t, wallH, D), Wall);
        Box("WallRight", new Vector3(W / 2, wallH / 2, 0), new Vector3(t, wallH, D), Wall);
        float segL = (doorX - doorW / 2) - xL;
        float segR = W / 2 - (doorX + doorW / 2);
        Box("WallFrontL", new Vector3(xL + segL / 2, wallH / 2, -D / 2), new Vector3(segL, wallH, t), Wall);
        Box("WallFrontR", new Vector3(W / 2 - segR / 2, wallH / 2, -D / 2), new Vector3(segR, wallH, t), Wall);
        // 壁の上の縁取り
        Box("TrimBack", new Vector3(0, wallH + 0.04f, D / 2), new Vector3(W + 0.1f, 0.08f, t + 0.06f), WallTrim);
        Box("TrimLeft", new Vector3(xL, wallH + 0.04f, 0), new Vector3(t + 0.06f, 0.08f, D), WallTrim);
        Box("TrimRight", new Vector3(W / 2, wallH + 0.04f, 0), new Vector3(t + 0.06f, 0.08f, D), WallTrim);
        Box("TrimFrontL", new Vector3(xL + segL / 2, wallH + 0.04f, -D / 2), new Vector3(segL, 0.08f, t + 0.06f), WallTrim);
        Box("TrimFrontR", new Vector3(W / 2 - segR / 2, wallH + 0.04f, -D / 2), new Vector3(segR, 0.08f, t + 0.06f), WallTrim);

        // 外：歩道と車道
        float streetZ = -D / 2f - 3f;
        Box("Sidewalk", new Vector3(0, -0.06f, streetZ + 0.5f), new Vector3(W + 12f, 0.1f, 5f), Sidewalk);
        Box("Road", new Vector3(0, -0.08f, streetZ - 5f), new Vector3(W + 12f, 0.1f, 6f), Road);
        for (int i = -4; i <= 4; i++)
            Box("RoadLine", new Vector3(i * 3f, -0.02f, streetZ - 5f), new Vector3(1.4f, 0.02f, 0.15f), Color.white);

        // 看板とメニュー
        SignPos = new Vector3(doorX, 1.75f, -D / 2 - 0.2f);
        Box("Sign", new Vector3(doorX, 1.55f, -D / 2 - 0.12f), new Vector3(2.6f, 0.5f, 0.08f), SignGreen);
        MenuPos = new Vector3(doorX - 1.9f, 1.25f, -D / 2 - 1.0f);
        Box("MenuBoard", new Vector3(doorX - 1.9f, 0.55f, -D / 2 - 1.0f), new Vector3(0.7f, 1.1f, 0.08f), new Color(0.15f, 0.15f, 0.15f));

        // カウンター
        float counterX = xL + 2.6f;
        float counterLen = D - 3f;
        float counterZc = 0.5f;
        float ch = counterHeight;
        Box("Counter", new Vector3(counterX, ch / 2f, counterZc), new Vector3(0.8f, ch, counterLen), CounterWood);
        Box("CounterTop", new Vector3(counterX, ch + 0.03f, counterZc), new Vector3(0.95f, 0.06f, counterLen + 0.1f), CounterTop);
        Place(coffeeMachinePrefab, new Vector3(counterX, ch + 0.06f, counterZc + counterLen / 2f - 0.7f), 90f + coffeeMachineYawOffset, coffeeMachineHeight,
            () => Box("CoffeeMachine", new Vector3(counterX, ch + 0.3f, counterZc + counterLen / 2f - 0.7f), new Vector3(0.5f, 0.45f, 0.45f), new Color(0.2f, 0.2f, 0.22f)));
        // カウンターの後ろの棚（低め）
        Box("BackShelf", new Vector3(xL + 0.35f, 0.6f, counterZc), new Vector3(0.5f, 1.2f, counterLen - 0.5f), new Color(0.45f, 0.3f, 0.2f));

        OrderPoint = new Vector3(counterX + 0.9f, 0, -D / 2f + 2.6f);

        // 席
        float aisleFrontZ = -D / 2f + 1.8f;
        for (int i = 0; i < seats; i++)
        {
            int r = i / cols, c = i % cols;
            float x = xL + counterZone + margin + sp / 2f + c * sp;
            float z = D / 2f - 1.5f - r * sp;
            var tablePos = new Vector3(x, 0, z);
            var table = Place(tablePrefab, tablePos, tableYawOffset, tableHeight,
                () => Box("Table" + (i + 1), new Vector3(x, 0.375f, z), new Vector3(1f, 0.75f, 1f), new Color(0.55f, 0.38f, 0.25f)));
            if (tablePrefab == null) fallbackTables.Add(table.GetComponent<Renderer>());

            var chairPos = new Vector3(x, 0, z - 0.9f);
            Place(chairPrefab, chairPos, chairYawOffset, chairHeight,
                () => Box("Chair" + (i + 1), new Vector3(x, 0.225f, z - 0.9f), new Vector3(0.5f, 0.45f, 0.5f), new Color(0.3f, 0.2f, 0.14f)));

            float top = TopY(table);
            var cup = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cup.name = "Cup";
            Destroy(cup.GetComponent<Collider>());
            cup.transform.SetParent(root);
            cup.transform.localScale = new Vector3(0.14f, 0.06f, 0.14f);
            cup.transform.position = new Vector3(x, top + 0.06f, z - 0.25f);
            cup.GetComponent<Renderer>().material.color = Color.white;
            cup.SetActive(false);
            cups.Add(cup);

            float aisleX = x + sp / 2f;
            seatPaths.Add(new List<Vector3>
            {
                new Vector3(aisleX, 0, aisleFrontZ),
                new Vector3(aisleX, 0, chairPos.z),
                chairPos
            });
        }

        // 植物
        var plantSpots = new List<Vector3>
        {
            new Vector3(W / 2 - 0.6f, 0, D / 2 - 0.6f),
            new Vector3(W / 2 - 0.6f, 0, -D / 2 + 0.6f),
            new Vector3(doorX + 1.6f, 0, -D / 2 - 0.6f),
            new Vector3(doorX - 1.2f, 0, -D / 2 + 0.6f),
        };
        foreach (var p in plantSpots)
        {
            var pp = p;
            Place(plantPrefab, pp, Random.Range(0f, 360f), plantHeight, () => Plant(pp));
        }

        // 奥の壁の飾り
        if (decorPrefabs != null && decorPrefabs.Length > 0)
        {
            float x0 = xL + counterZone + margin, x1 = W / 2 - margin;
            int n = decorPrefabs.Length;
            for (int i = 0; i < n; i++)
            {
                if (decorPrefabs[i] == null) continue;
                float x = Mathf.Lerp(x0, x1, (i + 0.5f) / n);
                Place(decorPrefabs[i], new Vector3(x, 0, D / 2 - 0.35f), 180f, decorHeight, null);
            }
        }

        // 店内の暖色ライト
        for (int r = 0; r < rows; r++)
            roomLights.Add(PointLight(new Vector3(xL + counterZone + margin + cols * sp / 2f, 2.6f, D / 2f - 1.5f - r * sp)));
        roomLights.Add(PointLight(new Vector3(counterX - 0.5f, 2.4f, counterZc)));

        // 通りの位置
        DoorPos = new Vector3(doorX, 0, -D / 2f);
        StoreFront = new Vector3(doorX, 0, streetZ);
        StreetLeft = new Vector3(-W / 2f - 6f, 0, streetZ);
        StreetRight = new Vector3(W / 2f + 6f, 0, streetZ);

        // スタッフ（カウンターの内側でお客さん側を向く）
        Manager = SpawnPerson(managerPrefab, new Vector3(xL + 1.4f, 0, counterZc - 0.9f), new Color(0.15f, 0.2f, 0.4f));
        Manager.Face(Vector3.right);
        if (withDeputy)
        {
            Deputy = SpawnPerson(deputyPrefab, new Vector3(xL + 1.4f, 0, counterZc + 0.9f), new Color(0.2f, 0.45f, 0.3f));
            Deputy.Face(Vector3.right);
        }

        // ライトとカメラ
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { sun = l; break; }

        cam = Camera.main;
        storeW = W; storeD = D;
        staffCenter = new Vector3(xL + 1.4f, 1.0f, counterZc);
        if (cam != null)
        {
            OverviewPose(out var p, out var r);
            cam.transform.position = p;
            cam.transform.rotation = r;
        }
    }

    void OverviewPose(out Vector3 pos, out Quaternion rot)
    {
        float halfTanH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect;
        float dist = (storeW + 3f) * 0.5f / (halfTanH * storeScreenWidth);
        float yaw = slowSwing ? Mathf.Sin(swingAngle * Mathf.Deg2Rad) * 20f : 0f;
        var target = new Vector3(cameraOffsetX, 0f, cameraOffsetZ);
        rot = Quaternion.Euler(cameraPitch, yaw, 0f);
        pos = target - rot * Vector3.forward * dist;
    }

    void MeetingPose(out Vector3 pos, out Quaternion rot)
    {
        rot = Quaternion.Euler(meetingPitch, meetingYaw, 0f);
        pos = staffCenter - rot * Vector3.forward * meetingDistance;
    }

    // ---------- 人物 ----------
    public Customer SpawnCustomer(Vector3 pos)
    {
        GameObject prefab = null;
        if (customerPrefabs != null && customerPrefabs.Length > 0)
        {
            for (int tries = 0; tries < 5 && prefab == null; tries++)
                prefab = customerPrefabs[Random.Range(0, customerPrefabs.Length)];
        }
        var c = SpawnPerson(prefab, pos, new Color(0.3f, 0.5f, 0.95f));
        return c;
    }

    Customer SpawnPerson(GameObject prefab, Vector3 pos, Color fallbackColor)
    {
        var go = new GameObject("Person");
        go.transform.position = pos;
        var c = go.AddComponent<Customer>();

        if (prefab != null)
        {
            var m = Instantiate(prefab, go.transform);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.Euler(0, characterYawOffset, 0);
            foreach (var col in m.GetComponentsInChildren<Collider>()) Destroy(col);
            FitToHeight(m, personHeight, pos);
            var anim = m.GetComponentInChildren<Animator>();
            if (anim != null) anim.applyRootMotion = false;
            c.headHeight = personHeight;
            c.Init(m.transform, anim, walkClip, idleClip, sitClip);
        }
        else
        {
            var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(cap.GetComponent<Collider>());
            cap.transform.SetParent(go.transform);
            cap.transform.localScale = Vector3.one * 0.6f;
            cap.transform.localPosition = new Vector3(0, 0.6f, 0);
            cap.GetComponent<Renderer>().material.color = fallbackColor;
            c.headHeight = 1.2f;
            c.Init(cap.transform, null, null, null, null);
        }
        return c;
    }

    public void SetSeat(int s, bool occupied)
    {
        cups[s].SetActive(occupied);
        if (s < fallbackTables.Count && fallbackTables[s] != null)
            fallbackTables[s].material.color = occupied ? new Color(0.85f, 0.55f, 0.25f) : new Color(0.55f, 0.38f, 0.25f);
    }

    // ---------- 時間帯の光とカメラ ----------
    public void SetTimeOfDay(float t01)
    {
        t01 = Mathf.Clamp01(t01);
        if (sun != null)
        {
            float elev = Mathf.Lerp(18f, 62f, Mathf.Sin(t01 * Mathf.PI));
            float yaw = Mathf.Lerp(-70f, 70f, t01);
            sun.transform.rotation = Quaternion.Euler(elev, yaw, 0f);
            var morning = new Color(1f, 0.86f, 0.70f);
            var noon = new Color(1f, 0.97f, 0.93f);
            var evening = new Color(1f, 0.62f, 0.38f);
            sun.color = t01 < 0.5f ? Color.Lerp(morning, noon, t01 * 2f) : Color.Lerp(noon, evening, (t01 - 0.5f) * 2f);
            sun.intensity = Mathf.Lerp(0.9f, 1.3f, Mathf.Sin(t01 * Mathf.PI));
        }
        foreach (var l in roomLights) l.intensity = Mathf.Lerp(1.2f, 3.0f, Mathf.Clamp01((t01 - 0.5f) * 2f));
    }

    public void SetMeeting(bool on) { meeting = on; }

    void LateUpdate()
    {
        if (cam == null) return;
        if (slowSwing) swingAngle += swingSpeed * Time.unscaledDeltaTime;
        Vector3 tp; Quaternion tr;
        if (meeting && meetingCloseUp) MeetingPose(out tp, out tr);
        else OverviewPose(out tp, out tr);

        float k = 1f - Mathf.Exp(-2.5f * Time.unscaledDeltaTime);
        cam.transform.position = Vector3.Lerp(cam.transform.position, tp, k);
        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, tr, k);
    }

    // ---------- 部品 ----------
    GameObject Box(string name, Vector3 pos, Vector3 scale, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(root);
        go.transform.position = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().material.color = color;
        return go;
    }

    GameObject Plant(Vector3 p)
    {
        var g = new GameObject("Plant");
        g.transform.SetParent(root);
        var pot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pot.transform.SetParent(g.transform);
        pot.transform.position = p + new Vector3(0, 0.2f, 0);
        pot.transform.localScale = new Vector3(0.45f, 0.2f, 0.45f);
        pot.GetComponent<Renderer>().material.color = new Color(0.75f, 0.45f, 0.3f);
        var leaves = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        leaves.transform.SetParent(g.transform);
        leaves.transform.position = p + new Vector3(0, 0.8f, 0);
        leaves.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
        leaves.GetComponent<Renderer>().material.color = new Color(0.25f, 0.55f, 0.3f);
        return g;
    }

    Light PointLight(Vector3 pos)
    {
        var go = new GameObject("RoomLight");
        go.transform.SetParent(root);
        go.transform.position = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.82f, 0.6f);
        l.range = 8f;
        l.intensity = 1.2f;
        return l;
    }

    GameObject Place(GameObject prefab, Vector3 pos, float yaw, float height, Func<GameObject> fallback)
    {
        if (prefab != null)
        {
            var go = Instantiate(prefab, root);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            FitToHeight(go, height, pos);
            return go;
        }
        return fallback != null ? fallback() : null;
    }

    // 素材の大きさを高さで合わせ、中心と足もとを指定位置にそろえる
    static void FitToHeight(GameObject go, float height, Vector3 pos)
    {
        if (!TryBounds(go, out var b)) return;
        if (b.size.y > 1e-4f) go.transform.localScale *= height / b.size.y;
        if (!TryBounds(go, out b)) return;
        go.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
    }

    static float TopY(GameObject go)
    {
        return TryBounds(go, out var b) ? b.max.y : 0.75f;
    }

    static bool TryBounds(GameObject go, out Bounds b)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        b = new Bounds();
        if (rs.Length == 0) return false;
        b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return true;
    }
}
