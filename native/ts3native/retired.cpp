// [Cleanup] RetiredModules (docs/1025, counters: own exported block ts3native_retired, version RM_VERSION): modules we shipped
// once and retired (renamed or removed between releases) must not keep loading for players who update by unzipping over the
// old install. Included by ts3native.cpp after apex.cpp (UserSims3Dir). Default ON, selftest: retired-test.h.
//
// What it does (RmRun): for every entry of kRm (generated from docs/data/retired-modules.json by tools/gen-retired-modules.ts)
// look for the file in Game\Bin (where = bin: the exe's folder, top level only) or anywhere under Mods\Packages (where =
// packages, depth <= 8, no junctions). A file whose SHA-256 is one of the entry's released versions is MOVED (never deleted) to
// <Documents>\Electronic Arts\The Sims 3\Mods\ts3modernization-retired\<date>\{bin,packages}\<name>; Mods\ is not scanned
// below Packages and Overrides [verified Resource.cfg layout, community]. A file with another hash (the player edited it or
// reused the name) stays, one warning line. A retired .asi / .dll that is loaded this session is moved the same way (Windows
// allows a rename of a mapped image on the same volume); it is gone at the next launch, and the log says a restart is needed.
// A move that fails (other volume, locked) renames the file in place to <name>.retired-<date>, which neither the ASI loader nor
// the package scan reads. Nothing off the list is ever touched: no other mods, CC, saves, and never our own current files.
// Installer hook: if Game\Bin\ts3native.manifest.json exists, an installer (Apex launcher) owns the cleanup and this skips.
// Order [inferred]: the ASI loader runs before the exe's entry point (ts3native.cpp DllMain), the package scan is game code
// after it, so this runs before the game indexes Mods\Packages. Household rule: not applicable (files, no Sim decision).

enum { RM_VERSION = 1, RM_BIN = 0, RM_PKG = 1, RM_MAXHASH = 8 };
struct RmEntry { const wchar_t* name; int where; const char* sha[RM_MAXHASH]; };  // sha: lowercase hex, NULL-terminated list
#include "retired-modules.inc"  // static const RmEntry kRm[] = {... {NULL, 0, {NULL}}}

struct RetiredCounters { volatile LONG version, enabled, listed, scanned, moved, kept, failed, restartNeeded, manifestSkip, renamed; };
extern "C" __declspec(dllexport) RetiredCounters ts3native_retired = {RM_VERSION, 0, 0, 0, 0, 0, 0, 0, 0, 0};

// ---- SHA-256 (no CNG: DllMain must not load libraries) ----
struct RmSha { DWORD h[8]; unsigned __int64 n; u8 buf[64]; DWORD fill; };
static const DWORD kRmK[64] = {
    0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5, 0xd807aa98, 0x12835b01, 0x243185be,
    0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174, 0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa,
    0x5cb0a9dc, 0x76f988da, 0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967, 0x27b70a85,
    0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85, 0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3,
    0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070, 0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f,
    0x682e6ff3, 0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2};
static DWORD RmRor(DWORD x, int n) { return (x >> n) | (x << (32 - n)); }
static void RmShaBlock(RmSha& s, const u8* p) {
    DWORD w[64];
    for (int i = 0; i < 16; i++) w[i] = ((DWORD)p[i * 4] << 24) | ((DWORD)p[i * 4 + 1] << 16) | ((DWORD)p[i * 4 + 2] << 8) | p[i * 4 + 3];
    for (int i = 16; i < 64; i++) {
        const DWORD s0 = RmRor(w[i - 15], 7) ^ RmRor(w[i - 15], 18) ^ (w[i - 15] >> 3);
        const DWORD s1 = RmRor(w[i - 2], 17) ^ RmRor(w[i - 2], 19) ^ (w[i - 2] >> 10);
        w[i] = w[i - 16] + s0 + w[i - 7] + s1;
    }
    DWORD a = s.h[0], b = s.h[1], c = s.h[2], d = s.h[3], e = s.h[4], f = s.h[5], g = s.h[6], h = s.h[7];
    for (int i = 0; i < 64; i++) {
        const DWORD t1 = h + (RmRor(e, 6) ^ RmRor(e, 11) ^ RmRor(e, 25)) + ((e & f) ^ (~e & g)) + kRmK[i] + w[i];
        const DWORD t2 = (RmRor(a, 2) ^ RmRor(a, 13) ^ RmRor(a, 22)) + ((a & b) ^ (a & c) ^ (b & c));
        h = g, g = f, f = e, e = d + t1, d = c, c = b, b = a, a = t1 + t2;
    }
    s.h[0] += a, s.h[1] += b, s.h[2] += c, s.h[3] += d, s.h[4] += e, s.h[5] += f, s.h[6] += g, s.h[7] += h;
}
static void RmShaInit(RmSha& s) {
    static const DWORD iv[8] = {0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19};
    memcpy(s.h, iv, sizeof(iv)), s.n = 0, s.fill = 0;
}
static void RmShaAdd(RmSha& s, const u8* p, size_t n) {
    s.n += n;
    while (n) {
        const size_t k = n < 64 - s.fill ? n : 64 - s.fill;
        memcpy(s.buf + s.fill, p, k), s.fill += (DWORD)k, p += k, n -= k;
        if (s.fill == 64) RmShaBlock(s, s.buf), s.fill = 0;
    }
}
static void RmShaHex(RmSha& s, char out[65]) {
    const unsigned __int64 bits = s.n * 8;
    const u8 one = 0x80, zero = 0;
    RmShaAdd(s, &one, 1);
    while (s.fill != 56) RmShaAdd(s, &zero, 1);
    u8 len[8];
    for (int i = 0; i < 8; i++) len[i] = (u8)(bits >> (56 - i * 8));
    RmShaAdd(s, len, 8);
    for (int i = 0; i < 8; i++)
        for (int j = 0; j < 8; j++) out[i * 8 + j] = "0123456789abcdef"[(s.h[i] >> (28 - j * 4)) & 15];
    out[64] = 0;
}
// hex of the file's SHA-256 into out[65]; false when it cannot be read or is past 512 MB (never a shipped module)
static bool RmFileSha(const wchar_t* path, char out[65]) {
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE) return false;
    LARGE_INTEGER sz;
    bool ok = GetFileSizeEx(f, &sz) && sz.QuadPart <= (512LL << 20);
    RmSha s;
    RmShaInit(s);
    static u8 buf[65536];  // one caller at a time (DllMain, or the selftest)
    for (DWORD got; ok;) {
        if (!ReadFile(f, buf, sizeof(buf), &got, NULL)) { ok = false; break; }
        if (!got) break;
        RmShaAdd(s, buf, got);
    }
    CloseHandle(f);
    if (ok) RmShaHex(s, out);
    return ok;
}

// ---- the move ----
struct RmCtx {
    const RmEntry* list;
    const wchar_t* binDir;   // Game\Bin (no trailing backslash)
    const wchar_t* userDir;  // <Documents>\Electronic Arts\The Sims 3
    const wchar_t* date;     // folder name under ts3modernization-retired
    const wchar_t* selfName; // our own module's file name: never touched
    RetiredCounters* c;
    wchar_t dest[MAX_PATH];  // <user>\Mods\ts3modernization-retired\<date>
};
static bool RmProtected(const RmCtx& x, const wchar_t* name) {
    static const wchar_t* const own[] = {L"ts3native.asi", L"ts3native.ini", L"ts3fixes.package", L"ts3agent.package"};
    for (const wchar_t* o : own)
        if (!_wcsicmp(name, o)) return true;
    return x.selfName && x.selfName[0] && !_wcsicmp(name, x.selfName);
}
static bool RmMakeDirs(const wchar_t* dir) {  // CreateDirectory for every missing level of an absolute path
    wchar_t t[MAX_PATH];
    if (wcslen(dir) >= MAX_PATH) return false;
    wcscpy_s(t, dir);
    for (wchar_t* p = t + 3; *p; p++)
        if (*p == L'\\') { *p = 0, CreateDirectoryW(t, NULL), *p = L'\\'; }
    CreateDirectoryW(t, NULL);
    return GetFileAttributesW(t) != INVALID_FILE_ATTRIBUTES;
}
static bool RmHashListed(const RmEntry& e, const char* hex) {
    for (const char* const* h = e.sha; h < e.sha + RM_MAXHASH && *h; h++)
        if (!_stricmp(*h, hex)) return true;
    return false;
}
// one found file: hash it, move it when it is a shipped version. rel = name (bin) or the path under Packages (packages)
static void RmHandle(RmCtx& x, const RmEntry& e, const wchar_t* path, const wchar_t* rel) {
    x.c->scanned++;
    char hex[65];
    if (!RmFileSha(path, hex)) { x.c->failed++; Log("cleanup: retired module %ls could not be read, left alone", e.name); return; }  // log-path: ok list file name, not a path
    if (!RmHashListed(e, hex)) {
        x.c->kept++;
        Log("cleanup: retired module name %ls found but its sha256 is not a version we shipped (edited or another file): left alone", e.name);  // log-path: ok list file name, not a path
        return;
    }
    const bool loaded = e.where == RM_BIN && GetModuleHandleW(e.name) != NULL;
    wchar_t sub[MAX_PATH], to[MAX_PATH];
    bool okPath = PathFmt(sub, L"%s\\%s", e.where == RM_BIN ? L"bin" : L"packages", rel) && PathFmt(to, L"%s\\%s", x.dest, sub);
    if (okPath) {
        wchar_t* slash = wcsrchr(to, L'\\');
        *slash = 0;
        okPath = RmMakeDirs(to);  // creates ...\<date>\bin or ...\packages\<subfolders>
        *slash = L'\\';
    }
    // a name already moved there today keeps both: .1, .2 ...
    for (int i = 1; okPath && GetFileAttributesW(to) != INVALID_FILE_ATTRIBUTES && i < 100; i++) {
        wchar_t alt[MAX_PATH];
        okPath = PathFmt(alt, L"%s\\%s.%d", x.dest, sub, i);
        if (okPath) wcscpy_s(to, alt);
    }
    if (okPath && MoveFileExW(path, to, MOVEFILE_COPY_ALLOWED)) {
        x.c->moved++;
        if (loaded) x.c->restartNeeded++;
        Log("cleanup: retired module %ls moved to Mods\\ts3modernization-retired\\%ls%s", e.name, x.date,  // log-path: ok list file name, not a path
            loaded ? " (it is loaded this session: restart the game for it to be gone)" : "");
        return;
    }
    wchar_t ren[MAX_PATH];
    if (PathFmt(ren, L"%s.retired-%s", path, x.date) && MoveFileExW(path, ren, 0)) {
        x.c->renamed++;
        if (loaded) x.c->restartNeeded++;
        Log("cleanup: retired module %ls could not be moved; renamed in place to .retired-%ls%s", e.name, x.date,  // log-path: ok list file name, not a path
            loaded ? " (restart the game)" : "");
        return;
    }
    x.c->failed++;
    Log("cleanup: retired module %ls could not be moved or renamed (error %lu), left alone", e.name, GetLastError());  // log-path: ok list file name, not a path
}
// walk Packages: every file whose name is a listed package
static void RmWalk(RmCtx& x, const wchar_t* root, const wchar_t* relDir, int depth, int& budget) {
    wchar_t pat[MAX_PATH], dir[MAX_PATH];
    if (!PathFmt(dir, relDir[0] ? L"%s\\%s" : L"%s%s", root, relDir) || !PathFmt(pat, L"%s\\*", dir)) return;
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileExW(pat, FindExInfoBasic, &fd, FindExSearchNameMatch, NULL, 0);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        if (budget <= 0) break;
        if (!wcscmp(fd.cFileName, L".") || !wcscmp(fd.cFileName, L"..")) continue;
        wchar_t rel[MAX_PATH];
        if (!PathFmt(rel, relDir[0] ? L"%s\\%s" : L"%s%s", relDir, fd.cFileName)) continue;
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
            if (depth < 8 && !(fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)) RmWalk(x, root, rel, depth + 1, budget);
            continue;
        }
        budget--;
        for (const RmEntry* e = x.list; e->name; e++) {
            if (e->where != RM_PKG || _wcsicmp(e->name, fd.cFileName) || RmProtected(x, e->name)) continue;
            wchar_t full[MAX_PATH];
            if (PathFmt(full, L"%s\\%s", root, rel)) RmHandle(x, *e, full, rel);
            break;
        }
    } while (FindNextFileW(h, &fd));
    FindClose(h);
}
// the whole pass; binDir / userDir may be missing folders. Returns files moved or renamed.
static int RmRun(const RmEntry* list, const wchar_t* binDir, const wchar_t* userDir, const wchar_t* date, const wchar_t* selfName, RetiredCounters& c) {
    RmCtx x = {list, binDir, userDir, date, selfName, &c, {0}};
    for (const RmEntry* e = list; e->name; e++) c.listed++;
    wchar_t man[MAX_PATH];
    if (binDir[0] && PathFmt(man, L"%s\\ts3native.manifest.json", binDir) && GetFileAttributesW(man) != INVALID_FILE_ATTRIBUTES) {
        c.manifestSkip = 1;
        Log("cleanup: retired modules skipped: an installer manifest (ts3native.manifest.json) owns the cleanup");
        return 0;
    }
    if (!PathFmt(x.dest, L"%s\\Mods\\ts3modernization-retired\\%s", userDir, date)) { Log("cleanup: retired modules skipped: no Documents folder"); return 0; }
    bool anyPkg = false;
    for (const RmEntry* e = list; e->name; e++) {
        if (RmProtected(x, e->name)) continue;
        if (e->where == RM_PKG) { anyPkg = true; continue; }
        wchar_t p[MAX_PATH];
        if (binDir[0] && PathFmt(p, L"%s\\%s", binDir, e->name) && GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES) RmHandle(x, *e, p, e->name);
    }
    wchar_t pk[MAX_PATH];
    if (anyPkg && userDir[0] && PathFmt(pk, L"%s\\Mods\\Packages", userDir)) {
        int budget = 200000;  // files looked at; a CC folder is some thousands
        RmWalk(x, pk, L"", 0, budget);
    }
    return (int)(c.moved + c.renamed);
}

static void ApplyRetiredCleanup(const wchar_t* ini, HINSTANCE self) {
    const bool on = GetPrivateProfileIntW(L"Cleanup", L"RetiredModules", 1, ini) != 0;
    ts3native_retired.enabled = on ? 1 : 0;
    if (!on) { Log("cleanup: RetiredModules v%d off", (int)RM_VERSION); return; }
    wchar_t exe[MAX_PATH], me[MAX_PATH], user[MAX_PATH];
    const DWORD n = GetModuleFileNameW(NULL, exe, MAX_PATH);
    if (!n || n >= MAX_PATH) { Log("cleanup: RetiredModules v%d skipped: no exe folder", (int)RM_VERSION); return; }
    *wcsrchr(exe, L'\\') = 0;
    me[0] = 0;
    const DWORD m = GetModuleFileNameW(self, me, MAX_PATH);
    const wchar_t* selfName = m && m < MAX_PATH && wcsrchr(me, L'\\') ? wcsrchr(me, L'\\') + 1 : L"";
    UserSims3Dir(user);
    SYSTEMTIME st;
    GetLocalTime(&st);
    wchar_t date[16];
    PathFmt(date, L"%04d-%02d-%02d", st.wYear, st.wMonth, st.wDay);
    RmRun(kRm, exe, user, date, selfName, ts3native_retired);
    const RetiredCounters& c = ts3native_retired;
    Log("cleanup: RetiredModules v%d on listed=%ld scanned=%ld moved=%ld renamed=%ld kept=%ld failed=%ld restart=%ld installerManifest=%ld", (int)RM_VERSION,
        c.listed, c.scanned, c.moved, c.renamed, c.kept, c.failed, c.restartNeeded, c.manifestSkip);
}
// mutant: ["hash check inverted","if (!RmHashListed(e, hex)) {","if (RmHashListed(e, hex)) {"]
// mutant: ["own names not protected","if (!_wcsicmp(name, o)) return true;","if (_wcsicmp(name, o)) return true;"]
// mutant: ["loaded not detected","const bool loaded = e.where == RM_BIN && GetModuleHandleW(e.name) != NULL;","const bool loaded = false;"]
// mutant: ["manifest ignored","GetFileAttributesW(man) != INVALID_FILE_ATTRIBUTES) {","GetFileAttributesW(man) == INVALID_FILE_ATTRIBUTES) {"]
// mutant: ["junction followed","depth < 8 && !(fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)","depth < 8"]
// mutant: ["depth one more","if (depth < 8 &&","if (depth < 9 &&"]
// mutant: ["sha rotate wrong","RmRor(e, 25)","RmRor(e, 24)"]
// mutant: ["collision overwritten","GetFileAttributesW(to) != INVALID_FILE_ATTRIBUTES && i < 100","GetFileAttributesW(to) == INVALID_FILE_ATTRIBUTES && i < 100"]
// mutant: ["no rename fallback","PathFmt(ren, L\"%s.retired-%s\", path, x.date) && MoveFileExW(path, ren, 0)","PathFmt(ren, L\"%s.retired-%s\", path, x.date) && false"]
// mutant: ["packages never walked","if (e->where == RM_PKG) { anyPkg = true; continue; }","if (e->where == RM_PKG) { continue; }"]
// mutant: ["moved not counted","x.c->moved++;","/* x.c->moved++; */"]
// mutant: ["dirs not made","okPath = RmMakeDirs(to);","okPath = true;"]
// mutant: ["kept not counted","x.c->kept++;","/* x.c->kept++; */"]
// mutant: ["restart not flagged","if (loaded) x.c->restartNeeded++;\n        Log(\"cleanup: retired module %ls moved","Log(\"cleanup: retired module %ls moved"]
