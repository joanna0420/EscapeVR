using UnityEngine;
using UnityEngine.UI;

[System.Serializable]
public class GuideStep
{
    [TextArea] public string hint;      // 這一步的字幕
    public GameObject marker;           // 要亮的圈圈（可空）
    public GameObject glowLight;        // 圈圈旁的綠燈（可空）
    public bool advanceOnArrive = true; // 走到圈圈就自動下一步
}

public class GuideManager : MonoBehaviour
{
    public Text hintText;
    public Transform player;
    public float arriveDistance = 0.8f;
    public GuideStep[] steps;
    public GameObject[] hideAtStart;    // 一開始要藏起來的東西
    int i = -1;
    public int Current { get { return i; } }

    void Start()
    {
        foreach (var g in hideAtStart) if (g) g.SetActive(false);
        foreach (var s in steps) Show(s, false);
        Next();
    }

    void Show(GuideStep s, bool on)
    {
        if (s.marker) s.marker.SetActive(on);
        if (s.glowLight) s.glowLight.SetActive(on);
    }

    // 解完謎題時，其他腳本呼叫 GuideManager.Next()
    public void Next()
    {
        if (i >= 0 && i < steps.Length) Show(steps[i], false);
        i++;
        if (i >= steps.Length) { hintText.text = "恭喜逃脫！"; return; }
        hintText.text = steps[i].hint;
        Show(steps[i], true);
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.N)) Next();   // 測試用：按 N 跳下一步

        if (i < 0 || i >= steps.Length) return;
        var s = steps[i];
        if (!s.advanceOnArrive || !s.marker) return;
        Vector3 a = player.position, b = s.marker.transform.position;
        a.y = b.y = 0;
        if (Vector3.Distance(a, b) < arriveDistance) Next();
    }
}