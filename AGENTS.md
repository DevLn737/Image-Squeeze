# AGENTS.md

Инструкции для AI-агентов, работающих с `image-squeeze`.

## Назначение

Windows x64 утилита без GUI для сжатия изображений из контекстного меню
Проводника. Результат создаётся рядом с оригиналом с суффиксом `_compressed`.

Актуальная спецификация: [`docs/TZ.md`](docs/TZ.md).

## Стек

- C# 12, .NET 8, NativeAOT;
- PhotoSauce MagicScaler и Windows WIC;
- C++17 `IExplorerCommand`;
- WiX Toolset MSI;
- xUnit.

## Обязательные ограничения

1. Не добавлять GUI, toast, WinForms, WPF, WinUI или фоновые службы.
2. Сохранять один универсальный режим без preset-ов.
3. Не конвертировать контейнеры: формат выхода равен формату входа.
4. Принимать только кандидаты с SSIM ≥ 0,95.
5. Не создавать копию при выигрыше менее 5%.
6. Не изменять исходный файл.
7. Писать ошибки и прогресс только в лог.
8. Не добавлять MSIX или code signing без отдельного решения заказчика.

## Поддерживаемые форматы

- JPEG;
- PNG;
- WebP при наличии рабочего системного WIC-кодека;
- BMP;
- статический GIF.

Анимированный GIF должен безопасно пропускаться.

## Структура

```text
src/ImageSqueeze.Core/       Core API, SSIM, кодирование и файловые операции
src/ImageSqueeze.Cmd/        NativeAOT entry point и логирование
src/ImageSqueeze.ShellExt/   C++ IExplorerCommand
installer/                   WiX MSI
tests/ImageSqueeze.Core.Tests/
docs/TZ.md
```

## Команды

```powershell
dotnet test -c Release
dotnet publish src/ImageSqueeze.Cmd -r win-x64 -c Release
./build.ps1
```

`build.ps1` обязан запускать тесты и собирать NativeAOT, ShellExt и MSI.

## Код

- Следовать `.editorconfig`.
- Nullable и warnings-as-errors должны оставаться включёнными.
- Публичные C# API документировать XML-комментариями.
- Не использовать `async void`.
- C++ собирать с `/W4 /WX`, статическим runtime (`/MT`) и без self-registration.
- Файловые операции не должны перезаписывать пользовательские файлы.
- Новые ветви поведения сопровождать регрессионными тестами.

## Git

- Ветка по умолчанию: `main`.
- Conventional Commits: `feat:`, `fix:`, `docs:`, `refactor:`, `chore:`,
  `test:`.
- Не коммитить `bin/`, `obj/`, MSI, PDB, сертификаты, логи и test results.

## Логирование

- `%LOCALAPPDATA%\ImageSqueeze\logs\image-squeeze.log`;
- пять файлов по 1 МБ;
- `Info` по умолчанию, `Debug` через `IMAGESQUEEZE_LOG=Debug`.
