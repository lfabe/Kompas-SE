# KompasStampEditor 2.1.0

Windows-приложение на .NET 8 WPF для массового изменения полей штампа в документах КОМПАС-3D.

Поддерживаются:

- чертежи `.cdw`;
- фрагменты `.frw`;
- спецификации `.spw`;
- поиск в подкаталогах;
- JSON-шаблоны старого KompasStampEditor;
- сохранение последних значений в `%LOCALAPPDATA%\KompasStampEditor\stamp_config.json`.

Список документов можно обновить кнопкой «↻ Обновить» или клавишей F5. Он также обновляется при возвращении в окно программы и повторном выборе той же папки. Заполненные графы и выбранный шаблон сохраняются; во время обработки состав текущей партии не меняется.

## Требования

- Windows x64;
- КОМПАС-3D с зарегистрированными COM API `KOMPAS.Application.5` и API7;
- .NET 8 Desktop Runtime x64 для запуска готового EXE;
- .NET SDK 8 или новее для сборки.

## Сборка и тесты

```powershell
dotnet restore KompasStampEditor.sln
dotnet build KompasStampEditor.sln --configuration Release --no-restore
dotnet test KompasStampEditor.sln --configuration Release --no-build
```

## Запуск из исходников

```powershell
dotnet run --project src\KompasStampEditor\KompasStampEditor.csproj
```

Приложение подключается к уже запущенному КОМПАС-3D через ROT либо запускает собственный экземпляр. На время пакетной обработки включается тихий режим `HideMessage = 1`, поэтому модальные сообщения КОМПАС не блокируют выполнение. Исходное значение `HideMessage` всегда восстанавливается; уже работавший экземпляр остаётся запущенным, а созданный приложением — закрывается после обработки. Видимость КОМПАС принудительно не включается.

Документы изменяются на месте. Перед первой обработкой рабочих данных рекомендуется проверить результат на копиях файлов.

## Публикация

Framework-dependent single-file публикация без встроенного .NET Runtime:

```powershell
.\scripts\publish.ps1
```

Готовый файл: `artifacts\publish\KompasStampEditor.exe`.

Опциональная подпись сертификатом из хранилища текущего пользователя:

```powershell
.\scripts\publish.ps1 `
    -Sign `
    -CertificateThumbprint 'THUMBPRINT' `
    -TimestampServer 'https://timestamp.example.com'
```

Thumbprint сертификата намеренно не хранится в репозитории.

## Формат шаблона

```json
{
  "Разработал": {
    "value": "Иванов",
    "apply": true
  },
  "Литера": {
    "value": "А",
    "apply": true
  }
}
```

Неизвестные поля шаблона и настроек игнорируются. Если основной файл настроек повреждён, приложение сохраняет его без изменений, использует значения по умолчанию и показывает предупреждение.
