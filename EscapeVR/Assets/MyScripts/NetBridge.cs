using UnityEngine;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Collections.Concurrent;

// 頭盔獨立跑（Quest APK）時，用 Wi-Fi 跟筆電上的 bridge.py 交換 Arduino 資料。
// 不用放進場景，Play 時自動生成。在電腦上跑（編輯器 / Link）時不會啟動，照舊直接開 COM 埠。
//
// 頭盔 → 筆電 UDP 5010："HELLO"（每秒一次）、"A|S90"（送給面板 Arduino）、"K|T0930"（送給鍵盤 Arduino）
// 筆電 → 頭盔 UDP 5011："PING"、"A|K512"、"A|L300"、"A|B2"、"K|P5"、"K|G"
// 樹莓派的卡片由 bridge.py 原封不動轉到頭盔的 UDP 5005（CardLink 不用改）
//
// 找筆電的方式（兩個擇一就好）：
//   1. 下面 laptopIp 填筆電的 IP（bridge.py 開起來會印出來）
//   2. bridge.py 加 --quest <頭盔IP>，頭盔收到第一個封包就會自動記住筆電
[DefaultExecutionOrder(-2000)]
public class NetBridge : MonoBehaviour
{
    // ★ 筆電的 IP，頭盔要跟筆電連同一個 Wi-Fi
    public static string laptopIp = "192.168.0.100";
    // 想在 Unity 編輯器裡先測 bridge.py 時改成 true（正式在電腦上跑請保持 false）
    public static bool testInEditor = false;

    public const int ToLaptopPort = 5010, FromLaptopPort = 5011;

    public static NetBridge I;

    public static bool On
    {
        get
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return true;
#else
            return testInEditor;
#endif
        }
    }

    // 最近 3 秒內有收到筆電的封包
    public static bool Alive { get { return I != null && I.lastRecv > 0 && Time.realtimeSinceStartup - I.lastRecv < 3f; } }

    UdpClient udp;
    Thread thread;
    volatile bool running;
    readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
    volatile string learnedIp;          // 從收到的封包學到的筆電 IP
    IPEndPoint target, broadcast;
    float lastRecv = -1, nextHello;
    bool wasAlive;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        if (!On || I != null) return;
        var go = new GameObject("NetBridge");
        DontDestroyOnLoad(go);
        go.AddComponent<NetBridge>();
    }

    void Awake()
    {
        if (I != null && I != this) { Destroy(gameObject); return; }
        I = this;
        try
        {
            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, FromLaptopPort));
            udp.EnableBroadcast = true;
            running = true;
            thread = new Thread(Read) { IsBackground = true };
            thread.Start();
        }
        catch (System.Exception e) { Debug.LogWarning("NetBridge 開不了 UDP " + FromLaptopPort + "：" + e.Message); }

        IPAddress ip;
        if (IPAddress.TryParse(laptopIp, out ip)) target = new IPEndPoint(ip, ToLaptopPort);
        broadcast = new IPEndPoint(IPAddress.Broadcast, ToLaptopPort);
        Debug.Log("NetBridge 啟動，筆電 IP 預設 " + laptopIp);
    }

    void Read()
    {
        var ep = new IPEndPoint(IPAddress.Any, 0);
        while (running)
        {
            try
            {
                byte[] data = udp.Receive(ref ep);
                learnedIp = ep.Address.ToString();
                string all = Encoding.UTF8.GetString(data);
                foreach (var line in all.Split('\n'))
                {
                    string s = line.Trim();
                    if (s.Length > 0) inbox.Enqueue(s);
                }
            }
            catch { }
        }
    }

    void Update()
    {
        // 從封包學到筆電的位置就改送那裡（IP 換了也不用重新打包）
        string li = learnedIp;
        if (li != null && (target == null || target.Address.ToString() != li))
        {
            IPAddress ip;
            if (IPAddress.TryParse(li, out ip)) { target = new IPEndPoint(ip, ToLaptopPort); Debug.Log("NetBridge 找到筆電 " + li); }
        }

        string s;
        while (inbox.TryDequeue(out s))
        {
            lastRecv = Time.realtimeSinceStartup;
            if (s.Length > 2 && s[1] == '|')
            {
                string body = s.Substring(2);
                if (s[0] == 'A') { if (ArduinoLink.I) ArduinoLink.I.Feed(body); }
                else if (s[0] == 'K') { if (KeypadLink.I) KeypadLink.I.Feed(body); }
            }
        }

        // 每秒打招呼，讓 bridge.py 知道頭盔在哪
        if (Time.realtimeSinceStartup >= nextHello)
        {
            nextHello = Time.realtimeSinceStartup + 1f;
            Raw("HELLO", true);
        }

        bool alive = Alive;
        if (alive != wasAlive) { wasAlive = alive; Debug.Log(alive ? "NetBridge：面板已連線" : "NetBridge：面板斷線"); }
    }

    // dev：'A' 面板 Arduino、'K' 鍵盤 Arduino
    public static void Send(char dev, string msg)
    {
        if (I == null) return;
        I.Raw(dev + "|" + msg, false);
    }

    void Raw(string msg, bool alsoBroadcast)
    {
        if (udp == null) return;
        byte[] b = Encoding.UTF8.GetBytes(msg);
        try { if (target != null) udp.Send(b, b.Length, target); } catch { }
        if (alsoBroadcast && !Alive) { try { udp.Send(b, b.Length, broadcast); } catch { } }
    }

    void OnDestroy()
    {
        if (I != this) return;
        I = null;
        running = false;
        try { if (udp != null) udp.Close(); } catch { }
        if (thread != null) thread.Join(200);
    }
}
