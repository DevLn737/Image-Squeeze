// dllmain.cpp — точка входа DLL и COM class factory для IExplorerCommand.
//
// Экспортирует DllGetClassObject (через .def) — это всё, что нужно shell'у
// для инстанцирования CompressImageCommand по зарегистрированному CLSID.
#include "pch.h"

#include "CompressCommand.h"

namespace ImageSqueeze {

namespace {

// Простой class factory для одного CLSID. WIL/CppWinRT предлагают макросы,
// но для одного класса ручная реализация короче и прозрачнее.
class CompressImageCommandFactory final : public IClassFactory {
 public:
  CompressImageCommandFactory() {
    InterlockedIncrement(&g_objectCount);
  }
  ~CompressImageCommandFactory() {
    InterlockedDecrement(&g_objectCount);
  }

  // IUnknown
  IFACEMETHODIMP QueryInterface(REFIID riid, void** ppv) override {
    RETURN_HR_IF(E_POINTER, !ppv);
    *ppv = nullptr;
    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IClassFactory)) {
      *ppv = static_cast<IClassFactory*>(this);
      AddRef();
      return S_OK;
    }
    return E_NOINTERFACE;
  }
  IFACEMETHODIMP_(ULONG) AddRef() override {
    return InterlockedIncrement(&m_refCount);
  }
  IFACEMETHODIMP_(ULONG) Release() override {
    const long count = InterlockedDecrement(&m_refCount);
    if (count == 0) {
      delete this;
    }
    return static_cast<ULONG>(count);
  }

  // IClassFactory
  IFACEMETHODIMP CreateInstance(IUnknown* pUnkOuter, REFIID riid, void** ppv) override {
    RETURN_HR_IF(E_POINTER, !ppv);
    *ppv = nullptr;

    if (pUnkOuter != nullptr) {
      return CLASS_E_NOAGGREGATION;
    }

    auto* obj = new (std::nothrow) CompressImageCommand();
    RETURN_IF_NULL_ALLOC(obj);
    HRESULT hr = obj->QueryInterface(riid, ppv);
    obj->Release();
    return hr;
  }

  IFACEMETHODIMP LockServer(BOOL fLock) override {
    if (fLock) {
      InterlockedIncrement(&g_serverLocks);
    } else {
      InterlockedDecrement(&g_serverLocks);
    }
    return S_OK;
  }

 private:
  long m_refCount = 1;
};

}  // namespace

}  // namespace ImageSqueeze

// --- DLL exports --------------------------------------------------------

extern "C" {

// DllGetClassObject: возвращает class factory для CLSID CompressImageCommand.
// Вызывается shell'ом (через COM) при активации пункта меню.
HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID rclsid, REFIID riid, void** ppv) {
  RETURN_HR_IF(E_POINTER, !ppv);
  *ppv = nullptr;

  static const CLSID kCompressImageCommandClsid =
      __uuidof(ImageSqueeze::CompressImageCommandClsid);

  if (!IsEqualCLSID(rclsid, kCompressImageCommandClsid)) {
    return CLASS_E_CLASSNOTAVAILABLE;
  }

  auto* factory = new (std::nothrow) ImageSqueeze::CompressImageCommandFactory();
  RETURN_IF_NULL_ALLOC(factory);

  HRESULT hr = factory->QueryInterface(riid, ppv);
  factory->Release();
  return hr;
}

HRESULT STDAPICALLTYPE DllCanUnloadNow() {
  const long objects =
      InterlockedCompareExchange(&ImageSqueeze::g_objectCount, 0, 0);
  const long locks =
      InterlockedCompareExchange(&ImageSqueeze::g_serverLocks, 0, 0);
  return objects == 0 && locks == 0 ? S_OK : S_FALSE;
}

}  // extern "C"

// --- DllMain ------------------------------------------------------------

BOOL APIENTRY DllMain(HMODULE hModule, DWORD dwReason, LPVOID /*lpReserved*/) {
  switch (dwReason) {
    case DLL_PROCESS_ATTACH:
      // Сохраняем HMODULE для последующего вычисления пути к image-squeeze.exe.
      ImageSqueeze::g_hModule = hModule;
      DisableThreadLibraryCalls(hModule);
      break;
    case DLL_THREAD_ATTACH:
    case DLL_THREAD_DETACH:
    case DLL_PROCESS_DETACH:
      break;
  }
  return TRUE;
}
