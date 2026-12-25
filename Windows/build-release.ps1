$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'KirDesktop\KirDesktop.csproj'
$out = Join-Path $PSScriptRoot 'publish'

Write-Host 'Checking .NET 8 SDK...' -ForegroundColor Cyan
$sdks = dotnet --list-sdks
if ($LASTEXITCODE -ne 0 -or -not ($sdks -match '^8\.')) { throw '.NET 8 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/8.0' }

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Write-Host 'Restoring and publishing Kir Desktop for Windows x64...' -ForegroundColor Cyan
dotnet publish $project -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o $out
if ($LASTEXITCODE -ne 0) { throw 'Publish failed. See the compiler output above.' }
Write-Host "Build complete: $out\KirDesktop.exe" -ForegroundColor Green
