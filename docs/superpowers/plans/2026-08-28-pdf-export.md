# PDF Export for Processed KOMPAS Documents Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Добавить опциональный тихий экспорт успешно обработанных `.cdw`, `.frw` и `.spw` в один многостраничный PDF на исходный документ.

**Architecture:** Пути PDF планируются до запуска обработки и передаются в существующий STA-конвейер вместе с исходными файлами. COM-шлюз сохраняет изменённый документ, затем вызывает отдельный `KompasPdfExporter`, который использует штатный `IConverter` и резервный `SaveAs`, а `PdfFilePublisher` атомарно заменяет конечный PDF только после проверки временного файла.

**Tech Stack:** .NET 8, WPF, C# 12, Windows x64, позднее COM-связывание с КОМПАС-3D v24, xUnit 2.9.2.

**Spec:** `docs/superpowers/specs/2026-08-28-pdf-export-design.md`

## Global Constraints

- Целевая платформа остаётся `net8.0-windows`, `win-x64`, framework-dependent single-file.
- КОМПАС запускается и используется в тихом режиме через существующий `KompasApplicationSession`; дополнительные окна и диалоги запрещены.
- Любые COM-операции выполняются только на существующем выделенном STA-потоке.
- Файлы в `D:\345` используются только как источники для копирования; запись в них запрещена.
- Реальный запуск КОМПАС и интеграционный probe требуют отдельного явного разрешения пользователя.
- PDF создаётся только после успешного `document.Save()`.
- Ошибка PDF не отменяет сохранённый штамп и не прерывает пакет.
- Все страницы или листы должны попасть в один PDF; если это нельзя гарантировать, результат PDF считается ошибочным.
- Существующий PDF заменяется только после успешного создания и проверки временного PDF.
- Внешний PDF-принтер не используется.
- Флажок PDF по умолчанию выключен и не сохраняется в `stamp_config.json`.
- Рабочая папка сейчас не является Git-репозиторием. Не выполнять `git init`; шаги commit выполнять только если пользователь отдельно инициализирует Git.
- Все команды PowerShell и .NET в этой среде запускать через `rtk`.

---

### Task 1: Проверить PDF API установленного КОМПАС-3D v24

**Files:**
- Create: `scripts/probe-kompas-pdf.ps1`
- Create: `docs/superpowers/probes/2026-08-28-kompas-v24-pdf-api.md`
- Reference: `src/KompasStampEditor/Services/KompasApplicationSession.cs`
- Reference: `src/KompasStampEditor/Services/RotActiveObjectResolver.cs`

**Interfaces:**
- Consumes: `KOMPAS.Application.5`, `ksGetApplication7()`, `IApplication.Converter`, `IConverter.GetFilter`, `IConverter.ConverterParameters`, `IConverter.Convert`.
- Produces: подтверждённые для установленной v24 номер PDF-команды, имена и значения двух обязательных свойств параметров, результат `Convert` и поведение резервного `SaveAs`.

- [ ] **Step 1: Получить явное разрешение на запуск КОМПАС**

Не продолжать Task 1, пока пользователь явно не разрешит запуск GUI-приложения. В запросе перечислить тестовые источники `D:\345\КД\Чертеж.cdw` и `D:\345\КД\ававапв.spw` и подтвердить, что работа идёт только с копиями во временной папке.

- [ ] **Step 2: Добавить диагностический сценарий без записи в исходники**

Сценарий должен:

```powershell
[CmdletBinding()]
param(
    [string]$DrawingSource = 'D:\345\КД\Чертеж.cdw',
    [string]$SpecificationSource = 'D:\345\КД\ававапв.spw'
)

$ErrorActionPreference = 'Stop'
$probeRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("KompasStampEditor-PdfProbe-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $probeRoot -Force | Out-Null

$drawingCopy = Join-Path $probeRoot 'drawing.cdw'
$specificationCopy = Join-Path $probeRoot 'specification.spw'
Copy-Item -LiteralPath $DrawingSource -Destination $drawingCopy
Copy-Item -LiteralPath $SpecificationSource -Destination $specificationCopy

# Подключение и восстановление HideMessage повторяют KompasApplicationSession.
# Для каждого кандидата 0..512 вызвать GetFilter(candidate, $true, [ref]$command)
# и записать только непустые фильтры. PDF определяется по подстроке '*.pdf'.
# Затем открыть каждую копию через Documents.Open(path, $false, $false),
# выполнить Convert('', output, command, $false), сравнить PathName до/после,
# перечислить свойства ConverterParameters(command) и закрыть документ через Close(0).
```

Реализация подключения должна повторять владение сеансом из `KompasApplicationSession`: использовать активный API5 при наличии, иначе создать собственный; восстановить `HideMessage`; завершить только собственный экземпляр.

- [ ] **Step 3: Запустить probe на копиях**

Run:

```powershell
rtk proxy pwsh -NoProfile -File D:\repo\Kompas-SE\scripts\probe-kompas-pdf.ps1
```

Expected:

- ни один файл в `D:\345` не изменён;
- найден фильтр, содержащий `*.pdf`, и возвращён ненулевой номер команды;
- `Convert(..., $false)` не показывает диалог;
- созданы непустые PDF для `.cdw` и `.spw`;
- `PathName` открытого документа после `Convert` не изменился;
- в выводе присутствуют свойства параметров, отвечающие за диапазон страниц и объединение в один файл.

- [ ] **Step 4: Проверить резервный SaveAs на второй временной копии**

Для каждой копии открыть новый документ, вызвать `SaveAs(<temporary>.pdf)`, проверить `%PDF-`, сравнить `PathName` до и после, затем закрыть `Close(0)`. Не использовать этот путь для основного экспорта, если `IConverter` успешно прошёл Step 3.

- [ ] **Step 5: Зафиксировать наблюдения**

Сценарий должен сформировать объект `$probeResult` из фактически прочитанных значений и записать его в JSON:

```powershell
$probeResult = [ordered]@{
    ApplicationVersion = $api7.Version
    PdfFilter = $pdfFilter
    PdfCommand = $pdfCommand
    AllPagesProperty = $allPagesProperty
    AllPagesValue = $allPagesValue
    SingleFileProperty = $singleFileProperty
    SingleFileValue = $singleFileValue
    ConvertReturnValue = $convertReturnValue
    ConvertChangedPathName = ($pathBeforeConvert -ne $pathAfterConvert)
    SaveAsCreatedPdf = (Test-Path -LiteralPath $saveAsOutput)
    SaveAsChangedPathName = ($pathBeforeSaveAs -ne $pathAfterSaveAs)
    DialogsObserved = $dialogsObserved
}
$json = $probeResult | ConvertTo-Json -Depth 4
$fence = ([char]96).ToString() * 3
$report = "# KOMPAS-3D v24 PDF API probe`r`n`r`n${fence}json`r`n$json`r`n$fence"
$reportDirectory = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\docs\superpowers\probes'))
New-Item -ItemType Directory -Path $reportDirectory -Force | Out-Null
$reportPath = Join-Path $reportDirectory '2026-08-28-kompas-v24-pdf-api.md'
[System.IO.File]::WriteAllText($reportPath, $report, [System.Text.UTF8Encoding]::new($false))
```

Если обязательные свойства не обнаружены или тихий экспорт невозможен, остановить реализацию и сообщить пользователю конкретное ограничение; не подменять решение виртуальным принтером.

- [ ] **Step 6: Commit if Git becomes available**

```powershell
git add scripts/probe-kompas-pdf.ps1 docs/superpowers/probes/2026-08-28-kompas-v24-pdf-api.md
git commit -m "test: probe KOMPAS v24 PDF export API"
```

В текущей папке этот шаг пропускается без `git init`.

---

### Task 2: Добавить модели планирования и результата PDF

**Files:**
- Create: `src/KompasStampEditor/Models/PdfExportModels.cs`
- Modify: `src/KompasStampEditor/Models/ProcessingResult.cs`
- Create: `tests/KompasStampEditor.Tests/ProcessingResultTests.cs`

**Interfaces:**
- Consumes: `DocumentKind`.
- Produces:
  - `DocumentProcessingItem(string SourcePath, string? PdfOutputPath)`
  - `ProcessingOutcome { Success, PartialSuccess, Failed }`
  - `PdfExportStatus { NotRequested, Succeeded, Failed }`
  - `PdfExportResult(bool Success, string Message)`
  - обновлённый `ProcessingResult` с `StampUpdated` и `PdfCreated`.

- [ ] **Step 1: Написать падающие тесты результата**

```csharp
[Fact]
public void PartialResult_ReportsSavedStampAndFailedPdf()
{
    var result = new ProcessingResult(
        @"D:\a.cdw",
        DocumentKind.Drawing,
        ProcessingOutcome.PartialSuccess,
        "Штамп обновлён; PDF не создан",
        @"E:\PDF\a.pdf",
        PdfExportStatus.Failed,
        "converter failed");

    Assert.True(result.StampUpdated);
    Assert.False(result.PdfCreated);
    Assert.Equal(PdfExportStatus.Failed, result.PdfStatus);
}

[Fact]
public void FailedStamp_DoesNotReportPdfFailure()
{
    var result = ProcessingResult.StampFailure(
        @"D:\a.cdw",
        DocumentKind.Drawing,
        "stamp failed");

    Assert.False(result.StampUpdated);
    Assert.Equal(PdfExportStatus.NotRequested, result.PdfStatus);
    Assert.Null(result.PdfPath);
}
```

- [ ] **Step 2: Запустить тест и подтвердить RED**

Run:

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~ProcessingResultTests --no-restore
```

Expected: FAIL из-за отсутствующих `ProcessingOutcome`, `PdfExportStatus` и фабрики `StampFailure`.

- [ ] **Step 3: Реализовать минимальные модели**

```csharp
public enum ProcessingOutcome { Success, PartialSuccess, Failed }
public enum PdfExportStatus { NotRequested, Succeeded, Failed }

public sealed record DocumentProcessingItem(string SourcePath, string? PdfOutputPath);
public sealed record PdfExportResult(bool Success, string Message)
{
    public static PdfExportResult Succeeded(string message = "PDF создан") => new(true, message);
    public static PdfExportResult Failed(string message) => new(false, message);
}

public sealed record ProcessingResult(
    string FilePath,
    DocumentKind DocumentKind,
    ProcessingOutcome Outcome,
    string Message,
    string? PdfPath = null,
    PdfExportStatus PdfStatus = PdfExportStatus.NotRequested,
    string? PdfMessage = null)
{
    public bool StampUpdated => Outcome is ProcessingOutcome.Success or ProcessingOutcome.PartialSuccess;
    public bool PdfCreated => PdfStatus == PdfExportStatus.Succeeded;
    public bool Success => Outcome == ProcessingOutcome.Success;

    public ProcessingResult(string path, DocumentKind kind, bool success, string message)
        : this(path, kind, success ? ProcessingOutcome.Success : ProcessingOutcome.Failed, message)
    {
    }

    public static ProcessingResult StampFailure(string path, DocumentKind kind, string message) =>
        new(path, kind, ProcessingOutcome.Failed, message);

    public static ProcessingResult SuccessWithoutPdf(string path, DocumentKind kind) =>
        new(path, kind, ProcessingOutcome.Success, "Штамп обновлён");

    public static ProcessingResult SuccessWithPdf(
        string path,
        DocumentKind kind,
        string pdfPath,
        string pdfMessage) =>
        new(path, kind, ProcessingOutcome.Success, "Штамп обновлён; PDF создан", pdfPath,
            PdfExportStatus.Succeeded, pdfMessage);

    public static ProcessingResult PartialPdfFailure(
        string path,
        DocumentKind kind,
        string pdfPath,
        string pdfMessage) =>
        new(path, kind, ProcessingOutcome.PartialSuccess, "Штамп обновлён; PDF не создан", pdfPath,
            PdfExportStatus.Failed, pdfMessage);
}
```

- [ ] **Step 4: Запустить тест и подтвердить GREEN**

Run the command from Step 2. Expected: PASS.

- [ ] **Step 5: Commit if Git becomes available**

```powershell
git add src/KompasStampEditor/Models/PdfExportModels.cs src/KompasStampEditor/Models/ProcessingResult.cs tests/KompasStampEditor.Tests/ProcessingResultTests.cs
git commit -m "feat: add PDF processing result models"
```

---

### Task 3: Спланировать безопасные выходные пути

**Files:**
- Create: `src/KompasStampEditor/Services/PdfExportPathPlanner.cs`
- Create: `tests/KompasStampEditor.Tests/PdfExportPathPlannerTests.cs`

**Interfaces:**
- Consumes: `DocumentProcessingItem`.
- Produces: `IReadOnlyList<DocumentProcessingItem> PdfExportPathPlanner.Plan(string sourceRoot, string outputRoot, IReadOnlyList<string> sourceFiles)`.

- [ ] **Step 1: Написать падающие тесты путей и коллизий**

```csharp
[Fact]
public void Plan_PreservesRelativeDirectories()
{
    var result = PdfExportPathPlanner.Plan(
        @"D:\Source",
        @"E:\PDF",
        [@"D:\Source\Узел\Деталь.cdw"]);

    Assert.Equal(@"E:\PDF\Узел\Деталь.pdf", result.Single().PdfOutputPath);
}

[Fact]
public void Plan_AddsSourceExtensionsOnlyForCollidingNames()
{
    var result = PdfExportPathPlanner.Plan(
        @"D:\Source",
        @"E:\PDF",
        [@"D:\Source\Деталь.cdw", @"D:\Source\Деталь.frw", @"D:\Source\Узел\Ось.cdw"]);

    Assert.Equal(@"E:\PDF\Деталь_cdw.pdf", result[0].PdfOutputPath);
    Assert.Equal(@"E:\PDF\Деталь_frw.pdf", result[1].PdfOutputPath);
    Assert.Equal(@"E:\PDF\Узел\Ось.pdf", result[2].PdfOutputPath);
}

[Fact]
public void Plan_RejectsSourceOutsideRoot()
{
    Assert.Throws<ArgumentException>(() => PdfExportPathPlanner.Plan(
        @"D:\Source",
        @"E:\PDF",
        [@"D:\Other\Деталь.cdw"]));
}
```

- [ ] **Step 2: Запустить тест и подтвердить RED**

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~PdfExportPathPlannerTests --no-restore
```

Expected: FAIL из-за отсутствующего `PdfExportPathPlanner`.

- [ ] **Step 3: Реализовать нормализацию и детерминированные коллизии**

Алгоритм:

```csharp
var sourceRootFull = Path.GetFullPath(sourceRoot);
var outputRootFull = Path.GetFullPath(outputRoot);
var relative = Path.GetRelativePath(sourceRootFull, Path.GetFullPath(sourceFile));
if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
    throw new ArgumentException("Исходный файл находится вне выбранной папки.");

var candidateRelative = Path.ChangeExtension(relative, ".pdf");
```

Сгруппировать кандидаты по `candidateRelative` с `StringComparer.OrdinalIgnoreCase`. Для групп размером больше одного заменить имя на `<stem>_<source-extension-without-dot>.pdf`. После `Path.Combine` повторно проверить принадлежность результата `outputRootFull` с учётом завершающего разделителя.

- [ ] **Step 4: Запустить тесты и добавить Unicode/регистр**

Добавить тест, где `ДЕТАЛЬ.CDW` и `деталь.frw` конфликтуют без учёта регистра. Run Step 2. Expected: PASS.

- [ ] **Step 5: Commit if Git becomes available**

```powershell
git add src/KompasStampEditor/Services/PdfExportPathPlanner.cs tests/KompasStampEditor.Tests/PdfExportPathPlannerTests.cs
git commit -m "feat: plan PDF output paths"
```

---

### Task 4: Реализовать атомарную публикацию PDF

**Files:**
- Create: `src/KompasStampEditor/Services/PdfFilePublisher.cs`
- Create: `tests/KompasStampEditor.Tests/PdfFilePublisherTests.cs`

**Interfaces:**
- Consumes: callback `Func<string, PdfExportResult>` that writes a temporary `.pdf`.
- Produces: `PdfExportResult PdfFilePublisher.Publish(string outputPath, Func<string, PdfExportResult> exportToTemporaryPath)`.

- [ ] **Step 1: Написать падающие тесты атомарной замены**

```csharp
[Fact]
public void Publish_ReplacesExistingPdfOnlyAfterValidTemporaryPdf()
{
    File.WriteAllText(_outputPath, "old");
    var publisher = new PdfFilePublisher();

    var result = publisher.Publish(_outputPath, temporaryPath =>
    {
        File.WriteAllBytes(temporaryPath, "%PDF-1.7\nnew"u8.ToArray());
        return PdfExportResult.Succeeded();
    });

    Assert.True(result.Success);
    Assert.StartsWith("%PDF-", File.ReadAllText(_outputPath));
    Assert.DoesNotContain(Directory.GetFiles(_directory), path => path.Contains(".tmp.pdf"));
}

[Fact]
public void Publish_PreservesExistingPdfWhenExportFails()
{
    File.WriteAllText(_outputPath, "old");
    var publisher = new PdfFilePublisher();

    var result = publisher.Publish(
        _outputPath,
        _ => PdfExportResult.Failed("converter failed"));

    Assert.False(result.Success);
    Assert.Equal("old", File.ReadAllText(_outputPath));
}
```

- [ ] **Step 2: Запустить тест и подтвердить RED**

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~PdfFilePublisherTests --no-restore
```

Expected: FAIL из-за отсутствующего `PdfFilePublisher`.

- [ ] **Step 3: Реализовать временный файл и проверку `%PDF-`**

```csharp
var directory = Path.GetDirectoryName(outputPath)
    ?? throw new ArgumentException("Не определена папка PDF.", nameof(outputPath));
Directory.CreateDirectory(directory);
var stem = Path.GetFileNameWithoutExtension(outputPath);
var temporaryPath = Path.Combine(directory, $".{stem}.{Guid.NewGuid():N}.tmp.pdf");
```

После успешного callback проверить `FileInfo.Exists`, `Length >= 5` и первые пять ASCII-байт `%PDF-`. Затем вызвать `File.Move(temporaryPath, outputPath, overwrite: true)`. Любое исключение преобразовать в `PdfExportResult.Failed` с этапом ошибки. В `finally` выполнить best-effort `File.Delete(temporaryPath)`.

- [ ] **Step 4: Проверить заблокированный результат и неверную сигнатуру**

Добавить два теста: удерживать `_outputPath` через `FileShare.None`; создавать непустой файл без `%PDF-`. В обоих случаях ожидать `Success == false`, сохранённый старый файл и отсутствие временного файла после освобождения блокировки.

Run Step 2. Expected: PASS.

- [ ] **Step 5: Commit if Git becomes available**

```powershell
git add src/KompasStampEditor/Services/PdfFilePublisher.cs tests/KompasStampEditor.Tests/PdfFilePublisherTests.cs
git commit -m "feat: publish PDF files atomically"
```

---

### Task 5: Реализовать штатный и резервный COM-экспорт PDF

**Files:**
- Create: `src/KompasStampEditor/Services/IPdfExporter.cs`
- Create: `src/KompasStampEditor/Services/KompasPdfExporter.cs`
- Modify: `src/KompasStampEditor/Services/ComDispatch.cs`
- Create: `tests/KompasStampEditor.Tests/KompasPdfExporterTests.cs`
- Reference: `docs/superpowers/probes/2026-08-28-kompas-v24-pdf-api.md`

**Interfaces:**
- Consumes: `PdfFilePublisher`, API7 application object, already-open document, `DocumentKind`, final output path.
- Produces: `PdfExportResult IPdfExporter.Export(object application, object document, DocumentKind kind, string outputPath)`.

- [ ] **Step 1: Написать падающий тест основного пути**

```csharp
[Fact]
public void Export_UsesConverterWithoutDialogAndForcesAllPagesIntoOneFile()
{
    var converter = new FakePdfConverter { PdfCommand = 37 };
    var application = new FakePdfApplication(converter);
    var document = new FakePdfDocument();
    var exporter = new KompasPdfExporter(new PdfFilePublisher());

    var result = exporter.Export(application, document, DocumentKind.Specification, _outputPath);

    Assert.True(result.Success);
    Assert.Equal(37, converter.ConvertCommand);
    Assert.False(converter.ShowParameters);
    Assert.True(converter.Parameters.AllPages);
    Assert.True(converter.Parameters.SingleFile);
    Assert.True(File.Exists(_outputPath));
}
```

Фейк `Convert` должен писать минимальный `%PDF-` во временный путь. Имена свойств `AllPages` и `SingleFile` у фейка являются внутренним тестовым контрактом; `KompasPdfExporter` сопоставляет их с точными COM-членами, записанными Task 1.

- [ ] **Step 2: Запустить тест и подтвердить RED**

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~KompasPdfExporterTests --no-restore
```

Expected: FAIL из-за отсутствующих интерфейса и экспортёра.

- [ ] **Step 3: Добавить безопасный late-bound вызов**

Существующий `ComDispatch` уже содержит `GetProperty`, `SetProperty`, `InvokeMethod`, `BindingFlags.IgnoreCase | OptionalParamBinding` и распаковку `TargetInvocationException`. Не создавать второй класс.

Для `GetFilter(..., ref command)` добавить отдельный метод:

```csharp
public static object? InvokeMethodWithByRef(
    object target,
    string name,
    object?[] arguments,
    params int[] byRefIndexes)
```

Он вызывает `Type.InvokeMember` с `ParameterModifier[]`, отмечающим переданные индексы как `true`, чтобы обновлённое значение команды осталось в `arguments`.

- [ ] **Step 4: Реализовать основной backend по подтверждённому профилю v24**

Алгоритм `TryExportWithConverter`:

```csharp
var converter = ComDispatch.GetProperty(application, "Converter")
    ?? throw new InvalidOperationException("КОМПАС не предоставил PDF-конвертер.");
var command = ResolvePdfCommand(converter);
var parameters = ComDispatch.InvokeMethod(converter, "ConverterParameters", command)
    ?? throw new InvalidOperationException("КОМПАС не предоставил параметры PDF.");
ConfigureAllPagesSingleFile(parameters);
var result = Convert.ToInt32(ComDispatch.InvokeMethod(
    converter, "Convert", string.Empty, temporaryPath, command, false));
```

`ResolvePdfCommand` перебирает идентификаторы формата `0..512`, вызывает `GetFilter(candidate, true, ref command)` и принимает только фильтр, содержащий `*.pdf` без учёта регистра. `ConfigureAllPagesSingleFile` использует точные COM-члены и значения, зафиксированные Task 1; оба присваивания обязательны, иначе основной backend возвращает ошибку.

Освободить `parameters` и `converter` через существующий шаблон `Marshal.FinalReleaseComObject` в `finally`.

- [ ] **Step 5: Написать тест резервного SaveAs**

```csharp
[Fact]
public void Export_FallsBackToSaveAsWhenConverterIsUnavailable()
{
    var application = new FakePdfApplication(converter: null);
    var document = new FakePdfDocument { SaveAsWritesPdf = true };
    var exporter = new KompasPdfExporter(new PdfFilePublisher());

    var result = exporter.Export(application, document, DocumentKind.Drawing, _outputPath);

    Assert.True(result.Success);
    Assert.True(document.SaveAsCalled);
    Assert.Equal(document.OriginalPath, document.PathName);
}
```

- [ ] **Step 6: Реализовать резервный путь и строгую гарантию страниц**

Резервный путь вызывается только если Task 1 подтвердил, что обязательные параметры можно установить до `SaveAs` и `PathName` не меняется. Вызвать `document.SaveAs(temporaryPath)`, затем вернуть успех только если временный файл создан. Если probe показал изменение `PathName` или невозможность принудить два параметра, резервный backend возвращает понятную ошибку без вызова `SaveAs`.

- [ ] **Step 7: Добавить тесты отказов и освобождения COM**

Покрыть:

- `Convert` вернул `0`;
- основной backend бросил COM-ошибку, резервный также неуспешен;
- параметры не поддерживают один из обязательных членов;
- callback сообщил успех, но файл отсутствует;
- после ошибки старый PDF сохранён;
- локальные COM-фейки отмечены как освобождённые в правильном порядке.

Run Step 2. Expected: PASS.

- [ ] **Step 8: Commit if Git becomes available**

```powershell
git add src/KompasStampEditor/Services/IPdfExporter.cs src/KompasStampEditor/Services/KompasPdfExporter.cs src/KompasStampEditor/Services/ComDispatch.cs tests/KompasStampEditor.Tests/KompasPdfExporterTests.cs
git commit -m "feat: export KOMPAS documents to PDF"
```

---

### Task 6: Встроить PDF в COM-шлюз после сохранения штампа

**Files:**
- Modify: `src/KompasStampEditor/Services/IKompasGateway.cs`
- Modify: `src/KompasStampEditor/Services/KompasComGateway.cs`
- Modify: `tests/KompasStampEditor.Tests/KompasComGatewayTests.cs`

**Interfaces:**
- Consumes: `IPdfExporter.Export(...)`, `ProcessingResult` factory/status models.
- Produces: `ProcessingResult UpdateStamp(string filePath, IReadOnlyDictionary<string, string> stampValues, string? pdfOutputPath = null)`.

- [ ] **Step 1: Написать падающий тест порядка Save → Export → Close**

```csharp
[Fact]
public void UpdateStamp_SavesBeforePdfExportAndReturnsPdfSuccess()
{
    var calls = new List<string>();
    var document = new FakeKompasDocument(calls) { DocumentType = 1 };
    var pdfExporter = new FakePdfExporter(calls, PdfExportResult.Succeeded());
    using var gateway = CreateGateway(document, pdfExporter);

    var result = gateway.UpdateStamp(
        @"D:\drawing.cdw",
        new Dictionary<string, string> { ["Литера"] = "А" },
        @"E:\PDF\drawing.pdf");

    Assert.Equal(["Save", "PdfExport", "Close"], calls.Where(x => x is "Save" or "PdfExport" or "Close"));
    Assert.Equal(ProcessingOutcome.Success, result.Outcome);
    Assert.Equal(PdfExportStatus.Succeeded, result.PdfStatus);
}
```

- [ ] **Step 2: Запустить тест и подтвердить RED**

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~UpdateStamp_SavesBeforePdfExportAndReturnsPdfSuccess --no-restore
```

Expected: FAIL из-за старой сигнатуры шлюза и отсутствующего `IPdfExporter` в конструкторе.

- [ ] **Step 3: Внедрить PDF exporter и вызвать его после Save**

`KompasComGatewayFactory.Create()` создаёт `new KompasPdfExporter(new PdfFilePublisher())`. В `UpdateStamp` после успешного `dynamicDocument.Save()`:

```csharp
if (pdfOutputPath is null)
    return ProcessingResult.SuccessWithoutPdf(filePath, documentKind);

var pdf = _pdfExporter.Export(application, document, documentKind, pdfOutputPath);
return pdf.Success
    ? ProcessingResult.SuccessWithPdf(filePath, documentKind, pdfOutputPath, pdf.Message)
    : ProcessingResult.PartialPdfFailure(filePath, documentKind, pdfOutputPath, pdf.Message);
```

Сохранить существующий `finally`: документ закрывается и COM-объекты освобождаются при любом результате PDF.

- [ ] **Step 4: Покрыть частичный результат и отсутствие вызова PDF**

Добавить тесты:

- exporter вернул ошибку → `PartialSuccess`, документ сохранён и закрыт;
- запись штампа неуспешна → exporter не вызван;
- файл read-only → exporter не вызван;
- `pdfOutputPath == null` → старое поведение без PDF;
- исключение exporter преобразуется в `PartialSuccess`, следующий документ сможет обрабатываться сервисом.

Run:

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~KompasComGatewayTests --no-restore
```

Expected: PASS.

- [ ] **Step 5: Commit if Git becomes available**

```powershell
git add src/KompasStampEditor/Services/IKompasGateway.cs src/KompasStampEditor/Services/KompasComGateway.cs tests/KompasStampEditor.Tests/KompasComGatewayTests.cs
git commit -m "feat: export PDF after saving stamp"
```

---

### Task 7: Передать PDF-планы через STA batch service

**Files:**
- Modify: `src/KompasStampEditor/Services/DocumentProcessingService.cs`
- Modify: `tests/KompasStampEditor.Tests/DocumentProcessingServiceTests.cs`

**Interfaces:**
- Consumes: `IReadOnlyList<DocumentProcessingItem>`.
- Produces: новый `ProcessAsync(IReadOnlyList<DocumentProcessingItem> items, IReadOnlyDictionary<string, string> stampValues, IProgress<ProcessingProgress>? progress = null, CancellationToken cancellationToken = default)` и временно сохраняемый совместимый overload со списком строк.

- [ ] **Step 1: Написать падающий тест передачи PDF-пути и продолжения**

```csharp
[Fact]
public async Task ProcessAsync_PassesPdfPathAndContinuesAfterPartialResult()
{
    var gateway = new FakeGateway(partialPath: @"D:\a.cdw");
    var service = new DocumentProcessingService(new FakeGatewayFactory(gateway));

    var results = await service.ProcessAsync(
        [
            new(@"D:\a.cdw", @"E:\PDF\a.pdf"),
            new(@"D:\b.spw", @"E:\PDF\b.pdf"),
        ],
        new Dictionary<string, string> { ["Разработал"] = "Иванов" });

    Assert.Equal(2, results.Count);
    Assert.Equal(ProcessingOutcome.PartialSuccess, results[0].Outcome);
    Assert.Equal(@"E:\PDF\b.pdf", gateway.Calls[1].PdfOutputPath);
}
```

- [ ] **Step 2: Запустить тест и подтвердить RED**

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~DocumentProcessingServiceTests --no-restore
```

Expected: FAIL из-за старого списка `string`.

- [ ] **Step 3: Перевести цикл на DocumentProcessingItem**

В `ProcessOnStaThread` заменить `filePath` на `item.SourcePath`, а вызов шлюза на:

```csharp
result = gateway.UpdateStamp(item.SourcePath, stampValues, item.PdfOutputPath);
```

Исключение отдельного вызова преобразовать через `ProcessingResult.StampFailure`. Логика STA, прогресса, отмены и `Dispose` остаётся прежней.

До обновления WPF сохранить совместимый overload, чтобы решение собиралось после Task 7:

```csharp
public Task<IReadOnlyList<ProcessingResult>> ProcessAsync(
    IReadOnlyList<string> files,
    IReadOnlyDictionary<string, string> stampValues,
    IProgress<ProcessingProgress>? progress = null,
    CancellationToken cancellationToken = default) =>
    ProcessAsync(
        files.Select(path => new DocumentProcessingItem(path, null)).ToArray(),
        stampValues,
        progress,
        cancellationToken);
```

- [ ] **Step 4: Обновить существующие тесты и проверить полный сервис**

Во всех прежних сценариях использовать `new DocumentProcessingItem(path, null)`. Проверить, что apartment state остаётся STA, dispose вызывается, progress идёт `1..N`, а пустой список не создаёт gateway.

Run Step 2. Expected: PASS.

- [ ] **Step 5: Commit if Git becomes available**

```powershell
git add src/KompasStampEditor/Services/DocumentProcessingService.cs tests/KompasStampEditor.Tests/DocumentProcessingServiceTests.cs
git commit -m "feat: carry PDF plans through STA processing"
```

---

### Task 8: Добавить флажок, выбор папки и новые итоги в WPF

**Files:**
- Modify: `src/KompasStampEditor/MainWindow.xaml`
- Modify: `src/KompasStampEditor/MainWindow.xaml.cs`
- Create: `src/KompasStampEditor/Services/ProcessingSummary.cs`
- Create: `tests/KompasStampEditor.Tests/ProcessingSummaryTests.cs`

**Interfaces:**
- Consumes: `PdfExportPathPlanner.Plan(...)`, `ProcessingResult.Outcome`, `PdfExportStatus`.
- Produces: `ProcessingSummary.From(IReadOnlyList<ProcessingResult>)` and UI flow approved by the spec.

- [ ] **Step 1: Написать падающий тест итоговых счётчиков**

```csharp
[Fact]
public void From_CountsStampAndPdfOutcomesSeparately()
{
    var results = new[]
    {
        ProcessingResult.SuccessWithPdf(@"D:\a.cdw", DocumentKind.Drawing, @"E:\a.pdf", "ok"),
        ProcessingResult.PartialPdfFailure(@"D:\b.spw", DocumentKind.Specification, @"E:\b.pdf", "pdf failed"),
        ProcessingResult.StampFailure(@"D:\c.frw", DocumentKind.Fragment, "stamp failed"),
    };

    var summary = ProcessingSummary.From(results);

    Assert.Equal(3, summary.Total);
    Assert.Equal(2, summary.StampsUpdated);
    Assert.Equal(1, summary.PdfsCreated);
    Assert.Equal(1, summary.PdfFailures);
    Assert.Equal(1, summary.StampFailures);
}
```

- [ ] **Step 2: Запустить тест и подтвердить RED**

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --filter FullyQualifiedName~ProcessingSummaryTests --no-restore
```

Expected: FAIL из-за отсутствующего `ProcessingSummary`.

- [ ] **Step 3: Реализовать чистый агрегатор**

```csharp
public sealed record ProcessingSummary(
    int Total,
    int StampsUpdated,
    int PdfsCreated,
    int PdfFailures,
    int StampFailures)
{
    public static ProcessingSummary From(IReadOnlyList<ProcessingResult> results) => new(
        results.Count,
        results.Count(x => x.StampUpdated),
        results.Count(x => x.PdfCreated),
        results.Count(x => x.PdfStatus == PdfExportStatus.Failed),
        results.Count(x => x.Outcome == ProcessingOutcome.Failed));
}
```

- [ ] **Step 4: Добавить флажок PDF в XAML**

В `GroupBox` типов документов добавить отдельную строку:

```xml
<CheckBox x:Name="ExportPdfCheckBox"
          Margin="0,8,0,0"
          Content="Экспортировать успешно обработанные документы в PDF" />
```

Оставить окно около `900×780`; при необходимости увеличить только `MinHeight`, чтобы журнал не потерял полезную высоту.

- [ ] **Step 5: Добавить выбор папки перед началом**

После поиска файлов и подтверждения лимита, но до `BeginBatchLog`:

```csharp
IReadOnlyList<DocumentProcessingItem> items;
if (ExportPdfCheckBox.IsChecked == true)
{
    var dialog = new OpenFolderDialog { Title = "Выбор папки для PDF" };
    if (dialog.ShowDialog(this) != true)
        return;

    items = PdfExportPathPlanner.Plan(folder, dialog.FolderName, files);
}
else
{
    items = files.Select(path => new DocumentProcessingItem(path, null)).ToArray();
}
```

Если планирование бросило исключение, показать «Не удалось подготовить пути PDF» и не запускать обработку.

- [ ] **Step 6: Обновить журнал и итоговое сообщение**

`UpdateProgress` выбирает значок по `Outcome`: `✓`, `⚠`, `✗`. Для PDF-успеха показывает относительный путь от выбранного PDF-корня; при частичном результате показывает `PdfMessage`.

После партии:

```text
Обработка завершена.
Штампы обновлены: X/N
PDF созданы: Y/X
Ошибки PDF: Z
Ошибки изменения штампа: W
```

Иконка итогового `MessageBox`: `Information`, если нет ни одного отказа; `Warning`, если есть частичные или полные ошибки.

- [ ] **Step 7: Блокировать элементы во время обработки**

`ExportPdfCheckBox` находится внутри существующего `InputArea`, поэтому автоматически отключается через `InputArea.IsEnabled = !isProcessing`. Не сохранять его значение в `AppSettings` и не добавлять JSON-ключ.

- [ ] **Step 8: Запустить автоматические тесты и build**

```powershell
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --no-restore
rtk dotnet build KompasStampEditor.sln -c Release --no-restore -m:1 -nr:false
```

Expected: все тесты PASS; build — 0 errors, 0 warnings.

- [ ] **Step 9: Commit if Git becomes available**

```powershell
git add src/KompasStampEditor/MainWindow.xaml src/KompasStampEditor/MainWindow.xaml.cs src/KompasStampEditor/Services/ProcessingSummary.cs tests/KompasStampEditor.Tests/ProcessingSummaryTests.cs
git commit -m "feat: add PDF export workflow to WPF"
```

---

### Task 9: Интеграционная проверка, документация и публикация

**Files:**
- Modify: `README.md`
- Verify: `scripts/publish.ps1`
- Verify: `artifacts/publish/KompasStampEditor.exe`

**Interfaces:**
- Consumes: полностью реализованный пользовательский поток.
- Produces: проверенный framework-dependent single-file EXE и пользовательскую инструкцию.

- [ ] **Step 1: Подготовить изолированные тестовые копии**

Создать временную исходную папку вне `D:\345`, скопировать туда:

```text
D:\345\КД\Чертеж.cdw
D:\345\КД\ававапв.spw
```

Если доступного `.frw` нет, интеграционно проверить `.cdw` и `.spw`, а ветку `.frw` оставить покрытой автоматическими тестами. Зафиксировать размеры и время изменения оригиналов до проверки и подтвердить неизменность после неё.

- [ ] **Step 2: Получить разрешение и выполнить ручной smoke test**

Проверить:

- КОМПАС работает в тихом режиме;
- штамп изменён в копиях;
- для каждого успешного файла создан один PDF;
- многостраничный документ содержит все страницы;
- новые значения штампа видны в PDF;
- повторный запуск заменяет существующий PDF;
- заблокированный PDF даёт частичный результат и не мешает следующему файлу;
- отмена выбора PDF-папки не запускает обработку.

- [ ] **Step 3: Обновить README**

Добавить раздел «Экспорт в PDF» с последовательностью:

```markdown
1. Включите «Экспортировать успешно обработанные документы в PDF».
2. Нажмите «Начать обработку» и выберите папку для PDF.
3. Приложение сохранит структуру исходных подкаталогов и заменит существующие PDF только после успешного нового экспорта.
4. Значок ⚠ означает, что штамп сохранён, но PDF создать не удалось.
```

Также указать зависимость от установленного PDF-конвертера КОМПАС-3D v24 и сохранённых настроек оформления.

- [ ] **Step 4: Выполнить финальную автоматическую проверку**

```powershell
rtk dotnet format KompasStampEditor.sln --verify-no-changes --no-restore
rtk dotnet test tests\KompasStampEditor.Tests\KompasStampEditor.Tests.csproj -c Release --no-restore
rtk dotnet build KompasStampEditor.sln -c Release --no-restore -m:1 -nr:false
```

Expected: format exit 0; все тесты PASS; build 0 errors, 0 warnings. Если `dotnet format` не подключается к именованному каналу в песочнице, повторить только эту команду с разрешённым повышением доступа.

- [ ] **Step 5: Опубликовать single-file EXE без подписи**

```powershell
rtk proxy pwsh -NoProfile -File D:\repo\Kompas-SE\scripts\publish.ps1
```

Expected: каталог `artifacts\publish` содержит только `KompasStampEditor.exe`; публикация остаётся `SelfContained=false`, `PublishSingleFile=true`, `PublishTrimmed=false`.

- [ ] **Step 6: Commit if Git becomes available**

```powershell
git add README.md
git commit -m "docs: describe PDF export workflow"
```

В текущей папке шаг пропускается без инициализации Git.
