using System.Collections;
using System.Collections.Concurrent;
using System.IO.Ports;
using System.Threading;
using UnityEngine;

public class ArduinoLink : MonoBehaviour
{
    public static ArduinoLink I;
    public string portName = "COM8";
    public bool connected;
    public int knob = 512;
    public new int light = -1;                   // 光敏 0~1023
    public ConcurrentQueue<int> buttons = new ConcurrentQueue<int>();

    SerialPort port; Thread reader; volatile bool running;

    bool dup;   // 重玩時新場景裡多出來的那一個

    // 重玩（重新載入場景）時保留同一個連線，不關掉再重開，
    // 因為每次重新開 COM 埠 Arduino 都會自動重開機（燈會一直閃、伺服亂跳）
    void Awake()
    {
        if (I != null && I != this) { dup = true; Destroy(gameObject); return; }
        I = this;
        if (transform.parent) transform.SetParent(null);
        DontDestroyOnLoad(gameObject);
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += Cleared;
    }

    // 重玩後把上一場沒處理的按鈕清掉
    void Cleared(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        while (buttons.TryDequeue(out _)) { }
    }

    // 重玩（重新載入場景）時，上一次的連線可能還沒完全放開，所以打不開會多試幾次
    IEnumerator Start()
    {
        if (dup) yield break;
        // 頭盔獨立跑：不開 COM 埠，資料由 NetBridge 從筆電轉過來
        if (NetBridge.On) { connected = true; yield break; }
        string err = "";
        for (int tries = 0; tries < 6 && !connected; tries++)
        {
            try
            {
                port = new SerialPort(portName, 9600);
                port.ReadTimeout = 100;
                port.WriteTimeout = 100;
                port.Open();
                running = true; connected = true;
                reader = new Thread(ReadLoop); reader.IsBackground = true; reader.Start();
            }
            catch (System.Exception e) { err = e.Message; port = null; }
            if (!connected) yield return new WaitForSecondsRealtime(0.5f);
        }
        if (!connected) Debug.LogWarning("Arduino 連不上：" + err);
    }

    void ReadLoop()
    {
        while (running)
        {
            try
            {
                Feed(port.ReadLine());
            }
            catch { }
        }
    }

    // 處理 Arduino 送來的一行（COM 埠或 NetBridge 都走這裡）
    public void Feed(string line)
    {
        string s = line.Trim();
        if (s.StartsWith("K")) int.TryParse(s.Substring(1), out knob);
        else if (s.StartsWith("L")) int.TryParse(s.Substring(1), out light);
        else if (s.StartsWith("B") && int.TryParse(s.Substring(1), out int b)) buttons.Enqueue(b);
    }

    public void Send(string msg)
    {
        if (NetBridge.On) { NetBridge.Send('A', msg); return; }
        if (!connected || port == null || !port.IsOpen) return;
        try { port.WriteLine(msg); }
        catch (System.Exception e) { Debug.LogWarning("送不出去：" + e.Message); }
    }

    void OnDestroy()
    {
        if (dup) return;
        if (I == this) I = null;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Cleared;
        running = false;
        if (reader != null) reader.Join(300);
        try { if (port != null && port.IsOpen) port.Close(); } catch { }
        connected = false;
    }
}
