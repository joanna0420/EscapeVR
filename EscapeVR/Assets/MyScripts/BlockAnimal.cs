using System.Collections.Generic;
using UnityEngine;

// 積木動物：不需要任何 3D 模型，按 Play 時用球、方塊、圓柱「長」出一隻會動的動物。
// 用法 1：AnimalPuzzle 的 Animals 留空，它會自動呼叫 BlockAnimal.Create 做出 8 隻。
// 用法 2：建一個空物件，掛這個腳本，Kind 選動物，按 Play 就看得到。
public class BlockAnimal : MonoBehaviour
{
    public enum Kind { Cat, Dog, Horse, Sheep, Zebra, Bear, Elephant, Giraffe }

    [Header("哪一種動物（順序 = 卡片編號 0~7）")]
    public Kind kind = Kind.Cat;

    [Header("最長的那一邊有多大（公尺）")]
    public float size = 0.6f;

    [Header("腳要不要擺動")]
    public bool walking = true;

    [Header("自己發光的程度（0 = 不發光，房間很暗時調高）")]
    [Range(0f, 1f)] public float glow = 0.25f;

    // ---------- 內部資料 ----------
    class P
    {
        public float bl, bh, bd, lh, lw;
        public float nl, nw, neckTilt, headTilt;
        public float hx, hy, hz, mx, my, mz;
        public float ers, erh;
        public int tn;
        public float tseg, tr = 0.04f, tcurl, tailAngle = 0.8f;
        public float tl, tw = 0.06f;
        public float speed = 6f;
        public string color, legColor, headColor, paw, hoof, muzzle, noseColor, eyeColor, earColor;
        public string mane, tailColor, tuft, ear;
        public Texture2D bodyMap, legMap, neckMap, headMap, maneMap, tailMap;
        public bool chest, hump;
    }

    const float R2D = Mathf.Rad2Deg;

    bool built;
    Transform model, G, body, neck, head, tail;
    Vector3 gBase;
    readonly List<Transform> legs = new List<Transform>();
    readonly List<float> legPhase = new List<float>();
    readonly List<Transform> tailSegs = new List<Transform>();
    readonly List<Transform> trunk = new List<Transform>();
    readonly List<Transform> ears = new List<Transform>();
    bool wag, swayNeck;
    float headZ, tailZ, tcurl, speed = 6f, t;

    static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

    // 讓別的腳本一行就做出一隻動物
    public static BlockAnimal Create(Kind kind, float size, Transform parent, float glow = 0.25f)
    {
        var go = new GameObject("BlockAnimal_" + kind);
        if (parent) go.transform.SetParent(parent, false);
        var a = go.AddComponent<BlockAnimal>();
        a.kind = kind;
        a.size = size;
        a.glow = glow;
        a.Build();
        return a;
    }

    void Start()
    {
        if (!built) Build();
    }

    public void Build()
    {
        if (built) return;
        built = true;
        t = Random.Range(0f, 10f);

        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        G = Group(model, 0, 0, 0);
        body = Group(G, 0, 0, 0);

        switch (kind)
        {
            case Kind.Cat: MakeCat(); break;
            case Kind.Dog: MakeDog(); break;
            case Kind.Horse: MakeHorse(); break;
            case Kind.Sheep: MakeSheep(); break;
            case Kind.Zebra: MakeZebra(); break;
            case Kind.Bear: MakeBear(); break;
            case Kind.Elephant: MakeElephant(); break;
            case Kind.Giraffe: MakeGiraffe(); break;
        }

        // 算出整隻的大小，縮放成 size，並把中心對到這個物件的位置
        bool first = true;
        Bounds b = new Bounds();
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>())
        {
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = model.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (first) { b = new Bounds(p, Vector3.zero); first = false; }
                else b.Encapsulate(p);
            }
        }
        float max = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (max < 0.0001f) max = 1f;
        gBase = -b.center;
        G.localPosition = gBase;
        model.localScale = Vector3.one * (size / max);
        model.localRotation = Quaternion.Euler(0, -90f, 0);   // 動物是朝 +X 做的，轉成朝物件的前方 (+Z)
    }

    void Update()
    {
        if (!built) return;
        if (walking) t += Time.deltaTime;
        float w = t * speed;

        for (int i = 0; i < legs.Count; i++)
            legs[i].localRotation = Quaternion.Euler(0, 0, walking ? Mathf.Sin(w + legPhase[i]) * 0.45f * R2D : 0);

        G.localPosition = gBase + Vector3.up * (walking ? Mathf.Abs(Mathf.Sin(w)) * 0.03f : 0);

        if (head) head.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.3f) * 0.08f * R2D, 0, headZ * R2D);

        if (tailSegs.Count > 0)
        {
            float f = wag ? 14f : 3.5f, amp = wag ? 0.45f : 0.18f;
            for (int i = 0; i < tailSegs.Count; i++)
                tailSegs[i].localRotation = Quaternion.Euler(Mathf.Sin(t * f - i * 0.6f) * amp * R2D, 0, tcurl * R2D);
        }
        else if (tail)
        {
            tail.localRotation = Quaternion.Euler(Mathf.Sin(t * 4f) * 0.35f * R2D, 0, tailZ * R2D);
        }

        for (int i = 0; i < trunk.Count; i++)
            trunk[i].localRotation = Quaternion.Euler(
                Mathf.Sin(t * 1.4f - i * 0.4f) * 0.12f * R2D, 0,
                (Mathf.Sin(t * 2.2f - i * 0.5f) * 0.22f + 0.08f) * R2D);

        for (int i = 0; i < ears.Count; i++)
            ears[i].localRotation = Quaternion.Euler(Mathf.Sin(t * 3f + i) * 0.25f * (i == 0 ? -1 : 1) * R2D, 0, 0);

        if (swayNeck && neck)
            neck.localRotation = Quaternion.Euler(0, 0, (-0.25f + Mathf.Sin(t * 1.6f) * 0.12f) * R2D);
    }

    // =====================================================================
    //  8 隻動物
    // =====================================================================

    void MakeCat()
    {
        var st = VStripes("#9a8a74", "#3d3428", 7, 6f);
        Round(new P
        {
            bl = .95f,
            bh = .42f,
            bd = .36f,
            lh = .28f,
            lw = .055f,
            color = "#9a8a74",
            bodyMap = st,
            legMap = st,
            paw = "#e9e1d4",
            nl = .12f,
            nw = .13f,
            neckTilt = .9f,
            hx = .21f,
            hy = .19f,
            hz = .2f,
            headMap = st,
            muzzle = "#efe7da",
            mx = .09f,
            my = .07f,
            mz = .1f,
            noseColor = "#d98c8c",
            eyeColor = "#9bc23a",
            ear = "cone",
            ers = .07f,
            erh = .15f,
            tn = 7,
            tseg = .1f,
            tr = .035f,
            tcurl = -.13f,
            tailAngle = 1.0f,
            tailColor = "#7c6d58",
            tailMap = st,
            speed = 7f
        });
        // 鬍鬚
        var wm = Mat("#ffffff");
        for (int s = -1; s <= 1; s += 2)
            for (int k = -1; k <= 1; k++)
            {
                Vector3 a = new Vector3(.3f, -.06f, s * .05f);
                Stick(head, a, a + new Vector3(.04f, k * .03f, s * .18f), .006f, wm);
            }
    }

    void MakeDog()
    {
        Round(new P
        {
            bl = .9f,
            bh = .38f,
            bd = .32f,
            lh = .34f,
            lw = .045f,
            color = "#b8763a",
            legColor = "#c98a4b",
            paw = "#f3ede2",
            chest = true,
            nl = .2f,
            nw = .12f,
            neckTilt = .75f,
            headTilt = .35f,
            hx = .19f,
            hy = .16f,
            hz = .15f,
            muzzle = "#f0e6d6",
            mx = .13f,
            my = .075f,
            mz = .08f,
            noseColor = "#151515",
            eyeColor = "#4a2a12",
            tn = 5,
            tseg = .08f,
            tr = .032f,
            tcurl = -.15f,
            tailAngle = .75f,
            tailColor = "#b8763a",
            speed = 8f
        });
        var white = Mat("#f3ede2");
        // 垂耳朵（會甩）
        var em = Mat("#6b3d1c");
        for (int s = 1; s >= -1; s -= 2)
        {
            var g = Group(head, -.06f, .12f, s * .14f);
            Ell(g, .06f, .14f, .025f, em, 0, -.12f, 0);
            ears.Add(g);
        }
        Ell(head, .04f, .1f, .06f, white, .12f, .05f, 0);            // 額頭白斑
        Ell(body, .12f, .14f, .13f, white, .38f, .5f, 0);            // 白胸口
        Ell(tailSegs[tailSegs.Count - 1], .035f, .05f, .035f, white, 0, .08f, 0);   // 白尾巴尖
        Taper(neck, .112f, .118f, .035f, Mat("#c0262d"), 0, .07f, 0); // 紅項圈
        Ell(neck, .025f, .025f, .012f, Mat("#e8c040"), .125f, .05f, 0);  // 名牌
        wag = true;
    }

    void MakeHorse()
    {
        Round(new P
        {
            bl = 1.35f,
            bh = .55f,
            bd = .46f,
            lh = .78f,
            lw = .065f,
            color = "#8b4b25",
            legColor = "#7a3f1e",
            hoof = "#2b2522",
            chest = true,
            nl = .5f,
            nw = .16f,
            neckTilt = .72f,
            headTilt = .75f,
            hx = .2f,
            hy = .13f,
            hz = .12f,
            muzzle = "#5e3218",
            mx = .17f,
            my = .095f,
            mz = .1f,
            ear = "cone",
            ers = .04f,
            erh = .13f,
            mane = "#2a1a12",
            tn = 6,
            tseg = .12f,
            tr = .06f,
            tcurl = .12f,
            tailAngle = .35f,
            tailColor = "#2a1a12",
            speed = 6f
        });
    }

    void MakeSheep()
    {
        Round(new P
        {
            bl = .95f,
            bh = .5f,
            bd = .48f,
            lh = .32f,
            lw = .04f,
            color = "#f1ece0",
            legColor = "#3a332c",
            hoof = "#1f1b18",
            nl = .2f,
            nw = .12f,
            neckTilt = 1.0f,
            headTilt = .25f,
            hx = .17f,
            hy = .15f,
            hz = .13f,
            headColor = "#e3d2b6",
            muzzle = "#e9dcc6",
            mx = .13f,
            my = .09f,
            mz = .09f,
            noseColor = "#c99a8e",
            ear = "side",
            ers = .07f,
            erh = .1f,
            earColor = "#e6d6bd",
            tn = 2,
            tseg = .07f,
            tr = .05f,
            tailAngle = 2.4f,
            speed = 6f
        });
        var wA = Mat("#faf7f0");
        var wB = Mat("#ece6d8");
        const int N = 110;
        float by = .32f + .25f;
        // 身體：約 100 顆羊毛球平均鋪滿
        for (int i = 0; i < N; i++)
        {
            float y = 1f - 2f * (i + .5f) / N;
            if (y < -.75f) continue;
            float r = Mathf.Sqrt(1f - y * y), th = i * 2.39996f;
            float k = .9f + Random.value * .15f;
            float cx = Mathf.Cos(th);
            Ell(body, .12f, .11f, .12f, i % 3 != 0 ? wA : wB,
                cx * r * (cx > 0 ? .4f : .5f) * k, by + y * .3f * k, Mathf.Sin(th) * r * .3f * k);
        }
        // 脖子、頭頂、大腿的毛
        for (int i = 0; i < 8; i++)
            Ell(neck, .09f, .09f, .09f, i % 2 != 0 ? wA : wB,
                Mathf.Cos(i * .8f) * .08f, .02f + (i % 3) * .05f, Mathf.Sin(i * .8f) * .1f);
        for (int i = 0; i < 6; i++)
            Ell(head, .065f, .055f, .065f, i % 2 != 0 ? wA : wB,
                -.04f + (i % 3) * .05f, .13f, (i < 3 ? 1 : -1) * .04f);
        foreach (var l in legs)
            for (int j = 0; j < 3; j++)
                Ell(l, .07f, .06f, .07f, j % 2 != 0 ? wA : wB,
                    Mathf.Cos(j * 2.1f) * .02f, -.03f - j * .05f, Mathf.Sin(j * 2.1f) * .02f);
    }

    void MakeZebra()
    {
        var st = VStripes("#f4f3ee", "#151515", 10, 8f);
        var ls = HStripes("#f4f3ee", "#151515", 6);
        Round(new P
        {
            bl = 1.3f,
            bh = .55f,
            bd = .46f,
            lh = .74f,
            lw = .065f,
            color = "#f4f3ee",
            bodyMap = st,
            legMap = ls,
            neckMap = ls,
            headMap = ls,
            hoof = "#151515",
            chest = true,
            nl = .48f,
            nw = .16f,
            neckTilt = .72f,
            headTilt = .75f,
            hx = .2f,
            hy = .13f,
            hz = .12f,
            muzzle = "#1c1c1c",
            mx = .16f,
            my = .095f,
            mz = .1f,
            ear = "cone",
            ers = .045f,
            erh = .14f,
            earColor = "#e8e6df",
            mane = "#f4f3ee",
            maneMap = ls,
            tn = 5,
            tseg = .12f,
            tr = .035f,
            tcurl = .08f,
            tailAngle = .3f,
            tailColor = "#f4f3ee",
            tuft = "#151515",
            speed = 6f
        });
    }

    void MakeBear()
    {
        Round(new P
        {
            bl = 1.3f,
            bh = .72f,
            bd = .66f,
            lh = .34f,
            lw = .13f,
            color = "#6e4326",
            paw = "#4f2f1a",
            hump = true,
            nl = .1f,
            nw = .28f,
            neckTilt = 1.1f,
            headTilt = 0f,
            hx = .27f,
            hy = .25f,
            hz = .26f,
            muzzle = "#b48a5e",
            mx = .13f,
            my = .1f,
            mz = .12f,
            ear = "round",
            ers = .07f,
            earColor = "#5a3620",
            tn = 1,
            tseg = .08f,
            tr = .06f,
            tailAngle = 1.4f,
            speed = 4.5f
        });
    }

    void MakeElephant()
    {
        Blocky(new P
        {
            bl = 1.5f,
            bh = .95f,
            bd = .9f,
            lh = .6f,
            lw = .3f,
            color = "#8b8f94",
            nl = .05f,
            nw = .4f,
            neckTilt = .15f,
            hx = .6f,
            hy = .6f,
            hz = .55f,
            tl = .45f,
            tw = .06f,
            tailAngle = .2f,
            speed = 3.5f
        });
        var m = Mat("#8b8f94");
        // 大耳朵（會搧）
        for (int s = 1; s >= -1; s -= 2)
        {
            var p = Group(head, .05f, .05f, s * .28f);
            Box(p, .08f, .55f, .45f, m, 0, 0, s * .2f);
            ears.Add(p);
        }
        // 象鼻：一串關節（會甩）
        Transform parent = head;
        for (int i = 0; i < 5; i++)
        {
            var g = Group(parent, i == 0 ? .46f : 0, i == 0 ? -.12f : -.17f, 0);
            float w = .17f - i * .018f;
            Box(g, w, .19f, w, m, 0, -.09f, 0);
            parent = g;
            trunk.Add(g);
        }
        // 象牙
        var tm = Mat("#f3eee0");
        for (int s = 1; s >= -1; s -= 2)
        {
            var tk = Taper(head, .03f, .02f, .3f, tm, .62f, -.25f, s * .15f);
            tk.localRotation = Quaternion.Euler(0, 0, 1.2f * R2D);
        }
    }

    void MakeGiraffe()
    {
        var sp = Spots("#e9b85c", "#8a4a1c");
        Blocky(new P
        {
            bl = 1.05f,
            bh = .55f,
            bd = .45f,
            lh = 1.1f,
            lw = .12f,
            color = "#e9b85c",
            bodyMap = sp,
            legMap = sp,
            neckMap = sp,
            hoof = "#3a2a1a",
            nl = 1.25f,
            nw = .18f,
            neckTilt = .25f,
            mane = "#8a4a1c",
            hx = .42f,
            hy = .22f,
            hz = .22f,
            tl = .45f,
            tw = .05f,
            tailAngle = .25f,
            tailColor = "#8a4a1c",
            speed = 5f
        });
        var om = Mat("#6b3a16");
        for (int s = 1; s >= -1; s -= 2)
            Taper(head, .03f, .03f, .16f, om, -.02f, .19f, s * .06f);   // 頭上的小角
        swayNeck = true;
    }

    // =====================================================================
    //  兩種身體：圓弧版（貓狗馬羊斑馬熊）和方塊版（大象、長頸鹿）
    // =====================================================================

    static readonly int[] SX = { 1, 1, -1, -1 };
    static readonly int[] SZ = { 1, -1, 1, -1 };

    void Round(P o)
    {
        speed = o.speed;
        var bm = Mat(o.color, o.bodyMap);
        float by = o.lh + o.bh * .5f;
        Ell(body, o.bl / 2, o.bh / 2, o.bd / 2, bm, 0, by, 0);
        if (o.chest) Ell(body, o.bl * .22f, o.bh * .42f, o.bd * .42f, bm, o.bl * .3f, by + o.bh * .05f, 0);
        if (o.hump) Ell(body, o.bl * .22f, o.bh * .3f, o.bd * .36f, bm, o.bl * .22f, by + o.bh * .32f, 0);

        // 四隻腳（上下兩節 + 蹄或腳掌）
        var lm = Mat(o.legColor ?? o.color, o.legMap);
        float hipY = o.lh + o.bh * .3f, L = hipY;
        for (int i = 0; i < 4; i++)
        {
            int sx = SX[i], sz = SZ[i];
            var p = Group(G, sx * o.bl * .3f, hipY, sz * o.bd * .26f);
            Taper(p, o.lw * 1.25f, o.lw, L * .55f, lm, 0, -L * .275f, 0);
            Taper(p, o.lw, o.lw * .8f, L * .5f, lm, 0, -L * .72f, 0);
            if (o.hoof != null) Taper(p, o.lw * .85f, o.lw * .95f, L * .08f, Mat(o.hoof), 0, -L + L * .04f, 0);
            else Ell(p, o.lw * 1.1f, o.lw * .6f, o.lw, Mat(o.paw ?? o.legColor ?? o.color), o.lw * .3f, -L + o.lw * .5f, 0);
            legs.Add(p);
            legPhase.Add(sx * sz > 0 ? 0 : Mathf.PI);
        }

        // 脖子
        neck = Group(body, o.bl * .38f, by + o.bh * .15f, 0);
        neck.localRotation = Quaternion.Euler(0, 0, -o.neckTilt * R2D);
        if (o.nl > 0)
        {
            Taper(neck, o.nw * .8f, o.nw, o.nl, Mat(o.color, o.neckMap ?? o.bodyMap), 0, o.nl / 2, 0);
            if (o.mane != null)
                Box(neck, o.nw * .5f, o.nl * 1.05f, o.nw * .35f, Mat(o.mane, o.maneMap), -o.nw * .75f, o.nl * .52f, 0);
        }

        // 頭
        head = Group(neck, 0, o.nl, 0);
        headZ = o.neckTilt - o.headTilt;
        head.localRotation = Quaternion.Euler(0, 0, headZ * R2D);
        Ell(head, o.hx, o.hy, o.hz, Mat(o.headColor ?? o.color, o.headMap), o.hx * .3f, 0, 0);
        if (o.muzzle != null)
        {
            float mxp = o.hx * .3f + o.hx * .75f + o.mx * .3f, myp = -o.hy * .3f;
            Ell(head, o.mx, o.my, o.mz, Mat(o.muzzle), mxp, myp, 0);
            Ell(head, o.mz * .35f, o.my * .3f, o.mz * .55f, Mat(o.noseColor ?? "#1b1b1b"), mxp + o.mx * .85f, myp + o.my * .35f, 0);
        }
        var eye = Mat(o.eyeColor ?? "#111111");
        var pupil = Mat("#111111");
        for (int s = 1; s >= -1; s -= 2)
        {
            float ex = o.hx * .85f, ey = o.hy * .25f, ez = s * o.hz * .72f;
            Ell(head, o.hx * .12f, o.hx * .12f, o.hx * .08f, eye, ex, ey, ez);
            if (o.eyeColor != null) Ell(head, o.hx * .04f, o.hx * .1f, o.hx * .03f, pupil, ex, ey, ez + s * o.hx * .06f);
        }

        // 耳朵
        var em = Mat(o.earColor ?? o.headColor ?? o.color);
        for (int s = 1; s >= -1; s -= 2)
        {
            if (o.ear == "cone")
            {
                var e = Taper(head, 0, o.ers, o.erh, em, o.hx * .15f, o.hy * .85f, s * o.hz * .55f);
                e.localRotation = Quaternion.Euler(s * .25f * R2D, 0, 0);
            }
            else if (o.ear == "round")
            {
                Ell(head, o.ers, o.ers, o.ers * .5f, em, o.hx * .05f, o.hy * .85f, s * o.hz * .7f);
            }
            else if (o.ear == "side")
            {
                var e = Ell(head, o.erh, o.ers * .5f, o.ers, em, o.hx * .1f, o.hy * .35f, s * (o.hz + o.ers * .6f));
                e.localRotation = Quaternion.Euler(s * .4f * R2D, 0, 0);
            }
        }

        // 尾巴（一節一節，才會像波浪一樣擺）
        tail = Group(body, -o.bl * .47f, by + o.bh * .2f, 0);
        tailZ = o.tailAngle;
        tail.localRotation = Quaternion.Euler(0, 0, tailZ * R2D);
        tcurl = o.tcurl;
        var tm = Mat(o.tailColor ?? o.color, o.tailMap);
        Transform tp = tail;
        for (int i = 0; i < o.tn; i++)
        {
            var g = Group(tp, 0, i > 0 ? o.tseg : 0, 0);
            float r = o.tr * (1 - i * .08f);
            if (o.tuft != null && i == o.tn - 1) Ell(g, r * 2.2f, o.tseg * .7f, r * 2.2f, Mat(o.tuft), 0, o.tseg / 2, 0);
            else Taper(g, r * .85f, r, o.tseg, tm, 0, o.tseg / 2, 0);
            g.localRotation = Quaternion.Euler(0, 0, tcurl * R2D);
            tp = g;
            tailSegs.Add(g);
        }
    }

    void Blocky(P o)
    {
        speed = o.speed;
        var bm = Mat(o.color, o.bodyMap, true);
        Box(body, o.bl, o.bh, o.bd, bm, 0, o.lh + o.bh / 2, 0);

        var lm = Mat(o.legColor ?? o.color, o.legMap, true);
        for (int i = 0; i < 4; i++)
        {
            int sx = SX[i], sz = SZ[i];
            var p = Group(G, sx * o.bl * .36f, o.lh, sz * o.bd * .32f);
            Box(p, o.lw, o.lh, o.lw, lm, 0, -o.lh / 2, 0);
            if (o.hoof != null) Box(p, o.lw * 1.05f, o.lh * .12f, o.lw * 1.05f, Mat(o.hoof), 0, -o.lh + o.lh * .06f, 0);
            legs.Add(p);
            legPhase.Add(sx * sz > 0 ? 0 : Mathf.PI);
        }

        neck = Group(body, o.bl / 2 * .8f, o.lh + o.bh * .75f, 0);
        neck.localRotation = Quaternion.Euler(0, 0, -o.neckTilt * R2D);
        if (o.nl > 0)
        {
            Box(neck, o.nw, o.nl, o.nw * .9f, Mat(o.color, o.neckMap ?? o.bodyMap, true), 0, o.nl / 2, 0);
            if (o.mane != null) Box(neck, o.nw * .35f, o.nl, o.nw * .4f, Mat(o.mane), -o.nw * .55f, o.nl / 2, 0);
        }

        head = Group(neck, 0, o.nl, 0);
        headZ = o.neckTilt;
        head.localRotation = Quaternion.Euler(0, 0, headZ * R2D);
        Box(head, o.hx, o.hy, o.hz, Mat(o.headColor ?? o.color, o.headMap, true), o.hx * .25f, 0, 0);
        var eye = Mat("#151515");
        for (int s = 1; s >= -1; s -= 2)
            Box(head, o.hx * .12f, o.hy * .14f, o.hz * .06f, eye, o.hx * .55f, o.hy * .12f, s * o.hz / 2);

        tail = Group(body, -o.bl / 2, o.lh + o.bh * .8f, 0);
        tailZ = o.tailAngle;
        tail.localRotation = Quaternion.Euler(0, 0, tailZ * R2D);
        if (o.tl > 0) Box(tail, o.tw, o.tl, o.tw, Mat(o.tailColor ?? o.color), 0, o.tl / 2, 0);
    }

    // =====================================================================
    //  小工具：做零件
    // =====================================================================

    Transform Group(Transform parent, float x, float y, float z)
    {
        var g = new GameObject("g").transform;
        g.SetParent(parent, false);
        g.localPosition = new Vector3(x, y, z);
        return g;
    }

    Transform Prim(PrimitiveType type, Transform parent, Material m)
    {
        var go = GameObject.CreatePrimitive(type);
        var c = go.GetComponent<Collider>();
        if (c) Destroy(c);                     // 不要碰撞，免得擋到玩家
        go.transform.SetParent(parent, false);
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go.transform;
    }

    // 橢圓球：rx, ry, rz 是三個方向的半徑
    Transform Ell(Transform parent, float rx, float ry, float rz, Material m, float x, float y, float z)
    {
        var tr = Prim(PrimitiveType.Sphere, parent, m);
        tr.localScale = new Vector3(rx * 2, ry * 2, rz * 2);
        tr.localPosition = new Vector3(x, y, z);
        return tr;
    }

    Transform Box(Transform parent, float w, float h, float d, Material m, float x, float y, float z)
    {
        var tr = Prim(PrimitiveType.Cube, parent, m);
        tr.localScale = new Vector3(w, h, d);
        tr.localPosition = new Vector3(x, y, z);
        return tr;
    }

    // 上下半徑不同的圓柱（rTop = 0 就是圓錐）
    Transform Taper(Transform parent, float rTop, float rBottom, float h, Material m, float x, float y, float z)
    {
        var go = new GameObject("taper");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(x, y, z);
        go.AddComponent<MeshFilter>().sharedMesh = TaperMesh(rTop, rBottom, h);
        go.AddComponent<MeshRenderer>().sharedMaterial = m;
        return go.transform;
    }

    // 從 a 到 b 的細棒子（鬍鬚用）
    Transform Stick(Transform parent, Vector3 a, Vector3 b, float thick, Material m)
    {
        var tr = Prim(PrimitiveType.Cube, parent, m);
        Vector3 d = b - a;
        tr.localPosition = (a + b) / 2;
        tr.localRotation = Quaternion.FromToRotation(Vector3.right, d.normalized);
        tr.localScale = new Vector3(d.magnitude, thick, thick);
        return tr;
    }

    static Mesh TaperMesh(float rTop, float rBottom, float h)
    {
        string key = rTop.ToString("F4") + "_" + rBottom.ToString("F4") + "_" + h.ToString("F4");
        Mesh cached;
        if (meshCache.TryGetValue(key, out cached) && cached) return cached;

        const int seg = 14;
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var uv = new List<Vector2>();
        var tri = new List<int>();
        float slope = (rBottom - rTop) / Mathf.Max(h, 0.0001f);

        // 側面
        for (int i = 0; i <= seg; i++)
        {
            float a = i * Mathf.PI * 2 / seg, c = Mathf.Cos(a), s = Mathf.Sin(a);
            Vector3 nn = new Vector3(c, slope, s).normalized;
            v.Add(new Vector3(c * rBottom, -h / 2, s * rBottom)); n.Add(nn); uv.Add(new Vector2((float)i / seg, 0));
            v.Add(new Vector3(c * rTop, h / 2, s * rTop)); n.Add(nn); uv.Add(new Vector2((float)i / seg, 1));
        }
        for (int i = 0; i < seg; i++)
        {
            int b0 = i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
            tri.Add(b0); tri.Add(t0); tri.Add(b1);
            tri.Add(b1); tri.Add(t0); tri.Add(t1);
        }
        // 上蓋
        if (rTop > 0.0001f)
        {
            int c0 = v.Count;
            v.Add(new Vector3(0, h / 2, 0)); n.Add(Vector3.up); uv.Add(new Vector2(.5f, .5f));
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                v.Add(new Vector3(Mathf.Cos(a) * rTop, h / 2, Mathf.Sin(a) * rTop)); n.Add(Vector3.up); uv.Add(new Vector2(.5f, .5f));
            }
            for (int i = 0; i < seg; i++) { tri.Add(c0); tri.Add(c0 + 2 + i); tri.Add(c0 + 1 + i); }
        }
        // 下蓋
        if (rBottom > 0.0001f)
        {
            int c0 = v.Count;
            v.Add(new Vector3(0, -h / 2, 0)); n.Add(Vector3.down); uv.Add(new Vector2(.5f, .5f));
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                v.Add(new Vector3(Mathf.Cos(a) * rBottom, -h / 2, Mathf.Sin(a) * rBottom)); n.Add(Vector3.down); uv.Add(new Vector2(.5f, .5f));
            }
            for (int i = 0; i < seg; i++) { tri.Add(c0); tri.Add(c0 + 1 + i); tri.Add(c0 + 2 + i); }
        }

        var mesh = new Mesh();
        mesh.name = "taper_" + key;
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tri, 0);
        mesh.RecalculateBounds();
        meshCache[key] = mesh;
        return mesh;
    }

    // =====================================================================
    //  小工具：材質和花紋
    // =====================================================================

    static Color Hex(string hex)
    {
        Color c;
        if (!ColorUtility.TryParseHtmlString(hex, out c)) c = Color.magenta;
        return c;
    }

    Material Mat(string hex, Texture2D tex = null, bool pixel = false)
    {
        string key = hex + "|" + (tex ? tex.name : "") + "|" + glow.ToString("F2");
        Material m;
        if (matCache.TryGetValue(key, out m) && m) return m;

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Standard");
        m = new Material(sh);
        Color c = Hex(hex);
        m.color = c;
        if (tex)
        {
            if (pixel) tex.filterMode = FilterMode.Point;
            m.mainTexture = tex;
        }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
        if (glow > 0 && m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * glow);
            if (tex && m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", tex);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        matCache[key] = m;
        return m;
    }

    // 直條紋（會微微彎曲）：貓的虎斑、斑馬的身體
    static Texture2D VStripes(string baseHex, string lineHex, int n, float wob)
    {
        const int W = 256;
        Color b = Hex(baseHex), l = Hex(lineHex);
        var px = new Color[W * W];
        float band = W / (float)n;
        for (int y = 0; y < W; y++)
            for (int x = 0; x < W; x++)
            {
                bool on = false;
                for (int i = 0; i < n && !on; i++)
                {
                    float x0 = i * band + Mathf.Sin(y / 30f + i) * wob;
                    if (Mathf.Repeat(x - x0, W) < band * .42f) on = true;
                }
                px[y * W + x] = on ? l : b;
            }
        return MakeTex(W, px, "v" + baseHex + lineHex + n);
    }

    // 橫條紋：斑馬的腳、脖子、頭
    static Texture2D HStripes(string baseHex, string lineHex, int n)
    {
        const int W = 256;
        Color b = Hex(baseHex), l = Hex(lineHex);
        var px = new Color[W * W];
        float band = W / (float)n;
        for (int y = 0; y < W; y++)
        {
            bool on = Mathf.Repeat(y, band) < band * .42f;
            for (int x = 0; x < W; x++) px[y * W + x] = on ? l : b;
        }
        return MakeTex(W, px, "h" + baseHex + lineHex + n);
    }

    // 方塊斑點：長頸鹿
    static Texture2D Spots(string baseHex, string spotHex)
    {
        const int W = 128;
        Color b = Hex(baseHex), s = Hex(spotHex);
        var px = new Color[W * W];
        for (int y = 0; y < W; y++)
        {
            int row = y / 32;
            float fy = y % 32 - 4;
            for (int x = 0; x < W; x++)
            {
                float fx = Mathf.Repeat(x - 4 - (row % 2) * 10, 32);
                px[y * W + x] = (fy >= 0 && fy < 22 && fx < 22) ? s : b;
            }
        }
        return MakeTex(W, px, "s" + baseHex + spotHex);
    }

    static Texture2D MakeTex(int w, Color[] px, string name)
    {
        var t = new Texture2D(w, w, TextureFormat.RGBA32, false);
        t.name = name;
        t.wrapMode = TextureWrapMode.Repeat;
        t.SetPixels(px);
        t.Apply();
        return t;
    }
}
