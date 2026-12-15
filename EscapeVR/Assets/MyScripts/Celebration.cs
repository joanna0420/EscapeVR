using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// 過關慶祝畫面（四關共用）：
// 畫面變暗 → 緞帶從中間展開 → 金色大字彈出 → 背後光芒旋轉、一道亮光掃過 → 淡出
// 所有圖案都由程式產生，不需要素材，也沒有粒子。
// 用法不變：celebration.Play("第一關完成！");
public class Celebration : MonoBehaviour
{
    public Text bigText;
    public AudioSource audioSource;
    public AudioClip successClip;
    public float showTime = 2.5f;

    [Header("精美版設定")]
    [Tooltip("大字下面的小字，留空就不顯示")]
    public string subtitle = "—  STAGE CLEAR  —";
    public Color textTop = new Color(1f, 0.97f, 0.72f);
    public Color textBottom = new Color(1f, 0.70f, 0.18f);
    public Color bandColor = new Color(0.10f, 0.06f, 0.22f, 0.82f);
    public Color goldColor = new Color(1f, 0.82f, 0.32f);
    [Range(0, 1)] public float dimAmount = 0.45f;
    [Tooltip("緞帶高度（相對大字字級）")]
    public float bandHeight = 2.6f;
    [Tooltip("沒有指定 Success Clip 時，自動產生一段過關音效")]
    public bool autoSound = true;

    RectTransform fx, band, lineTop, lineBottom, rays, glow, shine;
    Image dimImg, raysImg, glowImg;
    Text subText;
    CanvasGroup fxGroup, textGroup;
    Vector3 textBaseScale = Vector3.one;
    float width = 1920f;
    bool built;

    void Start()
    {
        Build();
        Hide();
    }

    public void Play(string msg)
    {
        if (!bigText) return;
        Build();
        StopAllCoroutines();
        StartCoroutine(Run(msg));
    }

    public void PlaySound(AudioClip clip)
    {
        if (audioSource && clip) audioSource.PlayOneShot(clip);
    }

    void Hide()
    {
        if (bigText) bigText.gameObject.SetActive(false);
        if (fx) fx.gameObject.SetActive(false);
    }

    // =====================================================
    IEnumerator Run(string msg)
    {
        PlaySound(successClip);
        bigText.text = msg;
        bigText.gameObject.SetActive(true);
        fx.gameObject.SetActive(true);
        fx.position = bigText.rectTransform.position;
        if (subText) subText.text = subtitle;

        float h = Mathf.Max(60f, bigText.fontSize * bandHeight);
        float tIn = 0.55f, tOut = 0.45f, total = tIn + showTime + tOut, t = 0;
        float spin = Random.Range(0f, 360f);

        while (t < total)
        {
            t += Time.deltaTime;
            float a = Mathf.Clamp01(t / tIn);                       // 進場 0→1
            float o = Mathf.Clamp01((total - t) / tOut);            // 退場 1→0
            float e = 1f - Mathf.Pow(1f - a, 3f);                   // ease out

            fxGroup.alpha = o;
            dimImg.color = new Color(0, 0, 0, dimAmount * e);

            // 緞帶與上下金線
            band.sizeDelta = new Vector2(width, h * o);
            band.localScale = new Vector3(e, 1, 1);
            float lw = width * 0.8f * e;
            lineTop.sizeDelta = lineBottom.sizeDelta = new Vector2(lw, 4f);
            lineTop.anchoredPosition = new Vector2(0, h * 0.5f * o + 6f);
            lineBottom.anchoredPosition = new Vector2(0, -h * 0.5f * o - 6f);

            // 背後光芒
            float breathe = 1f + 0.04f * Mathf.Sin(t * 3f);
            rays.localEulerAngles = new Vector3(0, 0, spin + t * 18f);
            rays.localScale = Vector3.one * (0.6f + 0.4f * e) * breathe;
            raysImg.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.38f * e);
            glow.localScale = Vector3.one * e * breathe;
            glowImg.color = new Color(goldColor.r, goldColor.g, goldColor.b, 0.55f * e);

            // 大字：放大彈入
            float ta = Mathf.Clamp01((t - 0.12f) / 0.38f);
            float pop = ta < 1f ? Mathf.Lerp(2.4f, 1f, Back(ta)) : 1f + 0.015f * Mathf.Sin(t * 4f);
            bigText.transform.localScale = textBaseScale * pop;
            textGroup.alpha = Mathf.Clamp01(ta * 2f) * o;

            // 小字
            if (subText)
            {
                float sa = Mathf.Clamp01((t - 0.5f) / 0.4f);
                subText.color = new Color(1f, 0.95f, 0.8f, sa * 0.9f);
                subText.rectTransform.anchoredPosition = new Vector2(0, -h * 0.5f - 34f - 10f * (1f - sa));
            }

            // 掃過的亮光
            float sw = Mathf.Clamp01((t - 0.45f) / 0.7f);
            shine.anchoredPosition = new Vector2(Mathf.Lerp(-width * 0.55f, width * 0.55f, sw), 0);
            shine.sizeDelta = new Vector2(Mathf.Max(120f, h * 0.9f), h * 2.2f);

            yield return null;
        }
        bigText.transform.localScale = textBaseScale;
        Hide();
    }

    static float Back(float x)   // 稍微衝過頭再回來
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    // =====================================================
    void Build()
    {
        if (built || !bigText) return;
        built = true;

        // 戴頭盔時，原本的螢幕 UI（Screen Space Overlay）在頭盔裡看不到：
        // 把大字搬到自己的看板上，飄在玩家前方並跟著頭
        if (UnityEngine.XR.XRSettings.isDeviceActive && bigText.canvas &&
            bigText.canvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            var cgo = new GameObject("CelebrationVRCanvas", typeof(RectTransform));
            cgo.transform.SetParent(transform, false);
            var vc = cgo.AddComponent<Canvas>();
            VRPanel.Make(vc, 1.8f, 2.0f).followHead = true;
            cgo.AddComponent<CanvasScaler>();
            var brt = bigText.rectTransform;
            brt.SetParent(cgo.transform, false);
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(1600f, 260f);
        }

        Canvas canvas = bigText.canvas;
        if (canvas) width = Mathf.Max(800f, ((RectTransform)canvas.transform).rect.width);
        textBaseScale = bigText.transform.localScale;

        // 特效根節點：放在大字的正後面
        var go = new GameObject("CelebrationFX", typeof(RectTransform), typeof(CanvasGroup));
        fx = (RectTransform)go.transform;
        fx.SetParent(bigText.transform.parent, false);
        fx.SetSiblingIndex(bigText.transform.GetSiblingIndex());
        fx.sizeDelta = Vector2.zero;
        fxGroup = go.GetComponent<CanvasGroup>();
        fxGroup.blocksRaycasts = false; fxGroup.interactable = false;

        Sprite fade = MakeSprite(256, 1, (u, v) => Mathf.SmoothStep(0, 1, Mathf.Min(u, 1f - u) / 0.28f));
        Sprite soft = MakeSprite(128, 128, (u, v) =>
        {
            float r = Mathf.Sqrt((u - .5f) * (u - .5f) + (v - .5f) * (v - .5f)) * 2f;
            float k = Mathf.Clamp01(1f - r);
            return k * k;
        });
        Sprite burst = MakeSprite(256, 256, (u, v) =>
        {
            float x = u - .5f, y = v - .5f;
            float r = Mathf.Sqrt(x * x + y * y) * 2f;
            float ang = Mathf.Atan2(y, x);
            float s = 0.5f + 0.5f * Mathf.Cos(ang * 14f);
            float s2 = 0.5f + 0.5f * Mathf.Cos(ang * 5f + 1.3f);
            float k = Mathf.Clamp01(1f - r);
            return Mathf.Pow(s, 4f) * (0.55f + 0.45f * s2) * Mathf.Pow(k, 1.3f) * Mathf.Clamp01(r / 0.12f);
        });

        dimImg = NewImage("Dim", fx, null, new Vector2(20000, 20000)).GetComponent<Image>();
        dimImg.color = new Color(0, 0, 0, 0);

        rays = NewImage("Rays", fx, burst, new Vector2(width * 0.95f, width * 0.95f));
        raysImg = rays.GetComponent<Image>();
        glow = NewImage("Glow", fx, soft, new Vector2(width * 0.7f, width * 0.32f));
        glowImg = glow.GetComponent<Image>();

        band = NewImage("Band", fx, fade, new Vector2(width, 100));
        band.GetComponent<Image>().color = bandColor;
        band.gameObject.AddComponent<RectMask2D>();
        shine = NewImage("Shine", band, fade, new Vector2(160, 300));
        shine.localEulerAngles = new Vector3(0, 0, -20f);
        shine.GetComponent<Image>().color = new Color(1, 1, 1, 0.28f);

        lineTop = NewImage("LineTop", fx, fade, new Vector2(width * 0.8f, 4));
        lineBottom = NewImage("LineBottom", fx, fade, new Vector2(width * 0.8f, 4));
        lineTop.GetComponent<Image>().color = goldColor;
        lineBottom.GetComponent<Image>().color = goldColor;

        // 小字
        if (!string.IsNullOrEmpty(subtitle))
        {
            var sg = new GameObject("Subtitle", typeof(RectTransform));
            sg.transform.SetParent(fx, false);
            subText = sg.AddComponent<Text>();
            subText.font = bigText.font;
            subText.fontSize = Mathf.Max(14, bigText.fontSize * 3 / 10);
            subText.alignment = TextAnchor.MiddleCenter;
            subText.horizontalOverflow = HorizontalWrapMode.Overflow;
            subText.verticalOverflow = VerticalWrapMode.Overflow;
            subText.raycastTarget = false;
            subText.rectTransform.sizeDelta = new Vector2(width, 60);
            var so = sg.AddComponent<Outline>();
            so.effectColor = new Color(0, 0, 0, 0.6f);
        }

        // 大字：金色漸層 + 深色描邊 + 陰影
        bigText.color = Color.white;
        bigText.fontStyle = FontStyle.Bold;
        bigText.alignment = TextAnchor.MiddleCenter;
        bigText.horizontalOverflow = HorizontalWrapMode.Overflow;
        bigText.verticalOverflow = VerticalWrapMode.Overflow;
        bigText.raycastTarget = false;
        textGroup = bigText.GetComponent<CanvasGroup>();
        if (!textGroup) textGroup = bigText.gameObject.AddComponent<CanvasGroup>();
        textGroup.blocksRaycasts = false;
        var grad = bigText.GetComponent<CelebrationGradient>();
        if (!grad) grad = bigText.gameObject.AddComponent<CelebrationGradient>();
        grad.top = textTop; grad.bottom = textBottom;
        foreach (var old in bigText.GetComponents<Shadow>()) Destroy(old);   // 含舊的 Outline
        var ol = bigText.gameObject.AddComponent<Outline>();
        ol.effectColor = new Color(0.30f, 0.12f, 0f, 0.95f);
        ol.effectDistance = new Vector2(3, -3);
        var sh = bigText.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.6f);
        sh.effectDistance = new Vector2(0, -8);

        if (!successClip && autoSound) successClip = MakeFanfare();
    }

    RectTransform NewImage(string name, Transform parent, Sprite sprite, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        return rt;
    }

    static Sprite MakeSprite(int w, int h, System.Func<float, float, float> alpha)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = Mathf.Clamp01(alpha((x + .5f) / w, (y + .5f) / h));
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100f);
    }

    // 四個音往上爬的過關音效
    static AudioClip MakeFanfare()
    {
        int sr = 44100; float len = 1.6f;
        int n = (int)(sr * len);
        var d = new float[n];
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
        for (int k = 0; k < notes.Length; k++)
        {
            int start = (int)(sr * 0.11f * k);
            float hold = k == notes.Length - 1 ? 2.2f : 5f;
            for (int i = start; i < n; i++)
            {
                float t = (float)(i - start) / sr;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * hold);
                float w = 2f * Mathf.PI * notes[k] * t;
                d[i] += (Mathf.Sin(w) + 0.35f * Mathf.Sin(2f * w) + 0.15f * Mathf.Sin(3f * w)) * env * 0.16f;
            }
        }
        var clip = AudioClip.Create("Fanfare", n, 1, sr, false);
        clip.SetData(d, 0);
        return clip;
    }
}

// 讓 UI 文字上下漸層（上淺金、下深金）
public class CelebrationGradient : BaseMeshEffect
{
    public Color top = Color.white, bottom = Color.yellow;

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        var v = new UIVertex();
        float min = float.MaxValue, max = float.MinValue;
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref v, i);
            if (v.position.y < min) min = v.position.y;
            if (v.position.y > max) max = v.position.y;
        }
        float h = Mathf.Max(0.001f, max - min);
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref v, i);
            Color c = Color.Lerp(bottom, top, (v.position.y - min) / h);
            Color32 o = v.color;
            v.color = new Color(c.r * o.r / 255f, c.g * o.g / 255f, c.b * o.b / 255f, o.a / 255f);
            vh.SetUIVertex(v, i);
        }
    }
}
