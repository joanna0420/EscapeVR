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

    void Awake() { I = this; }

    // 重玩（重新載入場景）時，上一次的連線可能還沒完全放開，所以打不開會多試幾次
    IEnumerator Start()
    {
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
                string s = port.ReadLine().Trim();
                if (s.Length >= 2 && s[0] == 'P') keys.Enqueue(s[1]);
                else if (s == "G") startFlag = true;
            }
            catch (System.TimeoutException) { }
            catch { }
        }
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
        try { if (port != null && port.IsOpen) port.WriteLine(msg); } catch { }
    }

    void OnDestroy()
    {
        running = false;
        if (thread != null) thread.Join(300);
        try { if (port != null && port.IsOpen) port.Close(); } catch { }
    }
}
