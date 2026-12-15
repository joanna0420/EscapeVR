# -*- coding: utf-8 -*-
"""
筆電轉送程式：頭盔（Quest APK）<-> 筆電 <-> 兩塊 Arduino、樹莓派

用法（在筆電上，裝過 pyserial：pip install pyserial）：
    python bridge.py
    python bridge.py --arduino COM8 --keypad COM12
    python bridge.py --quest 192.168.0.123      # 直接指定頭盔 IP（廣播不通時用）

做的事：
  ・開兩個 COM 埠，Arduino 送來的每一行轉給頭盔（UDP 5011，"A|K512"、"K|P5"）
  ・頭盔送來 "A|S90"、"K|T0930" 就寫進對應的 Arduino
  ・收樹莓派送到筆電 UDP 5005 的卡片（"C3"），原封不動轉到頭盔的 UDP 5005
    （樹莓派那邊照舊用 --ip 筆電IP，不用改）
  ・COM 埠一直開著，Unity 遊戲重玩不會讓 Arduino 重開機
按 Ctrl+C 結束。
"""
import argparse
import socket
import threading
import time

try:
    import serial
except ImportError:
    raise SystemExit("缺少 pyserial，請先執行：pip install pyserial")

TO_LAPTOP = 5010     # 頭盔 -> 筆電
TO_QUEST = 5011      # 筆電 -> 頭盔
CARD_PORT = 5005     # 樹莓派 -> 筆電 -> 頭盔

ap = argparse.ArgumentParser()
ap.add_argument("--arduino", default="COM8", help="面板 Arduino（旋鈕、光敏、按鈕、伺服、顯示器）")
ap.add_argument("--keypad", default="COM12", help="鍵盤 Arduino（4x4 鍵盤、開始鈕）")
ap.add_argument("--baud", type=int, default=9600)
ap.add_argument("--quest", default=None, help="頭盔 IP（不填就等頭盔自己打招呼）")
ap.add_argument("--no-card", action="store_true", help="不轉送樹莓派卡片")
args = ap.parse_args()

lock = threading.Lock()
quest = {"ip": args.quest, "last": 0.0}
ports = {"A": None, "K": None}
names = {"A": args.arduino, "K": args.keypad}
label = {"A": "面板 Arduino", "K": "鍵盤 Arduino"}

sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
sock.bind(("0.0.0.0", TO_LAPTOP))


def log(*a):
    print(time.strftime("%H:%M:%S"), *a, flush=True)


def to_quest(msg, port=TO_QUEST):
    ip = quest["ip"]
    if not ip:
        return
    try:
        sock.sendto(msg.encode("utf-8"), (ip, port))
    except OSError:
        pass


def serial_loop(tag):
    """開 COM 埠，讀到的每一行轉給頭盔；斷線會自動重連。"""
    failed = False
    while True:
        try:
            p = serial.Serial(names[tag], args.baud, timeout=0.2)
            failed = False
            ports[tag] = p
            log(f"{label[tag]} {names[tag]} 已連上")
            buf = b""
            while True:
                buf += p.read(256)
                while b"\n" in buf:
                    line, buf = buf.split(b"\n", 1)
                    s = line.decode("ascii", "ignore").strip()
                    if s:
                        to_quest(f"{tag}|{s}")
                        if not (tag == "A" and s[:1] in "KL"):   # 旋鈕/光敏每 100ms 一次，不印
                            log(f"{label[tag]} -> 頭盔：{s}")
        except serial.SerialException as e:
            if ports[tag] is not None:
                log(f"{label[tag]} 斷線：{e}")
            elif not failed:
                log(f"{label[tag]} {names[tag]} 打不開（{e}），會一直重試（Arduino IDE 序列埠監控視窗要關掉）")
                failed = True
            ports[tag] = None
            time.sleep(2)


last_s = {}


def recv_loop():
    """收頭盔送來的東西。"""
    while True:
        try:
            data, addr = sock.recvfrom(1024)
        except OSError:
            continue
        msg = data.decode("utf-8", "ignore").strip()
        if addr[0] != quest["ip"]:
            log(f"★ 頭盔已連上：{addr[0]}")
            quest["ip"] = addr[0]
        quest["last"] = time.time()
        if msg == "HELLO":
            continue
        if len(msg) > 2 and msg[1] == "|" and msg[0] in ports:
            p = ports[msg[0]]
            if p is not None:
                try:
                    p.write((msg[2:] + "\n").encode("ascii", "ignore"))
                except serial.SerialException:
                    pass
            body = msg[2:]
            repeat = body.startswith("S") and last_s.get(msg[0]) == body   # 馬達角度每秒補送，重複的不印
            if body.startswith("S"):
                last_s[msg[0]] = body
            if not body.startswith("T") and not repeat:  # 倒數每秒一次，不印
                log(f"頭盔 -> {label[msg[0]]}：{msg[2:]}")


def card_loop():
    """樹莓派卡片轉給頭盔。"""
    c = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    c.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    try:
        c.bind(("0.0.0.0", CARD_PORT))
    except OSError as e:
        log(f"UDP {CARD_PORT} 被占用（Unity 編輯器還開著 Play？），不轉送卡片：{e}")
        return
    log(f"等待樹莓派卡片（UDP {CARD_PORT}）")
    while True:
        data, addr = c.recvfrom(1024)
        s = data.decode("ascii", "ignore").strip()
        to_quest(s, CARD_PORT)
        if s != "H":
            log(f"樹莓派 {addr[0]} -> 頭盔：{s}")


def ping_loop():
    """每秒送 PING，讓頭盔知道筆電在哪；超過 5 秒沒收到頭盔就提示。"""
    warned = False
    while True:
        to_quest("PING")
        gone = quest["last"] and time.time() - quest["last"] > 5
        if gone and not warned:
            log("頭盔超過 5 秒沒回應（頭盔睡著了或 App 沒開？）")
            warned = True
        if not gone:
            warned = False
        time.sleep(1)


def my_ips():
    ips = set()
    try:
        for ip in socket.gethostbyname_ex(socket.gethostname())[2]:
            if not ip.startswith("127."):
                ips.add(ip)
    except OSError:
        pass
    try:
        s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        s.connect(("8.8.8.8", 80))
        ips.add(s.getsockname()[0])
        s.close()
    except OSError:
        pass
    return sorted(ips)


print("=" * 52)
print(" 虛實之鑰 筆電轉送程式")
print(" 筆電的 IP：", "、".join(my_ips()) or "（查不到）")
print(" → 頭盔要跟筆電連同一個 Wi-Fi")
print(" → NetBridge.cs 的 laptopIp 填上面 Wi-Fi 那個 IP")
print("   或這裡加 --quest 頭盔IP")
print("=" * 52, flush=True)

for t in ("A", "K"):
    threading.Thread(target=serial_loop, args=(t,), daemon=True).start()
threading.Thread(target=recv_loop, daemon=True).start()
threading.Thread(target=ping_loop, daemon=True).start()
if not args.no_card:
    threading.Thread(target=card_loop, daemon=True).start()
if not args.quest:
    log("等頭盔打開遊戲…")

HELP = """
可以在這個視窗打指令假裝面板（打完按 Enter）：
  g           按開始鈕
  k 123A#     依序按鍵盤（0~9 A~D * #）
  b1 ~ b4     按面板按鈕 1~4（紅綠藍黃）
  knob 512    旋鈕轉到 0~1023
  light 900   光感測器數值 0~1023（數字大＝遮住、房間暗，看你的接法）
  help        再看一次
※ 真的 Arduino 接著的話，旋鈕和光感會被它每 0.1 秒蓋掉
"""


def fake(cmd):
    c = cmd.strip()
    low = c.lower()
    if not c:
        return
    if not quest["ip"]:
        log("頭盔還沒連上，送不出去")
        return
    if low == "help":
        print(HELP, flush=True)
    elif low == "g":
        to_quest("K|G")
        log("假裝：開始鈕")
    elif low.startswith("k "):
        for ch in c[2:].strip().upper():
            if ch in "0123456789ABCD*#":
                to_quest(f"K|P{ch}")
                time.sleep(0.05)
        log(f"假裝：鍵盤 {c[2:].strip().upper()}")
    elif low in ("b1", "b2", "b3", "b4"):
        to_quest(f"A|B{low[1]}")
        log(f"假裝：面板按鈕 {low[1]}")
    elif low.startswith("knob ") and low[5:].strip().isdigit():
        to_quest(f"A|K{int(low[5:])}")
        log(f"假裝：旋鈕 {int(low[5:])}")
    elif low.startswith("light ") and low[6:].strip().isdigit():
        to_quest(f"A|L{int(low[6:])}")
        log(f"假裝：光感 {int(low[6:])}")
    else:
        log("看不懂這個指令，打 help 看說明")


print(HELP, flush=True)
try:
    while True:
        try:
            line = input()
        except EOFError:
            time.sleep(1)
            continue
        fake(line)
except KeyboardInterrupt:
    print("結束")
