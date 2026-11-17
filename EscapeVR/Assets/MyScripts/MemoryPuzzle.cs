using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 第二關「燈籠記憶」：四盞燈籠依序亮起顏色，看畫面的人唸給夥伴，夥伴按面板上的紅綠藍黃按鈕。
// 三輪玩法不一樣：
//   記憶：每盞燈籠固定一個顏色（紅 綠 藍 黃），照順序按
//   幻影：顏色會亂跳到不同燈籠上，要報「顏色」不是報「第幾盞」
//   倒轉：看完之後要「倒著」按回去
// 每個顏色有自己的音高；燈籠會發出彩色光暈；上方一排小燈顯示按到第幾個；按錯會閃紅重播。
// 光暈、小燈、音效都由程式產生。Inspector 原本的連結都沿用。
public class MemoryPuzzle : MonoBehaviour
{
    public enum Mode { Classic, Shuffle, Reverse }

    public Renderer[] orbs = new Renderer[4];   // 紅 綠 藍 黃
    public TextMesh progressText;
    public GuideManager guide;
    public int stepIndex = 3;
    public Celebration celebration;
    public string clearMessage = "第二關完成！";
    public AudioClip okSound, wrongSound;

    public int startLength = 3, rounds = 3;
    public float flashTime = 0.6f;
    public int countdown = 3;                   // 閃之前倒數幾秒

    [Header("每一輪的玩法（數量不夠時重複最後一個）")]
    public Mode[] modes = { Mode.Classic, Mode.Shuffle, Mode.Reverse };
    [Tooltip("倒轉那一輪少記幾個（倒著按比較難）")]
    public int reverseShorter = 1;

    [Header("外觀")]
    [Tooltip("自動把上方文字縮放並排到燈籠正上方")]
    public bool autoPlaceText = true;
    [Tooltip("文字大小（相對四盞燈籠的總寬度）")]
    public float textHeight = 0.1f;
    [Tooltip("燈籠亮起時外面要不要有一圈彩色光暈")]
    public bool showHalo = false;
    [Tooltip("燈籠光暈大小（相對燈籠高度）")]
    public float haloSize = 1.5f;
    [Range(0, 1)] public float haloAlpha = 0.6f;
    [Range(0, 1)] public float toneVolume = 0.5f;

    static readonly Color[] cols = { new Color(1f, 0.15f, 0.12f), new Color(0.2f, 1f, 0.3f), new Color(0.15f, 0.4f, 1f), new Color(1f, 0.9f, 0.15f) };
    static readonly string[] colNames = { "紅", "綠", "藍", "黃" };
    static readonly float[] noteHz = { 261.63f, 329.63f, 392.00f, 523.25f };   // Do Mi Sol 高音Do

    readonly List<int> seq = new List<int>();       // 每一步的顏色（= 要按的按鈕）
    readonly List<int> lamp = new List<int>();      // 每一步亮哪一盞燈籠
    int round, pos;
    bool showing, started, finished, busy;

    // 畫面
    class Part { public GameObject go; public Mesh mesh; public Material mat; }
    Transform fx, cam;
    readonly Part[] halos = new Part[4];
    readonly float[] haloLv = new float[4], haloTarget = new float[4];
    readonly Color[] haloCol = new Color[4];
    readonly List<Part> dots = new List<Part>();
    readonly List<Color> dotCol = new List<Color>();
    readonly List<Part> pips = new List<Part>();
    Vector3 center, right;
    float W = 1f, dotFlash;
    Color dotFlashCol;
    AudioSource sfx;
    AudioClip[] tones = new AudioClip[4];
    AudioClip buzzClip, chimeClip, tickClip;

    Mode CurMode { get { return modes == null || modes.Length == 0 ? Mode.Classic : modes[Mathf.Min(round, modes.Length - 1)]; } }

    void Start()
    {
        for (int i = 0; i < 4; i++) SetOrb(i, i, false);
        BuildAudio();
        BuildVisuals();
        if (progressText) progressText.text = "";
    }

    // =====================================================
    // 燈籠本體（沿用原本的做法：點火焰、開燈），多了可以指定顏色
    void SetOrb(int i, int color, bool on)
    {
        if (i < 0 || i >= orbs.Length || !orbs[i]) return;
        var lantern = orbs[i].transform.parent;
        if (!lantern) lantern = orbs[i].transform;
        var flame = lantern.Find("red_flame_0");
        if (flame)
        {
            flame.gameObject.SetActive(on);
            if (on)
            {
                var fr = flame.GetComponent<Renderer>();
                if (fr)
                {
                    fr.material.color = cols[color];
                    fr.material.EnableKeyword("_EMISSION");
                    fr.material.SetColor("_EmissionColor", cols[color] * 6f);
                }
                var ps = flame.GetComponent<ParticleSystem>();
                if (ps) { var main = ps.main; main.startColor = cols[color]; ps.Play(); }
            }
        }
        var l = lantern.GetComponentInChildren<Light>(true);
        if (l) { l.color = cols[color]; l.enabled = on; }

        haloCol[i] = cols[color];
        haloTarget[i] = on ? 1f : 0f;
    }

    void Update()
    {
        UpdateVisuals();
        if (finished || guide == null || guide.Current != stepIndex) return;
        if (!started) { started = true; StartCoroutine(Show(true)); return; }

        for (int k = 0; k < 4; k++)
            if (Input.GetKeyDown(KeyCode.Alpha1 + k)) Press(k);
        var link = ArduinoLink.I;
        if (link != null)
            while (link.buttons.TryDequeue(out int b)) Press(b - 1);
    }

    // =====================================================
    // 流程
    void NewSequence()
    {
        seq.Clear(); lamp.Clear();
        HintSystem.Progress(stepIndex, "memory." + CurMode + "." + round);
        int len = startLength + round - (CurMode == Mode.Reverse ? reverseShorter : 0);
        len = Mathf.Max(2, len);
        int last = -1;
        for (int i = 0; i < len; i++)
        {
            int c = Random.Range(0, 4);
            if (c == last && Random.value < 0.6f) c = (c + Random.Range(1, 4)) % 4;   // 少一點連續重複
            last = c;
            seq.Add(c);
            lamp.Add(CurMode == Mode.Shuffle ? Random.Range(0, 4) : c);
        }
        SetDots(len);
    }

    IEnumerator Show(bool newSeq)
    {
        showing = true; pos = 0;
        if (newSeq) NewSequence();
        ClearDots();
        UpdatePips();

        for (int n = countdown; n >= 1; n--)          // 倒數 3、2、1
        {
            SetText(ModeTip(), "<color=#FFD54A>" + n + "</color>");
            Play(tickClip, 0.5f, 1f);
            yield return new WaitForSeconds(1f);
        }
        SetText(ModeTip(), "看清楚！");
        yield return new WaitForSeconds(0.35f);
        for (int i = 0; i < seq.Count; i++)
        {
            SetOrb(lamp[i], seq[i], true);
            Play(tones[seq[i]], toneVolume, 1f);
            yield return new WaitForSeconds(flashTime);
            SetOrb(lamp[i], seq[i], false);
            yield return new WaitForSeconds(0.28f);
        }
        SetText(ModeTip(), CurMode == Mode.Reverse ? "<color=#FF9A4D>倒著按回去！</color>" : "換夥伴按！");
        showing = false;

        var link = ArduinoLink.I;                     // 清掉閃的時候亂按的
        if (link != null) while (link.buttons.TryDequeue(out _)) { }
    }

    void Press(int k)
    {
        if (showing || busy || finished || k < 0 || k > 3 || seq.Count == 0) return;
        StartCoroutine(Blink(k));
        int expect = CurMode == Mode.Reverse ? seq[seq.Count - 1 - pos] : seq[pos];
        if (k == expect)
        {
            Play(tones[k], toneVolume, 1f);
            dotCol[pos] = cols[k];
            pos++;
            if (pos >= seq.Count) StartCoroutine(RoundClear());
        }
        else StartCoroutine(Fail());
    }

    IEnumerator RoundClear()
    {
        busy = true;
        yield return new WaitForSeconds(0.3f);
        if (celebration && okSound) celebration.PlaySound(okSound); else Play(chimeClip, 0.8f, 1f);
        dotFlash = 1f; dotFlashCol = new Color(0.3f, 1f, 0.5f);
        SetText(ModeTip(), "<color=#5CFF8A>正確！</color>");
        round++;
        UpdatePips();
        for (int i = 0; i < 4; i++) { haloCol[i] = dotFlashCol; haloTarget[i] = 0.7f; }
        yield return new WaitForSeconds(0.9f);
        for (int i = 0; i < 4; i++) haloTarget[i] = 0f;

        if (round >= rounds)
        {
            finished = true;
            if (progressText) progressText.gameObject.SetActive(false);
            SetDots(0);
            if (celebration) celebration.Play(clearMessage);
            guide.Next();
        }
        else
        {
            yield return new WaitForSeconds(0.4f);
            StartCoroutine(Show(true));
        }
        busy = false;
    }

    IEnumerator Fail()
    {
        Leaderboard.AddMistake(stepIndex);
        busy = true;
        if (celebration && wrongSound) celebration.PlaySound(wrongSound); else Play(buzzClip, 0.8f, 1f);
        dotFlash = 1f; dotFlashCol = new Color(1f, 0.2f, 0.15f);
        SetText(ModeTip(), "<color=#FF5A4D>順序錯了！再看一次</color>");
        for (int n = 0; n < 2; n++)                   // 四盞一起閃紅兩下
        {
            for (int i = 0; i < 4; i++) { haloCol[i] = dotFlashCol; haloTarget[i] = 1f; }
            yield return new WaitForSeconds(0.18f);
            for (int i = 0; i < 4; i++) haloTarget[i] = 0f;
            yield return new WaitForSeconds(0.18f);
        }
        yield return new WaitForSeconds(0.5f);
        busy = false;
        StartCoroutine(Show(false));                  // 同一串再倒數、再閃一次
    }

    IEnumerator Blink(int k)
    {
        SetOrb(k, k, true); yield return new WaitForSeconds(0.2f); SetOrb(k, k, false);
    }

    string ModeName()
    {
        switch (CurMode) { case Mode.Shuffle: return "幻影"; case Mode.Reverse: return "倒轉"; default: return "記憶"; }
    }
    string ModeTip()
    {
        switch (CurMode)
        {
            case Mode.Shuffle: return "顏色會亂跳！報顏色，不是報第幾盞";
            case Mode.Reverse: return "記住順序，等一下要倒著按";
            default: return "記住燈籠亮起的顏色順序";
        }
    }

    void SetText(string tip, string big)
    {
        if (!progressText) return;
        progressText.richText = true;
        int r = Mathf.Min(round + 1, rounds);
        string head = "第 " + r + " 輪 / " + rounds + "・<color=#FFD54A>" + ModeName() + "</color>　" + big + "\n";
        int fs = progressText.fontSize > 0 ? progressText.fontSize * 3 / 4 : 0;
        progressText.text = fs > 0 ? head + "<size=" + fs + ">" + tip + "</size>" : head + tip;
    }

    // =====================================================
    // 畫面：光暈、進度小燈、回合燈
    void BuildVisuals()
    {
        if (Camera.main) cam = Camera.main.transform;
        fx = new GameObject("MemoryFX").transform;

        // 量四盞燈籠的位置和大小
        Bounds all = new Bounds(); bool first = true;
        var lb = new Bounds[4];
        for (int i = 0; i < 4; i++)
        {
            if (i >= orbs.Length || !orbs[i]) continue;
            Transform lantern = orbs[i].transform.parent ? orbs[i].transform.parent : orbs[i].transform;
            Bounds b = orbs[i].bounds;
            foreach (var r in lantern.GetComponentsInChildren<Renderer>())
                if (!(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
            lb[i] = b;
            if (first) { all = b; first = false; } else all.Encapsulate(b);
        }
        if (first) return;
        right = orbs[0] && orbs[3] ? (lb[3].center - lb[0].center) : Vector3.right;
        right.y = 0;
        W = Mathf.Max(0.3f, right.magnitude);
        right = right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;
        Vector3 normal = Vector3.Cross(right, Vector3.up).normalized;
        center = new Vector3(all.center.x, all.max.y, all.center.z);
        fx.position = center;
        fx.rotation = Quaternion.LookRotation(normal, Vector3.up);

        // 每盞燈籠一圈柔光（永遠面向玩家）
        for (int i = 0; i < 4; i++)
        {
            if (i >= orbs.Length || !orbs[i]) continue;
            var p = MakePart("Halo" + i, null, 5);
            Disc(p.mesh, lb[i].size.y * 0.5f * haloSize, 0.25f);
            p.go.transform.position = lb[i].center;
            p.mat.color = new Color(0, 0, 0, 0);
            halos[i] = p;
        }

        // 上方文字
        if (autoPlaceText && progressText)
        {
            Transform tt = progressText.transform;
            float sy = Mathf.Max(0.0001f, Mathf.Abs(tt.lossyScale.y));
            progressText.fontSize = 64;
            progressText.characterSize = textHeight * W * 10f / 64f / sy;
            progressText.anchor = TextAnchor.LowerCenter;
            progressText.alignment = TextAlignment.Center;
            progressText.lineSpacing = 1f;
            tt.position = center + Vector3.up * (W * 0.24f);
        }
    }

    Part MakePart(string name, Transform parent, int order)
    {
        var p = new Part();
        p.go = new GameObject(name);
        p.go.transform.SetParent(parent ? parent : fx, false);
        p.mesh = new Mesh { name = name };
        p.go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
        var mr = p.go.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        p.mat = new Material(Shader.Find("Sprites/Default"));
        p.mat.renderQueue = 3000 + order;
        mr.sharedMaterial = p.mat;
        mr.sortingOrder = order;
        return p;
    }

    // 圓盤：中心不透明、邊緣淡出（core = 中心實心的比例）
    static void Disc(Mesh m, float radius, float core)
    {
        const int seg = 40;
        var v = new Vector3[seg * 2 + 1]; var c = new Color[v.Length]; var tri = new int[seg * 9];
        v[0] = Vector3.zero; c[0] = Color.white;
        for (int i = 0; i < seg; i++)
        {
            float a = i / (float)seg * Mathf.PI * 2f;
            Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            v[1 + i] = d * radius * core; c[1 + i] = Color.white;
            v[1 + seg + i] = d * radius; c[1 + seg + i] = new Color(1, 1, 1, 0);
        }
        int k = 0;
        for (int i = 0; i < seg; i++)
        {
            int n = (i + 1) % seg;
            tri[k++] = 0; tri[k++] = 1 + i; tri[k++] = 1 + n;
            tri[k++] = 1 + i; tri[k++] = 1 + seg + i; tri[k++] = 1 + seg + n;
            tri[k++] = 1 + i; tri[k++] = 1 + seg + n; tri[k++] = 1 + n;
        }
        m.Clear(); m.vertices = v; m.colors = c; m.triangles = tri; m.RecalculateBounds();
    }

    // 進度小燈：這一串有幾個就排幾顆
    void SetDots(int count)
    {
        while (dots.Count < count)
        {
            var p = MakePart("Dot" + dots.Count, null, 6);
            Disc(p.mesh, W * 0.035f, 0.6f);
            dots.Add(p); dotCol.Add(Color.clear);
        }
        float gap = W * 0.1f;
        for (int i = 0; i < dots.Count; i++)
        {
            dots[i].go.SetActive(i < count);
            dots[i].go.transform.localPosition = new Vector3((i - (count - 1) / 2f) * gap, W * 0.13f, 0);
        }
    }

    void ClearDots() { for (int i = 0; i < dotCol.Count; i++) dotCol[i] = Color.clear; }

    void UpdatePips()
    {
        while (pips.Count < rounds)
        {
            var p = MakePart("Pip" + pips.Count, null, 6);
            Disc(p.mesh, W * 0.02f, 0.5f);
            pips.Add(p);
        }
        for (int i = 0; i < pips.Count; i++)
        {
            pips[i].go.transform.localPosition = new Vector3((i - (rounds - 1) / 2f) * W * 0.07f, W * 0.05f, 0);
            pips[i].mat.color = i < round ? new Color(0.3f, 1f, 0.5f, 1f) : new Color(1f, 1f, 1f, 0.3f);
        }
    }

    void UpdateVisuals()
    {
        if (!fx) return;
        float dt = Time.deltaTime;
        if (!cam && Camera.main) cam = Camera.main.transform;

        for (int i = 0; i < 4; i++)
        {
            if (halos[i] == null) continue;
            if (halos[i].go.activeSelf != showHalo) halos[i].go.SetActive(showHalo);
            if (!showHalo) continue;
            haloLv[i] = Mathf.MoveTowards(haloLv[i], haloTarget[i], dt * (haloTarget[i] > haloLv[i] ? 14f : 5f));
            Color c = haloCol[i];
            halos[i].mat.color = new Color(c.r * 1.6f, c.g * 1.6f, c.b * 1.6f, haloAlpha * haloLv[i]);
            halos[i].go.transform.localScale = Vector3.one * (0.8f + 0.3f * haloLv[i]);
            if (cam) halos[i].go.transform.rotation = Quaternion.LookRotation(halos[i].go.transform.position - cam.position);
        }

        if (dotFlash > 0) dotFlash = Mathf.Max(0, dotFlash - dt * 1.2f);
        bool active = started && !finished;
        float pulse = 0.6f + 0.4f * Mathf.Sin(Time.time * 6f);
        for (int i = 0; i < dots.Count; i++)
        {
            if (!dots[i].go.activeSelf) continue;
            Color c;
            if (dotCol[i].a > 0) c = new Color(dotCol[i].r * 1.5f, dotCol[i].g * 1.5f, dotCol[i].b * 1.5f, 1f);
            else if (active && !showing && !busy && i == pos) c = new Color(1f, 1f, 1f, 0.35f + 0.45f * pulse);   // 下一個要按的位置
            else c = new Color(1f, 1f, 1f, active ? 0.22f : 0f);
            if (dotFlash > 0) c = Color.Lerp(c, new Color(dotFlashCol.r * 1.5f, dotFlashCol.g * 1.5f, dotFlashCol.b * 1.5f, 1f), dotFlash);
            dots[i].mat.color = c;
        }
        foreach (var p in pips) p.go.SetActive(active);
    }

    // =====================================================
    // 音效（程式合成）：每個顏色一個音高
    void BuildAudio()
    {
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false; sfx.spatialBlend = 0f;
        for (int i = 0; i < 4; i++) tones[i] = Tone(new[] { noteHz[i], noteHz[i] * 2f }, 0.55f, 5f);
        chimeClip = Tone(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.9f, 4f);
        buzzClip = Tone(new[] { 98f, 104f, 147f }, 0.5f, 5f);
        tickClip = Tone(new[] { 880f }, 0.12f, 30f);
    }

    void Play(AudioClip c, float vol, float pitch)
    {
        if (!c || !sfx) return;
        sfx.pitch = pitch;
        sfx.PlayOneShot(c, vol);
    }

    static AudioClip Tone(float[] freqs, float len, float decay)
    {
        int sr = 44100, n = Mathf.Max(1, (int)(sr * len));
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr, s = 0;
            for (int f = 0; f < freqs.Length; f++) s += Mathf.Sin(2f * Mathf.PI * freqs[f] * t) / (f + 1.5f);
            d[i] = s * 0.45f * Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * decay);
        }
        var clip = AudioClip.Create("MemoryTone", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
