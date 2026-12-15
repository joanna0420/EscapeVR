using UnityEngine;

// 伺服馬達＝逃脫進度指針：每完成一關轉 1/4（4 關轉滿 180 度）
public class ServoProgress : MonoBehaviour
{
    public GuideManager guide;
    public int[] stageSteps = { 1, 3, 5, 7 };   // 四關的 stepIndex（旋鈕、燈籠、符文、動物）
    public int fullAngle = 180;                 // 四關都過＝轉到這個角度
    int lastSent = -1;
    float resendTimer;                          // 每秒補送一次，網路掉封包也會跟上
    float startDelay = 2.5f;                    // Arduino 剛連上會重開機，先等一下

    void Update()
    {
        if (startDelay > 0) { startDelay -= Time.unscaledDeltaTime; return; }
        var link = ArduinoLink.I;
        if (guide == null || link == null || !link.connected) return;

        int done = 0;
        foreach (int s in stageSteps) if (guide.Current > s) done++;   // 走過該關的步驟＝那關完成
        int angle = Mathf.Clamp(done * fullAngle / Mathf.Max(1, stageSteps.Length), 0, 180);
        resendTimer -= Time.unscaledDeltaTime;
        if (angle != lastSent || resendTimer <= 0f)
        {
            resendTimer = 1f;
            link.Send("S" + angle);
            lastSent = angle;
        }
    }
}
