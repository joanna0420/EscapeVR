using System.Text.RegularExpressions;
using UnityEngine;

// 整場遊戲的背景音樂。
// ・按下開始鈕（開場畫面淡出）後淡入，一直循環到結束
// ・說明手冊開著時自動變小聲；剩最後 60 秒（計時變紅）時節奏變快
// ・逃脫成功或時間到時淡出
//
// 音樂來源（依序找）：
//   1. Inspector 的 Music 欄位有拖音樂檔 → 用它
//   2. Assets/Resources 資料夾裡有叫 BGM 的音樂檔 → 用它
//   3. 都沒有 → 用程式合成一段神祕的音樂盒旋律（不用任何檔案）
//
// 不用手動放進場景：場景裡有 GameTimer，按 Play 就會自動出現。
public class BackgroundMusic : MonoBehaviour
{
    [Tooltip("想用自己的音樂就拖進來（mp3 / wav / ogg），留空會自動合成")]
    public AudioClip music;
    [Range(0, 1)] public float volume = 0.3f;
    [Tooltip("說明手冊開著時的音量倍率")]
    [Range(0, 1)] public float briefingDuck = 0.5f;
    [Tooltip("最後 60 秒加快多少（1 = 不變）")]
    public float hurryPitch = 1.12f;
    public float fadeInTime = 2.5f;
    public float fadeOutTime = 2.5f;

    public GameTimer gameTimer;
    public GuideManager guide;

    AudioSource src;
    GamepadMove[] movers;
    bool started, ended;
    float level, bornAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<BackgroundMusic>()) return;
        if (!FindFirstObjectByType<GameTimer>()) return;
        new GameObject("BackgroundMusic (auto)").AddComponent<BackgroundMusic>();
    }

    void Start()
    {
        bornAt = Time.unscaledTime;
        if (!gameTimer) gameTimer = FindFirstObjectByType<GameTimer>();
        if (!guide) guide = FindFirstObjectByType<GuideManager>();
        movers = FindObjectsByType<GamepadMove>(FindObjectsSortMode.None);

        if (!music) music = Resources.Load<AudioClip>("BGM");
        if (!music) music = MakeMusic();

        src = gameObject.AddComponent<AudioSource>();
        src.clip = music; src.loop = true; src.playOnAwake = false;
        src.spatialBlend = 0f; src.volume = 0f; src.priority = 0;
        src.ignoreListenerPause = true;
    }

    bool GameStarted()
    {
        foreach (var m in movers) if (m && m.enabled) return true;
        return gameTimer && gameTimer.timerText && Regex.IsMatch(gameTimer.timerText.text, @"^\d\d:\d\d$");
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (!started)
        {
            if (Time.unscaledTime - bornAt > 0.3f && GameStarted()) { started = true; src.Play(); }
            else return;
        }

        string timer = gameTimer && gameTimer.timerText ? gameTimer.timerText.text : "";
        bool escaped = guide && guide.steps != null && guide.Current >= guide.steps.Length;
        bool timeUp = timer.Contains("時間到");
        if (escaped || timeUp) ended = true;

        float target = ended ? 0f : 1f;
        level = Mathf.MoveTowards(level, target, dt / Mathf.Max(0.1f, ended ? fadeOutTime : fadeInTime));
        float duck = StageBriefing.IsOpen ? briefingDuck : 1f;
        src.volume = Mathf.MoveTowards(src.volume, volume * level * duck, dt * 0.6f);

        bool hurry = !ended && gameTimer && gameTimer.timerText && gameTimer.timerText.color == Color.red;
        src.pitch = Mathf.MoveTowards(src.pitch, hurry ? hurryPitch : 1f, dt * 0.2f);

        if (ended && level <= 0f && src.volume <= 0.001f && src.isPlaying) src.Stop();
    }

    // =====================================================
    // 程式合成的背景音樂：16 秒循環，Am → F → Dm → E，
    // 低音 + 柔和的和聲墊底 + 音樂盒琶音，聲音尾巴會繞回開頭所以接縫聽不出來
    static AudioClip MakeMusic()
    {
        int sr = 22050; float bar = 4f; int bars = 4;
        int n = (int)(sr * bar * bars);
        var d = new float[n];

        // 每個和弦：低音、三個和聲音
        float[][] chords =
        {
            new[] { 55.00f, 220.00f, 261.63f, 329.63f },   // Am
            new[] { 43.65f, 174.61f, 220.00f, 261.63f },   // F
            new[] { 36.71f, 146.83f, 220.00f, 293.66f },   // Dm
            new[] { 41.20f, 164.81f, 207.65f, 246.94f },   // E
        };
        int[] pattern = { 0, 1, 2, 3, 2, 1, 2, 1 };        // 琶音順序（3 = 高八度的根音）
        var rnd = new System.Random(11);

        for (int b = 0; b < bars; b++)
        {
            float[] c = chords[b];
            int start = (int)(sr * bar * b);

            // 低音與和聲墊底：慢慢進、慢慢出，前後小節重疊
            int padLen = (int)(sr * (bar + 1.2f));
            for (int i = 0; i < padLen; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Clamp01(t / 1.0f) * Mathf.Clamp01((bar + 1.2f - t) / 1.2f);
                float w = 2f * Mathf.PI * t;
                float s = Mathf.Sin(w * c[0] * 2f) * 0.16f + Mathf.Sin(w * c[0] * 4f) * 0.05f;
                for (int k = 1; k < 4; k++)
                    s += (Mathf.Sin(w * c[k]) + Mathf.Sin(w * c[k] * 1.004f)) * 0.035f;
                d[(start + i) % n] += s * env;
            }

            // 音樂盒琶音：每半拍一個音
            for (int step = 0; step < 8; step++)
            {
                int p = pattern[step];
                float f = p == 3 ? c[1] * 4f : c[1 + p] * 2f;
                if (b == 3 && step == 7) f = c[3] * 4f;       // 最後一個音往上帶回開頭
                float amp = (step % 2 == 0 ? 0.11f : 0.075f) * (0.85f + 0.3f * (float)rnd.NextDouble());
                int s0 = start + (int)(sr * 0.5f * step);
                int len = (int)(sr * 2.2f);
                for (int i = 0; i < len; i++)
                {
                    float t = (float)i / sr, w = 2f * Mathf.PI * f * t;
                    float env = Mathf.Min(1f, t * 250f) * Mathf.Exp(-t * 2.6f);
                    d[(s0 + i) % n] += (Mathf.Sin(w) + 0.35f * Mathf.Sin(2f * w) * Mathf.Exp(-t * 5f) + 0.12f * Mathf.Sin(3.01f * w) * Mathf.Exp(-t * 8f)) * amp * env;
                }
            }
        }

        // 簡單的回音，讓空間感大一點
        int delay = (int)(sr * 0.375f);
        var o = new float[n];
        for (int i = 0; i < n; i++)
            o[i] = d[i] + 0.28f * d[(i - delay + n) % n] + 0.14f * d[(i - 2 * delay + 2 * n) % n];

        float peak = 0.001f;
        for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(o[i]));
        for (int i = 0; i < n; i++) o[i] *= 0.85f / peak;

        var clip = AudioClip.Create("ProceduralBGM", n, 1, sr, false);
        clip.SetData(o, 0);
        return clip;
    }
}
