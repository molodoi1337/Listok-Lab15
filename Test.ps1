$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$env:LISTOK_DATA = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
New-Item -ItemType Directory $env:LISTOK_DATA | Out-Null
$log = Join-Path $env:LISTOK_DATA 'server.log'
$base = 'http://127.0.0.1:5187'
$process = Start-Process ./Server/bin/Release/net10.0/Server.exe -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err"
try {
    for ($i=0; $i -lt 30; $i++) {
        if ($process.HasExited) { Get-Content "$log.err"; throw 'Server exited' }
        if (Select-String -Path $log -Pattern 'Now listening' -Quiet) { break }
        Start-Sleep -Milliseconds 250
    }
    $key = (Get-Content $log | Where-Object { $_ -match '^[A-Z0-9]{4}-[A-Z0-9]{4}-[A-Z0-9]{4}$' } | Select-Object -First 1)
    if (!$key) { throw 'No generated key' }
    function Invoke-ListokTest($code,$id,$status) {
        $body = @{Key=$code;HardwareId=$id} | ConvertTo-Json
        $result = Invoke-WebRequest "$base/activate" -Method Post -ContentType application/json -Body $body -SkipHttpErrorCheck
        if ($result.StatusCode -ne $status) { throw "Expected $status, received $($result.StatusCode)" }
        return $result.Content
    }
    $id='A'*64
    $first=Invoke-ListokTest $key $id 200
    if ((Invoke-ListokTest $key $id 200) -ne $first) { throw 'Reactivation failed' }
    $null=Invoke-ListokTest $key ('B'*64) 409
    $null=Invoke-ListokTest '0000-0000-0000' $id 404
    $null=Invoke-ListokTest 'bad' $id 400
    $data=$first | ConvertFrom-Json
    $rsa=[Security.Cryptography.RSA]::Create()
    $rsa.ImportFromPem((Get-Content "$env:LISTOK_DATA/public.pem" -Raw))
    $bytes=[Convert]::FromBase64String($data.Payload)
    $signature=[Convert]::FromBase64String($data.Signature)
    function Test-ListokSignature { $rsa.VerifyData($bytes,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pss) }
    if (!(Test-ListokSignature)) { throw 'Invalid signature' }
    $bytes[1]=$bytes[1] -bxor 1
    if (Test-ListokSignature) { throw 'Modified license accepted' }
    'OK: activation, reactivation, device conflict, unknown and malformed keys, RSA-PSS, tampering'
} finally {
    if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    Remove-Item Env:LISTOK_DATA
}
