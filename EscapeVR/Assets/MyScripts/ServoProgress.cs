using UnityEngine;

public class ServoProgress : MonoBehaviour
{
    public GuideManager guide;
    public int totalSteps = 5;      // 引導總步數，走完 = 180 度
    int lastSent = -1;
    float startDelay = 2.5f;        // Arduino 連線後會重開機，等它一下

    void Update()
    {
        if (startDelay > 0) { startDelay -= Time.deltaTime; return; }
        var link = ArduinoLink.I;
        if (guide == null || link == null || !link.connected) return;

        int angle = Mathf.Clamp(guide.Current * 180 / totalSteps, 0, 180);
        if (angle != lastSent)
        {
            link.Send("S" + angle);
            lastSent = angle;
        }
    }
}