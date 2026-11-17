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

    void Awake() { I = this; }

    // 重玩（重新載入場景）時，上一次的連線可能還沒完全放開，所以打不開會多試幾次
    IEnumerator Start()
    {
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
                string s = port.ReadLine().Trim();
                if (s.StartsWith("K")) int.TryParse(s.Substring(1), out knob);
                else if (s.StartsWith("L")) int.TryParse(s.Substring(1), out light);
                else if (s.StartsWith("B") && int.TryParse(s.Substring(1), out int b)) buttons.Enqueue(b);
            }
            catch { }
        }
    }

    public void Send(string msg)
    {
        if (!connected || port == null || !port.IsOpen) return;
        try { port.WriteLine(msg); }
        catch (System.Exception e) { Debug.LogWarning("送不出去：" + e.Message); }
    }

    void OnDestroy()
    {
        running = false;
        if (reader != null) reader.Join(300);
        try { if (port != null && port.IsOpen) port.Close(); } catch { }
        connected = false;
    }
}
