// CompressCommand.cpp — реализация IExplorerCommand для ImageSqueeze.
//
// Появляется в контекстном меню Win11 (top-level нового меню) для
// JPEG/PNG/WebP/BMP/GIF. По клику запускает image-squeeze.exe с путями
// выделенных файлов.
#include "pch.h"

#include "CompressCommand.h"

namespace ImageSqueeze {

// HMODULE этой DLL — устанавливается в DllMain. Используется для вычисления
// пути к image-squeeze.exe (лежит рядом со ShellExt.dll).
HMODULE g_hModule = nullptr;
long g_objectCount = 0;
long g_serverLocks = 0;

namespace {

// {7B5A8D9E-3F4A-4C2E-9D1B-8E5F6A7B3C2D}
// Canonical name — стабильный GUID команды.
constexpr GUID kCanonicalCommandGuid = {
    0x7b5a8d9e, 0x3f4a, 0x4c2e, {0x9d, 0x1b, 0x8e, 0x5f, 0x6a, 0x7b, 0x3c, 0x2d}};

// Копирует строку в LPWSTR через CoTaskMemAlloc (так требует shell).
HRESULT AllocStringToOut(const std::wstring& str, LPWSTR* out) {
  RETURN_HR_IF(E_INVALIDARG, !out);
  *out = nullptr;
  const size_t cb = (str.size() + 1) * sizeof(wchar_t);
  wil::unique_cotaskmem_string buffer(
      static_cast<wchar_t*>(CoTaskMemAlloc(cb)));
  RETURN_IF_NULL_ALLOC(buffer);
  memcpy(buffer.get(), str.c_str(), cb);
  *out = buffer.release();
  return S_OK;
}

// Извлекает пути файлов из IShellItemArray в виде массива строк.
HRESULT ExtractFilePaths(IShellItemArray* items, std::vector<std::wstring>* outPaths) {
  RETURN_HR_IF(E_INVALIDARG, !items || !outPaths);

  DWORD count = 0;
  RETURN_IF_FAILED(items->GetCount(&count));

  for (DWORD i = 0; i < count; ++i) {
    wil::com_ptr<IShellItem> item;
    RETURN_IF_FAILED(items->GetItemAt(i, &item));

    wil::unique_cotaskmem_string path;
    RETURN_IF_FAILED(
        item->GetDisplayName(SIGDN_FILESYSPATH, path.put()));
    if (path) {
      outPaths->push_back(path.get());
    }
  }
  return S_OK;
}

// Строит command line для CreateProcessW:
//   "C:\...\image-squeeze.exe" "path1" "path2" ...
// Каждый путь оборачивается в кавычки для защиты от пробелов.
std::wstring BuildCommandLine(const std::wstring& exePath,
                              const std::vector<std::wstring>& filePaths) {
  std::wstring cmd = L"\"" + exePath + L"\"";
  for (const auto& p : filePaths) {
    cmd += L" \"";
    cmd += p;
    cmd += L"\"";
  }
  return cmd;
}

}  // namespace

CompressImageCommand::CompressImageCommand() {
  InterlockedIncrement(&g_objectCount);
}

CompressImageCommand::~CompressImageCommand() {
  InterlockedDecrement(&g_objectCount);
}

// IUnknown ---------------------------------------------------------------

IFACEMETHODIMP CompressImageCommand::QueryInterface(REFIID riid, void** ppv) {
  RETURN_HR_IF(E_POINTER, !ppv);
  *ppv = nullptr;

  if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IExplorerCommand)) {
    *ppv = static_cast<IExplorerCommand*>(this);
    AddRef();
    return S_OK;
  }
  return E_NOINTERFACE;
}

IFACEMETHODIMP_(ULONG) CompressImageCommand::AddRef() {
  return InterlockedIncrement(&m_refCount);
}

IFACEMETHODIMP_(ULONG) CompressImageCommand::Release() {
  const long count = InterlockedDecrement(&m_refCount);
  if (count == 0) {
    delete this;
  }
  return static_cast<ULONG>(count);
}

// IExplorerCommand -------------------------------------------------------

IFACEMETHODIMP CompressImageCommand::GetTitle(IShellItemArray* /*psiItemArray*/,
                                              LPWSTR* ppszName) {
  return AllocStringToOut(L"Compress image", ppszName);
}

IFACEMETHODIMP CompressImageCommand::GetIcon(IShellItemArray* /*psiItemArray*/,
                                             LPWSTR* ppszIcon) {
  // Иконка из главного exe — индекс 0.
  const std::wstring icon = GetCliExePath() + L",0";
  return AllocStringToOut(icon, ppszIcon);
}

IFACEMETHODIMP CompressImageCommand::GetToolTip(IShellItemArray* /*psiItemArray*/,
                                                LPWSTR* ppszInfTip) {
  return AllocStringToOut(
      L"Create a compressed copy next to the original", ppszInfTip);
}

IFACEMETHODIMP CompressImageCommand::GetCanonicalName(GUID* pguidCommandName) {
  RETURN_HR_IF(E_POINTER, !pguidCommandName);
  *pguidCommandName = kCanonicalCommandGuid;
  return S_OK;
}

IFACEMETHODIMP CompressImageCommand::GetState(IShellItemArray* psiItemArray,
                                              BOOL /*fOkToBeSlow*/,
                                              EXPCMDSTATE* pCmdState) {
  RETURN_HR_IF(E_POINTER, !pCmdState);
  *pCmdState = ECS_HIDDEN;

  if (!psiItemArray) {
    return S_OK;
  }

  // Проверяем, что ВСЕ выделенные элементы — поддерживаемые изображения.
  // Если хотя бы один не подходит — скрываем пункт.
  std::vector<std::wstring> paths;
  HRESULT hr = ExtractFilePaths(psiItemArray, &paths);
  if (FAILED(hr) || paths.empty()) {
    return S_OK;
  }

  for (const auto& path : paths) {
    // Извлекаем расширение (с точкой), приводим к lowercase.
    std::wstring ext = PathFindExtensionW(path.c_str());
    if (ext.empty()) {
      return S_OK;  // без расширения — прячем
    }
    std::transform(ext.begin(), ext.end(), ext.begin(), towlower);
    if (!IsExtensionSupported(ext)) {
      return S_OK;  // неподдерживаемое расширение — прячем
    }
  }

  *pCmdState = ECS_ENABLED;
  return S_OK;
}

IFACEMETHODIMP CompressImageCommand::Invoke(IShellItemArray* psiItemArray,
                                            IBindCtx* /*pbc*/) {
  RETURN_HR_IF(E_INVALIDARG, !psiItemArray);

  std::vector<std::wstring> paths;
  RETURN_IF_FAILED(ExtractFilePaths(psiItemArray, &paths));
  if (paths.empty()) {
    return E_INVALIDARG;
  }

  const std::wstring exePath = GetCliExePath();
  if (exePath.empty() || !PathFileExistsW(exePath.c_str())) {
    return HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND);
  }

  const std::wstring cmdLine = BuildCommandLine(exePath, paths);
  if (cmdLine.size() >= MAX_CMDLINE) {
    return HRESULT_FROM_WIN32(ERROR_NOT_ENOUGH_MEMORY);
  }

  // Копируем command line в изменяемый буфер — CreateProcessW требует
  // writable-память (функция может модифицировать строку).
  std::vector<wchar_t> mutableCmd(cmdLine.begin(), cmdLine.end());
  mutableCmd.push_back(L'\0');

  STARTUPINFOW si{};
  si.cb = sizeof(si);
  PROCESS_INFORMATION pi{};

  if (!CreateProcessW(exePath.c_str(),
                      mutableCmd.data(),
                      /*lpProcessAttributes=*/nullptr,
                      /*lpThreadAttributes=*/nullptr,
                      /*bInheritHandles=*/FALSE,
                      /*dwCreationFlags=*/CREATE_NO_WINDOW,
                      /*lpEnvironment=*/nullptr,
                      /*lpCurrentDirectory=*/nullptr,
                      &si, &pi)) {
    return HRESULT_FROM_WIN32(GetLastError());
  }

  // Не ждём завершения — shell не должен блокироваться.
  CloseHandle(pi.hProcess);
  CloseHandle(pi.hThread);
  return S_OK;
}

IFACEMETHODIMP CompressImageCommand::GetFlags(EXPCMDFLAGS* pFlags) {
  RETURN_HR_IF(E_POINTER, !pFlags);
  *pFlags = ECF_DEFAULT;
  return S_OK;
}

IFACEMETHODIMP CompressImageCommand::EnumSubCommands(IEnumExplorerCommand** ppEnum) {
  RETURN_HR_IF(E_POINTER, !ppEnum);
  *ppEnum = nullptr;
  return S_FALSE;  // нет подменю
}

// private ----------------------------------------------------------------

std::wstring CompressImageCommand::GetCliExePath() {
  // Путь к DLL (самой shell extension) → директория → добавляем имя exe.
  wchar_t modulePath[MAX_PATH] = {};
  DWORD len = GetModuleFileNameW(g_hModule, modulePath, MAX_PATH);
  if (len == 0 || len >= MAX_PATH) {
    return {};
  }

  // Убираем имя файла DLL, оставляем директорию.
  if (!PathRemoveFileSpecW(modulePath)) {
    return {};
  }

  std::wstring dir(modulePath);
  if (dir.back() != L'\\' && dir.back() != L'/') {
    dir += L'\\';
  }
  dir += kCliExeName;
  return dir;
}

bool CompressImageCommand::IsExtensionSupported(const std::wstring& ext) {
  for (const auto* supported : kSupportedExtensions) {
    if (ext == supported) {
      return true;
    }
  }
  return false;
}

}  // namespace ImageSqueeze
