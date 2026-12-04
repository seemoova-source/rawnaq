#!/usr/bin/env bash
# Runs inside a booted emulator: installs the dev APK, lets the phone's own models download and
# load, then proves a chat answer and a transcription come from them. Prints what it measured.
set -uo pipefail
pkg=com.seemoova.rawnaq.dev
apk="$1"
send() { adb shell am broadcast -a com.wquguru.cicada.dev.DEBUG -p "$pkg" -f 0x20 --es cmd "'$*'" 2>&1; }
fail() { echo "FAIL: $*"; timeout 30 adb logcat -d -s Cicada </dev/null | tail -80; exit 1; }
adb install -r "$apk" || fail install
adb shell pm grant "$pkg" android.permission.RECORD_AUDIO
adb shell pm grant "$pkg" android.permission.POST_NOTIFICATIONS
adb logcat -c
start=$(date +%s)
adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null
for i in $(seq 1 360); do
  timeout 30 adb logcat -d -s Cicada </dev/null | grep -q "local: ready" && break
  timeout 30 adb logcat -d -s Cicada </dev/null | grep -q "local: failed" && fail "models failed"
  sleep 5
done
timeout 30 adb logcat -d -s Cicada </dev/null | grep -q "local: ready" || fail "never ready"
echo "READY after $(( $(date +%s) - start )) s (download + load)"
timeout 30 adb logcat -d -s Cicada </dev/null | grep "local:" | head -20
send onboarded on >/dev/null
send ai-check >/dev/null
for i in $(seq 1 60); do
  out=$(send state); echo "$out" | grep -q '"ai"' && echo "$out" | grep -q 'checking\|running' || break
  sleep 3
done
sleep 20
send state | tr ',' '\n' | grep -i '"key"\|"ai"\|problem\|steps\|state\|reason' | head -20
adb push android/app/src/main/assets/sample.wav /data/local/tmp/sample.wav >/dev/null 2>&1 || adb push app/src/main/assets/sample.wav /data/local/tmp/sample.wav
adb shell run-as "$pkg" cp /data/local/tmp/sample.wav files/sample.wav
send start playback >/dev/null; sleep 1; send stop >/dev/null
send feed sample.wav >/dev/null
sleep 240
send state | tr ',' '\n' | grep -i '"lines"\|"translated"\|"notes"\|"problem"\|"sessions"'
echo "--- engines in memory"
adb shell dumpsys meminfo "$pkg" | head -25
adb shell "ps -A -o PID,RSS,NAME | grep -i 'llama\|whisper\|rawnaq'"
echo "--- whisper.log"
for f in whisper llama; do echo "[$f]"; timeout 20 adb shell "run-as $pkg cat cache/$f.log" </dev/null 2>&1 | tail -30 | cut -c1-200; done
echo "--- log"
timeout 30 adb logcat -d -s Cicada </dev/null | grep -i "ai custom\|listen:\|local:\|notes" | tail -40
