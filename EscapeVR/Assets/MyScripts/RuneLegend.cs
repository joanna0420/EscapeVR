using UnityEngine;

public class RuneLegend : MonoBehaviour
{
    public RuneTable table;
    public Material runeMat;
    public Color runeColor = new Color(0.2f, 0.1f, 0.05f);
    public float cell = 0.15f;
    public int cols = 4;
    public GameObject background;
    public float margin = 0.15f;

    void Start()
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        int n = Mathf.Min(table.runeImages.Length, table.keys.Length);
        int rows = Mathf.CeilToInt(n / (float)cols);
        float sx = cell * 1.4f, sy = cell * 1.8f;

        for (int i = 0; i < n; i++)
        {
            int c = i % cols, r = i / cols;
            float x = (c - (cols - 1) / 2f) * sx;
            float y = ((rows - 1) / 2f - r) * sy + cell * 0.4f;   // 符文往上一點，留位置給數字

            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, false);
            q.transform.localPosition = new Vector3(x, y, 0);
            q.transform.localScale = Vector3.one * cell * 1.3f;
            var m = new Material(runeMat);
            m.mainTexture = table.runeImages[i];
            m.color = runeColor;
            q.GetComponent<Renderer>().material = m;

            var t = new GameObject("Key" + i).AddComponent<TextMesh>();
            t.transform.SetParent(transform, false);
            t.transform.localPosition = new Vector3(x, y - cell * 0.65f, 0);
            t.text = table.keys[i].ToString();
            t.font = font;
            t.GetComponent<MeshRenderer>().material = font.material;
            t.fontSize = 100; t.characterSize = 0.005f;
            t.anchor = TextAnchor.MiddleCenter;
            t.color = runeColor;
        }

        int layer = LayerMask.NameToLayer("Runes");
        foreach (Transform ch in transform) ch.gameObject.layer = layer;

        if (background)
        {
            var bt = background.transform;
            bt.position = transform.position + transform.forward * 0.05f;   // 拉開距離避免閃爍
            bt.rotation = transform.rotation;
            bt.localScale = new Vector3(cols * sx + margin, rows * sy + margin, 1);
            background.layer = layer;
        }
    }
}