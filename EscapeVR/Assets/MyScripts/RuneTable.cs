using UnityEngine;

// 第三關「暗室符文」的符文桌（新版）。
// Inspector 的欄位跟舊版一樣（Slots、Rune Images、Keys、Glow、Show From），連結不用重拉。
//
// 新增的效果（都由 RunePuzzle 控制，不用自己設定）：
// ・新的一輪：符文由左到右一個一個浮現，平常會輕輕呼吸閃爍
// ・流光模式：符文一次只亮一個，由左到右輪流亮，亮完一輪會停一下再重來
// ・亂序模式：每個符文下方有 1~5 個小光點，代表輸入的先後順序（1 點最先）
// ・輸入過的符文會變成金色；答對全部閃綠光，答錯全部閃紅光加震動
public class RuneTable : MonoBehaviour
{
    public Renderer[] slots;               // 桌上放符文的格子（Quad）
    public Texture[] runeImages;           // 符文圖，順序對應 keys
    public string keys = "0123456789*#";   // 第 0 張圖 = 0 鍵，第 1 張 = 1 鍵…
    public Color glow = new Color(0.4f, 0.8f, 1f);
    public float showFrom = 0.6f;          // 暗到多少開始浮現

    [Header("新版效果")]
    public Color doneColor = new Color(1f, 0.82f, 0.35f);    // 已輸入的符文
    public Color rightColor = new Color(0.45f, 1f, 0.6f);    // 答對
    public Color wrongColor = new Color(1f, 0.25f, 0.2f);    // 答錯
    [Tooltip("流光模式：每個符文亮多久（秒）")]
    public float flowShow = 1.8f;
    [Tooltip("流光模式：亮完一輪後停多久再重來（秒）")]
    public float flowRest = 2.5f;
    [Tooltip("亂序模式：順序光點的大小（相對於符文格）")]
    public float dotSize = 0.12f;
    [Tooltip("亂序模式：順序光點離符文中心多遠（往符文圖的下方）")]
    public float dotOffset = 0.64f;

    public string Code { get; private set; }      // 由左到右每個格子的按鍵
    public string Answer { get; private set; }    // 真正要輸入的順序
    public int Mode { get; private set; }         // 0 解讀、1 流光、2 亂序
    [HideInInspector] public int typed;           // 已經輸入幾個（RunePuzzle 會更新）

    int[] order = new int[0];      // order[i] = 第 i 格是第幾個輸入（從 0 算）
    int len;
    float born, flowClock;
    float flashT, flashDur = 1f; Color flashCol;
    float shakeT, shakeDur = 0.5f;
    Vector3[] basePos;
    GameObject[] dotRoots;
    Material[] dotMats;
    static Texture2D dotTex;

    [Tooltip("打勾＝改用程式畫的 16 個簡單圖形（圓圈、三角形、星星…），對照表也會跟著換")]
    public bool simpleRunes = true;

    void Awake()
    {
        if (simpleRunes) runeImages = SimpleRunes.Make();
        Remember();
    }
    void Start() { if (Code == null) NewCode(); }

    void Remember()
    {
        if (basePos != null || slots == null) return;
        basePos = new Vector3[slots.Length];
        for (int i = 0; i < slots.Length; i++)
            if (slots[i]) basePos[i] = slots[i].transform.localPosition;
        dotRoots = new GameObject[slots.Length];
        dotMats = new Material[slots.Length];
    }

    // len：這一輪幾個符文；mode：0 解讀、1 流光、2 亂序
    public void NewCode(int length = -1, int mode = 0)
    {
        Remember();
        if (length <= 0 || length > slots.Length) length = slots.Length;
        len = length; Mode = mode; typed = 0;
        born = Time.time; flowClock = -0.6f; flashT = 0; shakeT = 0;

        // 抽不重複的符文（符文種類不夠才允許重複）
        int n = Mathf.Min(runeImages.Length, keys.Length);
        var pool = new System.Collections.Generic.List<int>();
        for (int i = 0; i < n; i++) pool.Add(i);

        string c = "";
        for (int i = 0; i < slots.Length; i++)
        {
            if (!slots[i]) continue;
            bool on = i < len;
            slots[i].gameObject.SetActive(on);
            if (!on) continue;
            int r;
            if (pool.Count > 0) { int k = Random.Range(0, pool.Count); r = pool[k]; pool.RemoveAt(k); }
            else r = Random.Range(0, n);
            slots[i].material.mainTexture = runeImages[r];
            c += keys[r];
        }
        Code = c;

        // 輸入順序：平常由左到右，亂序模式打亂
        order = new int[len];
        for (int i = 0; i < len; i++) order[i] = i;
        if (mode == 2 && len > 1)
        {
            bool same = true;
            for (int tries = 0; tries < 20 && same; tries++)
            {
                for (int i = len - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    int tmp = order[i]; order[i] = order[j]; order[j] = tmp;
                }
                same = true;
                for (int i = 0; i < len; i++) if (order[i] != i) same = false;
            }
        }

        var ans = new char[len];
        for (int i = 0; i < len && i < Code.Length; i++) ans[order[i]] = Code[i];
        Answer = new string(ans);

        BuildDots();
    }

    public void Flash(Color c, float time) { flashCol = c; flashDur = Mathf.Max(0.05f, time); flashT = flashDur; }
    public void Shake(float time) { shakeDur = Mathf.Max(0.05f, time); shakeT = shakeDur; }

    void BuildDots()
    {
        for (int i = 0; i < dotRoots.Length; i++)
            if (dotRoots[i]) { Destroy(dotRoots[i]); dotRoots[i] = null; }
        if (Mode != 2) return;

        if (!dotTex) dotTex = MakeDot();
        var shader = Shader.Find("Sprites/Default");
        for (int i = 0; i < len; i++)
        {
            if (!slots[i]) continue;
            var root = new GameObject("OrderDots");
            root.layer = slots[i].gameObject.layer;
            root.transform.SetParent(slots[i].transform, false);
            root.transform.localPosition = new Vector3(0, -dotOffset, -0.004f);
            if (!dotMats[i])
            {
                dotMats[i] = new Material(shader);
                dotMats[i].mainTexture = dotTex;
                dotMats[i].renderQueue = 3100;
            }
            int count = order[i] + 1;
            for (int k = 0; k < count; k++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                var col = q.GetComponent<Collider>(); if (col) Destroy(col);
                q.name = "Dot"; q.layer = root.layer;
                q.transform.SetParent(root.transform, false);
                q.transform.localPosition = new Vector3((k - (count - 1) / 2f) * dotSize * 1.35f, 0, 0);
                q.transform.localScale = Vector3.one * dotSize;
                var r = q.GetComponent<Renderer>();
                r.sharedMaterial = dotMats[i];
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            dotRoots[i] = root;
        }
    }

    static Texture2D MakeDot()
    {
        int s = 32;
        var t = new Texture2D(s, s, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                float a = Mathf.Clamp01((1f - d) / 0.35f);
                t.SetPixel(x, y, new Color(1, 1, 1, a));
            }
        t.Apply();
        return t;
    }

    void Update()
    {
        if (slots == null || basePos == null) return;
        float d = LightRoom.I ? LightRoom.I.Darkness : 0;
        float baseA = Mathf.InverseLerp(showFrom, 1f, d);
        float dt = Time.deltaTime;

        if (flashT > 0) flashT -= dt;
        if (shakeT > 0) shakeT -= dt;
        if (baseA > 0.5f) flowClock += dt;      // 房間夠暗才開始輪流亮

        float cycle = Mathf.Max(0.1f, len * flowShow + flowRest);
        float ft = flowClock > 0 ? flowClock % cycle : -1f;
        float flash = flashT > 0 ? flashT / flashDur : 0f;
        float shake = shakeT > 0 ? shakeT / shakeDur : 0f;

        for (int i = 0; i < slots.Length && i < len; i++)
        {
            var s = slots[i];
            if (!s) continue;

            float reveal = Mathf.Clamp01((Time.time - born - i * 0.18f) / 0.4f);
            float pulse = 0.82f + 0.18f * Mathf.Sin(Time.time * 2.4f + i * 1.3f);
            float vis = reveal * pulse;

            if (Mode == 1)
            {
                float x = ft >= 0 ? (ft - i * flowShow) / Mathf.Max(0.05f, flowShow) : -1f;
                vis = x >= 0 && x <= 1 ? Mathf.Pow(Mathf.Sin(x * Mathf.PI), 0.5f) : 0f;
            }

            Color col = glow;
            bool done = i < order.Length && order[i] < typed;
            if (done && Mode != 1) col = doneColor;
            if (flash > 0)
            {
                col = Color.Lerp(col, flashCol, Mathf.Clamp01(flash * 1.5f));
                vis = Mathf.Max(vis, Mathf.Clamp01(flash * 2f));
            }
            col.a = baseA * vis;
            s.material.color = col;

            // 答錯時左右震動
            Vector3 off = Vector3.zero;
            if (shake > 0)
            {
                Vector3 world = s.transform.right * Mathf.Sin(Time.time * 60f + i) * 0.012f * shake;
                off = s.transform.parent ? s.transform.parent.InverseTransformVector(world) : world;
            }
            s.transform.localPosition = basePos[i] + off;

            if (i < dotMats.Length && dotMats[i])
            {
                Color dc = done ? doneColor : Color.white;
                if (flash > 0) dc = Color.Lerp(dc, flashCol, Mathf.Clamp01(flash * 1.5f));
                dc.a = baseA * reveal * (done ? 0.55f : 0.95f);
                dotMats[i].color = dc;
            }
        }
    }
}
