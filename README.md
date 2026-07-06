# image-squeeze

Минималистичная Windows-утилита для сжатия изображений из контекстного меню
Проводника. Рядом с исходным файлом создаётся копия с суффиксом `_compressed`;
исходный файл и его формат не изменяются.
<img width="521" height="342" alt="image" src="https://github.com/user-attachments/assets/a8af2eb5-c2ec-4fc4-993d-940c0d5b0c05" />

## Возможности

- JPEG: перебор quality 90/85/80/75/70.
- PNG: truecolor и индексированная палитра с/без dithering.
- WebP: повторное кодирование системным WIC-кодеком.
- BMP: повторное кодирование системным WIC-кодеком.
- Статический GIF: палитры 256/128/64 цвета.
- Выбор минимального кандидата с SSIM ≥ 0,95.
- Копия создаётся только при выигрыше не менее 5%.
- Параллельная обработка до четырёх файлов.
- Без GUI, toast-уведомлений и фоновых служб.

Анимированные GIF безопасно пропускаются: текущая оценка SSIM работает с одним
кадром и не может гарантировать качество всей анимации.

## Установка

Запустите `image-squeeze.msi` или установите его из терминала:

```powershell
msiexec /i image-squeeze.msi
```

MSI устанавливает NativeAOT CLI и нативный `IExplorerCommand` в
`Program Files\ImageSqueeze`, регистрирует команду для `.jpg`, `.jpeg`, `.png`,
`.webp`, `.bmp` и `.gif` и поддерживает полноценный major upgrade/uninstall.

Без code-signing сертификата команда находится в классическом меню Windows 10
и в разделе «Показать дополнительные параметры» Windows 11.

## Использование

Обычно приложение запускается Проводником, но CLI можно вызвать напрямую:

```powershell
image-squeeze.exe "C:\Images\photo.jpg" "C:\Images\diagram.png"
```

Результат сохраняется рядом с оригиналом:

```text
photo.jpg
photo_compressed.jpg
photo_compressed (1).jpg
```

Логи находятся в
`%LOCALAPPDATA%\ImageSqueeze\logs\image-squeeze.log` и ротируются в пределах
пяти файлов по 1 МБ.

### Переменные окружения

| Переменная | Назначение | По умолчанию |
| --- | --- | --- |
| `IMAGESQUEEZE_LOG` | `Debug`, `Info`, `Warn` или `Error` | `Info` |
| `IMAGESQUEEZE_KEEP_EXIF` | `1` — сохранять метаданные | `0` |
| `IMAGESQUEEZE_MAX_BATCH` | Максимум файлов за один запуск | `50` |

## Сборка

Требования:

- Windows 10/11 x64;
- .NET SDK 8;
- Visual Studio 2022 Build Tools с компонентами Desktop development with C++;
- WiX Toolset CLI 7.

Полная релизная сборка:

```powershell
./build.ps1
```

Скрипт запускает тесты, публикует NativeAOT-бинарь, собирает C++ shell
extension и создаёт:

```text
installer/build/image-squeeze.msi
```

Только тесты:

```powershell
dotnet test -c Release
```

## Структура

```text
src/
  ImageSqueeze.Core/       алгоритм сжатия, SSIM и файловые операции
  ImageSqueeze.Cmd/        NativeAOT entry point и логирование
  ImageSqueeze.ShellExt/   нативный IExplorerCommand
installer/                 WiX MSI
tests/                     xUnit-тесты Core
docs/TZ.md                 актуальная спецификация
```

## Ограничения

- WebP требует исправного системного WIC WebP-кодека (обычно Microsoft WebP
  Image Extensions).
- Анимированные GIF не обрабатываются.
- Верхний уровень нового меню Windows 11 требует будущей подписанной
  MSIX-упаковки.
