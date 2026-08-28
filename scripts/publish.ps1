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

Write-Output $executablePath
