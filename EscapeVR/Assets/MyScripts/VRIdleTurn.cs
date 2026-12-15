using UnityEngine;
using UnityEngine.XR;

// 按開始鈕之前（輸入隊名、看開場故事時）GamepadMove 是被 GameTimer 關掉的，
// 這時候右手搖桿還是可以平順轉身（只能轉，不能走）。由 GamepadMove 自動加上，不用手動掛。
// 另外戴頭盔時，整個人的視角往上抬 GamepadMove 的 vrHeightBoost（一打開遊戲就生效）。
public class VRIdleTurn : MonoBehaviour
{
    public GamepadMove move;
    Transform offset;
    float applied;

    void LateUpdate()
    {
        if (!move) return;
        if (!offset) offset = move.transform.Find("Camera Offset");
        if (!offset) return;
        if (!XRSettings.isDeviceActive) { applied = 0f; return; }
        Vector3 p = offset.localPosition;
        p.y = p.y - applied + move.vrHeightBoost;
        applied = move.vrHeightBoost;
        offset.localPosition = p;
    }

    void Update()
    {
        if (!move || move.enabled || !XRSettings.isDeviceActive) return;
        if (move.vrTurnSpeed <= 0 || StageBriefing.IsOpen) return;
        Transform cam = Camera.main ? Camera.main.transform : null;
        if (!cam) return;
        var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        Vector2 rs;
        if (right.isValid && right.TryGetFeatureValue(CommonUsages.primary2DAxis, out rs) && Mathf.Abs(rs.x) > 0.15f)
        {
            float k = (Mathf.Abs(rs.x) - 0.15f) / 0.85f;
            move.transform.RotateAround(cam.position, Vector3.up, Mathf.Sign(rs.x) * k * move.vrTurnSpeed * Time.unscaledDeltaTime);
        }
    }
}
