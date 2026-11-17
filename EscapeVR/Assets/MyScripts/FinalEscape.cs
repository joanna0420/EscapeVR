using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

// 結局：第四關完成後
//   1. 指示走到寶箱前 → 靠近出現「按 ○ 打開寶箱」
//   2. 寶箱發光、金鑰匙浮出來 → 「按 ○ 拿起鑰匙」
//   3. 鑰匙拿在手上 → 指示去黃色的鎖 → 「按 ○ 用鑰匙開鎖」
//   4. 鎖碎掉、門打開 → 跳出「恭喜逃脫」大畫面
// 鑰匙、提示框、結局畫面、音效都由程式產生。
//
// 設定：建空物件掛上這個腳本，把「寶箱」和「黃色的鎖」兩個物件拖進來就好。
public class FinalEscape : MonoBehaviour
{
    [Header("必填：拖這兩個")]
    public Transform chest;
    public Transform yellowLock;

    [Header("流程")]
    public GuideManager guide;
    [Tooltip("GuideManager 走到第幾步開始結局（第四關完成後那一步）")]
    public int startStep = 8;
    public float interactRange = 2.2f;
    public KeyCode padButton = KeyCode.JoystickButton2;   // PS4 的 ○
    public KeyCode keyboardKey = KeyCode.F;

    [Header("選填")]
    [Tooltip("寶箱前的魔法陣（例如 Teleportation Anchor (7)），要去寶箱時才亮")]
    public GameObject chestMarker;
    [Tooltip("鎖前面的指示物，要去開鎖時才亮")]
    public GameObject lockMarker;
    [Tooltip("想用自己的鑰匙模型就拖進來，留空會自動做一把金鑰匙")]
    public GameObject keyObject;
    [Tooltip("寶箱的蓋子（子物件）。場景裡保持打開的樣子就好，遊戲開始時會自動蓋上")]
    public Transform chestLid;
    [Tooltip("蓋子『蓋上』時的 Rotation（X Y Z）")]
    public Vector3 lidClosedRotation = new Vector3(-125.321f, 77.021f, -405.067f);
    Quaternion lidOpenRot;
    bool lidHeld;
    Vector3 keyFloat;
    public float keySize = 1.3f;
    [Tooltip("寶箱／鎖上方金色指引光的亮度，0 = 關掉")]
    public float beaconBrightness = 0.8f;
    public GameTimer gameTimer;

    [Header("開鎖之後")]
    [Tooltip("要打開的門（可放 1 或 2 扇；第 2 扇會往反方向開）")]
    public Transform[] doors;
    [Tooltip("門要轉幾度打開（繞哪個軸就填哪一格）")]
    public Vector3 doorOpenEuler = new Vector3(0, 100, 0);
    public float doorTime = 1.6f;
    [Tooltip("門軸在另一邊就打勾")]
    public bool hingeOtherSide = false;
    public int shardCount = 26;

    [Header("文字")]
    public string hintChest = "四道封印都解開了！走到寶箱前面";
    public string hintKey = "寶箱裡有一把金鑰匙";
    public string hintLock = "帶著鑰匙，去打開黃色的鎖";
    public string promptOpen = "打開寶箱";
    [Tooltip("沒有設定蓋子（寶箱本來就開著）時用的提示")]
    public string promptSearch = "搜尋寶箱";
    public string promptTake = "拿起鑰匙";
    public string promptUnlock = "用鑰匙開鎖";
    public string finalTitle = "恭喜逃脫！";
    public string finalSubtitle = "E S C A P E   S U C C E S S";
    public Color goldColor = new Color(1f, 0.82f, 0.32f);

    enum State { Idle, ToChest, KeyOut, HasKey, Done }
    State state = State.Idle;
    bool busy;
    Transform cam, key;
    Light beacon;
    Font font;
    AudioSource sfx;
    AudioClip openClip, takeClip, clickClip, fanfareClip, shatterClip, doorClip;
    Material goldMat;

    // UI
    Canvas canvas;
    RectTransform pill;
    Text pillText;
    CanvasGroup pillGroup;
    string pillShown;

    void Start()
    {
        if (!guide) guide = FindFirstObjectByType<GuideManager>();
        if (!gameTimer) gameTimer = FindFirstObjectByType<GameTimer>();
        if (guide && guide.hintText) font = guide.hintText.font;
        if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (chestLid)
        {
            // 寶箱若有自己的動畫會一直把蓋子轉回去，先關掉
            foreach (var an in chest.GetComponentsInChildren<Animator>()) an.enabled = false;
            foreach (var an in chest.GetComponentsInChildren<Animation>()) an.enabled = false;
            lidOpenRot = chestLid.localRotation;
            chestLid.localRotation = Quaternion.Euler(lidClosedRotation);
            lidHeld = true;
            foreach (var r in chestLid.GetComponentsInChildren<Renderer>())
                if (r.isPartOfStaticBatch)
                    Debug.LogWarning("FinalEscape：寶箱蓋子被勾了 Static，Play 時不會動。請把 Chest 和 Chest_Lid 右上角的 Static 取消勾選。");
        }
        if (chestMarker) chestMarker.SetActive(false);
        if (lockMarker) lockMarker.SetActive(false);

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false; sfx.spatialBlend = 0f;
        openClip = Tone(new[] { 392f, 523.3f, 659.3f, 784f, 1046.5f }, 0.09f, 1.6f, 3f);
        takeClip = Tone(new[] { 880f, 1318.5f }, 0.06f, 0.5f, 7f);
        clickClip = Tone(new[] { 180f, 90f }, 0.05f, 0.4f, 12f);
        shatterClip = Noise(0.7f, 9f);
        doorClip = Tone(new[] { 70f, 82f, 98f }, 0.35f, 1.6f, 2.5f);
        fanfareClip = Tone(new[] { 523.3f, 659.3f, 784f, 1046.5f, 1318.5f, 1568f }, 0.13f, 3.2f, 1.6f);

        BuildKey();
        BuildUI();

        var lg = new GameObject("Beacon");
        lg.transform.SetParent(transform, false);
        beacon = lg.AddComponent<Light>();
        beacon.type = LightType.Point; beacon.color = goldColor; beacon.range = 3f; beacon.intensity = 0f;
        beacon.enabled = false;
    }

    void Update()
    {
        if (!cam && Camera.main) cam = Camera.main.transform;
        if (state == State.Idle)
        {
            if (guide && guide.Current >= startStep && chest && yellowLock && cam) { state = State.ToChest; }
            else return;
        }

        if (chestMarker) chestMarker.SetActive(state == State.ToChest || state == State.KeyOut);
        if (lockMarker) lockMarker.SetActive(state == State.HasKey);

        // 鑰匙浮在寶箱上：慢慢轉、上下飄
        if (state == State.KeyOut && !busy && key)
        {
            key.Rotate(0, 90f * Time.deltaTime, 0, Space.World);
            key.position = keyFloat + Vector3.up * 0.05f * Mathf.Sin(Time.time * 2f);
        }

        // 目標上方的金色指引光
        Transform goal = state == State.HasKey ? yellowLock : (state == State.ToChest || state == State.KeyOut ? chest : null);
        beacon.enabled = goal && state != State.Done;
        if (goal)
        {
            Bounds b = GetBounds(goal);
            beacon.transform.position = new Vector3(b.center.x, b.max.y + 0.4f, b.center.z);
            beacon.intensity = beaconBrightness * (1f + 0.4f * Mathf.Sin(Time.time * 3f));
        }

        if (busy || state == State.Done) { ShowPrompt(null); return; }

        bool pressed = !StageBriefing.IsOpen && (VRPad.ADown || Input.GetKeyDown(padButton) || Input.GetKeyDown(keyboardKey));
        switch (state)
        {
            case State.ToChest:
                SetHint(hintChest);
                if (Near(chest)) { ShowPrompt(chestLid ? promptOpen : promptSearch); if (pressed) StartCoroutine(OpenChest()); }
                else ShowPrompt(null);
                break;
            case State.KeyOut:
                SetHint(hintKey);
                if (Near(chest)) { ShowPrompt(promptTake); if (pressed) StartCoroutine(TakeKey()); }
                else ShowPrompt(null);
                break;
            case State.HasKey:
                SetHint(hintLock);
                if (Near(yellowLock)) { ShowPrompt(promptUnlock); if (pressed) StartCoroutine(Unlock()); }
                else ShowPrompt(null);
                break;
        }
    }

    void LateUpdate()
    {
        // 還沒開箱前，每一幀都把蓋子壓在蓋上的角度
        if (lidHeld && chestLid) chestLid.localRotation = Quaternion.Euler(lidClosedRotation);
        // 提示框淡入淡出 + 輕微呼吸
        if (!pill) return;
        float target = pillShown != null ? 1f : 0f;
        pillGroup.alpha = Mathf.MoveTowards(pillGroup.alpha, target, Time.unscaledDeltaTime * 6f);
        pill.localScale = Vector3.one * (1f + 0.03f * Mathf.Sin(Time.unscaledTime * 4f));
    }

    // =====================================================
    IEnumerator OpenChest()
    {
        busy = true;
        lidHeld = false;
        Play(openClip, 0.8f);
        Vector3 baseScale = chest.localScale;
        Bounds b = GetBounds(chest);
        key.gameObject.SetActive(true);
        Vector3 from = b.center, to = keyFloat = KeyFloatPos();
        Quaternion lid0 = chestLid ? chestLid.localRotation : Quaternion.identity, lid1 = lidOpenRot;
        float t = 0;
        while (t < 1.4f)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / 1.4f), e = 1f - Mathf.Pow(1f - k, 3f);
            // 蓋子掀開（稍微彈過頭再回來）
            if (chestLid) chestLid.localRotation = Quaternion.SlerpUnclamped(lid0, lid1, Back(Mathf.Clamp01(t / 0.8f)));
            // 寶箱彈一下
            float punch = t < 0.35f ? Mathf.Sin(t / 0.35f * Mathf.PI) * 0.08f : 0f;
            chest.localScale = baseScale * (1f + punch);
            // 鑰匙從箱子裡升起
            key.position = Vector3.Lerp(from, to, e);
            key.localScale = Vector3.one * keySize * e;
            key.Rotate(0, 500f * (1f - k) * Time.deltaTime + 90f * Time.deltaTime, 0, Space.World);
            yield return null;
        }
        chest.localScale = baseScale;
        state = State.KeyOut;
        busy = false;
    }

    IEnumerator TakeKey()
    {
        busy = true;
        Play(takeClip, 0.8f);
        Vector3 p0 = key.position; Quaternion r0 = key.rotation; Vector3 s0 = key.localScale;
        float t = 0;
        while (t < 0.6f)
        {
            t += Time.deltaTime;
            float e = Mathf.SmoothStep(0, 1, t / 0.6f);
            key.position = Vector3.Lerp(p0, HoldPos(), e) + Vector3.up * 0.15f * Mathf.Sin(e * Mathf.PI);
            key.rotation = Quaternion.Slerp(r0, HoldRot(), e);
            key.localScale = Vector3.Lerp(s0, Vector3.one * keySize * 0.55f, e);
            yield return null;
        }
        key.SetParent(cam, true);                       // 鑰匙跟著視線，拿在右下角
        state = State.HasKey;
        busy = false;
    }

    IEnumerator Unlock()
    {
        busy = true;
        key.SetParent(null, true);
        Bounds b = GetBounds(yellowLock);
        Vector3 dir = (b.center - cam.position).normalized;
        float reach = Mathf.Max(0.25f, b.extents.magnitude * 0.6f);
        Vector3 p0 = key.position, p1 = b.center - dir * (reach + 0.25f), p2 = b.center - dir * reach * 0.5f;
        Quaternion r0 = key.rotation, r1 = Quaternion.FromToRotation(Vector3.down, dir);
        Vector3 s0 = key.localScale, s1 = Vector3.one * keySize;

        float t = 0;
        while (t < 0.7f)                                // 飛到鎖前面
        {
            t += Time.deltaTime; float e = Mathf.SmoothStep(0, 1, t / 0.7f);
            key.position = Vector3.Lerp(p0, p1, e);
            key.rotation = Quaternion.Slerp(r0, r1, e);
            key.localScale = Vector3.Lerp(s0, s1, e);
            yield return null;
        }
        t = 0;
        while (t < 0.3f)                                // 插進去
        {
            t += Time.deltaTime;
            key.position = Vector3.Lerp(p1, p2, t / 0.3f);
            yield return null;
        }
        Play(clickClip, 1f);
        t = 0;
        while (t < 0.4f)                                // 轉動
        {
            t += Time.deltaTime;
            key.rotation = r1 * Quaternion.Euler(0, 90f * Mathf.Clamp01(t / 0.4f), 0);
            yield return null;
        }
        Play(clickClip, 1f);

        Vector3 lp = yellowLock.position, ls = yellowLock.localScale;
        Quaternion lr = yellowLock.rotation;
        t = 0;
        while (t < 0.45f)                               // 鎖抖動
        {
            t += Time.deltaTime;
            yellowLock.position = lp + Random.insideUnitSphere * 0.03f;
            yield return null;
        }
        // 鎖碎掉：碎片往外噴、落下、縮小消失
        yellowLock.gameObject.SetActive(false);
        key.gameObject.SetActive(false);
        Play(shatterClip, 1f);
        int n = Mathf.Max(8, shardCount);
        var shards = new Transform[n]; var vel = new Vector3[n]; var spin = new Vector3[n];
        float sz = Mathf.Clamp(b.extents.magnitude * 0.22f, 0.04f, 0.2f);
        for (int i = 0; i < n; i++)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var col = g.GetComponent<Collider>(); if (col) Destroy(col);
            g.GetComponent<Renderer>().sharedMaterial = goldMat;
            shards[i] = g.transform;
            shards[i].position = b.center + Vector3.Scale(Random.insideUnitSphere, b.extents);
            shards[i].localScale = new Vector3(Random.Range(0.5f, 1.3f), Random.Range(0.5f, 1.3f), Random.Range(0.3f, 0.9f)) * sz;
            shards[i].rotation = Random.rotation;
            vel[i] = (shards[i].position - b.center).normalized * Random.Range(1.2f, 3.2f) - dir * Random.Range(0.3f, 1.5f) + Vector3.up * Random.Range(0.8f, 2.4f);
            spin[i] = Random.insideUnitSphere * 720f;
        }
        beacon.transform.position = b.center - dir * 0.3f;      // 碎掉瞬間閃一下金光
        t = 0;
        while (t < 1.3f)
        {
            t += Time.deltaTime; float k = t / 1.3f;
            beacon.intensity = 5f * Mathf.Clamp01(1f - t / 0.4f);
            for (int i = 0; i < n; i++)
            {
                vel[i] += Vector3.down * 9.8f * Time.deltaTime;
                shards[i].position += vel[i] * Time.deltaTime;
                shards[i].Rotate(spin[i] * Time.deltaTime, Space.Self);
                if (k > 0.6f) shards[i].localScale *= 1f - 4f * Time.deltaTime;
            }
            yield return null;
        }
        for (int i = 0; i < n; i++) Destroy(shards[i].gameObject);

        // 門打開
        if (doors != null && doors.Length > 0)
        {
            Play(doorClip, 0.9f);
            // 每扇門繞著自己「門邊的門軸」轉開（像一般的門），不是繞模型原點轉
            int doorCount = doors.Length;
            var doorPos = new Vector3[doorCount]; var doorRot = new Quaternion[doorCount]; var doorHinge = new Vector3[doorCount]; var doorSign = new float[doorCount];
            for (int i = 0; i < doorCount; i++)
            {
                if (!doors[i]) continue;
                doorPos[i] = doors[i].position; doorRot[i] = doors[i].rotation;
                doorSign[i] = i % 2 == 0 ? 1f : -1f;
                doorHinge[i] = DoorHinge(doors[i], (i % 2 == 0) != hingeOtherSide);
            }
            float doorAngle = Mathf.Abs(doorOpenEuler.y) > 0.01f ? doorOpenEuler.y : 100f;
            t = 0;
            while (t < doorTime)
            {
                t += Time.deltaTime; float e = Mathf.SmoothStep(0, 1, t / doorTime);
                for (int i = 0; i < doorCount; i++)
                {
                    if (!doors[i]) continue;
                    Quaternion doorQ = Quaternion.AngleAxis(doorAngle * e * doorSign[i], Vector3.up);
                    doors[i].SetPositionAndRotation(doorHinge[i] + doorQ * (doorPos[i] - doorHinge[i]), doorQ * doorRot[i]);
                }
                yield return null;
            }
        }
        yield return new WaitForSeconds(0.3f);

        state = State.Done;
        beacon.enabled = false;
        // 把引導走到最後一步（提示文字會變成「恭喜逃脫」、計時停止）
        if (guide)
        {
            int guard = 0;
            while (guide.steps != null && guide.Current < guide.steps.Length && guard++ < 30) guide.Next();
        }
        yield return null; yield return null;
        yield return StartCoroutine(FinaleScreen());
    }

    // =====================================================
    // 恭喜逃脫大畫面
    IEnumerator FinaleScreen()
    {
        Play(fanfareClip, 0.9f);
        string timeLine = "";
        if (gameTimer && gameTimer.timerText)
        {
            Match m = Regex.Match(gameTimer.timerText.text, @"\d\d:\d\d");
            if (m.Success) timeLine = "剩餘時間  " + m.Value;
        }

        var root = new GameObject("Finale", typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)root.transform;
        rt.SetParent(canvas.transform, false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.sizeDelta = Vector2.zero;
        var group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;

        Sprite fade = MakeSprite(256, 1, (u, v) => Mathf.SmoothStep(0, 1, Mathf.Min(u, 1f - u) / 0.28f));
        Sprite soft = MakeSprite(128, 128, (u, v) => { float r = Radius(u, v); float k = Mathf.Clamp01(1f - r); return k * k; });
        Sprite burst = MakeSprite(256, 256, (u, v) =>
        {
            float r = Radius(u, v), ang = Mathf.Atan2(v - .5f, u - .5f);
            float s = 0.5f + 0.5f * Mathf.Cos(ang * 16f), s2 = 0.5f + 0.5f * Mathf.Cos(ang * 5f + 1f);
            return Mathf.Pow(s, 4f) * (0.5f + 0.5f * s2) * Mathf.Pow(Mathf.Clamp01(1f - r), 1.2f) * Mathf.Clamp01(r / 0.1f);
        });
        Sprite star = MakeSprite(64, 64, (u, v) =>
        {
            float x = Mathf.Abs(u - .5f) * 2f, y = Mathf.Abs(v - .5f) * 2f;
            return Mathf.Clamp01((1f - (Mathf.Sqrt(x) + Mathf.Sqrt(y))) * 3f);
        });

        Image dim = Img("Dim", rt, null, new Color(0.03f, 0.02f, 0.10f, 0f), Vector2.zero, Vector2.zero);
        dim.rectTransform.anchorMin = Vector2.zero; dim.rectTransform.anchorMax = Vector2.one;
        Image raysA = Img("RaysA", rt, burst, goldColor, new Vector2(0, 60), new Vector2(2300, 2300));
        Image raysB = Img("RaysB", rt, burst, new Color(1f, 0.95f, 0.75f), new Vector2(0, 60), new Vector2(1500, 1500));
        Image glow = Img("Glow", rt, soft, goldColor, new Vector2(0, 60), new Vector2(1500, 620));
        Image band = Img("Band", rt, fade, new Color(0.10f, 0.06f, 0.22f, 0.85f), new Vector2(0, 60), new Vector2(1920, 300));
        Image l1 = Img("Line1", rt, fade, goldColor, new Vector2(0, 216), new Vector2(1500, 4));
        Image l2 = Img("Line2", rt, fade, goldColor, new Vector2(0, -96), new Vector2(1500, 4));

        var stars = new List<Image>(); var seeds = new List<float>();
        for (int i = 0; i < 34; i++)
        {
            float sz = Random.Range(18f, 54f);
            Vector2 p = new Vector2(Random.Range(-900f, 900f), Random.Range(-480f, 500f));
            if (Mathf.Abs(p.y - 60f) < 170f) p.y += p.y > 60f ? 190f : -190f;      // 避開大字
            stars.Add(Img("Star", rt, star, new Color(1f, 0.95f, 0.75f, 0f), p, new Vector2(sz, sz)));
            seeds.Add(Random.Range(0f, 10f));
        }

        Text title = Txt("Title", rt, 170, Color.white, new Vector2(0, 70), new Vector2(1800, 240));
        title.fontStyle = FontStyle.Bold; title.text = finalTitle;
        var grad = title.gameObject.AddComponent<CelebrationGradient>();
        grad.top = new Color(1f, 0.98f, 0.78f); grad.bottom = new Color(1f, 0.66f, 0.14f);
        var ol = title.gameObject.AddComponent<Outline>();
        ol.effectColor = new Color(0.30f, 0.12f, 0f, 0.95f); ol.effectDistance = new Vector2(4, -4);
        var sh = title.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.6f); sh.effectDistance = new Vector2(0, -10);
        var titleGroup = title.gameObject.AddComponent<CanvasGroup>();

        Text sub = Txt("Sub", rt, 40, new Color(1f, 0.95f, 0.8f, 0f), new Vector2(0, -150), new Vector2(1800, 60));
        sub.text = finalSubtitle;
        Text time = Txt("Time", rt, 54, new Color(goldColor.r, goldColor.g, goldColor.b, 0f), new Vector2(0, -240), new Vector2(1800, 80));
        time.fontStyle = FontStyle.Bold; time.text = timeLine;

        float t = 0;
        while (true)                                    // 一直留在畫面上
        {
            t += Time.unscaledDeltaTime;
            float a = Mathf.Clamp01(t / 0.7f), e = 1f - Mathf.Pow(1f - a, 3f);
            float breathe = 1f + 0.04f * Mathf.Sin(t * 2.2f);

            dim.color = new Color(0.03f, 0.02f, 0.10f, 0.78f * e);
            raysA.rectTransform.localEulerAngles = new Vector3(0, 0, t * 10f);
            raysB.rectTransform.localEulerAngles = new Vector3(0, 0, -t * 16f);
            raysA.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.34f * e);
            raysB.color = new Color(1f, 0.95f, 0.75f, 0.22f * e);
            raysA.rectTransform.localScale = raysB.rectTransform.localScale = Vector3.one * (0.5f + 0.5f * e) * breathe;
            glow.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.6f * e);
            glow.rectTransform.localScale = Vector3.one * e * breathe;
            band.rectTransform.localScale = new Vector3(e, 1, 1);
            l1.rectTransform.localScale = l2.rectTransform.localScale = new Vector3(e, 1, 1);

            float ta = Mathf.Clamp01((t - 0.25f) / 0.45f);
            float pop = ta < 1f ? Mathf.Lerp(2.6f, 1f, Back(ta)) : 1f + 0.02f * Mathf.Sin(t * 3f);
            title.rectTransform.localScale = Vector3.one * pop;
            titleGroup.alpha = Mathf.Clamp01(ta * 2f);

            float sa = Mathf.Clamp01((t - 0.9f) / 0.5f);
            sub.color = new Color(1f, 0.95f, 0.8f, 0.9f * sa);
            float tm = Mathf.Clamp01((t - 1.3f) / 0.5f);
            time.color = new Color(goldColor.r, goldColor.g, goldColor.b, tm);
            time.rectTransform.anchoredPosition = new Vector2(0, -240 - 20f * (1f - tm));

            for (int i = 0; i < stars.Count; i++)
            {
                float tw = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * (1.5f + seeds[i] * 0.25f) + seeds[i] * 7f), 3f);
                stars[i].color = new Color(1f, 0.95f, 0.75f, tw * e);
                stars[i].rectTransform.localScale = Vector3.one * (0.6f + 0.6f * tw);
                stars[i].rectTransform.localEulerAngles = new Vector3(0, 0, t * 20f + seeds[i] * 40f);
            }
            yield return null;
        }
    }

    static float Radius(float u, float v) { return Mathf.Sqrt((u - .5f) * (u - .5f) + (v - .5f) * (v - .5f)) * 2f; }
    static float Back(float x)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    // =====================================================
    // 小工具
    bool Near(Transform target)
    {
        Bounds b = GetBounds(target);
        Vector3 a = cam.position, c = b.center; a.y = c.y = 0;
        return Vector3.Distance(a, c) <= interactRange + Mathf.Max(b.extents.x, b.extents.z);
    }

    static Bounds GetBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one * 0.5f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    Vector3 KeyFloatPos()
    {
        Bounds b = GetBounds(chest);
        return new Vector3(b.center.x, b.max.y + 0.35f, b.center.z);
    }
    Vector3 HoldPos() { return cam.TransformPoint(new Vector3(0.28f, -0.2f, 0.6f)); }
    Quaternion HoldRot() { return cam.rotation * Quaternion.Euler(20f, 0f, -35f); }

    void SetHint(string s)
    {
        if (guide && guide.hintText && guide.hintText.text != s) guide.hintText.text = s;
    }

    void ShowPrompt(string s)
    {
        pillShown = s;
        if (s != null) pillText.text = "按 <color=#FFD152>A 鍵</color> " + s;
    }

    // 找門軸：門板比較寬的那個水平方向的其中一邊
    Vector3 DoorHinge(Transform door, bool firstSide)
    {
        var rs = door.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return door.position;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        Vector3 axis = b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
        float half = b.size.x >= b.size.z ? b.extents.x : b.extents.z;
        return b.center + axis * half * (firstSide ? -1f : 1f);
    }

    void Play(AudioClip c, float vol) { if (sfx && c) sfx.PlayOneShot(c, vol); }

    // 自動做一把金鑰匙（握把圓環 + 鑰匙桿 + 兩個齒）
    void BuildKey()
    {
        key = keyObject ? keyObject.transform : new GameObject("GoldenKey").transform;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Standard");
        var mat = new Material(sh);
        Color gold = new Color(1f, 0.78f, 0.2f);
        mat.color = gold;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", gold);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.85f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.8f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", gold * 0.9f);
        goldMat = mat;
        if (keyObject) { key.gameObject.SetActive(false); return; }

        for (int i = 0; i < 16; i++)                    // 握把圓環
        {
            float a = i / 16f * Mathf.PI * 2f;
            Part(PrimitiveType.Cube, mat, new Vector3(Mathf.Cos(a) * 0.06f, 0.09f + Mathf.Sin(a) * 0.06f, 0),
                 new Vector3(0.03f, 0.03f, 0.025f), a * Mathf.Rad2Deg);
        }
        Part(PrimitiveType.Cube, mat, new Vector3(0, -0.09f, 0), new Vector3(0.026f, 0.24f, 0.022f), 0);
        Part(PrimitiveType.Cube, mat, new Vector3(0.03f, -0.15f, 0), new Vector3(0.05f, 0.026f, 0.02f), 0);
        Part(PrimitiveType.Cube, mat, new Vector3(0.025f, -0.195f, 0), new Vector3(0.04f, 0.026f, 0.02f), 0);

        var lg = new GameObject("KeyLight");
        lg.transform.SetParent(key, false);
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point; l.color = goldColor; l.range = 2f; l.intensity = 1.2f;
        key.gameObject.SetActive(false);
    }

    void Part(PrimitiveType type, Material mat, Vector3 pos, Vector3 scale, float zRot)
    {
        var g = GameObject.CreatePrimitive(type);
        var col = g.GetComponent<Collider>();
        if (col) Destroy(col);
        g.transform.SetParent(key, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.transform.localEulerAngles = new Vector3(0, 0, zRot);
        g.GetComponent<Renderer>().sharedMaterial = mat;
    }

    void BuildUI()
    {
        var cgo = new GameObject("FinalEscapeCanvas", typeof(RectTransform));
        cgo.transform.SetParent(transform, false);
        canvas = cgo.AddComponent<Canvas>();
        if (UnityEngine.XR.XRSettings.isDeviceActive)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = Camera.main;
            canvas.planeDistance = 0.6f;
        }
        else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 400;
        var scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // 「按 ○ ……」提示框
        Sprite fill = Rounded(64, 30, 0), ring = Rounded(64, 30, 3);
        Image bg = Img("Prompt", cgo.transform, fill, new Color(0.07f, 0.06f, 0.16f, 0.9f), new Vector2(0, -230), new Vector2(520, 96));
        pill = bg.rectTransform;
        pillGroup = bg.gameObject.AddComponent<CanvasGroup>();
        pillGroup.alpha = 0f; pillGroup.blocksRaycasts = false;
        Img("Ring", pill, ring, goldColor, Vector2.zero, new Vector2(520, 96));
        pillText = Txt("Text", pill, 44, Color.white, Vector2.zero, new Vector2(500, 90));
        pillText.fontStyle = FontStyle.Bold;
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

    Text Txt(string name, Transform parent, int size, Color color, Vector2 pos, Vector2 box)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchoredPosition = pos; rt.sizeDelta = box;
        var t = go.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.color = color; t.alignment = TextAnchor.MiddleCenter;
        t.supportRichText = true; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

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

    // 碎裂聲：一陣快速衰減的雜音加幾個清脆的高音
    static AudioClip Noise(float len, float decay)
    {
        int sr = 44100, n = (int)(sr * len);
        var d = new float[n];
        var rnd = new System.Random(7);
        float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / sr;
            float white = (float)(rnd.NextDouble() * 2 - 1);
            lp += (white - lp) * 0.6f;
            float ting = Mathf.Sin(2f * Mathf.PI * 2637f * t) + Mathf.Sin(2f * Mathf.PI * 3520f * t) + Mathf.Sin(2f * Mathf.PI * 4699f * t);
            d[i] = (lp * 0.5f * Mathf.Exp(-t * decay) + ting * 0.08f * Mathf.Exp(-t * 6f)) * Mathf.Min(1f, t * 500f);
        }
        var clip = AudioClip.Create("Shatter", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }

    // 一串往上爬的音（step = 每個音間隔秒數）
    static AudioClip Tone(float[] freqs, float step, float len, float decay)
    {
        int sr = 44100, n = (int)(sr * len);
        var d = new float[n];
        for (int k = 0; k < freqs.Length; k++)
        {
            int start = (int)(sr * step * k);
            float dec = k == freqs.Length - 1 ? decay * 0.6f : decay;
            for (int i = start; i < n; i++)
            {
                float t = (float)(i - start) / sr, w = 2f * Mathf.PI * freqs[k] * t;
                d[i] += (Mathf.Sin(w) + 0.3f * Mathf.Sin(2f * w)) * Mathf.Min(1f, t * 300f) * Mathf.Exp(-t * dec) * 0.17f;
            }
        }
        var clip = AudioClip.Create("FinalEscapeTone", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}
