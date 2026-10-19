$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$dist = Join-Path $project 'dist'
$output = Join-Path $dist 'zenapi.exe'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -ItemType Directory -Path $dist -Force | Out-Null

# Embed everything under resources/ as "zen/<relative path>" so zenapi writes it into the
# ZEN CLI config dir (global AGENTS.md + skills/<name>/SKILL.md).
$resourceRoot = Join-Path $project 'resources'
$resourceArgs = @()
Get-ChildItem -LiteralPath $resourceRoot -Recurse -File | ForEach-Object {
    $relative = $_.FullName.Substring($resourceRoot.Length + 1).Replace('\', '/')
    $resourceArgs += "/resource:$($_.FullName),zen/$relative"
}

$arguments = @(
    '/nologo', '/target:exe', '/optimize+', '/platform:anycpu',
    "/out:$output",
    "/win32icon:$(Join-Path $project 'assets\zen.ico')",
    "/win32manifest:$(Join-Path $project 'app.manifest')",
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Net.Http.dll',
    '/reference:System.Security.dll', '/reference:System.Web.Extensions.dll',
    '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll'
) + $resourceArgs + @((Join-Path $project 'Program.cs'))

& $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
$hash = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
Write-Host "Built: $output"
Write-Host "SHA256: $hash"
