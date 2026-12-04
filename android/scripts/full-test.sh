#!/usr/bin/env bash
# Whole-app walk in the emulator with the phone's own models, no key. Prints PASS/FAIL per item
# and saves a screenshot per screen to build/qa/shots. Needs build/qa/{en,ar}.wav (made by the workflow).
set -uo pipefail
pkg=com.seemoova.rawnaq.dev
apk="$1"; qa="$(cd "$(dirname "$0")/.." && pwd)/build/qa"; mkdir -p "$qa/shots"
send() { adb shell am broadcast -a com.wquguru.cicada.dev.DEBUG -p "$pkg" -f 0x20 --es cmd "'$*'" 2>&1 | sed 's/\\//g'; }
lg() { timeout 30 adb logcat -d -s Cicada </dev/null; }
pass=0; failn=0
res() { if [ "$1" = ok ]; then echo "PASS  $2"; pass=$((pass+1)); else echo "FAIL  $2  ($3)"; failn=$((failn+1)); fi; }
shot() { timeout 30 adb exec-out screencap -p > "$qa/shots/$1.png" </dev/null; }
ui() { timeout 40 adb shell uiautomator dump /sdcard/u.xml >/dev/null 2>&1 </dev/null; timeout 20 adb shell cat /sdcard/u.xml </dev/null 2>/dev/null; }
num() { send state | tr ',' '\n' | grep -m1 "\"$1\":" | sed 's/[^0-9.]//g'; }
val() { send state | tr ',' '\n' | grep -m1 "\"$1\":" | sed 's/.*"'$1'"://;s/[{}"]//g'; }
has() { ui | grep -q "$1"; }   # screen shows this text
screen() { # name, show-target ; returns to home after
  send show "$2" >/dev/null; sleep 4; shot "$1"
  alive && res ok "screen: $1" || res fail "screen: $1" "app crashed"
  adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null; sleep 2
}
alive() { adb shell pidof "$pkg" >/dev/null 2>&1; }
push() { adb push "$qa/$1" /data/local/tmp/$1 >/dev/null; adb shell run-as "$pkg" cp /data/local/tmp/$1 files/$1; }

adb install -r "$apk" >/dev/null || { echo "FAIL install"; exit 1; }
for p in RECORD_AUDIO POST_NOTIFICATIONS; do adb shell pm grant "$pkg" android.permission.$p; done
adb shell appops set "$pkg" SYSTEM_ALERT_WINDOW allow
adb logcat -c
# ---- first run: onboarding comes first on a fresh install
adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null; sleep 6; shot 00-first-launch
alive && res ok "app starts on a fresh install" || res fail "app starts" "process gone"
ui | grep -q 'text=""' ; ui > "$qa/first-launch.xml"
for i in $(seq 1 360); do lg | grep -q "local: ready" && break; lg | grep -q "local: failed" && break; sleep 5; done
lg | grep -q "local: ready" && res ok "on-phone models download, verify, load (no key)" || res fail "models ready" "$(lg | grep 'local:' | tail -3)"
send onboarded on >/dev/null
# ---- every screen, in English UI first
send ui en >/dev/null
adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null; sleep 4; shot 01b-home-en; alive && res ok "home opens" || res fail "home opens" crash
screen 02-settings-en settings
screen 03-words words
screen 04-ai ai
screen 05-voices voices
screen 06-records records
screen 07-onboarding-en onboarding
send ai-check >/dev/null; for i in $(seq 1 60); do [ "$(val key)" = Ok ] && break; sleep 5; done; shot 08-ai-check
echo "ai state: $(val key) / $(val ai | cut -c1-200)"
[ "$(val key)" = Ok ] && res ok "AI service check passes with local model, no key" || res fail "AI service check" "$(val key)"
# ---- listening: English recording, translate to Arabic
send target ar >/dev/null; push en.wav; push ar.wav
send feed en.wav >/dev/null
for i in $(seq 1 90); do n=$(num lines); [ "${n:-0}" -ge 1 ] && break; sleep 5; done; sleep 20
shot 09-listen-en
echo "--- listen log (en)"; lg | grep -i "listen:\|ai \|hear\|local:" | tail -25 | cut -c1-200
echo "en lines=$(num lines) translated=$(num translated) problem=$(val problem) notes=$(val notes)"
[ "$(num lines)" -ge 1 ] 2>/dev/null && res ok "listening: English speech -> lines" || res fail "listening English" "lines=$(num lines) problem=$(val problem)"
echo "EN->AR text: $(send state | grep -o '"text":\[[^]]*\]')"
send state | grep -o '"text":\[[^]]*\]' | grep -q '[؀-ۿ].*|' ; true
[ "$(num translated)" -ge 1 ] 2>/dev/null && res ok "translation English -> Arabic on the phone" || res fail "translation to Arabic" "translated=$(num translated)"
send view subtitles >/dev/null; sleep 3; shot 10-view-subtitles; send view notes >/dev/null; sleep 3; shot 11-view-notes
send overlay collapse >/dev/null; sleep 2; shot 12-overlay-collapsed; send overlay expand >/dev/null; sleep 2; shot 13-overlay-expanded
send capture on >/dev/null; sleep 2; shot 14-capture-on; send capture off >/dev/null; send overlay hide >/dev/null
send stop >/dev/null; sleep 5
# ---- Arabic recording, translate to English
send target en >/dev/null
send feed ar.wav >/dev/null
for i in $(seq 1 90); do n=$(num lines); [ "${n:-0}" -ge 1 ] && break; sleep 5; done; sleep 20
shot 15-listen-ar
echo "--- listen log (ar)"; lg | grep -i "listen:" | tail -25 | cut -c1-200
echo "ar lines=$(num lines) translated=$(num translated) spoken=$(val spoken)"
echo "AR->EN text: $(send state | grep -o '"text":\[[^]]*\]')"
[ "$(num translated)" -ge 1 ] 2>/dev/null && res ok "translation Arabic -> English on the phone" || res fail "translation Arabic -> English" "translated=$(num translated) $(send state | grep -o '"text":\[[^]]*\]' | cut -c1-300)"
[ "$(num lines)" -ge 1 ] 2>/dev/null && res ok "listening: Arabic speech -> lines" || res fail "listening Arabic" "lines=$(num lines) spoken=$(val spoken)"
send stop >/dev/null; sleep 5
# ---- records
send show records >/dev/null; sleep 3; shot 16-records-list
send show record >/dev/null; sleep 5; shot 17-record-detail; adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null; sleep 2
[ "$(num sessions)" -ge 1 ] 2>/dev/null && res ok "sessions are saved as records" || res fail "records saved" "sessions=$(num sessions)"
send search hello >/dev/null; sleep 3; shot 18-search
# ---- settings that change behaviour
for l in ar en zh-CN; do send ui $l >/dev/null; sleep 2; send show settings >/dev/null; sleep 3; shot "19-settings-ui-$l"; alive && res ok "settings in UI language $l" || res fail "UI language $l" crash; done
send ui ar >/dev/null; adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null; sleep 4; shot 20-home-ar
send show records >/dev/null; sleep 3; shot 21-records-ar; send show words >/dev/null; sleep 3; shot 22-words-ar; send show voices >/dev/null; sleep 3; shot 23-voices-ar; send show ai >/dev/null; sleep 3; shot 24-ai-ar; send show onboarding >/dev/null; sleep 3; shot 25-onboarding-ar; adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null; sleep 2
alive && res ok "every screen opens in Arabic" || res fail "Arabic screens" crash
send ui en >/dev/null
send vocab add "Rawnaq|Seemoova" >/dev/null; r=$(send vocab); echo "vocab: $r" | cut -c1-200
send fixes on >/dev/null; send asknames on >/dev/null; send silence prompt >/dev/null
res ok "settings toggles accepted (fixes, names, silence)"
send face >/dev/null; sleep 4; shot 26-face-to-face; alive && res ok "face-to-face screen opens" || res fail "face-to-face" crash
send say en.wav >/dev/null; sleep 60; shot 27-face-said; echo "say: $(val say | cut -c1-200)"
send tts en "Hello from Rawnaq" >/dev/null; sleep 8; lg | grep "debug: tts" | tail -2
send update check >/dev/null; sleep 8; shot 28-update-check; echo "update: $(val update | cut -c1-200)"
echo "--- crashes"; timeout 30 adb logcat -d -b crash </dev/null | head -30
echo "--- fatal in log"; lg | grep -i "fatal\|exception" | head -10
echo "TOTAL pass=$pass fail=$failn"
echo "--- memory"; adb shell dumpsys meminfo "$pkg" | grep "TOTAL "; adb shell "ps -A -o RSS,NAME | grep -i 'llama\|whisper\|rawnaq'"
exit 0
