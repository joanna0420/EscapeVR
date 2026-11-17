#include <Servo.h>
#include <TM1637Display.h>

const int btn[4] = {2, 3, 4, 5};
const int led[4] = {8, 9, 10, 11};
bool last[4];
Servo progress;
TM1637Display display(A2, A3);   // CLK, DIO
unsigned long lastSend = 0;

void setup() {
  Serial.begin(9600);
  for (int i = 0; i < 4; i++) {
    pinMode(btn[i], INPUT_PULLUP);
    pinMode(led[i], OUTPUT);
    last[i] = HIGH;
  }
  progress.attach(6);
  progress.write(0);
  display.setBrightness(7);
  display.showNumberDecEx(1000, 0b01000000, true);  // 10:00
}

void loop() {
  // 收 Unity：S角度、T時間
  while (Serial.available()) {
    String s = Serial.readStringUntil('\n');
    s.trim();
    if (s.startsWith("S")) progress.write(constrain(s.substring(1).toInt(), 0, 180));
    else if (s.startsWith("T")) display.showNumberDecEx(s.substring(1).toInt(), 0b01000000, true);
  }

  // 按鈕
  for (int i = 0; i < 4; i++) {
    bool now = digitalRead(btn[i]);
    digitalWrite(led[i], now == LOW);
    if (last[i] == HIGH && now == LOW) { Serial.print("B"); Serial.println(i + 1); }
    last[i] = now;
  }

  // 旋鈕 + 光敏
  if (millis() - lastSend > 100) {
    lastSend = millis();
    Serial.print("K"); Serial.println(analogRead(A0));
    Serial.print("L"); Serial.println(analogRead(A1));
  }
  delay(10);
}