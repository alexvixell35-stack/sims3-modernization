// Phase 7: save timing and the save backup copy off the sim thread (docs/15 phase 7). Included by ts3native.cpp.
//
// Native save = FUN_00AB1030 (thiscall, 3 args), called from IC_LoadSaveManager_SaveGame_Impl at 0x742A95. In order:
//   0xAB10F6 FUN_00AAE950  fill the save info (paths; info+0x430 = "<Saves>\<name>.sims3\<world>.nhd"). The info is a local of
//                          FUN_00AB1030, gone when it returns; its first argument is another struct (or NULL) without this path
//   0xAB12AF FUN_00AAC110  write the game into the working copy package (CurrentGame.sims3), Mono callbacks: sim thread only
//   0xAB134E FUN_00AB0F80  if <world>.nhd exists: back up the old save, i.e. delete <name>.sims3.backup, copy
//                          <name>.sims3 -> <name>.sims3.backup with CopyFileW, FlushFileBuffers every file
//   0xAB1363 FUN_00AB0E80  delete <name>.sims3, copy CurrentGame.sims3 -> <name>.sims3, flush every file
//   0xAB1410 FUN_00AAF5F0  write 1a5tf1l3.dat, flush the save folder again
// The backup step reads only the old save, which nothing writes during the save, so with Mode=1 a worker copies it to a
// temp folder while the sim thread writes the package; at 0xAB134E the sim thread waits for it and renames the temp copy
// to <name>.sims3.backup. The old save must be unchanged (names, sizes, write times) from the job start to that point
// and the copy must match it, else the temp copy is dropped and the game's own backup runs. Nothing is reported earlier
// than before: the game still copies and flushes the new save itself before it returns.
#include <wctype.h>

static const DWORD SAVE_GAME_SITE = TS3A(0x00742A95), SAVE_GAME = TS3A(0x00AB1030);
static const DWORD SAVE_INFO_SITE = TS3A(0x00AB10F6), SAVE_INFO = TS3A(0x00AAE950);
static const DWORD SAVE_WRITE_SITE = TS3A(0x00AB12AF), SAVE_WRITE = TS3A(0x00AAC110);
static const DWORD SAVE_BACKUP_SITE = TS3A(0x00AB134E), SAVE_BACKUP = TS3A(0x00AB0F80);
static const DWORD SAVE_COPY_SITE = TS3A(0x00AB1363), SAVE_COPY = TS3A(0x00AB0E80);
static const DWORD SAVE_FINAL_SITE = TS3A(0x00AB1410), SAVE_FINAL = TS3A(0x00AAF5F0);
static const size_t kInfoNhdPath = 0x430;  // inline wchar_t[520] path buffer in the save info

// thiscall as __fastcall with a dummy edx: same stack layout and callee cleanup. DWORD returns keep eax whole.
typedef DWORD(__fastcall* SaveGameFn)(void* lsm, void* edx, void* desc, int travelSave, int traveling);  // ret 0Ch
typedef DWORD(__fastcall* SaveInfoFn)(void* lsm, void* edx, u8* info, int keepId, int travelSave);      // ret 0Ch
typedef DWORD(__fastcall* SaveWriteFn)(void* lsm, void* edx, void* pkg, int flag);                     // ret 8
typedef DWORD(__fastcall* SaveBackupFn)(void* lsm, void* edx, const wchar_t* name);                    // ret 4
typedef DWORD(__fastcall* SaveCopyFn)(void* lsm, void* edx, const wchar_t* name, int dir);             // ret 8
typedef DWORD(__fastcall* SaveFinalFn)(void* info, void* edx);                                         // ret
static SaveGameFn g_saveGameOrig = (SaveGameFn)(uintptr_t)SAVE_GAME;
static SaveInfoFn g_saveInfoOrig = (SaveInfoFn)(uintptr_t)SAVE_INFO;
static SaveWriteFn g_saveWriteOrig = (SaveWriteFn)(uintptr_t)SAVE_WRITE;
static SaveBackupFn g_saveBackupOrig = (SaveBackupFn)(uintptr_t)SAVE_BACKUP;
static SaveCopyFn g_saveCopyOrig = (SaveCopyFn)(uintptr_t)SAVE_COPY;
static SaveFinalFn g_saveFinalOrig = (SaveFinalFn)(uintptr_t)SAVE_FINAL;

// --- folder helpers (plain Win32, no game code: they run on the worker) ---
static bool Join(wchar_t* out, const wchar_t* dir, const wchar_t* name) {
    return PathFmt(out, MAX_PATH, L"%s\\%s", dir, name);
}
static const wchar_t* Tail(const wchar_t* p) {  // last path part: log lines carry no user folders (docs/188)
    const wchar_t* s = p ? wcsrchr(p, L'\\') : NULL;
    return s ? s + 1 : p;
}
static bool IsDots(const wchar_t* n) { return !wcscmp(n, L".") || !wcscmp(n, L".."); }

static bool RemoveTree(const wchar_t* dir) {
    wchar_t pat[MAX_PATH], p[MAX_PATH];
    WIN32_FIND_DATAW fd;
    if (!Join(pat, dir, L"*")) return false;
    HANDLE h = FindFirstFileW(pat, &fd);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            if (IsDots(fd.cFileName) || !Join(p, dir, fd.cFileName)) continue;
            if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) RemoveTree(p);
            else { SetFileAttributesW(p, FILE_ATTRIBUTE_NORMAL); DeleteFileW(p); }
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }
    RemoveDirectoryW(dir);
    return GetFileAttributesW(dir) == INVALID_FILE_ATTRIBUTES;
}

// Names (relative), sizes and write times of every file and folder under dir, in one hash. False if unreadable.
static bool TreeHash(const wchar_t* dir, u64* h, u64* bytes) {
    wchar_t pat[MAX_PATH], p[MAX_PATH];
    WIN32_FIND_DATAW fd;
    if (!Join(pat, dir, L"*")) return false;
    HANDLE f = FindFirstFileW(pat, &fd);
    if (f == INVALID_HANDLE_VALUE) return false;
    bool ok = true;
    do {
        if (IsDots(fd.cFileName)) continue;
        for (const wchar_t* c = fd.cFileName; *c; c++) *h = Fnv(*h, towlower(*c));
        const bool isDir = (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
        *h = Fnv(*h, isDir ? 0xD1D1D1D1u : 0xF1F1F1F1u);
        if (isDir) ok = Join(p, dir, fd.cFileName) && TreeHash(p, h, bytes) && ok;
        else {
            *h = Fnv(Fnv(Fnv(Fnv(*h, fd.nFileSizeLow), fd.nFileSizeHigh), fd.ftLastWriteTime.dwLowDateTime), fd.ftLastWriteTime.dwHighDateTime);
            *bytes += ((u64)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
        }
    } while (FindNextFileW(f, &fd));
    FindClose(f);
    return ok;
}

static bool FlushPath(const wchar_t* path) {  // as the game's FUN_00AAF4B0 does it per file
    HANDLE h = CreateFileW(path, GENERIC_WRITE, 0, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    const bool ok = FlushFileBuffers(h) != 0;
    CloseHandle(h);
    return ok;
}

static volatile LONG g_sjFiles, g_sjKb;  // the backup worker's copy so far (read by the [UserDiag] save watchdog)

static bool SameSize(const wchar_t* a, const wchar_t* b) {
    WIN32_FILE_ATTRIBUTE_DATA x, y;
    return GetFileAttributesExW(a, GetFileExInfoStandard, &x) && GetFileAttributesExW(b, GetFileExInfoStandard, &y) &&
           x.nFileSizeLow == y.nFileSizeLow && x.nFileSizeHigh == y.nFileSizeHigh;
}

// CopyFileW keeps the write time, so a good copy hashes like its source.
static bool CopyTree(const wchar_t* src, const wchar_t* dst) {
    wchar_t pat[MAX_PATH], s[MAX_PATH], d[MAX_PATH];
    WIN32_FIND_DATAW fd;
    if (!CreateDirectoryW(dst, NULL) || !Join(pat, src, L"*")) return false;
    HANDLE h = FindFirstFileW(pat, &fd);
    if (h == INVALID_HANDLE_VALUE) return false;
    bool ok = true;
    do {
        if (IsDots(fd.cFileName)) continue;
        if (!Join(s, src, fd.cFileName) || !Join(d, dst, fd.cFileName)) { ok = false; break; }
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) ok = CopyTree(s, d);
        else {
            ok = CopyFileW(s, d, TRUE) && FlushPath(d) && SameSize(s, d);
            InterlockedIncrement(&g_sjFiles);  // [UserDiag] watchdog progress
            InterlockedExchangeAdd(&g_sjKb, (LONG)((((u64)fd.nFileSizeHigh << 32) | fd.nFileSizeLow) >> 10));
        }
    } while (ok && FindNextFileW(h, &fd));
    if (ok) ok = GetLastError() == ERROR_NO_MORE_FILES;  // a listing that broke off is not a whole copy
    FindClose(h);
    return ok;
}

// --- the backup job ---
struct SaveJob {
    wchar_t src[MAX_PATH], bak[MAX_PATH], tmp[MAX_PATH];
    u64 hash, bytes;     // the old save at job start
    HANDLE thread;
    volatile LONG ok;    // worker result: 1 = tmp is a flushed copy of src and src did not change meanwhile
    LONG us;
};
static SaveJob g_sj;
static bool g_sjActive;  // only the saving thread touches it (the save is synchronous)
// Phase times in us, -1 = not timed this save (the step was not reached or its hook is not installed). job: 0 none,
// 1 promoted, -1 fallback. writeHow: how `write` was measured (SaveWriteText). gateIn: entry of Save_WritePackage 0xAAC110
// seen by the [RouteGate] Sites stub (rtsites.cpp, RT_SAVE), spanEnd: entry of the first step after the write (backup, copy
// or final), both since t0; with Apex owning the call 0xAB12AF (docs/148 §7a) the write is the span between them.
struct SaveTimes { LARGE_INTEGER t0; LONG infoEnd, write, backup, copy, final, wait, gateIn, spanEnd; int job; char writeHow; };
enum { SW_NONE, SW_CALL, SW_GATE, SW_INFO };
static SaveTimes g_st;
static volatile LONG g_saveTid;  // thread inside SaveGameHook, 0 = no save running
static int g_swTravel = -1;  // the last save's flags (1 travel save, 2 traveling), -1 none seen; castrim.cpp's inventory check logs it

static void SaveTimesReset() {
    memset(&g_st, 0, sizeof(g_st));
    g_st.infoEnd = g_st.write = g_st.backup = g_st.copy = g_st.final = g_st.gateIn = g_st.spanEnd = -1;
}

// rtsites.cpp RT_SAVE entry: the first Save_WritePackage entry on the saving thread during a save
static void SaveGateEnter(DWORD tid) {
    if (g_saveTid && (DWORD)g_saveTid == tid && g_st.gateIn < 0) {
        g_st.gateIn = UsSince(g_st.t0);
        UdPhase("write: route gate (deferred footprints, running route job), header");
    }
}
static void SaveSpanEnd() {  // entry of backup, copy or final: the package write is over
    if (g_st.spanEnd < 0) g_st.spanEnd = UsSince(g_st.t0);
}

// 1 = the last save through our hooks entered neither backup, copy nor final, so the save folder and .backup are as before
// (those steps delete before they copy). 0 = entered, or the hooks are not in and nobody knows. ic PageInCost(101).
static inline int SaveNotReplaced() { return ts3native_counters.saveReady && g_st.spanEnd < 0; }

// Fills write/writeHow when the call hook did not time it: gate entry (else end of the info step) to the next step's entry.
// The info span also holds what runs before the call (Apex Room to Save's preparation when it owns 0xAB12AF).
static void SaveWriteResolve(SaveTimes& t) {
    if (t.writeHow == SW_CALL || t.spanEnd < 0) return;
    if (t.gateIn >= 0 && t.spanEnd >= t.gateIn) { t.write = t.spanEnd - t.gateIn; t.writeHow = SW_GATE; }
    else if (t.infoEnd >= 0 && t.spanEnd >= t.infoEnd) { t.write = t.spanEnd - t.infoEnd; t.writeHow = SW_INFO; }
}

static const char* SavePhaseText(char* b, size_t n, LONG us) {  // "12" ms, or "not measured"
    if (us < 0) return "not measured";
    SFmt(b, n, "%ld", us / 1000);
    return b;
}
// "3000 (call)" timed at 0xAB12AF; "~15000 (gate span)" / "~15000 (info span)" from the entries around it; "not measured"
static const char* SaveWriteText(char* b, size_t n, const SaveTimes& t) {
    if (t.write < 0 || t.writeHow == SW_NONE) return "not measured";
    if (t.writeHow == SW_CALL) SFmt(b, n, "%ld (call)", t.write / 1000);
    else SFmt(b, n, "~%ld (%s span)", t.write / 1000, t.writeHow == SW_GATE ? "gate" : "info");
    return b;
}

static bool TreeHashOf(const wchar_t* dir, u64* h, u64* bytes) {
    *h = 0xCBF29CE484222325ull;
    *bytes = 0;
    return TreeHash(dir, h, bytes);
}

static DWORD WINAPI SaveJobMain(LPVOID) {
    CeRec(CE_SAVE, 0);  // docs/186 §8
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    u64 h1, b1, h2, b2;
    bool ok = (GetFileAttributesW(g_sj.tmp) == INVALID_FILE_ATTRIBUTES || RemoveTree(g_sj.tmp)) && CopyTree(g_sj.src, g_sj.tmp) &&
              TreeHashOf(g_sj.src, &h1, &b1) && h1 == g_sj.hash && b1 == g_sj.bytes &&
              TreeHashOf(g_sj.tmp, &h2, &b2) && h2 == g_sj.hash && b2 == g_sj.bytes;
    g_sj.us = UsSince(t0);
    InterlockedExchange(&g_sj.ok, ok ? 1 : 0);
    CeRec(CE_SAVE, 1, ok);
    return 0;
}

static bool EndsWithI(const wchar_t* s, const wchar_t* tail) {
    const size_t n = wcslen(s), m = wcslen(tail);
    return n >= m && !_wcsicmp(s + n - m, tail);
}

static void CutLast(wchar_t* path) {  // "a\b\c" -> "a\b"
    wchar_t* sl = wcsrchr(path, L'\\');
    if (sl) *sl = 0; else *path = 0;
}

// Paths from the save info; false (no job) unless they look exactly as expected.
static bool SaveJobPaths(const u8* info) {
    const wchar_t* nhd = (const wchar_t*)(info + kInfoNhdPath);
    if (!Readable(nhd, 520 * sizeof(wchar_t))) return false;
    const size_t n = wcsnlen(nhd, 520);
    if (n == 0 || n >= MAX_PATH || !EndsWithI(nhd, L".nhd")) return false;
    DWORD a = GetFileAttributesW(nhd);
    if (a == INVALID_FILE_ATTRIBUTES || (a & FILE_ATTRIBUTE_DIRECTORY)) return false;  // no old save: the game skips the backup too
    WCpy(g_sj.src, nhd);
    CutLast(g_sj.src);  // <Saves>\<name>.sims3
    wchar_t user[MAX_PATH];
    WCpy(user, g_sj.src);
    CutLast(user);  // <Saves>
    if (!EndsWithI(g_sj.src, L".sims3") || !EndsWithI(user, L"\\Saves")) return false;
    CutLast(user);  // the TS3 user folder: same volume as Saves (rename works), not listed as a save
    return PathFmt(g_sj.bak, L"%s.backup", g_sj.src) && Join(g_sj.tmp, user, L"ts3native-backup.tmp");
}

static void SaveJobDiscard() {  // wait for the worker and drop its copy
    if (!g_sjActive) return;
    UdWait("the backup worker (copy not used)");
    WaitForSingleObject(g_sj.thread, INFINITE);
    UdWait(NULL);
    CloseHandle(g_sj.thread);
    g_sjActive = false;
    RemoveTree(g_sj.tmp);
}

static void SaveJobStart(const u8* info) {
    SaveJobDiscard();
    if (!SaveJobPaths(info) || !TreeHashOf(g_sj.src, &g_sj.hash, &g_sj.bytes)) return;
    g_sj.ok = 0;
    g_sjFiles = g_sjKb = 0;
    g_sj.thread = CreateThread(NULL, 256 * 1024, SaveJobMain, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL);
    if (!g_sj.thread) return;
    g_sjActive = true;
    InterlockedIncrement(&ts3native_counters.saveJobs);
}

// The game's backup step, done with the worker's copy. False = nothing promoted; the caller runs the game's own step.
static bool SaveJobPromote(const wchar_t* name) {
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    UdWait("the backup worker's copy of the old save");
    WaitForSingleObject(g_sj.thread, INFINITE);
    UdWait(NULL);
    g_st.wait = UsSince(t0);
    CloseHandle(g_sj.thread);
    g_sjActive = false;
    // The game's step works on <Saves>\<name> (+ ".sims3"); ours must be the same folder.
    const wchar_t* last = wcsrchr(g_sj.src, L'\\');
    wchar_t want[MAX_PATH];
    bool same = last && name && Readable(name, MAX_PATH * sizeof(wchar_t)) && wcsnlen(name, MAX_PATH) < MAX_PATH - 8 &&
                (!_wcsicmp(last + 1, name) || (PathFmt(want, L"%s.sims3", name) && !_wcsicmp(last + 1, want)));
    u64 h, b;
    if (!g_sj.ok || !same || !TreeHashOf(g_sj.src, &h, &b) || h != g_sj.hash || b != g_sj.bytes) {
        Log("save backup: worker copy not used (ok %ld, same folder %d), game copies", g_sj.ok, same);
        RemoveTree(g_sj.tmp);
        return false;
    }
    // As FUN_00AAFC50: a file in the way is deleted; a folder is removed with up to 10 tries 500 ms apart.
    DWORD a = GetFileAttributesW(g_sj.bak);
    if (a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY)) DeleteFileW(g_sj.bak);
    for (int i = 0; i < 10 && GetFileAttributesW(g_sj.bak) != INVALID_FILE_ATTRIBUTES; i++)
        if (!RemoveTree(g_sj.bak) && i < 9) Sleep(500);
    CeRec(CE_SAVE, 4);
    if (GetFileAttributesW(g_sj.bak) != INVALID_FILE_ATTRIBUTES || !MoveFileExW(g_sj.tmp, g_sj.bak, MOVEFILE_WRITE_THROUGH)) {
        Log("save backup: rename to %ls failed (err %lu), game copies", Tail(g_sj.bak), GetLastError());
        RemoveTree(g_sj.tmp);
        return false;
    }
    return true;
}

// --- [SaveFlush]: the flushes of steps 9 and 11 on a worker (docs/15 phase 10) ---
// FUN_00AAF4B0 (cdecl, path) opens every file under path and calls FlushFileBuffers. Step 9's copy (call at 0xAAFD8A in
// FUN_00AAFC50) and step 11 (call at 0xAAF737 in FUN_00AAF5F0) flush the new save. With flushMode 1 those two calls only
// record the path while the save runs; after FUN_00AB1030 returns, a worker replays them in the same order. The bytes are
// already written (in the OS file cache) when the game reports success, so a game crash loses nothing; only an OS crash or
// power loss before the worker is done can (the .backup was flushed before, at step 8). The next save (and travel) and
// the load copy (0xAB16ED, FUN_00AB0E80 dir 1) wait for the worker first, so the game never deletes or copies a save
// folder the worker still has open.
static const DWORD SAVE_FLUSH = TS3A(0x00AAF4B0), SAVE_FLUSH_COPY_SITE = TS3A(0x00AAFD8A), SAVE_FLUSH_FINAL_SITE = TS3A(0x00AAF737);
static const DWORD LOAD_COPY_SITE = TS3A(0x00AB16ED);
typedef void(__cdecl* SaveFlushFn)(const wchar_t* path);
static SaveFlushFn g_saveFlushOrig = (SaveFlushFn)(uintptr_t)SAVE_FLUSH;
static SaveCopyFn g_loadCopyOrig = (SaveCopyFn)(uintptr_t)SAVE_COPY;
struct FlushJob { wchar_t path[8][MAX_PATH]; int n; HANDLE thread; LONG files, fails, us; DWORD tid; bool defer; };
static FlushJob g_fj;

static void __cdecl SaveFlushHook(const wchar_t* path) {
    FlushJob& f = g_fj;
    if (f.defer && f.tid == GetCurrentThreadId() && f.n < 8 && path && wcsnlen(path, MAX_PATH) < MAX_PATH) {
        WCpy(f.path[f.n++], path);
        InterlockedIncrement(&ts3native_counters.flushDeferred);
        return;
    }
    g_saveFlushOrig(path);
}

static void FlushFail(const wchar_t* path, const char* step) {  // worker thread; first few per save only
    if (g_fj.fails++ < 4) Log("save flush FAIL %s (err %lu): %ls", step, GetLastError(), Tail(path));
}

static void FlushTree(const wchar_t* path) {  // as FUN_00AAF4B0, but shared so readers are not refused
    FlushJob& f = g_fj;
    const DWORD a = GetFileAttributesW(path);
    if (a == INVALID_FILE_ATTRIBUTES) { FlushFail(path, "attributes"); return; }
    if (!(a & FILE_ATTRIBUTE_DIRECTORY)) {
        HANDLE h = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
        // Meta.data is briefly held without write sharing right after the save (err 32, Sunset Valley 2026-10-15): retry
        for (int i = 0; i < 10 && h == INVALID_HANDLE_VALUE && GetLastError() == ERROR_SHARING_VIOLATION; i++) {
            Sleep(50);
            h = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
        }
        if (h == INVALID_HANDLE_VALUE) { FlushFail(path, "open"); return; }
        const bool ok = FlushFileBuffers(h) != 0;
        if (!ok) FlushFail(path, "flush");
        CloseHandle(h);
        if (ok) f.files++;
        return;
    }
    wchar_t pat[MAX_PATH], p[MAX_PATH];
    WIN32_FIND_DATAW fd;
    if (!Join(pat, path, L"*")) { FlushFail(path, "path too long"); return; }
    HANDLE h = FindFirstFileW(pat, &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        if (IsDots(fd.cFileName)) continue;
        if (Join(p, path, fd.cFileName)) FlushTree(p);
        else FlushFail(path, "child path too long");  // docs/323: counted in fails, not flushed
    } while (FindNextFileW(h, &fd));
    FindClose(h);
}

static DWORD WINAPI FlushMain(LPVOID) {
    FlushJob& f = g_fj;
    CeRec(CE_SAVE, 2);  // docs/186 §8
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    for (int i = 0; i < f.n; i++) FlushTree(f.path[i]);
    f.us = UsSince(t0);
    Ts3nCounters& k = ts3native_counters;
    k.flushLastMs = f.us / 1000;
    k.flushFails += f.fails;
    CeRec(CE_SAVE, 3, (DWORD)f.files);
    Log("save flush: %d calls, %ld files flushed on the worker, %ld fails, %ld ms", f.n, f.files, f.fails, f.us / 1000);
    return 0;
}

static void FlushWait() {  // sim thread: before anything that deletes, copies or rewrites a save folder
    FlushJob& f = g_fj;
    if (!f.thread) return;
    if (WaitForSingleObject(f.thread, 0) == WAIT_TIMEOUT) {
        LARGE_INTEGER t0;
        QueryPerformanceCounter(&t0);
        UdWait("the previous save's flush worker");
        WaitForSingleObject(f.thread, INFINITE);
        UdWait(NULL);
        Ts3nCounters& k = ts3native_counters;
        InterlockedIncrement(&k.flushWaits);
        k.flushWaitMs += UsSince(t0) / 1000;
    }
    CloseHandle(f.thread);
    f.thread = NULL;
}

static void FlushStart() {  // sim thread, after the save returned
    FlushJob& f = g_fj;
    f.defer = false;
    if (!f.n) return;
    f.files = f.fails = 0;
    f.thread = CreateThread(NULL, 256 * 1024, FlushMain, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL);
    if (f.thread) { InterlockedIncrement(&ts3native_counters.flushJobs); return; }
    for (int i = 0; i < f.n; i++) g_saveFlushOrig(f.path[i]);  // no thread: the game's flushes, here, as before
    f.n = 0;
}

static DWORD __fastcall LoadCopyHook(void* lsm, void*, const wchar_t* name, int dir) {
    FlushWait();
    SlimWait();  // [SaveSlim]: the worker may still rewrite this save folder
    return g_loadCopyOrig(lsm, NULL, name, dir);
}

// --- call-site hooks (sim thread) ---
static void ClSavePost(DWORD result, const wchar_t* nhd);  // clouded.cpp: born manifest sidecar after a save that worked (result 0); nhd = the saved world file or NULL
static bool ClSaveInfo(const wchar_t* nhd, bool travel);  // clouded.cpp: this save's born manifest, before the save writes; true = refuse the save
static int RkSaveBackstop(bool travel);  // clouded-recskip-ops.inl
static void RkCopied();
static void ClSavePre();          // clouded.cpp: born lots hold their imposter-dirty byte for the save
// The file whose mark the defer list gets (docs/370 sec. 233). A travel save only writes the working copy (docs/15 "Where a save goes",
// step 7) and leaves the old save file: no mark, so its list never matches a load.
// mutant: ["a travel save marks the old file", "return ((travel & 1) || !nhd || !nhd[0]) ? NULL : nhd;", "return (!nhd || !nhd[0]) ? NULL : nhd;"]
// mutant: ["no save marks its file", "return ((travel & 1) || !nhd || !nhd[0]) ? NULL : nhd;", "return NULL;"]
// travel = g_swTravel: bit 1 = the call's travelSave argument (a real travel save, the same flag SaveInfoHook uses); bit 2 = the `traveling`
// argument, which is GameStates.HasTravelData, a persisted static that stays set in any save after a trip (docs/204): ordinary saves
// carry it, so it must never decide the mark (Dalexlol, public PR 1084: no save got its mark, "mark-us=0", the reload deferred 0).
// mutant: ["the traveling word blocks the mark", "return ((travel & 1) || !nhd || !nhd[0]) ? NULL : nhd;", "return (travel || !nhd || !nhd[0]) ? NULL : nhd;"]
static const wchar_t* SwMarkFile(int travel, const wchar_t* nhd) { return ((travel & 1) || !nhd || !nhd[0]) ? NULL : nhd; }
// The running save's world file: copied at the info step, the only hook that sees it. Never a file of an earlier save.
// mutant: ["the path of an earlier save stays at the start", "g_swNhd[0] = 0;  // no path yet", ""]
// mutant: ["the path stays after the save", "g_swNhd[0] = 0;  // used", ""]
// mutant: ["the path is not noted", "if (r == 0) SwNoteNhd(info);", ""]
// mutant: ["the path of a failed info step is used", "if (r == 0) SwNoteNhd(info);", "SwNoteNhd(info);"]
// mutant: ["any file is marked", " && EndsWithI(nhd, L\".nhd\")) WCpy(g_swNhd, nhd);", ") WCpy(g_swNhd, nhd);"]
// mutant: ["the noted path is not passed on", "SwMarkFile(g_swTravel, g_swNhd)", "SwMarkFile(g_swTravel, NULL)"]
// mutant: ["an empty path counts as a path", "return ((travel & 1) || !nhd || !nhd[0]) ? NULL : nhd;", "return ((travel & 1) || !nhd) ? NULL : nhd;"]
// mutant: ["the path is read from the caller's struct", "SwMarkFile(g_swTravel, g_swNhd)", "SwMarkFile(g_swTravel, (const wchar_t*)((const u8*)desc + kInfoNhdPath))"]
static wchar_t g_swNhd[MAX_PATH];
// docs/2016: the file the last save wrote, for the mark of the household things list (clouded.cpp ClSavedMark). A save that
// runs, failed or was a travel save leaves none.
// mutant: ["a failed save counts as written", "if (r == 0 && done) WCpy(g_swDone, done);", "if (done) WCpy(g_swDone, done);"]
// mutant: ["the file of an earlier save stays", "g_swDone[0] = 0;  // none yet", ""]
static wchar_t g_swDone[MAX_PATH];
static void SwNoteNhd(const u8* info) {
    const wchar_t* nhd = (const wchar_t*)(info + kInfoNhdPath);
    if (Readable(nhd, 520 * sizeof(wchar_t)) && wcsnlen(nhd, 520) < MAX_PATH && EndsWithI(nhd, L".nhd")) WCpy(g_swNhd, nhd);
}
// --- a half-written target (docs/handoff/save-keep-old-1228.md): marked beside Saves before the copy of the new save, gone once a
// save works. While it stands the target is junk: never copied, backed up or named in a notice. hash 0 = the copy was cut off, old =
// the target's names, sizes and times before it
struct SwHalfMark { u64 hash, old; wchar_t good[MAX_PATH]; };  // good = the folder name of the .keep copy, "" = still .backup
static bool SwHalfPath(const wchar_t* dir, wchar_t (&mark)[MAX_PATH]) {
    wchar_t user[MAX_PATH];
    WCpy(user, dir);
    CutLast(user);
    CutLast(user);
    const wchar_t* name = wcsrchr(dir, L'\\');
    return name && PathFmt(mark, L"%s\\ts3native-half-%s", user, name + 1);
}
static bool SwHalfRead(const wchar_t* dir, SwHalfMark* m) {
    wchar_t mark[MAX_PATH];
    memset(m, 0, sizeof(*m));
    if (!SwHalfPath(dir, mark)) return false;
    const HANDLE h = CreateFileW(mark, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD n;
    if (!ReadFile(h, m, sizeof(*m), &n, NULL) || n != sizeof(*m)) memset(m, 0, sizeof(*m));
    m->good[MAX_PATH - 1] = 0;
    CloseHandle(h);
    return true;
}
static void SwHalfWrite(const wchar_t* dir, const SwHalfMark& m) {
    wchar_t mark[MAX_PATH];
    const HANDLE h = SwHalfPath(dir, mark) ? CreateFileW(mark, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_FLAG_WRITE_THROUGH, NULL) : INVALID_HANDLE_VALUE;
    DWORD n = 0;
    if (h == INVALID_HANDLE_VALUE || !WriteFile(h, &m, sizeof(m), &n, NULL)) Log("save keep: WARNING, %ls could not be marked as being written", Tail(dir));
    if (h != INVALID_HANDLE_VALUE) CloseHandle(h);
}
// a scanner that holds a file in .part fails the rename for a moment: the rename alone is tried again, for 2 s at most
// mutant: ["the rename is tried once", "if (i == 20 ||", "if (true ||"]
static bool SwRename(const wchar_t* part, const wchar_t* dst) {
    for (int i = 0;; i++) {
        if (MoveFileExW(part, dst, MOVEFILE_WRITE_THROUGH)) return true;
        const DWORD e = GetLastError();
        if (i == 20 || (e != ERROR_SHARING_VIOLATION && e != ERROR_ACCESS_DENIED && e != ERROR_LOCK_VIOLATION)) return false;
        Sleep(100);
    }
}
static bool SwSame(const wchar_t* a, const wchar_t* b);
// The target holds the same files and bytes as .backup or one of the .keep copies
static bool SwEqualsKept(const wchar_t* dir) {
    wchar_t pat[MAX_PATH], saves[MAX_PATH], p[MAX_PATH];
    WIN32_FIND_DATAW d;
    WCpy(saves, dir);
    CutLast(saves);
    if (PathFmt(p, L"%s.backup", dir) && SwSame(dir, p)) return true;
    const HANDLE f = PathFmt(pat, L"%s.keep-*", dir) ? FindFirstFileW(pat, &d) : INVALID_HANDLE_VALUE;
    if (f == INVALID_HANDLE_VALUE) return false;
    bool same = false;
    do same = !EndsWithI(d.cFileName, L".part") && Join(p, saves, d.cFileName) && SwSame(dir, p);
    while (!same && FindNextFileW(f, &d));
    FindClose(f);
    return same;
}
// false too when someone has changed the target since (a kept copy renamed back over it). After a cut off copy a change proves nothing,
// so there the target has to be what it was before the copy, or equal to a kept copy
static bool SwHalf(const wchar_t* dir, SwHalfMark* m) {
    u64 h, bytes;
    if (!SwHalfRead(dir, m)) return false;
    const bool read = TreeHashOf(dir, &h, &bytes);
    if (m->hash) return read && h == m->hash;
    return !(read && h == m->old) && !SwEqualsKept(dir);
}
// A cut off target may still be something the player put there: copied aside, never named as the earlier save
static void SwUnsure(const wchar_t* dir, const SwHalfMark& m) {
    wchar_t dst[MAX_PATH], part[MAX_PATH];
    SYSTEMTIME t;
    GetSystemTime(&t);
    if (m.hash || GetFileAttributesW(dir) == INVALID_FILE_ATTRIBUTES) return;
    if (!PathFmt(dst, L"%s.unsure-%04u%02u%02u-%02u%02u%02u", dir, t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond)) return;
    if (GetFileAttributesW(dst) != INVALID_FILE_ATTRIBUTES || !PathFmt(part, L"%s.part", dst)) return;
    RemoveTree(part);
    const bool ok = CopyTree(dir, part) && SwRename(part, dst);
    if (!ok) RemoveTree(part);
    // no room, a path too long: the target itself is renamed (needs no space), an empty folder left in its place
    const bool moved = !ok && SwRename(dir, dst);
    if (moved) CreateDirectoryW(dir, NULL);
    Log("save keep: half written target %s %ls (err %lu)", ok ? "copied aside to" : moved ? "renamed to" : "could NOT be copied or renamed to", Tail(dst), ok || moved ? 0 : GetLastError());
}
// Review F1 of bugfix/saveload-resave (Rodney: warn, make a full copy of the save, then save). Before a save writes a lot as it is (a
// short lot refused once, a lot without its saved scripts after its last try), ts3fixes arms this for that one save (ClIcCarry op 12):
// the info step copies the old save <name>.sims3 whole to <name>.sims3.keep-<UTC time>, next to it, before anything is written. The
// copy is never deleted or rotated. Result (op 13): 1 copied, 2 no old save of that name (Save As: the file loaded stays as it was),
// -1 failed, 0 not reached (no info step, or the info step failed and nothing is written). A travel save copies too: it writes only
// the working copy, which the next save after the trip writes over the save file (review F4). A travel save's info step does NOT hold
// the save's path: with travelSave set, 0xAB10F6 -> 0xAAE950 skips the Saves-path helper 0xAAB430 and takes the user folder plus a fixed
// name from [0x1182DDC] (CurrentGame.sims3 [inferred]). ts3fixes names the save first (CloudedNative.KeepFrom); the copy takes
// Saves\<that name> in the first folder above the working file that has it. No name, a bad one or no such save: -1, never "copied".
// mutant: ["the armed copy is not made", "if (g_swKeepArm) {", "if (false) {"]
// mutant: ["a failed info step copies", "g_swKeepRes = r == 0 ?", "g_swKeepRes = true ?"]
// mutant: ["the arm stays for the next save", "g_swKeepArm = 0, g_swKeepStrict = 0;  // this save only", "g_swKeepStrict = 0;  // this save only"]
// mutant: ["a copy over an earlier one", "if (GetFileAttributesW(dst) == INVALID_FILE_ATTRIBUTES) break;", "break;"]
// mutant: ["an earlier copy counts unread", "if (!move) if (SwSame(src, dst)) return ClSrcMoved(src, dst), 1;", "if (!move) return 1;"]
// mutant: ["a travel save copies the working folder", "if (travel) {", "if (travel && !nhd) {"]
// mutant: ["a travel name may leave Saves", "&& !wcspbrk(n, L\"\\\\/:*?\\\"<>|\")", ""]
// mutant: ["the trip's name stays for the next save", "g_swKeepName[0] = 0;  // and its name", "// and its name"]
// mutant: ["a size mismatch logs a stale error", "if (sizeBad) Log(", "if (false) Log("]
// mutant: ["a half copy stays", "if (!ok && dir) RemoveTree(part);", "if (false) RemoveTree(part);"]
// mutant: ["a copy cut off by a crash has the final name", "if (!PathFmt(part, L\"%s.part\", dst)) return -1;", "WCpy(part, dst);"]
// mutant: ["no old save counts as copied", "if (a == INVALID_FILE_ATTRIBUTES) return 2;", "if (a == INVALID_FILE_ATTRIBUTES) return 1;"]
// mutant: ["armed with the info call taken over", "if (!SwInfoHookLive()) return 0;", ""]
// mutant: ["armed with the info call gone", "p[0] == 0xE8 &&", ""]
// mutant: ["armed without the save hooks", "if (!ts3native_counters.saveReady) return 0;", ""]
// Strict (docs/370 sec. 57.10, docs/51): ts3fixes arms with strict = 1 for every save EA can refuse. A copy that FAILS (-1) then fails the info
// step (SW_KEEP_REFUSED). EA's 0xAB10FF jumps to 0xAB1150 on any non-zero answer: both save infos are destroyed and the code is returned,
// before the package write, the backup and the copy into place. Nothing is written, the old save stays whole, the next save tries again.
// Strict 0 (a travel save, a town move that cannot be stopped): the save is written and the player is told.
// Armed with result 0: nothing was written in stock code (every exit before the info call returns non-zero); a write with 0 needs another mod displacing our 0xAB10F6 hook.
// mutant: ["a failed strict copy is written", "if (g_swKeepStrict && g_swKeepRes == -1) {", "if (false) {"]
// mutant: ["a failed copy refuses with strict off", "g_swKeepStrict = strict;", "g_swKeepStrict = strict ? strict : 1;"]
// mutant: ["the refusal is not counted", "g_swKeepRefused++;", ""]
// Strict 2 = copy only: the info step is refused after the copy, whatever its result, so this save writes nothing. Op 12 answers 2 for it (an
// older native answers 1 and would write), op 13 also ends a copy-only request that no save has used. It has no time limit: a request
// that ran out would let the save be written.
// mutant: ["a copy-only save is written", "if (r == 0 && g_swKeepStrict == 2) {", "if (false) {"]
// mutant: ["copy only answers as the plain arm", "return strict == 2 ? 2 : 1;", "return 1;"]
// mutant: ["an unused copy-only request stays", "if (strict == 1 || g_swKeepStrict == 2)", "if (strict == 1)"]
// mutant: ["a disarm keeps the arm", "if (strict == 1 || g_swKeepStrict == 2)", "if (g_swKeepStrict == 2)"]
// mutant: ["a disarm keeps the trip's name", "if (strict == 1) g_swKeepName[0] = 0;", ""]
// mutant: ["an unreadable old save counts as none", "if (a == INVALID_FILE_ATTRIBUTES && GetLastError() != ERROR_FILE_NOT_FOUND && GetLastError() != ERROR_PATH_NOT_FOUND) return -1;", ""]
static int g_swKeepArm, g_swKeepRes, g_swKeepStrict, g_swKeepRefused;
static bool g_swAsidePending, g_swAsideOwn;  // docs/12392 §3: the old save is renamed in SaveBackupHook, not before the package write
static int g_swRkRes;  // 3 / -2 of the arm only the backstop made: no op 12 caller reads op 13 for it, ts3fixes asks op 28
static wchar_t g_swKeepDst[MAX_PATH], g_swKeepOnly[MAX_PATH];  // the last copy's path; the last copy-only one (ClIcCarry op 17)
// mutant: ["a deleted copy still counts", "return g_swKeepOnly[0] && GetFileAttributesW(g_swKeepOnly) != INVALID_FILE_ATTRIBUTES ? 1 : 2;", "return 1;"]
// mutant: ["a plain copy counts as the copy-only one", "if (g_swKeepStrict == 2 && g_swKeepRes == 1) WCpy(g_swKeepOnly, g_swKeepDst);", "WCpy(g_swKeepOnly, g_swKeepDst);"]
#define SW_KEEP_REFUSED 11  // the code ts3fixes' save guard returns for a refused save
static wchar_t g_swKeepName[MAX_PATH];  // "<name>.sims3" for a travel save's copy, from ts3fixes; cleared with the arm
static bool SwKeepNameOk(const wchar_t* n) {  // one file name, inside Saves
    return wcslen(n) > 6 && EndsWithI(n, L".sims3") && !wcspbrk(n, L"\\/:*?\"<>|");
}
static bool SwTripSource(const wchar_t* nhd, wchar_t (&src)[MAX_PATH]) {
    const wchar_t* n = g_swKeepName;
    if (!SwKeepNameOk(n)) return false;
    wchar_t up[MAX_PATH];
    WCpy(up, nhd);
    for (int i = 0; i < 3 && wcschr(up, L'\\'); i++) {
        CutLast(up);
        if (PathFmt(src, L"%s\\Saves\\%s", up, n) && GetFileAttributesW(src) != INVALID_FILE_ATTRIBUTES) return true;
    }
    return false;
}
// Is b a whole copy of a (file or folder)? Every file of a with the same bytes in b; anything unreadable is "no"
static int SwEntries(const wchar_t* dir) {
    wchar_t p[MAX_PATH];
    WIN32_FIND_DATAW d;
    const HANDLE h = PathFmt(p, L"%s\\*", dir) ? FindFirstFileW(p, &d) : INVALID_HANDLE_VALUE;
    if (h == INVALID_HANDLE_VALUE) return -1;
    int n = 0;
    do n += wcscmp(d.cFileName, L".") && wcscmp(d.cFileName, L"..");
    while (FindNextFileW(h, &d));
    if (GetLastError() != ERROR_NO_MORE_FILES) n = -1;  // not all of it seen: never "empty"
    FindClose(h);
    return n;
}
// same files and same bytes, nothing extra on either side
static bool SwSame(const wchar_t* a, const wchar_t* b) {
    const DWORD at = GetFileAttributesW(a), bt = GetFileAttributesW(b);
    if (at == INVALID_FILE_ATTRIBUTES || bt == INVALID_FILE_ATTRIBUTES || (at & FILE_ATTRIBUTE_DIRECTORY) != (bt & FILE_ATTRIBUTE_DIRECTORY)) return false;
    if (at & FILE_ATTRIBUTE_DIRECTORY) {
        wchar_t p[MAX_PATH], x[MAX_PATH], y[MAX_PATH];
        WIN32_FIND_DATAW d;
        if (SwEntries(a) != SwEntries(b) || !PathFmt(p, L"%s\\*", a)) return false;
        HANDLE h = FindFirstFileW(p, &d);
        if (h == INVALID_HANDLE_VALUE) return false;
        bool ok = true;
        do {
            if (!wcscmp(d.cFileName, L".") || !wcscmp(d.cFileName, L"..")) continue;
            ok = PathFmt(x, L"%s\\%s", a, d.cFileName) && PathFmt(y, L"%s\\%s", b, d.cFileName) && SwSame(x, y);
        } while (ok && FindNextFileW(h, &d));
        ok = ok && GetLastError() == ERROR_NO_MORE_FILES;
        FindClose(h);
        return ok;
    }
    HANDLE fa = CreateFileW(a, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    HANDLE fb = CreateFileW(b, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    u8* m = (u8*)malloc(0x20000);
    LARGE_INTEGER za, zb;  // another size: nothing to read
    bool ok = fa != INVALID_HANDLE_VALUE && fb != INVALID_HANDLE_VALUE && m && GetFileSizeEx(fa, &za) && GetFileSizeEx(fb, &zb) && za.QuadPart == zb.QuadPart;
    for (DWORD na = 1, nb = 0; ok && na;)
        ok = ReadFile(fa, m, 0x10000, &na, NULL) && ReadFile(fb, m + 0x10000, 0x10000, &nb, NULL) && na == nb && !memcmp(m, m + 0x10000, na);
    free(m);
    if (fa != INVALID_HANDLE_VALUE) CloseHandle(fa);
    if (fb != INVALID_HANDLE_VALUE) CloseHandle(fb);
    return ok;
}
// bytes of every file that matches pat, folders included
static unsigned long long SwBytes(const wchar_t* pat) {
    wchar_t dir[MAX_PATH], sub[MAX_PATH];
    WCpy(dir, pat);
    wchar_t* cut = wcsrchr(dir, L'\\');
    if (!cut) return 0;
    *cut = 0;
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW(pat, &d);
    if (h == INVALID_HANDLE_VALUE) return 0;
    unsigned long long n = 0;
    do {
        if (!wcscmp(d.cFileName, L".") || !wcscmp(d.cFileName, L"..")) continue;
        if (!(d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) n += ((unsigned long long)d.nFileSizeHigh << 32) | d.nFileSizeLow;
        else if (PathFmt(sub, L"%s\\%s\\*", dir, d.cFileName)) n += SwBytes(sub);
    } while (FindNextFileW(h, &d));
    FindClose(h);
    return n;
}

#ifdef TS3A_RETAIL
static void ClSrcMoved(const wchar_t*, const wchar_t*) {}  // no clouding in the retail 1.67 build: no page-in to follow the folder
#else
static void ClSrcMoved(const wchar_t* old, const wchar_t* now);  // clouded.cpp: deferred page-ins read the .keep folder
#endif
static int SwKeepCopy(const wchar_t* nhd, const SYSTEMTIME& t, bool travel = false, bool move = false) {
    wchar_t src[MAX_PATH], dst[MAX_PATH];
    if (!nhd || !nhd[0] || wcsnlen(nhd, MAX_PATH) >= MAX_PATH || !EndsWithI(nhd, L".nhd")) return -1;
    if (travel) {
        if (!SwTripSource(nhd, src)) return -1;
    } else {
        WCpy(src, nhd);
        CutLast(src);  // <Saves>\<name>.sims3
        if (!EndsWithI(src, L".sims3")) return -1;
    }
    SwHalfMark half;
    if (SwHalf(src, &half)) return SwUnsure(src, half), 2;  // no old save of this name in that folder, only a half written one
    const DWORD a = GetFileAttributesW(src);
    if (a == INVALID_FILE_ATTRIBUTES && GetLastError() != ERROR_FILE_NOT_FOUND && GetLastError() != ERROR_PATH_NOT_FOUND) return -1;
    if (a == INVALID_FILE_ATTRIBUTES) return 2;
    // mutant: ["an empty target folder is kept", "if ((a & FILE_ATTRIBUTE_DIRECTORY) && SwEntries(src) == 0) return 2;", ""]
    if ((a & FILE_ATTRIBUTE_DIRECTORY) && SwEntries(src) == 0) return 2;  // an empty folder holds no old save
    // a copy of this second is never written over or removed; it counts only when it holds what the save holds now
    for (int i = 1;; i++) {
        wchar_t n[4] = L"";
        if (i > 1) _snwprintf_s(n, 4, _TRUNCATE, L"-%d", i);
        if (i > 9 || !PathFmt(dst, L"%s.keep-%04u%02u%02u-%02u%02u%02u%s", src, t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, n)) return -1;
        WCpy(g_swKeepDst, dst);
        if (GetFileAttributesW(dst) == INVALID_FILE_ATTRIBUTES) break;
        if (!move) if (SwSame(src, dst)) return ClSrcMoved(src, dst), 1;  // a move needs a free name
    }
    if (move) {
        const bool moved = SwRename(src, dst);
        Log("save keep: the replaced save %s %ls -> %ls (err %lu)", moved ? "renamed" : "NOT renamed", Tail(src), Tail(dst), moved ? 0 : GetLastError());
        // mutant: ["a renamed save is not followed by page-ins", "if (moved) ClSrcMoved(src, dst);", ""]
        if (moved) ClSrcMoved(src, dst);
        return moved ? 1 : -1;
    }
    const bool dir = (a & FILE_ATTRIBUTE_DIRECTORY) != 0;
    // copied under another name and renamed when whole: a crash mid-copy leaves no folder that looks like a copy
    wchar_t part[MAX_PATH];
    if (!PathFmt(part, L"%s.part", dst)) return -1;
    if (dir) RemoveTree(part); else DeleteFileW(part);
    bool ok = dir ? CopyTree(src, part) : CopyFileW(src, part, TRUE) && FlushPath(part);
    const bool sizeBad = ok && !dir && !SameSize(src, part);  // no API failed: the last error would be stale
    ok = ok && !sizeBad && SwRename(part, dst);
    const DWORD err = ok || sizeBad ? 0 : GetLastError();  // before the clean up overwrites it
    if (!ok && dir) RemoveTree(part);  // a half copy is no copy
    else if (!ok) DeleteFileW(part);
    if (sizeBad) Log("save keep: full copy of the old save FAILED %ls -> %ls (size mismatch)", Tail(src), Tail(dst));
    else Log("save keep: full copy of the old save %s %ls -> %ls (err %lu)", ok ? "made" : "FAILED", Tail(src), Tail(dst), err);
    static bool sized = false;  // once per session: old copies are never removed, the log says what they take
    wchar_t pat[MAX_PATH];
    if (ok && !sized && PathFmt(pat, L"%s.keep-*", src)) {
        sized = true;
        Log("save keep: all copies of %ls take %llu MB", Tail(src), SwBytes(pat) >> 20);
    }
    if (ok) ClSrcMoved(src, dst);
    return ok ? 1 : -1;
}
// --- the old save across a save EA cannot finish (docs/handoff/save-keep-old-1228.md) ---
// EA replaces <name>.sims3 without a .backup when the current world's .nhd is not in it (0xAB1338 / 0xAAFE78), and when the copy of
// the new save fails (0xAB1363 / 0xAAFEA3) the .backup is the only good copy, which the next save writes over.
#define SW_COPY_FAILED 0x10
static int g_swKept;    // ClIcCarry op 26, read once: 1 = the old save is in a .keep folder, 2 = still .backup, 3 = no copy could be made, 4 = part of it
static wchar_t g_swKeptName[MAX_PATH];  // the folder of answer 1 or 4 (op 27, one char per id)
static wchar_t g_swLast[MAX_PATH];      // shortcut: the last copy of this session only, so a restart can add one more
static void SwKept(int code, const wchar_t* path) {
    const wchar_t* s = wcsrchr(path, L'\\');
    g_swKept = code;
    WCpy(g_swKeptName, s ? s + 1 : path);
}
// The answer for a half-written target: where the earlier save really is
static void SwKeptGood(const wchar_t* dir, const SwHalfMark& m) {
    wchar_t p[MAX_PATH], saves[MAX_PATH];
    SwUnsure(dir, m);
    WCpy(saves, dir);
    CutLast(saves);
    if (m.good[0] && Join(p, saves, m.good) && GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES) SwKept(1, p);
    else g_swKept = PathFmt(p, L"%s.backup", dir) && GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES ? 2 : 3;
}
// The target, before the game replaces it: copied; failing that renamed (needs no space); failing that (a file of it is open) its
// entries moved one by one, all or none (a save split over two folders is joined by nothing). 0 = there is no target (or only a half
// written one), 1 = all of it is kept, 3 = nothing, 4 = split: some could not be moved back
static int SwKeepAside(const wchar_t* nhd) {
    wchar_t dir[MAX_PATH], pat[MAX_PATH], from[MAX_PATH], to[MAX_PATH];
    WCpy(dir, nhd);
    CutLast(dir);
    SwHalfMark half;
    if (SwHalf(dir, &half)) return SwKeptGood(dir, half), 0;  // junk: nothing to keep
    // no such folder, whatever its name: nothing to keep (SwKeepCopy answers -1 for a name without .sims3)
    // mutant: ["a missing folder of another name refuses the save", "ERROR_PATH_NOT_FOUND)) return 0;", "ERROR_PATH_NOT_FOUND)) (void)0;"]
    if (GetFileAttributesW(dir) == INVALID_FILE_ATTRIBUTES && (GetLastError() == ERROR_FILE_NOT_FOUND || GetLastError() == ERROR_PATH_NOT_FOUND)) return 0;
    if (g_swLast[0] && SwSame(dir, g_swLast)) return SwKept(1, g_swLast), 1;  // unchanged since that copy
    SYSTEMTIME t;
    GetSystemTime(&t);
    g_swKeepDst[0] = 0;
    int k = SwKeepCopy(nhd, t);
    if (k == 2) return 0;
    if (k != 1) k = SwKeepCopy(nhd, t, false, true);
    if (k == 1) {
        WCpy(g_swLast, g_swKeepDst);
        return SwKept(1, g_swLast), 1;
    }
    int moved = 0, stuck = 0;
    WIN32_FIND_DATAW f;
    HANDLE h = INVALID_HANDLE_VALUE;
    if (g_swKeepDst[0] && CreateDirectoryW(g_swKeepDst, NULL) && Join(pat, dir, L"*")) h = FindFirstFileW(pat, &f);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            if (IsDots(f.cFileName)) continue;
            if (Join(from, dir, f.cFileName) && Join(to, g_swKeepDst, f.cFileName) && MoveFileExW(from, to, MOVEFILE_WRITE_THROUGH)) moved++;
            else stuck++;
        } while (FindNextFileW(h, &f));
        FindClose(h);
    }
    if (stuck && moved && Join(pat, g_swKeepDst, L"*") && (h = FindFirstFileW(pat, &f)) != INVALID_HANDLE_VALUE) {  // put them back
        do {
            if (!IsDots(f.cFileName) && Join(from, g_swKeepDst, f.cFileName) && Join(to, dir, f.cFileName))
                moved -= MoveFileExW(from, to, MOVEFILE_WRITE_THROUGH) != 0;
        } while (FindNextFileW(h, &f));
        FindClose(h);
    }
    if (!moved) RemoveDirectoryW(g_swKeepDst);  // empty: only our own folder
    else ClSrcMoved(dir, g_swKeepDst);
    Log("save keep: WARNING, %ls could be neither copied nor renamed; %d of its entries are in %ls", Tail(dir), moved, Tail(g_swKeepDst));
    if (moved) return SwKept(4, g_swKeepDst), 4;
    g_swKept = 3;
    return 3;
}
// The old save set aside (SwKeepAside) because nothing else protects it. false = nothing or only part of it: it must not be written over
static bool g_swArmed;  // this save's info step ran an arm: only then is op 13 (g_swKeepRes) about it
// mutant: ["a save nobody armed answers op 13", "if (g_swArmed) g_swKeepRes = res;", "g_swKeepRes = res;"]
// mutant: ["a copy is told as a rename", "GetFileAttributesW(dir) == INVALID_FILE_ATTRIBUTES ? 3 : 1", "GetFileAttributesW(g_swNhd) == INVALID_FILE_ATTRIBUTES ? 3 : 1"]
static bool SwAsideNow(bool own) {
    wchar_t dir[MAX_PATH];
    WCpy(dir, g_swNhd);
    CutLast(dir);
    const int k = SwKeepAside(g_swNhd);
    if (k >= 3) {
        if (g_swArmed) g_swKeepRes = -2;
        if (own) g_swRkRes = -2;
        Log("save keep: NOT written, no full copy and no setting aside: the old save stays");
        return false;
    }
    if (k == 1) {
        const int res = GetFileAttributesW(dir) == INVALID_FILE_ATTRIBUTES ? 3 : 1;  // renamed, or copied (the folder is asked: its .nhd may never have been there)
        if (g_swArmed) g_swKeepRes = res;
        if (own && res == 3) g_swRkRes = 3;
    }
    return true;
}
static bool g_swBakOk;  // this save's backup step worked
static bool SwProtectMark(const wchar_t* dir, wchar_t (&mark)[MAX_PATH]) {  // beside Saves, never inside a save
    wchar_t user[MAX_PATH];
    WCpy(user, dir);
    CutLast(user);
    CutLast(user);
    const wchar_t* name = wcsrchr(dir, L'\\');
    return name && PathFmt(mark, L"%s\\ts3native-protect-%s", user, name + 1);
}
// <name>.sims3.backup -> <name>.sims3.keep-<UTC>: nothing is deleted or written over (a rename onto a folder fails)
static bool SwKeepBackup(const wchar_t* dir) {
    wchar_t bak[MAX_PATH], dst[MAX_PATH];
    SYSTEMTIME t;
    GetSystemTime(&t);
    if (!PathFmt(bak, L"%s.backup", dir)) return false;
    for (int i = 1; i <= 9; i++) {
        wchar_t n[4] = L"";
        if (i > 1) _snwprintf_s(n, 4, _TRUNCATE, L"-%d", i);
        if (!PathFmt(dst, L"%s.keep-%04u%02u%02u-%02u%02u%02u%s", dir, t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, n)) return false;
        if (GetFileAttributesW(dst) != INVALID_FILE_ATTRIBUTES) continue;
        const bool ok = SwRename(bak, dst);
        if (ok) {
            SwKept(1, dst);
            SwHalfMark m;
            if (SwHalfRead(dir, &m)) WCpy(m.good, g_swKeptName), SwHalfWrite(dir, m);  // the good copy moved
        }
        Log("save keep: the good backup %s %ls -> %ls (err %lu)", ok ? "kept" : "NOT renamed", Tail(bak), Tail(dst), ok ? 0 : GetLastError());
        return ok;
    }
    return false;
}
// At the backup step: a .backup an earlier save could not rename is renamed now. false = it still cannot be, leave it alone
static bool SwBackupFree(const wchar_t* nhd) {
    wchar_t dir[MAX_PATH], mark[MAX_PATH], bak[MAX_PATH];
    if (!nhd[0]) return true;
    WCpy(dir, nhd);
    CutLast(dir);
    if (!SwProtectMark(dir, mark) || GetFileAttributesW(mark) == INVALID_FILE_ATTRIBUTES) return true;
    const int kept = g_swKept;
    if (PathFmt(bak, L"%s.backup", dir) && GetFileAttributesW(bak) != INVALID_FILE_ATTRIBUTES && !SwKeepBackup(dir)) {
        // a marker with a byte: a save worked since, the target is newer than .backup and the game's own step may run
        WIN32_FILE_ATTRIBUTE_DATA a;
        if (!GetFileAttributesExW(mark, GetFileExInfoStandard, &a) || !a.nFileSizeLow) return false;
    }
    g_swKept = kept;  // a late rename is not news
    DeleteFileW(mark);
    return true;
}
static void SwMarkGood(const wchar_t* nhd) {  // after a save that worked
    wchar_t dir[MAX_PATH], mark[MAX_PATH];
    WCpy(dir, nhd);
    CutLast(dir);
    if (!SwProtectMark(dir, mark)) return;
    const HANDLE h = CreateFileW(mark, GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return;
    DWORD n;
    WriteFile(h, "1", 1, &n, NULL);
    CloseHandle(h);
}
static bool g_swCopying;  // this save reached the copy of the new save
static void SwHalfStart(const wchar_t* nhd) {  // before the copy: a crash in the middle leaves the mark
    wchar_t dir[MAX_PATH];
    WCpy(dir, nhd);
    CutLast(dir);
    SwHalfMark m;
    if (!SwHalf(dir, &m)) {  // the target is good: what it is now is what the mark remembers
        u64 bytes;
        memset(&m, 0, sizeof(m));
        if (!TreeHashOf(dir, &m.old, &bytes)) m.old = 0;
    }
    m.hash = 0;
    if (g_swKept == 1) WCpy(m.good, g_swKeptName);
    SwHalfWrite(dir, m);
    g_swCopying = true;
}
static void SwHalfEnd(const wchar_t* nhd, bool worked) {
    wchar_t dir[MAX_PATH], mark[MAX_PATH];
    WCpy(dir, nhd);
    CutLast(dir);
    if (worked) {
        if (SwHalfPath(dir, mark)) DeleteFileW(mark);
        return;
    }
    SwHalfMark m;
    u64 h, bytes;
    if (!SwHalfRead(dir, &m)) return;
    if (TreeHashOf(dir, &h, &bytes)) m.hash = h;
    if (g_swKept == 1) WCpy(m.good, g_swKeptName);
    SwHalfWrite(dir, m);
}
static void SwAfterFailedCopy(const wchar_t* nhd) {
    wchar_t dir[MAX_PATH], mark[MAX_PATH];
    WCpy(dir, nhd);
    CutLast(dir);
    if (SwKeepBackup(dir)) return;
    g_swKept = 2;
    const HANDLE h = SwProtectMark(dir, mark) ? CreateFileW(mark, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL) : INVALID_HANDLE_VALUE;
    if (h != INVALID_HANDLE_VALUE) CloseHandle(h);
    else Log("save keep: WARNING, the backup of %ls could not be marked: copy it before the next save", Tail(dir));
}

#ifndef TS3A_RETAIL  // only clouded.cpp ClIcCarry calls it, and clouding is not built for retail 1.67 (C4505 there)
// Op 19: the full copy of Saves\<the name KeepFrom gave> at once, outside a save (root = our folder under the game's user folder).
// 1 = copied, 2 = no such save, -1 = no name or the copy failed.
// mutant: ["a trip's name is not checked", "if (!SwKeepNameOk(n)) return false;", ""]
// mutant: ["a rename's name is not checked", ": SwKeepNameOk(g_swKeepName) && ", ": "]
// mutant: ["a rename is looked for outside Saves", "L\"%.*s\\\\Saves\\\\%s\\\\now.nhd\"", "L\"%.*s\\\\%s\\\\now.nhd\""]
// mutant: ["a copy now moves the save", "SwKeepCopy(nhd, t, true) : -1)", "SwKeepCopy(nhd, t, false, true) : -1)"]
// mutant: ["a rename looks above the user folder", ": SwKeepNameOk(g_swKeepName) && PathFmt(", ": false && PathFmt("]
// mutant: ["a copy now does not wait for the flush", "FlushWait();  // [SaveFlush]: its worker", ";  // "]
// Op 25: the same, but the save is renamed to the copy's name (Save As over an existing name, docs/1071): no second copy on disk.
// mutant: ["a replaced save is copied, not renamed", "if (move) {", "if (false) {"]
// mutant: ["a rename takes an earlier copy for itself", "if (!move) if (SwSame", "if (SwSame"]
// mutant: ["a failed rename counts as kept", "return moved ? 1 : -1;", "return 1;"]
// mutant: ["a copy now without a user folder counts", "if (!end) return -1;", "if (!end) return 1;"]
static int SwKeepNow(const wchar_t* root, bool move = false) {
    const wchar_t* const end = wcsstr(root, L"\\ts3native\\");
    wchar_t nhd[MAX_PATH];
    SYSTEMTIME t;
    GetSystemTime(&t);
    if (!end) return -1;
    FlushWait();  // [SaveFlush]: its worker may still hold files of the save: a rename would fail
    SlimWait();  // [SaveSlim]: the worker may still rewrite the save being copied; a save itself runs on this thread, never beside us
    // a rename is of <user>\Saves\<name> only, 2 when it is not there; a copy finds its source as a travel save does
    const int u = (int)(end - root);
    // op 19 of a name with no save: 2 (nothing to keep), not a failed copy, else ts3fixes keeps the name from being written
    // mutant: ["a copy of a save that is not there counts as failed", "gone ? 2 : !move ?", "!move ?"]
    const bool gone = !move && SwKeepNameOk(g_swKeepName) && PathFmt(nhd, L"%.*s\\Saves\\%s", u, root, g_swKeepName) && GetFileAttributesW(nhd) == INVALID_FILE_ATTRIBUTES &&
                      (GetLastError() == ERROR_FILE_NOT_FOUND || GetLastError() == ERROR_PATH_NOT_FOUND);
    const int r = gone ? 2 : !move ? (PathFmt(nhd, L"%.*s\\now.nhd", u, root) ? SwKeepCopy(nhd, t, true) : -1)
                : SwKeepNameOk(g_swKeepName) && PathFmt(nhd, L"%.*s\\Saves\\%s\\now.nhd", u, root, g_swKeepName) ? SwKeepCopy(nhd, t, false, true) : -1;
    g_swKeepName[0] = 0;
    return r;
}
// Ops 33/34: a save written without a grave urn (ts3fixes SgKeepWrite), over <user>\Saves\<the name KeepFrom gave>.
// names, sizes and write times of every file (CopyFileW keeps the time, so a copy of a folder has the folder's sum)
static unsigned long long SwSig(const wchar_t* dir) {
    wchar_t pat[MAX_PATH], sub[MAX_PATH];
    if (!PathFmt(pat, L"%s\\*", dir)) return 0;
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW(pat, &d);
    if (h == INVALID_HANDLE_VALUE) return 0;
    unsigned long long n = 0;
    do {
        if (!wcscmp(d.cFileName, L".") || !wcscmp(d.cFileName, L"..")) continue;
        unsigned long long x = 1469598103934665603ull;
        for (const wchar_t* c = d.cFileName; *c; c++) x = (x ^ towlower(*c)) * 1099511628211ull;
        if (d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) x ^= PathFmt(sub, L"%s\\%s", dir, d.cFileName) ? SwSig(sub) : 0;
        else {
            x = (x ^ (((unsigned long long)d.nFileSizeHigh << 32) | d.nFileSizeLow)) * 1099511628211ull;
            x = (x ^ (((unsigned long long)d.ftLastWriteTime.dwHighDateTime << 32) | d.ftLastWriteTime.dwLowDateTime)) * 1099511628211ull;
        }
        n += x;
    } while (FindNextFileW(h, &d));
    FindClose(h);
    return n;
}
// Ops 33-35 (docs/handoff/urn-save-through-1229.md, "one rule from disk"): a file that may hold a grave the game no longer has is
// copied to .keep- before it is written over. Only the note ts3native\urnkeep\<name>.txt says it need not be: 8 bytes SwSig of the
// save, then the urn ids the file needs no copy for. Signature 0 = hold. No note, an unreadable one or another file: keep.
// 33: id = a urn this write lacks, 0 empties the set. 34 before a write over <user>\Saves\<the name KeepFrom gave> (how 0 copy only,
// 1 copy or rename, 2 only note hold): 0 = nothing to do, 1 copied, 2 renamed, 3 no such file, -1 not kept (hold noted).
// 35 after a completed write of that name: the note says what the new file lacks, none = no note.
// mutant: ["a second missing urn replaces the first", "g_swMiss[g_swMissN++] = id", "g_swMiss[g_swMissN = 0, g_swMissN++] = id"]
// mutant: ["a written file with no missing urn keeps its note", "if (!g_swMissN) DeleteFileW(path);", "if (!g_swMissN) ;"]
// mutant: ["a failed urn copy leaves no hold note", "if (r == -1) SwNoteWrite(path, 0, false);", "if (r == -1) ;"]
// mutant: ["a full list drops ids", "g_swMissOver = true;", ""]
// mutant: ["a hold note is passed over", "sig && !g_swMissOver", "!g_swMissOver"]
// mutant: ["no missing urn still copies", "if (!g_swMissN) return 0;", ""]
// mutant: ["another file takes the note", "sig == SwSig(src)", "true"]
// mutant: ["a new urn takes the note", "if (!found) return false;", ""]
// mutant: ["a town move is not renamed", "if (how == 1 &&", "if (how == 9 &&"]
static unsigned long long g_swMiss[64];
static unsigned g_swMissN;
static bool g_swMissOver;  // more than the list holds: no note covers them
static int SwUrnMiss(unsigned long long id) {
    if (!id) g_swMissN = 0, g_swMissOver = false;
    else if (g_swMissN < _countof(g_swMiss)) g_swMiss[g_swMissN++] = id;
    else g_swMissOver = true;
    return 1;
}
// ids read, -1 = no note or an unreadable one
static int SwNoteRead(const wchar_t* path, unsigned long long& sig, unsigned long long (&ids)[64]) {
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return -1;
    unsigned long long b[66];
    DWORD got = 0;
    const BOOL ok = ReadFile(h, b, sizeof(b), &got, NULL);
    CloseHandle(h);
    if (!ok || got < 8 || got % 8 || got > 65 * 8) return -1;
    sig = b[0];
    memcpy(ids, b + 1, got - 8);
    return (int)(got / 8 - 1);
}
// flushed, then renamed over the old note: never a half note
static void SwNoteWrite(const wchar_t* path, unsigned long long sig, bool miss) {
    wchar_t part[MAX_PATH], dir[MAX_PATH];
    if (!PathFmt(part, L"%s.part", path)) return;
    WCpy(dir, path);
    CutLast(dir);  // ...\ts3native\urnkeep; either folder may be missing (first run, deleted by hand)
    wchar_t up[MAX_PATH];
    WCpy(up, dir);
    CutLast(up);
    CreateDirectoryW(up, NULL);
    CreateDirectoryW(dir, NULL);
    unsigned long long b[65] = {sig};
    const unsigned n = miss ? g_swMissN : 0;
    memcpy(b + 1, g_swMiss, n * 8);
    HANDLE h = CreateFileW(part, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    bool ok = h != INVALID_HANDLE_VALUE;
    DWORD put = 0;
    if (ok) ok = WriteFile(h, b, (n + 1) * 8, &put, NULL) && put == (n + 1) * 8 && FlushFileBuffers(h), CloseHandle(h);
    if (!ok || !MoveFileExW(part, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
        Log("save keep: the urn note was NOT written %ls (err %lu)", Tail(path), GetLastError());
        DeleteFileW(path);  // no note keeps the file; an older one might not
    }
}
// the note lets the file of this signature be written over
static bool SwNoteCovers(const wchar_t* src, int note, unsigned long long sig, const unsigned long long (&ids)[64]) {
    if (!(note >= 0 && sig && !g_swMissOver && sig == SwSig(src))) return false;
    for (unsigned i = 0; i < g_swMissN; i++) {
        bool found = false;
        for (int k = 0; k < note; k++) found |= ids[k] == g_swMiss[i];
        if (!found) return false;
    }
    return true;
}
static int SwUrnKeep(const wchar_t* root, int op, int how) {
    const wchar_t* const end = wcsstr(root, L"\\ts3native\\");
    wchar_t src[MAX_PATH], path[MAX_PATH], nhd[MAX_PATH];
    const int u = end ? (int)(end - root) : 0;
    const bool named = end && SwKeepNameOk(g_swKeepName) && PathFmt(src, L"%.*s\\Saves\\%s", u, root, g_swKeepName) &&
                       PathFmt(path, L"%.*s\\ts3native\\urnkeep\\%s.txt", u, root, g_swKeepName) && PathFmt(nhd, L"%s\\now.nhd", src);
    g_swKeepName[0] = 0;
    if (!named) return g_swMissN ? -1 : 0;
    unsigned long long sig = 0, ids[64];
    const bool there = GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES;
    const int note = there ? SwNoteRead(path, sig, ids) : -1;
    if (there && note < 0) sig = 0;  // unreadable: hold
    const bool hold = there && (note < 0 || !sig);
    if (op == 35) {
        if (!g_swMissN) DeleteFileW(path);
        else {
            SlimWait();  // [SaveSlim]: the worker may still rewrite the new save
            SwNoteWrite(path, g_swMissOver ? 0 : SwSig(src), true);
        }
        return 1;
    }
    if (GetFileAttributesW(src) == INVALID_FILE_ATTRIBUTES && GetLastError() == ERROR_FILE_NOT_FOUND) {
        DeleteFileW(path);
        return 3;
    }
    if (!hold) {
        if (!g_swMissN) return 0;
        SlimWait();
        if (SwNoteCovers(src, note, sig, ids)) return 0;
    }
    if (how == 2) {
        SwNoteWrite(path, 0, false);
        return 0;
    }
    FlushWait();  // as SwKeepNow: the flush worker may hold a file, the rename below would fail
    SlimWait();
    SYSTEMTIME t;
    GetSystemTime(&t);
    int r = SwKeepCopy(nhd, t);
    if (how == 1 && r == -1 && SwKeepCopy(nhd, t, false, true) == 1) r = 2;
    if (r == -1) SwNoteWrite(path, 0, false);
    else if (r == 1) SwNoteWrite(path, g_swMissOver ? 0 : SwSig(src), true);  // copied: a retried write needs no second copy
    else DeleteFileW(path);
    return r == 2 && how != 1 ? 3 : r;
}
// Op 24: saves that did not happen, told in the next world (ts3native\save-lost.txt, UTF-16, one name per line). what: 0 = char x of a
// name (a newline appends the line), 1 = load (its length, 0 none or unreadable), 2 = loaded char x, 3 = delete. Script thread only.
// mutant: ["a long note is cut", "size.QuadPart < (1 << 22)", "size.QuadPart < 2048"]
// mutant: ["a second lost name overwrites the first", "add ? FILE_APPEND_DATA : GENERIC_READ", "add ? GENERIC_WRITE : GENERIC_READ"]
// mutant: ["the note's folder is not made", "if (add) CreateDirectoryW(dir, NULL);", ""]
// mutant: ["delete leaves the note", "if (what == 3) return DeleteFileW(path) ? 1 : 0;", "if (what == 3) return 1;"]
// mutant: ["a failed load keeps the earlier one", "    outN = 0;", ""]
// mutant: ["names run together", "in[n] = L'\\n';", "in[n] = L' ';"]
static int SwLost(const wchar_t* root, int what, int x) {
    static wchar_t in[MAX_PATH + 1];
    static wchar_t* out = NULL;  // the whole loaded note, freed at the next load
    static int inN = 0, outN = 0;
    const wchar_t* const end = wcsstr(root, L"\\ts3native\\");
    wchar_t dir[MAX_PATH], path[MAX_PATH];
    if (what == 2) return x >= 0 && x < outN ? out[x] : 0;
    if (what == 0 && x != L'\n') { if (inN < MAX_PATH) in[inN++] = (wchar_t)x; return 1; }
    const int n = inN;
    inN = 0;
    if (!end || !PathFmt(dir, L"%.*s\\ts3native", (int)(end - root), root) || !PathFmt(path, L"%s\\save-lost.txt", dir)) return 0;
    if (what == 3) return DeleteFileW(path) ? 1 : 0;
    const bool add = what == 0;
    if (add) CreateDirectoryW(dir, NULL);
    const HANDLE f = CreateFileW(path, add ? FILE_APPEND_DATA : GENERIC_READ, FILE_SHARE_READ, NULL, add ? OPEN_ALWAYS : OPEN_EXISTING, 0, NULL);
    DWORD done = 0;
    outN = 0;
    free(out), out = NULL;
    if (f == INVALID_HANDLE_VALUE) return 0;
    in[n] = L'\n';
    bool ok = false;
    LARGE_INTEGER size;
    if (add) ok = WriteFile(f, in, (n + 1) * 2, &done, NULL) != 0;
    else if (GetFileSizeEx(f, &size) && size.QuadPart < (1 << 22) && (out = (wchar_t*)malloc((size_t)size.QuadPart + 2)) != NULL)
        ok = ReadFile(f, out, (DWORD)size.QuadPart, &done, NULL) != 0;
    CloseHandle(f);
    if (add) return ok ? 1 : 0;
    return outN = ok ? (int)(done / 2) : 0;
}
static int SwKeepThere() { return g_swKeepOnly[0] && GetFileAttributesW(g_swKeepOnly) != INVALID_FILE_ATTRIBUTES ? 1 : 2; }
// A copy is made only if the info call still goes to our hook: else the write would take no copy, so nothing is armed (strict 2 too: the
// clear-NPC copy run would write). shortcut: a mod that chains over this call and still calls ours is refused too; none known does
// (Apex, S3SS and S3PP sources do not patch 0xAB10F6); follow the chain if one appears.
static DWORD (__fastcall SaveInfoHook)(void*, void*, u8*, int, int);  // parens: saveaudit finds the body by the plain spelling
static DWORD g_swInfoSite = SAVE_INFO_SITE;  // selftest: a fake call
static bool SwInfoHookLive() {
    const u8* p = (const u8*)(uintptr_t)g_swInfoSite;
    return Readable(p, 5) && p[0] == 0xE8 && g_swInfoSite + 5 + *(const DWORD*)(p + 1) == (DWORD)(uintptr_t)SaveInfoHook;
}
#endif
// op 13 id 3: the next save's target must be a new folder; id 4: was it taken? (docs/12392 §1, a name is checked at the write)
static bool g_swMustBeNew, g_swTaken;
static bool SwTargetThere() {
    wchar_t dir[MAX_PATH];
    WCpy(dir, g_swNhd);
    wchar_t* s = wcsrchr(dir, L'\\');
    if (!s) return false;
    *s = 0;
    return GetFileAttributesW(dir) != INVALID_FILE_ATTRIBUTES;
}
#ifndef TS3A_RETAIL  // as above: only ClIcCarry calls it
static int SwKeep(bool arm, int strict = 0) {  // ClIcCarry op 12 (arm the next save; id 1 = strict, 2 = copy only) / op 13 (its result; id 1 = disarm; op 14 = refusals so far)
    if (!arm) {
        if (strict == 3) return g_swMustBeNew = true, g_swTaken = false, 1;
        if (strict == 4) return g_swTaken ? 1 : 0;
        if (strict == 1) g_swKeepName[0] = 0;  // op 13 id 1: a save run begins, what an earlier one armed is stale
        if (strict == 1 || g_swKeepStrict == 2) g_swKeepArm = g_swKeepStrict = 0;
        return g_swKeepRes;
    }
    if (!ts3native_counters.saveReady) return 0;  // the save hooks are not in: no info step sees the path
    if (!SwInfoHookLive()) return 0;
    g_swKeepArm = 1, g_swKeepRes = 0;
    g_swKeepStrict = strict;
    return strict == 2 ? 2 : 1;
}
#endif

static DWORD __fastcall SaveGameHook(void* lsm, void*, void* desc, int travelSave, int traveling) {
    g_swTravel = ((travelSave & 0xFF) ? 1 : 0) | ((traveling & 0xFF) ? 2 : 0);
    UdSaveStart(travelSave, traveling);  // [UserDiag] "save: start" + watchdog, before anything here can wait
    FlushWait();  // the previous save's flushes, before this save touches any save folder
    SlimWait();   // [SaveSlim]: the previous save's rewrite, likewise
    SaveTimesReset();
    g_swNhd[0] = 0;  // no path yet
    g_swBakOk = g_swCopying = false;
    g_swAsidePending = false;
    g_swKept = 0;  // an earlier save's answer is stale
    g_swDone[0] = 0;  // none yet
    g_fj.n = 0;
    g_fj.tid = GetCurrentThreadId();
    QueryPerformanceCounter(&g_st.t0);
    const LONG outerTid = InterlockedExchange(&g_saveTid, (LONG)GetCurrentThreadId());
    const Ts3nCounters& k = ts3native_counters;
    const LONG dc0 = k.compressDirectCalls, dms0 = k.compressDirectMs, dmb0 = k.compressDirectMB, cm0 = k.compressCommits;
    const LONG ch0 = k.cacheHits, cmi0 = k.cacheMisses, chm0 = k.cacheHitMB, cx0 = k.cacheMismatches, chs0 = k.cacheHashMs;
    ClSavePre();
    const DWORD r = g_saveGameOrig(lsm, NULL, desc, travelSave, traveling);
    const wchar_t* const done = SwMarkFile(g_swTravel, g_swNhd);
    ClSavePost(r, done);  // the file is complete after step 9 (0xAB1363)
    if (r == SW_COPY_FAILED && g_swBakOk && g_swNhd[0]) SwAfterFailedCopy(g_swNhd);
    if (r == SW_COPY_FAILED && g_swCopying) SwHalfEnd(g_swNhd, false);
    if (r == 0 && !(travelSave & 0xFF) && g_swNhd[0]) SwMarkGood(g_swNhd), SwHalfEnd(g_swNhd, true);
    if (r == 0 && done) WCpy(g_swDone, done);
    g_swKeepArm = 0, g_swKeepStrict = 0;  // this save only
    g_swKeepName[0] = 0;  // and its name
    g_swNhd[0] = 0;  // used
    UdPhase("after the game's save (our flush and log)");
    InterlockedExchange(&g_saveTid, outerTid);
    SaveWriteResolve(g_st);
    if (k.compressReady)
        Log("save compress: this save %ld codec compress calls outside a batch (%ld MB in, %ld ms), %ld commit calls (pending at the last: %ld)",
            k.compressDirectCalls - dc0, k.compressDirectMB - dmb0, k.compressDirectMs - dms0, k.compressCommits - cm0, k.compressCommitPending);
    if (k.cacheReady)
        Log("save compress cache: hits %ld (%ld MB in), misses %ld, mismatches %ld, hash %ld ms, held %ld entries %ld KB, evicted %ld",
            k.cacheHits - ch0, k.cacheHitMB - chm0, k.cacheMisses - cmi0, k.cacheMismatches - cx0, k.cacheHashMs - chs0, k.cacheEntries,
            k.cacheKB, k.cacheEvicted);
    SaveJobDiscard();  // a save that never reached the backup step (error, travel) leaves no copy behind
    const int deferred = g_fj.n;
    FlushStart();
    SlimStart(r);  // [SaveSlim]: after a save that worked, the saved ExportDB on a worker
    const LONG total = UsSince(g_st.t0);
    ts3native_counters.saveLastUs = total;
    ts3native_counters.saveLastWriteUs = g_st.write < 0 ? 0 : g_st.write;  // counters: 0 = not measured, as before
    ts3native_counters.saveLastBackupUs = g_st.backup < 0 ? 0 : g_st.backup;
    ts3native_counters.saveLastCopyUs = g_st.copy < 0 ? 0 : g_st.copy;
    ts3native_counters.saveLastFinalUs = g_st.final < 0 ? 0 : g_st.final;
    InterlockedIncrement(&ts3native_counters.saveCount);
    char bi[16], bw[40], bb[16], bc[16], bf[16];
    // docs/25 §10: a phase that was not timed reads "not measured"; write says how it was measured
    Log("save: result %lu travel %d/%d total %ld ms: info %s, write %s, backup %s (%s, worker %ld, wait %ld), copy %s, final %s ms, flushes deferred %d",
        r, travelSave, traveling, total / 1000, SavePhaseText(bi, 16, g_st.infoEnd), SaveWriteText(bw, 40, g_st),
        SavePhaseText(bb, 16, g_st.backup), g_st.job > 0 ? "worker copy" : g_st.job < 0 ? "fallback" : "game",
        g_st.job ? g_sj.us / 1000 : 0, g_st.wait / 1000, SavePhaseText(bc, 16, g_st.copy), SavePhaseText(bf, 16, g_st.final), deferred);
    UdSaveEnd(r);
    return r;
}

static bool FlushDeferOn() { return ts3native_counters.flushReady && ts3native_counters.flushMode == 1; }

// mutant: ["the manifest is not written before the save", "if (r == 0 && ClSaveInfo(g_swNhd, (travelSave & 0xFF) != 0)) return SW_KEEP_REFUSED;", ""]
// mutant: ["the info step hides a trip", "ClSaveInfo(g_swNhd, (travelSave & 0xFF) != 0)", "ClSaveInfo(g_swNhd, false)"]
static DWORD __fastcall SaveInfoHook(void* lsm, void*, u8* info, int keepId, int travelSave) {
    UdPhase("info (save paths)");
    const DWORD r = g_saveInfoOrig(lsm, NULL, info, keepId, travelSave);
    g_st.infoEnd = UsSince(g_st.t0);
    if (r == 0) SwNoteNhd(info);
    const bool mustBeNew = g_swMustBeNew;
    g_swMustBeNew = false;  // this write only
    // a trip writes its working folder, which is always there
    // mutant: ["a new-name arm refuses a trip", "mustBeNew && !(travelSave & 0xFF)", "mustBeNew"]
    if (r == 0 && mustBeNew && !(travelSave & 0xFF) && g_swNhd[0] && SwTargetThere()) {
        g_swTaken = true;
        g_swKeepArm = g_swKeepStrict = 0;
        Log("save keep: REFUSED, the new save name is taken: nothing is written");
        return SW_KEEP_REFUSED;
    }
    const int rk = r == 0 && g_swKeepStrict != 2 ? RkSaveBackstop((travelSave & 0xFF) != 0) : 0;  // copy only writes nothing anyway
    const bool own = rk && !g_swKeepArm;
    if (g_swRkRes == -2) g_swRkRes = 0;  // a later write of this save run got here: that one counts
    if (own) g_swKeepArm = 1, g_swKeepStrict = 0;  // an arm of ts3fixes stays as it is
    g_swArmed = g_swKeepArm != 0;
    if (g_swKeepArm) {  // before the package write and before the game's own backup touches the old save
        g_swKeepArm = 0;
        UdPhase("keep (full copy of the old save)");
        SYSTEMTIME t;
        GetSystemTime(&t);
        g_swKeepRes = r == 0 ? SwKeepCopy(g_swNhd, t, (travelSave & 0xFF) != 0) : 0;
        if (g_swKeepStrict == 2 && g_swKeepRes == 1) WCpy(g_swKeepOnly, g_swKeepDst);
        if (rk && g_swKeepRes > 0) RkCopied();
        if (rk && g_swKeepRes == -1) Log("save keep: WARNING, records are missing and no full copy could be made");
        if (g_swKeepStrict && g_swKeepRes == -1) {
            g_swKeepRefused++;
            Log("save keep: REFUSED, the full copy failed: nothing is written, the old save stays (refusal %d)", g_swKeepRefused);
            g_swKeepStrict = 0;
            return SW_KEEP_REFUSED;
        }
        // strict off (no new name to come) and no copy: the old save set aside, else not written over. ts3fixes reads 3 / -2 and tells.
        // A trip writes its working folder, not the save that was to be copied
        // mutant: ["a failed copy with strict off is written over the old save", "g_swKeepRes == -1 && !(travelSave & 0xFF)", "g_swKeepRes == -9"]
        if (!g_swKeepStrict && g_swKeepRes == -1 && !(travelSave & 0xFF)) {
            // EA's backup step runs only with a target .nhd: the rename waits for it, so a failed package write leaves the old name
            // mutant: ["the old save is renamed before the package write", "GetFileAttributesW(g_swNhd) != INVALID_FILE_ATTRIBUTES) g_swAsidePending", "false) g_swAsidePending"]
            if (GetFileAttributesW(g_swNhd) != INVALID_FILE_ATTRIBUTES) g_swAsidePending = true, g_swAsideOwn = own;
            else if (!SwAsideNow(own)) return SW_KEEP_REFUSED;
        }
        if (r == 0 && g_swKeepStrict == 2) {
            Log("save keep: copy only (result %d): nothing is written, the old save stays", g_swKeepRes);
            g_swKeepStrict = 0;
            return SW_KEEP_REFUSED;
        }
    }
    if (r == 0 && ClSaveInfo(g_swNhd, (travelSave & 0xFF) != 0)) return SW_KEEP_REFUSED;
    // no .nhd in an existing folder: EA deletes it and writes the new one with no .backup, so it is kept here or not written over
    // mutant: ["a target without .nhd is written over unkept", "!SwAsideNow(true)) return SW_KEEP_REFUSED;", "!SwAsideNow(true)) (void)0;"]
    // mutant: ["an armed copy is made twice", "!(g_swArmed && g_swKeepRes == 1) && ", ""]
    if (r == 0 && !(travelSave & 0xFF) && !(g_swArmed && g_swKeepRes == 1) && g_swNhd[0] && GetFileAttributesW(g_swNhd) == INVALID_FILE_ATTRIBUTES) {
        UdPhase("keep (full copy of the old save)");
        if (!SwAsideNow(true)) return SW_KEEP_REFUSED;
    }
    UdInfoDir(info);
    if (r == 0 && !(travelSave & 0xFF)) SlimNote(info);
    UdPhase("write (package)");
    if (r == 0 && !(travelSave & 0xFF) && ts3native_counters.saveMode == 1 && !g_swAsidePending) SaveJobStart(info);  // its worker would hold the old files
    return r;
}

static DWORD __fastcall SaveWriteHook(void* lsm, void*, void* pkg, int flag) {
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const DWORD r = g_saveWriteOrig(lsm, NULL, pkg, flag);
    g_st.write = UsSince(t0);
    g_st.writeHow = SW_CALL;
    return r;
}

static DWORD __fastcall SaveBackupHook(void* lsm, void*, const wchar_t* name) {
    SaveSpanEnd();
    UdPhase("backup (old save to .backup)");
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    DWORD r;
    const bool hadJob = g_sjActive;
    bool bakFree = SwBackupFree(g_swNhd);
    wchar_t dir[MAX_PATH];
    WCpy(dir, g_swNhd);
    CutLast(dir);
    SwHalfMark half;
    if (g_swNhd[0] && SwHalf(dir, &half)) {  // the target is junk: .backup is not written over
        SaveJobDiscard();
        SwKeptGood(dir, half);
        g_st.backup = UsSince(t0);
        return 1;
    }
    // docs/12392 §3: the package write worked and there is no full copy: rename now. A refusal ends EA's save 0x10, target untouched
    // mutant: ["a pending rename is dropped", "if (g_swAsidePending) {", "if (false) {"]
    if (g_swAsidePending) {
        g_swAsidePending = false;
        SaveJobDiscard();
        const bool kept = SwAsideNow(g_swAsideOwn);
        g_st.backup = UsSince(t0);
        return kept ? 1 : 0;  // 1: EA's backup is skipped, the older .backup stays
    }
    // after a cut off copy the player put an older .keep back: .backup is then the newest good save, renamed before the game writes over it
    SwHalfMark cut;
    wchar_t bak[MAX_PATH];
    if (bakFree && g_swNhd[0] && SwHalfRead(dir, &cut) && !cut.hash && PathFmt(bak, L"%s.backup", dir) &&
        GetFileAttributesW(bak) != INVALID_FILE_ATTRIBUTES && !SwSame(dir, bak) && SwEqualsKept(dir)) {
        SwAfterFailedCopy(g_swNhd);  // renamed, or marked so this and later saves leave it alone
        bakFree = SwBackupFree(g_swNhd);
    }
    if (!bakFree) {  // the only good copy stays: the old target is copied aside and the game is told the backup worked
        if (!SwAsideNow(false)) {  // nothing keeps the old target: not written over
            g_swRkRes = -2;
            g_st.backup = UsSince(t0);
            return 0;
        }
        g_swKept = 2;  // whatever that gave, the good save is in .backup
        g_st.backup = UsSince(t0);
        return 1;
    }
    if (hadJob && SaveJobPromote(name)) {
        r = 1;  // what the game's step returns when its copy worked
        g_st.job = 1;
        InterlockedIncrement(&ts3native_counters.savePromoted);
    } else {
        if (hadJob) { g_st.job = -1; InterlockedIncrement(&ts3native_counters.saveFallbacks); }
        r = g_saveBackupOrig(lsm, NULL, name);
    }
    g_swBakOk = (r & 0xFF) != 0;
    g_st.backup = UsSince(t0);
    return r;
}

static DWORD __fastcall SaveCopyHook(void* lsm, void*, const wchar_t* name, int dir) {
    SaveSpanEnd();
    UdPhase("copy (new save into place)");
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    if (!(g_swTravel & 1) && g_swNhd[0]) SwHalfStart(g_swNhd);
    g_fj.defer = FlushDeferOn();
    const DWORD r = g_saveCopyOrig(lsm, NULL, name, dir);
    g_fj.defer = false;
    g_st.copy = UsSince(t0);
    return r;
}

static DWORD __fastcall SaveFinalHook(void* info, void*) {
    SaveSpanEnd();
    UdPhase("final (marker file, folder flush)");
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    g_fj.defer = FlushDeferOn();
    const DWORD r = g_saveFinalOrig(info, NULL);
    g_fj.defer = false;
    g_st.final = UsSince(t0);
    return r;
}

// Rewrites `call rel32` sites: every site must be an E8 to its expected target, else nothing is written.
struct CallSite { DWORD site, target; void* hook; };
static bool PatchCalls(const char* name, const CallSite* s, int count) {
    for (int i = 0; i < count; i++) {
        const u8* p = (const u8*)(uintptr_t)s[i].site;
        if (!Readable(p, 5) || p[0] != 0xE8 || (DWORD)(s[i].site + 5 + *(const LONG*)(p + 1)) != s[i].target) {
            Log("SKIP %s: call at 0x%08X is not a call to 0x%08X, nothing written", name, s[i].site, s[i].target);
            return false;
        }
    }
    for (int i = 0; i < count; i++) {
        const LONG rel = (LONG)((uintptr_t)s[i].hook - (s[i].site + 5));
        if (!Write((u8*)(uintptr_t)s[i].site + 1, &rel, 4)) {
            Log("FAIL %s: VirtualProtect at 0x%08X (err %lu)", name, s[i].site, GetLastError());
            return false;  // shortcut: earlier sites stay hooked; each hook only times and calls its original
        }
    }
    Log("OK   %s: %d call sites", name, count);
    return true;
}

static const CallSite kSaveSites[] = {
    {SAVE_GAME_SITE, SAVE_GAME, (void*)SaveGameHook},       {SAVE_INFO_SITE, SAVE_INFO, (void*)SaveInfoHook},
    {SAVE_WRITE_SITE, SAVE_WRITE, (void*)SaveWriteHook},    {SAVE_BACKUP_SITE, SAVE_BACKUP, (void*)SaveBackupHook},
    {SAVE_COPY_SITE, SAVE_COPY, (void*)SaveCopyHook},       {SAVE_FINAL_SITE, SAVE_FINAL, (void*)SaveFinalHook}};

// docs/148 §7a: Apex Room to Save puts its early save preparation on 0xAB12AF only while that call still goes to 0xAAC110;
// ours there only times the write, so with Apex owning it the site is left out (backup offload and other timings stay);
// the write is then the span from the [RouteGate] Save_WritePackage entry (else the info step's end) to the next step.
static int SaveSitesFor(bool apexOwnsWrite, CallSite* out) {
    int n = 0;
    for (const CallSite& c : kSaveSites)
        if (!apexOwnsWrite || c.site != SAVE_WRITE_SITE) out[n++] = c;
    return n;
}

// [SaveWrite] Enabled=1 times every save phase (log line per save + counters); Mode is the start value of the runtime
// switch saveMode (1 = backup copy on the worker). Returns true when hooked (the log stays open for the save lines).
static bool ApplySaveWrite(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"SaveWrite", L"Enabled", 0, ini)) { Log("save write disabled (Enabled=0)"); return false; }
    QueryPerformanceFrequency(&g_qpf);
    ts3native_counters.saveMode = Clamp(GetPrivateProfileIntW(L"SaveWrite", L"Mode", 1, ini), 0, 1);
    CallSite sites[sizeof(kSaveSites) / sizeof(kSaveSites[0])];
#ifdef TS3A_TABLE
    const int n = SaveSitesFor(false, sites);  // EA: Apex never takes 0xAB12AF there (SaveWriteYieldToApex)
#else
    const int n = SaveSitesFor(ApexStandsDown(AXF_MEMORY_GUARD, "[SaveWrite] write-phase timing call", "call 0xAB12AF"), sites);
#endif
    if (!PatchCalls("save write", sites, n)) return false;
    ts3native_counters.saveReady = 1;
    Log("save write settings: Mode=%ld", ts3native_counters.saveMode);
    return true;
}

// apex.cpp late check: puts the original rel32 back at 0xAB12AF if it still goes to SaveWriteHook (one aligned 4-byte store
// at 0xAB12B0; no save runs before a world is loaded [inferred], so no thread is inside the call). True when given back.
static bool SaveWriteYieldToApex(DWORD site) {  // site: SAVE_WRITE_SITE (selftest: a copy)
#ifdef TS3A_TABLE
    // EA: Apex's only user of 0xAB12AF is its early save, gated on the Steam exe stamp 0x52DEC247 (Apex 3.1.1
    // features/memory_guard.cpp:430, docs/260 §4.3): nothing to give back, the write phase stays timed
    (void)site;
    return false;
#else
    LONG* rel = (LONG*)(uintptr_t)(site + 1);
    const u8* p = (const u8*)(uintptr_t)site;
    if (!ts3native_counters.saveReady || !Readable(p, 5) || p[0] != 0xE8 || (DWORD)(site + 5 + *rel) != (DWORD)(uintptr_t)SaveWriteHook)
        return false;
    DWORD old;
    if (!VirtualProtect(rel, 4, PAGE_EXECUTE_READWRITE, &old)) return false;
    InterlockedExchange(rel, (LONG)(SAVE_WRITE - (site + 5)));
    VirtualProtect(rel, 4, old, &old);
    FlushInstructionCache(GetCurrentProcess(), rel, 4);
    return true;
#endif
}

static const CallSite kFlushSites[] = {{SAVE_FLUSH_COPY_SITE, SAVE_FLUSH, (void*)SaveFlushHook},
                                       {SAVE_FLUSH_FINAL_SITE, SAVE_FLUSH, (void*)SaveFlushHook},
                                       {LOAD_COPY_SITE, SAVE_COPY, (void*)LoadCopyHook}};

// [SaveFlush] Enabled=1 (needs [SaveWrite] hooked): the flushes of steps 9 and 11 run on a worker after the save; Mode is
// the start value of the runtime switch flushMode (0 = the game flushes, as before).
static bool ApplySaveFlush(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"SaveFlush", L"Enabled", 0, ini)) { Log("save flush off (Enabled=0)"); return false; }
    if (!ts3native_counters.saveReady) { Log("SKIP save flush: needs the [SaveWrite] hooks (Enabled=1)"); return false; }
    ts3native_counters.flushMode = GetPrivateProfileIntW(L"SaveFlush", L"Mode", 1, ini) ? 1 : 0;
    if (!PatchCalls("save flush", kFlushSites, sizeof(kFlushSites) / sizeof(kFlushSites[0]))) return false;
    ts3native_counters.flushReady = 1;
    Log("save flush settings: Mode=%ld", ts3native_counters.flushMode);
    return true;
}
