// CompressCommand.h — объявление IExplorerCommand для ImageSqueeze.
#pragma once

#include "pch.h"

namespace ImageSqueeze {

// HMODULE этой DLL — устанавливается в DllMain (dllmain.cpp). Используется
// CompressImageCommand::GetCliExePath для вычисления пути к image-squeeze.exe.
extern HMODULE g_hModule;
extern long g_objectCount;
extern long g_serverLocks;

// {6F3D2A8E-4B5C-4D8E-9A2F-1B7E6C5D4A3B}
// CLSID CompressImageCommand — фиксирован и совпадает с WiX-регистрацией.
// clang-format off
struct __declspec(uuid("6F3D2A8E-4B5C-4D8E-9A2F-1B7E6C5D4A3B")) CompressImageCommandClsid;
// clang-format on

// Имя файла CLI-бинаря, который запускается при клике на пункт меню.
// Путь вычисляется относительно директории, где лежит ShellExt.dll
// (Program Files\ImageSqueeze\).
constexpr wchar_t kCliExeName[] = L"image-squeeze.exe";

// Поддерживаемые расширения (с точкой, в нижнем регистре).
constexpr const wchar_t* kSupportedExtensions[] = {
    L".jpg",
    L".jpeg",
    L".png",
    L".webp",
    L".bmp",
    L".gif",
};

// IExplorerCommand: создаёт пункт "Compress image" в контекстном меню.
// Загружается in-proc в explorer.exe; Invoke запускает CLI в новом процессе.
class __declspec(uuid("6F3D2A8E-4B5C-4D8E-9A2F-1B7E6C5D4A3B"))
    CompressImageCommand final : public IExplorerCommand {
 public:
  CompressImageCommand();
  ~CompressImageCommand();

  // IUnknown
  IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override;
  IFACEMETHODIMP_(ULONG) AddRef() override;
  IFACEMETHODIMP_(ULONG) Release() override;

  // IExplorerCommand
  IFACEMETHODIMP GetTitle(IShellItemArray* psiItemArray, LPWSTR* ppszName) override;
  IFACEMETHODIMP GetIcon(IShellItemArray* psiItemArray, LPWSTR* ppszIcon) override;
  IFACEMETHODIMP GetToolTip(IShellItemArray* psiItemArray, LPWSTR* ppszInfTip) override;
  IFACEMETHODIMP GetCanonicalName(GUID* pguidCommandName) override;
  IFACEMETHODIMP GetState(IShellItemArray* psiItemArray, BOOL fOkToBeSlow,
                          EXPCMDSTATE* pCmdState) override;
  IFACEMETHODIMP Invoke(IShellItemArray* psiItemArray, IBindCtx* pbc) override;
  IFACEMETHODIMP GetFlags(EXPCMDFLAGS* pFlags) override;
  IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** ppEnum) override;

 private:
  long m_refCount = 1;
  // Возвращает путь к image-squeeze.exe рядом с этой DLL.
  // Пример: C:\Program Files\ImageSqueeze\image-squeeze.exe
  static std::wstring GetCliExePath();

  // Проверяет, поддерживается ли расширение (без точки, lowercase).
  static bool IsExtensionSupported(const std::wstring& ext);
};

}  // namespace ImageSqueeze
