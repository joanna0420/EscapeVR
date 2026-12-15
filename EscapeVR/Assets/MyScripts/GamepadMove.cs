using UnityEngine;
using UnityEngine.XR;

// 玩家移動（掛在 XR Origin 上，跟舊版同一個元件，Inspector 的設定都沿用）。
//
// PS4 手把（測試用，跟以前一樣）：左搖桿走路、右搖桿轉身和上下看。
//
// VR 手把（戴上頭盔才會啟用）：
//   ・左手搖桿：走路（往頭看的方向）
//   ・右手搖桿左右推：平順轉身（推越多轉越快）
//   ・瞬移：手把指向「現在亮著的魔法陣」，光束變綠、魔法陣上方出現提示時，
//           扣食指的扳機就會瞬移過去
//
// GameTimer 在按開始鈕之前會把這個元件關掉，所以 VR 的走路和瞬移也會一起被鎖住。
public class GamepadMove : MonoBehaviour
{
    public float moveSpeed = 2f;
    public float turnSpeed = 90f;
    public float lookSpeed = 70f;      // 上下看的速度
    public float maxLookAngle = 70f;   // 最多抬頭/低頭幾度
    public bool invertY = false;       // 上下顛倒就打勾
    public float eyeHeight = 1.7f;

    [Header("鍵盤＋滑鼠（沒帶手把時）")]
    public bool keyboardMouse = true;      // 方向鍵走路、按住滑鼠右鍵拖曳轉視角
    public float mouseSensitivity = 2.5f;

    [Header("VR 手把")]
    public bool vrStickMove = true;        // 左手搖桿走路
    public float vrMoveSpeed = 1.6f;
    [Tooltip("戴頭盔時視角再往上抬幾公尺（覺得太矮就調大）")]
    public float vrHeightBoost = 0.6f;
    public float vrTurnSpeed = 90f;        // 右手搖桿左右推：每秒順順地轉幾度（0 = 不轉）
    public bool vrTeleport = true;         // 指向魔法陣扣扳機瞬移
    [Tooltip("光束指到離魔法陣中心多近就算指到（公尺）")]
    public float teleportRadius = 0.8f;
    public float teleportMaxDistance = 15f;
    public string teleportHint = "扣扳機瞬移";
    public Color rayColor = new Color(1f, 1f, 1f, 0.35f);
    public Color rayOnColor = new Color(0.4f, 1f, 0.55f, 0.95f);
    public GuideManager guide;

    CharacterController cc;
    Transform offset;
    float pitch;

    readonly bool[] trigHeld = new bool[2];
    readonly LineRenderer[] rays = new LineRenderer[2];
    TextMesh hint;

    // Awake 在按開始鈕之前就會執行（就算這個元件被 GameTimer 先關掉），輸入名字時就不會跳轉
    void Awake()
    {
        StopTemplateTurning();
        Invoke(nameof(StopTemplateTurning), 1f);   // 範本有些元件比較晚才啟動，1 秒後再關一次
        // 按開始鈕前也能平順轉身
        var idle = GetComponent<VRIdleTurn>();
        if (!idle) idle = gameObject.AddComponent<VRIdleTurn>();
        idle.move = this;
    }

    void Start()
    {
        cc = GetComponent<CharacterController>();
        offset = transform.Find("Camera Offset");
        if (!guide) guide = FindFirstObjectByType<GuideManager>();
    }

    // 場景原本的 XR 範本自帶「跳轉（Snap Turn）」，會跟我們的平順轉身疊在一起、很暈，
    // 所以把範本裡所有轉身元件關掉，只留右手搖桿的平順轉身
    void StopTemplateTurning()
    {
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!b || b == this) continue;
            string n = b.GetType().Name;
            if (n.Contains("SnapTurn") || n.Contains("ContinuousTurn"))
            {
                b.enabled = false;
                Debug.Log("GamepadMove：關掉範本的轉身元件 " + n + "（" + b.gameObject.name + "）");
            }
        }
    }

    static bool InVR { get { return XRSettings.isDeviceActive; } }

    void Update()
    {
        Vector2 move = new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical"));
        float lookX = Input.GetAxis("RightX");
        float lookY = Input.GetAxis("RightY") * (invertY ? -1 : 1);

        // 沒帶手把時用鍵盤＋滑鼠：方向鍵走路，按住滑鼠右鍵拖曳轉視角
        // （不用 WASD，因為第三關 A~D 是符文按鍵，會打進密碼）
        if (keyboardMouse)
        {
            Vector2 k = Vector2.zero;
            if (Input.GetKey(KeyCode.UpArrow)) k.y += 1;
            if (Input.GetKey(KeyCode.DownArrow)) k.y -= 1;
            if (Input.GetKey(KeyCode.RightArrow)) k.x += 1;
            if (Input.GetKey(KeyCode.LeftArrow)) k.x -= 1;
            if (k != Vector2.zero && move.sqrMagnitude < 0.01f) move = k;   // 方向鍵預設也算在 Horizontal 裡，不要加兩次
            move = Vector2.ClampMagnitude(move, 1f);

            if (Input.GetMouseButton(1) && !StageBriefing.IsOpen)
            {
                transform.Rotate(0, Input.GetAxis("Mouse X") * mouseSensitivity, 0);
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity * (invertY ? -1 : 1), -maxLookAngle, maxLookAngle);
            }
        }

        // 左右轉身
        transform.Rotate(0, lookX * turnSpeed * Time.deltaTime, 0);

        // 上下看
        pitch = Mathf.Clamp(pitch + lookY * lookSpeed * Time.deltaTime, -maxLookAngle, maxLookAngle);

        // 移動
        Vector3 f = transform.forward; f.y = 0; f.Normalize();
        Vector3 r = transform.right; r.y = 0; r.Normalize();
        Vector3 v = (f * move.y + r * move.x) * moveSpeed;

        if (InVR) v += VRStick();

        if (cc != null && cc.enabled) cc.Move(v * Time.deltaTime);
        else transform.position += v * Time.deltaTime;

        if (InVR) VRTeleport(); else HideRays();
    }

    void LateUpdate()
    {
        if (offset == null) return;
        if (InVR) return;                  // 戴頭盔時視角交給頭盔；整個人抬高由 VRIdleTurn 處理（開始前也有效）
        offset.localPosition = new Vector3(0, eyeHeight, 0);
        offset.localRotation = Quaternion.Euler(pitch, 0, 0);
    }

    void OnDisable() { HideRays(); }

    // ---------- VR：搖桿走路、轉身 ----------
    Vector3 VRStick()
    {
        Vector3 v = Vector3.zero;
        if (StageBriefing.IsOpen) return v;
        Transform cam = Camera.main ? Camera.main.transform : null;

        Vector2 ls;
        var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (vrStickMove && cam && left.isValid &&
            left.TryGetFeatureValue(CommonUsages.primary2DAxis, out ls) && ls.magnitude > 0.2f)
        {
            Vector3 f = cam.forward; f.y = 0; f.Normalize();
            Vector3 r = cam.right; r.y = 0; r.Normalize();
            v = (f * ls.y + r * ls.x) * vrMoveSpeed;
        }

        Vector2 rs;
        var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (vrTurnSpeed > 0 && cam && right.isValid &&
            right.TryGetFeatureValue(CommonUsages.primary2DAxis, out rs) && Mathf.Abs(rs.x) > 0.15f)
        {
            // 平順轉身：推越多轉越快
            float k = (Mathf.Abs(rs.x) - 0.15f) / 0.85f;
            transform.RotateAround(cam.position, Vector3.up, Mathf.Sign(rs.x) * k * vrTurnSpeed * Time.deltaTime);
        }
        return v;
    }

    // ---------- VR：指向魔法陣瞬移 ----------
    void VRTeleport()
    {
        Transform cam = Camera.main ? Camera.main.transform : null;
        Transform space = offset ? offset : transform;

        // 現在亮著的魔法陣
        Transform target = null;
        if (vrTeleport && guide && guide.steps != null && guide.Current >= 0 && guide.Current < guide.steps.Length)
        {
            var m = guide.steps[guide.Current].marker;
            if (m && m.activeInHierarchy) target = m.transform;
        }
        // 已經站在魔法陣上就不用再指
        if (target && cam)
        {
            Vector3 a = cam.position, b = target.position; a.y = b.y = 0;
            if (Vector3.Distance(a, b) < 0.5f) target = null;
        }
        if (!target || !cam || StageBriefing.IsOpen) { HideRays(); return; }

        bool anyOn = false;
        for (int h = 0; h < 2; h++)
        {
            var dev = InputDevices.GetDeviceAtXRNode(h == 0 ? XRNode.RightHand : XRNode.LeftHand);
            Vector3 lp; Quaternion lr;
            if (!dev.isValid ||
                !dev.TryGetFeatureValue(CommonUsages.devicePosition, out lp) ||
                !dev.TryGetFeatureValue(CommonUsages.deviceRotation, out lr))
            {
                if (rays[h]) rays[h].enabled = false;
                trigHeld[h] = false;
                continue;
            }

            Vector3 origin = space.TransformPoint(lp);
            Vector3 dir = space.rotation * lr * Vector3.forward;

            // 光束打到魔法陣那個高度的地面，離中心夠近就算指到
            bool on = false;
            Vector3 end = origin + dir * 3f;
            float dy = target.position.y - origin.y;
            if (Mathf.Abs(dir.y) > 0.02f)
            {
                float t = dy / dir.y;
                if (t > 0.2f && t < teleportMaxDistance)
                {
                    Vector3 p = origin + dir * t;
                    Vector3 q = target.position; q.y = p.y;
                    if (Vector3.Distance(p, q) <= teleportRadius) { on = true; end = p; }
                }
            }
            // 遠的魔法陣不好瞄準，方向差不多對也算
            Vector3 to = target.position - origin;
            if (!on && to.magnitude < teleportMaxDistance && Vector3.Angle(dir, to) < 5f) { on = true; end = target.position; }

            DrawRay(h, origin, end, on);

            bool trig;
            bool held = dev.TryGetFeatureValue(CommonUsages.triggerButton, out trig) && trig;
            bool down = held && !trigHeld[h];
            trigHeld[h] = held;

            if (on) anyOn = true;
            if (on && down) { TeleportTo(target.position, cam); HideRays(); return; }
        }

        ShowHint(anyOn, target, cam);
    }

    void TeleportTo(Vector3 point, Transform cam)
    {
        // 讓 GuideManager 用來判斷「走到了」的那個點落在魔法陣中心
        Transform who = cam;
        if (guide && guide.player && (guide.player == transform || guide.player.IsChildOf(transform))) who = guide.player;
        Vector3 delta = point - who.position; delta.y = 0;

        bool had = cc != null && cc.enabled;
        if (had) cc.enabled = false;
        transform.position += delta;
        if (had) cc.enabled = true;
    }

    void DrawRay(int h, Vector3 a, Vector3 b, bool on)
    {
        if (!rays[h])
        {
            var go = new GameObject("TeleportRay" + h);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true; lr.positionCount = 2;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false; lr.numCapVertices = 4;
            rays[h] = lr;
        }
        var l = rays[h];
        l.enabled = true;
        l.SetPosition(0, a); l.SetPosition(1, b);
        l.startWidth = on ? 0.012f : 0.006f; l.endWidth = on ? 0.03f : 0.003f;
        Color c = on ? rayOnColor : rayColor;
        Color e = c; if (!on) e.a = 0f;
        l.startColor = c; l.endColor = e;
    }

    void ShowHint(bool on, Transform target, Transform cam)
    {
        if (!on) { if (hint) hint.gameObject.SetActive(false); return; }
        if (!hint)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hint = new GameObject("TeleportHint").AddComponent<TextMesh>();
            hint.font = font;
            hint.GetComponent<MeshRenderer>().material = font.material;
            hint.fontSize = 90; hint.characterSize = 0.012f;
            hint.anchor = TextAnchor.MiddleCenter; hint.alignment = TextAlignment.Center;
            hint.color = rayOnColor;
        }
        hint.text = teleportHint;
        hint.gameObject.SetActive(true);
        hint.transform.position = target.position + Vector3.up * (0.9f + 0.04f * Mathf.Sin(Time.unscaledTime * 3f));
        Vector3 look = hint.transform.position - cam.position;
        if (look.sqrMagnitude > 0.001f) hint.transform.rotation = Quaternion.LookRotation(look);
    }

    void HideRays()
    {
        for (int h = 0; h < 2; h++) { if (rays[h]) rays[h].enabled = false; trigHeld[h] = false; }
        if (hint) hint.gameObject.SetActive(false);
    }
}
