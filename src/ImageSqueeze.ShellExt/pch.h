// pch.h — предкомпилированный заголовок для ImageSqueeze.ShellExt.
#pragma once

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX

// Windows API + COM
#include <windows.h>
#include <objbase.h>
#include <shobjidl_core.h>
#include <shlwapi.h>

// WIL (Windows Implementation Library) — RAII для COM/HANDLE.
#include <wil/com.h>
#include <wil/resource.h>
#include <wil/result.h>

// C++ standard
#include <string>
#include <vector>
#include <algorithm>
#include <cwctype>
#include <new>

// Максимальная длина command line для CreateProcessW (для защиты от переполнения).
constexpr size_t MAX_CMDLINE = 32767;
