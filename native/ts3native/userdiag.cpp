// [UserDiag] (docs/188): lines in ts3native.log that answer the first triage questions of a player report without asking
// the player. Logging only: no game behaviour changes. Included by ts3native.cpp after every feature file.
//   1. Session header: versions, exe edition and install class, ini switches, Bin add-ons (ASI / proxy DLLs), mods, saves,
//      CPU / RAM / OS / GPU / display, disks. DllMain part is cheap (no file I/O beyond the ini); the rest runs on a
//      low-priority worker 15 s after start (mods scan, hashes, GPU), never on the sim thread.
//   2. World load: ts3fixes sends its own lines (switches, world size, script assemblies) over the GetOption2 text channel
//      (UdTextMsg); native adds loaded modules (first load), d3d9 origin, memory and a one-line header repeat.
//   3. Save trail: "save: start" at the save entry (jobs, queues, lock owner, memory), "save: > phase" at every phase start,
//      "save: < phase N ms" at its end, "save: wait ... took N ms" for long waits, a watchdog thread that writes
//      "save: still running ..." every 5 s while one save runs, and "save: end" with the save folder size.
// Privacy: file names only; every path-derived string goes through crashreport.cpp's scrubber (CrScrub).
#include <psapi.h>
#pragma comment(lib, "advapi32.lib")
#pragma comment(lib, "user32.lib")

static bool g_udOn;
static DWORD g_udT0;  // GetTickCount at start (uptime)
static wchar_t g_udIni[MAX_PATH];
static void MdSaveStart(bool travelSave);       // memdiag.cpp ([MemDiag], docs/190 phase 1)
static void ApplyMemDiag(const wchar_t* ini);  // memdiag.cpp
static void CpSaveEnd(DWORD r);      // compaction.cpp ([Compaction], docs/204)
static void CpWorldLoad();
static void CpAfterSample(DWORD bigMB);
static u8 CpOp(DWORD lo);

// ---------------------------------------------------------------------------------------------------------------------
// pure helpers (selftest)

// Packs comma-separated items into log lines under the 512-byte Log() buffer.
struct UdList { const char* head; char b[440]; size_t n; int items, lines; };
static void UdListBegin(UdList& l, const char* head) { l.head = head; l.n = 0; l.b[0] = 0; l.items = l.lines = 0; }
static void UdListFlush(UdList& l) {
    if (!l.n) return;
    Log("%s %s", l.head, l.b);
    l.n = 0, l.b[0] = 0, l.lines++;
}
static void UdListAdd(UdList& l, const char* item) {
    size_t m = strlen(item);
    if (m > sizeof(l.b) - 4) m = sizeof(l.b) - 4;
    if (l.n && l.n + 2 + m >= sizeof(l.b)) UdListFlush(l);
    if (l.n) l.b[l.n++] = ',', l.b[l.n++] = ' ';
    memcpy(l.b + l.n, item, m);
    l.n += m;
    l.b[l.n] = 0;
    l.items++;
}

// Install class from the exe path (lower-case compare). Classes only: the path itself is never logged.
enum { UD_STEAM, UD_EAAPP, UD_ORIGIN, UD_RETAIL, UD_OTHER };
static int UdInstallClass(const wchar_t* exe) {
    wchar_t p[MAX_PATH];
    wcsncpy_s(p, exe, _TRUNCATE);
    _wcslwr_s(p);
    if (wcsstr(p, L"\\steamapps\\common\\")) return UD_STEAM;
    if (wcsstr(p, L"\\ea games\\")) return UD_EAAPP;          // EA app default: <Program Files>\EA Games\The Sims 3
    if (wcsstr(p, L"\\origin games\\")) return UD_ORIGIN;     // Origin default: <Program Files>\Origin Games\The Sims 3
    if (wcsstr(p, L"\\electronic arts\\")) return UD_RETAIL;  // disc / old Origin default: ...\Electronic Arts\The Sims 3
    return UD_OTHER;
}
static const char* const kUdClass[] = {"Steam library", "EA app", "Origin", "Electronic Arts folder (disc or old Origin)", "other folder"};

// DBPF 2.x: entries in the index of type `type`; -1 = not a DBPF 2 package or the index is not in idx. hdr = first 96
// bytes, idx = the index bytes (from the index position, idxN = its size). Index: flags DWORD, then the constant fields
// (bit 0 type, bit 1 group, bit 2 instance high), then per entry the non-constant ones of type, group, instance high,
// plus instance low, offset, file size, mem size, compressed + committed (16-bit each) = 32 bytes minus 4 per constant.
static int UdDbpfCount(const u8* hdr, size_t hdrN, const u8* idx, size_t idxN, DWORD type) {
    if (hdrN < 96 || memcmp(hdr, "DBPF", 4) || *(const DWORD*)(hdr + 4) != 2 || idxN < 4) return -1;
    const DWORD count = *(const DWORD*)(hdr + 0x24), flags = *(const DWORD*)idx;
    size_t at = 4;
    DWORD constType = 0;
    if (flags & 1) { if (idxN < at + 4) return -1; constType = *(const DWORD*)(idx + at); at += 4; }
    if (flags & 2) at += 4;
    if (flags & 4) at += 4;
    const size_t entry = 32 - 4 * ((flags & 1) + ((flags >> 1) & 1) + ((flags >> 2) & 1));
    if (at > idxN || (idxN - at) / entry < count) return -1;
    if (flags & 1) return constType == type ? (int)count : 0;
    int n = 0;
    for (DWORD i = 0; i < count; i++, at += entry) n += *(const DWORD*)(idx + at) == type;
    return n;
}
static const DWORD kUdS3SA = 0x073FAA07;  // script assembly resource
// CC split by kind (docs/188 §1) [community: TS3 resource types]: CAS part, object definition
static const DWORD kUdCASP = 0x034AEECB, kUdOBJD = 0x319E4F1D;

// "PackedFile <pattern>" lines of a Resource.cfg (patterns are relative: no user path); returns their count.
static int UdCfgPatterns(const char* txt, size_t n, UdList& l) {
    int k = 0;
    for (size_t i = 0; i < n;) {
        size_t e = i;
        while (e < n && txt[e] != '\n' && txt[e] != '\r') e++;
        const char* s = txt + i;
        size_t m = e - i;
        while (m && (*s == ' ' || *s == '\t')) s++, m--;
        if (m > 11 && !_strnicmp(s, "PackedFile", 10) && (s[10] == ' ' || s[10] == '\t')) {
            char item[96];
            CrScrub(s + 11, m - 11, item, sizeof(item));  // an absolute pattern can name a user folder (docs/188 privacy)
            k++;
            UdListAdd(l, item);
        }
        i = e + 1;
    }
    return k;
}

// Resource.cfg as the game reads it, for the mod scan: "Priority N" applies to the lines after it; "PackedFile <pattern>"
// loads the .package files the pattern names, each folder segment exactly one level ("Packages/*/*.package" = the files one
// folder below Packages); "DirectoryFiles <dir>[/...] [autoupdate]" loads loose files ("/..." = all subfolders) [community:
// TS3 Resource.cfg format]. Patterns are relative to Mods; absolute ones, "..", a drive and wildcards in a DirectoryFiles
// folder are refused: the scan never reads outside Mods. Lines with the same folder share one entry (one walk, one line).
static const int kUdCfgDirs = 16, kUdCfgPats = 8, kUdCfgSegs = 8, kUdSegLen = 48;
struct UdCfgPat { wchar_t seg[kUdCfgSegs][kUdSegLen]; int n; };  // segments below the folder; the last names files
struct UdCfgDir {
    wchar_t base[96];  // folder under Mods, '\\' separators ("" = Mods itself)
    int prio, order, maxDir, npat;  // maxDir: deepest folder level a pattern reads
    bool loose, all;   // DirectoryFiles; its "/..."
    UdCfgPat pat[kUdCfgPats];
};
struct UdCfg { UdCfgDir d[kUdCfgDirs]; int n, refused, dropped; };

static bool UdGlob(const wchar_t* p, const wchar_t* s) {  // '*' and '?', case ignored
    for (; *p; p++, s++) {
        if (*p == L'*') {
            while (p[1] == L'*') p++;
            do if (UdGlob(p + 1, s)) return true; while (*s++);
            return false;
        }
        if (!*s || (*p != L'?' && towlower(*p) != towlower(*s))) return false;
    }
    return !*s;
}

// names[0..depth] = the path below the folder (the last one the entry itself); a folder is wanted when a pattern goes
// deeper through it, a file when a pattern ends at its level
static bool UdPatMatch(const UdCfgPat& pt, const wchar_t* const* names, int depth, bool dir) {
    if (dir ? pt.n <= depth + 1 : pt.n != depth + 1) return false;
    for (int i = 0; i <= depth; i++)
        if (!UdGlob(pt.seg[i], names[i])) return false;
    return true;
}

static void UdCfgParse(const char* txt, size_t n, UdCfg& c) {
    memset(&c, 0, sizeof(c));
    int prio = 0, order = 0;
    for (size_t i = 0; i < n;) {
        size_t e = i;
        while (e < n && txt[e] != '\n' && txt[e] != '\r') e++;
        char line[256];
        const size_t m = e - i < sizeof(line) - 1 ? e - i : sizeof(line) - 1;
        memcpy(line, txt + i, m);
        line[m] = 0;
        i = e + 1;
        char* v = line;
        while (*v == ' ' || *v == '\t') v++;
        char* key = v;
        while (*v && *v != ' ' && *v != '\t') v++;
        if (*v) *v++ = 0;
        while (*v == ' ' || *v == '\t') v++;
        size_t vn = strlen(v);
        while (vn && (v[vn - 1] == ' ' || v[vn - 1] == '\t')) v[--vn] = 0;
        if (!_stricmp(key, "Priority")) { prio = atoi(v); continue; }
        const bool packed = !_stricmp(key, "PackedFile"), loose = !_stricmp(key, "DirectoryFiles");
        if (!packed && !loose) continue;
        if (loose && vn > 11 && !_stricmp(v + vn - 11, " autoupdate")) v[vn -= 11] = 0;
        while (vn && (v[vn - 1] == ' ' || v[vn - 1] == '\t')) v[--vn] = 0;
        if (vn >= 2 && v[0] == '"' && v[vn - 1] == '"') v[--vn] = 0, v++, vn--;
        wchar_t w[160];
        if (!vn || !MultiByteToWideChar(CP_ACP, 0, v, -1, w, 160)) { c.refused++; continue; }
        for (wchar_t* q = w; *q; q++) if (*q == L'/') *q = L'\\';
        const wchar_t* seg[kUdCfgSegs + 1];
        int ns = 0;
        bool bad = w[0] == L'\\' || wcschr(w, L':');
        for (wchar_t* t = w; !bad;) {
            wchar_t* sl = wcschr(t, L'\\');
            if (sl) *sl = 0;
            if (!wcscmp(t, L"..") || wcslen(t) >= kUdSegLen) bad = true;
            else if (*t && wcscmp(t, L".")) { if (ns > kUdCfgSegs) bad = true; else seg[ns++] = t; }
            if (!sl) break;
            t = sl + 1;
        }
        bool all = false;
        if (!bad && loose && ns && !wcscmp(seg[ns - 1], L"...")) all = true, ns--;
        int nb = 0;  // leading plain segments = the folder; a PackedFile's last segment always names files
        while (!bad && nb < (packed ? ns - 1 : ns) && !wcspbrk(seg[nb], L"*?")) nb++;
        if (bad || (packed ? !ns || ns - nb > kUdCfgSegs : nb < ns)) { c.refused++; continue; }
        wchar_t base[96] = L"";
        size_t bl = 0;
        for (int k = 0; k < nb && bl < 96; k++) {
            const size_t sl = wcslen(seg[k]);
            if (bl + (k > 0) + sl >= 96) { bl = 96; break; }  // too long: refused, never a cut-off folder
            if (k) base[bl++] = L'\\';
            memcpy(base + bl, seg[k], sl * sizeof(wchar_t));
            base[bl += sl] = 0;
        }
        if (bl >= 96) { c.refused++; continue; }
        int d = 0;
        while (d < c.n && (c.d[d].loose != loose || _wcsicmp(c.d[d].base, base))) d++;
        if (d == c.n) {
            if (c.n == kUdCfgDirs) { c.dropped++; continue; }
            UdCfgDir& nd = c.d[c.n++];
            wcscpy_s(nd.base, base);
            nd.prio = prio, nd.order = order++, nd.loose = loose;
        }
        UdCfgDir& x = c.d[d];
        if (prio > x.prio) x.prio = prio;
        x.all |= all;
        if (loose) continue;
        UdCfgPat pt = {};
        pt.n = ns - nb;
        for (int k = 0; k < pt.n; k++) wcscpy_s(pt.seg[k], seg[nb + k]);
        bool dup = false;
        for (int k = 0; k < x.npat && !dup; k++) {
            dup = x.pat[k].n == pt.n;
            for (int j = 0; j < pt.n && dup; j++) dup = !_wcsicmp(x.pat[k].seg[j], pt.seg[j]);
        }
        if (dup) continue;
        if (x.npat == kUdCfgPats) { c.dropped++; continue; }
        x.pat[x.npat++] = pt;
        if (pt.n - 1 > x.maxDir) x.maxDir = pt.n - 1;
    }
}

// ---------------------------------------------------------------------------------------------------------------------
// file and system facts

// File version from the RT_VERSION resource of a loaded module (exe) or a data-file mapping. "" when none.
static void UdModVersion(HMODULE m, char* out, size_t cap) {
    out[0] = 0;
    HRSRC r = m ? FindResourceW(m, MAKEINTRESOURCEW(1), MAKEINTRESOURCEW(16)) : NULL;
    HGLOBAL g = r ? LoadResource(m, r) : NULL;
    const u8* p = g ? (const u8*)LockResource(g) : NULL;
    const DWORD n = r ? SizeofResource(m, r) : 0;
    for (DWORD i = 0; p && i + 52 <= n; i += 4)
        if (*(const DWORD*)(p + i) == 0xFEEF04BD) {
            const VS_FIXEDFILEINFO* f = (const VS_FIXEDFILEINFO*)(p + i);
            SFmt(out, cap, "%lu.%lu.%lu.%lu", f->dwFileVersionMS >> 16, f->dwFileVersionMS & 0xFFFF, f->dwFileVersionLS >> 16,
                      f->dwFileVersionLS & 0xFFFF);
            return;
        }
}
static void UdFileVersion(const wchar_t* path, char* out, size_t cap) {  // worker only (maps the file)
    HMODULE m = LoadLibraryExW(path, NULL, LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE);
    UdModVersion(m, out, cap);
    if (m) FreeLibrary(m);
}
static u64 UdFileSize(const wchar_t* path) {
    WIN32_FILE_ATTRIBUTE_DATA a;
    if (!GetFileAttributesExW(path, GetFileExInfoStandard, &a)) return ~0ull;
    return ((u64)a.nFileSizeHigh << 32) | a.nFileSizeLow;
}
static bool UdFileHas(const wchar_t* path, const char* needle) {  // worker only: whole-file byte search
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    static char buf[65536 + 16];
    const size_t m = strlen(needle);
    size_t keep = 0;
    DWORD r;
    bool hit = false;
    while (!hit && ReadFile(h, buf + keep, 65536, &r, NULL) && r) {
        const size_t n = keep + r;
        for (size_t i = 0; i + m <= n && !hit; i++) hit = !memcmp(buf + i, needle, m);
        keep = n < m ? n : m - 1;
        memmove(buf, buf + n - keep, keep);
    }
    CloseHandle(h);
    return hit;
}

static char g_udSum[200];  // one-line summary repeated at each world load (worker fills it)
static volatile LONG g_udScanDone;

// Address space (docs/188 §6): one VirtualQuery walk, on the memory worker (UdMemMain) or at exit, never per frame.
// "save: memory at start #3: private 1851 MB, committed 2167 MB; limit 4 GB (...), free 1646 MB, largest free 1525 MB
// (2nd 80), session low 1301 MB; modules 310 MB, mapped files 120 MB, heaps and other private 2010 MB; walk 410 us, 9123 regions"
struct UdMemStat {
    DWORD regions;
    u64 freeB, big1, big2, image, mapped, priv, commit;  // image/mapped/priv = reserved + committed by region type
    // [MemDiag] (memdiag.cpp, docs/190 phase 1): MEM_PRIVATE committed, and private allocations grouped by AllocationBase:
    // thread stacks (a PAGE_GUARD region in the allocation) and 64 / 128 MiB reserves (S3SS mimalloc arenas [inferred owner])
    u64 privCommit, stkRes, stkCom, miRes, miCom;
    const void* gBase;  // allocation being summed (regions of one allocation are contiguous in the walk)
    u64 gRes, gCom;
    bool gPriv, gGuard;
    uintptr_t ownLo, ownLen;  // [MemDiag] self-test view: MEM_MAPPED regions starting in [ownLo, ownLo + ownLen) -> ownMapped
    u64 ownMapped;
};
static bool AsIsDriverRegion(DWORD base);  // allocsites.cpp: reserved by a GPU driver (only with [MemDiag] AllocSites on)
static void UdMemGroupEnd(UdMemStat& s) {  // classify the allocation summed so far
    if (s.gPriv && s.gGuard) s.stkRes += s.gRes, s.stkCom += s.gCom;
    else if (s.gPriv && (s.gRes == 64ull << 20 || s.gRes == 128ull << 20) && !AsIsDriverRegion((DWORD)(uintptr_t)s.gBase))
        s.miRes += s.gRes, s.miCom += s.gCom;
    s.gBase = NULL, s.gRes = s.gCom = 0, s.gPriv = s.gGuard = false;
}
static void UdMemAdd(UdMemStat& s, const MEMORY_BASIC_INFORMATION& m) {
    s.regions++;
    if (m.State == MEM_FREE || m.AllocationBase != s.gBase) UdMemGroupEnd(s);
    if (m.State != MEM_FREE) {
        s.gBase = m.AllocationBase;
        s.gRes += m.RegionSize;
        if (m.State == MEM_COMMIT) s.gCom += m.RegionSize;
        if (m.State == MEM_COMMIT && m.Type == MEM_PRIVATE) s.privCommit += m.RegionSize;
        s.gPriv = m.Type == MEM_PRIVATE;
        s.gGuard = s.gGuard || (m.State == MEM_COMMIT && (m.Protect & PAGE_GUARD));
    }
    if (m.State == MEM_FREE) {
        s.freeB += m.RegionSize;
        if (m.RegionSize > s.big1) s.big2 = s.big1, s.big1 = m.RegionSize;
        else if (m.RegionSize > s.big2) s.big2 = m.RegionSize;
        return;
    }
    if (m.State == MEM_COMMIT) s.commit += m.RegionSize;
    (m.Type == MEM_IMAGE ? s.image : m.Type == MEM_MAPPED ? s.mapped : s.priv) += m.RegionSize;
    if (m.Type == MEM_MAPPED && (uintptr_t)m.BaseAddress - s.ownLo < s.ownLen) s.ownMapped += m.RegionSize;
}
// largest free block under this: Error 12 / crash-on-save territory (docs/66); [UserDiag] LowSpaceMB (64-1024, default 256)
static DWORD g_udLowMB = 256;
static const char* UdLimitText(u64 top) {  // top = highest user address + 1
    return top > (3ull << 30) ? "4 GB (large address aware, 64-bit Windows)" : top > (2ull << 30) ? "3 GB (large address aware, /3GB)"
                                                                               : "2 GB (NOT large address aware)";
}
static void UdMemFormat(char* out, size_t cap, const char* what, const UdMemStat& s, u64 top, u64 privUsage, DWORD lowMB, LONG walkUs) {
    SFmt(out, cap,
              "%s: private %lu MB, committed %lu MB; limit %s, free %lu MB, largest free %lu MB (2nd %lu), session low %lu MB; modules %lu MB, "
              "mapped files %lu MB, heaps and other private %lu MB; walk %ld us, %lu regions",
              what, (DWORD)(privUsage >> 20), (DWORD)(s.commit >> 20), UdLimitText(top), (DWORD)(s.freeB >> 20), (DWORD)(s.big1 >> 20),
              (DWORD)(s.big2 >> 20), lowMB, (DWORD)(s.image >> 20), (DWORD)(s.mapped >> 20), (DWORD)(s.priv >> 20), walkUs, s.regions);
}
static bool UdMemLow(char* out, size_t cap, DWORD bigMB) {  // the warning line, false = no warning
    if (bigMB >= g_udLowMB) return false;
    SFmt(out, cap, "diag: low address space: largest free block %lu MB (under %lu) - risk of Error 12 / crash on save", bigMB, g_udLowMB);
    return true;
}
static volatile DWORD g_udLowBigMB = 0xFFFFFFFF;  // session low of the largest free block
static LONG UdMemWalk(UdMemStat& s, u64* top, const void* ownLo = NULL, size_t ownLen = 0) {  // one VirtualQuery walk; returns its cost in us
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    SYSTEM_INFO si;
    GetSystemInfo(&si);
    s = {};
    s.ownLo = (uintptr_t)ownLo, s.ownLen = ownLen;
    MEMORY_BASIC_INFORMATION m;
    for (uintptr_t a = (uintptr_t)si.lpMinimumApplicationAddress; a < (uintptr_t)si.lpMaximumApplicationAddress;) {
        if (!VirtualQuery((void*)a, &m, sizeof(m))) break;
        UdMemAdd(s, m);
        const uintptr_t next = (uintptr_t)m.BaseAddress + m.RegionSize;
        if (next <= a) break;
        a = next;
    }
    UdMemGroupEnd(s);
    if (top) *top = (u64)(uintptr_t)si.lpMaximumApplicationAddress + 1;
    return UsSince(t0);
}
static u64 UdPrivateUsage() {
    PROCESS_MEMORY_COUNTERS_EX pc = {sizeof(pc)};
    K32GetProcessMemoryInfo(GetCurrentProcess(), (PROCESS_MEMORY_COUNTERS*)&pc, sizeof(pc));
    return pc.PrivateUsage;
}
static void MdAfterSample(const char* what, const char* ev, const UdMemStat& s, u64 privUsage);  // memdiag.cpp
static void UdMemSample(const char* what, const char* ev = NULL) {
    UdMemStat s;
    u64 top;
    const LONG us = UdMemWalk(s, &top);
    const u64 privUsage = UdPrivateUsage();
    const DWORD big = (DWORD)(s.big1 >> 20);
    if (big < g_udLowBigMB) g_udLowBigMB = big;
    char line[480];
    UdMemFormat(line, sizeof(line), what, s, top, privUsage, g_udLowBigMB, us);
    Log("%s", line);
    if (UdMemLow(line, sizeof(line), big)) Log("%s", line);
    LuAsk();  // [RouteSnap] LotUseReadout: the replay consumer walks the clone now
    MdAfterSample(what, ev, s, privUsage);  // [MemDiag]: the "diag: mem" line right after (no-op when off)
    CpAfterSample(big);  // [Compaction]: re-arm above threshold + rearm, the "+N min" line
}

// Memory worker: samples asked for by the sim thread (world load, save start / end) plus one every 10 min of play (5 min
// with [MemDiag] on or Light, the release default since 0.36.79).
static HANDLE g_udMemEv;
static char g_udMemQ[8][48], g_udMemQEv[8][40];  // what, [MemDiag] event tag ("" = none)
static volatile LONG g_udMemHead, g_udMemTail;  // single producer (sim thread), single consumer (worker)
static DWORD g_udMemPeriodMs = 10 * 60 * 1000;
static void UafVerifyAll(const char* why);  // uafcheck.cpp: [UafCheck] held-block check (docs/539 §17)
static LONG g_udWorlds;
static volatile LONG g_udQuits;  // ts3fixes "world quit" lines (World.OnWorldQuit: menu, travel, quit to desktop); lptrim.cpp
static DWORD g_udWorldTick;  // GetTickCount at the last world load (castrim.cpp's inventory check)
static void UdMemAsk(const char* fmt, LONG n, const char* ev = NULL) {
    char what[48];
    SFmt(what, fmt, n);
    if (!g_udMemEv) { UdMemSample(what, ev); return; }  // no worker (CreateThread failed, selftest): inline
    if (g_udMemHead - g_udMemTail >= 8) return;  // shortcut: a full queue drops the sample; 8 asks within one walk do not happen
    SCpy(g_udMemQ[g_udMemHead & 7], what);
    strncpy_s(g_udMemQEv[g_udMemHead & 7], ev ? ev : "", _TRUNCATE);
    InterlockedIncrement(&g_udMemHead);
    SetEvent(g_udMemEv);
}
static DWORD MdWorkerPoll();  // memdiag.cpp: runs a pending [MemDiag] self-test; ms until it wants the worker again
// Rewind (docs/270 §34): the wait has a fixed 1 s timeout and `last` lives in memory, so a wait at a rewind is the same
// call as at the snapshot. A timeout left until the next deadline differed per loop and refused every rewind. The polls
// below are deadline checks, so a 1 s tick only makes them up to 1 s late (periods are minutes or RcRefPeriodSec).
static DWORD g_udMemLast;
static DWORD WINAPI UdMemMain(LPVOID) {
    g_udMemLast = GetTickCount();
    for (;;) {
        MdWorkerPoll();
        WaitForSingleObject(g_udMemEv, 1000);
        TsFlushRepeats();  // threadstack.cpp: a run of identical thread-start lines ends as one counted line
        for (; g_udMemTail != g_udMemHead; InterlockedIncrement(&g_udMemTail))
            UdMemSample(g_udMemQ[g_udMemTail & 7], g_udMemQEv[g_udMemTail & 7][0] ? g_udMemQEv[g_udMemTail & 7] : NULL);
        if (GetTickCount() - g_udMemLast >= g_udMemPeriodMs) {
            const DWORD last = g_udMemLast = GetTickCount();
            char what[48];
            SFmt(what, "diag: memory at %lu min", (last - g_udT0) / 60000);
            if (g_udWorlds) UdMemSample(what);  // play only: nothing before the first world load
        }
    }
}

static void UdScrubbed(const wchar_t* w, char* out, size_t cap) {  // UTF-8, user folders replaced
    char raw[MAX_PATH * 3];
    CrUtf8(w, raw, sizeof(raw));
    CrScrub(raw, strlen(raw), out, cap);
}

static void UdBinDir(wchar_t* out) {
    GetModuleFileNameW(NULL, out, MAX_PATH);
    if (wchar_t* s = wcsrchr(out, L'\\')) *s = 0;
}

// ---------------------------------------------------------------------------------------------------------------------
// header parts (worker)

static void UdIniLines() {
    static wchar_t names[8192], sec[16384];
    const DWORD n = GetPrivateProfileSectionNamesW(names, 8192, g_udIni);
    UdList l;
    UdListBegin(l, "diag: ini (enabled sections, all keys):");
    int sections = 0, on = 0;
    for (const wchar_t* s = names; n && *s; s += wcslen(s) + 1) {
        sections++;
        if (GetPrivateProfileIntW(s, L"Enabled", 0, g_udIni) <= 0) continue;
        on++;
        char item[128];
        CrUtf8(s, item + 1, sizeof(item) - 2);
        item[0] = '[';
        SCat(item, "]");
        UdListAdd(l, item);
        const DWORD m = GetPrivateProfileSectionW(s, sec, 16384, g_udIni);
        for (const wchar_t* kv = sec; m && *kv; kv += wcslen(kv) + 1) {
            if (*kv == L';' || !_wcsnicmp(kv, L"Enabled=", 8)) continue;
            char a[160];
            UdScrubbed(kv, a, sizeof(a));
            UdListAdd(l, a);
        }
    }
    UdListFlush(l);
    Log("diag: ini %d sections, %d enabled (the rest are off; compare with the release ts3native.ini)", sections, on);
}

static void UdBinLines(const wchar_t* bin) {
    UdList l;
    UdListBegin(l, "diag: Bin add-ons:");
    wchar_t pat[MAX_PATH], p[MAX_PATH];
    WIN32_FIND_DATAW f;
    PathFmt(pat, L"%s\\*", bin);
    HANDLE h = FindFirstFileExW(pat, FindExInfoBasic, &f, FindExSearchNameMatch, NULL, 0);
    // ASI plugins and the DLL names the ASI loaders and wrappers use (the game ships none of these in Bin [inferred])
    static const wchar_t* const kProxies[] = {L"d3d9.dll", L"dinput8.dll", L"dsound.dll", L"version.dll", L"winmm.dll", L"wininet.dll",
                                              L"dxgi.dll", L"d3d11.dll", L"winhttp.dll", L"xinput1_3.dll", L"vorbisFile.dll"};
    for (BOOL ok = h != INVALID_HANDLE_VALUE; ok; ok = FindNextFileW(h, &f)) {
        if (f.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) continue;
        const wchar_t* ext = wcsrchr(f.cFileName, L'.');
        bool want = ext && (!_wcsicmp(ext, L".asi") || !_wcsicmp(ext, L".orig"));
        for (const wchar_t* x : kProxies) want = want || !_wcsicmp(f.cFileName, x);
        if (!want) continue;
        PathFmt(p, L"%s\\%s", bin, f.cFileName);
        char name[MAX_PATH * 3], ver[40], item[MAX_PATH * 3 + 96];
        CrUtf8(f.cFileName, name, sizeof(name));
        UdFileVersion(p, ver, sizeof(ver));
        const u64 sz = ((u64)f.nFileSizeHigh << 32) | f.nFileSizeLow;
        const bool dxvk = !_wcsicmp(f.cFileName, L"d3d9.dll") && UdFileHas(p, "DXVK");
        SFmt(item, "%s %llu KB%s%s%s", name, sz >> 10, ver[0] ? " v" : "", ver, dxvk ? " (DXVK)" : "");
        UdListAdd(l, item);
    }
    if (h != INVALID_HANDLE_VALUE) FindClose(h);
    if (!l.items) UdListAdd(l, "none");
    UdListFlush(l);
}

// CC String Merge (SmellyMods, docs/304) outputs by the names its source writes: 1 = CCStringMerge_Strings.package,
// 2 = CCStringMerge_Merged_NNN.package (--merge part), 0 = other.
static int UdCcsmKind(const wchar_t* name) {
    if (!_wcsicmp(name, L"CCStringMerge_Strings.package")) return 1;
    static const wchar_t kPre[] = L"CCStringMerge_Merged_";
    const size_t n = wcslen(kPre);
    if (wcslen(name) != n + 3 + 8 || _wcsnicmp(name, kPre, n) || _wcsicmp(name + n + 3, L".package")) return 0;
    for (int i = 0; i < 3; i++) if (name[n + i] < L'0' || name[n + i] > L'9') return 0;
    return 2;
}

static const DWORD kUdIdxCap = 1 << 21;  // index read cap 2 MB (~65k entries); a bigger index counts as no script
struct UdScan { int files, script, deep, links, cas, obj, ccsmStr, ccsmParts, bigIdx; u64 bytes; u8* idx; UdList names, scripts; };
static void UdScanFile(const wchar_t* p, const WIN32_FIND_DATAW& f, UdScan& s) {
    static u8 hdr[96];
    s.files++;
    s.bytes += ((u64)f.nFileSizeHigh << 32) | f.nFileSizeLow;
    char name[MAX_PATH * 3];
    CrUtf8(f.cFileName, name, sizeof(name));
    if (s.files <= 200) UdListAdd(s.names, name);
    const int ccsm = UdCcsmKind(f.cFileName);
    s.ccsmStr += ccsm == 1, s.ccsmParts += ccsm == 2;
    HANDLE fh = CreateFileW(p, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, NULL);
    if (fh == INVALID_HANDLE_VALUE) return;
    DWORD r = 0;
    if (ReadFile(fh, hdr, sizeof(hdr), &r, NULL) && r == sizeof(hdr) && !memcmp(hdr, "DBPF", 4)) {
        const DWORD pos = *(const DWORD*)(hdr + 0x40), size = *(const DWORD*)(hdr + 0x2C);
        LARGE_INTEGER at;
        at.QuadPart = pos;
        DWORD got = 0;
        s.bigIdx += size > kUdIdxCap;
        if (s.idx && size && size <= kUdIdxCap && SetFilePointerEx(fh, at, NULL, FILE_BEGIN) && ReadFile(fh, s.idx, size, &got, NULL)) {
            if (UdDbpfCount(hdr, sizeof(hdr), s.idx, got, kUdS3SA) > 0) {
                s.script++;
                if (s.script <= 100) UdListAdd(s.scripts, name);
            }
            s.cas += UdDbpfCount(hdr, sizeof(hdr), s.idx, got, kUdCASP) > 0;
            s.obj += UdDbpfCount(hdr, sizeof(hdr), s.idx, got, kUdOBJD) > 0;
        }
    }
    CloseHandle(fh);
}

// One PackedFile folder: only the folders and files its patterns name. A linked folder (junction, symlink) is never
// followed: it can lead out of Mods. Recursion depth is bounded by kUdCfgSegs.
static void UdWalk(const UdCfgDir& d, const wchar_t* dir, int depth, const wchar_t** names, UdScan& s) {
    wchar_t pat[MAX_PATH], p[MAX_PATH];
    if (depth >= kUdCfgSegs || !PathFmt(pat, L"%s\\*", dir)) return;
    WIN32_FIND_DATAW f;
    HANDLE h = FindFirstFileExW(pat, FindExInfoBasic, &f, FindExSearchNameMatch, NULL, FIND_FIRST_EX_LARGE_FETCH);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        if (f.cFileName[0] == L'.') continue;
        const bool isDir = (f.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
        if (isDir && (f.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)) { s.links++; continue; }
        names[depth] = f.cFileName;
        bool want = false;
        for (int k = 0; k < d.npat && !want; k++) want = UdPatMatch(d.pat[k], names, depth, isDir);
        if (!want) {
            if (isDir && d.maxDir && depth >= d.maxDir) s.deep++;  // below the deepest pattern: the game does not read it
            continue;
        }
        if (!PathFmt(p, L"%s\\%s", dir, f.cFileName)) continue;
        if (isDir) UdWalk(d, p, depth + 1, names, s);
        else UdScanFile(p, f, s);
    } while (FindNextFileW(h, &f));
    FindClose(h);
}

// No Resource.cfg PackedFile line: Packages\*.package down to 5 folder levels, as before the cfg was read.
static void UdPackagesDir(UdCfgDir& d) {
    memset(&d, 0, sizeof(d));
    wcscpy_s(d.base, L"Packages");
    d.npat = 6, d.maxDir = 5;
    for (int k = 0; k < d.npat; k++) {
        d.pat[k].n = k + 1;
        for (int j = 0; j < k; j++) wcscpy_s(d.pat[k].seg[j], L"*");
        wcscpy_s(d.pat[k].seg[k], L"*.package");
    }
}

// The fallback walk on one folder (selftest entry; the diag line uses the same patterns).
static void UdScanPackages(const wchar_t* dir, UdScan& s) {
    static UdCfgDir d;
    UdPackagesDir(d);
    const wchar_t* names[kUdCfgSegs];
    UdWalk(d, dir, 0, names, s);
}

static u64 UdTreeBytes(const wchar_t* dir, int depth, int* files) {
    wchar_t pat[MAX_PATH], p[MAX_PATH];
    WIN32_FIND_DATAW f;
    u64 b = 0;
    if (!PathFmt(pat, L"%s\\*", dir)) return 0;
    HANDLE h = FindFirstFileExW(pat, FindExInfoBasic, &f, FindExSearchNameMatch, NULL, FIND_FIRST_EX_LARGE_FETCH);
    if (h == INVALID_HANDLE_VALUE) return 0;
    do {
        if (f.cFileName[0] == L'.') continue;
        if (f.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {  // a link (junction, symlink) is not followed: it can lead anywhere
            if (depth < 6 && !(f.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) && PathFmt(p, L"%s\\%s", dir, f.cFileName))
                b += UdTreeBytes(p, depth + 1, files);
        } else {
            b += ((u64)f.nFileSizeHigh << 32) | f.nFileSizeLow;
            if (files) (*files)++;
        }
    } while (FindNextFileW(h, &f));
    FindClose(h);
    return b;
}

static void UdSavesLine(const wchar_t* user) {
    wchar_t dir[MAX_PATH], pat[MAX_PATH], p[MAX_PATH];
    PathFmt(dir, L"%s\\Saves", user);
    PathFmt(pat, L"%s\\*", dir);
    WIN32_FIND_DATAW f;
    int saves = 0, backups = 0, files = 0;
    u64 bytes = 0, biggest = 0;
    HANDLE h = FindFirstFileExW(pat, FindExInfoBasic, &f, FindExSearchNameMatch, NULL, 0);
    for (BOOL ok = h != INVALID_HANDLE_VALUE; ok; ok = FindNextFileW(h, &f)) {
        if (f.cFileName[0] == L'.' || !(f.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) continue;
        const wchar_t* ext = wcsrchr(f.cFileName, L'.');
        if (ext && !_wcsicmp(ext, L".sims3")) saves++;
        else if (ext && !_wcsicmp(ext, L".backup")) backups++;
        if (!PathFmt(p, L"%s\\%s", dir, f.cFileName)) continue;
        const u64 b = UdTreeBytes(p, 0, &files);
        bytes += b;
        if (ext && !_wcsicmp(ext, L".sims3") && b > biggest) biggest = b;
    }
    if (h != INVALID_HANDLE_VALUE) FindClose(h);
    Log("diag: saves %d (+%d .backup), %d files, %llu MB in Saves, biggest save %llu MB", saves, backups, files, bytes >> 20, biggest >> 20);
}

static void UdModsLines(const wchar_t* user) {
    wchar_t mods[MAX_PATH], p[MAX_PATH];
    PathFmt(mods, L"%s\\Mods", user);
    PathFmt(p, L"%s\\Resource.cfg", mods);
    HANDLE h = CreateFileW(p, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    char cfg[8192];
    DWORD r = 0;
    if (h != INVALID_HANDLE_VALUE) { ReadFile(h, cfg, sizeof(cfg) - 1, &r, NULL); CloseHandle(h); }
    cfg[r] = 0;
    if (h == INVALID_HANDLE_VALUE) {
        Log("diag: Mods\\Resource.cfg missing: the game loads no mods from Mods\\Packages");
    } else {
        u64 hash = 0xCBF29CE484222325ull;
        for (DWORD i = 0; i < r; i++) hash = Fnv(hash, (u8)cfg[i]);
        UdList l;
        UdListBegin(l, "diag: Mods\\Resource.cfg");
        char head[64];
        SFmt(head, "%lu bytes, hash %08lx, PackedFile:", r, (DWORD)hash);
        UdListAdd(l, head);
        if (!UdCfgPatterns(cfg, r, l)) UdListAdd(l, "none");
        UdListFlush(l);
    }
    // the folders Resource.cfg loads, in its priority order (higher first, then file order); none or no cfg = the old scan
    // of Mods\Packages 6 levels deep
    static UdCfg c;  // ~100 KB: off the worker's stack
    UdCfgParse(cfg, r, c);
    int packed = 0;
    for (int k = 0; k < c.n; k++) packed += !c.d[k].loose;
    const bool viaCfg = packed > 0;
    if (!viaCfg) {
        memset(&c, 0, sizeof(c));
        UdPackagesDir(c.d[c.n++]);
    }
    int ord[kUdCfgDirs];
    for (int k = 0; k < c.n; k++) ord[k] = k;
    for (int a = 1; a < c.n; a++)  // insertion sort, at most 16
        for (int b = a; b > 0 && (c.d[ord[b]].prio > c.d[ord[b - 1]].prio ||
                                  (c.d[ord[b]].prio == c.d[ord[b - 1]].prio && c.d[ord[b]].order < c.d[ord[b - 1]].order)); b--) {
            const int t = ord[b];
            ord[b] = ord[b - 1], ord[b - 1] = t;
        }
    UdScan s = {};
    UdListBegin(s.names, "diag: packages (first 200 names):");
    UdListBegin(s.scripts, "diag: script mods (S3SA packages):");
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    s.idx = (u8*)VirtualAlloc(NULL, kUdIdxCap, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);  // freed after: no address space kept
    for (int k = 0; k < c.n; k++) {
        const UdCfgDir& d = c.d[ord[k]];
        char shown[200];
        CrUtf8(d.base[0] ? d.base : L"(Mods itself)", shown, sizeof(shown));  // relative to Mods: no user folder in it
        const bool okPath = d.base[0] ? PathFmt(p, L"%s\\%s", mods, d.base) : PathFmt(p, L"%s", mods);
        if (d.loose) {
            int n = 0;
            // depth 6 = this folder only: UdTreeBytes recurses below 6
            const u64 b = okPath ? UdTreeBytes(p, d.all ? 0 : 6, &n) : 0;
            Log("diag: mods folder %s (DirectoryFiles%s, priority %d): %d loose files, %llu MB", shown, d.all ? ", all subfolders" : "", d.prio, n, b >> 20);
            continue;
        }
        const UdScan before = s;
        const wchar_t* names[kUdCfgSegs];
        if (okPath) UdWalk(d, p, 0, names, s);
        if (viaCfg)
            Log("diag: mods folder %s (PackedFile, priority %d, %d levels): %d .package files, %llu MB, %d with scripts (S3SA), "
                "%d with CAS parts (CASP), %d with objects (OBJD), %d folders deeper not read",
                shown, d.prio, d.maxDir + 1, s.files - before.files, (s.bytes - before.bytes) >> 20, s.script - before.script,
                s.cas - before.cas, s.obj - before.obj, s.deep - before.deep);
    }
    if (s.idx) VirtualFree(s.idx, 0, MEM_RELEASE);
    // shortcut: without a cfg, *.package directly in Mods (not loaded by the usual Resource.cfg) and Overrides are not counted.
    // Label "Mods\Packages" only for the old scan; player-log-digest.ts reads both labels up to "; scan".
    Log("diag: %s %d .package files, %llu MB, %d with scripts (S3SA), %d other (CC, tuning), %d folders deeper than %s not read; scan %ld ms; "
        "CC by kind: %d with CAS parts (CASP), %d with objects (OBJD)",
        viaCfg ? "Mods via Resource.cfg" : "Mods\\Packages", s.files, s.bytes >> 20, s.script, s.files - s.script, s.deep,
        viaCfg ? "its patterns" : "5", UsSince(t0) / 1000, s.cas, s.obj);
    // separate lines, only when they apply: the line above keeps its format (player-log-digest.ts parses it)
    if (c.refused || c.dropped)
        Log("diag: Resource.cfg: %d lines not read (outside Mods, \"..\", a drive, or a wildcard folder for DirectoryFiles), %d over the scan's "
            "limits (%d folders, %d patterns each)", c.refused, c.dropped, kUdCfgDirs, kUdCfgPats);
    if (s.links) Log("diag: %d linked folders (junction, symlink) in the mod folders not followed", s.links);
    if (s.ccsmStr || s.ccsmParts)
        Log("diag: CC String Merge output in the mod folders: strings package %s, merged parts %d (offline STBL merge tool, docs/304)",
            s.ccsmStr ? "yes" : "no", s.ccsmParts);
    if (s.bigIdx) Log("diag: %d packages with an index over %lu KB: script and CC-kind counts skip them", s.bigIdx, kUdIdxCap >> 10);
    UdListFlush(s.scripts);
    UdListFlush(s.names);
    if (s.files > 200) Log("diag: packages: %d more names not listed", s.files - 200);
    SFmt(g_udSum, "mods %d packages (%d script) %llu MB", s.files, s.script, s.bytes >> 20);
}

static void UdPacksLine() {  // HKLM\SOFTWARE\Sims (a 32-bit process reads WOW6432Node): one key per installed pack [inferred]
    HKEY k;
    UdList l;
    UdListBegin(l, "diag: registry packs:");
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Sims", 0, KEY_READ, &k) == ERROR_SUCCESS) {
        wchar_t name[256];
        for (DWORD i = 0;; i++) {
            DWORD n = 256;
            if (RegEnumKeyExW(k, i, name, &n, NULL, NULL, NULL, NULL) != ERROR_SUCCESS) break;
            char a[256 * 3];
            CrUtf8(!_wcsnicmp(name, L"The Sims 3 ", 11) ? name + 11 : name, a, sizeof(a));
            UdListAdd(l, a);
        }
        RegCloseKey(k);
    }
    if (!l.items) UdListAdd(l, "none found");
    char c[24];
    SFmt(c, "(%d keys)", l.items);
    UdListAdd(l, c);
    UdListFlush(l);
}

// GPU: every display adapter (name, driver version, dedicated VRAM) from the display-class registry keys Windows keeps;
// no D3D / DXGI calls in the game process. Display: current mode of the primary monitor.
static void UdGpuLines() {
    DISPLAY_DEVICEW d = {sizeof(d)};
    char seen[4][128] = {};
    int ns = 0;
    for (DWORD i = 0; ns < 4 && EnumDisplayDevicesW(NULL, i, &d, 0); i++) {
        char name[128];
        CrUtf8(d.DeviceString, name, sizeof(name));
        bool dup = false;
        for (int k = 0; k < ns; k++) dup = dup || !strcmp(seen[k], name);
        if (dup) continue;
        SCpy(seen[ns++], name);
        char drv[64] = "?";
        DWORD vramMB = 0;
        // DeviceKey: \Registry\Machine\System\CurrentControlSet\Control\Video\{GUID}\0000
        const wchar_t* sub = wcsstr(d.DeviceKey, L"\\System\\");
        if (!sub) sub = wcsstr(d.DeviceKey, L"\\SYSTEM\\");
        HKEY k;
        if (sub && RegOpenKeyExW(HKEY_LOCAL_MACHINE, sub + 1, 0, KEY_READ, &k) == ERROR_SUCCESS) {
            wchar_t v[64];
            DWORD sz = sizeof(v);
            if (RegQueryValueExW(k, L"DriverVersion", NULL, NULL, (BYTE*)v, &sz) == ERROR_SUCCESS) CrUtf8(v, drv, sizeof(drv));
            u64 q = 0;
            sz = sizeof(q);
            if (RegQueryValueExW(k, L"HardwareInformation.qwMemorySize", NULL, NULL, (BYTE*)&q, &sz) == ERROR_SUCCESS) vramMB = (DWORD)(q >> 20);
            else {
                DWORD dw = 0;
                sz = sizeof(dw);
                if (RegQueryValueExW(k, L"HardwareInformation.MemorySize", NULL, NULL, (BYTE*)&dw, &sz) == ERROR_SUCCESS) vramMB = dw >> 20;
            }
            RegCloseKey(k);
        }
        Log("diag: gpu %s, driver %s, VRAM %lu MB%s", name, drv, vramMB, d.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE ? " (primary display)" : "");
    }
    DEVMODEW m = {};
    m.dmSize = sizeof(m);
    if (EnumDisplaySettingsW(NULL, ENUM_CURRENT_SETTINGS, &m))
        Log("diag: display %lux%lu @ %lu Hz, %d monitors", m.dmPelsWidth, m.dmPelsHeight, m.dmDisplayFrequency, GetSystemMetrics(SM_CMONITORS));
}

static DWORD UdFreeGB(const wchar_t* path) {
    ULARGE_INTEGER f;
    return GetDiskFreeSpaceExW(path, &f, NULL, NULL) ? (DWORD)(f.QuadPart >> 30) : 0xFFFFFFFF;
}

static DWORD WINAPI UdHeaderMain(LPVOID) {
    SetThreadPriority(GetCurrentThread(), THREAD_MODE_BACKGROUND_BEGIN);  // low CPU and I/O priority
    Sleep(15000);  // after the ASI loader's other plugins and out of the game's first start-up seconds
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    wchar_t bin[MAX_PATH], exe[MAX_PATH], p[MAX_PATH];
    UdBinDir(bin);
    GetModuleFileNameW(NULL, exe, MAX_PATH);
    char sha[65] = "?";
    CrFileSha(exe, sha);
    sha[12] = 0;
    PathFmt(p, L"%s.orig", exe);
    const u64 orig = UdFileSize(p);
    PathFmt(p, L"%s\\steam_api.dll", bin);
    char sv[40] = "";
    const u64 steamApi = UdFileSize(p);
    if (steamApi != ~0ull) UdFileVersion(p, sv, sizeof(sv));
    Log("diag: exe TS3W.exe %llu bytes, sha256 %s..., TS3W.exe.orig %s, steam_api.dll %s%s", UdFileSize(exe), sha,
        orig == ~0ull ? "absent" : "present", steamApi == ~0ull ? "absent" : "present v", sv);
    UdIniLines();
    UdBinLines(bin);
    UdPacksLine();
    UdGpuLines();
    wchar_t user[MAX_PATH];
    UserSims3Dir(user);
    wchar_t lower[MAX_PATH], prof[MAX_PATH] = L"";
    WCpy(lower, user);
    _wcslwr_s(lower);
    GetEnvironmentVariableW(L"USERPROFILE", prof, MAX_PATH);
    _wcslwr_s(prof);
    const bool userOk = GetFileAttributesW(user) != INVALID_FILE_ATTRIBUTES;
    Log("diag: Documents %s%s, TS3 user folder %s; free disk: game drive %lu GB, Documents drive %lu GB",
        wcsstr(lower, L"\\onedrive") ? "in OneDrive (synced: saves can lock or roll back)" : prof[0] && wcsstr(lower, prof) == lower ? "in the user profile" : "outside the user profile",
        wcsncmp(lower, L"\\\\", 2) ? "" : " (network path)", userOk ? "found" : "NOT found (localized name or moved: mods and saves not listed)",
        UdFreeGB(bin), userOk ? UdFreeGB(user) : 0xFFFFFFFF);
    if (userOk) {
        UdModsLines(user);
        UdSavesLine(user);
    }
    Log("diag: header done in %ld ms", UsSince(t0) / 1000);
    InterlockedExchange(&g_udScanDone, 1);
    SetThreadPriority(GetCurrentThread(), THREAD_MODE_BACKGROUND_END);
    return 0;
}

// ---------------------------------------------------------------------------------------------------------------------
// world load (ts3fixes text channel) and modules

static void UdModulesLines() {
    HMODULE mods[512];
    DWORD need = 0;
    if (!K32EnumProcessModules(GetCurrentProcess(), mods, sizeof(mods), &need)) return;
    wchar_t win[MAX_PATH], bin[MAX_PATH], p[MAX_PATH];
    GetWindowsDirectoryW(win, MAX_PATH);
    UdBinDir(bin);
    const size_t wn = wcslen(win), bn = wcslen(bin);
    UdList l;
    UdListBegin(l, "diag: loaded modules outside Windows (Bin = game folder):");
    int other = 0;
    for (DWORD i = 0; i < need / sizeof(HMODULE) && i < 512; i++) {
        if (!GetModuleFileNameW(mods[i], p, MAX_PATH) || !_wcsnicmp(p, win, wn)) continue;
        const bool inBin = !_wcsnicmp(p, bin, bn) && p[bn] == L'\\';
        const wchar_t* name = wcsrchr(p, L'\\');
        name = name ? name + 1 : p;
        if (inBin && !_wcsicmp(name, L"TS3W.exe")) continue;
        char a[MAX_PATH * 3], ver[40], item[MAX_PATH * 3 + 64];
        CrUtf8(name, a, sizeof(a));
        UdModVersion(mods[i], ver, sizeof(ver));
        SFmt(item, "%s%s%s%s", a, ver[0] ? " v" : "", ver, inBin ? "" : " (outside Bin)");
        if (!inBin) other++;
        UdListAdd(l, item);
    }
    UdListFlush(l);
    HMODULE d9 = GetModuleHandleW(L"d3d9.dll");
    const char* d9from = "not loaded";
    if (d9 && GetModuleFileNameW(d9, p, MAX_PATH)) d9from = !_wcsnicmp(p, bin, bn) ? "Bin (wrapper, e.g. DXVK)" : !_wcsnicmp(p, win, wn) ? "Windows (system d3d9)" : "other folder";
    Log("diag: d3d9.dll from %s; %d modules outside Windows and Bin (overlays, injectors)", d9from, other);
}

static const char* MdWorldEvent(const char* worldLine);  // memdiag.cpp: "travel,world-switch" / "world-switch" / NULL
static void VqFlush(const char* why);  // eafix.cpp: [EaCrashFixes] VbFreeDelay ring, blocks past their delay freed (docs/67 §44.1)
static char g_udTxt[480];  // the ts3fixes text line being received (UdTextMsg below)
static void UdWorldLoad() {  // sim thread, from the ts3fixes "world:" line
    const LONG n = InterlockedIncrement(&g_udWorlds);
    g_udWorldTick = GetTickCount();
    Log("diag: world load #%ld, uptime %lu min, ts3native " TS3NATIVE_VERSION ", %s", n, (GetTickCount() - g_udT0) / 60000,
        g_udScanDone ? g_udSum : "mods scan still running");
    UdMemAsk("diag: memory at world load #%ld", n, MdWorldEvent(g_udTxt));
    if (n == 1) UdModulesLines();
    CpWorldLoad();
    char ev[32];
    SFmt(ev, "world load #%ld", n);
    GcCapWindow(true, ev);  // gcgrow.cpp: [GC] BlackListCapKB strict while the world plays
    InterlockedIncrement(&g_utbWorlds);  // unseentable.cpp: a new [UnseenTable] generation at the next ask
    FpgCensus((int)n);  // discourage.cpp: one pass inside the load screen (docs/89 §17)
}

// ts3fixes text channel (UserDiag.cs): Route.GetOption2 with optHi = 0x87000000 | op << 16, 4 ASCII bytes in optLo.
// op 0 = begin a line, 1 = append (NUL pads), 2 = end: log it as "ts3fixes: <line>". Answer 1 = accepted; with [UserDiag]
// off 0, so ts3fixes stops at the first message. Without ts3native the game answers false (no RouteOption2 name there).
// Every op has a row in docs/registry.md "UserDiag ops" (node tools/registry.ts --self-check). Ops 3-5 memdiag.cpp; op 6 and "played: " lines played.cpp (docs/14 section 8.6); op 7 compaction.cpp (docs/204); op 8 [AutShadow] Unseen.
// docs/247 §11.1: test-only hitch-cause lines (HitchCause.cs, 120 a minute at most) lost to the shared 400: ufplan: and play: use those up.
static const LONG kUdHitchLines = 6000;
static const LONG kUdUfPlanLines = 30000;  // ufplan: disk guard (~3 MB); ts3fixes sends at most 120 a minute (UnseenFallback.cs)
// Test-only hitch and lock lines from ts3fixes (kHitchCauseHooks): their own, larger cap. The shared 400-line cap below
// silently cut syncwait/socialfinish/hourlypass lines after ~1,000 sync waits (docs/546 §9, 2026-11-14).
static bool UdHitchLine(const char* s) {
    static const char* const kPrefixes[] = {"boatreplan:", "gangway:", "owreset:", "alarmtime:", "lotpass:", "syncwait",
                                            "socialfinish:", "socialreceivefail:", "hourlypass:", "spawnplace:",
                                            "replanlog",   // replanlog: docs/261 L1, ts3fixes caps its own (2000 lines a session)
                                            "ufplansplit:", "planwait:"};  // ufplansplit fell under the shared 400 before (the A/B arms got ~100 lines each)
    for (const char* p : kPrefixes)
        if (!strncmp(s, p, strlen(p))) return true;
    return false;
}
static const DWORD kUdTextHi = 0x87000000;  // 0x86000000 exact = the stuck-check PROBE mark (docs/163 §10)
static int g_udTxtN;
static LONG g_udTxtLines;  // all "other" lines this session (disk guard kUdTxtTotal)
// Other lines: one cap per prefix (text up to the first ':' or 24 chars) so one chatty sender (ufplansplit, callcensus,
// syncwait) cannot drop every later fix's lines. Fixed table, no allocation; keys past kUdKeyMax share one bucket.
static const int kUdKeyMax = 64, kUdKeyLen = 24;
static const LONG kUdTxtTotal = 50000;
static LONG g_udPerKey = 400;  // [UserDiag] LinesPerPrefix
static char g_udKey[kUdKeyMax][kUdKeyLen + 1];
static LONG g_udKeyLines[kUdKeyMax + 1];  // [kUdKeyMax] = overflow bucket
static int g_udKeys;
static void UdOtherLine(const char* t) {
    int n = 0;
    while (n < kUdKeyLen && t[n] && t[n] != ':') n++;
    int k = 0;
    while (k < g_udKeys && (strncmp(g_udKey[k], t, n) || g_udKey[k][n])) k++;
    if (k == g_udKeys && k < kUdKeyMax) memcpy(g_udKey[k], t, n), g_udKey[k][n] = 0, g_udKeys++;
    const LONG c = g_udKeyLines[k];
    if (c <= g_udPerKey) g_udKeyLines[k]++;  // saturates one past the cap: the capped line is logged once
    if (g_udTxtLines >= kUdTxtTotal) {
        if (g_udTxtLines == kUdTxtTotal) g_udTxtLines++, Log("ts3fixes: other lines capped at %ld in total (later ones dropped)", kUdTxtTotal);
        return;
    }
    if (c < g_udPerKey) g_udTxtLines++, Log("ts3fixes: %s", t);
    else if (c == g_udPerKey) Log("ts3fixes: %s lines capped at %ld", k < kUdKeyMax ? g_udKey[k] : "(overflow keys)", g_udPerKey);
}
static void MdMark(const char* tag);  // memdiag.cpp
static void MsLine(const char* line);  // memdiag.cpp: [MemDiag] suspect counters from ts3fixes
static u8 MsOp(int op);                // memdiag.cpp: ops 3-5 (on / sample wanted / self-test wanted)
static u8 CtOp(int op, DWORD lo);      // castrim.cpp: ops 14-19, the save sweep's keep list and pump (docs/539 §6)
static u8 MdtOp(DWORD lo, DWORD hi);   // modtime.cpp: op 61, [Diag] ModTime (docs/298)
static u8 PcOp(DWORD lo, DWORD hi);  // pccheck.cpp: op 62, [PcCheck] (docs/299)
static u8 FglInsideOp(DWORD lo);  // fglprof.cpp: op 48, ts3fixes fglinbound arms / ends the indoors stage's search (docs/682 §9)
static u8 AdOp(DWORD lo, DWORD hi);  // adaptdiag.cpp: op 63, [AdaptDiag] (docs/316)
static u8 UdTextMsg(DWORD lo, DWORD hi) {
    if (!g_udOn) return 0;
    switch ((hi >> 16) & 0xFF) {
        case 61: return MdtOp(lo, hi);  // docs/298 [Diag] ModTime: on? / sim hour starts / world quit / notice ready? / notice bit
        case 3: case 4: case 5: return MsOp((hi >> 16) & 0xFF);
        case 6: return PlAnswer();  // played.cpp: store ready / household played (docs/14 section 8.6)
        case 7: return CpOp(lo);    // compaction.cpp: [Compaction] verdict and steps (docs/204)
        case 50: return g_ilpTuneIso ? 1 : 0;  // docs/339 ilpatch.cpp: [IlPatch] ilp_tuneisolate armed (ts3fixes late init of ts3agent)
        case 8: return (u8)g_asLiveUnseen;  // autshadow-run.cpp: [AutShadow] Unseen=1 (docs/222); no icalls when [AutShadow] is off
        case 10: case 11: KdScopeSet(lo, ((hi >> 16) & 0xFF) == 10 ? 1 : 2, hi & 0xFFFF); return 1;  // docs/197 §7: UfWhy of route lo, before its START or sync plan; hi 0-15: its routefail interaction id (docs/226)
        case 12: KdScopeClear(lo); GvaPlanEnd(); if (g_pfH == lo) g_pfH = 0; if (g_dsH == lo) g_dsH = 0; return 1;  // docs/631: a sync plan's PlayerFirst mark ends with it too  // docs/197 §7: route lo's plan is over (docs/250 §7.0: gvattr's plan end)
        case 35: return GvaSrcMsg(lo);  // docs/250 §7.0 (gvro.cpp): the next plan's source class and scope, or "gvattr on?"
        case 63: return AdOp(lo, hi);  // docs/316 [AdaptDiag]: activity tag / install check missing / world quit / swapinvokediag wanted
        case 62: return PcOp(lo, hi);  // docs/299 [PcCheck]: problem flag lo set? / sim hour ended / world quit (62: same op as the docs/298 diag branch)
        case 37: PfSet(lo); return g_pfMode ? 1 : 0;  // docs/631 [RouteAsync] PlayerFirst: route lo is the player's (ts3fixes playerfirst), before its START; 1 = honoured
        case 36: return DmxScriptOp(lo, hi & 0xFFFF);  // hostcalls.cpp: DoorMemoX=3 managed door-input generation (ts3fixes DoorGen.cs)
        case 42: return DmxKeyOp(lo, hi & 0xFFFF);     // hostcalls.cpp: the last door memo x mismatch for ts3fixes to name (DoorGen.cs)
        case 40: return DsClassOp(lo, hi);  // docs/674 doorshare.cpp: route lo's Sim class (hi 0-15), before its START; 1 = DoorShare on
        case 48: return FglInsideOp(lo);    // docs/682 §9: lo 1 = this thread's next FindGoodLocation search is the indoors stage, 0 = over; 1 = [FglInside] installed
        case 49: return LhOp(hi & 0xFFFF);  // docs/321 §9 (lotstream.cpp): ts3fixes LotHub.cs lot event queue (pop / id bit / kind / ready)
        case 41: return DsNoteOp(lo, hi);   // docs/674: the door answer just given is shareable (lo = hash of the ask, hi 0-15 = kind)
        case 13: KdScopeSet(lo, 3, hi & 0xFFFF); return 1;  // docs/197 §7: a seen NPC (KdSeenNpcCeilMs); an old package never sends it
        case 14: case 15: case 16: case 17: case 18: case 19: return CtOp((hi >> 16) & 0xFF, lo);
        case 20: case 21: case 22: case 23: case 24: case 25: case 26: case 27: case 28: case 29:
#ifdef TS3N_RFTEST
        case 30: case 31: case 32: case 33: case 34:  // docs/89 §18 repro footprint-window
#endif
            return FpgOp((hi >> 16) & 0xFF, lo);  // discourage.cpp, [Discourage] GhostTest
        case 0: g_udTxtN = 0; return 1;
        case 1:
            for (int i = 0; i < 4; i++) {
                const char c = (char)(lo >> (8 * i));
                if (!c) break;
                if (g_udTxtN < (int)sizeof(g_udTxt) - 1) g_udTxt[g_udTxtN++] = c >= 0x20 && c <= 0x7E ? c : '?';
            }
            return 1;
        case 2:
            g_udTxt[g_udTxtN] = 0;
            if (!strncmp(g_udTxt, "memsus", 6)) { g_udTxtN = 0; MsLine(g_udTxt); return 1; }  // own lines and cap ([MemDiag] module 2)
            if (!strncmp(g_udTxt, "played: ", 8)) { g_udTxtN = 0; PlLine(g_udTxt + 8); return 1; }  // played.cpp logs what it does
            if (!strncmp(g_udTxt, "savecleanup: ", 13)) {  // per-action save cleanup lines (docs/14 section 8.6): own, larger cap
                static LONG s_scLines;
                if (s_scLines++ < 50000) Log("ts3fixes: %s", g_udTxt);
                g_udTxtN = 0;
                return 1;
            }
            if (!strncmp(g_udTxt, "stove-wall:", 11)) {  // the stove repro's per-arm lines: own cap (the shared one cut the log after 40 lines, 2026-11-07)
                static LONG s_swLines;
                if (s_swLines++ < 5000) Log("ts3fixes: %s", g_udTxt);
                g_udTxtN = 0;
                return 1;
            }
            if (!strncmp(g_udTxt, "rfia: ", 6)) { g_udTxtN = 0; RfIaName(g_udTxt); return 1; }  // docs/226: a routefail interaction name, not logged
            if (!strncmp(g_udTxt, "routefail", 9) || !strncmp(g_udTxt, "gohere", 6)) {  // docs/197 §7: own cap (disk guard only), the job's fields appended
                static LONG s_rfLines;
                char job[480];
                RfAppend(g_udTxt, job, sizeof(job));
                if (s_rfLines++ < 50000) Log("ts3fixes: %s%s", g_udTxt, job);
                g_udTxtN = 0;
                return 1;
            }
            if (!strncmp(g_udTxt, "ufplan:", 7)) {  // long plans per arm and scope: own cap (ts3fixes rate-caps them), arm + wall stamp appended
                static LONG s_ufLines;
                if (s_ufLines++ < kUdUfPlanLines) Log("ts3fixes: %s, arm %s, at %lu ms", g_udTxt, AbArmTag(), GetTickCount());
                else if (s_ufLines == kUdUfPlanLines + 1) Log("ts3fixes: ufplan: lines capped at %ld", kUdUfPlanLines);
                g_udTxtN = 0;
                return 1;
            }
            if (UdHitchLine(g_udTxt)) {  // own, larger cap
                static LONG s_hcLines;
                if (s_hcLines++ < kUdHitchLines) Log("ts3fixes: %s", g_udTxt);
                else if (s_hcLines == kUdHitchLines + 1) Log("ts3fixes: hitch-cause lines capped at %ld", kUdHitchLines);
                g_udTxtN = 0;
                return 1;
            }
            UdOtherLine(g_udTxt);  // per-prefix cap + total disk guard: a looping sender cannot fill the disk or starve others
            if (!strncmp(g_udTxt, "world:", 6)) UdWorldLoad(), UafVerifyAll("world load"), F5wEvent("world load", g_udWorlds), VqFlush("world load"), LotHubFire(LH_WORLD_LOAD, NULL);  // F5wEvent: docs/539 §21; LotHubFire: lotstream.cpp CP-1
            else if (!strcmp(g_udTxt, "world quit")) InterlockedIncrement(&g_udQuits), LotHubFire(LH_WORLD_QUIT, NULL), GcCapWindow(false, "world quit"), UafVerifyAll("world quit"), F5wEvent("world quit", g_udQuits), VqFlush("world quit");  // gcgrow.cpp: lenient on the load screen
            else if (!strncmp(g_udTxt, "mem: ", 5)) MdMark(g_udTxt + 5);  // [MemDiag] event mark (ts3agent mem_mark)
            g_udTxtN = 0;
            return 1;
    }
    return 0;
}

// ---------------------------------------------------------------------------------------------------------------------
// save trail (savewrite.cpp, rtsites.cpp, discourage.cpp call these; all no-ops without a save on this thread)

static const char* volatile g_udPhase;
static const char* volatile g_udWaitWhat;
static volatile DWORD g_udPhaseTick, g_udWaitTick, g_udSaveTick, g_udSaveTid;
static HANDLE g_udDog, g_udDogEv;
static LONG g_udSaves;
static wchar_t g_udSaveDir[MAX_PATH];  // <Saves>\<name>.sims3 of the running save (from the save info), "" = unknown
static DWORD g_udDogMs = 5000;  // watchdog period (selftest: shorter)
static const DWORD kUdLongWaitMs = 1000;

static bool UdOnSaveThread() { return g_udOn && g_udSaveTick && GetCurrentThreadId() == g_udSaveTid; }

static void UdPhase(const char* p) {
    if (!UdOnSaveThread()) return;
    const DWORD now = GetTickCount();
    if (g_udPhase) Log("save: < %s %lu ms", g_udPhase, now - g_udPhaseTick);
    g_udWaitWhat = NULL;
    g_udPhaseTick = now;
    g_udPhase = p;
    if (p) Log("save: > %s (+%lu ms)", p, now - g_udSaveTick);
}

static void UdWait(const char* what) {  // what = NULL: the wait ended
    if (!UdOnSaveThread()) return;
    const DWORD now = GetTickCount();
    if (!what && g_udWaitWhat && now - g_udWaitTick >= kUdLongWaitMs) Log("save: wait for %s took %lu ms", g_udWaitWhat, now - g_udWaitTick);
    g_udWaitTick = now;
    g_udWaitWhat = what;
}

static void UdSaveDir(const wchar_t* dir) { if (UdOnSaveThread()) WCpy(g_udSaveDir, dir); }

static int UdJobs(int state) {
    int n = 0;
    for (int i = 0; i < kJobs; i++) n += g_jobs[i].state == state;
    return n;
}

// "route job running (handle 0x25000012) / none, queued 2, parked 0, deferred footprints 3, +0x918 owner tid 1234 (the sim) / free"
static void UdRouteState(char* out, size_t cap) {
    const LONG owner = ts3native_counters.rgOwnerTid;
    char o[48];
    if (!owner) SCpy(o, "free");
    else SFmt(o, "tid %ld%s", owner, (DWORD)owner == g_async.owner ? " (sim)" : (DWORD)owner == g_workerTid ? " (route worker)" : "");
    char job[48] = "none";
    if (g_async.state == A_RUNNING) SFmt(job, "running (handle 0x%08lX)", g_async.handle);
    SFmt(out, cap, "route job %s, queued %d, parked %d, deferred footprints %d, +0x918 %s, gates open %ld", job, UdJobs(J_QUEUED),
              UdJobs(J_PEND), g_discCount, o, g_rgOffSimOpen);
}

static DWORD WINAPI UdDogMain(LPVOID) {
    for (;;) {
        if (WaitForSingleObject(g_udDogEv, g_udDogMs) != WAIT_TIMEOUT) break;
        const DWORD now = GetTickCount();
        const char* p = g_udPhase;
        const char* w = g_udWaitWhat;
        char wt[96] = "", rs[200];
        if (w) SFmt(wt, ", waiting for %s for %lu s", w, (now - g_udWaitTick) / 1000);
        UdRouteState(rs, sizeof(rs));
        // docs/188 §6: the address-space state of a stuck save (a walk on this thread, ~5-20 ms per 5 s line)
        UdMemStat ms;
        UdMemWalk(ms, NULL);
        const DWORD big = (DWORD)(ms.big1 >> 20);
        char low[48] = "";
        if (big < g_udLowMB) SFmt(low, " - LOW (under %lu MB)", g_udLowMB);
        Log("save: still running after %lu s: phase %s for %lu s%s; %s; backup worker %s %ld files %ld MB; largest free %lu MB%s", (now - g_udSaveTick) / 1000,
            p ? p : "?", (now - g_udPhaseTick) / 1000, wt, rs, g_sjActive ? "copying," : "idle,", g_sjFiles, g_sjKb >> 10, big, low);
    }
    if (g_udSaveDir[0]) {  // after the save: its folder size, off the sim thread
        int files = 0;
        const u64 b = UdTreeBytes(g_udSaveDir, 0, &files);
        Log("save: folder now %d files, %llu MB", files, b >> 20);
    }
    return 0;
}

static void UdSaveStart(int travelSave, int traveling) {
    F5wEvent(travelSave & 0xFF ? "travel save start" : "save start", g_udSaves + 1);  // docs/539 §21 (any [UserDiag] setting)
    if (!g_udOn) return;
    if (g_udDog) {  // the previous save's watchdog (it only sized a folder after that save)
        WaitForSingleObject(g_udDog, 2000);
        CloseHandle(g_udDog);
        g_udDog = NULL;
    }
    g_udSaveTid = GetCurrentThreadId();
    g_udSaveTick = GetTickCount();
    g_udPhase = g_udWaitWhat = NULL;
    g_udSaveDir[0] = 0;
    char rs[200];
    UdRouteState(rs, sizeof(rs));
    const LONG n = ++g_udSaves;
    // trigger: the native save cannot tell a manual save from NRaas Saver; travel flags come from the call
    Log("save: start #%ld, %s, uptime %lu min, save mode %ld, flush mode %ld (previous flush %s)", n,
        travelSave & 0xFF ? "travel save" : traveling & 0xFF ? "traveling" : "normal save", (g_udSaveTick - g_udT0) / 60000,
        ts3native_counters.saveMode, ts3native_counters.flushMode, g_fj.thread ? "still running" : "done");
    Log("save: at start %s", rs);
    UdMemAsk("save: memory at start #%ld", n, travelSave & 0xFF ? "travel-save" : traveling & 0xFF ? "traveling" : NULL);
    MdSaveStart(travelSave & 0xFF);
    if (!g_udDogEv) g_udDogEv = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (g_udDogEv) {
        ResetEvent(g_udDogEv);
        g_udDog = CreateThread(NULL, 64 * 1024, UdDogMain, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL);
    }
    UdPhase("prepare");
}

static void UdSaveEnd(DWORD r) {
    if (!UdOnSaveThread()) return;
    UdPhase(NULL);
    Log("save: end #%ld result %lu after %lu ms", g_udSaves, r, GetTickCount() - g_udSaveTick);
    UdMemAsk("save: memory at end #%ld", g_udSaves);
    CpSaveEnd(r);
    UafVerifyAll("save end");
    F5wEvent("save end", g_udSaves);  // docs/539 §21  // docs/539 §17 [UafCheck] (no-op when off)
    g_udSaveTick = 0;
    if (g_udDogEv) SetEvent(g_udDogEv);  // the watchdog then sizes the save folder and ends
}

// Save_WritePackage 0xAAC110 (thiscall) calls the native pre-save listeners 0xAABB80 at 0xAAC2F3, World_Save 0xC6D460 at
// 0xAAC320, the post-save listeners 0xAABBC0 at 0xAAC34A [verified disassembly 1.67.2: each listener loop is thiscall with
// one stack argument, ret 4, returns al; a false result ends the write with 0xB / 0xD]. Ours only mark the phases.
static const DWORD UD_PRE_SITE = TS3A(0x00AAC2F3), UD_PRE = TS3A(0x00AABB80), UD_POST_SITE = TS3A(0x00AAC34A), UD_POST = TS3A(0x00AABBC0);
typedef DWORD(__fastcall* UdListenFn)(void* self, void* edx, void* arg);  // ret 4
static UdListenFn g_udPreOrig = (UdListenFn)(uintptr_t)UD_PRE, g_udPostOrig = (UdListenFn)(uintptr_t)UD_POST;
static DWORD __fastcall UdPreHook(void* self, void*, void* arg) {
    UdPhase("write: pre-save listeners");
    const DWORD r = g_udPreOrig(self, NULL, arg);
    UdPhase((u8)r ? "write: world save (lots, script state)" : "write: pre-save listeners FAILED, write ends");
    return r;
}
static DWORD __fastcall UdPostHook(void* self, void*, void* arg) {
    UdPhase("write: post-save listeners");
    const DWORD r = g_udPostOrig(self, NULL, arg);
    UdPhase((u8)r ? "write: package commit" : "write: post-save listeners FAILED, write ends");
    return r;
}
static const CallSite kUdSites[] = {{UD_PRE_SITE, UD_PRE, (void*)UdPreHook}, {UD_POST_SITE, UD_POST, (void*)UdPostHook}};

// ---------------------------------------------------------------------------------------------------------------------

// Ini older than the build (log 1210b: an m1201 asi with an 11-25 ini ran without the [MonoJit] keys the release turns on,
// 21 "IL hash is not a known one" refusals, nothing said why). [UserDiag] IniStamp names the defaults a shipped ini carries;
// bump it together with TS3NATIVE_INI_STAMP whenever a shipped ini default changes (build.yml refuses a release where the two
// differ). An ini without the key predates the stamp: with [MonoJit] YieldBodies (shipped from v0.3.3) it is the v0.3.3 ini,
// without it older. Diag only: missing keys keep their code defaults, nothing is switched on here.
#define TS3NATIVE_INI_STAMP "2026-12-03"
static const char* const kUdIniV033 = "2026-12-03";  // the v0.3.3 ini's defaults (the first stamp)
// Pure (selftest): the ini's effective stamp into out ("" = before v0.3.3); <0 older than the build, 0 same, >0 newer
static int UdIniAge(const char* stamp, bool hasYieldBodies, char* out, size_t cap) {
    SCpy(out, cap, stamp[0] ? stamp : hasYieldBodies ? kUdIniV033 : "");
    const int c = strcmp(out, TS3NATIVE_INI_STAMP);
    return c < 0 ? -1 : c > 0 ? 1 : 0;
}

static void UdIniStampCheck(const wchar_t* ini) {
    wchar_t w[32], yb[8];
    GetPrivateProfileStringW(L"UserDiag", L"IniStamp", L"", w, 32, ini);
    GetPrivateProfileStringW(L"MonoJit", L"YieldBodies", L"", yb, 8, ini);
    char stamp[32], eff[32];
    CrUtf8(w, stamp, sizeof(stamp));
    const int age = UdIniAge(stamp, yb[0] != 0, eff, sizeof(eff));
    const char* shown = stamp[0] ? stamp : eff[0] ? "none, v0.3.3" : "none, before v0.3.3";
    if (age < 0) {
        Log("WARN ini older than this ts3native (ini %s, build " TS3NATIVE_INI_STAMP "): take the ini from the release; keys it lacks "
            "keep their code defaults (mostly off)", shown);
        SFmt(g_crIniTag, "ini: OLDER than this ts3native (ini %s, build " TS3NATIVE_INI_STAMP ")\r\n", shown);
    } else if (age > 0)
        Log("diag: ini %s is newer than this ts3native (build " TS3NATIVE_INI_STAMP ")", shown);
}

// DllMain part: cheap facts only (no file reads but the ini). Returns true when on (the log stays open).
static bool ApplyUserDiag(const wchar_t* ini) {
    g_udT0 = GetTickCount();
    if (!GetPrivateProfileIntW(L"UserDiag", L"Enabled", 1, ini)) { Log("user diag off (Enabled=0)"); return false; }
    g_udOn = true;
    WCpy(g_udIni, ini);
    const int lowMB = (int)GetPrivateProfileIntW(L"UserDiag", L"LowSpaceMB", 256, ini);
    g_udLowMB = lowMB < 64 ? 64 : lowMB > 1024 ? 1024 : (DWORD)lowMB;
    const int perKey = (int)GetPrivateProfileIntW(L"UserDiag", L"LinesPerPrefix", 400, ini);
    g_udPerKey = perKey < 10 ? 10 : perKey > 10000 ? 10000 : perKey;
    wchar_t exe[MAX_PATH];
    GetModuleFileNameW(NULL, exe, MAX_PATH);
    if (!g_crExe[0]) WCpy(g_crExe, exe);  // scrubber needles (crashreport.cpp fills them only with [CrashReport] on)
    if (!g_crUser[0]) UserSims3Dir(g_crUser);
    CrInitNeedles();
    if (!g_crSys[0]) CrSysInit();
    char ver[40];
    UdModVersion(GetModuleHandleW(NULL), ver, sizeof(ver));
    const int cls = UdInstallClass(exe);
    // supported = the exe the addresses were made for (same PE timestamp + SizeOfImage as the host check), wherever it is
    // installed; the folder only names the install class (a Steam 1.67 exe copied to another folder reads file version
    // 0.0.0.32 and class "other folder" and was logged UNSUPPORTED before, though every patch applied)
    const u8* hb = (const u8*)GetModuleHandleW(NULL);
    const IMAGE_NT_HEADERS* hn = (const IMAGE_NT_HEADERS*)(hb + ((const IMAGE_DOS_HEADER*)hb)->e_lfanew);
    const bool host = Ts3HostImageOk(hn);
    Log("diag: ts3native " TS3NATIVE_VERSION " (built " __DATE__ "), send this whole file (ts3native.log next to TS3W.exe) with a report");
#ifdef TS3A_TABLE
    Log("diag: edition %s, game exe file version %s, install class %s%s", host ? TS3A_HOST_NAME : "unknown", ver[0] ? ver : "?", kUdClass[cls],
        host ? " - supported" : " - UNSUPPORTED, this ts3native build supports " TS3A_HOST_NAME " only");
#else
    const bool steam = host || cls == UD_STEAM;
    Log("diag: edition %s, TS3W.exe file version %s, install class %s%s", steam ? "Steam" : "not Steam", ver[0] ? ver : "?", kUdClass[cls],
        !host ? " - UNSUPPORTED, ts3native supports the Steam TS3W.exe only (other exes skip patches whose bytes differ)" : "");
#endif
    UdIniStampCheck(ini);
    char sys[512];
    // g_crSys = "cpu: ...\r\nram: ...\r\nos: ...\r\nlarge address aware: ...\r\n": one log line each
    char* ctx2 = NULL;
    SCpy(sys, g_crSys);
    for (char* t = strtok_s(sys, "\r\n", &ctx2); t; t = strtok_s(NULL, "\r\n", &ctx2)) Log("diag: %s", t);
    if (ts3native_counters.saveReady) PatchCalls("user diag save phases", kUdSites, 2);
    else Log("user diag: save phase lines need [SaveWrite] Enabled=1 (the save entry hooks); header and world lines still on");
    HANDLE t = CreateThread(NULL, 256 * 1024, UdHeaderMain, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL);
    if (t) CloseHandle(t);
    ApplyMemDiag(ini);  // its "diag: mem" lines ride on these samples; first: it sets the worker's period
    g_udMemEv = CreateEventW(NULL, FALSE, FALSE, NULL);
    t = g_udMemEv ? CreateThread(NULL, 64 * 1024, UdMemMain, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL) : NULL;
    if (t) CloseHandle(t);
    else if (g_udMemEv) CloseHandle(g_udMemEv), g_udMemEv = NULL;  // no worker: samples run inline
    return true;
}

static void UdExit() {  // DLL_PROCESS_DETACH (normal quit)
    if (!g_udOn) return;
    Log("diag: exit after %lu min, %ld saves, %ld world loads", (GetTickCount() - g_udT0) / 60000, g_udSaves, g_udWorlds);
    UdMemSample("diag: memory at exit");  // inline: the worker is gone (ExitProcess ends other threads before DLL_PROCESS_DETACH)
}

static void UdInfoDir(const unsigned char* info) {  // SaveInfoHook: <Saves>\<name>.sims3 from info+0x430 (as SaveJobPaths)
    if (!UdOnSaveThread() || !info) return;
    const wchar_t* nhd = (const wchar_t*)(info + kInfoNhdPath);
    if (!Readable(nhd, 520 * sizeof(wchar_t)) || wcsnlen(nhd, 520) >= MAX_PATH || !EndsWithI(nhd, L".nhd")) return;
    wchar_t d[MAX_PATH];
    WCpy(d, nhd);
    CutLast(d);
    if (EndsWithI(d, L".sims3")) UdSaveDir(d);
}
