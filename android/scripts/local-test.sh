#!/usr/bin/env bash
# Runs inside a booted emulator: installs the dev APK, lets the phone's own models download and
# load, then proves a chat answer and a transcription come from them. Prints what it measured.
set -uo pipefail
pkg=com.seemoova.rawnaq.dev
apk="$1"
send() { adb shell am broadcast -a com.wquguru.cicada.dev.DEBUG -p "$pkg" -f 0x20 --es cmd "'$*'" 2>&1; }
fail() { echo "FAIL: $*"; adb logcat -d -s Cicada | tail -80; exit 1; }
adb install -r "$apk" || fail install
adb shell pm grant "$pkg" android.permission.RECORD_AUDIO
adb shell pm grant "$pkg" android.permission.POST_NOTIFICATIONS
adb logcat -c
start=$(date +%s)
adb shell am start -n "$pkg/com.wquguru.cicada.MainActivity" >/dev/null
for i in $(seq 1 360); do
  adb logcat -d -s Cicada | grep -q "local: ready" && break
  adb logcat -d -s Cicada | grep -q "local: failed" && fail "models failed"
  sleep 5
done
adb logcat -d -s Cicada | grep -q "local: ready" || fail "never ready"
echo "READY after $(( $(date +%s) - start )) s (download + load)"
adb logcat -d -s Cicada | grep "local:" | head -20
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
sleep 90
send state | tr ',' '\n' | grep -i '"lines"\|"translated"\|"notes"\|"problem"\|"sessions"'
echo "--- engines in memory"
adb shell dumpsys meminfo "$pkg" | head -25
adb shell "ps -A -o PID,RSS,NAME | grep -i 'llama\|whisper\|rawnaq'"
echo "--- whisper.log"
adb shell run-as "$pkg" sh -c "tail -40 cache/whisper.log; tail -15 cache/llama.log" 2>&1 | cut -c1-200
echo "--- log"
adb logcat -d -s Cicada | grep -i "ai custom\|listen:\|local:\|notes" | tail -40
