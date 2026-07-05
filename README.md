# image-squeeze

Нативная Windows-утилита для сжатия растровых изображений, интегрированная в
контекстное меню Проводника. По правому клику на изображении создаёт рядом
сжатую копию с суффиксом `_compressed`, сохраняя исходный формат.

## Принцип работы

1. В контекстном меню поддерживаемых файлов (`.jpg`, `.jpeg`, `.png`, `.webp`)
   появляется пункт **«Compress image»**.
2. Утилита перебирает варианты кодирования (quality ramp для JPEG,
   lossless/quantization для PNG) и выбирает **минимальный по размеру**,
   удовлетворяющий порогу SSIM ≥ 0.95.
3. Если лучший кандидат даёт выигрыш ≥ 5% — рядом с оригиналом создаётся
   копия `имя_compressed.ext`.
4. Если файл уже оптимален (выигрыш < 5%) — копия не создаётся.
5. Логи пишутся в `%LOCALAPPDATA%\ImageSqueeze\logs\` (без toast/UI).

## Установка

### Из MSI (рекомендуется)

```bash
# Дважды кликните image-squeeze.msi или:
msiexec /i image-squeeze.msi
# Тихая установка:
msiexec /i image-squeeze.msi /qn
```

Установщик:
- кладёт `image-squeeze.exe` в `Program Files\ImageSqueeze\`;
- регистрирует пункт контекстного меню для поддерживаемых расширений;
- добавляет запись в «Программы и компоненты» (полноценный uninstall).

### Сборка из исходников

Требования:
- **.NET SDK 8** (`net8.0`)
- **WiX v4+ CLI** (`dotnet tool install -g wix`)
- Windows 10 1809+ / Windows 11, x64

```powershell
# Полная цепочка: publish + MSI
./build.ps1

# Или по шагам:
dotnet test
dotnet publish src/ImageSqueeze.Cmd -r win-x64 -c Release
wix build installer/ImageSqueeze.wxs -acceptEula wix7 `
    -o installer/build/image-squeeze.msi `
    -d "BuildVersion=0.1.0" `
    -d "PublishDir=src/ImageSqueeze.Cmd/bin/x64/Release/net8.0/win-x64/publish"
```

## Использование

CLI обычно не запускают вручную — он вызывается shell-командой. Но можно и напрямую:

```bash
image-squeeze.exe "C:\path\photo.jpg" "C:\path\another.png"
```

### Переменные окружения

| Переменная                | Назначение                            | По умолчанию |
| ------------------------- | ------------------------------------- | ------------ |
| `IMAGESQUEEZE_LOG`        | Уровень логирования (Debug/Info/Warn) | `Info`       |
| `IMAGESQUEEZE_KEEP_EXIF`  | `1` — сохранять EXIF-метаданные       | `0` (сброс)  |
| `IMAGESQUEEZE_MAX_BATCH`  | Лимит файлов в батче                  | `50`         |

## Стек

- **C# 12 / .NET 8** с публикацией **NativeAOT** (3 МБ бинарь, без .NET Runtime).
- **MagicScaler** — обработка изображений через Windows WIC.
- **WiX Toolset v4** — MSI installer.

## Архитектура

| Проект                   | Назначение                                     |
| ------------------------ | ---------------------------------------------- |
| `ImageSqueeze.Core`      | Логика сжатия, threshold-поиск, SSIM, кодеки   |
| `ImageSqueeze.Cmd`       | AOT-бинарь `image-squeeze.exe`, логирование    |
| `ImageSqueeze.Core.Tests`| xUnit-тесты (13 шт.)                           |
| `installer/`             | WiX-скрипт MSI с регистрацией контекстного меню|

## Особенности реализации

- **Threshold-поиск**: перебор кандидатов с фильтрацией по SSIM. Если ни один
  вариант не достигает качества — файл не трогается.
- **Формат вывода = формат ввода**: PNG → PNG, JPEG → JPEG, без конвертации.
- **Один универсальный режим**: без preset'ов и GUI настроек.
- **Без toast/UI**: только лог-файл (минимальный overhead).
- **Без подписи кода**: используется классическая регистрация shell-extension
  через реестр (`HKCR\SystemFileAssociations`). Пункт появляется в контекстном
  меню Win10 и в развёрнутом списке Win11.

## Документация

- [Техническое задание](docs/TZ.md)
- [Инструкция для AI-агента](AGENTS.md)

## Статус

MVP готово: Core + Cmd + Tests + MSI installer. WebP требует установленного
в системе «WebP Image Extensions» (Microsoft Store).

## Лицензия

Не определена.
