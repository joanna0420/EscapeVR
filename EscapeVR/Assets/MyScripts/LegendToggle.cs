using UnityEngine;

public class LegendToggle : MonoBehaviour
{
    public GameObject[] targets;   // Parchment、RuneLegend
    public float showFrom = 0.6f;  // 暗到多少才出現（0~1）
    public AudioClip sound;

    bool shown;

    void Start() { Set(false); }

    void Update()
    {
        float d = LightRoom.I != null ? LightRoom.I.Darkness : 0f;
        bool want = d >= showFrom;

        if (want != shown)
        {
            Set(want);
            if (want && sound) AudioSource.PlayClipAtPoint(sound, transform.position);
        }
    }

    void Set(bool on)
    {
        shown = on;
        foreach (var t in targets) if (t) t.SetActive(on);
    }
}