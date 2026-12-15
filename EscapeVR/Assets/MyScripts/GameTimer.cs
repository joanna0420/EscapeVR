using UnityEngine;
using UnityEngine.UI;

public class GameTimer : MonoBehaviour
{
    public GuideManager guide;
    public Text timerText;                    // 畫面上的計時文字
    public float totalSeconds = 600f;         // 10 分鐘
    public KeyCode testKey = KeyCode.Return;  // 沒接按鈕時用 Enter 測
    public AudioClip startSound, timeUpSound;
    public int finishStep = 6;                // 到這步就停表

    // 給 GameOver（失敗畫面／重玩）用的
    [HideInInspector] public bool restartPressed;                    // 遊戲結束後又按了開始鈕
    public bool TimeUp { get { return ended && left <= 0f; } }       // 時間用完了
    public bool Ended { get { return ended; } }
    public bool Started { get { return started; } }
    public float Left { get { return left; } }

    GamepadMove[] movers;
    float left;
    bool started, ended;
    int lastShown = -1;

    void Start()
    {
        movers = FindObjectsByType<GamepadMove>(FindObjectsSortMode.None);
        left = totalSeconds;
        Lock(true);                           // 一開始不能動
        timerText.text = "按下開始按鈕";
        timerText.color = Color.white;
        SendDisplay(left);
    }

    void Update()
    {
        bool pressed = Input.GetKeyDown(testKey) ||
                       (KeypadLink.I != null && KeypadLink.I.ConsumeStart());
        // 剛載入（重玩）的 2 秒內、或還在輸入隊名時，開始鈕不算（避免誤觸直接開始／直接重玩）
        if (Time.timeSinceLevelLoad < 2f) pressed = false;
        if (!started && Leaderboard.WaitingForName) pressed = false;

        if (!started)
        {
            if (pressed)
            {
                started = true;
                Lock(false);                  // 開始，可以動
                if (startSound) AudioSource.PlayClipAtPoint(startSound, Camera.main.transform.position);
            }
            return;
        }
        if (ended)
        {
            if (pressed) restartPressed = true;   // 結束後再按開始鈕 = 想重玩（GameOver 會處理）
            return;
        }

        if (guide != null && guide.Current >= finishStep)
        {
            ended = true;
            timerText.text = "通關！剩餘 " + Format(left);
            return;
        }

        left -= Time.deltaTime;
        if (left <= 0)
        {
            left = 0;
            ended = true;
            Lock(true);                       // 時間到，鎖住
            timerText.text = "時間到！";
            SendDisplay(0);
            if (timeUpSound) AudioSource.PlayClipAtPoint(timeUpSound, Camera.main.transform.position);
            return;
        }

        timerText.text = Format(left);
        timerText.color = left <= 60 ? Color.red : Color.white;
        SendDisplay(left);
    }

    void SendDisplay(float s)
    {
        int t = Mathf.CeilToInt(s);
        if (t == lastShown || ArduinoLink.I == null) return;
        lastShown = t;
        ArduinoLink.I.Send("T" + (t / 60).ToString("00") + (t % 60).ToString("00"));
    }

    string Format(float s)
    {
        int t = Mathf.CeilToInt(s);
        return (t / 60).ToString("00") + ":" + (t % 60).ToString("00");
    }

    void Lock(bool on)
    {
        foreach (var m in movers) if (m) m.enabled = !on;
    }
}
