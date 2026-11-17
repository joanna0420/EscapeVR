using UnityEngine;
using System.Collections;

// 第三關「暗室符文」（新版）。
// Inspector 的欄位跟舊版一樣（Guide、Step Index、Table、Input Text、Celebration…），連結不用重拉。
//
// 共 3 輪，每輪玩法不同：
//   解讀：3 個符文，由左到右對照出按鍵
//   流光：4 個符文一次只亮一個、輪流亮，要記住順序
//   亂序：5 個符文下方有 1~5 個光點，要照光點數的順序輸入（1 點最先）
//
// 房間還沒變暗時，文字會提示現在缺什麼（拉窗簾／遮光感測器）。
// 鍵盤測試：L 讓房間變暗、V 拉窗簾、直接打 0~9 A~D *，# 清除。
public class RunePuzzle : MonoBehaviour
{
    public GuideManager guide;
    public int stepIndex = 5;
    public RuneTable table;
    public TextMesh inputText;
    public Celebration celebration;
    public string clearMessage = "第三關完成！";
    public AudioClip roundSound, wrongSound;
    public int[] lengths = { 3, 4, 5 };

    public enum Mode { Read, Flow, Order }
    [Header("新版玩法")]
    [Tooltip("每一輪的玩法，數量不夠時後面的輪都用最後一種")]
    public Mode[] modes = { Mode.Read, Mode.Flow, Mode.Order };
    [Range(0, 1)] public float volume = 0.6f;

    static readonly string[] modeName = { "解讀", "流光", "亂序" };
    static readonly string[] modeTip =
    {
        "由左到右輸入",
        "符文輪流亮，記住順序",
        "照光點數輸入，1 點最先",
    };

    int round = -1;
    string typed = "";
    string shown = null;
    bool busy, wasDark;
    AudioSource src, tickSrc;
    AudioClip tickClip, okClip, badClip, revealClip, clearClip;

    void Awake()
    {
        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 0f;
        tickSrc = gameObject.AddComponent<AudioSource>();
        tickSrc.playOnAwake = false; tickSrc.spatialBlend = 0f;

        tickClip = Tone(new[] { 880f }, 0.09f, 30f, false);
        okClip = Tone(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.11f, 5f, false);
        badClip = Tone(new[] { 150f, 110f }, 0.22f, 4f, true);
        revealClip = Tone(new[] { 392f, 587.33f, 880f, 1174.66f, 1567.98f }, 0.07f, 3.5f, false);
        clearClip = Tone(new[] { 330f }, 0.16f, 14f, false);
    }

    Mode ModeOf(int r)
    {
        if (modes == null || modes.Length == 0) return Mode.Read;
        return modes[Mathf.Min(r, modes.Length - 1)];
    }

    void Update()
    {
        if (!guide || !table || !inputText) return;
        if (guide.Current != stepIndex) { Set(""); return; }
        if (round < 0) StartRound(0);
        if (StageBriefing.IsOpen) return;          // 說明手冊開著時不收按鍵

        bool dark = IsDark();
        if (dark && !wasDark) Play(revealClip, 0.7f);
        wasDark = dark;

        if (busy) return;

        // 鍵盤測試
        foreach (char c in Input.inputString) Press(char.ToUpper(c));
        // 4x4 薄膜鍵盤
        if (KeypadLink.I != null)
            while (KeypadLink.I.keys.TryDequeue(out char k)) Press(k);

        if (!busy) Show();
    }

    bool IsDark()
    {
        return LightRoom.I && LightRoom.I.Darkness >= table.showFrom;
    }

    void StartRound(int r)
    {
        round = r;
        typed = "";
        int len = lengths[Mathf.Min(r, lengths.Length - 1)];
        HintSystem.Progress(stepIndex, "rune." + ModeOf(r) + "." + r);
        table.NewCode(len, (int)ModeOf(r));
        Show();
    }

    void Press(char c)
    {
        if (busy) return;
        if (c == '#')
        {
            if (typed.Length > 0) Tick(0.6f);
            typed = ""; table.typed = 0; Show();
            return;
        }
        if (table.keys.IndexOf(c) < 0) return;   // 不是符文的鍵就忽略
        typed += c;
        table.typed = typed.Length;
        Tick(1f + 0.08f * typed.Length);
        Show();
        if (typed.Length >= table.Answer.Length) StartCoroutine(Check());
    }

    IEnumerator Check()
    {
        busy = true;
        yield return new WaitForSeconds(0.25f);

        if (typed == table.Answer)
        {
            table.Flash(table.rightColor, 1.2f);
            Set(Head() + "\n<color=#7CFFA0>正確！</color>");
            if (roundSound) Play(roundSound, 1f); else Play(okClip, 1f);
            yield return new WaitForSeconds(1.4f);

            if (round + 1 < lengths.Length) StartRound(round + 1);
            else
            {
                Set("<color=#FFD98A>" + clearMessage + "</color>");
                if (celebration) celebration.Play(clearMessage);
                guide.Next();
            }
        }
        else
        {
            Leaderboard.AddMistake(stepIndex);
            table.Flash(table.wrongColor, 0.9f);
            table.Shake(0.6f);
            Set(Head() + "\n<color=#FF6A5A>錯誤，再試一次</color>");
            if (wrongSound) Play(wrongSound, 1f); else Play(badClip, 1f);
            yield return new WaitForSeconds(1.2f);
            typed = ""; table.typed = 0;
            Show();
        }
        busy = false;
    }

    string Head()
    {
        return "<color=#FFD98A>第 " + (round + 1) + " 輪 / " + lengths.Length + "　" + modeName[(int)ModeOf(round)] + "</color>";
    }

    void Show()
    {
        string s = Head() + "\n";
        var room = LightRoom.I;

        if (room && !IsDark())
        {
            // 房間還不夠暗：提示現在缺什麼
            if (!room.AllClosed) s += "<color=#B8C4D8>到窗邊按 A 鍵拉上窗簾</color>";
            else if (!room.Covered) s += "<color=#B8C4D8>請夥伴遮住光感測器</color>";
            else s += "<color=#B8C4D8>房間變暗中…</color>";
        }
        else
        {
            int n = table.Answer != null ? table.Answer.Length : 0;
            for (int i = 0; i < n; i++)
                s += i < typed.Length ? "<color=#8FE4FF>" + typed[i] + "</color> " : "<color=#6C7890>_</color> ";
            s += "\n<color=#B8C4D8>" + modeTip[(int)ModeOf(round)] + "</color>";
        }
        Set(s);
    }

    void Set(string s)
    {
        if (s == shown) return;
        shown = s;
        inputText.richText = true;
        inputText.text = s;
    }

    // ---------- 聲音 ----------
    void Play(AudioClip c, float vol)
    {
        if (c && src) src.PlayOneShot(c, volume * vol);
    }

    void Tick(float pitch)
    {
        if (!tickSrc) return;
        tickSrc.pitch = pitch;
        tickSrc.PlayOneShot(pitch < 0.9f ? clearClip : tickClip, volume * 0.8f);
    }

    // 程式合成：一串音依序響（each = 每個音間隔秒數，decay 越大越短促，buzz = 粗糙的低鳴）
    static AudioClip Tone(float[] freqs, float each, float decay, bool buzz)
    {
        int sr = 22050;
        float tail = Mathf.Min(1.2f, 4f / Mathf.Max(1f, decay)) + 0.05f;
        int n = (int)(sr * (each * freqs.Length + tail));
        var d = new float[n];
        for (int k = 0; k < freqs.Length; k++)
        {
            int s0 = (int)(sr * each * k);
            for (int i = s0; i < n; i++)
            {
                float t = (float)(i - s0) / sr;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * decay);
                if (env < 0.0005f && t > 0.05f) break;
                float w = 2f * Mathf.PI * freqs[k] * t;
                float v = buzz
                    ? Mathf.Sign(Mathf.Sin(w)) * 0.5f + Mathf.Sin(w * 0.5f) * 0.5f
                    : Mathf.Sin(w) + 0.3f * Mathf.Sin(2f * w) * Mathf.Exp(-t * 6f);
                d[i] += v * env * 0.3f;
            }
        }
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(d[i], -1f, 1f);
        var clip = AudioClip.Create("RuneTone", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
