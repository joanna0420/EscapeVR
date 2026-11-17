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

void setup() {
  Serial.begin(9600);
  pinMode(startBtn, INPUT_PULLUP);
}

void loop() {
  char k = keypad.getKey();
  if (k) { Serial.print("P"); Serial.println(k); }

  bool now = digitalRead(startBtn);
  if (lastStart == HIGH && now == LOW) { Serial.println("G"); delay(50); }
  lastStart = now;
}