#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
虛實之鑰 第四關：樹莓派卡片辨識
Camera Module 3 (Picamera2) 拍卡片 → OpenCV 找 ArUco (DICT_4X4_50, ID 0~7)
→ 用 UDP 把卡片編號送給 Unity（訊息 "C3" = 看到 3 號卡；每秒送一次 "H" 當心跳）

用法：
  python3 card_reader.py                 # 廣播給同一個 Wi-Fi 裡的所有電腦（最簡單）
  python3 card_reader.py --ip 192.168.x.x  # 廣播收不到時，直接指定筆電 IP
  python3 card_reader.py --show          # 有桌面(螢幕/VNC)時開預覽視窗，方便對準
  python3 card_reader.py --lens 10       # 自動對焦不穩時，手動對焦在 10 cm
按 Ctrl+C 結束（--show 時也可以在視窗按 q）。
"""
import argparse
import socket
import time

import cv2
from picamera2 import Picamera2

try:
    from libcamera import controls
except ImportError:
    controls = None

ap = argparse.ArgumentParser()
ap.add_argument("--ip", default="255.255.255.255", help="Unity 電腦的 IP（預設廣播）")
ap.add_argument("--port", type=int, default=5005, help="UDP port，要跟 Unity CardLink 一樣")
ap.add_argument("--show", action="store_true", help="開預覽視窗（需要桌面）")
ap.add_argument("--lens", type=float, default=0, help="手動對焦屈光度，10 = 10 cm；0 = 自動對焦")
ap.add_argument("--hold", type=int, default=4, help="同一張卡連續看到幾張畫面才送出")
ap.add_argument("--maxid", type=int, default=7, help="最大卡片編號")
args = ap.parse_args()

# ---------- ArUco（相容 OpenCV 4.6 舊寫法與 4.7 以後新寫法）----------
dictionary = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
if hasattr(cv2.aruco, "ArucoDetector"):
    _det = cv2.aruco.ArucoDetector(dictionary, cv2.aruco.DetectorParameters())
    def detect(gray):
        return _det.detectMarkers(gray)
else:
    _params = cv2.aruco.DetectorParameters_create()
    def detect(gray):
        return cv2.aruco.detectMarkers(gray, dictionary, parameters=_params)

# ---------- 相機（講義 Lab 2 的 Picamera2 → NumPy frame）----------
picam2 = Picamera2()
config = picam2.create_preview_configuration(main={"size": (640, 480), "format": "RGB888"})
picam2.configure(config)
picam2.start()
try:
    if controls is not None:
        if args.lens > 0:
            picam2.set_controls({"AfMode": controls.AfModeEnum.Manual, "LensPosition": args.lens})
        else:
            picam2.set_controls({"AfMode": controls.AfModeEnum.Continuous,
                                 "AfRange": controls.AfRangeEnum.Macro})
except Exception as e:
    print("（這顆相機不支援對焦設定，略過）", e)
time.sleep(1.0)

# ---------- UDP ----------
sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
sock.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
target = (args.ip, args.port)

def send(msg):
    try:
        sock.sendto(msg.encode("ascii"), target)
    except OSError as e:
        print("送不出去：", e)

print("開始辨識，送到 %s:%d（Ctrl+C 結束）" % target)

candidate, count, sent, missing = -1, 0, -1, 0
last_beat = 0.0
RELEASE = 8          # 連續幾張畫面沒看到卡 → 視為卡片拿走了

try:
    while True:
        frame = picam2.capture_array()          # RGB888 = OpenCV 的 BGR 順序
        gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
        corners, ids, _ = detect(gray)

        # 找畫面中最大的那張合法卡片
        best, best_area = -1, 0
        if ids is not None:
            for c, i in zip(corners, ids.flatten()):
                i = int(i)
                if 0 <= i <= args.maxid:
                    area = cv2.contourArea(c[0])
                    if area > best_area:
                        best, best_area = i, area

        if best >= 0:
            missing = 0
            if best == candidate:
                count += 1
            else:
                candidate, count = best, 1
            # 穩定看到 hold 張才送，而且同一張卡放著不動只送一次
            if count >= args.hold and best != sent:
                send("C%d" % best)
                sent = best
                print("看到卡片 %d → 送出 C%d" % (best, best))
        else:
            missing += 1
            if missing >= RELEASE:
                candidate, count, sent = -1, 0, -1

        now = time.time()
        if now - last_beat > 1.0:               # 心跳：讓 Unity 知道樹莓派還活著
            send("H")
            last_beat = now

        if args.show:
            if ids is not None:
                cv2.aruco.drawDetectedMarkers(frame, corners, ids)
            text = "card: %d" % best if best >= 0 else "no card"
            cv2.putText(frame, text, (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 1, (0, 255, 0), 2)
            cv2.imshow("card_reader", frame)
            if cv2.waitKey(1) & 0xFF == ord("q"):
                break
except KeyboardInterrupt:
    pass
finally:
    picam2.stop()
    if args.show:
        cv2.destroyAllWindows()
    print("結束")
