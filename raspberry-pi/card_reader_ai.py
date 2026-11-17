#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
虛實之鑰 第四關（AI 版）：樹莓派用 YOLO11n 自己認動物，不用 ArUco
Camera Module 3 (Picamera2) → YOLO11n（講義 Lab 2/3 的 Ultralytics）→ UDP 送給 Unity
訊息跟 ArUco 版一樣："C3" = 看到 3 號動物，"H" = 每秒心跳，所以 Unity 不用改程式。

動物編號（YOLO 只認得 COCO 的動物，所以用這 8 種）：
  0 貓  1 狗  2 馬  3 羊  4 斑馬  5 熊  6 大象  7 長頸鹿

用法：
  python3 card_reader_ai.py               # AI 辨識（預設）
  python3 card_reader_ai.py --show        # 有桌面/VNC 時開預覽視窗
  python3 card_reader_ai.py --conf 0.4    # 認不太出來時把信心門檻調低
  python3 card_reader_ai.py --ip 172.20.10.3   # 廣播收不到時指定筆電 IP
  python3 card_reader_ai.py --lens 10     # 手動對焦 10 cm
第一次執行會自動下載 yolo11n.pt（約 5 MB，需要網路）；課堂已有的話放在同一個資料夾即可。
"""
import argparse
import socket
import time

import cv2
from picamera2 import Picamera2
from ultralytics import YOLO

try:
    from libcamera import controls
except ImportError:
    controls = None

# COCO 類別編號 → 卡片編號
COCO_TO_CARD = {15: 0, 16: 1, 17: 2, 18: 3, 22: 4, 21: 5, 20: 6, 23: 7}
CARD_NAMES = ["cat", "dog", "horse", "sheep", "zebra", "bear", "elephant", "giraffe"]

ap = argparse.ArgumentParser()
ap.add_argument("--ip", default="255.255.255.255", help="Unity 電腦的 IP（預設廣播）")
ap.add_argument("--port", type=int, default=5005)
ap.add_argument("--model", default="yolo11n.pt")
ap.add_argument("--conf", type=float, default=0.5, help="信心門檻 0~1")
ap.add_argument("--imgsz", type=int, default=320, help="推論尺寸，越小越快")
ap.add_argument("--hold", type=int, default=3, help="連續幾張畫面都是同一隻才送出")
ap.add_argument("--show", action="store_true")
ap.add_argument("--lens", type=float, default=0, help="手動對焦屈光度，10 = 10 cm；0 = 自動")
args = ap.parse_args()

print("載入模型", args.model, "…")
model = YOLO(args.model)

# ---------- 相機（講義 Lab 2：Picamera2 → NumPy frame）----------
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
    print("（對焦設定略過）", e)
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

print("開始 AI 辨識，送到 %s:%d（Ctrl+C 結束）" % target)

candidate, count, sent, missing = -1, 0, -1, 0
last_beat = 0.0
RELEASE = 5          # 連續幾張畫面沒看到動物 → 視為拿走了

try:
    while True:
        frame = picam2.capture_array()          # RGB888 = BGR 順序，YOLO 吃 BGR
        t0 = time.perf_counter()
        r = model.predict(frame, imgsz=args.imgsz, conf=args.conf,
                          classes=list(COCO_TO_CARD.keys()), verbose=False)[0]
        ms = (time.perf_counter() - t0) * 1000

        # 取信心最高的那一隻
        best, best_conf = -1, 0.0
        for cls, cf in zip(r.boxes.cls.tolist(), r.boxes.conf.tolist()):
            cid = COCO_TO_CARD.get(int(cls), -1)
            if cid >= 0 and cf > best_conf:
                best, best_conf = cid, cf

        if best >= 0:
            missing = 0
            if best == candidate:
                count += 1
            else:
                candidate, count = best, 1
            if count >= args.hold and best != sent:
                send("C%d" % best)
                sent = best
                print("認出 %s（%d 號，信心 %.2f，%.0f ms）→ 送出 C%d"
                      % (CARD_NAMES[best], best, best_conf, ms, best))
        else:
            missing += 1
            if missing >= RELEASE:
                candidate, count, sent = -1, 0, -1

        now = time.time()
        if now - last_beat > 1.0:
            send("H")
            last_beat = now

        if args.show:
            img = r.plot()
            cv2.putText(img, "%.0f ms" % ms, (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 1, (0, 255, 0), 2)
            cv2.imshow("card_reader_ai", img)
            if cv2.waitKey(1) & 0xFF == ord("q"):
                break
except KeyboardInterrupt:
    pass
finally:
    picam2.stop()
    if args.show:
        cv2.destroyAllWindows()
    print("結束")
