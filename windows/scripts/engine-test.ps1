# Starts the two engines the app starts, with the files ModelSetup assembled, and asks them something.
# Run by .github/workflows/models.yml after the assemble step, on a real Windows runner.
$ErrorActionPreference = 'Stop'
$root = if ($env:RAWNQ_HOME) { $env:RAWNQ_HOME } else { 'D:\rawnaq-models-test' }
$failed = $false

function Wait-Ready([string]$url, [int]$tries, [switch]$AnyAnswer) {
    for ($i = 0; $i -lt $tries; $i++) {
        Start-Sleep -Seconds 3
        try { $r = Invoke-WebRequest -Uri $url -TimeoutSec 5 -UseBasicParsing; if ($r.StatusCode -eq 200) { return $true } }
        catch {
            $code = 0
            if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
            # 503 on /v1/models means the port is up and the model is still loading: keep waiting.
            if ($AnyAnswer -and $code -ne 0) { return $true }
        }
    }
    return $false
}

function Ask-Llama([string]$body, [int]$tries) {
    for ($i = 0; $i -lt $tries; $i++) {
        try {
            return Invoke-RestMethod -Uri 'http://127.0.0.1:8080/v1/chat/completions' -Method Post -ContentType 'application/json; charset=utf-8' `
                -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 600
        } catch {
            $code = 0
            if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
            if ($code -ne 503) { throw }
            Write-Host "== still loading (503), waiting"
            Start-Sleep -Seconds 5
        }
    }
    throw 'llama-server kept answering 503'
}

# ---- llama.cpp answers a prompt -------------------------------------------------------------
$llama = Join-Path $root 'runtimes\llama\llama-server.exe'
$text = Join-Path $root 'models\Qwen2.5-7B-Instruct-Q4_K_M.gguf'
Write-Host "== llama-server $llama"
$log = Join-Path $root 'llama.log'
$proc = Start-Process -FilePath $llama -PassThru -RedirectStandardOutput $log -RedirectStandardError (Join-Path $root 'llama.err') `
    -ArgumentList @('-m', $text, '--host', '127.0.0.1', '--port', '8080', '-c', '4096', '-t', '4', '--alias', 'rawnaq-local')
try {
    if (-not (Wait-Ready 'http://127.0.0.1:8080/v1/models' 120)) { throw 'llama-server never loaded the model on 8080' }
    $body = @{ model = 'rawnaq-local'; messages = @(@{ role = 'user'; content = 'اكتب جملة واحدة قصيرة بالعربية عن القهوة.' }); max_tokens = 60 } | ConvertTo-Json -Depth 6
    $reply = Ask-Llama $body 60
    $answer = $reply.choices[0].message.content
    Write-Host "== answer: $answer"
    if ([string]::IsNullOrWhiteSpace($answer)) { throw 'llama-server answered nothing' }
} catch {
    Write-Host "== llama failed: $($_.Exception.Message)"
    Get-Content (Join-Path $root 'llama.err') -Tail 20 -ErrorAction SilentlyContinue
    $failed = $true
} finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
}

# ---- whisper.cpp hears a recording ----------------------------------------------------------
$whisper = Join-Path $root 'runtimes\whisper\whisper-server.exe'
$hear = Join-Path $root 'models\ggml-large-v3-turbo.bin'
$clip = Join-Path $PWD 'windows\src\Cicada\Assets\sample.wav'
Write-Host "== whisper-server $whisper"
$wproc = Start-Process -FilePath $whisper -PassThru -RedirectStandardOutput (Join-Path $root 'whisper.log') -RedirectStandardError (Join-Path $root 'whisper.err') `
    -ArgumentList @('-m', $hear, '--host', '127.0.0.1', '--port', '8081', '-t', '4')
try {
    if (-not (Wait-Ready 'http://127.0.0.1:8081/' 60 -AnyAnswer)) { throw 'whisper-server never answered on 8081' }
    $out = & curl.exe -s -F "file=@$clip" -F 'response_format=json' -F 'temperature=0' 'http://127.0.0.1:8081/inference'
    Write-Host "== heard: $out"
    if ([string]::IsNullOrWhiteSpace($out) -or $out -notmatch '"text"') { throw 'whisper-server answered nothing' }
} catch {
    Write-Host "== whisper failed: $($_.Exception.Message)"
    Get-Content (Join-Path $root 'whisper.err') -Tail 20 -ErrorAction SilentlyContinue
    $failed = $true
} finally {
    if ($wproc -and -not $wproc.HasExited) { Stop-Process -Id $wproc.Id -Force }
}

if ($failed) { exit 1 }
Write-Host '== both engines answered'
