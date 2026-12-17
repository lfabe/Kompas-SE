[CmdletBinding()]
param(
    [switch]$Sign,
    [string]$CertificateThumbprint,
    [string]$TimestampServer
)

$ErrorActionPreference = 'Stop'

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$projectPath = Join-Path $repositoryRoot 'src\KompasStampEditor\KompasStampEditor.csproj'
$outputDirectory = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts\publish'))
$expectedPrefix = $repositoryRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar

if (-not $outputDirectory.StartsWith($expectedPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Каталог публикации находится вне репозитория: $outputDirectory"
}

if (Test-Path -LiteralPath $outputDirectory) {
    Remove-Item -LiteralPath $outputDirectory -Recurse -Force
}

New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null

dotnet publish $projectPath `
    --configuration Release `
    --runtime win-x64 `
    --self-contained false `
    --no-restore `
    -p:PublishProfile=FolderProfile

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish завершился с кодом $LASTEXITCODE"
}

$executablePath = Join-Path $outputDirectory 'KompasStampEditor.exe'
if (-not (Test-Path -LiteralPath $executablePath)) {
    throw "Файл публикации не найден: $executablePath"
}

if ($Sign) {
    if ([string]::IsNullOrWhiteSpace($CertificateThumbprint)) {
        throw 'Для подписи укажите -CertificateThumbprint.'
    }

    if ([string]::IsNullOrWhiteSpace($TimestampServer)) {
        throw 'Для подписи укажите -TimestampServer.'
    }

    $certificatePath = "Cert:\CurrentUser\My\$CertificateThumbprint"
    $certificate = Get-Item -LiteralPath $certificatePath -ErrorAction Stop
    $signature = Set-AuthenticodeSignature `
        -FilePath $executablePath `
        -Certificate $certificate `
        -HashAlgorithm SHA256 `
        -TimestampServer $TimestampServer

    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw "Не удалось подписать EXE: $($signature.StatusMessage)"
    }
}

Copy-Item -LiteralPath (Join-Path $repositoryRoot 'THIRD-PARTY-NOTICES.md') -Destination $outputDirectory
# Include notices shipped by the resolved runtime NuGet dependencies, when present.
$assets = Join-Path (Split-Path -Parent $projectPath) 'obj\project.assets.json'
if (Test-Path -LiteralPath $assets) {
    $data = Get-Content -LiteralPath $assets -Raw | ConvertFrom-Json
    $packageNotices = Join-Path $outputDirectory 'licenses'
    foreach ($library in $data.libraries.PSObject.Properties) {
        if ($library.Value.type -ne 'package') { continue }
        foreach ($folder in $data.packageFolders.PSObject.Properties.Name) {
            $packagePath = Join-Path $folder $library.Value.path
            if (-not (Test-Path -LiteralPath $packagePath)) { continue }
            $noticeFiles = @(Get-ChildItem -LiteralPath $packagePath -File | Where-Object { $_.Name -match '^(LICENSE|NOTICE|THIRD[-_ ]?PARTY)' })
            if ($noticeFiles.Count -gt 0) {
                $destination = Join-Path $packageNotices ($library.Name -replace '/', '_')
                New-Item -ItemType Directory -Force -Path $destination | Out-Null
                foreach ($notice in $noticeFiles) { Copy-Item -LiteralPath $notice.FullName -Destination $destination }
            }
            break
        }
    }
}

Write-Output $executablePath
