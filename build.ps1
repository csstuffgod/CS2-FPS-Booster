param(
    [ValidateSet('win-x64','win-x64-0.4','win-x64-0.5','win-x64-0.6','win-x64-0.7','win-x64-0.8','win-x64-0.9')]
    [string]$Target = 'win-x64'
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if (-not $IsWindows -and $PSVersionTable.PSVersion.Major -ge 6) { throw 'Windows is required.' }
    dotnet run --project tests/Checks.csproj -c Release
    if ($LASTEXITCODE) { throw 'Core checks failed.' }
    dotnet run --project checks/UI/Smoke.csproj -c Release
    if ($LASTEXITCODE) { throw 'UI checks failed.' }
    $out = Join-Path dist $Target
    dotnet publish src/App/FramePilot.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:EnableCompressionInSingleFile=true -o $out
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    Copy-Item -LiteralPath docs/RUNBOOK.md -Destination $out
    $exe = Join-Path $out 'FramePilot.exe'
    $smoke = Start-Process -FilePath (Resolve-Path -LiteralPath $exe).Path -ArgumentList '--check' -WindowStyle Hidden -Wait -PassThru
    if ($smoke.ExitCode -ne 0) { throw 'Packaged application check failed.' }
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    Set-Content -LiteralPath (Join-Path $out 'SHA256.txt') -Encoding Ascii -Value "$hash  FramePilot.exe"
    Write-Output "PASS $exe ($hash)"
} finally { Pop-Location }
