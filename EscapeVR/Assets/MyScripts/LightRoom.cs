using UnityEngine;
using UnityEngine.Rendering;

public class LightRoom : MonoBehaviour
{
    public static LightRoom I;
    public GuideManager guide;
    public int stepIndex = 5;
    public Volume darkVolume;
    public Curtain[] curtains;         // 所有窗簾都拉上才全黑
    public float darkRatio = 0.6f;
    public float fadeSpeed = 1.5f;

    public float Darkness { get; private set; }
    public bool Covered { get; private set; }
    public bool AllClosed { get; private set; }
    float baseline; bool started;

    void Awake() { I = this; }

    void Update()
    {
        bool active = guide != null && guide.Current == stepIndex;
        var link = ArduinoLink.I;
        if (active && !started)
        {
            started = true;
            if (link != null && link.connected && link.light > 0) baseline = link.light;
        }

        Covered = Input.GetKey(KeyCode.L) ||
                  (baseline > 0 && link != null && link.light < baseline * darkRatio);

        AllClosed = true;
        foreach (var c in curtains) if (c && !c.IsClosed) AllClosed = false;

        float target = 0;
        if (active && Covered) target = AllClosed ? 1f : 0.35f;

        Darkness = Mathf.MoveTowards(Darkness, target, fadeSpeed * Time.deltaTime);
        if (darkVolume) darkVolume.weight = Darkness;
    }
}