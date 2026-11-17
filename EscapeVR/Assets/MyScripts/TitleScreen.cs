using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

// 遊戲開場畫面：昏暗的密室氣氛 + 前情故事（打字機效果）+ 低沉環境音與心跳聲，
// 最下面提示「請操作 Arduino 面板的夥伴按下開始按鈕」。
// 開始的判斷沿用 GameTimer（實體開始鈕或鍵盤 Enter），這裡只負責畫面，開始後自動淡出。
//
// 不用手動放進場景：場景裡有 GameTimer，按 Play 就會自動出現。
// 想改故事文字：建一個空物件掛上這個腳本，在 Inspector 改。
public class TitleScreen : MonoBehaviour
{
    public string title = "虛實之鑰";
    public string subtitle = "VR 與實體協作的非對稱密室逃脫";
    [TextArea(6, 12)]
    public string story =
        "傳說，魔法師艾爾德離開小屋之前，把唯一的鑰匙鎖進了寶箱，\n" +
        "並在屋裡留下四道封印。\n\n" +
        "你醒來時，門已經被一把金色的大鎖鎖死。\n" +
        "你看得見封印，卻碰不到機關；\n" +
        "牆外的夥伴摸得到機關，卻看不見封印。\n\n" +
        "只有把看到的說出來，兩個人才能一起解開它。\n" +
        "十分鐘後，小屋將永遠封閉。";
    public string startLine = "請操作 Arduino 面板的夥伴　按下【開始按鈕】";
    public string startNote = "看畫面的人請等待。按下的那一刻，10 分鐘倒數開始。";

    public Font font;
    public GameTimer gameTimer;
    public Color goldColor = new Color(1f, 0.82f, 0.32f);
    public Color textColor = new Color(0.90f, 0.87f, 0.78f);
    [Tooltip("背景多黑：1 = 完全看不到房間")]
    [Range(0.6f, 1f)] public float darkness = 0.94f;
    [Tooltip("每秒打出幾個字")]
    public float typeSpeed = 16f;
    [Range(0, 1)] public float ambienceVolume = 0.45f;
    [Range(0, 1)] public float typeVolume = 0.12f;

    Canvas canvas;
    CanvasGroup group;
    Text storyText;
    RectTransform startBox, rays, keyhole;
    Image startRing, keyholeImg, raysImg, glowImg;
    readonly List<RectTransform> dust = new List<RectTransform>();
    readonly List<Vector3> dustData = new List<Vector3>();   // x 基準、速度、相位
    AudioSource drone, sfx;
    AudioClip tickClip, startClip;
    GamepadMove[] movers;
    float typed, t, fade = 1f;
    int cur;
    Image lineImg;
    readonly List<Text> seq = new List<Text>();
    readonly List<string> seqText = new List<string>();
    readonly List<float> seqSpeed = new List<float>();
    readonly List<float> seqPause = new List<float>();
    int shownChars;
    bool started;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<TitleScreen>()) return;
        if (!FindFirstObjectByType<GameTimer>()) return;
        new GameObject("TitleScreen (auto)").AddComponent<TitleScreen>();
    }

    void Start()
    {
        if (!gameTimer) gameTimer = FindFirstObjectByType<GameTimer>();
        movers = FindObjectsByType<GamepadMove>(FindObjectsSortMode.None);
        if (!font)
        {
            var g = FindFirstObjectByType<GuideManager>();
            if (g && g.hintText) font = g.hintText.font;
        }
        if (!font && gameTimer && gameTimer.timerText) font = gameTimer.timerText.font;
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        Build();

        drone = gameObject.AddComponent<AudioSource>();
        drone.clip = MakeAmbience(); drone.loop = true; drone.spatialBlend = 0f;
        drone.volume = ambienceVolume; drone.Play();
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false; sfx.spatialBlend = 0f;
        tickClip = MakeTick();
        startClip = MakeStartSound();
    }

    bool GameStarted()
    {
        // GameTimer 開始後會解鎖移動，計時文字也會變成 mm:ss
        foreach (var m in movers) if (m && m.enabled) return true;
        if (gameTimer && gameTimer.timerText && Regex.IsMatch(gameTimer.timerText.text, @"^\d\d:\d\d$")) return true;
        return false;
    }

    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        t += dt;

        if (!started && t > 0.3f && GameStarted())
        {
            started = true;
            sfx.PlayOneShot(startClip, 0.9f);
        }

        if (started)
        {
            fade = Mathf.MoveTowards(fade, 0f, dt / 1.2f);
            group.alpha = fade;
            drone.volume = ambienceVolume * fade;
            if (fade <= 0f) { drone.Stop(); Destroy(gameObject, 2f); canvas.gameObject.SetActive(false); enabled = false; }
            return;
        }

        // 打字機：標題 → 副標 → 故事 → 開始提示 → 小字，依序一個字一個字打出來
        if (t > 0.8f && cur < seq.Count)
        {
            string full = seqText[cur];
            typed += typeSpeed * seqSpeed[cur] * dt;
            int n = Mathf.Min(full.Length, Mathf.FloorToInt(typed));
            if (n > shownChars)
            {
                char c = full[n - 1];
                if (!char.IsWhiteSpace(c)) sfx.PlayOneShot(tickClip, typeVolume * (cur == 0 ? 2.5f : 1f));
                if (c == '。' || c == '，' || c == '；') typed -= c == '。' ? 6f : 3f;   // 標點停頓一下
                shownChars = n;
                seq[cur].text = full.Substring(0, n);
            }
            if (shownChars >= full.Length && typed >= full.Length + seqPause[cur] * typeSpeed * seqSpeed[cur])
            {
                cur++; typed = 0; shownChars = 0;
            }
        }
        lineImg.color = new Color(goldColor.r, goldColor.g, goldColor.b, Mathf.MoveTowards(lineImg.color.a, cur >= 2 ? 1f : 0f, dt * 2f));

        // 燭光般的閃爍
        float flick = 0.85f + 0.15f * Mathf.PerlinNoise(t * 3.1f, 0.5f) - 0.06f * Mathf.PerlinNoise(t * 11f, 4f);
        keyholeImg.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.20f * flick);
        glowImg.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.16f * flick);
        raysImg.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.10f * flick);
        rays.localEulerAngles = new Vector3(0, 0, t * 4f);

        // 開始提示：故事打完後出現，呼吸發光
        bool ready = cur >= seq.Count;
        var sg = startBox.GetComponent<CanvasGroup>();
        sg.alpha = Mathf.MoveTowards(sg.alpha, cur >= 3 ? 1f : 0f, dt * 2f);
        float pulse = 0.5f + 0.5f * Mathf.Sin(t * 3f);
        startRing.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.45f + 0.55f * pulse);
        startBox.localScale = Vector3.one * (1f + (ready ? 0.02f * pulse : 0f));

        // 飄浮的灰塵
        for (int i = 0; i < dust.Count; i++)
        {
            Vector3 d = dustData[i];
            Vector2 p = dust[i].anchoredPosition;
            p.y += d.y * dt;
            if (p.y > 580f) p.y = -580f;
            p.x = d.x + 26f * Mathf.Sin(t * 0.5f + d.z);
            dust[i].anchoredPosition = p;
        }
    }

    // =====================================================
    void Build()
    {
        var cgo = new GameObject("TitleCanvas", typeof(RectTransform));
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        if (UnityEngine.XR.XRSettings.isDeviceActive)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 0.6f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 600;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        group = cgo.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;

        Sprite soft = MakeSprite(128, 128, (u, v) => { float k = Mathf.Clamp01(1f - Radius(u, v)); return k * k; });
        Sprite vignette = MakeSprite(128, 128, (u, v) => Mathf.SmoothStep(0f, 1f, (Radius(u, v) - 0.45f) / 0.75f));
        Sprite fadeLine = MakeSprite(256, 1, (u, v) => Mathf.SmoothStep(0, 1, Mathf.Min(u, 1f - u) / 0.3f));
        Sprite burst = MakeSprite(256, 256, (u, v) =>
        {
            float r = Radius(u, v), ang = Mathf.Atan2(v - .5f, u - .5f);
            float s = 0.5f + 0.5f * Mathf.Cos(ang * 9f);
            return Mathf.Pow(s, 5f) * Mathf.Pow(Mathf.Clamp01(1f - r), 1.1f) * Mathf.Clamp01(r / 0.15f);
        });
        Sprite hole = MakeSprite(256, 256, (u, v) =>
        {
            // 鑰匙孔：上面一個圓，下面一個往下變寬的梯形
            float cx = u - 0.5f, cy = v - 0.64f;
            float circle = (0.17f - Mathf.Sqrt(cx * cx + cy * cy)) * 60f;
            float k = Mathf.InverseLerp(0.64f, 0.14f, v);
            float half = Mathf.Lerp(0.055f, 0.15f, k);
            float body = (v < 0.64f && v > 0.14f) ? (half - Mathf.Abs(cx)) * 60f : -1f;
            return Mathf.Clamp01(Mathf.Max(circle, body));
        });
        Sprite fill = Rounded(64, 26, 0), ring = Rounded(64, 26, 3);

        // 背景：幾乎全黑、四角更暗
        Image bg = Img("Dark", cgo.transform, null, new Color(0.025f, 0.02f, 0.045f, darkness), Vector2.zero, Vector2.zero);
        Stretch(bg);
        // 鑰匙孔透進來的光
        raysImg = Img("Rays", cgo.transform, burst, goldColor, new Vector2(0, 40), new Vector2(2000, 2000));
        rays = raysImg.rectTransform;
        glowImg = Img("Glow", cgo.transform, soft, goldColor, new Vector2(0, 40), new Vector2(1300, 1300));
        keyholeImg = Img("Keyhole", cgo.transform, hole, goldColor, new Vector2(0, 10), new Vector2(760, 760));
        keyhole = keyholeImg.rectTransform;

        for (int i = 0; i < 46; i++)
        {
            float sz = Random.Range(5f, 16f);
            float x = Random.Range(-940f, 940f);
            Image d = Img("Dust", cgo.transform, soft, new Color(1f, 0.92f, 0.7f, Random.Range(0.10f, 0.38f)),
                          new Vector2(x, Random.Range(-560f, 560f)), new Vector2(sz, sz));
            dust.Add(d.rectTransform);
            dustData.Add(new Vector3(x, Random.Range(8f, 30f), Random.Range(0f, 6.28f)));
        }
        Image vg = Img("Vignette", cgo.transform, vignette, new Color(0, 0, 0, 0.95f), Vector2.zero, Vector2.zero);
        Stretch(vg);

        // 標題
        Text tt = Txt("Title", cgo.transform, 150, Color.white, TextAnchor.MiddleCenter, new Vector2(0, 372), new Vector2(1700, 200));
        tt.fontStyle = FontStyle.Bold;
        AddSeq(tt, title, 0.22f, 0.5f);
        var grad = tt.gameObject.AddComponent<CelebrationGradient>();
        grad.top = new Color(1f, 0.97f, 0.75f); grad.bottom = new Color(0.95f, 0.60f, 0.12f);
        var ol = tt.gameObject.AddComponent<Outline>();
        ol.effectColor = new Color(0.25f, 0.10f, 0f, 0.9f); ol.effectDistance = new Vector2(3, -3);
        var sh = tt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.8f); sh.effectDistance = new Vector2(0, -10);
        AddSeq(Txt("Subtitle", cgo.transform, 36, new Color(goldColor.r, goldColor.g, goldColor.b, 0.85f), TextAnchor.MiddleCenter,
            new Vector2(0, 258), new Vector2(1700, 60)), subtitle, 1.4f, 0.5f);
        lineImg = Img("Line", cgo.transform, fadeLine, new Color(goldColor.r, goldColor.g, goldColor.b, 0f), new Vector2(0, 214), new Vector2(900, 3));

        // 故事
        storyText = Txt("Story", cgo.transform, 34, textColor, TextAnchor.UpperCenter, new Vector2(0, -60), new Vector2(1400, 480));
        storyText.lineSpacing = 1.35f;
        var so = storyText.gameObject.AddComponent<Shadow>();
        so.effectColor = new Color(0, 0, 0, 0.9f); so.effectDistance = new Vector2(2, -2);
        AddSeq(storyText, story, 1f, 0.6f);

        // 開始提示
        Image box = Img("StartBox", cgo.transform, fill, new Color(0.09f, 0.06f, 0.03f, 0.88f), new Vector2(0, -400), new Vector2(1180, 104));
        startBox = box.rectTransform;
        box.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
        startRing = Img("Ring", startBox, ring, goldColor, Vector2.zero, new Vector2(1180, 104));
        Text st = Txt("StartText", startBox, 44, goldColor, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1150, 100));
        st.fontStyle = FontStyle.Bold;
        AddSeq(st, startLine, 1.2f, 0.3f);
        AddSeq(Txt("StartNote", cgo.transform, 26, new Color(textColor.r, textColor.g, textColor.b, 0.65f), TextAnchor.MiddleCenter,
            new Vector2(0, -486), new Vector2(1500, 40)), startNote, 1.6f, 0f);
    }

    // 加入打字順序：speed 是相對 Type Speed 的倍率，pause 是打完後停幾秒
    void AddSeq(Text x, string full, float speed, float pause)
    {
        x.text = "";
        seq.Add(x); seqText.Add(full ?? ""); seqSpeed.Add(speed); seqPause.Add(pause);
    }

    static void Stretch(Image img)
    {
        img.rectTransform.anchorMin = Vector2.zero; img.rectTransform.anchorMax = Vector2.one;
        img.rectTransform.sizeDelta = Vector2.zero; img.rectTransform.anchoredPosition = Vector2.zero;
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
        var x = go.AddComponent<Text>();
        x.font = font; x.fontSize = size; x.color = color; x.alignment = anchor;
        x.supportRichText = true; x.raycastTarget = false;
        x.horizontalOverflow = HorizontalWrapMode.Overflow;
        x.verticalOverflow = VerticalWrapMode.Overflow;
        return x;
    }

    static float Radius(float u, float v) { return Mathf.Sqrt((u - .5f) * (u - .5f) + (v - .5f) * (v - .5f)) * 2f; }

    static Sprite MakeSprite(int w, int h, System.Func<float, float, float> alpha)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha((x + .5f) / w, (y + .5f) / h)) * 255f));
        tex.SetPixels32(px); tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100f);
    }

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
                float edge = radius - (outside + inside);
                float a = Mathf.Clamp01(edge);
                if (border > 0) a *= Mathf.Clamp01(border - edge + 1f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px); tex.Apply();
        float bd = radius + 1;
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(bd, bd, bd, bd));
    }

    // =====================================================
    // 音效（全部程式合成）

    // 8 秒可循環的環境音：低沉嗡鳴 + 風聲般的雜音 + 每 2 秒一次心跳
    static AudioClip MakeAmbience()
    {
        int sr = 22050; float len = 8f;
        int n = (int)(sr * len);
        var d = new float[n];
        var rnd = new System.Random(3);
        float lp = 0, lp2 = 0;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr, w = 2f * Mathf.PI * t;
            // 頻率都選成 8 秒內剛好整數個週期，接起來才不會有喀聲
            float droneS = Mathf.Sin(w * 55f) * 0.30f + Mathf.Sin(w * 55.25f) * 0.25f + Mathf.Sin(w * 82.5f) * 0.14f + Mathf.Sin(w * 110.125f) * 0.08f;
            float swell = 0.75f + 0.25f * Mathf.Sin(w * 0.125f);
            float white = (float)(rnd.NextDouble() * 2 - 1);
            lp += (white - lp) * 0.02f; lp2 += (lp - lp2) * 0.02f;
            float wind = lp2 * 6f * (0.5f - 0.5f * Mathf.Cos(w * 0.25f));   // 頭尾剛好是 0
            float bt = t % 2f, beat = 0f;                         // 心跳：咚、咚
            beat += Mathf.Sin(2f * Mathf.PI * 48f * bt) * Mathf.Exp(-bt * 14f);
            if (bt > 0.28f) { float b2 = bt - 0.28f; beat += 0.7f * Mathf.Sin(2f * Mathf.PI * 42f * b2) * Mathf.Exp(-b2 * 16f); }
            d[i] = droneS * swell * 0.5f + wind * 0.35f + beat * 0.55f;
        }
        var clip = AudioClip.Create("Ambience", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }

    static AudioClip MakeTick()
    {
        int sr = 44100, n = (int)(sr * 0.03f);
        var d = new float[n];
        var rnd = new System.Random(5);
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            d[i] = ((float)(rnd.NextDouble() * 2 - 1) * 0.5f + Mathf.Sin(2f * Mathf.PI * 1800f * t) * 0.5f) * Mathf.Exp(-t * 220f);
        }
        var clip = AudioClip.Create("TypeTick", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }

    // 開始：沉重的門閂「喀——轟」
    static AudioClip MakeStartSound()
    {
        int sr = 44100; float len = 1.8f;
        int n = (int)(sr * len);
        var d = new float[n];
        var rnd = new System.Random(9);
        float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float white = (float)(rnd.NextDouble() * 2 - 1);
            lp += (white - lp) * 0.25f;
            float clank = (lp * 0.6f + Mathf.Sin(2f * Mathf.PI * 1250f * t) * 0.25f + Mathf.Sin(2f * Mathf.PI * 2100f * t) * 0.15f) * Mathf.Exp(-t * 28f);
            float boom = 0f;
            if (t > 0.12f) { float b = t - 0.12f; boom = Mathf.Sin(2f * Mathf.PI * (70f - 25f * b) * b) * Mathf.Exp(-b * 3.2f) * 0.9f + lp * 0.25f * Mathf.Exp(-b * 6f); }
            d[i] = Mathf.Clamp(clank * 0.8f + boom * 0.7f, -1f, 1f);
        }
        var clip = AudioClip.Create("StartSound", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
