// [Clouded] Born (docs/370 P2, native core): born-paged lots on any world, owned by Modernization. Included by ts3native.cpp.
// Ported (one design, not a copy kept in step) from Boundless Atlas native/atlas/born.inl + the born parts of
// pagedlots.cpp In() (Atlas origin/main 06f02f0). Atlas keeps its copy until after its 12-10 release and then stands down on
// the ts3native_clouded export (docs/handoff/clouded-atlas-switch-1204.md).
//
// Switch: [Clouded] Born=0 (default off), Verbose=0. Steam 1.67 only (the EA 1.69 / retail tables have no rows for these
// addresses: stand-down line). Needs [SaveWrite] Enabled=1 (its SaveGameHook writes the save manifest): without it, off.
//
// Skip (first visit from a .world file). Lot vtable slot +0x24 (0x0106528C, EA 0x00C70320, called by Lot_LoadObjectLayer
// 0xACE0D0 at 0xACE19F) -> ClThunk. A lot is skipped (returns 1, transform flag cleared; EA names and scene-adds the empty
// layer) only when: a world load runs (world manager +0x41 = 0), plain lot vtable 0x01065268, not the active lot (+0xC1),
// lot type +0x408 = 1 community (or 0 residential only for a list row flagged vacant), script context of the I/O set with
// +0x40/+0x41/+0x42 = 0 (a .world load; a save load is never skipped), the source package +0x3A8 is an EA DBPF file
// package (vtable 0xFB2600, path +0x24/+0x28) and the lot is on that world file's skip list (lw\clouded\skip\<key>.txt,
// written by ts3fixes cloudedborn with CloudedCore.Decide, the file's size and time in its header). Else EA's call runs.
// [verified in Atlas docs/036 + born.inl header; addresses carried over unchanged, Steam 1.67]
//
// Page-in: the world file opened read-only as the package, stream context 0x7D76F0, I/O set 0x936EB0 / 0x9375A0 with an EA
// PersistReader 0x7D3C30, resource table 0x7D69B0 / load 0x7D71C0 (group 0xF0B54D, the lot id), the lot's own slot +0x24,
// transform fix-up 0xAB5130 when the flag stays set, names 0xC71740, scene add 0xAC1130 (Atlas In(), mode 0, born path).
// The source is the world file of the set; when the manifest's world file changed or is missing, the lots are refilled from
// the current world file (Rodney 2026-12-04: never left empty), counts recorded anew.
//
// Saves: never inside the .sims3. SaveGameHook (savewrite.cpp) calls ClSavePre / ClSavePost; Post with result 0 writes
// lw\clouded\<world key>\<game guid>\born.<clock ticks>.txt (written to .tmp, renamed), newest 5 kept, ledger
// lw\clouded\ledger.txt. Keyed by game guid + clock ticks (both pushed by ts3fixes each tick): the native save hook cannot
// rebuild ts3fixes' save-id key, and guid + ticks name the saved state exactly (Save As and backups included).
// A page-in is synchronous inside one script call on the sim thread, so no save can start while one is in flight (P3's
// multi-tick loader needs the save gate; docs/handoff/clouded-p3-1204.md).
//
// Household: the active lot is refused here; household home / property / near / referred / unknown-scope lots are paged in
// at once by ts3fixes (CloudedCore.Decide on live facts). [Experimental] HouseholdToo has no effect.

#ifndef TS3A_TABLE
typedef unsigned __int64 ClU64;
static const DWORD CL_SLOT = 0x0106528C, CL_EA_LOAD = 0x00C70320, CL_FIXUP = 0x00AB5130;
static const DWORD CL_WM_PP = 0x011ECBC4, CL_LOT_VT = 0x01065268, CL_LAYER_VT = 0x010641B0, CL_CTX_VT = 0x01043F8C, CL_PKG_VT = 0x00FB2600;
static const DWORD CL_NEW = 0x004E4170, CL_PKG_CTOR = 0x004A8F70, CL_CTX_CTOR = 0x007D76F0, CL_CTX_DTOR = 0x007D7760;
static const DWORD CL_SET_INIT = 0x00936EB0, CL_SET_FILL = 0x009375A0, CL_SET_DTOR = 0x00936CE0, CL_RD_CTOR = 0x007D3C30, CL_RD_DTOR = 0x007D3C60;
static const DWORD CL_TAB_CTOR = 0x007D69B0, CL_TAB_DTOR = 0x007D6660, CL_TAB_LOAD = 0x007D71C0, CL_NAMES = 0x00C71740, CL_SCENE = 0x00AC1130;
static const DWORD CL_TABLE_GROUP = 0x00F0B54D;
#define CL_RD(a) (*(volatile DWORD*)(uintptr_t)(a))
#define CL_RB(a) (*(volatile u8*)(uintptr_t)(a))
#define CL_VT(o, off) CL_RD(CL_RD(o) + (off))
typedef void* ClP;
#define CL_T0(f, s) ((DWORD(__fastcall*)(ClP, ClP))(uintptr_t)(f))((ClP)(uintptr_t)(s), 0)
#define CL_T1(f, s, a) ((DWORD(__fastcall*)(ClP, ClP, DWORD))(uintptr_t)(f))((ClP)(uintptr_t)(s), 0, (DWORD)(uintptr_t)(a))
#define CL_T2(f, s, a, b) ((DWORD(__fastcall*)(ClP, ClP, DWORD, DWORD))(uintptr_t)(f))((ClP)(uintptr_t)(s), 0, (DWORD)(uintptr_t)(a), (DWORD)(uintptr_t)(b))
#define CL_T3(f, s, a, b, c) ((DWORD(__fastcall*)(ClP, ClP, DWORD, DWORD, DWORD))(uintptr_t)(f))((ClP)(uintptr_t)(s), 0, (DWORD)(uintptr_t)(a), (DWORD)(uintptr_t)(b), (DWORD)(uintptr_t)(c))
#define CL_T4(f, s, a, b, c, d) ((DWORD(__fastcall*)(ClP, ClP, DWORD, DWORD, DWORD, DWORD))(uintptr_t)(f))((ClP)(uintptr_t)(s), 0, (DWORD)(uintptr_t)(a), (DWORD)(uintptr_t)(b), (DWORD)(uintptr_t)(c), (DWORD)(uintptr_t)(d))
#define CL_T5(f, s, a, b, c, d, e) ((DWORD(__fastcall*)(ClP, ClP, DWORD, DWORD, DWORD, DWORD, DWORD))(uintptr_t)(f))((ClP)(uintptr_t)(s), 0, (DWORD)(uintptr_t)(a), (DWORD)(uintptr_t)(b), (DWORD)(uintptr_t)(c), (DWORD)(uintptr_t)(d), (DWORD)(uintptr_t)(e))

static const int CL_VERSION = 1, CL_MAX = 512, CL_KEEP = 5;
static const DWORD CL_FOREIGN = 1, CL_VACANT = 2, CL_REFILL = 4;  // row flags: objects of another source; vacant home; refill from the current file
struct ClLot { ClU64 id; DWORD count, census, worth, flags; };

// ts3native_clouded (docs/370 §3): Atlas reads it with GetProcAddress; Abi 1. Counters are this block's own (no
// ts3native_counters slot). RegisterPageSource / RegisterPolicy keep the caller's pointer for Abi 1 (no call site yet).
struct Ts3nClouded {
    LONG version, abi, enabled;
    int(__cdecl* RegisterPageSource)(void* fn);
    int(__cdecl* RegisterPolicy)(void* fn);
    int(__cdecl* PageIn)(DWORD lo, DWORD hi);  // sim thread only
    volatile LONG calls, skipped, pagedIn, pageFail, refills, manifestsWritten, manifestsRead, faults;
};
static int __cdecl ClRegSource(void* fn);
static int __cdecl ClRegPolicy(void* fn);
static int __cdecl ClExportPageIn(DWORD lo, DWORD hi);
extern "C" __declspec(dllexport) Ts3nClouded ts3native_clouded = {CL_VERSION, 1, 0, ClRegSource, ClRegPolicy, ClExportPageIn};
static void* g_clSource;
static void* g_clPolicy;
static int __cdecl ClRegSource(void* fn) { g_clSource = fn; return 1; }
static int __cdecl ClRegPolicy(void* fn) { g_clPolicy = fn; return 1; }

static bool g_clLive;  // the slot holds ClThunk
static int g_clVerbose;
static ClLot g_clSkip[CL_MAX];
static int g_clSkipN;
static wchar_t g_clSkipFor[MAX_PATH];
static ClLot g_clSet[CL_MAX];  // lots empty by born paging in this world
static int g_clSetN;
static wchar_t g_clSrc[MAX_PATH];
static ClU64 g_clSrcSize, g_clSrcTime;
static ClU64 g_clReq, g_clGuid, g_clTicks;  // page-in in flight; game guid + clock ticks pushed by ts3fixes
static char g_clWorld[128];
static LONG g_clWhy[11];
static const char* const kClWhy[11] = {"skip", "world loaded", "not a plain lot", "active lot", "save load (world-level script state)",
                                       "source not a DBPF file", "not listed", "set full", "other world file", "fault", "lot type not listed"};
static wchar_t g_clRoot[MAX_PATH];  // ...\The Sims 3\ts3native\lw\clouded\ (trailing backslash)

// ---- pure helpers (selftest: clouded-test.h) ----

static void ClNarrow(const wchar_t* w, char* out, size_t cap) {
    size_t i = 0;
    for (; w[i] && i + 1 < cap; i++) out[i] = w[i] >= 0x20 && w[i] < 0x7F ? (char)w[i] : '_';
    out[i] = 0;
}
// sidecar key (as ts3fixes SaveCleanupCore.PlayedKey): file name only, [A-Za-z0-9._-], at most 100 chars, no leading dot
static void ClKey(const char* name, char* out, size_t cap) {
    const char* s = name;
    for (const char* c = name; *c; c++)
        if (*c == '\\' || *c == '/') s = c + 1;
    if (!*s) s = "world";
    size_t n = 0;
    for (; *s && n + 1 < cap && n < 100; s++) {
        const char c = *s;
        const bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-';
        out[n] = ok && !(n == 0 && c == '.') ? c : '_';
        n++;
    }
    out[n] = 0;
}
// "<id hex> <objects> <census hex> <worth> [flags]" lines, '#' comments; returns rows read
static int ClParseList(const char* p, size_t n, ClLot* out, int cap) {
    int k = 0;
    char line[160];
    for (size_t i = 0; i < n && k < cap;) {
        size_t j = 0;
        while (i < n && p[i] != '\n') {
            if (j + 1 < sizeof line) line[j++] = p[i];
            i++;
        }
        i++;
        line[j] = 0;
        ClU64 id = 0;
        unsigned long c = 0, h = 0, w = 0, f = 0;
        if (line[0] == '#' || sscanf_s(line, "%I64x %lu %lx %lu %lu", &id, &c, &h, &w, &f) < 1 || !id) continue;
        out[k].id = id, out[k].count = c, out[k].census = h, out[k].worth = w, out[k].flags = f;
        k++;
    }
    return k;
}
static int ClFind(const ClLot* a, int n, ClU64 id) {
    for (int i = 0; i < n; i++)
        if (a[i].id == id) return i;
    return -1;
}
// skip-list header: the world file version the list was written for
static bool ClListHead(const char* p, size_t n, ClU64* size, ClU64* time) {
    char head[120];
    size_t i = 0;
    for (; i < n && i + 1 < sizeof head && p[i] != '\n'; i++) head[i] = p[i];
    head[i] = 0;
    return sscanf_s(head, "# clouded born-skip 1 size=%I64u time=%I64x", size, time) == 2;
}
// manifest: header line (path = rest of the line, UTF-8), one row per lot
static int ClFormat(char* out, size_t cap, ClU64 guid, ClU64 ticks, ClU64 size, ClU64 time, const wchar_t* src, const ClLot* lots, int n) {
    char path[MAX_PATH * 3];
    if (!WideCharToMultiByte(CP_UTF8, 0, src, -1, path, sizeof path, NULL, NULL)) return -1;
    int k = _snprintf_s(out, cap, _TRUNCATE, "clouded-born 1 guid=%016I64x ticks=%016I64x size=%I64u time=%016I64x src=%s\n", guid, ticks, size, time, path);
    for (int i = 0; i < n && k > 0 && (size_t)k < cap; i++) {
        const int m = _snprintf_s(out + k, cap - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu\n", lots[i].id, lots[i].count, lots[i].census, lots[i].worth, lots[i].flags);
        k = m < 0 ? -1 : k + m;
    }
    return k > 0 && (size_t)k < cap ? k : -1;
}
static int ClParse(const char* p, size_t n, ClU64* guid, ClU64* ticks, ClU64* size, ClU64* time, wchar_t* src, ClLot* lots, int cap) {
    const char* e = (const char*)memchr(p, '\n', n);
    if (!e) return -1;
    char head[MAX_PATH * 3 + 200];
    const size_t hl = (size_t)(e - p);
    if (hl >= sizeof head) return -1;
    memcpy(head, p, hl);
    head[hl] = 0;
    int at = 0;
    if (sscanf_s(head, "clouded-born 1 guid=%I64x ticks=%I64x size=%I64u time=%I64x src=%n", guid, ticks, size, time, &at) != 4 || !at) return -1;
    if (!MultiByteToWideChar(CP_UTF8, 0, head + at, -1, src, MAX_PATH) || !src[0]) return -1;
    return ClParseList(e + 1, n - hl - 1, lots, cap);
}
// clock ticks from "born.<16 hex>.txt"
static bool ClNameTicks(const wchar_t* name, ClU64* t) {
    return wcslen(name) == 25 && !_wcsnicmp(name, L"born.", 5) && !_wcsicmp(name + 21, L".txt") && swscanf_s(name + 5, L"%16I64x", t) == 1;
}
// the manifest a load reads: its own clock time, else the newest earlier one only when nothing is newer (no save came after it)
static ClU64 ClUse(ClU64 ticks, bool exact, ClU64 best, ClU64 newest) { return exact ? ticks : best && newest == best ? best : 0; }
// CloudedCore.ReloadPlan in native form: 0 born (same file, count-checked), 1 refill from the current file (changed or unknown)
static int ClReloadPlan(ClU64 manSize, ClU64 manTime, bool curOk, ClU64 curSize, ClU64 curTime) {
    return curOk && manSize && manSize == curSize && manTime == curTime ? 0 : 1;
}
// a ledger line equal to `line` (whole line)
static bool ClLedgerHas(const char* p, size_t n, const char* line) {
    const size_t l = strlen(line);
    for (size_t i = 0; i + l <= n;) {
        if (!memcmp(p + i, line, l) && (i + l == n || p[i + l] == '\r' || p[i + l] == '\n')) return true;
        while (i < n && p[i] != '\n') i++;
        i++;
    }
    return false;
}
static const char* ClSwap(DWORD at, DWORD want, DWORD put) {
    if (!Readable((const void*)(uintptr_t)at, 4)) return "slot not mapped";
    if (CL_RD(at) != want) return "slot does not hold the expected function (another module's hook, Atlas born on, or another build)";
    DWORD old = 0;
    if (!VirtualProtect((void*)(uintptr_t)at, 4, PAGE_READWRITE, &old)) return "VirtualProtect failed";
    InterlockedExchange((LONG*)(uintptr_t)at, (LONG)put);
    VirtualProtect((void*)(uintptr_t)at, 4, old, &old);
    return CL_RD(at) == put ? NULL : "read-back differs";
}

// ---- files ----

static bool ClRoot() {
    if (g_clRoot[0]) return true;
    wchar_t doc[MAX_PATH] = L"";
    DWORD cb = sizeof doc;
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\User Shell Folders", L"Personal",
                     RRF_RT_REG_SZ | RRF_RT_REG_EXPAND_SZ, NULL, doc, &cb) != ERROR_SUCCESS || !doc[0])
        if (!ExpandEnvironmentStringsW(L"%USERPROFILE%\\Documents", doc, MAX_PATH)) return false;
    wchar_t p[MAX_PATH];
    if (_snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\Electronic Arts\\The Sims 3", doc) < 0) return false;
    if (GetFileAttributesW(p) == INVALID_FILE_ATTRIBUTES) return false;  // never create the game's own folder
    static const wchar_t* const kParts[] = {L"\\ts3native", L"\\lw", L"\\clouded"};
    for (const wchar_t* part : kParts) wcscat_s(p, part), CreateDirectoryW(p, NULL);
    wcscat_s(p, L"\\");
    if (GetFileAttributesW(p) == INVALID_FILE_ATTRIBUTES) return false;
    wcscpy_s(g_clRoot, p);
    return true;
}
static u8* ClReadAll(const wchar_t* path, DWORD* len) {
    *len = 0;
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return NULL;
    const DWORD n = GetFileSize(f, NULL);
    DWORD got = 0;
    u8* p = n && n < 0x1000000 ? (u8*)malloc(n) : NULL;
    if (p && (!ReadFile(f, p, n, &got, NULL) || got != n)) free(p), p = NULL;
    CloseHandle(f);
    if (p) *len = n;
    return p;
}
static bool ClWriteAll(const wchar_t* path, const void* data, DWORD n) {  // temp, flush, rename over
    wchar_t tmp[MAX_PATH];
    if (_snwprintf_s(tmp, MAX_PATH, _TRUNCATE, L"%s.tmp", path) < 0) return false;
    HANDLE f = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return false;
    DWORD put = 0;
    const bool ok = WriteFile(f, data, n, &put, NULL) && put == n && FlushFileBuffers(f);
    CloseHandle(f);
    return ok && MoveFileExW(tmp, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
}
static bool ClStat(const wchar_t* path, ClU64* size, ClU64* time) {
    WIN32_FILE_ATTRIBUTE_DATA a;
    if (!GetFileAttributesExW(path, GetFileExInfoStandard, &a)) return false;
    *size = (ClU64)a.nFileSizeHigh << 32 | a.nFileSizeLow, *time = (ClU64)a.ftLastWriteTime.dwHighDateTime << 32 | a.ftLastWriteTime.dwLowDateTime;
    return true;
}
static const wchar_t* ClRel(const wchar_t* p) {  // the log never holds an absolute path
    const wchar_t* s = wcsrchr(p, L'\\');
    return s ? s + 1 : p;
}
static bool ClListPath(const wchar_t* world, wchar_t* out) {
    char n[MAX_PATH], k[128];
    ClNarrow(world, n, sizeof n), ClKey(n, k, sizeof k);
    if (!ClRoot()) return false;
    wchar_t d[MAX_PATH];
    _snwprintf_s(d, MAX_PATH, _TRUNCATE, L"%sskip", g_clRoot), CreateDirectoryW(d, NULL);
    return _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%s\\%S.txt", d, k) > 0;
}
static bool ClDir(wchar_t* dir) {  // lw\clouded\<world key>\<guid>
    char wk[128];
    ClKey(g_clWorld, wk, sizeof wk);
    if (!ClRoot() || !g_clWorld[0] || !g_clGuid) return false;
    _snwprintf_s(dir, MAX_PATH, _TRUNCATE, L"%s%S", g_clRoot, wk), CreateDirectoryW(dir, NULL);
    wchar_t t[40];
    _snwprintf_s(t, 40, _TRUNCATE, L"\\%016I64x", g_clGuid), wcscat_s(dir, MAX_PATH, t), CreateDirectoryW(dir, NULL);
    return true;
}
static bool ClLedger(bool add) {  // lw\clouded\ledger.txt "<world key> <guid>": this game and world had manifests
    wchar_t f[MAX_PATH];
    char wk[128], line[200];
    ClKey(g_clWorld, wk, sizeof wk);
    if (!ClRoot() || _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%sledger.txt", g_clRoot) < 0) return false;
    _snprintf_s(line, sizeof line, _TRUNCATE, "%s %016I64x", wk, g_clGuid);
    DWORD n = 0;
    u8* p = ClReadAll(f, &n);
    const bool has = p && ClLedgerHas((const char*)p, n, line);
    if (add && !has) {
        const size_t l = strlen(line);
        char* q = (char*)malloc(n + l + 2);
        if (q) {
            if (p) memcpy(q, p, n);
            memcpy(q + n, line, l), q[n + l] = '\n';
            ClWriteAll(f, q, (DWORD)(n + l + 1));
            free(q);
        }
    }
    free(p);
    return has;
}
static void ClPrune(const wchar_t* dir) {  // keep the newest CL_KEEP manifests (by clock ticks in the name)
    wchar_t pat[MAX_PATH];
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.*.txt", dir);
    for (;;) {
        WIN32_FIND_DATAW d;
        HANDLE f = FindFirstFileW(pat, &d);
        if (f == INVALID_HANDLE_VALUE) return;
        int n = 0;
        ClU64 oldest = ~0ull, t = 0;
        do
            if (ClNameTicks(d.cFileName, &t)) n++, oldest = t < oldest ? t : oldest;
        while (FindNextFileW(f, &d));
        FindClose(f);
        if (n <= CL_KEEP) return;
        wchar_t p[MAX_PATH];
        _snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, oldest);
        if (!DeleteFileW(p)) return;
    }
}

// ---- lots ----

static DWORD ClWorld() { return Readable((const void*)(uintptr_t)CL_WM_PP, 4) ? CL_RD(CL_WM_PP) : 0; }
// every plain lot under the node vector [b, e) (lots sit under layer nodes; Atlas worldlots.h)
static int ClCollect(DWORD b, DWORD e, DWORD* out, int cap, int depth) {
    if (!b || e < b || ((e - b) & 3) || (e - b) > 0x40000 || depth > 16 || !Readable((const void*)(uintptr_t)b, e - b)) return 0;
    int n = 0;
    for (DWORD p = b; p < e; p += 4) {
        const DWORD node = CL_RD(p);
        if (!node || !Readable((const void*)(uintptr_t)node, 4)) continue;
        const DWORD vt = CL_RD(node);
        if (vt == CL_LOT_VT && Readable((const void*)(uintptr_t)node, 0x410)) {
            if (n < cap) out[n] = node;
            n++;
        } else if (vt == CL_LAYER_VT && Readable((const void*)(uintptr_t)node, 0xB8))
            n += ClCollect(CL_RD(node + 0xA0), CL_RD(node + 0xA4), out + (n < cap ? n : cap), n < cap ? cap - n : 0, depth + 1);
    }
    return n;
}
static DWORD ClFindIn(DWORD b, DWORD e, ClU64 id) {
    static DWORD lots[4096];  // sim thread only
    const int n = ClCollect(b, e, lots, 4096, 0);
    for (int i = 0; i < n && i < 4096; i++)
        if (CL_RD(lots[i] + 0x48) == (DWORD)id && CL_RD(lots[i] + 0x4C) == (DWORD)(id >> 32)) return lots[i];
    return 0;
}
static DWORD ClFindLot(ClU64 id) {
    const DWORD wm = ClWorld();
    return wm && Readable((const void*)(uintptr_t)wm, 0xB4) ? ClFindIn(CL_RD(wm + 0x9C), CL_RD(wm + 0xA0), id) : 0;
}
static int ClLotObjects(DWORD lot) {  // lot object vector +0x14 / +0x18; -1 unreadable
    const DWORD b = CL_RD(lot + 0x14), e = CL_RD(lot + 0x18);
    if (!b) return 0;
    if (e < b || (e - b) > 0x400000 || !Readable((const void*)(uintptr_t)b, e - b)) return -1;
    return (int)((e - b) / 4);
}
static DWORD ClScriptCtx(const u8* set) {
    const DWORD n = *(const DWORD*)(set + 4), arr = *(const DWORD*)(set + 8);
    if (!arr || n > 64 || !Readable((const void*)(uintptr_t)arr, n * 4)) return 0;
    for (DWORD i = 0; i < n; i++) {
        const DWORD c = CL_RD(arr + i * 4);
        if (c && Readable((const void*)(uintptr_t)c, 0x44) && CL_RD(c) == CL_CTX_VT) return c;
    }
    return 0;
}
static bool ClSource(DWORD lot, wchar_t* out) {  // path of the DBPF file package the lot was loaded from
    const DWORD pkg = CL_RD(lot + 0x3A8);
    if (!pkg || !Readable((const void*)(uintptr_t)pkg, 0x30) || CL_RD(pkg) != CL_PKG_VT) return false;
    const DWORD b = CL_RD(pkg + 0x24), e = CL_RD(pkg + 0x28), n = (e - b) / 2;
    if (!b || e <= b || n >= MAX_PATH || !Readable((const void*)(uintptr_t)b, n * 2)) return false;
    memcpy(out, (const void*)(uintptr_t)b, n * 2), out[n] = 0;
    return true;
}
static void ClReadList(const wchar_t* world) {
    if (!_wcsicmp(world, g_clSkipFor)) return;
    wcscpy_s(g_clSkipFor, world), g_clSkipN = 0;
    wchar_t f[MAX_PATH];
    DWORD n = 0;
    u8* p = ClListPath(world, f) ? ClReadAll(f, &n) : NULL;
    ClU64 ls = 0, lt = 0, ws = 0, wt = 0;
    const char* bad = !p                                       ? NULL
                      : !ClListHead((const char*)p, n, &ls, &lt) ? "no version header"
                      : !ClStat(world, &ws, &wt)               ? "world file not readable"
                      : ls != ws || lt != wt                   ? "written for another version of the world file"
                                                               : NULL;
    if (p && !bad) g_clSkipN = ClParseList((const char*)p, n, g_clSkip, CL_MAX);
    free(p);
    if (bad) {
        DeleteFileW(f);  // the next mark on this file writes a new one; these lots load as EA loads them
        Log("clouded: born list %S refused whole and removed: %s", ClRel(f), bad);
        return;
    }
    Log("clouded: born list %S lots=%d%s", ClRel(f), g_clSkipN, p ? "" : " (no list file)");
}
// 0 = skip; else the reason (kClWhy)
static int ClWhy(DWORD wm, DWORD lot, DWORD set, ClU64* id, wchar_t* src) {
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || CL_RB(wm + 0x41)) return 1;
    if (!Readable((const void*)(uintptr_t)lot, 0x410) || CL_RD(lot) != CL_LOT_VT) return 2;
    if (CL_RB(lot + 0xC1)) return 3;
    const DWORD type = CL_RD(lot + 0x408);  // World_GetLotType 0x787FF0: 0 residential, 1 community, 2 tutorial
    if (type != 0 && type != 1) return 10;
    const DWORD sc = set && Readable((const void*)(uintptr_t)set, 0x40) ? ClScriptCtx((const u8*)(uintptr_t)set) : 0;
    if (!sc || CL_RB(sc + 0x42) || CL_RB(sc + 0x40) || CL_RB(sc + 0x41)) return 4;
    if (!ClSource(lot, src)) return 5;
    ClReadList(src);
    *id = CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32;
    const int k = ClFind(g_clSkip, g_clSkipN, *id);
    if (k < 0) return 6;
    if (type == 0 && !(g_clSkip[k].flags & CL_VACANT)) return 10;  // a residential lot only when the list says vacant
    if (g_clSetN >= CL_MAX) return 7;
    if (g_clSetN && _wcsicmp(src, g_clSrc)) return 8;
    return 0;
}

static u8* g_clImg;
static bool ClOurFault(const EXCEPTION_POINTERS* x) {  // hardware faults in TS3W.exe's image or this module only
    const DWORD code = x->ExceptionRecord->ExceptionCode;
    const uintptr_t at = (uintptr_t)x->ExceptionRecord->ExceptionAddress;
    const bool hw = code == EXCEPTION_ACCESS_VIOLATION || code == EXCEPTION_ILLEGAL_INSTRUCTION || code == EXCEPTION_INT_DIVIDE_BY_ZERO || code == EXCEPTION_PRIV_INSTRUCTION;
    HMODULE m = NULL;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)ClOurFault, &m);
    HMODULE a = NULL;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)at, &a);
    return hw && a && (a == m || a == GetModuleHandleW(NULL));
}

static void ClRegisterIcs();
static DWORD __fastcall ClThunk(ClP lot, ClP, DWORD ctx, DWORD table, DWORD set, u8* flag) {
    InterlockedIncrement(&ts3native_clouded.calls);
    ClRegisterIcs();  // the first lot load of the first world: Mono is up, ts3fixes' world-load code has not run yet
    ClU64 id = 0;
    int why = 9;
    wchar_t src[MAX_PATH];
    __try {
        why = ClWhy(ClWorld(), (DWORD)(uintptr_t)lot, set, &id, src);
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        why = 9;
    }
    if (why) {
        g_clWhy[why]++;
        return CL_T4(CL_EA_LOAD, lot, ctx, table, set, flag);
    }
    if (!g_clSetN) {
        wcscpy_s(g_clSrc, src);
        if (!ClStat(src, &g_clSrcSize, &g_clSrcTime)) g_clSrcSize = g_clSrcTime = 0;
    }
    g_clSet[g_clSetN++] = g_clSkip[ClFind(g_clSkip, g_clSkipN, id)];
    InterlockedIncrement(&ts3native_clouded.skipped);
    if (flag) *flag = 0;  // no transform fix-up on the empty layer
    if (g_clVerbose) Log("clouded: born skip lot=0x%016I64X vanilla objects %lu", id, g_clSet[g_clSetN - 1].count);
    return 1;
}

// ---- page-in (Atlas In() mode 0, born path) ----

static struct {
    __declspec(align(16)) u8 ctx[0x40];
    __declspec(align(16)) u8 set[0x80];
    __declspec(align(16)) u8 rd[0x200];
    __declspec(align(16)) u8 table[0x100];  // EA sizes: 0x18, 0x40, 0x2C (reader), 0x84
} g_clIo;
static const char* volatile g_clStep = "";
static void ClQuiet(DWORD fn, void* self) {
    __try {
        CL_T0(fn, self);
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        Log("clouded: fault in teardown (0x%08X)", fn);
    }
}
static DWORD ClOpen(const wchar_t* path) {  // EA DBPF package, read-only (Atlas OpenPackage)
    const DWORD mem = ((DWORD(__cdecl*)(DWORD))(uintptr_t)CL_NEW)(0x398);
    if (!mem) return 0;
    const DWORD pkg = CL_T2(CL_PKG_CTOR, mem, 0, 0);
    if (!pkg || CL_RD(pkg) != CL_PKG_VT) return 0;
    CL_T0(CL_RD(CL_RD(pkg + 4)), pkg + 4);  // AddRef
    const bool ok = (CL_T1(CL_VT(pkg, 0x2C), pkg, path) & 0xFF) && (CL_T0(CL_VT(pkg, 0x04), pkg) & 0xFF) && (CL_T3(CL_VT(pkg, 0x18), pkg, 1, 6, 0) & 0xFF);
    if (!ok) {
        CL_T0(CL_VT(pkg, 0x08), pkg), CL_T0(CL_RD(CL_RD(pkg + 4) + 4), pkg + 4);
        return 0;
    }
    return pkg;
}
static void ClClose(DWORD pkg) {
    __try {
        CL_T0(CL_VT(pkg, 0x08), pkg);
        CL_T0(CL_RD(CL_RD(pkg + 4) + 4), pkg + 4);  // Release
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        Log("clouded: fault in package close");
    }
}
// 0 = the lot holds the source's objects; -1..-8 refused (nothing loaded); -20 / -21 the load ran and did not give them
static int ClPageInImpl(ClU64 id) {
    const int k = ClFind(g_clSet, g_clSetN, id);
    if (!g_clLive || k < 0) return -1;
    if (g_clReq) return -2;
    const DWORD wm = ClWorld();
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || !CL_RB(wm + 0x41)) return -3;
    if (CL_RB(wm + 0x45)) return -3;  // a save is being written
    const bool refill = (g_clSet[k].flags & CL_REFILL) != 0;
    ClU64 size = 0, time = 0;
    if (!g_clSrc[0] || !ClStat(g_clSrc, &size, &time) || (!refill && (size != g_clSrcSize || time != g_clSrcTime))) return -4;
    HANDLE fh = CreateFileW(g_clSrc, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);  // a sharing violation is ours to name
    if (fh == INVALID_HANDLE_VALUE) {
        Log("clouded: born source-open lot=0x%016I64X error %lu %S", id, GetLastError(), ClRel(g_clSrc));
        return -4;
    }
    CloseHandle(fh);
    const DWORD lot = ClFindLot(id);
    if (!lot || !CL_RD(lot + 0x2D0)) return -5;
    const int before = ClLotObjects(lot);
    if (before != 0) return -7;  // objects of another source on the lot: stays born, flagged foreign
    const DWORD pkg = ClOpen(g_clSrc);
    if (!pkg) return -6;
    g_clReq = id;
    CRITICAL_SECTION* cs = (CRITICAL_SECTION*)(uintptr_t)(lot + 0xD0);
    DWORD r = 0, script = 0;
    u8 flag = 1, ctxOk = 0;
    bool locked = false, table = false;
    int err = 0;
    __try {
        g_clStep = "stream context", CL_T2(CL_CTX_CTOR, g_clIo.ctx, pkg, 1);
        g_clStep = "io set";
        memset(g_clIo.set, 0, sizeof g_clIo.set);
        CL_T0(CL_SET_INIT, g_clIo.set), CL_T0(CL_RD_CTOR, g_clIo.rd), CL_T2(CL_SET_FILL, g_clIo.set, g_clIo.rd, 0);
        script = ClScriptCtx(g_clIo.set);
        err = !script ? -10 : CL_RB(script + 0x42) ? -11 : CL_RB(script + 0x41) || CL_RB(script + 0x40) ? -12 : 0;
        if (!err) {
            g_clStep = "resource table", CL_T1(CL_TAB_CTOR, g_clIo.table, 0), table = true;
            CL_T5(CL_TAB_LOAD, g_clIo.table, g_clIo.ctx, CL_TABLE_GROUP, (DWORD)id, (DWORD)(id >> 32), 0);
            EnterCriticalSection(cs), locked = true;  // as Lot_FinishLoad
            g_clStep = "lot object load (vtable +0x24)";
            r = CL_T4(CL_VT(lot, 0x24), lot, g_clIo.ctx, g_clIo.table, g_clIo.set, &flag);  // the slot: our thunk passes world-loaded lots to EA
            ctxOk = g_clIo.ctx[0x14];
            if (flag) g_clStep = "transform fix-up", CL_T0(CL_FIXUP, lot);  // as EA's world load at 0xACE1B2
            g_clStep = "object names", ctxOk ? CL_T3(CL_NAMES, lot, g_clIo.ctx, (DWORD)id, (DWORD)(id >> 32)) : 0;
            g_clStep = "scene add", CL_T2(CL_SCENE, lot, 1, CL_RB(lot + 0xC1) == 0);
        }
    } __finally {
        if (locked) LeaveCriticalSection(cs);
        if (table) ClQuiet(CL_TAB_DTOR, g_clIo.table);
        ClQuiet(CL_CTX_DTOR, g_clIo.ctx), ClQuiet(CL_SET_DTOR, g_clIo.set), ClQuiet(CL_RD_DTOR, g_clIo.rd);
        ClClose(pkg);
    }
    const int after = ClLotObjects(lot);
    if (g_clVerbose || err) Log("clouded: in lot=0x%016I64X io %d load 0x%X ctx %d objects %d (vanilla %lu%s)", id, err, r & 0xFF, ctxOk, after, g_clSet[k].count, refill ? ", refill" : "");
    if (err) return err;
    if (!(r & 1) || !ctxOk) return -20;
    return refill || after == (int)g_clSet[k].count ? 0 : -21;
}
static int ClFault(const EXCEPTION_POINTERS* x) {
    if (!ClOurFault(x)) return EXCEPTION_CONTINUE_SEARCH;
    InterlockedIncrement(&ts3native_clouded.faults);
    Log("clouded: native fault 0x%08X at 0x%p, step '%s'. The world may be damaged: do not save.", x->ExceptionRecord->ExceptionCode, x->ExceptionRecord->ExceptionAddress, g_clStep);
    return EXCEPTION_EXECUTE_HANDLER;
}
#define CL_GUARDED(expr)                                    \
    int r_ = -99;                                           \
    g_clStep = "";                                          \
    __try {                                                 \
        r_ = (expr);                                        \
    } __except (ClFault(GetExceptionInformation())) {       \
        r_ = -99;                                           \
    }                                                       \
    return r_;

// the page-in is over (rc of PageIn; censusOk = ts3fixes' count / class census / worth equal the vanilla ones, or a refill).
// -7: stays born, flagged foreign. Any other end with objects on the lot takes it out of the set.
static int ClDoneImpl(ClU64 id, int rc, int censusOk) {
    const int k = ClFind(g_clSet, g_clSetN, id);
    g_clReq = 0;
    if (k < 0) return -1;
    const DWORD lot = ClFindLot(id);
    const int now = lot ? ClLotObjects(lot) : -1;
    const DWORD vanilla = g_clSet[k].count;
    if (rc == -7) {
        if (!(g_clSet[k].flags & CL_FOREIGN)) Log("clouded: born foreign-objects lot=0x%016I64X objects=%d: stays born", id, now);
        g_clSet[k].flags |= CL_FOREIGN;
        return now;
    }
    const bool refill = (g_clSet[k].flags & CL_REFILL) != 0;
    if (rc == 0 || now != 0) g_clSet[k] = g_clSet[--g_clSetN];
    InterlockedIncrement(rc == 0 ? &ts3native_clouded.pagedIn : &ts3native_clouded.pageFail);
    if (rc == 0 && refill) InterlockedIncrement(&ts3native_clouded.refills);
    Log("clouded: born pagein-native lot=0x%016I64X rc=%d objects=%d vanilla=%lu census=%s%s left=%d", id, rc, now, vanilla, censusOk ? "ok" : "differs",
        refill ? " refill (world file changed: counts recorded anew)" : "", g_clSetN);
    return now;
}
static int __cdecl ClExportPageIn(DWORD lo, DWORD hi) {  // Atlas / any caller: page-in and record it (no census check)
    const ClU64 id = lo | (ClU64)hi << 32;
    CL_GUARDED(ClDoneImpl(id, ClPageInImpl(id), 1) >= 0 ? 0 : -1)
}

// ---- saves (savewrite.cpp SaveGameHook) ----

static ClU64 g_clHeld[CL_MAX];
static int g_clHeldN;
static void ClSavePre() {  // empty born lots get imposter-dirty lot+0xBA 0 for the save (no empty imposter baked), 1 again after
    if (!g_clLive) return;
    g_clHeldN = 0;
    __try {
        for (int i = 0; i < g_clSetN; i++) {
            const DWORD lot = ClFindLot(g_clSet[i].id);
            if (lot && CL_RB(lot + 0xBA)) CL_RB(lot + 0xBA) = 0, g_clHeld[g_clHeldN++] = g_clSet[i].id;
        }
    } __except (ClFault(GetExceptionInformation())) {
    }
}
static int ClManifestWrite() {
    ClLot keep[CL_MAX];
    int n = 0;
    for (int i = 0; i < g_clSetN; i++) {
        const DWORD lot = ClFindLot(g_clSet[i].id);
        const int c = lot ? ClLotObjects(lot) : -1;
        if (c == 0 || (c > 0 && (g_clSet[i].flags & CL_FOREIGN))) keep[n++] = g_clSet[i];
    }
    wchar_t dir[MAX_PATH];
    // a save with no empty born lot still writes a 0-lot manifest when the ledger lists this game, so its load never falls back
    // to an older manifest naming lots filled since
    if (!n && (!ClDir(dir) || !ClLedger(false))) return 0;
    if (n && !ClDir(dir)) return -1;
    static char buf[CL_MAX * 64 + MAX_PATH * 3 + 200];
    const int len = ClFormat(buf, sizeof buf, g_clGuid, g_clTicks, g_clSrcSize, g_clSrcTime, g_clSrc[0] ? g_clSrc : L"-", keep, n);
    wchar_t f[MAX_PATH];
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, g_clTicks);
    if (len <= 0 || !ClWriteAll(f, buf, (DWORD)len)) return -1;
    ClLedger(true), ClPrune(dir);
    InterlockedIncrement(&ts3native_clouded.manifestsWritten);
    return n;
}
static void ClSavePost(DWORD result) {
    if (!g_clLive) return;
    int n = 0;
    __try {
        for (int i = 0; i < g_clHeldN; i++) {
            const DWORD lot = ClFindLot(g_clHeld[i]);
            if (lot && !CL_RB(lot + 0xBA)) CL_RB(lot + 0xBA) = 1;
        }
        g_clHeldN = 0;
        n = result == 0 && g_clGuid ? ClManifestWrite() : 0;
    } __except (ClFault(GetExceptionInformation())) {
        n = -99;
    }
    if (n || g_clSetN) Log("clouded: born manifest-%s lots=%d result=%lu clock=%016I64x", n < 0 ? "fail" : result ? "skip" : "written", n, result, g_clTicks);
}

// a load from a save: the manifest of this game and clock time fills the set. -2 = manifests should exist, none usable
static int ClOpenImpl() {
    if (!g_clLive) return -1;
    if (g_clSetN) return g_clSetN;  // a first-visit load: the thunk filled the set
    wchar_t dir[MAX_PATH], pat[MAX_PATH], f[MAX_PATH];
    if (!ClDir(dir)) return -1;
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.*.txt", dir);
    ClU64 best = 0, newest = 0, t = 0;
    bool any = false, exact = false;
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            if (!ClNameTicks(d.cFileName, &t)) continue;
            any = true, newest = t > newest ? t : newest;
            if (t == g_clTicks) exact = true;
            else if (t < g_clTicks && t > best) best = t;
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    if (!any) {
        if (!ClLedger(false)) return 0;  // never had born lots
        Log("clouded: born pages-missing: the ledger lists this game and world, its manifest folder is empty");
        return -2;
    }
    const ClU64 use = ClUse(g_clTicks, exact, best, newest);
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, use);
    DWORD n = 0;
    u8* p = use ? ClReadAll(f, &n) : NULL;
    static ClLot lots[CL_MAX];
    ClU64 gid = 0, tk = 0, size = 0, time = 0, cs = 0, ct = 0;
    wchar_t src[MAX_PATH];
    const int k = p ? ClParse((const char*)p, n, &gid, &tk, &size, &time, src, lots, CL_MAX) : -1;
    free(p);
    const char* why = !use ? "no usable manifest at or before this save's clock time" : k < 0 ? "manifest unreadable" : gid != g_clGuid ? "manifest of another game" : NULL;
    if (why) {
        Log("clouded: born pages-missing %S: %s", ClRel(f), why);
        return -2;
    }
    const int plan = k > 0 ? ClReloadPlan(size, time, ClStat(src, &cs, &ct), cs, ct) : 0;
    if (plan == 1) {  // world file changed or gone (Rodney 2026-12-04): refill from the current file, never leave empty
        if (!ClStat(src, &cs, &ct)) {
            Log("clouded: born refill source %S missing: the lots stay in the set, page-ins refuse (-4) until the world file is back", ClRel(src));
            cs = ct = 0;
        }
        size = cs, time = ct;
    }
    if (k > 0) wcscpy_s(g_clSrc, src), g_clSrcSize = size, g_clSrcTime = time;
    int notEmpty = 0, gone = 0;
    for (int i = 0; i < k; i++) {
        const DWORD lot = ClFindLot(lots[i].id);
        const int c = lot ? ClLotObjects(lot) : -1;
        if (plan == 1) lots[i].flags |= CL_REFILL;
        if (c == 0) lots[i].flags &= ~CL_FOREIGN, g_clSet[g_clSetN++] = lots[i];
        else if (c > 0 && (lots[i].flags & CL_FOREIGN)) g_clSet[g_clSetN++] = lots[i];
        else if (c > 0) notEmpty++;
        else gone++;
    }
    InterlockedIncrement(&ts3native_clouded.manifestsRead);
    Log("clouded: born manifest-read lots=%d of %d (not empty %d, not found %d)%s%s %S", g_clSetN, k, notEmpty, gone, exact ? "" : " nearest earlier",
        plan == 1 ? " world file changed: refill from the current file" : "", ClRel(f));
    return g_clSetN;
}
static int ClQuitImpl() {
    const int n = g_clSetN;
    g_clSetN = 0, g_clReq = 0, g_clSrc[0] = 0, g_clHeldN = 0, g_clSkipFor[0] = 0;
    memset(g_clWhy, 0, sizeof g_clWhy);
    return n;
}

// "born mark" (ts3fixes cloudedborn after a first-visit load): op 0 begin (source of lot id), 1 add row, 2 write the skip list,
// 4 clean every skip list and the manifests of harness games (ledger untouched for other games)
static ClLot g_clMark[CL_MAX];
static int g_clMarkN;
static wchar_t g_clMarkFor[MAX_PATH];
static int ClMarkImpl(int op, ClU64 id, DWORD count, DWORD census, DWORD worth, DWORD flags) {
    if (op == 0) {
        g_clMarkN = 0, g_clMarkFor[0] = 0;
        const DWORD lot = ClFindLot(id);
        return lot && ClSource(lot, g_clMarkFor) ? 0 : -1;  // a save load has no world-file source: no mark
    }
    if (op == 4) {
        wchar_t pat[MAX_PATH], f[MAX_PATH];
        if (!ClRoot()) return -3;
        _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%sskip\\*.txt", g_clRoot);
        int k = 0;
        WIN32_FIND_DATAW d;
        HANDLE h = FindFirstFileW(pat, &d);
        if (h != INVALID_HANDLE_VALUE) {
            do _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%sskip\\%s", g_clRoot, d.cFileName), k += DeleteFileW(f) ? 1 : 0;
            while (FindNextFileW(h, &d));
            FindClose(h);
        }
        g_clSkipFor[0] = 0;
        Log("clouded: born clean skip lists=%d", k);
        return k;
    }
    if (!g_clMarkFor[0]) return -1;
    if (op == 1) {
        if (g_clMarkN >= CL_MAX) return -2;
        g_clMark[g_clMarkN].id = id, g_clMark[g_clMarkN].count = count, g_clMark[g_clMarkN].census = census;
        g_clMark[g_clMarkN].worth = worth, g_clMark[g_clMarkN].flags = flags & CL_VACANT;
        return ++g_clMarkN;
    }
    wchar_t f[MAX_PATH];
    ClU64 size = 0, time = 0;
    if (!ClListPath(g_clMarkFor, f)) return -3;
    if (!ClStat(g_clMarkFor, &size, &time)) return -5;
    static char buf[CL_MAX * 64 + 128];
    int k = _snprintf_s(buf, sizeof buf, _TRUNCATE, "# clouded born-skip 1 size=%I64u time=%016I64x\n# lot id, vanilla objects, class census, lot worth, flags (2 = vacant home)\n", size, time);
    for (int i = 0; i < g_clMarkN && k > 0; i++) {
        const int m = _snprintf_s(buf + k, sizeof buf - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu\n", g_clMark[i].id, g_clMark[i].count, g_clMark[i].census, g_clMark[i].worth, g_clMark[i].flags);
        k = m < 0 ? -1 : k + m;
    }
    const bool ok = k > 0 && ClWriteAll(f, buf, (DWORD)k);
    g_clSkipFor[0] = 0;  // read again at the next load
    Log("clouded: born mark-%s lots=%d %S", ok ? "written" : "fail", g_clMarkN, ClRel(f));
    return ok ? g_clMarkN : -4;
}

// ---- internal calls: Ts3Fixes.CloudedNative (u64 as low, high) ----

static ClU64 ClU(DWORD lo, DWORD hi) { return lo | (ClU64)hi << 32; }
static void ClStr(const void* ms, char* out, size_t cap) {  // EA MonoString {vtable, length, UTF-16 at +8}; non-ASCII -> '_'
    out[0] = 0;
    if (!ms || !Readable(ms, 8)) return;
    const int n = *(const int*)((const u8*)ms + 4);
    if (n < 0 || n > 4096 || !Readable((const u8*)ms + 8, (size_t)n * 2)) return;
    const wchar_t* w = (const wchar_t*)((const u8*)ms + 8);
    size_t i = 0;
    for (; i < (size_t)n && i + 1 < cap; i++) out[i] = w[i] >= 0x20 && w[i] < 0x7F ? (char)w[i] : '_';
    out[i] = 0;
}
static int __cdecl ClIcVersion() { return g_clLive ? CL_VERSION : 0; }
static int __cdecl ClIcCount() { return g_clLive ? g_clSetN : -1; }
static ClU64 __cdecl ClIcId(int i) { return i >= 0 && i < g_clSetN ? g_clSet[i].id : 0; }
static DWORD __cdecl ClIcExpect(DWORD lo, DWORD hi, int what) {
    const int k = ClFind(g_clSet, g_clSetN, ClU(lo, hi));
    return k < 0 ? 0 : what == 3 ? g_clSet[k].flags : what == 2 ? g_clSet[k].worth : what ? g_clSet[k].census : g_clSet[k].count;
}
static int __cdecl ClIcPageIn(DWORD lo, DWORD hi) { CL_GUARDED(ClPageInImpl(ClU(lo, hi))) }
static int __cdecl ClIcDone(DWORD lo, DWORD hi, int rc, int ok) { CL_GUARDED(ClDoneImpl(ClU(lo, hi), rc, ok)) }
static int __cdecl ClIcMark(int op, DWORD lo, DWORD hi, DWORD count, DWORD census, DWORD worth, DWORD flags) { CL_GUARDED(ClMarkImpl(op, ClU(lo, hi), count, census, worth, flags)) }
static void __cdecl ClIcClock(DWORD gLo, DWORD gHi, DWORD tLo, DWORD tHi) { g_clGuid = ClU(gLo, gHi), g_clTicks = ClU(tLo, tHi); }
static int __cdecl ClIcOpen(const void* world, DWORD gLo, DWORD gHi, DWORD tLo, DWORD tHi) {
    ClStr(world, g_clWorld, sizeof g_clWorld);
    ClIcClock(gLo, gHi, tLo, tHi);
    CL_GUARDED(ClOpenImpl())
}
static int __cdecl ClIcQuit() { return ClQuitImpl(); }
static int __cdecl ClIcLotCount(DWORD lo, DWORD hi) {
    const DWORD lot = ClFindLot(ClU(lo, hi));
    return lot ? ClLotObjects(lot) : -1;
}
static void __cdecl ClIcLog(const void* line) {
    char s[512];
    ClStr(line, s, sizeof s);
    Log("%s", s);
}
static bool g_clIcOk;
static void ClRegisterIcs() {
    if (g_clIcOk || !g_asAddIc) return;
    static const struct { const char* name; const void* fn; } kIcs[] = {
        {"Ts3Fixes.CloudedNative::Version", (const void*)ClIcVersion}, {"Ts3Fixes.CloudedNative::Count", (const void*)ClIcCount},
        {"Ts3Fixes.CloudedNative::Id", (const void*)ClIcId},           {"Ts3Fixes.CloudedNative::Expect", (const void*)ClIcExpect},
        {"Ts3Fixes.CloudedNative::PageIn", (const void*)ClIcPageIn},   {"Ts3Fixes.CloudedNative::Done", (const void*)ClIcDone},
        {"Ts3Fixes.CloudedNative::Mark", (const void*)ClIcMark},       {"Ts3Fixes.CloudedNative::Clock", (const void*)ClIcClock},
        {"Ts3Fixes.CloudedNative::Open", (const void*)ClIcOpen},       {"Ts3Fixes.CloudedNative::Quit", (const void*)ClIcQuit},
        {"Ts3Fixes.CloudedNative::LotCount", (const void*)ClIcLotCount}, {"Ts3Fixes.CloudedNative::Log", (const void*)ClIcLog},
    };
    for (const auto& ic : kIcs) g_asAddIc(ic.name, ic.fn);
    g_clIcOk = true;
}
// viewer channel code 38 (unseen.cpp UtViewerMsg): 1 = CloudedNative is registered (ts3fixes calls it only then)
static u8 ClReadyMsg() { return g_clLive && g_clIcOk ? 1 : 0; }

static bool ApplyClouded(const wchar_t* ini) {
    const int on = (int)GetPrivateProfileIntW(L"Clouded", L"Born", 0, ini);
    g_clVerbose = GetPrivateProfileIntW(L"Clouded", L"Verbose", 0, ini) ? 1 : 0;
    const char* why = on != 1                          ? "off (Born=0)"
                      : !ts3native_counters.saveReady  ? "needs [SaveWrite] Enabled=1 (the save manifest rides its save hook)"
                                                       : NULL;
    if (!why) why = ClSwap(CL_SLOT, CL_EA_LOAD, (DWORD)(uintptr_t)ClThunk), g_clLive = !why;
    ts3native_clouded.enabled = g_clLive ? 1 : 0;
    Log("%s clouded: born version %d Born=%d Verbose=%d: %s", g_clLive ? "OK  " : "SKIP", CL_VERSION, on, g_clVerbose,
        g_clLive ? "lot vtable +0x24 slot 0x0106528C 0x00C70320 -> born thunk, read back ok" : why);
    return g_clLive;
}
#else   // EA 1.69 / retail: no table rows for these addresses
struct Ts3nClouded { LONG version, abi, enabled; void *a, *b, *c; LONG n[8]; };
extern "C" __declspec(dllexport) Ts3nClouded ts3native_clouded = {1, 1, 0, NULL, NULL, NULL, {}};
static void ClSavePre() {}
static void ClSavePost(DWORD) {}
static u8 ClReadyMsg() { return 0; }
static bool ApplyClouded(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"Clouded", L"Born", 0, ini)) Log("SKIP clouded: born is Steam 1.67 only (no rows for this build)");
    return false;
}
#endif
