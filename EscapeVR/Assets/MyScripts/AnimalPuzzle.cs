using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 第四關：星獸召喚（新版）
// 玩家走進魔法陣 → 櫃子消失、召喚台升起 → 動物隨著光柱浮出來
// → VR 玩家描述給隊友 → 隊友把對應的卡片給樹莓派相機看
//
// Inspector 的欄位跟舊版一樣，連結不用重拉。共 3 輪，每輪玩法不同：
//   召喚：3 隻動物，由左到右收服
//   剪影：4 隻動物只看得到黑色剪影，要用形狀描述；收服的瞬間才會現出原形
//   換位：5 隻動物每隔幾秒會互換位置，永遠要先收「現在最左邊」那一隻
//
// 新的效果：召喚光柱、下一隻要收的石台圓環會閃金光、收服時噴出星屑和音效、
//           放錯卡整排圓環閃紅光，沒拖音效檔也會有程式合成的聲音。
// 鍵盤測試：按 0~7 當作把那張卡放到相機下。
public class AnimalPuzzle : MonoBehaviour
{
    public GuideManager guide;
    public int stepIndex = 7;

    [Header("動物：第幾格 = 卡片編號。留空就自動長出積木動物")]
    public GameObject[] animals = new GameObject[8];
    public string[] names = { "貓", "狗", "馬", "羊", "斑馬", "熊", "大象", "長頸鹿" };
    public bool autoBlockAnimals = true;
    public float animalSize = 0.45f;         // 積木動物最長邊（公尺）
    [Range(0f, 1f)] public float animalGlow = 0.25f;   // 積木動物自己發光的程度

    [Header("召喚台：Slots 留空就自動蓋一座")]
    public Transform[] slots;                // 動物浮出來的位置（由左到右）
    public float slotSpacing = 0.6f;         // 石台之間的間距
    [Tooltip("石台排成往玩家彎的圓弧，數字越小彎得越厲害（0 = 排成直線）")]
    public float arcRadius = 1.3f;
    public float floatHeight = 0.8f;         // 動物飄在離地多高
    public float pillarHeight = 0.65f;       // 石柱多高
    public Color stageColor = new Color(0.17f, 0.14f, 0.25f);
    public Color ringColor = new Color(0.36f, 1f, 0.69f);

    [Header("這一關開始時要藏起來的東西（例如櫃子、海報）")]
    public GameObject[] hideWhenStart;

    [Header("文字：留空就自動做一個")]
    public TextMesh infoText;
    public Color infoColor = Color.black;    // 自動文字的顏色
    public Celebration celebration;
    public string clearMessage = "第四關完成！";
    public AudioClip appearSound, okSound, wrongSound;

    [Header("每一輪要召喚幾隻")]
    public int[] lengths = { 3, 4, 5 };

    [Header("動畫")]
    public float riseHeight = 1.5f;     // 從多低的地方浮上來
    public float riseTime = 1.5f;
    public float spinSpeed = 45f;       // 動物慢慢轉
    public float bobHeight = 0.08f;     // 上下飄
    public bool faceCamera = false;     // 用圖片板(Quad)時打勾，會一直面向玩家
    public bool showPiStatus = true;    // 樹莓派沒連線時在文字裡提示

    public enum Mode { Normal, Silhouette, Shuffle }
    [Header("新版玩法")]
    [Tooltip("每一輪的玩法，數量不夠時後面的輪都用最後一種")]
    public Mode[] modes = { Mode.Normal, Mode.Silhouette, Mode.Shuffle };
    [Tooltip("換位輪：每隔幾秒換一次位置")]
    public float shuffleEvery = 10f;
    public Color nextColor = new Color(1f, 0.8f, 0.3f);      // 下一隻要收的圓環
    public Color wrongColor = new Color(1f, 0.2f, 0.15f);    // 放錯卡
    [Range(0, 1)] public float volume = 0.6f;

    static readonly string[] modeName = { "召喚", "剪影", "換位" };
    static readonly string[] modeTip =
    {
        "告訴夥伴是什麼動物",
        "只有剪影，用形狀描述",
        "會換位置，先收最左邊",
    };

    List<int> targets = new List<int>();
    int[] slotOf = new int[0];          // 第 k 隻現在在第幾個石台
    bool[] alive = new bool[0];         // 第 k 隻還沒被收服
    Vector3[] curPos = new Vector3[0];
    Vector3[] baseScale;
    int round = -1, pos;
    bool busy, finished, started, rising;
    string msg = ""; int msgKind;       // 1 = 好消息（綠），2 = 壞消息（紅）
    Transform cam, stage;

    Material[] ringMats;
    Material darkMat, sparkMat;
    Light stageLight; Color lightBase;
    float wrongT, shuffleT, movingT;
    readonly Dictionary<Renderer, Material[]> savedMats = new Dictionary<Renderer, Material[]>();
    AudioSource src;
    AudioClip pAppear, pOk, pWrong, pShuffle;

    void Start()
    {
        if (Camera.main) cam = Camera.main.transform;

        src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false; src.spatialBlend = 0f;
        pAppear = Tone(new[] { 196f, 293.66f, 392f, 587.33f, 783.99f }, 0.09f, 3f, false);
        pOk = Tone(new[] { 659.25f, 987.77f, 1318.5f }, 0.08f, 6f, false);
        pWrong = Tone(new[] { 150f, 110f }, 0.2f, 4f, true);
        pShuffle = Tone(new[] { 523.25f, 440f, 523.25f, 440f }, 0.07f, 10f, false);

        // 1) 沒指定 Slots → 自動蓋召喚台
        if (slots == null || slots.Length == 0) BuildStage();

        // 2) 沒指定動物 → 自動長積木動物
        if (animals == null || animals.Length < 8)
        {
            var old = animals;
            animals = new GameObject[8];
            if (old != null) for (int i = 0; i < old.Length && i < 8; i++) animals[i] = old[i];
        }
        if (autoBlockAnimals)
            for (int i = 0; i < 8; i++)
                if (!animals[i])
                    animals[i] = BlockAnimal.Create((BlockAnimal.Kind)i, animalSize, null, animalGlow).gameObject;

        baseScale = new Vector3[animals.Length];
        for (int i = 0; i < animals.Length; i++)
        {
            if (!animals[i]) continue;
            baseScale[i] = animals[i].transform.localScale;
            animals[i].SetActive(false);
        }
        if (infoText) { infoText.richText = true; infoText.text = ""; }

        darkMat = MakeMat(new Color(0.02f, 0.02f, 0.05f), 0f);
        sparkMat = MakeMat(nextColor, 3f);
    }

    Mode ModeOf(int r)
    {
        if (modes == null || modes.Length == 0) return Mode.Normal;
        return modes[Mathf.Clamp(r, 0, modes.Length - 1)];
    }

    void Update()
    {
        if (finished || guide == null) return;
        if (guide.Current != stepIndex)
        {
            if (CardLink.I != null) CardLink.I.Clear();   // 還沒到這關，亂放的卡不算
            return;
        }
        if (!started) { started = true; StartCoroutine(Intro()); return; }
        if (round < 0) return;

        Animate();
        Rings();

        if (busy || StageBriefing.IsOpen)
        {
            if (CardLink.I != null) CardLink.I.Clear();
            return;
        }

        // 換位輪：時間到就互換位置
        if (ModeOf(round) == Mode.Shuffle)
        {
            if (movingT > 0)
            {
                movingT -= Time.deltaTime;
                if (CardLink.I != null) CardLink.I.Clear();   // 正在換位時放的卡不算
                UpdateText();
                return;
            }
            shuffleT += Time.deltaTime;
            if (shuffleT >= shuffleEvery) { shuffleT = 0; Shuffle(); }
        }

        // 鍵盤測試：按 0~7 當作把那張卡放到相機下
        foreach (char c in Input.inputString)
            if (c >= '0' && c <= '9') Answer(c - '0');

        // 樹莓派送來的卡片
        if (CardLink.I != null)
        {
            int id;
            while (CardLink.I.cards.TryDequeue(out id)) Answer(id);
        }

        UpdateText();
    }

    // 關卡開場：櫃子消失、召喚台升起
    IEnumerator Intro()
    {
        busy = true;
        if (hideWhenStart != null)
            foreach (var g in hideWhenStart) if (g) g.SetActive(false);

        if (stage)
        {
            // 讓召喚台正面朝向玩家，這樣「由左到右」一定是玩家看到的左到右
            if (cam)
            {
                Vector3 d = cam.position - stage.position;
                d.y = 0;
                if (d.sqrMagnitude > 0.01f) stage.rotation = Quaternion.LookRotation(d);
            }
            stage.gameObject.SetActive(true);
            Sound(appearSound, pAppear);
            float t = 0;
            while (t < 1f)
            {
                t += Time.deltaTime;
                float e = Mathf.SmoothStep(0, 1, t);
                stage.localScale = new Vector3(1, e, 1);
                yield return null;
            }
            stage.localScale = Vector3.one;
        }
        StartCoroutine(StartRound(0));
    }

    IEnumerator StartRound(int r)
    {
        busy = true; rising = true;
        round = r;
        HintSystem.Progress(stepIndex, "animal." + ModeOf(r) + "." + r);
        pos = 0;
        msg = ""; msgKind = 0;
        shuffleT = 0; movingT = 0;

        // 隨機挑 n 隻不重複的動物
        var pool = new List<int>();
        for (int i = 0; i < animals.Length; i++) if (animals[i]) pool.Add(i);
        int n = Mathf.Min(lengths[Mathf.Min(r, lengths.Length - 1)], Mathf.Min(slots.Length, pool.Count));
        targets.Clear();
        for (int k = 0; k < n; k++)
        {
            int j = Random.Range(0, pool.Count);
            targets.Add(pool[j]);
            pool.RemoveAt(j);
        }

        // 這一輪用中間的幾個石台
        int first = (slots.Length - n) / 2;
        slotOf = new int[n]; alive = new bool[n]; curPos = new Vector3[n];
        for (int k = 0; k < n; k++) { slotOf[k] = first + k; alive[k] = true; curPos[k] = slots[first + k].position; }

        UpdateText("召喚中…");
        Sound(appearSound, pAppear);

        // 從下面浮上來，每個石台一道光柱
        var beams = new Transform[n];
        for (int k = 0; k < n; k++)
        {
            var a = animals[targets[k]];
            a.transform.localScale = baseScale[targets[k]];
            a.transform.position = curPos[k] - Vector3.up * riseHeight;
            a.SetActive(true);
            if (ModeOf(r) == Mode.Silhouette) Darken(a);
            beams[k] = MakeBeam(curPos[k]);
        }
        float t = 0;
        while (t < riseTime)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / riseTime);
            float e = Mathf.SmoothStep(0, 1, u);
            for (int k = 0; k < n; k++)
            {
                animals[targets[k]].transform.position = curPos[k] - Vector3.up * riseHeight * (1 - e);
                if (beams[k])
                {
                    float w = 0.34f * (1f - u * 0.7f);
                    beams[k].localScale = new Vector3(w, 1.3f, w);
                    var m = beams[k].GetComponent<Renderer>().material;
                    Color c = ringColor; c.a = 0.45f * Mathf.Sin(u * Mathf.PI);
                    m.color = c;
                }
            }
            yield return null;
        }
        for (int k = 0; k < n; k++) if (beams[k]) Destroy(beams[k].gameObject);

        if (CardLink.I != null) CardLink.I.Clear();
        rising = false;
        busy = false;
    }

    // 現在該收哪一隻：還沒收服的裡面最左邊的
    int NextIndex()
    {
        int best = -1;
        for (int k = 0; k < alive.Length; k++)
            if (alive[k] && (best < 0 || slotOf[k] < slotOf[best])) best = k;
        return best;
    }

    void Answer(int id)
    {
        if (busy || movingT > 0) return;
        if (id < 0 || id >= animals.Length || !animals[id]) return;
        int k = targets.IndexOf(id);
        if (k >= 0 && !alive[k]) return;       // 已經收服的卡又被看到，不理它
        int next = NextIndex();
        if (next < 0) return;

        if (k == next)
        {
            Sound(okSound, pOk, 1f + 0.08f * pos);
            msg = "收服了「" + Name(id) + "」！"; msgKind = 1;
            HintSystem.Advance();
            alive[k] = false;
            Restore(animals[id]);              // 剪影現出原形
            StartCoroutine(Collect(id));
            pos++;
            if (pos >= targets.Count) StartCoroutine(RoundClear());
        }
        else
        {
            Leaderboard.AddMistake(stepIndex);
            Sound(wrongSound, pWrong);
            msg = "不對，那是「" + Name(id) + "」"; msgKind = 2;
            wrongT = 0.7f;
        }
    }

    void Shuffle()
    {
        var who = new List<int>();
        for (int k = 0; k < alive.Length; k++) if (alive[k]) who.Add(k);
        if (who.Count < 2) return;

        var s = new List<int>();
        foreach (int k in who) s.Add(slotOf[k]);
        bool same = true;
        for (int tries = 0; tries < 20 && same; tries++)
        {
            for (int i = s.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int tmp = s[i]; s[i] = s[j]; s[j] = tmp;
            }
            same = true;
            for (int i = 0; i < who.Count; i++) if (s[i] != slotOf[who[i]]) same = false;
        }
        for (int i = 0; i < who.Count; i++) slotOf[who[i]] = s[i];

        movingT = 1.1f;
        msg = "換位了！先收最左邊"; msgKind = 2;
        Sound(null, pShuffle);
    }

    IEnumerator Collect(int id)
    {
        var tr = animals[id].transform;
        Vector3 s0 = baseScale[id];
        Burst(tr.position);
        float t = 0;
        while (t < 0.6f)
        {
            t += Time.deltaTime;
            float k = t / 0.6f;
            float s = k < 0.45f ? Mathf.Lerp(1f, 1.35f, k / 0.45f) : Mathf.Lerp(1.35f, 0f, (k - 0.45f) / 0.55f);
            tr.localScale = s0 * s;
            tr.position += Vector3.up * Time.deltaTime * 1.3f;
            tr.Rotate(0, 500f * Time.deltaTime, 0, Space.World);
            yield return null;
        }
        animals[id].SetActive(false);
        tr.localScale = s0;
    }

    IEnumerator RoundClear()
    {
        busy = true;
        UpdateText();
        yield return new WaitForSeconds(1.5f);
        foreach (int id in targets) if (animals[id]) Restore(animals[id]);
        if (round + 1 < lengths.Length)
        {
            StartCoroutine(StartRound(round + 1));
        }
        else
        {
            finished = true;
            if (infoText) infoText.text = clearMessage;
            if (celebration) celebration.Play(clearMessage);
            guide.Next();
            yield return new WaitForSeconds(3f);
            if (infoText) infoText.text = "";
        }
    }

    void Animate()
    {
        for (int k = 0; k < targets.Count; k++)
        {
            var a = animals[targets[k]];
            if (!a || !a.activeSelf) continue;
            var tr = a.transform;

            if (faceCamera && cam)
            {
                Vector3 d = tr.position - cam.position;
                d.y = 0;
                if (d.sqrMagnitude > 0.001f) tr.rotation = Quaternion.LookRotation(d);
            }
            else if (k < alive.Length && alive[k]) tr.Rotate(0, spinSpeed * Time.deltaTime, 0, Space.World);

            if (!rising && k < alive.Length && alive[k])   // 浮好之後上下飄；換位時滑到新的石台
            {
                Vector3 goal = slots[slotOf[k]].position;
                curPos[k] = Vector3.Lerp(curPos[k], goal, 1f - Mathf.Exp(-5f * Time.deltaTime));
                float hop = Mathf.Clamp01(Vector3.Distance(curPos[k], goal) / slotSpacing) * 0.25f;   // 換位時跳高一點
                tr.position = curPos[k] + Vector3.up * (Mathf.Sin(Time.time * 2f + k) * bobHeight + hop);
            }
        }
    }

    // 石台圓環的顏色：下一隻要收的閃金光、空的變暗、放錯全部閃紅
    void Rings()
    {
        if (wrongT > 0) wrongT -= Time.deltaTime;
        float bad = Mathf.Clamp01(wrongT / 0.7f);
        if (stageLight) stageLight.color = Color.Lerp(lightBase, wrongColor, bad);
        if (ringMats == null) return;

        int next = busy ? -1 : NextIndex();
        for (int s = 0; s < ringMats.Length; s++)
        {
            int who = -1;
            for (int k = 0; k < alive.Length; k++) if (alive[k] && slotOf[k] == s) who = k;

            Color c; float power;
            if (who < 0) { c = ringColor; power = 0.35f; }
            else if (who == next) { c = nextColor; power = 2.6f + 1.4f * Mathf.Sin(Time.time * 6f); }
            else { c = ringColor; power = 2.2f; }
            if (bad > 0) { c = Color.Lerp(c, wrongColor, bad); power = Mathf.Lerp(power, 4f, bad); }
            SetGlow(ringMats[s], c, power);
        }
    }

    void UpdateText(string extra = null)
    {
        if (!infoText || finished) return;
        int m = (int)ModeOf(round);
        string s = "第 " + (round + 1) + " 輪 / " + lengths.Length + "　" + modeName[m] + "\n";
        s += "由左到右收服：" + pos + " / " + targets.Count;
        if (!string.IsNullOrEmpty(extra)) s += "\n" + extra;
        else if (msg != "") s += "\n" + (msgKind == 1 ? "<color=#0B8A35>" : msgKind == 2 ? "<color=#C4201A>" : "<color=#333333>") + msg + "</color>";
        else s += "\n" + modeTip[m];
        if (showPiStatus && (CardLink.I == null || !CardLink.I.Alive)) s += "\n（樹莓派未連線）";
        if (infoText.text != s) infoText.text = s;
    }

    string Name(int id) { return id >= 0 && id < names.Length ? names[id] : id.ToString(); }

    // ---------- 剪影 ----------
    void Darken(GameObject a)
    {
        foreach (var r in a.GetComponentsInChildren<Renderer>(true))
        {
            if (savedMats.ContainsKey(r)) continue;
            var old = r.sharedMaterials;
            savedMats[r] = old;
            var dark = new Material[old.Length];
            for (int i = 0; i < dark.Length; i++) dark[i] = darkMat;
            r.sharedMaterials = dark;
        }
    }

    void Restore(GameObject a)
    {
        foreach (var r in a.GetComponentsInChildren<Renderer>(true))
        {
            Material[] old;
            if (!savedMats.TryGetValue(r, out old)) continue;
            r.sharedMaterials = old;
            savedMats.Remove(r);
        }
    }

    // ---------- 特效 ----------
    Transform MakeBeam(Vector3 at)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        var c = go.GetComponent<Collider>(); if (c) Destroy(c);
        go.name = "SummonBeam";
        go.transform.position = at + Vector3.up * 0.4f;
        go.transform.localScale = new Vector3(0.34f, 1.3f, 0.34f);
        var r = go.GetComponent<Renderer>();
        var m = new Material(Shader.Find("Sprites/Default"));
        m.color = new Color(ringColor.r, ringColor.g, ringColor.b, 0f);
        r.material = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    void Burst(Vector3 at)
    {
        for (int i = 0; i < 12; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var c = go.GetComponent<Collider>(); if (c) Destroy(c);
            go.name = "Spark";
            go.transform.position = at;
            go.transform.localScale = Vector3.one * Random.Range(0.02f, 0.045f);
            go.transform.rotation = Random.rotation;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = sparkMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Vector3 v = Random.onUnitSphere * Random.Range(0.8f, 1.8f); v.y = Mathf.Abs(v.y) + 0.6f;
            StartCoroutine(Spark(go.transform, v));
        }
    }

    IEnumerator Spark(Transform t, Vector3 v)
    {
        float life = Random.Range(0.5f, 0.9f), age = 0;
        Vector3 s0 = t.localScale;
        while (age < life && t)
        {
            age += Time.deltaTime;
            v += Vector3.down * 3.5f * Time.deltaTime;
            t.position += v * Time.deltaTime;
            t.Rotate(400f * Time.deltaTime, 300f * Time.deltaTime, 0);
            t.localScale = s0 * (1f - age / life);
            yield return null;
        }
        if (t) Destroy(t.gameObject);
    }

    // ---------- 聲音：有拖音效檔就用，沒有就用程式合成的 ----------
    void Sound(AudioClip clip, AudioClip fallback, float pitch = 1f)
    {
        var c = clip ? clip : fallback;
        if (!c || !src) return;
        src.pitch = pitch;
        src.PlayOneShot(c, volume);
    }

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
                d[i] += v * env * 0.28f;
            }
        }
        for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(d[i], -1f, 1f);
        var clip = AudioClip.Create("AnimalTone", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }

    // =====================================================================
    //  自動蓋召喚台：一排石台 + 發光圓環 + 燈 + 文字
    //  這個物件的位置 = 中間那個石台的底（請貼在地板上）
    // =====================================================================
    void BuildStage()
    {
        stage = new GameObject("Stage").transform;
        stage.SetParent(transform, false);
        stage.localPosition = Vector3.zero;

        Material stone = MakeMat(stageColor, 0f);

        // 石台數量 = 最多的那一輪要幾隻（預設 5 個）
        int count = 1;
        foreach (int n in lengths) if (n > count) count = n;
        if (count > 8) count = 8;

        float top = Mathf.Max(pillarHeight, 0.2f);                 // 石柱頂端的高度
        float fy = Mathf.Max(floatHeight, top + 0.4f);             // 動物至少飄在石柱上方 0.4
        slots = new Transform[count];
        ringMats = new Material[count];
        for (int k = 0; k < count; k++)
        {
            // 召喚台正面 (+Z) 會轉向玩家，所以玩家的「左邊」是 +X
            float x = ((count - 1) / 2f - k) * slotSpacing;
            float z = 0f;
            if (arcRadius > 0.05f)
            {
                // 沿著圓弧排：中間的石台不動，兩端往玩家那邊(+Z)彎過來，才不會卡進後面的牆
                float a = x / arcRadius;
                x = Mathf.Sin(a) * arcRadius;
                z = (1f - Mathf.Cos(a)) * arcRadius;
            }
            ringMats[k] = MakeMat(ringColor, 2.2f);                 // 每個石台自己的圓環，才能各自變色

            Part(PrimitiveType.Cylinder, stone, new Vector3(x, 0.06f,  z), new Vector3(0.5f, 0.06f, 0.5f));   // 底座
            Part(PrimitiveType.Cylinder, stone, new Vector3(x, (0.12f + top) / 2,  z), new Vector3(0.42f, (top - 0.12f) / 2, 0.42f));   // 石柱
            Part(PrimitiveType.Cylinder, ringMats[k], new Vector3(x, top + 0.005f,  z), new Vector3(0.36f, 0.005f, 0.36f));  // 發光圓環
            Part(PrimitiveType.Cylinder, stone, new Vector3(x, top + 0.01f,  z), new Vector3(0.28f, 0.006f, 0.28f));  // 圓環中間蓋黑，變成一圈

            var s = new GameObject("Slot" + (k + 1)).transform;
            s.SetParent(stage, false);
            s.localPosition = new Vector3(x, fy,  z);
            slots[k] = s;
        }

        // 一盞燈，房間暗的時候也看得到動物
        var lg = new GameObject("StageLight");
        lg.transform.SetParent(stage, false);
        lg.transform.localPosition = new Vector3(0, fy + 0.6f, 0.8f);
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 5f;
        l.intensity = 3f;
        l.color = new Color(0.85f, 1f, 0.92f);
        stageLight = l; lightBase = l.color;

        // 文字
        if (!infoText)
        {
            var tg = new GameObject("AnimalInfo");
            tg.transform.SetParent(stage, false);
            tg.transform.localPosition = new Vector3(0, fy + 0.85f, 0);
            tg.transform.localRotation = Quaternion.Euler(0, 180f, 0);   // 3D Text 要背對玩家才讀得到正面
            var tm = tg.AddComponent<TextMesh>();
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f)
            {
                tm.font = f;
                tg.GetComponent<MeshRenderer>().sharedMaterial = f.material;
            }
            tm.fontSize = 64;
            tm.characterSize = 0.018f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = infoColor;
            tm.fontStyle = FontStyle.Bold;
            tm.richText = true;
            infoText = tm;
        }

        stage.gameObject.SetActive(false);   // 走進魔法陣才升起來
    }

    void Part(PrimitiveType type, Material m, Vector3 p, Vector3 scale)
    {
        var go = GameObject.CreatePrimitive(type);
        var c = go.GetComponent<Collider>();
        if (c) Destroy(c);
        go.transform.SetParent(stage, false);
        go.transform.localPosition = p;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
    }

    Material MakeMat(Color c, float emission)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Standard");
        var m = new Material(sh);
        m.color = c;
        if (emission > 0 && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        return m;
    }

    static void SetGlow(Material m, Color c, float power)
    {
        if (!m) return;
        m.color = c;
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * Mathf.Max(0f, power));
    }
}
