using UnityEngine;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Collections.Concurrent;

// 接收樹莓派用 UDP 送來的卡片編號（"C3" = 3 號卡，"H" = 心跳）
public class CardLink : MonoBehaviour
{
    public static CardLink I;
    public int port = 5005;                      // 要跟樹莓派 card_reader.py 的 --port 一樣

    public ConcurrentQueue<int> cards = new ConcurrentQueue<int>();
    public int LastCard { get; private set; } = -1;
    public bool Alive { get { return lastMsg > 0 && Time.realtimeSinceStartup - lastMsg < 3f; } }

    UdpClient udp;
    Thread thread;
    volatile bool running;
    volatile bool gotMsg;
    volatile int lastCardRaw = -1;
    float lastMsg = -1;

    void Awake() { I = this; }

    void Start()
    {
        try
        {
            udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            running = true;
            thread = new Thread(Read) { IsBackground = true };
            thread.Start();
            Debug.Log("CardLink 開始接收 UDP " + port);
        }
        catch (System.Exception e) { Debug.LogWarning("CardLink 開不了 UDP " + port + "：" + e.Message); }
    }

    void Read()
    {
        var ep = new IPEndPoint(IPAddress.Any, 0);
        while (running)
        {
            try
            {
                byte[] data = udp.Receive(ref ep);
                string s = Encoding.ASCII.GetString(data).Trim();
                gotMsg = true;
                if (s.Length >= 2 && s[0] == 'C' && int.TryParse(s.Substring(1), out int id))
                {
                    cards.Enqueue(id);
                    lastCardRaw = id;
                    Debug.Log("CardLink 收到卡片 " + id + "（來自 " + ep.Address + "）");
                }
            }
            catch { }
        }
    }

    void Update()
    {
        if (gotMsg) { gotMsg = false; lastMsg = Time.realtimeSinceStartup; }
        LastCard = lastCardRaw;
    }

    // 把還沒處理的卡片清掉（還沒輪到這關時用）
    public void Clear()
    {
        while (cards.TryDequeue(out _)) { }
    }

    void OnDestroy()
    {
        running = false;
        if (udp != null) udp.Close();
        if (thread != null) thread.Join(200);
    }
}