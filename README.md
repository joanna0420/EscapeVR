# 虛實之鑰 Key of Two Realms
### VR 與實體協作的非對稱密室逃脫｜機電整合與延展實境實驗 2026 期末專題

一位玩家戴 VR 頭盔待在虛擬密室裡，看得到線索卻碰不到機關；另一位玩家站在實體控制面板前，摸得到旋鈕、按鈕、鍵盤和卡片，卻看不到線索。兩人只能靠口頭溝通，在 10 分鐘內解開四道封印、打開寶箱、用金鑰匙開門逃脫。

> 🎬 示範影片：[`docs/video/虛實之鑰_demo.mp4`](docs/video/虛實之鑰_demo.mp4)（2:48，含中文旁白）　📊 期末簡報：[`docs/slides/虛實之鑰_期末簡報.pptx`](docs/slides/虛實之鑰_期末簡報.pptx)（第 4 頁內嵌 demo 影片）

---

## 目錄
1. [系統架構](#1-系統架構)
2. [資料夾結構](#2-資料夾結構)
3. [如何執行（給助教）](#3-如何執行給助教)
4. [關卡說明](#4-關卡說明)
5. [通訊協定](#5-通訊協定)
6. [硬體：零件表與接線](#6-硬體零件表與接線)
7. [Branches 說明](#7-branches-說明)
8. [組員分工](#8-組員分工)
9. [使用的第三方素材](#9-使用的第三方素材)
10. [AI 使用說明](#ai-使用說明)

---

## 1. 系統架構

```
 ┌────────────── 實體控制面板 ──────────────┐          ┌──────── 筆電 (Unity 6.3) ────────┐
 │ Arduino #1 (COM8)                        │  USB      │                                   │
 │  旋鈕 A0、光敏 A1、按鈕 D2–D5、LED D8–D11 │◀────────▶│ ArduinoLink.cs                    │
 │  SG90 進度指針 D6、TM1637 倒數 A2/A3      │  Serial   │                                   │
 │                                          │  9600     │  EscapeRoom 場景                  │
 │ Arduino #2 (COM12)                       │  USB      │  四關謎題 + 開場/結局/排行榜      │      ┌──────────┐
 │  4x4 薄膜鍵盤 D2–D9、開始按鈕 D10        │◀────────▶│ KeypadLink.cs                     │─────▶│ VR 頭盔   │
 │  RGB 三色燈 A0/A1/A2（第 1 關提示）       │  Serial   │                                   │      └──────────┘
 └──────────────────────────────────────────┘  9600     │                                   │
 ┌──────────── 樹莓派 + Camera Module 3 ────┐  UDP 5005 │                                   │
 │ card_reader_ai.py（YOLO11n 認動物照片）   │─────────▶│ CardLink.cs                       │
 │ card_reader.py（備用：ArUco 標記）        │  Wi-Fi/網路線                                 │
 └──────────────────────────────────────────┘           └───────────────────────────────────┘
```

- **Arduino #1**：讀旋鈕、光敏電阻、四顆按鈕；驅動 LED、SG90 伺服（逃脫進度指針）與 TM1637 四位數倒數顯示。
- **Arduino #2**：讀 4x4 薄膜鍵盤與開始按鈕；驅動第 1 關的 RGB 三色燈。
- **樹莓派**：用相機拍桌上的動物卡片，以 YOLO11n 物件偵測辨識是哪一種動物，再用 UDP 送給 Unity。
- **Unity**：遊戲主體，負責場景、關卡邏輯、計時、提示、排行榜，並把進度回傳給 Arduino（伺服角度、倒數時間、三色燈顏色）。

上圖是**在筆電 Unity 編輯器執行**（模式 A）的接法。正式展示時我們把遊戲打包成 APK 直接在 Meta Quest 上跑（模式 B），這時 Arduino 仍然插在筆電，由筆電上的 `bridge.py` 用 Wi-Fi（UDP）轉送：

```
 Arduino #1 (COM8) ─┐ USB Serial 9600                         UDP 5011（筆電→頭盔）
                    ├────────▶ 筆電 bridge.py ◀════════════════════════════▶ Quest 頭盔（APK）
 Arduino #2 (COM12)─┘                ▲          UDP 5010（頭盔→筆電）       NetBridge.cs
                                     │ UDP 5005                    ════▶ UDP 5005（卡片原樣轉送）
 樹莓派 card_reader_ai.py ───────────┘
```

## 2. 資料夾結構

```
.
├── EscapeVR/                 Unity 6.3 LTS 專案（URP + XR Interaction Toolkit）
│   ├── Assets/MyScripts/     我們寫的所有 C# 腳本（見下表）
│   ├── Assets/VR Beginner/Scenes/Final/EscapeRoom.unity   ← 主場景
│   ├── Packages/             套件清單（打開專案時 Unity 會自動下載）
│   └── ProjectSettings/
├── arduino/
│   ├── board1_panel/         Arduino #1：旋鈕、光敏、按鈕、LED、伺服、TM1637
│   └── board2_keypad/        Arduino #2：4x4 鍵盤、開始按鈕、RGB 三色燈
├── raspberry-pi/
│   ├── card_reader_ai.py     第四關 AI 版（YOLO11n）← 主要使用
│   ├── card_reader.py        第四關 ArUco 版（備用，卡片背面）
│   └── cards/                動物卡片列印檔（第 1 頁彩色照片、第 2 頁 ArUco）
├── hardware/
│   ├── wiring/接線圖.pdf
│   └── 3d-print/             控制面板固定座 STL 與產生程式
└── docs/
    ├── proposal/             提案報告（原版與修訂版）
    ├── slides/               期末簡報
    └── video/                示範影片
```

### 主要腳本（`EscapeVR/Assets/MyScripts/`）

| 腳本 | 功能 |
|---|---|
| `ArduinoLink.cs` / `KeypadLink.cs` / `CardLink.cs` | 與 Arduino #1、Arduino #2、樹莓派的通訊 |
| `GuideManager.cs` | 遊戲流程（魔法陣導引、步驟 0–8） |
| `GameTimer.cs` | 按開始鈕後 10 分鐘倒數，送到 TM1637 |
| `ServoProgress.cs` | 依進度轉動實體 SG90 指針 |
| `KnobPuzzle.cs` | 第 1 關「星盤校準」 |
| `MemoryPuzzle.cs` | 第 2 關「燈籠記憶」 |
| `RunePuzzle.cs`、`RuneTable.cs`、`RuneLegend.cs`、`LightRoom.cs`、`Curtain.cs`、`LegendToggle.cs` | 第 3 關「暗室符文」 |
| `AnimalPuzzle.cs`、`BlockAnimal.cs` | 第 4 關「星獸召喚」 |
| `FinalEscape.cs` | 結局：開寶箱、拿鑰匙、開門 |
| `TitleScreen.cs`、`StageBriefing.cs`、`HintSystem.cs`、`Celebration.cs`、`BackgroundMusic.cs`、`GameOver.cs`、`Leaderboard.cs` | 開場、關卡說明手冊、卡關提示、過關動畫、音樂、失敗畫面、排行榜（Play 時自動生成，不用放進場景） |
| `GamepadMove.cs`、`VRPad.cs`、`VRIdleTurn.cs` | 移動（VR 手把／PS4 手把／鍵盤＋滑鼠）、按鍵、開始前轉身 |
| `VRPanel.cs` | 戴頭盔時把 UI 變成跟在玩家前方的 World Space 看板 |
| `SimpleRunes.cs` | 第 3 關符文圖形（程式產生 16 個簡單圖形） |
| `NetBridge.cs` | 頭盔獨立執行（Android）時，改用 UDP 跟筆電的 `bridge.py` 溝通 |
| `bridge.py` | 筆電上執行的轉送程式：COM 埠 ⇄ 頭盔，並轉送樹莓派卡片（需 `pip install pyserial`） |

## 3. 如何執行（給助教）

### 3.1 需要的東西

| 項目 | 版本／說明 |
|---|---|
| Unity | **6000.3.24f1**（Unity 6.3 LTS），Windows |
| Arduino IDE | 2.x，需安裝函式庫 `TM1637`（by Avishay Orpaz）、`Keypad`（by Mark Stanley）；`Servo` 內建 |
| 樹莓派 | Raspberry Pi 5 / 4 + Camera Module 3，Raspberry Pi OS (Bookworm) |
| VR 頭盔 | Meta Quest 3S（打包 APK 獨立執行，見 3.5）；也可用 Quest Link。沒有頭盔也能在 Unity Game 視窗用 PS4 手把或鍵盤＋滑鼠玩 |
| Python（筆電） | 3.x，只有頭盔獨立執行時需要：`pip install pyserial` |

### 3.2 Arduino

1. 依 `hardware/wiring/接線圖.pdf` 接線。
2. 用 Arduino IDE 開 `arduino/board1_panel/board1_panel.ino`，上傳到第一塊 Arduino。
3. 開 `arduino/board2_keypad/board2_keypad.ino`，上傳到第二塊 Arduino。
4. 到 Windows「裝置管理員 → 連接埠」記下兩塊板子的 COM 號碼（我們的是 #1 = COM8、#2 = COM12）。
5. **上傳前要先停止 Unity 的 Play 和 `bridge.py`**，否則 COM 埠被佔用會上傳失敗。
6. 第 1 關的 RGB 燈若是共陽極（最長腳接 5V），把 `board2_keypad.ino` 的 `COMMON_ANODE` 改成 `true`。

### 3.3 樹莓派（第四關）

```bash
# 第一次設定
python3 -m venv --system-site-packages .venv   # 要用系統的 picamera2
source .venv/bin/activate
pip install ultralytics opencv-python

# 執行（--ip 填跑 Unity 的筆電 IP）
python3 raspberry-pi/card_reader_ai.py --ip 192.168.x.x
# 用 SSH 連進樹莓派時可以直接：
python3 raspberry-pi/card_reader_ai.py --ip ${SSH_CLIENT%% *}
```

- 第一次執行會自動下載 `yolo11n.pt`（約 5 MB）。
- 動物卡片：列印 `raspberry-pi/cards/動物卡片_AI版_照片+ArUco.pdf` 第 1 頁（彩色）。
- 筆電的 Windows 防火牆要允許 **UDP 5005** 輸入。
- 備用 ArUco 版：`python3 raspberry-pi/card_reader.py --ip <筆電IP>`，卡片翻到背面 ArUco 那面即可，Unity 不用改。

### 3.4 Unity

1. 用 Unity Hub → **Add project from disk** → 選 `EscapeVR` 資料夾，用 6000.3.24f1 開啟（第一次開會花幾分鐘匯入）。
2. 開啟場景 `Assets/VR Beginner/Scenes/Final/EscapeRoom.unity`。
3. 在 Hierarchy 找到掛 `ArduinoLink` 和 `KeypadLink` 的物件，把 **Port Name** 改成你電腦上的 COM 號碼。
4. 有 VR 頭盔：先開 Quest Link，Project Settings → XR Plug-in Management 勾 OpenXR。沒有頭盔可以略過。
5. 按 **Play**。

### 3.5 頭盔獨立執行（Quest APK，正式展示用）

1. File → Build Profiles 切到 **Android**，接上 Quest 後 Build And Run（或用 Meta Quest Developer Hub 安裝 APK）。
2. 筆電和頭盔連**同一個 Wi-Fi**；筆電 Windows 防火牆允許 **UDP 5010** 與 **UDP 5005** 輸入。
3. 筆電執行（COM 號碼依你的電腦修改）：
   ```bash
   pip install pyserial
   python EscapeVR/Assets/MyScripts/bridge.py --arduino COM8 --keypad COM12
   # 廣播不通時直接指定頭盔 IP：
   python EscapeVR/Assets/MyScripts/bridge.py --quest 192.168.x.x
   ```
   開起來會印出筆電 IP；也可以把它填進 `NetBridge.cs` 的 `laptopIp` 再打包。
4. 樹莓派照 3.3 執行，`--ip` 填**筆電**的 IP（bridge.py 會轉給頭盔）。
5. 戴上頭盔開 App，bridge.py 顯示「頭盔已連上」即可開始。
6. **注意**：`bridge.py` 和 Unity 編輯器的 Play 不能同時開，兩者都會占用 COM 埠和 UDP 5005。

### 3.6 遊戲操作流程

1. 開場畫面輸入隊名（虛擬鍵盤）→ 看前情故事。
2. 面板玩家按 **開始按鈕**，TM1637 開始 10:00 倒數，VR 玩家才能移動。
3. 走進發光的魔法陣 → 跳出該關說明手冊（兩欄：看畫面的人／操作面板的人）→ 按 A 鍵開始。
4. 依序完成四關，每過一關伺服指針往前轉。
5. 走到寶箱按 A 開箱 → 拿金鑰匙 → 到黃色鎖按 A 開門 → 逃脫成功，顯示排行榜。
6. 時間到顯示失敗畫面，按開始按鈕重玩。

| 動作 | VR 手把 | PS4 手把 | 鍵盤 |
|---|---|---|---|
| 確認／互動 | A / X | ○ | Enter、F |
| 打開說明書 | B / Y | △ | H |
| 拉窗簾（第 3 關） | A / X | ✕ | V |
| 移動 | 左搖桿；扳機瞬移到魔法陣 | 左搖桿 | 方向鍵 |
| 轉視角 | 右搖桿 | 右搖桿 | 按住滑鼠右鍵拖曳 |

## 4. 關卡說明

| 關 | 名稱 | VR 玩家 | 面板玩家 | 感測器／致動器 |
|---|---|---|---|---|
| 1 | 星盤校準 | 看星盤指針與目標光區，指揮方向 | 轉動實體旋鈕；3 輪：校準 → 迷霧（只看光芒冷熱與三色燈）→ 密碼（依序轉到幾個刻度） | 可變電阻、RGB 三色燈 |
| 2 | 燈籠記憶 | 看燈籠閃爍的顏色順序並說出來 | 按紅綠藍黃四顆按鈕；3 輪：記憶 → 幻影 → 倒轉 | 按鈕、LED |
| 3 | 暗室符文 | 房間夠暗才看得到符文與對照表 | 遮住光敏電阻讓房間變暗；在 4x4 鍵盤輸入符文代碼；3 輪：解讀 3 碼 → 流光 4 碼 → 亂序 5 碼 | 光敏電阻、4x4 鍵盤 |
| 4 | 星獸召喚 | 看石台上要召喚哪隻動物 | 從 8 張動物照片卡找出正確的放到相機下；3 輪：召喚 → 剪影 → 換位 | 樹莓派相機 + YOLO11n |
| 終 | 逃脫 | 開寶箱、拿鑰匙、開門 | — | SG90 指針（每過一關轉 45°，四關轉到 180°） |

## 5. 通訊協定

所有 Arduino 訊息都是 **USB Serial 9600 baud、純文字、一行一個訊息（`\n` 結尾）**。

**Arduino #1（面板，COM8）⇄ Unity**

| 方向 | 訊息 | 意義 |
|---|---|---|
| Arduino → Unity | `K<0–1023>` | 旋鈕讀值（每 100 ms） |
| Arduino → Unity | `L<0–1023>` | 光敏讀值（每 100 ms） |
| Arduino → Unity | `B1`–`B4` | 按下第 1–4 顆按鈕（紅、綠、藍、黃） |
| Unity → Arduino | `S<0–180>` | 伺服角度＝逃脫進度（每過一關 +45°，每秒補送一次） |
| Unity → Arduino | `Tmmss` | TM1637 顯示剩餘時間，例如 `T0930` |

**Arduino #2（鍵盤，COM12）⇄ Unity**

| 方向 | 訊息 | 意義 |
|---|---|---|
| Arduino → Unity | `P<字元>` | 鍵盤按鍵（`0–9 A–D * #`） |
| Arduino → Unity | `G` | 開始按鈕 |
| Unity → Arduino | `C<0–7>` | RGB 三色燈顏色（bit0 紅、bit1 綠、bit2 藍；`C0` 熄滅） |

**樹莓派 → Unity（UDP 5005）**

| 訊息 | 意義 |
|---|---|
| `C<0–7>` | 看到第 n 號動物（0 貓 1 狗 2 馬 3 羊 4 斑馬 5 熊 6 大象 7 長頸鹿） |
| `H` | 每秒心跳 |

> 樹莓派的 `C<n>` 走 UDP 給 `CardLink.cs`，跟 Arduino #2 的三色燈 `C<n>` 是不同通道，不會衝突。

**頭盔獨立執行時：筆電 `bridge.py` ⇄ 頭盔 `NetBridge.cs`（Wi-Fi UDP）**

訊息內容跟上面一樣，只是前面加上 `A|`（Arduino #1）或 `K|`（Arduino #2）標明是哪一塊板子。

| 方向 | Port | 訊息範例 |
|---|---|---|
| 筆電 → 頭盔 | UDP 5011 | `PING`（每秒）、`A\|K512`、`A\|L300`、`A\|B2`、`K\|P5`、`K\|G` |
| 頭盔 → 筆電 | UDP 5010 | `HELLO`（每秒）、`A\|S90`、`A\|T0930`、`K\|C3` |
| 樹莓派 → 筆電 → 頭盔 | UDP 5005 | `C3`、`H`（bridge.py 原樣轉送） |

## 6. 硬體：零件表與接線

| 零件 | 數量 | 接在 |
|---|---|---|
| Arduino Uno | 2 | — |
| 可變電阻（旋鈕） | 1 | #1 A0 |
| 光敏電阻 + 10 kΩ | 1 | #1 A1（5V–LDR–A1–10kΩ–GND） |
| 按鈕 | 4 | #1 D2–D5（INPUT_PULLUP，另一腳接 GND） |
| LED + 電阻 | 4 | #1 D8–D11 |
| SG90 伺服馬達 | 1 | #1 D6 |
| TM1637 四位數七段顯示器 | 1 | #1 CLK A2、DIO A3 |
| 4x4 薄膜鍵盤 | 1 | #2 行 D2–D5、列 D6–D9 |
| 開始按鈕 | 1 | #2 D10（INPUT_PULLUP，另一腳接 GND） |
| RGB LED（4 腳）+ 220 Ω ×3 | 1 | #2 紅 A0、綠 A1、藍 A2（共陰極，最長腳接 GND） |
| Raspberry Pi + Camera Module 3 | 1 | 網路線或同一個 Wi-Fi 連筆電 |
| 動物照片卡 | 8 | 自印 |

完整接線圖：[`hardware/wiring/接線圖.pdf`](hardware/wiring/接線圖.pdf)。3D 列印固定座：[`hardware/3d-print/`](hardware/3d-print/)。

## 7. Branches 說明

| Branch | 用途 |
|---|---|
| `main` | 穩定、可以展示的版本，助教請用這個 branch。 |
| `dev` | 開發中的版本，新功能先在這裡測試，確定能跑再合併回 `main`。 |

## 8. 組員分工

| 組員 | 學號 | 負責內容 |
|---|---|---|
| 林語柔 | 113511088 | 硬體與樹莓派：控制面板製作與接線、兩塊 Arduino 程式、3D 列印固定座、樹莓派相機與 YOLO 卡片辨識、Arduino/樹莓派與 Unity 的通訊 |
| 林玉惠 | 113511209 | VR 與整合：Unity 密室場景、四關謎題與動畫、開場/結局/排行榜/提示系統、VR 手把操作、動物卡片設計、試玩與難度調整、README、簡報與 demo 影片 |

## 9. 使用的第三方素材

Unity Asset Store 免費素材：VR Beginner（Unity Learn 的 Escape Room 範例）、Laterns and candles、AS Magic Aura Construction Kit FREE、Dark Wave Paint、GeniusCrate Games Bedroom Set；音效 freesound community「success fanfare trumpets」。動物照片來源見 `raspberry-pi/cards/`。

## AI 使用說明
本專題使用 Claude 協助撰寫部分程式碼、整理文件與除錯，所有內容皆經組員測試與修改。
