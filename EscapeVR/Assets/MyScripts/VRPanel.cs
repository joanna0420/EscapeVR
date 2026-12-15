using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

// 戴頭盔時，把原本貼在臉上的全螢幕畫面（開場故事、說明手冊、提示、失敗/逃脫畫面）
// 改成飄在玩家正前方的大看板。轉頭時看板留在原地，轉太偏（超過 65 度）或走太遠才平滑移回正前方。
// 看板永遠畫在最上層，不會被牆壁或桌子擋住。
// 用法（各腳本 Build 時呼叫）：VRPanel.Make(canvas, 距離公尺, 寬度公尺);
public class VRPanel : MonoBehaviour
{
    public float distance = 1.6f;      // 離眼睛幾公尺
    public float width = 1.6f;         // 看板寬幾公尺（高度照 16:9）
    public float down = 0.05f;         // 比眼睛低一點，比較好讀
    public bool followHead = false;    // true＝一直跟著頭轉（開場畫面用）

    RectTransform rt;
    bool placed, moving;
    float nextMat;
    static Material topMat;

    public static VRPanel Make(Canvas canvas, float distance, float width)
    {
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        var p = canvas.gameObject.AddComponent<VRPanel>();
        p.distance = distance; p.width = width;
        p.rt = canvas.GetComponent<RectTransform>();
        p.rt.sizeDelta = new Vector2(1920, 1080);
        p.Rescale();
        return p;
    }

    void Rescale()
    {
        if (!rt) rt = GetComponent<RectTransform>();
        float s = width / 1920f;
        Transform par = transform.parent;
        if (par && par.lossyScale.x > 0.0001f) s /= par.lossyScale.x;
        rt.localScale = Vector3.one * s;
        var sc = GetComponent<CanvasScaler>();
        if (sc) sc.dynamicPixelsPerUnit = 3f;
    }

    void OnEnable() { placed = false; }

    void LateUpdate()
    {
        Rescale();
        if (Time.unscaledTime >= nextMat) { nextMat = Time.unscaledTime + 1f; OnTop(); }

        Transform cam = Camera.main ? Camera.main.transform : null;
        if (!cam) return;
        var canvas = GetComponent<Canvas>();
        if (canvas && !canvas.worldCamera) canvas.worldCamera = Camera.main;

        Vector3 f = cam.forward; f.y = 0;
        if (f.sqrMagnitude < 0.01f) f = transform.forward;
        f.Normalize();
        Vector3 goal = cam.position + f * distance + Vector3.down * down;
        Quaternion goalRot = Quaternion.LookRotation(f);

        if (!placed)
        {
            transform.position = goal; transform.rotation = goalRot;
            placed = true; return;
        }

        if (followHead)
        {
            float kf = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f);
            transform.position = Vector3.Lerp(transform.position, goal, kf);
            transform.rotation = Quaternion.Slerp(transform.rotation, goalRot, kf);
            return;
        }

        Vector3 to = transform.position - cam.position;
        Vector3 flat = to; flat.y = 0;
        bool far = Vector3.Angle(f, flat) > 65f || Mathf.Abs(flat.magnitude - distance) > distance * 0.8f;
        if (far) moving = true;
        if (moving)
        {
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 5f);
            transform.position = Vector3.Lerp(transform.position, goal, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, goalRot, k);
            if (Vector3.Distance(transform.position, goal) < 0.02f) moving = false;
        }
        else
        {
            // 跟著頭的高度（站起來、蹲下）慢慢調整
            Vector3 p = transform.position;
            p.y = Mathf.Lerp(p.y, goal.y, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 2f));
            transform.position = p;
        }
    }

    // 換成「永遠畫在最上層」的材質，看板就不會被牆或桌子擋住
    void OnTop()
    {
        if (!topMat)
        {
            var sh = Shader.Find("UI/Default");
            if (!sh) return;
            topMat = new Material(sh);
            topMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        }
        foreach (var g in GetComponentsInChildren<Graphic>(true))
            if (g.material == g.defaultMaterial) g.material = topMat;
    }
}
