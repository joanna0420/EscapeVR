using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 「時間到」失敗畫面 ＋ 重玩功能。不用放進場景：場景裡有 GameTimer，按 Play 就會自動出現。
//
// ・時間到：畫面變暗變紅、「時間到」大字落下、顯示解開了幾道封印，
//           幾秒後出現「按下【開始按鈕】重新挑戰」
// ・逃脫成功：恭喜畫面出現幾秒後，底部出現「按下【開始按鈕】再玩一次」
// ・按 Arduino 面板的開始按鈕（或鍵盤 Enter）就重新載入場景，回到開場畫面，不用重開 Unity
//
// 依賴：新版 GameTimer（restartPressed、TimeUp）、Celebration.cs 裡的 CelebrationGradient。
public class GameOver : MonoBehaviour
{
    public string failTitle = "時間到";
    public string failSub = "封印沒能解開，密室的門永遠關上了……";
    public string failPrompt = "請操作 Arduino 面板的夥伴　按下【開始按鈕】重新挑戰";
    public string winPrompt = "按下【開始按鈕】再玩一次";
    [Tooltip("失敗畫面出現幾秒後才能按開始鈕重玩")]
    public float failArmTime = 3f;
    [Tooltip("逃脫成功幾秒後才出現再玩一次的提示")]
    public float winArmTime = 8f;
    [Range(0, 1)] public float volume = 0.6f;

    GameTimer timer;
    GuideManager guide;
    Font font;
    Canvas canvas;
    CanvasGroup failGroup, promptGroup, winGroup;
    RectTransform title;
    Image[] pips;
    AudioSource src;

    [HideInInspector] public bool hideWinPrompt;   // 排行榜出現後，舊的「再玩一次」提示就不用了
    bool failed, won, armed, reloading;
    float t;

    // ---------- 自動生成（重新載入場景後也要再生一次，連同其他自動生成的東西）----------
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Spawn();
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m)
    {
        Time.timeScale = 1f;
        Spawn();
    }

    // 重新載入後，黑幕和聲音慢慢回來
    static float fadeLeft; static Image fade;

    static void Spawn()
    {
        if (!FindFirstObjectByType<GameTimer>()) return;
        if (!FindFirstObjectByType<GameOver>()) new GameObject("GameOver (auto)").AddComponent<GameOver>();
        if (!FindFirstObjectByType<TitleScreen>()) new GameObject("TitleScreen (auto)").AddComponent<TitleScreen>();
        if (!FindFirstObjectByType<Leaderboard>()) new GameObject("Leaderboard (auto)").AddComponent<Leaderboard>();
        if (!FindFirstObjectByType<HintSystem>() && FindFirstObjectByType<GuideManager>())
            new GameObject("HintSystem (auto)").AddComponent<HintSystem>();
        if (!FindFirstObjectByType<BackgroundMusic>()) new GameObject("BackgroundMusic (auto)").AddComponent<BackgroundMusic>();
        if (!FindFirstObjectByType<StageBriefing>() && FindFirstObjectByType<GuideManager>())
            new GameObject("StageBriefing (auto)").AddComponent<StageBriefing>();
    }

    void Start()
    {
        timer = FindFirstObjectByType<GameTimer>();
        guide = FindFirstObjectByType<GuideManager>();
        if (guide && guide.hintText) font = guide.hintText.font;
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 0f; src.ignoreListenerPause = true;
        Build();
    }

    void LateUpdate()
    {
        if (reloading || !fade) return;
        fadeLeft -= Time.unscaledDeltaTime;
        float a = Mathf.Clamp01(fadeLeft / 0.6f);
        fade.color = new Color(0, 0, 0, a);
        AudioListener.volume = 1f - a;
        if (fadeLeft <= 0f) { Destroy(fade.canvas.gameObject); fade = null; AudioListener.volume = 1f; }
    }

    void Update()
    {
        if (!timer || reloading) return;
        float dt = Time.unscaledDeltaTime;

        bool escaped = guide && guide.steps != null && guide.Current >= guide.steps.Length;

        if (!failed && !won)
        {
            timer.restartPressed = false;                 // 還沒結束，開始鈕不算重玩
            if (timer.TimeUp) { failed = true; t = 0; StartFail(); }
            else if (escaped) { won = true; t = 0; }
            return;
        }

        t += dt;

        if (failed)
        {
            failGroup.alpha = Mathf.Clamp01(t / 1.2f);
            // 大字從上面落下、稍微彈一下
            float k = Mathf.Clamp01((t - 0.5f) / 0.7f);
            float drop = 1f - k; drop = drop * drop;
            title.anchoredPosition = new Vector2(0, 150 + 500 * drop);
            title.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(k * Mathf.PI) * (1f - k));
            title.GetComponent<Text>().color = new Color(1, 1, 1, Mathf.Clamp01((t - 0.5f) / 0.3f));

            armed = t >= failArmTime;
            promptGroup.alpha = armed ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 3f) : 0f;
        }
        else
        {
            // 排行榜出現後，開始鈕馬上就能重玩（排行榜上寫著「也可以按面板的開始按鈕」）
            armed = hideWinPrompt ? t >= 4f : t >= winArmTime;
            winGroup.alpha = hideWinPrompt ? 0f : armed ? Mathf.Clamp01((t - winArmTime) / 0.8f) * (0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 3f)) : 0f;
        }

        if (!armed) { timer.restartPressed = false; return; }
        if (timer.restartPressed) { timer.restartPressed = false; StartCoroutine(Reload()); }
    }

    void StartFail()
    {
        canvas.gameObject.SetActive(true);
        failGroup.gameObject.SetActive(true);

        // 解開了幾道封印（每一關是兩步：說明 → 完成）
        int solved = guide ? Mathf.Clamp(guide.Current / 2, 0, pips.Length) : 0;
        for (int i = 0; i < pips.Length; i++)
            pips[i].color = i < solved ? new Color(1f, 0.82f, 0.35f) : new Color(1f, 1f, 1f, 0.14f);
        if (sealText) sealText.text = "解開了 " + solved + " / " + pips.Length + " 道封印";

        if (guide && guide.hintText) guide.hintText.text = "";
        src.PlayOneShot(MakeToll(), volume);
    }

    // 給排行榜的「再玩一次」按鈕用
    public void RestartNow() { if (!reloading) StartCoroutine(Reload()); }

    IEnumerator Reload()
    {
        reloading = true;
        // 畫面先全黑再重新載入（黑幕放在最上層，排行榜也會被蓋住）
        var bgo = new GameObject("ReloadFade", typeof(RectTransform));
        DontDestroyOnLoad(bgo);
        var bc = bgo.AddComponent<Canvas>();
        bc.renderMode = RenderMode.ScreenSpaceOverlay;
        bc.sortingOrder = 2000;
        var black = MakeImage("Black", bgo.transform, Color.clear);
        Stretch(black.rectTransform);
        float a = 0;
        while (a < 1f)
        {
            a += Time.unscaledDeltaTime / 0.5f;
            black.color = new Color(0, 0, 0, a);
            AudioListener.volume = 1f - a;              // 聲音一起淡出
            yield return null;
        }

        Time.timeScale = 1f;
        fadeLeft = 0.6f; fade = black;
        var scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(scene.buildIndex);
#endif
    }

    // =====================================================
    // 畫面
    Text sealText;

    void Build()
    {
        var cgo = new GameObject("GameOverCanvas", typeof(RectTransform));
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        if (UnityEngine.XR.XRSettings.isDeviceActive && Camera.main)
        {
            VRPanel.Make(canvas, 1.8f, 2.0f);
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 700;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // ---- 失敗畫面 ----
        var fail = new GameObject("Fail", typeof(RectTransform));
        fail.transform.SetParent(cgo.transform, false);
        Stretch((RectTransform)fail.transform);
        failGroup = fail.AddComponent<CanvasGroup>();
        failGroup.alpha = 0; failGroup.blocksRaycasts = false;

        var dim = MakeImage("Dim", fail.transform, new Color(0.03f, 0f, 0.01f, 0.88f));
        Stretch(dim.rectTransform);

        // 四周暗紅色的暈影
        var vig = MakeImage("Vignette", fail.transform, new Color(0.75f, 0.05f, 0.05f, 0.55f));
        vig.sprite = MakeVignette();
        Stretch(vig.rectTransform);

        // 中央橫帶
        var band = MakeImage("Band", fail.transform, new Color(0f, 0f, 0f, 0.55f));
        band.rectTransform.anchorMin = new Vector2(0, 0.5f); band.rectTransform.anchorMax = new Vector2(1, 0.5f);
        band.rectTransform.sizeDelta = new Vector2(0, 420); band.rectTransform.anchoredPosition = new Vector2(0, 90);
        MakeLine(fail.transform, 300);
        MakeLine(fail.transform, -120);

        var tt = MakeText("Title", fail.transform, failTitle, 210, FontStyle.Bold, new Vector2(1600, 300));
        title = tt.rectTransform; title.anchoredPosition = new Vector2(0, 150);
        var grad = tt.gameObject.AddComponent<CelebrationGradient>();
        grad.top = new Color(1f, 0.86f, 0.8f); grad.bottom = new Color(0.85f, 0.1f, 0.08f);
        var ol = tt.gameObject.AddComponent<Outline>();
        ol.effectColor = new Color(0.2f, 0f, 0f, 0.9f); ol.effectDistance = new Vector2(4, -4);

        var sub = MakeText("Sub", fail.transform, failSub, 46, FontStyle.Normal, new Vector2(1600, 80));
        sub.rectTransform.anchoredPosition = new Vector2(0, -40);
        sub.color = new Color(1f, 0.82f, 0.78f, 0.95f);

        // 四道封印的小燈
        pips = new Image[4];
        Sprite dot = MakeDot();
        for (int i = 0; i < 4; i++)
        {
            var p = MakeImage("Seal" + i, fail.transform, Color.white);
            p.sprite = dot;
            p.rectTransform.sizeDelta = new Vector2(54, 54);
            p.rectTransform.anchoredPosition = new Vector2((i - 1.5f) * 90f, -190);
            pips[i] = p;
        }
        sealText = MakeText("SealText", fail.transform, "", 38, FontStyle.Normal, new Vector2(1200, 60));
        sealText.rectTransform.anchoredPosition = new Vector2(0, -260);
        sealText.color = new Color(1f, 0.9f, 0.7f, 0.9f);

        var pr = MakeText("Prompt", fail.transform, failPrompt, 44, FontStyle.Bold, new Vector2(1700, 80));
        pr.rectTransform.anchoredPosition = new Vector2(0, -400);
        pr.color = new Color(1f, 0.85f, 0.4f);
        pr.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
        promptGroup = pr.gameObject.AddComponent<CanvasGroup>();
        promptGroup.alpha = 0;
        fail.SetActive(false);

        // ---- 逃脫成功後「再玩一次」的提示（疊在恭喜畫面最下面）----
        var wp = MakeText("WinPrompt", cgo.transform, winPrompt, 40, FontStyle.Bold, new Vector2(1700, 70));
        wp.rectTransform.anchorMin = wp.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        wp.rectTransform.anchoredPosition = new Vector2(0, 70);
        wp.color = new Color(1f, 0.92f, 0.6f);
        wp.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.85f);
        winGroup = wp.gameObject.AddComponent<CanvasGroup>();
        winGroup.alpha = 0; winGroup.blocksRaycasts = false;
    }

    void MakeLine(Transform parent, float y)
    {
        var l = MakeImage("Line", parent, new Color(0.9f, 0.25f, 0.2f, 0.8f));
        l.rectTransform.anchorMin = new Vector2(0.12f, 0.5f); l.rectTransform.anchorMax = new Vector2(0.88f, 0.5f);
        l.rectTransform.sizeDelta = new Vector2(0, 3); l.rectTransform.anchoredPosition = new Vector2(0, y);
    }

    Image MakeImage(string name, Transform parent, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = c; img.raycastTarget = false;
        return img;
    }

    Text MakeText(string name, Transform parent, string s, int size, FontStyle style, Vector2 box)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var tx = go.AddComponent<Text>();
        tx.font = font; tx.text = s; tx.fontSize = size; tx.fontStyle = style;
        tx.alignment = TextAnchor.MiddleCenter; tx.color = Color.white; tx.raycastTarget = false;
        tx.horizontalOverflow = HorizontalWrapMode.Overflow; tx.verticalOverflow = VerticalWrapMode.Overflow;
        tx.rectTransform.sizeDelta = box;
        return tx;
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
    }

    static Sprite MakeVignette()
    {
        int s = 128;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s - 0.5f, v = (y + 0.5f) / s - 0.5f;
                float d = Mathf.Sqrt(u * u + v * v) * 2f;
                float a = Mathf.Clamp01((d - 0.55f) / 0.75f);
                tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
    }

    static Sprite MakeDot()
    {
        int s = 64;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s - 0.5f, v = (y + 0.5f) / s - 0.5f;
                float d = Mathf.Sqrt(u * u + v * v) * 2f;
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1f - d) / 0.12f)));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f));
    }

    // 失敗的聲音：三下往下沉的低鐘聲
    static AudioClip MakeToll()
    {
        int sr = 22050; float len = 3.6f;
        int n = (int)(sr * len);
        var d = new float[n];
        float[] f = { 196f, 164.81f, 110f };
        for (int k = 0; k < f.Length; k++)
        {
            int s0 = (int)(sr * 0.75f * k);
            for (int i = s0; i < n; i++)
            {
                float tt = (float)(i - s0) / sr;
                float env = Mathf.Min(1f, tt * 80f) * Mathf.Exp(-tt * 1.6f);
                float w = 2f * Mathf.PI * f[k] * tt;
                d[i] += (Mathf.Sin(w) + 0.5f * Mathf.Sin(w * 2.01f) * Mathf.Exp(-tt * 3f) + 0.25f * Mathf.Sin(w * 2.99f) * Mathf.Exp(-tt * 5f)
                         + 0.6f * Mathf.Sin(w * 0.5f)) * env * 0.22f;
            }
        }
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(d[i], -1f, 1f);
        var clip = AudioClip.Create("TimeUpToll", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
