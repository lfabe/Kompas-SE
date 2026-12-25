[CmdletBinding()]
param([string]$WorkDirectory = (Join-Path ([System.IO.Path]::GetTempPath()) ('StampEditorRelease_' + [Guid]::NewGuid().ToString('N'))))
$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$work = [System.IO.Path]::GetFullPath($WorkDirectory)
$solution = Join-Path $root 'KompasStampEditor.sln'
$project = Join-Path $root 'src\KompasStampEditor\KompasStampEditor.csproj'
$tests = Join-Path $root 'tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj'
$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
New-Item -ItemType Directory -Force -Path $work | Out-Null
foreach ($name in @('marker.png','marker.png.hidden','replacement.png','LiveInput','LivePDF','Integration.log')) {
    if (Test-Path -LiteralPath (Join-Path $work $name)) { throw "Refusing to overwrite test data: $name" }
}
Write-Host "Release test directory: $work"
Add-Type -AssemblyName System.Drawing
$marker = Join-Path $work 'marker.png'
$bmp = New-Object System.Drawing.Bitmap(150,40)
$bmp.SetResolution(300,300)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::Blue,3)
try {
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawRectangle($pen,5,5,138,28)
    $g.DrawLine($pen,5,5,143,33)
    $g.DrawLine($pen,5,33,143,5)
    $bmp.Save($marker,[System.Drawing.Imaging.ImageFormat]::Png)
} finally { $pen.Dispose(); $g.Dispose(); $bmp.Dispose() }
$replacement = Join-Path $work 'replacement.png'
$bmp = New-Object System.Drawing.Bitmap(150,40)
$bmp.SetResolution(300,300)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$pen = New-Object System.Drawing.Pen([System.Drawing.Color]::Blue,3)
try {
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawEllipse($pen,5,5,138,28)
    $bmp.Save($replacement,[System.Drawing.Imaging.ImageFormat]::Png)
} finally { $pen.Dispose(); $g.Dispose(); $bmp.Dispose() }

$oldIntegrationDir = $env:STAMPEDITOR_INTEGRATION_DIR
try {
    Remove-Item Env:STAMPEDITOR_INTEGRATION_DIR -ErrorAction SilentlyContinue
    & $dotnet test $solution -c Release --filter 'Category!=KompasLive' --logger 'console;verbosity=normal'
    if ($LASTEXITCODE -ne 0) { throw "Full unit suite failed: $LASTEXITCODE" }
    $env:STAMPEDITOR_INTEGRATION_DIR = $work
    & $dotnet test $tests -c Release --no-build --filter 'Category=KompasLive' --logger 'console;verbosity=normal'
    if ($LASTEXITCODE -ne 0) { throw "Live integration failed: $LASTEXITCODE" }
    $integrationLog = Join-Path $work 'Integration.log'
    if (-not (Test-Path -LiteralPath $integrationLog)) { throw 'Integration log missing (test did not run)' }
    $lines = @(Get-Content -LiteralPath $integrationLog)
    $fullPass = @($lines | Where-Object { $_ -match '^PASS ' }).Count
    $knownLimits = @($lines | Where-Object { $_ -match '^KNOWN_LIMIT ' })
    if ($fullPass + $knownLimits.Count -ne 48 -or @($lines | Where-Object { $_ -match '^FAIL ' }).Count -ne 0 -or -not ($lines -contains 'RESULT cases=48/48; unexpected failures=0')) { throw 'Incomplete live test results' }
    if (@($knownLimits | Where-Object { $_ -notmatch '^KNOWN_LIMIT A0x3[VH]:' }).Count -ne 0) { throw 'Unexpected known limitation' }
    if (@($lines | Where-Object { $_ -match '^REPLACE_PASS A(2x4|4x3)[VH]:' }).Count -ne 4) { throw 'Replacement evidence missing' }
    if (@($lines | Where-Object { $_ -match '^REVISION_REPLACE_PASS A(2x4|4x3)[VH]:' }).Count -ne 4) { throw 'Revision replacement evidence missing' }
    Write-Host "Release live test: $fullPass fully working, $($knownLimits.Count) known limits, 0 unexpected failures."
    & $dotnet restore $project -r win-x64
    if ($LASTEXITCODE -ne 0) { throw "Publish restore failed: $LASTEXITCODE" }
    & (Join-Path $PSScriptRoot 'publish.ps1')
    $exe = Join-Path $root 'artifacts\publish\KompasStampEditor.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw 'Published executable missing' }
    $version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    if ($version -notmatch '^2\.4\.0(?:\+.*)?$') { throw "Unexpected release version: $version" }
    Write-Host "RELEASE_VALIDATED $exe version=$version"
} finally {
    if ($null -eq $oldIntegrationDir) { Remove-Item Env:STAMPEDITOR_INTEGRATION_DIR -ErrorAction SilentlyContinue }
    else { $env:STAMPEDITOR_INTEGRATION_DIR = $oldIntegrationDir }
}
