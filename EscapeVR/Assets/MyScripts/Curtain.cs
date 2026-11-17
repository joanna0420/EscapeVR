using UnityEngine;

public class Curtain : MonoBehaviour
{
    public Transform left, right;     // Pivot_L、Pivot_R
    public float openScale = 0.3f;    // 打開時縮多窄
    public float range = 2.5f;        // 玩家要多近才能拉
    public float speed = 1.2f;
    public AudioClip sound;
    public KeyCode padButton = KeyCode.JoystickButton1;   // PS4 的 ✕（測試用）
    public KeyCode keyboardKey = KeyCode.V;
    // VR 手把：靠近窗簾按 A 鍵（左手 X 鍵）

    float t;        // 0 = 打開, 1 = 關上
    bool closing;
    Vector3 lBase, rBase;

    public bool IsClosed => t >= 0.99f;

    void Start()
    {
        lBase = left.localScale;
        rBase = right.localScale;
        Apply();
    }

    void Update()
    {
        var cam = Camera.main;
        bool near = cam && Vector3.Distance(cam.transform.position, transform.position) <= range;

        // 說明手冊開著、或剛用 A 鍵關掉手冊的那一下，不算拉窗簾
        bool manual = StageBriefing.IsOpen || Time.unscaledTime - StageBriefing.ClosedAt < 0.3f;
        bool vr = VRPad.ADown && !manual;

        if (near && !StageBriefing.IsOpen && (vr || Input.GetKeyDown(padButton) || Input.GetKeyDown(keyboardKey)))
        {
            closing = !closing;
            if (sound) AudioSource.PlayClipAtPoint(sound, transform.position);
        }

        t = Mathf.MoveTowards(t, closing ? 1f : 0f, speed * Time.deltaTime);
        Apply();
    }

    void Apply()
    {
        float s = Mathf.Lerp(openScale, 1f, t);
        left.localScale = new Vector3(lBase.x * s, lBase.y, lBase.z);
        right.localScale = new Vector3(rBase.x * s, rBase.y, rBase.z);
    }
}
