@echo off
chcp 65001 >nul
setlocal enabledelayedexpansion
title Rawnaq Bridge
cd /d "%~dp0"

echo ============================================
echo   روّنق بريدج - تشغيل سريع
echo ============================================
echo   Rawnaq Bridge (English): keep this window open. Copy the URL and the Key printed
echo   below into the app. First run installs what it needs, it may take a few minutes.
echo.

where python >nul 2>nul
if errorlevel 1 (
  echo [خطأ] بايثون غير مثبّت. نزّله من python.org وفعّل "Add python.exe to PATH" أثناء التثبيت.
  echo [ERROR] Python is not installed. Install it from python.org and tick "Add python.exe to PATH".
  pause
  exit /b 1
)

python -c "import sys; sys.exit(0 if (3,10) <= sys.version_info[:2] <= (3,13) else 1)" >nul 2>nul
if errorlevel 1 (
  echo [ERROR] This launcher needs Python 3.10-3.13. Your Python is newer, and the speech package has no ready-made files for it.
  echo [ERROR] Use RawnaqBridge.exe instead: it needs no Python at all.
  echo [خطأ] هذا الملف يحتاج بايثون 3.10 إلى 3.13. استخدم RawnaqBridge.exe فهو لا يحتاج بايثون إطلاقاً.
  pause
  exit /b 1
)

python -c "import faster_whisper" >nul 2>nul
if errorlevel 1 (
  echo أول مرة: جارٍ تثبيت faster-whisper ... قد يأخذ دقائق.
  python -m pip install --upgrade pip >nul
  python -m pip install faster-whisper
  if errorlevel 1 (
    echo [خطأ] فشل التثبيت. تحقق من الإنترنت ثم أعد المحاولة.
    pause
    exit /b 1
  )
)

if not exist "key.txt" (
  python -c "import secrets;open('key.txt','w').write(secrets.token_urlsafe(18))"
)
set /p KEY=<key.txt

echo.
echo افتح المنفذ في جدار ويندوز (مرة واحدة، يحتاج صلاحيات مدير):
netsh advfirewall firewall add rule name="Rawnaq Bridge" dir=in action=allow protocol=TCP localport=8080 >nul 2>nul
if errorlevel 1 echo   (لم نستطع إضافة القاعدة - شغّل هذا الملف كمسؤول مرة واحدة، أو اسمح للتطبيق من نافذة التنبيه.)

echo.
echo عنوان اللابتوب في الشبكة (خذ رقم IPv4):
for /f "tokens=2 delims=:" %%a in ('ipconfig ^| findstr /c:"IPv4"') do echo   %%a
echo.
echo في التطبيق:  خدمتي الخاصة  ^<--  العنوان: http://<رقم-IPv4-أعلاه>:8080/v1
echo المفتاح:      %KEY%
echo.
echo لإيقاف الخادم: أغلق هذه النافذة أو اضغط Ctrl+C
echo ============================================
echo.

python rawnaq_bridge.py --model small --port 8080 --key "%KEY%"
pause
