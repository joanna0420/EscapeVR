using UnityEngine;

// 第三關的「簡單符文」：用程式畫 16 個好認、好講的圖形（白色、透明底），
// 取代原本難描述的符文圖。RuneTable 的 Simple Runes 打勾就會用這組（對照表也會跟著換）。
// 順序：圓圈、三角形、正方形、星星、愛心、月亮、十字、叉叉、
//       箭頭、菱形、閃電、水滴、太陽、六角形、波浪、房子
public static class SimpleRunes
{
    public static readonly string[] Names =
    {
        "圓圈", "三角形", "正方形", "星星", "愛心", "月亮", "十字", "叉叉",
        "箭頭", "菱形", "閃電", "水滴", "太陽", "六角形", "波浪", "房子",
    };

    static Texture[] cache;

    public static Texture[] Make()
    {
        if (cache != null) return cache;
        cache = new Texture[Names.Length];
        for (int i = 0; i < Names.Length; i++) cache[i] = Draw(i, 128);
        return cache;
    }

    static Texture2D Draw(int kind, int size)
    {
        var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
        t.wrapMode = TextureWrapMode.Clamp;
        t.name = "Rune_" + Names[kind];
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // 4x4 超取樣讓邊緣平滑
                int hit = 0;
                for (int sy = 0; sy < 4; sy++)
                    for (int sx = 0; sx < 4; sx++)
                    {
                        float u = ((x + (sx + 0.5f) / 4f) / size) * 2f - 1f;
                        float v = ((y + (sy + 0.5f) / 4f) / size) * 2f - 1f;
                        if (Inside(kind, new Vector2(u, v))) hit++;
                    }
                px[y * size + x] = new Color32(255, 255, 255, (byte)(hit * 255 / 16));
            }
        t.SetPixels32(px);
        t.Apply(true);
        return t;
    }

    static bool Inside(int k, Vector2 p)
    {
        float x = p.x, y = p.y, r = p.magnitude;
        switch (k)
        {
            case 0: return Mathf.Abs(r - 0.6f) < 0.13f;                                         // 圓圈
            case 1: return Poly(p, new Vector2(0, 0.78f), new Vector2(-0.72f, -0.58f), new Vector2(0.72f, -0.58f));   // 三角形
            case 2: return Mathf.Abs(x) < 0.58f && Mathf.Abs(y) < 0.58f;                      // 正方形
            case 3: return Poly(p, Star(5, 0.85f, 0.36f, 90f));                                // 星星
            case 4:                                                                              // 愛心
            {
                float hx = x * 1.25f, hy = (y + 0.05f) * 1.25f;
                float a = hx * hx + hy * hy - 1f;
                return a * a * a - hx * hx * hy * hy * hy <= 0f;
            }
            case 5: return r < 0.72f && Vector2.Distance(p, new Vector2(0.33f, 0.18f)) > 0.6f;  // 月亮
            case 6: return (Mathf.Abs(x) < 0.16f && Mathf.Abs(y) < 0.75f) || (Mathf.Abs(y) < 0.16f && Mathf.Abs(x) < 0.75f);  // 十字
            case 7: return (Seg(p, new Vector2(-0.6f, -0.6f), new Vector2(0.6f, 0.6f)) < 0.16f) ||
                           (Seg(p, new Vector2(-0.6f, 0.6f), new Vector2(0.6f, -0.6f)) < 0.16f);   // 叉叉
            case 8: return Poly(p, new Vector2(0, 0.82f), new Vector2(-0.6f, 0.15f), new Vector2(0.6f, 0.15f)) ||
                           (Mathf.Abs(x) < 0.2f && y > -0.8f && y < 0.2f);                      // 箭頭（往上）
            case 9: return Mathf.Abs(x) / 0.6f + Mathf.Abs(y) / 0.85f < 1f;                    // 菱形
            case 10: return Poly(p, new Vector2(0.22f, 0.88f), new Vector2(-0.5f, -0.02f), new Vector2(-0.06f, -0.02f),
                                    new Vector2(-0.26f, -0.88f), new Vector2(0.5f, 0.12f), new Vector2(0.06f, 0.12f));   // 閃電
            case 11: return Vector2.Distance(p, new Vector2(0, -0.28f)) < 0.47f ||
                            Poly(p, new Vector2(0, 0.88f), new Vector2(-0.43f, -0.1f), new Vector2(0.43f, -0.1f));   // 水滴
            case 12:                                                                             // 太陽
            {
                if (r < 0.36f) return true;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    if (Seg(p, d * 0.52f, d * 0.86f) < 0.08f) return true;
                }
                return false;
            }
            case 13: return Poly(p, Star(6, 0.78f, 0.78f * 0.866f, 0f, true));                // 六角形
            case 14:                                                                             // 波浪（兩條）
            {
                if (Mathf.Abs(x) > 0.8f) return false;
                float w = 0.18f * Mathf.Sin(x * Mathf.PI * 1.6f);
                return Mathf.Abs(y - 0.3f - w) < 0.11f || Mathf.Abs(y + 0.3f - w) < 0.11f;
            }
            case 15: return (Mathf.Abs(x) < 0.5f && y > -0.75f && y < 0.12f && !(Mathf.Abs(x) < 0.15f && y < -0.25f)) ||
                            Poly(p, new Vector2(0, 0.82f), new Vector2(-0.75f, 0.1f), new Vector2(0.75f, 0.1f));   // 房子（有門）
        }
        return false;
    }

    // 星形（或正多邊形：hex = true 時只取外圈頂點）
    static Vector2[] Star(int n, float R, float rIn, float startDeg, bool hex = false)
    {
        if (hex)
        {
            var h = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float a = (startDeg + i * 360f / n) * Mathf.Deg2Rad;
                h[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R;
            }
            return h;
        }
        var pts = new Vector2[n * 2];
        for (int i = 0; i < n * 2; i++)
        {
            float a = (startDeg + i * 180f / n) * Mathf.Deg2Rad;
            pts[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? R : rIn);
        }
        return pts;
    }

    static bool Poly(Vector2 p, params Vector2[] v)
    {
        bool c = false;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            if (((v[i].y > p.y) != (v[j].y > p.y)) &&
                (p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x)) c = !c;
        return c;
    }

    static float Seg(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }
}
