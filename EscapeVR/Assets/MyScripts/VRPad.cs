using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

// VR 手把的按鍵（左右手都算）。不用放進場景，按 Play 就會自動出現。
//   A 鍵（左手是 X 鍵）＝ 確認／互動：關說明手冊、拉窗簾、開寶箱、拿鑰匙、開鎖
//   B 鍵（左手是 Y 鍵）＝ 打開說明書
// 其他程式用 VRPad.ADown / VRPad.BDown 問「這一幀有沒有剛按下」。
// PS4 手把和鍵盤的按法都還在，沒有 VR 頭盔時照舊測試。
[DefaultExecutionOrder(-1000)]
public class VRPad : MonoBehaviour
{
    public static bool ADown { get; private set; }   // A / X 剛按下
    public static bool BDown { get; private set; }   // B / Y 剛按下
    public static bool Present { get; private set; } // 有沒有偵測到 VR 手把

    // 提示文字用的按鍵名稱
    public const string AName = "A 鍵";
    public const string BName = "B 鍵";

    static readonly List<InputDevice> devs = new List<InputDevice>();
    bool a, b;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<VRPad>()) return;
        var go = new GameObject("VRPad (auto)");
        DontDestroyOnLoad(go);
        go.AddComponent<VRPad>();
    }

    void Update()
    {
        bool na = false, nb = false;
        InputDevices.GetDevicesWithCharacteristics(
            InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.HeldInHand, devs);
        Present = devs.Count > 0;
        foreach (var d in devs)
        {
            bool v;
            if (d.TryGetFeatureValue(CommonUsages.primaryButton, out v) && v) na = true;
            if (d.TryGetFeatureValue(CommonUsages.secondaryButton, out v) && v) nb = true;
        }
        ADown = na && !a;
        BDown = nb && !b;
        a = na; b = nb;
    }

    void OnDisable() { ADown = BDown = false; }
}
