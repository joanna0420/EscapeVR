using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 卡關提示。不用放進場景：場景裡有 GuideManager，按 Play 就會自動出現。
//
// 同一輪太久沒有進展（預設 30 秒），畫面上方會浮出一句提示；再卡 40 秒會給更直接的第二句。
// 每一關、每一種玩法都有自己的提示。看說明手冊暫停的時間不算。
// 第三關如果房間還沒變暗，會優先提示拉窗簾和遮光感測器。
//
// 各關在每一輪開始時呼叫 HintSystem.Progress(stepIndex, "關卡.玩法")，
// 有小進展（例如收服一隻動物）時呼叫 HintSystem.Advance() 重新計時。
public class HintSystem : MonoBehaviour
{
    [Tooltip("同一輪卡多久（秒）出現第一句提示")]
    public float firstDelay = 30f;
    [Tooltip("之後每隔多久（秒）給下一句")]
    public float nextDelay = 40f;
    [Tooltip("提示在畫面上停留幾秒")]
    public float showTime = 12f;
    public bool hintsOn = true;
    [Range(0, 1)] public float volume = 0.5f;

    static string key = ""; static int keyStep = -1;
    static float idle; static int level;

    public static void Progress(int step, string k)
    {
        if (k == key && step == keyStep) return;      // 同一輪重來（例如時間到重試）不重新計時
        key = k; keyStep = step; idle = 0; level = 0;
    }

    public static void Advance() { idle = 0; }

    static readonly Dictionary<string, string[]> hints = new Dictionary<string, string[]>
    {
        { "knob.Calibrate", new[] { "告訴夥伴指針要往哪邊轉，對準發光的區域", "對準後要「停住不動」，等外圈的進度環跑滿" } },
        { "knob.Blind",     new[] { "指針看不見了：光芒越暖、聲音越高，就是越接近", "請夥伴慢慢轉，你只要說「暖一點」「冷一點」「停」" } },
        { "knob.Chase",     new[] { "光區會一直移動，請夥伴跟著它慢慢轉", "不用完全對準，指針待在光區裡能量就會累積" } },
        { "knob.Combo",     new[] { "照順序轉到每一個數字，每個都要停住一下" } },

        { "memory.Classic", new[] { "等燈籠全部亮完再唸，只要唸顏色：紅、綠、藍、黃", "按錯沒關係，同一串會重播，可以分成前後兩段記" } },
        { "memory.Shuffle", new[] { "這一輪顏色會跑到別盞燈籠，只報「顏色」，不要管是第幾盞" } },
        { "memory.Reverse", new[] { "這一輪要倒著按：最後亮的顏色最先按", "先正著唸一遍給夥伴，再請他從最後一個往回按" } },

        { "rune.dark",      new[] { "房間要全暗符文才會出現：窗簾全部拉上，夥伴的手要一直遮住光感測器", "走到每一扇窗邊按 A 鍵拉窗簾；夥伴用手蓋住面板上的光感測器不要放開" } },
        { "rune.Read",      new[] { "看牆上的對照表：符文圖案下面的字就是要按的鍵", "由左到右一個一個唸，打錯請夥伴按 # 清掉重來" } },
        { "rune.Flow",      new[] { "符文一次只亮一個，全部亮完會停一下，再從最左邊重來", "多看一輪再唸也可以，一次只記一個" } },
        { "rune.Order",     new[] { "看符文下面的光點：1 點最先、2 點第二，照點數順序唸", "先找只有 1 個光點的符文，從它開始" } },

        { "animal.Normal",     new[] { "由左到右說出動物名字，閃金光的石台是下一隻", "請夥伴把卡片正對相機、停一兩秒不要晃" } },
        { "animal.Silhouette", new[] { "只看得到黑影：描述特徵，例如脖子很長、鼻子很長、體型大小", "不確定就讓夥伴試，放錯只會閃紅光，可以再換一張" } },
        { "animal.Shuffle",    new[] { "動物換位之後，永遠先收「現在最左邊」那一隻（閃金光的石台）", "看準金光再說，夥伴先把可能的卡片拿在手上" } },
    };

    GuideManager guide;
    Font font;
    Canvas canvas; CanvasGroup group; Text label; RectTransform pill;
    AudioSource src; AudioClip chime;
    float shownT = -1f;
    string lastKey = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<HintSystem>()) return;
        if (!FindFirstObjectByType<GuideManager>()) return;
        new GameObject("HintSystem (auto)").AddComponent<HintSystem>();
    }

    void Awake() { key = ""; keyStep = -1; idle = 0; level = 0; }

    void Start()
    {
        guide = FindFirstObjectByType<GuideManager>();
        if (guide && guide.hintText) font = guide.hintText.font;
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 0f;
        chime = MakeChime();
        Build();
    }

    void Update()
    {
        float udt = Time.unscaledDeltaTime;

        // 淡入淡出
        bool showing = shownT >= 0f && shownT < showTime;
        if (shownT >= 0f && !StageBriefing.IsOpen) shownT += udt;
        group.alpha = Mathf.MoveTowards(group.alpha, showing && !StageBriefing.IsOpen ? 1f : 0f, udt / 0.4f);
        if (pill) pill.anchoredPosition = new Vector2(0, -170 - 30f * (1f - group.alpha));

        if (!hintsOn || !guide || guide.Current != keyStep || key == "") { if (guide && guide.Current != keyStep) shownT = -1f; return; }

        // 第三關房間還沒暗：優先提示怎麼讓房間變暗
        // key 的樣子是「關卡.玩法.第幾輪」，查提示時只用前兩段
        string k = key;
        int dot = k.LastIndexOf('.');
        if (dot > k.IndexOf('.')) k = k.Substring(0, dot);
        string id = key;
        if (k.StartsWith("rune.") && LightRoom.I && LightRoom.I.Darkness < 0.6f) { k = "rune.dark"; id = k; }
        if (id != lastKey) { lastKey = id; idle = 0; level = 0; shownT = -1f; }

        idle += Time.deltaTime;                       // 手冊開著時是 0，不會算進去
        string[] list;
        if (!hints.TryGetValue(k, out list) || list.Length == 0) return;

        float need = level == 0 ? firstDelay : nextDelay;
        if (idle >= need)
        {
            idle = 0;
            string s = list[Mathf.Min(level, list.Length - 1)];
            level++;
            label.text = "<color=#FFD98A>提示</color>　" + s;
            shownT = 0f;
            src.PlayOneShot(chime, volume);
        }
    }

    void Build()
    {
        var cgo = new GameObject("HintCanvas", typeof(RectTransform));
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        if (UnityEngine.XR.XRSettings.isDeviceActive && Camera.main)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 0.65f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 450;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        group = cgo.AddComponent<CanvasGroup>();
        group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;

        var pgo = new GameObject("Pill", typeof(RectTransform));
        pgo.transform.SetParent(cgo.transform, false);
        pill = (RectTransform)pgo.transform;
        pill.anchorMin = pill.anchorMax = new Vector2(0.5f, 1f);
        pill.pivot = new Vector2(0.5f, 1f);
        pill.sizeDelta = new Vector2(1500, 110);
        pill.anchoredPosition = new Vector2(0, -170);
        var bg = pgo.AddComponent<Image>();
        bg.sprite = MakeRound(); bg.type = Image.Type.Sliced;
        bg.color = new Color(0.06f, 0.06f, 0.14f, 0.9f); bg.raycastTarget = false;

        var line = new GameObject("Line", typeof(RectTransform)).AddComponent<Image>();
        line.transform.SetParent(pgo.transform, false);
        line.color = new Color(1f, 0.82f, 0.35f, 0.9f); line.raycastTarget = false;
        line.rectTransform.anchorMin = new Vector2(0.04f, 0f); line.rectTransform.anchorMax = new Vector2(0.96f, 0f);
        line.rectTransform.sizeDelta = new Vector2(0, 3); line.rectTransform.anchoredPosition = new Vector2(0, 10);

        var tgo = new GameObject("Text", typeof(RectTransform));
        tgo.transform.SetParent(pgo.transform, false);
        label = tgo.AddComponent<Text>();
        label.font = font; label.fontSize = 38; label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white; label.raycastTarget = false; label.supportRichText = true;
        label.resizeTextForBestFit = true; label.resizeTextMinSize = 24; label.resizeTextMaxSize = 38;
        label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
        var lr = label.rectTransform;
        lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
        lr.offsetMin = new Vector2(40, 14); lr.offsetMax = new Vector2(-40, -8);
    }

    static Sprite MakeRound()
    {
        int s = 64; float rad = 24f;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(rad - (x + 0.5f), (x + 0.5f) - (s - rad)));
                float dy = Mathf.Max(0, Mathf.Max(rad - (y + 0.5f), (y + 0.5f) - (s - rad)));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(rad - d + 0.5f)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(28, 28, 28, 28));
    }

    static AudioClip MakeChime()
    {
        int sr = 22050; int n = (int)(sr * 1.2f);
        var d = new float[n];
        float[] f = { 880f, 1318.5f };
        for (int k = 0; k < f.Length; k++)
        {
            int s0 = (int)(sr * 0.12f * k);
            for (int i = s0; i < n; i++)
            {
                float t = (float)(i - s0) / sr;
                d[i] += Mathf.Sin(2f * Mathf.PI * f[k] * t) * Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * 4f) * 0.3f;
            }
        }
        var clip = AudioClip.Create("HintChime", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
