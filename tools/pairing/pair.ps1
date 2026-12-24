# Kvarta: signs in to Spotify on this computer and hands the sign-in over to the phone.
# Serves one local page. Nothing is written to disk and nothing is sent anywhere
# except to Spotify and, if you choose Wi-Fi, to your phone.
param([switch]$NoBrowser)

$ErrorActionPreference = 'Stop'
$port = 43117
$phonePort = 43118
$origin = "http://127.0.0.1:$port"
$web = Join-Path $PSScriptRoot 'web'
$files = @{
    '/'           = @('index.html', 'text/html; charset=utf-8')
    '/callback'   = @('index.html', 'text/html; charset=utf-8')
    '/style.css'  = @('style.css', 'text/css; charset=utf-8')
    '/app.js'     = @('app.js', 'text/javascript; charset=utf-8')
    '/qrcode.js'  = @('qrcode.js', 'text/javascript; charset=utf-8')
}
$policy = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
    "connect-src 'self' https://accounts.spotify.com; form-action 'self'; base-uri 'none'; frame-ancestors 'none'"

function Write-Reply($context, [int]$status, [string]$type, [byte[]]$bytes) {
    $response = $context.Response
    $response.StatusCode = $status
    $response.ContentType = $type
    $response.Headers['Content-Security-Policy'] = $policy
    $response.Headers['Referrer-Policy'] = 'no-referrer'
    $response.Headers['Cache-Control'] = 'no-store'
    $response.ContentLength64 = $bytes.Length
    $response.OutputStream.Write($bytes, 0, $bytes.Length)
    $response.Close()
}

function Send-ToPhone([string]$address, [string]$message) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        if (-not $client.ConnectAsync($address, $phonePort).Wait(5000)) { return 'unreachable' }
        $client.ReceiveTimeout = 20000
        $stream = $client.GetStream()
        $bytes = [Text.Encoding]::UTF8.GetBytes($message + "`n")
        $stream.Write($bytes, 0, $bytes.Length)
        $answer = (New-Object IO.StreamReader($stream)).ReadLine()
        if ($answer -eq 'ok' -or $answer -eq 'wrong') { return $answer }
        return 'unreachable'
    }
    catch { return 'unreachable' }
    finally { $client.Close() }
}

function Invoke-Request($context) {
    $request = $context.Request
    $path = $request.Url.AbsolutePath
    $plain = 'text/plain; charset=utf-8'

    # Other web pages must not be able to talk to this helper.
    if ($request.Headers['Host'] -ne "127.0.0.1:$port") {
        Write-Reply $context 403 $plain ([byte[]]@())
        return
    }
    if ($request.HttpMethod -eq 'GET' -and $files.ContainsKey($path)) {
        $file = $files[$path]
        Write-Reply $context 200 $file[1] ([IO.File]::ReadAllBytes((Join-Path $web $file[0])))
        return
    }
    if ($request.HttpMethod -eq 'POST' -and $path -eq '/send' -and $request.Headers['Origin'] -eq $origin) {
        $reader = New-Object IO.StreamReader($request.InputStream, [Text.Encoding]::UTF8)
        $data = $reader.ReadToEnd() | ConvertFrom-Json
        $ip = $null
        if (-not [Net.IPAddress]::TryParse([string]$data.address, [ref]$ip)) { throw 'Bad address' }
        $answer = Send-ToPhone $ip.ToString() ([string]$data.message)
        Write-Reply $context 200 $plain ([Text.Encoding]::UTF8.GetBytes($answer))
        return
    }
    Write-Reply $context 404 $plain ([byte[]]@())
}

$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add("$origin/")
try { $listener.Start() }
catch {
    Write-Host "Порт $port занят. Закройте другое окно Kvarta и попробуйте ещё раз." -ForegroundColor Red
    exit 1
}
Write-Host "Kvarta: страница входа открыта по адресу $origin"
Write-Host 'Не закрывайте это окно, пока телефон не подключится. Для выхода нажмите Ctrl+C.'
if (-not $NoBrowser) { Start-Process $origin }

try {
    while ($true) {
        $pending = $listener.GetContextAsync()
        # Short waits keep Ctrl+C working.
        while (-not $pending.Wait(300)) { }
        $context = $pending.Result
        try { Invoke-Request $context }
        catch {
            Write-Host "Ошибка запроса: $($_.Exception.Message)" -ForegroundColor Yellow
            try { $context.Response.StatusCode = 500; $context.Response.Close() } catch { }
        }
    }
}
finally { $listener.Close() }
