using UnityEngine;
using System.Collections;
using System.IO.Ports;
using System.Threading;
using System.Collections.Concurrent;

public class KeypadLink : MonoBehaviour
{
    public static KeypadLink I;
    public string portName = "COM9";
    public int baud = 9600;

    public ConcurrentQueue<char> keys = new ConcurrentQueue<char>();
    volatile bool startFlag;

    SerialPort port;
    Thread thread;
    volatile bool running;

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

    // 重玩後把上一場沒處理的按鍵和開始鈕清掉，避免一載入就自動開始
    void Cleared(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        while (keys.TryDequeue(out _)) { }
        startFlag = false;
    }

    // 重玩（重新載入場景）時，上一次的連線可能還沒完全放開，所以打不開會多試幾次
    IEnumerator Start()
    {
        if (dup) yield break;
        // 頭盔獨立跑：不開 COM 埠，資料由 NetBridge 從筆電轉過來
        if (NetBridge.On) yield break;
        string err = "";
        for (int tries = 0; tries < 6 && !running; tries++)
        {
            try
            {
                port = new SerialPort(portName, baud) { ReadTimeout = 100, WriteTimeout = 100, NewLine = "\n" };
                port.Open();
                running = true;
                thread = new Thread(Read) { IsBackground = true };
                thread.Start();
            }
            catch (System.Exception e) { err = e.Message; port = null; }
            if (!running) yield return new WaitForSecondsRealtime(0.5f);
        }
        if (!running) Debug.LogWarning("KeypadLink 打不開 " + portName + "：" + err);
    }

    void Read()
    {
        while (running)
        {
            try
            {
                Feed(port.ReadLine());
            }
            catch (System.TimeoutException) { }
            catch { }
        }
    }

    // 處理 Arduino 送來的一行（COM 埠或 NetBridge 都走這裡）
    public void Feed(string line)
    {
        string s = line.Trim();
        if (s.Length >= 2 && s[0] == 'P') keys.Enqueue(s[1]);
        else if (s == "G") startFlag = true;
    }

    // 開始按鈕：讀一次就清掉
    public bool ConsumeStart()
    {
        if (!startFlag) return false;
        startFlag = false;
        return true;
    }

    // 送資料給 Arduino（顯示器倒數）
    public void Send(string msg)
    {
        if (NetBridge.On) { NetBridge.Send('K', msg); return; }
        try { if (port != null && port.IsOpen) port.WriteLine(msg); } catch { }
    }

    void OnDestroy()
    {
        if (dup) return;
        if (I == this) I = null;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Cleared;
        running = false;
        if (thread != null) thread.Join(300);
        try { if (port != null && port.IsOpen) port.Close(); } catch { }
    }
}
