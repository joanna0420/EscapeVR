using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

// 隊名輸入 ＋ 成績統計 ＋ 排行榜。不用放進場景：場景裡有 GameTimer，按 Play 就會自動出現。
//
// 1. 開場：先跳出虛擬鍵盤，VR 玩家用手把光束指向按鍵、扣扳機（或按 A 鍵）選字輸入隊名，按「確認」
//          （沒有頭盔時用滑鼠點）。確認後才開始播開場故事。
//          沒輸入就按開始鈕的話，會自動取名「隊伍 N」。
// 2. 遊戲中：自動記錄每一關花的時間（看說明手冊暫停的時間不算）和答錯次數。
// 3. 逃脫成功：恭喜畫面出現 3 秒後切到排行榜，左邊是這次的成績（總時間、各關時間與錯誤、評等），
//          右邊是歷來排名（用時越短越前面）。右下角「再玩一次」按鈕，或按面板的開始按鈕。
//
// 排行榜存在電腦裡（Application.persistentDataPath/leaderboard.json），關掉 Unity 也還在。
// 要清空：在排行榜畫面按 Shift + Delete，或在這個元件右上角的 ⋮ 選「清空排行榜」。
//
// 依賴：GameTimer（Started、Left）、GameOver（RestartNow）、Celebration.cs 裡的 CelebrationGradient、VRPad。
public class Leaderboard : MonoBehaviour
{
    [Header("隊名輸入")]
    public bool askName = true;
    public int maxName = 10;
    public string nameTitle = "輸入隊伍名稱";
    public string nameHint = "VR 玩家：用手把的光束指向按鍵，扣扳機選字，輸入完按「確認」";
    public string defaultName = "隊伍";

    [Header("排行榜")]
    [Tooltip("恭喜逃脫畫面出現幾秒後切到排行榜")]
    public float showDelay = 3f;
    public int rows = 8;
    public string[] stageNames = { "第一關　星盤校準", "第二關　燈籠記憶", "第三關　暗室符文", "第四關　星獸召喚" };
    public int[] stageSteps = { 1, 3, 5, 7 };
    [Tooltip("評等分數 = 剩餘秒數 − 每次答錯扣的秒數。S / A / B 的門檻")]
    public float mistakePenalty = 15f;
    public float gradeS = 300f, gradeA = 180f, gradeB = 60f;

    [Header("VR")]
    [Tooltip("戴頭盔時，畫面放在玩家前方多遠（公尺）")]
    public float vrDistance = 2.0f;
    public float vrScale = 0.0011f;
    [Range(0, 1)] public float volume = 0.5f;

    public static string TeamName = "";
    // 正在輸入隊名（這時 GameTimer 不理開始鈕，一定要先按 OK）
    public static bool WaitingForName;
    static readonly Dictionary<int, int> mistakeByStep = new Dictionary<int, int>();

    // 各關答錯時呼叫（step = 那一關的 stepIndex）
    public static void AddMistake(int step)
    {
        int n; mistakeByStep.TryGetValue(step, out n);
        mistakeByStep[step] = n + 1;
    }

    [System.Serializable] public class Entry { public string name; public float used; public int mistakes; public string grade; public string date; }
    [System.Serializable] class Data { public List<Entry> list = new List<Entry>(); }

    class Key { public RectTransform rt; public Image bg; public string id; public Color col; public float hover; }

    enum State { Name, Playing, Board }
    State state = State.Playing;

    GameTimer timer; GuideManager guide; TitleScreen title; GameOver over;
    Font font;
    Canvas canvas; RectTransform root;
    CanvasGroup nameGroup, boardGroup;
    Text nameText;
    readonly List<Key> nameKeys = new List<Key>();
    readonly List<Key> boardKeys = new List<Key>();
    Data data = new Data();
    float[] stageTime;
    string typed = "";
    float wonT, placedT, stateT;
    bool vr, saved;
    Sprite round;
    AudioSource src; AudioClip tick, okClip;

    // 指標（VR 兩隻手）
    readonly bool[] handValid = new bool[2], handDown = new bool[2], trigHeld = new bool[2];
    readonly Vector3[] handPoint = new Vector3[2];
    readonly LineRenderer[] rays = new LineRenderer[2];

    static string SavePath { get { return Path.Combine(Application.persistentDataPath, "leaderboard.json"); } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<Leaderboard>()) return;
        if (!FindFirstObjectByType<GameTimer>()) return;
        new GameObject("Leaderboard (auto)").AddComponent<Leaderboard>();
    }

    void Awake()
    {
        mistakeByStep.Clear();
        TeamName = "";
    }

    void Start()
    {
        timer = FindFirstObjectByType<GameTimer>();
        guide = FindFirstObjectByType<GuideManager>();
        if (guide && guide.hintText) font = guide.hintText.font;
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        stageTime = new float[stageSteps.Length];
        vr = XRSettings.isDeviceActive;
        round = MakeRound();

        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 0f; src.ignoreListenerPause = true;
        tick = Tone(new[] { 1100f }, 0.05f, 40f);
        okClip = Tone(new[] { 659.25f, 880f, 1318.5f }, 0.08f, 6f);

        Load();
        BuildCanvas();
        BuildName();

        if (askName && timer && !timer.Started) { state = State.Name; stateT = 0; nameGroup.gameObject.SetActive(true); }
        else { TeamName = AutoName(); canvas.enabled = false; }
    }

    string AutoName() { return defaultName + " " + (data.list.Count + 1); }

    // =====================================================
    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        stateT += dt;

        if (state == State.Name) UpdateName(dt);
        else if (state == State.Playing) UpdatePlaying(dt);
        else UpdateBoard(dt);
    }

    void UpdateName(float dt)
    {
        // 輸入隊名時，開場故事先暫停
        if (!title) title = FindFirstObjectByType<TitleScreen>();
        if (title && title.enabled) title.enabled = false;
        if (title && vr) { var c = title.GetComponentInChildren<Canvas>(true); if (c) c.enabled = false; }

        nameGroup.alpha = Mathf.MoveTowards(nameGroup.alpha, 1f, dt / 0.4f);
        PlaceInFront(dt);
        Pointers(true);

        string hit = Keys(nameKeys, dt);
        if (hit != null) OnNameKey(hit);

        bool cursor = Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f && typed.Length < maxName;
        nameText.text = typed + (cursor ? "<color=#FFD98A>|</color>" : "<color=#00000000>|</color>");

        // 還沒確認就按了開始鈕：用目前打的字（沒打就自動取名）
        if (state == State.Name && timer && timer.Started) ConfirmName();
        WaitingForName = state == State.Name;
    }

    void OnNameKey(string id)
    {
        if (state != State.Name) return;
        if (id == "OK") { src.PlayOneShot(okClip, volume); ConfirmName(); return; }
        src.PlayOneShot(tick, volume);
        if (id == "DEL") { if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); }
        else if (id == "CLR") typed = "";
        else if (typed.Length < maxName) typed += id;
    }

    void ConfirmName()
    {
        TeamName = typed.Trim().Length > 0 ? typed.Trim() : AutoName();
        state = State.Playing; stateT = 0; WaitingForName = false;
        HideRays();
        if (title)
        {
            title.enabled = true;
            var c = title.GetComponentInChildren<Canvas>(true); if (c) c.enabled = true;
        }
    }

    void UpdatePlaying(float dt)
    {
        // 隊名面板淡出
        if (nameGroup.gameObject.activeSelf)
        {
            nameGroup.alpha = Mathf.MoveTowards(nameGroup.alpha, 0f, dt / 0.35f);
            if (nameGroup.alpha <= 0f) { nameGroup.gameObject.SetActive(false); canvas.enabled = false; }
        }
        if (!guide || guide.steps == null) return;

        // 每一關花的時間（說明手冊開著時遊戲是暫停的，Time.deltaTime 為 0，所以不會算進去）
        int cur = guide.Current;
        for (int i = 0; i < stageSteps.Length; i++)
            if (stageSteps[i] == cur) stageTime[i] += Time.deltaTime;

        if (cur >= guide.steps.Length)
        {
            wonT += dt;
            if (wonT >= showDelay) ShowBoard();
        }
    }

    void UpdateBoard(float dt)
    {
        boardGroup.alpha = Mathf.MoveTowards(boardGroup.alpha, 1f, dt / 0.6f);
        PlaceInFront(dt);
        Pointers(true);
        string hit = Keys(boardKeys, dt);
        if (hit == "RESTART" && stateT > 1f)
        {
            src.PlayOneShot(okClip, volume);
            if (!over) over = FindFirstObjectByType<GameOver>();
            if (over) over.RestartNow();
        }
        if ((Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) && Input.GetKeyDown(KeyCode.Delete))
        {
            ClearBoard();
            Destroy(boardGroup.gameObject); boardKeys.Clear();
            BuildBoard(null); boardGroup.alpha = 1f;
        }
    }

    // =====================================================
    // 成績
    string Grade(float left, int mistakes)
    {
        float score = left - mistakes * mistakePenalty;
        return score >= gradeS ? "S" : score >= gradeA ? "A" : score >= gradeB ? "B" : "C";
    }

    static Color GradeColor(string g)
    {
        switch (g)
        {
            case "S": return new Color(1f, 0.82f, 0.3f);
            case "A": return new Color(0.5f, 1f, 0.6f);
            case "B": return new Color(0.5f, 0.8f, 1f);
            default: return new Color(0.8f, 0.8f, 0.85f);
        }
    }

    static string Clock(float s)
    {
        int t = Mathf.Max(0, Mathf.RoundToInt(s));
        return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
    }

    int MistakesOf(int i)
    {
        int n; mistakeByStep.TryGetValue(stageSteps[i], out n); return n;
    }

    void ShowBoard()
    {
        state = State.Board; stateT = 0;
        Entry me = null;
        if (!saved)
        {
            saved = true;
            int total = 0; for (int i = 0; i < stageSteps.Length; i++) total += MistakesOf(i);
            float left = timer ? timer.Left : 0f;
            float used = timer ? timer.totalSeconds - left : 0f;
            me = new Entry
            {
                name = string.IsNullOrEmpty(TeamName) ? AutoName() : TeamName,
                used = used, mistakes = total, grade = Grade(left, total),
                date = System.DateTime.Now.ToString("MM/dd HH:mm"),
            };
            data.list.Add(me);
            data.list.Sort((a, b) => a.used != b.used ? a.used.CompareTo(b.used) : a.mistakes.CompareTo(b.mistakes));
            Save();
        }

        // 其他畫面讓開：戴頭盔時恭喜畫面會擋在前面，關掉；「再玩一次」的舊提示也不用了
        if (!over) over = FindFirstObjectByType<GameOver>();
        if (over) over.hideWinPrompt = true;
        if (vr)
        {
            var fe = FindFirstObjectByType<FinalEscape>();
            if (fe) foreach (var c in fe.GetComponentsInChildren<Canvas>(true)) c.enabled = false;
        }

        canvas.enabled = true;
        placedT = 0;
        BuildBoard(me);
        boardGroup.alpha = 0f;
        src.PlayOneShot(okClip, volume);
    }

    void Load()
    {
        try { if (File.Exists(SavePath)) data = JsonUtility.FromJson<Data>(File.ReadAllText(SavePath)) ?? new Data(); }
        catch (System.Exception e) { Debug.LogWarning("排行榜讀不到：" + e.Message); data = new Data(); }
        if (data.list == null) data.list = new List<Entry>();
    }

    void Save()
    {
        try { File.WriteAllText(SavePath, JsonUtility.ToJson(data, true)); }
        catch (System.Exception e) { Debug.LogWarning("排行榜存不了：" + e.Message); }
    }

    [ContextMenu("清空排行榜")]
    public void ClearBoard()
    {
        data = new Data();
        Save();
        Debug.Log("排行榜已清空：" + SavePath);
    }

    // =====================================================
    // 指標：滑鼠 ＋ VR 兩隻手的光束
    void Pointers(bool show)
    {
        Transform cam = Camera.main ? Camera.main.transform : null;
        Transform space = cam ? cam.parent : null;
        var plane = new Plane(-root.forward, root.position);

        for (int h = 0; h < 2; h++)
        {
            handValid[h] = false; handDown[h] = false;
            var dev = InputDevices.GetDeviceAtXRNode(h == 0 ? XRNode.RightHand : XRNode.LeftHand);
            Vector3 lp; Quaternion lr;
            if (!show || !vr || !dev.isValid ||
                !dev.TryGetFeatureValue(CommonUsages.devicePosition, out lp) ||
                !dev.TryGetFeatureValue(CommonUsages.deviceRotation, out lr))
            {
                if (rays[h]) rays[h].enabled = false;
                trigHeld[h] = false;
                continue;
            }
            Vector3 origin = space ? space.TransformPoint(lp) : lp;
            Vector3 dir = (space ? space.rotation : Quaternion.identity) * lr * Vector3.forward;

            float d;
            Vector3 end = origin + dir * 2.5f;
            if (plane.Raycast(new Ray(origin, dir), out d) && d < 8f)
            {
                end = origin + dir * d;
                handPoint[h] = end; handValid[h] = true;
            }

            bool trig;
            bool held = dev.TryGetFeatureValue(CommonUsages.triggerButton, out trig) && trig;
            handDown[h] = (held && !trigHeld[h]) || VRPad.ADown;
            trigHeld[h] = held;
            if (handDown[h]) dev.SendHapticImpulse(0, 0.35f, 0.04f);

            DrawRay(h, origin, end, handValid[h]);
        }
    }

    // 回傳這一幀被按下的按鍵 id（沒有就 null），順便處理滑過變亮
    string Keys(List<Key> keys, float dt)
    {
        string hit = null;
        Camera uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : Camera.main;
        bool mouse = !vr && Input.mousePresent;
        foreach (var k in keys)
        {
            bool hov = false, click = false;
            if (mouse && RectTransformUtility.RectangleContainsScreenPoint(k.rt, Input.mousePosition, uiCam))
            {
                hov = true;
                if (Input.GetMouseButtonDown(0)) click = true;
            }
            for (int h = 0; h < 2; h++)
            {
                if (!handValid[h]) continue;
                Vector2 local = k.rt.InverseTransformPoint(handPoint[h]);
                if (k.rt.rect.Contains(local)) { hov = true; if (handDown[h]) click = true; }
            }
            k.hover = Mathf.MoveTowards(k.hover, hov ? 1f : 0f, dt / 0.08f);
            k.bg.color = Color.Lerp(k.col, Color.Lerp(k.col, Color.white, 0.45f), k.hover);
            k.rt.localScale = Vector3.one * (1f + 0.07f * k.hover);
            if (click && hit == null) hit = k.id;
        }
        return hit;
    }

    void DrawRay(int h, Vector3 a, Vector3 b, bool on)
    {
        if (!rays[h])
        {
            var go = new GameObject("PointerRay" + h);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true; lr.positionCount = 2;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false; lr.numCapVertices = 4;
            rays[h] = lr;
        }
        var l = rays[h];
        l.enabled = true;
        l.SetPosition(0, a); l.SetPosition(1, b);
        l.startWidth = 0.008f; l.endWidth = on ? 0.004f : 0.002f;
        Color c = on ? new Color(1f, 0.85f, 0.4f, 0.95f) : new Color(1f, 1f, 1f, 0.3f);
        l.startColor = c; l.endColor = on ? c : new Color(1, 1, 1, 0);
    }

    void HideRays()
    {
        for (int h = 0; h < 2; h++) { if (rays[h]) rays[h].enabled = false; handValid[h] = false; trigHeld[h] = false; }
    }

    // 戴頭盔時：把畫面放在玩家正前方（剛出現的 1 秒內跟著頭，之後固定；頭轉太遠會重新放）
    void PlaceInFront(float dt)
    {
        if (!vr) return;
        Transform cam = Camera.main ? Camera.main.transform : null;
        if (!cam) return;
        placedT += dt;
        // 一直平順地跟在頭的正前方（輸入名字時轉頭也找得到鍵盤）
        if (placedT > 1f)
        {
            Vector3 g = cam.forward; g.y = 0;
            if (g.sqrMagnitude < 0.01f) g = Vector3.forward;
            g.Normalize();
            float kf = 1f - Mathf.Exp(-dt * 3f);
            root.position = Vector3.Lerp(root.position, cam.position + g * vrDistance + Vector3.down * 0.05f, kf);
            root.rotation = Quaternion.Slerp(root.rotation, Quaternion.LookRotation(g), kf);
            return;
        }

        Vector3 f = cam.forward; f.y = 0;
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        f.Normalize();
        root.position = cam.position + f * vrDistance + Vector3.down * 0.05f;
        root.rotation = Quaternion.LookRotation(f);
    }

    // =====================================================
    // 畫面
    void BuildCanvas()
    {
        var cgo = new GameObject("LeaderboardCanvas", typeof(RectTransform));
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        root = (RectTransform)cgo.transform;
        var scaler = cgo.AddComponent<CanvasScaler>();
        if (vr)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            root.sizeDelta = new Vector2(1920, 1080);
            root.localScale = Vector3.one * vrScale;
            scaler.dynamicPixelsPerUnit = 3f;
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
        }
        canvas.sortingOrder = 800;
    }

    CanvasGroup Panel(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        var g = go.AddComponent<CanvasGroup>();
        g.alpha = 0f; g.blocksRaycasts = false;
        var bg = Img("Dim", r, new Color(0.02f, 0.02f, 0.06f, 0.94f), Vector2.zero, Vector2.zero);
        bg.rectTransform.anchorMin = Vector2.zero; bg.rectTransform.anchorMax = Vector2.one;
        bg.rectTransform.offsetMin = bg.rectTransform.offsetMax = Vector2.zero;
        if (vr) { bg.sprite = round; bg.type = Image.Type.Sliced; }
        return g;
    }

    void BuildName()
    {
        nameGroup = Panel("NamePanel");
        Transform p = nameGroup.transform;

        var t = Txt("Title", p, nameTitle, 84, new Vector2(0, 440), new Vector2(1600, 120), TextAnchor.MiddleCenter, Color.white, true);
        Gold(t);
        Txt("Hint", p, nameHint, 34, new Vector2(0, 355), new Vector2(1700, 50), TextAnchor.MiddleCenter, new Color(0.8f, 0.85f, 0.95f, 0.9f), false);

        var box = Img("NameBox", p, new Color(0.1f, 0.1f, 0.18f, 0.95f), new Vector2(0, 240), new Vector2(980, 130));
        box.sprite = round; box.type = Image.Type.Sliced;
        var line = Img("NameLine", p, new Color(1f, 0.82f, 0.35f, 0.9f), new Vector2(0, 178), new Vector2(900, 4));
        line.raycastTarget = false;
        nameText = Txt("Name", p, "", 78, new Vector2(0, 240), new Vector2(940, 120), TextAnchor.MiddleCenter, Color.white, true);
        nameText.supportRichText = true;

        string[] rowsKeys = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
        float kw = 118, kh = 104, gap = 14;
        for (int r = 0; r < rowsKeys.Length; r++)
        {
            string s = rowsKeys[r];
            float y = 70 - r * (kh + gap);
            for (int i = 0; i < s.Length; i++)
            {
                float x = (i - (s.Length - 1) / 2f) * (kw + gap);
                AddKey(nameKeys, p, s[i].ToString(), s[i].ToString(), new Vector2(x, y), new Vector2(kw, kh), new Color(0.2f, 0.22f, 0.34f, 1f), 56, Color.white);
            }
        }
        float by = 70 - 4 * (kh + gap) - 6;
        AddKey(nameKeys, p, "DEL", "← 刪除", new Vector2(-460, by), new Vector2(300, kh), new Color(0.36f, 0.2f, 0.22f, 1f), 44, Color.white);
        AddKey(nameKeys, p, "CLR", "清除", new Vector2(-130, by), new Vector2(300, kh), new Color(0.3f, 0.24f, 0.2f, 1f), 44, Color.white);
        AddKey(nameKeys, p, "OK", "確認", new Vector2(330, by), new Vector2(560, kh), new Color(0.85f, 0.62f, 0.15f, 1f), 52, new Color(0.15f, 0.08f, 0f));
        nameGroup.gameObject.SetActive(false);
    }

    void BuildBoard(Entry me)
    {
        boardGroup = Panel("BoardPanel");
        Transform p = boardGroup.transform;

        var t = Txt("Title", p, "排 行 榜", 92, new Vector2(0, 455), new Vector2(1600, 120), TextAnchor.MiddleCenter, Color.white, true);
        Gold(t);

        // ---- 左邊：這次的成績 ----
        var left = Img("Mine", p, new Color(0.1f, 0.1f, 0.2f, 0.95f), new Vector2(-480, -15), new Vector2(860, 770));
        left.sprite = round; left.type = Image.Type.Sliced;
        Transform L = left.transform;
        Txt("Head", L, "本次成績", 40, new Vector2(0, 335), new Vector2(780, 60), TextAnchor.MiddleLeft, new Color(1f, 0.85f, 0.5f), true);

        if (me != null)
        {
            Txt("Team", L, me.name, 76, new Vector2(-110, 240), new Vector2(560, 110), TextAnchor.MiddleLeft, Color.white, true);
            var g = Txt("Grade", L, me.grade, 210, new Vector2(300, 190), new Vector2(240, 240), TextAnchor.MiddleCenter, GradeColor(me.grade), true);
            g.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.6f);
            Txt("Total", L, "總時間　" + Clock(me.used) + "　　答錯 " + me.mistakes + " 次", 44, new Vector2(-110, 140), new Vector2(560, 60), TextAnchor.MiddleLeft, new Color(0.85f, 0.92f, 1f), false);
            Img("Sep", L, new Color(1f, 1f, 1f, 0.18f), new Vector2(0, 80), new Vector2(780, 3));

            for (int i = 0; i < stageSteps.Length; i++)
            {
                float y = 20 - i * 88;
                string nm = i < stageNames.Length ? stageNames[i] : "第 " + (i + 1) + " 關";
                Txt("S" + i, L, nm, 40, new Vector2(-150, y), new Vector2(480, 60), TextAnchor.MiddleLeft, Color.white, false);
                Txt("T" + i, L, Clock(stageTime[i]), 44, new Vector2(170, y), new Vector2(160, 60), TextAnchor.MiddleCenter, new Color(0.6f, 0.9f, 1f), true);
                int m = MistakesOf(i);
                Txt("M" + i, L, m == 0 ? "零失誤" : "錯 " + m + " 次", 36, new Vector2(320, y), new Vector2(160, 60), TextAnchor.MiddleCenter,
                    m == 0 ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 0.6f, 0.5f), false);
            }
            int rank = data.list.IndexOf(me) + 1;
            Txt("Rank", L, "目前排名　第 " + rank + " 名 / 共 " + data.list.Count + " 隊", 42, new Vector2(0, -335), new Vector2(780, 60), TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.5f), true);
        }
        else Txt("None", L, "（排行榜已清空）", 44, new Vector2(0, 0), new Vector2(780, 60), TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.6f), false);

        // ---- 右邊：排名 ----
        var right = Img("Ranks", p, new Color(0.08f, 0.08f, 0.16f, 0.95f), new Vector2(460, 35), new Vector2(900, 670));
        right.sprite = round; right.type = Image.Type.Sliced;
        Transform R = right.transform;
        Color hc = new Color(0.7f, 0.75f, 0.9f, 0.9f);
        Txt("h0", R, "名次", 32, new Vector2(-380, 290), new Vector2(120, 50), TextAnchor.MiddleCenter, hc, false);
        Txt("h1", R, "隊伍", 32, new Vector2(-150, 290), new Vector2(320, 50), TextAnchor.MiddleLeft, hc, false);
        Txt("h2", R, "時間", 32, new Vector2(110, 290), new Vector2(160, 50), TextAnchor.MiddleCenter, hc, false);
        Txt("h3", R, "答錯", 32, new Vector2(250, 290), new Vector2(120, 50), TextAnchor.MiddleCenter, hc, false);
        Txt("h4", R, "評等", 32, new Vector2(370, 290), new Vector2(120, 50), TextAnchor.MiddleCenter, hc, false);
        Img("Sep", R, new Color(1f, 1f, 1f, 0.18f), new Vector2(0, 258), new Vector2(840, 3));

        int myIndex = me != null ? data.list.IndexOf(me) : -1;
        int show = Mathf.Min(rows, data.list.Count);
        for (int r = 0; r < show; r++)
        {
            // 自己排在榜外時，最後一列換成自己
            int idx = (r == show - 1 && myIndex >= show) ? myIndex : r;
            var e = data.list[idx];
            bool mine = idx == myIndex;
            float y = 215 - r * 68;
            if (mine)
            {
                var hl = Img("Me", R, new Color(1f, 0.8f, 0.3f, 0.2f), new Vector2(0, y), new Vector2(860, 62));
                hl.sprite = round; hl.type = Image.Type.Sliced;
            }
            Color c = mine ? new Color(1f, 0.9f, 0.55f) : Color.white;
            Txt("r" + r, R, (idx + 1).ToString(), 40, new Vector2(-380, y), new Vector2(120, 56), TextAnchor.MiddleCenter, idx < 3 ? new Color(1f, 0.82f, 0.3f) : c, true);
            Txt("n" + r, R, e.name, 40, new Vector2(-150, y), new Vector2(320, 56), TextAnchor.MiddleLeft, c, mine);
            Txt("t" + r, R, Clock(e.used), 40, new Vector2(110, y), new Vector2(160, 56), TextAnchor.MiddleCenter, c, false);
            Txt("m" + r, R, e.mistakes.ToString(), 40, new Vector2(250, y), new Vector2(120, 56), TextAnchor.MiddleCenter, c, false);
            Txt("g" + r, R, e.grade, 44, new Vector2(370, y), new Vector2(120, 56), TextAnchor.MiddleCenter, GradeColor(e.grade), true);
        }
        if (show == 0) Txt("Empty", R, "還沒有隊伍逃脫成功", 40, Vector2.zero, new Vector2(800, 60), TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.5f), false);

        // ---- 右下角：再玩一次 ----
        Txt("Tip", p, "也可以按面板的【開始按鈕】", 30, new Vector2(330, -440), new Vector2(520, 50), TextAnchor.MiddleRight, new Color(0.8f, 0.85f, 0.95f, 0.8f), false);
        AddKey(boardKeys, p, "RESTART", "再玩一次", new Vector2(750, -440), new Vector2(300, 100), new Color(0.85f, 0.62f, 0.15f, 1f), 48, new Color(0.15f, 0.08f, 0f));
    }

    void AddKey(List<Key> list, Transform parent, string id, string label, Vector2 pos, Vector2 size, Color col, int fontSize, Color textCol)
    {
        var bg = Img("Key_" + id, parent, col, pos, size);
        bg.sprite = round; bg.type = Image.Type.Sliced;
        Txt("Label", bg.transform, label, fontSize, Vector2.zero, size, TextAnchor.MiddleCenter, textCol, true);
        list.Add(new Key { rt = bg.rectTransform, bg = bg, id = id, col = col });
    }

    Image Img(string name, Transform parent, Color c, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = c; img.raycastTarget = false;
        img.rectTransform.anchoredPosition = pos; img.rectTransform.sizeDelta = size;
        return img;
    }

    Text Txt(string name, Transform parent, string s, int size, Vector2 pos, Vector2 box, TextAnchor align, Color c, bool bold)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tx = go.AddComponent<Text>();
        tx.font = font; tx.text = s; tx.fontSize = size; tx.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        tx.alignment = align; tx.color = c; tx.raycastTarget = false;
        tx.horizontalOverflow = HorizontalWrapMode.Overflow; tx.verticalOverflow = VerticalWrapMode.Overflow;
        tx.rectTransform.anchoredPosition = pos; tx.rectTransform.sizeDelta = box;
        return tx;
    }

    void Gold(Text t)
    {
        var g = t.gameObject.AddComponent<CelebrationGradient>();
        g.top = new Color(1f, 0.97f, 0.75f); g.bottom = new Color(0.95f, 0.65f, 0.15f);
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0.25f, 0.12f, 0f, 0.8f); o.effectDistance = new Vector2(3, -3);
    }

    // 圓角方塊（九宮格）
    static Sprite MakeRound()
    {
        int s = 64; float rad = 20f;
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
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
    }

    static AudioClip Tone(float[] freqs, float each, float decay)
    {
        int sr = 22050;
        int n = (int)(sr * (each * freqs.Length + Mathf.Min(1f, 4f / decay) + 0.05f));
        var d = new float[n];
        for (int k = 0; k < freqs.Length; k++)
        {
            int s0 = (int)(sr * each * k);
            for (int i = s0; i < n; i++)
            {
                float t = (float)(i - s0) / sr;
                float env = Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * decay);
                d[i] += Mathf.Sin(2f * Mathf.PI * freqs[k] * t) * env * 0.3f;
            }
        }
        var clip = AudioClip.Create("LbTone", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
