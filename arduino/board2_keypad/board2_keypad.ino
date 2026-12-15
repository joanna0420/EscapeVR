#include <Keypad.h>

const byte ROWS = 4, COLS = 4;
char keys[ROWS][COLS] = {
  {'1','2','3','A'},
  {'4','5','6','B'},
  {'7','8','9','C'},
  {'*','0','#','D'}
};
byte rowPins[ROWS] = {2, 3, 4, 5};
byte colPins[COLS] = {6, 7, 8, 9};
Keypad keypad = Keypad(makeKeymap(keys), rowPins, colPins, ROWS, COLS);

const int startBtn = 10;
bool lastStart = HIGH;

// 三色燈（4 腳 RGB LED）：紅 A0、綠 A1、藍 A2，每隻顏色腳串 220Ω 電阻
const int RGB_R = A0, RGB_G = A1, RGB_B = A2;
const bool COMMON_ANODE = false;   // 最長腳接 GND＝false；最長腳接 5V＝true

void setRGB(int code) {            // bit0 紅 bit1 綠 bit2 藍
  bool r = code & 1, g = code & 2, b = code & 4;
  if (COMMON_ANODE) { r = !r; g = !g; b = !b; }
  digitalWrite(RGB_R, r);
  digitalWrite(RGB_G, g);
  digitalWrite(RGB_B, b);
}

void setup() {
  Serial.begin(9600);
  Serial.setTimeout(20);
  pinMode(startBtn, INPUT_PULLUP);
  pinMode(RGB_R, OUTPUT); pinMode(RGB_G, OUTPUT); pinMode(RGB_B, OUTPUT);
  setRGB(0);
}

void loop() {
  // 收 Unity：C燈色（C0~C7）
  while (Serial.available()) {
    String s = Serial.readStringUntil('\n');
    s.trim();
    if (s.startsWith("C")) setRGB(s.substring(1).toInt());
  }

  char k = keypad.getKey();
  if (k) { Serial.print("P"); Serial.println(k); }

  bool now = digitalRead(startBtn);
  if (lastStart == HIGH && now == LOW) { Serial.println("G"); delay(50); }
  lastStart = now;
}
