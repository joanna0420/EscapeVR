using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 每一關開始前先跳出「說明手冊」，按右下角的確認鍵才開始。
// 手冊開著的時候整個遊戲暫停（Time.timeScale = 0）：
//   關卡不會開始、每輪倒數和右上角 10 分鐘倒數都不會走、玩家也不能移動。
//
// 不用手動放進場景：只要場景裡有 GuideManager，按 Play 就會自動出現。
// 想改手冊文字：建一個空物件掛上這個腳本，在 Inspector 的 Pages 裡改。
// 關卡進行中，玩家右前方會飄著一本說明書，按 △ / H 或用滑鼠點它可以隨時重看（一樣會暫停）。
//
// 確認方式：VR 手把 A 鍵（左手 X）、PS4 手把 ○、鍵盤 Enter / 空白鍵、滑鼠點按鈕、VR 射線點按鈕。
// 重看說明書：VR 手把 B 鍵（左手 Y）、PS4 手把 △、鍵盤 H。
public class StageBriefing : MonoBehaviour
{
    [System.Serializable]
    public class Page
    {
        public int stepIndex;
        public string stageLabel;
        public string title;
        [TextArea(3, 6)] public string viewer;
        [TextArea(3, 6)] public string partner;
        [TextArea(1, 3)] public string goal;
    }

    public GuideManager guide;
    public Font font;                                   // 留空會自動用畫面上提示文字的字型
    public KeyCode padButton = KeyCode.JoystickButton2; // PS4 的 ○
    public string viewerHeader = "看畫面的人";
    public string partnerHeader = "操作面板的人";
    public string buttonLabel = "確認開始";
    [Header("關卡旁邊的說明書（隨時可以重看）")]
    public bool showBook = true;
    public KeyCode bookPadButton = KeyCode.JoystickButton3;   // PS4 的 △
    public KeyCode bookKey = KeyCode.H;
    public string resumeLabel = "繼續遊戲";
    public string bookCaption = "說明書\n<size=40>按 B 鍵</size>";
    [Tooltip("書飄在玩家右前方多遠（公尺）")]
    public float bookSide = 0.75f;
    public float bookForward = 1.1f;
    [Tooltip("書比眼睛高多少（負的 = 比眼睛低）")]
    public float bookHeight = -0.12f;
    public float bookSize = 0.8f;
    [Tooltip("書跟上玩家的速度（越大跟得越緊）")]
    public float bookFollow = 5f;

    public string hintLine = "VR 手把按 A 鍵，或用射線點按鈕。閱讀時計時暫停。";

    [Header("顏色")]
    public Color panelColor = new Color(0.07f, 0.06f, 0.16f, 0.96f);
    public Color goldColor = new Color(1f, 0.82f, 0.32f);
    public Color bodyColor = new Color(0.96f, 0.93f, 0.84f);
    [Range(0, 1)] public float dimAmount = 0.6f;

    [Header("每一關的手冊（Step Index = GuideManager 的第幾步）")]
    public List<Page> pages = new List<Page>
    {
        new Page { stepIndex = 1, stageLabel = "第一關", title = "星盤校準",
            viewer = "・你看得到星盤、指針和發光的光區\n・用數字 0～10 告訴夥伴要轉到哪裡\n・迷霧輪指針會消失，改報「冷」或「熱」\n・追星輪光區會移動，要一直報方向",
            partner = "・你看不到畫面，只能聽夥伴指揮\n・慢慢轉動旋鈕\n・聽到「停」就穩住不要動",
            goal = "共 3 輪：校準、迷霧、追星。每輪有時間限制，時間到該輪重來。" },
        new Page { stepIndex = 3, stageLabel = "第二關", title = "燈籠記憶",
            viewer = "・倒數後燈籠會依序亮起顏色，記住順序唸給夥伴\n・幻影輪：顏色會亂跳，要報「顏色」不是第幾盞\n・倒轉輪：請夥伴「倒著」按回去\n・出現「換夥伴按！」之後才能開始按",
            partner = "・面板上有紅、綠、藍、黃 4 顆按鈕\n・照夥伴唸的順序按，每個顏色有自己的音\n・按錯會閃紅光，同一串重新播放",
            goal = "共 3 輪：記憶、幻影、倒轉。上方小燈會顯示按到第幾個。" },
        new Page { stepIndex = 5, stageLabel = "第三關", title = "暗室符文",
            viewer = "・走到窗邊按 A 鍵拉上所有窗簾，房間變暗後符文才會浮現\n・對照出每個符文的按鍵，唸給夥伴\n・流光輪：符文輪流亮，一次只亮一個\n・亂序輪：照符文下方光點數的順序唸（1 點最先）",
            partner = "・用手遮住光感測器，讓房間變暗（手不能放開）\n・照夥伴唸的在鍵盤輸入\n・打錯按 # 清除重打",
            goal = "共 3 輪：解讀 3 碼、流光 4 碼、亂序 5 碼。輸入過的符文會變金色。" },
        new Page { stepIndex = 7, stageLabel = "第四關", title = "星獸召喚",
            viewer = "・召喚台上會浮出幾隻動物，由左到右告訴夥伴\n・閃金光的石台就是下一隻要收服的\n・剪影輪：只看得到黑影，用形狀描述\n・換位輪：動物會互換位置，永遠先收最左邊",
            partner = "・從動物卡片裡找出對應的那幾張\n・照順序一張一張放到相機前\n・放錯會閃紅光，換成正確的卡片就好",
            goal = "共 3 輪：召喚 3 隻、剪影 4 隻、換位 5 隻。" },
    };

    // ---------- 內部 ----------
    readonly HashSet<int> shown = new HashSet<int>();
    Canvas canvas;
    CanvasGroup group;
    RectTransform panel, button;
    Image buttonGlow;
    Text tLabel, tTitle, tViewer, tPartner, tGoal;
    AudioSource sfx;
    AudioClip openClip, okClip;
    bool open, closing;
    float anim, openedAt;
    int lastStep = int.MinValue;
    Text buttonText;
    Transform book;
    Collider bookCol;
    Page stagePage;
    int bookStep = int.MinValue;
    Vector3 bookPos;

    public static bool IsOpen { get; private set; }
    public static float ClosedAt = -10f;   // 手冊上次關掉的時間（避免同一下 A 鍵又觸發別的東西）

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<StageBriefing>()) return;
        if (!FindFirstObjectByType<GuideManager>()) return;
        new GameObject("StageBriefing (auto)").AddComponent<StageBriefing>();
    }

    void Awake()
    {
        Time.timeScale = 1f;
        IsOpen = false;
    }

    void Start()
    {
        if (!guide) guide = FindFirstObjectByType<GuideManager>();
        if (!font && guide && guide.hintText) font = guide.hintText.font;
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Build();
        canvas.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        Time.timeScale = 1f;
        IsOpen = false;
    }

    void Update()
    {
        if (!guide) return;

        if (!open && guide.Current != lastStep)
        {
            lastStep = guide.Current;
            if (!shown.Contains(lastStep))
            {
                Page p = pages.Find(x => x.stepIndex == lastStep);
                if (p != null) { shown.Add(lastStep); Open(p, false); }
            }
        }
        UpdateBook();
        if (!open) return;

        float dt = Time.unscaledDeltaTime;
        if (!closing)
        {
            anim = Mathf.MoveTowards(anim, 1f, dt / 0.35f);
            float e = 1f - Mathf.Pow(1f - anim, 3f);
            group.alpha = e;
            panel.localScale = Vector3.one * Mathf.Lerp(0.88f, 1f, e);

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            button.localScale = Vector3.one * (1f + 0.03f * pulse);
            buttonGlow.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.25f + 0.35f * pulse);

            if (Time.unscaledTime - openedAt > 0.5f && (ConfirmPressed() || Input.GetKeyDown(bookPadButton) || Input.GetKeyDown(bookKey) || VRPad.BDown)) Confirm();
        }
        else
        {
            anim = Mathf.MoveTowards(anim, 0f, dt / 0.2f);
            group.alpha = anim;
            panel.localScale = Vector3.one * Mathf.Lerp(1.05f, 1f, anim);
            if (anim <= 0f)
            {
                open = closing = false;
                IsOpen = false; ClosedAt = Time.unscaledTime;
                canvas.gameObject.SetActive(false);
                Time.timeScale = 1f;                 // 這時才開始倒數
            }
        }
    }

    bool ConfirmPressed()
    {
        if (VRPad.ADown || Input.GetKeyDown(padButton) || Input.GetKeyDown(KeyCode.Return) ||
            Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)) return true;
        // 滑鼠直接點按鈕（就算場景的 EventSystem 沒設好也能用）
        if (Input.GetMouseButtonDown(0))
        {
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.RectangleContainsScreenPoint(button, Input.mousePosition, cam)) return true;
        }
        return false;
    }

    void Open(Page p, bool again)
    {
        if (buttonText) buttonText.text = (again ? resumeLabel : buttonLabel) + "　A";
        tLabel.text = "—  " + p.stageLabel + "・說明手冊  —";
        tTitle.text = p.title;
        tViewer.text = p.viewer;
        tPartner.text = p.partner;
        tGoal.text = "<color=#FFD152>過關條件</color>　" + p.goal;

        if (canvas.renderMode != RenderMode.ScreenSpaceOverlay && !canvas.worldCamera) canvas.worldCamera = Camera.main;
        canvas.gameObject.SetActive(true);
        group.alpha = 0f;
        anim = 0f; open = true; closing = false; IsOpen = true;
        openedAt = Time.unscaledTime;
        Time.timeScale = 0f;                         // 暫停：關卡、倒數、移動都停住
        if (sfx && openClip) sfx.PlayOneShot(openClip, 0.6f);
    }

    public void Confirm()
    {
        if (!open || closing) return;
        if (Time.unscaledTime - openedAt < 0.5f) return;
        closing = true;
        if (sfx && okClip) sfx.PlayOneShot(okClip, 0.7f);
    }

    // =====================================================
    // 關卡旁邊飄浮的說明書：關卡進行中才出現，按 △ / H 或用滑鼠點它就再打開手冊（並暫停）
    void UpdateBook()
    {
        if (!showBook) return;
        Page p = pages.Find(x => x.stepIndex == guide.Current);
        stagePage = p;
        Transform cam = Camera.main ? Camera.main.transform : null;
        if (p == null || !cam) { if (book) book.gameObject.SetActive(false); return; }
        if (!book) BuildBook();

        // 書固定跟在玩家的右前方：玩家走動、轉頭都會平順地跟上，不會被桌子或牆擋在後面
        Vector3 fwd = cam.forward; fwd.y = 0;
        if (fwd.sqrMagnitude < 0.01f) { fwd = cam.up; fwd.y = 0; }
        fwd.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        Vector3 want = cam.position + fwd * bookForward + side * bookSide + Vector3.up * bookHeight;
        if (bookStep != p.stepIndex && !open) { bookStep = p.stepIndex; bookPos = want; }
        else if ((want - bookPos).sqrMagnitude > 9f) bookPos = want;          // 瞬間移動時直接跳過去
        else bookPos = Vector3.Lerp(bookPos, want, 1f - Mathf.Exp(-bookFollow * Time.unscaledDeltaTime));
        book.gameObject.SetActive(!open && bookStep == p.stepIndex);
        if (open || bookStep != p.stepIndex) return;

        book.position = bookPos + Vector3.up * 0.04f * Mathf.Sin(Time.unscaledTime * 2f);
        Vector3 look = book.position - cam.position;
        if (look.sqrMagnitude > 0.001f) book.rotation = Quaternion.LookRotation(look) * Quaternion.Euler(0, 6f * Mathf.Sin(Time.unscaledTime * 1.2f), 0);

        bool click = false;
        if (Input.GetMouseButtonDown(0) && bookCol)
        {
            RaycastHit hit;
            click = bookCol.Raycast(Camera.main.ScreenPointToRay(Input.mousePosition), out hit, 50f);
        }
        if (VRPad.BDown || Input.GetKeyDown(bookPadButton) || Input.GetKeyDown(bookKey) || click) Open(p, true);
    }

    // 找這一關的機關在哪裡（找不到就用預設值）
    Vector3 StagePosition(int step, Vector3 fallback)
    {
        var kp = FindFirstObjectByType<KnobPuzzle>();
        if (kp && kp.stepIndex == step) return kp.pointerPivot ? kp.pointerPivot.position : kp.transform.position;
        var mp = FindFirstObjectByType<MemoryPuzzle>();
        if (mp && mp.stepIndex == step)
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var o in mp.orbs) if (o) { sum += o.bounds.center; n++; }
            return n > 0 ? sum / n : mp.transform.position;
        }
        var rp = FindFirstObjectByType<RunePuzzle>();
        if (rp && rp.stepIndex == step) return rp.table ? rp.table.transform.position : rp.transform.position;
        var ap = FindFirstObjectByType<AnimalPuzzle>();
        if (ap && ap.stepIndex == step) return ap.transform.position;
        return fallback;
    }

    // 用方塊拼一本精裝書：皮革封面、金邊與徽章、側面看得到書頁，只有很淡的自發光
    void BuildBook()
    {
        book = new GameObject("ManualBook").transform;
        book.SetParent(transform, false);
        book.localScale = Vector3.one * bookSize;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Standard");
        Material cover = Mat(sh, new Color(0.42f, 0.13f, 0.09f), 0.18f);
        Material paper = Mat(sh, new Color(0.90f, 0.84f, 0.68f), 0.12f);
        Material gold = Mat(sh, new Color(1f, 0.78f, 0.22f), 0.45f);

        // 一本闔起來的精裝書，斜斜地飄著：看得到封面、書背和側面的書頁
        var model = new GameObject("Model").transform;
        model.SetParent(book, false);
        model.localRotation = Quaternion.Euler(8f, 32f, -6f);
        Box(model, cover, new Vector3(0, 0, -0.021f), new Vector3(0.150f, 0.210f, 0.008f));        // 封面
        Box(model, cover, new Vector3(0, 0, 0.021f), new Vector3(0.150f, 0.210f, 0.008f));         // 封底
        Box(model, cover, new Vector3(-0.078f, 0, 0), new Vector3(0.010f, 0.210f, 0.050f));        // 書背
        Box(model, paper, new Vector3(0.004f, 0, 0), new Vector3(0.140f, 0.196f, 0.034f));         // 書頁
        // 封面的金色邊框
        Box(model, gold, new Vector3(0, 0.090f, -0.0255f), new Vector3(0.126f, 0.005f, 0.002f));
        Box(model, gold, new Vector3(0, -0.090f, -0.0255f), new Vector3(0.126f, 0.005f, 0.002f));
        Box(model, gold, new Vector3(-0.0605f, 0, -0.0255f), new Vector3(0.005f, 0.185f, 0.002f));
        Box(model, gold, new Vector3(0.0605f, 0, -0.0255f), new Vector3(0.005f, 0.185f, 0.002f));
        // 封面中間的菱形徽章
        var gem = new GameObject("Emblem").transform;
        gem.SetParent(model, false);
        gem.localPosition = new Vector3(0, 0.012f, -0.0255f);
        gem.localRotation = Quaternion.Euler(0, 0, 45f);
        Box(gem, gold, Vector3.zero, new Vector3(0.045f, 0.045f, 0.003f));
        Box(model, gold, new Vector3(0, -0.055f, -0.0255f), new Vector3(0.07f, 0.005f, 0.002f));
        // 書背上的兩條金線
        Box(model, gold, new Vector3(-0.0835f, 0.065f, 0), new Vector3(0.002f, 0.006f, 0.050f));
        Box(model, gold, new Vector3(-0.0835f, -0.065f, 0), new Vector3(0.002f, 0.006f, 0.050f));

        var lg = new GameObject("BookLight");
        lg.transform.SetParent(book, false);
        lg.transform.localPosition = new Vector3(0, 0, -0.2f);
        var li = lg.AddComponent<Light>();
        li.type = LightType.Point; li.color = new Color(1f, 0.9f, 0.7f); li.range = 0.6f; li.intensity = 0.35f;

        var tg = new GameObject("Caption");
        tg.transform.SetParent(book, false);
        tg.transform.localPosition = new Vector3(0, -0.135f, -0.03f);
        var tm = tg.AddComponent<TextMesh>();
        tm.font = font; tm.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        tm.fontSize = 56; tm.characterSize = 0.0075f; tm.richText = true;
        tm.anchor = TextAnchor.UpperCenter; tm.alignment = TextAlignment.Center;
        tm.color = new Color(1f, 0.9f, 0.6f);
        tm.text = bookCaption;

        var bc = book.gameObject.AddComponent<BoxCollider>();
        bc.size = new Vector3(0.32f, 0.40f, 0.12f); bc.center = new Vector3(0, -0.05f, 0); bc.isTrigger = true;
        bookCol = bc;
        book.gameObject.SetActive(false);
    }

    static Material Mat(Shader sh, Color c, float glowAmount)
    {
        var m = new Material(sh);
        m.color = c;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", c * glowAmount);
        return m;
    }

    static void Box(Transform parent, Material mat, Vector3 pos, Vector3 size)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var col = g.GetComponent<Collider>(); if (col) Destroy(col);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos; g.transform.localScale = size;
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // =====================================================
    // 畫面（全部用程式產生）
    void Build()
    {
        var cgo = new GameObject("BriefingCanvas", typeof(RectTransform));
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        bool vr = UnityEngine.XR.XRSettings.isDeviceActive;
        if (vr)
        {
            // 有戴頭盔：畫面固定在眼前 0.6 公尺
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 0.6f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        cgo.AddComponent<GraphicRaycaster>();
        // VR 控制器射線要能點到 UI（有裝 XR Interaction Toolkit 才會加）
        var tracked = System.Type.GetType("UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster, Unity.XR.Interaction.Toolkit");
        if (tracked != null) cgo.AddComponent(tracked);
        group = cgo.AddComponent<CanvasGroup>();

        if (!FindFirstObjectByType<EventSystem>())
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            es.transform.SetParent(transform, false);
        }

        Sprite fill = Rounded(64, 18, 0);
        Sprite ring = Rounded(64, 18, 3);
        Sprite fade = FadeSprite();

        // 背景變暗
        var dim = Img("Dim", cgo.transform, null, new Color(0, 0, 0, dimAmount), Vector2.zero, Vector2.zero);
        dim.rectTransform.anchorMin = Vector2.zero; dim.rectTransform.anchorMax = Vector2.one;
        dim.raycastTarget = true;

        // 手冊本體
        var pImg = Img("Panel", cgo.transform, fill, panelColor, Vector2.zero, new Vector2(1320, 800));
        panel = pImg.rectTransform;
        Img("Border", panel, ring, goldColor, Vector2.zero, new Vector2(1320, 800));
        Img("BorderInner", panel, ring, new Color(goldColor.r, goldColor.g, goldColor.b, 0.3f), Vector2.zero, new Vector2(1292, 772));

        tLabel = Txt("Label", panel, 30, new Color(goldColor.r, goldColor.g, goldColor.b, 0.85f), TextAnchor.MiddleCenter, new Vector2(0, 335), new Vector2(1200, 50));
        tTitle = Txt("Title", panel, 78, Color.white, TextAnchor.MiddleCenter, new Vector2(0, 262), new Vector2(1200, 110));
        tTitle.fontStyle = FontStyle.Bold;
        var grad = tTitle.gameObject.AddComponent<CelebrationGradient>();
        grad.top = new Color(1f, 0.97f, 0.72f); grad.bottom = new Color(1f, 0.70f, 0.18f);
        var sh = tTitle.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.6f); sh.effectDistance = new Vector2(0, -5);
        Img("Divider", panel, fade, goldColor, new Vector2(0, 198), new Vector2(980, 3));

        tViewer = Card(panel, fill, ring, viewerHeader, new Vector2(-312, 15));
        tPartner = Card(panel, fill, ring, partnerHeader, new Vector2(312, 15));

        Img("GoalBar", panel, fill, new Color(goldColor.r, goldColor.g, goldColor.b, 0.10f), new Vector2(0, -205), new Vector2(1214, 78));
        tGoal = Txt("Goal", panel, 28, bodyColor, TextAnchor.MiddleCenter, new Vector2(0, -205), new Vector2(1170, 70));

        Txt("Hint", panel, 22, new Color(bodyColor.r, bodyColor.g, bodyColor.b, 0.6f), TextAnchor.MiddleLeft, new Vector2(-190, -318), new Vector2(820, 40)).text = hintLine;

        // 右下角確認鍵
        buttonGlow = Img("ButtonGlow", panel, fill, goldColor, new Vector2(452, -318), new Vector2(324, 104));
        var bImg = Img("ConfirmButton", panel, fill, goldColor, new Vector2(452, -318), new Vector2(300, 80));
        bImg.raycastTarget = true;
        button = bImg.rectTransform;
        var b = bImg.gameObject.AddComponent<Button>();
        b.targetGraphic = bImg;
        b.onClick.AddListener(Confirm);
        var bt = Txt("Text", button, 36, new Color(0.16f, 0.09f, 0.02f), TextAnchor.MiddleCenter, Vector2.zero, new Vector2(300, 80));
        bt.fontStyle = FontStyle.Bold;
        bt.text = buttonLabel + "　A";
        buttonText = bt;
        buttonGlow.rectTransform.SetParent(button, true);
        buttonGlow.rectTransform.SetAsFirstSibling();

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false; sfx.spatialBlend = 0f;
        sfx.ignoreListenerPause = true;
        openClip = Tone(new[] { 392f, 587.3f }, 0.5f, 7f);
        okClip = Tone(new[] { 659.3f, 987.8f, 1318.5f }, 0.6f, 6f);
    }

    Text Card(Transform parent, Sprite fill, Sprite ring, string header, Vector2 pos)
    {
        var c = Img("Card", parent, fill, new Color(1, 1, 1, 0.055f), pos, new Vector2(590, 330));
        Img("CardBorder", c.transform, ring, new Color(goldColor.r, goldColor.g, goldColor.b, 0.35f), Vector2.zero, new Vector2(590, 330));
        var h = Txt("Header", c.transform, 34, goldColor, TextAnchor.MiddleLeft, new Vector2(0, 122), new Vector2(530, 50));
        h.fontStyle = FontStyle.Bold; h.text = header;
        Img("HeaderLine", c.transform, null, new Color(goldColor.r, goldColor.g, goldColor.b, 0.35f), new Vector2(0, 92), new Vector2(530, 2));
        var body = Txt("Body", c.transform, 28, bodyColor, TextAnchor.UpperLeft, new Vector2(0, -42), new Vector2(530, 240));
        body.lineSpacing = 1.3f;
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        return body;
    }

    Image Img(string name, Transform parent, Sprite sprite, Color color, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.sprite = sprite; img.color = color; img.raycastTarget = false;
        if (sprite && sprite.border.sqrMagnitude > 0) img.type = Image.Type.Sliced;
        return img;
    }

    Text Txt(string name, Transform parent, int size, Color color, TextAnchor anchor, Vector2 pos, Vector2 box)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos; rt.sizeDelta = box;
        var t = go.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.color = color; t.alignment = anchor;
        t.supportRichText = true; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    // 圓角矩形（border = 0 實心；> 0 只畫外框），可九宮格拉伸
    static Sprite Rounded(int size, int radius, int border)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[size * size];
        float half = size / 2f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float qx = Mathf.Abs(x + .5f - half) - (half - radius);
                float qy = Mathf.Abs(y + .5f - half) - (half - radius);
                float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude;
                float inside = Mathf.Min(Mathf.Max(qx, qy), 0);
                float edge = radius - (outside + inside);              // 離邊緣多遠（往內為正）
                float a = Mathf.Clamp01(edge);
                if (border > 0) a *= Mathf.Clamp01(border - edge + 1f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        float bd = radius + 2;
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(bd, bd, bd, bd));
    }

    static Sprite FadeSprite()
    {
        int w = 128;
        var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[w];
        for (int x = 0; x < w; x++)
        {
            float u = (x + .5f) / w;
            float a = Mathf.SmoothStep(0, 1, Mathf.Min(u, 1f - u) / 0.35f);
            px[x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(.5f, .5f), 100f);
    }

    static AudioClip Tone(float[] freqs, float len, float decay)
    {
        int sr = 44100, n = (int)(sr * len);
        var d = new float[n];
        for (int k = 0; k < freqs.Length; k++)
        {
            int start = (int)(sr * 0.07f * k);
            for (int i = start; i < n; i++)
            {
                float t = (float)(i - start) / sr;
                d[i] += Mathf.Sin(2f * Mathf.PI * freqs[k] * t) * Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * decay) * 0.25f;
            }
        }
        var clip = AudioClip.Create("BriefingTone", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
