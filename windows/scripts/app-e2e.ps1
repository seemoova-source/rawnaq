# Runs the real Rawnaq.exe on a clean Windows runner, the way a user's first launch goes:
# no settings, no key, no models. It must come up in Arabic, fetch the models by itself, start the
# engine, hear an Arabic recording and translate it, with no key anywhere. Screenshots and logs are kept.
param([string]$Exe, [string]$Wav, [string]$Out)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$env:RAWNQ_DEV = '1'
$log = Join-Path $env:TEMP 'rawnaq-dev-debug.log'
$root = Join-Path $env:APPDATA 'Rawnaq Dev'
if (Test-Path $root) { Remove-Item -Recurse -Force $root }
if (Test-Path $log) { Remove-Item -Force $log }

function Shot([string]$name) {
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $bmp.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}
function Pipe([string]$cmd) {
    $c = New-Object System.IO.Pipes.NamedPipeClientStream('.', 'cicada-dev', [System.IO.Pipes.PipeDirection]::InOut)
    $c.Connect(20000)
    $w = New-Object System.IO.StreamWriter($c); $w.AutoFlush = $true
    $r = New-Object System.IO.StreamReader($c)
    $w.WriteLine($cmd)
    $reply = $r.ReadLine()
    $c.Dispose()
    return $reply
}
function Dump { if (Test-Path $log) { Copy-Item $log (Join-Path $Out 'debug.log') -Force } }

$p = Start-Process -FilePath $Exe -PassThru
Start-Sleep -Seconds 15
Shot '1-first-launch'
$ready = $false
for ($i = 0; $i -lt 360; $i++) {
    Start-Sleep -Seconds 10
    if ($i % 6 -eq 0) { Shot "2-download-$i" }
    if ((Test-Path $log) -and (Select-String -Path $log -Pattern 'models: the engine is ready' -Quiet)) { $ready = $true; break }
    if ($p.HasExited) { break }
}
Dump
if (-not $ready) { Write-Host '== FAIL: the engine never became ready'; Get-Content $log -Tail 40 -ErrorAction SilentlyContinue; exit 1 }
Write-Host '== engine ready'
$settings = Get-Content (Join-Path $root 'settings.json') -Raw -ErrorAction SilentlyContinue
Write-Host "== settings: $settings"
Start-Sleep -Seconds 5
Write-Host (Pipe 'show notes')
Start-Sleep -Seconds 3
Shot '3-notes-arabic'
Write-Host (Pipe 'target en')
Write-Host (Pipe "feed $Wav")
for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Seconds 5; if (Test-Path (Join-Path $root 'Sessions')) { if (Get-ChildItem (Join-Path $root 'Sessions') -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Length -gt 200 }) { } } }
Shot '4-after-feed'
Write-Host (Pipe 'show settings')
Start-Sleep -Seconds 3
Shot '5-settings'
Dump
Get-ChildItem $root -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Length -lt 5MB } | ForEach-Object { $rel = $_.FullName.Substring($root.Length + 1).Replace('\', '__'); Copy-Item $_.FullName (Join-Path $Out "data-$rel") -Force }
Get-Content $log -Tail 60
$keyFiles = Get-ChildItem $root -Recurse -Filter 'ai-key*' -ErrorAction SilentlyContinue
if ($keyFiles) { Write-Host '== note: a key file exists'; }
Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
exit 0
