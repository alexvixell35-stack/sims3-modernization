// Test-only diagnostics for the flaky file operations (docs/handoff/save-selftest-flake-1229.md). Include before ts3native.cpp.
#pragma once
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <RestartManager.h>
#pragma comment(lib, "rstrtmgr.lib")

static const int kFdWait[] = {50, 200, 1000};
static bool g_fdArm;  // a product rename that fails only for a moment ends the run (set around the tests that hold nothing)

static void FdCollect(const wchar_t* path, wchar_t (*files)[MAX_PATH], const wchar_t** ptr, UINT* n) {
    const DWORD a = GetFileAttributesW(path);
    if (a == INVALID_FILE_ATTRIBUTES || *n >= 32) return;
    if (!(a & FILE_ATTRIBUTE_DIRECTORY)) { wcscpy_s(files[*n], path), ptr[*n] = files[*n], ++*n; return; }
    wchar_t p[MAX_PATH];
    WIN32_FIND_DATAW fd;
    _snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\*", path);
    const HANDLE h = FindFirstFileW(p, &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do
        if (wcscmp(fd.cFileName, L".") && wcscmp(fd.cFileName, L"..")) {
            _snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\%s", path, fd.cFileName);
            FdCollect(p, files, ptr, n);
        }
    while (FindNextFileW(h, &fd));
    FindClose(h);
}

// the error, the path and its holders by Restart Manager (this process included); a folder means every file in it
static void FdHolders(const char* what, const wchar_t* path, DWORD err) {
    static wchar_t files[32][MAX_PATH];
    const wchar_t* ptr[32];
    UINT n = 0;
    FdCollect(path, files, ptr, &n);
    DWORD session = 0;
    wchar_t key[CCH_RM_SESSION_KEY + 1] = {};
    static RM_PROCESS_INFO info[16];
    UINT need = 0, got = 16;
    DWORD reasons = 0, rc = RmStartSession(&session, 0, key);
    if (!rc) {
        rc = RmRegisterResources(session, n, ptr, 0, NULL, 0, NULL);
        if (!rc) rc = RmGetList(session, &need, &got, info, &reasons);
        RmEndSession(session);
    }
    printf("DIAG %s %ls: error %lu, self %lu, files %u, rm %lu, holders %u:", what, path, err, GetCurrentProcessId(), n, rc, rc ? 0 : got);
    for (UINT i = 0; !rc && i < got; i++) printf(" %lu(%ls)", info[i].Process.dwProcessId, info[i].strAppName);
    puts("");
    fflush(stdout);
}

// whether the same open works 50 / 200 / 1000 ms later (opens and closes only)
static void FdRetryOpen(const wchar_t* path, DWORD access, DWORD share) {
    for (const int ms : kFdWait) {
        Sleep(ms);
        const HANDLE h = CreateFileW(path, access, share, NULL, OPEN_EXISTING, 0, NULL);
        printf("DIAG   retry after %d ms: %s, error %lu\n", ms, h != INVALID_HANDLE_VALUE ? "works" : "fails", h != INVALID_HANDLE_VALUE ? 0 : GetLastError());
        fflush(stdout);
        if (h != INVALID_HANDLE_VALUE) { CloseHandle(h); return; }
    }
}

static FILE* FdOpenW(const wchar_t* path) {  // _wfopen_s(L"w"): no sharing
    FILE* f = NULL;
    const errno_t e = _wfopen_s(&f, path, L"w");
    if (!e && f) return f;
    const DWORD err = GetLastError();
    printf("DIAG fopen w: errno %d, doserrno %lu\n", e, _doserrno);
    FdHolders("fopen w", path, err);
    FdRetryOpen(path, GENERIC_WRITE, 0);
    return NULL;
}

static BOOL FdMoveFileExW(const wchar_t* from, const wchar_t* to, DWORD flags) {
    if (MoveFileExW(from, to, flags)) return TRUE;
    const DWORD err = GetLastError();
    if (g_fdArm && (err == ERROR_ACCESS_DENIED || err == ERROR_SHARING_VIOLATION || err == ERROR_LOCK_VIOLATION)) {
        FdHolders("rename from", from, err);
        FdHolders("rename to", to, err);
        for (const int ms : kFdWait) {
            Sleep(ms);
            const BOOL ok = MoveFileExW(from, to, flags);
            printf("DIAG   retry after %d ms: %s, error %lu\n", ms, ok ? "works" : "fails", ok ? 0 : GetLastError());
            fflush(stdout);
            if (ok) exit(3);  // never hides the failure
        }
    }
    SetLastError(err);
    return FALSE;
}
#define MoveFileExW FdMoveFileExW
