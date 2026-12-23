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
// +0x40/+0x41/+0x42 = 0, the package of the lot's stream context +0x3A8 is a DBPF package (0xFB2600 or the world database
// subclass 0x01048DA0, path +0x24/+0x28; or PackedStream 0x00FFD790, path +0x1C/+0x20, the new-game class; V-660-2..4, V-660-8) whose path ends in .world (a save load reads the .nhd and its script
// objects bind by save index, V-660-5: never skipped, refusal 11) and the lot is on that world file's skip list (lw\clouded\skip\<key>.txt,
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
// lw\clouded\<world key>\<game guid>\born.<clock ticks>.txt (written to .tmp, renamed), never pruned (§53 S2: an older save needs its own), ledger
// lw\clouded\ledger.txt. Keyed by game guid + clock ticks (both pushed by ts3fixes each tick): the native save hook cannot
// rebuild ts3fixes' save-id key, and guid + ticks name the saved state exactly (Save As and backups included).
// A page-in is synchronous inside one script call on the sim thread, so no save can start while one is in flight (P3's
// multi-tick loader needs the save gate; docs/handoff/clouded-p3-1204.md).
//
// Re-cloud (docs/370 §75, RC1b): OutBegin / OutWrite / OutAbort write a loaded lot's object layer with EA's per-lot save into
// <guid dir>\page.<id>.<gen>.pkg + .hdr and add a CL_PAGED row; its page-in reads the page file. Called only by ts3fixes'
// re-cloud switch (default off) while Born=1; ts3fixes owns every never-re-cloud rule (household, active, referred lots).
//
// Household: the active lot is refused here; household home / property / near / referred / unknown-scope lots are paged in
// at once by ts3fixes (CloudedCore.Decide on live facts). [Experimental] HouseholdToo has no effect.

#ifndef TS3A_TABLE
typedef unsigned __int64 ClU64;
static const DWORD CL_SLOT = 0x0106528C, CL_EA_LOAD = 0x00C70320, CL_FIXUP = 0x00AB5130;
static const DWORD CL_WM_PP = 0x011ECBC4, CL_LOT_VT = 0x01065268, CL_LAYER_VT = 0x010641B0, CL_CTX_VT = 0x01043F8C, CL_PKG_VT = 0x00FB2600;
// the world database classes 0xC63500 opens (docs/51 V-660-4): DBPF subclass (World/userKey) and PackedStream; slot +0x0C kind id,
// slot +0x28 returns the path pointer (DBPF +0x24, PackedStream +0x1C) [verified, capstone 1.67]
static const DWORD CL_PKG_VT2 = 0x01048DA0, CL_PSTREAM_VT = 0x00FFD790;  // kind ids 0x2A43BD44 (both DBPF), 0x03C4B9A4
static const DWORD CL_NEW = 0x004E4170, CL_PKG_CTOR = 0x004A8F70, CL_CTX_CTOR = 0x007D76F0, CL_CTX_DTOR = 0x007D7760;
static const DWORD CL_SET_INIT = 0x00936EB0, CL_SET_FILL = 0x009375A0, CL_SET_DTOR = 0x00936CE0, CL_RD_CTOR = 0x007D3C30, CL_RD_DTOR = 0x007D3C60;
static const DWORD CL_TAB_CTOR = 0x007D69B0, CL_TAB_DTOR = 0x007D6660, CL_TAB_LOAD = 0x007D71C0, CL_NAMES = 0x00C71740, CL_SCENE = 0x00AC1130;
static const DWORD CL_TABLE_GROUP = 0x00F0B54D;
// re-cloud page-out (Atlas P1 OutBegin / OutWrite, docs/370 §75), Steam 1.67, re-read with capstone 2026-12-04: tagged new (cdecl,
// size/name/flags used), writer ctor / init / dtor (vtable 0x0101A218, ret 0), set mode (writes set+0x19, ret 4), script save begin
// (sets ctx+0x41, ret 0), lot vtable +0x28 = 0xC6F520 (ret 0xC), table save (ret 0x14), script save end 0x94F3D0 (ctx vtable +0x1C
// 0x94F640 calls it for a per-lot save: clears ctx+0x41 and writes the script stream into the stream context, ret 4)
static const DWORD CL_NEW_TAGGED = 0x004E41F0, CL_WR_CTOR = 0x007D3F70, CL_WR_INIT = 0x007D4420, CL_WR_DTOR = 0x007D3EC0, CL_SET_MODE = 0x00936DB0;
static const DWORD CL_SCRIPT_SAVE = 0x0094ED90, CL_SCRIPT_END = 0x0094F3D0, CL_LOT_SAVE = 0x00C6F520, CL_TAB_SAVE = 0x007D6710;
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

// CL_IC_VERSION: the internal-call surface (2 = Mark op 9 + RhRec what 10..13, docs/370 sec. 62.7); the export struct stays CL_VERSION
static const int CL_VERSION = 1, CL_IC_VERSION = 2, CL_MAX = 512, CL_KEEP = 5;  // docs/370 §53 S2: manifests are never pruned; CL_KEEP only sizes the page-prune scan
// Skip-list row layout: ONE table, docs/370 §55 (managed twin: CloudedCore kFlag* / kExt*). Two 32-bit words per row.
// flags: 0 FOREIGN, 1 VACANT, 2 REFILL, 3 WBDATA (native), 4 KEEPS, 5 PROXY, 6-22 reader-proxy record (§52, written by
//        managed CloudedReaderProxyCore: kinds 6-8, window start 9-15, window end 16-22), 23 PAGED (re-cloud page row), 24-31 stored venue type (§60 B3)
// ext:   0-3 houseboat unit (§44, 1..15, a unit past 15 stays loaded), 4-7 lever 3c (Cwt 4, Pick 5, NotEmpty 6, CeSpawner 7),
//        8-30 lever 3c pick cost (§47), 31 adventure-key tomb lot (§70.4 kExtAdvKeys). Every ext bit is ts3fixes' own,
//        stored as given. 't' lines: the mark's adventure keys of those rows (§70.5, ClParseKeys).
static const DWORD CL_KEEPS = 0x10, CL_PROXY = 0x20;  // 16: born with its kept objects (docs/370 §56); 32: reader proxy, managed due rules (§52)
static const DWORD CL_PROXY_KINDS = 0x000001C0u, CL_PROXY_WSTART = 0x0000FE00u, CL_PROXY_WEND = 0x007F0000u;  // §55 / §52 reader-proxy record (managed), stored and returned as is
static const DWORD CL_PAGED = 0x00800000u, CL_VTYPE = 0xFF000000u;  // §55; CL_PAGED: re-cloud page row (§75); CL_VTYPE: docs/370 §60 B3 stored venue type (managed reads it back)
static const DWORD CL_EXT_UNIT = 0x0000000Fu, CL_EXT_CWT = 0x10, CL_EXT_PICK = 0x20, CL_EXT_NOTEMPTY = 0x40, CL_EXT_CESPAWNER = 0x80,
                   CL_EXT_COST = 0x7FFFFF00u, CL_EXT_ADVKEYS = 0x80000000u;  // §55 ext word: §44 unit, §47 lever 3c, §70.4 adventure keys
static const DWORD CL_FOREIGN = 1, CL_VACANT = 2, CL_REFILL = 4, CL_WBDATA = 8;  // row flags: objects of another source; vacant home; refill from the current file; the mark load ran EA's world-builder step with data (docs/370 §27: page-in replays it)
static const DWORD CL_NATIVE_ONLY = CL_FOREIGN | CL_REFILL;  // set by native only; every other bit is ts3fixes' own row data, stored as given (docs/370 §47: descendant pick record, cause-effect spawner)
// CL_PAGED (bit 23): re-clouded (docs/370 §21): the source is the page file <guid dir>page.<id>.<gen>.pkg, not the world file;
// a paged row has a 7th column, its page generation. CL_SAME lives in `defer` (in memory only, never written): a paged lot
// unchanged since the world file (saved as a born row).
static const DWORD CL_SAME = 0x200;
struct ClLot { ClU64 id; DWORD count, census, worth, flags, defer, ext, gen; };  // ext: §55 second row word (6th column); defer: CL_DEF_* bits + CL_SAME, this session only (never in a file); gen: 7th column, CL_PAGED rows only

// ts3native_clouded (docs/370 §3): Atlas reads it with GetProcAddress; Abi 1. Counters are this block's own (no
// ts3native_counters slot). RegisterPageSource / RegisterPolicy keep the caller's pointer for Abi 1 (no call site yet).
struct Ts3nClouded {
    LONG version, abi, enabled;
    int(__cdecl* RegisterPageSource)(void* fn);
    int(__cdecl* RegisterPolicy)(void* fn);
    int(__cdecl* PageIn)(DWORD lo, DWORD hi);  // sim thread only
    volatile LONG calls, skipped, pagedIn, pageFail, refills, manifestsWritten, manifestsRead, faults;
    // appended (§57, [Clouded] RecordSkip; Abi stays 1): ids = object ids of the lot's world-file records. PageOutObjects only records
    // objects the caller already destroyed; both return a count or < 0. Sim thread only.
    int(__cdecl* PageInObjects)(DWORD lo, DWORD hi, const unsigned __int64* ids, int n);
    int(__cdecl* PageOutObjects)(DWORD lo, DWORD hi, const unsigned __int64* ids, int n);
};
static int __cdecl ClRegSource(void* fn);
static int __cdecl ClRegPolicy(void* fn);
static int __cdecl ClExportPageIn(DWORD lo, DWORD hi);
static int __cdecl RkExportPageIn(DWORD lo, DWORD hi, const unsigned __int64* ids, int n);
static int __cdecl RkExportPageOut(DWORD lo, DWORD hi, const unsigned __int64* ids, int n);
extern "C" __declspec(dllexport) Ts3nClouded ts3native_clouded = {CL_VERSION, 1, 0, ClRegSource, ClRegPolicy, ClExportPageIn, 0, 0, 0, 0, 0, 0, 0, 0, RkExportPageIn, RkExportPageOut};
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
static int g_clBsOn, g_clBsN, g_clBsRow;  // docs/370 §64.5 born script state; row: 0 plain born, -2 refill, -3 page file
static char g_clWorld[128];
static LONG g_clWhy[13];  // 12: a lot on the record-skip pick list (§57) is never born whole
static const char* const kClWhy[12] = {"skip", "world loaded", "not a plain lot", "active lot", "script-context load flags set",
                                       "source not a DBPF file package", "not listed", "set full", "other world file", "fault", "lot type not listed",
                                       "source not a .world file (a save load: script state binds by save index, V-660-5)"};
static DWORD g_clSrcVt;  // vtable of the last refusal-5 source (log only)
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
// "<id hex> <objects> <census hex> <worth> [flags] [ext]" lines (§55: a 5-column row reads ext = 0), '#' comments; returns rows read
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
        unsigned long c = 0, h = 0, w = 0, f = 0, x = 0, g = 0;
        if (line[0] == '#' || sscanf_s(line, "%I64x %lu %lx %lu %lu %lu %lx", &id, &c, &h, &w, &f, &x, &g) < 1 || !id) continue;
        out[k].id = id, out[k].count = c, out[k].census = h, out[k].worth = w, out[k].flags = f, out[k].defer = 0, out[k].ext = x, out[k].gen = (f & CL_PAGED) ? g : 0;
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
    int v = 0;  // §55: version 2 adds the ext column; version 1 rows read ext = 0
    return sscanf_s(head, "# clouded born-skip %d size=%I64u time=%I64x", &v, size, time) == 3 && (v == 1 || v == 2);
}
// manifest: header line (path = rest of the line, UTF-8), one row per lot
static int ClFormat(char* out, size_t cap, ClU64 guid, ClU64 ticks, ClU64 size, ClU64 time, const wchar_t* src, const ClLot* lots, int n) {
    char path[MAX_PATH * 3];
    if (!WideCharToMultiByte(CP_UTF8, 0, src, -1, path, sizeof path, NULL, NULL)) return -1;
    int k = _snprintf_s(out, cap, _TRUNCATE, "clouded-born 1 guid=%016I64x ticks=%016I64x size=%I64u time=%016I64x src=%s\n", guid, ticks, size, time, path);
    for (int i = 0; i < n && k > 0 && (size_t)k < cap; i++) {
        const ClLot& r = lots[i];  // the generation column only on paged rows: a born row stays 6 columns (§55)
        const int m = (r.flags & CL_PAGED) ? _snprintf_s(out + k, cap - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu %lu %08lx\n", r.id, r.count, r.census, r.worth, r.flags, r.ext, r.gen)
                                           : _snprintf_s(out + k, cap - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu %lu\n", r.id, r.count, r.census, r.worth, r.flags, r.ext);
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
// ---- re-cloud page files (docs/370 §75): <guid dir>\page.<lot id 16 hex>.<generation 8 hex>.pkg, immutable, beside the manifests
// of the same game guid, so save-as / rename keep them (manifests are keyed by guid + clock ticks, never by the save name)
static bool ClPageNameParse(const wchar_t* name, ClU64* id, DWORD* gen) {
    unsigned long g = 0;
    if (wcslen(name) != 34 || _wcsnicmp(name, L"page.", 5) || name[21] != L'.' || _wcsicmp(name + 30, L".pkg")) return false;
    if (swscanf_s(name + 5, L"%16I64x", id) != 1 || swscanf_s(name + 22, L"%8lx", &g) != 1 || !g) return false;
    *gen = g;
    return true;
}
// a page file stays while a kept manifest or the live set names it (same lot, CL_PAGED, same generation)
static bool ClPageKept(ClU64 id, DWORD gen, const ClLot* rows, int n) {
    for (int i = 0; i < n; i++)
        if (rows[i].id == id && (rows[i].flags & CL_PAGED) && rows[i].gen == gen) return true;
    return false;
}
// a changed world file refills born rows only: a paged row's source is its page file (the lot's state at re-cloud time)
static DWORD ClPlanFlags(DWORD flags, int plan) { return plan == 1 && !(flags & CL_PAGED) ? flags | CL_REFILL : flags; }
static void ClPageName(wchar_t* out, size_t cap, ClU64 id, DWORD gen) { _snwprintf_s(out, cap, _TRUNCATE, L"page.%016I64x.%08lx.pkg", id, gen); }
// pages are immutable: a re-cloud takes the highest generation of the lot's page files + 1 (never a gap: an old manifest may name it); 0 = none left
static DWORD ClNextGen(ClU64 id, const wchar_t* const* names, int n) {
    DWORD best = 0;
    for (int i = 0; i < n; i++) {
        ClU64 pid = 0;
        DWORD g = 0;
        if (ClPageNameParse(names[i], &pid, &g) && pid == id && g > best) best = g;
    }
    return best == 0xFFFFFFFFu ? 0 : best + 1;
}
// the row a save writes: a paged lot unchanged since the world file (CL_SAME) is a plain born row (refilled from the world file,
// its page pruned); CL_SAME itself is never written
static void ClSaveRow(ClLot* r) {
    if ((r->flags & CL_PAGED) && (r->defer & CL_SAME)) r->flags &= ~CL_PAGED, r->gen = 0;
    r->defer &= ~CL_SAME;
}
// page sidecar <page>.hdr: Atlas PageHeader v1 (pagecore.h), 64 bytes, written last (a page without a valid header does not exist)
#pragma pack(push, 1)
struct ClPageHdr {
    DWORD magic;  // 'ATLP'
    WORD version, size;
    ClU64 lotId;
    DWORD generation, worldHash;
    ClU64 gameGuid, simTicks;
    DWORD linkStamp, pkgLength, pkgCrc, objectCount, censusHash;
    DWORD headerCrc;  // CRC-32 of the 60 bytes before it
};
#pragma pack(pop)
static_assert(sizeof(ClPageHdr) == 64, "ClPageHdr is the Atlas 64-byte PageHeader");
static const DWORD CL_HDR_MAGIC = 0x504C5441, CL_T_OBJECTS = 0x4D1A5589, CL_T_SCRIPT = 0x06B981ED;
static DWORD ClCrc32(const u8* p, size_t n) {
    DWORD c = 0xFFFFFFFF;
    for (size_t i = 0; i < n; i++) {
        c ^= p[i];
        for (int k = 0; k < 8; k++) c = (c >> 1) ^ (0xEDB88320 & (0 - (c & 1)));
    }
    return ~c;
}
static DWORD ClFnv(const char* s) {
    DWORD h = 2166136261u;
    for (; *s; s++) h = (h ^ (u8)*s) * 16777619u;
    return h;
}
static void ClHdrSeal(ClPageHdr* h) { h->magic = CL_HDR_MAGIC, h->version = 1, h->size = sizeof *h, h->headerCrc = ClCrc32((const u8*)h, 60); }
// NULL = the page and its header belong together and to this lot, generation, game and world
static const char* ClPageCheck(const u8* hb, DWORD hn, const u8* p, DWORD pn, ClU64 id, DWORD gen, ClU64 guid, DWORD world, DWORD stamp) {
    const ClPageHdr* h = (const ClPageHdr*)hb;
    if (!hb || hn != sizeof *h) return "header missing or not 64 bytes";
    if (h->magic != CL_HDR_MAGIC || h->version != 1 || h->size != sizeof *h) return "header magic or version";
    if (h->headerCrc != ClCrc32(hb, 60)) return "header crc";
    if (h->linkStamp != stamp) return "written by another game build";
    if (h->lotId != id || h->generation != gen) return "header of another lot or generation";
    if (h->gameGuid != guid || h->worldHash != world) return "header of another game or world";
    if (!p || pn != h->pkgLength || ClCrc32(p, pn) != h->pkgCrc) return "page missing, or its length or crc differ";
    return NULL;
}
// DBPF 2.0 index walk (Atlas pagecore.h Dbpf): resource count, -1 when not a complete package; *size = stored size of (type, inst)
static int ClDbpf(const u8* p, size_t n, DWORD type, ClU64 inst, DWORD* size) {
    *size = 0;
    if (n < 96 || memcmp(p, "DBPF", 4) || *(const DWORD*)(p + 4) != 2) return -1;
    const DWORD count = *(const DWORD*)(p + 36), isize = *(const DWORD*)(p + 44), ioff = *(const DWORD*)(p + 64);
    if (!count) return 0;
    if (ioff < 96 || isize < 4 || (ClU64)ioff + isize > n) return -1;
    const DWORD *q = (const DWORD*)(p + ioff), *end = (const DWORD*)(p + ioff + (isize & ~3u));
    DWORD flags = *q++, k[4] = {0, 0, 0, 0};
    for (int i = 0; i < 4; i++)
        if (flags & (1u << i)) {
            if (q >= end) return -1;
            k[i] = *q++;
        }
    for (DWORD e = 0; e < count; e++) {
        DWORD f[4];
        for (int i = 0; i < 4; i++)
            if (flags & (1u << i)) f[i] = k[i];
            else {
                if (q >= end) return -1;
                f[i] = *q++;
            }
        if (q + 4 > end) return -1;
        const DWORD off = q[0], fsz = q[1] & 0x7FFFFFFF;
        q += 4;
        if ((ClU64)off + fsz > n) return -1;
        if (f[0] == type && ((ClU64)f[2] << 32 | f[3]) == inst) *size = fsz;
    }
    return (int)count;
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

// The game's user folder: <Personal>\Electronic Arts\The Sims 3 (apex.cpp UserSims3Dir, what SHGetFolderPath(CSIDL_PERSONAL)
// returns), else <Common Documents>\Electronic Arts\The Sims 3. Wine/Proton installs whose Personal folder does not exist keep the
// user folder in C:\users\Public\Documents, and the old Personal-only lookup refused every lot there with no log line ("born lots -1").
static bool ClRoot() {
    if (g_clRoot[0]) return true;
    static LONG s_logged;
    wchar_t p[MAX_PATH] = L"", pub[MAX_PATH] = L"", doc[MAX_PATH] = L"";
    UserSims3Dir(p);
    const char* from = "Personal";
    if (!p[0] || GetFileAttributesW(p) == INVALID_FILE_ATTRIBUTES) {
        DWORD cb = sizeof doc;
        if (RegGetValueW(HKEY_LOCAL_MACHINE, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\User Shell Folders",
                         L"Common Documents", RRF_RT_REG_SZ | RRF_RT_REG_EXPAND_SZ, NULL, doc, &cb) != ERROR_SUCCESS || !doc[0]) {
            const DWORD n = ExpandEnvironmentStringsW(L"%PUBLIC%\\Documents", doc, MAX_PATH);
            if (!n || n > MAX_PATH || doc[0] == L'%') doc[0] = 0;
        }
        if (doc[0] && _snwprintf_s(pub, MAX_PATH, _TRUNCATE, L"%s\\Electronic Arts\\The Sims 3", doc) < 0) pub[0] = 0;
        if (!pub[0] || GetFileAttributesW(pub) == INVALID_FILE_ATTRIBUTES) {  // never create the game's own folder
            if (!InterlockedExchange(&s_logged, 1))
                Log("clouded: no user folder: not under Personal (%s) nor under Common Documents (%s); clouding stays off", p[0] ? "missing" : "unset",
                    pub[0] ? "missing" : "unset");
            return false;
        }
        wcscpy_s(p, pub), from = "Common Documents";
    }
    static const wchar_t* const kParts[] = {L"\\ts3native", L"\\lw", L"\\clouded"};
    for (const wchar_t* part : kParts) wcscat_s(p, part), CreateDirectoryW(p, NULL);
    wcscat_s(p, L"\\");
    if (GetFileAttributesW(p) == INVALID_FILE_ATTRIBUTES) {
        if (!InterlockedExchange(&s_logged, 1)) Log("clouded: cannot create ts3native\\lw\\clouded in the user folder (from %s); clouding stays off", from);
        return false;
    }
    wcscpy_s(g_clRoot, p);
    Log("clouded: user folder from %s", from);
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
// `name` under lw\clouded\: true when it holds `line` (whole line); with add, appends it when missing and the file is under max
static bool ClFileLine(const wchar_t* name, const char* line, bool add, DWORD max) {
    wchar_t f[MAX_PATH];
    if (!ClRoot() || _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s%s", g_clRoot, name) < 0) return false;
    DWORD n = 0;
    u8* p = ClReadAll(f, &n);
    const bool has = p && ClLedgerHas((const char*)p, n, line);
    if (add && !has && n < max) {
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
static bool ClLedger(bool add) {  // lw\clouded\ledger.txt "<world key> <guid>": this game and world had manifests
    char wk[128], line[200];
    ClKey(g_clWorld, wk, sizeof wk);
    _snprintf_s(line, sizeof line, _TRUNCATE, "%s %016I64x", wk, g_clGuid);
    return ClFileLine(L"ledger.txt", line, add, 0xFFFFFFFFu);
}
// docs/370 §49 seen line: printable ASCII only (no line break), at most cap-1 chars; returns the length (0 = nothing to write)
static size_t ClSeenLine(const char* in, char* out, size_t cap) {
    size_t n = 0;
    for (; in && *in && n + 1 < cap; in++) out[n++] = *in >= 0x20 && *in < 0x7F ? *in : '_';
    out[n] = 0;
    return n;
}

// re-cloud page files no kept manifest and no live row names are deleted (manifests are never pruned, docs/370 §53 S2; a page of the live set stays even when
// no save has listed it yet). A manifest that cannot be read keeps every page (fails safe: nothing a save may need is deleted).
static void ClPrunePages(const wchar_t* dir) {
    int cap = CL_MAX * (CL_KEEP + 1), n = 0;  // grows: paged manifests are never pruned (R5), so there can be more than CL_KEEP
    ClLot* rows = (ClLot*)malloc(cap * sizeof(ClLot));
    if (!rows) return;
    for (int i = 0; i < g_clSetN; i++) rows[n++] = g_clSet[i];
    wchar_t pat[MAX_PATH], f[MAX_PATH];
    WIN32_FIND_DATAW d;
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.*.txt", dir);
    HANDLE h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            ClU64 t = 0, gid, tk, sz, tm;
            if (!ClNameTicks(d.cFileName, &t)) continue;
            _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
            DWORD len = 0;
            u8* p = ClReadAll(f, &len);
            static wchar_t src[MAX_PATH];
            if (n + CL_MAX > cap) {
                ClLot* q = (ClLot*)realloc(rows, (cap *= 2) * sizeof(ClLot));
                if (!q) free(p), p = NULL;
                else rows = q;
            }
            const int k = p ? ClParse((const char*)p, len, &gid, &tk, &sz, &tm, src, rows + n, CL_MAX) : -1;
            free(p);
            if (k < 0) {
                FindClose(h);
                free(rows);
                return;
            }
            n += k;
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\page.*.pkg", dir);
    h = FindFirstFileW(pat, &d);
    if (h == INVALID_HANDLE_VALUE) {
        free(rows);
        return;
    }
    do {
        ClU64 id = 0;
        DWORD gen = 0;
        if (!ClPageNameParse(d.cFileName, &id, &gen) || ClPageKept(id, gen, rows, n)) continue;
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
        if (DeleteFileW(f)) Log("clouded: recloud page pruned %S", ClRel(f));
        wcscat_s(f, L".hdr"), DeleteFileW(f);
    } while (FindNextFileW(h, &d));
    FindClose(h);
    free(rows);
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
static DWORD g_clMemoLot;  // LotCount -> LotObject memo (ClIcLotCount)
static ClU64 g_clMemoId;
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
// lot +0x3A8 is the lot's inline stream context, +0 its package (V-660-2). Page sources: the DBPF classes 0xFB2600 / 0x01048DA0
// (path +0x24/+0x28) and PackedStream 0x00FFD790 (path +0x1C/+0x20; a new game reads the .world through it, V-660-8). ClOpen
// reopens the path as 0xFB2600: the .world file is a DBPF on disk.
static DWORD ClPathAt(DWORD vt) { return vt == CL_PSTREAM_VT ? 0x1C : 0x24; }  // counted UTF-16 path begin (end at +4)
static bool ClSource(DWORD lot, wchar_t* out) {
    const DWORD pkg = CL_RD(lot + 0x3A8);
    if (!pkg || !Readable((const void*)(uintptr_t)pkg, 0x30)) return false;
    const DWORD vt = CL_RD(pkg);
    if (vt != CL_PKG_VT && vt != CL_PKG_VT2 && vt != CL_PSTREAM_VT) return false;
    const DWORD at = ClPathAt(vt), b = CL_RD(pkg + at), e = CL_RD(pkg + at + 4);
    DWORD n = (e - b) / 2;
    if (!b || e <= b || n >= MAX_PATH || !Readable((const void*)(uintptr_t)b, n * 2)) return false;
    memcpy(out, (const void*)(uintptr_t)b, n * 2), out[n] = 0;
    while (n && !out[n - 1]) n--;  // a counted string may hold its terminator
    return out[0] != 0;
}
static DWORD ClPkgVt(DWORD lot) {  // log only
    const DWORD pk = lot ? CL_RD(lot + 0x3A8) : 0;
    return pk && Readable((const void*)(uintptr_t)pk, 4) ? CL_RD(pk) : 0;
}
// a first-visit load reads the lots from the .world file; a save load from the save's .nhd, whose script objects pair with their
// native objects by save index (V-660-5): such a lot is never skipped
static bool ClWorldFile(const wchar_t* p) {
    const size_t n = wcslen(p);
    return n > 6 && !_wcsicmp(p + n - 6, L".world");
}
// ---- per-object keep (docs/370 §56, [Clouded] KeepObjects=1, default 0) ----
// A list row flagged CL_KEEPS is not skipped whole: EA's layer load runs and every record whose object id is on the lot's cloud
// list ("k <lot> <object>" lines, written by ts3fixes' mark: every lot object except the kept rabbit holes / role givers and
// their parent-child links) is flagged as EA flags a placeholder, so EA's own tail destroys it before the layer add [verified
// 0x93A184 / 0x93A18B / 0xC71206 / 0x939420]. Unknown records (not on the cloud list) load: fail-safe. A record has no length
// prefix, so the create always runs (no load-time gain, only fewer live objects). Page-in: a record not on the cloud list is a
// kept object that is live; EA's create would return before reading it and desync the stream [verified 0x9399F0], so it is
// created with id (0,0) (fresh id, record read in full) and flagged: the tail destroys the twin, the kept object stays.
// Site: the only call of ObjectService_CreateFromStream 0x939B60 at 0xC71067 (thiscall, 11 stack args, ret 0x2C, returns the
// object or 0) [verified]. Sim thread only (inside a lot load).
static const int CL_CLOUD_MAX = 8192;
struct ClCloud { ClU64 lot, obj; };
static ClCloud g_clCloud[CL_CLOUD_MAX];
static int g_clCloudN;
static ClCloud g_clMarkCloud[CL_CLOUD_MAX];
static int g_clMarkCloudN;
// docs/370 sec. 69: rabbit-hole records of born proxy lots ("r <lot> v0..v7": object id, type hash, career bits, position);
// managed-only data, native keeps it with the skip list (old readers skip 'r' lines; old lists have none: managed fails closed)
// sec. 62.7: optional v8..v10 = EA's map-tag draw point (x, y, z) at the mark, v11 = 1 when set ("r <lot> v0..v11"); a reader that
// expects 8 words stops after v7 (sscanf ignores the rest), a 9-field line reads with v8..v11 = 0 (no draw point)
static const int CL_RH_MAX = 1024;
struct ClRh { ClU64 lot; DWORD v[12]; };
static ClRh g_clRh[CL_RH_MAX], g_clMarkRh[CL_RH_MAX];
static int g_clRhN, g_clMarkRhN;
static int ClParseRh(const char* p, size_t n, ClRh* out, int cap) {  // pure: selftest
    int k = 0;
    char line[200];
    for (size_t i = 0; i < n && k < cap;) {
        size_t j = 0;
        while (i < n && p[i] != '\n') {
            if (j + 1 < sizeof line) line[j++] = p[i];
            i++;
        }
        i++;
        line[j] = 0;
        ClRh r = {};
        unsigned long v[12] = {};
        const int got = line[0] != 'r' ? 0 : sscanf_s(line + 1, "%I64x %lx %lx %lx %lx %lx %lx %lx %lx %lx %lx %lx %lx", &r.lot, &v[0], &v[1], &v[2], &v[3], &v[4], &v[5], &v[6], &v[7], &v[8], &v[9], &v[10], &v[11]);
        if ((got != 9 && got != 13) || !r.lot || (got == 13 && v[11] != 1)) continue;
        for (int q = 0; q < 12; q++) r.v[q] = v[q];
        out[k++] = r;
    }
    return k;
}
static bool g_clKeepOn;           // [Clouded] KeepObjects=1 and the call site patched
static int g_clGate;              // 0 off, 1 born keep load, 2 page-in of a keep lot
static ClU64 g_clGateLot;
static volatile LONG g_clKeepFlagged, g_clKeepTwins, g_clKeepLoaded;
static const DWORD CL_CREATE_FN = 0x00939B60, CL_CREATE_SITE = 0x00C71067, CL_SCRIPT_COMP = 0x00741D50;
static int ClParseCloud(const char* p, size_t n, ClCloud* out, int cap) {
    int k = 0;
    char line[96];
    for (size_t i = 0; i < n && k < cap;) {
        size_t j = 0;
        while (i < n && p[i] != '\n') {
            if (j + 1 < sizeof line) line[j++] = p[i];
            i++;
        }
        i++;
        line[j] = 0;
        ClU64 lot = 0, obj = 0;
        if (line[0] != 'k' || sscanf_s(line + 1, "%I64x %I64x", &lot, &obj) != 2 || !lot || !obj) continue;
        out[k].lot = lot, out[k].obj = obj, k++;
    }
    return k;
}
static bool ClClouds(ClU64 lot, ClU64 obj) {
    for (int i = 0; i < g_clCloudN; i++)
        if (g_clCloud[i].obj == obj && g_clCloud[i].lot == lot) return true;
    return false;
}
static int ClCloudCount(ClU64 lot) {
    int n = 0;
    for (int i = 0; i < g_clCloudN; i++) n += g_clCloud[i].lot == lot;
    return n;
}
// docs/370 §70.5: the mark's adventure keys (AdventureComponent.AdventureKeys entries whose object is on an adventure-key row),
// one "t <lot hex> <object hex> <key>" line each (old readers skip 't' lines: not hex, not 'k'). The key is printable ASCII.
static const int CL_KEYS_MAX = 512, CL_KEY_LEN = 96;
struct ClAdvKey { ClU64 lot, obj; char key[CL_KEY_LEN]; };
static ClAdvKey g_clKeys[CL_KEYS_MAX];
static int g_clKeyN;
static bool ClKeyOk(const char* k) {
    size_t n = 0;
    for (; k[n]; n++)
        if (k[n] < 0x20 || k[n] > 0x7E) return false;
    return n > 0 && n < (size_t)CL_KEY_LEN;
}
static int ClParseKeys(const char* p, size_t n, ClAdvKey* out, int cap) {
    int k = 0;
    char line[CL_KEY_LEN + 48];
    for (size_t i = 0; i < n && k < cap;) {
        size_t j = 0;
        while (i < n && p[i] != '\n') {
            if (j + 1 < sizeof line) line[j++] = p[i];
            i++;
        }
        i++;
        while (j && line[j - 1] == '\r') j--;
        line[j] = 0;
        ClU64 lot = 0, obj = 0;
        int at = 0;
        if (line[0] != 't' || line[1] != ' ' || sscanf_s(line + 2, "%I64x %I64x %n", &lot, &obj, &at) != 2 || !lot || !obj || !at) continue;
        const char* key = line + 2 + at;
        if (!ClKeyOk(key)) continue;
        out[k].lot = lot, out[k].obj = obj, strcpy_s(out[k].key, key), k++;
    }
    return k;
}
// 1 = flag (destroy in EA's tail), 2 = twin (create with id 0 and flag), 0 = EA as is. Pure: selftest.
static int ClGateAct(int gate, bool clouds) { return gate == 1 ? (clouds ? 1 : 0) : gate == 2 ? (clouds ? 0 : 2) : 0; }
static void ClFlagObj(DWORD obj) {  // as EA's placeholder path 0x93A170..0x93A18B
    *(volatile DWORD*)(uintptr_t)(obj + 0x28) |= 0x400000;
    const DWORD comp = ((DWORD(__cdecl*)(DWORD))(uintptr_t)CL_SCRIPT_COMP)(obj);
    if (comp) *(volatile u8*)(uintptr_t)(comp + 0x22) = 1;
}
static int RkBefore(DWORD svc, DWORD ctx, ClU64 obj, u8* report, int* start);  // clouded-recskip.inl (§57)
static void RkAfter(DWORD ctx, ClU64 obj, int start, DWORD created);
static int g_rkMode;  // §57: 0 off, 1 world-file load (measure + skip), 2 subset page-in
static DWORD __fastcall ClCreateGate(DWORD svc, DWORD, DWORD a1, DWORD a2, DWORD lo, DWORD hi, DWORD a5, DWORD a6, DWORD a7, DWORD a8, DWORD a9, DWORD a10, DWORD a11) {
    typedef DWORD(__fastcall * Fn)(DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD);
    const Fn ea = (Fn)(uintptr_t)CL_CREATE_FN;
    const ClU64 id = lo | (ClU64)hi << 32;
    int start = -1, rs = 0;
    if (g_rkMode && (rs = RkBefore(svc, a1, id, (u8*)(uintptr_t)a10, &start)) == 1) return 0;  // §57: stepped over, never created
    int act = g_clGate ? ClGateAct(g_clGate, ClClouds(g_clGateLot, id)) : 0;
    if (rs == 2) act = 2;  // §57 page-in: a record that cannot be stepped over loads as a twin and is destroyed in EA's tail
    if (act == 2) lo = hi = 0;
    const DWORD obj = ea(svc, 0, a1, a2, lo, hi, a5, a6, a7, a8, a9, a10, a11);
    if (act && obj) {
        ClFlagObj(obj);
        InterlockedIncrement(act == 1 ? &g_clKeepFlagged : &g_clKeepTwins);
    }
    if (g_rkMode) RkAfter(a1, id, start, act == 2 ? 0 : obj);
    return obj;
}
static const CallSite kClKeepSite[] = {{CL_CREATE_SITE, CL_CREATE_FN, (void*)ClCreateGate}};
#include "clouded-recskip.inl"  // docs/370 §57 [Clouded] RecordSkip: index, pick list, gate choice
static ClU64 RkWorldLot(DWORD lot);  // clouded-recskip-ops.inl
static bool RkPickedLot(ClU64 lot);
static DWORD RkEaLoad(ClP lot, DWORD ctx, DWORD table, DWORD set, u8* flag);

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
    if (p && !bad) g_clSkipN = ClParseList((const char*)p, n, g_clSkip, CL_MAX), g_clCloudN = ClParseCloud((const char*)p, n, g_clCloud, CL_CLOUD_MAX), g_clRhN = ClParseRh((const char*)p, n, g_clRh, CL_RH_MAX),
                   g_clKeyN = ClParseKeys((const char*)p, n, g_clKeys, CL_KEYS_MAX);
    else g_clCloudN = 0, g_clRhN = 0, g_clKeyN = 0;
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
    if (!ClSource(lot, src)) return g_clSrcVt = ClPkgVt(lot), 5;
    if (!ClWorldFile(src)) return 11;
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
        if (g_rkOn) RkWorldLot((DWORD)(uintptr_t)lot);  // §57: index + pick list of this world file before the born decision
        why = ClWhy(ClWorld(), (DWORD)(uintptr_t)lot, set, &id, src);
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        why = 9;
    }
    if (!why && g_rkOn && RkPickedLot(id)) why = 12;  // §57: its records are skipped one by one, the lot loads
    if (why) {
        g_clWhy[why]++;
        return RkEaLoad(lot, ctx, table, set, flag);  // §57: rows / record skips on a world-file load (EA as is when RecordSkip is off)
    }
    if (!g_clSetN) {
        wcscpy_s(g_clSrc, src);
        if (!ClStat(src, &g_clSrcSize, &g_clSrcTime)) g_clSrcSize = g_clSrcTime = 0;
    }
    g_clSet[g_clSetN++] = g_clSkip[ClFind(g_clSkip, g_clSkipN, id)];
    InterlockedIncrement(&ts3native_clouded.skipped);
    if ((g_clSet[g_clSetN - 1].flags & CL_KEEPS) && g_clKeepOn && ClCloudCount(id) > 0) {  // §56: kept objects load, the rest clouds
        g_clGate = 1, g_clGateLot = id;
        DWORD r = 0;
        __try {
            r = CL_T4(CL_EA_LOAD, lot, ctx, table, set, flag);
        } __finally {
            g_clGate = 0, g_clGateLot = 0;
        }
        InterlockedIncrement(&g_clKeepLoaded);
        if (g_clVerbose) Log("clouded: born keep lot=0x%016I64X objects now %d (vanilla %lu, clouded %d)", id, ClLotObjects((DWORD)(uintptr_t)lot), g_clSet[g_clSetN - 1].count, ClCloudCount(id));
        return r;
    }
    g_clSet[g_clSetN - 1].flags &= ~CL_KEEPS;  // no keep load ran: an ordinary born lot
    if (flag) *flag = 0;  // no transform fix-up on the empty layer
    if (g_clVerbose) Log("clouded: born skip lot=0x%016I64X vanilla objects %lu", id, g_clSet[g_clSetN - 1].count);
    return 1;
}

// ---- helper creators deferred on a born lot (docs/370 §41.7, pairing method b) ----
// The stairs / pool / platform managers create a helper object for every record whose stored id no live object has. On a born
// lot the layer is skipped, so they would make fresh helpers and the page-in would bring the layer copies as twins. Their calls
// are gated: on a born lot not being paged in they do nothing; the page-in runs them after the layer load, so each record finds
// its layer copy by id (vanilla ids, vanilla delete list). Sites [verified, docs/370 §41.7]: E8 rel32 to the creator, thiscall,
// ecx = the lot's manager; lot = [mgr + lotOff]; the callers ignore eax.
static const DWORD CL_DEF_STAIRS = 1, CL_DEF_POOL = 2, CL_DEF_PLAT = 4, CL_DEF_LATE = 0x100;
static const DWORD CL_STAIRS_FN = 0x00B22B00, CL_POOL_FN = 0x00B6D8F0, CL_PLAT_FN = 0x00B57F20;
static const DWORD CL_POOLS_ALL = 0x00B6E4F0, CL_PLATS_ALL = 0x00B587D0;  // the finish-load passes (pool, platform managers)
static const DWORD CL_MGR_STAIRS = 0x2B4, CL_MGR_POOL = 0x2BC, CL_MGR_PLAT = 0x2C0;  // lot fields holding the managers
static const char* volatile g_clStep = "";  // the page-in step running (fault log)
static bool g_clDefer;  // call sites rewritten
static volatile LONG g_clDefSkips[3], g_clDefLate[3];
static DWORD g_clStairsFn = CL_STAIRS_FN, g_clPoolFn = CL_POOL_FN, g_clPlatFn = CL_PLAT_FN;  // tail-jump targets
// 1 = skip the creator: the lot is a born lot still empty and not the one being paged in. Faults read as "run it" (vanilla).
static int ClDeferPure(ClU64 id, const ClLot* set, int n, ClU64 req) { return id && id != req && ClFind(set, n, id) >= 0; }
static int __fastcall ClDeferSkip(DWORD lot, DWORD bit) {
    __try {
        if (!lot || !Readable((const void*)(uintptr_t)lot, 0x50) || CL_RD(lot) != CL_LOT_VT) return 0;
        const ClU64 id = CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32;
        if (!ClDeferPure(id, g_clSet, g_clSetN, g_clReq)) return 0;
        g_clSet[ClFind(g_clSet, g_clSetN, id)].defer |= bit;
        InterlockedIncrement(&g_clDefSkips[bit == CL_DEF_STAIRS ? 0 : bit == CL_DEF_POOL ? 1 : 2]);
        return 1;
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        return 0;
    }
}
static __declspec(naked) void ClGateStairs() {  // ecx = stairs manager, lot = [ecx+0x18]; 1 stack arg
    __asm {
        push ecx
        mov ecx, [ecx + 0x18]
        mov edx, CL_DEF_STAIRS
        call ClDeferSkip
        pop ecx
        test eax, eax
        jnz skip
        jmp dword ptr [g_clStairsFn]
    skip:
        ret 4
    }
}
static __declspec(naked) void ClGatePool() {  // ecx = pool manager, lot = [ecx]; 1 stack arg
    __asm {
        push ecx
        mov ecx, [ecx]
        mov edx, CL_DEF_POOL
        call ClDeferSkip
        pop ecx
        test eax, eax
        jnz skip
        jmp dword ptr [g_clPoolFn]
    skip:
        ret 4
    }
}
static __declspec(naked) void ClGatePlat() {  // ecx = platform manager, lot = [ecx]; 2 stack args
    __asm {
        push ecx
        mov ecx, [ecx]
        mov edx, CL_DEF_PLAT
        call ClDeferSkip
        pop ecx
        test eax, eax
        jnz skip
        jmp dword ptr [g_clPlatFn]
    skip:
        ret 8
    }
}
static const CallSite kClDeferSites[] = {
    {0x00ACE1F5, CL_STAIRS_FN, (void*)ClGateStairs}, {0x008351AA, CL_STAIRS_FN, (void*)ClGateStairs},
    {0x00B6E4F2, CL_POOL_FN, (void*)ClGatePool},     {0x00B6E518, CL_POOL_FN, (void*)ClGatePool},     {0x00B6E52E, CL_POOL_FN, (void*)ClGatePool},
    {0x00B587D4, CL_PLAT_FN, (void*)ClGatePlat},     {0x00B587F9, CL_PLAT_FN, (void*)ClGatePlat},     {0x00B58826, CL_PLAT_FN, (void*)ClGatePlat},
    {0x00ACF0EA, CL_PLAT_FN, (void*)ClGatePlat}};  // active-lot change (build mode, 0xACF0C0): a born lot is never active; gated anyway
// after the page-in's layer load (inside the lot CS, after scene add): the creators the born load skipped, in EA's order
static DWORD ClDeferLate(DWORD lot, DWORD bits) {
    if (!g_clDefer || !bits) return 0;
    DWORD m;
    if ((bits & CL_DEF_STAIRS) && (m = CL_RD(lot + CL_MGR_STAIRS)) != 0) g_clStep = "stairs manager (deferred)", CL_T1(CL_STAIRS_FN, m, 0), InterlockedIncrement(&g_clDefLate[0]);
    if ((bits & CL_DEF_POOL) && (m = CL_RD(lot + CL_MGR_POOL)) != 0) g_clStep = "pool manager (deferred)", CL_T0(CL_POOLS_ALL, m), InterlockedIncrement(&g_clDefLate[1]);
    if ((bits & CL_DEF_PLAT) && (m = CL_RD(lot + CL_MGR_PLAT)) != 0) g_clStep = "platform manager (deferred)", CL_T0(CL_PLATS_ALL, m), InterlockedIncrement(&g_clDefLate[2]);
    return CL_DEF_LATE;
}

// ---- page-in (Atlas In() mode 0, born path) ----

static struct {
    __declspec(align(16)) u8 ctx[0x40];
    __declspec(align(16)) u8 set[0x80];
    __declspec(align(16)) u8 rd[0x200];
    __declspec(align(16)) u8 table[0x100];  // EA sizes: 0x18, 0x40, 0x2C (reader), 0x84
} g_clIo;
static void ClQuiet(DWORD fn, void* self) {
    __try {
        CL_T0(fn, self);
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        Log("clouded: fault in teardown (0x%08X)", fn);
    }
}
static DWORD ClOpen(const wchar_t* path, bool write = false) {  // EA DBPF package, read-only or a new file (Atlas OpenPackage)
    const DWORD mem = write ? ((DWORD(__cdecl*)(DWORD, const char*, DWORD, DWORD, DWORD, DWORD))(uintptr_t)CL_NEW_TAGGED)(0x398, "Clouded/Page", 0, 0, 0, 0)
                            : ((DWORD(__cdecl*)(DWORD))(uintptr_t)CL_NEW)(0x398);
    if (!mem) return 0;
    const DWORD pkg = CL_T2(CL_PKG_CTOR, mem, write ? path : 0, 0);
    if (!pkg || CL_RD(pkg) != CL_PKG_VT) return 0;
    CL_T0(CL_RD(CL_RD(pkg + 4)), pkg + 4);  // AddRef
    const bool ok = (write || (CL_T1(CL_VT(pkg, 0x2C), pkg, path) & 0xFF)) && (CL_T0(CL_VT(pkg, 0x04), pkg) & 0xFF) && (CL_T3(CL_VT(pkg, 0x18), pkg, write ? 2 : 1, 6, 0) & 0xFF);
    if (!ok) {
        CL_T0(CL_VT(pkg, 0x08), pkg), CL_T0(CL_RD(CL_RD(pkg + 4) + 4), pkg + 4);
        return 0;
    }
    return pkg;
}
static void ClClose(DWORD pkg, bool commit = false) {
    __try {
        if (commit) CL_T0(CL_VT(pkg, 0x1C), pkg);
        CL_T0(CL_VT(pkg, 0x08), pkg);
        CL_T0(CL_RD(CL_RD(pkg + 4) + 4), pkg + 4);  // Release
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        Log("clouded: fault in package close");
    }
}
// objects already on a born lot that the page-in may load next to: none, or exactly the count ts3fixes announced for this lot
// (Mark op 5: its terrain ponds, LotPond, which EA makes outside the object layer the skip leaves out; docs/370 §16)
static ClU64 g_clPreId;
static DWORD g_clPreN;
static bool ClBeforeOk(int before, DWORD allowed) { return before == 0 || (before > 0 && (DWORD)before == allowed); }
// the lot's object layer from the opened world file: stream context, I/O set, resource table, the lot's slot +0x24, fix-up,
// names, scene add (the born page-in; the record-skip page-in with rsMode 2). Sim thread, caller guards faults.
static DWORD ClLayerRun(DWORD lot, ClU64 id, DWORD pkg, int keepGate, int rsMode, u8* ctxOk, int* err, DWORD* defer) {
    CRITICAL_SECTION* cs = (CRITICAL_SECTION*)(uintptr_t)(lot + 0xD0);
    DWORD r = 0, script = 0;
    u8 flag = 1;
    bool locked = false, table = false;
    __try {
        g_clStep = "stream context", CL_T2(CL_CTX_CTOR, g_clIo.ctx, pkg, 1);
        g_clStep = "io set";
        memset(g_clIo.set, 0, sizeof g_clIo.set);
        CL_T0(CL_SET_INIT, g_clIo.set), CL_T0(CL_RD_CTOR, g_clIo.rd), CL_T2(CL_SET_FILL, g_clIo.set, g_clIo.rd, 0);
        script = ClScriptCtx(g_clIo.set);
        *err = !script ? -10 : CL_RB(script + 0x42) ? -11 : CL_RB(script + 0x41) || CL_RB(script + 0x40) ? -12 : 0;
        if (!*err) {
            g_clStep = "resource table", CL_T1(CL_TAB_CTOR, g_clIo.table, 0), table = true;
            CL_T5(CL_TAB_LOAD, g_clIo.table, g_clIo.ctx, CL_TABLE_GROUP, (DWORD)id, (DWORD)(id >> 32), 0);
            EnterCriticalSection(cs), locked = true;  // as Lot_FinishLoad
            g_clStep = "lot object load (vtable +0x24)";
            g_clGate = keepGate, g_clGateLot = keepGate ? id : 0, g_rkMode = rsMode, g_rkLot = rsMode ? id : 0;
            r = CL_T4(CL_VT(lot, 0x24), lot, g_clIo.ctx, g_clIo.table, g_clIo.set, &flag);  // the slot: our thunk passes world-loaded lots to EA
            g_clGate = 0, g_clGateLot = 0, g_rkMode = 0, g_rkLot = 0;
            *ctxOk = g_clIo.ctx[0x14];
            if (flag && rsMode == 2) g_clStep = "transform fix-up (created only)", RkFixupMade(lot);  // §57: 0xAB5130 is not idempotent on live objects (V-660-41)
            else if (flag) g_clStep = "transform fix-up", CL_T0(CL_FIXUP, lot);  // as EA's world load at 0xACE1B2
            g_clStep = "object names", *ctxOk ? CL_T3(CL_NAMES, lot, g_clIo.ctx, (DWORD)id, (DWORD)(id >> 32)) : 0;
            g_clStep = "scene add", CL_T2(CL_SCENE, lot, 1, CL_RB(lot + 0xC1) == 0);
            if (defer) *defer |= ClDeferLate(lot, *defer);  // §41.7: records adopt the layer copies by id (a failed load: fresh helpers, as vanilla)
        }
    } __finally {
        g_clGate = 0, g_clGateLot = 0, g_rkMode = 0, g_rkLot = 0;
        if (locked) LeaveCriticalSection(cs);
        if (table) ClQuiet(CL_TAB_DTOR, g_clIo.table);
        ClQuiet(CL_CTX_DTOR, g_clIo.ctx), ClQuiet(CL_SET_DTOR, g_clIo.set), ClQuiet(CL_RD_DTOR, g_clIo.rd);
        ClClose(pkg);
    }
    return r;
}
static LONG g_clPagesW, g_clPagesR;  // re-cloud page files written / read (log only)
static DWORD ClStamp() {  // TS3W.exe link stamp: a page is read only by the build that wrote it
    const u8* img = (const u8*)GetModuleHandleW(NULL);
    return *(const DWORD*)(img + *(const LONG*)(img + 0x3C) + 8);
}
static DWORD ClWorldHash() {
    char wk[128];
    ClKey(g_clWorld, wk, sizeof wk);
    return ClFnv(wk);
}
// the page file of a paged row, checked against its header (CRC, length, lot, generation, game, world, build); NULL = good
static const char* ClPageFile(ClU64 id, DWORD gen, wchar_t* page) {
    wchar_t dir[MAX_PATH], name[40], hdr[MAX_PATH];
    if (!ClDir(dir)) return "no game folder (guid or world unknown)";
    ClPageName(name, 40, id, gen);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    DWORD hn = 0, pn = 0;
    u8* h = ClReadAll(hdr, &hn);
    u8* p = h ? ClReadAll(page, &pn) : NULL;
    const char* why = ClPageCheck(h, hn, p, pn, id, gen, g_clGuid, ClWorldHash(), ClStamp());
    free(h), free(p);
    return why;
}
// 0 = the lot holds the source's objects; -1..-8 refused (nothing loaded); -20 / -21 the load ran and did not give them.
// The source: the world file of the set, or for a CL_PAGED row its page file (docs/370 §75), checked by its header instead of
// the world file's size and time.
static int ClPageInImpl(ClU64 id);
static int ClPageInBody(ClU64 id) {
    const DWORD pre = g_clPreId == id ? g_clPreN : 0;  // one page-in only
    g_clPreId = 0, g_clPreN = 0;
    const int k = ClFind(g_clSet, g_clSetN, id);
    if (!g_clLive || k < 0) return -1;
    if (g_clReq) return -2;
    const DWORD wm = ClWorld();
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || !CL_RB(wm + 0x41)) return -3;
    if (CL_RB(wm + 0x45)) return -3;  // a save is being written
    const bool refill = (g_clSet[k].flags & CL_REFILL) != 0, paged = (g_clSet[k].flags & CL_PAGED) != 0;
    wchar_t page[MAX_PATH];
    if (paged) {
        const char* bad = ClPageFile(id, g_clSet[k].gen, page);
        if (bad) {
            Log("clouded: recloud page-refused lot=0x%016I64X gen=%lu: %s", id, g_clSet[k].gen, bad);
            return -4;
        }
    } else {
        ClU64 size = 0, time = 0;
        if (!g_clSrc[0] || !ClStat(g_clSrc, &size, &time) || (!refill && (size != g_clSrcSize || time != g_clSrcTime))) return -4;
        HANDLE fh = CreateFileW(g_clSrc, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);  // a sharing violation is ours to name
        if (fh == INVALID_HANDLE_VALUE) {
            Log("clouded: born source-open lot=0x%016I64X error %lu %S", id, GetLastError(), ClRel(g_clSrc));
            return -4;
        }
        CloseHandle(fh);
    }
    const DWORD lot = ClFindLot(id);
    if (!lot || !CL_RD(lot + 0x2D0)) return -5;
    const bool keeps = (g_clSet[k].flags & CL_KEEPS) != 0;
    const int kept = keeps ? (int)g_clSet[k].count - ClCloudCount(id) : 0;  // §56: the kept objects on the lot since world load
    const int before = ClLotObjects(lot);
    if (before < kept || !ClBeforeOk(before - kept, pre)) return -7;  // objects of another source on the lot: stays born, flagged foreign
    const DWORD pkg = ClOpen(paged ? page : g_clSrc);
    if (pkg && paged) InterlockedIncrement(&g_clPagesR);
    if (!pkg) return -6;
    g_clReq = id;
    g_clBsN = 0, g_clBsRow = paged ? -3 : refill ? -2 : 0;  // §64.5: only a plain born row has the world load's stream indexes
    u8 ctxOk = 0;
    int err = 0;
    const DWORD r = ClLayerRun(lot, id, pkg, keeps ? 2 : 0, 0, &ctxOk, &err, &g_clSet[k].defer);
    const int after = ClLotObjects(lot);
    if (g_clVerbose || err || paged) Log("clouded: in lot=0x%016I64X io %d load 0x%X ctx %d objects %d (vanilla %lu%s)%s", id, err, r & 0xFF, ctxOk, after, g_clSet[k].count, refill ? ", refill" : "", paged ? " from its page" : "");
    if (paged) Log("clouded: recloud page-read lot=0x%016I64X gen=%lu page files read %ld written %ld", id, g_clSet[k].gen, (long)g_clPagesR, (long)g_clPagesW);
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
    const DWORD vanilla = g_clSet[k].count, defer = g_clSet[k].defer;
    if (rc == -7) {
        if (!(g_clSet[k].flags & CL_FOREIGN)) Log("clouded: born foreign-objects lot=0x%016I64X objects=%d: stays born", id, now);
        g_clSet[k].flags |= CL_FOREIGN;
        return now;
    }
    const bool refill = (g_clSet[k].flags & CL_REFILL) != 0;
    if (rc == 0 || now != 0) g_clSet[k] = g_clSet[--g_clSetN];
    InterlockedIncrement(rc == 0 ? &ts3native_clouded.pagedIn : &ts3native_clouded.pageFail);
    if (rc == 0 && refill) InterlockedIncrement(&ts3native_clouded.refills);
    Log("clouded: born pagein-native lot=0x%016I64X rc=%d objects=%d vanilla=%lu census=%s%s defer=0x%X left=%d", id, rc, now, vanilla, censusOk ? "ok" : "differs",
        refill ? " refill (world file changed: counts recorded anew)" : "", defer, g_clSetN);
    return now;
}
static int __cdecl ClExportPageIn(DWORD lo, DWORD hi) {  // Atlas / any caller: page-in and record it (no census check)
    const ClU64 id = lo | (ClU64)hi << 32;
    CL_GUARDED(ClDoneImpl(id, ClPageInImpl(id), 1) >= 0 ? 0 : -1)
}
#include "clouded-recskip-ops.inl"  // §57 load hook, index file, page-in / page-out, save

// ---- re-cloud page-out (Atlas P1 OutBegin / OutWrite, docs/370 §75) ----
// Call order (one script call, sim thread): OutBegin -> managed Seed on LoadSaveManager.mObjectGroupWriter -> OutWrite, or
// OutAbort on any managed failure. Between them EA's script save cycle is open: ClSavePre and ClQuitImpl abort it if still open.
static struct {
    __declspec(align(16)) u8 ctx[0x40];
    __declspec(align(16)) u8 set[0x80];
    __declspec(align(16)) u8 wr[0x200];
    __declspec(align(16)) u8 table_[0x100];  // EA sizes: 0x18, 0x40, 0xAC (writer), 0x84
    wchar_t page[MAX_PATH], temp[MAX_PATH];
    ClU64 id;
    DWORD lot, pkg, script, gen;
    int stage;  // 0 idle, 1 begun (script save cycle open)
    BOOL table;
    DWORD pad[4];  // size 0x800: no tail padding (C4324 is an error under /WX)
} g_clOut;
static DWORD ClNextGenIn(const wchar_t* dir, ClU64 id) {
    static wchar_t names[512][40];
    static const wchar_t* ptrs[512];
    wchar_t pat[MAX_PATH];
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\page.%016I64x.*.pkg", dir, id);
    int n = 0;
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            if (n >= 512) return FindClose(h), 0;  // more pages of one lot than any kept manifest set can name: refused
            wcsncpy_s(names[n], d.cFileName, _TRUNCATE), ptrs[n] = names[n], n++;
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    return ClNextGen(id, ptrs, n);
}
// ends the cycle if still open, destroys the writer set, closes the package (committed when `commit`); stage back to 0
static void ClOutTear(bool commit) {
    if (g_clOut.script && CL_RB(g_clOut.script + 0x41)) {
        __try {
            CL_T1(CL_SCRIPT_END, g_clOut.script, g_clOut.ctx);
        } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
            Log("clouded: fault in teardown (script save end)");
        }
    }
    if (g_clOut.table) ClQuiet(CL_TAB_DTOR, g_clOut.table_);
    ClQuiet(CL_CTX_DTOR, g_clOut.ctx), ClQuiet(CL_SET_DTOR, g_clOut.set), ClQuiet(CL_WR_DTOR, g_clOut.wr);
    if (g_clOut.pkg) ClClose(g_clOut.pkg, commit);
    g_clOut.pkg = 0, g_clOut.script = 0, g_clOut.table = false, g_clOut.stage = 0;
}
static int ClOutAbortImpl() {
    if (!g_clOut.pkg) return 0;
    ClOutTear(false);
    DeleteFileW(g_clOut.temp);
    Log("clouded: recloud out-abort lot=0x%016I64X gen=%lu", g_clOut.id, g_clOut.gen);
    return 1;
}
// 0 ok; -1..-8 refused, the lot untouched; <= -9 failed (nothing written)
static int ClOutBeginImpl(ClU64 id) {
    if (!g_clLive || g_clOut.pkg) return -1;
    const DWORD wm = ClWorld();
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || !CL_RB(wm + 0x41) || CL_RB(wm + 0x45)) return -2;  // no world, or a save is being written
    const DWORD lot = ClFindLot(id);
    if (!lot) return -3;
    if (!CL_RD(lot + 0x2D0)) return -4;  // no object layer
    if (ClLotObjects(lot) <= 0) return -5;
    wchar_t dir[MAX_PATH], name[40];
    if (!ClDir(dir)) return -6;
    if (g_clReq || ClFind(g_clSet, g_clSetN, id) >= 0 || g_clSetN >= CL_MAX) return -7;  // a page-in in flight, already clouded, or the set is full
    const DWORD gen = ClNextGenIn(dir, id);
    if (!gen) return -8;
    memset(&g_clOut, 0, sizeof g_clOut);
    ClPageName(name, 40, id, gen);
    _snwprintf_s(g_clOut.page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(g_clOut.temp, MAX_PATH, _TRUNCATE, L"%s.temp", g_clOut.page);
    DeleteFileW(g_clOut.temp);
    g_clOut.lot = lot, g_clOut.id = id, g_clOut.gen = gen;
    g_clStep = "recloud package new";
    g_clOut.pkg = ClOpen(g_clOut.temp, true);
    if (!g_clOut.pkg) {
        Log("clouded: recloud out-fail lot=0x%016I64X package not created %S", id, ClRel(g_clOut.temp));
        return -9;
    }
    g_clStep = "recloud stream context", CL_T2(CL_CTX_CTOR, g_clOut.ctx, g_clOut.pkg, 1);  // byte order 1, as EA's save
    g_clStep = "recloud io set";
    CL_T0(CL_SET_INIT, g_clOut.set), CL_T0(CL_WR_CTOR, g_clOut.wr), CL_T0(CL_WR_INIT, g_clOut.wr);
    CL_T2(CL_SET_FILL, g_clOut.set, 0, g_clOut.wr);  // (reader, writer)
    CL_T1(CL_SET_MODE, g_clOut.set, 0);              // persist tables per lot (set+0x19 = 0)
    const DWORD sc = ClScriptCtx(g_clOut.set);
    int err = !sc ? -10 : CL_RB(sc + 0x42) ? -11 : CL_RB(sc + 0x41) || CL_RB(sc + 0x40) ? -12 : 0;
    if (!err) {
        g_clStep = "recloud script save begin (0x94ED90)", CL_T0(CL_SCRIPT_SAVE, sc);  // managed BeginSaveObjects: EA's writer exists from here
        g_clOut.script = sc;
        if (!CL_RB(sc + 0x41)) err = -13;
    }
    if (err) {
        ClOutAbortImpl();
        Log("clouded: recloud out-fail lot=0x%016I64X script context not usable (%d)", id, err);
        return err;
    }
    g_clStep = "recloud resource table", CL_T1(CL_TAB_CTOR, g_clOut.table_, 0), g_clOut.table = true;
    g_clOut.stage = 1;
    if (g_clVerbose) Log("clouded: recloud out-begin lot=0x%016I64X gen=%lu objects=%d", id, gen, ClLotObjects(lot));
    return 0;
}
// 0 ok; -1 no page-out open; -20 EA's script save cycle did not end; -99 fault; other < 0 failed (page file deleted, row untouched)
static int ClOutWriteImpl(int count, DWORD census, int same) {
    if (g_clOut.stage != 1) return -1;
    const ClU64 id = g_clOut.id;
    const DWORD lot = g_clOut.lot;
    if (ClFindLot(id) != lot) return ClOutAbortImpl(), -25;  // the lot left the world tree since OutBegin
    const u8 had75 = CL_RB(lot + 0x75);
    DWORD r = 0;
    u8 ctxOk = 0;
    bool cycleOpen = true, wrote = false;
    __try {
        CL_RB(lot + 0x75) = 0;  // no group record in a page (docs/016 §6.4): EA writes it only when lot+0x75 is set
        g_clStep = "recloud lot object save (vtable +0x28)";
        const DWORD slot = CL_VT(lot, 0x28);
        if (slot != CL_LOT_SAVE) Log("clouded: recloud lot vtable +0x28 is 0x%08X, not 0x%08X (another module's hook; called as it is)", slot, CL_LOT_SAVE);
        r = CL_T3(slot, lot, g_clOut.ctx, g_clOut.table_, g_clOut.set);
        CL_RB(lot + 0x75) = had75;
        cycleOpen = CL_RB(g_clOut.script + 0x41) != 0;
        g_clStep = "recloud resource table save", CL_T5(CL_TAB_SAVE, g_clOut.table_, g_clOut.ctx, CL_TABLE_GROUP, (DWORD)id, (DWORD)(id >> 32), 0);
        ctxOk = g_clOut.ctx[0x14];
        wrote = true;
    } __finally {  // also when a fault unwinds through here
        CL_RB(lot + 0x75) = had75;
        ClOutTear(wrote);
        if (!wrote) DeleteFileW(g_clOut.temp);
    }
    if (cycleOpen) {
        Log("clouded: recloud out-fail lot=0x%016I64X EA's script save cycle did not end (ended by teardown)", id);
        DeleteFileW(g_clOut.temp);
        return -20;
    }
    DWORD len = 0, objs = 0, script = 0;
    u8* p = ClReadAll(g_clOut.temp, &len);
    const int entries = p ? ClDbpf(p, len, CL_T_OBJECTS, id, &objs) : -1;
    if (p) ClDbpf(p, len, CL_T_SCRIPT, 1, &script);
    const DWORD crc = p ? ClCrc32(p, len) : 0;
    free(p);
    const char* bad = entries < 0 || !objs || !script ? "not a complete package" : g_clSetN >= CL_MAX ? "set full" : NULL;  // Atlas OutWrite's check
    if (bad) {
        Log("clouded: recloud out-fail lot=0x%016I64X %s (save 0x%X ctx %d, %d resources, object list %lu bytes, script stream %lu bytes)", id, bad, r & 0xFF, ctxOk, entries, objs, script);
        DeleteFileW(g_clOut.temp);
        return -21;
    }
    if (!MoveFileExW(g_clOut.temp, g_clOut.page, MOVEFILE_WRITE_THROUGH)) {
        Log("clouded: recloud out-fail lot=0x%016I64X rename error %lu", id, GetLastError());
        DeleteFileW(g_clOut.temp);
        return -22;
    }
    ClPageHdr h;
    memset(&h, 0, sizeof h);
    h.lotId = id, h.generation = g_clOut.gen, h.worldHash = ClWorldHash(), h.gameGuid = g_clGuid, h.simTicks = g_clTicks, h.linkStamp = ClStamp();
    h.pkgLength = len, h.pkgCrc = crc, h.objectCount = (DWORD)count, h.censusHash = census;
    ClHdrSeal(&h);
    wchar_t hdr[MAX_PATH];
    _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", g_clOut.page);
    if (!ClWriteAll(hdr, &h, sizeof h)) {
        Log("clouded: recloud out-fail lot=0x%016I64X header not written (%lu)", id, GetLastError());
        DeleteFileW(g_clOut.page);
        return -23;
    }
    // docs/370 §75.10 (RC1c, exactness): every re-clouded lot is a page row; same=1 is never honoured, even from an older managed
    // build, because the id:class census behind it cannot see a moved or state-changed object (the world file would refill it).
    // shortcut: CL_SAME plumbing stays (rows, ClSaveRow, selftest), unused; delete it if no exact page == world-file compare comes.
    const bool sameOk = false;
    if (same) Log("clouded: recloud same ignored lot=0x%016I64X: every re-clouded lot is a page row (exact rule)", id);
    ClLot& row = g_clSet[g_clSetN++];
    row.id = id, row.count = (DWORD)count, row.census = census, row.worth = 0, row.ext = 0, row.flags = CL_PAGED, row.defer = sameOk ? CL_SAME : 0, row.gen = g_clOut.gen;
    InterlockedIncrement(&g_clPagesW);
    Log("clouded: recloud page-written lot=0x%016I64X gen=%lu objects=%d census=%08lx bytes=%lu crc=%08lx%s page files written %ld read %ld left=%d", id, g_clOut.gen, count, census, len, crc,
        sameOk ? " same" : "", (long)g_clPagesW, (long)g_clPagesR, g_clSetN);
    return 0;
}
static DWORD g_clImpWas;
static ClU64 g_clImpId;
static int ClImposterImpl(ClU64 id, int op) {  // op 0 note lot+0xBA, 1 put it back (Atlas P1 Imposter, docs/370 §75.2); -1 lot not found / not noted
    const DWORD lot = ClFindLot(id);
    if (!lot) return -1;
    const u8 now = CL_RB(lot + 0xBA);
    if (op == 0) return g_clImpId = id, g_clImpWas = now, now;
    if (op != 1 || g_clImpId != id) return -1;
    if (now != g_clImpWas) CL_RB(lot + 0xBA) = (u8)g_clImpWas;
    return (int)g_clImpWas;
}

// ---- saves (savewrite.cpp SaveGameHook) ----

static ClU64 g_clHeld[CL_MAX];
static int g_clHeldN;
static void ClSavePre() {  // empty born lots get imposter-dirty lot+0xBA 0 for the save (no empty imposter baked), 1 again after
    if (!g_clLive) return;
    __try {
        RkSavePre();  // §57: skipped / paged-out records live again before the writer
    } __except (ClFault(GetExceptionInformation())) {
    }
    g_clHeldN = 0;
    __try {
        if (g_clOut.pkg) Log("clouded: recloud page-out still open at save: aborted"), ClOutAbortImpl();  // EA's save opens its own script save cycle
        for (int i = 0; i < g_clSetN; i++) {
            const DWORD lot = ClFindLot(g_clSet[i].id);
            if (lot && CL_RB(lot + 0xBA)) CL_RB(lot + 0xBA) = 0, g_clHeld[g_clHeldN++] = g_clSet[i].id;
        }
    } __except (ClFault(GetExceptionInformation())) {
    }
}
// docs/370 §19: a lot still in the set never had its object layer loaded (-7 refuses before the load, any other end takes it out),
// so whatever is on it is not world-file content: terrain ponds, EnsureLotObjects placeholders, script spawns. It goes in the
// manifest whatever its count, flagged foreign when it holds objects, so the reload pages the world file in next to them.
// rerun11: two pond lots (1 LotPond each, census 107acca7) held by `hold` were left out (count 1, not yet foreign) and came back
// with only their pond. A lot not found (-1) is dropped.
static bool ClManifestRow(int objects, DWORD* flags) {
    if (objects < 0) return false;
    if (objects > 0) *flags |= CL_FOREIGN;
    return true;
}
// the reload side: a listed lot is taken when empty, or when it was written foreign (its saved objects are of another source);
// a non-foreign listed lot that now holds objects was filled after the manifest (an earlier manifest) and stays as saved.
// docs/370 §59: with this save's own manifest (exact) nothing can have filled it since, so objects on it now are no layer content:
// gape3 bp, two lots with only Stairs (the build managers make them at a save load; 0 in the lot vector at the save) came back
// "not empty", were never paged in and lost 9 and 35 objects. Taken as foreign, the layer loads beside them (arch twins dropped).
static bool ClReloadTakes(int objects, DWORD* flags, bool exact) {
    if (objects == 0) return *flags &= ~CL_FOREIGN, true;
    if (objects > 0 && exact) *flags |= CL_FOREIGN;
    return objects > 0 && (*flags & CL_FOREIGN);
}
static int ClManifestWrite() {
    ClLot keep[CL_MAX];
    int n = 0;
    for (int i = 0; i < g_clSetN; i++) {
        const DWORD lot = ClFindLot(g_clSet[i].id);
        ClSaveRow(&g_clSet[i]);  // the live row too: a CL_SAME lot is born from here on, so ClPrunePages drops its page
        // D3 backstop: ts3fixes pages changed lots in before EA's save; one still clouded keeps its page and paged row
        if (g_clSet[i].flags & CL_PAGED) Log("clouded: save kept paged lot=0x%016I64X gen=%lu (page-in before save did not run)", g_clSet[i].id, g_clSet[i].gen);
        ClLot row = g_clSet[i];
        if (ClManifestRow(lot ? ClLotObjects(lot) : -1, &row.flags)) keep[n++] = row;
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
    ClLedger(true), ClPrunePages(dir);  // manifests never pruned (docs/370 §53 S2): an older save (Save As, backup slot) needs its own; orphan pages go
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
// a game never saved has no guid yet: no manifest and no ledger line can exist, so a first-visit load has no born lots (0), the mark may run
static bool ClNoGameYet(ClU64 guid) { return guid == 0; }
// the plan for the manifest's world file as it is on disk now. The stat runs first: passed as ClReloadPlan(..., ClStat(src,
// &cs, &ct), cs, ct) the compiler read cs / ct (0) before the stat filled them, so every save reload was a refill with no
// count check (rerun8 game 2: "world file changed" on an unchanged Sunset Valley.world)
static int ClPlanFor(const wchar_t* src, ClU64 size, ClU64 time, ClU64* cs, ClU64* ct) {
    *cs = *ct = 0;
    const bool ok = ClStat(src, cs, ct);
    return ClReloadPlan(size, time, ok, *cs, *ct);
}
static int ClOpenImpl() {
    if (!g_clLive) return -1;
    RkOpen();  // §57: index written once per world file, layer-load time
    // one line per world load: the thunk's refusal reasons (kClWhy: 1 world manager busy, 2 not a lot, 3 active lot, 4 script state,
    // 5 not a DBPF package, 6 not listed, 10 lot type, 11 not a .world file = a save load) and the source class of the last refusal 5
    Log("clouded: born open guid=%s set=%d thunk why [1 %ld, 2 %ld, 3 %ld, 4 %ld, 5 %ld, 6 %ld, 7 %ld, 8 %ld, 9 %ld, 10 %ld, 11 %ld] skipped %ld calls %ld src vt 0x%08X", g_clGuid ? "yes" : "none", g_clSetN,
        g_clWhy[1], g_clWhy[2], g_clWhy[3], g_clWhy[4], g_clWhy[5], g_clWhy[6], g_clWhy[7], g_clWhy[8], g_clWhy[9], g_clWhy[10], g_clWhy[11], (long)ts3native_clouded.skipped, (long)ts3native_clouded.calls, g_clSrcVt);
    if (g_clSetN) return g_clSetN;  // a first-visit load: the thunk filled the set
    if (ClNoGameYet(g_clGuid)) return 0;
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
    bool born = false;  // paged rows read their page files: the world file's plan matters only when a born row is listed
    for (int i = 0; i < k; i++) born = born || !(lots[i].flags & CL_PAGED);
    const int plan = born ? ClPlanFor(src, size, time, &cs, &ct) : 0;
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
        lots[i].flags = ClPlanFlags(lots[i].flags, plan);
        if (ClReloadTakes(c, &lots[i].flags, exact)) g_clSet[g_clSetN++] = lots[i];
        else if (c > 0) notEmpty++;
        else gone++;
    }
    InterlockedIncrement(&ts3native_clouded.manifestsRead);
    Log("clouded: born manifest-read lots=%d of %d (not empty %d, not found %d)%s%s %S", g_clSetN, k, notEmpty, gone, exact ? "" : " nearest earlier",
        plan == 1 ? " world file changed: refill from the current file" : "", ClRel(f));
    return g_clSetN;
}
static int ClQuitImpl() {
    RkQuit();
    if (g_clOut.pkg) ClOutAbortImpl();
    const int n = g_clSetN;
    g_clSetN = 0, g_clReq = 0, g_clSrc[0] = 0, g_clHeldN = 0, g_clSkipFor[0] = 0, g_clMemoLot = 0;
    memset(g_clWhy, 0, sizeof g_clWhy), g_clSrcVt = 0;
    return n;
}

// "born mark" (ts3fixes cloudedborn after a first-visit load): op 0 begin (source of lot id), 1 add row, 2 write the skip list,
// 4 clean every skip list and the manifests of harness games (ledger untouched for other games)
static ClLot g_clMark[CL_MAX];
static int g_clMarkN;
static wchar_t g_clMarkFor[MAX_PATH];
static ClAdvKey g_clMarkKeys[CL_KEYS_MAX];  // §70.5
static int g_clMarkKeyN;
static int ClMarkImpl(int op, ClU64 id, DWORD count, DWORD census, DWORD worth, DWORD flags) {
    if (op == 0) {
        g_clMarkN = 0, g_clMarkFor[0] = 0, g_clMarkCloudN = 0, g_clMarkRhN = 0, g_clMarkKeyN = 0;
        const DWORD lot = ClFindLot(id);
        const int ok = lot && ClSource(lot, g_clMarkFor);
        const bool world = ok && ClWorldFile(g_clMarkFor);
        if (!world) Log("clouded: born mark-refused lot=0x%016I64X found=%d source=%d .world=%d src vt 0x%08X (only a first-visit .world load is marked)", id, lot ? 1 : 0, ok ? 1 : 0, world ? 1 : 0, ClPkgVt(lot));
        if (!world) g_clMarkFor[0] = 0;
        return world ? 0 : -1;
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
    if (op == 5) {  // the next page-in of this lot may find exactly `count` objects on it (its terrain ponds)
        g_clPreId = id, g_clPreN = count;
        return 0;
    }
    if (!g_clMarkFor[0]) return -1;
    if (op == 6) {  // §56: object (count = lo, census = hi) of lot id clouds on a keep lot
        if (g_clMarkCloudN >= CL_CLOUD_MAX) return -2;
        g_clMarkCloud[g_clMarkCloudN].lot = id, g_clMarkCloud[g_clMarkCloudN].obj = count | (ClU64)census << 32;
        return ++g_clMarkCloudN;
    }
    if (op == 9) {  // sec. 62.7: EA's map-tag draw point of the last record (v8..v10 = x, y, z bits; v11 = 1)
        if (!g_clMarkRhN || g_clMarkRh[g_clMarkRhN - 1].lot != id) return -6;
        DWORD* v = g_clMarkRh[g_clMarkRhN - 1].v;
        v[8] = count, v[9] = census, v[10] = worth, v[11] = 1;
        return g_clMarkRhN;
    }
    if (op == 7 || op == 8) {  // sec. 69: rabbit-hole record of lot id, first (7) or second (8) half of v0..v7
        if (op == 7 && g_clMarkRhN >= CL_RH_MAX) return -2;
        if (op == 8 && (!g_clMarkRhN || g_clMarkRh[g_clMarkRhN - 1].lot != id)) return -6;
        ClRh& r = op == 7 ? g_clMarkRh[g_clMarkRhN++] : g_clMarkRh[g_clMarkRhN - 1];
        const int b = op == 7 ? 0 : 4;
        if (op == 7) r = ClRh{}, r.lot = id;
        r.v[b] = count, r.v[b + 1] = census, r.v[b + 2] = worth, r.v[b + 3] = flags;
        return g_clMarkRhN;
    }
    if (op == 1) {
        if (g_clMarkN >= CL_MAX) return -2;
        g_clMark[g_clMarkN].id = id, g_clMark[g_clMarkN].count = count, g_clMark[g_clMarkN].census = census;
        g_clMark[g_clMarkN].worth = worth, g_clMark[g_clMarkN].flags = flags & ~CL_NATIVE_ONLY, g_clMark[g_clMarkN].ext = 0;
        return ++g_clMarkN;
    }
    wchar_t f[MAX_PATH];
    ClU64 size = 0, time = 0;
    if (!ClListPath(g_clMarkFor, f)) return -3;
    if (!ClStat(g_clMarkFor, &size, &time)) return -5;
    static char buf[CL_MAX * 64 + CL_CLOUD_MAX * 40 + CL_RH_MAX * 136 + CL_KEYS_MAX * (CL_KEY_LEN + 40) + 160];
    int k = _snprintf_s(buf, sizeof buf, _TRUNCATE, "# clouded born-skip 2 size=%I64u time=%016I64x\n# lot id, vanilla objects, class census, lot worth, flags (2 = vacant home), ext (docs/370 §55)\n", size, time);
    for (int i = 0; i < g_clMarkN && k > 0; i++) {
        const int m = _snprintf_s(buf + k, sizeof buf - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu %lu\n", g_clMark[i].id, g_clMark[i].count, g_clMark[i].census, g_clMark[i].worth, g_clMark[i].flags, g_clMark[i].ext);
        k = m < 0 ? -1 : k + m;
    }
    for (int i = 0; i < g_clMarkCloudN && k > 0; i++) {  // §56 cloud ids of keep lots (old readers skip 'k' lines)
        const int m = _snprintf_s(buf + k, sizeof buf - k, _TRUNCATE, "k %016I64x %016I64x\n", g_clMarkCloud[i].lot, g_clMarkCloud[i].obj);
        k = m < 0 ? -1 : k + m;
    }
    for (int i = 0; i < g_clMarkRhN && k > 0; i++) {  // sec. 69 rabbit-hole records
        const DWORD* v = g_clMarkRh[i].v;
        const int m = v[11] ? _snprintf_s(buf + k, sizeof buf - k, _TRUNCATE, "r %016I64x %lx %lx %lx %lx %lx %lx %lx %lx %lx %lx %lx %lx\n", g_clMarkRh[i].lot, v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11])
                            : _snprintf_s(buf + k, sizeof buf - k, _TRUNCATE, "r %016I64x %lx %lx %lx %lx %lx %lx %lx %lx\n", g_clMarkRh[i].lot, v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7]);
        k = m < 0 ? -1 : k + m;
    }
    for (int i = 0; i < g_clMarkKeyN && k > 0; i++) {  // §70.5 adventure keys (old readers skip 't' lines)
        const int m = _snprintf_s(buf + k, sizeof buf - k, _TRUNCATE, "t %016I64x %016I64x %s\n", g_clMarkKeys[i].lot, g_clMarkKeys[i].obj, g_clMarkKeys[i].key);
        k = m < 0 ? -1 : k + m;
    }
    const bool ok = k > 0 && ClWriteAll(f, buf, (DWORD)k);
    g_clSkipFor[0] = 0;  // read again at the next load
    Log("clouded: born mark-%s lots=%d %S", ok ? "written" : "fail", g_clMarkN, ClRel(f));
    return ok ? g_clMarkN : -4;
}

// §55: the ext word of a row added this mark (op 1 first); every ext bit is ts3fixes' own, stored as given
static int ClMarkExtImpl(ClU64 id, DWORD ext) {
    if (!g_clMarkFor[0]) return -1;
    const int k = ClFind(g_clMark, g_clMarkN, id);
    return k < 0 ? -2 : (g_clMark[k].ext = ext, k + 1);
}

// §70.5: one adventure key of a row added this mark (op 1 first); a key that is not printable ASCII is refused (the caller keeps the lot)
static int ClMarkKeyImpl(const char* key, ClU64 lot, ClU64 obj) {
    if (!g_clMarkFor[0]) return -1;
    if (ClFind(g_clMark, g_clMarkN, lot) < 0) return -2;
    if (!obj || !ClKeyOk(key)) return -3;
    if (g_clMarkKeyN >= CL_KEYS_MAX) return -4;
    ClAdvKey& e = g_clMarkKeys[g_clMarkKeyN];
    e.lot = lot, e.obj = obj, strcpy_s(e.key, key);
    return ++g_clMarkKeyN;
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
static int __cdecl ClIcVersion() { return g_clLive ? CL_IC_VERSION : 0; }
static int __cdecl ClIcCount() { return g_clLive ? g_clSetN : -1; }
static ClU64 __cdecl ClIcId(int i) { return i >= 0 && i < g_clSetN ? g_clSet[i].id : 0; }
static DWORD __cdecl ClIcExpect(DWORD lo, DWORD hi, int what) {
    const int k = ClFind(g_clSet, g_clSetN, ClU(lo, hi));
    if (what == 4) return (k < 0 ? 0 : g_clSet[k].defer) | (g_clDefer ? 0x80000000u : 0);  // §41.7: deferred creators; top bit = gates on
    if (what == 5) return k < 0 ? 0 : g_clSet[k].ext;  // §55 ext word (4 is the defer bits)
    return k < 0 ? 0 : what == 3 ? g_clSet[k].flags : what == 2 ? g_clSet[k].worth : what ? g_clSet[k].census : g_clSet[k].count;
}
// the world file's skip-list row of a lot (round-trip check: content equals the vanilla first-visit load); ~0 = no row
static DWORD ClListRowImpl(ClU64 id, int what) {
    const wchar_t* src = g_clSrc[0] ? g_clSrc : g_clSkipFor;
    if (!src[0]) return ~0u;
    wchar_t keep[MAX_PATH];
    wcscpy_s(keep, src), ClReadList(keep);
    const int k = ClFind(g_clSkip, g_clSkipN, id);
    return k < 0 ? ~0u : what == 5 ? g_clSkip[k].ext : what == 3 ? g_clSkip[k].flags : what == 2 ? g_clSkip[k].worth : what ? g_clSkip[k].census : g_clSkip[k].count;
}
// sec. 69: rabbit-hole record i of the loaded skip list; i < 0 = count; what 0 / 1 = lot lo / hi, 2..13 = v0..v11 (sec. 62.7)
static DWORD ClRhRecImpl(int i, int what) {
    if (i < 0) return (DWORD)g_clRhN;
    if (i >= g_clRhN || what < 0 || what > 13) return 0;
    return what == 0 ? (DWORD)g_clRh[i].lot : what == 1 ? (DWORD)(g_clRh[i].lot >> 32) : g_clRh[i].v[what - 2];
}
static DWORD __cdecl ClIcRhRec(int i, int what) {
    DWORD r = 0;
    __try {
        r = ClRhRecImpl(i, what);
    } __except (ClFault(GetExceptionInformation())) {
    }
    return r;
}
// sec. 69.4: the script RNG (MonoScriptHost +0xC30, MT19937 0x9C8 bytes, docs/125 §2.1) saved and put back around a peek draw
// (ts3fixes draws the caller's own RandomUtil.GetInt once, pages in the winner, then restores: the caller's draw repeats it).
// op 0 = usable, 1 = save, 2 = restore. In place, so the absolute read pointer at +0x9C0 stays valid. Refused (0) inside the
// autshadow reference run: its per-unit stream start (g_asRngPendS) would not repeat after a restore.
static u8 g_clRng[AS_RNG_LEN];
static bool g_clRngHeld;
static int ClRngImpl(int op) {
    u8* host = g_asHostPtr ? *g_asHostPtr : NULL;
    if (!host || g_asInRef || g_asRngPause) return 0;
    if (op == 1) return memcpy(g_clRng, host + AS_RNG_OFF, AS_RNG_LEN), g_clRngHeld = true, 1;
    if (op == 2) return g_clRngHeld ? (memcpy(host + AS_RNG_OFF, g_clRng, AS_RNG_LEN), g_clRngHeld = false, 1) : 0;
    return 1;
}
static int __cdecl ClIcRng(int op) { CL_GUARDED(ClRngImpl(op)) }
static DWORD __cdecl ClIcListRow(DWORD lo, DWORD hi, int what) {
    DWORD r = ~0u;
    __try {
        r = ClListRowImpl(ClU(lo, hi), what);
    } __except (ClFault(GetExceptionInformation())) {
    }
    return r;
}
// §70.5 the adventure keys of the current source's skip list (the list ListRow reads): count, ids (0 lot, 1 object), chars
static int ClKeysReadImpl() {
    const wchar_t* src = g_clSrc[0] ? g_clSrc : g_clSkipFor;
    if (!src[0]) return 0;
    wchar_t keep[MAX_PATH];
    wcscpy_s(keep, src), ClReadList(keep);
    return g_clKeyN;
}
static int __cdecl ClIcAdvKeyCount() { CL_GUARDED(ClKeysReadImpl()) }
static ClU64 __cdecl ClIcAdvKeyId(int i, int what) { return i >= 0 && i < g_clKeyN ? (what ? g_clKeys[i].obj : g_clKeys[i].lot) : 0; }
static int __cdecl ClIcAdvKeyChar(int i, int j) { return i >= 0 && i < g_clKeyN && j >= 0 && j < CL_KEY_LEN ? (u8)g_clKeys[i].key[j] : 0; }
static int ClMarkKeyStr(const void* ms, DWORD lo, DWORD hi, DWORD oLo, DWORD oHi) {  // EA MonoString {vtable, length, UTF-16 at +8}
    char k[CL_KEY_LEN];
    if (!ms || !Readable(ms, 8)) return -3;
    const int n = *(const int*)((const u8*)ms + 4);
    if (n <= 0 || n >= CL_KEY_LEN || !Readable((const u8*)ms + 8, (size_t)n * 2)) return -3;
    const wchar_t* w = (const wchar_t*)((const u8*)ms + 8);
    for (int i = 0; i < n; i++)
        if (w[i] < 0x20 || w[i] > 0x7E) return -3;  // no lossy key: the lot keeps its pin
        else k[i] = (char)w[i];
    k[n] = 0;
    return ClMarkKeyImpl(k, ClU(lo, hi), ClU(oLo, oHi));
}
static int __cdecl ClIcMarkKey(const void* key, DWORD lo, DWORD hi, DWORD oLo, DWORD oHi) { CL_GUARDED(ClMarkKeyStr(key, lo, hi, oLo, oHi)) }
static int __cdecl ClIcPageIn(DWORD lo, DWORD hi) { CL_GUARDED(ClPageInImpl(ClU(lo, hi))) }
static int __cdecl ClIcDone(DWORD lo, DWORD hi, int rc, int ok) { CL_GUARDED(ClDoneImpl(ClU(lo, hi), rc, ok)) }
static int __cdecl ClIcMark(int op, DWORD lo, DWORD hi, DWORD count, DWORD census, DWORD worth, DWORD flags) { CL_GUARDED(ClMarkImpl(op, ClU(lo, hi), count, census, worth, flags)) }
static int __cdecl ClIcMarkExt(DWORD lo, DWORD hi, DWORD ext) { CL_GUARDED(ClMarkExtImpl(ClU(lo, hi), ext)) }
static void __cdecl ClIcClock(DWORD gLo, DWORD gHi, DWORD tLo, DWORD tHi) { g_clGuid = ClU(gLo, gHi), g_clTicks = ClU(tLo, tHi); }
static int __cdecl ClIcOpen(const void* world, DWORD gLo, DWORD gHi, DWORD tLo, DWORD tHi) {
    ClStr(world, g_clWorld, sizeof g_clWorld);
    ClIcClock(gLo, gHi, tLo, tHi);
    CL_GUARDED(ClOpenImpl())
}
static int __cdecl ClIcQuit() { return ClQuitImpl(); }
// LotCount -> LotObject memo (docs/370 §29): a managed census asks LotCount once, then LotObject per index for the same lot, in
// one sim-thread call with no yield between. Each ClFindLot walks every lot node of the world with a VirtualQuery per node, so
// a find per index made a census of every lot (rc1f's re-cloud pick) cost seconds. LotCount always finds afresh and arms the
// memo; LotObject reuses it only for that same id while the node still reads as that lot. Sim thread only.
static int __cdecl ClIcLotCount(DWORD lo, DWORD hi) {
    const DWORD lot = ClFindLot(ClU(lo, hi));
    g_clMemoLot = lot, g_clMemoId = ClU(lo, hi);
    return lot ? ClLotObjects(lot) : -1;
}
static void __cdecl ClIcLog(const void* line) {
    char s[512];
    ClStr(line, s, sizeof s);
    Log("%s", s);
}
// docs/370 §49: lw\clouded\clouded-create-seen.txt, one "<class> <creator> <path>" line per pair ever seen (deduplicated
// across sessions, capped at 256 KB); ts3fixes' create detector sends each new pair once per session. Never in a save.
static int __cdecl ClIcSeen(const void* line) {
    char raw[256], s[256];
    ClStr(line, raw, sizeof raw);
    if (!ClSeenLine(raw, s, sizeof s)) return 0;
    __try {
        return ClFileLine(L"clouded-create-seen.txt", s, true, 256 * 1024) ? 0 : 1;
    } __except (ClFault(GetExceptionInformation())) {
    }
    return -1;
}
// re-cloud (docs/370 §75): OutBegin -> managed Seed -> OutWrite (or OutAbort); a fault in OutBegin tears the page-out down
static int __cdecl ClIcOutBegin(DWORD lo, DWORD hi) {
    int r = -99;
    g_clStep = "";
    __try {
        r = ClOutBeginImpl(ClU(lo, hi));
    } __except (ClFault(GetExceptionInformation())) {
        r = -99;
    }
    if (r == -99) __try {
            ClOutAbortImpl();
        } __except (ClFault(GetExceptionInformation())) {
        }
    return r;
}
static int __cdecl ClIcOutWrite(int count, DWORD census, int same) { CL_GUARDED(ClOutWriteImpl(count, census, same)) }
static int __cdecl ClIcOutAbort() { CL_GUARDED(ClOutAbortImpl()) }
static ClU64 __cdecl ClIcLotObject(DWORD lo, DWORD hi, int index) {  // object id (+8 / +0xC) of lot vector entry index; 0 out of range
    ClU64 id = 0;
    __try {
        const ClU64 want = ClU(lo, hi);
        const DWORD m = g_clMemoLot;
        const DWORD lot = m && g_clMemoId == want && CL_RD(m) == CL_LOT_VT && CL_RD(m + 0x48) == lo && CL_RD(m + 0x4C) == hi ? m : ClFindLot(want);
        const int n = lot ? ClLotObjects(lot) : 0;
        const DWORD obj = index >= 0 && index < n ? CL_RD(CL_RD(lot + 0x14) + (DWORD)index * 4) : 0;
        if (obj && Readable((const void*)(uintptr_t)obj, 0x10)) id = CL_RD(obj + 8) | (ClU64)CL_RD(obj + 0xC) << 32;
    } __except (ClFault(GetExceptionInformation())) {
        id = 0;
    }
    return id;
}
static int __cdecl ClIcImposter(DWORD lo, DWORD hi, int op) { CL_GUARDED(ClImposterImpl(ClU(lo, hi), op)) }
// ---- born script state (docs/370 §64.5, [Clouded] KeepScriptState, default 0) ----
// World load: ScriptComponent_LoadFromStream 0x950280 queues (id, stream index) through 0x94FCE0 (call 0x9503F3); one drain
// 0x94EF80 binds the queue against the world-file reader, then EndLoadObjects (V-660-71). A page-in queues the same records but
// never drains (no OBJS stream, I-660-73), so a record with saved script state comes back with no logic. With the switch, the
// queue call records (id, index) of the plain born row being paged in; ts3fixes then binds the logic it held from the reader.
static const DWORD CL_BS_SITE = 0x009503F3, CL_BS_FN = 0x0094FCE0;
static const int CL_BS_MAX = 512;

static DWORD g_clBsPair[CL_BS_MAX][3];
typedef unsigned __int64(__fastcall* ClBsQueueFn)(DWORD loader, DWORD edx, DWORD lo, DWORD hi, DWORD index, DWORD stack);
static unsigned __int64 __fastcall ClBsQueue(DWORD loader, DWORD edx, DWORD lo, DWORD hi, DWORD index, DWORD stack) {
    if (g_clReq && !g_clBsRow && (int)index >= 0 && g_clBsN < CL_BS_MAX)
        g_clBsPair[g_clBsN][0] = lo, g_clBsPair[g_clBsN][1] = hi, g_clBsPair[g_clBsN][2] = index, g_clBsN++;
    return ((ClBsQueueFn)(uintptr_t)CL_BS_FN)(loader, edx, lo, hi, index, stack);
}
static const CallSite kClBsSites[] = {{CL_BS_SITE, CL_BS_FN, (void*)ClBsQueue}};
// pairs recorded by the last page-in: count, or -2 refill / -3 page file (other indexes, never bound), -1 switch off
static int __cdecl ClIcScriptPairs() { return g_clBsOn != 1 ? -1 : g_clBsRow ? g_clBsRow : g_clBsN; }
static DWORD __cdecl ClIcScriptPair(int i, int what) { return i < 0 || i >= g_clBsN || what < 0 || what > 2 ? 0 : g_clBsPair[i][what]; }
static int __cdecl ClIcPagedState(DWORD lo, DWORD hi) {  // -1 no row, else the row's flags (CL_PAGED 0x00800000, ...)
    const int k = ClFind(g_clSet, g_clSetN, ClU(lo, hi));
    return k < 0 ? -1 : (int)g_clSet[k].flags;
}
// ---- docs/370 §65.8 id reserve + page-in remap ([Clouded] ReserveIds=0, Steam 1.67 only, sim thread only) ----
// Reserve: the two calls into the id generator 0x7CFC00 (cdecl, one int arg, u64 in edx:eax) inside the script-create draw
// 0x939680 (0x93968B first draw, 0x9396D7 live-clash redraw) go to ClDrawHook, which redraws while the id is in g_clRes (ids of
// born / paged-out objects, filled by ts3fixes through Reserve op 1). Remap: the stream create's ReserveId call 0x939B94
// (thiscall, ret 8, u64; 0 = a live object holds the saved id) goes to ClReserveHook: only inside a clouded page-in, a failed
// non-zero id is retried with a fresh draw and the old -> new pair kept for ts3fixes (CloudedIdentityCore.Remap). Other creates
// (world load, save load) are untouched: the hook returns EA's answer.
static const DWORD CL_IDGEN = 0x007CFC00, CL_IDGEN_SITE1 = 0x0093968B, CL_IDGEN_SITE2 = 0x009396D7;
static const DWORD CL_RESERVE = 0x009399F0, CL_RESERVE_SITE = 0x00939B94;
enum { CL_RES_CAP = 16384, CL_REMAP_MAX = 256, CL_REDRAW_MAX = 64 };
static ClU64 g_clRes[CL_RES_CAP];  // open addressing; 0 = empty, 1 = deleted (EA ids are never 0 or 1)
static int g_clResN, g_clResUsed;
static ClU64 g_clRemapOld[CL_REMAP_MAX], g_clRemapNew[CL_REMAP_MAX];
static int g_clRemapN;
static ClU64 g_clInPageIn;  // the lot of the clouded page-in in progress, 0 outside
static LONG g_clRedraws, g_clRemapFails;
static bool g_clReserveLive;
static DWORD ClResSlot(ClU64 v) { return (DWORD)((v * 0x9E3779B97F4A7C15ULL) >> 50) & (CL_RES_CAP - 1); }
static bool ClResHas(ClU64 v) {
    if (v < 2 || !g_clResN) return false;
    for (DWORD i = ClResSlot(v), n = 0; n < CL_RES_CAP && g_clRes[i]; i = (i + 1) & (CL_RES_CAP - 1), n++)
        if (g_clRes[i] == v) return true;
    return false;
}
static int ClResAdd(ClU64 v) {  // 1 added, 0 already in, -1 full or bad id
    if (v < 2) return -1;
    if (ClResHas(v)) return 0;
    if (g_clResUsed >= CL_RES_CAP * 3 / 4) return -1;  // shortcut: no rehash of deleted slots; a clear (op 0) at world load resets
    DWORD i = ClResSlot(v);
    while (g_clRes[i] > 1) i = (i + 1) & (CL_RES_CAP - 1);
    if (!g_clRes[i]) g_clResUsed++;
    g_clRes[i] = v, g_clResN++;
    return 1;
}
static int ClResDel(ClU64 v) {
    if (v < 2) return 0;
    for (DWORD i = ClResSlot(v), n = 0; n < CL_RES_CAP && g_clRes[i]; i = (i + 1) & (CL_RES_CAP - 1), n++)
        if (g_clRes[i] == v) return g_clRes[i] = 1, g_clResN--, 1;
    return 0;
}
typedef ClU64(__cdecl* ClDrawFn)(int);
static ClDrawFn g_clDraw = (ClDrawFn)(uintptr_t)CL_IDGEN;
static ClU64 ClRedraw(ClU64 v, int a) {  // EA's generator never repeats its last value, so each redraw is a new id
    for (int i = 0; i < CL_REDRAW_MAX && ClResHas(v); i++) InterlockedIncrement(&g_clRedraws), v = g_clDraw(a);
    return v;
}
static ClU64 __cdecl ClDrawHook(int a) { return ClRedraw(g_clDraw(a), a); }
typedef ClU64(__fastcall* ClReserveFn)(void* svc, void* edx, DWORD lo, DWORD hi);
static ClReserveFn g_clReserve = (ClReserveFn)(uintptr_t)CL_RESERVE;
static ClU64 ClReserveRetry(void* svc, ClU64 r, DWORD lo, DWORD hi) {
    if (r || !(lo | hi) || !g_clInPageIn) return r;
    const ClU64 old = lo | (ClU64)hi << 32, nu = g_clReserve(svc, NULL, 0, 0);  // a fresh draw (0x939680, through ClDrawHook)
    if (!nu || g_clRemapN >= CL_REMAP_MAX) {
        InterlockedIncrement(&g_clRemapFails);
        Log("clouded: identity remap-fail lot=0x%016I64X old=0x%016I64X (%s): the object stays out, as EA's failed create", g_clInPageIn, old, nu ? "pair list full" : "no fresh id");
        return 0;  // shortcut: the fresh id stays reserved in EA's table until the next load when the pair list is full
    }
    g_clRemapOld[g_clRemapN] = old, g_clRemapNew[g_clRemapN++] = nu;
    Log("clouded: identity collision lot=0x%016I64X old=0x%016I64X new=0x%016I64X", g_clInPageIn, old, nu);
    return nu;
}
static ClU64 __fastcall ClReserveHook(void* svc, void*, DWORD lo, DWORD hi) { return ClReserveRetry(svc, g_clReserve(svc, NULL, lo, hi), lo, hi); }
static const CallSite kClReserveSites[] = {
    {CL_IDGEN_SITE1, CL_IDGEN, (void*)ClDrawHook}, {CL_IDGEN_SITE2, CL_IDGEN, (void*)ClDrawHook}, {CL_RESERVE_SITE, CL_RESERVE, (void*)ClReserveHook}};
// ts3fixes: op 0 clear set + pairs, 1 add id, 2 remove id, 3 set size, 4 has id, 5 pair count, 6..9 pair k (lo = k): old lo, old
// hi, new lo, new hi; 10 drop the pairs read, 11 redraws, 12 remap fails, 13 live (hooks in)
static int ClReserveImpl(int op, DWORD lo, DWORD hi) {
    const ClU64 v = lo | (ClU64)hi << 32;
    switch (op) {
    case 0: memset(g_clRes, 0, sizeof g_clRes), g_clResN = g_clResUsed = 0, g_clRemapN = 0; return 0;
    case 1: return ClResAdd(v);
    case 2: return ClResDel(v);
    case 3: return g_clResN;
    case 4: return ClResHas(v) ? 1 : 0;
    case 5: return g_clRemapN;
    case 10: g_clRemapN = 0; return 0;
    case 11: return (int)g_clRedraws;
    case 12: return (int)g_clRemapFails;
    case 13: return g_clReserveLive ? 1 : 0;
    }
    if (op >= 6 && op <= 9 && lo < (DWORD)g_clRemapN) {
        const ClU64 p = op < 8 ? g_clRemapOld[lo] : g_clRemapNew[lo];
        return (int)(op % 2 == 0 ? (DWORD)p : (DWORD)(p >> 32));
    }
    return -1;
}
static int __cdecl ClIcReserve(int op, DWORD lo, DWORD hi) { CL_GUARDED(ClReserveImpl(op, lo, hi)) }
static int ClPageInBody(ClU64 id);
static int ClPageInImpl(ClU64 id) {  // shortcut: a fault inside leaves g_clInPageIn set until the next page-in (the fault is logForbid)
    g_clInPageIn = id;
    const int r = ClPageInBody(id);
    g_clInPageIn = 0;
    return r;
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
        {"Ts3Fixes.CloudedNative::ListRow", (const void*)ClIcListRow}, {"Ts3Fixes.CloudedNative::MarkExt", (const void*)ClIcMarkExt},
        {"Ts3Fixes.CloudedNative::Seen", (const void*)ClIcSeen},
        {"Ts3Fixes.RecSkipNative::Pick", (const void*)RkIcPick},       {"Ts3Fixes.RecSkipNative::PageIn", (const void*)RkIcPageIn},
        {"Ts3Fixes.RecSkipNative::Out", (const void*)RkIcOut},         {"Ts3Fixes.RecSkipNative::Stat", (const void*)RkIcStat},
        {"Ts3Fixes.CloudedNative::OutBegin", (const void*)ClIcOutBegin}, {"Ts3Fixes.CloudedNative::OutWrite", (const void*)ClIcOutWrite},
        {"Ts3Fixes.CloudedNative::OutAbort", (const void*)ClIcOutAbort}, {"Ts3Fixes.CloudedNative::LotObject", (const void*)ClIcLotObject},
        {"Ts3Fixes.CloudedNative::Imposter", (const void*)ClIcImposter}, {"Ts3Fixes.CloudedNative::PagedState", (const void*)ClIcPagedState},
        {"Ts3Fixes.CloudedNative::Reserve", (const void*)ClIcReserve},
        {"Ts3Fixes.CloudedNative::RhRec", (const void*)ClIcRhRec}, {"Ts3Fixes.CloudedNative::Rng", (const void*)ClIcRng},
        {"Ts3Fixes.CloudedNative::MarkKey", (const void*)ClIcMarkKey}, {"Ts3Fixes.CloudedNative::AdvKeyCount", (const void*)ClIcAdvKeyCount},
        {"Ts3Fixes.CloudedNative::AdvKeyId", (const void*)ClIcAdvKeyId}, {"Ts3Fixes.CloudedNative::AdvKeyChar", (const void*)ClIcAdvKeyChar},
        {"Ts3Fixes.CloudedNative::ScriptPairs", (const void*)ClIcScriptPairs}, {"Ts3Fixes.CloudedNative::ScriptPair", (const void*)ClIcScriptPair},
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
    // §41.7: without the gates the managers make fresh helpers on born lots and ts3fixes pairs the twins by position (fallback)
    // §56 per-object keep: only with [Clouded] KeepObjects=1 (default 0); without it a keep row is an ordinary born lot
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"KeepObjects", 0, ini) == 1)
        g_clKeepOn = PatchCalls("clouded: born keep objects (create 0x939B60 at 0xC71067 gated)", kClKeepSite, 1);
    // §57 record skip: only with [Clouded] RecordSkip=1 (default 0); shares the 0xC71067 site with the keep gate (one patch)
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"RecordSkip", 0, ini) == 1)
        g_rkOn = g_clKeepOn || PatchCalls("clouded: record skip (create 0x939B60 at 0xC71067 gated)", kClKeepSite, 1);
    if (g_rkOn) Log("OK   clouded: record skip RecordSkip=1 version %d (world-file loads only; index lw/clouded/record-index-*.bin)", RK_VERSION);
    if (g_clLive) g_clDefer = PatchCalls("clouded: born helper creators deferred (stairs 0xB22B00 x2, pool 0xB6D8F0 x3, platform 0xB57F20 x4)", kClDeferSites, 9);
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"ReserveIds", 0, ini))  // §65.8: default 0
        g_clReserveLive = PatchCalls("clouded: id reserve (draws 0x93968B/0x9396D7 -> redraw on clouded ids, page-in ReserveId 0x939B94 -> remap)", kClReserveSites, 3);
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"KeepScriptState", 0, ini))
        g_clBsOn = PatchCalls("clouded: born script state (KeepScriptState=1, queue call 0x9503F3 -> 0x94FCE0)", kClBsSites, 1) ? 1 : -1;
    ts3native_clouded.enabled = g_clLive ? 1 : 0;
    Log("%s clouded: born version %d Born=%d Verbose=%d KeepObjects=%d: %s", g_clLive ? "OK  " : "SKIP", CL_VERSION, on, g_clVerbose, g_clKeepOn ? 1 : 0,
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
