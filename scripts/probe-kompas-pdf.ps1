[CmdletBinding()]
param(
    [string]$DrawingSource = 'D:\345\КД\Чертеж.cdw',
    [string]$SpecificationSource = 'D:\345\КД\ававапв.spw'
)

$ErrorActionPreference = 'Stop'

function Release-ComObject {
    param([object]$Value)

    if ($null -ne $Value -and [Runtime.InteropServices.Marshal]::IsComObject($Value)) {
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($Value)
    }
}

function Test-PdfFile {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path) -or (Get-Item -LiteralPath $Path).Length -lt 5) {
        return $false
    }

    $stream = [IO.File]::OpenRead($Path)
    try {
        $buffer = [byte[]]::new(5)
        [void]$stream.Read($buffer, 0, $buffer.Length)
        return [Text.Encoding]::ASCII.GetString($buffer) -eq '%PDF-'
    }
    finally {
        $stream.Dispose()
    }
}

function Write-ProbeReport {
    param([hashtable]$Result)

    $reportDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\docs\superpowers\probes'))
    New-Item -ItemType Directory -Path $reportDirectory -Force | Out-Null
    $reportPath = Join-Path $reportDirectory '2026-08-28-kompas-v24-pdf-api.md'
    $json = $Result | ConvertTo-Json -Depth 8
    $fence = ([char]96).ToString() * 3
    $report = "# KOMPAS-3D v24 PDF API probe`r`n`r`n${fence}json`r`n$json`r`n$fence`r`n"
    [IO.File]::WriteAllText($reportPath, $report, [Text.UTF8Encoding]::new($false))
    return $reportPath
}

function Add-ProbeBlocker {
    param(
        [System.Collections.IDictionary]$Result,
        [string]$Message
    )

    if ([string]::IsNullOrWhiteSpace([string]$Result.Blocker)) {
        $Result.Blocker = $Message
    }
    else {
        $Result.Blocker = "$($Result.Blocker) Cleanup failure: $Message"
    }
}

function Get-KompasExecutablePath {
    $classId = (Get-Item -LiteralPath 'Registry::HKEY_CLASSES_ROOT\KOMPAS.Application.5\CLSID').GetValue('')
    if ([string]::IsNullOrWhiteSpace([string]$classId)) {
        throw 'KOMPAS.Application.5 has no CLSID registration.'
    }

    $serverCommand = (Get-Item -LiteralPath ("Registry::HKEY_CLASSES_ROOT\CLSID\$classId\LocalServer32")).GetValue('')
    if ([string]::IsNullOrWhiteSpace([string]$serverCommand)) {
        throw "KOMPAS.Application.5 CLSID $classId has no LocalServer32 registration."
    }

    if ($serverCommand -match '^\s*"(?<path>[^"]+\.exe)"') {
        return $Matches.path
    }

    if ($serverCommand -match '^\s*(?<path>[^\s]+\.exe)') {
        return $Matches.path
    }

    throw "Could not determine the KOMPAS executable from LocalServer32: $serverCommand"
}

function Start-OwnedKompasProcess {
    $executablePath = Get-KompasExecutablePath
    $process = Start-Process -FilePath $executablePath -WindowStyle Hidden -PassThru
    $process.Refresh()
    return [ordered]@{
        Id = $process.Id
        StartTimeUtc = $process.StartTime.ToUniversalTime().ToString('O')
        ExecutablePath = $executablePath
    }
}

function Get-ActiveApi5ForOwnedProcess {
    param(
        [int]$ProcessId,
        [int]$TimeoutSeconds = 30
    )

    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        $api5 = [KompasPdfProbe.Rot]::TryGet('KOMPAS.Application.5')
        if ($null -ne $api5) {
            return $api5
        }

        $process = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
        if ($null -eq $process -or $process.HasExited) {
            throw "Probe-owned KOMPAS process $ProcessId exited before registering KOMPAS.Application.5."
        }

        Start-Sleep -Milliseconds 500
    }
    while ([DateTime]::UtcNow -lt $deadline)

    throw "Probe-owned KOMPAS process $ProcessId did not register KOMPAS.Application.5 within $TimeoutSeconds seconds."
}

function Stop-OwnedKompasProcess {
    param([System.Collections.IDictionary]$OwnedProcess)

    $result = [ordered]@{
        Attempted = $false
        ProcessId = $OwnedProcess.Id
        Exited = $false
        Error = $null
    }

    try {
        $process = Get-Process -Id $OwnedProcess.Id -ErrorAction SilentlyContinue
        if ($null -eq $process -or $process.HasExited) {
            $result.Exited = $true
            return $result
        }

        $process.Refresh()
        $actualStartTime = $process.StartTime.ToUniversalTime().ToString('O')
        if ($process.ProcessName -ne 'KOMPAS' -or $actualStartTime -ne $OwnedProcess.StartTimeUtc) {
            throw "PID $($OwnedProcess.Id) no longer identifies the probe-owned KOMPAS process."
        }

        $result.Attempted = $true
        $process.Kill()
        if (-not $process.WaitForExit(15000)) {
            throw "Probe-owned KOMPAS process $($OwnedProcess.Id) did not exit within 15 seconds."
        }

        $result.Exited = $true
    }
    catch {
        $result.Error = $_.Exception.Message
    }

    return $result
}

function Get-ComPropertyNames {
    param([object]$Object)

    return @($Object | Get-Member -Force -MemberType Property | ForEach-Object Name | Sort-Object -Unique)
}

function Get-ComPropertyValue {
    param(
        [object]$Object,
        [string]$Name
    )

    return [KompasPdfProbe.Dispatch]::GetProperty($Object, $Name)
}

function Set-ComPropertyValue {
    param(
        [object]$Object,
        [string]$Name,
        [object]$Value
    )

    [KompasPdfProbe.Dispatch]::SetProperty($Object, $Name, $Value)
}

function Invoke-ComMethod {
    param(
        [object]$Object,
        [string]$Name,
        [object[]]$Arguments = @()
    )

    return [KompasPdfProbe.Dispatch]::InvokeMethod($Object, $Name, $Arguments)
}

function Find-AndSetBooleanParameter {
    param(
        [object]$Parameters,
        [string[]]$Names,
        [System.Collections.Generic.List[object]]$Restorations
    )

    foreach ($name in $Names) {
        try {
            $before = Get-ComPropertyValue $Parameters $name
            Set-ComPropertyValue $Parameters $name $true
            $after = Get-ComPropertyValue $Parameters $name
            $Restorations.Add([pscustomobject]@{ Name = $name; Value = $before })
            return [ordered]@{ Property = $name; Value = $after }
        }
        catch {
            # Continue only with properties actually supplied by this converter.
        }
    }

    return $null
}

function Open-AndConvert {
    param(
        [object]$Documents,
        [object]$Converter,
        [string]$InputPath,
        [string]$OutputPath,
        [int]$Command
    )

    $document = $null
    try {
        $document = $Documents.Open($InputPath, $false, $false)
        $pathBefore = [string]$document.PathName
        $returnValue = $Converter.Convert('', $OutputPath, $Command, $false)
        $pathAfter = [string]$document.PathName
        return [ordered]@{
            InputPath = $InputPath
            OutputPath = $OutputPath
            ConvertReturnValue = $returnValue
            CreatedPdf = Test-PdfFile $OutputPath
            PathNameBefore = $pathBefore
            PathNameAfter = $pathAfter
            ChangedPathName = ($pathBefore -ne $pathAfter)
        }
    }
    finally {
        if ($null -ne $document) {
            try { $document.Close(0) } finally { Release-ComObject $document }
        }
    }
}

function Open-AndSaveAs {
    param(
        [object]$Documents,
        [string]$InputPath,
        [string]$OutputPath
    )

    $document = $null
    try {
        $document = $Documents.Open($InputPath, $false, $false)
        $pathBefore = [string]$document.PathName
        $returnValue = $document.SaveAs($OutputPath)
        $pathAfter = [string]$document.PathName
        return [ordered]@{
            InputPath = $InputPath
            OutputPath = $OutputPath
            SaveAsReturnValue = $returnValue
            CreatedPdf = Test-PdfFile $OutputPath
            PathNameBefore = $pathBefore
            PathNameAfter = $pathAfter
            ChangedPathName = ($pathBefore -ne $pathAfter)
        }
    }
    finally {
        if ($null -ne $document) {
            try { $document.Close(0) } finally { Release-ComObject $document }
        }
    }
}

if ($null -eq ('KompasPdfProbe.Rot' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;

namespace KompasPdfProbe
{
    public static class Dispatch
    {
        private const System.Reflection.BindingFlags CommonFlags =
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.IgnoreCase |
            System.Reflection.BindingFlags.OptionalParamBinding;

        public static object InvokeMethod(object target, string name, object[] arguments)
        {
            return target.GetType().InvokeMember(
                name,
                CommonFlags | System.Reflection.BindingFlags.InvokeMethod,
                null,
                target,
                arguments);
        }

        public static object GetProperty(object target, string name)
        {
            return target.GetType().InvokeMember(
                name,
                CommonFlags | System.Reflection.BindingFlags.GetProperty,
                null,
                target,
                new object[0]);
        }

        public static void SetProperty(object target, string name, object value)
        {
            target.GetType().InvokeMember(
                name,
                CommonFlags | System.Reflection.BindingFlags.SetProperty,
                null,
                target,
                new[] { value });
        }
    }

    public static class Rot
    {
        private const int MonikerUnavailable = unchecked((int)0x800401E3);

        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        private static extern int CLSIDFromProgIDEx(string progId, out Guid classId);

        [DllImport("oleaut32.dll", PreserveSig = false)]
        private static extern void GetActiveObject(
            ref Guid classId,
            IntPtr reserved,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);

        public static object TryGet(string progId)
        {
            Guid classId;
            Marshal.ThrowExceptionForHR(CLSIDFromProgIDEx(progId, out classId));
            try
            {
                object instance;
                GetActiveObject(ref classId, IntPtr.Zero, out instance);
                return instance;
            }
            catch (COMException exception) when (exception.HResult == MonikerUnavailable)
            {
                return null;
            }
        }
    }
}
'@
}

$probeRoot = Join-Path ([IO.Path]::GetTempPath()) ("KompasStampEditor-PdfProbe-" + [guid]::NewGuid().ToString('N'))
$drawingCopy = Join-Path $probeRoot 'drawing.cdw'
$specificationCopy = Join-Path $probeRoot 'specification.spw'
$drawingSaveAsCopy = Join-Path $probeRoot 'drawing-saveas.cdw'
$specificationSaveAsCopy = Join-Path $probeRoot 'specification-saveas.spw'
$api5 = $null
$api7 = $null
$converter = $null
$parameters = $null
$ownsApplication = $false
$previousHideMessage = 0
$hideMessageRead = $false
$ownedProcess = $null
$parameterRestorations = [System.Collections.Generic.List[object]]::new()
$probeResult = [ordered]@{
    ApplicationVersion = $null
    ApplicationVersionError = $null
    PdfFilter = $null
    PdfCommand = $null
    FilterCandidates = @()
    GetFilterErrorCount = 0
    GetFilterErrorSamples = @()
    ConverterParameterProperties = @()
    AllPagesProperty = $null
    AllPagesValue = $null
    SingleFileProperty = $null
    SingleFileValue = $null
    ConvertReturnValue = $null
    ConvertResults = @()
    ConvertChangedPathName = $null
    SaveAsCreatedPdf = $false
    SaveAsChangedPathName = $null
    SaveAsResults = @()
    DialogsObserved = 'unknown'
    OwnedProcess = $null
    Cleanup = $null
    Blocker = $null
}

try {
    New-Item -ItemType Directory -Path $probeRoot -Force | Out-Null
    Copy-Item -LiteralPath $DrawingSource -Destination $drawingCopy
    Copy-Item -LiteralPath $SpecificationSource -Destination $specificationCopy
    Copy-Item -LiteralPath $DrawingSource -Destination $drawingSaveAsCopy
    Copy-Item -LiteralPath $SpecificationSource -Destination $specificationSaveAsCopy

    $api5 = [KompasPdfProbe.Rot]::TryGet('KOMPAS.Application.5')
    if ($null -eq $api5) {
        $ownedProcess = Start-OwnedKompasProcess
        $probeResult.OwnedProcess = $ownedProcess
        $ownsApplication = $true
        $api5 = Get-ActiveApi5ForOwnedProcess $ownedProcess.Id
    }

    $api7 = Invoke-ComMethod $api5 'ksGetApplication7'
    try {
        $probeResult.ApplicationVersion = [string](Get-ComPropertyValue $api7 'Version')
    }
    catch {
        $probeResult.ApplicationVersionError = $_.Exception.Message
    }
    $previousHideMessage = [int](Get-ComPropertyValue $api7 'HideMessage')
    $hideMessageRead = $true
    Set-ComPropertyValue $api7 'HideMessage' 1
    $converter = Get-ComPropertyValue $api7 'Converter'

    $filters = [System.Collections.Generic.List[object]]::new()
    $filterErrors = [System.Collections.Generic.List[object]]::new()
    for ($candidate = 0; $candidate -le 512; $candidate++) {
        try {
            $command = 0
            $filter = $converter.GetFilter($candidate, $true, [ref]$command)
            if (-not [string]::IsNullOrWhiteSpace([string]$filter)) {
                $filters.Add([ordered]@{ Candidate = $candidate; Filter = [string]$filter; Command = [int]$command })
            }
        }
        catch {
            $filterErrors.Add([ordered]@{
                Candidate = $candidate
                Error = $_.Exception.Message
            })
        }
    }

    $probeResult.FilterCandidates = $filters
    $probeResult.GetFilterErrorCount = $filterErrors.Count
    $probeResult.GetFilterErrorSamples = @($filterErrors | Select-Object -First 5)

    $pdfFilter = @($filters | Where-Object { $_.Filter -match '(?i)\*\.pdf' } | Select-Object -First 1)
    if ($filters.Count -eq 0 -and $filterErrors.Count -ne 0) {
        throw "IConverter.GetFilter failed for every candidate 0..512. First error: $($filterErrors[0].Error)"
    }

    if ($pdfFilter.Count -ne 1 -or $pdfFilter[0].Command -eq 0) {
        throw 'KOMPAS v24 did not expose a nonzero PDF converter command through IConverter.GetFilter(0..512, $true, [ref]$command).'
    }

    $probeResult.PdfFilter = $pdfFilter[0]
    $probeResult.PdfCommand = $pdfFilter[0].Command
    $parameters = $converter.ConverterParameters($pdfFilter[0].Command)
    $propertyNames = @(Get-ComPropertyNames $parameters)
    $properties = [System.Collections.Generic.List[object]]::new()
    foreach ($propertyName in $propertyNames) {
        try {
            $properties.Add([ordered]@{ Name = $propertyName; Value = Get-ComPropertyValue $parameters $propertyName })
        }
        catch {
            $properties.Add([ordered]@{ Name = $propertyName; Value = '<unreadable>' })
        }
    }
    $probeResult.ConverterParameterProperties = $properties

    $allPages = Find-AndSetBooleanParameter $parameters @(
        'AllPages', 'AllSheets', 'ExportAllPages', 'ExportAllSheets', 'SaveAllPages', 'SaveAllSheets') $parameterRestorations
    $singleFile = Find-AndSetBooleanParameter $parameters @(
        'SingleFile', 'OneFile', 'MultiPage', 'Multipage', 'CombinePages', 'MergePages', 'SaveToOneFile') $parameterRestorations
    if ($null -eq $allPages -or $null -eq $singleFile) {
        throw 'The PDF converter did not expose both a writable all-pages setting and a writable single-file setting with the expected COM member names. The observed ConverterParameters members are in the generated probe report.'
    }

    $probeResult.AllPagesProperty = $allPages.Property
    $probeResult.AllPagesValue = $allPages.Value
    $probeResult.SingleFileProperty = $singleFile.Property
    $probeResult.SingleFileValue = $singleFile.Value

    $convertResults = @(
        Open-AndConvert $api7.Documents $converter $drawingCopy (Join-Path $probeRoot 'drawing-convert.pdf') $pdfFilter[0].Command
        Open-AndConvert $api7.Documents $converter $specificationCopy (Join-Path $probeRoot 'specification-convert.pdf') $pdfFilter[0].Command)
    $probeResult.ConvertResults = $convertResults
    $probeResult.ConvertReturnValue = @($convertResults | ForEach-Object ConvertReturnValue)
    $probeResult.ConvertChangedPathName = @($convertResults | Where-Object ChangedPathName).Count -gt 0

    $saveAsResults = @(
        Open-AndSaveAs $api7.Documents $drawingSaveAsCopy (Join-Path $probeRoot 'drawing-saveas.pdf')
        Open-AndSaveAs $api7.Documents $specificationSaveAsCopy (Join-Path $probeRoot 'specification-saveas.pdf'))
    $probeResult.SaveAsResults = $saveAsResults
    $probeResult.SaveAsCreatedPdf = @($saveAsResults | Where-Object CreatedPdf).Count -eq 2
    $probeResult.SaveAsChangedPathName = @($saveAsResults | Where-Object ChangedPathName).Count -gt 0
    if (@($saveAsResults | Where-Object { -not $_.CreatedPdf -or $_.ChangedPathName }).Count -ne 0) {
        throw 'IKompasDocument.SaveAs did not create a valid PDF while preserving the copied document PathName for every fallback test.'
    }

    if (@($convertResults | Where-Object { -not $_.CreatedPdf -or $_.ChangedPathName }).Count -ne 0) {
        throw 'IConverter.Convert did not produce a quiet PDF while preserving the opened document PathName for every copied source.'
    }
}
catch {
    Add-ProbeBlocker $probeResult $_.Exception.Message
}
finally {
    for ($index = $parameterRestorations.Count - 1; $index -ge 0; $index--) {
        try { Set-ComPropertyValue $parameters $parameterRestorations[$index].Name $parameterRestorations[$index].Value } catch { }
    }
    try {
        if ($hideMessageRead -and $null -ne $api7) {
            Set-ComPropertyValue $api7 'HideMessage' $previousHideMessage
        }
    }
    finally {
        try {
            if ($ownsApplication -and $null -ne $api5) {
                try {
                    [void](Invoke-ComMethod $api5 'Quit')
                }
                catch {
                    Add-ProbeBlocker $probeResult "Unable to quit the probe-owned KOMPAS instance: $($_.Exception.Message)"
                }
            }
        }
        finally {
            Release-ComObject $parameters
            Release-ComObject $converter
            Release-ComObject $api7
            Release-ComObject $api5
            if ($null -ne $ownedProcess) {
                $cleanup = Stop-OwnedKompasProcess $ownedProcess
                $probeResult.Cleanup = $cleanup
                if (-not $cleanup.Exited) {
                    Add-ProbeBlocker $probeResult "Unable to terminate probe-owned KOMPAS process $($ownedProcess.Id): $($cleanup.Error)"
                }
            }
        }
    }
}

$reportPath = Write-ProbeReport $probeResult
Write-Host "Probe report: $reportPath"
$probeResult | ConvertTo-Json -Depth 8

if (-not [string]::IsNullOrWhiteSpace([string]$probeResult.Blocker)) {
    throw $probeResult.Blocker
}
