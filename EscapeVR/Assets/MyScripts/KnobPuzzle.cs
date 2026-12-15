using UnityEngine;
using System.Collections;
using System.Collections.Generic;

// 第一關「星盤校準」：一顆可變電阻，三種玩法輪流出現
//   校準：光區固定，把指針停進去
//   迷霧：指針和光區都看不見，只能看中心光芒的冷熱、聽嗡嗡聲高低，口頭引導夥伴
//   追星：光區會飄移，要一直跟住它把能量充滿
//   密碼：依序轉到 1 → 2 → 3 三個記號（可選）
// 刻度、數字、光區、進度環全部由程式自動產生，不需要額外素材。
public class KnobPuzzle : MonoBehaviour
{
    public enum RoundType { Calibrate, Blind, Chase, Combo }

    [Header("Arduino")]
    public bool useArduino = true;
    [Tooltip("指針平滑，越大越跟手、越小越穩")]
    public float smooth = 12f;

    [Header("物件（沿用舊的）")]
    public Transform pointerPivot;
    [Tooltip("舊的目標區，開始時會自動藏起來")]
    public Transform targetPivot;
    public Renderer targetRenderer;
    public TextMesh progressText;
    public GuideManager guide;
    public int stepIndex = 1;

    [Header("慶祝")]
    public Celebration celebration;
    public string clearMessage = "第一關完成！";
    public AudioClip roundSound;

    [Header("關卡順序（可自己增減、排順序）")]
    // 第 3 輪原本是「追星」（光區即時移動），頭盔走網路會有延遲，改成「密碼」
    public RoundType[] rounds = { RoundType.Calibrate, RoundType.Blind, RoundType.Combo };
    public float maxAngle = 270f;

    [Header("校準")]
    public float calibWidth = 30f;
    public float calibHold = 1.5f;

    [Header("迷霧")]
    public float blindWidth = 16f;
    public float blindHold = 2f;

    [Header("追星")]
    public float chaseWidth = 40f;
    [Tooltip("光區移動速度（度/秒），越大越快")]
    public float chaseDegPerSec = 32f;
    public float chaseRange = 100f;
    public float chaseFill = 4f;
    public float chaseDrain = 0.5f;

    [Header("限時與失敗（秒，0 = 不限時）")]
    public float calibTime = 20f;
    public float blindTime = 25f;
    public float chaseTime = 30f;
    public float comboTime = 25f;
    [Tooltip("剩幾秒開始閃紅光、嗶嗶叫")]
    public float warnTime = 5f;

    [Header("實體面板三色燈 (RGB LED)")]
    public bool useRgbLed = true;          // 把中間光芒的顏色同步到第二塊 Arduino（鍵盤那塊）的三色燈
    public bool ledHintInBlind = true;     // 迷霧輪也顯示冷熱；關掉＝迷霧輪只亮藍色，要靠 VR 的人報
    int ledCode = 0, ledSent = -1;
    float ledSendTime;
    [Tooltip("失敗時震動幅度（相對星盤大小）")]
    public float shake = 0.04f;
    public Color failColor = new Color(1f, 0.27f, 0.23f);
    public AudioClip failClip;

    [Header("密碼")]
    public int comboCount = 3;
    public float comboZone = 40f;      // 每個記號容許的角度範圍（越大越好轉到）
    public float comboHold = 0.6f;

    [Header("外觀")]
    [Tooltip("拖入原本的白色魔法光環，會自動量大小")]
    public Renderer ringRenderer;
    [Tooltip("沒拖光環時使用的半徑（公尺）")]
    public float radius = 0.25f;
    public float radiusScale = 1f;
    [Tooltip("發光強度（有開 Bloom 會更亮）")]
    public float glow = 2f;
    public bool showNumbers = true;
    [Tooltip("勾選：畫面上 0 在左、10 在右，數值變大時指針順時針")]
    public bool zeroOnLeft = true;
    [Tooltip("旋鈕方向跟指針相反時勾這個")]
    public bool invertKnob = false;
    [Tooltip("自動把上方文字縮放並排到星盤正上方")]
    public bool autoPlaceText = true;
    [Tooltip("文字大小（相對星盤半徑）")]
    public float textHeight = 0.2f;
    public int numberCount = 11;
    public float tickStep = 9f;
    public Color coldColor = new Color(0.3f, 0.6f, 1f);
    public Color hotColor = new Color(1f, 0.55f, 0.15f);
    public Color goldColor = new Color(1f, 0.85f, 0.3f);
    public Color okColor = new Color(0.3f, 1f, 0.5f);

    [Header("音效（空的會自動產生）")]
    public AudioClip tickClip;
    public AudioClip lockClip;
    [Range(0, 1)] public float tickVolume = 0.25f;
    [Range(0, 1)] public float humVolume = 0.35f;

    // ---------- 狀態 ----------
    float rawAngle, angle, target, hold, energy, chaseT, chaseSeed, lastTickTime;
    int round = -1, comboIdx, lastTick = int.MinValue;
    bool finished, busy;
    float[] comboTargets = new float[0];
    float timeLeft, red, chaseGoal, chaseLegSpeed;
    int lastShown = -1;
    bool failing;
    Vector3 fxBasePos;
    Part warnRing;
    AudioClip beepClip;
    float R, side = -1f;
    static float mx = 1f;   // 1 或 -1：左右鏡射

    // ---------- 畫面元件 ----------
    class Part { public GameObject go; public Mesh mesh; public Material mat; }
    Transform fx, zoneRoot, cursorRoot;
    Part ticks, zoneHalo, zoneBand, cursor, holdBg, holdArc, core, coreHalo;
    readonly List<Part> pips = new List<Part>();
    readonly List<Part> comboParts = new List<Part>();
    readonly List<TextMesh> comboLabels = new List<TextMesh>();
    Renderer[] pointerRenderers;
    AudioSource sfx, hum;
    float zoneWidthBuilt = -1f, holdBuilt = -1f;
    int layerCount;

    RoundType Type { get { return rounds[Mathf.Clamp(round, 0, rounds.Length - 1)]; } }
    float Half { get { return maxAngle / 2f; } }

    // =====================================================
    void Start()
    {
        if (targetPivot) targetPivot.gameObject.SetActive(false);
        pointerRenderers = pointerPivot.GetComponentsInChildren<Renderer>(true);
        BuildVisuals();
        BuildAudio();
        if (progressText) progressText.text = "";
    }

    void Update()
    {
        ReadKnob();
        pointerPivot.localEulerAngles = new Vector3(0, 0, -angle * mx);
        cursorRoot.localEulerAngles = new Vector3(0, 0, -angle * mx);

        bool active = !finished && guide != null && guide.Current == stepIndex;
        if (active && round < 0) StartRound(0);
        if (active) TickSound();

        UpdateFailFx(active);
        if (!active || busy) { if (!busy) IdleVisuals(); return; }

        float dt = Time.deltaTime, progress = 0f;

        // 倒數計時
        if (Limit() > 0)
        {
            timeLeft -= dt;
            int sec = Mathf.CeilToInt(Mathf.Max(0, timeLeft));
            if (sec != lastShown)
            {
                lastShown = sec;
                UpdateText();
                if (timeLeft <= warnTime && sec > 0) PlayOne(beepClip, 0.5f, 1f);
            }
            if (timeLeft <= 0) { StartCoroutine(RoundFail()); return; }
        }
        switch (Type)
        {
            case RoundType.Calibrate:
            {
                bool inside = Mathf.Abs(angle - target) <= calibWidth / 2f;
                hold = inside ? hold + dt : Mathf.Max(0, hold - 2f * dt);
                progress = hold / calibHold;
                ShowZone(target, calibWidth, inside ? goldColor : hotColor, inside);
                SetCore(inside ? goldColor : coldColor, inside ? 0.9f : 0.35f);
                break;
            }
            case RoundType.Blind:
            {
                float d = Mathf.Abs(angle - target);
                bool inside = d <= blindWidth / 2f;
                float close = 1f - Mathf.Clamp01((d - blindWidth / 2f) / 120f);
                close = close * close;
                hold = inside ? hold + dt : Mathf.Max(0, hold - 2f * dt);
                progress = hold / blindHold;
                zoneRoot.gameObject.SetActive(false);
                Color c = inside ? goldColor : Color.Lerp(coldColor, hotColor, close);
                SetCore(c, 0.2f + 1.2f * close + (inside ? 0.4f : 0f));
                if (hum)
                {
                    if (!hum.isPlaying) hum.Play();
                    hum.pitch = 0.6f + close * 1.2f;
                    hum.volume = humVolume * (0.35f + 0.65f * close);
                }
                break;
            }
            case RoundType.Chase:
            {
                chaseT += dt;
                // 等速往隨機的下一個點移動，到了立刻換下一個點，不會停
                target = Mathf.MoveTowards(target, chaseGoal, chaseLegSpeed * dt);
                if (Mathf.Abs(target - chaseGoal) < 0.01f) NextChaseGoal();
                bool inside = Mathf.Abs(angle - target) <= chaseWidth / 2f;
                float before = energy;
                energy = Mathf.Clamp(energy + (inside ? dt : -chaseDrain * dt), 0, chaseFill);
                if (before > 0 && energy <= 0) { red = 0.6f; PlayOne(beepClip, 0.6f, 0.3f); }
                progress = energy / chaseFill;
                ShowZone(target, chaseWidth, inside ? goldColor : hotColor, inside);
                SetCore(Color.Lerp(coldColor, goldColor, progress), 0.3f + progress);
                break;
            }
            case RoundType.Combo:
            {
                float t = comboTargets[comboIdx];
                bool inside = Mathf.Abs(angle - t) <= comboZone / 2f;
                hold = inside ? hold + dt : Mathf.Max(0, hold - 2f * dt);
                if (hold >= comboHold)
                {
                    comboIdx++; hold = 0;
                    PlayOne(tickClip, 1f, 0.6f);
                    if (comboIdx >= comboTargets.Length) { progress = 1f; break; }
                }
                progress = (comboIdx + hold / comboHold) / comboTargets.Length;
                zoneRoot.gameObject.SetActive(false);
                UpdateComboMarks(inside);
                SetCore(inside ? goldColor : coldColor, inside ? 0.9f : 0.35f);
                break;
            }
        }

        SetHold(progress);
        UpdatePips();
        if (progress >= 1f) StartCoroutine(RoundClear());
    }

    // =====================================================
    // 讀旋鈕
    void ReadKnob()
    {
        var link = ArduinoLink.I;
        if (useArduino && link != null && link.connected)
            rawAngle = (link.knob / 1023f - 0.5f) * maxAngle * (invertKnob ? -1f : 1f);
        else
        {
            if (Input.GetKey(KeyCode.Q)) rawAngle -= 90f * Time.deltaTime;
            if (Input.GetKey(KeyCode.E)) rawAngle += 90f * Time.deltaTime;
        }
        rawAngle = Mathf.Clamp(rawAngle, -Half, Half);
        angle = Mathf.Lerp(angle, rawAngle, 1f - Mathf.Exp(-smooth * Time.deltaTime));
    }

    void TickSound()
    {
        int idx = Mathf.FloorToInt((angle + Half) / tickStep);
        if (lastTick == int.MinValue) { lastTick = idx; return; }
        if (idx != lastTick && Time.time - lastTickTime > 0.03f)
        {
            PlayOne(tickClip, tickVolume, Random.Range(0.95f, 1.05f));
            lastTickTime = Time.time;
        }
        lastTick = idx;
    }

    // =====================================================
    // 回合流程
    void StartRound(int i)
    {
        round = i; hold = 0; energy = 0;
        HintSystem.Progress(stepIndex, "knob." + rounds[Mathf.Clamp(i, 0, rounds.Length - 1)] + "." + i);
        timeLeft = Limit(i); lastShown = Mathf.CeilToInt(timeLeft);
        if (hum) hum.Stop();
        SetPointerVisible(true);
        foreach (var p in comboParts) p.go.SetActive(false);
        foreach (var l in comboLabels) l.gameObject.SetActive(false);

        switch (Type)
        {
            case RoundType.Calibrate:
                target = RandomAway(angle, 60f);
                break;
            case RoundType.Blind:
                target = RandomAway(angle, 80f);
                SetPointerVisible(false);
                break;
            case RoundType.Chase:
                chaseT = 0; target = Mathf.Clamp(angle, -chaseRange, chaseRange); NextChaseGoal();
                break;
            case RoundType.Combo:
                MakeCombo();
                break;
        }
        UpdateText();
    }

    void NextChaseGoal()
    {
        float g = target;
        for (int k = 0; k < 30; k++)
        {
            g = Random.Range(-chaseRange, chaseRange);
            if (Mathf.Abs(g - target) >= 60f) break;
        }
        chaseGoal = g;
        chaseLegSpeed = chaseDegPerSec * Random.Range(0.8f, 1.25f);
    }

    float Limit() { return Limit(round); }
    float Limit(int i)
    {
        switch (rounds[Mathf.Clamp(i, 0, rounds.Length - 1)])
        {
            case RoundType.Calibrate: return calibTime;
            case RoundType.Blind: return blindTime;
            case RoundType.Chase: return chaseTime;
            default: return comboTime;
        }
    }

    // 時間到：閃紅、震動、低鳴，這一輪換新位置重來
    IEnumerator RoundFail()
    {
        Leaderboard.AddMistake(stepIndex);
        busy = true; failing = true; red = 1f;
        if (hum) hum.Stop();
        SetPointerVisible(true);
        PlayOne(failClip, 0.9f, 1f);
        if (Type == RoundType.Blind) ShowZone(target, blindWidth, failColor, true);
        else if (Type == RoundType.Chase) ShowZone(target, chaseWidth, failColor, true);
        else if (Type == RoundType.Calibrate) ShowZone(target, calibWidth, failColor, true);
        SetHold(0f);
        if (progressText)
            progressText.text = "<color=#FF5A4D>時間到！星盤失控</color>\n這一輪重來";
        float t = 0;
        while (t < 1.4f)
        {
            t += Time.deltaTime;
            SetCore(failColor, 0.4f + 1.4f * red);
            yield return null;
        }
        failing = false;
        StartRound(round);
        busy = false;
    }

    void UpdateFailFx(bool active)
    {
        if (red > 0) red = Mathf.Max(0, red - Time.deltaTime * 0.8f);
        bool warning = active && !busy && Limit() > 0 && timeLeft <= warnTime;
        float warn = warning ? 0.3f + 0.25f * Mathf.Sin(Time.time * 10f) : 0f;
        float a = Mathf.Max(red * 0.8f, warn);
        warnRing.go.SetActive(a > 0.01f);
        warnRing.mat.color = new Color(failColor.r * glow, failColor.g * glow, failColor.b * glow, Mathf.Clamp01(a));
        Vector3 off = failing ? (Vector3)(Random.insideUnitCircle * red * shake * R) : Vector3.zero;
        fx.localPosition = fxBasePos + Vector3.Scale(off, fx.localScale);
    }

    IEnumerator RoundClear()
    {
        busy = true;
        if (hum) hum.Stop();
        SetPointerVisible(true);
        PlayOne(lockClip, 0.8f, 1f);
        if (celebration && roundSound) celebration.PlaySound(roundSound);

        // 揭曉位置並閃綠光
        if (Type == RoundType.Blind) ShowZone(target, blindWidth, okColor, true);
        else if (Type != RoundType.Combo) ShowZone(target, Type == RoundType.Chase ? chaseWidth : calibWidth, okColor, true);
        SetHold(1f, okColor);
        UpdatePips(round + 1);
        float t = 0;
        while (t < 1f)
        {
            t += Time.deltaTime;
            SetCore(okColor, 1.6f * (1f - t) + 0.4f);
            yield return null;
        }

        if (round + 1 >= rounds.Length) Finish();
        else StartRound(round + 1);
        busy = false;
    }

    void Finish()
    {
        finished = true;
        if (progressText) progressText.gameObject.SetActive(false);
        foreach (var p in comboParts) p.go.SetActive(false);
        foreach (var l in comboLabels) l.gameObject.SetActive(false);
        zoneRoot.gameObject.SetActive(false);
        SetHold(1f, okColor);
        SetCore(okColor, 0.8f);
        UpdatePips(rounds.Length);
        if (celebration) celebration.Play(clearMessage);
        if (guide) guide.Next();
    }

    float RandomAway(float from, float minDist)
    {
        float lim = Half - 15f, t = 0;
        for (int k = 0; k < 50; k++)
        {
            t = Random.Range(-lim, lim);
            if (Mathf.Abs(t - from) >= minDist) break;
        }
        return t;
    }

    void MakeCombo()
    {
        int n = Mathf.Max(1, comboCount);
        comboTargets = new float[n];
        float prev = angle;
        for (int i = 0; i < n; i++)
        {
            float t = 0;
            for (int k = 0; k < 80; k++)
            {
                t = RandomAway(prev, 50f);
                bool ok = true;
                for (int j = 0; j < i; j++) if (Mathf.Abs(t - comboTargets[j]) < 30f) ok = false;
                if (ok) break;
            }
            comboTargets[i] = t; prev = t;
        }
        comboIdx = 0;

        while (comboParts.Count < n)
        {
            var p = MakePart("ComboMark" + comboParts.Count, 6, fx);
            Arc(p.mesh, 0.80f * R, 0.90f * R, 1.0f * R, 0.6f, 1f, 0.6f, -comboZone / 2f, comboZone / 2f, 12);
            comboParts.Add(p);
            comboLabels.Add(MakeLabel("ComboNum", fx, 0.7f));
        }
        for (int i = 0; i < n; i++)
        {
            comboParts[i].go.SetActive(true);
            comboParts[i].go.transform.localEulerAngles = new Vector3(0, 0, -comboTargets[i] * mx);
            var lb = comboLabels[i];
            lb.gameObject.SetActive(true);
            lb.text = (i + 1).ToString();
            Vector3 pos = Dir(comboTargets[i]) * (0.66f * R);
            lb.transform.localPosition = pos + Vector3.forward * side * 0.004f;
        }
    }

    void UpdateComboMarks(bool inside)
    {
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
        for (int i = 0; i < comboTargets.Length; i++)
        {
            Color c; float k;
            if (i < comboIdx) { c = okColor; k = 1f; }
            else if (i == comboIdx) { c = inside ? goldColor : hotColor; k = pulse * 1.3f; }
            else { c = coldColor; k = 0.4f; }
            Tint(comboParts[i], c, k);
            comboLabels[i].color = new Color(c.r, c.g, c.b, i == comboIdx ? 1f : 0.6f);
        }
    }

    // =====================================================
    // 畫面
    void BuildVisuals()
    {
        Transform parent = pointerPivot.parent;
        fx = new GameObject("KnobFX").transform;
        fx.SetParent(parent, false);
        fx.localPosition = pointerPivot.localPosition;
        fx.localRotation = Quaternion.identity;
        Vector3 ls = parent ? parent.lossyScale : Vector3.one;
        fx.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);

        R = radius;
        if (ringRenderer)
        {
            Vector3 e = ringRenderer.bounds.extents;
            R = Mathf.Max(e.x, Mathf.Max(e.y, e.z));
        }
        R *= radiusScale;

        var cam = Camera.main;
        if (cam) side = Vector3.Dot(cam.transform.position - fx.position, fx.forward) > 0 ? 1f : -1f;
        mx = (zeroOnLeft && side > 0) ? -1f : 1f;

        // 中心光芒
        coreHalo = MakePart("CoreHalo", 0, fx);
        Arc(coreHalo.mesh, 0f, 0.35f * R, 0.75f * R, 0.5f, 0.25f, 0f, 0, 360, 64);
        core = MakePart("Core", 1, fx);
        Arc(core.mesh, 0f, 0.2f * R, 0.5f * R, 1f, 0.8f, 0f, 0, 360, 64);

        // 進度環
        holdBg = MakePart("HoldBg", 2, fx);
        Arc(holdBg.mesh, 0.60f * R, 0.63f * R, 0.66f * R, 1f, 1f, 1f, 0, 360, 96);
        Tint(holdBg, Color.white, 0.12f);
        holdArc = MakePart("HoldArc", 3, fx);

        // 刻度
        ticks = MakePart("Ticks", 4, fx);
        BuildTicks();
        Tint(ticks, Color.white, 0.9f);

        // 警告／失敗紅光
        warnRing = MakePart("WarnRing", 0, fx);
        Arc(warnRing.mesh, 0.95f * R, 1.25f * R, 1.6f * R, 0f, 1f, 0f, 0, 360, 72);
        warnRing.go.SetActive(false);
        fxBasePos = fx.localPosition;

        // 上方文字：縮到合適大小，放在數字圈的正上方、置中
        if (autoPlaceText && progressText)
        {
            Transform tt = progressText.transform;
            float sy = Mathf.Max(0.0001f, Mathf.Abs(tt.lossyScale.y));
            progressText.fontSize = 64;
            progressText.characterSize = textHeight * 1.8f * R * 10f / 64f / sy;
            progressText.anchor = TextAnchor.LowerCenter;
            progressText.alignment = TextAlignment.Center;
            progressText.lineSpacing = 1f;
            tt.position = fx.position + fx.up * (1.55f * R) + fx.forward * side * 0.01f;
        }

        // 光區（旋轉 zoneRoot 來移動）
        zoneRoot = new GameObject("Zone").transform;
        zoneRoot.SetParent(fx, false);
        zoneHalo = MakePart("ZoneHalo", 5, zoneRoot);
        zoneBand = MakePart("ZoneBand", 6, zoneRoot);
        zoneRoot.gameObject.SetActive(false);

        // 指針光點
        cursorRoot = new GameObject("Cursor").transform;
        cursorRoot.SetParent(fx, false);
        cursor = MakePart("CursorDot", 7, cursorRoot);
        Arc(cursor.mesh, 0f, 0.03f * R, 0.07f * R, 1f, 1f, 0f, 0, 360, 24);
        cursor.go.transform.localPosition += new Vector3(0, 0.9f * R, 0);
        Tint(cursor, Color.white, 1.5f);

        // 數字 0~10
        if (showNumbers && numberCount > 1)
        {
            for (int i = 0; i < numberCount; i++)
            {
                float a = -Half + i * maxAngle / (numberCount - 1);
                var lb = MakeLabel("Num" + i, fx, 0.55f);
                lb.text = i.ToString();
                lb.color = new Color(1f, 0.95f, 0.8f, 0.85f);
                lb.transform.localPosition = Dir(a) * (1.28f * R) + Vector3.forward * side * 0.004f;
            }
        }

        // 回合燈
        for (int i = 0; i < rounds.Length; i++)
        {
            var p = MakePart("Pip" + i, 7, fx);
            Arc(p.mesh, 0f, 0.035f * R, 0.07f * R, 1f, 1f, 0f, 0, 360, 24);
            float x = (i - (rounds.Length - 1) / 2f) * 0.2f * R;
            p.go.transform.localPosition += new Vector3(x, -1.25f * R, 0);
            pips.Add(p);
        }
        UpdatePips(0);
        SetHold(0f);
        SetCore(coldColor, 0.25f);
    }

    void BuildTicks()
    {
        var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
        int count = Mathf.RoundToInt(maxAngle / tickStep);
        for (int i = 0; i <= count; i++)
        {
            float a = -Half + i * tickStep;
            bool major = i % 5 == 0;
            float r0 = (major ? 1.02f : 1.04f) * R, r1 = (major ? 1.16f : 1.10f) * R;
            float hw = (major ? 0.012f : 0.006f) * R;
            Vector3 d = Dir(a), p = new Vector3(d.y, -d.x, 0) * hw;
            int b = v.Count;
            v.Add(d * r0 - p); v.Add(d * r0 + p); v.Add(d * r1 + p); v.Add(d * r1 - p);
            Color c = new Color(1f, 0.95f, 0.85f, major ? 1f : 0.45f);
            col.Add(c); col.Add(c); col.Add(c); col.Add(c);
            tri.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        ticks.mesh.Clear();
        ticks.mesh.SetVertices(v); ticks.mesh.SetColors(col); ticks.mesh.SetTriangles(tri, 0);
        ticks.mesh.RecalculateBounds();
    }

    void IdleVisuals()
    {
        if (finished) { SetCore(okColor, 0.6f + 0.2f * Mathf.Sin(Time.time * 2f)); return; }
        zoneRoot.gameObject.SetActive(false);
        SetCore(coldColor, 0.2f + 0.08f * Mathf.Sin(Time.time * 1.5f));
    }

    void ShowZone(float center, float width, Color c, bool inside)
    {
        zoneRoot.gameObject.SetActive(true);
        zoneRoot.localEulerAngles = new Vector3(0, 0, -center * mx);
        if (!Mathf.Approximately(width, zoneWidthBuilt))
        {
            Arc(zoneHalo.mesh, 0.70f * R, 0.90f * R, 1.12f * R, 0f, 1f, 0f, -width / 2f - 6f, width / 2f + 6f, 24);
            Arc(zoneBand.mesh, 0.80f * R, 0.90f * R, 1.0f * R, 0.85f, 1f, 0.85f, -width / 2f, width / 2f, 24);
            zoneWidthBuilt = width;
        }
        float pulse = inside ? 1.3f : 0.8f + 0.2f * Mathf.Sin(Time.time * 5f);
        Tint(zoneBand, c, pulse);
        Tint(zoneHalo, c, pulse * 0.6f);
    }

    void SetHold(float p) { SetHold(p, Color.Lerp(goldColor, okColor, p * p)); }
    void SetHold(float p, Color c)
    {
        p = Mathf.Clamp01(p);
        if (Mathf.Abs(p - holdBuilt) > 0.002f)
        {
            if (p <= 0.001f) holdArc.mesh.Clear();
            else Arc(holdArc.mesh, 0.59f * R, 0.63f * R, 0.67f * R, 1f, 1f, 1f, 0, 360f * p, Mathf.Max(2, Mathf.CeilToInt(96 * p)));
            holdBuilt = p;
        }
        Tint(holdArc, c, 1.4f);
    }

    void SetCore(Color c, float k)
    {
        ledCode = ToLed(c, k);
        Tint(core, c, k);
        Tint(coreHalo, c, k * 0.7f);
    }

    // ===== 三色燈：bit0 紅 bit1 綠 bit2 藍 =====
    static int ToLed(Color c, float k)
    {
        float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        if (m <= 0.001f || k < 0.1f) return 0;
        int code = 0;
        if (c.r >= 0.7f * m) code |= 1;
        if (c.g >= 0.7f * m) code |= 2;
        if (c.b >= 0.7f * m) code |= 4;
        return code;
    }

    void LateUpdate()
    {
        if (!useRgbLed || KeypadLink.I == null) return;
        int code;
        int cur = guide != null ? guide.Current : -1;
        if (cur < stepIndex) code = 0;                                   // 還沒到第一關：關
        else if (finished) code = cur <= stepIndex + 1 ? 2 : 0;         // 過關：綠，走去下一個魔法陣後關
        else if (round >= 0 && !busy && Limit() > 0 && timeLeft <= warnTime)
            code = (Time.time * 4f) % 1f < 0.5f ? 1 : 0;                // 最後 5 秒：紅燈閃
        else if (round >= 0 && !busy && Type == RoundType.Blind && !ledHintInBlind)
            code = 4;                                                    // 迷霧輪不給提示：藍
        else code = ledCode;
        if (code != ledSent && Time.unscaledTime - ledSendTime > 0.08f)
        {
            ledSent = code; ledSendTime = Time.unscaledTime;
            KeypadLink.I.Send("C" + code);
        }
    }

    void OnDisable() { if (useRgbLed && KeypadLink.I != null) KeypadLink.I.Send("C0"); ledSent = -1; }

    void UpdatePips() { UpdatePips(round); }
    void UpdatePips(int doneCount)
    {
        float pulse = 0.7f + 0.3f * Mathf.Sin(Time.time * 4f);
        for (int i = 0; i < pips.Count; i++)
        {
            if (i < doneCount) Tint(pips[i], okColor, 1.4f);
            else if (i == doneCount && !finished && round >= 0) Tint(pips[i], goldColor, pulse * 1.2f);
            else Tint(pips[i], Color.white, 0.25f);
        }
    }

    void SetPointerVisible(bool on)
    {
        foreach (var r in pointerRenderers) if (r) r.enabled = on;
        cursorRoot.gameObject.SetActive(on);
    }

    void UpdateText()
    {
        if (!progressText) return;
        string title = "", tip = "";
        switch (Type)
        {
            case RoundType.Calibrate: title = "校準"; tip = "把指針轉進光區，停 " + calibHold + " 秒"; break;
            case RoundType.Blind: title = "迷霧"; tip = "指針消失了！看光芒、聽聲音指引夥伴"; break;
            case RoundType.Chase: title = "追星"; tip = "星光在移動！跟住它，把能量充滿"; break;
            case RoundType.Combo: title = "密碼"; tip = "依序轉到 1 → 2 → 3"; break;
        }
        progressText.richText = true;
        string head = "第 " + (round + 1) + " 輪 / " + rounds.Length + "・<color=#FFD54A>" + title + "</color>\n";
        int fs = progressText.fontSize > 0 ? progressText.fontSize * 3 / 4 : 0;
        if (Limit() > 0)
        {
            string col = timeLeft <= warnTime ? "#FF5A4D" : "#FFFFFF";
            head = head.TrimEnd('\n') + "　<color=" + col + ">" + Mathf.Max(0, lastShown) + " 秒</color>\n";
        }
        progressText.text = fs > 0 ? head + "<size=" + fs + ">" + tip + "</size>" : head + tip;
    }

    // =====================================================
    // 小工具
    static Vector3 Dir(float deg)
    {
        float a = deg * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(a) * mx, Mathf.Cos(a), 0);
    }

    Part MakePart(string name, int layer, Transform parent)
    {
        var p = new Part();
        p.go = new GameObject(name);
        p.go.transform.SetParent(parent, false);
        p.go.transform.localPosition = new Vector3(0, 0, side * 0.0015f * (layer + 1));
        p.mesh = new Mesh { name = name };
        p.go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
        var mr = p.go.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        p.mat = new Material(Shader.Find("Sprites/Default"));
        p.mat.renderQueue = 3000 + 10 + layer;
        mr.sharedMaterial = p.mat;
        mr.sortingOrder = 10 + layer;
        return p;
    }

    TextMesh MakeLabel(string name, Transform parent, float scale)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localRotation = side > 0 ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
        var t = go.AddComponent<TextMesh>();
        t.anchor = TextAnchor.MiddleCenter;
        t.alignment = TextAlignment.Center;
        t.fontSize = 64;
        t.characterSize = R * 0.04f * scale;
        var mr = go.GetComponent<MeshRenderer>();
        Font f = progressText ? progressText.font : null;
        if (!f) f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f) { t.font = f; mr.sharedMaterial = f.material; }
        mr.sortingOrder = 30;
        return t;
    }

    void Tint(Part p, Color c, float k)
    {
        k *= glow;
        p.mat.color = new Color(c.r * k, c.g * k, c.b * k, Mathf.Clamp01(c.a));
    }

    // 三層半徑的弧形色帶（可做柔邊光暈）
    static void Arc(Mesh m, float rIn, float rMid, float rOut, float aIn, float aMid, float aOut,
                    float a0, float a1, int seg)
    {
        m.Clear();
        seg = Mathf.Max(1, seg);
        var v = new Vector3[(seg + 1) * 3];
        var c = new Color[v.Length];
        var tri = new int[seg * 12];
        for (int i = 0; i <= seg; i++)
        {
            Vector3 d = Dir(Mathf.Lerp(a0, a1, (float)i / seg));
            v[i * 3] = d * rIn; v[i * 3 + 1] = d * rMid; v[i * 3 + 2] = d * rOut;
            c[i * 3] = new Color(1, 1, 1, aIn); c[i * 3 + 1] = new Color(1, 1, 1, aMid); c[i * 3 + 2] = new Color(1, 1, 1, aOut);
        }
        int k = 0;
        for (int i = 0; i < seg; i++)
        {
            int b = i * 3, n = b + 3;
            for (int r = 0; r < 2; r++)
            {
                tri[k++] = b + r; tri[k++] = b + r + 1; tri[k++] = n + r + 1;
                tri[k++] = b + r; tri[k++] = n + r + 1; tri[k++] = n + r;
            }
        }
        m.vertices = v; m.colors = c; m.triangles = tri;
        m.RecalculateBounds();
    }

    // =====================================================
    // 音效（沒指定就用程式合成）
    void BuildAudio()
    {
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false; sfx.spatialBlend = 0f;
        hum = gameObject.AddComponent<AudioSource>();
        hum.playOnAwake = false; hum.loop = true; hum.spatialBlend = 0f;
        beepClip = Tone("Beep", new[] { 1000f }, 0.1f, 30f, true);
        if (!failClip) failClip = Tone("Fail", new[] { 70f, 105f, 141f }, 0.8f, 5f, true);
        hum.clip = Tone("Hum", new[] { 110f, 220f, 330f }, 1f, 0f, false);
        if (!tickClip) tickClip = Tone("Tick", new[] { 2400f, 3700f }, 0.04f, 120f, true);
        if (!lockClip) lockClip = Tone("Lock", new[] { 880f, 1320f, 1760f }, 0.7f, 6f, true);
    }

    void PlayOne(AudioClip c, float vol, float pitch)
    {
        if (!c || !sfx) return;
        sfx.pitch = pitch;
        sfx.PlayOneShot(c, vol);
    }

    static AudioClip Tone(string name, float[] freqs, float len, float decay, bool attack)
    {
        int sr = 44100, n = Mathf.Max(1, (int)(sr * len));
        var d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float env = Mathf.Exp(-t * decay) * (attack ? Mathf.Min(1f, t * 400f) : 1f);
            float s = 0;
            for (int f = 0; f < freqs.Length; f++) s += Mathf.Sin(2f * Mathf.PI * freqs[f] * t) / (f + 1);
            d[i] = s * 0.5f * env;
        }
        var clip = AudioClip.Create(name, n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
