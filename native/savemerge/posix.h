// Linux/POSIX stand-ins for the Win32 and MSVC CRT calls that the writer (savemerge.cpp) and its tests (test.cpp) use, so that
// build.sh can build and run them with g++ where no Windows runs. Included only when _WIN32 is not defined: build.cmd and the
// mingw builds never see this file. verify.cpp has its own few lines instead (the verifier shares no code with the writer).
// Paths: wchar_t (UTF-32 here, UTF-16 surrogates accepted) to UTF-8, '\' read as '/'. Process handles are negative numbers.
#pragma once
#include <errno.h>
#include <fcntl.h>
#include <limits.h>
#include <signal.h>
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/types.h>
#include <sys/wait.h>
#include <unistd.h>
#include <wchar.h>
#include <string>
#include <vector>

typedef int BOOL;
typedef unsigned long DWORD;
typedef long long LONGLONG;
typedef void* HANDLE;
union LARGE_INTEGER { LONGLONG QuadPart; };
struct OVERLAPPED { DWORD Offset, OffsetHigh; };
#define INVALID_HANDLE_VALUE ((HANDLE)(intptr_t)-1)
#define INVALID_FILE_ATTRIBUTES ((DWORD)-1)
#define GENERIC_READ 0x80000000u
#define GENERIC_WRITE 0x40000000u
#define FILE_SHARE_READ 1u
#define CREATE_NEW 1u
#define OPEN_EXISTING 3u
#define FILE_BEGIN 0u
#define FILE_ATTRIBUTE_TEMPORARY 0x100u
#define FILE_FLAG_DELETE_ON_CLOSE 0x04000000u
#define CP_UTF8 65001u
#define MB_ERR_INVALID_CHARS 8u
#define MAX_PATH 260
#define CREATE_NO_WINDOW 0x08000000u
#define _TRUNCATE ((size_t)-1)

namespace smposix {
inline DWORD& lastError() { static thread_local DWORD e = 0; return e; }
inline BOOL fail() { lastError() = (DWORD)errno; return 0; }
inline int fd(HANDLE h) { return (int)(intptr_t)h; }
// UTF-8 from wide; a high and low surrogate pair is joined
inline std::string utf8(const wchar_t* w, bool path) {
    std::string s;
    for (; *w; w++) {
        uint32_t c = (uint32_t)*w;
        if (c >= 0xD800 && c < 0xDC00 && w[1] >= 0xDC00 && w[1] < 0xE000) c = 0x10000 + ((c - 0xD800) << 10) + ((uint32_t)*++w - 0xDC00);
        if (path && c == '\\') c = '/';
        if (c < 0x80) s += (char)c;
        else if (c < 0x800) s += (char)(0xC0 | c >> 6), s += (char)(0x80 | (c & 63));
        else if (c < 0x10000) s += (char)(0xE0 | c >> 12), s += (char)(0x80 | (c >> 6 & 63)), s += (char)(0x80 | (c & 63));
        else s += (char)(0xF0 | c >> 18), s += (char)(0x80 | (c >> 12 & 63)), s += (char)(0x80 | (c >> 6 & 63)), s += (char)(0x80 | (c & 63));
    }
    return s;
}
// wide from UTF-8; false on a bad sequence
inline bool wide(const char* s, std::wstring& w) {
    w.clear();
    for (const unsigned char* p = (const unsigned char*)s; *p;) {
        uint32_t c = *p++; int more = c < 0x80 ? 0 : c >= 0xF0 && c < 0xF8 ? 3 : c >= 0xE0 ? 2 : c >= 0xC2 && c < 0xE0 ? 1 : -1;
        if (more < 0) return false;
        if (more) c &= 0x3F >> more;
        for (int i = 0; i < more; i++) { if ((*p & 0xC0) != 0x80) return false; c = c << 6 | (*p++ & 63); }
        if ((more == 2 && c < 0x800) || (more == 3 && (c < 0x10000 || c > 0x10FFFF)) || (c >= 0xD800 && c < 0xE000)) return false;
        w += (wchar_t)c;
    }
    return true;
}
}  // namespace smposix

inline DWORD GetLastError() { return smposix::lastError(); }
inline HANDLE GetCurrentProcess() { return (HANDLE)(intptr_t)-2; }
inline DWORD GetCurrentProcessId() { return (DWORD)getpid(); }
inline BOOL TerminateProcess(HANDLE, unsigned code) { fflush(stdout); _exit((int)code); }
inline HANDLE CreateFileW(const wchar_t* path, DWORD access, DWORD, void*, DWORD how, DWORD flags, void*) {
    std::string p = smposix::utf8(path, true);
    int mode = (access & GENERIC_READ) && (access & GENERIC_WRITE) ? O_RDWR : (access & GENERIC_WRITE) ? O_WRONLY : O_RDONLY;
    if (how == CREATE_NEW) mode |= O_CREAT | O_EXCL;
    int f = open(p.c_str(), mode | O_CLOEXEC, 0644);
    if (f < 0) { smposix::fail(); return INVALID_HANDLE_VALUE; }
    struct stat st; if (how == OPEN_EXISTING && !fstat(f, &st) && S_ISDIR(st.st_mode)) { close(f); errno = EISDIR; smposix::fail(); return INVALID_HANDLE_VALUE; }
    if (flags & FILE_FLAG_DELETE_ON_CLOSE) unlink(p.c_str());  // gone from the folder at once; the space is freed when the last handle closes, even when killed
    return (HANDLE)(intptr_t)f;
}
inline BOOL CloseHandle(HANDLE h) {
    intptr_t v = (intptr_t)h; if (v < -2) return 1;  // a process or thread handle of CreateProcessW: nothing to close
    return close((int)v) == 0 ? 1 : smposix::fail();
}
inline BOOL GetFileSizeEx(HANDLE h, LARGE_INTEGER* s) { struct stat st; if (fstat(smposix::fd(h), &st)) return smposix::fail(); s->QuadPart = st.st_size; return 1; }
inline BOOL ReadFile(HANDLE h, void* p, DWORD n, DWORD* got, OVERLAPPED* o) {
    size_t done = 0; off_t at = o ? (off_t)((uint64_t)o->OffsetHigh << 32 | (uint32_t)o->Offset) : 0;
    while (done < n) {
        ssize_t k = o ? pread(smposix::fd(h), (char*)p + done, n - done, at + (off_t)done) : read(smposix::fd(h), (char*)p + done, n - done);
        if (k < 0 && errno == EINTR) continue;
        if (k < 0) { *got = (DWORD)done; return smposix::fail(); }
        if (!k) break;
        done += (size_t)k;
    }
    *got = (DWORD)done; return 1;
}
inline BOOL WriteFile(HANDLE h, const void* p, DWORD n, DWORD* got, void*) {
    size_t done = 0;
    while (done < n) {
        ssize_t k = write(smposix::fd(h), (const char*)p + done, n - done);
        if (k < 0 && errno == EINTR) continue;
        if (k <= 0) { *got = (DWORD)done; if (!k) errno = ENOSPC; return smposix::fail(); }
        done += (size_t)k;
    }
    *got = (DWORD)done; return 1;
}
inline BOOL SetFilePointerEx(HANDLE h, LARGE_INTEGER at, LARGE_INTEGER*, DWORD) { return lseek(smposix::fd(h), (off_t)at.QuadPart, SEEK_SET) < 0 ? smposix::fail() : 1; }
inline BOOL FlushFileBuffers(HANDLE h) { return fsync(smposix::fd(h)) ? smposix::fail() : 1; }
inline BOOL DeleteFileW(const wchar_t* p) { return unlink(smposix::utf8(p, true).c_str()) ? smposix::fail() : 1; }
inline DWORD GetFileAttributesW(const wchar_t* p) { struct stat st; return stat(smposix::utf8(p, true).c_str(), &st) ? (smposix::fail(), INVALID_FILE_ATTRIBUTES) : 0x80; }
inline BOOL CreateDirectoryW(const wchar_t* p, void*) { return mkdir(smposix::utf8(p, true).c_str(), 0755) ? smposix::fail() : 1; }
inline BOOL RemoveDirectoryW(const wchar_t* p) { return rmdir(smposix::utf8(p, true).c_str()) ? smposix::fail() : 1; }
inline DWORD GetTempPathW(DWORD n, wchar_t* t) {
    const char* e = getenv("TMPDIR"); std::wstring w; if (!e || !*e || !smposix::wide(e, w)) w = L"/tmp";
    if (w.back() != L'/') w += L'/';
    if (w.size() >= n) return 0;
    wcscpy(t, w.c_str()); return (DWORD)w.size();
}
inline DWORD GetModuleFileNameW(void*, wchar_t* t, DWORD n) {
    char b[PATH_MAX]; ssize_t k = readlink("/proc/self/exe", b, sizeof b - 1); if (k <= 0) return 0;
    b[k] = 0; std::wstring w; if (!smposix::wide(b, w) || w.size() >= n) return 0;
    wcscpy(t, w.c_str()); return (DWORD)w.size();
}
// count includes the terminator, as with -1 on Windows; 0 = bad input or no room
inline int MultiByteToWideChar(unsigned, DWORD flags, const char* s, int, wchar_t* w, int k) {
    std::wstring t; if (!smposix::wide(s, t) && (flags & MB_ERR_INVALID_CHARS)) return 0;
    int need = (int)t.size() + 1; if (!k) return need;
    if (k < need) return 0;
    wmemcpy(w, t.c_str(), (size_t)need); return need;
}
inline int WideCharToMultiByte(unsigned, DWORD, const wchar_t* w, int, char* b, int k, const char*, BOOL*) {
    std::string s = smposix::utf8(w, false); int need = (int)s.size() + 1; if (!k) return need;
    if (k < need) return 0;
    memcpy(b, s.c_str(), (size_t)need); return need;
}

// MSVC CRT
#define sscanf_s sscanf
inline int _vsnprintf_s(char* b, size_t n, size_t, const char* f, va_list a) { return vsnprintf(b, n, f, a); }
template <size_t N> int sprintf_s(char (&b)[N], const char* f, ...) { va_list a; va_start(a, f); int k = vsnprintf(b, N, f, a); va_end(a); return k; }
template <size_t N> int strncpy_s(char (&d)[N], const char* s, size_t) { snprintf(d, N, "%s", s); return 0; }
template <size_t N> int wcscpy_s(wchar_t (&d)[N], const wchar_t* s) { if (wcslen(s) >= N) { d[0] = 0; return ERANGE; } wcscpy(d, s); return 0; }
inline int _wfopen_s(FILE** f, const wchar_t* p, const wchar_t* m) { *f = fopen(smposix::utf8(p, true).c_str(), smposix::utf8(m, false).c_str()); return *f ? 0 : errno; }
inline long long _wtoi64(const wchar_t* s) { return wcstoll(s, 0, 10); }

// Processes (test.cpp's killed writer): the command line is split as Windows does for simple quoted arguments.
struct STARTUPINFOW { DWORD cb; };
struct PROCESS_INFORMATION { HANDLE hProcess, hThread; DWORD dwProcessId, dwThreadId; };
struct PROCESS_MEMORY_COUNTERS { DWORD cb; size_t PeakWorkingSetSize, WorkingSetSize; };
namespace smposix { inline std::vector<std::pair<pid_t, int>>& procs() { static std::vector<std::pair<pid_t, int>> v; return v; } }
inline BOOL CreateProcessW(const wchar_t*, wchar_t* cmd, void*, void*, BOOL, DWORD, void*, const wchar_t*, STARTUPINFOW*, PROCESS_INFORMATION* pi) {
    std::vector<std::string> args; std::wstring cur; bool q = false, any = false;
    for (const wchar_t* c = cmd;; c++) {
        if (!*c || (!q && *c == L' ')) { if (any) args.push_back(smposix::utf8(cur.c_str(), false)); cur.clear(); any = false; if (!*c) break; continue; }
        if (*c == L'"') { q = !q; any = true; continue; }
        cur += *c; any = true;
    }
    if (args.empty()) { errno = EINVAL; return smposix::fail(); }
    std::vector<char*> av; for (auto& a : args) av.push_back(&a[0]);
    av.push_back(0); fflush(stdout);
    pid_t p = fork(); if (p < 0) return smposix::fail();
    if (!p) { execv(av[0], av.data()); _exit(127); }
    pi->hProcess = (HANDLE)(intptr_t)(-3 - (intptr_t)p); pi->hThread = (HANDLE)(intptr_t)-3; pi->dwProcessId = (DWORD)p; pi->dwThreadId = 0;
    return 1;
}
inline DWORD WaitForSingleObject(HANDLE h, DWORD) {
    pid_t p = (pid_t)(-3 - (intptr_t)h); int st = 0; while (waitpid(p, &st, 0) < 0 && errno == EINTR) {}
    smposix::procs().push_back({p, WIFEXITED(st) ? WEXITSTATUS(st) : 128 + WTERMSIG(st)}); return 0;
}
inline BOOL GetExitCodeProcess(HANDLE h, DWORD* x) {
    pid_t p = (pid_t)(-3 - (intptr_t)h); for (auto& e : smposix::procs()) if (e.first == p) { *x = (DWORD)e.second; return 1; }
    return 0;
}
inline BOOL GetProcessMemoryInfo(HANDLE, PROCESS_MEMORY_COUNTERS* m, DWORD) { memset(m, 0, sizeof *m); return 1; }

#ifdef SAVEMERGE_POSIX_MAIN
int wmain(int n, wchar_t** a);
int main(int n, char** a) {
    std::vector<std::wstring> w((size_t)n); std::vector<wchar_t*> p;
    for (int i = 0; i < n; i++) { if (!smposix::wide(a[i], w[i])) { fprintf(stderr, "argument %d is not UTF-8\n", i); return 2; } p.push_back(&w[i][0]); }
    p.push_back(0); return wmain(n, p.data());
}
#endif
