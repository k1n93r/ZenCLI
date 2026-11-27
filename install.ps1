# ZEN CLI one-line installer:
#   irm https://github.com/k1n93r/ZenCLI/releases/latest/download/install.ps1 | iex
$ErrorActionPreference = 'Stop'
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 -bor 12288
} catch {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
}
$temp = Join-Path $env:TEMP 'zenapi-setup.exe'
Write-Host '  Downloading ZEN CLI...'
Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/k1n93r/ZenCLI/releases/latest/download/zenapi.exe' -OutFile $temp
& $temp install
Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\ZenCLI'
if (($env:Path -split ';') -notcontains $installDir) { $env:Path = "$env:Path;$installDir" }
Write-Host ''
Write-Host '  Done. Type  zenapi  in a project folder to start.'
