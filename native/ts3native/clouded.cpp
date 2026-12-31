// [Clouded] Born (docs/370 P2, native core): born-paged lots on any world, owned by Modernization. Included by ts3native.cpp.
// Ported (one design, not a copy kept in step) from Boundless Atlas native/atlas/born.inl + the born parts of
// pagedlots.cpp In() (Atlas origin/main 06f02f0). Atlas keeps its copy until after its 12-10 release and then stands down on
// the ts3native_clouded export (docs/handoff/clouded-atlas-switch-1204.md).
//
// Switch: [Clouded] Born=0 (default off), Verbose=0. Steam 1.67 and EA 1.69 (docs/51 §725; the code says Steam addresses,
// TS3A maps them). Retail 1.67 has no rows for them: stand-down line. Needs [SaveWrite] Enabled=1 (its SaveGameHook writes the save manifest): without it, off.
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

#include "clouded-stubs.inl"  // docs/370 §113: CloudedNative stubs while clouding is off (both builds)
#ifndef TS3A_RETAIL
typedef unsigned __int64 ClU64;
static const DWORD CL_SLOT = TS3A(0x0106528C), CL_EA_LOAD = TS3A(0x00C70320), CL_FIXUP = TS3A(0x00AB5130);
static DWORD CL_WM_PP = TS3A(0x011ECBC4);  // not const: the selftest points it at a fake world
static const DWORD CL_LOT_VT = TS3A(0x01065268), CL_LAYER_VT = TS3A(0x010641B0), CL_CTX_VT = TS3A(0x01043F8C), CL_PKG_VT = TS3A(0x00FB2600);
// the world database classes 0xC63500 opens (docs/51 V-660-4): DBPF subclass (World/userKey) and PackedStream; slot +0x0C kind id,
// slot +0x28 returns the path pointer (DBPF +0x24, PackedStream +0x1C) [verified, capstone 1.67]
static const DWORD CL_PKG_VT2 = TS3A(0x01048DA0), CL_PSTREAM_VT = TS3A(0x00FFD790);  // kind ids 0x2A43BD44 (both DBPF), 0x03C4B9A4
static const DWORD CL_NEW = TS3A(0x004E4170), CL_PKG_CTOR = TS3A(0x004A8F70), CL_CTX_CTOR = TS3A(0x007D76F0), CL_CTX_DTOR = TS3A(0x007D7760);
static const DWORD CL_SET_INIT = TS3A(0x00936EB0), CL_SET_FILL = TS3A(0x009375A0), CL_SET_DTOR = TS3A(0x00936CE0), CL_RD_CTOR = TS3A(0x007D3C30), CL_RD_DTOR = TS3A(0x007D3C60);
static const DWORD CL_TAB_CTOR = TS3A(0x007D69B0), CL_TAB_DTOR = TS3A(0x007D6660), CL_TAB_LOAD = TS3A(0x007D71C0), CL_NAMES = TS3A(0x00C71740), CL_SCENE = TS3A(0x00AC1130);
static const DWORD CL_TABLE_GROUP = 0x00F0B54D;
// re-cloud page-out (Atlas P1 OutBegin / OutWrite, docs/370 §75), Steam 1.67, re-read with capstone 2026-12-04: tagged new (cdecl,
// size/name/flags used), writer ctor / init / dtor (vtable 0x0101A218, ret 0), set mode (writes set+0x19, ret 4), script save begin
// (sets ctx+0x41, ret 0), lot vtable +0x28 = 0xC6F520 (ret 0xC), table save (ret 0x14), script save end 0x94F3D0 (ctx vtable +0x1C
// 0x94F640 calls it for a per-lot save: clears ctx+0x41 and writes the script stream into the stream context, ret 4)
static const DWORD CL_NEW_TAGGED = TS3A(0x004E41F0), CL_WR_CTOR = TS3A(0x007D3F70), CL_WR_INIT = TS3A(0x007D4420), CL_WR_DTOR = TS3A(0x007D3EC0), CL_SET_MODE = TS3A(0x00936DB0);
static const DWORD CL_SCRIPT_SAVE = TS3A(0x0094ED90), CL_SCRIPT_END = TS3A(0x0094F3D0), CL_LOT_SAVE = TS3A(0x00C6F520), CL_TAB_SAVE = TS3A(0x007D6710);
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

// CL_IC_VERSION: the internal-call surface (2 = Mark op 9 + RhRec what 10..13, docs/370 sec. 62.7; 3 = TreeMerge on treedrop1207e,
// docs/370 §120, or PageInCost on pc1207, docs/384 §7; 4 = both, merged at clouded-1207; 5 = PageInSlice + PageInSliced,
// docs/384 §12.1 / §13 (on saveload-born-cloud-1208 alone: 5 = save-load Defer*/Bound/Census, docs/370 §10.1); 6 = ImposterGate,
// docs/382 §8, merged at clouded-1207r2 (3 on clouded-imposter-veto-1206 only); 7 = DestroyRec + DestroyRecId, docs/384 §4.1 r2k;
// 12 = RcKeep, docs/370 §217.6; 8 = N1 IndexOf / Gen / LotObjects, perf/n1-clouded-index-1208; 9 = LotJournal + LotJournalId, docs/389 N2; 10 = CallerFrames, docs/370 §159.3; the save-load ICs
// joined at clouded-cost-1208 (present from 9 on in joined builds); the export struct stays CL_VERSION
// 12 = Mark ops 12 / 13 (kept identity query / live kept count, docs/370 §56.5, bugfix/keep-rabbit-hole-1210), and RcKeep with them from merge 1208z; 11 = Prefetch, docs/395
// 14 = DeferRow what 2/3 (a carried row's t0) + DeferStage op 5 + Carry (docs/1001, feature/clouded-carry-save-1211)
// 13 = Mark op 14 (houseboat sailing H0 probe, read-only, docs/394 §15, feature/clouded-hb-sailing-1211)
// 14 = Mark ops 15 / 16 (RabbitHoleCloud read-back / re-cloud keep arm, docs/1003, feature/clouded-rabbithole-1211; arm was op 14 on the lane, moved at merge 1212: op 14 is the H0 probe)
// 15 = carry-save lot format (docs/1001, bugfix/carry-layout-1212): ClCarry parser reads the real lot record
// 16 = LodDist (docs/1007, clouding under Apex lot streaming) + TakeRequest (docs/1008, clouded lot query export), merge 1212: both lanes added the icalls at 15
// 17 = DeferRow what 4 (saved objects on the lot now, docs/370 sec. 233), bugfix/born-double-mailbox-1213; 18 is feature/dive-lots-cloud-1213
// 19 = DeferRow what 5 (how many objects the save's list names for the lot), bugfix/born-gaps-1213
// 20 = RecordSkip: a save with records missing gets a full copy from native too; pick list key "k 2" (Pick 11 takes the managed version)
// docs/370 sec. 233 (tools/harness/gate-check.ts --run-mutants native/ts3native/clouded.cpp --check "node tools/selftest/bornensure/native-check.ts"):
// mutant: ["a list of another save defers", "listMark != fileMark ?", "false ?"]
// mutant: ["the mark is not asked", "const char* bad = g_clDefListN ? ClDeferMarkBad(mark, mark ? ClFileMark(src) : 0) : NULL", "const char* bad = NULL"]
// mutant: ["a dropped list keeps its rows", "g_clDefListN = 0, g_clDefGuid = g_clDefTicks = 0;  // dropped", "// dropped"]
// mutant: ["the size is not in the mark", "h = (h ^ left) * 1099511628211ull;", ""]
// mutant: ["the last odd bytes are not in the mark", "for (DWORD i = 0; i < got; i += 8) {", "for (DWORD i = 0; i + 8 <= got; i += 8) {"]
// mutant: ["only the first MB is in the mark", "left -= got;", "left = 0;"]
// mutant: ["the save writes no mark", "const ClU64 mark = nhd ? ClFileMark(nhd, &err) : 0;", "const ClU64 mark = 0;"]
// mutant: ["the log hides why the file was not opened", "*err = f == INVALID_HANDLE_VALUE ? GetLastError() : 0;", "*err = 0;"]
// mutant: ["the log hides a short read", "if (!ok && err) *err = ERROR_HANDLE_EOF;", ""]
// mutant: ["no path reads as not opened", "if (!nhd) return \" (no path", "if (false) return \" (no path"]
// mutant: ["load-now defers the lot again", "CL_RB(wm + 0x41) || g_clInLoad) return 1;", "CL_RB(wm + 0x41)) return 1;"]
// mutant: ["a second row of a lot", "if (ClFind(g_clSet, g_clSetN, *id) >= 0) return 8;", ""]
// mutant: ["a lot load-now refused counts as loaded", "ClDoneImpl(id, rc, 1);", "ClDoneImpl(id, 0, 1);"]
// mutant: ["a nested load takes the buffers of the sliced one", "return g_clReq || ClSlInFlight() || ClOutOpen();", "return g_clReq || ClOutOpen();"]
// mutant: ["a load starts inside an open page-out", "return g_clReq || ClSlInFlight() || ClOutOpen();", "return g_clReq || ClSlInFlight();"]
// mutant: ["a page with a failed write is used", "if (ctxOk) return 0;", "return 0;"]
// mutant: ["the refused page stays on disk", "DeleteFileW(temp);", ""]
// mutant: ["an unreadable ledger is written anew", "u8* p = ClReadAll(f, &n, err);", "u8* p = ClReadAll(f, &n);"]
// mutant: ["an unreadable ledger reads as no born lots", "return has || e;", "return has;"]
// mutant: ["a nested refusal frees the running load", "if (rc == -2 && g_clReq == id && g_clInPageIn == id) {", "if (false) {"]
// mutant: ["a fault keeps the page-in mark", "if (rc == -99 && g_clInPageIn == id) g_clInPageIn = 0;", ""]
// mutant: ["a manifest row is taken twice", "if (ClFind(g_clSet, g_clSetN, row.id) >= 0) return 1;", ""]
// mutant: ["a full set takes one more row", "if (g_clSetN >= CL_MAX) return 2;", "if (g_clSetN > CL_MAX) return 2;"]
// mutant: ["done of another lot frees the slot", "if (g_clReq == id) g_clReq = 0;", "g_clReq = 0;"]
// mutant: ["done ends a lot that still slices", "if (ClSlInFlight() == id) {", "if (false) {"]
// mutant: ["a refused load takes the page-in mark", "if (ClPageInBusy()) return g_clSwap = ClSrcSwap{}, -2;  // before", "// before"]
// mutant: ["load-now hides a refused lot", "fail += rc != 0;", ""]
// mutant: ["load-now takes rows that are not deferred", "if (!(g_clSet[i].defer & CL_SLDEF)) continue;", ""]
// mutant: ["load-now stays on", "g_clInLoad = false;  // a fault", "// a fault"]
// mutant: ["load-now does not ask for the binds", "const int rc = ClLoadNowRc(one, objects, g_clBoundB, g_clBoundW);", "const int rc = one;"]
// mutant: ["load-now judges a lot by the binds of the lot before", "const int one = g_clLoadNowOne(id);", "const int g_clBoundB = ::g_clBoundB, g_clBoundW = ::g_clBoundW, one = g_clLoadNowOne(id);"]
// mutant: ["a refused bind is not counted", "if (held) (*want)++;", ""]
// mutant: ["a row EA leaves unbound refuses the lot", "if (held) (*want)++;", "(*want)++;"]
// mutant: ["a deferred lot is judged by the managed count", "const int ids = p.def ? ClDeferWhole(id, after) : -1;", "const int ids = -1;"]
// mutant: ["a deferred lot: one object too many is fine", "after == g_clDefCnt[k] && on == (DWORD)after", "on == (DWORD)g_clDefCnt[k]"]
// mutant: ["a deferred lot: a swapped object is fine", "after == g_clDefCnt[k] && on == (DWORD)after", "after == g_clDefCnt[k]"]
// mutant: ["a deferred lot: a lost object is fine", "after == g_clDefCnt[k] && on == (DWORD)after", "on == (DWORD)after"]
// mutant: ["a deferred lot without an id line is whole", "if (k < 0 || g_clDefCnt[k] < 0) return -1;", "if (k < 0 || g_clDefCnt[k] < 0) return 1;"]
// mutant: ["saved ids: only behind the last hit", "at + j < no ? at + j : at + j - no", "at + j < no ? at + j : no - 1"]
// mutant: ["load-now: no bind at all is fine", "rows <= 0 || bound != rows", "bound != rows"]
// mutant: ["load-now: a part of the binds is fine", "rows <= 0 || bound != rows", "rows <= 0"]
// mutant: ["load-now: an empty lot is an error", "!objects || ", ""]
// mutant: ["the list's object count is not told", "if (what == 5) return g_clDefCnt", "if (what == 99) return g_clDefCnt"]
// mutant: ["the ext word of a row is not told", "if (what == 5) return k < 0", "if (what == 99) return k < 0"]
// mutant: ["a failed save leaves its rows staged", "if (result) g_clStageN = -1;", ""]
// mutant: ["a good save drops its rows", "if (result) g_clStageN = -1;", "g_clStageN = -1;"]
static const int CL_VERSION = 1, CL_IC_VERSION = 22, CL_MAX = 512, CL_KEEP = 5;  // docs/370 §53 S2: manifests are never pruned; CL_KEEP only sizes the page-prune scan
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
// bits 23-30 of a row without CL_EXT_CWT: ts3fixes' script-less count (born-lists-restart-1230); all a deferred row keeps
static DWORD ClExtDeferred(DWORD ext) { return (ext & CL_EXT_CWT) ? 0 : ext & 0x7F800000u; }
static void ClDeferAdmit(ClU64 id);  // a load-list row becomes a live deferred row
static const DWORD CL_FOREIGN = 1, CL_VACANT = 2, CL_REFILL = 4, CL_WBDATA = 8;  // row flags: objects of another source; vacant home; refill from the current file; the mark load ran EA's world-builder step with data (docs/370 §27: page-in replays it)
static const DWORD CL_NATIVE_ONLY = CL_FOREIGN | CL_REFILL;  // set by native only; every other bit is ts3fixes' own row data, stored as given (docs/370 §47: descendant pick record, cause-effect spawner)
// CL_PAGED (bit 23): re-clouded (docs/370 §21): the source is the page file <guid dir>page.<id>.<gen>.pkg, not the world file;
// a paged row has a 7th column, its page generation. CL_SAME lives in `defer` (in memory only, never written): a paged lot
// unchanged since the world file (saved as a born row).
static const DWORD CL_SAME = 0x200;
struct ClLot { ClU64 id; DWORD count, census, worth, flags, defer, ext, gen; ClU64 t0; DWORD seal; };  // ext: §55 second row word (6th column); defer: CL_DEF_* bits + CL_SAME, this session only (never in a file); gen: 7th column, CL_PAGED rows only; seal: 9th, the page header's CRC (0 = none), proves PageCopy's copy when the header is lost
// CL_SLDEF lives in `defer` (session only, never written): deferred on a save load ([Clouded] SaveLoad, docs/370 §10.1: source the
// save's .nhd working copy, binds by save index at page-in)
static const DWORD CL_SLDEF = 0x400;
static const DWORD CL_UNBOUND = 0x800;  // in `defer` too: its page-in ended -24 (a saved script not bound); a second load would double its objects
// save-load bind (docs/51 V-712-1/2, capstone Steam 1.67): host [0x11D4BBC] (0x7692B0), object manager [0x11DC350] (0x938B50), lookup
// 0x939560 (thiscall lo, hi; ret 8), component 0x935770 (thiscall [0x11E90F8]; ret 4), gates 0x11E90F4 / 0x11E90F5
static const DWORD CL_HOST_PP = TS3A(0x011D4BBC), CL_OBJMGR_PP = TS3A(0x011DC350), CL_OBJ_FIND = TS3A(0x00939560), CL_COMP = TS3A(0x00935770), CL_COMP_KEY = TS3A(0x011E90F8);
static const DWORD CL_BIND_OFF = TS3A(0x011E90F4), CL_STACK_ON = TS3A(0x011E90F5);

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
// this world's list could not be opened (held, damaged, no memory): its rows are unknown, not none. Until it is read no list
// is written or replaced and no lot is re-clouded; nothing is pruned until the game quits.
static bool g_clOwed;
static ClU64 g_clOwedList, g_clOpenTicks;  // the clock naming that list; the loaded save's clock
// of the save whose list is owed, as first loaded: its clock and write time bound the page scan; exact: that list was its own
static ClU64 g_clOweClock, g_clOweAt;
static bool g_clOweExact, g_clOweMarked, g_clAgain;
static wchar_t g_clOpenSave[MAX_PATH];     // the loaded save, for the read again
static volatile bool g_clDrWorld;  // docs/384 §4.1 r2k: a clouded world is open (ClOpen .. ClQuit); the destroy ring writes only then
static void ClDrQuit();  // clouded-destroyrec.inl
static void ClJnQuit();  // clouded-journal.inl (docs/389 N2)
static int g_clVerbose;
// docs/384 §7 M0 ([Clouded] PageInCost=1, default 0, diagnostics): timers of the last page-in, microseconds (ClIcPageInCost)
// 0 open (page check + package open + stream context, I/O set, resource table), 1 lot vtable +0x24 call (0xC70320) total,
// 2 script begin (context slot +8 0x950240: stream read + managed read), 3 script drain (slot +0xC 0x94FB60: binds,
// EndLoadObjects), 4 create = 1 - 2 - 3, 5 names + scene add, 6 EA's own script stopwatch delta (ctx+0x50, begin start to
// drain stop, so it spans 2..3 with the create between), 7 stopwatch mode (ctx+0x58: 1 = rdtsc ticks, logged raw), 8 objects
static int g_clCostOn;
static DWORD g_clCost[9];
static DWORD g_clCtxVt[9], g_clEaBegin, g_clEaEnd;  // private copy of the script context's vtable for one load (EA's table never written)
static LONGLONG g_clTBegin, g_clTEnd;
static LONGLONG ClQpc() { LARGE_INTEGER c; QueryPerformanceCounter(&c); return c.QuadPart; }
static DWORD ClUs(LONGLONG ticks) {
    static LONGLONG f;
    if (!f) { LARGE_INTEGER q; QueryPerformanceFrequency(&q); f = q.QuadPart ? q.QuadPart : 1; }
    return ticks <= 0 ? 0 : (DWORD)(ticks * 1000000 / f);
}
static DWORD ClCtxBeginRun(void* self, DWORD a, DWORD b) {
    const LONGLONG t = ClQpc();
    const DWORD r = ((DWORD(__fastcall*)(void*, void*, DWORD, DWORD))(uintptr_t)g_clEaBegin)(self, 0, a, b);
    g_clTBegin += ClQpc() - t;  // runs twice per load (first with a null stream): summed
    return r;
}
static DWORD ClCtxEndRun(void* self, DWORD a, DWORD b) {
    const LONGLONG t = ClQpc();
    const DWORD r = ((DWORD(__fastcall*)(void*, void*, DWORD, DWORD))(uintptr_t)g_clEaEnd)(self, 0, a, b);
    g_clTEnd += ClQpc() - t;
    return r;
}
// docs/370 §219.8 twin diagnostic ([Clouded] Verbose=1 only): each twin a keep page-in creates (lot, original id, fresh id,
// vtable) and whether EA's tail destroy at 0xC7122A (ClSlDestroy, ours when SlicedPageIn=1) took its fresh id. One line per twin
// at the page-in end (ClDoneImpl). Sim thread only. Pure table: selftest.
struct ClTwin { ClU64 lot, id, fresh; DWORD vt; u8 tail; };
#define CL_TWIN_MAX 64
static ClTwin g_clTwin[CL_TWIN_MAX];
static int g_clTwinN;
static bool g_clTwinHook;  // the tail site is ours (ClSlApply: g_clSlOn)
static void ClTwinAdd(ClU64 lot, ClU64 id, ClU64 fresh, DWORD vt) {
    if (g_clTwinN < CL_TWIN_MAX) g_clTwin[g_clTwinN].lot = lot, g_clTwin[g_clTwinN].id = id, g_clTwin[g_clTwinN].fresh = fresh, g_clTwin[g_clTwinN].vt = vt, g_clTwin[g_clTwinN].tail = 0, g_clTwinN++;
}
static void ClTwinTail(ClU64 fresh) {  // the tail's DestroyById(lo, hi)
    for (int i = 0; i < g_clTwinN; i++)
        if (g_clTwin[i].fresh == fresh) g_clTwin[i].tail = 1;
}
// copies this lot's rows to out (cap n) and drops them from the table; returns the count copied
static int ClTwinTake(ClU64 lot, ClTwin* out, int n) {
    int w = 0, k = 0;
    for (int i = 0; i < g_clTwinN; i++)
        if (g_clTwin[i].lot != lot) g_clTwin[w++] = g_clTwin[i];
        else if (k < n) out[k++] = g_clTwin[i];
    g_clTwinN = w;
    return k;
}
#include "clouded-sliced.inl"  // docs/384 §13 [Clouded] SlicedPageIn: the fiber core (ClSlOnFiber, ClSlCall) the proxies below use
static DWORD __fastcall ClCtxBegin(void* self, void*, DWORD a, DWORD b) {  // 0x950240: thiscall, 2 stack args, ret 8 [verified capstone]
    if (ClSlOnFiber()) {  // §13: managed read, served on the sim thread's own stack
        const DWORD v[3] = {(DWORD)(uintptr_t)self, a, b};
        return ClSlCall(CL_SL_BEGIN, v, 3);
    }
    return ClCtxBeginRun(self, a, b);
}
static DWORD __fastcall ClCtxEnd(void* self, void*, DWORD a, DWORD b) {  // 0x94FB60: thiscall, 2 stack args, ret 8 [verified capstone]
    if (ClSlOnFiber()) {
        const DWORD v[3] = {(DWORD)(uintptr_t)self, a, b};
        return ClSlCall(CL_SL_END, v, 3);
    }
    return ClCtxEndRun(self, a, b);
}
static ClLot g_clSkip[CL_MAX];
static int g_clSkipN;
static wchar_t g_clSkipFor[MAX_PATH];
static ClLot g_clSet[CL_MAX];  // lots empty by born paging in this world
static int g_clSetN;
static DWORD g_clGen;  // docs/389 N1: bumped at every g_clSet row add / removal / reorder / reset (Gen icall); sim thread only
static wchar_t g_clSrc[MAX_PATH];
static ClU64 g_clSrcSize, g_clSrcTime;
static ClU64 g_clReq, g_clGuid, g_clTicks;  // page-in in flight; game guid + clock ticks pushed by ts3fixes
static ClU64 g_clInPageIn;  // the lot of the clouded page-in in progress, 0 outside
static int g_clBsOn, g_clBsN, g_clBsRow;  // docs/370 §64.5 born script state; row: 0 plain born, -2 refill, -3 page file
static char g_clWorld[128];
static LONG g_clWhy[17];  // 15 / 16: a deferred row whose object ids are not in the defer list / do not fit the id reserve (docs/418 §9.1) loads whole now; 14: a deferred keep row (docs/370 §218.1) loads from the save, its manifest row clouds the rest; 12: a lot on the record-skip pick list (§57) is never born whole; 13: rabbit-hole row / keep row without the keep load (§201)
static const char* const kClWhy[12] = {"skip", "world loaded", "not a plain lot", "active lot", "script-context load flags set",
                                       "source not a DBPF file package", "not listed", "set full", "other world file", "fault", "lot type not listed",
                                       "source not a .world file (a save load: script state binds by save index, V-660-5)"};  // a save load with SaveLoad=1: 11 = not a .nhd, 6 = not on the defer list, 10 = not community
static DWORD g_clSrcVt;  // vtable of the last refusal-5 source (log only)
static wchar_t g_clRoot[MAX_PATH];  // ...\The Sims 3\ts3native\lw\clouded\ (trailing backslash)
#include "clouded-lotquery.inl"  // docs/1008: ts3native_lot_clouded / ts3native_lot_pagein_request (Apex lot streaming)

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
        unsigned long c = 0, h = 0, w = 0, f = 0, x = 0, g = 0, s = 0;
        ClU64 t0 = 0;  // docs/1001: 8th column, a carried defer row's T0 (0 = none)
        if (line[0] == '#' || sscanf_s(line, "%I64x %lu %lx %lu %lu %lu %lx %I64x %lx", &id, &c, &h, &w, &f, &x, &g, &t0, &s) < 1 || !id) continue;
        out[k].id = id, out[k].count = c, out[k].census = h, out[k].worth = w, out[k].flags = f, out[k].defer = 0, out[k].ext = x, out[k].gen = (f & CL_PAGED) ? g : 0, out[k].t0 = t0, out[k].seal = (f & CL_PAGED) ? s : 0;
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
// manifest: header line (path = rest of the line, UTF-8; then NUL, row count), one row per lot. v0.3.7 reads the header as a
// C string, so it sees only the path
static int ClFormat(char* out, size_t cap, ClU64 guid, ClU64 ticks, ClU64 size, ClU64 time, const wchar_t* src, const ClLot* lots, int n) {
    char path[MAX_PATH * 3];
    if (!WideCharToMultiByte(CP_UTF8, 0, src, -1, path, sizeof path, NULL, NULL)) return -1;
    int k = _snprintf_s(out, cap, _TRUNCATE, "clouded-born 1 guid=%016I64x ticks=%016I64x size=%I64u time=%016I64x src=%s%c rows=%d\n", guid, ticks, size, time, path, 0, n);
    for (int i = 0; i < n && k > 0 && (size_t)k < cap; i++) {
        const ClLot& r = lots[i];  // the generation column only on paged rows: a born row stays 6 columns (§55)
        char tail[32] = "";  // 7th gen; 8th t0 (0) and 9th seal only when the row has one
        if (r.flags & CL_PAGED) _snprintf_s(tail, sizeof tail, _TRUNCATE, r.seal ? " %08lx 0 %08lx" : " %08lx", r.gen, r.seal);
        const int m = _snprintf_s(out + k, cap - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu %lu%s\n", r.id, r.count, r.census, r.worth, r.flags, r.ext, tail);
        k = m < 0 ? -1 : k + m;
    }
    return k > 0 && (size_t)k < cap ? k : -1;
}
static int ClParse(const char* p, size_t n, ClU64* guid, ClU64* ticks, ClU64* size, ClU64* time, wchar_t* src, ClLot* lots, int cap) {
    const char* e = (const char*)memchr(p, '\n', n);
    // every written list ends in a newline: one that does not was cut short, and its rows are not all there
    // mutant: ["a list cut short is read as a shorter one", "|| p[n - 1] != '\\n'", ""]
    if (!e || p[n - 1] != '\n') return -1;
    char head[MAX_PATH * 3 + 200];
    const size_t hl = (size_t)(e - p);
    if (hl >= sizeof head) return -1;
    memcpy(head, p, hl);
    head[hl] = 0;
    int at = 0;
    if (sscanf_s(head, "clouded-born 1 guid=%I64x ticks=%I64x size=%I64u time=%I64x src=%n", guid, ticks, size, time, &at) != 4 || !at) return -1;
    if (!MultiByteToWideChar(CP_UTF8, 0, head + at, -1, src, MAX_PATH) || !src[0]) return -1;
    // a list cut at a line end has fewer lines than its header says; v0.3.7 lists carry no count
    const size_t l = strlen(head);
    int rows = 0, lines = 0;
    // mutant: ["a list cut at a line end is read as a shorter one", "lines != rows", "false"]
    if (l < hl) {
        for (const char* c = e + 1; c < p + n; c++) lines += *c == '\n';
        if (sscanf_s(head + l + 1, " rows=%d", &rows) != 1 || lines != rows) return -1;
    }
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
// docs/395: byte table of the bit loop this CRC-32 had before (same values, ~8x fewer steps; selftest TestClOffload checks
// it against the bit loop). Filled at static init, before any thread reads it.
struct ClCrcTable {
    DWORD t[256];
    ClCrcTable() {
        for (DWORD i = 0; i < 256; i++) {
            DWORD c = i;
            for (int k = 0; k < 8; k++) c = (c >> 1) ^ (0xEDB88320 & (0 - (c & 1)));
            t[i] = c;
        }
    }
};
static const ClCrcTable g_clCrcTabs;
static const DWORD* const g_clCrcTab = g_clCrcTabs.t;
static DWORD ClCrc32(const u8* p, size_t n) {
    DWORD c = 0xFFFFFFFF;
    for (size_t i = 0; i < n; i++) c = (c >> 8) ^ g_clCrcTab[(c ^ p[i]) & 0xFF];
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
// loc (optional, docs/1001): [0] file offset, [1] memory size, [2] compression word (0 none, 0xFFFF RefPack) of the match
static int ClDbpf(const u8* p, size_t n, DWORD type, ClU64 inst, DWORD* size, DWORD* loc = NULL) {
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
        if (f[0] == type && ((ClU64)f[2] << 32 | f[3]) == inst) {
            *size = fsz;
            if (loc) loc[0] = off, loc[1] = q[-2], loc[2] = q[-1] & 0xFFFF;
        }
    }
    return (int)count;
}
// clock ticks from "born.<16 hex>.txt"; pend: "born.<16 hex>.pending", ".unwritten", ".unwritten.prev" and ".<write time>.prev" too (a manifest written before its save, ClManifestPrepare)
static bool ClNameTicks(const wchar_t* name, ClU64* t, bool pend = false) {
    const size_t n = wcslen(name);
    return ((n == 25 && !_wcsicmp(name + 21, L".txt")) || (pend && n == 29 && !_wcsicmp(name + 21, L".pending")) || (pend && n == 31 && !_wcsicmp(name + 21, L".unwritten")) || (pend && n == 36 && !_wcsicmp(name + 21, L".unwritten.prev")) || (pend && n == 43 && !_wcsicmp(name + 38, L".prev"))) && !_wcsnicmp(name, L"born.", 5) && swscanf_s(name + 5, L"%16I64x", t) == 1;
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
// docs/395 [Clouded] Offload: the worker holds our files open for a flush or a check read (share read / write / delete, it never
// writes), so with it on every read here shares write and delete too (same bytes; a rename over a file the worker reads still works)
static bool CoFlushOn();
static void CoPostFlush(const wchar_t* path, const void* data, DWORD n);
static void CoBeforeRewrite(const wchar_t* path);
static bool CoPrunePost(const wchar_t* dir, const ClLot* live, int n);
static HANDLE g_coThread;
static DWORD CoNameHash(DWORD h, const wchar_t* s) {  // FNV-1a over a file name, '|' after it
    for (; *s; s++) h = (h ^ (DWORD)*s) * 16777619u;
    return (h ^ '|') * 16777619u;
}
// err: 0 = read, empty or no such file (a caller may write it anew); else why the content is unknown
static void* (*g_clReadAlloc)(size_t) = malloc;  // selftest: a failed allocation
static u8* ClReadAll(const wchar_t* path, DWORD* len, DWORD* err = NULL) {
    *len = 0;
    if (err) *err = 0;
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | (g_coThread ? FILE_SHARE_WRITE | FILE_SHARE_DELETE : 0), NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) {
        const DWORD e = GetLastError();
        if (err && e != ERROR_FILE_NOT_FOUND && e != ERROR_PATH_NOT_FOUND) *err = e;
        return NULL;
    }
    const DWORD n = GetFileSize(f, NULL);
    DWORD got = 0;
    u8* p = n && n < 0x1000000 ? (u8*)g_clReadAlloc(n) : NULL;
    DWORD bad = !p && n && n < 0x1000000 ? ERROR_NOT_ENOUGH_MEMORY : ERROR_READ_FAULT;  // a byte-range lock keeps its own code (ClLocked)
    if (p && !ReadFile(f, p, n, &got, NULL)) bad = GetLastError(), free(p), p = NULL;
    if (p && got != n) free(p), p = NULL;
    CloseHandle(f);
    if (p) *len = n;
    else if (err && n) *err = bad;
    return p;
}
// mutant: ["a denied file reads as damaged", "|| err == ERROR_ACCESS_DENIED; }", "; }"]
// another process holds the file for now (a scanner or a pending delete answers "denied"): it says nothing about what is in it
static bool ClLocked(DWORD err) { return err == ERROR_NOT_ENOUGH_MEMORY || err == ERROR_SHARING_VIOLATION || err == ERROR_LOCK_VIOLATION || err == ERROR_ACCESS_DENIED; }
// A denial can be for good (unlike a lock): after 30 s per file it stops reading as "busy" and the damaged path takes over (warn,
// older copy, repair; nothing deleted). A read that is not denied restarts the clock. Reads more than 30 s apart (the page-in backoff
// grows to 5 min) take a third denial; more than 10 min apart they start over.
static const DWORD CL_DENIED_MS = 30000, CL_DENIED_GONE_MS = 600000;
struct ClDeniedFile { DWORD hash; ULONGLONG since, last; DWORD n; bool slow; };
static ClDeniedFile g_clDenied[64];  // shortcut: with more denied files at once the oldest slot is reused and its clock restarts
static int g_clDeniedAt;
// mutant: ["a file denied for good is busy for ever", "return now - d->since < CL_DENIED_MS ||", "return true ||"]
// mutant: ["a slowly polled denied file is busy for ever", "> CL_DENIED_GONE_MS) *d", "> CL_DENIED_MS) *d"]
// mutant: ["a readable file keeps its old denial clock", "if (d) d->hash = 0;", ""]
static bool ClBusy(DWORD err, const wchar_t* file) {
    DWORD h = 2166136261u;
    for (const wchar_t* c = file; *c; c++) h = (h ^ *c) * 16777619u;
    ClDeniedFile* d = NULL;
    for (ClDeniedFile& e : g_clDenied)
        if (e.hash == h) d = &e;
    if (err != ERROR_ACCESS_DENIED) {
        if (d) d->hash = 0;
        return ClLocked(err);
    }
    const ULONGLONG now = GetTickCount64();
    if (!d) d = &g_clDenied[g_clDeniedAt++ % 64], *d = ClDeniedFile{h, now, now};
    if (now - d->last > CL_DENIED_GONE_MS) *d = ClDeniedFile{h, now, now};
    else if (now - d->last > CL_DENIED_MS) d->slow = true;  // two momentary denials far apart are not one lasting one
    d->last = now, d->n++;
    return now - d->since < CL_DENIED_MS || (d->slow && d->n < 3);
}
static const wchar_t* ClRel(const wchar_t* p);
// for a read with no "ask again" after it (a load): a file held for a moment is waited for (HeldWait)
// mutant: ["a held list at a load is not waited for", "if (!err || !HeldWait(&n)) break;", "break;"]
static u8* ClReadHeld(const wchar_t* path, DWORD* len) {
    int n = 0;
    DWORD err = 0;
    u8* p;
    while (!(p = ClReadAll(path, len, &err))) {
        SetLastError(err);
        if (!err || !HeldWait(&n)) break;
    }
    if (n) Log("clouded: %S held by another process: %s after %d tries (error %lu)", ClRel(path), p ? "read" : "not read", n, err);
    return p;
}
// temp, flush, rename over. docs/395 [Clouded] Offload flush: the flush and the write-through move to the worker (CoPostFlush);
// the bytes, the rename and the result are the sim thread's as before. sync: on disk when this returns, whatever the offload switch
static bool ClWriteAll(const wchar_t* path, const void* data, DWORD n, bool sync = false) {  // a failed write leaves no .tmp
    wchar_t tmp[MAX_PATH];
    if (_snwprintf_s(tmp, MAX_PATH, _TRUNCATE, L"%s.tmp", path) < 0) return false;
    int held = 0, heldMove = 0;
    HANDLE f;
    do f = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    while (f == INVALID_HANDLE_VALUE && HeldWait(&held));
    if (f == INVALID_HANDLE_VALUE) return false;
    DWORD put = 0;
    const bool co = !sync && CoFlushOn();
    if (co) CoBeforeRewrite(path);  // docs/395: a flush of this path still holding it
    const bool ok = WriteFile(f, data, n, &put, NULL) && put == n && (co || FlushFileBuffers(f));
    CloseHandle(f);
    const bool moved = ok && MoveHeld(tmp, path, MOVEFILE_REPLACE_EXISTING | (co ? 0 : MOVEFILE_WRITE_THROUGH), &heldMove);
    const DWORD err = moved ? 0 : GetLastError();
    if (held || heldMove) Log("clouded: %S held by another process: %s after %d tries (error %lu)", ClRel(path), moved ? "written" : "not written", held + heldMove, err);
    if (!moved) return DeleteFileW(tmp), SetLastError(err), false;
    if (co) CoPostFlush(path, data, n);
    return true;
}
// mutant: ["the pending manifest is flushed by the worker", "!ClWriteAll(pend, buf, (DWORD)len, true)", "!ClWriteAll(pend, buf, (DWORD)len)"]
// mutant: ["a failed manifest is not tried again", "if (g_clPend != 1 && ClManifestPrepare() != 1) {", "if (g_clPend != 1) {"]
// mutant: ["a manifest that failed twice leaves an old .pending", "return ClPendDrop(), g_clPend;", "return g_clPend;"]
// mutant: ["a .pending newer than the loaded save is taken", " || tn < tp) {", ") {"]
// mutant: ["a .pending as old as the loaded save is not taken", "|| tn < tp) {", "|| tn <= tp) {"]
// mutant: ["a .pending that cannot be renamed is not read", "return !ok;", "return false;"]
// mutant: ["a .pending taken at a load is not in the ledger", "ClLedger(true);  // the commit that did not run", "// the commit that did not run"]
// mutant: ["the late error leaves no manifest", "commit = nhd && ClStat(pend, &sz, &tp) && ClStat(nhd, &sz, &tn) && tn >= tp;", "commit = false;"]
// mutant: ["a late error with the old file writes a manifest", "ClStat(nhd, &sz, &tn) && tn >= tp;", "ClStat(nhd, &sz, &tn);"]
// mutant: ["a failed save leaves its .pending", "if (!commit) ClPendDrop();", ""]
// mutant: ["a failed save releases kept marks", "n = commit && g_clGuid ? ClManifestWrite() : 0;", "n = commit && g_clGuid ? ClManifestWrite() : 0; { wchar_t md[MAX_PATH]; if (!commit && ClDir(md)) ClStaleRelease(md, g_clPendRows, g_clPendN); }"]
// mutant: ["a list not renamed into place releases kept marks", "if (CoFlushOn()) CoBeforeRewrite(txt);  // docs/395: a flush of this path still holding it", "ClStaleRelease(dir, g_clPendRows, g_clPendN);"]
// mutant: ["pages of a .pending are pruned", "if (!ClNameTicks(d.cFileName, &t, true)) continue;", "if (!ClNameTicks(d.cFileName, &t)) continue;"]
// mutant: ["a trip is refused", "!g_clPendStrict || travel || !nhd[0]", "!g_clPendStrict || !nhd[0]"]
// mutant: ["a save is refused unasked", "g_clPend >= 0 || !g_clPendStrict ||", "g_clPend >= 0 ||"]
// mutant: ["any folder counts as a save folder", "!EndsWithI(d, L\".sims3\") || GetFileAttributesW(d)", "GetFileAttributesW(d)"]
// mutant: ["a save with no old save is refused", "!EndsWithI(d, L\".sims3\") || GetFileAttributesW(d) == INVALID_FILE_ATTRIBUTES", "!EndsWithI(d, L\".sims3\")"]
// mutant: ["the refusal stays armed", "g_clPendStrict = 0;  // this save only", "// this save only"]
// mutant: ["a save without its manifest reads as good", "if (commit) g_clPendRes = n < 0 ? -2 : 1;", "if (commit) g_clPendRes = 1;"]
// mutant: ["the live row changes before the save", "ClSaveRow(&row);  // the live row follows", "ClSaveRow(&g_clSet[i]), row = g_clSet[i];  // the live row follows"]
// mutant: ["the live row never follows the file", "if (!(g_clSet[i].defer & CL_SLDEF)) ClSaveRow(&g_clSet[i]);", ""]
// mutant: ["the loaded file is not noted for the open", "wcscpy_s(g_clOpenNhd, src), ", ""]
// mutant: ["the loaded file is used twice", "g_clOpenNhd[0] = 0;  // used", "// used"]
// mutant: ["a quit keeps the loaded file", "g_clNhdPkg = 0, g_clOpenNhd[0] = 0;", "g_clNhdPkg = 0;"]
// The manifest is written before the save as born.<ticks>.pending (ClManifestPrepare, the info step) and renamed to .txt after it
// (ClManifestWrite). g_clPend: -1 failed, 0 nothing to write, 1 written.
static int g_clPend, g_clPendN;          // g_clPendN: its lots
static ClLot g_clPendRows[CL_MAX];       // the rows it really names
static int g_clPendStrict, g_clPendRes;  // ClCarryImpl op 15 (this save is refused when the .pending fails) / op 16 (ClSavePost)
static bool ClStat(const wchar_t* path, ClU64* size, ClU64* time) {
    WIN32_FILE_ATTRIBUTE_DATA a;
    if (!GetFileAttributesExW(path, GetFileExInfoStandard, &a)) return false;
    *size = (ClU64)a.nFileSizeHigh << 32 | a.nFileSizeLow, *time = (ClU64)a.ftLastWriteTime.dwHighDateTime << 32 | a.ftLastWriteTime.dwLowDateTime;
    return true;
}
// docs/370 sec. 233: which file this is, by its bytes (size mixed in). EA copies the working .nhd to the save and back with
// CopyFileW, so a list written for a save finds exactly that save again. 0 = not readable
static ClU64 ClFileMark(const wchar_t* path, DWORD* err = NULL) {  // err: why 0 (Windows error code; an empty file = 38, end of file)
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, NULL);
    if (err) *err = f == INVALID_HANDLE_VALUE ? GetLastError() : 0;
    if (f == INVALID_HANDLE_VALUE) return 0;
    const DWORD cap = 1 << 20;
    u8* b = (u8*)malloc(cap + 8);
    LARGE_INTEGER size = {};
    bool ok = b && GetFileSizeEx(f, &size) && size.QuadPart > 0;
    ClU64 h = 14695981039346656037ull, left = ok ? (ClU64)size.QuadPart : 0;
    h = (h ^ left) * 1099511628211ull;
    while (ok && left) {
        const DWORD want = left < cap ? (DWORD)left : cap;
        DWORD got = 0;
        if (!ReadFile(f, b, want, &got, NULL) || got != want) { ok = false; break; }
        memset(b + got, 0, 8);
        for (DWORD i = 0; i < got; i += 8) {
            ClU64 v;
            memcpy(&v, b + i, 8);
            h = (h ^ v) * 1099511628211ull, h ^= h >> 32;
        }
        left -= got;
    }
    if (!ok && err) *err = ERROR_HANDLE_EOF;
    free(b);
    CloseHandle(f);
    return !ok ? 0 : h ? h : 1;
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
// `name` under lw\clouded\: true when it holds `line` (whole line); with add, appends it when missing and the file is under max.
// A file that cannot be read is never written (its lines would be lost): *err says why, the answer is false
static bool ClFileLine(const wchar_t* name, const char* line, bool add, DWORD max, DWORD* err) {
    wchar_t f[MAX_PATH];
    *err = 0;
    if (!ClRoot() || _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s%s", g_clRoot, name) < 0) return false;
    DWORD n = 0;
    u8* p = ClReadAll(f, &n, err);
    if (*err) {
        if (add) Log("clouded: ERROR %S not readable (error %lu): left as it is, line not added", name, *err);  // log-path: ok name is a bare file name (callers pass literals)
        return false;
    }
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
// lw\clouded\ledger.txt "<world key> <guid>": this game and world had manifests. True too when the ledger cannot be read (*err set):
// "never had born lots" must not be the answer then
static bool ClLedger(bool add, DWORD* err = NULL) {
    char wk[128], line[200];
    DWORD e = 0;
    ClKey(g_clWorld, wk, sizeof wk);
    _snprintf_s(line, sizeof line, _TRUNCATE, "%s %016I64x", wk, g_clGuid);
    const bool has = ClFileLine(L"ledger.txt", line, add, 0xFFFFFFFFu, &e);
    if (err) *err = e;
    return has || e;
}
// docs/370 §49 seen line: printable ASCII only (no line break), at most cap-1 chars; returns the length (0 = nothing to write)
static size_t ClSeenLine(const char* in, char* out, size_t cap) {
    size_t n = 0;
    for (; in && *in && n + 1 < cap; in++) out[n++] = *in >= 0x20 && *in < 0x7F ? *in : '_';
    out[n] = 0;
    return n;
}

// lot-source-keep-1227: <guid dir>\bad.txt, one lot id (16 hex) per line: its page-in failed, or it came in short or without scripts. Until a
// whole load clears the line, no page of the lot is pruned and it is not re-clouded. Ours only, never in the save.
// Only a mark this world load made, or of a lot it loaded from its page, is cleared: a lot saved with its loss reads whole against that save
// after a reload. A mark kept like that may stay for good (the lot never clouds, its pages stay); said once per load
static ClU64 g_clBadNew[CL_MAX], g_clBadSaid[CL_MAX];  // session only: clearable ids / kept ids already logged
static int g_clBadNewN, g_clBadSaidN;
static bool g_clBadSaidRead;  // "unreadable" logged this load
static volatile bool g_clBadLost;  // a mark could not be written: nothing is pruned or re-clouded until the game quits
// the marked ids; -1 = unreadable (the callers then treat every lot as marked)
static int ClBadUnreadable() {
    if (!g_clBadSaidRead) g_clBadSaidRead = true, Log("clouded: ERROR bad.txt unreadable: nothing is pruned or re-clouded");
    return -1;
}
static void ClBadProve(ClU64 id) {  // this load may clear its mark
    int i = 0;
    while (i < g_clBadNewN && g_clBadNew[i] != id) i++;
    if (i == g_clBadNewN && i < CL_MAX) g_clBadNew[g_clBadNewN++] = id;  // full: the mark stays
}
static bool ClBadProven(ClU64 id) {
    for (int i = 0; i < g_clBadNewN; i++)
        if (g_clBadNew[i] == id) return true;
    return false;
}
static int ClBadRead(const wchar_t* dir, ClU64* out) {  // out[CL_MAX]
    wchar_t f[MAX_PATH];
    if (_snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\bad.txt", dir) < 0) return -1;
    DWORD len = 0, err = 0;
    u8* p = ClReadAll(f, &len, &err);
    if (err) return ClBadUnreadable();
    int n = 0;
    for (DWORD i = 0; i < len; i += 17) {
        char line[17] = {0};
        char* end = NULL;
        if (len - i >= 17 && p[i + 16] == '\n') memcpy(line, p + i, 16);
        const ClU64 id = _strtoui64(line, &end, 16);
        if (!id || end != line + 16 || n >= CL_MAX) { n = -1; break; }
        out[n++] = id;
    }
    free(p);
    return n < 0 ? ClBadUnreadable() : n;
}
static bool ClBad(const wchar_t* dir, ClU64 id) {
    ClU64 a[CL_MAX];
    const int n = g_clBadLost ? -1 : ClBadRead(dir, a);
    for (int i = 0; i < n; i++)
        if (a[i] == id) return true;
    return n < 0;
}
static void ClBadWrite(const wchar_t* dir, ClU64 id, bool bad) {
    ClU64 a[CL_MAX];
    int n = ClBadRead(dir, a), k = 0;
    if (n < 0) return;  // left as it is: it already blocks everything
    while (k < n && a[k] != id) k++;
    if (bad == (k < n) || (!bad && !ClBadProven(id))) return;
    if (bad) ClBadProve(id);
    bool ok = !bad || n < CL_MAX;
    if (ok) {
        if (bad) a[n++] = id;
        else a[k] = a[--n];
        char buf[CL_MAX * 17 + 1];
        for (int i = 0; i < n; i++) _snprintf_s(buf + i * 17, 18, _TRUNCATE, "%016I64x\n", a[i]);
        wchar_t f[MAX_PATH];
        ok = _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\bad.txt", dir) >= 0 && ClWriteAll(f, buf, (DWORD)n * 17, true);
    }
    if (!ok && bad && g_clBadLost) return;  // a failed write is said once: it already blocks prune and re-cloud
    if (!ok && bad) g_clBadLost = true;
    Log("clouded: bad-lot %s lot=0x%016I64X%s", bad ? "mark" : "cleared", id, ok ? "" : " FAILED");
}

#include "clouded-pagecopy.inl"  // [Clouded] PageCopy
// re-cloud page files no kept manifest and no live row names are deleted (manifests are never pruned, docs/370 §53 S2; a page of the live set stays even when
// no save has listed it yet). A manifest that cannot be read keeps every page (fails safe: nothing a save may need is deleted).
// docs/395: `live` = the live set at the call (the worker gets a copy); apply false = dry run (nothing deleted, the sim thread's
// verify side); returns the pages deleted (or that would be), *hash = FNV of their names in directory order
// docs/1074 page history: the pages this session may repair a lot from, per lot: those the loaded save's history named and those
// written since it was loaded. A lower generation alone can be a later save's or an abandoned session's page (objects would
// double). Beside each manifest as born.<ticks>.<manifest crc>.hist (older builds do not look at it): the crc in the name ties a
// list to the manifest it was written with, so a stale or half-written one is never read and none is overwritten by another.
static const int CL_HIST_PER_LOT = 8, CL_HIST = CL_MAX * CL_HIST_PER_LOT;
struct ClHist { ClU64 id; DWORD gen, crc; };
static ClHist g_clHist[CL_HIST];
static int g_clHistN;
static void ClHistAdd(ClU64 id, DWORD gen, DWORD crc) {
    int of = 0, old = -1;
    for (int i = 0; i < g_clHistN; i++) {
        if (g_clHist[i].id != id) continue;
        if (g_clHist[i].gen == gen && g_clHist[i].crc == crc) return;
        if (!of++) old = i;
    }
    if (of >= CL_HIST_PER_LOT || g_clHistN == CL_HIST) {
        const int at = of >= CL_HIST_PER_LOT ? old : 0;
        memmove(g_clHist + at, g_clHist + at + 1, (--g_clHistN - at) * sizeof(ClHist));
    }
    g_clHist[g_clHistN++] = {id, gen, crc};
}
// crc 0 = the page's header cannot be read: the name alone matches, and the page is then never loadable
static bool ClHistHas(ClU64 id, DWORD gen, DWORD crc) {
    for (int i = 0; i < g_clHistN; i++)
        if (g_clHist[i].id == id && g_clHist[i].gen == gen && (!crc || g_clHist[i].crc == crc)) return true;
    return false;
}
static DWORD ClHistPageCrc(const wchar_t* dir, ClU64 id, DWORD gen) {
    wchar_t name[40], f[MAX_PATH];
    ClPageName(name, 40, id, gen), _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s.hdr", dir, name);
    DWORD n = 0;
    u8* h = ClReadAll(f, &n);
    const DWORD crc = h && n == sizeof(ClPageHdr) ? ((const ClPageHdr*)h)->pkgCrc : 0;
    free(h);
    return crc;
}
static void ClHistPath(wchar_t* out, const wchar_t* dir, ClU64 ticks, const void* man, DWORD len) {
    _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.%08lx.hist", dir, ticks, ClCrc32((const u8*)man, len));
}
static const DWORD CL_HIST_MAGIC = 0x31484C43;  // "CLH1": magic, count, entries, crc of all before it
static void ClHistWrite(const wchar_t* dir, ClU64 ticks, const void* man, DWORD len) {
    if (!g_clHistN) return;
    static u8 buf[12 + sizeof g_clHist];
    const DWORD n = 8 + g_clHistN * sizeof(ClHist);
    memcpy(buf, &CL_HIST_MAGIC, 4), memcpy(buf + 4, &g_clHistN, 4), memcpy(buf + 8, g_clHist, n - 8);
    const DWORD crc = ClCrc32(buf, n);
    memcpy(buf + n, &crc, 4);
    wchar_t f[MAX_PATH];
    ClHistPath(f, dir, ticks, man, len);
    if (!ClWriteAll(f, buf, n + 4, true)) Log("clouded: page history %S not written (error %lu): no older-page repair after loading this save", ClRel(f), GetLastError());
}
static int ClHistRead(const wchar_t* dir, ClU64 ticks, const void* man, DWORD len) {
    wchar_t f[MAX_PATH];
    ClHistPath(f, dir, ticks, man, len);
    DWORD n = 0, k = 0, magic = 0, crc = 0;
    u8* p = ClReadHeld(f, &n);
    if (p && n >= 12) memcpy(&magic, p, 4), memcpy(&k, p + 4, 4), memcpy(&crc, p + n - 4, 4);
    if (magic == CL_HIST_MAGIC && k <= CL_HIST && n == 12 + k * sizeof(ClHist) && crc == ClCrc32(p, n - 4)) {
        for (DWORD i = 0; i < k; i++) {
            ClHist e;
            memcpy(&e, p + 8 + i * sizeof e, sizeof e);
            ClHistAdd(e.id, e.gen, e.crc);
        }
    } else Log("clouded: no usable page history %S: older pages of this save are not used for repair", ClRel(f)), k = (DWORD)-1;
    free(p);
    return (int)k;
}
// a page "<page>.keep" sidecar: no list named it when a load found its list stale (clouded-stale.inl), so it is never pruned
static bool g_clKeepAll;  // that sidecar could not be written: nothing is pruned until the game quits
static bool g_clStaleAll;  // the list this session loaded may not be its save's (clouded-stale.inl)
static int g_clStaleOn = 1;  // [Clouded] StaleRestore: 0 stops the restores only, every keep mark is still written
static bool g_clOlderOn = true;  // [Clouded] OlderPage
static bool ClKeepMarked(const wchar_t* page) {
    wchar_t k[MAX_PATH];
    _snwprintf_s(k, MAX_PATH, _TRUNCATE, L"%s.keep", page);
    return GetFileAttributesW(k) != INVALID_FILE_ATTRIBUTES;
}
static int ClStaleOf(ClU64 id);
static int ClOlderRow(const ClLot& r);
static bool ClStaleHold(ClU64 id);
static void ClOlderCarry(const wchar_t* dir, const ClLot* rows, int n);
static void ClStaleRelease(const wchar_t* dir, const ClLot* rows, int n);
static void ClStaleCarry(const wchar_t* dir, const ClLot* rows, int n);
typedef void (*ClUnnamed)(const wchar_t* page, ClU64 id, DWORD gen);
// PageCopy: a copy whose page is gone and whose lot row no longer names it is nobody's source: freed, so the cap counts live ones
static void ClStaleTmp(const wchar_t* dir) {  // .tmp files a killed game or a full disk left: older than this process
    wchar_t pat[MAX_PATH], f[MAX_PATH];
    WIN32_FIND_DATAW d;
    FILETIME born, x, y, z;
    if (!GetProcessTimes(GetCurrentProcess(), &born, &x, &y, &z)) return;
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\*.tmp", dir);
    HANDLE h = FindFirstFileW(pat, &d);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        if (CompareFileTime(&d.ftLastWriteTime, &born) >= 0) continue;
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
        DeleteFileW(f);
    } while (FindNextFileW(h, &d));
    FindClose(h);
}
// mutant: ["an orphan sweep deletes a copy its lot row still names", "|| ClPageKept(id, gen, rows, n) || ClBad(dir, id)) continue;", "|| ClBad(dir, id)) continue;"]
// mutant: ["an orphan sweep deletes a bad lot's copy", "|| ClPageKept(id, gen, rows, n) || ClBad(dir, id)) continue;\n        int b = 0;\n        while (b < badN && bad[b] != id) b++;\n        if (b < badN) continue;", "|| ClPageKept(id, gen, rows, n)) continue;"]
// mutant: ["an orphan sweep leaves the copy's header", "orphan pruned %S\", ClRel(f));\n        wcscat_s(f, L\".hdr\"), DeleteFileW(f);", "orphan pruned %S\", ClRel(f));"]
static void ClCopyOrphans(const wchar_t* dir, const ClLot* rows, int n, const ClU64* bad, int badN) {
    wchar_t pat[MAX_PATH], f[MAX_PATH], page[MAX_PATH];
    WIN32_FIND_DATAW d;
    ClStaleTmp(dir);
    if (g_clKeepAll || g_clStaleAll) return;  // a copy may then be a lot's last good source
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\copy.*.pkg", dir);
    HANDLE h = FindFirstFileW(pat, &d);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        ClU64 id = 0;
        DWORD gen = 0;
        wcscpy_s(page, d.cFileName), memcpy(page, L"page", 4 * sizeof(wchar_t));
        if (!ClPageNameParse(page, &id, &gen) || ClPageKept(id, gen, rows, n) || ClBad(dir, id)) continue;
        int b = 0;
        while (b < badN && bad[b] != id) b++;
        if (b < badN) continue;
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, page);
        if (GetFileAttributesW(f) != INVALID_FILE_ATTRIBUTES || ClKeepMarked(f)) continue;
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
        if (DeleteFileW(f)) Log("clouded: recloud page-copy orphan pruned %S", ClRel(f));
        wcscat_s(f, L".hdr"), DeleteFileW(f);
    } while (FindNextFileW(h, &d));
    FindClose(h);
}
// the live rows and every born.* manifest's (.pending too: its save may be the one a load finds); -1 = one cannot be read,
// unless `unread` is given: that one is left out, and counted there when its read failed. The caller frees *out in both cases.
// mutant: ["the cap grows before the realloc worked", "else rows = *out = q, cap *= 2;", "else rows = *out = q; cap *= 2;"]
static void* (*g_clRealloc)(void*, size_t) = realloc;  // selftest: a failing one
static int ClNamedRows(const wchar_t* dir, const ClLot* live, int liveN, ClLot** out, int* unread = NULL, int* unparsed = NULL) {
    int cap = CL_MAX * (CL_KEEP + 1), n = 0;  // grows: paged manifests are never pruned (R5), so there can be more than CL_KEEP
    ClLot* rows = *out = (ClLot*)malloc(cap * sizeof(ClLot));
    if (!rows) return -1;
    for (int i = 0; i < liveN && i < CL_MAX; i++) rows[n++] = live[i];
    wchar_t pat[MAX_PATH], f[MAX_PATH];
    WIN32_FIND_DATAW d;
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.*", dir);  // .pending too: its save may be the one a load finds
    HANDLE h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            ClU64 t = 0, gid, tk, sz, tm;
            if (!ClNameTicks(d.cFileName, &t, true)) continue;
            _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
            DWORD len = 0;
            u8* p = ClReadAll(f, &len);
            wchar_t src[MAX_PATH];  // docs/395: local (the worker and the sim thread's dry run may both be here)
            if (n + CL_MAX > cap) {
                ClLot* q = (ClLot*)g_clRealloc(rows, cap * 2 * sizeof(ClLot));
                if (!q) free(p), p = NULL;
                else rows = *out = q, cap *= 2;
            }
            const int k = p ? ClParse((const char*)p, len, &gid, &tk, &sz, &tm, src, rows + n, CL_MAX) : -1;
            if (!p && unread) ++*unread;
            if (p && k < 0 && unparsed) ++*unparsed;
            free(p);
            if (k < 0 && !unread) {
                FindClose(h);
                return -1;
            }
            if (k > 0) n += k;
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    return n;
}
static int ClPruneRun(const wchar_t* dir, const ClLot* live, int liveN, bool apply, DWORD* hash, ClUnnamed seen = NULL) {  // seen: every page no list names
    *hash = 2166136261u;
    ClU64 bad[CL_MAX];
    const int badN = g_clBadLost ? -1 : ClBadRead(dir, bad);
    // a scan (`seen`) that cannot read everything marks nothing: keep all, or the next prune takes the page it should have marked
    auto bail = [&] {
        if (seen) g_clKeepAll = true, Log("clouded: ERROR page scan failed: no page is pruned until the game quits");
        return 0;
    };
    if (badN < 0) return bail();
    ClLot* rows = NULL;
    const int n = ClNamedRows(dir, live, liveN, &rows);
    if (n < 0) return free(rows), bail();
    int del = 0, kept = 0;
    wchar_t pat[MAX_PATH], f[MAX_PATH];
    WIN32_FIND_DATAW d;
    HANDLE h;
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\page.*.pkg", dir);
    h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) do {
        ClU64 id = 0;
        DWORD gen = 0;
        if (!ClPageNameParse(d.cFileName, &id, &gen) || ClPageKept(id, gen, rows, n)) continue;
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
        if (seen) seen(f, id, gen);  // before the bad check: a bad lot's page gets its mark and notice too
        int b = 0;
        while (b < badN && bad[b] != id) b++;
        // mutant: ["a kept marked page is not said", "apply && ++kept <= 8", "false && ++kept"]
        if (b < badN) {  // said so that a test can tell a kept page from a prune that never ran
            if (apply && ++kept <= 8) Log("clouded: recloud prune kept marked lot=0x%016I64X page %S", id, ClRel(d.cFileName));
            continue;
        }
        if (g_clKeepAll || ClKeepMarked(f)) continue;
        del++, *hash = CoNameHash(*hash, d.cFileName);
        if (!apply) continue;
        if (ClBad(dir, id)) continue;  // on the worker: the mark may be newer than `bad`
        if (!DeleteFileW(f)) continue;
        Log("clouded: recloud page pruned %S", ClRel(f));
        wchar_t copy[MAX_PATH];  // the copy goes only with its page
        ClCopyName(f, copy);
        wcscat_s(f, L".hdr"), DeleteFileW(f);
        wcscpy_s(f + wcslen(f) - 4, 5, L".ids"), DeleteFileW(f);
        wcscpy_s(f + wcslen(f) - 4, MAX_PATH - wcslen(f) + 4, L".older"), DeleteFileW(f);
        wcscpy_s(f + wcslen(f) - 6, MAX_PATH - wcslen(f) + 6, L".retry"), DeleteFileW(f);
        DeleteFileW(copy), wcscat_s(copy, L".hdr"), DeleteFileW(copy);
    } while (FindNextFileW(h, &d));
    if (h != INVALID_HANDLE_VALUE) FindClose(h);
    // a copy whose page is gone is still that page: the scan hears of it too
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\copy.*.pkg", dir);
    h = seen ? FindFirstFileW(pat, &d) : INVALID_HANDLE_VALUE;
    if (h != INVALID_HANDLE_VALUE) {
        do {
            ClU64 id = 0;
            DWORD gen = 0;
            wcscpy_s(f, d.cFileName), memcpy(f, L"page", 4 * sizeof(wchar_t));
            if (!ClPageNameParse(f, &id, &gen) || ClPageKept(id, gen, rows, n)) continue;
            wchar_t page[MAX_PATH];
            _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, f);
            if (GetFileAttributesW(page) == INVALID_FILE_ATTRIBUTES) seen(page, id, gen);
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    if (apply) ClCopyOrphans(dir, rows, n, bad, badN);
    free(rows);
    return del;
}
static void ClPrunePages(const wchar_t* dir) {
    DWORD h = 0;
    if (!CoPrunePost(dir, g_clSet, g_clSetN)) ClPruneRun(dir, g_clSet, g_clSetN, true, &h);  // docs/395: on the worker with [Clouded] Offload
}

// re-cloud's question before it touches anything (Carry op 22)
static int ClBadAsk(ClU64 id) {
    wchar_t dir[MAX_PATH];
    if (!ClDir(dir) || !ClBad(dir, id)) return 0;
    int i = 0;
    while (i < g_clBadSaidN && g_clBadSaid[i] != id) i++;
    if (!ClBadProven(id) && i == g_clBadSaidN && i < CL_MAX)
        g_clBadSaid[g_clBadSaidN++] = id, Log("clouded: bad-lot kept from an earlier load lot=0x%016I64X: not re-clouded, its pages stay", id);
    return 1;
}
static void ClBadSet(ClU64 id, bool bad) {
    wchar_t dir[MAX_PATH];
    if (ClDir(dir)) ClBadWrite(dir, id, bad);
    else if (bad && !g_clBadLost) g_clBadLost = true, Log("clouded: ERROR no world folder to mark lot=0x%016I64X: nothing is pruned or re-clouded until the game quits", id);
}

// ---- lots ----

static DWORD ClWorld() { return Readable((const void*)(uintptr_t)CL_WM_PP, 4) ? CL_RD(CL_WM_PP) : 0; }
// every plain lot under the node vector [b, e) (lots sit under layer nodes; Atlas worldlots.h)
// slots / holders (optional, docs/51 I-718-1): the vector slot each lot was read from and the address of its vector's [b, e) pair
static int ClCollect(DWORD b, DWORD e, DWORD* out, int cap, int depth, DWORD* slots = NULL, DWORD* holders = NULL, DWORD holder = 0) {
    if (!b || e < b || ((e - b) & 3) || (e - b) > 0x40000 || depth > 16 || !Readable((const void*)(uintptr_t)b, e - b)) return 0;
    int n = 0;
    for (DWORD p = b; p < e; p += 4) {
        const DWORD node = CL_RD(p);
        if (!node || !Readable((const void*)(uintptr_t)node, 4)) continue;
        const DWORD vt = CL_RD(node);
        if (ClIsLotVt(vt) && Readable((const void*)(uintptr_t)node, 0x410)) {  // docs/384 §13: a lot under its sliced vtable copy is still a lot
            if (n < cap) { out[n] = node; if (slots) slots[n] = p, holders[n] = holder; }
            n++;
        } else if (vt == CL_LAYER_VT && Readable((const void*)(uintptr_t)node, 0xB8)) {
            const int at = n < cap ? n : cap;
            n += ClCollect(CL_RD(node + 0xA0), CL_RD(node + 0xA4), out + at, n < cap ? cap - n : 0, depth + 1, slots ? slots + at : NULL, holders ? holders + at : NULL, node + 0xA0);
        }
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
static DWORD ClFindLotWalk(ClU64 id) {  // every lot node, a VirtualQuery each (the memo below answers most calls)
    const DWORD wm = ClWorld();
    return wm && Readable((const void*)(uintptr_t)wm, 0xB4) ? ClFindIn(CL_RD(wm + 0x9C), CL_RD(wm + 0xA0), id) : 0;
}
// docs/389 N1 (c): lot id -> node memo for ClFindLot. One walk fills it for every lot under the world's top node vector and
// records the walk itself in walk order (each vector's holder and [b, e), each slot's node, vtable, lot-vtable verdict and lot
// id). A hit replays the records up to the memo's node: every vector on the way still at the same [b, e) and readable, every
// slot still the same node, vtable and id, every layer still a layer at its slot, so the walk would reach the same first node
// with that id [verified: random test, 0 mismatches with duplicate ids added anywhere and nested layers erased, docs/51 I-722-1/2].
// Any difference, a miss or an id the memo lacks walks again. Cost of a hit: plain reads of the records before the node (SEH
// page probes, no VirtualQuery) plus one VirtualQuery on the node; only memory the fill saw Readable() is probed, the rest is
// asked with VirtualQuery again. Not replayed: a page whose protection changes while its contents and the tree stay the same
// (docs/51 I-722-3). "Did the lot leave the tree": ClOutWriteImpl and ClSlCancel walk every time; the per-slice check of a sliced page-in uses
// the memo (walks on a mismatch). Id 0 and clouding off ([Clouded] Born not live) walk as before. Dropped at quit and whenever the
// world manager moves. Sim thread only.
static const DWORD CL_LM_CAP = 8192;  // power of two, 2 x ClFindIn's 4096 lots
static const DWORD CL_LR_CAP = 32768;  // walk records; a bigger tree is not memoized (walks every time)
struct ClLm { ClU64 id; DWORD node, rec; };
enum { CL_LR_VEC, CL_LR_VECBAD, CL_LR_NUL, CL_LR_UNR, CL_LR_OTH, CL_LR_OTHSPAN, CL_LR_LOT, CL_LR_LAY, CL_LR_LOTVT = 0x100 };
struct ClLr { DWORD kind, a, b, c, d; };  // vector: a holder, b / c its [b, e); slot: a node, b vtable, c / d lot id
static ClLm* g_clLm;  // malloc'd at first use, freed at quit
static ClLr* g_clLr;
static DWORD g_clLmWm, g_clLrN, g_clLmLots;
static DWORD g_clLmHits, g_clLmWalks;
static DWORD ClLmSlot(ClU64 id) { return (DWORD)((id * 0x9E3779B97F4A7C15ull) >> 40) & (CL_LM_CAP - 1); }
static void ClLmDrop() { free(g_clLm), free(g_clLr), g_clLm = NULL, g_clLr = NULL, g_clLmWm = g_clLrN = 0; }
static const ClLm* ClLmGet(ClU64 id) {
    for (DWORD s = ClLmSlot(id), k = 0; k < CL_LM_CAP; s = (s + 1) & (CL_LM_CAP - 1), k++) {
        if (!g_clLm[s].id) return NULL;
        if (g_clLm[s].id == id) return &g_clLm[s];
    }
    return NULL;
}
static bool ClVecShape(DWORD b, DWORD e, int depth) { return b && e >= b && !((e - b) & 3) && (e - b) <= 0x40000 && depth <= 16; }  // ClCollect's guard less Readable
static bool ClProbe(DWORD a, DWORD n) {  // a byte of every page of [a, a + n) reads; only for memory Readable() passed at the fill
    __try {
        for (DWORD p = a; p - a < n; p = (p | 0xFFF) + 1) (void)*(volatile const u8*)(uintptr_t)p;
        (void)*(volatile const u8*)(uintptr_t)(n ? a + n - 1 : a);
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
    return true;
}
static bool ClLrAdd(DWORD kind, DWORD a, DWORD b, DWORD c, DWORD d) {
    if (g_clLrN >= CL_LR_CAP) return false;
    ClLr& r = g_clLr[g_clLrN++];
    return r.kind = kind, r.a = a, r.b = b, r.c = c, r.d = d, true;
}
// ClCollect with records (same guards, same order, the same 4096-lot cap as ClFindIn); false: out of records
static bool ClLmRec(DWORD holder, DWORD b, DWORD e, int depth) {
    const bool ok = ClVecShape(b, e, depth) && Readable((const void*)(uintptr_t)b, e - b);
    if (!ClLrAdd(ok ? CL_LR_VEC : CL_LR_VECBAD, holder, b, e, 0)) return false;
    if (!ok) return true;
    for (DWORD p = b; p < e; p += 4) {
        const DWORD node = CL_RD(p);
        if (!node) { if (!ClLrAdd(CL_LR_NUL, 0, 0, 0, 0)) return false; continue; }
        if (!Readable((const void*)(uintptr_t)node, 4)) { if (!ClLrAdd(CL_LR_UNR, node, 0, 0, 0)) return false; continue; }
        const DWORD vt = CL_RD(node), lv = ClIsLotVt(vt) ? CL_LR_LOTVT : 0;
        if (lv && Readable((const void*)(uintptr_t)node, 0x410)) {
            const ClU64 id = CL_RD(node + 0x48) | (ClU64)CL_RD(node + 0x4C) << 32;
            if (!ClLrAdd(CL_LR_LOT | lv, node, vt, (DWORD)id, (DWORD)(id >> 32))) return false;
            if (id && g_clLmLots < 4096)  // id 0 marks a free slot (ClFindLot walks for it)
                for (DWORD s = ClLmSlot(id);; s = (s + 1) & (CL_LM_CAP - 1)) {
                    if (!g_clLm[s].id) { g_clLm[s].id = id, g_clLm[s].node = node, g_clLm[s].rec = g_clLrN - 1; break; }
                    if (g_clLm[s].id == id) break;  // the first node in walk order wins, as ClFindIn
                }
            g_clLmLots++;
        } else if (vt == CL_LAYER_VT && Readable((const void*)(uintptr_t)node, 0xB8)) {
            if (!ClLrAdd(CL_LR_LAY | lv, node, vt, 0, 0) || !ClLmRec(node + 0xA0, CL_RD(node + 0xA0), CL_RD(node + 0xA4), depth + 1)) return false;
        } else if (!ClLrAdd((lv || vt == CL_LAYER_VT ? CL_LR_OTHSPAN : CL_LR_OTH) | lv, node, vt, 0, 0)) return false;
    }
    return true;
}
static bool ClLmFill(DWORD wm, DWORD b, DWORD e) {
    if (!g_clLm && !(g_clLm = (ClLm*)malloc(CL_LM_CAP * sizeof(ClLm)))) return false;
    if (!g_clLr && !(g_clLr = (ClLr*)malloc(CL_LR_CAP * sizeof(ClLr)))) return false;
    memset(g_clLm, 0, CL_LM_CAP * sizeof(ClLm));
    g_clLrN = g_clLmLots = 0, g_clLmWm = 0, g_clLmWalks++;
    if (!ClLmRec(wm + 0x9C, b, e, 0)) return false;  // a tree past CL_LR_CAP records: no memo, ClFindIn answers
    g_clLmWm = wm;
    return true;
}
// replays the records from *k against the tree now: 1 record r reached and read the same, 0 this vector read the same, -1 changed
static int ClLmPlay(DWORD holder, int depth, DWORD* k, DWORD r) {
    if (*k >= g_clLrN) return -1;
    const ClLr& v = g_clLr[(*k)++];
    const DWORD b = CL_RD(holder), e = CL_RD(holder + 4);
    if (v.a != holder || v.b != b || v.c != e) return -1;
    if (v.kind == CL_LR_VECBAD) return ClVecShape(b, e, depth) && Readable((const void*)(uintptr_t)b, e - b) ? -1 : 0;
    if (v.kind != CL_LR_VEC || !ClProbe(b, e - b)) return -1;
    for (DWORD p = b; p < e; p += 4) {
        if (*k > r || *k >= g_clLrN) return -1;
        const DWORD i = (*k)++;
        const ClLr& s = g_clLr[i];
        const DWORD node = CL_RD(p), kind = s.kind & 0xFF;
        if (node != s.a) return -1;
        if (kind == CL_LR_NUL) {
            if (node) return -1;
        } else if (kind == CL_LR_UNR) {
            if (!node || Readable((const void*)(uintptr_t)node, 4)) return -1;
        } else {
            if (!node || !ClProbe(node, 4) || CL_RD(node) != s.b || ClIsLotVt(s.b) != !!(s.kind & CL_LR_LOTVT)) return -1;
            const DWORD span = (s.kind & CL_LR_LOTVT) ? 0x410 : 0xB8;
            if (kind == CL_LR_OTHSPAN && Readable((const void*)(uintptr_t)node, span)) return -1;
            if ((kind == CL_LR_LOT || kind == CL_LR_LAY) && !ClProbe(node, span)) return -1;
            if (kind == CL_LR_LOT && (CL_RD(node + 0x48) != s.c || CL_RD(node + 0x4C) != s.d)) return -1;
        }
        if (i == r) return 1;  // a memo entry always names a lot record
        if (kind == CL_LR_LAY) {
            const int t = ClLmPlay(node + 0xA0, depth + 1, k, r);
            if (t) return t;
        }
    }
    return 0;
}
static bool ClLmOk(const ClLm* m, ClU64 id) {  // the walk would answer m->node for id now
    if (!m || m->id != id || !g_clLmWm || !Readable((const void*)(uintptr_t)m->node, 0x410)) return false;
    DWORD k = 0;
    __try {
        return ClLmPlay(g_clLmWm + 0x9C, 0, &k, m->rec) == 1;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}
static DWORD ClFindLotIn(DWORD wm, ClU64 id) {  // ClFindLot for a given world manager (selftest drives a fake world)
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4)) return 0;
    const DWORD b = CL_RD(wm + 0x9C), e = CL_RD(wm + 0xA0);
    if (!g_clLive || !id) return ClFindIn(b, e, id);
    if (g_clLm && wm == g_clLmWm) {
        const ClLm* m = ClLmGet(id);
        if (ClLmOk(m, id)) return g_clLmHits++, m->node;
    }
    if (!ClLmFill(wm, b, e)) return ClFindIn(b, e, id);
    const ClLm* m = ClLmGet(id);
    return m ? m->node : 0;  // just filled: the walk's answer
}
static DWORD ClFindLot(ClU64 id) { return ClFindLotIn(ClWorld(), id); }
static DWORD g_clMemoLot;  // LotCount -> LotObject memo (ClIcLotCount)
static ClU64 g_clMemoId;
static int ClLotObjects(DWORD lot) {  // lot object vector +0x14 / +0x18; -1 unreadable
    const DWORD b = CL_RD(lot + 0x14), e = CL_RD(lot + 0x18);
    if (!b) return 0;
    if (e < b || (e - b) > 0x400000 || !Readable((const void*)(uintptr_t)b, e - b)) return -1;
    return (int)((e - b) / 4);
}
// Readable() with the last region kept in *m: objects of one lot share a few heap regions, so a lot costs a VirtualQuery per
// region instead of one per object. Same answer as Readable (a span past the region asks Readable itself).
static bool ClReadableIn(MEMORY_BASIC_INFORMATION* m, DWORD p, DWORD n) {
    uintptr_t b = (uintptr_t)m->BaseAddress, e = b + m->RegionSize;
    if (!m->RegionSize || p < b || p >= e) {
        if (!VirtualQuery((const void*)(uintptr_t)p, m, sizeof *m)) return m->RegionSize = 0, false;
        b = (uintptr_t)m->BaseAddress, e = b + m->RegionSize;
    }
    if (m->State != MEM_COMMIT || (m->Protect & (PAGE_NOACCESS | PAGE_GUARD))) return false;
    return (uintptr_t)p + n <= e || Readable((const void*)(uintptr_t)p, n);
}
// docs/389 N1 (b): every object id of a lot's vector in one call: what LotCount + LotObject(i) for each i answer, without
// a lot find and two VirtualQuery per object. Returns LotCount's value (-1 no lot / unreadable vector, else the count, which
// may exceed cap: ids past cap are not written); an unreadable object gives id 0, as LotObject. Sim thread only.
static int ClLotObjectsInto(DWORD lot, ClU64* out, int cap) {
    if (!lot) return -1;
    const int n = ClLotObjects(lot);
    const DWORD v = n > 0 ? CL_RD(lot + 0x14) : 0;
    MEMORY_BASIC_INFORMATION m = {};
    for (int i = 0; i < n && i < cap; i++) {
        const DWORD obj = CL_RD(v + (DWORD)i * 4);
        out[i] = obj && ClReadableIn(&m, obj, 0x10) ? CL_RD(obj + 8) | (ClU64)CL_RD(obj + 0xC) << 32 : 0;
    }
    return n;
}
// docs/389 N1 R2 light cost lines: IndexOf, LotObjects and the lot memo add up calls, compares and microseconds; one summary
// line per 60 s while they run and one at quit, at most 200 a session:
// "clouded: cost index lot=0x0 n=<rows> cmp=<compares> icalls=<IndexOf calls> us=<us> lotobjects=<calls>/<objects> lotmemo=<hits>/<walks>"
static DWORD g_clCxCalls, g_clCxCmp, g_clCxLoCalls, g_clCxLoObjs, g_clCxLines;
static LONGLONG g_clCxTicks;
static ULONGLONG g_clCxAt;
static void ClCostLog(bool final) {
    const ULONGLONG now = GetTickCount64();
    if (!g_clCxAt) g_clCxAt = now;
    if (!final && now - g_clCxAt < 60000) return;
    g_clCxAt = now;
    if (!(g_clCxCalls | g_clCxLoCalls | g_clLmHits | g_clLmWalks)) return;
    if (g_clCxLines < 200)
        g_clCxLines++, Log("clouded: cost index lot=0x0 n=%d cmp=%lu icalls=%lu us=%lu lotobjects=%lu/%lu lotmemo=%lu/%lu%s", g_clSetN, g_clCxCmp, g_clCxCalls,
                           ClUs(g_clCxTicks), g_clCxLoCalls, g_clCxLoObjs, g_clLmHits, g_clLmWalks, final ? " (quit)" : "");
    g_clCxCalls = g_clCxCmp = g_clCxLoCalls = g_clCxLoObjs = g_clLmHits = g_clLmWalks = 0, g_clCxTicks = 0;
}
// EA's vtable, or the private copy of it that ClLayerPre puts there for a sliced or timed load
static bool ClIsScriptCtx(DWORD c) { return CL_RD(c) == CL_CTX_VT || CL_RD(c) == (DWORD)(uintptr_t)g_clCtxVt; }
static DWORD ClScriptCtx(const u8* set) {
    const DWORD n = *(const DWORD*)(set + 4), arr = *(const DWORD*)(set + 8);
    if (!arr || n > 64 || !Readable((const void*)(uintptr_t)arr, n * 4)) return 0;
    for (DWORD i = 0; i < n; i++) {
        const DWORD c = CL_RD(arr + i * 4);
        if (c && Readable((const void*)(uintptr_t)c, 0x44) && ClIsScriptCtx(c)) return c;
    }
    return 0;
}
// lot +0x3A8 is the lot's inline stream context, +0 its package (V-660-2). Page sources: the DBPF classes 0xFB2600 / 0x01048DA0
// (path +0x24/+0x28) and PackedStream 0x00FFD790 (path +0x1C/+0x20; a new game reads the .world through it, V-660-8). ClOpen
// reopens the path as 0xFB2600: the .world file is a DBPF on disk.
static DWORD ClPathAt(DWORD vt) { return vt == CL_PSTREAM_VT ? 0x1C : 0x24; }  // counted UTF-16 path begin (end at +4)
static bool ClPkgPath(DWORD pkg, wchar_t* out);
// ---- save-load source (docs/370 §10.3) ----
// A save load gives every lot World/MemoryDB (vt 0x00FFD5F8, "ResourceSystem/MemoryDB/RecordMap" at vt +0x50, no path: slot +0x28
// answers "(in-memory database)"): 0xAB14B0 opens the save's .nhd as DBPF 0xFB2600 (ctor 0x4A8F70 with the path, slot +0x04, slot
// +0x18 (1, 3, 0)), 0xAACF60 copies every record into the MemoryDB (0x7D8F00 at 0xAABD90), LoadWorld loads the lots from it, then
// EA deletes every record (0xAABE5D..0xAABE9E) and closes the .nhd (0xAB1642) [verified, Steam]. So the page-in source is that
// .nhd file: recorded at its open through the DBPF vtable slot +0x18 (no new code address: the vtable has its EA 1.69 row), taken
// only while the load holds it open (the exact file EA read), and latched for this world (the stage at a save needs its key only).
static const DWORD CL_MEMDB_VT = TS3A(0x00FFD5F8);
static wchar_t g_clNhd[MAX_PATH], g_clNhdWorld[MAX_PATH];  // last .nhd opened read-only with no world up; this world's save source
static DWORD g_clNhdPkg;                                   // its package while open (the load's own DBPF)
static LONG g_clNhdSeen;
// pure (selftest): a read-only open (EA's save load passes 1, a write 2) while no world is loaded
static bool ClNhdTake(DWORD mode, bool worldLoaded) { return mode == 1 && !worldLoaded; }
static bool ClNhdSource(wchar_t* out, bool load) {
    wchar_t now[MAX_PATH];
    if (load && g_clNhd[0] && ClPkgPath(g_clNhdPkg, now) && !_wcsicmp(now, g_clNhd)) wcscpy_s(g_clNhdWorld, g_clNhd);
    if (!g_clNhdWorld[0]) return false;
    return wcscpy_s(out, MAX_PATH, g_clNhdWorld) == 0;
}
static bool ClPkgPath(DWORD pkg, wchar_t* out) {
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
// load: called inside the lot load (ClWhy), where a MemoryDB lot may take the .nhd its load holds open
static bool ClSource(DWORD lot, wchar_t* out, bool load = false) {
    const DWORD pkg = CL_RD(lot + 0x3A8);
    if (pkg && Readable((const void*)(uintptr_t)pkg, 4) && CL_RD(pkg) == CL_MEMDB_VT) return ClNhdSource(out, load);
    return ClPkgPath(pkg, out);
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
static volatile LONG g_clKeepFlagged, g_clKeepTwins, g_clKeepLoaded, g_clKeepDead;  // Dead: §219 off-list records loaded with their own id
static const DWORD CL_CREATE_FN = TS3A(0x00939B60), CL_CREATE_SITE = TS3A(0x00C71067), CL_SCRIPT_COMP = TS3A(0x00741D50);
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
// docs/389 N1 (d): open-addressed (lot, obj) -> first row index for the row searches the create gate runs per object (ClClouds
// over the KeepObjects list, RkFind over the RecordSkip rows): N_world probes per load instead of rows x objects compares.
// Rebuilt when the table's generation or row count moves; a failed allocation searches linearly. Same answer as the linear
// search (the first matching row). Sim thread only.
struct ClPairIx { int* slot; DWORD mask, gen; int n; };
static DWORD ClPairSlot(ClU64 lot, ClU64 obj) {
    const ClU64 h = (obj ^ (lot * 0x9E3779B97F4A7C15ull)) * 0xBF58476D1CE4E5B9ull;
    return (DWORD)(h >> 32) ^ (DWORD)h;
}
static void ClPairFree(ClPairIx& x) { free(x.slot), x.slot = NULL, x.n = -1; }
template <class T> static int ClPairFind(ClPairIx& x, const T* a, int n, DWORD gen, ClU64 lot, ClU64 obj) {
    if (!x.slot || x.gen != gen || x.n != n) {
        DWORD cap = 16;
        while (cap < (DWORD)n * 2) cap <<= 1;
        ClPairFree(x);
        if (!(x.slot = (int*)malloc(cap * sizeof(int)))) {
            for (int i = 0; i < n; i++)
                if (a[i].obj == obj && a[i].lot == lot) return i;
            return -1;
        }
        memset(x.slot, 0xFF, cap * sizeof(int)), x.mask = cap - 1;
        for (int i = 0; i < n; i++)
            for (DWORD s = ClPairSlot(a[i].lot, a[i].obj) & x.mask;; s = (s + 1) & x.mask) {
                if (x.slot[s] < 0) { x.slot[s] = i; break; }
                if (a[x.slot[s]].lot == a[i].lot && a[x.slot[s]].obj == a[i].obj) break;  // the first row wins, as the linear search
            }
        x.gen = gen, x.n = n;
    }
    for (DWORD s = ClPairSlot(lot, obj) & x.mask;; s = (s + 1) & x.mask) {  // load <= 1/2: an empty slot ends every probe
        const int i = x.slot[s];
        if (i < 0) return -1;
        if (a[i].obj == obj && a[i].lot == lot) return i;
    }
}
static ClPairIx g_clCloudIx;
static DWORD g_clCloudGen;  // bumped whenever g_clCloud is parsed anew
// docs/370 §217.6 K3 ([Clouded] RecloudKeep=1, default 0): a live re-cloud with a keep set. ts3fixes names the dropped ids of the lot
// (RcKeep op 2) and its kept count (op 4) before OutWrite; the page row then carries CL_KEEPS and its page-in runs the §56 twin
// gate on these ids instead of the list file's: a record not on them is a kept object that stayed live (twin, destroyed in EA's
// tail). Session only: never in the list file, cleared when the row leaves the set and at world quit.
static const int CL_RCK_MAX = 4096, CL_RCK_LOTS = 64;
static ClCloud g_clRck[CL_RCK_MAX];
static int g_clRckN;
static struct { ClU64 lot; int kept; } g_clRckKept[CL_RCK_LOTS];
static int g_clRckKeptN;
// docs/394 §15 (RcKeep op 5, 6): kept ids whose records must never reach the page file (a houseboat hull or gangway: a twin of one,
// destroyed in the page-in tail, runs EA's Dispose, which deletes the deck lot / unpairs the boat). Written ids never include one:
// the writer's record call answers 0 for them and EA seeks back over the record (0xC6F9C4, not counted).
static ClCloud g_clOmit[CL_RCK_MAX];
static int g_clOmitN;
static bool g_clOmitOn;       // the record call in EA's lot writer is hooked
static ClU64 g_clOmitLot;     // set only while OutWrite runs EA's writer for this lot
static int g_clOmitted;       // records left out by this write
static int ClOmitCount(ClU64 lot) {
    int n = 0;
    for (int i = 0; i < g_clOmitN; i++) n += g_clOmit[i].lot == lot;
    return n;
}
static bool ClOmits(ClU64 lot, ClU64 obj) {
    if (!lot) return false;
    for (int i = 0; i < g_clOmitN; i++)
        if (g_clOmit[i].lot == lot && g_clOmit[i].obj == obj) return true;
    return false;
}
// the page may be kept: no omit ids, or the hook live and exactly the listed objects in the lot vector were left out
static bool ClOmitOk(int listed, bool on, int inVector, int omitted) { return listed == 0 || (on && omitted == inVector); }
static bool g_clRckOn;  // [Clouded] RecloudKeep=1 and the keep gate site patched (g_clKeepOn)
static int ClRckCount(ClU64 lot) {
    int n = 0;
    for (int i = 0; i < g_clRckN; i++) n += g_clRck[i].lot == lot;
    return n;
}
static bool ClRckHas(ClU64 lot) {
    for (int i = 0; i < g_clRckN; i++)
        if (g_clRck[i].lot == lot) return true;
    return false;
}
static int ClRckKept(ClU64 lot) {
    for (int i = 0; i < g_clRckKeptN; i++)
        if (g_clRckKept[i].lot == lot) return g_clRckKept[i].kept;
    return -1;
}
static int ClRckClear(ClU64 lot) {  // pure on the tables: selftest
    int w = 0, gone = 0;
    for (int i = 0; i < g_clRckN; i++)
        if (g_clRck[i].lot != lot) g_clRck[w++] = g_clRck[i];
        else gone++;
    g_clRckN = w, w = 0;
    for (int i = 0; i < g_clOmitN; i++)
        if (g_clOmit[i].lot != lot) g_clOmit[w++] = g_clOmit[i];
    g_clOmitN = w, w = 0;
    for (int i = 0; i < g_clRckKeptN; i++)
        if (g_clRckKept[i].lot != lot) g_clRckKept[w++] = g_clRckKept[i];
    g_clRckKeptN = w;
    return gone;
}
// OutWrite's keep request (same bit 2): honoured only with the gate live, ids named and kept objects left; else the write refuses
static bool ClRckRecount(int op, DWORD rowFlags, int kept) { return op == 4 && (rowFlags & (CL_PAGED | CL_KEEPS)) == (CL_PAGED | CL_KEEPS) && kept >= 0; }
static bool ClRckOutOk(bool on, int dropped, int kept) { return on && dropped > 0 && kept > 0; }
static bool ClClouds(ClU64 lot, ClU64 obj) {
    if (ClRckHas(lot)) {  // §217.6: a live keep re-cloud's own ids replace the list file's for this lot
        for (int i = 0; i < g_clRckN; i++)
            if (g_clRck[i].lot == lot && g_clRck[i].obj == obj) return true;
        return false;
    }
    return ClPairFind(g_clCloudIx, g_clCloud, g_clCloudN, g_clCloudGen, lot, obj) >= 0;
}
static int ClCloudCount(ClU64 lot) {
    if (ClRckHas(lot)) return ClRckCount(lot);
    int n = 0;
    for (int i = 0; i < g_clCloudN; i++) n += g_clCloud[i].lot == lot;
    return n;
}
// docs/370 §56.5 keep identity (1210): every object the born keep load created (a record not on the cloud list), by id. The page-in
// reads its kept count and its twin rule from this set, never from "row count minus cloud list": the row count is the mark's census
// count (spawn sets, effects and random objects left out) while the cloud list holds every lot object outside the keep set, so the
// difference went negative (China diner kept=-8: the lot never paged in). Kept count = kept ids live on the lot now: 0 <= kept <=
// objects by construction. Full (CL_CLOUD_MAX): the page-in twins every non-cloud record (the old rule) and the assert counts it.
// ts3fixes reads the set (Mark op 12) so its page-in never takes a kept object for a script spawn. Sim thread only.
static ClCloud g_clKept[CL_CLOUD_MAX];
static int g_clKeptN;
static bool g_clKeptFull;
static ClPairIx g_clKeptIx;
static DWORD g_clKeptGen;
static volatile LONG g_clKeepAssert;  // keep invariant broken: identity table full, or the old count formula below zero (logged)
static bool ClKept(ClU64 lot, ClU64 obj) { return obj && ClPairFind(g_clKeptIx, g_clKept, g_clKeptN, g_clKeptGen, lot, obj) >= 0; }
static void ClKeptAdd(ClU64 lot, ClU64 obj) {
    if (!obj || ClKept(lot, obj)) return;
    if (g_clKeptN >= CL_CLOUD_MAX) {
        if (!g_clKeptFull) InterlockedIncrement(&g_clKeepAssert), Log("clouded: keep-assert identity table full (%d) lot=0x%016I64X: page-ins twin every non-cloud record", CL_CLOUD_MAX, lot);
        g_clKeptFull = true;
        return;
    }
    g_clKept[g_clKeptN].lot = lot, g_clKept[g_clKeptN].obj = obj, g_clKeptN++, g_clKeptGen++;
}
static int ClKeptCount(ClU64 lot) {
    int n = 0;
    for (int i = 0; i < g_clKeptN; i++) n += g_clKept[i].lot == lot;
    return n;
}
// docs/1003: the lot's identity starts over (an id kept by an earlier load or page-out that is paged now must load, not twin)
static void ClKeptForget(ClU64 lot) {
    int n = 0;
    for (int i = 0; i < g_clKeptN; i++)
        if (g_clKept[i].lot != lot) g_clKept[n++] = g_clKept[i];
    g_clKeptN = n, g_clKeptGen++;
}
static void ClKeptReset() { g_clKeptN = 0, g_clKeptFull = false, g_clKeptGen++; }
// ---- docs/1003 partial re-cloud of a rabbit-hole lot ([Clouded] RabbitHoleCloud=1, default 0; needs KeepObjects=1) ----
// ts3fixes names the kept objects (rabbit holes + door jigs by type, closed over parent links) after OutBegin (op 14). They join
// the §56.5 identity set and the page row gets CL_KEEPS, so its page-in runs keep gate 2: the page's record of a kept object
// (live) loads as a twin that EA's tail destroys, the rest loads around it. EA's lot save still writes the kept records (one page
// format); ts3fixes never destroys them. A full identity table refuses (-2): the lot stays live.
static bool g_clRhCloud;
static ClU64 g_clOutKeep;  // the lot whose next OutWrite carries kept objects (armed by op 14, consumed by OutWrite, cleared by OutBegin)
static int ClRhKeepArm(bool on, ClU64 outLot, ClU64 lot, ClU64 obj) {  // Sim thread
    if (!on || !lot || !obj || lot != outLot) return -1;
    // refused before ClKeptAdd can set g_clKeptFull: that rule twins every record of a keep row's page, and nothing would come back
    if (g_clKeptFull) return -2;
    if (g_clOutKeep != lot) ClKeptForget(lot);
    if (!ClKept(lot, obj) && g_clKeptN >= CL_CLOUD_MAX) return -2;
    ClKeptAdd(lot, obj);
    g_clOutKeep = lot;
    return ClKeptCount(lot);
}
static void ClRhArmBegin() { g_clOutKeep = 0; }  // OutBegin: an arm belongs to one cycle
// OutWrite: the arm is consumed; the row carries kept objects only when it was armed for the lot being written
static bool ClRhArmTake(ClU64 outId) { const bool k = g_clOutKeep != 0 && g_clOutKeep == outId; g_clOutKeep = 0; return k; }
static DWORD ClPageRowFlags(bool keeps) { return CL_PAGED | (keeps ? CL_KEEPS : 0); }  // pure: selftest
// Seals and writes the page's header, then fills its row with that stamp. false = header not written, the row stays as it was.
static bool ClPagedRowPut(const wchar_t* page, ClPageHdr* h, bool keeps, ClLot* row) {
    ClHdrSeal(h);
    wchar_t hdr[MAX_PATH];
    _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    if (!ClWriteAll(hdr, h, sizeof *h)) return false;
    row->id = h->lotId, row->count = h->objectCount, row->census = h->censusHash, row->worth = 0, row->ext = 0, row->defer = 0;
    row->flags = ClPageRowFlags(keeps), row->gen = h->generation, row->seal = h->headerCrc;
    return true;
}
// kept ids among the lot's live object ids (ClLotObjectsInto); pure over the id array: selftest
static int ClKeptLive(ClU64 lot, const ClU64* ids, int n) {
    int k = 0;
    for (int i = 0; i < n; i++) k += ClKept(lot, ids[i]);
    return k;
}
// kept objects live on the lot now (Sim thread: the lot vector); 0 for a lot with none
static int ClKeptOn(DWORD lot, ClU64 id) {
    static ClU64 ids[CL_CLOUD_MAX];
    if (!lot || !ClKeptCount(id)) return 0;
    const int n = ClLotObjectsInto(lot, ids, CL_CLOUD_MAX);
    return ClKeptLive(id, ids, n < CL_CLOUD_MAX ? n : CL_CLOUD_MAX);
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
// Page-in (gate 2), merged rule (1208z): a record whose id is live is a twin (docs/413 §4, docs/370 §219; a cloud-list record a
// reader loaded before the page-in too, §219.3 France doors). Off the cloud list, a kept object of the born load (§56.5 ClKept, or
// the identity table full) the game destroyed since stays destroyed (twin), as in vanilla: Steam keep identity wins over §219's
// dead-id load. A record on neither list and not live loads with its own id (EA's own load).
static int ClGateAct(int gate, bool clouds, bool live, bool kept) {
    return gate == 1 ? (clouds ? 1 : 0) : gate == 2 ? (live || (!clouds && kept) ? 2 : 0) : 0;
}
// the ids a keep-row page-in found live (the row's kept originals, docs/1000 role W kept): flat {lot, id} pairs, no allocation.
// One lot's rows are dropped at its next keep page-in; managed reads them through Expect(6 / 0x100+).
#define CL_KEEP_LIVE_MAX 4096
static ClU64 g_clKeepLive[CL_KEEP_LIVE_MAX][2];
static int g_clKeepLiveN;
static void ClKeepLiveClear(ClU64 lot) {  // compact out this lot's rows (page-in start)
    int w = 0;
    for (int i = 0; i < g_clKeepLiveN; i++)
        if (g_clKeepLive[i][0] != lot) g_clKeepLive[w][0] = g_clKeepLive[i][0], g_clKeepLive[w][1] = g_clKeepLive[i][1], w++;
    g_clKeepLiveN = w;
}
static void ClKeepLiveAdd(ClU64 lot, ClU64 id) {
    if (g_clKeepLiveN < CL_KEEP_LIVE_MAX) g_clKeepLive[g_clKeepLiveN][0] = lot, g_clKeepLive[g_clKeepLiveN][1] = id, g_clKeepLiveN++;
}
// i < 0: count of the lot's live ids; else the i-th id (0 when out of range)
static ClU64 ClKeepLiveGet(ClU64 lot, int i) {
    int n = 0;
    for (int k = 0; k < g_clKeepLiveN; k++)
        if (g_clKeepLive[k][0] == lot) { if (n == i) return g_clKeepLive[k][1]; n++; }
    return i < 0 ? (ClU64)n : 0;
}
// docs/1003: on a page-in the kept identity beats the mark's cloud list (an object the mark clouded may be kept by a later page-out; made
// with its own live id it would desync the stream, see above). A born row's identity holds no cloud-list id, so nothing changes there.
static bool ClCloudsHere(int gate, ClU64 lot, ClU64 id) { return gate && ClClouds(lot, id) && !(gate == 2 && ClKept(lot, id)); }
static void ClFlagObj(DWORD obj) {  // as EA's placeholder path 0x93A170..0x93A18B
    *(volatile DWORD*)(uintptr_t)(obj + 0x28) |= 0x400000;
    const DWORD comp = ((DWORD(__cdecl*)(DWORD))(uintptr_t)CL_SCRIPT_COMP)(obj);
    if (comp) *(volatile u8*)(uintptr_t)(comp + 0x22) = 1;
}
static int RkBefore(DWORD svc, DWORD ctx, ClU64 obj, u8* report, int* start);  // clouded-recskip.inl (§57)
static void RkAfter(DWORD ctx, ClU64 obj, int start, DWORD created);
static int g_rkMode;  // §57: 0 off, 1 world-file load (measure + skip), 2 subset page-in
// docs/384 §15.1: EA's create 0x939B60 returned 0 inside a page-in. The loader 0xC70320 then sends the missing-object message
// 0x7E44AD3 on the script message server ([0x11D4BC0] vtable +0x18 = EAMessageServer_Send 0x44D5A0, synchronous, 0xC710CD..
// 0xC7111D) when the record's report byte (create arg 10) is set; its handler is RoutingWorld_OnMessage 0x835300 (native).
// live = an object with that id exists already (FindById 0x939560). First 20 lines per session (Verbose: all).
static LONG g_clCreateFailN;
static bool RkLive(DWORD svc, ClU64 obj);
static void ClCreateFailLog(const char* what, ClU64 lot, DWORD svc, DWORD lo, DWORD hi, DWORD report) {
    if (InterlockedIncrement(&g_clCreateFailN) > 20 && !g_clVerbose) return;
    const int rep = report && Readable((const void*)(uintptr_t)report, 1) ? *(const u8*)(uintptr_t)report : -1;
    Log("%s lot=0x%016I64X object=0x%08X%08X live=%d report=%d", what, lot, hi, lo, RkLive(svc, lo | (ClU64)hi << 32) ? 1 : 0, rep);
}
static int ClRemapCount();  // pairs so far, after the id reserve
static bool ClBesideSkip(DWORD svc, ClU64 id, DWORD obj, int pair);
static bool ClElseSkip(DWORD svc, ClU64 id, DWORD obj);
static int g_clBesideN;    // this page-in's records whose object was on the lot already (skipped)
static int g_rkStepN;      // §57.9: records RkBefore stepped over on purpose; the create-fail logs leave them out (they ate the 20-line cap)
static int g_clBesideRows, g_clBesideDropped;  // parent rows handed to such objects, and those of them dropped before the resolve
static bool g_clBesideOn;  // the create site is ours and the edition is verified (ClBesideArm), so such a record can be skipped
static void ClTwinLinkDrop(ClU64 fresh);
static DWORD ClCreateBody(DWORD svc, DWORD a1, DWORD a2, DWORD lo, DWORD hi, DWORD a5, DWORD a6, DWORD a7, DWORD a8, DWORD a9, DWORD a10, DWORD a11) {
    typedef DWORD(__fastcall * Fn)(DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD);
    const Fn ea = (Fn)(uintptr_t)CL_CREATE_FN;
    const ClU64 id = lo | (ClU64)hi << 32;
    int start = -1, rs = 0;
    if (g_rkMode && (rs = RkBefore(svc, a1, id, (u8*)(uintptr_t)a10, &start)) == 1) return g_rkStepN++, 0;  // §57: stepped over, never created
    int act = 0;
    if (g_clGate) {
        const bool clouds = ClCloudsHere(g_clGate, g_clGateLot, id);  // docs/1003: a kept id beats the cloud list on a page-in (merge 1212)
        const bool live = g_clGate == 2 && RkLive(svc, id);  // one FindById per record, keep page-in only (§219.3: cloud-list records too)
        const bool kept = g_clGate == 2 && !clouds && !live && (g_clKeptFull || ClKept(g_clGateLot, id));  // §56.5 keep identity
        act = ClGateAct(g_clGate, clouds, live, kept);
        if (live) ClKeepLiveAdd(g_clGateLot, id);
        else if (g_clGate == 2 && !clouds && !kept) InterlockedIncrement(&g_clKeepDead);
    }
    if (rs == 2) act = 2;  // §57 page-in: a record that cannot be stepped over loads as a twin and is destroyed in EA's tail
    if (act == 2) lo = hi = 0;
    const int pairs = ClRemapCount();
    DWORD obj = ea(svc, 0, a1, a2, lo, hi, a5, a6, a7, a8, a9, a10, a11);
    // a 0 return with the report byte clear is EA's clean "no object" (docs/370 R1); the record is read to its end either way
    if (!act && obj && (ClRemapCount() > pairs ? ClBesideSkip(svc, id, obj, pairs) : ClElseSkip(svc, id, obj))) obj = 0, *(volatile u8*)(uintptr_t)a10 = 0;
    if (g_clGate == 1 && !act && obj) ClKeptAdd(g_clGateLot, id);  // §56.5: the born keep load's kept object, by its record id
    if (act && obj) {
        ClFlagObj(obj);
        if (act == 2) ClTwinLinkDrop(CL_RD(obj + 8) | (ClU64)CL_RD(obj + 0xC) << 32);
        InterlockedIncrement(act == 1 ? &g_clKeepFlagged : &g_clKeepTwins);
        if (act == 2 && g_clGate == 2 && g_clVerbose) ClTwinAdd(g_clGateLot, id, ((ClU64)CL_RD(obj + 0xC) << 32) | CL_RD(obj + 8), CL_RD(obj));  // §219.8
    }
    if (g_rkMode) RkAfter(a1, id, start, act == 2 ? 0 : obj);
    return obj;
}
static DWORD __fastcall ClCreateGate(DWORD svc, DWORD, DWORD a1, DWORD a2, DWORD lo, DWORD hi, DWORD a5, DWORD a6, DWORD a7, DWORD a8, DWORD a9, DWORD a10, DWORD a11) {
    if (ClSlOnFiber()) {  // §13: the create (script component load) runs on the sim thread's own stack
        const DWORD v[12] = {svc, a1, a2, lo, hi, a5, a6, a7, a8, a9, a10, a11};
        return ClSlCall(CL_SL_CREATE, v, 12);
    }
    const int skipped = g_clBesideN, stepped = g_rkStepN;
    const DWORD r = ClCreateBody(svc, a1, a2, lo, hi, a5, a6, a7, a8, a9, a10, a11);
    if (!r && g_clReq && g_clBesideN == skipped && g_rkStepN == stepped) ClCreateFailLog("clouded: create-fail", g_clReq, svc, lo, hi, a10);  // one-call page-in: compares with the sliced path's line
    return r;
}
// docs/394 §15: ObjectService_WriteToStream 0x939220, only call in the lot writer 0xC6F520 at 0xC6F9B4 (thiscall, 3 args, ret 0xC, al 0 =
// EA seeks back to before the record's id and does not count it) [verified]. TreeDropDiag shares the site: whichever hooks first owns it.
static const DWORD CL_WREC_SITE = TS3A(0x00C6F9B4), CL_WREC_FN = TS3A(0x00939220);
static DWORD g_clWrecFn = CL_WREC_FN;  // selftest replaces it
static DWORD __fastcall ClWriteRecord(DWORD svc, DWORD, DWORD obj, DWORD stream, DWORD a3) {
    if (g_clOmitLot && ClOmits(g_clOmitLot, CL_RD(obj + 8) | (ClU64)CL_RD(obj + 0xC) << 32)) return g_clOmitted++, 0;
    return ((DWORD(__fastcall*)(DWORD, DWORD, DWORD, DWORD, DWORD))(uintptr_t)g_clWrecFn)(svc, 0, obj, stream, a3);
}
static const CallSite kClWriteSite[] = {{CL_WREC_SITE, CL_WREC_FN, (void*)ClWriteRecord}};
static const CallSite kClKeepSite[] = {{CL_CREATE_SITE, CL_CREATE_FN, (void*)ClCreateGate}};
#include "clouded-recskip.inl"  // docs/370 §57 [Clouded] RecordSkip: index, pick list, gate choice
static ClU64 RkWorldLot(DWORD lot);  // clouded-recskip-ops.inl
static bool RkPickedLot(ClU64 lot);
static DWORD RkEaLoad(ClP lot, DWORD ctx, DWORD table, DWORD set, u8* flag);

// ---- save-load defer (docs/370 §10.1) ----
static int g_clSaveLoad;                              // [Clouded] SaveLoad (needs Born live)
static bool g_clArmed;  // ts3fixes armed its EndLoadObjects hold (DeferStage op 3): without it a save load never defers (its post-loads would run unbound)
static ClLot g_clDefList[CL_MAX];                     // the defer list of this world key (rows staged by ts3fixes at a save)
static bool g_clInLoad;  // EndLoadObjects pre-hook (list mismatch): page in while the load's reader is live, world not loaded yet
static int g_clDefListN, g_clDefN;                    // list rows; CL_SLDEF rows in g_clSet
static wchar_t g_clDefFor[MAX_PATH], g_clDefSrc[MAX_PATH];
static wchar_t g_clDefFrom[MAX_PATH];  // docs/370 §10.3: the file a deferred page-in reads (g_clDefSrc, or its snapshot after the defer match)
static ClU64 g_clDefSize, g_clDefTime, g_clDefGuid, g_clDefTicks;
// docs/418 §9.1: each listed lot's object ids at the save ("i" lines of the defer list): reserved while the lot is deferred
static int g_clDefOff[CL_MAX], g_clDefCnt[CL_MAX];  // per g_clDefList row: first id in g_clDefIdV, count (-1 = no complete line)
static ClU64* g_clDefIdV;
static int g_clDefIdN;
static const char* ClHexIn(const char* s, const char* e, ClU64* v) {  // one hex number after spaces; NULL = none
    while (s < e && *s == ' ') s++;
    ClU64 x = 0;
    const char* b = s;
    for (; s < e && s - b <= 16; s++) {
        const char c = *s;
        const int d = c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
        if (d < 0) break;
        x = x << 4 | (ClU64)d;
    }
    return s == b || s - b > 16 ? NULL : (*v = x, s);
}
// "i <lot> <count> <id> ... <id>" (hex), one line per lot, after the rows. A line with fewer ids than its count (cut file), an
// unlisted or repeated lot or a zero id gives the row no ids (cnt -1: the lot is never deferred). Returns ids stored in v.
static int ClParseDeferIds(const char* p, size_t n, const ClLot* l, int ln, int* off, int* cnt, ClU64* v, int cap) {
    for (int i = 0; i < ln; i++) off[i] = 0, cnt[i] = -1;
    int k = 0;
    for (size_t i = 0; i < n;) {
        size_t e = i;
        while (e < n && p[e] != '\n') e++;
        const char *b = p + i, *end = p + e, *s = b + 2;
        ClU64 lot = 0, want = 0;
        i = e + 1;
        if (end - b < 3 || b[0] != 'i' || b[1] != ' ' || !(s = ClHexIn(s, end, &lot)) || !(s = ClHexIn(s, end, &want))) continue;
        const int dk = ClFind(l, ln, lot);
        if (dk < 0 || cnt[dk] >= 0 || want > (ClU64)(cap - k)) continue;
        const int k0 = k;
        ClU64 id = 0;
        while (k - k0 < (int)want && (s = ClHexIn(s, end, &id)) != NULL && id) v[k++] = id;
        if (k - k0 == (int)want) off[dk] = k0, cnt[dk] = (int)want;
        else k = k0;
    }
    return k;
}
static int ClDeferIdsFormat(char* out, size_t cap, ClU64 lot, const ClU64* ids, int n) {  // -1 = does not fit
    int k = _snprintf_s(out, cap, _TRUNCATE, "i %016I64x %x", lot, n);
    for (int i = 0; i < n && k > 0; i++) {
        const int m = _snprintf_s(out + k, cap - k, _TRUNCATE, " %I64x", ids[i]);
        k = m < 0 ? -1 : k + m;
    }
    if (k > 0) {
        const int m = _snprintf_s(out + k, cap - k, _TRUNCATE, "\n");
        k = m < 0 ? -1 : k + m;
    }
    return k;
}
static int ClDeferReserveLot(int dk);    // 0 = ids reserved; else the refusal (15 / 16)
static void ClDeferUnreserve(ClU64 lot);  // its page-in is over: the ids leave the reserve
static bool ClNhdFile(const wchar_t* p) {
    const size_t n = wcslen(p);
    return n > 4 && !_wcsicmp(p + n - 4, L".nhd");
}
// world key of a lot source: file stem ("...\Sunset Valley.nhd" and "...\Sunset Valley.world" give the same key)
static void ClStemKey(const wchar_t* src, char* out, size_t cap) {
    char n[MAX_PATH];
    ClNarrow(src, n, sizeof n);
    char* dot = strrchr(n, '.');
    const char* sl = strrchr(n, '\\');
    if (dot && (!sl || dot > sl)) *dot = 0;
    // a save's working copy is "<world>_0x<hex>.nhd": 16 hex in older rerun logs, 8 in 1208o sv-saveload
    // ("Sunset Valley_0x0859db3c.nhd" wrote Sunset_Valley.txt, read Sunset_Valley_0x0859db3c.txt): same key as the world
    char* x = strrchr(n, '_');
    const size_t h = (x && (!sl || x > sl)) ? strlen(x) - 1 : 0;  // chars after '_'
    if (h >= 3 && h <= 18 && !_strnicmp(x, "_0x", 3) && strspn(x + 3, "0123456789abcdefABCDEF") == h - 2) *x = 0;
    ClKey(n, out, cap);
}
// docs/370 §218.1: a defer row carries the vacant bit and the keep bit (CL_KEEPS: a born keep lot of this session, kept objects
// live, the rest out). Before, the stage, the defer file and the load each kept only CL_VACANT, so a keep lot listed at a save was
// skipped whole at the reload and paged in whole from the save (kept objects only). A keep row is never deferred: it loads from the
// save (its kept objects) and its manifest row clouds the rest (why 14). A defer file without the bit (older build) defers as before.
static DWORD ClDeferRowFlags(DWORD flags) { return flags & (CL_VACANT | CL_KEEPS); }
static int ClDeferKeepWhy(DWORD rowFlags) { return (rowFlags & CL_KEEPS) ? 14 : 0; }
// 0 = defer; else the refusal (kClWhy). Household guard: community only, never the active lot, only listed lots.
// A residential lot only when its staged row says vacant (CloudedCore.VacantRow; household never), as the world-file born rule.
static int ClDeferDecide(bool on, bool nhd, DWORD type, bool active, bool listed, bool vacant) {
    if (!on) return 4;
    if (!nhd) return 11;
    if (active) return 3;
    if (type != 1 && !(type == 0 && vacant)) return 10;
    return listed ? 0 : 6;
}
// mark = the save's .nhd (ClFileMark); 0 = none (a list of an older build)
static bool ClDeferHead(const char* p, size_t n, ClU64* guid, ClU64* ticks, ClU64* mark) {
    char head[120];
    size_t i = 0;
    for (; i < n && i + 1 < sizeof head && p[i] != '\n'; i++) head[i] = p[i];
    head[i] = 0;
    *mark = 0;
    return sscanf_s(head, "# clouded defer 1 guid=%I64x ticks=%I64x nhd=%I64x", guid, ticks, mark) >= 2;
}
// may this list defer lots of the file being loaded? NULL = yes, else why not (then every lot loads as EA loads it)
static const char* ClDeferMarkBad(ClU64 listMark, ClU64 fileMark) {
    return !listMark ? "list names no save file (an older build, or its save found none)" : !fileMark ? "save file not readable" : listMark != fileMark ? "written for another save of this world" : NULL;
}
static bool ClDeferPath(const wchar_t* src, wchar_t* out) {
    char k[128];
    ClStemKey(src, k, sizeof k);
    if (!ClRoot()) return false;
    wchar_t d[MAX_PATH];
    _snwprintf_s(d, MAX_PATH, _TRUNCATE, L"%sdefer", g_clRoot), CreateDirectoryW(d, NULL);
    return _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%s\\%S.txt", d, k) > 0;
}
static void ClDeferAdmit(ClU64 id) {
    g_clSet[g_clSetN] = g_clDefList[ClFind(g_clDefList, g_clDefListN, id)];
    ClLot& d = g_clSet[g_clSetN++];
    d.flags &= CL_VACANT, d.defer = CL_SLDEF, d.ext = ClExtDeferred(d.ext), d.gen = 0, g_clDefN++, g_clGen++;  // N1 index: a deferred row is a set change too; no keep / proxy / page / refill path: the save's own lot
}
static void ClReadDefer(const wchar_t* src) {
    if (!_wcsicmp(src, g_clDefFor)) return;
    wcscpy_s(g_clDefFor, src), g_clDefListN = 0, g_clDefGuid = g_clDefTicks = 0;
    wchar_t f[MAX_PATH];
    DWORD n = 0;
    u8* p = ClDeferPath(src, f) ? ClReadAll(f, &n) : NULL;
    ClU64 mark = 0;
    if (p && ClDeferHead((const char*)p, n, &g_clDefGuid, &g_clDefTicks, &mark)) g_clDefListN = ClParseList((const char*)p, n, g_clDefList, CL_MAX);
    // sec. 233: the list is kept per world, so it can be another game's or an older save's. Proven here, before the first lot loads:
    // afterwards a wrongly deferred lot can only be repaired. No match = no list
    if (const char* bad = g_clDefListN ? ClDeferMarkBad(mark, mark ? ClFileMark(src) : 0) : NULL) {
        Log("clouded: saveload defer list dropped lots=%d guid=%016I64x ticks=%016I64x: %s (nothing deferred, vanilla load)", g_clDefListN, g_clDefGuid, g_clDefTicks, bad);
        g_clDefListN = 0, g_clDefGuid = g_clDefTicks = 0;  // dropped
    }
    free(g_clDefIdV), g_clDefIdN = 0;
    const int idCap = (int)(n / 2 + 1);  // an id takes at least 2 bytes (" x")
    g_clDefIdV = p && g_clDefListN ? (ClU64*)malloc((size_t)idCap * sizeof(ClU64)) : NULL;
    if (g_clDefIdV) g_clDefIdN = ClParseDeferIds((const char*)p, n, g_clDefList, g_clDefListN, g_clDefOff, g_clDefCnt, g_clDefIdV, idCap);
    else for (int i = 0; i < CL_MAX; i++) g_clDefCnt[i] = -1;
    Log("clouded: saveload defer list %S lots=%d ids=%d guid=%016I64x ticks=%016I64x%s", ClRel(f), g_clDefListN, g_clDefIdN, g_clDefGuid, g_clDefTicks, p ? "" : " (no list file)");
    free(p);
}
// one row of a save-load bind ([type +0x18, +0x1C), 16 bytes: id lo, id hi, save index, stack index), as drain 0x94EF80's loop
struct ClRow { DWORD lo, hi, index; int stack; };
struct ClBindOps {
    DWORD (*find)(DWORD lo, DWORD hi);            // object or 0
    int (*comp)(DWORD obj);                       // -1 no component; bit 0 component +0x20 (skip), bit 1 +0x22
    bool (*held)(DWORD lo, DWORD hi);             // the id still has a script handle: bind refuses it (0xD7EC97 / 0xD7ECC3)
    ClU64 (*bind)(DWORD lo, DWORD hi, DWORD index);  // host +0xEC; 0 = not bound
    void (*stack)(DWORD lo, DWORD hi, int stack); // host +0xF0
    void (*flag)(DWORD obj);                      // object +0x28 |= 0x400000
};
// rows in a [begin, end) row vector of 16-byte rows; 0 for a vector that does not look like one (empty = null pointers)
static DWORD ClRowsIn(DWORD b, DWORD e) { return e > b && ((e - b) & 15) == 0 && (e - b) / 16 < 0x10000 ? (e - b) / 16 : 0; }
static int ClRemapBindRows(ClRow* r, int n);  // docs/418 §9.1, after the id reserve
// returns rows bound; bound save indexes in out[0..*nb), capped. *want = rows that had to bind: the bound ones plus those refused because
// the id still has a handle (the saved script exists and is lost). Not in *want, as EA leaves them unbound on any load: object gone, no
// component, component +0x20, and a saved script that is null or fails its post-load (0xD7EC50 after the handle test).
static int ClBindRows(const ClRow* r, int n, bool stacksOn, const ClBindOps* o, DWORD* out, int cap, int* nb, int* want) {
    int k = 0;
    *nb = 0, *want = 0;
    for (int i = 0; i < n; i++) {
        const DWORD obj = o->find(r[i].lo, r[i].hi);
        if (!obj) continue;
        const int c = o->comp(obj);
        if (c < 0 || (c & 1)) continue;
        bool failed = false;
        const bool held = o->held(r[i].lo, r[i].hi);  // before the bind, which adds the handle
        if (!o->bind(r[i].lo, r[i].hi, r[i].index)) {
            o->flag(obj), failed = true;
            if (held) (*want)++;
        } else {
            if (r[i].stack >= 0) o->stack(r[i].lo, r[i].hi, stacksOn ? r[i].stack : -1);
            k++, (*want)++;
            if (*nb < cap) out[(*nb)++] = r[i].index;
        }
        if ((c & 2) && !failed) o->flag(obj);
    }
    return k;
}
// The active lot is the 64-bit lot id at WM+0x170/+0x174 (written by 0xC63040), not the object WM+0xB0 (world lot, 0xC88FD0).
static bool ClIsActiveLot(DWORD wm, ClU64 id) { return (CL_RD(wm + 0x170) | (ClU64)CL_RD(wm + 0x174) << 32) == id; }
#include "clouded-hbvis.inl"  // docs/394 §14 [Clouded] HouseboatVisual: docked clouded houseboat units show the boat (render-only)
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
    ClHbvRead(p && !bad ? (const char*)p : NULL, n);  // docs/394 §14
    g_clCloudGen++;  // docs/389 N1 (d): the pair index rebuilds
    free(p);
    if (bad) {
        DeleteFileW(f);  // the next mark on this file writes a new one; these lots load as EA loads them
        Log("clouded: born list %S refused whole and removed: %s", ClRel(f), bad);
        return;
    }
    Log("clouded: born list %S lots=%d%s", ClRel(f), g_clSkipN, p ? "" : " (no list file)");
}
// 0 = skip; else the reason (kClWhy)
// docs/370 §201 careers settle: a rabbit hole is never out. A reader-proxy row of the rabbit-hole kind (lists of older builds)
// and a keep row whose keep load cannot run (KeepObjects off, site not patched, no cloud list) load whole at EA's own lot load,
// before any EA load step reads a career: why 13.
static const DWORD CL_PX_RH = 0x40;  // managed CloudedReaderProxyCore.kPxRabbitHole
static bool ClStaysIn(DWORD flags, bool keepOn, int cloudCount) {
    if ((flags & CL_PROXY) && (flags & CL_PX_RH)) return true;
    return (flags & CL_KEEPS) && !(keepOn && cloudCount > 0);
}

// docs/2016: the .nhd the running save load reads, noted at each of its lots (also with SaveLoad off)
// mutant: ["the loaded file is not noted", "wcscpy_s(g_clLoadNhd, src);  // noted", "(void)0;"]
static wchar_t g_clLoadNhd[MAX_PATH];
static wchar_t g_clOpenNhd[MAX_PATH];  // the same file for ClOpenImpl: ClLoadedMark can use g_clLoadNhd up before it
static ClU64 ClTakeMark(wchar_t* path) {  // once: the path is used up, so the next question never gets an older file
    const ClU64 m = path[0] ? ClFileMark(path) : 0;
    path[0] = 0;
    return m;
}
// mutant: ["the first question about a save uses its mark up", "return g_swDone[0] ? ClFileMark(g_swDone) : 0;", "return ClTakeMark(g_swDone);"]
static ClU64 ClSavedMark() { return g_swDone[0] ? ClFileMark(g_swDone) : 0; }  // "seal", "ownend" and "lostsave" all ask; the next save empties the path
static const wchar_t* ClSavedPath() { return g_swDone; }
static ClU64 ClLoadedMark() { return ClTakeMark(g_clLoadNhd); }

// docs/370 §236: the lot load call of our own page-in (ClLayerRun calls the slot) always goes to EA. Load-now runs before the world
// counts as loaded, with the page-in's set in save-load mode: ClWhy deferred the lot a second time and nothing loaded.
static bool ClOwnLoad(ClU64 req, ClU64 id) { return req && req == id; }
static int ClWhy(DWORD wm, DWORD lot, DWORD set, ClU64* id, wchar_t* src, bool* defer) {
    // docs/370 sec. 233: our own page-in calls this slot too. During load-now the world is not up yet, so without this the thunk
    // deferred the same lot again: 0 objects, a second row of the lot (sv-int1212e-matrix: 10 of 10 lots, left 11..20)
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || CL_RB(wm + 0x41) || g_clInLoad) return 1;
    if (!Readable((const void*)(uintptr_t)lot, 0x410) || CL_RD(lot) != CL_LOT_VT) return 2;
    if (ClOwnLoad(g_clReq, CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32)) return 1;
    if (CL_RB(lot + 0xC1)) return 3;
    const DWORD type = CL_RD(lot + 0x408);  // World_GetLotType 0x787FF0: 0 residential, 1 community, 2 tutorial
    if (type != 0 && type != 1) return 10;
    const DWORD sc = set && Readable((const void*)(uintptr_t)set, 0x40) ? ClScriptCtx((const u8*)(uintptr_t)set) : 0;
    const bool saveLoad = sc && CL_RB(sc + 0x42);  // BeginLoadObjects ran (type slot +4 0x9501F0 sets it): a save load
    if (saveLoad && ClSource(lot, src, true) && ClNhdFile(src)) wcscpy_s(g_clOpenNhd, src), wcscpy_s(g_clLoadNhd, src);  // noted
    if (!sc || (saveLoad && !(g_clSaveLoad && g_clArmed)) || (!saveLoad && (CL_RB(sc + 0x40) || CL_RB(sc + 0x41)))) return 4;
    if (!ClSource(lot, src, true)) return g_clSrcVt = ClPkgVt(lot), 5;
    if (saveLoad) {
        *id = CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32;
        ClReadDefer(src);
        const int dk = ClFind(g_clDefList, g_clDefListN, *id);
        if (ClFind(g_clSet, g_clSetN, *id) >= 0) return 8;  // sec. 233: a lot that has a row never gets a second one
        const int why = ClDeferDecide(true, ClNhdFile(src), type, false, dk >= 0, dk >= 0 && (g_clDefList[dk].flags & CL_VACANT));
        if (why) return why;
        if (const int kw = ClDeferKeepWhy(g_clDefList[dk].flags)) return kw;  // listed (dk >= 0: ClDeferDecide refuses 6 otherwise)
        if (g_clSetN >= CL_MAX) return 7;
        if (g_clDefN && _wcsicmp(src, g_clDefSrc)) return 8;
        if (const int rw = ClDeferReserveLot(dk)) return rw;  // docs/418 §9.1: no script create may draw its ids while it is out
        return *defer = true, 0;
    }
    if (!ClWorldFile(src)) return 11;
    ClReadList(src);
    *id = CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32;
    const int k = ClFind(g_clSkip, g_clSkipN, *id);
    if (k < 0) return 6;
    if (ClStaysIn(g_clSkip[k].flags, g_clKeepOn, ClCloudCount(*id))) return 13;
    if (type == 0 && !(g_clSkip[k].flags & CL_VACANT)) return 10;  // a residential lot only when the list says so: vacant home, or NPC home under ts3fixes' unloaddesim (CloudedCore.VacantRow; household never)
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
    if (!ClSlOnFiber()) ClSlFlush("lot load (vtable +0x24)");  // docs/384 §13: another lot load finishes the sliced page-in first
    InterlockedIncrement(&ts3native_clouded.calls);
    ClRegisterIcs();  // the first lot load of the first world: Mono is up, ts3fixes' world-load code has not run yet
    ClU64 id = 0;
    int why = 9;
    bool defer = false;
    wchar_t src[MAX_PATH];
    __try {
        if (g_rkOn) RkWorldLot((DWORD)(uintptr_t)lot);  // §57: index + pick list of this world file before the born decision
        why = ClWhy(ClWorld(), (DWORD)(uintptr_t)lot, set, &id, src, &defer);
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        why = 9;
    }
    if (!why && g_rkOn && !g_rkPlayer && RkPickedLot(id)) why = 12;  // §57: its records are skipped one by one, the lot loads
    if (why) {
        g_clWhy[why]++;
        return RkEaLoad(lot, ctx, table, set, flag);  // §57: rows / record skips on a world-file load (EA as is when RecordSkip is off)
    }
    if (defer) {
        if (!g_clDefN) {
            wcscpy_s(g_clDefSrc, src), wcscpy_s(g_clDefFrom, src);
            if (!ClStat(src, &g_clDefSize, &g_clDefTime)) g_clDefSize = g_clDefTime = 0;
        }
        ClDeferAdmit(id);
        ClLqPub(g_clSet, g_clSetN);  // ts3native_lot_clouded answers 1 for it from here
        InterlockedIncrement(&ts3native_clouded.skipped);
        if (flag) *flag = 0;
        if (g_clVerbose) Log("clouded: saveload defer lot=0x%016I64X objects at save %lu", id, g_clSet[g_clSetN - 1].count);
        return 1;
    }
    if (!g_clSetN) {
        wcscpy_s(g_clSrc, src);
        if (!ClStat(src, &g_clSrcSize, &g_clSrcTime)) g_clSrcSize = g_clSrcTime = 0;
    }
    g_clSet[g_clSetN++] = g_clSkip[ClFind(g_clSkip, g_clSkipN, id)], g_clGen++;
    ClLqPub(g_clSet, g_clSetN);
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
        const int formula = (int)g_clSet[g_clSetN - 1].count - ClCloudCount(id), kept = ClKeptCount(id);  // §56.5: the old count, the identity count
        if (formula < 0) InterlockedIncrement(&g_clKeepAssert), Log("clouded: keep-assert lot=0x%016I64X census count %lu < cloud list %d (old kept %d, identity kept %d)", id, g_clSet[g_clSetN - 1].count, ClCloudCount(id), formula, kept);
        if (g_clVerbose) Log("clouded: born keep lot=0x%016I64X objects now %d (vanilla %lu, clouded %d, kept %d)", id, ClLotObjects((DWORD)(uintptr_t)lot), g_clSet[g_clSetN - 1].count, ClCloudCount(id), kept);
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
static const DWORD CL_STAIRS_FN = TS3A(0x00B22B00), CL_POOL_FN = TS3A(0x00B6D8F0), CL_PLAT_FN = TS3A(0x00B57F20);
static const DWORD CL_POOLS_ALL = TS3A(0x00B6E4F0), CL_PLATS_ALL = TS3A(0x00B587D0);  // the finish-load passes (pool, platform managers)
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
    {TS3A(0x00ACE1F5), CL_STAIRS_FN, (void*)ClGateStairs}, {TS3A(0x008351AA), CL_STAIRS_FN, (void*)ClGateStairs},
    {TS3A(0x00B6E4F2), CL_POOL_FN, (void*)ClGatePool},     {TS3A(0x00B6E518), CL_POOL_FN, (void*)ClGatePool},     {TS3A(0x00B6E52E), CL_POOL_FN, (void*)ClGatePool},
    {TS3A(0x00B587D4), CL_PLAT_FN, (void*)ClGatePlat},     {TS3A(0x00B587F9), CL_PLAT_FN, (void*)ClGatePlat},     {TS3A(0x00B58826), CL_PLAT_FN, (void*)ClGatePlat},
    {TS3A(0x00ACF0EA), CL_PLAT_FN, (void*)ClGatePlat}};  // active-lot change (build mode, 0xACF0C0): a born lot is never active; gated anyway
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
// docs/370 §220.5c: a twin goes in EA's tail, so its parent row must not be resolved. EA's resolver 0x95ABA0 writes the child into the
// parent's slot with no occupied test: the twin would take the slot of the object that stands there, and its destroy (0x959FC0) leaves
// the slot empty. The row is the last one of the transform context (one transform per record); without it the twin has no parent, as a
// record whose parent is gone. [Clouded] TwinLinkDrop, default 1 (twins exist only on a page-in of a born lot). No live object is touched.
static const DWORD CL_XCTX_VT = TS3A(0x0104486C);  // transform context vtable: +8 begin 0x957AD0, +0xC end 0x95AD70 (calls the resolver)
static DWORD g_clXctxVt[9], g_clXctx;  // a private copy of it, and the context that has it: from the first row ClBesideLink hands over to the context's end
static bool ClIsXformCtx(DWORD c) { return CL_RD(c) == CL_XCTX_VT || CL_RD(c) == (DWORD)(uintptr_t)g_clXctxVt; }
static void ClXctxRestore() {
    if (g_clXctx) *(DWORD*)(uintptr_t)g_clXctx = CL_XCTX_VT, g_clXctx = 0;
}
static bool g_clTwinLinkOn;
static int g_clTwinLinks;  // this page-in's rows dropped (ClLayerPre starts it over)
static void ClTwinLinkDrop(ClU64 fresh) {
    if (!g_clTwinLinkOn) return;
    const DWORD n = *(const DWORD*)(g_clIo.set + 4), arr = *(const DWORD*)(g_clIo.set + 8);
    if (!arr || n > 64 || !Readable((const void*)(uintptr_t)arr, n * 4)) return;
    for (DWORD i = 0; i < n; i++) {
        const DWORD c = CL_RD(arr + i * 4);
        if (!c || !Readable((const void*)(uintptr_t)c, 0x30) || !ClIsXformCtx(c)) continue;
        const DWORD b = CL_RD(c + 0x28), e = CL_RD(c + 0x2C);
        if (e <= b || (e - b) % 0x18 || !Readable((const void*)(uintptr_t)(e - 0x18), 0x18)) return;
        if (*(const ClU64*)(uintptr_t)(e - 0x18) == fresh) *(DWORD*)(uintptr_t)(c + 0x2C) = e - 0x18, g_clTwinLinks++;
        return;
    }
}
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
// save-load bind callbacks (V-712-2): the drain's own calls
static DWORD ClHost() { return CL_RD(CL_HOST_PP); }
static DWORD ClBFind(DWORD lo, DWORD hi) { return CL_T2(CL_OBJ_FIND, CL_RD(CL_OBJMGR_PP), lo, hi); }
static int ClBComp(DWORD obj) {
    const DWORD c = CL_T1(CL_COMP, obj, CL_RD(CL_COMP_KEY));
    return !c ? -1 : (CL_RB(c + 0x20) ? 1 : 0) | (CL_RB(c + 0x22) ? 2 : 0);
}
static ClU64 ClBBind(DWORD lo, DWORD hi, DWORD index) {
    const DWORD h = ClHost();
    return ((ClU64(__fastcall*)(ClP, ClP, DWORD, DWORD, DWORD))(uintptr_t)CL_VT(h, 0xEC))((ClP)(uintptr_t)h, 0, lo, hi, index);
}
// the script host's id -> handle maps, as bind tests them (host +0x1658, +0x1678: buckets +4, count +8; node: id, next +0x10)
static bool ClBHeldIn(DWORD map, DWORD lo, DWORD hi) {
    const DWORD cnt = CL_RD(map + 8);
    for (DWORD n = cnt ? CL_RD(CL_RD(map + 4) + lo % cnt * 4) : 0; n; n = CL_RD(n + 0x10))
        if (CL_RD(n) == lo && CL_RD(n + 4) == hi) return true;
    return false;
}
static bool ClBHeld(DWORD lo, DWORD hi) { const DWORD h = ClHost(); return ClBHeldIn(h + 0x1658, lo, hi) || ClBHeldIn(h + 0x1678, lo, hi); }
static void ClBStack(DWORD lo, DWORD hi, int st) { const DWORD h = ClHost(); CL_T3(CL_VT(h, 0xF0), h, lo, hi, (DWORD)st); }
static void ClBFlag(DWORD obj) { CL_RD(obj + 0x28) |= 0x400000; }
static const ClBindOps kClBind = {ClBFind, ClBComp, ClBHeld, ClBBind, ClBStack, ClBFlag};
static DWORD g_clBound[8192];  // save indexes bound by the last deferred page-in (ts3fixes runs their PersistPostLoad)
static int g_clBoundN;
static int g_clBoundB;  // bound by the last deferred page-in (its "bound N of M" line; set in ClLayerPost, sync or sliced)
static int g_clBoundW;  // its M: rows that had to bind (ClBindRows *want); never the capped g_clBoundN
static bool g_clBindRan;  // that bind pass ran (W = 0 is also what a pass left out gives)

// objects already on a born lot that the page-in may load next to: none, or exactly the count ts3fixes announced for this lot
// (Mark op 5: its terrain ponds, LotPond, which EA makes outside the object layer the skip leaves out; docs/370 §16)
static ClU64 g_clPreId;
static DWORD g_clPreN;
static bool ClBeforeOk(int before, DWORD allowed) { return before == 0 || (before > 0 && (DWORD)before == allowed); }
// born-save b2 1208: ts3fixes' Mark 5 hint counts every object it leaves on the lot, kept objects (§56) included (CbSpawnHint,
// CbClearEnsure: native LotCount minus placeholders), while the check above compares the count beside the kept ones: the hint
// loses the kept count. Fewer hinted than kept: no hint (fail closed, -7 unless the lot holds only its kept objects).
static DWORD ClHintBeside(DWORD pre, int kept) { return kept <= 0 ? pre : pre > (DWORD)kept ? pre - (DWORD)kept : 0; }
// docs/370 §210 (EA ClKeptOf = count - cloud, floored at 0) is superseded in the Steam line by §56.5 ClKeptOn: kept = kept ids live on the lot, 0 <= kept by construction.
// -7 diag: the first refusal per lot per world (a lot flagged foreign by the manifest never logs its ClDoneImpl line). Bounded:
// CL_B7_MAX distinct lots a world, the rest silent
static const int CL_B7_MAX = 64;
static ClU64 g_clB7[CL_B7_MAX];
static int g_clB7N;
static bool ClB7First(ClU64 id) {
    for (int i = 0; i < g_clB7N; i++)
        if (g_clB7[i] == id) return false;
    if (g_clB7N >= CL_B7_MAX) return false;
    g_clB7[g_clB7N++] = id;
    return true;
}
// docs/384 §13: split into pre / the vtable call / post / teardown over one state (sync: a local; sliced: g_clSlL) so the sliced
// page-in runs the same steps in the same order with the call on a fiber. Pre: stream context, I/O set, resource table, the
// script context vtable copy (PageInCost timers; always for a sliced load: its begin / drain proxies), lot+0xD0 entered, gates set.
static bool ClLayerPre(ClLayerState& s, bool sliced) {
    g_clBesideN = g_clBesideRows = g_clBesideDropped = 0, g_clTwinLinks = 0, s.before = ClLotObjects(s.lot), s.last = s.before > 0 ? CL_RD(CL_RD(s.lot + 0x14) + (DWORD)s.before * 4 - 4) : 0;
    g_clTBegin = g_clTEnd = 0;
    s.t0 = ClQpc();
    g_clStep = "stream context", CL_T2(CL_CTX_CTOR, g_clIo.ctx, s.pkg, 1);
    g_clStep = "io set";
    memset(g_clIo.set, 0, sizeof g_clIo.set);
    CL_T0(CL_SET_INIT, g_clIo.set), CL_T0(CL_RD_CTOR, g_clIo.rd), CL_T2(CL_SET_FILL, g_clIo.set, g_clIo.rd, 0);
    const DWORD script = s.script = ClScriptCtx(g_clIo.set);
    s.err = !script ? -10 : !s.def && CL_RB(script + 0x42) ? -11 : CL_RB(script + 0x41) || CL_RB(script + 0x40) ? -12 : 0;
    if (s.err) return false;
    // deferred (docs/370 §10.1): the set's fresh type object (0x9375A0 factory) in save-load mode, so 0x950280 queues (id, index, stack)
    // rows into its +0x18 and the per-lot slot +0xC (0x94FB81 / 0x94FBAC) leaves them undrained; +0x40 stays 0 (no EndLoadObjects)
    if (s.def) CL_RB(script + 0x42) = 1, s.n0 = ClRowsIn(CL_RD(script + 0x18), CL_RD(script + 0x1C));
    g_clStep = "resource table", CL_T1(CL_TAB_CTOR, g_clIo.table, 0), s.table = true;
    CL_T5(CL_TAB_LOAD, g_clIo.table, g_clIo.ctx, CL_TABLE_GROUP, (DWORD)s.id, (DWORD)(s.id >> 32), 0);
    if ((g_clCostOn || sliced) && script && Readable((const void*)(uintptr_t)script, 0x5C)) {
        memcpy(g_clCtxVt, (const void*)(uintptr_t)CL_CTX_VT, sizeof g_clCtxVt);
        if (CL_RD(script) == CL_CTX_VT && g_clCtxVt[2] == TS3A(0x00950240) && g_clCtxVt[3] == TS3A(0x0094FB60)) {  // EA's own slots only
            g_clEaBegin = g_clCtxVt[2], g_clEaEnd = g_clCtxVt[3];
            g_clCtxVt[2] = (DWORD)(uintptr_t)ClCtxBegin, g_clCtxVt[3] = (DWORD)(uintptr_t)ClCtxEnd;
            *(DWORD*)(uintptr_t)script = (DWORD)(uintptr_t)g_clCtxVt, s.swapped = script;
        }
        s.ea0 = *(const unsigned __int64*)(uintptr_t)(script + 0x50);  // EA's stopwatch sum (0x4F3220 adds to ctx+0x48+8) [verified capstone]
    }
    g_clCost[0] = ClUs(ClQpc() - s.t0);
    EnterCriticalSection((CRITICAL_SECTION*)(uintptr_t)(s.lot + 0xD0)), s.locked = true;  // as Lot_FinishLoad
    g_clStep = "lot object load (vtable +0x24)";
    if (s.keepGate == 2) ClKeepLiveClear(s.id);
    g_clGate = s.keepGate, g_clGateLot = s.keepGate ? s.id : 0, g_rkMode = s.rsMode, g_rkLot = s.rsMode ? s.id : 0;
    s.tLoad = ClQpc();
    return true;
}
// 0xAB5130 moves an object each time it runs (V-660-41): what stood on the lot before a load with skipped records had its turn.
// The new ones are the entries from `before` on when the last old one is still at its place (appended); else EA's whole run.
static bool ClFixupNewOnly(int skipped, int before, DWORD last, const DWORD* v, int now) { return skipped > 0 && before > 0 && now >= before && v[before - 1] == last; }
static void ClFixupFrom(DWORD lot, int before) {
    const DWORD b = CL_RD(lot + 0x14);
    *(volatile DWORD*)(uintptr_t)(lot + 0x14) = b + (DWORD)before * 4;
    __try {
        CL_T0(CL_FIXUP, lot);
    } __finally {
        *(volatile DWORD*)(uintptr_t)(lot + 0x14) = b;
    }
}
// after the vtable call (s.r, s.flag, s.loadUs set): fix-up, names, scene add, deferred creators, cost timers
static void ClLayerPost(ClLayerState& s, DWORD* defer) {
    const DWORD lot = s.lot;
    const LONGLONG tTail = ClQpc();
    if (s.swapped) s.ea1 = *(const unsigned __int64*)(uintptr_t)(s.swapped + 0x50), g_clCost[7] = CL_RD(s.swapped + 0x58);
    g_clGate = 0, g_clGateLot = 0, g_rkMode = 0, g_rkLot = 0;
    if (s.keepGate == 2 && g_clVerbose) Log("clouded: keep-live lot=0x%016I64X live=%d dead=%ld", s.id, (int)ClKeepLiveGet(s.id, -1), g_clKeepDead);
    if (g_clTwinLinks) Log("clouded: twin-links dropped lot=0x%016I64X n=%d", s.id, g_clTwinLinks);
    if (g_clBesideRows) Log("clouded: beside-links lot=0x%016I64X handed=%d dropped=%d (it has a parent or the slot another object)", s.id, g_clBesideRows, g_clBesideDropped);
    s.ctxOk = g_clIo.ctx[0x14];
    if (s.flag && s.rsMode == 2) g_clStep = "transform fix-up (created only)", RkFixupMade(lot);  // §57: 0xAB5130 is not idempotent on live objects (V-660-41)
    else if (s.flag && ClFixupNewOnly(g_clBesideN, s.before, s.last, (const DWORD*)(uintptr_t)CL_RD(lot + 0x14), ClLotObjects(lot))) g_clStep = "transform fix-up (new only)", ClFixupFrom(lot, s.before);
    else if (s.flag) g_clStep = "transform fix-up", CL_T0(CL_FIXUP, lot);  // as EA's world load at 0xACE1B2
    g_clStep = "object names", s.ctxOk ? CL_T3(CL_NAMES, lot, g_clIo.ctx, (DWORD)s.id, (DWORD)(s.id >> 32)) : 0;
    g_clStep = "scene add", CL_T2(CL_SCENE, lot, 1, CL_RB(lot + 0xC1) == 0);
    if (s.def) {  // before the helper creators: EA's save load binds in its drain after every lot's slot (V-660-71)
        g_clStep = "save-load bind (host +0xEC / +0xF0)";
        // begin and end read now: the slot's pushes reallocate the vector (0x94FCE0 -> 0x6D3810 when full), so an end pointer taken
        // before is stale. 1209f sv-saveload: a fresh set's vector is empty (null), the old end-pointer delta read 0 rows on all 11
        // deferred lots (`bound 0 of 0`, docs/370 §189), the saved Mailbox / TrashcanOutside stayed NoScript and EnsureLotObjects made twins
        const DWORD b1 = CL_RD(s.script + 0x18), e1 = CL_RD(s.script + 0x1C), n1 = ClRowsIn(b1, e1);
        const int n = n1 > s.n0 ? (int)(n1 - s.n0) : 0;
        const DWORD r0 = b1 + s.n0 * 16;
        // docs/418 §9.1: a row of an object that the remap gave a fresh id binds that id; -1 (a remap failed unrecorded): no bind
        if (n && !(CL_VT(ClHost(), 0x3C) && (CL_T0(CL_VT(ClHost(), 0x3C), ClHost()) & 0xFF)) && ClRemapBindRows((ClRow*)(uintptr_t)r0, n) >= 0)
            g_clBoundB = ClBindRows((const ClRow*)(uintptr_t)r0, n, CL_RB(CL_STACK_ON) != 0, &kClBind, g_clBound, 8192, &g_clBoundN, &g_clBoundW), g_clBindRan = true;
        if (n1 > s.n0) CL_RD(s.script + 0x1C) = r0;  // rows consumed: the set dtor never sees them again
    }
    if (defer) *defer |= ClDeferLate(lot, *defer);  // §41.7: records adopt the layer copies by id (a failed load: fresh helpers, as vanilla)
    if (g_clCostOn) {
        g_clCost[1] = s.loadUs, g_clCost[2] = ClUs(g_clTBegin), g_clCost[3] = ClUs(g_clTEnd);
        g_clCost[4] = g_clCost[1] > g_clCost[2] + g_clCost[3] ? g_clCost[1] - g_clCost[2] - g_clCost[3] : 0;
        g_clCost[5] = ClUs(ClQpc() - tTail);
        g_clCost[6] = !s.swapped ? 0 : g_clCost[7] == 1 ? (DWORD)(s.ea1 - s.ea0) : ClUs((LONGLONG)(s.ea1 - s.ea0));  // mode 1: raw rdtsc ticks
    }
}
static void ClLayerTeardown(ClLayerState& s) {
    if (s.swapped) *(DWORD*)(uintptr_t)s.swapped = CL_CTX_VT, s.swapped = 0;  // EA's vtable back before the set (and the context) goes
    ClXctxRestore();  // a load that stopped before the context's end
    g_clGate = 0, g_clGateLot = 0, g_rkMode = 0, g_rkLot = 0;
    if (s.locked) LeaveCriticalSection((CRITICAL_SECTION*)(uintptr_t)(s.lot + 0xD0)), s.locked = false;
    if (s.table) ClQuiet(CL_TAB_DTOR, g_clIo.table), s.table = false;
    ClQuiet(CL_CTX_DTOR, g_clIo.ctx), ClQuiet(CL_SET_DTOR, g_clIo.set), ClQuiet(CL_RD_DTOR, g_clIo.rd);
    ClClose(s.pkg);
}
// the lot's object layer from the opened package in one call (the born page-in; the record-skip page-in with rsMode 2).
// Sim thread, caller guards faults.
// def: a save-load deferred row (docs/370 §10.1): the save's .nhd, script context in save-load mode, rows bound in ClLayerPost
static DWORD ClLayerRun(DWORD lot, ClU64 id, DWORD pkg, int keepGate, int rsMode, u8* ctxOk, int* err, DWORD* defer, bool def = false) {
    ClLayerState s = {};
    s.lot = lot, s.id = id, s.pkg = pkg, s.keepGate = keepGate, s.rsMode = rsMode, s.flag = 1, s.def = def;
    __try {
        if (ClLayerPre(s, false)) {
            s.r = CL_T4(CL_VT(lot, 0x24), lot, g_clIo.ctx, g_clIo.table, g_clIo.set, &s.flag);  // the slot: our thunk passes world-loaded lots to EA
            s.loadUs = ClUs(ClQpc() - s.tLoad);
            ClLayerPost(s, defer);
        }
    } __finally {
        ClLayerTeardown(s);
        *ctxOk = s.ctxOk, *err = s.err;
    }
    return s.r;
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
#include "clouded-offload.inl"  // docs/395 [Clouded] Offload: the file worker (flush, snapshot, prune, page check, prefetch)
static ClU64 g_clOlderIn;  // the lot whose last started load read an older page; its Done must not clear the mark
static bool g_clOlderOk;   // the create site is ours: a record of an object live elsewhere can be skipped, so an older page may load
#include "clouded-carry.inl"  // docs/1001 [Clouded] CarrySave: the record patch (pure) and the save-time carry
// the page file of a paged row, checked against its header (CRC, length, lot, generation, game, world, build); NULL = good
static const char* ClPageFile(ClU64 id, DWORD gen, DWORD seal, wchar_t* page) {
    wchar_t dir[MAX_PATH], name[40], hdr[MAX_PATH];
    if (!ClDir(dir)) return "no game folder (guid or world unknown)";
    ClPageName(name, 40, id, gen);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    const char* cached = NULL;  // docs/395: the worker's verdict for these inputs, both files unchanged since its read
    const int hit = CoCheckTake(id, gen, page, hdr, g_clGuid, ClWorldHash(), ClStamp(), &cached);
    const ClCopyJob cj = ClCopyOf(page, id, gen, g_clGuid, ClWorldHash(), ClStamp(), seal);
    // a good page must also be the one the row names; h = the checked header
    auto sealed = [&](const char* why, const u8* h) { return !why && ClOtherWrite(h, seal) ? CL_OTHER_WRITE : why; };
    // only a good verdict is trusted: a renewal can leave a damaged page's sizes and times on the new one
    if (hit && !cached && !g_coVerify) {
        u8* own = seal ? ClPageHdrRead(page) : NULL;
        const bool named = !seal || own;  // a header that cannot be read proves no match: the full check below
        const char* why = sealed(cached, own);
        free(own);
        if (named) return ClPageOrCopy(why, cj, page);
    }
    DWORD hn = 0, pn = 0, he = 0, pe = 0;
    const LONGLONG q0 = ClQpc();
    u8* h = ClReadAll(hdr, &hn, &he);
    u8* p = h ? ClReadAll(page, &pn, &pe) : NULL;
    const char* why = ClPageCheck(h, hn, p, pn, id, gen, g_clGuid, ClWorldHash(), ClStamp());
    const char* named = sealed(why, h);  // on the bytes just checked: no second read to fail
    free(h), free(p);
    if (hit && g_coVerify) g_coSt.simUs[CO_CHECK] += ClUs(ClQpc() - q0), g_coSt.simN[CO_CHECK]++;  // verify: the sim thread's own cost of the check the worker did
    if (hit && g_coVerify) CoVerLine("check", cached == why || (cached && why && !strcmp(cached, why)) ? 1 : 2, "lot=0x%016I64X gen=%lu worker=%s sim=%s", id, gen, cached ? cached : "good", why ? why : "good");
    const char* bad = ClPageOrCopy(named, cj, page);
    const bool hb = ClBusy(he, hdr), pb = ClBusy(pe, page);  // both, so each file has its own clock
    return bad && (hb || pb) ? CL_COPY_BUSY : bad;  // locked and no copy used: not damaged, not missing
}
// 0 = the lot holds the source's objects; -1..-8 refused (nothing loaded); -20 / -21 the load ran and did not give them.
// Every page-in code (page-out's -20..-29 are another set): -1 not live / no row, -2 busy, -3 no world or save being written,
// -4 source or page not readable, -5 lot not found (the row ends), -6 / -7 / -8 / -13 not ready, ask again, -20 load failed,
// -21 count differs, -24 saved script unbound, -30 CL_PI_LOTGONE: the lot left the world mid-load (row and page kept, no
// mark; a later ask that finds no lot gets -5), -50 another lot in flight (PageInSlice), -99 fault. ts3fixes adds -22, -23.
// Readers: ClRowEnds / ClDoneImpl / ClExportRc here; CloudedBorn.CbPageIn, CloudedSliced, CloudedSaveGuard (SgRepairEnd,
// SgPageInEnd, SgLoaded), CloudedSaveGuardCore (Partial, RepairRetry, the reason text).
// The source: the world file of the set, or for a CL_PAGED row its page file (docs/370 §75), checked by its header instead of
// the world file's size and time.
static int ClPageInImpl(ClU64 id);
static ClU64 ClSlInFlight();     // clouded-sliced-ops.inl: the lot that loads in slices, 0 = none
static bool ClSlRcUnread(ClU64 id);  // clouded-sliced-ops.inl: id finished its slices (a native flush), its rc waits for the managed Done
static bool ClOutOpen();         // a page-out between OutBegin and OutWrite / OutAbort
static int ClLoadNowOne(ClU64 id);
// One load at a time: both directions share g_clIo and the stream, so a load asked for from inside another one (a script its
// object create runs) or from inside a page-out's seed is refused, and the caller keeps it queued. g_clReq alone is not enough:
// the flight stays open until its last slice is in.
static bool ClPageInBusy() { return g_clReq || ClSlInFlight() || ClOutOpen(); }
// docs/370 §10.3: a deferred row reads g_clDefFrom (the .nhd snapshot once taken), a born row the world file of the set
static const wchar_t* ClPageFrom(bool def) { return def ? g_clDefFrom : g_clSrc; }
static void ClImpPageIn(DWORD lot, ClU64 id);  // docs/382 §8 [Clouded] ImposterVeto
static void ClImpDone(ClU64 id, bool clouded);
static void ClImpQuit();
#include "clouded-qtdiag.inl"  // docs/67 §49 [Clouded] QtDiag: quadtree insert counts per page-in (log only)
// docs/384 §13: prep (checks, open, g_clReq) and end (logs, rc) are shared by the one-call and the sliced page-in
struct ClPrep {
    DWORD lot, pkg, openUs;
    bool refill, paged, keeps, def;  // def: a save-load deferred row (docs/370 §10.1)
    DWORD swapGen, swapCount;        // the older page this load reads instead (docs/1074), 0 = the row's own source
};
// docs/1074: the source switch, one lot and one load. The row is never changed (no save, prune or undo sees it): the next
// page-in of any lot takes the switch first thing, so every way out of that load finds it gone. World quit drops it too.
struct ClSrcSwap { ClU64 id; DWORD gen, count; };
static ClSrcSwap g_clSwap;
enum { CL_ELSE_ROWS = 1024 };  // shortcut: a record past this stays as a copy, raise it if the log ever shows the cap
static ClU64 g_clElse[CL_ELSE_ROWS];  // saved ids this older-page load skipped: the object is live off the lot
static int g_clElseN;
// lots whose last older-page load could not tell everything that moved away (no object list, skip cap): the notice says so
static ClU64 g_clDoubt[16];  // a ring: the lot's check asks a few frames after its load
static int g_clDoubtAt;
static int ClDoubtTake(ClU64 lot) {
    int r = 0;
    for (int i = 0; i < 16; i++)
        if (g_clDoubt[i] == lot) g_clDoubt[i] = 0, r = 1;
    return r;
}
static void ClDoubtAdd(ClU64 lot) { ClDoubtTake(lot), g_clDoubt[g_clDoubtAt++ & 15] = lot; }
// docs/1074: a page's object ids, in "<page>.ids" (older builds do not look at it): an object that moved onto a lot re-clouded
// since the older page is not live, so only that lot's list tells.
struct ClIdsHdr {
    DWORD magic, count;  // 'ATLI'
    ClU64 lotId;
    DWORD gen, pkgCrc;  // the page it belongs to
    DWORD idsCrc, headerCrc;  // headerCrc: CRC-32 of the bytes before it
};
static const DWORD CL_IDS_MAGIC = 0x494C5441, CL_IDS_MAX = 8192;  // = CL_CLOUD_MAX
static BYTE g_clIdsBuf[sizeof(ClIdsHdr) + CL_IDS_MAX * sizeof(ClU64)];  // sim thread only
static ClU64* g_clNewer;  // sorted: ids on the lots re-clouded after the older page this load reads
static int g_clNewerN;
// count < 0 or over the cap = no list (unknown)
static bool ClIdsWrite(const wchar_t* page, ClU64 id, DWORD gen, DWORD pkgCrc, int count) {  // ids already in g_clIdsBuf
    wchar_t path[MAX_PATH];
    _snwprintf_s(path, MAX_PATH, _TRUNCATE, L"%s.ids", page);
    DeleteFileW(path);  // a reused generation must not keep an older list
    if (count < 0 || count > (int)CL_IDS_MAX) return false;
    const DWORD n = (DWORD)count * sizeof(ClU64);
    ClIdsHdr h = {CL_IDS_MAGIC, (DWORD)count, id, gen, pkgCrc, ClCrc32(g_clIdsBuf + sizeof h, n), 0};
    h.headerCrc = ClCrc32((const u8*)&h, offsetof(ClIdsHdr, headerCrc));
    memcpy(g_clIdsBuf, &h, sizeof h);
    return ClWriteAll(path, g_clIdsBuf, sizeof h + n);
}
// the ids of one page appended to g_clNewer; false = missing or damaged
static bool ClIdsAdd(const wchar_t* page, ClU64 id, DWORD gen) {
    wchar_t path[MAX_PATH];
    _snwprintf_s(path, MAX_PATH, _TRUNCATE, L"%s.ids", page);
    DWORD len = 0, hn = 0;
    u8* p = ClReadAll(path, &len);
    _snwprintf_s(path, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    u8* ph = ClReadAll(path, &hn);
    const ClIdsHdr* h = (const ClIdsHdr*)p;
    bool ok = p && ph && hn == sizeof(ClPageHdr) && len >= sizeof *h && h->magic == CL_IDS_MAGIC && h->count <= CL_IDS_MAX &&
              len == sizeof *h + h->count * sizeof(ClU64) && h->lotId == id && h->gen == gen && h->pkgCrc == ((const ClPageHdr*)ph)->pkgCrc &&
              h->headerCrc == ClCrc32(p, offsetof(ClIdsHdr, headerCrc)) && h->idsCrc == ClCrc32(p + sizeof *h, len - sizeof *h);
    ClU64* q = ok ? (ClU64*)realloc(g_clNewer, (g_clNewerN + h->count + 1) * sizeof(ClU64)) : NULL;
    if (q) memcpy(q + g_clNewerN, p + sizeof *h, h->count * sizeof(ClU64)), g_clNewer = q, g_clNewerN += h->count;
    free(p), free(ph);
    return q != NULL;
}
static int ClIdCmp(const void* a, const void* b) {
    const ClU64 x = *(const ClU64*)a, y = *(const ClU64*)b;
    return x < y ? -1 : x > y;
}
static ClU64 ClPageTime(const wchar_t* page) {  // 0 = not there
    WIN32_FILE_ATTRIBUTE_DATA a;
    if (!GetFileAttributesExW(page, GetFileExInfoStandard, &a)) return 0;
    return a.ftLastWriteTime.dwLowDateTime | (ClU64)a.ftLastWriteTime.dwHighDateTime << 32;
}
static ClU64 ClPageOrCopyTime(const wchar_t* page) {  // a lost page is read from its copy, which keeps its time (ClSameTime)
    const ClU64 t = ClPageTime(page);
    if (t) return t;
    wchar_t copy[MAX_PATH];
    ClCopyName(page, copy);
    return ClPageTime(copy);
}
// Order: generations count per lot and the sim clock goes back with an older save, so the page files' last write time (a page
// is written once) says which page came later. Another lot's ids count only if its page was written after the older one.
// mutant: ["an unknown object list is not said", "ClDoubtAdd(self), Log(", "Log("]
// mutant: ["a list older than the older page counts", "if (t && t <= t0) before++;", "if (t && t <= t0 - t0) before++;"]
// mutant: ["a lost older page has no time", "const ClU64 t0 = ClPageOrCopyTime(page);", "const ClU64 t0 = ClPageTime(page);"]
// mutant: ["a lost newer page has no time", "const ClU64 t = ClPageOrCopyTime(page);", "const ClU64 t = ClPageTime(page);"]
// mutant: ["the object list outlives its page", "wcscpy_s(f + wcslen(f) - 4, 5, L\".ids\"), DeleteFileW(f);", ";"]
static void ClNewerBuild(ClU64 self, DWORD olderGen) {
    g_clNewerN = 0;
    wchar_t dir[MAX_PATH], name[40], page[MAX_PATH];
    if (!olderGen || !ClDir(dir)) return;
    ClDoubtTake(self);
    ClPageName(name, 40, self, olderGen);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
    const ClU64 t0 = ClPageOrCopyTime(page);
    int before = 0;
    for (int i = 0; i < g_clSetN; i++) {
        const ClLot& r = g_clSet[i];
        if (r.id == self || !(r.flags & CL_PAGED) || (r.defer & CL_SLDEF)) continue;  // deferred: its id line (ClElseSkip)
        ClPageName(name, 40, r.id, r.gen);
        _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
        const ClU64 t = ClPageOrCopyTime(page);
        if (t && t <= t0) before++;
        else if (!t || !ClIdsAdd(page, r.id, r.gen))
            ClDoubtAdd(self), Log("clouded: older page lot=0x%016I64X: object list of lot=0x%016I64X gen=%lu unknown, what moved there may load twice", self, r.id, r.gen);
    }
    if (g_clNewerN) qsort(g_clNewer, g_clNewerN, sizeof(ClU64), ClIdCmp);
    Log("clouded: older page lot=0x%016I64X: %d object ids on lots re-clouded since, %d lot(s) clouded before this page not counted", self, g_clNewerN, before);
}
// The first of a lot's saved ids that still has a script handle and no object (destroyed, handle not yet drained); 0 = none.
// Loaded now, bind would refuse it and the loader destroys the fresh object. A live object with the id never waits.
static ClU64 ClHandleLeft(const ClU64* ids, int n, const ClBindOps* o) {
    for (int i = 0; i < n; i++)
        if (o->held((DWORD)ids[i], (DWORD)(ids[i] >> 32)) && !o->find((DWORD)ids[i], (DWORD)(ids[i] >> 32))) return ids[i];
    return 0;
}
static const DWORD CL_HANDLE_WAIT_MS = 5000;  // then one ERROR line; the lot stays out until the handle goes
static ClU64 g_clHandleLot;
static DWORD g_clHandleT0;  // 0 = told
// -8: the worker still holds the lot's file after a drain that timed out. Nothing is loaded, the row stays, ts3fixes asks again.
static int ClPageInPrep(ClU64 id, ClPrep& p) {
    const DWORD pre = g_clPreId == id ? g_clPreN : 0;  // one page-in only
    g_clPreId = 0, g_clPreN = 0;
    // mutant: ["the switch outlives its load", "g_clSwap = ClSrcSwap{};  // taken", ""]
    const ClSrcSwap sw = g_clSwap.id == id ? g_clSwap : ClSrcSwap{};
    g_clSwap = ClSrcSwap{};  // taken
    const int k = ClFind(g_clSet, g_clSetN, id);
    if (!g_clLive || k < 0) return -1;
    if (ClPageInBusy()) return -2;
    if (g_clSet[k].defer & CL_UNBOUND) return -24;
    const DWORD wm = ClWorld();
    const bool def = (g_clSet[k].defer & CL_SLDEF) != 0;  // docs/370 §10.1: deferred on a save load
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || (!CL_RB(wm + 0x41) && !(def && g_clInLoad))) return -3;
    if (CL_RB(wm + 0x45)) return -3;  // a save is being written
    // before refill / paged: the hold may swap a born row for the newest page's, or must keep its world-file load waiting
    if (!def && !sw.id && ClStaleHold(id)) return -8;  // the newest page is locked: only this lot waits, ts3fixes asks again
    const bool refill = !def && (g_clSet[k].flags & CL_REFILL) != 0, paged = !def && (g_clSet[k].flags & CL_PAGED) != 0;
    // docs/395: a deferred row reads the snapshot (wait for its copy); a page file may still be held for its flush (EA's open
    // must not meet the worker's write handle)
    if (def && g_coSnapLeft > 0) {
        if (!CoDrain("deferred page-in", true) && g_coSnapLeft > 0 && !g_clInLoad) return -8;  // load-now: its reader is gone after the load
    } else if (def) CoPoll();  // a finished copy not applied yet sets g_clDefFrom now
    if (paged && !CoPageReady(id)) return -8;
    const wchar_t* from = ClPageFrom(def);
    wchar_t page[MAX_PATH];
    const LONGLONG tOpen = ClQpc();  // docs/384 §7: page check (read, CRC) + package open
    if (g_clCostOn) memset(g_clCost, 0, sizeof g_clCost);
    if (paged) {
        const char* bad = ClPageFile(id, sw.id ? sw.gen : g_clSet[k].gen, sw.id ? 0 : g_clSet[k].seal, page);  // an older page is not the row's write: no stamp to match
        if (bad == CL_COPY_BUSY) return -8;  // locked page or copy: the row stays, ts3fixes asks again
        if (bad) {
            Log("clouded: recloud page-refused lot=0x%016I64X gen=%lu: %s", id, sw.id ? sw.gen : g_clSet[k].gen, bad);
            return -4;
        }
    } else {
        ClU64 size = 0, time = 0;
        // a deferred lot's .nhd must be the file the load read (I-712-2: the working copy changes only at a save)
        if (!from[0] || !ClStat(from, &size, &time) || (!refill && (def ? size != g_clDefSize || time != g_clDefTime : size != g_clSrcSize || time != g_clSrcTime))) return -4;
        if (def && (CL_RB(CL_BIND_OFF) || !ClHost())) return -13;  // the drain's own gates (0x94EFD5)
        HANDLE fh = CreateFileW(from, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);  // a sharing violation is ours to name
        if (fh == INVALID_HANDLE_VALUE) {
            Log("clouded: born source-open lot=0x%016I64X error %lu %S", id, GetLastError(), ClRel(from));
            return -4;
        }
        CloseHandle(fh);
    }
    // g_clBesideOn: Steam only by default, EA 1.69 loads as before. Not in load-now: no script tick comes there
    const int dk = def && g_clBesideOn && !g_clInLoad ? ClFind(g_clDefList, g_clDefListN, id) : -1;
    if (dk >= 0 && g_clDefCnt[dk] > 0 && g_clDefIdV) {
        if (const ClU64 held = ClHandleLeft(g_clDefIdV + g_clDefOff[dk], g_clDefCnt[dk], &kClBind)) {
            if (g_clHandleLot != id) g_clHandleLot = id, g_clHandleT0 = GetTickCount() | 1;
            else if (g_clHandleT0 && GetTickCount() - g_clHandleT0 >= CL_HANDLE_WAIT_MS) {
                Log("clouded: ERROR saveload page-in lot=0x%016I64X waits: the script of destroyed object 0x%016I64X is still held after %lu ms", id, held, CL_HANDLE_WAIT_MS);
                g_clHandleT0 = 0;
            }
            return -8;
        }
        if (g_clHandleLot == id) g_clHandleLot = 0;
    }
    const DWORD lot = ClFindLot(id);
    if (!lot || !CL_RD(lot + 0x2D0)) return -5;
    const bool keeps = (g_clSet[k].flags & CL_KEEPS) != 0;
    const int rck = keeps && paged ? ClRckKept(id) : -1;  // §217.6: a keep re-cloud names its kept count (the census count skips no-content objects)
    const int before = ClLotObjects(lot);
    const int kept = keeps && before > 0 ? (rck >= 0 ? rck : ClKeptOn(lot, id)) : 0;  // §56.5: identity count, never row count minus cloud list; §217.6 re-cloud: its own kept count (merge 1208z)
    if (before < kept || !ClBeforeOk(before - kept, ClHintBeside(pre, kept))) {  // objects of another source on the lot: stays born, flagged foreign
        if (ClB7First(id)) Log("clouded: born before-objects lot=0x%016I64X before=%d kept=%d hint=%lu foreign=%d: -7", id, before, kept, pre, (g_clSet[k].flags & CL_FOREIGN) ? 1 : 0);
        return -7;
    }
    const int older = !sw.id && paged ? ClOlderRow(g_clSet[k]) : 0;
    if (older < 0) return -8;  // the older mark is busy: asked again, never loaded unfiltered
    const DWORD pkg = ClOpen(paged ? page : from);
    if (pkg && paged) InterlockedIncrement(&g_clPagesR), ClOpenOk(page);
    if (!pkg) return ClOpenFail(paged ? page : NULL);
    ClImpPageIn(lot, id);  // the veto is lifted before any object loads
    p.openUs = ClUs(ClQpc() - tOpen);
    p.lot = lot, p.pkg = pkg, p.refill = refill, p.paged = paged, p.keeps = keeps, p.def = def;
    p.swapGen = sw.id ? sw.gen : 0, p.swapCount = sw.count;
    const bool behind = older > 0;  // stale restore of a page behind the newest
    g_clOlderIn = sw.id || behind ? id : 0, g_clElseN = 0;
    ClNewerBuild(id, behind ? g_clSet[k].gen : p.swapGen);
    ClQtBegin(id);
    g_clReq = id;
    g_clBsN = 0, g_clBsRow = def ? -4 : paged ? -3 : refill ? -2 : 0;  // §64.5: only a plain born row has the world load's stream indexes; -4: save indexes, bound here
    g_clBoundN = 0, g_clBoundB = 0, g_clBoundW = 0, g_clBindRan = false;
    return 0;
}
static DWORD* ClRowDefer(ClU64 id) {  // the row is found again at the end: a sliced page-in spans frames
    const int k = ClFind(g_clSet, g_clSetN, id);
    return k < 0 ? NULL : &g_clSet[k].defer;
}
static DWORD ClDeferRowOn(int dk);
static int ClLoadNowRc(int rc, DWORD objects, int bound, int rows);
// Is a deferred lot what its save holds? By the object ids the save wrote for it (every object of the lot's vector: random, kept and
// foreign-owned ones too), never by the managed row count, which leaves those out (sv-workday-resave 12-14: 2 against 3).
// 1 = the same set, 0 = one is missing or one is there too many, -1 = the list has no complete id line for it.
static int ClDeferWhole(ClU64 id, int after) {
    const int k = ClFind(g_clDefList, g_clDefListN, id);
    if (k < 0 || g_clDefCnt[k] < 0) return -1;
    const DWORD on = ClDeferRowOn(k);
    const bool whole = after == g_clDefCnt[k] && on == (DWORD)after;
    if (!whole) Log("clouded: saveload ids-differ lot=0x%016I64X saved %d, of them on the lot %lu, objects on the lot %d", id, g_clDefCnt[k], on, after);
    return whole;
}
static int ClPageInEnd(ClU64 id, const ClPrep& p, DWORD r, u8 ctxOk, int err) {
    const int k = ClFind(g_clSet, g_clSetN, id);
    const DWORD vanilla = p.swapGen ? p.swapCount : k < 0 ? 0 : g_clSet[k].count, gen = p.swapGen ? p.swapGen : k < 0 ? 0 : g_clSet[k].gen;
    const bool refill = p.refill, paged = p.paged;
    const int after = ClLotObjects(p.lot);
    if (g_clCostOn) {
        g_clCost[0] += p.openUs, g_clCost[8] = (DWORD)after;
        Log("clouded: pagein-cost-native lot=0x%016I64X %s open-us=%lu load-us=%lu begin-us=%lu drain-us=%lu create-us=%lu names-scene-us=%lu ea-script=%lu%s objects=%d",
            id, paged ? "page" : p.def ? "save" : "world", g_clCost[0], g_clCost[1], g_clCost[2], g_clCost[3], g_clCost[4], g_clCost[5], g_clCost[6], g_clCost[7] == 1 ? "tsc" : "us", after);
    }
    if (g_clVerbose || err || paged || p.def) Log("clouded: in lot=0x%016I64X io %d load 0x%X ctx %d objects %d (vanilla %lu%s)%s", id, err, r & 0xFF, ctxOk, after, vanilla, refill ? ", refill" : p.def ? ", at save" : "", paged ? " from its page" : "");
    if (p.def) Log("clouded: saveload in lot=0x%016I64X bound %d of %d save indexes", id, g_clBoundB, g_clBoundW);
    if (paged) Log("clouded: recloud page-read lot=0x%016I64X gen=%lu page files read %ld written %ld", id, gen, (long)g_clPagesR, (long)g_clPagesW);
    if (err) return err;
    if (!(r & 1) || !ctxOk) return -20;
    const int ids = p.def ? ClDeferWhole(id, after) : -1;
    const int in = refill || (k >= 0 && (ids < 0 ? after + g_clElseN == (int)vanilla : ids == 1)) ? 0 : -21;
    // every deferred page-in (one call, sliced, load-now): not in while a saved script is missing, the row and its save copy stay
    const int rc = p.def ? ClLoadNowRc(in, vanilla, g_clBoundB, g_clBoundW) : in;
    if (rc == -24 && k >= 0) {
        g_clSet[k].defer |= CL_UNBOUND;
        Log("clouded: ERROR saveload page-in lot=0x%016I64X bound %d of %d save indexes: a saved script is missing, the lot counts as out and is not loaded again", id, g_clBoundB, g_clBoundW);
    }
    return rc;
}
static int ClPageInBody(ClU64 id) {
    ClPrep p = {};
    const int pr = ClPageInPrep(id, p);
    if (pr) return pr;
    u8 ctxOk = 0;
    int err = 0;
    const DWORD r = ClLayerRun(p.lot, id, p.pkg, p.keeps ? 2 : 0, 0, &ctxOk, &err, ClRowDefer(id), p.def);
    return ClPageInEnd(id, p, r, ctxOk, err);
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
// -7: stays born, flagged foreign. ClRowEnds says which other end takes it out of the set.
// Does the row end with this result? Only for a page-in that is in (0, or -21 with objects: the check decides) and a lot that is gone.
// -20 / -99 with objects on the lot is a partial load: the row stays, else ClPrunePages drops the page that still holds the rest.
static const int CL_PI_LOTGONE = -30;
static bool ClRowEnds(int rc, int objects) { return rc != CL_PI_LOTGONE && (rc == 0 || objects < 0 || (rc == -21 && objects > 0)); }
static int ClDoneImpl(ClU64 id, int rc, int censusOk) {
    if (ClSlInFlight() == id) {  // its slices are not through: the row and the busy mark stay
        Log("clouded: ERROR done refused lot=0x%016I64X rc=%d: it still loads in slices", id, rc);
        return -1;
    }
    if (rc == -2 && g_clReq == id && g_clInPageIn == id) {  // a nested page-in of the lot that loads: only the running load's own Done ends it
        Log("clouded: nested page-in refused lot=0x%016I64X: its load still runs", id);
        return -1;
    }
    if (rc == -99 && g_clInPageIn == id) g_clInPageIn = 0;  // a fault left it set: a later -2 must free g_clReq again
    const int k = ClFind(g_clSet, g_clSetN, id);
    if (g_clReq == id) g_clReq = 0;  // a refused page-in of another lot leaves the running one its mark
    ClQtDone(id);
    CoPageInDone();  // docs/395: apply finished jobs; the summary line after the first 8 page-ins, then every 16th
    if (k < 0) return -1;
    const DWORD lot = ClFindLot(id);
    const int now = lot ? ClLotObjects(lot) : -1;
    const DWORD vanilla = g_clSet[k].count, defer = g_clSet[k].defer;
    if (rc == -7) {
        if (!(g_clSet[k].flags & CL_FOREIGN)) Log("clouded: born foreign-objects lot=0x%016I64X objects=%d: stays born", id, now);
        g_clSet[k].flags |= CL_FOREIGN;
        return now;
    }
    // lot-source-keep-1227: these come before the source is read and never mark: -1 (clouding not live), -2 / -8 (busy, not ready),
    // -3 (save being written, no world), -5 (lot not found), -13 (load gates not ready). -7 does too, but the lot then holds
    // objects of another source: marked. -21 with objects is in (ts3fixes' short check decides)
    if (rc != 0 && rc != -1 && rc != -2 && rc != -3 && rc != -5 && rc != -8 && rc != -13 && rc != CL_PI_LOTGONE && !(rc == -21 && now > 0)) ClBadSet(id, true);
    const bool refill = (g_clSet[k].flags & CL_REFILL) != 0;
    // in from its own page, not from a save's content: a whole verdict on this load is proof, so it may clear an earlier mark
    // mutant: ["an older page clears the damaged mark", "!refill && g_clOlderIn != id) ClBadProve(id);", "!refill) ClBadProve(id);"]
    if ((rc == 0 || (rc == -21 && now > 0)) && !(defer & CL_SLDEF) && !refill && g_clOlderIn != id) ClBadProve(id);
    const bool ends = ClRowEnds(rc, now);
    if (ends && (g_clSet[k].defer & CL_SLDEF)) g_clDefN--, ClDeferUnreserve(id);
    if (ends) g_clSet[k] = g_clSet[--g_clSetN], g_clGen++, ClRckClear(id);  // §217.6: the keep ids go with the row
    ClLqPub(g_clSet, g_clSetN);
    ClImpDone(id, !ends);
    InterlockedIncrement(rc == 0 ? &ts3native_clouded.pagedIn : &ts3native_clouded.pageFail);
    if (rc == 0 && refill) InterlockedIncrement(&ts3native_clouded.refills);
    ClTwin tw[CL_TWIN_MAX];
    for (int i = 0, n = ClTwinTake(id, tw, CL_TWIN_MAX); i < n; i++)  // §219.8 (Verbose only: the table stays empty otherwise)
        Log("clouded: twin lot=0x%016I64X id=0x%016I64X class=0x%08X fresh=0x%016I64X tail=%s", id, tw[i].id, tw[i].vt, tw[i].fresh,
            tw[i].tail ? "destroyed" : g_clTwinHook ? "kept" : "unhooked");
    Log("clouded: born pagein-native lot=0x%016I64X rc=%d objects=%d vanilla=%lu census=%s%s defer=0x%X left=%d", id, rc, now, vanilla, censusOk ? "ok" : "differs",
        refill ? " refill (world file changed: counts recorded anew)" : "", defer, g_clSetN);
    return now;
}
static int ClExportRc(int done, int rc) { return done < 0 ? -1 : rc == -8 || rc == -24 ? rc : 0; }
static int __cdecl ClExportPageIn(DWORD lo, DWORD hi) {  // Atlas / any caller: page-in and record it (no census check)
    const ClU64 id = lo | (ClU64)hi << 32;
    int rc = 0;
    CL_GUARDED(ClExportRc(ClDoneImpl(id, rc = ClLoadNowOne(id), 1), rc))  // a fault inside still reaches Done, which frees g_clReq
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
static bool ClOutOpen() { return g_clOut.pkg != 0; }
// the paged generations the manifests name, parsed again only when the born.* listing changes: a parse per OutBegin cost
// 5 ms (20 manifests) to 250 ms (500) on the sim thread. Sim thread only
struct ClNamed {
    ClU64 id;
    DWORD gen;
};
static ClNamed* g_clNamed;
static int g_clNamedN;
static DWORD g_clNamedSig;  // 0 = parse again
static DWORD g_clNamedLogged;  // the listing whose skipped manifests were logged
static DWORD ClBornSig(const wchar_t* dir) {
    wchar_t pat[MAX_PATH], line[MAX_PATH];
    WIN32_FIND_DATAW d;
    DWORD sig = CoNameHash(2166136261u, dir);
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.*", dir);
    HANDLE h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            ClU64 t = 0;
            if (!ClNameTicks(d.cFileName, &t, true)) continue;
            _snwprintf_s(line, MAX_PATH, _TRUNCATE, L"%s %lu %lu %lu", d.cFileName, d.nFileSizeLow, d.ftLastWriteTime.dwHighDateTime, d.ftLastWriteTime.dwLowDateTime);
            sig = CoNameHash(sig, line);
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    return sig ? sig : 1;
}
static DWORD ClNamedNext(const wchar_t* dir, ClU64 id, DWORD gen) {  // gen raised past every one a manifest names for the lot
    const DWORD sig = ClBornSig(dir);
    if (sig != g_clNamedSig) {
        ClLot* rows = NULL;
        int unread = 0, unparsed = 0;
        const int rn = ClNamedRows(dir, NULL, 0, &rows, &unread, &unparsed);  // an unreadable manifest hides only its own rows
        if ((unread || unparsed) && sig != g_clNamedLogged) {
            g_clNamedLogged = sig;
            Log("clouded: recloud manifests skipped by the generation guard: %d unreadable, %d unparsable", unread, unparsed);
        }
        free(g_clNamed), g_clNamedN = 0;
        g_clNamed = rn > 0 ? (ClNamed*)malloc(rn * sizeof(ClNamed)) : NULL;
        for (int i = 0; i < rn && g_clNamed; i++) {
            if (!(rows[i].flags & CL_PAGED)) continue;
            int k = 0;
            while (k < g_clNamedN && g_clNamed[k].id != rows[i].id) k++;
            if (k == g_clNamedN) g_clNamed[g_clNamedN].id = rows[i].id, g_clNamed[g_clNamedN++].gen = rows[i].gen;
            else if (rows[i].gen > g_clNamed[k].gen) g_clNamed[k].gen = rows[i].gen;
        }
        free(rows);
        g_clNamedSig = rn < 0 || (rn > 0 && !g_clNamed) || unread ? 0 : sig;  // a partial answer is not kept
    }
    for (int k = 0; k < g_clNamedN && gen; k++)
        if (g_clNamed[k].id == id && g_clNamed[k].gen >= gen) gen = g_clNamed[k].gen + 1;
    return gen;
}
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
    DWORD gen = ClNamedNext(dir, id, ClNextGen(id, ptrs, n));  // a manifest can name a page that is gone: that generation stays its own
    for (; gen; gen++) {  // PageCopy: a copy can outlive its page, and that generation is taken
        wchar_t name[40], copy[MAX_PATH];
        ClPageName(name, 40, id, gen);
        _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
        ClCopyName(pat, copy);
        if (GetFileAttributesW(copy) == INVALID_FILE_ATTRIBUTES) break;
    }
    return gen;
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
    ClRhArmBegin();  // docs/1003: an arm belongs to one cycle
    if (!g_clLive || g_clOut.pkg) return -1;
    if (g_clOwed) return -2;  // no list is written now: a lot clouded here would be in none
    if (g_clCopyPending) return -8;  // PageCopy: a late renewal must not meet a new page of its lot; ts3fixes asks again
    const DWORD wm = ClWorld();
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || !CL_RB(wm + 0x41) || CL_RB(wm + 0x45)) return -2;  // no world, or a save is being written
    const DWORD lot = ClFindLot(id);
    if (!lot) return -3;
    if (!CL_RD(lot + 0x2D0)) return -4;  // no object layer
    if (ClLotObjects(lot) <= 0) return -5;
    wchar_t dir[MAX_PATH], name[40];
    if (!ClDir(dir)) return -6;
    if (ClBad(dir, id)) return -7;  // lot-source-keep-1227: it stays loaded, so its loss never goes into a new page
    if (g_clReq || ClFind(g_clSet, g_clSetN, id) >= 0 || g_clSetN >= CL_MAX) return -7;  // a page-in in flight, already clouded, or the set is full
    // docs/395: a prune runs on the live rows of its post; a page written after it must not meet it
    if (g_coPruneLeft > 0 && !CoDrain("page-out", true) && g_coPruneLeft > 0) return -8;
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
// EA's lot save and table save AND every write into ctx+0x14; their return value is ignored by EA too (docs/51 V-827-6), so it is
// only logged. 0 = a write failed: the page is never used. Runs before the row and the header; the caller drops the lot only on 0.
static int ClOutCtx(u8 ctxOk, ClU64 id, const wchar_t* temp, DWORD r) {
    if (ctxOk) return 0;
    Log("clouded: recloud out-fail lot=0x%016I64X EA's save context reports a failed write (save 0x%X ctx 0): page refused, lot untouched", id, r & 0xFF);
    DeleteFileW(temp);
    return -21;
}
// -29 the temp page was not read back (no memory, read error): try again. 16 MB and more stays -21 (no CRC streaming).
static int ClOutReadRc(const u8* p, DWORD err, const wchar_t* path) {
    ClU64 sz = 0, t = 0;
    return !p && err && ClStat(path, &sz, &t) && sz < 0x1000000 ? -29 : 0;
}
// 0 ok; -1 no page-out open; -20 EA's script save cycle did not end; -99 fault; other < 0 failed (page file deleted, row untouched)
static int ClOutWriteImpl(int count, DWORD census, int same) {
    const bool rhKeeps = ClRhArmTake(g_clOut.id);  // docs/1003: armed for this lot (op 16); taken before any return
    if (g_clOut.stage != 1) return -1;
    const ClU64 id = g_clOut.id;
    const DWORD lot = g_clOut.lot;
    if (ClFindLotWalk(id) != lot) return ClOutAbortImpl(), -25;  // the lot left the world tree since OutBegin (a walk, never the memo)
    const bool rckKeeps = (same & 2) != 0;  // §217.6: a keep re-cloud (RcKeep ids named)
    const bool keeps = rhKeeps || rckKeeps;  // merge 1212: either keep path makes a CL_KEEPS page row
    if (rckKeeps && !ClRckOutOk(g_clRckOn && g_clKeepOn, ClRckCount(id), ClRckKept(id))) {
        Log("clouded: recloud keep refused lot=0x%016I64X gate %d ids %d kept %d (lot untouched)", id, g_clRckOn ? 1 : 0, ClRckCount(id), ClRckKept(id));
        return ClOutAbortImpl(), -26;
    }
    same &= 1;
    const int listed = ClOmitCount(id);
    if (listed && (!keeps || !g_clOmitOn)) {
        Log("clouded: recloud omit refused lot=0x%016I64X ids %d hook %d keep %d (lot untouched)", id, listed, g_clOmitOn ? 1 : 0, keeps ? 1 : 0);
        return ClOutAbortImpl(), -27;
    }
    int inVector = 0;
    for (int i = 0, n = listed ? ClLotObjects(lot) : 0; i < n; i++) {
        const DWORD o = CL_RD(CL_RD(lot + 0x14) + (DWORD)i * 4);
        inVector += ClOmits(id, CL_RD(o + 8) | (ClU64)CL_RD(o + 0xC) << 32);
    }
    const u8 had75 = CL_RB(lot + 0x75);
    DWORD r = 0;
    u8 ctxOk = 0;
    LONGLONG tq[6] = { ClQpc() };  // recloud-write line: lot save, table save, teardown, read-back + CRC, rename + header, rest
    bool cycleOpen = true, wrote = false;
    __try {
        CL_RB(lot + 0x75) = 0;  // no group record in a page (docs/016 §6.4): EA writes it only when lot+0x75 is set
        g_clStep = "recloud lot object save (vtable +0x28)";
        const DWORD slot = CL_VT(lot, 0x28);
        if (slot != CL_LOT_SAVE) Log("clouded: recloud lot vtable +0x28 is 0x%08X, not 0x%08X (another module's hook; called as it is)", slot, CL_LOT_SAVE);
        g_clOmitted = 0, g_clOmitLot = listed ? id : 0;
        r = CL_T3(slot, lot, g_clOut.ctx, g_clOut.table_, g_clOut.set);
        tq[1] = ClQpc();
        g_clOmitLot = 0;
        CL_RB(lot + 0x75) = had75;
        cycleOpen = CL_RB(g_clOut.script + 0x41) != 0;
        g_clStep = "recloud resource table save", CL_T5(CL_TAB_SAVE, g_clOut.table_, g_clOut.ctx, CL_TABLE_GROUP, (DWORD)id, (DWORD)(id >> 32), 0);
        ctxOk = g_clOut.ctx[0x14];
        tq[2] = ClQpc();
        wrote = true;
    } __finally {  // also when a fault unwinds through here
        g_clOmitLot = 0;
        CL_RB(lot + 0x75) = had75;
        ClOutTear(wrote);
        if (!wrote) DeleteFileW(g_clOut.temp);
    }
    tq[3] = ClQpc();
    if (cycleOpen) {
        Log("clouded: recloud out-fail lot=0x%016I64X EA's script save cycle did not end (ended by teardown)", id);
        DeleteFileW(g_clOut.temp);
        return -20;
    }
    if (const int cr = ClOutCtx(ctxOk, id, g_clOut.temp, r)) return cr;
    if (listed) Log("clouded: recloud omit lot=0x%016I64X ids=%d on-lot=%d left-out=%d", id, listed, inVector, g_clOmitted);
    if (!ClOmitOk(listed, g_clOmitOn, inVector, g_clOmitted)) {  // a kept hull or gangway record is in the file: never used
        DeleteFileW(g_clOut.temp);
        return -28;
    }
    DWORD len = 0, objs = 0, script = 0, err = 0;
    u8* p = ClReadAll(g_clOut.temp, &len, &err);
    if (const int rr = ClOutReadRc(p, err, g_clOut.temp)) {
        Log("clouded: recloud out-fail lot=0x%016I64X page not read back (error %lu), try again", id, err);
        DeleteFileW(g_clOut.temp);
        return rr;
    }
    const int entries = p ? ClDbpf(p, len, CL_T_OBJECTS, id, &objs) : -1;
    if (p) ClDbpf(p, len, CL_T_SCRIPT, 1, &script);
    const DWORD crc = p ? ClCrc32(p, len) : 0;
    free(p);
    tq[4] = ClQpc();
    const char* bad = entries < 0 || !objs || !script ? "not a complete package" : g_clSetN >= CL_MAX ? "set full" : NULL;  // Atlas OutWrite's check
    if (bad) {
        Log("clouded: recloud out-fail lot=0x%016I64X %s (save 0x%X ctx %d, %d resources, object list %lu bytes, script stream %lu bytes)", id, bad, r & 0xFF, ctxOk, entries, objs, script);
        DeleteFileW(g_clOut.temp);
        return -21;
    }
    if (!MoveHeld(g_clOut.temp, g_clOut.page, CoFlushOn() ? 0 : MOVEFILE_WRITE_THROUGH)) {  // docs/395: the worker flushes it (below)
        Log("clouded: recloud out-fail lot=0x%016I64X rename error %lu", id, GetLastError());
        DeleteFileW(g_clOut.temp);
        return -22;
    }
    ClPageHdr h;
    memset(&h, 0, sizeof h);
    h.lotId = id, h.generation = g_clOut.gen, h.worldHash = ClWorldHash(), h.gameGuid = g_clGuid, h.simTicks = g_clTicks, h.linkStamp = ClStamp();
    h.pkgLength = len, h.pkgCrc = crc, h.objectCount = (DWORD)count, h.censusHash = census;
    ClLot& row = g_clSet[g_clSetN];  // not published before g_clSetN++
    if (!ClPagedRowPut(g_clOut.page, &h, keeps, &row)) {
        Log("clouded: recloud out-fail lot=0x%016I64X header not written (%lu)", id, GetLastError());
        DeleteFileW(g_clOut.page);
        return -23;
    }
    tq[5] = ClQpc();
    // before the row: a page whose row is valid has its list, or none (unknown). Read off the lot, which is still loaded.
    const int onLot = ClLotObjectsInto(lot, (ClU64*)(g_clIdsBuf + sizeof(ClIdsHdr)), CL_IDS_MAX);
    if (!ClIdsWrite(g_clOut.page, id, g_clOut.gen, crc, onLot))
        Log("clouded: recloud lot=0x%016I64X object list not written (%d objects, %lu)", id, onLot, GetLastError());
    if (CoFlushOn()) g_coPageFor = g_clOut.page, g_coPageId = id, CoPostFlush(g_clOut.page, NULL, 0), g_coPageFor = NULL;  // docs/395: the page's flush
    CoPostCheck(id, g_clOut.gen, false);  // docs/395: its check before its page-in (FIFO: after the flush)
    ClCopyNewPage(ClCopyOf(g_clOut.page, id, g_clOut.gen, g_clGuid, ClWorldHash(), ClStamp(), h.headerCrc));  // [Clouded] PageCopy
    // docs/370 §75.10 (RC1c, exactness): every re-clouded lot is a page row; same=1 is never honoured, even from an older managed
    // build, because the id:class census behind it cannot see a moved or state-changed object (the world file would refill it).
    // shortcut: CL_SAME plumbing stays (rows, ClSaveRow, selftest), unused; delete it if no exact page == world-file compare comes.
    const bool sameOk = false;
    if (same) Log("clouded: recloud same ignored lot=0x%016I64X: every re-clouded lot is a page row (exact rule)", id);
    row.defer = sameOk ? CL_SAME : 0;
    g_clSetN++, g_clGen++;
    ClLqPub(g_clSet, g_clSetN);
    ClHistAdd(id, g_clOut.gen, crc);
    if (rckKeeps) Log("clouded: recloud keep row lot=0x%016I64X dropped=%d kept=%d (session only)", id, ClRckCount(id), ClRckKept(id));
    InterlockedIncrement(&g_clPagesW);
    Log("clouded: recloud page-written lot=0x%016I64X gen=%lu objects=%d census=%08lx bytes=%lu crc=%08lx%s page files written %ld read %ld left=%d", id, g_clOut.gen, count, census, len, crc,
        sameOk ? " same" : "", (long)g_clPagesW, (long)g_clPagesR, g_clSetN);
    Log("clouded: recloud-write lot=0x%016I64X us lotsave=%lu tablesave=%lu teardown=%lu readcrc=%lu publish=%lu rest=%lu", id, ClUs(tq[1] - tq[0]), ClUs(tq[2] - tq[1]),
        ClUs(tq[3] - tq[2]), ClUs(tq[4] - tq[3]), ClUs(tq[5] - tq[4]), ClUs(ClQpc() - tq[5]));
    if (keeps) Log("clouded: recloud keep-row lot=0x%016I64X kept=%d (docs/1003: kept objects stay live, page-in twins their records)", id, ClKeptCount(id));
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
static LONG g_clSbNet;  // docs/412 §3.2.4: ClSavePre's nets that did work (a save-barrier bug); read as PageInCost(100), always on
static void ClSavePre() {  // empty born lots get imposter-dirty lot+0xBA 0 for the save (no empty imposter baked), 1 again after
    g_clPend = 0, g_clPendRes = 0;
    if (!g_clLive) return;
    CoDrain("native save"), CoSummary("save");  // docs/395: the snapshot copy reads the .nhd the save rewrites; the last prune is done
    __try {
        // docs/412 §3.2.4: the save barrier settles every slice before EA's write; work here is a barrier bug, logged and counted
        if (ClSlFlush("native save")) Log("save-barrier: native net fired (sliced page-in flushed at native save)"), InterlockedIncrement(&g_clSbNet);
    } __except (ClFault(GetExceptionInformation())) {
    }
    __try {
        RkSavePre();  // §57: skipped / paged-out records live again before the writer
    } __except (ClFault(GetExceptionInformation())) {
    }
    g_clHeldN = 0;
    __try {
        if (g_clOut.pkg) Log("save-barrier: native net fired (recloud page-out still open at save: aborted)"), ClOutAbortImpl(), InterlockedIncrement(&g_clSbNet);  // EA's save opens its own script save cycle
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
// A paged row is always taken: the save wrote the lot empty, its content is only in the page. After a trip the load may find only an
// earlier manifest, and EA's few objects (the Stairs of �59) would leave the lot empty for good.
// Except with an earlier manifest and at least the row's objects on the lot (ClReloadWhole): it was saved whole after that manifest.
// shortcut: a page no larger than EA's few fix-up objects stays out too, and fewer objects than the row's go by ClBesideSkip
static bool ClReloadWhole(int objects, const ClLot& row, bool exact) { return !exact && (row.flags & CL_PAGED) && row.count > 0 && objects >= (int)row.count; }
static bool ClReloadTakes(int objects, DWORD* flags, bool exact) {
    if (objects == 0) return *flags &= ~CL_FOREIGN, true;
    if (objects > 0 && (exact || (*flags & CL_PAGED))) *flags |= CL_FOREIGN;
    return objects > 0 && (*flags & CL_FOREIGN);
}
static void ClPendPath(const wchar_t* dir, wchar_t* pend, wchar_t* txt) {
    _snwprintf_s(pend, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.pending", dir, g_clTicks);
    _snwprintf_s(txt, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, g_clTicks);
}
// docs/1074 trips: the return home loads a fallback manifest, which brings no history. A travel save notes its manifest (folder,
// clock, crc) here; only a trip or return load (ts3fixes: IsTravelling) of that very manifest takes its history back. Survives
// world quit, not the process: anything else means an unknown lineage, so no carry.
struct ClTrip { wchar_t dir[MAX_PATH]; ClU64 ticks; DWORD crc; };
static ClTrip g_clTrip[8];
static int g_clTripN;
static DWORD g_clPendCrc;  // of the manifest ClManifestPrepare last wrote
static ClU64 g_clUse;      // the manifest ticks the last world open took
static void ClTripSaved() {
    wchar_t dir[MAX_PATH];
    if (g_clPend != 1 || !ClDir(dir)) return;
    int i = 0;
    while (i < g_clTripN && wcscmp(g_clTrip[i].dir, dir)) i++;
    if (i == 8) memmove(g_clTrip, g_clTrip + 1, 7 * sizeof(ClTrip)), i = 7;
    else if (i == g_clTripN) g_clTripN++;
    wcscpy_s(g_clTrip[i].dir, dir), g_clTrip[i].ticks = g_clTicks, g_clTrip[i].crc = g_clPendCrc;
}
// born.<save clock>.<list clock>.<loaded clock>.<loaded save's write time>.<exact>.owed (empty: all of it is in the name, which a
// held file cannot hide). Its save's load follows the list it names, with the limits of the save that was first loaded
// A list, record or mark is never dated later than the save it belongs to (ClOpenImpl orders them by that time). One written
// after its save gets the save file's time. g_clSaveAt: set while ClSavePost writes, 0 before the save (the file is older already)
static ULONGLONG g_clSaveAt, g_clLateAt, g_clLoadAt;  // g_clLoadAt: time of the loaded save at its first open, 0 = not known
static void ClSetTime(const wchar_t* f, ULONGLONG at) {
    if (!at) return;
    const FILETIME ft = {(DWORD)at, (DWORD)(at >> 32)};
    const HANDLE h = CreateFileW(f, FILE_WRITE_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE || !SetFileTime(h, NULL, NULL, &ft)) Log("clouded: ERROR time of %S not set (error %lu)", ClRel(f), GetLastError());
    if (h != INVALID_HANDLE_VALUE) CloseHandle(h);
}
static bool ClOweMark() {
    wchar_t d[MAX_PATH], m[MAX_PATH];
    if (!ClDir(d)) return false;
    _snwprintf_s(m, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.%016I64x.%016I64x.%016I64x.%d.owed", d, g_clTicks, g_clOwedList, g_clOweClock, g_clOweAt, g_clOweExact ? 1 : 0);
    // before the save: an earlier save's mark keeps its date, this save may not happen (after it: dated anew, below)
    if (!g_clSaveAt && GetFileAttributesW(m) != INVALID_FILE_ATTRIBUTES) return true;
    // mutant: ["a save without a list does not say which it owes", "!ClWriteAll(m, \"\", 0)", "false"]
    if (!ClWriteAll(m, "", 0)) {
        Log("clouded: ERROR owed list mark not written (error %lu)", GetLastError());
        return false;
    }
    ClSetTime(m, g_clSaveAt);
    return true;
}
// a list or mark that a save that reached the disk could not write: written again at the next save, at quit and on carry op 36
static wchar_t g_clLatePath[MAX_PATH], g_clLateRec[MAX_PATH];
static char g_clPendBuf[CL_MAX * 112 + MAX_PATH * 3 + 200], g_clLateBuf[sizeof g_clPendBuf];
static DWORD g_clPendLen, g_clLateLen;
// shortcut: one slot, the newest failure; older ones keep their born.<clock>.unwritten record
static int ClLate() {  // 0 nothing waits, 1 written now, -1 still failing
    if (!g_clLatePath[0]) return 0;
    if (!ClWriteAll(g_clLatePath, g_clLateBuf, g_clLateLen)) return -1;
    ClSetTime(g_clLatePath, g_clLateAt);
    Log("clouded: late write done %S", ClRel(g_clLatePath));
    if (g_clLateRec[0]) DeleteFileW(g_clLateRec), ClLedger(true);
    g_clLatePath[0] = 0;
    return 1;
}
static void ClRecPath(const wchar_t* dir, ClU64 ticks, wchar_t* f) {  // a failed list write, kept under another name
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.unwritten", dir, ticks);
}
static void ClPrevPath(const wchar_t* dir, ClU64 ticks, wchar_t* f) { _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.unwritten.prev", dir, ticks); }
static bool g_clAside;  // ClManifestPrepare kept the earlier save's source: put back when this save fails
// A second save at the same game clock (paused: save, then Save As) replaces the list the first save needs: kept as
// born.<clock>.<its write time>.prev, and the load picks by time. A failed copy never stops the save.
static void ClKeepPrev(const wchar_t* dir, const wchar_t* txt) {
    const ClU64 at = ClPageTime(txt);
    if (!at) return;
    wchar_t f[MAX_PATH];
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.%016I64x.prev", dir, g_clTicks, at);
    // mutant: ["the earlier list of this clock is not kept", "!CopyFileW(txt, f, FALSE)", "false"]
    if (!CopyFileW(txt, f, FALSE)) Log("clouded: ERROR earlier list %S not kept (error %lu)", ClRel(txt), GetLastError());
}
// before the save writes anything: this save's manifest as born.<ticks>.pending, flushed. Returns the new g_clPend
static int ClManifestPrepare() {
    ClLot* const keep = g_clPendRows;
    int n = 0;
    g_clPend = -1, g_clPendN = 0, g_clPendLen = 0, g_clOweMarked = false, g_clAside = false;
    ClLate();
    // mutant: ["an unread list is written over as no lots", "if (g_clOwed) return g_clOweMarked = ClOweMark(), g_clPend = 0;", ""]
    if (g_clOwed) return g_clOweMarked = ClOweMark(), g_clPend = 0;
    for (int i = 0; i < g_clSetN; i++) {
        const DWORD lot = ClFindLot(g_clSet[i].id);
        if (g_clSet[i].defer & CL_SLDEF) continue;  // a deferred lot is never a born lot (ts3fixes pages them all in before the save)
        ClLot row = g_clSet[i];
        ClSaveRow(&row);  // the live row follows at the commit
        // D3 backstop: ts3fixes pages changed lots in before EA's save; one still clouded keeps its page and paged row
        if (row.flags & CL_PAGED) Log("clouded: save kept paged lot=0x%016I64X gen=%lu (page-in before save did not run)", row.id, row.gen);
        if (ClManifestRow(lot ? ClLotObjects(lot) : -1, &row.flags)) keep[n++] = row;
    }
    wchar_t dir[MAX_PATH], pend[MAX_PATH], txt[MAX_PATH];
    // a save with no empty born lot still writes a 0-lot manifest when the ledger lists this game, so its load never falls back
    // to an older manifest naming lots filled since
    // Also when this clock has a record: without a newer list of its own, a load of this save would take that older save's record
    wchar_t old[MAX_PATH] = L"";
    if (!n && ClDir(dir)) ClRecPath(dir, g_clTicks, old);
    if (!n && (!old[0] || (!ClLedger(false) && GetFileAttributesW(old) == INVALID_FILE_ATTRIBUTES))) return g_clPend = 0;
    if (n && !ClDir(dir)) return -1;
    char* const buf = g_clPendBuf;
    const int len = ClFormat(buf, sizeof g_clPendBuf, g_clGuid, g_clTicks, g_clSrcSize, g_clSrcTime, g_clSrc[0] ? g_clSrc : L"-", keep, n);
    ClPendPath(dir, pend, txt);
    // this save may still fail: the clock's unrenamed list or record is an earlier save's, and is written over or dropped below.
    // A copy (it keeps the write time) stays; loads read it too, so a game that dies inside the save loses nothing
    if (!g_clSaveAt) {
        wchar_t rec[MAX_PATH], prev[MAX_PATH];
        ClRecPath(dir, g_clTicks, rec), ClPrevPath(dir, g_clTicks, prev);
        const wchar_t* const from = ClPageTime(pend) >= ClPageTime(rec) ? pend : rec;
        g_clAside = CopyFileW(from, prev, FALSE) != 0;
        if (!g_clAside && GetFileAttributesW(from) != INVALID_FILE_ATTRIBUTES) Log("clouded: ERROR earlier list %S not kept (error %lu)", ClRel(from), GetLastError());
    }
    g_clPendCrc = len > 0 ? ClCrc32((const u8*)buf, (DWORD)len) : 0;
    if (len > 0) ClHistWrite(dir, g_clTicks, buf, (DWORD)len);  // before the manifest: a manifest on disk has its history
    if (len <= 0 || !ClWriteAll(pend, buf, (DWORD)len, true)) {
        Log("clouded: ERROR born manifest %S not written (error %lu)", ClRel(pend), GetLastError());
        wchar_t rec[MAX_PATH];
        ClRecPath(dir, g_clTicks, rec);
        // mutant: ["a failed list write leaves no record", "!ClWriteAll(rec, buf, (DWORD)len, true)", "false"]
        if (len > 0 && !ClWriteAll(rec, buf, (DWORD)len, true)) Log("clouded: ERROR nor its record (error %lu)", GetLastError());
        else if (len > 0) ClSetTime(rec, g_clSaveAt);  // the second try, after the save: dated with it, else a load passes it over
        if (len > 0) g_clPendLen = (DWORD)len;
        return -1;
    }
    ClSetTime(pend, g_clSaveAt);
    g_clPendN = n;
    return g_clPend = 1;
}
static void ClPendDrop() {  // its save did not reach the disk, or it could not be written anew: never taken for a later one
    wchar_t dir[MAX_PATH], pend[MAX_PATH], txt[MAX_PATH];
    if (!g_clOwed && ClDir(dir)) ClPendPath(dir, pend, txt), DeleteFileW(pend);
}
// after the save: the .pending becomes this save's manifest. Lots in it, 0 nothing to write, -1 failed
static int ClManifestWrite() {
    if (g_clOwed) {  // no list: this save's clock is noted with the list it owes, so that its load reads that one
        const bool marked = ClOweMark() || g_clOweMarked;  // again: dated with the save that reached the disk
        g_clOweMarked = false, g_clPend = 0;
        if (marked) return 0;
        wchar_t d[MAX_PATH];
        if (ClDir(d)) {
            _snwprintf_s(g_clLatePath, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.%016I64x.%016I64x.%016I64x.%d.owed", d, g_clTicks, g_clOwedList, g_clOweClock, g_clOweAt, g_clOweExact ? 1 : 0);
            g_clLateLen = 0, g_clLateRec[0] = 0, g_clLateAt = g_clSaveAt;
        }
        return -1;
    }
    if (g_clPend != 1 && ClManifestPrepare() != 1) {  // no info step, or it failed there: once more
        wchar_t d[MAX_PATH], p[MAX_PATH];
        if (g_clPend < 0 && g_clPendLen && ClDir(d)) {  // the save is on disk: its list is written again later
            ClPendPath(d, p, g_clLatePath), ClRecPath(d, g_clTicks, g_clLateRec);
            ClKeepPrev(d, g_clLatePath);
            memcpy(g_clLateBuf, g_clPendBuf, g_clLateLen = g_clPendLen);
            g_clLateAt = g_clSaveAt;
        }
        return ClPendDrop(), g_clPend;
    }
    wchar_t dir[MAX_PATH], pend[MAX_PATH], txt[MAX_PATH];
    if (!ClDir(dir)) return -1;
    ClPendPath(dir, pend, txt);
    if (CoFlushOn()) CoBeforeRewrite(txt);  // docs/395: a flush of this path still holding it
    ClKeepPrev(dir, txt);
    if (!MoveHeld(pend, txt, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
        // shortcut: the .pending stays and the load takes it, but a second save at the same clock writes over it: a crash in that save
        // loses the first save's manifest. Number the .pending files if that is ever seen.
        Log("clouded: ERROR born manifest %S not renamed (error %lu): left for the load", ClRel(pend), GetLastError());
        return -1;
    }
    {
        wchar_t rec[MAX_PATH];
        ClRecPath(dir, g_clTicks, rec), DeleteFileW(rec);
        if (!_wcsicmp(g_clLatePath, txt)) g_clLatePath[0] = 0;
    }
    for (int i = 0; i < g_clSetN; i++)
        if (!(g_clSet[i].defer & CL_SLDEF)) ClSaveRow(&g_clSet[i]);  // the live row too: a CL_SAME lot is born from here on, so ClPrunePages drops its page
    ClStaleRelease(dir, g_clPendRows, g_clPendN);
    ClOlderCarry(dir, g_clPendRows, g_clPendN);
    ClStaleCarry(dir, g_clPendRows, g_clPendN);
    ClLedger(true), ClPrunePages(dir);  // manifests never pruned (docs/370 §53 S2): an older save (Save As, backup slot) needs its own; orphan pages go
    InterlockedIncrement(&ts3native_clouded.manifestsWritten);
    return g_clPendN;
}
// SaveInfoHook, before the save writes anything. True = refuse this save: its manifest cannot be written, ts3fixes asked for the refusal,
// and the old save is still there (Save As over a name deletes it before this point; a trip goes on whatever the result)
static bool ClSaveInfo(const wchar_t* nhd, bool travel) {
    if (!g_clLive || !g_clGuid) return false;
    __try {
        ClManifestPrepare();
        if (travel) ClTripSaved();
    } __except (ClFault(GetExceptionInformation())) {
        g_clPend = -1;
    }
    if (g_clPend >= 0 || !g_clPendStrict || travel || !nhd[0]) return false;
    wchar_t d[MAX_PATH];
    wcscpy_s(d, nhd), CutLast(d);
    if (!EndsWithI(d, L".sims3") || GetFileAttributesW(d) == INVALID_FILE_ATTRIBUTES) return false;
    Log("clouded: save REFUSED, its born manifest cannot be written: nothing is written, the old save stays");
    g_clPendRes = -1;
    return true;
}
// defer list staging (ts3fixes at its save pre-hook, rows of lots that pass its checks); written at a successful save
static ClLot g_clStage[CL_MAX];
static int g_clStageN = -1;  // -1 nothing staged
static wchar_t g_clStageSrc[MAX_PATH];
static int ClDeferFormat(char* out, size_t cap, ClU64 guid, ClU64 ticks, ClU64 mark, const ClLot* l, int n) {
    int k = _snprintf_s(out, cap, _TRUNCATE, "# clouded defer 1 guid=%016I64x ticks=%016I64x nhd=%016I64x\n# lot id, objects at save, class census, worth, flags (2 = vacant home, 16 = keep row)\n", guid, ticks, mark);
    for (int i = 0; i < n && k > 0; i++) {
        const int m = l[i].t0 ? _snprintf_s(out + k, cap - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu %lu 0 %016I64x\n", l[i].id, l[i].count, l[i].census, l[i].worth, ClDeferRowFlags(l[i].flags), l[i].ext, l[i].t0)  // docs/1001: carried, its T0
                            : l[i].ext ? _snprintf_s(out + k, cap - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu %lu\n", l[i].id, l[i].count, l[i].census, l[i].worth, ClDeferRowFlags(l[i].flags), l[i].ext)  // the script-less count
                            : _snprintf_s(out + k, cap - k, _TRUNCATE, "%016I64x %lu %08lx %lu %lu\n", l[i].id, l[i].count, l[i].census, l[i].worth, ClDeferRowFlags(l[i].flags));
        k = m < 0 ? -1 : k + m;
    }
    return k;
}
// docs/418 §9.1: after the rows, each staged lot's object ids as the save wrote them (its object vector right after the save):
// the next load reserves them while the lot is out. A lot whose vector is unreadable or holds an unreadable object gets no line
// (never deferred at the load: it loads whole).
// nhd: the save's world file, as SaveGame left it (NULL = unknown: the list then names no file and never defers)
static const char* ClNoMarkText(const wchar_t* nhd, ClU64 mark, DWORD err, char* out, size_t cap) {
    if (mark) return "";
    if (!nhd) return " (no path of a saved file: the next load defers nothing)";
    _snprintf_s(out, cap, _TRUNCATE, " (save file not opened or read, error %lu: the next load defers nothing)", err);
    return out;
}
static void ClDeferWrite(const wchar_t* nhd) {
    if (g_clStageN < 0 || !g_clStageSrc[0]) return;
    wchar_t f[MAX_PATH];
    const LONGLONG tMark = ClQpc();
    DWORD err = 0;
    const ClU64 mark = nhd ? ClFileMark(nhd, &err) : 0;
    const DWORD markUs = ClUs(ClQpc() - tMark);
    size_t cap = CL_MAX * 96 + 160;  // docs/1001: a carried row is ~80 bytes
    for (int i = 0; i < g_clStageN; i++) {
        const int c = ClLotObjectsInto(ClFindLot(g_clStage[i].id), NULL, 0);
        if (c > 0) cap += 32 + 17 * (size_t)c;
    }
    char* buf = (char*)malloc(cap);
    ClU64* ids = NULL;
    int k = buf ? ClDeferFormat(buf, cap, g_clGuid, g_clTicks, mark, g_clStage, g_clStageN) : -1, lots = 0, n = 0;
    for (int i = 0; i < g_clStageN && k > 0; i++) {
        const DWORD lot = ClFindLot(g_clStage[i].id);
        const int c = ClLotObjectsInto(lot, NULL, 0);
        ClU64* t = c > 0 ? (ClU64*)realloc(ids, (size_t)c * sizeof(ClU64)) : NULL;
        if (!t) continue;
        ids = t;
        bool zero = ClLotObjectsInto(lot, ids, c) != c;
        for (int j = 0; j < c && !zero; j++) zero = !ids[j];
        if (zero) continue;
        const int m = ClDeferIdsFormat(buf + k, cap - k, g_clStage[i].id, ids, c);
        if (m > 0) k += m, lots++, n += c;
    }
    free(ids);
    const bool ok = ClDeferPath(g_clStageSrc, f) && k > 0 && ClWriteAll(f, buf, (DWORD)k);
    free(buf);
    g_clDefFor[0] = 0;  // read again at the next load
    char why[96];
    Log("clouded: saveload defer-list-%s lots=%d ids-lots=%d ids=%d clock=%016I64x nhd=%016I64x mark-us=%lu %S%s", ok ? "written" : "fail", g_clStageN, lots, n, g_clTicks, mark, markUs, ClRel(f), ClNoMarkText(nhd, mark, err, why, sizeof why));
    g_clStageN = -1;
}
static void (*g_clRkSavePost)() = RkSavePost;  // selftest: a fault here
static void ClSavePost(DWORD result, const wchar_t* nhd) {
    if (result) g_clStageN = -1;  // sec. 233: rows staged for a save that failed must not be written by the next one
    g_clPendStrict = 0;  // this save only
    if (!g_clLive) return;
    int n = 0;
    bool commit = result == 0;
    __try {
        if (result && g_clPend == 1) {  // a late error (0x11) can come after the new file is in place: it needs its manifest
            wchar_t dir[MAX_PATH], pend[MAX_PATH], txt[MAX_PATH];
            ClU64 sz = 0, tp = 0, tn = 0;
            if (ClDir(dir)) ClPendPath(dir, pend, txt), commit = nhd && ClStat(pend, &sz, &tp) && ClStat(nhd, &sz, &tn) && tn >= tp;
            if (!commit) ClPendDrop();
        }
        if (!commit && g_clAside) {  // the earlier save's source speaks for the clock again
            wchar_t dir[MAX_PATH], rec[MAX_PATH], prev[MAX_PATH];
            if (ClDir(dir)) {
                ClRecPath(dir, g_clTicks, rec), ClPrevPath(dir, g_clTicks, prev);
                if (!MoveHeld(prev, rec, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) Log("clouded: ERROR earlier list %S not put back (error %lu): loads read it where it is", ClRel(prev), GetLastError());
            }
        }
        g_clAside = false;
        if (commit && g_clGuid) g_clPendRes = -2;  // until it is there
        for (int i = 0; i < g_clHeldN; i++) {
            const DWORD lot = ClFindLot(g_clHeld[i]);
            if (lot && !CL_RB(lot + 0xBA)) CL_RB(lot + 0xBA) = 1;
        }
        g_clHeldN = 0;
        __try {
            g_clRkSavePost();  // recskip: counts after the write; its fault must not skip the manifest rename
        } __except (ClFault(GetExceptionInformation())) {
            g_rkSaveLotN = 0;
        }
        g_clSaveAt = nhd ? ClPageTime(nhd) : 0;
        n = commit && g_clGuid ? ClManifestWrite() : 0;
        if (commit) g_clPendRes = n < 0 ? -2 : 1;
        if (result == 0 && g_clSaveLoad) ClDeferWrite(nhd);
    } __except (ClFault(GetExceptionInformation())) {
        n = -99;
    }
    g_clSaveAt = 0;
    g_clPend = 0;
    g_clStageN = -1;  // this save's rows only, also after a fault
    if (n || g_clSetN) Log("clouded: born manifest-%s lots=%d result=%lu clock=%016I64x", n < 0 ? "fail" : !commit ? "skip" : "written", n, result, g_clTicks);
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
// a manifest row into the live set: 0 added, 1 its lot is there already (that row stays: a deferred lot is never in its save's own manifest), 2 full
static int ClSetAdd(const ClLot& row) {
    if (ClFind(g_clSet, g_clSetN, row.id) >= 0) return 1;
    if (g_clSetN >= CL_MAX) return 2;
    g_clSet[g_clSetN++] = row, g_clGen++;
    return 0;
}
// a .pending of exactly this clock: the game or the PC stopped between the save and its rename, or the rename failed. It counts when
// the loaded .nhd is not older than it (that save was written after it): renamed to .txt; true = not renamed, read `pend` itself
static bool ClPendTake(const wchar_t* dir, wchar_t* pend) {
    wchar_t nhd[MAX_PATH], txt[MAX_PATH];
    ClU64 sz = 0, tp = 0, tn = 0;
    wcscpy_s(nhd, g_clOpenNhd), g_clOpenNhd[0] = 0;  // used
    ClPendPath(dir, pend, txt);
    if (!ClStat(pend, &sz, &tp)) return false;
    if (!nhd[0] || !ClStat(nhd, &sz, &tn) || tn < tp) {
        Log("clouded: born pending not used %S: %s", ClRel(pend), tn ? "the loaded save is older" : "the loaded save file is not known");
        return false;
    }
    const bool ok = MoveHeld(pend, txt, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
    Log("clouded: born pending taken %S renamed=%d (error %lu)", ClRel(pend), ok ? 1 : 0, ok ? 0 : GetLastError());
    ClLedger(true);  // the commit that did not run would have added it
    return !ok;
}
#include "clouded-stale.inl"  // a list older than its save: recover or keep the pages it does not name
static void ClListPath(const wchar_t* dir, ClU64 ticks, wchar_t* f) {  // that clock's list, else its .pending
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, ticks);
    if (GetFileAttributesW(f) == INVALID_FILE_ATTRIBUTES) _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.pending", dir, ticks);
    if (GetFileAttributesW(f) == INVALID_FILE_ATTRIBUTES) ClRecPath(dir, ticks, f);
}
static int ClOpenImpl();
// ts3fixes asks while -3: one try, no wait. Opens the world again once the list reads; 0 = nothing owed
// g_clOweBad (clouded-carry.inl): the owed list was read and its content is broken (op 37), it is not just held
// mutant: ["an empty list is not damaged", "&& !a.nFileSizeLow;", "&& false;"]
// mutant: ["a held list reads as damaged", "if (p) return k < 0;", "if (true) return k < 0;"]
static bool ClListBroken(const u8* p, int k, const wchar_t* f) {
    if (p) return k < 0;
    WIN32_FILE_ATTRIBUTE_DATA a;  // a 0-byte file reads as NULL
    return GetFileAttributesExW(f, GetFileExInfoStandard, &a) && !a.nFileSizeHigh && !a.nFileSizeLow;
}
static int ClReread() {
    if (!g_clOwed) return 0;
    wchar_t dir[MAX_PATH], f[MAX_PATH], src[MAX_PATH];
    if (!ClDir(dir)) return -3;
    ClListPath(dir, g_clOwedList, f);
    static ClLot rows[CL_MAX];
    ClU64 gid, tk, sz, tm;
    DWORD n = 0;
    u8* p = ClReadAll(f, &n);
    const int k = p ? ClParse((const char*)p, n, &gid, &tk, &sz, &tm, src, rows, CL_MAX) : -1;
    g_clOweBad = ClListBroken(p, k, f);
    free(p);
    if (k < 0) return -3;
    const ClU64 now = g_clTicks;
    g_clTicks = g_clOpenTicks, wcscpy_s(g_clOpenNhd, g_clOpenSave);
    int r;
    g_clAgain = true;
    __try {
        r = ClOpenImpl();
    } __except (ClFault(GetExceptionInformation())) {
        r = -99;
    }
    g_clAgain = false, g_clTicks = now;
    return r;
}
static int ClOpenImpl() {
    g_clUse = 0, g_clStaleN = 0, g_clOwed = false, g_clOweMarked = false;
    g_clOpenTicks = g_clTicks, wcscpy_s(g_clOpenSave, g_clOpenNhd);
    g_clStaleTicks = g_clTicks, g_clStaleN = 0;  // here: the early returns below must not keep the last world's
    if (!g_clLive) return -1;
    CoDrain("world open");  // docs/395: every file job of the last world is done
    g_clDrWorld = true;
    RkOpen();  // §57: index written once per world file, layer-load time
    // one line per world load: the thunk's refusal reasons (kClWhy: 1 world manager busy, 2 not a lot, 3 active lot, 4 script state,
    // 5 not a DBPF package, 6 not listed, 10 lot type, 11 not a .world file = a save load) and the source class of the last refusal 5
    Log("clouded: born open guid=%s set=%d thunk why [1 %ld, 2 %ld, 3 %ld, 4 %ld, 5 %ld, 6 %ld, 7 %ld, 8 %ld, 9 %ld, 10 %ld, 11 %ld] skipped %ld calls %ld src vt 0x%08X", g_clGuid ? "yes" : "none", g_clSetN,
        g_clWhy[1], g_clWhy[2], g_clWhy[3], g_clWhy[4], g_clWhy[5], g_clWhy[6], g_clWhy[7], g_clWhy[8], g_clWhy[9], g_clWhy[10], g_clWhy[11], (long)ts3native_clouded.skipped, (long)ts3native_clouded.calls, g_clSrcVt);
    Log("clouded: born stays-in lots=%ld (rabbit-hole row or keep row without the keep load: loaded whole, docs/370 §201)", g_clWhy[13]);  // own line: the why line's format is pinned by queues
    if (g_clSetN > g_clDefN) return g_clSetN;  // a first-visit load: the thunk filled the set (deferred rows: a save load, read the manifest too)
    if (ClNoGameYet(g_clGuid)) return 0;
    wchar_t dir[MAX_PATH], pat[MAX_PATH], f[MAX_PATH];
    if (!ClDir(dir)) return -1;
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.*.txt", dir);
    ClU64 best = 0, newest = 0, t = 0;
    wchar_t pend[MAX_PATH];
    // a re-read (op 32) keeps the first load's limits: the save file may have been written over since
    ULONGLONG saveT = g_clAgain ? g_clOweAt : g_clOpenNhd[0] ? ClPageTime(g_clOpenNhd) : 0;  // before ClPendTake uses the name up
    if (!g_clAgain) g_clLoadAt = saveT;
    g_clStaleClock = g_clAgain ? g_clOweClock : g_clTicks;
    const bool readPend = ClPendTake(dir, pend);
    bool any = readPend, exact = readPend;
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
    // THE choice of what speaks for this clock: its own list (.txt, or the .pending taken above), its .unwritten record or a
    // .owed mark (ClOweMark). Each is dated no later than its own save (ClSetTime). Rule: those not newer than the loaded save
    // come before newer ones, then the newest wins; at equal times record, mark, list. Unknown save time: the newest.
    // Newer ones still count when nothing else is there: no source is passed over in favour of no lots.
    auto rank = [](ULONGLONG at) -> ULONGLONG { return at && (!g_clLoadAt || at <= g_clLoadAt) ? at | 1ull << 63 : at; };
    ClU64 owed = 0, oClock = 0, oAt = 0, o[4];
    int oExact = 0, ex = 0;
    ULONGLONG owedAt = 0;
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, g_clTicks);
    ULONGLONG ownAt = ClPageTime(readPend ? pend : f);
    wchar_t older[MAX_PATH] = L"";  // an earlier save's list of this same clock (ClKeepPrev): taken when it ranks above the later one
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.*.prev", dir, g_clTicks);
    h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            const ULONGLONG w = (ULONGLONG)d.ftLastWriteTime.dwHighDateTime << 32 | d.ftLastWriteTime.dwLowDateTime;
            // mutant: ["the kept list of the loaded save is passed over", "rank(w) > rank(ownAt)", "false"]
            if (wcslen(d.cFileName) == 43 && rank(w) > rank(ownAt)) ownAt = w, _snwprintf_s(older, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.*.owed", dir, g_clTicks);
    h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            const ULONGLONG w = (ULONGLONG)d.ftLastWriteTime.dwHighDateTime << 32 | d.ftLastWriteTime.dwLowDateTime;
            if (wcslen(d.cFileName) == 79 && swscanf_s(d.cFileName + 22, L"%16I64x.%16I64x.%16I64x.%d", &o[0], &o[1], &o[2], &ex) == 4 && rank(w) >= rank(owedAt))
                owed = o[0], oClock = o[1], oAt = o[2], oExact = ex, owedAt = w;
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    wchar_t rec[MAX_PATH], prev[MAX_PATH];
    ClRecPath(dir, g_clTicks, rec), ClPrevPath(dir, g_clTicks, prev);
    if (rank(ClPageTime(prev)) > rank(ClPageTime(rec))) wcscpy_s(rec, prev);  // a save that did not finish wrote over the record
    const ULONGLONG recAt = ClPageTime(rec);
    const bool useRec = recAt && rank(recAt) >= rank(ownAt) && rank(recAt) >= rank(owedAt);
    if (useRec || rank(owedAt) < rank(ownAt)) owed = 0;
    if (useRec) any = exact = true;
    if (owed) any = true, exact = oExact != 0, saveT = oAt, g_clStaleClock = oClock;
    if (!any) {
        ClStaleScan(dir, 0, saveT, true);  // no list and no record: pages are marked to be kept, none is loaded
        DWORD err = 0;
        if (!ClLedger(false, &err)) return g_clSetN;  // never had born lots, or their list was never written: the scan's rows
        if (err) Log("clouded: born pages-missing: ledger not readable (error %lu) and the manifest folder is empty: lots of this save may be missing", err);
        else Log("clouded: born pages-missing: the ledger lists this game and world, its manifest folder is empty");
        return -2;
    }
    // mutant: ["the owed list is not followed", "owed ? owed : ClUse", "ClUse"]
    const ClU64 use = owed ? owed : ClUse(g_clTicks, exact, best, newest);
    g_clUse = use;
    if (useRec) wcscpy_s(f, rec);
    else if (older[0] && !owed) wcscpy_s(f, older);
    else if (readPend && !owed) wcscpy_s(f, pend);
    else ClListPath(dir, use, f);
    DWORD n = 0;
    u8* p = use ? ClReadHeld(f, &n) : NULL;
    static ClLot lots[CL_MAX];
    ClU64 gid = 0, tk = 0, size = 0, time = 0, cs = 0, ct = 0;
    wchar_t src[MAX_PATH];
    const int k = p ? ClParse((const char*)p, n, &gid, &tk, &size, &time, src, lots, CL_MAX) : -1;
    // only this save's own list: a fallback manifest (trip, clock gap) brings no history beyond the pages it loads (the seed below)
    if (k >= 0 && gid == g_clGuid && exact) ClHistRead(dir, use, p, n);
    g_clOweBad = ClListBroken(p, k, f);
    free(p);
    const char* why = !use ? "no usable manifest at or before this save's clock time" : k < 0 ? "manifest unreadable" : gid != g_clGuid ? "manifest of another game" : NULL;
    if (why) {
        Log("clouded: born pages-missing %S: %s", ClRel(f), why);
        // mutant: ["a list that cannot be opened counts as no lots", "if (use && k < 0)", "if (false)"]
        if (use && k < 0) return g_clOwed = g_clKeepAll = true, g_clOwedList = use, g_clOweClock = g_clStaleClock, g_clOweAt = saveT, g_clOweExact = exact, -3;
        ClStaleScan(dir, 0, saveT, true);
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
    for (int i = 0; i < k; i++) {
        const DWORD crc = (lots[i].flags & CL_PAGED) ? ClHistPageCrc(dir, lots[i].id, lots[i].gen) : 0;
        if (crc) ClHistAdd(lots[i].id, lots[i].gen, crc);
    }
    if (k > 0) wcscpy_s(g_clSrc, src), g_clSrcSize = size, g_clSrcTime = time;
    int notEmpty = 0, gone = 0, add[3] = {};
    for (int i = 0; i < k; i++) {
        const DWORD lot = ClFindLot(lots[i].id);
        const int c = lot ? ClLotObjects(lot) : -1;
        lots[i].flags = ClPlanFlags(lots[i].flags, plan);
        if (ClReloadWhole(c, lots[i], exact)) {
            notEmpty++;
            Log("clouded: paged row not taken lot=0x%016I64X objects=%d row=%lu: an earlier manifest and the lot holds its content", lots[i].id, c, lots[i].count);
        } else if (ClReloadTakes(c, &lots[i].flags, exact)) add[ClSetAdd(lots[i])]++;
        else if (c > 0) notEmpty++;
        else gone++;
    }
    if (add[1]) Log("clouded: manifest rows already in the set=%d (the row in the set stays)", add[1]);
    // not -2: the rows that did fit are live and need the id reserve, which ts3fixes sets only for a positive answer
    if (add[2]) Log("clouded: ERROR set full (%d): %d manifest rows not taken, their lots stay empty in this session", CL_MAX, add[2]);
    ClStaleScan(dir, ClPageTime(f), saveT, !exact);
    ClLqPub(g_clSet, g_clSetN);
    InterlockedIncrement(&ts3native_clouded.manifestsRead);
    int keeps = 0;  // §218.1: a keep row's page-in counts its kept objects from the world file's cloud lines (the save load never read the list)
    for (int i = 0; i < g_clSetN; i++) keeps += (g_clSet[i].flags & CL_KEEPS) != 0;
    if (keeps) ClReadList(src);
    if (g_clWhy[15] || g_clWhy[16]) Log("clouded: saveload reserve-refused no-ids=%ld full=%ld (loaded whole: docs/418 §9.1)", g_clWhy[15], g_clWhy[16]);
    if (keeps || g_clWhy[14]) Log("clouded: saveload keep-rows manifest=%d deferred-refused=%ld cloud=%d (keep row + clouded rest, docs/370 §218.1)", keeps, g_clWhy[14], g_clCloudN);
    for (int i = 0; i < g_clSetN; i++)  // docs/395: each page file read and checked on the worker before its page-in
        if (g_clSet[i].flags & CL_PAGED) CoPostCheck(g_clSet[i].id, g_clSet[i].gen, false);
    Log("clouded: born manifest-read lots=%d of %d (not empty %d, not found %d)%s%s %S", g_clSetN, k, notEmpty, gone, exact ? "" : " nearest earlier",
        plan == 1 ? " world file changed: refill from the current file" : "", ClRel(f));
    return g_clSetN;
}
// docs/67 §50 (China 1212: sim esp off its stack in private block 0B110000 right after the world-quit VbFreeDelay flush):
// where the sim thread's esp is against its TIB stack and the sliced page-in fiber, log only
static DWORD ClAllocOf(DWORD a) {
    MEMORY_BASIC_INFORMATION m = {};
    return a && VirtualQuery((void*)(uintptr_t)a, &m, sizeof m) ? (DWORD)(uintptr_t)m.AllocationBase : 0;
}
static void ClQuitEsp(const char* at) {
    volatile DWORD here = 0;
    const DWORD sp = (DWORD)(uintptr_t)&here;  // a local's address: this frame's stack, within bytes of esp
    const NT_TIB* t = (const NT_TIB*)NtCurrentTeb();
    const DWORD lo = (DWORD)(uintptr_t)t->StackLimit, hi = (DWORD)(uintptr_t)t->StackBase;
    const ClSlCore& s = g_clSlc;
    const bool isF = IsThreadAFiber() != FALSE;
    Log("clouded: quit-esp at=%s tid=%lu sim-tid=%lu esp=%08lX stack=%08lX-%08lX on-stack=%d esp-alloc=%08lX is-fiber=%d cur-fiber=%p main=%p "
        "page-fiber=%p fiber-top=%08lX fiber-alloc=%08lX live=%d on-fiber=%d in-slice=%d dropped=%lu main-top=%08lX",
        at, GetCurrentThreadId(), s.tid, sp, lo, hi, sp >= lo && sp < hi ? 1 : 0, ClAllocOf(sp), isF ? 1 : 0, isF ? GetCurrentFiber() : NULL, s.main,
        s.fiber, s.fiberTop, s.fiberTop ? ClAllocOf(s.fiberTop - 1) : 0, s.live ? 1 : 0, (int)s.onFiber, s.inSlice ? 1 : 0, s.nDropped, s.mainTop);
}
static void ClSnapDrop();  // docs/370 §10.3
static void ClSlQuitCancel();  // clouded-sliced-ops.inl
static int ClQuitImpl() {
    ClLate();
    ClQuitEsp("clouded-quit");  // docs/67 §50
    CoDrain("world quit");  // docs/395
    CoQuit();
    ClSlQuitCancel();  // docs/384 §16: dropped, not finished (no creates during teardown); always logged (docs/67 §44.2)
    ClSlQuitReset();
    RkQuit();
    ClImpQuit();
    ClHbvLog("quit"), InterlockedExchange(&g_clHbvN, 0);  // docs/394 §14
    ClJnQuit();  // docs/389 N2: before ClDrQuit closes the world gate
    ClDrQuit();
    if (g_clOut.pkg) ClOutAbortImpl();
    g_clRckN = 0, g_clRckKeptN = 0, g_clOmitN = 0;  // §217.6: session only
    g_clBadNewN = g_clBadSaidN = 0, g_clBadSaidRead = false;
    const int n = g_clSetN;
    ClCostLog(true);  // docs/389 N1 R2: the session's last index / lot-object / memo summary
    g_clSwap = ClSrcSwap{}, g_clOlderIn = 0, g_clHistN = 0;
    g_clSetN = 0, g_clReq = 0, g_clSrc[0] = 0, g_clHeldN = 0, g_clSkipFor[0] = 0, g_clMemoLot = 0, g_clGen++;
    ClLqPub(g_clSet, 0), ClLqClear();
    if (g_clLqStat[0] || g_clLqStat[1] || g_clLqStat[3])
        Log("clouded: lot query queries=%ld requests queued=%ld again=%ld full=%ld taken=%ld", g_clLqStat[0], g_clLqStat[1], g_clLqStat[2], g_clLqStat[3], g_clLqStat[4]);
    if (g_clKeptN || g_clKeepAssert) Log("clouded: keep identity at quit kept=%d full=%d asserts=%ld", g_clKeptN, g_clKeptFull ? 1 : 0, (long)g_clKeepAssert);
    ClKeptReset(), g_clOutKeep = 0;  // an id of this world never matches an object of the next
    ClLmDrop();
    g_clB7N = 0;
    ClSnapDrop();
    g_clDefN = 0, g_clDefSrc[0] = 0, g_clDefFrom[0] = 0, g_clDefFor[0] = 0, g_clStageN = -1, g_clBoundN = 0, g_clInLoad = false;
    g_clNhd[0] = 0, g_clNhdWorld[0] = 0, g_clNhdPkg = 0, g_clOpenNhd[0] = 0;  // docs/370 §10.3: the next world records its own source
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
// docs/1074: is this lot's source readable, and what kind is it. Reads only. ask = which source (CL_ASK_*).
// > 0 = readable, the kind (CL_SRC_*); CL_SRC_NOROW / NONE (not there, or not built) / BAD (read whole and damaged) /
// UNREADABLE (missing, locked, another game or build: proves no damage).
static const int CL_ASK_CURRENT = 0, CL_ASK_OLDER = 1, CL_ASK_ORIGINAL = 2, CL_ASK_LIBRARY = 3;
static const int CL_ASK_DOUBT = 4;  // not a source: 1 = the lot's older-page load may have doubled objects; asked once
static const int CL_ASK_TRIP = 5;   // not a source: asked after each world open, census 1 = a trip or return load; 1 = history carried
static int ClTripLoaded(bool trip) {
    if (!trip) {  // a save load: whatever was noted belongs to another line of play
        if (g_clTripN) Log("clouded: page history of %d trip save(s) dropped: not a trip load", g_clTripN);
        return g_clTripN = 0;
    }
    wchar_t dir[MAX_PATH], f[MAX_PATH];
    int i = 0;
    if (!ClDir(dir)) return 0;
    while (i < g_clTripN && wcscmp(g_clTrip[i].dir, dir)) i++;
    if (i == g_clTripN) return Log("clouded: page history not carried over the trip: no trip save of this world"), 0;
    if (g_clTicks < g_clTrip[i].ticks) {
        g_clTrip[i] = g_clTrip[--g_clTripN];
        return Log("clouded: page history not carried over the trip: loaded clock is before the trip save"), 0;
    }
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, g_clUse);
    DWORD n = 0;
    u8* p = g_clUse == g_clTrip[i].ticks ? ClReadAll(f, &n) : NULL;
    int k = -1;
    if (p && ClCrc32(p, n) == g_clTrip[i].crc) k = ClHistRead(dir, g_clUse, p, n);
    free(p);
    if (k < 0) return Log("clouded: page history not carried over the trip: the loaded manifest is not the trip save's, or it has no history"), 0;
    Log("clouded: page history carried over the trip pages=%d clock=%016I64x", k, g_clUse);
    return 1;
}
static const int CL_SRC_PAGE = 1, CL_SRC_WORLD = 2, CL_SRC_SAVE = 3, CL_SRC_OLDER = 4;
static const int CL_SRC_NOROW = -1, CL_SRC_NONE = -2, CL_SRC_BAD = -3, CL_SRC_UNREADABLE = -4;
// shut = a file is there and would not open: locked for now, unlike a page of another game or build
static int ClPageState(ClU64 id, DWORD gen, DWORD* count, bool* shut = NULL) {
    wchar_t dir[MAX_PATH], name[40], page[MAX_PATH], hdr[MAX_PATH];
    if (!ClDir(dir)) return CL_SRC_UNREADABLE;
    ClPageName(name, 40, id, gen);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    DWORD hn = 0, pn = 0;
    DWORD he = 0, pe = 0;
    u8* h = ClReadAll(hdr, &hn, &he);
    u8* p = h ? ClReadAll(page, &pn, &pe) : NULL;
    if (shut) *shut = he || pe;
    const char* why = ClPageCheck(h, hn, p, pn, id, gen, g_clGuid, ClWorldHash(), ClStamp());
    int r = CL_SRC_PAGE;
    if (why) r = p && (hn != sizeof(ClPageHdr) || !strcmp(why, "header magic or version") || !strcmp(why, "header crc") || !strncmp(why, "page missing", 12)) ? CL_SRC_BAD : CL_SRC_UNREADABLE;
    else if (count) *count = ((const ClPageHdr*)h)->objectCount;
    free(h), free(p);
    WIN32_FILE_ATTRIBUTE_DATA a;  // a 0-byte page reads as NULL: damaged, not locked or absent
    if (why && !p && GetFileAttributesExW(page, GetFileExInfoStandard, &a) && !a.nFileSizeHigh && !a.nFileSizeLow) r = CL_SRC_BAD;
    return r;
}
// the newest good page below the row's own; BAD only when every older one is damaged. A newer one that would not open is
// waited for (UNREADABLE) unless any: the caller's retries are used up
static int ClOlderPage(ClU64 id, DWORD below, DWORD* gen, DWORD* count, bool any) {
    wchar_t dir[MAX_PATH], pat[MAX_PATH];
    if (!ClDir(dir)) return CL_SRC_UNREADABLE;
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\page.%016I64x.*.pkg", dir, id);
    int worst = CL_SRC_NONE;
    *gen = 0;
    DWORD held = 0;
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW(pat, &d);
    if (h == INVALID_HANDLE_VALUE) return worst;
    do {
        ClU64 i = 0;
        DWORD g = 0, n = 0;
        if (!ClPageNameParse(d.cFileName, &i, &g) || i != id || g >= below || g <= *gen) continue;
        if (!ClHistHas(id, g, ClHistPageCrc(dir, id, g))) continue;  // another history's page: as if it were not there
        bool shut = false;
        const int r = ClPageState(id, g, &n, &shut);
        if (shut && g > held) held = g;
        if (r == CL_SRC_PAGE) *gen = g, *count = n;
        else if (worst != CL_SRC_UNREADABLE) worst = r;
    } while (FindNextFileW(h, &d));
    FindClose(h);
    return *gen && (any || *gen > held) ? CL_SRC_OLDER : held ? CL_SRC_UNREADABLE : worst;
}
// mutant: ["a trip takes another manifest's history", "if (p && ClCrc32(p, n) == g_clTrip[i].crc) k", "if (p) k"]
// mutant: ["a save load keeps the trip notes", "return g_clTripN = 0;", "return 0;"]
// mutant: ["a locked newer page is passed over at once", "(any || *gen > held)", "true"]
// mutant: ["any lower generation counts as older", "if (!ClHistHas(id, g, ClHistPageCrc(dir, id, g))) continue;", ";"]
// use = switch the next page-in of this lot to the source asked for (older page only); the answer is the same without it
// mutant: ["a finished job still holds the page at the source question", "CoPoll();  // a finished flush or check no longer holds the page", ""]
static int ClSourceAsk(ClU64 id, int ask, bool use, bool any = false) {
    if (use) g_clSwap = ClSrcSwap{};
    CoPoll();  // a finished flush or check no longer holds the page
    const int k = ClFind(g_clSet, g_clSetN, id);
    if (!g_clLive || k < 0) return CL_SRC_NOROW;
    const ClLot& row = g_clSet[k];
    const bool def = (row.defer & CL_SLDEF) != 0, paged = !def && (row.flags & CL_PAGED) != 0;
    if (ask == CL_ASK_CURRENT) {
        if (paged) return CoPageHeld(id) ? CL_SRC_UNREADABLE : ClPageState(id, row.gen, NULL);
        const wchar_t* from = ClPageFrom(def);
        if (!from[0]) return CL_SRC_NONE;
        ClU64 size = 0, time = 0;
        if (!ClStat(from, &size, &time)) return CL_SRC_UNREADABLE;
        const bool refill = !def && (row.flags & CL_REFILL) != 0;
        if (!refill && (def ? size != g_clDefSize || time != g_clDefTime : size != g_clSrcSize || time != g_clSrcTime)) return CL_SRC_UNREADABLE;
        HANDLE f = CreateFileW(from, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
        if (f == INVALID_HANDLE_VALUE) return CL_SRC_UNREADABLE;
        CloseHandle(f);
        return def ? CL_SRC_SAVE : CL_SRC_WORLD;
    }
    // original lot: the .world path is not known in every loaded game (docs/handoff/separate-save-load-1227.md); library: not built
    // shortcut: keep rows have no older page (their kept count belongs to the current page), lift when a header records it
    if (ask != CL_ASK_OLDER || !g_clOlderOn || !g_clOlderOk || !paged || (row.flags & CL_KEEPS)) return CL_SRC_NONE;
    if (CoPageHeld(id)) return CL_SRC_UNREADABLE;
    DWORD gen = 0, count = 0;
    const int r = ClOlderPage(id, row.gen, &gen, &count, any);
    if (use && r == CL_SRC_OLDER) g_clSwap = ClSrcSwap{id, gen, count};
    return r;
}
static int ClMarkImpl(int op, ClU64 id, DWORD count, DWORD census, DWORD worth, DWORD flags) {
    if (op == 0) {
        g_clMarkN = 0, g_clMarkFor[0] = 0, g_clMarkCloudN = 0, g_clMarkRhN = 0, g_clMarkKeyN = 0, g_clMarkHbvN = 0;
        const DWORD lot = ClFindLot(id);
        const int ok = lot && ClSource(lot, g_clMarkFor);
        const bool world = ok && ClWorldFile(g_clMarkFor);
        if (ok && ClNhdFile(g_clMarkFor))  // docs/370 §10.3: a save load is never world-file marked; its list is staged at its next save
            Log("clouded: born mark-skip lot=0x%016I64X source=save (.nhd): a save load's defer list is staged at its next save (docs/370 §10.2)", id);
        else if (!world) Log("clouded: born mark-refused lot=0x%016I64X found=%d source=%d .world=%d src vt 0x%08X (only a first-visit .world load is marked)", id, lot ? 1 : 0, ok ? 1 : 0, world ? 1 : 0, ClPkgVt(lot));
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
    if (op == 26) return (int)count == CL_ASK_DOUBT ? ClDoubtTake(id) : (int)count == CL_ASK_TRIP ? ClTripLoaded(census != 0) : ClSourceAsk(id, (int)count, census != 0, census == 2);  // docs/1074: count = CL_ASK_*, census 1 = use it for the next page-in
    if (op == 12) return ClKept(id, count | (ClU64)census << 32) ? 1 : 0;  // §56.5: object (count = lo, census = hi) is a kept object of lot id
    if (op == 13) return ClKeptOn(ClFindLot(id), id);  // §56.5: kept objects of lot id live on it now
    if (op == 15) return g_clRhCloud ? 1 : 0;  // docs/1003: [Clouded] RabbitHoleCloud read back (1 only with the keep gate patched)
    if (op == 16) return ClRhKeepArm(g_clRhCloud, g_clOut.stage == 1 ? g_clOut.id : 0, id, count | (ClU64)census << 32);  // docs/1003: object kept live by this page-out
    if (op == 11) return ClHbvLive(id, count | (ClU64)census << 32);  // docs/370 §174: a unit re-cloud's live capture (no mark needed)
    if (op == 14) return ClHbH0(id, count | (ClU64)census << 32);  // docs/394 §15 H0: born deck lot id, live hull = count (lo), census (hi); read-only
    if (!g_clMarkFor[0]) return -1;
    if (op == 10) return ClHbvMark(id, count | (ClU64)census << 32);  // docs/394 §14: hull = count (lo), census (hi)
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
    static char buf[CL_MAX * 64 + CL_CLOUD_MAX * 40 + CL_RH_MAX * 136 + CL_KEYS_MAX * (CL_KEY_LEN + 40) + CL_HBV_MAX * 420 + 160];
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
    for (int i = 0; i < g_clMarkHbvN && k > 0; i++) {  // docs/394 §14 houseboat visual records (old readers skip 'h' lines)
        const int m = ClHbvFormat(buf + k, sizeof buf - k, g_clMarkHbv[i]);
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

// docs/370 §78.2: the ext word of a re-cloud page row (houseboat unit, §55 bits 0-3, and the other ts3fixes ext bits). OutWrite
// writes ext 0; ts3fixes sets the unit right after it, before the row is saved (same sim-thread call). Only a CL_PAGED row of the
// live set is changed: -1 no such row, -2 not a page row; else row index + 1.
static int ClPagedExtImpl(ClU64 id, DWORD ext) {
    const int k = ClFind(g_clSet, g_clSetN, id);
    if (k < 0) return -1;
    if (!(g_clSet[k].flags & CL_PAGED)) return -2;
    g_clSet[k].ext = ext;
    return k + 1;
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
// docs/395 (ic version 10): ts3fixes' preload names a lot it is about to page in; a paged row's page file is read and checked on
// the worker (OS file cache warm, verdict for ClPageFile). 1 posted, 0 not a paged row / one in flight / no game folder, -1 off
static int __cdecl ClIcPrefetch(DWORD lo, DWORD hi) {
    if (!g_clLive || !g_coThread || !g_coPrefetch) return -1;
    CoPoll();
    const int k = ClFind(g_clSet, g_clSetN, ClU(lo, hi));
    if (k < 0 || !(g_clSet[k].flags & CL_PAGED) || (g_clSet[k].defer & CL_SLDEF)) return 0;
    return CoVerHas(g_clSet[k].id, g_clSet[k].gen) || CoPostCheck(g_clSet[k].id, g_clSet[k].gen, true) ? 1 : 0;  // cached: read once per generation
}
// docs/370 §217.6 (ic version 12): 0 probe (1 = keep re-cloud live), 1 clear the lot, 2 add a dropped id, 3 count, 4 set the kept count
static int __cdecl ClIcRcKeep(int op, DWORD lo, DWORD hi, DWORD oLo, DWORD oHi) {
    if (!g_clLive) return -1;
    const ClU64 lot = ClU(lo, hi);
    if (op == 0) return g_clRckOn && g_clKeepOn ? 1 : 0;
    if (op == 1) return ClRckClear(lot);
    if (op == 3) return ClRckCount(lot);
    if (op == 6) return g_clOmitOn ? ClOmitCount(lot) : -1;  // docs/394 §15: ids left out of the page (-1: the writer is not hooked)
    if (!g_clRckOn || g_clOut.pkg) return -3;  // never while a page-out is open
    const int row = ClFind(g_clSet, g_clSetN, lot);
    // a row: only its kept count, read again before its page-in (docs/394 §15: a kept houseboat hull sailed off the lot)
    if (row >= 0 && !ClRckRecount(op, g_clSet[row].flags, ClRckKept(lot))) return -3;
    if (op == 2) {
        if (g_clRckN >= CL_RCK_MAX) return -2;
        g_clRck[g_clRckN].lot = lot, g_clRck[g_clRckN].obj = ClU(oLo, oHi), g_clRckN++;
        return ClRckCount(lot);
    }
    if (op == 5) {  // docs/394 §15: a kept id that must not be written (after op 2)
        if (!g_clOmitOn || g_clOmitN >= CL_RCK_MAX) return -2;
        g_clOmit[g_clOmitN].lot = lot, g_clOmit[g_clOmitN].obj = ClU(oLo, oHi), g_clOmitN++;
        return ClOmitCount(lot);
    }
    if (op == 4) {
        for (int i = 0; i < g_clRckKeptN; i++)
            if (g_clRckKept[i].lot == lot) return g_clRckKept[i].kept = (int)oLo;
        if (g_clRckKeptN >= CL_RCK_LOTS) return -2;
        g_clRckKept[g_clRckKeptN].lot = lot, g_clRckKept[g_clRckKeptN].kept = (int)oLo, g_clRckKeptN++;
        return (int)oLo;
    }
    return -4;
}
static int __cdecl ClIcVersion() { return g_clLive ? CL_IC_VERSION : 0; }
static DWORD __cdecl ClIcPageInCost(int what) { return what == 101 ? (DWORD)SaveNotReplaced() : what == 100 ? (DWORD)g_clSbNet : g_clCostOn && what >= 0 && what < 9 ? g_clCost[what] : 0; }  // docs/384 §7
// docs/1007: EA's live Lot LOD distance, WorldManager [0x11ECBC4]+0xDC (70.0 from the ctor 0xC672A4; Apex LotDetailRange writes it),
// whole metres rounded up; 0 = no world manager or an implausible value (managed then keeps its 250 m ring)
static int ClLodDistAt(DWORD wm) {
    if (!wm || !Readable((const void*)(uintptr_t)(wm + 0xDC), 4)) return 0;
    const float d = *(volatile float*)(uintptr_t)(wm + 0xDC);
    return d > 0.f && d <= 10000.f ? (int)ceilf(d) : 0;  // NaN fails both tests
}
static int __cdecl ClIcLodDist() { return ClLodDistAt(ClWorld()); }
static int __cdecl ClIcCount() { return g_clLive ? g_clSetN : -1; }
static ClU64 __cdecl ClIcId(int i) { return i >= 0 && i < g_clSetN ? g_clSet[i].id : 0; }
// docs/389 N1 (a), ic version 8: the row of a lot in one call (what ts3fixes' Count + Id(i) loop answered: the first row
// with that id, -1 none) and the set generation (changes at every row add / removal / reorder / reset). Sim thread only.
static int __cdecl ClIcIndexOf(DWORD lo, DWORD hi) {
    if (!g_clLive) return -1;
    const LONGLONG t = ClQpc();
    const int k = ClFind(g_clSet, g_clSetN, ClU(lo, hi));
    g_clCxCalls++, g_clCxCmp += k < 0 ? (DWORD)g_clSetN : (DWORD)k + 1, g_clCxTicks += ClQpc() - t;
    ClCostLog(false);
    return k;
}
static DWORD __cdecl ClIcGen() { return g_clLive ? g_clGen : 0; }
// docs/389 N1 (b): LotObjects(lo, hi, ulong[] buf) (MonoArray: max_length +8, elements +16, as UtbIcFetch)
static int __cdecl ClIcLotObjects(DWORD lo, DWORD hi, void* buf) {
    if (!g_clLive || !buf) return -1;
    int r = -1;
    const LONGLONG t = ClQpc();
    __try {
        r = ClLotObjectsInto(ClFindLot(ClU(lo, hi)), (ClU64*)((u8*)buf + 16), *(const LONG*)((const u8*)buf + 8));
    } __except (ClFault(GetExceptionInformation())) {
        r = -1;
    }
    g_clCxLoCalls++, g_clCxLoObjs += r > 0 ? (DWORD)r : 0, g_clCxTicks += ClQpc() - t;
    ClCostLog(false);
    return r;
}
// docs/370 §159.3 (ic version >= 10): this thread's interpreter frames, innermost first, as "<assembly>|<class>|<method>\n" rows
// into out (cap UTF-16 chars, at most CL_CALLER_MAX rows; a row that does not fit is left out whole). ts3fixes' careers gate picks
// the first row outside its own assembly and the EA leave chain (CloudedRhGateCore.PickCaller). Walk = autledger.cpp AsLgFrames
// (ThreadContext +8 current MonoInvocation, +0 parent, +4 RuntimeMethod, RuntimeMethod +8 MonoMethod, docs/130 §1.3 [verified]);
// names = modtime.cpp MdtMethOf (MonoMethod +8 class, +0x18 name; MonoClass +0 image, +0x34 name; MonoImage +0x18 assembly
// name, docs/51 I-544-1 [verified Steam 1.67]). An unreadable name is "?"; returns the chars written, -1 unreadable chain.
static const int CL_CALLER_MAX = 32;
static int ClCallerName(DWORD p, wchar_t* o, int cap) {  // C string at p (cap chars max) into o; '?' when NULL; a fault = the caller's __except
    int n = 0;
    const char* s = (const char*)(uintptr_t)p;
    if (s)
        for (; n < cap && s[n]; n++) o[n] = s[n] > 0x20 && s[n] < 0x7F && s[n] != '|' ? (wchar_t)s[n] : L'_';
    if (!n && cap > 0) o[n++] = L'?';
    return n;
}
static int ClCallerFramesOf(const u8* ctx, wchar_t* out, int cap) {
    int w = 0;
    __try {
        int rows = 0;
        for (const DWORD* f = ctx ? *(const DWORD* const*)(ctx + 8) : NULL; f && rows < CL_CALLER_MAX; f = (const DWORD*)(uintptr_t)f[0], rows++) {
            const u8* rm = (const u8*)(uintptr_t)f[1];
            const DWORD m = rm ? *(const DWORD*)(rm + 8) : 0, k = m ? *(const DWORD*)(uintptr_t)(m + 8) : 0, img = k ? *(const DWORD*)(uintptr_t)k : 0;
            wchar_t row[160];
            int r = ClCallerName(img ? *(const DWORD*)(uintptr_t)(img + 0x18) : 0, row, 48);
            row[r++] = L'|', r += ClCallerName(k ? *(const DWORD*)(uintptr_t)(k + 0x34) : 0, row + r, 48);
            row[r++] = L'|', r += ClCallerName(m ? *(const DWORD*)(uintptr_t)(m + 0x18) : 0, row + r, 48);
            row[r++] = L'\n';
            if (w + r > cap) break;
            memcpy(out + w, row, (size_t)r * sizeof(wchar_t));
            w += r;
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return -1;
    }
    return w;
}
#ifdef TS3N_EA_PORT
// EA 1.69 mapping gate (docs/51 V-737-4): the interpreter invoke entry (Steam 0xE59FD0, EA 0xE5A020) reads the ThreadContext
// TLS index with `mov eax,[idx]` at +6, past a 6-byte entry hook; other bytes = a build this walk was not checked on
static inline bool ClCallerGateOk(const u8* entry, DWORD tlsIdxAddr) {
    return entry && entry[6] == 0xA1 && *(const DWORD*)(entry + 7) == tlsIdxAddr;
}
#endif
// CallerFrames(char[] buf) (MonoArray: max_length +8, UTF-16 elements +16): -2 = EA 1.69 with a failed mapping gate (ts3fixes
// reads StackTrace there), -1 = no interpreter context / unreadable, else the chars written
static int __cdecl ClIcCallerFrames(void* buf) {
#if defined(TS3A_TABLE) && defined(TS3N_EA_PORT)
    if (!ClCallerGateOk((const u8*)(uintptr_t)TS3A(0x00E59FD0), TS3A(0x011F4160))) return -2;  // offsets equal Steam's: docs/51 §737
#endif
    if (!buf) return -1;
    const DWORD idx = *(const DWORD*)(uintptr_t)TS3A(0x011F4160);  // interpreter ThreadContext TLS index, read from the TEB (no last-error reset)
    const DWORD* ext = idx < 64 ? NULL : (const DWORD*)(uintptr_t)__readfsdword(0xF94);
    const u8* ctx = idx < 64 ? (const u8*)(uintptr_t)__readfsdword(0xE10 + idx * 4) : ext && idx < 1088 ? (const u8*)(uintptr_t)ext[idx - 64] : NULL;
    const LONG cap = *(const LONG*)((const u8*)buf + 8);
    return ClCallerFramesOf(ctx, (wchar_t*)((u8*)buf + 16), cap < 0 ? 0 : cap);
}
static DWORD __cdecl ClIcExpect(DWORD lo, DWORD hi, int what) {
    const int k = ClFind(g_clSet, g_clSetN, ClU(lo, hi));
    if (what == 4) return (k < 0 ? 0 : g_clSet[k].defer) | (g_clDefer ? 0x80000000u : 0);  // §41.7: deferred creators; top bit = gates on
    if (what == 5) return k < 0 ? 0 : g_clSet[k].ext;  // §55 ext word (4 is the defer bits)
    if (what == 6) return (DWORD)ClKeepLiveGet(ClU(lo, hi), -1);  // §219: live originals of the last keep page-in
    if (what >= 0x100) { const ClU64 v = ClKeepLiveGet(ClU(lo, hi), (what - 0x100) >> 1); return (what & 1) ? (DWORD)(v >> 32) : (DWORD)v; }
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
static DWORD __cdecl TdIcMerge(int i, int what);  // treedrop.cpp (included after this file), docs/370 §120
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
#ifndef TS3A_RETAIL
static int ClKeepFrom(const void* ms) {  // EA MonoString {vtable, length, UTF-16 at +8}, kept as is: save names need not be ASCII
    g_swKeepName[0] = 0;
    if (!ms || !Readable(ms, 8)) return 1;
    const int n = *(const int*)((const u8*)ms + 4);
    if (n <= 0 || n >= MAX_PATH || !Readable((const u8*)ms + 8, (size_t)n * 2)) return 1;  // taken as no name: the copy answers -1
    memcpy(g_swKeepName, (const u8*)ms + 8, (size_t)n * 2);
    g_swKeepName[n] = 0;
    return 1;
}
static int __cdecl ClIcKeepFrom(const void* ms) { CL_GUARDED(ClKeepFrom(ms)) }
#endif
static int __cdecl ClIcMarkKey(const void* key, DWORD lo, DWORD hi, DWORD oLo, DWORD oHi) { CL_GUARDED(ClMarkKeyStr(key, lo, hi, oLo, oHi)) }
static int ClPageInSyncImpl(ClU64 id);  // clouded-sliced-ops.inl: flushes a sliced page-in in flight first
static int __cdecl ClIcPageIn(DWORD lo, DWORD hi) { CL_GUARDED(ClPageInSyncImpl(ClU(lo, hi))) }
static int __cdecl ClIcDone(DWORD lo, DWORD hi, int rc, int ok) { CL_GUARDED(ClDoneImpl(ClU(lo, hi), rc, ok)) }
static int __cdecl ClIcMark(int op, DWORD lo, DWORD hi, DWORD count, DWORD census, DWORD worth, DWORD flags) { CL_GUARDED(ClMarkImpl(op, ClU(lo, hi), count, census, worth, flags)) }
static int __cdecl ClIcMarkExt(DWORD lo, DWORD hi, DWORD ext) { CL_GUARDED(ClMarkExtImpl(ClU(lo, hi), ext)) }
static int __cdecl ClIcPagedExt(DWORD lo, DWORD hi, DWORD ext) { CL_GUARDED(ClPagedExtImpl(ClU(lo, hi), ext)) }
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
        DWORD err = 0;
        return ClFileLine(L"clouded-create-seen.txt", s, true, 256 * 1024, &err) ? 0 : 1;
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
static const DWORD CL_BS_SITE = TS3A(0x009503F3), CL_BS_FN = TS3A(0x0094FCE0);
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
// ---- docs/370 §65.8 id reserve + page-in remap (on with Born live, docs/418 §9.1; sim thread only) ----
// Reserve: the two calls into the id generator 0x7CFC00 (cdecl, one int arg, u64 in edx:eax) inside the script-create draw
// 0x939680 (0x93968B first draw, 0x9396D7 live-clash redraw) go to ClDrawHook, which redraws while the id is in g_clRes (ids of
// born / paged-out objects, filled by ts3fixes through Reserve op 1). Remap: the stream create's ReserveId call 0x939B94
// (thiscall, ret 8, u64; 0 = a live object holds the saved id) goes to ClReserveHook: only inside a clouded page-in, a failed
// non-zero id is retried with a fresh draw and the old -> new pair kept for ts3fixes (CloudedIdentityCore.Remap). Other creates
// (world load, save load) are untouched: the hook returns EA's answer.
static const DWORD CL_IDGEN = TS3A(0x007CFC00), CL_IDGEN_SITE1 = TS3A(0x0093968B), CL_IDGEN_SITE2 = TS3A(0x009396D7);
static const DWORD CL_RESERVE = TS3A(0x009399F0), CL_RESERVE_SITE = TS3A(0x00939B94);
enum { CL_RES_CAP = 65536, CL_REMAP_MAX = 256, CL_REDRAW_MAX = 64 };  // docs/418 §9.1: 50-100 deferred community lots can hold > 16k ids
static ClU64 g_clRes[CL_RES_CAP];  // open addressing; 0 = empty, 1 = deleted (EA ids are never 0 or 1)
static int g_clResN, g_clResUsed;
static ClU64 g_clRemapOld[CL_REMAP_MAX], g_clRemapNew[CL_REMAP_MAX];
static int g_clRemapN;
static ClU64 g_clRemapFail[CL_REMAP_MAX];  // saved ids whose remap failed (object stayed out), this page-in (cleared at its start)
static int g_clRemapFailN;
static LONG g_clRedraws, g_clRemapFails, g_clCollisions, g_clIdColl0, g_clIdFail0;  // g_clCollisions: stream creates whose saved id was live (expected 0 with the reserve)
static bool g_clReserveLive, g_clRemapMgr;  // g_clRemapMgr: ts3fixes asked for the pairs (ops 5, 10, 13), so it drains them
static_assert(CL_RES_CAP == 1 << 16, "ClResSlot takes the top 16 bits");
static DWORD ClResSlot(ClU64 v) { return (DWORD)((v * 0x9E3779B97F4A7C15ULL) >> 48); }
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
// Save guard review R1 / R2: the saved id is live on this lot with the same resource key, so the object is in already (a page or
// save file loaded beside its own content, or the second try of a half loaded lot). A live id must not reach EA's create as it is
// (0x939B60 returns before the record, the rest of the stream reads out of step), so the record is read to its end as a fresh
// object, which goes at once: the rows the component readers queued (parent link, script bind) name ids and EA skips those of a gone
// object. The object on the lot keeps its id, slot, parent and script. Contained objects are records of their own with their own
// answer: a missing child finds its parent by the saved id, so it links to the one that stands there.
static bool ClBesideLive(DWORD live, DWORD obj) {  // object heads: destroyed bit +0x28, resource key +0x18 (4 dwords)
    return live && obj && live != obj && !(CL_RD(live + 0x28) & 0x400000) && !memcmp((const void*)(uintptr_t)(live + 0x18), (const void*)(uintptr_t)(obj + 0x18), 16);
}
static bool ClBesideSame(DWORD live, DWORD obj, const DWORD* onLot, int n) {
    if (!ClBesideLive(live, obj)) return false;
    for (int i = 0; i < n; i++)
        if (onLot[i] == live) return true;
    return false;
}
// The first try can have loaded a child and not its parent: the child stands unlinked. The parent row the skipped record just queued
// (transform context +0x28 / +0x2C, 0x18 bytes: u64 child, u64 parent, slot, 2 flags; 0x95ADB0 adds, 0x95ABA0 resolves both by id)
// is then handed to the object on the lot. Found by its child id, the last row of the context. Returns rows handed over.
// Only the transform context: the script context's rows at the same place have the same size (u64 id, class name begin / end;
// 0x9501B0 adds), and its drain 0x94FB60 would make a new script for an object on the lot that has none.
// I-1213-34: the resolver writes the child into the parent's slot with no occupied test, and the game runs between the slices of a
// sliced load. So the handed rows are tested when the context ends, right before EA resolves (ClXctxEnd, on a private vtable as the
// script context has): an object that got a parent meanwhile, or whose slot holds another object, stays where it is.
// shortcut: an object that was put down elsewhere goes back to its saved slot (nothing tells it from one that never got its parent);
// compare its position with the record's if a player sees that.
static const DWORD CL_XFORM_KEY = TS3A(0x011E9158);  // transform component key; the component's parent object is at +0x30
static const DWORD CL_SLOT_KEY = TS3A(0x011E9114), CL_SLOT_FIND = TS3A(0x00951890);  // slot component key; its slot by name (thiscall, ret 4), the object in it at +0x1C (as 0x76F820 reads it)
struct ClBesideOps {  // the game calls of ClBesideSkip (selftest: fakes)
    DWORD (*find)(DWORD svc, ClU64 id);
    DWORD (*parent)(DWORD obj);  // its transform parent; 1 = no transform (nothing to link)
    void (*destroy)(DWORD svc, ClU64 id);
    DWORD (*lot)(ClU64 id);
    DWORD (*inSlot)(DWORD svc, ClU64 parent, DWORD slot);  // the object in a parent's slot, 0 = none, no such slot, no parent
    DWORD xvt, xend;                                       // the transform context's vtable and its end slot
};
static DWORD ClBsdFind(DWORD svc, ClU64 id) { return CL_T2(CL_OBJ_FIND, svc, (DWORD)id, (DWORD)(id >> 32)); }
static DWORD ClBsdParent(DWORD obj) {
    const DWORD tc = CL_T1(CL_COMP, obj, CL_RD(CL_XFORM_KEY));
    return tc ? CL_RD(tc + 0x30) : 1;
}
static void ClBsdDestroy(DWORD svc, ClU64 id) { CL_T2(CL_DESTROY_FN, svc, (DWORD)id, (DWORD)(id >> 32)); }
static DWORD ClBsdInSlot(DWORD svc, ClU64 parent, DWORD slot) {
    const DWORD p = ClBsdFind(svc, parent), sc = p ? CL_T1(CL_COMP, p, CL_RD(CL_SLOT_KEY)) : 0, e = sc ? CL_T1(CL_SLOT_FIND, sc, slot) : 0;
    return e ? CL_RD(e + 0x1C) : 0;
}
static ClBesideOps g_clBesideOps = {ClBsdFind, ClBsdParent, ClBsdDestroy, ClFindLot, ClBsdInSlot, CL_XCTX_VT, TS3A(0x0095AD70)};
enum { CL_BESIDE_ROWS = 256 };  // more than that stay unlinked, as before the second try
static ClU64 g_clBesideRow[CL_BESIDE_ROWS];  // child ids of this page-in's handed rows
static DWORD g_clBesideSvc;
static int ClBesideVet(DWORD c) {  // drops handed rows (child id 0: EA finds no object and goes on); returns how many
    const DWORD b = CL_RD(c + 0x28), e = CL_RD(c + 0x2C);
    if (e <= b || (e - b) % 0x18 || !Readable((const void*)(uintptr_t)b, e - b)) return 0;
    int k = 0;
    for (DWORD r = b; r < e; r += 0x18) {
        ClU64* row = (ClU64*)(uintptr_t)r;
        bool away = false;  // the parent left the lot after the older page was written: no link into it, wherever it stands now
        for (int i = 0; i < g_clElseN && !away; i++) away = g_clElse[i] == row[1];
        if (away) {
            row[0] = 0, k++;  // shortcut: the child stands unlinked at its saved transform, as beside-skip's children without a parent
            continue;
        }
        bool ours = false;
        for (int i = 0; i < g_clBesideRows && !ours; i++) ours = g_clBesideRow[i] == row[0];
        const DWORD live = ours ? g_clBesideOps.find(g_clBesideSvc, row[0]) : 0;
        if (!live) continue;
        // +0x14: the child holds the slot; +0x15: the name is a bone, which holds nothing
        const DWORD in = CL_RB(r + 0x14) && !CL_RB(r + 0x15) ? g_clBesideOps.inSlot(g_clBesideSvc, row[1], CL_RD(r + 0x10)) : 0;
        if (g_clBesideOps.parent(live) || (in && in != live)) row[0] = 0, k++;
    }
    return k;
}
static DWORD __fastcall ClXctxEnd(void* self, void*, DWORD a, DWORD b) {  // 0x95AD70: thiscall, 2 stack args, ret 8 [verified capstone]
    ClXctxRestore();
    g_clBesideDropped = ClBesideVet((DWORD)(uintptr_t)self);
    return ((DWORD(__fastcall*)(void*, void*, DWORD, DWORD))(uintptr_t)g_clBesideOps.xend)(self, 0, a, b);
}
static bool ClXctxTake(DWORD c) {  // the context's end runs ClBesideVet
    if (g_clXctx) return true;
    if (!Readable((const void*)(uintptr_t)g_clBesideOps.xvt, sizeof g_clXctxVt)) return false;
    memcpy(g_clXctxVt, (const void*)(uintptr_t)g_clBesideOps.xvt, sizeof g_clXctxVt);
    if (g_clXctxVt[3] != g_clBesideOps.xend) return false;
    g_clXctxVt[3] = (DWORD)(uintptr_t)ClXctxEnd;
    *(DWORD*)(uintptr_t)c = (DWORD)(uintptr_t)g_clXctxVt, g_clXctx = c;
    return true;
}
static void ClXctxTakeSet(const u8* set) {
    const DWORD n = *(const DWORD*)(set + 4), arr = *(const DWORD*)(set + 8);
    if (!arr || n > 64 || !Readable((const void*)(uintptr_t)arr, n * 4)) return;
    for (DWORD i = 0; i < n; i++) {
        const DWORD c = CL_RD(arr + i * 4);
        if (c && Readable((const void*)(uintptr_t)c, 0x30) && ClIsXformCtx(c)) {
            ClXctxTake(c);
            return;
        }
    }
}
static int ClBesideLink(const u8* set, ClU64 fresh, ClU64 live) {
    const DWORD n = *(const DWORD*)(set + 4), arr = *(const DWORD*)(set + 8);
    if (!arr || n > 64 || g_clBesideRows >= CL_BESIDE_ROWS || !Readable((const void*)(uintptr_t)arr, n * 4)) return 0;
    for (DWORD i = 0; i < n; i++) {
        const DWORD c = CL_RD(arr + i * 4);
        if (!c || !Readable((const void*)(uintptr_t)c, 0x30) || !ClIsXformCtx(c)) continue;
        const DWORD b = CL_RD(c + 0x28), e = CL_RD(c + 0x2C);
        if (e <= b || (e - b) % 0x18 || !Readable((const void*)(uintptr_t)(e - 0x18), 0x18)) return 0;
        ClU64* row = (ClU64*)(uintptr_t)(e - 0x18);
        if (row[0] != fresh || !row[1]) return 0;
        if (!ClXctxTake(c)) return 0;  // no test at the end, no hand-over
        row[0] = live, g_clBesideRow[g_clBesideRows++] = live;
        return 1;
    }
    return 0;
}
static volatile LONG g_clBesideAll;
static int ClRemapCount() { return g_clRemapN; }
// mutant: ["the skip cap is silent", "if (++g_clElseN != CL_ELSE_ROWS) return;", "if (++g_clElseN) return;"]
static void ClElseAdd(ClU64 id) {
    g_clElse[g_clElseN] = id;
    if (++g_clElseN != CL_ELSE_ROWS) return;
    ClDoubtAdd(g_clInPageIn);
    Log("clouded: older page lot=0x%016I64X: skip cap of %d records reached, records past it stay and may load twice", g_clInPageIn, (int)CL_ELSE_ROWS);
}
static bool ClBesideSkip(DWORD svc, ClU64 id, DWORD obj, int pair) {
    const bool older = g_clOlderIn && g_clOlderIn == g_clInPageIn;  // docs/1074: skipped also with BesideSkip off
    if (!g_clBesideOn && !older) return false;  // KeepObjects / RecordSkip patch the create site too, also where the skip is off (EA 1.69 default)
    const ClU64 fresh = CL_RD(obj + 8) | (ClU64)CL_RD(obj + 0xC) << 32;
    const DWORD live = g_clBesideOps.find(svc, id), lot = g_clBesideOps.lot(g_clInPageIn);
    const int n = lot ? ClLotObjects(lot) : 0;
    const bool here = ClBesideSame(live, obj, (const DWORD*)(uintptr_t)(n > 0 ? CL_RD(lot + 0x14) : 0), n);
    // mutant: ["a moved object loads twice from an older page", "&& older && g_clElseN", "&& !older && g_clElseN"]
    // docs/1074: an older page still holds what left the lot since (an inventory, another lot): the record goes, the live object stays
    const bool away = !here && older && g_clElseN < CL_ELSE_ROWS && ClBesideLive(live, obj);
    if (g_clRemapOld[pair] != id || (!here && !away)) {
        Log("clouded: identity collision lot=0x%016I64X old=0x%016I64X new=0x%016I64X (the id is live as another object or on another lot)", g_clInPageIn, id, fresh);
        return false;
    }
    g_clRemapN = pair, InterlockedDecrement(&g_clCollisions);  // no pair: binds and the census go on by the saved id
    g_clBesideSvc = svc;
    if (away) {
        ClElseAdd(id);
        ClXctxTakeSet(g_clIo.set);
        Log("clouded: older page lot=0x%016I64X object=0x%016I64X is live off the lot, its record is skipped", g_clInPageIn, id);
    } else if (!g_clBesideOps.parent(live)) ClBesideLink(g_clIo.set, fresh, id);
    g_clBesideOps.destroy(svc, fresh);
    if (here) g_clBesideN++, InterlockedIncrement(&g_clBesideAll);
    return true;
}
// docs/1074: an object moved since the older page onto a lot that is out is not live, so no collision tells: that lot's id
// line of the defer list does (still save-load deferred), or its page's object list (re-clouded since). The record goes,
// the object comes with its own lot.
static bool ClElseSkip(DWORD svc, ClU64 id, DWORD obj) {
    if (!g_clOlderIn || g_clOlderIn != g_clInPageIn || g_clElseN >= CL_ELSE_ROWS) return false;
    if ((CL_RD(obj + 8) | (ClU64)CL_RD(obj + 0xC) << 32) != id) return false;  // only the object this record just made
    bool there = g_clNewerN && bsearch(&id, g_clNewer, g_clNewerN, sizeof(ClU64), ClIdCmp);
    for (int i = 0; g_clDefIdV && i < g_clSetN && !there; i++) {
        if (g_clSet[i].id == g_clInPageIn || !(g_clSet[i].defer & CL_SLDEF)) continue;
        const int dk = ClFind(g_clDefList, g_clDefListN, g_clSet[i].id);
        for (int j = 0; dk >= 0 && j < g_clDefCnt[dk] && !there; j++) there = g_clDefIdV[g_clDefOff[dk] + j] == id;
    }
    if (!there) return false;
    ClElseAdd(id);
    ClXctxTakeSet(g_clIo.set);
    g_clBesideOps.destroy(svc, id);
    Log("clouded: older page lot=0x%016I64X object=0x%016I64X belongs to a lot that is out, its record is skipped", g_clInPageIn, id);
    return true;
}
static ClU64 __cdecl ClDrawHook(int a) { return ClRedraw(g_clDraw(a), a); }
typedef ClU64(__fastcall* ClReserveFn)(void* svc, void* edx, DWORD lo, DWORD hi);
static ClReserveFn g_clReserve = (ClReserveFn)(uintptr_t)CL_RESERVE;
static ClU64 ClReserveRetry(void* svc, ClU64 r, DWORD lo, DWORD hi) {
    if (r || !(lo | hi) || !g_clInPageIn) return r;
    InterlockedIncrement(&g_clCollisions);
    const ClU64 old = lo | (ClU64)hi << 32, nu = g_clReserve(svc, NULL, 0, 0);  // a fresh draw (0x939680, through ClDrawHook)
    if (!nu || g_clRemapN >= CL_REMAP_MAX) {
        InterlockedIncrement(&g_clRemapFails);
        if (g_clRemapFailN < CL_REMAP_MAX) g_clRemapFail[g_clRemapFailN] = old;
        g_clRemapFailN++;  // past CL_REMAP_MAX: ClRemapBindRows refuses the bind (a failed id it cannot name)
        Log("clouded: identity remap-fail lot=0x%016I64X old=0x%016I64X (%s): the object stays out, as EA's failed create", g_clInPageIn, old, nu ? "pair list full" : "no fresh id");
        return 0;  // shortcut: the fresh id stays reserved in EA's table until the next load when the pair list is full
    }
    g_clRemapOld[g_clRemapN] = old, g_clRemapNew[g_clRemapN++] = nu;
    if (!g_clBesideOn) Log("clouded: identity collision lot=0x%016I64X old=0x%016I64X new=0x%016I64X", g_clInPageIn, old, nu);  // else ClBesideSkip decides
    return nu;
}
// docs/418 §9.1: rows of a save-load bind carry the saved ids; an object the remap gave a fresh id binds under that id, a saved id
// whose remap failed (object out, the id may name another live object) binds nothing (id 0: find gives no object). Returns rows
// rewritten, -1 when a failed id was not recorded (the caller skips the bind: held logic stays held, CslFinish post-loads it).
static int ClRemapRowsIn(ClRow* r, int n, const ClU64* old, const ClU64* nu, int pairs, const ClU64* fail, int nf) {
    if (nf > CL_REMAP_MAX) return -1;
    int k = 0;
    for (int i = 0; i < n; i++) {
        const ClU64 v = r[i].lo | (ClU64)r[i].hi << 32;
        ClU64 to = v;
        for (int j = 0; j < pairs && to == v; j++)
            if (old[j] == v) to = nu[j];
        for (int j = 0; j < nf && to == v; j++)
            if (fail[j] == v) to = 0;
        if (to != v) r[i].lo = (DWORD)to, r[i].hi = (DWORD)(to >> 32), k++;
    }
    return k;
}
// No managed identity: nobody drains the pairs, and after CL_REMAP_MAX collisions a remap would fail (object stays out). The binds of
// earlier page-ins are done when the next one starts, so the pairs are dropped there (docs/418 §9.1, no object is ever lost to a full table).
static void ClRemapDrainNative() {
    if (g_clRemapMgr || !g_clRemapN) return;
    Log("clouded: identity remap drain pairs=%d (no managed identity)", g_clRemapN);
    g_clRemapN = 0;
}
static int ClRemapBindRows(ClRow* r, int n) {
    const int k = ClRemapRowsIn(r, n, g_clRemapOld, g_clRemapNew, g_clRemapN, g_clRemapFail, g_clRemapFailN);
    if (k) Log("clouded: saveload bind-remap lot=0x%016I64X rows=%d rewritten=%d fails=%d", g_clInPageIn, n, k, g_clRemapFailN);
    return k;
}
// docs/418 §9.1: a deferred save-load lot's saved ids go into the reserve when it is deferred, so no script create of the session
// draws one (its stream create would fail on a live id: 0x939B60 returns before the record, the rest of the stream reads out of
// step, docs/370 §56 N4). All or nothing: a lot without a complete id line (15), with the hooks not in or too many ids for the set
// (16) is not deferred and loads whole now (vanilla). Ids already in stay in at its page-in (another lot's, or a stale one).
static bool ClResFits(int m) { return g_clResUsed + m <= CL_RES_CAP * 3 / 4; }
static int ClDeferReserveLot(int dk) {
    if (dk < 0 || dk >= g_clDefListN || g_clDefCnt[dk] < 0) return 15;
    if (!g_clReserveLive || !ClResFits(g_clDefCnt[dk])) return 16;
    for (int i = 0; i < g_clDefCnt[dk]; i++) ClResAdd(g_clDefIdV[g_clDefOff[dk] + i]);
    return 0;
}
static void ClDeferUnreserve(ClU64 lot) {
    const int dk = ClFind(g_clDefList, g_clDefListN, lot);
    if (dk < 0 || g_clDefCnt[dk] < 0) return;
    for (int i = 0; i < g_clDefCnt[dk]; i++) ClResDel(g_clDefIdV[g_clDefOff[dk] + i]);
}
static void ClDeferReserveAll() {  // the set was cleared (op 0, ts3fixes at world start): lots still deferred keep theirs
    for (int i = 0; i < g_clSetN; i++)
        if (g_clSet[i].defer & CL_SLDEF) ClDeferReserveLot(ClFind(g_clDefList, g_clDefListN, g_clSet[i].id));
}
static ClU64 __fastcall ClReserveHook(void* svc, void*, DWORD lo, DWORD hi) { return ClReserveRetry(svc, g_clReserve(svc, NULL, lo, hi), lo, hi); }
static const CallSite kClReserveSites[] = {
    {CL_IDGEN_SITE1, CL_IDGEN, (void*)ClDrawHook}, {CL_IDGEN_SITE2, CL_IDGEN, (void*)ClDrawHook}, {CL_RESERVE_SITE, CL_RESERVE, (void*)ClReserveHook}};
// ts3fixes: op 0 clear set + pairs, 1 add id, 2 remove id, 3 set size, 4 has id, 5 pair count, 6..9 pair k (lo = k): old lo, old
// hi, new lo, new hi; 10 drop the pairs read, 11 redraws, 12 remap fails, 13 live (hooks in), 14 collisions seen (expected 0),
// 15 records of objects that stand on the lot are skipped (a second load is safe), 16 records skipped by the last page-in
static int ClReserveImpl(int op, DWORD lo, DWORD hi) {
    const ClU64 v = lo | (ClU64)hi << 32;
    switch (op) {
    case 0: memset(g_clRes, 0, sizeof g_clRes), g_clResN = g_clResUsed = 0, g_clRemapN = g_clRemapFailN = 0, ClDeferReserveAll(); return 0;
    case 1: return ClResAdd(v);
    case 2: return ClResDel(v);
    case 3: return g_clResN;
    case 4: return ClResHas(v) ? 1 : 0;
    case 5: g_clRemapMgr = true; return g_clRemapN;
    case 10: g_clRemapMgr = true, g_clRemapN = 0; return 0;
    case 11: return (int)g_clRedraws;
    case 12: return (int)g_clRemapFails;
    case 14: return (int)g_clCollisions;
    case 13: g_clRemapMgr = true; return g_clReserveLive ? 1 : 0;
    case 15: return g_clReserveLive && g_clBesideOn ? 1 : 0;
    case 16: return g_clBesideN;
    }
    if (op >= 6 && op <= 9 && lo < (DWORD)g_clRemapN) {
        const ClU64 p = op < 8 ? g_clRemapOld[lo] : g_clRemapNew[lo];
        return (int)(op % 2 == 0 ? (DWORD)p : (DWORD)(p >> 32));
    }
    return -1;
}
static int __cdecl ClIcReserve(int op, DWORD lo, DWORD hi) { CL_GUARDED(ClReserveImpl(op, lo, hi)) }
static int ClPageInBody(ClU64 id);
static void ClIdSummary(ClU64 id);
static int ClPageInImpl(ClU64 id) {  // shortcut: a fault inside leaves g_clInPageIn set until its Done (-99) or the next page-in (the fault is logForbid)
    if (ClPageInBusy()) return g_clSwap = ClSrcSwap{}, -2;  // before g_clInPageIn: it belongs to the load that runs; no load, no switch
    g_clInPageIn = id, g_clRemapFailN = 0, ClRemapDrainNative();
    g_clIdColl0 = g_clCollisions, g_clIdFail0 = g_clRemapFails;
    const int r = ClPageInBody(id);
    ClIdSummary(id);
    g_clInPageIn = 0;
    return r;
}
#include "clouded-sliced-ops.inl"  // docs/384 §13 [Clouded] SlicedPageIn: Begin / Step / Flush, the icalls

// ---- docs/382 §8 [Clouded] ImposterVeto=0: a clouded lot draws its stored EA imposter (render-only) ----
// LotRenderer_SetRequest 0xAE6080 (thiscall on the renderer lot+0x364, args mask / on, ret 8) ors or clears request bits at
// renderer+0x2C; LotRenderer_Update 0xAEB2E0 draws the imposter while the mask is 0 (docs/382 §2). Bit 1 comes from the lot
// activation message 0x421FEFD that Lot_SetActive 0xAC20E0 posts (handler 0xAE97C0, call 0xAE9968). renderer+0x18 = its lot
// (set by the renderer init 0xAE5A36) [verified]. With the switch, a raise of bit 1 for a lot that is still in the clouded set
// drops bit 1 only (bits 2 and 4 pass). Runs on the thread that handles lot messages; g_clSet is the sim thread's: a torn
// row read can only miss (no veto, vanilla), never name another lot. Page-in lifts the veto first (ClImpPageIn) and re-posts
// EA's own activation message when the lot is scored active, so the detailed view loads with the objects.
static const DWORD CL_RSET = TS3A(0x00AE6080), CL_MSG_ALLOC = TS3A(0x00AE00A0), CL_MSG_VT = TS3A(0x0107E790), CL_MSG_SEND = TS3A(0x00AB4BC0), CL_MSG_ACTIVE = 0x0421FEFD;
static const u8 kClRset[] = {0x53, 0x8A, 0x5C, 0x24, 0x0C};  // push ebx; mov bl,[esp+0xC]
enum { CL_IMP_EX = 64, CL_IMP_STALE_MS = 3000 };
typedef void(__fastcall* ClRsetFn)(DWORD r, DWORD edx, DWORD mask, DWORD on);
static ClRsetFn g_clRsetOrig;
static bool g_clImpOn;
static volatile LONG g_clImpVetoes, g_clImpClears, g_clImpExempt, g_clImpLogged;
// ts3fixes' push (CbScan, once a second): live mode (not CAS, Build/Buy, Edit Town) and the lots household-scope Sims head
// to. Seqlock: odd = a push is being written. No fresh push = unknown scope = no veto.
static volatile LONG g_clImpSeq, g_clImpLive, g_clImpExN;
static volatile DWORD g_clImpAt, g_clImpLogAt;
static ClU64 g_clImpEx[CL_IMP_EX];
static volatile LONG64 g_clImpPass;  // the lot whose page-in started: no longer vetoed
static ClU64 g_clImpKicked;          // the lot ClImpPageIn re-activated (sim thread)
// 0 = veto bit 1; else why it passes: 1 not a bit-1 raise or switch off, 2 no fresh live-mode push (unknown scope), 3 renderer
// or lot unreadable (unknown scope), 4 edit mode WM+0x1B4, 5 not clouded, 6 paging in, 7 the active lot (id at WM+0x170),
// 8 the household's home lot or a household Sim's destination (ts3fixes' push)
static int ClImpWhy(DWORD wm, DWORD r, DWORD mask, DWORD on, DWORD now) {
    if (!g_clImpOn || !on || !(mask & 1)) return 1;
    const LONG seq = g_clImpSeq;
    if ((seq & 1) || g_clImpLive != 1 || !g_clImpAt || now - g_clImpAt > CL_IMP_STALE_MS) return 2;
    if (!r || !Readable((const void*)(uintptr_t)r, 0x30)) return 3;
    const DWORD lot = CL_RD(r + 0x18);
    if (!lot || !Readable((const void*)(uintptr_t)lot, 0x410) || CL_RD(lot) != CL_LOT_VT || CL_RD(lot + 0x364) != r) return 3;
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0x1B8)) return 3;
    if (CL_RD(wm + 0x1B4)) return 4;
    const ClU64 id = CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32;
    if (ClFind(g_clSet, g_clSetN, id) < 0) return 5;
    if ((ClU64)InterlockedCompareExchange64(&g_clImpPass, 0, 0) == id || g_clReq == id) return 6;
    if (ClIsActiveLot(wm, id)) return 7;
    const LONG n = g_clImpExN;
    for (LONG i = 0; i < n && i < CL_IMP_EX; i++)
        if (g_clImpEx[i] == id) return 8;
    return g_clImpSeq != seq ? 2 : 0;  // a push landed while reading: unknown
}
static void __fastcall ClRsetHook(DWORD r, DWORD, DWORD mask, DWORD on) {
    if (g_clImpOn && on && (mask & 1)) {
        int why = 3;
        __try {
            why = ClImpWhy(ClWorld(), r, mask, on, GetTickCount());
        } __except (EXCEPTION_EXECUTE_HANDLER) {
            why = 3;
        }
        if (why == 0) InterlockedIncrement(&g_clImpVetoes), mask &= ~1u;  // mask 0 left: EA's call changes nothing
        else if (why >= 6) InterlockedIncrement(&g_clImpExempt);
    }
    g_clRsetOrig(r, 0, mask, on);
}
// EA's activation message, as Lot_SetActive 0xAC2133..0xAC2177 builds it (pool alloc 0xC, vtable, ref, byte +8 = on)
static bool ClImpKick(DWORD lot, u8 on) {
    const DWORD m = ((DWORD(__cdecl*)(DWORD))(uintptr_t)CL_MSG_ALLOC)(0xC);
    if (!m) return false;
    CL_RD(m) = CL_MSG_VT;
    InterlockedExchange((volatile LONG*)(uintptr_t)(m + 4), 0);
    CL_T0(CL_RD(CL_RD(m) + 4), m);
    CL_RB(m + 8) = on;
    ((void(__fastcall*)(DWORD, DWORD, DWORD, DWORD))(uintptr_t)CL_MSG_SEND)(lot, 0, CL_MSG_ACTIVE, m);
    CL_T0(CL_RD(CL_RD(m) + 8), m);
    return true;
}
static void ClImpPageIn(DWORD lot, ClU64 id) {
    if (!g_clImpOn) return;
    InterlockedExchange64(&g_clImpPass, (LONG64)id);
    if (CL_RB(lot + 0xC1) && ClImpKick(lot, 1)) g_clImpKicked = id, InterlockedIncrement(&g_clImpClears);
}
static void ClImpDone(ClU64 id, bool clouded) {  // clouded: the page-in failed and the lot stays in the set
    if (!g_clImpOn || !clouded) return;
    InterlockedExchange64(&g_clImpPass, 0);
    const DWORD lot = g_clImpKicked == id ? ClFindLot(id) : 0;
    if (lot) ClImpKick(lot, 0);  // back to the imposter: the lot is still empty
    g_clImpKicked = 0;
}
static void ClImpLog(const char* when) {
    if (g_clImpOn) Log("clouded: imposter %s vetoes=%ld clears=%ld exempt=%ld", when, (long)g_clImpVetoes, (long)g_clImpClears, (long)g_clImpExempt);
}
// ts3fixes: op 0 begin a push (lo = 1 live mode), 1 add a household destination lot (lo, hi), 2 end the push; 3 the vetoes.
// -1 = switch off (ts3fixes stops pushing). Sim thread only.
static int ClImpGateImpl(int op, DWORD lo, DWORD hi) {
    if (!g_clImpOn) return -1;
    switch (op) {
    case 0: InterlockedIncrement(&g_clImpSeq), g_clImpExN = 0, g_clImpLive = lo == 1 ? 1 : 0; return 0;
    case 1:
        if (!(g_clImpSeq & 1)) return -2;
        if (g_clImpExN >= CL_IMP_EX) return g_clImpLive = 0, -3;  // too many to hold: unknown scope, no veto
        g_clImpEx[g_clImpExN] = lo | (ClU64)hi << 32, g_clImpExN = g_clImpExN + 1;
        return g_clImpExN;
    case 2:
        if (!(g_clImpSeq & 1)) return -2;
        g_clImpAt = GetTickCount(), InterlockedIncrement(&g_clImpSeq);
        if (g_clImpVetoes != g_clImpLogged && g_clImpAt - g_clImpLogAt >= 60000) g_clImpLogAt = g_clImpAt, g_clImpLogged = g_clImpVetoes, ClImpLog("live");  // at most once a minute
        return (int)g_clImpVetoes;
    case 3: return (int)g_clImpVetoes;
    }
    return -1;
}
static int __cdecl ClIcImposterGate(int op, DWORD lo, DWORD hi) { CL_GUARDED(ClImpGateImpl(op, lo, hi)) }
static void ClImpQuit() {
    ClImpLog("summary");
    InterlockedIncrement(&g_clImpSeq), g_clImpExN = 0, g_clImpLive = 0, g_clImpAt = 0, InterlockedIncrement(&g_clImpSeq);
    InterlockedExchange64(&g_clImpPass, 0), g_clImpKicked = 0;
    g_clImpVetoes = g_clImpClears = g_clImpExempt = g_clImpLogged = 0, g_clImpLogAt = 0;
}

// docs/1001: a carried (still deferred) lot's next defer row: its row of this load unchanged, plus its T0. -3 no staging, -4 not deferred
static int ClCarryStage(ClU64 id, ClU64 t0) {
    if (g_clStageN < 0 || g_clStageN >= CL_MAX) return -3;
    const int k = ClFind(g_clDefList, g_clDefListN, id), s = ClFind(g_clSet, g_clSetN, id);
    if (k < 0 || s < 0 || !(g_clSet[s].defer & CL_SLDEF)) return -4;
    g_clStage[g_clStageN] = g_clDefList[k];
    g_clStage[g_clStageN].defer = 0, g_clStage[g_clStageN].ext = ClExtDeferred(g_clDefList[k].ext), g_clStage[g_clStageN].gen = 0, g_clStage[g_clStageN].seal = 0, g_clStage[g_clStageN].t0 = ClCarryRowT0(true, t0);
    return ++g_clStageN;
}
// save-load defer ICs: op 0 begin staging (source of lot id), 1 add row, 4 add a vacant-home row, 2 drop the staging, 3 arm (lo 1) / disarm the deferral,
// 5 a carried lot's row (docs/1001: count = t0 lo, census = t0 hi)
static int __cdecl ClIcDeferStage(int op, DWORD lo, DWORD hi, DWORD count, DWORD census, DWORD worth) {
    if (!g_clLive || !g_clSaveLoad) return -1;
    if (op == 0) {
        g_clStageN = -1;
        int ok = 0;
        __try {
            const DWORD lot = ClFindLot(ClU(lo, hi));
            ok = lot && ClSource(lot, g_clStageSrc);
        } __except (ClFault(GetExceptionInformation())) {
        }
        if (ok) g_clStageN = 0;
        return ok ? 0 : -2;
    }
    if (op == 2) return g_clStageN = -1, 0;
    if (op == 3) return g_clArmed = lo != 0, 0;  // ts3fixes arms it when its hold hook went in and both switches are on
    if (op == 5) return ClCarryStage(ClU(lo, hi), ClU(count, census));  // docs/1001: a carried lot keeps its load row, t0 = census:count (hi:lo)
    if (op == 6) {  // count = the ensure-gate word (CloudedCore.EnsurePack) of the row just staged by op 1 / 4
        if (g_clStageN <= 0 || g_clStage[g_clStageN - 1].id != ClU(lo, hi)) return -3;
        return g_clStage[g_clStageN - 1].ext = ClExtDeferred(count), g_clStageN;
    }
    if ((op != 1 && op != 4) || g_clStageN < 0 || g_clStageN >= CL_MAX) return -3;
    memset(&g_clStage[g_clStageN], 0, sizeof g_clStage[0]);
    g_clStage[g_clStageN].id = ClU(lo, hi), g_clStage[g_clStageN].count = count, g_clStage[g_clStageN].census = census;
    g_clStage[g_clStageN].worth = worth, g_clStage[g_clStageN].flags = op == 4 ? CL_VACANT : 0;  // op 4: a vacant home (CloudedCore.VacantRow)
    const int sk = ClFind(g_clSet, g_clSetN, g_clStage[g_clStageN].id);  // §218.1: a born keep row of this session keeps its keep bit
    if (sk >= 0 && !(g_clSet[sk].defer & CL_SLDEF)) g_clStage[g_clStageN].flags |= g_clSet[sk].flags & CL_KEEPS;
    return ++g_clStageN;
}
// 1 = the defer list the load used names this game and clock time; 0 = not (ts3fixes then pages every deferred lot in at once)
static int ClDeferMatchPure(ClU64 lg, ClU64 lt, ClU64 g, ClU64 t) { return lg && lg == g && lt == t ? 1 : 0; }
// docs/370 §10.3: the deferred lots read the save's .nhd later; a save, a travel save or Save As rewrites that file. So at the
// match the file is copied to lw\clouded\saveload-source.nhd, kept only when the original's size + time still equal the load's pin
// before and after the copy (the copy is the file EA read); page-ins read the copy. A failed copy keeps the original (its pin
// refuses a changed file: -4). Removed at world quit.
static wchar_t g_clSnap[MAX_PATH];
static bool ClSnapPath(wchar_t* out) { return ClRoot() && _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%ssaveload-source.nhd", g_clRoot) > 0; }
// this load's own copy, still the file the pin names; else NULL (a leftover of an earlier session is never read)
static const wchar_t* ClSnapHeld() {
    ClU64 s = 0, t = 0;
    return g_clSnap[0] && ClStat(g_clSnap, &s, &t) && s == g_clDefSize && t == g_clDefTime ? g_clSnap : NULL;
}
static void ClSnapDrop() {
    if (g_coSnapLeft > 0) CoDrain("snapshot drop");  // docs/395: a copy still running
    else CoPoll();  // or done and not applied yet
    if (g_clSnap[0]) DeleteFileW(g_clSnap), g_clSnap[0] = 0;
}
// docs/12392 §2: the old save was renamed or copied to a .keep folder: a later page-in reads it there (same size and time only)
static void ClSrcMoved(const wchar_t* old, const wchar_t* now) {
    if (g_coSnapLeft > 0) CoDrain("save kept aside");  // the worker may still be reading the old path
    else CoPoll();
    const size_t n = wcslen(old);
    for (wchar_t* p : {g_clDefSrc, g_clDefFrom}) {
        wchar_t to[MAX_PATH];
        ClU64 s = 0, t = 0;
        // mutant: ["X.sims3 matches X.sims3.keep", "|| p[n] != L'\\\\') continue;", ") continue;"]
        if (_wcsnicmp(p, old, n) || p[n] != L'\\') continue;
        // mutant: ["a changed file is switched to", "&& s == g_clDefSize && t == g_clDefTime) wcscpy_s", ") wcscpy_s"]
        if (PathFmt(to, L"%s%s", now, p + n) && ClStat(to, &s, &t) && s == g_clDefSize && t == g_clDefTime) wcscpy_s(p, MAX_PATH, to);
        else Log("clouded: page-in source NOT moved to the kept folder, size or time differs %S", ClRel(p));
    }
}
// docs/395 [Clouded] Offload snap: the sim-thread end of a worker copy (CoRunSnap = the file steps below), same line
static void ClSnapApply(CoJob* j) {
    if (wcscmp(j->a, g_clDefSrc) || j->size != g_clDefSize || j->time != g_clDefTime) {  // posted by an earlier load: never this load's source
        Log("clouded: saveload source snapshot of an earlier load ignored %S", ClRel(j->a));
        return;
    }
    const bool ok = j->ok == 1, pin = j->r[3] != 0;
    if (ok) wcscpy_s(g_clSnap, j->b), wcscpy_s(g_clDefFrom, j->b), g_clDefSize = j->r[1], g_clDefTime = j->r[2];
    Log("clouded: saveload source snapshot %s size=%I64u us=%lu %S%s", ok ? "ok" : "FAILED", j->r[0], j->us, ClRel(j->a),
        ok ? " (worker)" : pin ? " (copy failed: page-ins read the original, pinned)" : " (the .nhd changed since the load: page-ins refuse -4)");
}
static void ClSnapTake() {
    wchar_t to[MAX_PATH] = {};
    if (CoSnapOn()) {  // docs/395: the copy on the worker; a deferred page-in drains first (ClPageInPrep)
        CoJob* j = g_coSnapLeft > 0 ? NULL : CoNew(CO_SNAP);
        if (j) {
            wcscpy_s(j->a, g_clDefSrc), j->size = g_clDefSize, j->time = g_clDefTime, j->apply = ClSnapApply;
            if (ClSnapPath(to)) DeleteFileW(to), wcscpy_s(j->b, to);  // a leftover goes first
            CoPost(j);
        }
        return;
    }
    ClU64 s0 = 0, t0 = 0, s1 = 0, t1 = 0, cs = 0, ct = 0;
    const LONGLONG q = ClQpc();
    if (ClSnapPath(to)) DeleteFileW(to);  // a leftover goes first
    const bool pin = ClStat(g_clDefSrc, &s0, &t0) && s0 == g_clDefSize && t0 == g_clDefTime;
    const bool ok = pin && to[0] && CopyFileW(g_clDefSrc, to, FALSE) && ClStat(g_clDefSrc, &s1, &t1) && s1 == s0 && t1 == t0 && ClStat(to, &cs, &ct) && cs == s0;
    if (ok) wcscpy_s(g_clSnap, to), wcscpy_s(g_clDefFrom, to), g_clDefSize = cs, g_clDefTime = ct;
    else if (pin && to[0]) DeleteFileW(to);
    Log("clouded: saveload source snapshot %s size=%I64u us=%lu %S%s", ok ? "ok" : "FAILED", s0, ClUs(ClQpc() - q), ClRel(g_clDefSrc),
        ok ? "" : pin ? " (copy failed: page-ins read the original, pinned)" : " (the .nhd changed since the load: page-ins refuse -4)");
}
static int __cdecl ClIcDeferMatch(DWORD gLo, DWORD gHi, DWORD tLo, DWORD tHi) {
    const int m = ClDeferMatchPure(g_clDefGuid, g_clDefTicks, ClU(gLo, gHi), ClU(tLo, tHi));
    if (m && g_clDefN && !g_clSnap[0] && ClNhdFile(g_clDefSrc)) ClSnapTake();
    // docs/51 I-712-4 (clock restored by EndLoadObjects) is open: both sides logged, a mismatch names which part differs
    Log("clouded: saveload defer-match %s list guid=%016I64x ticks=%016I64x load guid=%016I64x ticks=%016I64x deferred=%d", m ? "yes" : "NO",
        g_clDefGuid, g_clDefTicks, ClU(gLo, gHi), ClU(tLo, tHi), g_clDefN);
    return m;
}
static DWORD ClIdsIn(const ClU64* want, int nw, const ClU64* on, int no) {
    DWORD r = 0;
    int at = 0;  // both lists mostly have the same order: go on behind the last hit, then around
    for (int i = 0; i < nw; i++)
        for (int j = 0; j < no; j++) {
            const int q = at + j < no ? at + j : at + j - no;
            if (want[i] == on[q]) { r++, at = q + 1 < no ? q + 1 : 0; break; }
        }
    return r;
}
static DWORD ClDeferRowOn(int dk) {
    __try {
        const DWORD lot = ClFindLot(g_clDefList[dk].id);
        const int c = g_clDefCnt[dk] > 0 && g_clDefIdV ? ClLotObjectsInto(lot, NULL, 0) : 0;
        if (c <= 0) return 0;
        ClU64* on = (ClU64*)malloc((size_t)c * sizeof(ClU64));
        const DWORD r = on && ClLotObjectsInto(lot, on, c) == c ? ClIdsIn(g_clDefIdV + g_clDefOff[dk], g_clDefCnt[dk], on, c) : 0;
        free(on);
        return r;
    } __except (ClFault(GetExceptionInformation())) {
        return 0;
    }
}
static int __cdecl ClIcDeferCount() { return g_clLive ? g_clDefN : -1; }
static int __cdecl ClIcBound(int i) { return i < 0 ? g_clBoundN : i < g_clBoundN ? (int)g_clBound[i] : -1; }
// the defer list row of a lot (0 count, 1 census); ~0 = not listed
// what 4 (sec. 233): how many of the lot's saved objects are on it now; what 5: how many the list names (~0 = no complete id line)
static DWORD __cdecl ClIcDeferRow(DWORD lo, DWORD hi, int what) {
    const int k = ClFind(g_clDefList, g_clDefListN, ClU(lo, hi));
    if (k < 0) return ~0u;
    if (what == 4) return ClDeferRowOn(k);
    if (what == 5) return g_clDefCnt[k] < 0 ? ~0u : (DWORD)g_clDefCnt[k];
    if (what == 2 || what == 3) return (DWORD)(what == 2 ? g_clDefList[k].t0 : g_clDefList[k].t0 >> 32);  // docs/1001: a carried row's T0 (0 = none)
    return what ? g_clDefList[k].census : g_clDefList[k].count;
}
// list mismatch: every deferred lot in now, from the EndLoadObjects pre-hook (the load's reader still live; EA's post-loads follow)
static int ClLoadNowOne(ClU64 id) { CL_GUARDED(ClPageInImpl(id)) }  // sec. 233: a fault in one lot leaves the others their load
static int (*g_clLoadNowOne)(ClU64) = ClLoadNowOne;  // selftest: a fake
// A lot that is in (0 / -21) but whose objects did not all get their saved script is not in: -24, its row stays and the save is refused.
static int ClLoadNowRc(int rc, DWORD objects, int bound, int rows) {
    if (rc != 0 && rc != -21) return rc;
    // a repair load skips what stands on the lot: if only objects without a saved script were missing, no row has to bind
    if (!bound && !rows && g_clBindRan && g_clBesideN > 0) return rc;
    return !objects || !(rows <= 0 || bound != rows) ? rc : -24;
}
static int ClLoadNowImpl() {
    int fail = 0;
    g_clInLoad = true;
    __try {
        for (int i = g_clSetN - 1; i >= 0; i--) {
            if (!(g_clSet[i].defer & CL_SLDEF)) continue;
            const ClU64 id = g_clSet[i].id;
            const DWORD objects = g_clSet[i].count;
            const int one = g_clLoadNowOne(id);  // on its own line: it sets g_clBoundB / W, and as an argument beside them the compiler read them first (the lot before)
            const int rc = ClLoadNowRc(one, objects, g_clBoundB, g_clBoundW);
            if (rc == -24) Log("clouded: ERROR saveload load-now lot=0x%016I64X bound %d of %d save indexes, %lu objects: their saved scripts are missing, the lot counts as out", id, g_clBoundB, g_clBoundW, objects);
            ClDoneImpl(id, rc, 1);
            fail += rc != 0;
            if (i > g_clSetN) i = g_clSetN;
        }
    } __finally {
        g_clInLoad = false;  // a fault must not leave it set: every later lot load would skip the thunk's checks
    }
    return fail;
}
static int __cdecl ClIcDeferLoadNow() { CL_GUARDED(ClLoadNowImpl()) }
// census dump (vanilla reference for the saveload-roundtrip gate): op 0 begin, 1 add, 2 write lw\clouded\census\<world key>.txt,
// 3 read row (what 0 count, 1 census; ~0 none)
static ClLot g_clCen[4096];
static int g_clCenN, g_clCenRead = -1;
static bool ClCensusPath(wchar_t* f) {
    char wk[128];
    ClKey(g_clWorld, wk, sizeof wk);
    if (!ClRoot() || !g_clWorld[0]) return false;
    wchar_t d[MAX_PATH];
    _snwprintf_s(d, MAX_PATH, _TRUNCATE, L"%scensus", g_clRoot), CreateDirectoryW(d, NULL);
    return _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%S.txt", d, wk) > 0;
}
static DWORD __cdecl ClIcCensus(int op, DWORD lo, DWORD hi, DWORD count, DWORD census) {
    wchar_t f[MAX_PATH];
    if (op == 0) return g_clCenN = 0, g_clCenRead = -1, 0;
    if (op == 1) {
        if (g_clCenN >= 4096) return ~0u;
        g_clCen[g_clCenN].id = ClU(lo, hi), g_clCen[g_clCenN].count = count, g_clCen[g_clCenN].census = census, g_clCen[g_clCenN].worth = 0, g_clCen[g_clCenN].flags = 0, g_clCen[g_clCenN].defer = 0, g_clCen[g_clCenN].ext = 0, g_clCen[g_clCenN].gen = 0;
        return ++g_clCenN;
    }
    if (op == 2) {
        static char buf[4096 * 48 + 64];
        int k = _snprintf_s(buf, sizeof buf, _TRUNCATE, "# clouded census 1\n");
        for (int i = 0; i < g_clCenN && k > 0; i++) {
            const int m = _snprintf_s(buf + k, sizeof buf - k, _TRUNCATE, "%016I64x %lu %08lx 0 0\n", g_clCen[i].id, g_clCen[i].count, g_clCen[i].census);
            k = m < 0 ? -1 : k + m;
        }
        const bool ok = k > 0 && ClCensusPath(f) && ClWriteAll(f, buf, (DWORD)k);
        g_clCenRead = -1;
        return ok ? (DWORD)g_clCenN : ~0u;
    }
    if (g_clCenRead < 0) {
        DWORD n = 0;
        u8* p = ClCensusPath(f) ? ClReadAll(f, &n) : NULL;
        g_clCenRead = g_clCenN = p ? ClParseList((const char*)p, n, g_clCen, 4096) : 0;
        free(p);
    }
    const int k = ClFind(g_clCen, g_clCenN, ClU(lo, hi));
    return k < 0 ? ~0u : count ? g_clCen[k].census : g_clCen[k].count;
}
#include "clouded-destroyrec.inl"  // docs/384 §4.1 r2k [Clouded] DestroyRecord: the destroy ring and its icalls
#include "clouded-writehash.inl"  // docs/12390 job 5: the record hash of the change check
// Bytes from p to the end of its Boehm block (same header lookup as monojit GcSize / GC_base 0x00E4DC30, uncapped); 0 = none.
static unsigned ClRwhGcRoom(const void* p) {
    __try {
        const DWORD a = (DWORD)(uintptr_t)p;
        const DWORD* top = *(const DWORD* const*)(uintptr_t)(TS3A(0x01233318) + (a >> 22) * 4);
        const DWORD hdr = top ? top[(a >> 12) & 0x3FF] : 0;
        if (hdr <= 0xFFF) return 0;
        const DWORD bytes = *(const DWORD*)(uintptr_t)hdr * 4, off = a & 0xFFF;
        if (!bytes) return 0;
        if (bytes <= 2048) return bytes - off % bytes;  // small objects: blocks of one size from the page start
        return off < bytes ? bytes - off : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return 0;
    }
}
// Re-cloud byte stamp (CloudedIdentity CiWalk): records [from, to) of objs hashed on the calling thread plus threads - 1 more.
// Returns the rank / type mismatches seen, -1 on a bad range. Writes only into the four managed value arrays given.
static int __cdecl ClIcRecHash(const u8* objs, const u8* fmts, u8* hashes, u8* status, u8* bytes, u8* arrlen, int from, int to, int threads) {
    const u8* all[] = {objs, fmts, hashes, status, bytes, arrlen};
    for (const u8* a : all)
        if (!a || from < 0 || to < from || (unsigned)to > *(const unsigned*)(a + 8)) return -1;
    static ClRwhOut out[256];
    g_clRwhRoom = ClRwhGcRoom, g_clRwhOdd = 0;
    for (int at = from; at < to; at += 256) {
        const int n = to - at < 256 ? to - at : 256;
        ClRwhHashAll((const u8* const*)(objs + 16) + at, (const int*)(fmts + 16) + at, n, out, threads);
        for (int i = 0; i < n; i++) {
            ((ClRwhU64*)(hashes + 16))[at + i] = out[i].hash;
            ((int*)(status + 16))[at + i] = out[i].status;
            ((int*)(bytes + 16))[at + i] = (int)out[i].bytes;
            ((int*)(arrlen + 16))[at + i] = out[i].arrlen;
        }
    }
    return (int)g_clRwhOdd;
}
#include "clouded-journal.inl"  // docs/389 N2 [Clouded] LotJournal: the create ring (object event 4 node) and its icalls

static bool g_clIcOk;
static const struct { const char* name; const void* fn; } kClIcs[] = {  // file scope: the selftest checks the stub table covers it
        {"Ts3Fixes.CloudedNative::Version", (const void*)ClIcVersion}, {"Ts3Fixes.CloudedNative::Count", (const void*)ClIcCount},
        {"Ts3Fixes.CloudedNative::Id", (const void*)ClIcId},           {"Ts3Fixes.CloudedNative::Expect", (const void*)ClIcExpect},
        {"Ts3Fixes.CloudedNative::PageIn", (const void*)ClIcPageIn},   {"Ts3Fixes.CloudedNative::Done", (const void*)ClIcDone},
        {"Ts3Fixes.CloudedNative::Mark", (const void*)ClIcMark},       {"Ts3Fixes.CloudedNative::Clock", (const void*)ClIcClock},
        {"Ts3Fixes.CloudedNative::Open", (const void*)ClIcOpen},       {"Ts3Fixes.CloudedNative::Quit", (const void*)ClIcQuit},
        {"Ts3Fixes.CloudedNative::LotCount", (const void*)ClIcLotCount}, {"Ts3Fixes.CloudedNative::Log", (const void*)ClIcLog},
        {"Ts3Fixes.CloudedNative::ListRow", (const void*)ClIcListRow}, {"Ts3Fixes.CloudedNative::MarkExt", (const void*)ClIcMarkExt},
        {"Ts3Fixes.CloudedNative::PagedExt", (const void*)ClIcPagedExt},
        {"Ts3Fixes.CloudedNative::Seen", (const void*)ClIcSeen}, {"Ts3Fixes.CloudedNative::LodDist", (const void*)ClIcLodDist},
        {"Ts3Fixes.CloudedNative::TakeRequest", (const void*)ClIcTakeRequest},
        {"Ts3Fixes.CloudedNative::RecHash", (const void*)ClIcRecHash},  // re-cloud byte stamp (ic version 22)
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
        {"Ts3Fixes.CloudedNative::TreeMerge", (const void*)TdIcMerge},  // docs/370 §120 (treedrop.cpp)
        {"Ts3Fixes.CloudedNative::PageInCost", (const void*)ClIcPageInCost},
        {"Ts3Fixes.CloudedNative::DeferStage", (const void*)ClIcDeferStage}, {"Ts3Fixes.CloudedNative::DeferMatch", (const void*)ClIcDeferMatch},  // docs/370 §10.1
        {"Ts3Fixes.CloudedNative::DeferCount", (const void*)ClIcDeferCount}, {"Ts3Fixes.CloudedNative::Bound", (const void*)ClIcBound},
        {"Ts3Fixes.CloudedNative::Carry", (const void*)ClIcCarry},  // docs/1001
        {"Ts3Fixes.CloudedNative::KeepFrom", (const void*)ClIcKeepFrom},
        {"Ts3Fixes.CloudedNative::DeferRow", (const void*)ClIcDeferRow},     {"Ts3Fixes.CloudedNative::DeferLoadNow", (const void*)ClIcDeferLoadNow},
        {"Ts3Fixes.CloudedNative::Census", (const void*)ClIcCensus},
        {"Ts3Fixes.CloudedNative::PageInSlice", (const void*)ClIcPageInSlice}, {"Ts3Fixes.CloudedNative::PageInSliced", (const void*)ClIcPageInSliced},  // docs/384 §12.1 / §13
        {"Ts3Fixes.CloudedNative::ImposterGate", (const void*)ClIcImposterGate},  // docs/382 §8 (ic version >= 6)
        {"Ts3Fixes.CloudedNative::DestroyRec", (const void*)ClIcDestroyRec}, {"Ts3Fixes.CloudedNative::DestroyRecId", (const void*)ClIcDestroyRecId},  // docs/384 §4.1 r2k (ic version >= 7)
        {"Ts3Fixes.CloudedNative::LotJournal", (const void*)ClIcLotJournal}, {"Ts3Fixes.CloudedNative::LotJournalId", (const void*)ClIcLotJournalId},  // docs/389 N2 (ic version >= 9)
        {"Ts3Fixes.CloudedNative::IndexOf", (const void*)ClIcIndexOf}, {"Ts3Fixes.CloudedNative::Gen", (const void*)ClIcGen},  // docs/389 N1 (ic version 8)
        {"Ts3Fixes.CloudedNative::LotObjects", (const void*)ClIcLotObjects},
        {"Ts3Fixes.CloudedNative::CallerFrames", (const void*)ClIcCallerFrames},  // docs/370 §159.3 (ic version >= 10)
        {"Ts3Fixes.CloudedNative::Prefetch", (const void*)ClIcPrefetch},  // docs/395 (ic version 11)
        {"Ts3Fixes.CloudedNative::RcKeep", (const void*)ClIcRcKeep},  // docs/370 §217.6 (ic version 12)
};
static void ClRegisterIcs() {
    if (g_clIcOk || !g_asAddIc) return;
    for (const auto& ic : kClIcs) g_asAddIc(ic.name, ic.fn);
    g_clIcOk = true;
}
// viewer channel code 38 (unseen.cpp UtViewerMsg): 1 = CloudedNative is registered (ts3fixes calls it only then). With clouding
// off the first ask registers the stubs (docs/370 §113): an unguarded CloudedNative call then gets the "none" value, not EIP 0.
// [Clouded] SaveLoad (docs/370 §10.1): the ICs go in at ts3fixes' first ask (main menu), so it can arm the deferral before the
// first save load of the session (else they register only inside that load's first lot, after the defer decision is needed)
static bool IcClLive() { return g_clLive; }
static u8 ClReadyMsg() {
    if (!g_clLive) ClRegisterStubs();
    else if (g_clSaveLoad) ClRegisterIcs();
    return g_clLive && g_clIcOk ? 1 : 0;
}

// docs/370 §10.3: DBPF 0xFB2600 vtable slot +0x18 (open: thiscall (mode, flags, 0), ret 0xC, bool in al). Any thread may open a
// package; only a read-only .nhd open with no world loaded is recorded (the save load's, on the main thread).
typedef DWORD(__fastcall* ClPkgOpenFn)(ClP, ClP, DWORD, DWORD, DWORD);
static ClPkgOpenFn g_clPkgOpen;
static void ClNhdSeen(DWORD pkg, DWORD mode) {
    const DWORD wm = ClWorld();
    const bool up = wm && Readable((const void*)(uintptr_t)wm, 0xB4) && CL_RB(wm + 0x41);
    wchar_t p[MAX_PATH];
    if (!ClNhdTake(mode, up) || !ClPkgPath(pkg, p) || !ClNhdFile(p)) return;
    wcscpy_s(g_clNhd, p), g_clNhdPkg = pkg;
    if (InterlockedIncrement(&g_clNhdSeen) <= 64) Log("clouded: saveload source open %S (read, no world up): the page-in source of this load's deferred lots", ClRel(p));
}
static DWORD __fastcall ClPkgOpenHook(ClP pkg, ClP edx, DWORD mode, DWORD flags, DWORD x) {
    const DWORD r = g_clPkgOpen(pkg, edx, mode, flags, x);
    if (r & 0xFF) {
        __try {
            ClNhdSeen((DWORD)(uintptr_t)pkg, mode);
        } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        }
    }
    return r;
}
// ClBesideSkip per edition. Verified = bytes and struct offsets read in that exe (docs/handoff/save-beside-skip-1213.md: Steam 1.67 and
// EA 1.69; not retail 1.67). [Clouded] BesideSkip: default 1 on Steam, 0 on EA 1.69 (no live run there yet: it decides what a save
// writes). Off = the old remap, Reserve(15) 0, a partial lot's save is refused.
static const bool CL_BESIDE_VERIFIED = TS3A_PICK(true, true, false);
static const int CL_BESIDE_DEF = TS3A_PICK(1, 0, 0);
static bool ClBesideArm(bool verified, bool want) {
    if (!verified) { Log("SKIP clouded: beside-skip off: exe edition not verified"); return false; }
    if (!want) { Log("SKIP clouded: beside-skip off: BesideSkip=0"); return false; }
    return g_clKeepOn || g_rkOn || PatchCalls("clouded: records of objects already on the lot skipped (create 0x939B60 at 0xC71067 gated)", kClKeepSite, 1);
}
static const char* ClNhdApply() {
    const DWORD slot = CL_PKG_VT + 0x18, orig = Readable((const void*)(uintptr_t)slot, 4) ? CL_RD(slot) : 0;
    HMODULE m = NULL;
    if (orig) GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)(uintptr_t)orig, &m);
    if (!orig || m != GetModuleHandleW(NULL)) return "DBPF open slot does not point into TS3W.exe (another module's hook)";
    g_clPkgOpen = (ClPkgOpenFn)(uintptr_t)orig;  // before the swap: another thread may call the hook at once
    return ClSwap(slot, orig, (DWORD)(uintptr_t)ClPkgOpenHook);
}
static bool ApplyClouded(const wchar_t* ini) {
    const int on = (int)GetPrivateProfileIntW(L"Clouded", L"Born", 0, ini);
    g_clVerbose = GetPrivateProfileIntW(L"Clouded", L"Verbose", 0, ini) ? 1 : 0;
    g_clCostOn = GetPrivateProfileIntW(L"Clouded", L"PageInCost", 0, ini) == 1 ? 1 : 0;  // docs/384 §7 M0 timers, default 0
    const char* why = on != 1                          ? "off (Born=0)"
                      : !ts3native_counters.saveReady  ? "needs [SaveWrite] Enabled=1 (the save manifest rides its save hook)"
                                                       : NULL;
    if (!why) why = ClSwap(CL_SLOT, CL_EA_LOAD, (DWORD)(uintptr_t)ClThunk), g_clLive = !why;
    // §41.7: without the gates the managers make fresh helpers on born lots and ts3fixes pairs the twins by position (fallback)
    // §56 per-object keep: only with [Clouded] KeepObjects=1 (default 0); without it a keep row is an ordinary born lot
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"KeepObjects", 0, ini) == 1)
        g_clKeepOn = PatchCalls("clouded: born keep objects (create 0x939B60 at 0xC71067 gated)", kClKeepSite, 1);
    // docs/370 §220.5c: on with clouding, TwinLinkDrop=0 is the old behaviour
    g_clTwinLinkOn = g_clLive && GetPrivateProfileIntW(L"Clouded", L"TwinLinkDrop", 1, ini) == 1;
    if (g_clLive) Log("%s clouded: twin links dropped TwinLinkDrop=%d", g_clTwinLinkOn ? "OK  " : "SKIP", g_clTwinLinkOn ? 1 : 0);
    // docs/1003: partial re-cloud of rabbit-hole lots, default 0; its page-in needs the keep gate (KeepObjects=1)
    g_clRhCloud = g_clKeepOn && GetPrivateProfileIntW(L"Clouded", L"RabbitHoleCloud", 0, ini) == 1;
    // §217.6 keep re-cloud: only with [Clouded] RecloudKeep=1 (default 0) and the keep gate live
    if (g_clKeepOn && GetPrivateProfileIntW(L"Clouded", L"RecloudKeep", 0, ini) == 1) g_clRckOn = true, Log("OK   clouded: keep re-cloud RecloudKeep=1 (page rows with CL_KEEPS, session-only drop ids, ic version 12)");
    if (g_clRckOn) g_clOmitOn = PatchCalls("clouded: keep re-cloud omit (record writer 0x939220 at 0xC6F9B4)", kClWriteSite, 1);
    // §57 record skip: only with [Clouded] RecordSkip=1 (default 0); shares the 0xC71067 site with the keep gate (one patch)
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"RecordSkip", 0, ini) == 1)
        g_rkOn = g_clKeepOn || PatchCalls("clouded: record skip (create 0x939B60 at 0xC71067 gated)", kClKeepSite, 1);
    if (g_rkOn) Log("OK   clouded: record skip RecordSkip=1 version %d (world-file loads only; index lw/clouded/record-index-*.bin)", RK_VERSION);
    if (g_clLive) g_clDefer = PatchCalls("clouded: born helper creators deferred (stairs 0xB22B00 x2, pool 0xB6D8F0 x3, platform 0xB57F20 x4)", kClDeferSites, 9);
    if (g_clLive)  // §65.8; docs/418 §9.1: on wherever clouding is on (deferred save-load lots and born pages need it); no own switch
        g_clReserveLive = PatchCalls("clouded: id reserve (draws 0x93968B/0x9396D7 -> redraw on clouded ids, page-in ReserveId 0x939B94 -> remap)", kClReserveSites, 3);
    if (g_clReserveLive) g_clBesideOn = ClBesideArm(CL_BESIDE_VERIFIED, GetPrivateProfileIntW(L"Clouded", L"BesideSkip", CL_BESIDE_DEF, ini) == 1);
    g_clOlderOk = g_clBesideOn || (g_clReserveLive && ClBesideArm(CL_BESIDE_VERIFIED, true));  // the site alone, for older pages (docs/1074)
    if (g_clLive && g_clCostOn) Log("OK   clouded: page-in cost timers PageInCost=1 (script context slots +8 0x950240 / +0xC 0x94FB60 timed on a vtable copy, EA stopwatch ctx+0x50)");
    g_clQtWant = g_clLive && GetPrivateProfileIntW(L"Clouded", L"QtDiag", 0, ini) == 1;  // docs/67 §49: default 0, log only; installed last (ClQtApplyLate)
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"SlicedPageIn", 0, ini) == 1) ClSlApply(ini);  // docs/384 §13, default 0
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"KeepScriptState", 0, ini))
        g_clBsOn = PatchCalls("clouded: born script state (KeepScriptState=1, queue call 0x9503F3 -> 0x94FCE0)", kClBsSites, 1) ? 1 : -1;
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"ImposterVeto", 0, ini) == 1)  // docs/382 §8: default 0
        g_clImpOn = (g_clRsetOrig = (ClRsetFn)InstallDetour("LotRenderer_SetRequest (clouded imposter veto)", CL_RSET, kClRset, sizeof(kClRset), (void*)ClRsetHook, &g_clRsetOrig)) != NULL;
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"DestroyRecord", 1, ini) == 1) ClDrApply();  // docs/384 §4.1 r2k: default 1; off = each slice walks every outside object (docs/405 take-out cap)
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"LotJournal", 0, ini) == 1)  // docs/389 N2: default 0, no detour
        g_clJnOn = true, Log("OK   clouded: lot journal LotJournal=1 (object event 4 node via 0x936BC0, armed by ts3fixes, ring %d creates)", (int)CL_JN_CAP);
    if (g_clLive) CoApplyIni(ini);  // docs/395 [Clouded] Offload, default 0
    if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"HouseboatVisual", 0, ini) == 1 && !ClHbvRowsMapped())  // docs/370 §172
        Log("SKIP clouded: houseboat visual HouseboatVisual=1 has unresolved address rows on this exe build (stays off)");
    else if (g_clLive && GetPrivateProfileIntW(L"Clouded", L"HouseboatVisual", 0, ini) == 1)  // docs/394 §14: default 0
        g_clHbvOn = PatchCalls("clouded: houseboat visual HouseboatVisual=1 (attach call 0xAEA20F -> 0xAE3CD0 + docked clouded boat: EA link + hull model)", kClHbvSite, 1);
    if (g_clImpOn) Log("OK   clouded: imposter veto ImposterVeto=1 (0xAE6080 bit 1 dropped for clouded lots not paged in; household, active, destination, edit modes exempt)");
    ts3native_clouded.enabled = g_clLive ? 1 : 0;
    g_clLqReqOn = g_clLive && GetPrivateProfileIntW(L"Clouded", L"PageInRequests", 0, ini) == 1;  // docs/1008: default 0
    if (g_clLive) Log("OK   clouded: lot query exports version %d PageInRequests=%d", CL_LQ_VERSION, g_clLqReqOn);
    g_clSaveLoad = g_clLive && GetPrivateProfileIntW(L"Clouded", L"SaveLoad", 0, ini) == 1 ? 1 : 0;  // docs/370 §10.1, needs Born live; default 0
    if (g_clSaveLoad) {  // docs/370 §10.3: without the .nhd recorder a save load has no source, so SaveLoad stands down whole
        const char* sw = ClNhdApply();
        if (sw) g_clSaveLoad = 0;
        Log("%s clouded: saveload source recorder (DBPF vtable 0x00FB2600 slot +0x18 -> .nhd open): %s", sw ? "SKIP" : "OK  ", sw ? sw : "read back ok");
    }
    g_clCarryOn = g_clSaveLoad && GetPrivateProfileIntW(L"Clouded", L"CarrySave", 0, ini) == 1 ? 1 : 0;  // docs/1001, needs SaveLoad; default 0 (shipped ini 1)
    g_clCarryArmed = g_clCarryOn && GetPrivateProfileIntW(L"Clouded", L"CarrySaveArmed", 0, ini) == 1 ? 1 : 0;  // docs/1001 §6: default 0 in every ini
    { const int ft = g_clCarryArmed ? (int)GetPrivateProfileIntW(L"Clouded", L"CarryFailTest", 0, ini) : 0; g_clCarryFailTest = ft == 1 || ft == 2 ? ft : 0; }  // test only: 1 = the first carried write fails (the save is then written again), 2 = the second write fails too
    if (g_clCarryFailTest) Log("OK   clouded: carry-save CarryFailTest=%d (TEST: every carried lot fails after the pick%s)", g_clCarryFailTest, g_clCarryFailTest == 2 ? ", and the write after it fails too" : ", the save is written again");
    if (!g_clCarryArmed && g_clCarryOn) Log("SKIP clouded: carry-save CarrySave=1 but CarrySaveArmed=0 (thunk not installed, every deferred lot pages in at a save)");
    if (g_clCarryArmed) {  // docs/1001 §7: the per-lot write thunk; without it ready (op 0) answers 0 and every deferred lot pages in
        const char* cw = ClCarryInstall();
        g_clCarryHook = cw ? 0 : 1;
        Log("%s clouded: carry-save CarrySave=1, per-lot write 0x00AB4A06 (lot vt +0x28) -> carry thunk: %s", cw ? "SKIP" : "OK  ", cw ? cw : "read back ok");
    } else if (!g_clCarryOn)
        Log("SKIP clouded: carry-save CarrySave=0 (every deferred lot pages in at a save)");
    Log("%s clouded: born version %d Born=%d SaveLoad=%d Verbose=%d KeepObjects=%d RabbitHoleCloud=%d: %s", g_clLive ? "OK  " : "SKIP", CL_VERSION, on, g_clSaveLoad, g_clVerbose, g_clKeepOn ? 1 : 0, g_clRhCloud ? 1 : 0,
        g_clLive ? "lot vtable +0x24 slot 0x0106528C 0x00C70320 -> born thunk, read back ok" : why);
    return g_clLive;
}
#else   // retail: no table rows for these addresses
static void ClQtApplyLate() {}
static void ClQuitEsp(const char*) {}
struct Ts3nClouded { LONG version, abi, enabled; void *a, *b, *c; LONG n[8]; };
extern "C" __declspec(dllexport) Ts3nClouded ts3native_clouded = {1, 1, 0, NULL, NULL, NULL, {}};
// docs/1008: same exports, always "unknown / off" (callers keep their own behaviour)
extern "C" __declspec(dllexport) int __cdecl ts3native_lot_query_version() { return 1; }
extern "C" __declspec(dllexport) int __cdecl ts3native_lot_clouded(unsigned __int64) { return -1; }
extern "C" __declspec(dllexport) int __cdecl ts3native_lot_pagein_request(unsigned __int64) { return -1; }
static void ClSavePre() {}
static int RkSaveBackstop(bool) { return 0; }
static void RkCopied() {}
static bool ClSaveInfo(const wchar_t*, bool) { return false; }
static void ClSavePost(DWORD, const wchar_t*) {}
static unsigned __int64 ClSavedMark() { return 0; }   // no mark: the household things list never counts as whole
static const wchar_t* ClSavedPath() { return L""; }
static unsigned __int64 ClLoadedMark() { return 0; }
static bool IcClLive() { return false; }
static u8 RkGatesMsg(DWORD) { return 0; }  // no RecordSkip on retail
static u8 ClReadyMsg() {  // docs/370 §113: CloudedNative never goes live here; stubs at the first ask
    ClRegisterStubs();
    return 0;
}
static bool ApplyClouded(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"Clouded", L"Born", 0, ini)) Log("SKIP clouded: born is compiled out on retail 1.67 (no rows for this build)");
    return false;
}
#endif
