// [MonoJit] (docs/527 step 1, docs/207 §7-§14, counters v908 jit*): the method compiler of native/monohost/monohost-jit.cpp
// in the game, without the inliner and count mode. Default OFF. Included by ts3native.cpp after autshadow.cpp (the store
// templates call Satb's log); ilpatch.cpp's detour of the transform entry calls JitPostPass after EA's transform.
// Direct=1 (docs/207 §12, docs/537, counters v909) adds the host's lazy frames: a call from compiled code to a compiled
// method writes no frame until the callee's first exit. Trap=1 is C6's reader trap around them.
//
// How it works (the host's, docs/207 §7): a listed method whose IL hash is known gets compiled from the mint code EA's
// transform just built. Every instruction start's opcode word becomes JIT_OP (0x1A9, EA's "Unimplemented" slot; leave.s
// keeps its word, JitWord); the jump-table entry of JIT_OP is JitEnter, which maps edi (ip) to native code through JitFind
// and jumps there on the sim thread. Native code runs inside the interpreter's own C frame, every local, argument and
// stack slot stays in arena memory, and anything without a template leaves through "exit to handler": edi = ip,
// [ebp-4] = ip, eax = edx = original opcode, jmp to the LIVE jump-table entry, so CallPath, Satb's swaps and MintDivGuard
// stay in effect. With Direct=0 exits leave no native frame behind: every call and return runs EA's or CallPath's handler.
//
// Any other thread (the [AutShadow] worker, the finalizer) and the sim thread before its first loop iteration take the
// original opcode's live handler from JitEnter: no compiled code ever runs there (docs/207 §14).
//
// ForceJIT (MonoPatcher, 0xE5637D jne -> 90 90) re-transforms a method on every call into new mint code: the post-pass
// refuses while the byte is not 0x75, and old patched words are simply not reached; only a lazy call site tests the byte
// per call, since it enters the callee without EA's transform check (compiled code is otherwise only entered through words
// in the code EA dispatches).
//
// Verify (Mode=2, docs/527 §3): one fresh call in VerifyEvery per method runs compiled, the reachable graph is restored,
// EA's interpreter runs the same call and every word must match; what stays is the interpreter's result. The first
// mismatch of a method unpatches it for the session. Not covered: a call that ends by exception (abandoned), a graph over
// the snapshot size (compiled only).

#include "ts3addr.h"  // TS3A(x): TS3W.exe addresses by their Steam 1.67 value
#include <tlhelp32.h>  // the reader trap: the other threads

static const DWORD JIT_OP = 0x1A9, JIT_EA_UNIMPLEMENTED = TS3A(0x00E596C2);
#ifdef TS3A_TABLE
// EA app 1.69.47 / retail 1.67: the interpreter range is the same code moved (8fb8e487, docs/273); the bytes that differ are
// per build (TS3A_PICK)
static const DWORD JIT_PE_STAMP = TS3A_HOST_PE;  // the exe gate (with Ts3HostImageOk)
#define JIT_EXE_NAME TS3A_HOST_NAME
#else
static const DWORD JIT_PE_STAMP = 0x52DEC247;  // the exe gate with Ts3HostImageOk: Steam 1.67 (docs/527 §4.1)
#define JIT_EXE_NAME "Steam 1.67"
#endif
// game addresses the selftest points elsewhere
static DWORD* g_jitTableP = (DWORD*)(uintptr_t)TS3A(0x00E59880);                  // the mint jump table
static const BYTE* g_jitOpLen = (const BYTE*)(uintptr_t)TS3A(0x01195088);        // instruction length in words, per opcode
static const BYTE* g_jitSuper = (const BYTE*)(uintptr_t)TS3A(0x0108FCD8);        // superinstruction descriptors (0x48 bytes each)
static const char* const* g_jitOpNames = (const char* const*)(uintptr_t)TS3A(0x011949E0);
static const BYTE* g_jitSse2 = (const BYTE*)(uintptr_t)TS3A(0x01234374);         // EA's _sse2_available: conv.i4.r8 and friends pick their path by it (docs/221)
static bool g_jitSse3, g_jitWide;                                                // [MonoJit] Wide=1 (docs/537 §10)
// docs/537 §20 B1, off by default: [MonoJit] VtOps=1 (host MONOHOST_JITVTOPS): stfld.vt, ldelem.any.vt, stelem.any.vt, ldobj (value
// type) and stobj.vt compile natively (template group 1024)
static bool g_jitVtOps;
// docs/537 §20 A, off by default: [MonoJit] CallExit=1 (host MONOHOST_JITCALLEXIT): a callee with hot exits still gets a lazy body
// (its exits write the frame first, as the cold ones do), the pure Array icalls GetLength / GetLowerBound / GetRank run inline
// (only when EA's bytes match at install), and a guarded callvirt takes a boxed value-type receiver (this = box + 4, as EA's 0xE54B3E)
static bool g_jitCallExit, g_jitPureIcalls;
// docs/537 §20 B2b, off by default: [MonoJit] NewVt=1 (host MONOHOST_JITNEWVT): newobj of a value-type class calls the ctor's lazy
// body natively (this = the vt cursor, EA's 0xE5620C), see EmitLazyCall
static bool g_jitNewVt;
// docs/537 §35 (J5), off by default: [MonoJit] LazyRetVt=1 (host MONOHOST_JITLAZYRETVT): ret.vt in a lazy body returns natively,
// as EA's handler 0xE5923E does (memcpy(retval->data.p, [esi-8], size); the frame return 0xE543C7 then copies the 8-byte retval to
// the caller's top for every non-void method, which the lazy call site already does), so a value-type getter keeps its lazy body
static bool g_jitLazyRetVt;
static DWORD g_jitRetVtOp = 0xFFFF;  // ret.vt's opcode (JitTemplates, by name; 0x08 on Steam 1.67)
static LONG g_jitLazyRetVtN;         // lazy ret.vt sites emitted (log cap)
// docs/537 §20 C3, off by default: [MonoJit] FastCopy=1 (host MONOHOST_JITFASTCOPY): Array.FastCopy runs inline at its call site for
// same-element value-type arrays without references (EA's memmove path); every other input exits to EA's call (JitFastCopy)
static bool g_jitFastCopy;
// docs/537 §20 C3, off by default: [MonoJit] Ldsflda=1 (host MONOHOST_JITLDSFLDA): ldsflda compiles to its template (class-init exit,
// then [vt+0xC] + offset; EA's 0xE56D20). Without it the row's width 0 sends every ldsflda to an exit (as before)
static bool g_jitLdsflda;
// handoff C5, off by default: [MonoJit] ClauseLazy=1 (host MONOHOST_JITCLAUSELAZY): a method with clauses (the 5-arg Array.Copy's two
// try / catch; such a method compiles only with Wide=1) gets a lazy body too; every position inside a try or handler region is an
// exit there (JitClauseMark)
static bool g_jitClauseLazy;
static int g_jitClauseLogN;
// docs/537 §24 guards. Allow list: only these clause methods get a lazy body, matched by name, IL size and the IL's sha256 (EA's
// bytes; the list row's hash). Every other clause method keeps its normal body only (interpreted calls), as with ClauseLazy=0.
struct JitClauseRow { const char* key; DWORD size; BYTE sha[32]; };
static const JitClauseRow kJitClauseOk[] = {
    {"Array.Copy", 501, {0x20, 0x73, 0x14, 0x55, 0x73, 0x3c, 0x4b, 0xb1, 0x1d, 0x82, 0x7a, 0xfc, 0x0e, 0x7a, 0x80, 0x53, 0x92, 0x36, 0x65, 0x03,
                         0x84, 0x44, 0x5d, 0xff, 0x1a, 0x82, 0xa6, 0xd1, 0x93, 0x3c, 0x7f, 0x77}},  // Copy(Array, int, Array, int, int)
};
static bool g_jitClauseOk;    // JitOne -> JitCompile: the method being compiled is on kJitClauseOk (bytes checked)
static bool g_jitClauseDead;  // the session kill switch fired: no clause lazy body is entered or built again
static const int JIT_CL_METH = 4;
static int g_jitClMeth[JIT_CL_METH], g_jitClMethN;  // g_jitMeth indices of the methods with a clause lazy body
static PVOID g_jitClVeh;
static void JitClausePublished(int meth);
static bool JitEndsWith(const char* full, const char* key);
static bool JitClauseAllowed(const char* name, DWORD size, const BYTE sha[32]) {  // name, IL size and EA's IL bytes (sha256)
    for (const JitClauseRow& c : kJitClauseOk)
        if (size == c.size && !memcmp(sha, c.sha, 32) && JitEndsWith(name, c.key)) return true;
    return false;
}
static void JitClausePublished(int meth);
static const DWORD* g_jitArrCtorP = (const DWORD*)(uintptr_t)TS3A(0x01220E8C);  // newobj's array-ctor class test (0xE5617D); selftest redirects
static const BYTE* g_jitForceJit = (const BYTE*)(uintptr_t)TS3A(0x00E5637D);     // MonoPatcher's jne; 0x75 = stock
static const void* const* g_jitProxyClassP = (const void* const*)(uintptr_t)TS3A(0x01220EC0);  // mono_defaults transparent_proxy_class (docs/130 §10.2: stays NULL here)
static DWORD g_jitMemcpy = TS3A(0x00F7E8A6), g_jitFmod = TS3A(0x00F7EFB0);        // EA's CRT memcpy thunk, _CIfmod
static DWORD g_jitMemset = TS3A(0x00F7E8B8), g_jitAullshr = TS3A(0x00F7EEE0), g_jitIfaceOff = TS3A(0x00D70870);  // memset thunk, _aullshr, Class_GetInterfaceOffset (selftest redirects)
static const DWORD* g_jitMemmove = (const DWORD*)(uintptr_t)TS3A(0x00F95684);    // the memmove import
static void** g_jitObjectClassP = (void**)(uintptr_t)(TS3A(0x01220E40) + 4);     // mono_defaults.object_class
typedef void(__cdecl* JitAddRootsFn)(void* lo, void* hi);
static JitAddRootsFn g_jitAddRoots = (JitAddRootsFn)(uintptr_t)TS3A(0x00E4D9F0);  // GC_add_roots
struct JitRow { const char* key; DWORD size; BYTE sha[32]; };
#include "monojit-list.h"  // kJitRows, kJitRowN: the built-in list, name + size + SHA-256 of each known IL body (tools/jit-hot.ts --emit-native)
static const JitRow* g_jitRows = kJitRows;
static int g_jitRowN = kJitRowN;
// docs/537 §31 (M2), default 0: [MonoJit] YRows=1 adds kJitYRows, the hand-checked class-Y methods (tools/jit-hot.ts Y_ADMIT; today
// Motive.UpdateMotiveWithDecay), to the list. Their yields are reached only through unlisted virtual targets: the call site exits to
// EA's callvirt, the method keeps EA's frame (no lazy body: clauses), and the resume dispatches the compiled word after the call.
static bool g_jitYRows;
static const JitRow* g_jitYRowP = kJitYRows;
static int g_jitYRowCnt = kJitYRowN;
// docs/537 §34, default 0: [MonoJit] CoreModMatch=1 also accepts a listed method whose IL equals a row's body up to metadata token
// numbers (monojit-norm.h): the core mods' re-emitted Sims3GameplaySystems / ScriptCore. The exact hash stays the first check.
static bool g_jitCoreMod;
static const JitRow* g_jitNormRows = kJitNormRows;  // the token-normalized hashes of kJitRows / kJitYRows (same generator run)
static int g_jitNormRowN = kJitNormRowN;
static const JitRow* g_jitYNormRows = kJitYNormRows;
static int g_jitYNormRowN = kJitYNormRowN;
static LONG g_jitNormHits;  // methods let through by the normalized hash (the refusal summary line); under g_jitCs
// docs/537 §36 (J9), default 0: [MonoJit] YieldBodies=1 adds kJitYbRows (tools/jit-hot.ts YB_ADMIT): class-Y methods whose own body
// holds a yield opcode (0x1A6-0x1A8) or calls a yielding method. They compile as region code only: every call, ret and yield
// opcode is an exit to EA's handler on EA's frame (no lazy body, direct call, inlining, icall shortcut or RetTeardown), a body with
// exception clauses is refused, and the verifier never runs one twice (JitVerifyStep ends the passes around it).
static bool g_jitYb, g_jitYbNow;     // the switch; JitOne -> JitCompile: the method being compiled is a yield-body row
static bool g_jitYbRun = true;       // the run-time arm (counter jitYbOn, --ab yieldbodies): false = the yield bodies run on EA's words
static const JitRow* g_jitYbRowP = kJitYbRows;
static int g_jitYbRowCnt = kJitYbRowN;
// docs/537 §37, default 0 (needs YieldBodies=1): [MonoJit] YieldBodiesClauses=1 adds kJitYbcRows (tools/jit-hot.ts YBC_ADMIT), the
// yield bodies WITH exception clauses (SimUpdate.Simulate, Motive.UpdateMotiveBuffs, Lot.UpdateReactions). EA's clause search
// (0xE540C4) and finally walk (0xE54198) read only the frame's ip (inv+0x1C), which every EA handler that can throw, call or leave
// writes itself from edi / [ebp-4], the two an exit sets [verified, docs/537 §37.1]. Rules here on top of §36's region code:
// - handler positions (catch and finally bodies) are not compiled: their words stay EA's, the interpreter runs them (JitYbClauseMap);
// - a native run never crosses a clause boundary: at a try start / range end the run ends, ip is stored and the dispatcher
//   re-enters at that word (EmitYbSplit), so the last ip compiled code stored is always in the region it is running in;
// - leave, endfinally, throw, rethrow and every faulting path are exits, as in every compiled body.
static bool g_jitYbc;
static JitRow g_jitYbAll[64];        // the table in force: kJitYbRows, then kJitYbcRows with the sub-switch
static void JitYbRowsSet() {
    int n = 0;
    for (int i = 0; i < kJitYbRowN && n < 64; i++) g_jitYbAll[n++] = kJitYbRows[i];
    for (int i = 0; g_jitYbc && i < kJitYbcRowN && n < 64; i++) g_jitYbAll[n++] = kJitYbcRows[i];
    g_jitYbRowP = g_jitYbAll, g_jitYbRowCnt = n;
}
// ts3fixes' body swaps (Fixes.SwapMethod keeps each method's own name) move EA's body of a Y key into the hook's stub, on the key's
// class: with motivemultonce (docs/589 B11 §2, default on) EA's UpdateMotiveWithDecay runs as Motive.DecayOrig and the key name never
// transforms (hotres2 BP 1117: no Motive line, jitHotKB 1800 to the end). The IL hash still has to be EA's.
// §36: the same for the yield-body keys ts3fixes swaps (WakePark, LoopSkip632) [inferred from Fixes.SwapMethod, as DecayOrig was]
static const char* const kJitYAlias[][2] = {{"Motive.UpdateMotiveWithDecay", "Motive.DecayOrig"}, {"Sim.DoInteraction", "Sim.DoOrig"}, {"Sim.WaitForExitReason", "Sim.WaitOrig"},
                                             {"Lot.UpdateReactions", "Lot.ReactOrig"}};  // §37: WakePark swaps it too [inferred, as the others]
static bool JitYEnds(const char* full, const char* key) {  // full is the Y key, or its swap stub's name on the same class
    if (JitEndsWith(full, key)) return true;
    for (const auto& a : kJitYAlias) if (!strcmp(a[0], key) && JitEndsWith(full, a[1])) return true;
    return false;
}
// docs/537 §32 [MonoJit] HotReserve (default 1; acts only with YRows=1): the Y rows' room in the code region, the method table and the
// positions stays free for them until each Y key compiled or was refused for good, so the ~4k general (closed-generic) bodies a
// Mode=2 session compiles first cannot fill the region before the hot row's first transform (m2-motive-correct rerun: "code region
// full" at 8188 of 8192 KB, 4084 methods). The room is JitCompile's own `need` bound for the measured body, not its real size.
// shortcut: one method's room for all Y keys (today one key); size it per key when a second Y key is admitted.
static const int JIT_HOT_POS = 1792, JIT_HOT_WORDS = 4096;  // Motive.UpdateMotiveWithDecay: 1686 positions, 3931 mint words (monohost dump), + ~6%
// §36: all yield-body keys together (5 keys, 819 IL instructions, docs/data/jit-yield-runs.csv; mint positions are of that order) + 25%
static const int JIT_YB_POS = 1024, JIT_YB_WORDS = 4096;
// §37: the three clause keys (1194 IL instructions) + 25%
static const int JIT_YBC_POS = 1536, JIT_YBC_WORDS = 6144;
static int g_jitHotPos;              // positions held with the reserve (shrinks by each settled key's share, review 11-29)
static int g_jitHotPosY, g_jitHotPosYb;  // one YRows key's / one yield-body key's share of g_jitHotPos
static const char* JitYbKey(const char* full) {  // the yield-body row key this method name ends in (YieldBodies=1), else NULL
    for (int i = 0; g_jitYb && i < g_jitYbRowCnt; i++) if (JitYEnds(full, g_jitYbRowP[i].key)) return g_jitYbRowP[i].key;
    return NULL;
}
static size_t g_jitHotBytes;         // the code reserve while any Y key is pending (0: off or released)
static int g_jitHotPend;             // Y keys not settled yet
static bool g_jitHotNow;             // JitOne -> JitCompile: the method being compiled is a Y row (it may use the reserve)
static const char* g_jitHotSettled[16];
static const char* JitHotKey(const char* full) {  // the Y row key this method name ends in, else NULL
    for (int i = 0; i < g_jitYRowCnt; i++) if (JitYEnds(full, g_jitYRowP[i].key)) return g_jitYRowP[i].key;
    return JitYbKey(full);
}
static char g_jitUserBuf[512];       // [MonoJit] List=: narrows the built-in list (a name not in it stays refused: no known hash)
static const char* g_jitUser[32];
static int g_jitUserN;
static int g_jitGroups = 511;        // [MonoJit] Groups: template mask, as MONOHOST_JITC2
static int g_jitMode;                // 0 off, 1 compiled, 2 verify
static DWORD g_jitEvery = 16;        // [MonoJit] VerifyEvery
static volatile DWORD g_jitSimTid;   // set by the first JitTick; 0 = nothing compiled runs yet
static bool g_jitDead;               // a fault inside the compiler: no more compiles this session
static LONG g_jitLogN;
static CRITICAL_SECTION g_jitCs;
static void* g_jitDomain;            // the transform context's domain, per compile (rm is per domain)
static void* g_jitObjectClass;       // an object[] takes any reference without the class check
static bool g_jitLazy, g_jitLazyPass;  // [MonoJit] Direct=1 (docs/207 §12); the lazy body is being emitted
// [MonoJit] Capture=1 (monojit-capture.h): on before any compile, so the compiler emits the lazy-body and inline-site sample calls only then
static volatile int g_jcOn;
static void JcLazyStub();
static void JcInlineStub();
static void* g_jcInlineStubP = (void*)JcInlineStub;  // an inlined site calls through this cell: its code is built in a scratch buffer
static bool g_jitLeafOnly = true;    // [MonoJit] DirectLeaf: docs/223 §8 "narrow scope first": no chains, no guarded callvirt
static bool g_jitTrap;               // [MonoJit] Trap=1 (docs/537 §3): call sites open the reader-trap window
// [MonoJit] FaultRecover (docs/223 §8 "Recovery", docs/537 §29; default 1: ships with the JIT, Rodney 2026-11-15): JitFrVeh. FaultTest=<name> / FaultTestN=<n> (test only,
// needs FaultRecover=1): the first compiled method whose name ends in <name> reads address 0 on call <n> of its normal body
static bool g_jitFrOn;
static PVOID g_jitFrVeh;
static char g_jitFrTestName[96];
static LONG g_jitFrTestN;            // 0 = no FaultTest
static const u8* g_jitFrTestRm;      // the method the hook went into (one per session)
static bool g_jitFrTestNow;          // JitCompile: the method being compiled gets the hook
static char g_jitFrBad[32][96];      // names faulted this session: a new transform of one is refused (JitOne)
static int g_jitFrBadN;
static LONG g_jitFrLogN;

static bool JitEndsWith(const char* full, const char* key) {  // "ns.Class.Method" ends in "Class.Method" at a dot
    const size_t fl = strlen(full), l = strlen(key);
    return fl >= l && !strcmp(full + fl - l, key) && (fl == l || full[fl - l - 1] == '.');
}
// docs/396 [MonoJit] CloudWarm (default 0): kJitCwRows, the clouding-path bodies (tools/jit-cloudwarm.ts census: no clauses, no yield
// or delegate reach, not call-bound, not BCL), join the list. A warm body that transforms while no world is up (the load screen) or
// on another thread is not compiled there: it waits in g_jitCwPend and JitTick compiles it on the sim thread, CloudWarmUs a tick,
// CloudWarmDelayMs after the world came up. Between ticks no frame of a class-N body is live (it cannot be on a suspended task's
// stack: that needs a yield), so patching its words there is the same step JitSetPatched takes. A warm body that transforms in
// play on the sim thread (its first call) compiles at once, as any listed body. Room: CloudWarmKB of the region and CloudWarmSlots
// method slots stay free from general compiles until warm bodies used them; warm bodies stop at their own KB (general room untouched).
#include "monojit-cloudwarm.h"  // kJitCwRows, kJitCwNormRows (tools/jit-cloudwarm.ts --emit)
static const JitRow* g_jitCwRowP = kJitCwRows;  // the table in force (the selftest points it at its own rows)
static int g_jitCwRowCnt = kJitCwRowN;
static const JitRow* g_jitCwNormP = kJitCwNormRows;  // the normalized rows in force (selftest: its own)
static int g_jitCwNormCnt = kJitCwNormRowN;
static bool g_jitCw, g_jitCwNow;      // the switch; JitOne / the drain -> JitCompile: the body being compiled is a warm row
static size_t g_jitCwBytes, g_jitCwUsed;  // the reserve and the code warm bodies took
static int g_jitCwSlots, g_jitCwMeth;     // method slots held and used by warm bodies
static DWORD g_jitCwBudgetUs = 500, g_jitCwDelayMs = 3000, g_jitCwUpT0;  // drain budget a tick; delay after the world is up; when it came up
struct JitCwPend { BYTE* rm; void* domain; };
static const int JIT_CW_PEND = 2048;
static JitCwPend g_jitCwPend[JIT_CW_PEND];
static int g_jitCwPendHead, g_jitCwPendN;  // FIFO: [head, n)
static LONG g_jitCwDefer, g_jitCwDrained, g_jitCwFirst, g_jitCwRefused, g_jitCwFull;
static LONGLONG g_jitCwLoadUs, g_jitCwDrainUs, g_jitCwFirstUs, g_jitCwTickMaxUs;
static bool g_jitCwEmptyLogged = true;
// the warm keys in an open-addressing set (JitListed runs for every transform and every call site JitPreTransform walks: a
// linear scan of ~1k keys there would lengthen the load screen); a lookup hashes each dot-boundary suffix of the name
static const int JIT_CW_SET = 4096;  // > 2x kJitCwRowN (static_assert below)
static short g_jitCwSet[JIT_CW_SET];   // row index + 1, 0 = empty
static DWORD JitCwHash(const char* s) { DWORD h = 2166136261u; while (*s) h = (h ^ (BYTE)*s++) * 16777619u; return h; }
static void JitCwSetBuild() {
    memset(g_jitCwSet, 0, sizeof(g_jitCwSet));
    for (int i = 0; i < g_jitCwRowCnt; i++) {
        DWORD h = JitCwHash(g_jitCwRowP[i].key) & (JIT_CW_SET - 1);
        bool dup = false;
        while (g_jitCwSet[h] && !(dup = !strcmp(g_jitCwRowP[g_jitCwSet[h] - 1].key, g_jitCwRowP[i].key))) h = (h + 1) & (JIT_CW_SET - 1);
        if (!dup) g_jitCwSet[h] = (short)(i + 1);
    }
}
static bool JitCwKey(const char* full) {  // full ends in a warm key at a dot (JitEndsWith's rule)
    if (!g_jitCw) return false;
    for (const char* p = full; *p; p++) {
        if (p != full && p[-1] != '.') continue;
        for (DWORD h = JitCwHash(p) & (JIT_CW_SET - 1); g_jitCwSet[h]; h = (h + 1) & (JIT_CW_SET - 1))
            if (!strcmp(g_jitCwRowP[g_jitCwSet[h] - 1].key, p)) return true;
    }
    return false;
}
// world manager (clouded.cpp CL_WM_PP) +0x41: a world is loaded (clouded.cpp ClWhy / ClNhdSeen read the same byte)
static int g_jitCwWorldTest = -1;  // selftest only: 0 / 1 = no world / a world (the game: -1, read the world manager)
static bool JitCwWorldUp() {
    if (g_jitCwWorldTest >= 0) return g_jitCwWorldTest != 0;
    const DWORD pp = TS3A(0x011ECBC4);
    const DWORD wm = Readable((const void*)(uintptr_t)pp, 4) ? *(const DWORD*)(uintptr_t)pp : 0;
    return wm && Readable((const void*)(uintptr_t)wm, 0xB4) && *(const volatile u8*)(uintptr_t)(wm + 0x41);
}
static LONGLONG JitUsNow() {
    static LARGE_INTEGER f;
    LARGE_INTEGER t;
    if (!f.QuadPart) QueryPerformanceFrequency(&f);
    QueryPerformanceCounter(&t);
    return t.QuadPart * 1000000 / f.QuadPart;
}

static const char* JitMethodName(const u8* rm, char* buf, int n) {  // "ns.Class.Method" (nested types: "Class.Method")
    const u8* mm = *(const u8* const*)(rm + 8);
    const u8* k = mm ? *(const u8* const*)(mm + 8) : NULL;
    const char* ns = k ? *(const char* const*)(k + 0x38) : NULL;
    const char* cn = k ? *(const char* const*)(k + 0x34) : NULL;
    const char* mn = mm ? *(const char* const*)(mm + 0x18) : NULL;
    // _TRUNCATE (PR #334, #295 21335fc): sprintf_s on a name longer than buf (JitOne names every transformed method; explicit
    // interface methods carry the whole generic interface name) calls the CRT's invalid-parameter handler, which ends the
    // process with __fastfail 0xC0000409 past every filter. A cut name ends in "..." and so never matches a JitListed entry.
    if (_snprintf_s(buf, n, _TRUNCATE, "%s%s%s.%s", ns && *ns ? ns : "", ns && *ns ? "." : "", cn ? cn : "?", mn ? mn : "?") < 0 && n > 3)
        memcpy(buf + n - 4, "...", 4);
    return buf;
}
// docs/537 §35: kJitLrvRows (Enumerator.get_Current) only with LazyRetVt=1 + Direct=1 + NewVt=1 + VtOps=1; with any of them off those bodies
// exit at newobj / ldelem.any.vt / ret.vt and run slower than EA's call (host count 2026-11-29), so they stay interpreted
static bool JitLrvRowsOn() { return g_jitLazyRetVt && g_jitLazy && g_jitNewVt && g_jitVtOps; }  // Direct=0: no lazy body, ret.vt an exit (review 11-29)
static bool JitListed(const char* full) {
    bool hit = false;
    for (int i = 0; i < g_jitRowN && !hit; i++) hit = JitEndsWith(full, g_jitRows[i].key);
    for (int i = 0; g_jitYRows && i < g_jitYRowCnt && !hit; i++) hit = JitYEnds(full, g_jitYRowP[i].key);
    if (!hit) hit = JitYbKey(full) != NULL;
    for (int i = 0; JitLrvRowsOn() && i < kJitLrvRowN && !hit; i++) hit = JitEndsWith(full, kJitLrvRows[i].key);
    if (!hit) hit = JitCwKey(full);
    if (!hit || !g_jitUserN) return hit;
    for (int i = 0; i < g_jitUserN; i++) if (JitEndsWith(full, g_jitUser[i])) return true;
    return false;
}

// instruction length in words at p (superops: the summed base lengths); 0 = cannot walk (switch handled by the caller)
static int JitLen(const unsigned short* p) {
    unsigned op = *p;
    if (op == JIT_OP) return -1;
    if (op <= 0x1A8) return g_jitOpLen[op];
    if (op >= 0x1AB && op <= 0x1C0) {
        const u8* e = g_jitSuper + 0x48 * (op - 0x1AA);
        int m = *(const unsigned short*)(e + 4), len = 0;
        for (int k = 0; k < m; k++) len += g_jitOpLen[((const unsigned short*)(e + 6))[k]];
        return len;
    }
    return -1;
}
static int JitSwitchLen(const unsigned short* p) { return 3 + 2 * (int)*(const DWORD*)(p + 1); }  // op, u32 n, n x i32 offsets

// width code of a MonoType (type byte at +6) as EA's stackval_to_data / stackval_from_data move it; 0 = not compiled (value
// types, generic instances, anything else: the opcode compiles as an exit)
static int JitTypeWidth(const u8* type) {
    switch (type[6]) {
    case 0x04: return 1;                        // I1
    case 0x02: case 0x05: return 2;             // BOOLEAN, U1
    case 0x06: return 3;                        // I2
    case 0x03: case 0x07: return 4;             // CHAR, U2
    case 0x08: case 0x09: case 0x0E: case 0x0F: case 0x12: case 0x14: case 0x18: case 0x19: case 0x1B: case 0x1C: case 0x1D:
        return 5;                               // I4, U4, STRING, PTR, CLASS, ARRAY, I, U, FNPTR, OBJECT, SZARRAY
    case 0x0A: case 0x0B: case 0x0D: return 6;  // I8, U8, R8
    case 0x0C: return 7;                        // R4 (x87 widen on a load, round on a store, as EA's handlers do)
    default: return 0;
    }
}
// Thread / context statics live in the domain's special-static table (domain+0x88, g_hash_table_lookup 0xE45F00) and EA's
// stsfld / ldsfld / ldsflda take the per-thread address for them; such a field compiles as an exit.
static bool JitSpecialStatic(const u8* field) {
    if (!g_jitDomain) return true;
    void* hash = *(void**)((u8*)g_jitDomain + 0x88);
    return hash && ((void*(__cdecl*)(void*, const void*))(uintptr_t)TS3A(0x00E45F00))(hash, field) != NULL;
}
// mono_class_vtable(domain, field->parent) as EA's stsfld and ldsflda call it every execution (0xEA2AD0); one vtable per
// domain and class, so the compiled code carries it as a constant. field+0x14 = parent, field+8 = offset [verified: the
// handlers at 0xE56F52 / 0xE56D20 / 0xE56E1E].
static void* JitStaticVt(const u8* field) {
    if (!g_jitDomain) return NULL;
    return ((void*(__cdecl*)(void*, const void*))(uintptr_t)TS3A(0x00EA2AD0))(g_jitDomain, *(const void* const*)(field + 0x14));
}

// ---- opcode templates ----
enum JitKind : u8 {
    K_EXIT, K_RET, K_LDARG, K_LDTHIS, K_LDARGA, K_LDLOC, K_LDLOCA, K_STLOC, K_STLOCNP, K_STINARG, K_LDFLD, K_STFLD, K_LDC,
    K_LDCS, K_LDCI4, K_DUP, K_POP, K_BRS, K_BR, K_BTS, K_BT, K_BFS, K_BF, K_BCS, K_BC, K_LDLEN, K_LDELEM, K_LDIND, K_STIND,
    K_BIN, K_BIN8, K_MUL, K_INC, K_DEC, K_SHIFT, K_UN, K_CMP, K_CEQ0, K_CONV,
    K_LDSFLD, K_LDSFLDA, K_STSFLD, K_STELEM, K_STELEMREF, K_STOBJ, K_LDFLDA, K_CKNULL, K_STRLEN, K_GETCHR,  // round 10 C2
    K_DIVUN, K_REMR8, K_SWITCH,  // round 10 C2, the throw-only handlers, rem.r8 and switch
    K_LDVT, K_STVT, K_STINARGVT, K_DUPVT, K_VTRESULT, K_CEQ8, K_LDFLDVT, K_LDSFLDVT,  // round 10 C1, the value-type moves and ceq.i8 (docs/207 §15)
    K_INITOBJ, K_ISINST, K_SHRUN8, K_LDFP, K_STFP, K_STINARGFP, K_LDCFP,  // round 10 C5 (docs/207 §16.3)
    K_STFLDVT, K_LDELEMVT, K_STELEMVT, K_LDOBJVT, K_STOBJVT,  // docs/537 §20 B1, group 1024 ([MonoJit] VtOps=1)
    K_FCMP, K_FBRS, K_FBR,  // docs/221, the float compares
    K_BC8S, K_BC8, K_LDC8,  // docs/537 §39, group 2048 ([MonoJit] I8Tmpl=1): the i8 compare-and-branches and ldc.i8
    K_FARITH, K_FNEG, K_FILD, K_FR4R8, K_CVT, K_FISTT, K_LDINDFP, K_STINDFP, K_LDSTR, K_LDTOKEN, K_CASTCLASS  // S5, group 512: stay last
};
// width: 1 = i1, 2 = u1, 3 = i2, 4 = u2, 5 = 32-bit, 6 = 64-bit, 7 = r4 (x87), 8 = typed by the field or class at compile
// time (JitTypeWidth); x = kind-specific byte (cc, alu op, imm)
struct JitOpInfo { u8 kind, width; int x; };
static JitOpInfo g_opInfo[0x1C1];

// compiled stores log through Satb while a span is on (docs/507 B3); JitEnter keeps the worker out of compiled code
static void __cdecl JitSatbStore(DWORD addr, DWORD n) {
    if (SatbSimSide()) SatbSimRange(addr, n);
}

static constexpr int FCC(int second, int first, int x) { return second << 16 | first << 8 | x; }  // EmitFcmp's x: two setcc and the flags byte
static const struct { const char* name; u8 kind, width; int x; } kJitTmpl[] = {
    {"ret", K_RET, 0, 0}, {"ret.void", K_RET, 0, 0}, {"ret.vt", K_RET, 0, 0},
    {"ldarg.i1", K_LDARG, 1, 0}, {"ldarg.u1", K_LDARG, 2, 0}, {"ldarg.i2", K_LDARG, 3, 0}, {"ldarg.u2", K_LDARG, 4, 0},
    {"ldarg.i4", K_LDARG, 5, 0}, {"ldarg.o", K_LDARG, 5, 0}, {"ldarg.p", K_LDARG, 5, 0}, {"ldarg.i8", K_LDARG, 6, 0},
    {"ldthis", K_LDTHIS, 0, 0}, {"ldarga", K_LDARGA, 0, 0},
    {"ldloc.i1", K_LDLOC, 1, 0}, {"ldloc.u1", K_LDLOC, 2, 0}, {"ldloc.i2", K_LDLOC, 3, 0}, {"ldloc.u2", K_LDLOC, 4, 0},
    {"ldloc.i4", K_LDLOC, 5, 0}, {"ldloc.o", K_LDLOC, 5, 0}, {"ldloc.p", K_LDLOC, 5, 0}, {"ldloc.i8", K_LDLOC, 6, 0},
    {"ldloca.s", K_LDLOCA, 0, 0},
    {"stloc.i1", K_STLOC, 1, 0}, {"stloc.u1", K_STLOC, 2, 0}, {"stloc.i2", K_STLOC, 3, 0}, {"stloc.u2", K_STLOC, 4, 0},
    {"stloc.i4", K_STLOC, 5, 0}, {"stloc.o", K_STLOC, 5, 0}, {"stloc.p", K_STLOC, 5, 0}, {"stloc.i8", K_STLOC, 6, 0},
    {"stloc.np.i4", K_STLOCNP, 5, 0}, {"stloc.np.o", K_STLOCNP, 5, 0},
    {"stinarg.i1", K_STINARG, 1, 0}, {"stinarg.u1", K_STINARG, 2, 0}, {"stinarg.i2", K_STINARG, 3, 0}, {"stinarg.u2", K_STINARG, 4, 0},
    {"stinarg.i4", K_STINARG, 5, 0}, {"stinarg.o", K_STINARG, 5, 0}, {"stinarg.p", K_STINARG, 5, 0}, {"stinarg.i8", K_STINARG, 6, 0},
    // round 10 C1: the value-type moves; x = 0 an argument (ebx), 1 a local (edi)
    {"ldarg.vt", K_LDVT, 0, 0}, {"ldloc.vt", K_LDVT, 0, 1}, {"starg.vt", K_STVT, 0, 0}, {"stloc.vt", K_STVT, 0, 1},
    {"stinarg.vt", K_STINARGVT, 0, 0}, {"dup.vt", K_DUPVT, 0, 0}, {"vtresult", K_VTRESULT, 0, 0}, {"ldfld.vt", K_LDFLDVT, 0, 0}, {"ldsfld.vt", K_LDSFLDVT, 9, 0},
    {"ldfld.i1", K_LDFLD, 1, 0}, {"ldfld.u1", K_LDFLD, 2, 0}, {"ldfld.i2", K_LDFLD, 3, 0}, {"ldfld.u2", K_LDFLD, 4, 0},
    {"ldfld.i4", K_LDFLD, 5, 0}, {"ldfld.o", K_LDFLD, 5, 0}, {"ldfld.p", K_LDFLD, 5, 0}, {"ldfld.i8", K_LDFLD, 6, 0},
    {"stfld.i1", K_STFLD, 1, 0}, {"stfld.u1", K_STFLD, 2, 0}, {"stfld.i2", K_STFLD, 3, 0}, {"stfld.u2", K_STFLD, 4, 0},
    {"stfld.i4", K_STFLD, 5, 0}, {"stfld.o", K_STFLD, 5, 0}, {"stfld.p", K_STFLD, 5, 0}, {"stfld.i8", K_STFLD, 6, 0},
    {"ldnull", K_LDC, 0, 0}, {"ldc.i4.m1", K_LDC, 0, -1}, {"ldc.i4.0", K_LDC, 0, 0}, {"ldc.i4.1", K_LDC, 0, 1},
    {"ldc.i4.2", K_LDC, 0, 2}, {"ldc.i4.3", K_LDC, 0, 3}, {"ldc.i4.4", K_LDC, 0, 4}, {"ldc.i4.5", K_LDC, 0, 5},
    {"ldc.i4.6", K_LDC, 0, 6}, {"ldc.i4.7", K_LDC, 0, 7}, {"ldc.i4.8", K_LDC, 0, 8}, {"ldc.i4.s", K_LDCS, 0, 0}, {"ldc.i4", K_LDCI4, 0, 0},
    {"dup", K_DUP, 0, 0}, {"pop", K_POP, 0, 0}, {"br.s", K_BRS, 0, 0}, {"br", K_BR, 0, 0},
    {"brtrue.i4.s", K_BTS, 0, 0}, {"brtrue.i4", K_BT, 0, 0}, {"brfalse.i4.s", K_BFS, 0, 0}, {"brfalse.i4", K_BF, 0, 0},
    // jcc second byte (0F 8x): je 84, jne 85, jl 8C, jle 8E, jg 8F, jge 8D, jb 82, jbe 86, ja 87, jae 83
    {"beq.i4.s", K_BCS, 0, 0x84}, {"bne.un.i4.s", K_BCS, 0, 0x85}, {"blt.i4.s", K_BCS, 0, 0x8C}, {"ble.i4.s", K_BCS, 0, 0x8E},
    {"bgt.i4.s", K_BCS, 0, 0x8F}, {"bge.i4.s", K_BCS, 0, 0x8D}, {"blt.un.i4.s", K_BCS, 0, 0x82}, {"ble.un.i4.s", K_BCS, 0, 0x86},
    {"bgt.un.i4.s", K_BCS, 0, 0x87}, {"bge.un.i4.s", K_BCS, 0, 0x83},
    {"beq.i4", K_BC, 0, 0x84}, {"bne.un.i4", K_BC, 0, 0x85}, {"blt.i4", K_BC, 0, 0x8C}, {"ble.i4", K_BC, 0, 0x8E},
    {"bgt.i4", K_BC, 0, 0x8F}, {"bge.i4", K_BC, 0, 0x8D}, {"blt.un.i4", K_BC, 0, 0x82}, {"ble.un.i4", K_BC, 0, 0x86},
    {"bgt.un.i4", K_BC, 0, 0x87}, {"bge.un.i4", K_BC, 0, 0x83},
    // docs/537 §39 [MonoJit] I8Tmpl (group 2048): x = jcc | 0x100 b - a | 0x200 equality (EmitBr8, monojit-ybi.h)
    {"ldc.i8", K_LDC8, 6, 0},
    {"beq.i8.s", K_BC8S, 0, 0x284}, {"bne.un.i8.s", K_BC8S, 0, 0x285}, {"blt.i8.s", K_BC8S, 0, 0x8C}, {"bge.i8.s", K_BC8S, 0, 0x8D},
    {"bgt.i8.s", K_BC8S, 0, 0x18C}, {"ble.i8.s", K_BC8S, 0, 0x18D}, {"blt.un.i8.s", K_BC8S, 0, 0x82}, {"bge.un.i8.s", K_BC8S, 0, 0x83},
    {"bgt.un.i8.s", K_BC8S, 0, 0x182}, {"ble.un.i8.s", K_BC8S, 0, 0x183},
    {"beq.i8", K_BC8, 0, 0x284}, {"bne.un.i8", K_BC8, 0, 0x285}, {"blt.i8", K_BC8, 0, 0x8C}, {"bge.i8", K_BC8, 0, 0x8D},
    {"bgt.i8", K_BC8, 0, 0x18C}, {"ble.i8", K_BC8, 0, 0x18D}, {"blt.un.i8", K_BC8, 0, 0x82}, {"bge.un.i8", K_BC8, 0, 0x83},
    {"bgt.un.i8", K_BC8, 0, 0x182}, {"ble.un.i8", K_BC8, 0, 0x183},
    {"ldlen", K_LDLEN, 0, 0},
    {"ldelem.i1", K_LDELEM, 1, 0}, {"ldelem.u1", K_LDELEM, 2, 0}, {"ldelem.i2", K_LDELEM, 3, 0}, {"ldelem.u2", K_LDELEM, 4, 0},
    {"ldelem.i4", K_LDELEM, 5, 0}, {"ldelem.u4", K_LDELEM, 5, 0}, {"ldelem.i", K_LDELEM, 5, 0}, {"ldelem.ref", K_LDELEM, 5, 0},
    {"ldelem.i8", K_LDELEM, 6, 0},
    {"ldind.i1", K_LDIND, 1, 0}, {"ldind.u1", K_LDIND, 2, 0}, {"ldind.i2", K_LDIND, 3, 0}, {"ldind.u2", K_LDIND, 4, 0},
    {"ldind.i4", K_LDIND, 5, 0}, {"ldind.u4", K_LDIND, 5, 0}, {"ldind.i", K_LDIND, 5, 0}, {"ldind.ref", K_LDIND, 5, 0},
    {"ldind.i8", K_LDIND, 6, 0},
    {"stind.i1", K_STIND, 1, 0}, {"stind.i2", K_STIND, 3, 0}, {"stind.i4", K_STIND, 5, 0}, {"stind.i", K_STIND, 5, 0},
    {"stind.ref", K_STIND, 5, 0}, {"stind.i8", K_STIND, 6, 0},
    // round 10 C2 (docs/207 §13): float fields, field addresses, static fields, stobj, the array and string stores
    {"ldfld.r4", K_LDFLD, 7, 0}, {"ldfld.r8", K_LDFLD, 6, 0}, {"stfld.r4", K_STFLD, 7, 0}, {"stfld.r8", K_STFLD, 6, 0}, {"ldflda", K_LDFLDA, 0, 0},
    {"ldsfld", K_LDSFLD, 8, 0}, {"ldsfld.i4", K_LDSFLD, 5, 0}, {"ldsfld.o", K_LDSFLD, 5, 0}, {"ldsflda", K_LDSFLDA, 0, 0}, {"stsfld", K_STSFLD, 8, 0},
    {"ldelem.r4", K_LDELEM, 7, 0}, {"ldelem.r8", K_LDELEM, 6, 0},
    {"stelem.i", K_STELEM, 5, 0}, {"stelem.i1", K_STELEM, 1, 0}, {"stelem.i2", K_STELEM, 3, 0}, {"stelem.i4", K_STELEM, 5, 0},
    {"stelem.i8", K_STELEM, 6, 0}, {"stelem.r4", K_STELEM, 7, 0}, {"stelem.r8", K_STELEM, 6, 0}, {"stelem.ref", K_STELEMREF, 5, 0},
    {"stobj", K_STOBJ, 8, 0}, {"cknull", K_CKNULL, 0, 0}, {"strlen", K_STRLEN, 0, 0}, {"getchr", K_GETCHR, 0, 0},
    {"div.un.i4", K_DIVUN, 0, 0}, {"rem.un.i4", K_DIVUN, 0, 1}, {"rem.r8", K_REMR8, 0, 0}, {"switch", K_SWITCH, 0, 0},
    // docs/537 §20 B1: the value-type field, element and object ops (EA's 0xE56C0A, 0xE57382, 0xE575CF, 0xE560CD, 0xE57089)
    {"stfld.vt", K_STFLDVT, 0, 0}, {"ldelem.any.vt", K_LDELEMVT, 0, 0}, {"stelem.any.vt", K_STELEMVT, 0, 0}, {"ldobj", K_LDOBJVT, 0, 0}, {"stobj.vt", K_STOBJVT, 0, 0},
    {"initobj", K_INITOBJ, 0, 0}, {"isinst", K_ISINST, 0, 0}, {"shr.un.i8", K_SHRUN8, 0, 0},  // round 10 C5
    {"add.r8", K_FARITH, 0, 0}, {"sub.r8", K_FARITH, 0, 4}, {"mul.r8", K_FARITH, 0, 1}, {"div.r8", K_FARITH, 0, 6}, {"neg.r8", K_FNEG, 0, 0},  // S5, docs/537 §10
    {"conv.r8.i4", K_FILD, 0, 0}, {"conv.r4.i4", K_FILD, 0, 0}, {"conv.r8.i8", K_FILD, 0, 1}, {"conv.r4.i8", K_FILD, 0, 1}, {"conv.r4.r8", K_FR4R8, 0, 0},
    {"conv.i4.r8", K_CVT, 0, 0}, {"conv.i1.r8", K_CVT, 0, 1}, {"conv.i2.r8", K_CVT, 0, 2}, {"conv.u1.r8", K_CVT, 0, 3}, {"conv.u2.r8", K_CVT, 0, 4},
    {"conv.u4.r8", K_FISTT, 0, 0}, {"conv.i8.r8", K_FISTT, 0, 1}, {"conv.u8.r8", K_FISTT, 0, 1},
    {"ldind.r4", K_LDINDFP, 7, 0}, {"ldind.r8", K_LDINDFP, 6, 0}, {"stind.r4", K_STINDFP, 7, 0}, {"stind.r8", K_STINDFP, 6, 0},
    {"ldstr", K_LDSTR, 0, 0}, {"ldtoken", K_LDTOKEN, 0, 0}, {"castclass", K_CASTCLASS, 0, 0},
    // the float moves, through x87 as EA's handlers (a double reaches an r4 slot by way of [ebp-0x1C], scratch in every handler, docs/139 §5); x = 0 an argument, 1 a local
    {"ldc.r4", K_LDCFP, 7, 0}, {"ldc.r8", K_LDCFP, 6, 0}, {"ldarg.r4", K_LDFP, 7, 0}, {"ldarg.r8", K_LDFP, 6, 0}, {"ldloc.r4", K_LDFP, 7, 1}, {"ldloc.r8", K_LDFP, 6, 1},
    {"stloc.r4", K_STFP, 7, 1}, {"stloc.r8", K_STFP, 6, 1}, {"stinarg.r4", K_STINARGFP, 7, 0}, {"stinarg.r8", K_STINARGFP, 6, 0},
    // docs/221 §3: the float compares and branches without EA's _isnan calls, 25 forms; x = bit 0 a in st(0), bit 1 or (else and) the
    // second setcc, byte 1 first setcc, byte 2 second setcc (0 none). a = [esi-16], b = [esi-8]; emulated against EA's handlers, 49,152 cases
    {"ceq.r8", K_FCMP, 0, FCC(0x9B, 0x94, 1)}, {"cgt.r8", K_FCMP, 0, 0x9701}, {"cgt.un.r8", K_FCMP, 0, 0x9200}, {"clt.r8", K_FCMP, 0, 0x9700},
    {"clt.un.r8", K_FCMP, 0, 0x9201}, {"beq.r8", K_FBR, 0, FCC(0x9B, 0x94, 1)}, {"beq.r8.s", K_FBRS, 0, FCC(0x9B, 0x94, 1)}, {"bge.r8", K_FBR, 0, 0x9301},
    {"bge.r8.s", K_FBRS, 0, 0x9301}, {"bgt.r8", K_FBR, 0, 0x9701}, {"bgt.r8.s", K_FBRS, 0, 0x9701}, {"blt.r8", K_FBR, 0, 0x9700},
    {"blt.r8.s", K_FBRS, 0, 0x9700}, {"ble.r8", K_FBR, 0, 0x9300}, {"ble.r8.s", K_FBRS, 0, 0x9300}, {"bne.un.r8", K_FBR, 0, FCC(0x9A, 0x95, 3)},
    {"bne.un.r8.s", K_FBRS, 0, FCC(0x9A, 0x95, 3)}, {"bge.un.r8", K_FBR, 0, 0x9600}, {"bge.un.r8.s", K_FBRS, 0, 0x9600}, {"bgt.un.r8", K_FBR, 0, 0x9200},
    {"bgt.un.r8.s", K_FBRS, 0, 0x9200}, {"ble.un.r8", K_FBR, 0, 0x9601}, {"ble.un.r8.s", K_FBRS, 0, 0x9601}, {"blt.un.r8", K_FBR, 0, 0x9201},
    {"blt.un.r8.s", K_FBRS, 0, 0x9201},
    // ALU r/m32, r32 opcodes: add 01, or 09, and 21, sub 29, xor 31 (i8: low op, high op adc 11 / sbb 19)
    {"add.i4", K_BIN, 0, 0x01}, {"sub.i4", K_BIN, 0, 0x29}, {"and.i4", K_BIN, 0, 0x21}, {"or.i4", K_BIN, 0, 0x09}, {"xor.i4", K_BIN, 0, 0x31},
    {"add.i8", K_BIN8, 0, 0x1101}, {"sub.i8", K_BIN8, 0, 0x1929}, {"and.i8", K_BIN8, 0, 0x2121}, {"or.i8", K_BIN8, 0, 0x0909},
    {"xor.i8", K_BIN8, 0, 0x3131}, {"mul.i4", K_MUL, 0, 0}, {"add1.i4", K_INC, 0, 0}, {"sub1.i4", K_DEC, 0, 0},
    {"shl.i4", K_SHIFT, 0, 4}, {"shr.i4", K_SHIFT, 0, 7}, {"shr.un.i4", K_SHIFT, 0, 5}, {"neg.i4", K_UN, 0, 3}, {"not.i4", K_UN, 0, 2},
    // setcc second byte (0F 9x): sete 94, setg 9F, setl 9C, seta 97, setb 92
    {"ceq.i4", K_CMP, 0, 0x94}, {"ceq.i8", K_CEQ8, 0, 0}, {"cgt.i4", K_CMP, 0, 0x9F}, {"clt.i4", K_CMP, 0, 0x9C}, {"cgt.un.i4", K_CMP, 0, 0x97},
    {"clt.un.i4", K_CMP, 0, 0x92}, {"ceq0.i4", K_CEQ0, 0, 0},
    {"conv.i8.i4", K_CONV, 0, 1}, {"conv.u8.i4", K_CONV, 0, 2}, {"conv.i4.i8", K_CONV, 0, 3}, {"conv.i1.i4", K_CONV, 0, 4},
    {"conv.u1.i4", K_CONV, 0, 5}, {"conv.i2.i4", K_CONV, 0, 6}, {"conv.u2.i4", K_CONV, 0, 7},
};

// ---- emitter: every memory operand is [base + disp32] (or [eax + ecx*scale + disp32]); registers by x86 number ----
enum { EAX, ECX, EDX, EBX, ESP_, EBP, ESI, EDI };
struct Em {
    u8* p;
    void b(int v) { *p++ = (u8)v; }
    void d(DWORD v) { memcpy(p, &v, 4); p += 4; }
    void m(int reg, int base, int disp) { b(0x80 | (reg << 3) | base); d((DWORD)disp); }  // mod=10
    void op(int o, int reg, int base, int disp) { b(o); m(reg, base, disp); }
    void op2(int o, int reg, int base, int disp) { b(0x0F); b(o); m(reg, base, disp); }
    void opEsp(int o, int reg, int disp) { b(o); b(0x84 | (reg << 3)); b(0x24); d((DWORD)disp); }  // o reg, [esp+disp32]
    void rr(int o, int dst, int src) { b(o); b(0xC0 | (src << 3) | dst); }  // o r/m, r with mod=11 (r/m = dst)
    void movRI(int r, DWORD v) { b(0xB8 + r); d(v); }
    void addEsi(int v) { b(0x83); b(v >= 0 ? 0xC6 : 0xEE); b(v >= 0 ? v : -v); }
    // load a value of width w from [base+disp] into r (zero or sign extended to 32 bits)
    void load(int w, int r, int base, int disp) {
        if (w == 1) op2(0xBE, r, base, disp); else if (w == 2) op2(0xB6, r, base, disp);
        else if (w == 3) op2(0xBF, r, base, disp); else if (w == 4) op2(0xB7, r, base, disp); else op(0x8B, r, base, disp);
    }
    void store(int w, int r, int base, int disp) {  // store the low 8/16/32 bits of r (r = eax/ecx/edx/ebx for 8-bit)
        if (w <= 2) op(0x88, r, base, disp); else if (w <= 4) { b(0x66); op(0x89, r, base, disp); } else op(0x89, r, base, disp);
    }
    // x87 for the r4 forms: EA widens a float with fld dword / fstp qword and rounds a double to a float with fld qword / fstp dword
    void fld4(int base, int disp) { op(0xD9, 0, base, disp); }
    void fld8(int base, int disp) { op(0xDD, 0, base, disp); }
    void fstp4(int base, int disp) { op(0xD9, 3, base, disp); }
    void fstp8(int base, int disp) { op(0xDD, 3, base, disp); }
    // [vt+0x18] bit 1: the class is initialised; clear = EA's handler runs the class constructor (the exit re-runs the instruction)
    u8* classInitExit(DWORD vt) { b(0xF6); b(0x05); d(vt + 0x18); b(2); return jcc(0x84); }
    u8* jcc(int cc) { b(0x0F); b(cc); d(0); return p - 4; }
    u8* jmp() { b(0xE9); d(0); return p - 4; }
    void jmpTo(const void* t) { b(0xE9); d((DWORD)(uintptr_t)t - ((DWORD)(uintptr_t)p + 4)); }
    void incAbs(volatile LONG* c) { b(0xFF); b(0x05); d((DWORD)(uintptr_t)c); }
    // Satb barrier before a heap store of width w at [base+disp] (docs/507 B3): outside a span one cmp and a taken jump;
    // inside, JitSatbStore(address, bytes). base survives (push/pop); eax, ecx, edx are scratch at every emitting site.
    void satb(int w, int base, int disp, DWORD bytes = 0) {  // bytes: a store of that size, w ignored
        b(0x83); b(0x3D); d((DWORD)(uintptr_t)&g_satbOn); b(0);  // cmp dword ptr [g_satbOn], 0
        b(0x74); u8* skip = p; b(0);                                 // je skip
        b(0x50 + base); op(0x8D, EDX, base, disp);                   // push base; lea edx, [base+disp]
        b(0x68); d(bytes ? bytes : w <= 2 ? 1 : w <= 4 ? 2 : w == 5 || w == 7 ? 4 : 8); b(0x52);  // push bytes; push edx
        b(0xE8); d((DWORD)(uintptr_t)JitSatbStore - ((DWORD)(uintptr_t)p + 4));  // call JitSatbStore
        b(0x83); b(0xC4); b(8); b(0x58 + base);                      // add esp, 8; pop base
        *skip = (u8)(p - (skip + 1));
    }
};
static void Fix(u8* rel, const u8* target) { *(int*)rel = (int)(target - (rel + 4)); }
// docs/537 §27 [MonoJit] RetTeardown: compiled ret / ret.void run EA's frame return natively (shared with the host)
#define JRT_CTR ts3native_counters
#define JRT_TABLE ((DWORD)(uintptr_t)g_jitTableP)
#define JRT_UNIMPL JIT_EA_UNIMPLEMENTED
#define JRT_NL ""
#include "monojit-ret.h"

// ---- the region and its tables (one allocation at install, RW; code pages flip to RX per method) ----
struct JitMeth;
struct JitEnt { DWORD ip; u8* native; DWORD orig; JitMeth* m; };
static_assert(sizeof(JitEnt) == 16 && offsetof(JitEnt, native) == 4 && offsetof(JitEnt, orig) == 8, "JitEnter reads these offsets");
// R1 (docs/537 §20.0): the table and the positions doubled with the code region ([MonoJit] CodeKB): at ~21 positions a body
// the old 24576 positions held ~1170 bodies, about what a 2 MB region held, so a larger region alone would stop at "position table full"
// T4096 (docs/537 §26): the method table full at 2048 in every run since R1, so [MonoJit] MaxMethods (default 4096) sizes the
// methods, positions (24 a method, R1's ratio), lazy cells and guard sites at install; the ip table is sized for the largest cap
// (JitEnter's mask is an immediate). Table grow (docs/537 §30): 4096 was full in every jit-bundle-ab-1113 ON run (jitMethods 4096,
// jitTableFull 1147-1435 in 10 min: each closed generic type is its own runtime method), so the cap is 8192 and the ip table 2^18.
// kit k2 (docs/537 §34.5): a core-mod tester filled 12285 of 12288 KB with 8059 methods (1555 refused), so the ip table is 2^19
// (+4 MB, always committed while the jit is on) and MaxMethods goes to 16384; the default stays 8192 (JIT_METH_DEF).
static const DWORD JIT_TAB_N = 1 << 19;  // JitEnter's mask
static const int JIT_METH_DEF = 8192;    // [MonoJit] MaxMethods when the ini does not set it
static const int JIT_METH_MAX = 16384, JIT_METH_OLD = 2048, JIT_POS_PER = 24, JIT_MAX_POS = 4000, JIT_MAX_WORDS = 16384;
static int g_jitMethCap = JIT_METH_MAX, g_jitPosCap = JIT_METH_MAX * JIT_POS_PER;  // [MonoJit] MaxMethods in force (JitAlloc)
static size_t g_jitCodeBytes = 2 << 20;  // [MonoJit] CodeKB (JitCodeBytes); the selftest keeps 2 MB
// R1: refusal reasons tracked, names logged per reason (32 until docs/537 §34: a tester's core-mod log hid the hot names past 32)
static const int JIT_REF_REASONS = 32, JIT_REF_NAMES = 256;  // 32: CloudWarm adds three reasons (docs/396)
struct JitRefWhy { const char* why; LONG n; };
static JitRefWhy g_jitRefWhy[JIT_REF_REASONS];  // under g_jitCs
static int g_jitRefWhyN;
static LONG g_jitRefSave = -1, g_jitRefLogged;  // JitTick: saveCount and jitRefused at the last summary
struct JitMeth { u8* rm; unsigned short* code; int words; int pos0, posN; char name[96]; int nativeOps, exitOps, bytes; u8* native0; bool verifyOk, dead, yld, yb; DWORD tick; };  // docs/537 §36: yb = a yield-body row; yld = that, or a body holding a yield opcode: never run twice
struct JitFix { u8* rel; int targetW; bool abs; };  // abs: a switch table slot takes the label itself
// docs/323 L2: the most one position may emit, checked before each one against what is left of the method's reserve
// ([inferred]: the per-position budget below is 256, the largest template the selftest measures stays under it)
static const size_t kJitPosRoom = 256;
static int g_jitPosMaxBytes;  // the largest position emitted so far (switch tables included; selftest)
// posReal: an EA instruction start (dispatch can land there), not a superop's inner position
struct JitScratch { int posW[JIT_MAX_POS + 64]; unsigned short posOp[JIT_MAX_POS + 64]; bool posReal[JIT_MAX_POS + 64], posCold[JIT_MAX_POS + 64], posProt[JIT_MAX_POS + 64], posHnd[JIT_MAX_POS + 64], posSplit[JIT_MAX_POS + 64]; u8* label[JIT_MAX_POS + 64]; u8* entry[JIT_MAX_POS + 64]; JitFix fix[JIT_MAX_POS + 64]; int wordToPos[JIT_MAX_WORDS]; };
static JitEnt* g_jitTab;                 // JIT_TAB_N entries + a 4096-entry overflow tail (no wrap in the probe loop)
static JitMeth* g_jitMeth;
static int g_jitMethN;
static JitScratch* g_js;                 // the compiler's work area (compiles run under g_jitCs)
static unsigned short* g_jitPos;         // positions of all compiled methods (word offsets), [pos0, posN) per method
static unsigned short* g_jitOrigW;
static int g_jitPosN;
static u8* g_jitCode;
static u8* g_jitCodeEnd;
static size_t g_jitCodeUsed;
static bool g_jitPatched;
static volatile int g_jitVerifyOn;       // JitEnter's branch to the verify path

static JitEnt* JitFind(DWORD ip) {
    for (DWORD i = (ip >> 1) & (JIT_TAB_N - 1);; i++) {
        if (g_jitTab[i].ip == ip) return &g_jitTab[i];
        if (!g_jitTab[i].ip) return NULL;
    }
}
static JitEnt* JitAdd(DWORD ip) {
    DWORD i = (ip >> 1) & (JIT_TAB_N - 1);
    while (g_jitTab[i].ip && g_jitTab[i].ip != ip) i++;
    if (i >= JIT_TAB_N + 4000) return NULL;
    g_jitTab[i].ip = ip;
    return &g_jitTab[i];
}
static void JitProt(u8* p, size_t n, DWORD prot) {
    DWORD old;
    VirtualProtect(p, n, prot, &old);
}
static void JitVerifyExitStub();

// ---- lazy frames (docs/207 §12.3, §12.7; the host's v2): a compiled call site whose callee is compiled calls the callee's
// lazy body natively, with no frame record, MonoInvocation, depth or ThreadContext write. The callee's frame is written
// (JitLazyMat, the same words EA's push writes) only at the callee's first exit to an EA handler; the native call is then
// abandoned and the caller resumes through EA's return, as after any interpreted call. Block the call site pushes (the lazy
// body sees it at [esp+4]; it pushes nothing itself, so in a chain the outer block sits right above the return address
// into the outer lazy body). B_VT: the lazy body's vt cursor, [ebp-0xC] of a written frame.
enum { B_ARGS = 0, B_THIS = 4, B_RIP = 8, B_RSP = 12, B_RSLOT = 16, B_RM = 20, B_EBX = 24, B_EDI = 28, B_CIP = 32, B_LVL = 36, B_VT = 40, B_SIZE = 44 };
static void JitLazyMat();
struct JitLazyCell { const u8* rm; u8* entry; };  // callee -> its lazy body (NULL until compiled); call sites read entry
// a callvirt site of a virtual method: compares the receiver's class with EA's inline cache and takes the cache's target;
// JitGuardFill looks the target's lazy body and frame sizes up once per target change. A target not transformed yet leaves
// rm NULL (asked again at the next call), one with no lazy body leaves entry NULL (bails until the cache changes or the
// target compiles: the publish step refills). unbox (CallExit): 4 when the cache's class is a value type and the target takes a
// value-type this, as EA's callvirt passes box + 4 then (0xE54B2C-0xE54B41 [verified]); the site adds it to the receiver.
// bound ([MonoJit] BoundCall, docs/537 §22): kJitBound row + 1 when the target is an allowed EA native body (entry stays NULL).
// tRm / tNoLazy (Count=1): the targets this site bailed "no lazy body" on, and how often (the jitcallee lines); tOther: bails on
// targets past the JCN_TGT named ones (docs/537 §23 bail census: printed as "(other)", never folded into a named row).
static const int JCN_TGT = 8;
struct JitGuardSite { const u8* rm; u8* entry; DWORD w38, w3E, wLoc, w3C, wVt; const DWORD* cls; DWORD unbox; int bound; const u8* tRm[JCN_TGT]; LONG tNoLazy[JCN_TGT], tOther; };
#include "monojit-bound.h"  // [MonoJit] BoundCall: the allow list, JitBoundCall, JitBoundEmit (shared with monohost)
static int g_jitCellCap = JIT_METH_MAX, g_jitGuardCap = JIT_METH_MAX / 2;  // one cell a method, a guard site per two (2048 / 1024 before T4096)
static JitLazyCell* g_jitLazyCell;   // carved from the region
static JitGuardSite* g_jitGuard;
static int g_jitLazyCellN, g_jitGuardN;
// D2 ([MonoJit] CellHash=1, default 0; docs/537 §30): an open-addressed index over the cells (slot = cell index + 1), so a
// guard fill stops walking N/2 rows (0.23 ns a row, ~0.63 us a hit at ~5.5k cells). Cells are only appended and reset all at
// once (N = 0, cleared here on the next lookup), so a slot whose index is >= N is free. Same answers as the scan (selftest).
static int* g_jitCellHash;
static unsigned g_jitCellHashMask;
static bool JitCellHashOn(int cap) {
    unsigned n = 1;
    while (n < 2u * (unsigned)cap) n <<= 1;  // load <= 1/2, so a probe always meets a free slot
    if (g_jitCellHash) HeapFree(GetProcessHeap(), 0, g_jitCellHash);
    g_jitCellHash = (int*)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, sizeof(int) * n);
    g_jitCellHashMask = g_jitCellHash ? n - 1 : 0;
    return g_jitCellHash != NULL;
}
static JitLazyCell* JitLazyCellFor(const u8* rm) {
    if (g_jitCellHash) {
        if (!g_jitLazyCellN) memset(g_jitCellHash, 0, sizeof(int) * (g_jitCellHashMask + 1));
        for (unsigned h = (unsigned)((uintptr_t)rm >> 2) * 2654435761u & g_jitCellHashMask;; h = (h + 1) & g_jitCellHashMask) {
            const int s = g_jitCellHash[h] - 1;
            if (s < 0 || s >= g_jitLazyCellN) {  // free: rm has no cell yet
                if (g_jitLazyCellN >= g_jitCellCap) return NULL;
                g_jitCellHash[h] = g_jitLazyCellN + 1;
                g_jitLazyCell[g_jitLazyCellN].rm = rm;
                return &g_jitLazyCell[g_jitLazyCellN++];
            }
            if (g_jitLazyCell[s].rm == rm) return &g_jitLazyCell[s];
        }
    }
    for (int i = 0; i < g_jitLazyCellN; i++) if (g_jitLazyCell[i].rm == rm) return &g_jitLazyCell[i];
    if (g_jitLazyCellN >= g_jitCellCap) return NULL;
    g_jitLazyCell[g_jitLazyCellN].rm = rm;
    return &g_jitLazyCell[g_jitLazyCellN++];
}
static void __cdecl JitGuardFill(JitGuardSite* s, const u8* rm) {
    s->rm = NULL, s->entry = NULL, s->bound = 0;
    if (!rm) return;
    const DWORD fl = *(const DWORD*)(rm + 0x44);
    if (!(fl & 0x100)) return;
    s->rm = rm;
    if (*(const DWORD*)(rm + 0x24)) { if (fl & 0x200) s->bound = JitBoundOf(rm); return; }  // an EA native body: BoundCall's list or a bail
    if (!(fl & 0x200)) return;  // no this
    JitLazyCell* cell = JitLazyCellFor(rm);
    if (!cell || !cell->entry) return;
    s->w38 = *(const unsigned short*)(rm + 0x38), s->w3E = *(const unsigned short*)(rm + 0x3E);
    s->wVt = s->w3E + *(const unsigned short*)(rm + 0x34);
    s->wLoc = s->wVt + *(const unsigned short*)(rm + 0x36);
    s->w3C = (fl & 0x800) ? *(const unsigned short*)(rm + 0x3C) : 0;
    const u8* k = s->cls ? (const u8*)(uintptr_t)*s->cls : NULL;  // the cache's class, the one the site just compared
    s->unbox = (fl & 0x400) && k && (k[0x14] & 8) ? 4 : 0;
    s->entry = cell->entry;
}
// a method off for the session (a verify mismatch): no call site enters its lazy body any more
static void JitLazyOff(const u8* rm) {
    for (int i = 0; i < g_jitLazyCellN; i++) if (g_jitLazyCell[i].rm == rm) g_jitLazyCell[i].entry = NULL;
    for (int i = 0; i < g_jitGuardN; i++) if (g_jitGuard[i].rm == rm) g_jitGuard[i].entry = NULL;
}
static void JitTrapOpenStub();
static void JitTrapCloseStub();

// ---- count mode (docs/data/monojit-exits-handoff.md C0), off by default: [MonoJit] Count=1. The host's MONOHOST_JITCOUNT census in
// game: one counter per exit site, per lazy call site and bail reason, per lazy-body exit that wrote frames (callee, exit word), calls
// and positions run per compiled method. Off = no table, no emitted byte. Counters live in one VirtualAlloc block (never in a save);
// JcnReport logs them as the host's jitbail / jitmat / jitnew / jitcalls / jitexit lines every 5 min, after each save and at exit.
// Increments are plain `inc [abs]` (not locked): compiled code runs on the sim thread (and the loading thread before the first tick).
// Exit sites (docs/537 §38): compiled code increments each site's counter by its absolute address (EmitExit -> incAbs(&s.n)), so a
// site never moves: the table is a list of 32768-entry chunks (16 bytes each, 512 KB), the next one committed at the insert that
// needs it (compile time, under g_jitCs; the readers are JcnReport on the sim thread and the selftest). [MonoJit] ExitSiteMaxMB
// (default 16, 1-64) caps the chunks; past it a site is dropped and counted (jcsDrop). The 11-18 fixed 32768 table was full on BP
// 11-29 before the late compiles (the yield bodies), and their exit counts read 0.
static const int JCN_CHUNK = 32768, JCN_CHUNKS_MAX = 128;
static int g_jcnChunkCap = 32;  // ExitSiteMaxMB * 2
static const int JCN_BAILS = 8192, JCN_MATS = 4096, JCN_LINES = 6000, JCN_REPORTS = 64;
static const char* const kJcnBail[12] = {"null this", "null *this", "null vtable", "remoting", "boxed vt", "cache class", "no lazy body",
                                         "ForceJIT", "depth slot", "no MonoInvocation", "no arena chunk", "arena full"};
struct JcnSite { int meth; unsigned short op; bool slow; volatile LONG n; const unsigned short* ip; };
struct JcnBail { const u8* callerRm; const unsigned short* ip; unsigned short op; bool lazy, guard; volatile LONG r[12]; JitGuardSite* gs; };
struct JcnMat { const u8* rm; DWORD ip; unsigned short op; LONG n; };
struct JcnTabs {
    JcnSite* chunk[JCN_CHUNKS_MAX]; JcnBail bail[JCN_BAILS]; JcnMat mat[JCN_MATS];
    volatile LONG calls[JIT_METH_MAX], posRun[JIT_METH_MAX];
    // docs/537 §36 R-4: yield-body exits per method, apart from site[] (BP 11-29 filled all 32768 sites before the yield bodies
    // compiled, so their ybrow lines read 0 exits)
    volatile LONG ybRet[JIT_METH_MAX], ybEx[JIT_METH_MAX], ybYld[JIT_METH_MAX];
    int siteN, bailN, matN, matLast, meth, reports; bool slow; DWORD lastTick; LONG lastSave;
};
static JcnTabs* g_jcn;
static bool JcnOn() {
    if (!g_jcn) g_jcn = (JcnTabs*)VirtualAlloc(NULL, sizeof(JcnTabs), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (g_jcn) g_jcn->lastTick = GetTickCount(), g_jcn->lastSave = ts3native_counters.saveCount;
    return g_jcn != NULL;
}
static JcnSite& JcnSiteAt(JcnTabs* t, int i) { return t->chunk[i / JCN_CHUNK][i % JCN_CHUNK]; }
// the next site slot: a new chunk when the last one is full, NULL (counted) past the cap or when the commit fails
static JcnSite* JcnSiteNew(JcnTabs* t) {
    const int c = t->siteN / JCN_CHUNK;
    if (c >= g_jcnChunkCap) { InterlockedIncrement(&ts3native_counters.jcsDrop); return NULL; }
    if (!t->chunk[c]) {
        t->chunk[c] = (JcnSite*)VirtualAlloc(NULL, sizeof(JcnSite) * JCN_CHUNK, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (!t->chunk[c]) { InterlockedIncrement(&ts3native_counters.jcsDrop); return NULL; }
        InterlockedIncrement(&ts3native_counters.jcsChunks);
        InterlockedExchangeAdd(&ts3native_counters.jcsKB, (LONG)(sizeof(JcnSite) * JCN_CHUNK >> 10));
    }
    InterlockedIncrement(&ts3native_counters.jcsEntries);
    return &t->chunk[c][t->siteN++ % JCN_CHUNK];
}
static void JcnExitSite(Em& e, const unsigned short* ip, DWORD op) {
    JcnTabs* t = g_jcn;
    if (!t) return;
    JcnSite* const p = JcnSiteNew(t);
    if (!p) return;
    JcnSite& s = *p;
    s.meth = t->meth, s.op = (unsigned short)op, s.slow = t->slow, s.n = 0, s.ip = ip;
    e.incAbs(&s.n);
}
static JcnBail* JcnBailSite(const u8* callerRm, const unsigned short* ip, DWORD op, bool lazy, JitGuardSite* gs) {
    JcnTabs* t = g_jcn;
    if (!t || t->bailN >= JCN_BAILS) return NULL;
    JcnBail& b = t->bail[t->bailN++];
    memset(&b, 0, sizeof(b));
    b.callerRm = callerRm, b.ip = ip, b.op = (unsigned short)op, b.lazy = lazy, b.guard = gs != NULL, b.gs = gs;
    return &b;
}
// count mode, a guard's "no lazy body" bail (docs/537 §22, I-476-1): which target it bailed on (eax = the cache's target; 0 after
// a bound call's exception = the site's target). JCN_TGT targets a site; the rest count on tOther.
static void __cdecl JcnGuardBail(JitGuardSite* s, const u8* target) {
    if (!target) target = s->rm;
    int i = 0;
    while (i < JCN_TGT && s->tRm[i] && s->tRm[i] != target) i++;
    if (i == JCN_TGT) { s->tOther++; return; }
    if (!s->tRm[i]) s->tRm[i] = target;
    s->tNoLazy[i]++;
}
static void JcnMatHit(const u8* rm, DWORD ip, DWORD op) {  // JitLazyMatC: the innermost callee and its exit ip
    JcnTabs* t = g_jcn;
    int i = t->matLast;
    if (i >= t->matN || t->mat[i].rm != rm || t->mat[i].ip != ip)
        for (i = 0; i < t->matN && (t->mat[i].rm != rm || t->mat[i].ip != ip); i++) {}
    if (i == t->matN) { if (i >= JCN_MATS) return; t->mat[t->matN++] = {rm, ip, (unsigned short)op, 0}; }
    t->mat[i].n++, t->matLast = i;
}
static const char* JcnOpName(DWORD op) { return op < 0x1A9 && g_jitOpNames[op] ? g_jitOpNames[op] : "?"; }
typedef void (*JcnOut)(const char* line);
static void JcnLog(const char* line) { Log("%s", line); }
// the host's line formats (monohost-jit.cpp JitCountReport), only rows that ran; cut at JCN_LINES (bail / new / mat first)
static int JcnReportTo(const char* why, JcnOut out) {
    JcnTabs* t = g_jcn;
    char line[640], cn[128];
    int lines = 0, cut = 0;
    auto put = [&]() { if (lines < JCN_LINES) out(line), lines++; else cut++; };
    SFmt(line, "jitcount: begin %s #%d, %d methods, %d exit sites, %d call sites, %d mat rows, %ld site chunks (%ld KB), %ld sites dropped", why, t->reports + 1, g_jitMethN, t->siteN, t->bailN, t->matN,
         ts3native_counters.jcsChunks, ts3native_counters.jcsKB, ts3native_counters.jcsDrop);
    out(line);
    for (int i = 0; i < t->bailN; i++) {
        const JcnBail& S = t->bail[i];
        int o = 0;
        char rs[400];
        rs[0] = 0;
        for (int r = 0; r < 12; r++) if (S.r[r]) o += _snprintf_s(rs + o, sizeof(rs) - o, _TRUNCATE, " %s=%ld", kJcnBail[r], S.r[r]);
        if (!o) continue;
        SFmt(line, "jitbail %s %d %X %s %s%s", JitMethodName(S.callerRm, cn, sizeof(cn)), (int)(S.ip - *(const unsigned short* const*)S.callerRm),
                  S.op, S.lazy ? "lazy" : "normal", S.guard ? "guard" : "direct", rs);
        put();
    }
    // "jitcallee <caller> <ip> <op> <lazy|normal> <target> native=<0|1> bound=<row|0> nolazy=<n>": the targets of each guard's
    // "no lazy body" bails, native = EA bound body (RuntimeMethod+0x24), bound = BoundCall row + 1 of the site's current target
    for (int i = 0; i < t->bailN; i++) {
        const JcnBail& S = t->bail[i];
        if (!S.gs) continue;
        if (S.gs->tOther) {  // targets past the named rows: native flag unknown
            SFmt(line, "jitcallee %s %d %X %s (other) native=? bound=0 nolazy=%ld", JitMethodName(S.callerRm, cn, sizeof(cn)),
                      (int)(S.ip - *(const unsigned short* const*)S.callerRm), S.op, S.lazy ? "lazy" : "normal", S.gs->tOther);
            put();
        }
        for (int k = 0; k < JCN_TGT; k++) {
            if (!S.gs->tNoLazy[k]) continue;
            const u8* r = S.gs->tRm[k];
            char tn[128];
            SFmt(line, "jitcallee %s %d %X %s %s native=%d bound=%d nolazy=%ld", JitMethodName(S.callerRm, cn, sizeof(cn)),
                      (int)(S.ip - *(const unsigned short* const*)S.callerRm), S.op, S.lazy ? "lazy" : "normal", r ? JitMethodName(r, tn, sizeof(tn)) : "(none)",
                      r && *(const DWORD*)(r + 0x24) ? 1 : 0, r == S.gs->rm ? S.gs->bound : 0, S.gs->tNoLazy[k]);
            put();
        }
    }
    // "jitnew <meth> <word> <exits> <vt> <class flags +0x14> <ctor>", vt = EA's value-type test 0xE52160 (as the host's line)
    for (int s = 0; s < t->siteN; s++) {
        const JcnSite& S = JcnSiteAt(t, s);
        if (S.op != 0xF4 || !S.n || S.meth >= g_jitMethN) continue;
        const u8* rm = g_jitMeth[S.meth].rm;
        const u8* c = (const u8*)(uintptr_t)(*(const DWORD* const*)(rm + 0x14))[S.ip[1]];
        const u8* mm = c ? *(const u8* const*)(c + 8) : NULL;
        const u8* k = mm ? *(const u8* const*)(mm + 8) : NULL;
        if (!k) continue;
        const bool vt = k[0xA6] == 0x11 ? !(k[0x14] & 0x10)
                      : k[0xA6] == 0x15 && (*(const DWORD*)(*(const u8* const*)(*(const u8* const*)(k + 0xA0) + 4) + 0x14) >> 3 & 1);
        SFmt(line, "jitnew %d %d %ld %d %X %s", S.meth, (int)(S.ip - *(const unsigned short* const*)rm), S.n, vt, *(const DWORD*)(k + 0x14), JitMethodName(c, cn, sizeof(cn)));
        put();
    }
    for (int i = 0; i < t->matN; i++) {
        const JcnMat& S = t->mat[i];
        SFmt(line, "jitmat %ld %s %d %s", S.n, JcnOpName(S.op), (int)((const unsigned short*)(uintptr_t)S.ip - *(const unsigned short* const*)S.rm),
                  JitMethodName(S.rm, cn, sizeof(cn)));
        put();
    }
    for (int m = 0; m < g_jitMethN; m++)
        if (t->calls[m] || t->posRun[m]) {
            SFmt(line, "jitcalls %d %ld %ld %d %s", m, t->calls[m], t->posRun[m], g_jitMeth[m].posN - g_jitMeth[m].pos0, g_jitMeth[m].name);
            put();
        }
    for (int s = 0; s < t->siteN; s++) {
        const JcnSite& S = JcnSiteAt(t, s);
        if (!S.n || S.meth >= g_jitMethN) continue;
        SFmt(line, "jitexit %d %X %s %s %ld", S.meth, S.op, JcnOpName(S.op), S.slow ? "slow" : "op", S.n);
        put();
    }
    // docs/537 §31 (M2 gate): one uncapped line per YRows method (the capped jitexit rows of ~5k methods can leave them out):
    // entries, ret exits, other exits, exit sites taken, call-exit sites (call, con.call, callvirt, con.callvirt, newobj) taken
    for (int m = 0; g_jitYRows && m < g_jitMethN; m++) {
        bool y = false;
        for (int i = 0; i < g_jitYRowCnt && !y; i++) y = JitYEnds(g_jitMeth[m].name, g_jitYRowP[i].key);
        if (!y) continue;
        LONG rets = 0, exits = 0;
        int taken = 0, callTaken = 0;
        for (int s = 0; s < t->siteN; s++) {
            const JcnSite& S = JcnSiteAt(t, s);
            if (S.meth != m || !S.n) continue;
            const char* on = JcnOpName(S.op);
            taken++;
            if (!strncmp(on, "ret", 3)) { rets += S.n; continue; }
            exits += S.n;
            if ((S.op >= 0xEA && S.op <= 0xED) || S.op == 0xF4) callTaken++;
        }
        SFmt(line, "jitcount yrow %s: entries %ld, ret exits %ld, other exits %ld, exit sites taken %d, call-exit sites taken %d",
                  g_jitMeth[m].name, t->calls[m], rets, exits, taken, callTaken);
        out(line);
    }
    // docs/537 §36 R-4 (go gate: <= 0.25 exits per executed position): one uncapped line per compiled yield-body row
    for (int m = 0; g_jitYb && m < g_jitMethN; m++) {
        if (!g_jitMeth[m].yld || !JitYbKey(g_jitMeth[m].name)) continue;
        const LONG rets = t->ybRet[m], exits = t->ybEx[m], yields = t->ybYld[m];
        const LONG pos = t->posRun[m];
        SFmt(line, "jitcount ybrow %s: entries %ld, positions run %ld, ret exits %ld, other exits %ld, yield exits %ld, exits per position %.3f",
                  g_jitMeth[m].name, t->calls[m], pos, rets, exits, yields, pos > 0 ? (double)(rets + exits) / pos : 0.0);
        out(line);
    }
    SFmt(line, "jitcount: end %s #%d, %d lines, %d left out (cap %d)", why, ++t->reports, lines, cut, JCN_LINES);
    out(line);
    return lines;
}
static void JcnReport(const char* why) {  // the game's tables can be half torn down at exit: a fault ends the report, never the game
    if (!g_jcn || g_jcn->reports >= JCN_REPORTS) return;
    __try { JcnReportTo(why, JcnLog); } __except (EXCEPTION_EXECUTE_HANDLER) { Log("jitcount: fault 0x%08lX in the %s report", GetExceptionCode(), why); }
}
static void JcnTick() {  // sim thread, end of a Simulate iteration
    JcnTabs* t = g_jcn;
    const DWORD now = GetTickCount();
    if (t->lastSave != ts3native_counters.saveCount) t->lastSave = ts3native_counters.saveCount, t->lastTick = now, JcnReport("save");
    else if (now - t->lastTick >= 300000) t->lastTick = now, JcnReport("interval");
}
static void JtReport(const char* why);  // monojit-time.h
static void JcnExit() { JcnReport("exit"); JtReport("exit"); }  // DLL_PROCESS_DETACH (+ [MonoJit] Time: the last timing report)

// exit to the live handler of base opcode `op` at ip (state is exactly the interpreter's: esi, frame memory)
static void EmitExit(Em& e, const unsigned short* ip, DWORD op, bool ret) {
    e.incAbs(&ts3native_counters.jitExits);
    if (g_jcn) JcnExitSite(e, ip, op);
    if (g_jcn && g_jitYbNow) {  // docs/537 §36 R-4 (count mode only): exits of the yield bodies, and the yield opcodes among them
        e.incAbs(&ts3native_counters.jitYbExits);
        e.incAbs(ret ? &g_jcn->ybRet[g_jitMethN] : &g_jcn->ybEx[g_jitMethN]);  // K_RET (ret, ret.void, ret.vt); rethrow is an other exit (review 11-29)
        if (op >= 0x1A6 && op <= 0x1A8) e.incAbs(&ts3native_counters.jitYbYieldExits), e.incAbs(&g_jcn->ybYld[g_jitMethN]);
    }
    e.b(0xBF); e.d((DWORD)(uintptr_t)ip);   // mov edi, ip
    if (g_jitLazyPass) {                     // lazy body: write the frame first, then the same exit
        e.movRI(EAX, op);
        e.jmpTo((const void*)JitLazyMat);
        return;
    }
    if (ret && g_jitMode == 2) { e.jmpTo((const void*)JitVerifyExitStub); return; }
    if (ret && (op == 6 || op == 7) && g_jitRtOn && !g_jitRtDead && !g_jitYbNow) { e.jmpTo(g_jitRtEntry[op - 6]); ts3native_counters.rtdSites++; return; }  // RetTeardown
    e.op(0x89, EDI, EBP, -4);                // mov [ebp-4], edi
    e.movRI(EAX, op);
    e.rr(0x8B, EAX, EDX);                    // mov edx, eax (rr: r/m operand first, reg operand second)
    e.b(0xFF); e.b(0x25); e.d((DWORD)(uintptr_t)(g_jitTableP + op));  // jmp dword ptr [table + op*4]: the live entry (Satb's stub in a span)
}
// docs/537 §37: the end of a native run at a clause boundary. ip is stored as an exit stores it and the dispatch goes through the
// live JIT_OP entry (JitEnter), which starts the next run at this word's own entry (behind this stub)
static void EmitYbSplit(Em& e, const unsigned short* ip) {
    e.incAbs(&ts3native_counters.jitYbcSplitRuns);
    e.b(0xBF); e.d((DWORD)(uintptr_t)ip);    // mov edi, ip
    e.op(0x89, EDI, EBP, -4);                // mov [ebp-4], edi
    e.movRI(EAX, JIT_OP);
    e.rr(0x8B, EAX, EDX);                    // mov edx, eax
    e.b(0xFF); e.b(0x25); e.d((DWORD)(uintptr_t)(g_jitTableP + JIT_OP));
}
// the value-type moves' pieces: the vt cursor ([ebp-0xC], or the block's B_VT in a lazy body), a memcpy through EA's CRT thunk
// (cdecl: eax, ecx, edx go). The block reads happen with esp at the body's entry value, so the opEsp offsets hold.
static void VtLoad(Em& e, int r) { if (g_jitLazyPass) e.opEsp(0x8B, r, 4 + B_VT); else e.op(0x8B, r, EBP, -0xC); }
static void VtStore(Em& e, int r) { if (g_jitLazyPass) e.opEsp(0x89, r, 4 + B_VT); else e.op(0x89, r, EBP, -0xC); }
static void VtAdd(Em& e, int n) {  // add dword [cursor], n
    if (!n) return;
    if (g_jitLazyPass) { e.b(0x81); e.b(0x84); e.b(0x24); e.d(4 + B_VT); } else { e.b(0x81); e.m(0, EBP, -0xC); }
    e.d((DWORD)n);
}
static void VtCopy(Em& e, int dst, int src, DWORD n) {  // memcpy(dst, src, n): push n; push src; push dst; call thunk; add esp, 12
    e.b(0x68); e.d(n); e.b(0x50 + src); e.b(0x50 + dst);
    e.b(0xE8); e.d(g_jitMemcpy - ((DWORD)(uintptr_t)e.p + 4));
    e.b(0x83); e.b(0xC4); e.b(12);
}
// round 10 C5 (docs/207 §16.3): isinst of a class whose kind is settled (EA's 0xE56502: null stays; interface through the
// max-iid test and Class_GetInterfaceOffset 0xD70870; else the supertype table at depth). The class-init bit [class+0x14]&1,
// the remoting bit 0x40000 and an array class leave the site to EA's handler.
static bool EmitIsinst(Em& e, const u8* c, u8** cast = NULL) {  // cast: castclass, a failed test takes these two jumps, the slot stays
    if (!c || !(c[0x14] & 1) || (*(const DWORD*)(c + 0x14) & 0x40000) || c[0x10]) return false;
    e.op(0x8B, ECX, ESI, -8); e.rr(0x85, ECX, ECX); u8* isNull = e.jcc(0x84);
    e.op(0x8B, EDX, ECX, 0); e.op(0x8B, EAX, EDX, 0);  // vtable, class
    u8* no0, * no1;
    if (c[0x60] & 0x20) {
        const DWORD iid = *(const unsigned short*)(c + 0x44);
        e.b(0x66); e.b(0x81); e.m(7, EDX, 0x14); e.b(iid & 0xFF); e.b(iid >> 8); no0 = e.jcc(0x82);  // cmp word [vtable+0x14], iid; jb
        e.b(0x68); e.d(iid); e.b(0x50);
        e.b(0xE8); e.d(g_jitIfaceOff - ((DWORD)(uintptr_t)e.p + 4));
        e.b(0x83); e.b(0xC4); e.b(8);
        e.b(0x83); e.b(0xF8); e.b(0xFF); no1 = e.jcc(0x84);                                          // cmp eax, -1; je
    } else {
        const DWORD depth = *(const unsigned short*)(c + 0x40);
        e.b(0x66); e.b(0x81); e.m(7, EAX, 0x40); e.b(depth & 0xFF); e.b(depth >> 8); no0 = e.jcc(0x82);  // cmp word [class+0x40], depth; jb
        e.op(0x8B, EAX, EAX, 0x3C);
        e.b(0x81); e.m(7, EAX, (int)(depth - 1) * 4); e.d((DWORD)(uintptr_t)c); no1 = e.jcc(0x85);        // cmp [supertypes + depth*4 - 4], class; jne
    }
    if (cast) { cast[0] = no0, cast[1] = no1; Fix(isNull, e.p); return true; }
    u8* skip = e.jmp();
    Fix(no0, e.p), Fix(no1, e.p);
    e.b(0xC7); e.m(0, ESI, -8); e.d(0);
    Fix(skip, e.p), Fix(isNull, e.p);
    return true;
}
// round 10 C5 (docs/207 §16.3): a direct call of an internal call that cannot raise and reads no frame [verified: disassembly
// of both, one pointer argument on the eval stack, one object back]. EA's path (frame push, 0xE52630: setjmp, thunk, result
// marshal) goes; its managed_code byte [ThreadContext+0x15] stays, its interruption checkpoint waits for the next EA call.
// Null exits: EA's path faults or throws. A lazy body never gets one: it makes no native call that can allocate.
static const struct { const char* ns, * cls, * name; DWORD fn; } kJitIcalls[] = {
    {"System", "Type", "internal_from_handle", TS3A(0x00E7AB60)}, {"System", "Enum", "get_value", TS3A(0x00E7D520)},
};
static DWORD JitIcallFn(const unsigned short* ip, const u8* callerRm) {
    const u8* c = (const u8*)(uintptr_t)(*(const DWORD* const*)(callerRm + 0x14))[ip[1]];
    const u8* mm = c ? *(const u8* const*)(c + 8) : NULL;
    if (!mm || !(*(const unsigned short*)(mm + 2) & 0x1000)) return 0;  // MonoMethod.iflags: internal call
    const u8* k = *(const u8* const*)(mm + 8);
    for (const auto& i : kJitIcalls)
        if (!strcmp(*(const char* const*)(mm + 0x18), i.name) && !strcmp(*(const char* const*)(k + 0x34), i.cls) && !strcmp(*(const char* const*)(k + 0x38), i.ns)) return i.fn;
    return 0;
}
// docs/537 §20 A: the pure Array icalls, inline at a call / callvirt site. EA's functions [verified: game disassembly 2026-11-08, the
// same bytes as the host's; the icall table's pointers at 0x10B58D4 / 0x10B58D8 / 0x10B58DC hold these addresses, JitPureIcallsOk
// checks bytes and table once at install]: GetLength(this, dim) 0xE79FC0 and GetLowerBound(this, dim) 0xE7A000 raise
// IndexOutOfRangeException iff dim < 0 or dim >= klass->rank (vtable->klass +0x10), else bounds (this+4) NULL gives max_length
// (this+8) / 0, else bounds[dim] .length (+0) / .lower_bound (+4); GetRank(this) 0xE79FB0 is klass->rank. They read no frame and
// do not allocate, so a lazy body may run them. A null this or a bad dimension exits before any change: EA's call path throws.
// EA's icall return leaves the result slot's high dword as the word above the arguments ([esi+4], as EmitIcall).
static const u8 kPureGetLength[] = {0x56, 0x8B, 0x74, 0x24, 0x08, 0x57, 0x8B, 0x7C, 0x24, 0x10, 0x85, 0xFF, 0x7C, 0x0C, 0x8B, 0x06, 0x8B, 0x08, 0x0F, 0xB6,
    0x51, 0x10, 0x3B, 0xFA, 0x7C, 0x0E, 0xE8, TS3A_PICK(0xC1, 0xC1, 0xB1), 0xD2, 0xFF, 0xFF, 0x50, 0xE8, TS3A_PICK(0x0B, 0x1B, 0x0B), 0x79, 0x02, 0x00, 0x83, 0xC4, 0x04, 0x8B, 0x46, 0x04, 0x85,
    0xC0, 0x75, 0x06, 0x8B, 0x46, 0x08, 0x5F, 0x5E, 0xC3, 0x8B, 0x04, 0xF8};
static const u8 kPureGetLower[] = {0x56, 0x8B, 0x74, 0x24, 0x0C, 0x85, 0xF6, 0x57, 0x8B, 0x7C, 0x24, 0x0C, 0x7C, 0x0C, 0x8B, 0x07, 0x8B, 0x08, 0x0F, 0xB6,
    0x51, 0x10, 0x3B, 0xF2, 0x7C, 0x0E, 0xE8, TS3A_PICK(0x81, 0x81, 0x71), 0xD2, 0xFF, 0xFF, 0x50, 0xE8, TS3A_PICK(0xCB, 0xDB, 0xCB), 0x78, 0x02, 0x00, 0x83, 0xC4, 0x04, 0x8B, 0x47, 0x04, 0x85,
    0xC0, 0x75, 0x03, 0x5F, 0x5E, 0xC3, 0x8B, 0x44, 0xF0, 0x04, 0x5F, 0x5E, 0xC3};
static const u8 kPureGetRank[] = {0x8B, 0x44, 0x24, 0x04, 0x8B, 0x08, 0x8B, 0x11, 0x0F, 0xB6, 0x42, 0x10, 0xC3};
static bool JitPureIcallsOk() {
    return !memcmp((const void*)(uintptr_t)TS3A(0x00E79FC0), kPureGetLength, sizeof(kPureGetLength)) && !memcmp((const void*)(uintptr_t)TS3A(0x00E7A000), kPureGetLower, sizeof(kPureGetLower))
        && !memcmp((const void*)(uintptr_t)TS3A(0x00E79FB0), kPureGetRank, sizeof(kPureGetRank)) && *(const DWORD*)(uintptr_t)TS3A(0x010B58D4) == TS3A(0x00E79FC0)
        && *(const DWORD*)(uintptr_t)TS3A(0x010B58D8) == TS3A(0x00E7A000) && *(const DWORD*)(uintptr_t)TS3A(0x010B58DC) == TS3A(0x00E79FB0);
}
static int JitPureIcall(const unsigned short* ip, DWORD op, const u8* callerRm) {  // 1 GetLength, 2 GetLowerBound, 3 GetRank, 0 none
    const u8* c = (const u8*)(uintptr_t)(*(const DWORD* const*)(callerRm + 0x14))[op == 0xEA ? ip[1] : ip[3]];
    const u8* mm = c ? *(const u8* const*)(c + 8) : NULL;
    if (!mm || !(*(const unsigned short*)(mm + 2) & 0x1000) || (*(const unsigned short*)mm & 0x40)) return 0;  // internal call, not virtual
    const u8* k = *(const u8* const*)(mm + 8);
    if (strcmp(*(const char* const*)(k + 0x34), "Array") || strcmp(*(const char* const*)(k + 0x38), "System")) return 0;
    const char* n = *(const char* const*)(mm + 0x18);
    const int pk = !strcmp(n, "GetLength") ? 1 : !strcmp(n, "GetLowerBound") ? 2 : !strcmp(n, "GetRank") ? 3 : !strcmp(n, "FastCopy") ? 4 : 0;
    return pk == 4 ? (g_jitFastCopy ? 4 : 0) : g_jitPureIcalls ? pk : 0;  // each kind only with its own switch
}
// docs/537 §20 C3: Array.FastCopy(source, source_idx, dest, dest_idx, length) 0xE7A070 (icall table 0x10B58CC) [verified: game
// disassembly, handoff C3]: returns false unless both ranks (klass+0x10) match and both bounds (+4) are NULL, and idx + length <=
// max_length (+8, unsigned) for dest then source; element classes (klass+8) equal and a value type (flags +0x14 bit 3) without
// references (bit 23) = memmove(dest + 0x10 + size * dest_idx, source + 0x10 + size * source_idx, size * length), size = source
// klass+0x5C, true. Only that memmove path runs here; any other input, a null array or a negative index or length (managed
// Array.Copy throws before the call) returns 0 with nothing changed and the site exits, so EA's call (or [AutShadow] Satb's wrapper
// SatbRtFastCopy in the slot) runs as before. No allocation, no frame read, no reference stored; the destination range goes to
// JitSatbStore first (sim side of a span, as SatbRtFastCopy logs it). Compiled code runs only on the sim thread (JitEnter), so the
// wrapper's worker-side patch never applies here.
static const DWORD kFastCopyFnv = TS3A_PICK(0x555A37B8, 0x0FFE50AD, 0x5633837F);  // FNV-1a of EA's 641 bytes 0xE7A070..0xE7A2F0 (EA app: 0xE7A0C0, same code, operands moved)
static bool JitFastCopyOk() {
    const DWORD slot = *(const DWORD*)(uintptr_t)TS3A(0x010B58CC);
    return McFnv((const u8*)(uintptr_t)TS3A(0x00E7A070), 0x281) == kFastCopyFnv && (slot == TS3A(0x00E7A070) || slot == (DWORD)(uintptr_t)SatbRtFastCopy);
}
static volatile LONG g_jitFastCopySites, g_jitFastCopyRuns, g_jitFastCopyExits;
static int __cdecl JitFastCopy(const u8* src, int si, u8* dst, int di, int len) {
    if (!src || !dst || si < 0 || di < 0 || len < 0) return g_jitFastCopyExits++, 0;
    const u8* sk = **(const u8* const* const*)src, *dk = **(const u8* const* const*)dst;
    if (sk[0x10] != dk[0x10] || *(void* const*)(src + 4) || *(void* const*)(dst + 4)) return g_jitFastCopyExits++, 0;
    if ((unsigned)(di + len) > *(const unsigned*)(dst + 8) || (unsigned)(si + len) > *(const unsigned*)(src + 8)) return g_jitFastCopyExits++, 0;
    const u8* el = *(const u8* const*)(sk + 8);
    const DWORD fl = el ? *(const DWORD*)(el + 0x14) : 0;
    if (el != *(const u8* const*)(dk + 8) || !(fl & 8) || (fl & (1u << 23))) return g_jitFastCopyExits++, 0;
    const int sz = *(const int*)(sk + 0x5C);
    if (len) JitSatbStore((DWORD)(uintptr_t)(dst + 0x10 + sz * di), (DWORD)(sz * len));
    memmove(dst + 0x10 + sz * di, src + 0x10 + sz * si, (size_t)(unsigned)(sz * len));
    g_jitFastCopyRuns++;
    return 1;
}
static void EmitPureIcall(Em& e, int kind, u8** exitRel) {
    if (kind == 4) {  // FastCopy: five args at [esi-40]..[esi-8]; 0 = exit before any change; the bool result keeps [esi+4] high, as kind 1
        for (int d = -8; d >= -40; d -= 8) e.op(0xFF, 6, ESI, d);  // push dword [esi+d]: length .. source
        e.b(0xE8); e.d((DWORD)(uintptr_t)JitFastCopy - ((DWORD)(uintptr_t)e.p + 4)); e.b(0x83); e.b(0xC4); e.b(20);
        e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
        e.op(0x8B, ECX, ESI, 4); e.op(0x89, EAX, ESI, -40); e.op(0x89, ECX, ESI, -36); e.addEsi(-32);
        g_jitFastCopySites++; return;
    }
    const int thisOff = kind == 3 ? -8 : -16;
    e.op(0x8B, EAX, ESI, thisOff); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
    e.op(0x8B, EDX, EAX, 0); e.op(0x8B, EDX, EDX, 0); e.b(0x0F); e.b(0xB6); e.b(0x52); e.b(0x10);  // movzx edx, byte [edx+0x10]: rank
    if (kind == 3) { e.op(0x8B, ECX, ESI, 4); e.op(0x89, EDX, ESI, -8); e.op(0x89, ECX, ESI, -4); return; }
    e.op(0x8B, ECX, ESI, -8); e.rr(0x3B, EDX, ECX); exitRel[1] = e.jcc(0x83);                      // cmp ecx, edx; jae (dim < 0 or >= rank)
    e.op(0x8B, EDX, EAX, 4); e.rr(0x85, EDX, EDX); e.b(0x74); u8* nob = e.p; e.b(0);              // bounds; jz nob
    e.b(0x8B); e.b(0x44); e.b(0xCA); e.b(kind == 1 ? 0 : 4);                                        // mov eax, [edx+ecx*8 (+4)]
    e.b(0xEB); u8* st = e.p; e.b(0);
    *nob = (u8)(e.p - (nob + 1));
    if (kind == 1) e.op(0x8B, EAX, EAX, 8); else e.rr(0x33, EAX, EAX);                             // max_length, or 0
    *st = (u8)(e.p - (st + 1));
    e.op(0x8B, ECX, ESI, 4); e.op(0x89, EAX, ESI, -16); e.op(0x89, ECX, ESI, -12); e.addEsi(-8);
}
// fld, fld, fucomip st(1), fstp st(0), setcc al [, setcc cl; and or or] (docs/221, tools/emu/specs/mint_float.py fcmp); al = the relation
static void EmitFcmp(Em& e, int x) {
    e.fld8(ESI, x & 1 ? -8 : -16); e.fld8(ESI, x & 1 ? -16 : -8);
    e.b(0xDF); e.b(0xE9); e.b(0xDD); e.b(0xD8);
    e.b(0x0F); e.b((x >> 8) & 0xFF); e.b(0xC0);
    if ((x >> 16) & 0xFF) { e.b(0x0F); e.b((x >> 16) & 0xFF); e.b(0xC1); e.b(x & 2 ? 0x0A : 0x22); e.b(0xC1); }
}
static void EmitFpStore(Em& e, int w, int base, int disp) {  // st(0) to a slot: r4 as EA's 0xE58966, twice through a float
    if (w == 7) { e.fstp4(EBP, -0x1C); e.fld4(EBP, -0x1C); e.fstp4(base, disp); } else e.fstp8(base, disp);
}
static u8* EmitIcall(Em& e, DWORD fn) {  // returns the null exit's jcc; the slot keeps its high dword as EA's 8-byte return copy leaves it
    e.op(0x8B, EAX, ESI, -8); e.rr(0x85, EAX, EAX); u8* isNull = e.jcc(0x84);
    e.op(0x8B, ECX, EBP, 0xC); e.b(0xC6); e.m(0, ECX, 0x15); e.b(0);
    e.b(0x50); e.b(0xE8); e.d(fn - ((DWORD)(uintptr_t)e.p + 4)); e.b(0x83); e.b(0xC4); e.b(4);
    e.op(0x8B, ECX, EBP, 0xC); e.b(0xC6); e.m(0, ECX, 0x15); e.b(1);
    e.op(0x89, EAX, ESI, -8); e.op(0x8B, ECX, ESI, 4); e.op(0x89, ECX, ESI, -4);
    return isNull;
}
static void JitPatchMeth(const JitMeth& m, bool on);

// a type a con.callvirt dereferences to a reference (EA's 0xE52160 reads the container's valuetype bit)
static bool JitConRef(const u8* k) {
    if (!k) return false;
    const u8 t = k[0xA6];  // byval_arg.type
    if (t == 0x15) {       // GENERICINST: the container class decides
        const u8* gc = *(const u8* const*)(k + 0xA0);
        const u8* cc = gc ? *(const u8* const*)(gc + 4) : NULL;
        return cc && !(cc[0x14] & 8);
    }
    return t == 0x0E || t == 0x12 || t == 0x14 || t == 0x1C || t == 0x1D;  // string, class, array, object, szarray
}
// [MonoJit] Time=1: paired timing of the two verify passes (docs/handoff/jit-paired-timing.md)
#define JT_NL ""
#define JT_CALLS(i) (g_jcn ? g_jcn->calls[i] : (LONG)g_jitMeth[i].tick)  // Count=1: every call; else the fresh calls the verifier saw
static void JtSnap(LONG* s) {
    const Ts3nCounters& C = ts3native_counters;
    s[0] = C.jitLazySites, s[1] = C.jitGuardSites, s[2] = C.jitInlined, s[3] = C.jitWide, s[4] = C.rtdSites, s[5] = 0, s[6] = C.jitLazyBodies, s[7] = g_jitFastCopySites;
}
#include "monojit-time.h"
// a lazy call site's target and kind: call (0xEA, method in word 1), con.call (0xEB: the class word is skipped and the
// method is word 2, docs/213 §1 row 3), callvirt (0xEC, declared method in word 3) or con.callvirt of a reference type
// (0xED, method in word 4) of a non-virtual method of a reference type (direct) or of a virtual one (class guard on EA's
// inline cache). A direct target must be transformed (the site bakes in its frame sizes); a guarded site reads them from
// its JitGuardSite at run time.
// B2b: the class a newobj (0xF4, ctor in word 1) builds, when it takes EA's value-type branch [verified 0xE56152-0xE56215]:
// class = ctor->method->klass; not the array-ctor path ([class+0x24] == [0x1220E8C] goes to 0xE56188); valuetype flag 8, then
// 0xE52160 (VALUETYPE and not an enum, or a GENERICINST of a value-type container). Layout flag 4 is ours (EA does not read the
// size here: the vtresult after the newobj advances the cursor); a class failing any test stays EA's newobj for good.
static const u8* JitNewVtClass(const u8* c) {
    const u8* mm = c ? *(const u8* const*)(c + 8) : NULL;
    const u8* k = mm ? *(const u8* const*)(mm + 8) : NULL;
    if (!k || *(const DWORD*)(k + 0x24) == *g_jitArrCtorP || !(k[0x14] & 8) || !(k[0x14] & 4)) return NULL;
    const bool vt = k[0xA6] == 0x11 ? !(k[0x14] & 0x10)
                  : k[0xA6] == 0x15 && (*(const DWORD*)(*(const u8* const*)(*(const u8* const*)(k + 0xA0) + 4) + 0x14) >> 3 & 1);
    return vt ? k : NULL;
}
static bool JitLazySite(const unsigned short* ip, DWORD op, const u8* callerRm, const u8** cOut, bool* guardOut) {
    const DWORD* items = *(const DWORD* const*)(callerRm + 0x14);
    if (op == 0xF4) {  // B2b newobj of a value type: a direct site of the (instance, value-type this) ctor
        const u8* c = (const u8*)(uintptr_t)items[ip[1]];
        if (!g_jitNewVt || !JitNewVtClass(c)) return false;
        const DWORD fl = *(const DWORD*)(c + 0x44);
        if ((fl & 0x700) != 0x700 || *(const DWORD*)(c + 0x24)) return false;  // transformed, instance, value-type this; no native body
        *cOut = c, *guardOut = false;
        return true;
    }
    const u8* c = (const u8*)(uintptr_t)items[op == 0xEA ? ip[1] : op == 0xEB ? ip[2] : op == 0xEC ? ip[3] : ip[4]];
    const u8* mm = c ? *(const u8* const*)(c + 8) : NULL;
    if (!c || !mm) return false;
    if (op == 0xED && !JitConRef((const u8*)(uintptr_t)items[ip[3]])) return false;
    const DWORD fl = *(const DWORD*)(c + 0x44);
    bool guard = false;
    if (op == 0xEC || op == 0xED) {
        if (!(fl & 0x200) || (fl & 0x400)) return false;
        guard = (*(const unsigned short*)mm & 0x40) != 0;
    }
    if (guard && g_jitLeafOnly) return false;
    if (!guard && !(fl & 0x100)) return false;  // not transformed: its frame sizes are still 0
    if (!guard && *(const DWORD*)(c + 0x24)) return false;  // PR #334 (#295 594a2df): EA native body, EA's call (dispatcher 0xE525C0); guards: JitGuardFill
    *cOut = c, *guardOut = guard;
    return true;
}
// lazy call site. Every test EA's call path (and docs/139 McCall) makes runs before any write; any of them, or no lazy
// body yet, takes the normal exit. In a lazy body (a chain) the depth test adds the frames pending below this one, the
// block's level is one higher, and the return-slot word is this body's own vt cursor (its frame is not written).
static bool EmitLazyCall(Em& e, const unsigned short* ip, DWORD op, const u8* callerRm) {
    const u8* c; bool guard;
    if (!JitLazySite(ip, op, callerRm, &c, &guard)) return false;
    const DWORD fl = *(const DWORD*)(c + 0x44);
    // nvt (B2b, newobj of a value type): no receiver slot, this = the caller's vt cursor; EA writes no return-slot word, and its
    // newobj post (0xE561B0) pushes the cursor at the args' start; the cursor is not advanced (the vtresult that follows does it)
    const bool inst = (fl & 0x200) != 0, vtm = (fl & 0x400) != 0, lazy = g_jitLazyPass, nvt = op == 0xF4;
    JitLazyCell* cell = NULL;
    JitGuardSite* gs = NULL;
    if (guard) { if (g_jitGuardN >= g_jitGuardCap) return false; gs = &g_jitGuard[g_jitGuardN++]; gs->cls = &(*(const DWORD* const*)(callerRm + 0x14))[ip[1]]; }
    else if (!(cell = JitLazyCellFor(c))) return false;
    const DWORD* items = *(const DWORD* const*)(callerRm + 0x14);
    const int n = c[0x40], thisOff = -(n + 1) * 8, rsp = inst && !nvt ? thisOff : -n * 8, ripW = op == 0xEA || nvt ? 2 : op == 0xEB ? 3 : op == 0xEC ? 4 : 5;
    const unsigned short w38 = *(const unsigned short*)(c + 0x38), w3E = *(const unsigned short*)(c + 0x3E);
    const unsigned short w34 = *(const unsigned short*)(c + 0x34), w36 = *(const unsigned short*)(c + 0x36);
    const DWORD proxy = (DWORD)(uintptr_t)g_jitProxyClassP;
    u8* bail[16];
    u8 why[16];  // count mode: the bail reason per jump (kJcnBail)
    int nb = 0;
    u8* nolazy = NULL;  // BoundCall: the guard's "no lazy body" jump
    if (g_jt && g_jitMethN < g_jtCap) e.incAbs(&g_jt[g_jitMethN].guards);  // [MonoJit] Time: one lazy-site guard sequence run (this method's sites)
    if (guard) {  // receiver not null, with a vtable, not the remoting class, not a value type, of the cache's class; target = the cache's
        e.op(0x8B, ECX, ESI, thisOff); e.rr(0x85, ECX, ECX); why[nb] = 0, bail[nb++] = e.jcc(0x84);
        if (op == 0xED) { e.op(0x8B, ECX, ECX, 0); e.rr(0x85, ECX, ECX); why[nb] = 1, bail[nb++] = e.jcc(0x84); }  // this = *ptr
        e.op(0x8B, EAX, ECX, 0); e.rr(0x85, EAX, EAX); why[nb] = 2, bail[nb++] = e.jcc(0x84);
        e.op(0x8B, EAX, EAX, 0); e.b(0x3B); e.b(0x05); e.d(proxy); why[nb] = 3, bail[nb++] = e.jcc(0x84);
        if (!g_jitCallExit || op == 0xED) { e.b(0xF6); e.m(0, EAX, 0x14); e.b(8); why[nb] = 4, bail[nb++] = e.jcc(0x85); }  // a boxed value type: CallExit unboxes below
        e.b(0x3B); e.b(0x05); e.d((DWORD)(uintptr_t)&items[ip[1]]); why[nb] = 5, bail[nb++] = e.jcc(0x85);  // cmp eax, [cache.class]
        e.b(0xA1); e.d((DWORD)(uintptr_t)&items[ip[1] + 1]);                                   // mov eax, [cache.target]
        e.b(0x3B); e.b(0x05); e.d((DWORD)(uintptr_t)&gs->rm); u8* same = e.jcc(0x84);
        e.b(0x60); e.b(0x50); e.b(0x68); e.d((DWORD)(uintptr_t)gs);                             // pushad; push eax; push site
        e.b(0xE8); e.d((DWORD)(uintptr_t)JitGuardFill - ((DWORD)(uintptr_t)e.p + 4));
        e.b(0x83); e.b(0xC4); e.b(8); e.b(0x61);                                                // add esp, 8; popad
        Fix(same, e.p);
        e.b(0x83); e.b(0x3D); e.d((DWORD)(uintptr_t)&gs->entry); e.b(0);
        if (g_jitBoundMask) nolazy = e.jcc(0x84);                  // no lazy body: BoundCall's path below (docs/537 §22)
        else why[nb] = 6, bail[nb++] = e.jcc(0x84);              // no lazy body (yet)
        if (g_jitCallExit && op == 0xEC) { e.b(0x03); e.b(0x0D); e.d((DWORD)(uintptr_t)&gs->unbox); }  // add ecx, [site.unbox]: this = box + 4
    } else {
        e.b(0x83); e.b(0x3D); e.d((DWORD)(uintptr_t)&cell->entry); e.b(0); why[nb] = 6, bail[nb++] = e.jcc(0x84);  // no lazy body (yet)
    }
    e.b(0x80); e.b(0x3D); e.d((DWORD)(uintptr_t)g_jitForceJit); e.b(0x75); why[nb] = 7, bail[nb++] = e.jcc(0x85);  // MonoPatcher ForceJIT active
    if (nvt)
        VtLoad(e, ECX);  // this = the vt cursor (EA's 0xE5620C: [ebp-0x50] = [rec+0x20] = cursor); no zero fill, the ctor writes it
    else if (!guard) {
        if (inst && !vtm) {  // EA's remoting check reads this->vtable->klass (null: EA's path faults or throws)
            e.op(0x8B, ECX, ESI, thisOff); e.rr(0x85, ECX, ECX); why[nb] = 0, bail[nb++] = e.jcc(0x84);
            if (op == 0xED) { e.op(0x8B, ECX, ECX, 0); e.rr(0x85, ECX, ECX); why[nb] = 1, bail[nb++] = e.jcc(0x84); }  // this = *ptr
            e.op(0x8B, EAX, ECX, 0); e.rr(0x85, EAX, EAX); why[nb] = 2, bail[nb++] = e.jcc(0x84);
            e.op(0x8B, EAX, EAX, 0); e.b(0x3B); e.b(0x05); e.d(proxy); why[nb] = 3, bail[nb++] = e.jcc(0x84);
            if (op >= 0xEC) { e.b(0xF6); e.m(0, EAX, 0x14); e.b(8); why[nb] = 4, bail[nb++] = e.jcc(0x85); }  // value-type receiver
        } else if (inst)
            e.op(0x8B, ECX, ESI, thisOff);  // a value-type method: this is a pointer (con.call too)
        else
            e.rr(0x33, ECX, ECX);
    }
    e.op(0x8B, EDX, EBP, 8);
    e.op(0x8B, EAX, EDX, 0x140);
    if (lazy) e.opEsp(0x03, EAX, 4 + B_LVL);                      // + the frames pending below this body
    e.b(0x40);                                                    // eax = depth + 1 (+ pending)
    e.op(0x3B, EAX, EBP, -0x30); why[nb] = 8, bail[nb++] = e.jcc(0x8D);        // the slot must hold a MonoInvocation (JitLazyMat needs it; slots fill in order)
    e.b(0x69); e.b(0xC0); e.d(0x130);                             // imul eax, eax, 0x130
    e.b(0x83); e.b(0xBC); e.b(0x05); e.d((DWORD)g_idRecBase); e.b(0); why[nb] = 9, bail[nb++] = e.jcc(0x84);  // cmp dword [ebp+eax-0x4C74], 0
    e.op(0x8B, EDX, EDX, 0x13C); e.rr(0x85, EDX, EDX); why[nb] = 10, bail[nb++] = e.jcc(0x84);              // arena chunk with room
    e.op(0x8B, EAX, EDX, 0);
    if (guard) { e.b(0x03); e.b(0x05); e.d((DWORD)(uintptr_t)&gs->w38); } else { e.b(0x05); e.d(w38); }
    e.op(0x3B, EAX, EDX, 4); why[nb] = 11, bail[nb++] = e.jcc(0x87);
    // commit: arena bump, EA's return-slot word, the block, the callee's registers
    e.op(0x89, EAX, EDX, 0);                                      // [chunk] = top + size
    if (op == 0xED) e.op(0x89, ECX, ESI, thisOff);                // con.callvirt: the dereferenced receiver in its slot, as EA's handler leaves it
    if (guard) { e.b(0x2B); e.b(0x05); e.d((DWORD)(uintptr_t)&gs->w38); } else { e.b(0x2D); e.d(w38); }  // eax = callee arena base
    if (!nvt) {
        VtLoad(e, EDX);
        e.op(0x89, EDX, ESI, 0);                                  // [return slot] = vt cursor, as EA's call writes
    }
    if (guard) { e.rr(0x8B, EAX, EDX); e.b(0x03); e.b(0x15); e.d((DWORD)(uintptr_t)&gs->wVt); } else e.op(0x8D, EDX, EAX, w3E + w34);
    e.b(0x50 + EDX);                                              // B_VT = the callee's vt area start
    e.incAbs(&ts3native_counters.jitLazyCalls);
    if (lazy) { e.b(0xFF); e.b(0xB4); e.b(0x24); e.d(8 + B_LVL); e.b(0xFF); e.b(0x04); e.b(0x24); }  // B_LVL = own level + 1 (8: B_VT is pushed already; docs/537 §20 A2)
    else { e.b(0x6A); e.b(1); }                                                                      // B_LVL = 1
    e.b(0x68); e.d((DWORD)(uintptr_t)ip);                         // B_CIP
    e.b(0x50 + EDI); e.b(0x50 + EBX);                             // B_EDI, B_EBX
    if (guard) { e.b(0xFF); e.b(0x35); e.d((DWORD)(uintptr_t)&gs->rm); } else { e.b(0x68); e.d((DWORD)(uintptr_t)c); }  // B_RM
    e.b(0x50 + ESI);                                              // B_RSLOT
    e.op(0x8D, EDX, ESI, rsp); e.b(0x50 + EDX);                   // B_RSP
    e.b(0x68); e.d((DWORD)(uintptr_t)(ip + ripW));                // B_RIP
    e.b(0x50 + ECX);                                              // B_THIS
    if (nvt && !n) { e.b(0x6A); e.b(0); }                         // B_ARGS: EA's newobj passes 0 with no params (0xE56277)
    else { e.op(0x8D, EDX, ESI, -n * 8); e.b(0x50 + EDX); }       // B_ARGS
    e.rr(0x8B, EAX, EBX);                                         // mov ebx, eax
    if (guard) {
        e.rr(0x8B, EAX, ESI); e.b(0x03); e.b(0x35); e.d((DWORD)(uintptr_t)&gs->w3E);   // esi = eax + eval offset
        e.rr(0x8B, EAX, EDI); e.b(0x03); e.b(0x3D); e.d((DWORD)(uintptr_t)&gs->wLoc);  // edi = eax + locals offset
        e.b(0x8B); e.b(0x0D); e.d((DWORD)(uintptr_t)&gs->w3C); e.rr(0x85, ECX, ECX); u8* noInit = e.jcc(0x84);  // init locals, if the target has them
        e.b(0x50 + EDI); e.rr(0x33, EAX, EAX); e.b(0xF3); e.b(0xAA); e.b(0x58 + EDI);
        Fix(noInit, e.p);
    } else {
        e.op(0x8D, ESI, EAX, w3E);
        e.op(0x8D, EDI, EAX, w3E + w34 + w36);
        if (fl & 0x800) {  // init locals: EA clears rm+0x3C bytes at the locals base
            e.b(0x50 + EDI); e.movRI(ECX, *(const unsigned short*)(c + 0x3C)); e.rr(0x33, EAX, EAX); e.b(0xF3); e.b(0xAA); e.b(0x58 + EDI);
        }
    }
    const bool window = g_jitTrap && !lazy;  // the outermost call of a chain opens the reader-trap window (docs/537 §3)
    if (window) { e.b(0xE8); e.d((DWORD)(uintptr_t)JitTrapOpenStub - ((DWORD)(uintptr_t)e.p + 4)); }
    e.b(0xFF); e.b(0x15); e.d(guard ? (DWORD)(uintptr_t)&gs->entry : (DWORD)(uintptr_t)&cell->entry);  // call [entry]
    if (window) { e.b(0xE8); e.d((DWORD)(uintptr_t)JitTrapCloseStub - ((DWORD)(uintptr_t)e.p + 4)); }
    e.opEsp(0x8B, EBX, B_EBX); e.opEsp(0x8B, EDI, B_EDI); e.opEsp(0x8B, ESI, B_RSP);
    if (!nvt && c[0x44] != 1) {  // EA's frame return copies (a newobj takes the post at 0xE54480 instead) the return slot's 8 bytes to the caller's new top
        e.opEsp(0x8B, EAX, B_RSLOT);
        e.op(0x8B, ECX, EAX, 0); e.op(0x89, ECX, ESI, 0); e.op(0x8B, ECX, EAX, 4); e.op(0x89, ECX, ESI, 4); e.addEsi(8);
    }
    e.b(0x83); e.b(0xC4); e.b(B_SIZE);                            // add esp, B_SIZE
    if (nvt) {  // EA's newobj post 0xE561BE: [args start] = [rec+0x20] (the cursor, unchanged), high dword [rec+0x24] of the caller's
        // record (not written by this newobj: whatever that slot holds), esi += 8. Caller's record = slot depth (+ own level in a lazy body)
        VtLoad(e, ECX); e.op(0x89, ECX, ESI, 0);
        e.op(0x8B, EDX, EBP, 8); e.op(0x8B, EAX, EDX, 0x140);
        if (lazy) e.opEsp(0x03, EAX, 4 + B_LVL);
        e.b(0x69); e.b(0xC0); e.d(0x130);                         // imul eax, eax, 0x130
        e.b(0x8B); e.b(0x84); e.b(0x05); e.d((DWORD)(g_idRecBase + 0x24));  // mov eax, [ebp + eax - 0x4C74 + 0x24]
        e.op(0x89, EAX, ESI, 4); e.addEsi(8);
    }
    u8* skip = e.jmp();
    u8* bound = NULL;
    if (nolazy) JitBoundEmit(e, gs, nolazy, (DWORD)(uintptr_t)g_jitForceJit, bail, why, nb, &bound);
    if (JcnBail* st = g_jcn ? JcnBailSite(callerRm, ip, op, lazy, gs) : NULL) {  // count mode: one counter per bail reason, then the common exit
        u8* toExit[16];
        for (int i = 0; i < nb; i++) {
            Fix(bail[i], e.p);
            e.incAbs(&st->r[why[i]]);
            if (gs && why[i] == 6) {  // the target it bailed on: push eax; push site; call JcnGuardBail; add esp, 8
                e.b(0x50 + EAX); e.b(0x68); e.d((DWORD)(uintptr_t)gs);
                e.b(0xE8); e.d((DWORD)(uintptr_t)JcnGuardBail - ((DWORD)(uintptr_t)e.p + 4)); e.b(0x83); e.b(0xC4); e.b(8);
            }
            toExit[i] = e.jmp();
        }
        for (int i = 0; i < nb; i++) Fix(toExit[i], e.p);
    } else
        for (int i = 0; i < nb; i++) Fix(bail[i], e.p);
    EmitExit(e, ip, op, false);
    Fix(skip, e.p);
    if (bound) Fix(bound, e.p);
    ts3native_counters.jitLazySites++;
    if (guard) ts3native_counters.jitGuardSites++;
    return true;
}
// lazy body ret / ret.void: values left on the eval stack go to EA's ret (it logs); else the 8-byte copy to the return
// slot, the arena pop and a native ret to the call site
static void EmitLazyRet(Em& e, const unsigned short* ip, DWORD op, const u8* rm, bool value) {
    const unsigned short w3E = *(const unsigned short*)(rm + 0x3E);
    e.op(0x8D, EAX, EBX, w3E + (value ? 8 : 0)); e.rr(0x39, ESI, EAX);
    u8* slow = e.jcc(0x87);
    if (value) {
        e.opEsp(0x8B, EAX, 4 + B_RSLOT);
        e.op(0x8B, ECX, ESI, -8); e.op(0x89, ECX, EAX, 0); e.op(0x8B, ECX, ESI, -4); e.op(0x89, ECX, EAX, 4);
    }
    e.op(0x8B, EAX, EBP, 8); e.op(0x8B, EAX, EAX, 0x13C); e.op(0x89, EBX, EAX, 0);  // [chunk] = callee arena base
    e.b(0xC3);
    Fix(slow, e.p);
    EmitExit(e, ip, op, true);
}
// LazyRetVt (docs/537 §35): lazy body ret.vt. Values left below the one returned go to EA's ret.vt (it logs), as EmitLazyRet; else
// EA's copy memcpy(retval->data.p, [esi-8], size) through the same CRT thunk (retval = the return slot the lazy call site wrote,
// data.p = the caller's vt cursor), the arena pop and a native ret. The call site copies the slot's 8 bytes to the caller's top
// (non-void), as EA's frame return 0xE5448F does; the caller's vtresult advances the cursor.
static void EmitLazyRetVt(Em& e, const unsigned short* ip, DWORD op, const u8* rm) {
    const unsigned short w3E = *(const unsigned short*)(rm + 0x3E);
    const DWORD size = *(const DWORD*)(ip + 1);
    e.op(0x8D, EAX, EBX, w3E + 8); e.rr(0x39, ESI, EAX);
    u8* slow = e.jcc(0x87);
    e.opEsp(0x8B, EAX, 4 + B_RSLOT); e.op(0x8B, EAX, EAX, 0);  // eax = retval->data.p
    e.op(0x8B, ECX, ESI, -8);                                   // ecx = the value's address
    VtCopy(e, EAX, ECX, size);                                  // esp is back at the body's entry value after it
    e.op(0x8B, EAX, EBP, 8); e.op(0x8B, EAX, EAX, 0x13C); e.op(0x89, EBX, EAX, 0);  // [chunk] = callee arena base
    e.b(0xC3);
    Fix(slow, e.p);
    EmitExit(e, ip, op, true);
    if (InterlockedIncrement(&g_jitLazyRetVtN) <= 32) {
        char nm[256];
        Log("jit: lazy ret.vt %s (%lu bytes)", JitMethodName(rm, nm, sizeof(nm)), (unsigned long)size);
    }
}

// ---- inlining of tiny leaf instance methods at compiled call / callvirt sites (docs/207 §8, docs/537 §9) ----
// Callee: transformed, compiled (so its IL passed the hash gate), instance, no EA native body, no clauses, body = stinarg*
// then at most 12 of ldthis / ldarg (32-bit) / ldfld (32-bit, on this) / ldc / 32-bit ALU, compares, inc/dec/neg/not,
// narrow conv, pop, then one ret (value) or ret.void, no branch, call, store, static. callvirt only for a non-virtual
// declared method of a reference type. Tier 2 adds ldfld on any base and ldind (a null base takes the normal call path),
// and a value-type this (call, con.call: the slot holds a byref). Inline code: every test runs before any write, so any
// of them leaves the normal call path from the same state: this null or the remoting class (EA throws or goes through the
// proxy), ForceJIT, a null base; the callee frame must fit in the current arena chunk (else EA's path takes another chunk,
// whose stale bytes the 8-byte return copy would carry): the result slot gets the low dword computed here and the high
// dword EA's return copies from the callee's eval slot 0 (top + eval offset + 4), so the caller's eval stack is bit-equal
// to EA's call.
static int g_jitInline;  // [MonoJit] Inline=1|2
static bool JitInlineNo() { ts3native_counters.jitInlineNo++; return false; }
static unsigned short JitOrigWord(const unsigned short* p) {
    if (*p != JIT_OP) return *p;
    const JitEnt* en = JitFind((DWORD)(uintptr_t)p);
    return en ? (unsigned short)en->orig : 0xFFFF;
}
static const u8* JitInlineCallee(const unsigned short* ip, DWORD op, const u8* callerRm) {
    const DWORD* items = *(const DWORD* const*)(callerRm + 0x14);
    const u8* c = (const u8*)(uintptr_t)items[op == 0xEA ? ip[1] : op == 0xEB ? ip[2] : ip[3]];
    if (!c) return NULL;
    const DWORD fl = *(const DWORD*)(c + 0x44);
    const u8* mm = *(const u8* const*)(c + 8);
    if (!(fl & 0x200) || !(fl & 0x100) || *(const DWORD*)(c + 0x24) || c[0x41] || !mm) return NULL;  // instance, transformed, no native body, no clauses
    if (op == 0xEC && ((fl & 0x400) || (*(const unsigned short*)mm & 0x40))) return NULL;          // callvirt: non-virtual, reference type
    if ((fl & 0x400) && g_jitInline < 2) return NULL;                                              // a value-type this: tier 2
    if (!JitFind((DWORD)(uintptr_t)*(const unsigned short* const*)c)) return NULL;                 // compiled: the IL hash gate holds for the bytes inlined
    return c;
}
static bool JitTryInline(Em& e, const unsigned short* ip, DWORD op, const u8* callerRm) {
    const u8* c = JitInlineCallee(ip, op, callerRm);
    if (!c) return false;
    const unsigned short* code = *(const unsigned short* const*)c;
    const int words = *(const unsigned short*)(c + 0x3A), n = c[0x40];
    const DWORD* argOff = *(const DWORD* const*)(c + 0x1C);
    const bool value = c[0x44] != 1, vtm = (*(const DWORD*)(c + 0x44) & 0x400) != 0, tier2 = g_jitInline >= 2;
    // decode into base ops (superops expanded), original words where the callee is compiled
    unsigned short ops[24];
    const unsigned short* at[24];
    int no = 0;
    for (int i = 0; i < words;) {
        unsigned short w = JitOrigWord(code + i);
        if (w == 0xE8 || w > 0x1C0 || w == 0x1A9 || w == 0x1AA) return JitInlineNo();
        unsigned short tmp[2] = {w, 0};
        int len = w <= 0x1A8 ? g_jitOpLen[w] : JitLen(tmp);
        if (len <= 0) return JitInlineNo();
        if (w >= 0x1AB) {
            const u8* d = g_jitSuper + 0x48 * (w - 0x1AA);
            int m = *(const unsigned short*)(d + 4), p = i;
            for (int k = 0; k < m && no < 24; k++) {
                unsigned short b = ((const unsigned short*)(d + 6))[k];
                ops[no] = b, at[no++] = code + p;
                p += g_jitOpLen[b];
            }
        } else if (no < 24)
            ops[no] = w, at[no++] = code + i;
        else
            return JitInlineNo();
        i += len;
    }
    // emit into a scratch buffer first (no partial code on refusal)
    static u8 buf[512];
    Em b = {buf};
    u8* slow[20];
    int ns = 0;
    const int thisOff = -(n + 1) * 8;  // receiver slot relative to esi
    b.op(0x8B, EAX, ESI, thisOff);                                     // mov eax, this
    b.rr(0x85, EAX, EAX); slow[ns++] = b.jcc(0x84);                   // null: EA's path throws
    b.b(0x80); b.b(0x3D); b.d((DWORD)(uintptr_t)g_jitForceJit); b.b(0x75); slow[ns++] = b.jcc(0x85);  // MonoPatcher ForceJIT active
    if (!vtm) {  // EA's remoting check reads this->vtable->klass
        b.op(0x8B, ECX, EAX, 0); b.rr(0x85, ECX, ECX); slow[ns++] = b.jcc(0x84);
        b.op(0x8B, ECX, ECX, 0); b.b(0x3B); b.b(0x0D); b.d((DWORD)(uintptr_t)g_jitProxyClassP); slow[ns++] = b.jcc(0x84);
    }
    const unsigned short w38 = *(const unsigned short*)(c + 0x38), w3E = *(const unsigned short*)(c + 0x3E);
    if (value) {  // the frame must fit in this chunk; the high dword is read after the body
        b.op(0x8B, ECX, EBP, 8); b.op(0x8B, ECX, ECX, 0x13C);          // ecx = state->chunk
        b.rr(0x85, ECX, ECX); slow[ns++] = b.jcc(0x84);
        b.op(0x8B, EDX, ECX, 0); b.b(0x81); b.b(0xC2); b.d(w38);         // edx = top + frame size
        b.op(0x3B, EDX, ECX, 4); slow[ns++] = b.jcc(0x87);             // > end: another chunk
    }
    if (g_jcOn) { b.b(0x68); b.d((DWORD)(uintptr_t)c); b.b(0xFF); b.b(0x15); b.d((DWORD)(uintptr_t)&g_jcInlineStubP); }  // capture: push rm; call [stub], every register kept
    int sp = 0;              // compile-time stack depth; entries: ECX, EDX
    bool isThis[3] = {};     // entry holds `this`
    const int regs[2] = {ECX, EDX};
    int k = 0, ret = -1;
    for (; k < no && ops[k] >= 0 && g_opInfo[ops[k]].kind == K_STINARG; k++) {}
    if (no - k > 12) return JitInlineNo();
    for (; k < no; k++) {
        const JitOpInfo t = g_opInfo[ops[k]];
        const int w = t.width, u16 = at[k][1];
        int r = sp < 2 ? regs[sp] : -1, r0 = sp >= 2 ? regs[sp - 2] : -1, r1 = sp >= 1 ? regs[sp - 1] : -1;
        switch (t.kind) {
        case K_LDTHIS: if (r < 0) return JitInlineNo(); b.rr(0x8B, EAX, r); isThis[sp++] = true; break;  // mov r, eax
        case K_LDARG: {
            int idx = -1;
            for (int a = 0; a < n; a++) if ((int)argOff[a] == u16) idx = a;
            if (r < 0 || idx < 0 || w == 6) return JitInlineNo();
            b.load(w, r, ESI, -(n - idx) * 8); isThis[sp++] = false; break;
        }
        case K_LDFLD:
            if (sp < 1 || w >= 6 || (!isThis[sp - 1] && !tier2)) return JitInlineNo();  // 6, 7: the 8-byte and x87 forms
            if (isThis[sp - 1]) b.load(w, r1, EAX, u16);
            else { b.rr(0x85, r1, r1); slow[ns++] = b.jcc(0x84); b.load(w, r1, r1, u16); }  // a null: EA's path, nothing written yet
            isThis[sp - 1] = false; break;
        case K_LDIND:  // EA does not check; a null leaves the fault to EA's path
            if (sp < 1 || w >= 6 || !tier2) return JitInlineNo();
            if (isThis[sp - 1]) b.load(w, r1, EAX, 0);
            else { b.rr(0x85, r1, r1); slow[ns++] = b.jcc(0x84); b.load(w, r1, r1, 0); }
            isThis[sp - 1] = false; break;
        case K_LDLEN:  // array + 8; a null: EA's path throws
            if (sp < 1 || isThis[sp - 1] || !tier2) return JitInlineNo();
            b.rr(0x85, r1, r1); slow[ns++] = b.jcc(0x84); b.load(5, r1, r1, 8); break;
        case K_LDC: if (r < 0) return JitInlineNo(); b.movRI(r, (DWORD)t.x); isThis[sp++] = false; break;
        case K_LDCS: if (r < 0) return JitInlineNo(); b.movRI(r, (DWORD)(int)(short)u16); isThis[sp++] = false; break;
        case K_LDCI4: if (r < 0) return JitInlineNo(); b.movRI(r, *(const DWORD*)(at[k] + 1)); isThis[sp++] = false; break;
        case K_BIN: if (sp < 2) return JitInlineNo(); b.rr(t.x, r0, r1); sp--; isThis[sp - 1] = false; break;
        case K_MUL: if (sp < 2) return JitInlineNo(); b.b(0x0F); b.b(0xAF); b.b(0xC0 | (r0 << 3) | r1); sp--; isThis[sp - 1] = false; break;
        case K_CMP:
            if (sp < 2) return JitInlineNo();
            b.rr(0x39, r0, r1); b.b(0x0F); b.b(t.x); b.b(0xC0 | r0); b.b(0x0F); b.b(0xB6); b.b(0xC0 | (r0 << 3) | r0);
            sp--; isThis[sp - 1] = false; break;
        case K_CEQ0:
            if (sp < 1) return JitInlineNo();
            b.rr(0x85, r1, r1); b.b(0x0F); b.b(0x94); b.b(0xC0 | r1); b.b(0x0F); b.b(0xB6); b.b(0xC0 | (r1 << 3) | r1);
            isThis[sp - 1] = false; break;
        case K_INC: case K_DEC: if (sp < 1) return JitInlineNo(); b.b(0x83); b.b((t.kind == K_INC ? 0xC0 : 0xE8) | r1); b.b(1); isThis[sp - 1] = false; break;
        case K_UN: if (sp < 1) return JitInlineNo(); b.b(0xF7); b.b(0xC0 | (t.x << 3) | r1); isThis[sp - 1] = false; break;
        case K_CONV:
            if (sp < 1 || t.x == 1 || t.x == 2) return JitInlineNo();
            if (t.x >= 4) { static const u8 kx[4] = {0xBE, 0xB6, 0xBF, 0xB7}; b.b(0x0F); b.b(kx[t.x - 4]); b.b(0xC0 | (r1 << 3) | r1); }
            isThis[sp - 1] = false; break;
        case K_POP: if (sp < 1) return JitInlineNo(); sp--; break;
        case K_RET: ret = k; break;
        default: return JitInlineNo();
        }
        if (ret >= 0) break;
    }
    const char* rn = ret >= 0 ? g_jitOpNames[ops[ret]] : "";
    if (ret != no - 1 || (value ? strcmp(rn, "ret") || sp != 1 : strcmp(rn, "ret.void") || sp != 0)) return JitInlineNo();
    if (value) {  // no test from here on. High dword of EA's return copy: callee eval slot 0; then the low dword
        b.op(0x8B, EAX, EBP, 8); b.op(0x8B, EAX, EAX, 0x13C); b.op(0x8B, EAX, EAX, 0); b.op(0x8B, EAX, EAX, w3E + 4);
        b.op(0x89, EAX, ESI, thisOff + 4);
        b.op(0x89, regs[0], ESI, thisOff);
    }
    const int dsp = thisOff + (value ? 8 : 0);
    if (dsp) { b.b(0x81); b.b(dsp > 0 ? 0xC6 : 0xEE); b.d((DWORD)(dsp > 0 ? dsp : -dsp)); }
    // copy into the method's code: inline body, jmp over the out-of-line call (the normal call path from the same state)
    const int len = (int)(b.p - buf);
    u8* base = e.p;
    memcpy(e.p, buf, len);  // no relative operand inside except the slow-path jccs, fixed below
    e.p += len;
    u8* skip = e.jmp();
    for (int s = 0; s < ns; s++) Fix(slow[s] - buf + base, e.p);
    EmitExit(e, ip, op, false);
    Fix(skip, e.p);
    ts3native_counters.jitInlined++;
    return true;
}

// docs/537 §39: I8Tmpl's emitters and YbInline (shared with monohost)
#define JYB_FORCEJIT ((DWORD)(uintptr_t)g_jitForceJit)
#define JYB_PROXY ((DWORD)(uintptr_t)g_jitProxyClassP)
#define JYB_OPLEN(w) g_jitOpLen[w]
#define JYB_SUPER(w) (g_jitSuper + 0x48 * ((w) - 0x1AA))
#define JYB_OPNAME(op) g_jitOpNames[op]
#define JYB_LOG(...) Log(__VA_ARGS__)
#include "monojit-ybi.h"
// a call site's inlining: JitTryInline (Inline=1|2), then YbInline's keyed callees. A yield body (docs/537 §36, feature/jit-yieldbodies)
// calls this too when YbInline=1, before its "every call is EA's" exit.
static bool JitInlineAt(Em& e, const unsigned short* ip, DWORD op, const u8* rm) {
    if ((op == 0xEA || op == 0xEC || (op == 0xEB && g_jitInline >= 2)) && g_jitInline && JitTryInline(e, ip, op, rm)) return true;
    return g_jitYbInline && JitYbiSite(e, ip, op, rm);
}
// a position whose straight run ends in throw is cold: its exit writes the frame, as a null or bound exit does, on the way to an
// exception, so such a K_EXIT does not hold a lazy body back (docs/537 §8). No clauses here, so nothing resumes in the body.
static bool JitFlowName(const char* s) {  // ends a straight run: ret*, branches, switch, leave, endfinally
    return !strncmp(s, "ret", 3) || (s[0] == 'b' && strncmp(s, "box", 3)) || !strcmp(s, "switch") || !strncmp(s, "leave", 5) || !strncmp(s, "end", 3);
}
static void JitMarkCold(int n, const unsigned short* posOp, bool* cold) {
    bool c = false;
    for (int k = n - 1; k >= 0; k--) {
        const char* s = posOp[k] < 0x1A9 ? g_jitOpNames[posOp[k]] : NULL;
        c = s && (!strcmp(s, "throw") || (c && !JitFlowName(s)));
        cold[k] = c;
    }
}
// ClauseLazy: marks the positions inside a try or handler region; false = no lazy body (a filter, an unknown kind, a range past the
// code). EA's clause table [verified: clause search 0xE5410A-0xE54127, finally walk 0xE542C1-0xE542D2]: [rm+0x18], [rm+0x41] entries
// of 0x18 bytes: kind (0 catch, 1 filter = EA's assert at 0xE5414C, 2 finally), try start and length in mint words, handler start
// (words); handler length at +0x10 [inferred: Mono's MonoExceptionClause; the host's clause lazy line shows it inside the code]. The
// lazy body never runs a protected word: EA's frame is written first (JitLazyMat), so EA's clause search and leave / endfinally see
// the frame an uncompiled call leaves, and a handler resumes in the normal body. Same code as the host's.
static bool JitClauseMark(const u8* rm, int n, const int* posW, int words, bool* prot) {
    for (int k = 0; k < n; k++) prot[k] = false;
    const DWORD* cl = *(const DWORD* const*)(rm + 0x18);
    if (rm[0x41] && !cl) return false;
    for (int i = 0; i < rm[0x41]; i++, cl += 6) {
        if (cl[0] != 0 && cl[0] != 2) return false;
        for (int r = 1; r <= 3; r += 2) {
            if (cl[r] > (DWORD)words || cl[r + 1] > (DWORD)words - cl[r]) return false;
            for (int k = 0; k < n; k++) prot[k] |= (DWORD)posW[k] >= cl[r] && (DWORD)posW[k] < cl[r] + cl[r + 1];
        }
    }
    return true;
}
// docs/537 §37: a clause yield body's map. hnd = the position is inside a handler range (stays EA's); split = a clause range starts
// or ends at the position (a native run ends there). NULL = ok, else why the body stays interpreted. Clause table as JitClauseMark
// reads it; the handler length at +0x10 is [verified]: EA's leave tests ip against [clause+0xC] .. +[clause+0x10] (0xE59367-0xE59386).
static const char* JitYbClauseMap(const u8* rm, int n, const int* posW, const bool* posReal, int words, bool* hnd, bool* split) {
    for (int k = 0; k < n; k++) hnd[k] = split[k] = false;
    const DWORD* cl = *(const DWORD* const*)(rm + 0x18);
    if (!cl) return "a yield body without its clause table";
    for (int i = 0; i < rm[0x41]; i++, cl += 6) {
        if (cl[0] != 0 && cl[0] != 2) return "a yield body clause that is not a catch or a finally";
        for (int r = 1; r <= 3; r += 2) {
            if (cl[r] > (DWORD)words || cl[r + 1] > (DWORD)words - cl[r]) return "a yield body clause range past the code";
            const DWORD lo = cl[r], hi = cl[r] + cl[r + 1];
            bool atLo = false, atHi = hi == (DWORD)words;
            for (int k = 0; k < n; k++) {
                const DWORD w = (DWORD)posW[k];
                if (r == 3 && w >= lo && w < hi) hnd[k] = true;
                if (w != lo && w != hi) continue;
                if (!posReal[k]) return "a clause boundary inside a superop";
                split[k] = true, atLo |= w == lo, atHi |= w == hi;
            }
            if (!atLo || !atHi) return "a clause boundary that is not an instruction start";
        }
    }
    return NULL;
}
// before a listed method is compiled: EA's transform for its listed direct callees that are not transformed yet (a lazy
// site bakes in the callee's frame sizes, and a callee compiled first has its lazy body when the caller is emitted). Only
// listed callees: nothing else gets a lazy body. Transform builds code only; a failure returns its exception and is left
// for EA's own transform at the first call. A virtual callee is left to its guard site, except a con.call's: that target
// is static, and an interface implementation such as UInt64.Equals(ulong) is "virtual final" in metadata.
static void JitPreTransform(u8* rm, void* ctx) {
    const unsigned short* code = *(const unsigned short* const*)rm;
    const int words = *(const unsigned short*)(rm + 0x3A);
    const DWORD* items = *(const DWORD* const*)(rm + 0x14);
    for (int i = 0; i < words;) {
        const unsigned short w = code[i];
        if (w == 0xE8) { i += JitSwitchLen(code + i); continue; }
        int len = JitLen(code + i);
        if (len <= 0) return;
        if (w >= 0xEA && w <= 0xED) {
            BYTE* c = (BYTE*)(uintptr_t)items[w == 0xEA ? code[i + 1] : w == 0xEB ? code[i + 2] : w == 0xEC ? code[i + 3] : code[i + 4]];
            const u8* mm = c ? *(const u8* const*)(c + 8) : NULL;
            if (c && mm && !(*(const DWORD*)(c + 0x44) & 0x100) && (w == 0xEB || !(*(const unsigned short*)mm & 0x40))) {
                char name[256];
                JitMethodName(c, name, sizeof(name));
                if (JitListed(name) || (g_jitYbInline && !*(const DWORD*)(c + 0x24) && JybKeyName(name))) IlpXform(c, ctx);  // §39: a keyed callee's words are read at the site
            }
        }
        if (w == 0xF4 && g_jitNewVt && g_jitLazy) {  // B2b: a value-type ctor's site bakes in its frame sizes too
            BYTE* c = (BYTE*)(uintptr_t)items[code[i + 1]];
            if (JitNewVtClass(c) && !(*(const DWORD*)(c + 0x44) & 0x100)) {
                char name[256];
                JitMethodName(c, name, sizeof(name));
                if (JitListed(name)) IlpXform(c, ctx);
            }
        }
        i += len;
    }
}

// the word a compiled position gets: JIT_OP, except leave.s. EA's leave / leave.s handler 0xE59315 re-reads [edi] to pick
// the operand size (0xE5933A cmp word ptr [edi], 0x9C): with JIT_OP there it reads leave.s's 16-bit offset plus the next
// word as a 32-bit offset and jumps to a wild ip. leave.s always exits to that handler, so its own word can stay.
static unsigned short JitWord(unsigned short orig) { return orig == 0x9C ? orig : (unsigned short)JIT_OP; }
// compile one method: returns why not (and leaves the code alone) if anything does not fit, else NULL
// docs/537 §32 deadline: a Y key that never transforms (renamed, never called) must not hold the room all session (hotres2 BP 1117:
// 2147 general compiles held, jitHotKB 1800 to the end). The reserve holds for at most JIT_HOT_DEADLINE_MS after its first held
// compile, then goes back to general compiles with one log line. Under g_jitCs; true = this general body leaves the room alone.
static const DWORD JIT_HOT_DEADLINE_MS = 300000;
static DWORD g_jitHotT0;  // GetTickCount at the reserve's first held compile (0: none yet)
static bool JitHotHold() {
    if (g_jitHotPend <= 0 || g_jitHotNow) return false;
    if (g_jitHotT0 && (LONG)(GetTickCount() - g_jitHotT0) > (LONG)JIT_HOT_DEADLINE_MS) {  // signed: T0 is the tick | 1, one ahead on an even tick
        Log("jit: HotReserve released (deadline: %d YRows keys not transformed %lu s after the first held compile) at code region %lu of %ld KB, %d methods; general compiles held back: %ld",
            g_jitHotPend, JIT_HOT_DEADLINE_MS / 1000, (unsigned long)(g_jitCodeUsed >> 10), ts3native_counters.jitRegionKB, g_jitMethN, ts3native_counters.jitHotHeld);
        g_jitHotPend = 0, g_jitHotBytes = 0, g_jitHotPos = 0, ts3native_counters.jitHotKB = 0;
        return false;
    }
    return true;
}
static const char* JitHotHeld(const char* why) {  // a general body refused for the reserve: counted, starts the deadline
    if (!g_jitHotT0) g_jitHotT0 = GetTickCount() | 1;
    ts3native_counters.jitHotHeld++;
    return why;
}
static const char* JitCompile(u8* rm) {
    if (g_jitMethN >= g_jitMethCap) {
        static bool logged;  // docs/537 §34: say once what fills it and what to change (the refusal lines name only the methods)
        if (!logged) logged = true, Log("jit: the method table is full at %d methods (MaxMethods=%d, CodeKB=%ld): every closed generic type is its own method, load-time methods count too; later methods stay interpreted. MaxMethods=8192 with CodeKB=12288 holds the measured ~5.7k (docs/537 §30)",
                                        g_jitMethN, g_jitMethCap, ts3native_counters.jitRegionKB);
        return ts3native_counters.jitTableFull++, "method table full";
    }
    const bool hotHold = JitHotHold();  // docs/537 §32: a general body leaves the Y rows' room alone (until the deadline)
    if (hotHold && g_jitMethN >= g_jitMethCap - g_jitHotPend) return JitHotHeld("method table full (HotReserve)");
    // CloudWarm: general bodies leave the warm slots and KB still unused; warm bodies stop at their own KB
    const size_t cwHold = !g_jitCwNow && g_jitCwBytes > g_jitCwUsed ? g_jitCwBytes - g_jitCwUsed : 0;
    if (!g_jitCwNow && g_jitCwSlots > g_jitCwMeth && g_jitMethN >= g_jitMethCap - (g_jitCwSlots - g_jitCwMeth)) return "method table full (CloudWarm)";
    if (g_jitCwNow && g_jitCwUsed >= g_jitCwBytes) return "CloudWarm KB used up";
    if (g_jcn) g_jcn->meth = g_jitMethN;  // count mode: the index this method gets if it compiles
    const bool yb = g_jitYbNow;  // docs/537 §36: region code only
    const bool ybc = yb && rm[0x41] && g_jitYbc;  // docs/537 §37: a clause yield body (no Wide needed: no S5 template is asked for)
    if (rm[0x41] && !g_jitWide && !ybc) return "exception clauses";
    if (yb && rm[0x41] && !ybc) return "a yield body with exception clauses";
    g_jitFrTestNow = false;
    if (g_jitFrTestN > 0 && !g_jitFrTestRm) { char nm[96]; g_jitFrTestNow = JitEndsWith(JitMethodName(rm, nm, sizeof(nm)), g_jitFrTestName); }
    unsigned short* code = *(unsigned short**)rm;
    int words = *(unsigned short*)(rm + 0x3A);
    if (words >= JIT_MAX_WORDS) return "too many mint words";
    // 1. positions: every instruction start, superops expanded into their base instructions
    int* const posW = g_js->posW;
    unsigned short* const posOp = g_js->posOp;
    bool* const posReal = g_js->posReal;
    int n = 0;
    for (int i = 0; i < words;) {
        unsigned op = code[i];
        if (n >= JIT_MAX_POS) return "too many positions";
        if (op == 0xE8) {  // switch: compiled as an exit (variable length)
            posW[n] = i, posOp[n] = 0xE8, posReal[n++] = true;
            i += JitSwitchLen(code + i);
            continue;
        }
        int len = JitLen(code + i);
        if (len <= 0) return "cannot walk the mint code";
        if (op >= 0x1AB) {
            const u8* d = g_jitSuper + 0x48 * (op - 0x1AA);
            int m = *(const unsigned short*)(d + 4), at = i;
            for (int k = 0; k < m; k++) {
                unsigned short b = ((const unsigned short*)(d + 6))[k];
                if (k && code[at] != b) return "a superop's inner word differs";
                posW[n] = at, posOp[n] = b, posReal[n++] = k == 0;
                at += g_jitOpLen[b];
            }
        } else
            posW[n] = i, posOp[n] = (unsigned short)op, posReal[n++] = true;
        i += len;
    }
    bool* const posHnd = g_js->posHnd;
    bool* const posSplit = g_js->posSplit;
    int ybcHnd = 0, ybcSplit = 0;
    if (ybc) if (const char* no = JitYbClauseMap(rm, n, posW, posReal, words, posHnd, posSplit)) return ts3native_counters.jitYbcRefused++, no;
    // 2. emit. With lazy frames, a method whose every position is native, ret / ret.void or a call this compiler makes lazily
    // (a target with no lazy body at run time means JitLazyMat, then EA's call; DirectLeaf: no call at all) first gets its
    // lazy body, then the normal one; label[] and fix[] end as the normal body's. A leaf or chain body with exit-free templates
    // can still exit (a null, a bound): that exit writes the frame.
    // ClauseLazy (docs/537 §24): only an allow-listed clause method, and never after the session kill switch
    const bool clauseOk = g_jitClauseLazy && g_jitClauseOk && !g_jitClauseDead && g_jitClMethN < JIT_CL_METH;
    if (rm[0x41] && g_jitLazy && g_jitClauseLazy && !clauseOk) ts3native_counters.clNotListed++;
    bool lazyOk = g_jitLazy && (!rm[0x41] || clauseOk) && !yb;
    bool* const posCold = g_js->posCold;
    bool* const posProt = g_js->posProt;
    if (lazyOk) JitMarkCold(n, posOp, posCold), lazyOk = JitClauseMark(rm, n, posW, words, posProt);
    for (int k = 0; k < n && lazyOk; k++) {
        const JitOpInfo t = posOp[k] < 0x1C1 ? g_opInfo[posOp[k]] : JitOpInfo{K_EXIT, 0, 0};
        const u8* lc; bool lg;
        if (posProt[k]) {  // ClauseLazy: an exit in the lazy body (CallExit rule; DirectLeaf: a call site drops it)
            if (!posCold[k] && !(g_jitCallExit && !(g_jitLeafOnly && posOp[k] >= 0xEA && posOp[k] <= 0xED))) lazyOk = false;
            continue;
        }
        if (!g_jitLeafOnly && t.kind == K_EXIT && ((posOp[k] >= 0xEA && posOp[k] <= 0xED) || posOp[k] == 0xF4) && posReal[k] && JitLazySite(code + posW[k], posOp[k], rm, &lc, &lg)) continue;
        // CallExit: a hot exit (and ret.vt) writes the frame first and then is EA's, as a cold one: the body stays lazy. DirectLeaf keeps
        // its meaning (only leaves get a lazy body): a call site still drops it there (the host has no DirectLeaf).
        if ((g_jitPureIcalls || g_jitFastCopy) && (posOp[k] == 0xEA || posOp[k] == 0xEC) && posReal[k] && JitPureIcall(code + posW[k], posOp[k], rm)) continue;  // native, not a call
        const bool ce = g_jitCallExit && !(g_jitLeafOnly && posOp[k] >= 0xEA && posOp[k] <= 0xED);
        if ((t.kind == K_EXIT && !posCold[k] && !ce) || (t.kind == K_RET && posOp[k] != 0x06 && posOp[k] != 0x07 && !(g_jitLazyRetVt && posOp[k] == g_jitRetVtOp) && !ce)) lazyOk = false;
    }
    // bound: 256 bytes per position, as the host's pool check (a lazy site in both bodies: 768); a switch's table is 2 bytes
    // per mint word it takes
    const size_t need = ((g_jitLazy ? 768 : 256) + (g_jcn ? 256 : 0)) * (size_t)n + 2 * (size_t)words + 512;  // count mode: an inc per position and exit, bail counters
    if ((size_t)(g_jitCodeEnd - (g_jitCode + g_jitCodeUsed)) < need) {
        ts3native_counters.jitFullN++, ts3native_counters.jitFullBytes += (LONG)need;  // R1: what a larger region would have to hold
        return "code region full";
    }
    if (hotHold && (size_t)(g_jitCodeEnd - (g_jitCode + g_jitCodeUsed)) < need + g_jitHotBytes) return JitHotHeld("code region full (HotReserve)");
    if (cwHold && (size_t)(g_jitCodeEnd - (g_jitCode + g_jitCodeUsed)) < need + cwHold + (hotHold ? g_jitHotBytes : 0)) return "code region full (CloudWarm)";
    u8* const start = g_jitCode + g_jitCodeUsed;
    JitProt(start, need, PAGE_READWRITE);  // from the end of the last method on: no finished code lives here (its last page flips below)
    u8** const label = g_js->label;
    u8** const entry = g_js->entry;  // JitEnter's address of a position: label[k], or behind the §37 split stub
    JitFix* const fix = g_js->fix;
    int* const wordToPos = g_js->wordToPos;
    for (int k = 0; k < words; k++) wordToPos[k] = -1;
    for (int k = 0; k < n; k++) wordToPos[posW[k]] = k;
    int nf = 0, nat = 0, ex = 0, pure = 0;  // pure: CallExit's inline Array icall sites (normal body)
    Em e = {start};
    const char* why = NULL;
    u8* lazyEntry = NULL;
    const DWORD* argOff = *(const DWORD* const*)(rm + 0x1C);
    const DWORD* items = *(const DWORD* const*)(rm + 0x14);
    for (int pass = lazyOk ? 0 : 1; pass < 2 && !why; pass++) {
    g_jitLazyPass = pass == 0;
    nf = 0, nat = 0, ex = 0, pure = 0;
    if (g_jitLazyPass) {
        lazyEntry = e.p;
        if (g_jcn) e.incAbs(&g_jcn->calls[g_jitMethN]);  // count mode: a lazy entry is a call (JitEnter never sees it)
        // Mode=2 only: a verified call tree that ran a clause lazy body is seen by its mismatch (kill switch); Mode=1 emits nothing
        if (rm[0x41] && g_jitVerifyOn) e.incAbs(&ts3native_counters.clVerRuns);
        if (g_jcOn) { e.b(0xE8); e.d((DWORD)(uintptr_t)JcLazyStub - ((DWORD)(uintptr_t)e.p + 4)); }  // capture: sample the lazy call, every register kept
    }
    for (int k = 0; k < n; k++) {
        label[k] = e.p;
        if (k && e.p - label[k - 1] > g_jitPosMaxBytes) g_jitPosMaxBytes = (int)(e.p - label[k - 1]);  // selftest reads it (L2)
        // docs/323 L1 / L2: never past fix[] or the code reserved above; the method stays on EA's interpreter
        if (nf >= JIT_MAX_POS + 64 - 1) { why = "branch fix table full"; break; }
        if ((size_t)(start + need - e.p) < kJitPosRoom) { why = "code budget passed"; break; }
        if (ybc && posSplit[k] && !posHnd[k]) EmitYbSplit(e, code + posW[k]), ybcSplit++;  // §37: native arrivals end their run here
        entry[k] = e.p;
        if (g_jcn) {  // count mode: positions run; entering the normal body at word 0 is a call
            // shortcut: a branch back to word 0 counts as a call too (rare: M.verifyOk names those methods), fine for a census
            if (!k && !g_jitLazyPass) e.incAbs(&g_jcn->calls[g_jitMethN]);
            e.incAbs(&g_jcn->posRun[g_jitMethN]);
            if (yb) { if (!k) e.incAbs(&ts3native_counters.jitYbEntries); e.incAbs(&ts3native_counters.jitYbPos); }  // §36 R-4
        }
        if (!k && !g_jitLazyPass && g_jitFrTestNow) {  // [MonoJit] FaultTest: call N of the normal body reads address 0 (JitFrVeh resumes it)
            e.incAbs(&ts3native_counters.frTestCalls);
            e.b(0x81); e.b(0x3D); e.d((DWORD)(uintptr_t)&ts3native_counters.frTestCalls); e.d((DWORD)g_jitFrTestN);  // cmp dword [abs], N
            e.b(0x75); e.b(6);             // jne past the load
            e.b(0x8B); e.b(0x05); e.d(0);  // mov eax, [0]
        }
        const unsigned short* ip = code + posW[k];
        DWORD op = posOp[k];
        JitOpInfo t = op < 0x1C1 ? g_opInfo[op] : JitOpInfo{K_EXIT, 0, 0};
        if (g_jitLazyPass && posProt[k]) { EmitExit(e, ip, op, false); ex++; continue; }  // ClauseLazy: EA runs the region on its frame
        // §37: a handler position has no entry and keeps EA's word; a native arrival (not legal IL) hands the word to EA's handler
        if (ybc && posHnd[k]) { EmitExit(e, ip, op, false); ex++, ybcHnd++; continue; }
        int w = t.width, o16 = (short)ip[1];
        unsigned u16 = ip[1];
        u8* exitRel[3] = {NULL, NULL, NULL};
        // round 10 C2: the static-field and stobj kinds resolve their item now (field, vtable, width); anything they
        // cannot carry as a constant (no domain yet, a thread static, a value type, an unknown type) compiles as an exit
        DWORD sVt = 0; int sOff = 0;
        if (t.kind == K_LDSFLD || t.kind == K_LDSFLDA || t.kind == K_STSFLD || t.kind == K_STOBJ || t.kind == K_LDSFLDVT) {
            const u8* item = (const u8*)(uintptr_t)items[u16];
            if (t.kind == K_STOBJ) w = item ? JitTypeWidth(item + 0xA0) : 0;  // MonoClass+0xA0 = byval_arg (docs/213)
            else if (item) {
                if (w == 8) w = JitTypeWidth(*(const u8* const*)item);
                if (t.kind == K_LDSFLDA && g_jitLdsflda) w = 5;  // an address of any field type (the row's 0 = always an exit)
                sOff = *(const int*)(item + 8);
                const bool fast = op == 0x067 || op == 0x068;  // ldsfld.i4 / ldsfld.o carry the vtable and skip the special-static lookup
                sVt = op == 0x066 || fast ? items[ip[2]] : (DWORD)(uintptr_t)JitStaticVt(item);
                if (!sVt || sOff < 0 || (!fast && JitSpecialStatic(item))) w = 0;
            } else w = 0;
            if (!w) t.kind = K_EXIT;
        }
        switch (t.kind) {
        case K_LDARG:  // [esi] = arena[u16] (i8: two words)
            e.load(w == 6 ? 5 : w, EAX, EBX, u16); e.op(0x89, EAX, ESI, 0);
            if (w == 6) { e.op(0x8B, ECX, EBX, u16 + 4); e.op(0x89, ECX, ESI, 4); }
            e.addEsi(8); break;
        case K_LDTHIS:  // MonoInvocation +0xC; lazy body: the call site's block
            if (g_jitLazyPass) e.opEsp(0x8B, EAX, 4 + B_THIS); else { e.op(0x8B, EAX, EBP, -8); e.op(0x8B, EAX, EAX, 0xC); }
            e.op(0x89, EAX, ESI, 0); e.addEsi(8); break;
        case K_LDARGA: e.op(0x8D, EAX, EBX, u16); e.op(0x89, EAX, ESI, 0); e.addEsi(8); break;
        case K_LDLOC:
            e.load(w == 6 ? 5 : w, EAX, EDI, u16); e.op(0x89, EAX, ESI, 0);
            if (w == 6) { e.op(0x8B, ECX, EDI, u16 + 4); e.op(0x89, ECX, ESI, 4); }
            e.addEsi(8); break;
        case K_LDLOCA: e.op(0x8D, EAX, EDI, u16); e.op(0x89, EAX, ESI, 0); e.addEsi(8); break;
        case K_STLOC: case K_STLOCNP:
            e.op(0x8B, EAX, ESI, -8);
            if (w == 6) { e.op(0x8B, ECX, ESI, -4); e.op(0x89, ECX, EDI, u16 + 4); }
            e.store(w, EAX, EDI, u16);
            if (t.kind == K_STLOC) e.addEsi(-8);
            break;
        case K_STINARG: {  // arena[argOff[i]] = stackargs[i] (offset constant per method)
            int off = (int)argOff[u16];
            if (g_jitLazyPass) e.opEsp(0x8B, ECX, 4 + B_ARGS); else { e.op(0x8B, ECX, EBP, -8); e.op(0x8B, ECX, ECX, 0x14); }
            e.op(0x8B, EAX, ECX, u16 * 8); e.store(w, EAX, EBX, off);
            if (w == 6) { e.op(0x8B, EDX, ECX, u16 * 8 + 4); e.op(0x89, EDX, EBX, off + 4); }
            break;
        }
        case K_LDFLD:
            e.op(0x8B, EAX, ESI, -8); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            if (w == 7) { e.fld4(EAX, u16); e.fstp8(ESI, -8); break; }
            if (w == 6) { e.op(0x8B, ECX, EAX, u16 + 4); e.op(0x89, ECX, ESI, -4); }
            e.load(w == 6 ? 5 : w, EAX, EAX, u16); e.op(0x89, EAX, ESI, -8); break;
        case K_STFLD:
            e.op(0x8B, EAX, ESI, -16); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.satb(w, EAX, u16);
            if (w == 7) { e.fld8(ESI, -8); e.fstp4(EAX, u16); e.addEsi(-16); break; }
            e.op(0x8B, ECX, ESI, -8); e.store(w, ECX, EAX, u16);
            if (w == 6) { e.op(0x8B, EDX, ESI, -4); e.op(0x89, EDX, EAX, u16 + 4); }
            e.addEsi(-16); break;
        case K_LDFLDA:
            e.op(0x8B, EAX, ESI, -8); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.op(0x8D, EAX, EAX, u16); e.op(0x89, EAX, ESI, -8); break;
        case K_LDSFLD:  // value at [vt+0xC] (the class's static data) + the field offset
            exitRel[0] = e.classInitExit(sVt);
            e.b(0xA1); e.d(sVt + 0xC);  // mov eax, [vt+0xC]
            if (w == 7) { e.fld4(EAX, sOff); e.fstp8(ESI, 0); }
            else {
                if (w == 6) { e.op(0x8B, ECX, EAX, sOff + 4); e.op(0x89, ECX, ESI, 4); }
                e.load(w == 6 ? 5 : w, EAX, EAX, sOff); e.op(0x89, EAX, ESI, 0);
            }
            e.addEsi(8); break;
        case K_LDSFLDA:
            exitRel[0] = e.classInitExit(sVt);
            e.b(0xA1); e.d(sVt + 0xC); e.op(0x8D, EAX, EAX, sOff); e.op(0x89, EAX, ESI, 0); e.addEsi(8); break;
        case K_STSFLD:
            exitRel[0] = e.classInitExit(sVt);
            e.b(0xA1); e.d(sVt + 0xC); e.satb(w, EAX, sOff);
            if (w == 7) { e.fld8(ESI, -8); e.fstp4(EAX, sOff); }
            else {
                e.op(0x8B, ECX, ESI, -8); e.store(w, ECX, EAX, sOff);
                if (w == 6) { e.op(0x8B, ECX, ESI, -4); e.op(0x89, ECX, EAX, sOff + 4); }
            }
            e.addEsi(-8); break;
        case K_STOBJ:  // address [esi-16], value [esi-8]; EA has no null check (the handler faults), a null exits so the fault stays EA's
            e.op(0x8B, EAX, ESI, -16); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.satb(w, EAX, 0);
            if (w == 7) { e.fld8(ESI, -8); e.fstp4(EAX, 0); }
            else {
                e.op(0x8B, ECX, ESI, -8); e.store(w, ECX, EAX, 0);
                if (w == 6) { e.op(0x8B, ECX, ESI, -4); e.op(0x89, ECX, EAX, 4); }
            }
            e.addEsi(-16); break;
        case K_STELEM: case K_STELEMREF: {  // array [esi-24], index [esi-16], value [esi-8]; null and bounds exit before any change
            int sz = w <= 2 ? 1 : w <= 4 ? 2 : w == 5 || w == 7 ? 4 : 8, sc = sz == 1 ? 0 : sz == 2 ? 1 : sz == 4 ? 2 : 3;
            e.op(0x8B, EAX, ESI, -24); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.op(0x8B, ECX, ESI, -16); e.op(0x3B, ECX, EAX, 8); exitRel[1] = e.jcc(0x83);
            if (t.kind == K_STELEMREF) {  // a null, a value of exactly the element class (array klass+8), or any value into an
                u8* ok[2];                // object[] stores; the rest (EA: mono_object_isinst, ArrayTypeMismatchException) exits
                e.op(0x8B, EDX, ESI, -8); e.rr(0x85, EDX, EDX); ok[0] = e.jcc(0x84);
                e.op(0x8B, EDX, EDX, 0); e.op(0x8B, EDX, EDX, 0);  // the value's class
                e.op(0x8B, ECX, EAX, 0); e.op(0x8B, ECX, ECX, 0);  // the array's class
                e.op(0x3B, EDX, ECX, 8); ok[1] = e.jcc(0x84);
                e.op(0x81, 7, ECX, 8); e.d((DWORD)(uintptr_t)g_jitObjectClass); exitRel[2] = e.jcc(0x85);  // cmp [klass+8], object_class
                Fix(ok[0], e.p); Fix(ok[1], e.p);
                e.op(0x8B, ECX, ESI, -16);
            }
            e.b(0x8D); e.b(0x84); e.b((sc << 6) | (ECX << 3) | EAX); e.d(0x10);  // lea eax, [eax + ecx*sz + 0x10]
            e.satb(w, EAX, 0);
            if (w == 7) { e.fld8(ESI, -8); e.fstp4(EAX, 0); }
            else {
                e.op(0x8B, EDX, ESI, -8); e.store(w, EDX, EAX, 0);
                if (w == 6) { e.op(0x8B, EDX, ESI, -4); e.op(0x89, EDX, EAX, 4); }
            }
            e.addEsi(-24); break;
        }
        case K_INITOBJ: {  // initobj (0xE589F7): memset(address, 0, size32 in words 1-2); a null exits, the fault stays EA's
            const DWORD sz = *(const DWORD*)(ip + 1);
            e.op(0x8B, ECX, ESI, -8); e.rr(0x85, ECX, ECX); exitRel[0] = e.jcc(0x84);
            if (sz) e.satb(0, ECX, 0, sz);
            if (!(sz & 3) && sz <= 16) for (DWORD a = 0; a < sz; a += 4) { e.b(0xC7); e.m(0, ECX, (int)a); e.d(0); }
            else { e.b(0x68); e.d(sz); e.b(0x6A); e.b(0); e.b(0x51); e.b(0xE8); e.d(g_jitMemset - ((DWORD)(uintptr_t)e.p + 4)); e.b(0x83); e.b(0xC4); e.b(12); }
            e.addEsi(-8); break;
        }
        case K_FARITH: e.fld8(ESI, -16); e.op(0xDC, t.x, ESI, -8); e.fstp8(ESI, -16); e.addEsi(-8); break;  // docs/221: x87, EA's precision and rounding
        case K_FNEG: e.fld8(ESI, -8); e.b(0xD9); e.b(0xE0); e.fstp8(ESI, -8); break;
        case K_FILD: e.op(t.x ? 0xDF : 0xDB, t.x ? 5 : 0, ESI, -8); e.fstp8(ESI, -8); break;  // conv.r4 and conv.r8 of an int: no narrowing, as EA
        case K_FR4R8: e.fld8(ESI, -8); e.fstp4(EBP, -0x1C); e.fld4(EBP, -0x1C); e.fstp8(ESI, -8); break;
        case K_CVT:  // i1, i2, i4 only with EA's own SSE2 flag set: else EA calls _ftol2_sse
            if (t.x < 3 && !*g_jitSse2) { ts3native_counters.jitWideNo++; EmitExit(e, ip, op, false); ex++; continue; }
            e.b(0xF2); e.op2(0x2C, EAX, ESI, -8);
            if (t.x) { e.b(0x0F); e.b(t.x == 1 ? 0xBE : t.x == 2 ? 0xBF : t.x == 3 ? 0xB6 : 0xB7); e.b(0xC0); }
            e.op(0x89, EAX, ESI, -8); break;
        case K_FISTT:  // fisttp for EA's control-word chop and _ftol2 (docs/221 §5: 600 M inputs on a real CPU)
            if (!g_jitSse3) { ts3native_counters.jitWideNo++; EmitExit(e, ip, op, false); ex++; continue; }
            e.fld8(ESI, -8);
            if (t.x) e.op(0xDD, 1, ESI, -8);
            else { e.op(0xDD, 1, EBP, -0x20); e.op(0x8B, EAX, EBP, -0x20); e.op(0x89, EAX, ESI, -8); }
            break;
        case K_LDINDFP:  // a null exits: the fault stays in EA's handler
            e.op(0x8B, EAX, ESI, -8); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            if (w == 7) e.fld4(EAX, 0); else e.fld8(EAX, 0);
            e.fstp8(ESI, -8); break;
        case K_STINDFP:
            e.op(0x8B, ECX, ESI, -16); e.rr(0x85, ECX, ECX); exitRel[0] = e.jcc(0x84);
            e.satb(w, ECX, 0);
            e.fld8(ESI, -8);
            if (w == 7) e.fstp4(ECX, 0); else e.fstp8(ECX, 0);
            e.addEsi(-16); break;
        case K_LDSTR: e.b(0xA1); e.d((DWORD)(uintptr_t)&items[u16]); e.op(0x89, EAX, ESI, 0); e.addEsi(8); break;  // 0xE56135
        case K_LDTOKEN:  // 0xE57A11: the token goes to the vt stack, the slot takes its address
            VtLoad(e, EAX); e.op(0x89, EAX, ESI, 0);
            e.b(0x8B); e.b(0x0D); e.d((DWORD)(uintptr_t)&items[u16]); e.op(0x89, ECX, EAX, 0);
            VtAdd(e, 8); e.addEsi(8); break;
        case K_CASTCLASS:  // 0xE56449: null passes; a failed test exits, EA's handler throws
            if (!EmitIsinst(e, (const u8*)(uintptr_t)items[u16], exitRel)) { ts3native_counters.jitWideNo++; EmitExit(e, ip, op, false); ex++; continue; }
            break;
        case K_ISINST:
            if (!EmitIsinst(e, (const u8*)(uintptr_t)items[u16])) { EmitExit(e, ip, op, false); ex++; continue; }
            break;
        case K_SHRUN8:  // shr.un.i8 (0xE55DE6): edx:eax >> cl through the CRT's _aullshr 0xF7EEE0, as EA's handler calls it
            e.op(0x8B, EAX, ESI, -16); e.op(0x8B, EDX, ESI, -12); e.op(0x8B, ECX, ESI, -8);
            e.b(0xE8); e.d(g_jitAullshr - ((DWORD)(uintptr_t)e.p + 4));
            e.op(0x89, EAX, ESI, -16); e.op(0x89, EDX, ESI, -12); e.addEsi(-8); break;
        case K_LDCFP:  // ldc.r4 (0xE546EC) widens through x87, ldc.r8 (0xE54708) copies the two words
            if (w == 7) { e.b(0xD9); e.b(0x05); e.d((DWORD)(uintptr_t)(ip + 1)); e.fstp8(ESI, 0); }
            else { e.b(0xC7); e.m(0, ESI, 0); e.d(*(const DWORD*)(ip + 1)); e.b(0xC7); e.m(0, ESI, 4); e.d(*(const DWORD*)(ip + 3)); }
            e.addEsi(8); break;
        case K_LDFP: if (w == 7) e.fld4(t.x ? EDI : EBX, u16); else e.fld8(t.x ? EDI : EBX, u16); e.fstp8(ESI, 0); e.addEsi(8); break;
        case K_STFP: e.fld8(ESI, -8); EmitFpStore(e, w, EDI, u16); e.addEsi(-8); break;
        case K_STINARGFP:  // a lazy body has no frame: the args are the call site's B_ARGS, as K_STINARG (the host had this already)
            if (g_jitLazyPass) e.opEsp(0x8B, ECX, 4 + B_ARGS); else { e.op(0x8B, ECX, EBP, -8); e.op(0x8B, ECX, ECX, 0x14); }
            e.fld8(ECX, u16 * 8); EmitFpStore(e, w, EBX, (int)argOff[u16]); break;
        case K_CKNULL: e.b(0x83); e.m(7, ESI, -8); e.b(0); exitRel[0] = e.jcc(0x84); break;  // cmp dword [esi-8], 0
        case K_STRLEN:  // EA strings: length at +4, chars at +8 (4-byte object header, docs/130 §2)
            e.op(0x8B, EAX, ESI, -8); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.op(0x8B, EAX, EAX, 4); e.op(0x89, EAX, ESI, -8); break;
        case K_GETCHR:  // string [esi-16], index [esi-8]; one unsigned compare refuses what EA's signed pair refuses
            e.op(0x8B, EAX, ESI, -16); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.op(0x8B, ECX, ESI, -8); e.op(0x3B, ECX, EAX, 4); exitRel[1] = e.jcc(0x83);
            e.b(0x0F); e.b(0xB7); e.b(0x84); e.b((1 << 6) | (ECX << 3) | EAX); e.d(8);  // movzx eax, word [eax + ecx*2 + 8]
            e.op(0x89, EAX, ESI, -16); e.addEsi(-8); break;
        case K_LDC: e.b(0xC7); e.m(0, ESI, 0); e.d((DWORD)t.x); e.addEsi(8); break;
        case K_LDCS: e.b(0xC7); e.m(0, ESI, 0); e.d((DWORD)o16); e.addEsi(8); break;
        case K_LDCI4: e.b(0xC7); e.m(0, ESI, 0); e.d(*(const DWORD*)(ip + 1)); e.addEsi(8); break;
        case K_DUP: e.op(0x8B, ECX, ESI, -8); e.op(0x8B, EDX, ESI, -4); e.op(0x89, ECX, ESI, 0); e.op(0x89, EDX, ESI, 4); e.addEsi(8); break;
        case K_POP: e.addEsi(-8); break;
        case K_BRS: case K_BR: {
            int tw = posW[k] + (t.kind == K_BRS ? o16 : *(const int*)(ip + 1));
            fix[nf].rel = e.jmp(), fix[nf].abs = false, fix[nf++].targetW = tw; break;
        }
        case K_BTS: case K_BT: case K_BFS: case K_BF: {
            int tw = posW[k] + (t.kind == K_BTS || t.kind == K_BFS ? o16 : *(const int*)(ip + 1));
            e.addEsi(-8); e.b(0x83); e.m(7, ESI, 0); e.b(0);  // cmp dword [esi], 0
            fix[nf].rel = e.jcc(t.kind == K_BTS || t.kind == K_BT ? 0x85 : 0x84), fix[nf].abs = false, fix[nf++].targetW = tw; break;
        }
        case K_BCS: case K_BC: {
            int tw = posW[k] + (t.kind == K_BCS ? o16 : *(const int*)(ip + 1));
            e.op(0x8B, EAX, ESI, -16); e.addEsi(-16); e.op(0x3B, EAX, ESI, 8);
            fix[nf].rel = e.jcc(t.x), fix[nf].abs = false, fix[nf++].targetW = tw; break;
        }
        case K_BC8S: case K_BC8: {  // docs/537 §39 I8Tmpl
            const int tw = posW[k] + (t.kind == K_BC8S ? o16 : *(const int*)(ip + 1));
            fix[nf].rel = EmitBr8(e, t.x), fix[nf].abs = false, fix[nf++].targetW = tw; break;
        }
        case K_LDC8: EmitLdc8(e, ip); break;
        case K_LDLEN: e.op(0x8B, EAX, ESI, -8); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84); e.op(0x8B, EAX, EAX, 8); e.op(0x89, EAX, ESI, -8); break;
        case K_LDELEM: {  // null and bounds checks exit before any change; element at data + 0x10
            int sz = w <= 2 ? 1 : w <= 4 ? 2 : w == 5 || w == 7 ? 4 : 8, sc = sz == 1 ? 0 : sz == 2 ? 1 : sz == 4 ? 2 : 3;
            e.op(0x8B, EAX, ESI, -16); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.op(0x8B, ECX, ESI, -8); e.op(0x3B, ECX, EAX, 8); exitRel[1] = e.jcc(0x83);
            // lea eax, [eax + ecx*sz + 0x10]
            e.b(0x8D); e.b(0x84); e.b((sc << 6) | (ECX << 3) | EAX); e.d(0x10);
            if (w == 7) { e.fld4(EAX, 0); e.fstp8(ESI, -16); e.addEsi(-8); break; }
            if (w == 6) { e.op(0x8B, EDX, EAX, 4); e.op(0x89, EDX, ESI, -12); }
            e.load(w == 6 ? 5 : w, EDX, EAX, 0); e.op(0x89, EDX, ESI, -16); e.addEsi(-8); break;
        }
        case K_LDIND:  // EA does not check; a null exits so the fault, if any, stays in EA's handler
            e.op(0x8B, EAX, ESI, -8); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            if (w == 6) { e.op(0x8B, ECX, EAX, 4); e.op(0x89, ECX, ESI, -4); }
            e.load(w == 6 ? 5 : w, EAX, EAX, 0); e.op(0x89, EAX, ESI, -8); break;
        case K_STIND:
            e.op(0x8B, ECX, ESI, -16); e.rr(0x85, ECX, ECX); exitRel[0] = e.jcc(0x84);
            e.satb(w, ECX, 0);
            e.op(0x8B, EDX, ESI, -8); e.store(w, EDX, ECX, 0);
            if (w == 6) { e.op(0x8B, EDX, ESI, -4); e.op(0x89, EDX, ECX, 4); }
            e.addEsi(-16); break;
        case K_BIN: e.op(0x8B, ECX, ESI, -8); e.op(t.x, ECX, ESI, -16); e.addEsi(-8); break;
        case K_BIN8:
            e.op(0x8B, EAX, ESI, -8); e.op(0x8B, ECX, ESI, -4);
            e.op(t.x & 0xFF, EAX, ESI, -16); e.op(t.x >> 8, ECX, ESI, -12); e.addEsi(-8); break;
        case K_MUL: e.op(0x8B, ECX, ESI, -16); e.op2(0xAF, ECX, ESI, -8); e.op(0x89, ECX, ESI, -16); e.addEsi(-8); break;
        case K_INC: e.b(0x83); e.m(0, ESI, -8); e.b(1); break;
        case K_DEC: e.b(0x83); e.m(5, ESI, -8); e.b(1); break;
        case K_SHIFT: e.op(0x8B, ECX, ESI, -8); e.op(0xD3, t.x, ESI, -16); e.addEsi(-8); break;
        case K_UN: e.op(0xF7, t.x, ESI, -8); break;
        case K_DIVUN:  // dividend [esi-16], divisor [esi-8]; a zero divisor exits before any change (EA's handler throws there)
            e.op(0x8B, ECX, ESI, -8); e.rr(0x85, ECX, ECX); exitRel[0] = e.jcc(0x84);
            e.op(0x8B, EAX, ESI, -16); e.rr(0x31, EDX, EDX); e.b(0xF7); e.b(0xF1);  // xor edx, edx; div ecx
            e.op(0x89, t.x ? EDX : EAX, ESI, -16); e.addEsi(-8); break;
        case K_REMR8:  // x [esi-16], y [esi-8]: fld x; fld y; call the CRT _CIfmod as EA's handler at 0xE55C65 does; the result replaces x
            e.fld8(ESI, -16); e.fld8(ESI, -8); e.b(0xE8); e.d(g_jitFmod - ((DWORD)(uintptr_t)e.p + 4)); e.fstp8(ESI, -16); e.addEsi(-8); break;
        case K_SWITCH: {  // value [esi-8]; u32 n at ip+1, then n i32 word offsets from the end of the instruction (EA's 0xE558B1);
            const int cnt = *(const int*)(ip + 1);  // out of range falls through
            // docs/323 L2: its table (4 bytes a case) must fit in what is left as well, or the switch exits to EA
            if (cnt < 0 || cnt > 1024 || nf + cnt > 4000 || (size_t)(start + need - e.p) < kJitPosRoom + 4 * (size_t)cnt) { EmitExit(e, ip, op, false); ex++; continue; }
            e.op(0x8B, EAX, ESI, -8); e.addEsi(-8);
            e.b(0x3D); e.d((DWORD)cnt);  // cmp eax, n
            u8* over = e.jcc(0x83);  // jae: next instruction
            e.b(0xFF); e.b(0x24); e.b(0x85); u8* tabRef = e.p; e.d(0);  // jmp dword [eax*4 + table]
            const u8* table = e.p; memcpy(tabRef, &table, 4);
            const int endW = posW[k] + 3 + 2 * cnt;
            for (int c = 0; c < cnt; c++) { fix[nf].rel = e.p, fix[nf].abs = true, fix[nf++].targetW = endW + ((const int*)(ip + 3))[c]; e.d(0); }
            Fix(over, e.p); break;
        }
        // round 10 C1: the value-type moves, EA's handlers ported (docs/213 §3, docs/207 §15). The vt stack is the frame's own
        // area; a slot that holds a value type holds a pointer into it; sizes round up to 8 on the cursor, not in the copy.
        case K_LDVT: {  // ldarg.vt / ldloc.vt: [esi] = cursor; copy size (words 2-3) bytes there; cursor += align8
            const DWORD sz = *(const DWORD*)(ip + 2);
            VtLoad(e, EAX); e.op(0x89, EAX, ESI, 0); e.op(0x8D, ECX, t.x ? EDI : EBX, u16);
            VtCopy(e, EAX, ECX, sz); VtAdd(e, (int)((sz + 7) & ~7u)); e.addEsi(8); break;
        }
        case K_STVT: {  // starg.vt / stloc.vt: the pointed-at bytes go to the argument / local; cursor -= align8 (EA's tail 0xE56C21)
            const DWORD sz = *(const DWORD*)(ip + 2);
            e.op(0x8B, ECX, ESI, -8); e.op(0x8D, EDX, t.x ? EDI : EBX, u16);
            VtCopy(e, EDX, ECX, sz); VtAdd(e, -(int)((sz + 7) & ~7u)); e.addEsi(-8); break;
        }
        case K_STINARGVT: {  // arena[argOff[i]] = *(stackargs[i].p), size bytes; the caller's copy stays on its vt stack
            const DWORD sz = *(const DWORD*)(ip + 2);
            if (g_jitLazyPass) e.opEsp(0x8B, ECX, 4 + B_ARGS); else { e.op(0x8B, ECX, EBP, -8); e.op(0x8B, ECX, ECX, 0x14); }
            e.op(0x8B, ECX, ECX, u16 * 8); e.op(0x8D, EDX, EBX, (int)argOff[u16]);
            VtCopy(e, EDX, ECX, sz); break;
        }
        case K_DUPVT: {  // size at words 1-2: a second copy at the cursor, [esi] points at it
            const DWORD sz = *(const DWORD*)(ip + 1);
            e.op(0x8B, ECX, ESI, -8); VtLoad(e, EAX); e.op(0x89, EAX, ESI, 0);
            VtCopy(e, EAX, ECX, sz); VtAdd(e, (int)((sz + 7) & ~7u)); e.addEsi(8); break;
        }
        case K_VTRESULT: {  // after a call that returned a value type: release the callee's vt bytes (words 2-3, aligned 8); a
            // result of w1 (word 1) bytes moves down to the new cursor (memmove through EA's import, skipped when it is there
            // already) and [esi-8] points at it; then its aligned size is kept on the cursor. EA's 0xE545B0.
            const DWORD a2 = (*(const DWORD*)(ip + 2) + 7) & ~7u, a1 = (u16 + 7) & ~7u;
            VtLoad(e, ECX); e.rr(0x8B, ECX, EAX);                                   // eax = old cursor
            if (a2) { e.b(0x81); e.b(0xE9); e.d(a2); }                               // sub ecx, a2
            VtStore(e, ECX);
            if (u16) {
                e.rr(0x3B, EAX, ECX); e.b(0x74); u8* same = e.p; e.b(0);              // cmp ecx, eax; je same
                e.b(0x68); e.d(u16); e.b(0x50 + EAX); e.b(0x50 + ECX); e.op(0x89, ECX, ESI, -8);
                e.b(0xFF); e.b(0x15); e.d((DWORD)(uintptr_t)g_jitMemmove); e.b(0x83); e.b(0xC4); e.b(12);   // call dword ptr [memmove]; add esp, 12
                *same = (u8)(e.p - (same + 1));
                VtAdd(e, (int)a1);
            }
            break;
        }
        case K_CMP:
            e.op(0x8B, EDX, ESI, -16); e.rr(0x33, EAX, EAX); e.op(0x3B, EDX, ESI, -8);
            e.b(0x0F); e.b(t.x); e.b(0xC0);  // setcc al
            e.op(0x89, EAX, ESI, -16); e.addEsi(-8); break;
        case K_LDFLDVT: {  // ldfld.vt (EA's 0xE567B3): null check; the slot becomes the cursor; memcpy(cursor, obj + off, size); cursor += align8
            const DWORD sz = *(const DWORD*)(ip + 2);
            e.op(0x8B, ECX, ESI, -8); e.rr(0x85, ECX, ECX); exitRel[0] = e.jcc(0x84);
            VtLoad(e, EAX); e.op(0x89, EAX, ESI, -8); e.op(0x8D, ECX, ECX, u16);
            VtCopy(e, EAX, ECX, sz); VtAdd(e, (int)((sz + 7) & ~7u)); break;
        }
        case K_LDSFLDVT: {  // ldsfld.vt (0xE56EAE): class-init check; [esi] = cursor; memcpy(cursor, statics + off, size); cursor += align8
            const DWORD sz = *(const DWORD*)(ip + 2);
            exitRel[0] = e.classInitExit(sVt);
            e.b(0xA1); e.d(sVt + 0xC); e.op(0x8D, ECX, EAX, sOff);
            VtLoad(e, EAX); e.op(0x89, EAX, ESI, 0); VtCopy(e, EAX, ECX, sz); VtAdd(e, (int)((sz + 7) & ~7u)); e.addEsi(8); break;
        }
        // docs/537 §20 B1 [verified handlers]: null and bounds exit before any change (EA raises in its handler); EA has no barrier,
        // ours logs heap stores for Satb. The size is words 2-3 (stfld.vt, the element ops) or the class's value size (ldobj,
        // stobj.vt: EA calls 0xE6F5A0 each time, here read once at compile time; a class with no layout yet exits for good).
        // Same emitter as monohost-jit.cpp (keep in step).
        case K_STFLDVT: {  // obj [esi-16], src [esi-8]: memcpy(obj + off, src, size); cursor -= align8
            const DWORD sz = *(const DWORD*)(ip + 2);
            e.op(0x8B, EAX, ESI, -16); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.satb(0, EAX, u16, sz);
            e.op(0x8D, EAX, EAX, u16); e.op(0x8B, ECX, ESI, -8);
            VtCopy(e, EAX, ECX, sz); VtAdd(e, -(int)((sz + 7) & ~7u)); e.addEsi(-16); break;
        }
        case K_LDELEMVT: {  // arr [esi-16], index [esi-8]: [esi-16] = cursor; memcpy(cursor, arr + 0x10 + index * size, size); cursor += align8
            const DWORD sz = *(const DWORD*)(ip + 2);
            e.op(0x8B, EAX, ESI, -16); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.op(0x8B, ECX, ESI, -8); e.op(0x3B, ECX, EAX, 8); exitRel[1] = e.jcc(0x83);
            e.b(0x69); e.b(0xC0 | (ECX << 3) | ECX); e.d(sz);         // imul ecx, ecx, size
            e.b(0x8D); e.b(0x8C); e.b((ECX << 3) | EAX); e.d(0x10);   // lea ecx, [eax + ecx + 0x10]
            VtLoad(e, EAX); e.op(0x89, EAX, ESI, -16);
            VtCopy(e, EAX, ECX, sz); VtAdd(e, (int)((sz + 7) & ~7u)); e.addEsi(-8); break;
        }
        case K_STELEMVT: {  // arr [esi-24], index [esi-16], src [esi-8]: memcpy(arr + 0x10 + index * size, src, size); cursor -= align8
            const DWORD sz = *(const DWORD*)(ip + 2);
            e.op(0x8B, EAX, ESI, -24); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.op(0x8B, ECX, ESI, -16); e.op(0x3B, ECX, EAX, 8); exitRel[1] = e.jcc(0x83);
            e.b(0x69); e.b(0xC0 | (ECX << 3) | ECX); e.d(sz);         // imul ecx, ecx, size
            e.b(0x8D); e.b(0x84); e.b((ECX << 3) | EAX); e.d(0x10);   // lea eax, [eax + ecx + 0x10]
            e.satb(0, EAX, 0, sz);
            e.op(0x8B, ECX, ESI, -8);
            VtCopy(e, EAX, ECX, sz); VtAdd(e, -(int)((sz + 7) & ~7u)); e.addEsi(-24); break;
        }
        case K_LDOBJVT: case K_STOBJVT: {
            const u8* cls = (const u8*)(uintptr_t)items[u16];
            // EA's value-type test 0xE52160: VALUETYPE (0x11) and not an enum, or a GENERICINST (0x15) of a value-type container
            const bool vt = cls && (cls[0xA6] == 0x11 ? !(cls[0x14] & 0x10)
                                    : cls[0xA6] == 0x15 && (*(const DWORD*)(*(const u8* const*)(*(const u8* const*)(cls + 0xA0) + 4) + 0x14) >> 3 & 1));
            const DWORD sz = vt && (cls[0x14] & 4) ? *(const DWORD*)(cls + 0x54) - 4 : 0;
            if (!sz || sz > 0x10000) { EmitExit(e, ip, op, false); ex++; continue; }  // ldobj of a non-value type: stackval_from_data, EA's
            if (t.kind == K_LDOBJVT) {  // addr [esi-8] (EA does not check; a null exits so the fault stays EA's): [esi-8] = cursor; memcpy; cursor += align8
                e.op(0x8B, ECX, ESI, -8); e.rr(0x85, ECX, ECX); exitRel[0] = e.jcc(0x84);
                VtLoad(e, EAX); e.op(0x89, EAX, ESI, -8);
                VtCopy(e, EAX, ECX, sz); VtAdd(e, (int)((sz + 7) & ~7u)); break;
            }
            // stobj.vt: addr [esi-16], src [esi-8]: memcpy(addr, src, size); cursor -= align8
            e.op(0x8B, EAX, ESI, -16); e.rr(0x85, EAX, EAX); exitRel[0] = e.jcc(0x84);
            e.satb(0, EAX, 0, sz);
            e.op(0x8B, ECX, ESI, -8);
            VtCopy(e, EAX, ECX, sz); VtAdd(e, -(int)((sz + 7) & ~7u)); e.addEsi(-16); break;
        }
        case K_CEQ8:  // (a == b) over two 8-byte slots: xor the halves, or them, sete (EA's 0xE5803C); the low dword gets the result
            e.op(0x8B, EAX, ESI, -16); e.op(0x33, EAX, ESI, -8); e.op(0x8B, ECX, ESI, -12); e.op(0x33, ECX, ESI, -4);
            e.rr(0x0B, ECX, EAX); e.b(0x0F); e.b(0x94); e.b(0xC0); e.b(0x0F); e.b(0xB6); e.b(0xC0);  // or eax, ecx; sete al; movzx eax, al
            e.op(0x89, EAX, ESI, -16); e.addEsi(-8); break;
        case K_FCMP: EmitFcmp(e, t.x); e.b(0x0F); e.b(0xB6); e.b(0xC0); e.addEsi(-8); e.op(0x89, EAX, ESI, -8); break;
        case K_FBRS: case K_FBR: {
            int tw = posW[k] + (t.kind == K_FBRS ? o16 : *(const int*)(ip + 1));
            EmitFcmp(e, t.x); e.addEsi(-16); e.b(0x84); e.b(0xC0);
            fix[nf].rel = e.jcc(0x85), fix[nf].abs = false, fix[nf++].targetW = tw; break;
        }
        case K_CEQ0: e.rr(0x33, EAX, EAX); e.b(0x83); e.m(7, ESI, -8); e.b(0); e.b(0x0F); e.b(0x94); e.b(0xC0); e.op(0x89, EAX, ESI, -8); break;
        case K_CONV:
            if (t.x == 1) { e.op(0x8B, EAX, ESI, -8); e.b(0x99); e.op(0x89, EDX, ESI, -4); }
            else if (t.x == 2) { e.b(0xC7); e.m(0, ESI, -4); e.d(0); }
            else if (t.x >= 4) { e.load(t.x == 4 ? 1 : t.x == 5 ? 2 : t.x == 6 ? 3 : 4, EAX, ESI, -8); e.op(0x89, EAX, ESI, -8); }
            break;  // conv.i4.i8: the low word already is the result
        default:
            if (yb) {  // §36: every call, ret and yield opcode is EA's; §39 YbInline: the keyed leaf calls (and Inline's getters) inline
                if (g_jitYbInline && !ybc && posReal[k] && JitInlineAt(e, ip, op, rm)) { nat++; continue; }
                EmitExit(e, ip, op, t.kind == K_RET); ex++; continue;
            }
            if (op == 0xEA && (g_jitGroups & 256) && !g_jitLazyPass) {
                if (const DWORD fn = JitIcallFn(ip, rm)) { exitRel[0] = EmitIcall(e, fn); break; }
            }
            if ((op == 0xEA || op == 0xEC) && (g_jitPureIcalls || g_jitFastCopy) && posReal[k])
                if (const int pk = JitPureIcall(ip, op, rm)) { EmitPureIcall(e, pk, exitRel); pure++; break; }
            if (g_jitLazyPass && (op == 0x06 || op == 0x07)) { EmitLazyRet(e, ip, op, rm, op == 0x06); nat++; continue; }
            if (g_jitLazyPass && g_jitLazyRetVt && op == g_jitRetVtOp) { EmitLazyRetVt(e, ip, op, rm); nat++; continue; }
            if (posReal[k] && JitInlineAt(e, ip, op, rm)) { nat++; continue; }
            if (((op >= 0xEA && op <= 0xED) || (op == 0xF4 && g_jitNewVt)) && g_jitLazy && !(g_jitLeafOnly && g_jitLazyPass) && posReal[k] && EmitLazyCall(e, ip, op, rm)) { nat++; continue; }
            EmitExit(e, ip, op, t.kind == K_RET);
            ex++;
            continue;
        }
        nat++;
        if (t.kind >= K_FARITH) ts3native_counters.jitWide++;
        if (exitRel[0] || exitRel[1] || exitRel[2]) {  // out-of-line slow path: back to EA's handler with nothing changed
            u8* skip = e.jmp();
            if (exitRel[0]) Fix(exitRel[0], e.p);
            if (exitRel[1]) Fix(exitRel[1], e.p);
            if (exitRel[2]) Fix(exitRel[2], e.p);
            if (g_jcn) g_jcn->slow = true;
            EmitExit(e, ip, op, false);
            if (g_jcn) g_jcn->slow = false;
            Fix(skip, e.p);
        }
    }
    label[n] = e.p;  // falling off the end cannot happen (mint ends in ret/throw/br); trap it
    e.b(0xCC);
    for (int f = 0; f < nf; f++) {
        int tw = fix[f].targetW, tp = tw >= 0 && tw < words ? wordToPos[tw] : -1;
        if (tp < 0) { why = "a branch target is not an instruction"; break; }
        if (fix[f].abs) memcpy(fix[f].rel, &label[tp], 4); else Fix(fix[f].rel, label[tp]);
    }
    }
    g_jitLazyPass = false;
    const int bytes = (int)(e.p - start);
    JitProt(start, need, PAGE_EXECUTE_READ);
    FlushInstructionCache(GetCurrentProcess(), start, bytes);
    if (why) return why;
    // 3. publish: table entries for every position, then patch the opcode words (positions of EA instruction starts and
    // superop inner positions alike; inner words are never read by the superop handlers)
    if (g_jitPosN + n > g_jitPosCap) return "position table full";
    if (hotHold && g_jitPosN + n > g_jitPosCap - g_jitHotPos) return JitHotHeld("position table full (HotReserve)");
    JitMeth& M = g_jitMeth[g_jitMethN];
    M.rm = rm, M.code = code, M.words = words, M.pos0 = g_jitPosN, M.nativeOps = nat, M.exitOps = ex, M.native0 = start, M.bytes = bytes;
    JitMethodName(rm, M.name, sizeof(M.name));
    bool branch0 = false;
    for (int f = 0; f < nf; f++) branch0 |= fix[f].targetW == 0;
    M.yld = M.yb = yb;
    for (int k = 0; k < n; k++) M.yld |= posOp[k] >= 0x1A6 && posOp[k] <= 0x1A8;
    M.verifyOk = !rm[0x41] && !branch0 && !M.yld;
    for (int k = 0; k < n; k++) {
        if (ybc && posHnd[k]) continue;  // §37: never patched, never entered: EA interprets the handler bodies
        JitEnt* en = JitAdd((DWORD)(uintptr_t)(code + posW[k]));
        if (!en) return "ip table full";
        en->native = entry[k], en->orig = code[posW[k]], en->m = &M;
        g_jitPos[g_jitPosN] = (unsigned short)posW[k];
        g_jitOrigW[g_jitPosN++] = code[posW[k]];
    }
    M.posN = g_jitPosN;
    g_jitMethN++;
    g_jitCodeUsed = (g_jitCodeUsed + bytes + 1 + 15) & ~(size_t)15;
    if (g_jitPatched) JitPatchMeth(M, true);
    ts3native_counters.jitMethods = g_jitMethN;
    ts3native_counters.jitCodeKB = (LONG)(g_jitCodeUsed >> 10);
    if (g_jitFrTestNow) g_jitFrTestRm = rm, Log("jit: FaultTest armed on %s: call %ld of its normal body faults (test only)", M.name, g_jitFrTestN);
    if (lazyEntry) {
        if (JitLazyCell* lc = JitLazyCellFor(rm)) lc->entry = lazyEntry, ts3native_counters.jitLazyBodies++;
        if (rm[0x41] && g_jitClauseLogN++ < 64) {  // ClauseLazy: the proof line (the host's text), with the clause table as read
            int np = 0;
            for (int k = 0; k < n; k++) np += posProt[k];
            const DWORD* cl = *(const DWORD* const*)(rm + 0x18);
            char tab[256] = "";
            for (int i = 0, o = 0; i < rm[0x41] && i < 4 && o >= 0 && o < (int)sizeof(tab); i++, cl += 6)
                o += _snprintf_s(tab + o, sizeof(tab) - o, _TRUNCATE, ", kind %lu try %lu+%lu handler %lu+%lu", cl[0], cl[1], cl[2], cl[3], cl[4]);
            Log("jit: clause lazy body %s: %d of %d positions in clauses, %d words%s", M.name, np, n, words, tab);
        }
        if (rm[0x41]) JitClausePublished(g_jitMethN - 1);  // docs/537 §24: kill-switch table + fault watch
        for (int i = 0; i < g_jitGuardN; i++)  // guard sites that met this method before it had a lazy body
            if (g_jitGuard[i].rm == rm && !g_jitGuard[i].entry) JitGuardFill(&g_jitGuard[i], rm);
    }
    // docs/537 §32: a YRows body's line is outside the 256-line cap (it compiles after ~4k others; the M2 queues require it)
    if (yb) ts3native_counters.jitYbMeth++;
    if (ybc) {
        ts3native_counters.jitYbcMeth++, ts3native_counters.jitYbcHnd += ybcHnd, ts3native_counters.jitYbcSplits += ybcSplit;
        Log("jit: clause yield body %s (docs/537 §37): %d clauses, %d of %d positions in handlers stay EA's, %d split sites", M.name, rm[0x41], ybcHnd, n, ybcSplit);
    }
    if (g_jitLogN++ < 256 || ((g_jitYRows || yb) && JitHotKey(M.name))) Log("jit: compiled %s: %d positions, %d native, %d exits, %d bytes%s%s%s%s", M.name, n, nat, ex, bytes, lazyEntry ? ", lazy body" : "", M.verifyOk || M.yld ? "" : ", not verified (branch to word 0)", pure ? ", pure icalls" : "", yb ? ", yield body (not verified)" : "");
    return NULL;
}

// patch (true) or restore (false) one method's opcode words; the native code stays
static void JitPatchMeth(const JitMeth& m, bool on) {
    for (int k = m.pos0; k < m.posN; k++) m.code[g_jitPos[k]] = on && !m.dead && (!m.yb || g_jitYbRun) ? JitWord(g_jitOrigW[k]) : g_jitOrigW[k];
}
static void JitSetPatched(bool on) {
    for (int m = 0; m < g_jitMethN; m++) JitPatchMeth(g_jitMeth[m], on);
    g_jitPatched = on;
}
// the first mismatch of a method: EA's words back, for the session (a yielded or suspended frame resumes at the original opcode)
static void JitKill(JitMeth& m, DWORD ip) {
    Ts3nCounters& C = ts3native_counters;
    m.dead = true;
    JitPatchMeth(m, false);
    JitLazyOff(m.rm);
    if (!C.jitFirstBad) C.jitFirstBad = (LONG)(&m - g_jitMeth) + 1;
    Log("jit verify: %s off for the session (its ret at word %ld, %ld mismatches so far)", m.name, (long)(((const unsigned short*)(uintptr_t)ip) - m.code), C.jitMismatch);
}

// ---- ClauseLazy guards (docs/537 §24). Nothing here is on a hot path: the kill switch clears the lazy cells (call sites then take
// EA's call, as for any callee without a lazy body), the fault watch is a last vectored handler that only runs on an exception. ----
// why: 1 = a verify mismatch in a call tree that ran a clause lazy body, 2 = a fault in a clause method's compiled code. Every clause
// method goes back to EA's interpreter for the session (words restored, lazy cells and guard sites cleared); no new clause lazy body.
static void JitClauseKill(int why, const char* what) {
    Ts3nCounters& C = ts3native_counters;
    if (g_jitClauseDead) return;
    g_jitClauseDead = true;
    C.clOn = 0, C.clKillWhy = why;
    for (int i = 0; i < g_jitClMethN; i++) {
        JitMeth& m = g_jitMeth[g_jitClMeth[i]];
        m.dead = true;
        JitPatchMeth(m, false);
        JitLazyOff(m.rm);
    }
    Log("FAIL mono jit clause lazy: %s: ClauseLazy off for the session, %d method(s) back to the interpreter", what, g_jitClMethN);
}
static bool JitClauseHit(DWORD eip) {
    for (int i = 0; i < g_jitClMethN; i++) {
        const JitMeth& m = g_jitMeth[g_jitClMeth[i]];
        if (eip >= (DWORD)(uintptr_t)m.native0 && eip < (DWORD)(uintptr_t)m.native0 + (DWORD)m.bytes) return true;
    }
    return false;
}
// first-chance system errors only (0xC0000000-0xCFFFFFFF: access violation, divide, illegal instruction, stack overflow...); breakpoints,
// single steps (the reader trap), C++ and managed throws pass untouched. The fault itself is not resumed: the method is off for the
// session and the exception goes on to the game's handlers (a fault there is a compiler bug; no resume point is exact).
static LONG CALLBACK JitClauseVeh(EXCEPTION_POINTERS* x) {
    const DWORD code = x->ExceptionRecord->ExceptionCode;
    if ((code & 0xF0000000) != 0xC0000000 || !JitClauseHit(x->ContextRecord->Eip)) return EXCEPTION_CONTINUE_SEARCH;
    InterlockedIncrement(&ts3native_counters.clFaults);
    char what[96];
    SFmt(what, "fault 0x%08lX at eip %08lX", code, x->ContextRecord->Eip);
    JitClauseKill(2, what);
    return EXCEPTION_CONTINUE_SEARCH;
}
static void JitClausePublished(int meth) {
    if (g_jitClMethN >= JIT_CL_METH) return;  // JitCompile refuses a 5th before it gets here
    g_jitClMeth[g_jitClMethN++] = meth;
    ts3native_counters.clBodies++;
    if (!g_jitClVeh) g_jitClVeh = AddVectoredExceptionHandler(0, JitClauseVeh);
}

// ---- [MonoJit] FaultRecover (docs/223 §8 "Recovery", docs/537 §29), on by default with the JIT (0 = off). A first vectored handler for system faults
// (access violation, in-page error, illegal / privileged instruction, integer divide / overflow, stack overflow) whose eip is inside a
// compiled method, or (sim thread) whose stack holds a return address into one in its top 64 words (a helper the body called).
// That method goes back to EA's interpreter for the session (words restored, lazy cells and guard sites cleared, its name refused
// by later compiles). The fault is resumed only where that is exact: Mode=1, no Capture, sim thread, eip in the normal body, not a
// string instruction, and every instruction from the position's start to eip is one JitFrClean knows to write no memory (a counter
// inc aside) and none of esi / esp / ebp / ebx: the interpreter state is then the position's start state, so EmitExit's contract
// (edi = [ebp-4] = ip, eax = edx = the word's original opcode, jmp to the live entry) hands the instruction to EA's handler, which runs
// it again (and throws, or faults in EA's code, as without the JIT). Anything else: one log line, the fault goes on to the game's
// handlers. A fault with neither eip nor such a return address in the region is never touched.
static bool JitFrBanned(const char* name) {
    for (int i = 0; i < g_jitFrBadN; i++) if (!strcmp(g_jitFrBad[i], name)) return true;
    return false;
}
static JitMeth* JitFrMethAt(DWORD a) {
    if (a < (DWORD)(uintptr_t)g_jitCode || a >= (DWORD)(uintptr_t)g_jitCodeEnd) return NULL;
    for (int i = 0; i < g_jitMethN; i++) {
        JitMeth& m = g_jitMeth[i];
        if (a >= (DWORD)(uintptr_t)m.native0 && a < (DWORD)(uintptr_t)m.native0 + (DWORD)m.bytes) return &m;
    }
    return NULL;
}
// the normal-body position whose code holds eip (the last label at or below it); NULL = before the first: the lazy body
static const JitEnt* JitFrPos(const JitMeth& m, DWORD eip) {
    const JitEnt* best = NULL;
    for (int k = m.pos0; k < m.posN; k++) {
        const JitEnt* en = JitFind((DWORD)(uintptr_t)(m.code + g_jitPos[k]));
        if (en && en->native && (DWORD)(uintptr_t)en->native <= eip && (!best || en->native >= best->native)) best = en;
    }
    return best;
}
static bool JitFrCounter(DWORD a) {  // an inc [abs] there is bookkeeping, not interpreter state
    const DWORD c = (DWORD)(uintptr_t)&ts3native_counters, j = (DWORD)(uintptr_t)g_jcn;
    return (a >= c && a < c + sizeof(ts3native_counters)) || (g_jcn && a >= j && a < j + sizeof(*g_jcn));
}
// ModRM (+ SIB + displacement) at q: its length; abs = the address of a [disp32] operand
static int JitFrModrm(const u8* q, int& mod, int& reg, int& rm, DWORD& abs) {
    mod = q[0] >> 6, reg = (q[0] >> 3) & 7, rm = q[0] & 7, abs = 0;
    if (mod == 3) return 1;
    if (mod == 0 && rm == 5) { memcpy(&abs, q + 1, 4); return 5; }
    const int sib = rm == 4 ? 1 : 0;
    if (sib && mod == 0 && (q[1] & 7) == 5) return 6;
    return 1 + sib + (mod == 1 ? 1 : mod == 2 ? 4 : 0);
}
static bool JitFrR(int r) { return r != EBX && r != ESP_ && r != EBP && r != ESI; }
static bool JitFrR8(int r) { return (r & 3) != EBX; }  // al..dl, ah..dh; bl / bh are ebx
// [p, end): every instruction known and harmless to rerun from p (see above). Unknown bytes = false. Jumps may go anywhere: a body's
// jumps inside a position only go forward and its backward jumps only to position starts (Em, Fix), so the path from p to eip ran
// only bytes in [p, eip).
static bool JitFrClean(const u8* p, const u8* end) {
    while (p < end) {
        const u8* q = p;
        bool o16 = false;
        while (*q == 0x66) o16 = true, q++;
        const int iz = o16 ? 2 : 4;
        const u8 op = *q++;
        int mod = 0, reg = 0, rm = 0;
        DWORD abs = 0;
        bool ok = true;
        if (op < 0x40 && (op & 7) < 6) {  // add / or / adc / sbb / and / sub / xor / cmp
            const bool cmp = (op >> 3) == 7, b8 = !(op & 1);
            if ((op & 7) < 4) {
                q += JitFrModrm(q, mod, reg, rm, abs);
                const int dst = (op & 7) < 2 ? rm : reg;
                ok = cmp || (((op & 7) >= 2 || mod == 3) && (b8 ? JitFrR8(dst) : JitFrR(dst)));
            } else q += (op & 7) == 4 ? 1 : iz;
        } else if (op >= 0x40 && op < 0x50) ok = JitFrR(op & 7);  // inc / dec r32
        else if (op == 0x69 || op == 0x6B) q += JitFrModrm(q, mod, reg, rm, abs) + (op == 0x69 ? iz : 1), ok = JitFrR(reg);
        else if (op >= 0x70 && op < 0x80) q += 1;
        else if (op == 0x80 || op == 0x81 || op == 0x83) {
            q += JitFrModrm(q, mod, reg, rm, abs) + (op == 0x81 ? iz : 1);
            ok = reg == 7 || (mod == 3 && (op == 0x80 ? JitFrR8(rm) : JitFrR(rm)));
        } else if (op == 0x84 || op == 0x85) q += JitFrModrm(q, mod, reg, rm, abs);
        else if (op == 0x88 || op == 0x89) q += JitFrModrm(q, mod, reg, rm, abs), ok = mod == 3 && (op == 0x88 ? JitFrR8(rm) : JitFrR(rm));
        else if (op == 0x8A || op == 0x8B) q += JitFrModrm(q, mod, reg, rm, abs), ok = op == 0x8A ? JitFrR8(reg) : JitFrR(reg);
        else if (op == 0x8D) q += JitFrModrm(q, mod, reg, rm, abs), ok = mod != 3 && JitFrR(reg);
        else if (op == 0x90 || op == 0x98 || op == 0x99) {}
        else if (op == 0xA1) q += 4;
        else if (op == 0xA8 || op == 0xA9) q += op == 0xA8 ? 1 : iz;
        else if (op >= 0xB0 && op < 0xB8) q += 1, ok = JitFrR8(op & 7);
        else if (op >= 0xB8 && op < 0xC0) q += iz, ok = JitFrR(op & 7);
        else if (op == 0xC0 || op == 0xC1 || (op >= 0xD0 && op <= 0xD3)) {
            q += JitFrModrm(q, mod, reg, rm, abs) + (op <= 0xC1 ? 1 : 0);
            ok = mod == 3 && (op & 1 ? JitFrR(rm) : JitFrR8(rm));
        } else if (op == 0xE9 || op == 0xEB) q += op == 0xE9 ? 4 : 1;
        else if (op == 0xF6 || op == 0xF7) {
            q += JitFrModrm(q, mod, reg, rm, abs);
            if (reg < 2) q += op == 0xF6 ? 1 : iz;                                   // test
            else if (reg < 4) ok = mod == 3 && (op == 0xF6 ? JitFrR8(rm) : JitFrR(rm));  // not / neg
        }  // mul / imul / div / idiv: eax, edx only
        else if (op == 0xFF) {
            q += JitFrModrm(q, mod, reg, rm, abs);
            ok = reg < 2 && (mod == 3 ? JitFrR(rm) : reg == 0 && mod == 0 && rm == 5 && JitFrCounter(abs));
        } else if (op == 0x0F) {
            const u8 o2 = *q++;
            if (o2 >= 0x80 && o2 < 0x90) q += 4;
            else if (o2 >= 0x90 && o2 < 0xA0) q += JitFrModrm(q, mod, reg, rm, abs), ok = mod == 3 && JitFrR8(rm);
            else if ((o2 >= 0x40 && o2 < 0x50) || o2 == 0xAF || o2 == 0xB6 || o2 == 0xB7 || o2 == 0xBE || o2 == 0xBF) q += JitFrModrm(q, mod, reg, rm, abs), ok = JitFrR(reg);
            else if (o2 == 0xA3) q += JitFrModrm(q, mod, reg, rm, abs);  // bt
            else ok = false;
        } else ok = false;  // push / pop / call / ret / string ops / x87 / SSE / prefixes / anything else
        if (!ok) return false;
        p = q;
    }
    return p == end;
}
static bool JitFrStringOp(const u8* p) {  // a rep / string instruction may have moved esi / edi before it faulted
    while (*p == 0x66) p++;
    return *p == 0xF2 || *p == 0xF3 || (*p >= 0xA4 && *p <= 0xA7) || (*p >= 0xAA && *p <= 0xAF);
}
static bool JitFrRetAddr(const JitMeth& m, const u8* w) {  // w follows a call: E8 rel32, FF 15 [abs] or FF /2 reg
    return w >= m.native0 + 6 && (w[-5] == 0xE8 || (w[-6] == 0xFF && w[-5] == 0x15) || (w[-2] == 0xFF && (w[-1] & 0xF8) == 0xD0));
}
static void JitFrBan(JitMeth& m) {
    if (!m.dead) m.dead = true, JitPatchMeth(m, false), JitLazyOff(m.rm);
    if (!JitFrBanned(m.name) && g_jitFrBadN < 32) SCpy(g_jitFrBad[g_jitFrBadN++], m.name);
}
// The images whose faults can be a compiled body's helper: TS3W.exe (EA's helpers), MSVCR80, this module (JitFrInstall). A
// first-chance fault in any other module, such as ApexRadiance.asi, which probes pointers and catches its own AVs (thousands per
// session), belongs to that module: a return address into the region further up the stack does not make the body the cause, so
// such a fault is never touched and the method stays on (docs/537 §29a). Counted; the tick names the first one's module.
static DWORD g_jitFrImg[3][2];
static volatile LONG g_jitFrForeignN;
static volatile LONG g_jitFrForeignEip;
static bool JitFrOwnImage(DWORD eip) {
    for (int i = 0; i < 3; i++) if (eip >= g_jitFrImg[i][0] && eip < g_jitFrImg[i][1]) return true;
    return false;
}
static void JitFrImgRange(HMODULE m, DWORD* r) {
    if (!m) return;
    const u8* b = (const u8*)m;
    r[0] = (DWORD)(uintptr_t)b, r[1] = r[0] + ((const IMAGE_NT_HEADERS*)(b + ((const IMAGE_DOS_HEADER*)b)->e_lfanew))->OptionalHeader.SizeOfImage;
}
// the tick's line (not the handler: module lookups take the loader lock): every 5 min while the count grows
static void JitFrForeignTick() {
    static DWORD last;
    static LONG logged;
    const DWORD now = GetTickCount();
    const LONG n = g_jitFrForeignN;
    if (!n || n == logged || (last && now - last < 300000)) return;
    last = now, logged = n;
    const DWORD eip = (DWORD)g_jitFrForeignEip;
    HMODULE m = NULL;
    wchar_t w[MAX_PATH] = L"?";
    char nm[MAX_PATH] = "?";
    if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)(uintptr_t)eip, &m) && m &&
        GetModuleFileNameW(m, w, MAX_PATH)) {
        const wchar_t* b = w;
        for (const wchar_t* q = w; *q; q++) if (*q == L'\\' || *q == L'/') b = q + 1;
        int i = 0;
        for (; b[i] && i < MAX_PATH - 1; i++) nm[i] = (char)b[i];
        nm[i] = 0;
    }
    Log("jit: foreign faults left alone: %ld first-chance faults in other modules with a compiled body further up the stack, first at %s+0x%lX (docs/537 §29a)",
        n, nm, m ? eip - (DWORD)(uintptr_t)m : eip);
}
// shortcut: no g_jitCs here (a compile on another thread could race the ban); compiles run on the sim thread, the faulting one
static LONG CALLBACK JitFrVeh(EXCEPTION_POINTERS* x) {
    const DWORD code = x->ExceptionRecord->ExceptionCode;
    switch (code) {
    case EXCEPTION_ACCESS_VIOLATION: case EXCEPTION_IN_PAGE_ERROR: case EXCEPTION_ILLEGAL_INSTRUCTION: case EXCEPTION_PRIV_INSTRUCTION:
    case EXCEPTION_INT_DIVIDE_BY_ZERO: case EXCEPTION_INT_OVERFLOW: case EXCEPTION_STACK_OVERFLOW: break;
    default: return EXCEPTION_CONTINUE_SEARCH;
    }
    Ts3nCounters& C = ts3native_counters;
    CONTEXT* c = x->ContextRecord;
    const DWORD eip = c->Eip;
    const bool sim = GetCurrentThreadId() == g_jitSimTid;
    const bool inRegion = eip >= (DWORD)(uintptr_t)g_jitCode && eip < (DWORD)(uintptr_t)g_jitCodeEnd;
    JitMeth* m = JitFrMethAt(eip);
    if (!inRegion) {
        if (!sim) return EXCEPTION_CONTINUE_SEARCH;
        __try {
            const DWORD* sp = (const DWORD*)(uintptr_t)c->Esp;
            for (int i = 0; i < 64 && !m; i++) {
                JitMeth* r = JitFrMethAt(sp[i]);
                if (r && JitFrRetAddr(*r, (const u8*)(uintptr_t)sp[i])) m = r;
            }
        } __except (EXCEPTION_EXECUTE_HANDLER) {}
        if (!m) return EXCEPTION_CONTINUE_SEARCH;  // not ours: untouched
        if (!JitFrOwnImage(eip)) {  // another module's own first-chance fault: untouched, the method stays on
            if (InterlockedIncrement(&g_jitFrForeignN) == 1) InterlockedExchange(&g_jitFrForeignEip, (LONG)eip);
            return EXCEPTION_CONTINUE_SEARCH;
        }
    }
    const JitEnt* at = NULL;
    const char* why = !m ? "no compiled method there (a shared stub)"
                    : !inRegion ? "in a helper the body called (a return address on the stack)"
                    : code == EXCEPTION_STACK_OVERFLOW ? "stack overflow"
                    : !sim ? "not the sim thread"
                    : g_jitMode != 1 || g_jcOn ? "Mode=2 or Capture=1"
                    : !(at = JitFrPos(*m, eip)) ? "in the lazy body (no frame to hand to EA)"
                    : JitFrStringOp((const u8*)(uintptr_t)eip) ? "a string instruction"
                    : !JitFrClean(at->native, (const u8*)(uintptr_t)eip) ? "the position had already written state"
                    : NULL;
    if (m) JitFrBan(*m);
    if (!why) {
        __try { *(DWORD*)(uintptr_t)(c->Ebp - 4) = at->ip; } __except (EXCEPTION_EXECUTE_HANDLER) { why = "the frame is not writable"; }
    }
    const bool log = InterlockedIncrement(&g_jitFrLogN) <= 64;
    if (!why) {
        if (JitClauseHit(eip)) JitClauseKill(2, "fault recovered (FaultRecover)");  // docs/537 §24 kill switch, as JitClauseVeh would
        c->Edi = at->ip, c->Eax = c->Edx = at->orig, c->Eip = g_jitTableP[at->orig];
        InterlockedIncrement(&C.frRecovered);
        if (log) Log("jit: fault recovered: 0x%08lX at eip %08lX in %s word %ld: EA's interpreter runs that instruction, the method is off for the session",
                     code, eip, m->name, (long)((const unsigned short*)(uintptr_t)at->ip - m->code));
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    InterlockedIncrement(&C.frPassed);
    if (log) Log("jit: fault passed on: 0x%08lX at eip %08lX in %s: %s; %sthe game's handlers get the fault", code, eip, m ? m->name : "the code region", why,
                 m ? "the method is off for the session, " : "");
    return EXCEPTION_CONTINUE_SEARCH;
}
static void JitFrInstall(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"MonoJit", L"FaultRecover", 1, ini)) return;
    {
        HMODULE self = NULL;
        GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)(void*)JitFrOwnImage, &self);
        JitFrImgRange(GetModuleHandleW(NULL), g_jitFrImg[0]), JitFrImgRange(GetModuleHandleW(L"msvcr80.dll"), g_jitFrImg[1]), JitFrImgRange(self, g_jitFrImg[2]);
    }
    if (!(g_jitFrVeh = AddVectoredExceptionHandler(1, JitFrVeh))) { Log("SKIP mono jit FaultRecover: AddVectoredExceptionHandler (err %lu)", GetLastError()); return; }
    g_jitFrOn = true, ts3native_counters.frOn = 1;
    wchar_t w[96] = L"";
    GetPrivateProfileStringW(L"MonoJit", L"FaultTest", L"", w, 96, ini);
    int i = 0;
    for (; w[i] && i < 95; i++) g_jitFrTestName[i] = (char)w[i];
    g_jitFrTestName[i] = 0;
    const int n = GetPrivateProfileIntW(L"MonoJit", L"FaultTestN", 1000, ini);
    g_jitFrTestN = i ? (n > 0 ? n : 1) : 0;
    if (g_jitFrTestN) Log("jit: FaultTest=%s FaultTestN=%ld: that method's normal body faults once (test only)", g_jitFrTestName, g_jitFrTestN);
}

// ---- JitEnter: the jump-table entry of JIT_OP (eax = edx = JIT_OP, edi = ip); jitCalls counts entries: calls and returns into a method ----
static void JitVerifyEnterStub();
static void JcEnterStub();
static __declspec(naked) void JitEnter() {
    __asm {
        mov eax, edi
        shr eax, 1
        and eax, 0x7FFFF           // JIT_TAB_N - 1
        shl eax, 4
        add eax, g_jitTab
    probe:
        cmp [eax], edi
        je found
        add eax, 16
        cmp dword ptr [eax], 0
        jne probe
        int 3                      // a patched word without an entry: cannot happen
    found:
        mov ecx, dword ptr fs:[24h]
        cmp ecx, g_jitSimTid
        jne other
        inc ts3native_counters.jitCalls
        cmp g_jcOn, 0
        jne cap
        cmp g_jitVerifyOn, 0
        jne slow
        mov ebx, [ebp - 8]
        mov ebx, [ebx + 0x10]      // arena base (arguments)
        mov edi, [ebp - 0x14]      // locals base
        jmp dword ptr [eax + 4]
    other:                         // not the sim thread: the original opcode's live handler (the worker's redirect stub in a span)
        lock inc ts3native_counters.jitOtherTid
        mov edx, [eax + 8]         // JitEnt.orig
        mov eax, edx
        mov [ebp - 4], edi
        mov ecx, g_jitTableP
        jmp dword ptr [ecx + edx * 4]
    slow:
        jmp JitVerifyEnterStub
    cap:
        jmp JcEnterStub
    }
}

// ---- verify mode (docs/207 §8.3): every verifiable call runs twice, compiled first, then EA's interpreter on the restored
// state; return value and every snapshotted byte must match. Snapshot = the frame's arena (arguments, locals, eval stack),
// the free arena space after it (callee frames), the stack arguments, and the whole object graph reachable from the
// receiver and the arguments (GC blocks, plus 32 bytes behind a byref into a caller frame), up to JIT_SNAP_OBJS objects /
// 1 MB. A call whose graph is larger runs compiled only and is counted as "too large" (never restored half-way).
struct JitRegs { DWORD edi, esi, ebp, esp_, ebx, edx, ecx, eax; };  // pushad layout
struct JitRegion { u8* at; DWORD n, off; };
static const int JIT_SNAP_OBJS = 4096;
struct JitSnap {
    JitRegion r[JIT_SNAP_OBJS];
    int n;
    bool full;
    u8* buf;
    DWORD used, cap;
    DWORD hs[2 * JIT_SNAP_OBJS], hg[2 * JIT_SNAP_OBJS], gen;  // open-addressing set of region starts (slot live if hg == gen)
    void Clear() { n = 0, used = 0, full = false, gen++; }
    bool Contains(DWORD k) const {
        for (DWORD i = (k >> 3) & (2 * JIT_SNAP_OBJS - 1); hg[i] == gen; i = (i + 1) & (2 * JIT_SNAP_OBJS - 1))
            if (hs[i] == k) return true;
        return false;
    }
    bool Insert(const u8* p) {  // false if already present
        DWORD k = (DWORD)(uintptr_t)p, i = (k >> 3) & (2 * JIT_SNAP_OBJS - 1);
        while (hg[i] == gen) { if (hs[i] == k) return false; i = (i + 1) & (2 * JIT_SNAP_OBJS - 1); }
        hs[i] = k, hg[i] = gen;
        return true;
    }
    bool Add(u8* p, DWORD sz) {  // true if added
        if (n >= JIT_SNAP_OBJS || used + sz > cap) { full = true; return false; }
        if (!Insert(p)) return false;
        r[n].at = p, r[n].n = sz, r[n++].off = used, used += sz;
        return true;
    }
    void Take(JitSnap& into) const {  // copy the current bytes of this snapshot's regions into `into`'s buffer
        into.n = n, into.used = used;
        memcpy(into.r, r, sizeof(JitRegion) * n);
        for (int i = 0; i < n; i++) memcpy(into.buf + r[i].off, r[i].at, r[i].n);
    }
    void Restore() const { for (int i = 0; i < n; i++) memcpy(r[i].at, buf + r[i].off, r[i].n); }
};
struct JitV { bool active; int phase; u8* rm; JitMeth* meth; DWORD sp0, ebp, fr[6]; JitSnap *s0, *s1, *s2; u8 r1[64], r2[64]; int rn, calleeRegion; bool retried; struct JitNewSet* nw; LONG clRuns0; DWORD gc0; };
static const DWORD JIT_VD = 32;  // verified depths (snapshot buffers per depth)
static JitV* g_jitV;           // [JIT_VD], sim thread only
static int g_jvLogged;
static bool g_jvQuiet;  // first attempt of a verified call: mismatches are logged only if the retry repeats them
static char g_jvWhat[320];
static const struct JitSnap* g_jvS0;  // a mismatch's log: the entry snapshot
typedef u8* (__cdecl* GcBaseFn)(const void*);
static GcBaseFn GcBase = (GcBaseFn)(uintptr_t)TS3A(0x00E4DC30);
static DWORD GcSize(const u8* base) {  // Boehm block size: HDR(base)->hb_sz in words (same lookup as GC_base TS3A(0x00E4DC30))
    DWORD p = (DWORD)(uintptr_t)base;
    const DWORD* top = *(const DWORD* const*)(uintptr_t)(TS3A(0x01233318) + (p >> 22) * 4);
    DWORD hdr = top ? top[(p >> 12) & 0x3FF] : 0;
    if (hdr <= 0xFFF) return 0;
    DWORD words = *(const DWORD*)(uintptr_t)hdr;
    return words * 4 > 0x40000 ? 0x40000 : words * 4;
}
// a region that holds the frame's arena is the GC block of the arena chunk (a byref argument into it): region 0 compares the
// frame, and past it lies callee memory that a direct internal call leaves alone and EA's frame push writes
static DWORD JitLiveBytes(const u8* at, DWORD n, const u8* arena) { return at <= arena && arena < at + n ? (DWORD)(arena - at) : n; }
static const u8* g_jvInv;  // the MonoInvocation being snapshotted (byref targets must lie in one of its frames' arenas)
// finish the last collection before a snapshot, as EA's per-frame step does (0xE49F60: pending [0x11F2F94], [0x11947E4] != -1 = the
// finish 0xE49A50 is still owed, GC_reclaim_all 0xE50380), so no dead cell of a swept-later block can enter it. Such a cell still holds
// its vtable, JitFreeCell cannot see it, and a stale word reaches it. The pass's first allocation then sweeps it: JitKeepNew takes
// what lands there for an old object, and the restore writes the vtable over a free-list link (docs/537 §15). [MonoThread] worker
// allocates too: under its GC lock. Mode=2 only: the call costs one sweep's stall at the first verified call after a collection.
static DWORD* g_jvPending = (DWORD*)(uintptr_t)TS3A(0x011F2F94);
// GC_gc_no (0xE49DA0 bumps it at each collection; PR #334, #295 8e2f594): a verified call that saw a collection between its
// snapshot and a restore is abandoned, never restored. The collection may have reclaimed cells the snapshot holds (EA's lazy
// reclaim frees them on a later allocation), and the restore would write old words into a free-list link or a new object.
static const volatile DWORD* g_jvGcNo = (const volatile DWORD*)(uintptr_t)TS3A(0x011F2F90);
static void JitSweep() {
    DWORD* const pending = g_jvPending;
    LONG* const owed = (LONG*)(uintptr_t)TS3A(0x011947E4);
    if (!*pending || *(const DWORD*)(uintptr_t)TS3A(0x011F30A8)) return;
    if (g_mtLockInit) EnterCriticalSection(&g_mtLock);
    if (*pending && !((int(__cdecl*)())(uintptr_t)TS3A(0x00E4C060))()) {  // not while a new mark runs
        if (*owed != -1) *owed = -1, ((void(__cdecl*)())(uintptr_t)TS3A(0x00E49A50))();
        ((int(__cdecl*)(void*, int))(uintptr_t)TS3A(0x00E50380))(NULL, 0);
        *pending = 0;
    }
    if (g_mtLockInit) LeaveCriticalSection(&g_mtLock);
}
// a free GC cell: word 0 is the free-list link (or 0 in a cleared cell), never a vtable, which lives outside the GC heap. A stale
// word in the graph can reach one, and the link walks the free list. Left in, the snapshot would call what a pass allocates
// there an old object: JitKeepNew keeps no copy, and the two passes' cells differ (docs/537 §11).
static bool JitFreeCell(const u8* b) {
    const DWORD w0 = *(const DWORD*)b;
    return !w0 || GcBase((void*)(uintptr_t)w0);
}
// add the object (or byref target) a word points at; returns the region index or -1
static int JitSnapRef(JitSnap& s, DWORD w) {
    if (w < 0x10000) return -1;
    u8* b = GcBase((void*)(uintptr_t)w);
    if (b) {
        if (b == (u8*)(uintptr_t)w && JitFreeCell(b)) return -1;
        DWORD sz = GcSize(b);
        return sz && s.Add(b, sz) ? s.n - 1 : -1;
    }
    // byref into a caller frame: only inside the arena of a frame of this activation (MonoInvocation parents); arbitrary
    // writable memory (CRT heap, GC free lists) must never be restored
    for (const u8* f = g_jvInv; f; f = *(const u8* const*)f) {
        const u8* frm = *(const u8* const*)(f + 4);
        const u8* base = *(const u8* const*)(f + 0x10);
        DWORD sz = frm ? *(const unsigned short*)(frm + 0x38) : 0;
        if (base && w >= (DWORD)(uintptr_t)base && w < (DWORD)(uintptr_t)base + sz) {
            DWORD n = (DWORD)(uintptr_t)base + sz - w;
            return s.Add((u8*)(uintptr_t)w, n < 32 ? n : 32) ? s.n - 1 : -1;
        }
    }
    return -1;
}
// breadth-first over regions [from, n): every aligned word that is the start of a GC object joins the snapshot
static void JitSnapGraph(JitSnap& s, int from) {
    for (int i = from; i < s.n && !s.full; i++) {
        const u8* p = s.r[i].at;
        DWORD n = s.r[i].n;
        for (DWORD o = (4 - ((DWORD)(uintptr_t)p & 3)) & 3; o + 4 <= n; o += 4) {
            DWORD v = *(const DWORD*)(p + o);
            if (v >= 0x10000 && !(v & 3) && GcBase((void*)(uintptr_t)v) == (u8*)(uintptr_t)v) JitSnapRef(s, v);
        }
    }
}
// objects the compiled pass allocated, copied before the restore (the GC may reuse their memory during pass 2)
struct JitNew { DWORD p, n, off; int depth; };
static const int JIT_NEW_N = 2048;
struct JitNewSet { JitNew o[JIT_NEW_N]; int n, over; DWORD used; u8* buf; int hs[2 * JIT_NEW_N]; DWORD hg[2 * JIT_NEW_N], gen; };  // per depth
static JitNewSet* g_jn;  // the set JitAllocEqual reads (the depth being compared)
static int JitNewFind(const JitNewSet& s, DWORD w) {  // index or -1 (slot live if hg == gen)
    for (DWORD i = (w >> 3) & (2 * JIT_NEW_N - 1); s.hg[i] == s.gen; i = (i + 1) & (2 * JIT_NEW_N - 1))
        if (s.o[s.hs[i]].p == w) return s.hs[i];
    return -1;
}
// keep a copy of a word's object if it is not part of the entry snapshot: allocated during the compiled pass, or an old object the
// entry graph did not reach, which nothing here can tell apart. `over` counts words lost to a full set: a mismatch names it.
static void JitKeepNew(JitNewSet& s, const JitSnap& s0, DWORD w, int depth = 0) {
    if (w < 0x10000 || (w & 3) || GcBase((void*)(uintptr_t)w) != (u8*)(uintptr_t)w || JitNewFind(s, w) >= 0) return;
    if (s0.Contains(w)) return;  // an object of the entry snapshot, not a new one
    DWORD n = GcSize((u8*)(uintptr_t)w);
    if (!n) return;
    if (s.n >= JIT_NEW_N || s.used + n > (1u << 20)) { s.over++; return; }
    const DWORD off = s.used;
    memcpy(s.buf + off, (void*)(uintptr_t)w, n);
    DWORD i = (w >> 3) & (2 * JIT_NEW_N - 1);
    while (s.hg[i] == s.gen) i = (i + 1) & (2 * JIT_NEW_N - 1);
    s.hs[i] = s.n, s.hg[i] = s.gen;
    s.o[s.n++] = {w, n, off, depth};
    s.used += n;
}
// every compared word that changed first, then what those objects point at, breadth first and three levels down: one word naming a
// large old graph must not use up the set before the next word's new object (docs/537 §16). The callee area is not compared.
static void JitKeepPass(JitNewSet& s, const JitSnap& s0, const JitSnap& s1, const u8* ret, int rn, int calleeRegion) {
    s.n = 0, s.over = 0, s.used = 0, s.gen++;
    for (int i = s0.n - 1; i >= 0; i--) {  // the frame (region 0) last: a local that names old objects is the usual flood
        if (i == calleeRegion) continue;
        for (DWORD o = 0; o + 4 <= s0.r[i].n; o += 4) {
            const DWORD a = *(const DWORD*)(s1.buf + s0.r[i].off + o);
            if (a != *(const DWORD*)(s0.buf + s0.r[i].off + o)) JitKeepNew(s, s0, a);
        }
    }
    for (int o = 0; o + 4 <= rn; o += 4) JitKeepNew(s, s0, *(const DWORD*)(ret + o));
    for (int k = 0; k < s.n; k++) {
        if (s.o[k].depth >= 3) continue;
        const JitNew e = s.o[k];
        for (DWORD o = 0; o + 4 <= e.n; o += 4) JitKeepNew(s, s0, *(const DWORD*)(s.buf + e.off + o), e.depth + 1);
    }
}
// two words differ: equal when the compiled pass's word is an object it allocated (kept copy) and the interpreted pass's
// word an object of the same size whose words are equal, or again such a pair (one allocation in each pass)
static bool JitAllocEqual(DWORD a, DWORD b, int depth = 0) {
    if (!g_jn || depth > 3 || a < 0x10000 || b < 0x10000 || GcBase((void*)(uintptr_t)b) != (u8*)(uintptr_t)b) return false;
    DWORD sb = GcSize((u8*)(uintptr_t)b);
    int i = JitNewFind(*g_jn, a);
    if (i < 0 || g_jn->o[i].n != sb) return false;
    const DWORD* x = (const DWORD*)(g_jn->buf + g_jn->o[i].off);
    const DWORD* y = (const DWORD*)(uintptr_t)b;
    DWORD used = sb;
    if (x[0] != y[0]) return false;
    // GC_malloc_atomic leaves a block's slack uninitialised: compare the object's bytes only. MonoVTable+0 = klass;
    // MonoClass name +0x34 / namespace +0x38 [verified live]; instance_size +0x54 (0xE6F5A0 reads it)
    const u8* kl = *(const u8* const*)(uintptr_t)y[0];
    const char* nm = *(const char* const*)(kl + 0x34), *ns = *(const char* const*)(kl + 0x38);
    const size_t nl = strlen(nm);
    const bool arr = nl && nm[nl - 1] == ']';
    if (!arr && !strcmp(nm, "String") && !strcmp(ns, "System")) {
        if (x[1] == y[1] && 8 + 2 * x[1] <= sb) used = 8 + 2 * x[1];  // vtable, length, UTF-16 chars
    } else if (!arr) {
        const DWORD is = *(const DWORD*)(kl + 0x54);
        if (is >= 4 && is <= sb) used = is;
    } else if (const DWORD es = *(const DWORD*)(kl + 0x5C)) {  // array element size [measured: Int32[] 4, byte enum 1, ulong enum 8, refs 4]
        // vtable, bounds 0, length: the slack past the elements is not the array's (docs/537 §16)
        if (!x[1] && !y[1] && x[2] == y[2] && x[2] <= sb && 0x10 + x[2] * es <= sb) used = 0x10 + x[2] * es;
    }
    for (DWORD k = 0; k < (used + 3) / 4; k++)
        if (x[k] != y[k] && !JitAllocEqual(x[k], y[k], depth + 1)) return false;
    return true;
}
static bool JitSameBytes(const u8* x, const u8* y, DWORD n, DWORD* at) {
    for (DWORD i = 0; i < n; i++) {
        if (x[i] == y[i]) continue;
        DWORD a4 = i & ~3u;
        if (a4 + 4 <= n && JitAllocEqual(*(const DWORD*)(x + a4), *(const DWORD*)(y + a4))) { i = a4 + 3; continue; }
        *at = i;
        if (a4 + 4 <= n) {
            DWORD a = *(const DWORD*)(x + a4), b = *(const DWORD*)(y + a4);
            int k = -1;
            for (int j = 0; g_jn && j < g_jn->n; j++) if (g_jn->o[j].p == a) k = j;
            const DWORD* xa = k >= 0 ? (const DWORD*)(g_jn->buf + g_jn->o[k].off) : NULL;
            const DWORD* yb = GcBase((void*)(uintptr_t)b) == (u8*)(uintptr_t)b ? (const DWORD*)(uintptr_t)b : NULL;
            DWORD fk = 0;
            if (xa && yb) while (fk < g_jn->o[k].n / 4 && xa[fk] == yb[fk]) fk++;
            SFmt(g_jvWhat, "compiled %08lX interpreted %08lX; kept %d size %lu/%lu words %08lX %08lX %08lX %08lX / %08lX %08lX %08lX %08lX; "
                      "first differing word %lu: %08lX / %08lX; compiled word in entry snapshot %d, kept n %d used %lu over %d", a, b,
                      k, k >= 0 ? g_jn->o[k].n : 0, yb ? GcSize((const u8*)yb) : 0, xa ? xa[0] : 0, xa ? xa[1] : 0, xa ? xa[2] : 0, xa ? xa[3] : 0,
                      yb ? yb[0] : 0, yb ? yb[1] : 0, yb ? yb[2] : 0, yb ? yb[3] : 0, fk, xa && yb ? xa[fk] : 0, xa && yb ? yb[fk] : 0, g_jvS0 && g_jvS0->Contains(a), g_jn ? g_jn->n : -1, g_jn ? g_jn->used : 0, g_jn ? g_jn->over : 0);
        }
        return false;
    }
    return true;
}
static int JitRetBytes(const JitRegs* r, DWORD op, const unsigned short* ip, u8* out) {
    const char* nm = g_jitOpNames[op];
    if (!strcmp(nm, "ret.void")) return 0;
    const u8* top = (const u8*)(uintptr_t)(r->esi - 8);
    if (!strcmp(nm, "ret.vt")) {  // the slot holds a pointer to the value; operand = size
        DWORD sz = *(const DWORD*)(ip + 1);
        if (sz > 64) sz = 64;
        memcpy(out, *(const u8* const*)top, sz);
        return (int)sz;
    }
    memcpy(out, top, 8);
    return 8;
}
static void JitVLog(JitV& v, const char* what, DWORD at) {
    if (!g_jvQuiet && g_jvLogged++ < 40) Log("jit verify MISMATCH %s: %s at +%lu (%s)", v.meth ? v.meth->name : "?", what, at, g_jvWhat);
}
static u8* JitNative(JitRegs* r, const JitEnt* e) {
    r->ebx = *(const DWORD*)(uintptr_t)(*(const DWORD*)(uintptr_t)(r->ebp - 8) + 0x10);
    r->edi = *(const DWORD*)(uintptr_t)(r->ebp - 0x14);
    return e->native;
}
static void* JitOrig(JitRegs* r, DWORD ip, DWORD op) {
    r->edi = ip, r->eax = r->edx = op;
    *(DWORD*)(uintptr_t)(r->ebp - 4) = ip;
    return (void*)(uintptr_t)g_jitTableP[op];  // the live entry, as EmitExit
}
#define JRT_PART2
#include "monojit-ret.h"

// ---- reader trap (docs/537 §3, docs/223 §8 risk 1): proves nothing reads a frame a lazy call did not write. A sampled window
// runs from the outermost lazy call to its return or first frame write: the dead record slots above the depth hold poison,
// and the sim thread's debug registers watch the chain head, the depth, the next slot and the current-state global. Reads
// by compiled code (its own depth test) do not count. The other threads get the same addresses every few seconds. Hits go
// to the log with module, thread and stack; a hit in a window, or off the sim thread outside the census (kJitReaders), is
// unknown: Direct=1 cannot ship with one.
static const DWORD JIT_TRAP_CODE = 0xE0503909, JIT_TRAP_POISON = 0xBADF0000;
static const DWORD JIT_TRAP_DR7 = 0xFFFF0055;  // all four: local enable, read or write, 4 bytes
static DWORD g_jitTrapEvery = 1024;  // [MonoJit] TrapEvery: lazy calls per window
static DWORD g_jitTrapTick, g_jitTrapLastArm;
static bool g_jitTrapOpen;           // sim thread only
static DWORD g_jitTrapDr[4];         // what the next arm writes
static DWORD g_jitTrapOther[2];      // the last window's chain head and depth, for the other threads
static PVOID g_jitTrapVeh;
static LONG g_jitTrapLog, g_jitTrapArmLog;
static DWORD g_jitTrapState, g_jitTrapArmState;  // the last window's interpreter state, and the one behind the other threads' registers
static LONG g_jitTrapNotCur;         // windows whose state was not the current one: the dead-slot rule below would be wrong
static const struct { DWORD lo, hi; const char* what; } kJitReaders[] = {  // docs/data/frame-readers.csv, every frame reader of the census
    {TS3A(0x00E52540), TS3A(0x00E525B8), "stack walk"}, {TS3A(0x00E529A0), TS3A(0x00E52B60), "stack trace"},
    {TS3A(0x00E53130), TS3A(0x00E53220), "interruption helpers, frame count"}, {TS3A(0x00E534E0), TS3A(0x00E53542), "records by depth"},
    {TS3A(0x00E53550), TS3A(0x00E53740), "may-yield, frame save"}, {TS3A(0x00E53740), TS3A(0x00E53EB0), "native raise, trace"},
    {TS3A(0x00E53EB0), TS3A(0x00E5A600), "ves_exec and task entry"}, {TS3A(0x00D70E00), TS3A(0x00D83000), "script host"},
};
static const char* JitTrapReader(DWORD eip) {
    for (const auto& r : kJitReaders) if (eip >= r.lo && eip < r.hi) return r.what;
    return NULL;
}
static void JitTrapArm(DWORD a, DWORD b, DWORD c, DWORD d) {  // this thread's debug registers, through the VEH; all 0 = off
    g_jitTrapDr[0] = a, g_jitTrapDr[1] = b, g_jitTrapDr[2] = c, g_jitTrapDr[3] = d;
    RaiseException(JIT_TRAP_CODE, 0, 0, NULL);
}
static bool JitOwnsXcpt(const EXCEPTION_POINTERS* e) {  // XcptLog: ours, not a crash
    if (!g_jitTrapVeh) return false;
    return e->ExceptionRecord->ExceptionCode == JIT_TRAP_CODE || (e->ExceptionRecord->ExceptionCode == EXCEPTION_SINGLE_STEP && (e->ContextRecord->Dr6 & 0xF));
}
static void JitTrapHit(const CONTEXT* c, DWORD watched) {
    Ts3nCounters& C = ts3native_counters;
    const u8* eip = (const u8*)(uintptr_t)c->Eip;
    if (eip >= g_jitCode && eip < g_jitCodeEnd) return;  // compiled code: the site's own depth test
    const DWORD tid = GetCurrentThreadId();
    const bool sim = tid == g_jitSimTid, self = c->Eip >= g_selfLo && c->Eip < g_selfHi;
    const char* known = JitTrapReader(c->Eip);
    if (sim && !g_jitTrapOpen) return;  // the VEH's last hit on the way out of a window
    InterlockedIncrement(&C.jitTrapHits);
    // the chain head and depth of the last window die with its run (GC_malloc'd task state, or runtime_invoke's on the sim stack,
    // docs/537 §13): while another state runs they are other memory, and a lazy call only ever runs in the current state
    const bool slot = watched != TS3A(0x011F4170) && watched != TS3A(0x011F416C);
    const bool dead = !sim && slot && g_jitTrapArmState && *g_curState != g_jitTrapArmState;
    const bool unknown = sim || (!known && !self && !dead);
    if (unknown) InterlockedIncrement(&C.jitTrapUnknown);
    if (InterlockedIncrement(&g_jitTrapLog) > 64) return;
    HMODULE mod = NULL;
    char path[MAX_PATH] = "?";
    if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)eip, &mod)) GetModuleFileNameA(mod, path, sizeof(path));
    const char* base = strrchr(path, '\\');
    DWORD st[8] = {};
    __try {  // the reader's return addresses: the first eight words on its stack that point into a module
        const DWORD* sp = (const DWORD*)(uintptr_t)c->Esp;
        for (int i = 0, k = 0; i < 256 && k < 8; i++) {
            HMODULE h;
            if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)(uintptr_t)sp[i], &h)) st[k++] = sp[i];
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) {}
    Log("jit trap: %s hit at eip %08lX (%s, %s), thread %lu%s, watched %08lX, window %d; stack %08lX %08lX %08lX %08lX %08lX %08lX %08lX %08lX; armed state %08lX",
        unknown ? "UNKNOWN" : "known", c->Eip, base ? base + 1 : path, known ? known : self ? "ts3native" : dead ? "state not running" : "not in the census", tid, sim ? " (sim)" : "", watched, g_jitTrapOpen ? 1 : 0,
        st[0], st[1], st[2], st[3], st[4], st[5], st[6], st[7], g_jitTrapArmState);
}
static LONG CALLBACK JitTrapVeh(EXCEPTION_POINTERS* e) {
    CONTEXT* c = e->ContextRecord;
    const DWORD code = e->ExceptionRecord->ExceptionCode;
    if (code == JIT_TRAP_CODE) {
        const bool on = g_jitTrapDr[0] != 0;
        c->Dr0 = g_jitTrapDr[0], c->Dr1 = g_jitTrapDr[1], c->Dr2 = g_jitTrapDr[2], c->Dr3 = g_jitTrapDr[3];
        c->Dr6 = 0, c->Dr7 = on ? JIT_TRAP_DR7 : 0;
        c->ContextFlags |= CONTEXT_DEBUG_REGISTERS;
        return EXCEPTION_CONTINUE_EXECUTION;
    }
    if (code != EXCEPTION_SINGLE_STEP || !(c->Dr6 & 0xF)) return EXCEPTION_CONTINUE_SEARCH;
    const DWORD dr[4] = {c->Dr0, c->Dr1, c->Dr2, c->Dr3};
    for (int i = 0; i < 4; i++) if (c->Dr6 & (1u << i)) JitTrapHit(c, dr[i]);
    c->Dr6 = 0;
    c->ContextFlags |= CONTEXT_DEBUG_REGISTERS;
    return EXCEPTION_CONTINUE_EXECUTION;
}
// the dead slots above the depth (the ones a chain would take): every word JitLazyMatC, like EA's push, writes before anyone
// reads it. The poison stays after the window: a reader of a slot EA did not write crashes in the verify run, which is the point.
static void JitTrapPoison(u8* ebp, DWORD d) {
    const DWORD hwm = *(const DWORD*)(ebp - 0x30);
    for (DWORD i = d + 1; i < hwm && i <= d + 8; i++) {
        DWORD* rec = (DWORD*)(ebp + i * 0x130 + g_idRecBase);
        rec[1] = rec[2] = rec[3] = rec[4] = rec[5] = JIT_TRAP_POISON | i;
        rec[0x128 / 4] = rec[0x12C / 4] = JIT_TRAP_POISON | i;
        if (DWORD* inv = (DWORD*)(uintptr_t)rec[0]) for (int w = 0; w < 10; w++) inv[w] = JIT_TRAP_POISON | i;
    }
}
static void __cdecl JitTrapOpen(u8* ebp) {
    if (++g_jitTrapTick % g_jitTrapEvery || g_jitTrapOpen) return;
    u8* st = *(u8**)(ebp + 8);
    const u8* ctx = *(const u8* const*)(ebp + 0xC);
    const DWORD d = *(const DWORD*)(st + 0x140);
    g_jitTrapState = (DWORD)(uintptr_t)st;
    if (*g_curState != g_jitTrapState) g_jitTrapNotCur++;
    JitTrapPoison(ebp, d);
    ts3native_counters.jitTrapWindows++;
    const u8* slot = *(const u8* const*)(ebp + (d + 1) * 0x130 + g_idRecBase);
    g_jitTrapOther[0] = (DWORD)(uintptr_t)(ctx + 8), g_jitTrapOther[1] = (DWORD)(uintptr_t)(st + 0x140);
    g_jitTrapOpen = true;
    JitTrapArm(g_jitTrapOther[0], g_jitTrapOther[1], (DWORD)(uintptr_t)(slot + 4), TS3A(0x011F4170));
}
static void __cdecl JitTrapClose() {
    if (!g_jitTrapOpen) return;
    JitTrapArm(0, 0, 0, 0);
    g_jitTrapOpen = false;
}
static __declspec(naked) void JitTrapOpenStub() {
    __asm {
        pushad
        push ebp
        call JitTrapOpen
        add esp, 4
        popad
        ret
    }
}
static __declspec(naked) void JitTrapCloseStub() {
    __asm {
        pushad
        call JitTrapClose
        popad
        ret
    }
}
// the test probe's own threads stay unarmed: its memory scan reads the whole GC heap, a hit there is no game reader and a Frida
// read scope turns it into a failed scan, which hid the agent mailbox from the harness (docs/537 §12)
static bool JitTrapProbePath(const char* path) { return strstr(path, "frida-agent") != NULL; }
static bool JitTrapProbeThread(HANDLE t) {
    typedef LONG(WINAPI* QitFn)(HANDLE, int, void*, ULONG, ULONG*);
    static QitFn q = (QitFn)(void*)GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "NtQueryInformationThread");
    void* start = NULL;  // class 9: ThreadQuerySetWin32StartAddress
    HMODULE mod = NULL;
    char path[MAX_PATH] = "";
    return q && q(t, 9, &start, sizeof(start), NULL) >= 0
        && GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)start, &mod)
        && GetModuleFileNameA(mod, path, sizeof(path)) && JitTrapProbePath(path);
}
static int g_jitTrapProbeN;  // threads left out at the last arm
// every other thread watches the last window's addresses plus the two globals (a thread can only reach the sim thread's
// frames through them, docs/537 §2); no lock is taken while a thread is suspended
static int JitTrapArmOthers(const DWORD addr[4]) {
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    if (snap == INVALID_HANDLE_VALUE) return 0;
    THREADENTRY32 te = {sizeof(te)};
    int n = 0;
    g_jitTrapProbeN = 0;
    const DWORD pid = GetCurrentProcessId(), self = GetCurrentThreadId();
    for (BOOL ok = Thread32First(snap, &te); ok; ok = Thread32Next(snap, &te)) {
        if (te.th32OwnerProcessID != pid || te.th32ThreadID == self) continue;
        HANDLE t = OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT | THREAD_SET_CONTEXT | THREAD_QUERY_INFORMATION, FALSE, te.th32ThreadID);
        if (!t) continue;
        if (JitTrapProbeThread(t)) g_jitTrapProbeN++;
        else if (SuspendThread(t) != (DWORD)-1) {
            CONTEXT c = {};
            c.ContextFlags = CONTEXT_DEBUG_REGISTERS;
            if (GetThreadContext(t, &c)) {
                c.Dr0 = addr[0], c.Dr1 = addr[1], c.Dr2 = addr[2], c.Dr3 = addr[3], c.Dr6 = 0, c.Dr7 = JIT_TRAP_DR7;
                if (SetThreadContext(t, &c)) n++;
            }
            ResumeThread(t);
        }
        CloseHandle(t);
    }
    CloseHandle(snap);
    return n;
}
static void JitTrapTick() {  // end of a Simulate iteration: no window open
    const DWORD now = GetTickCount();
    if (!g_jitTrapOther[0] || now - g_jitTrapLastArm < 5000) return;
    g_jitTrapLastArm = now;
    const DWORD addr[4] = {TS3A(0x011F4170), TS3A(0x011F416C), g_jitTrapOther[0], g_jitTrapOther[1]};
    g_jitTrapArmState = g_jitTrapState;
    const int n = JitTrapArmOthers(addr);
    if (InterlockedIncrement(&g_jitTrapArmLog) <= 8) Log("jit trap: %d other threads watch the frame state (%ld windows so far), %d probe threads left out, %ld windows not on the current state", n, ts3native_counters.jitTrapWindows, g_jitTrapProbeN, g_jitTrapNotCur);
}

// a lazy callee's first exit: write the frames EA's calls would have written at the call sites (docs/139 McCall + McPush:
// caller record, depth and max depth, callee record, MonoInvocation, ThreadContext +8, frame words), from the blocks the
// call sites pushed (r->esp_ = the return address into the innermost call site, its block above it; in a chain the outer
// blocks follow, each above the return address into its lazy body, B_LVL of them in all). Outermost first, so each frame's
// caller state is the frame just written. The arena bumps, init-locals clears and the return-slot words were done at the
// calls. JitLazyMat then drops every native call of the chain (ecx bytes) and takes the exit.
static void __cdecl JitLazyMatC(JitRegs* r) {
    Ts3nCounters& C = ts3native_counters;
    if (g_jitTrapOpen) JitTrapClose();  // what follows reads and writes what the window watches
    const DWORD* blk[64];
    int L = 0;
    for (const DWORD* B = (const DWORD*)(uintptr_t)(r->esp_ + 4); L < 64; B = (const DWORD*)((const u8*)B + B_SIZE + 4)) {
        blk[L++] = B;
        if (B[B_LVL / 4] <= 1) break;
    }
    u8* const ebp = (u8*)(uintptr_t)r->ebp;
    auto F = [ebp](int off) -> DWORD& { return *(DWORD*)(ebp + off); };
    u8* st = (u8*)(uintptr_t)F(8);
    for (int i = L - 1; i >= 0; i--) {
        const DWORD* B = blk[i];
        const DWORD ebx = i == 0 ? r->ebx : blk[i - 1][B_EBX / 4];  // this frame's arena base: the inner call site saved it
        const DWORD d = ++*(DWORD*)(st + 0x140);
        if ((int)d > *(const int*)(st + 0x144)) *(DWORD*)(st + 0x144) = d;
        u8* rec = ebp + d * 0x130 + g_idRecBase;
        DWORD* prev = (DWORD*)(rec - 0x130);
        prev[0] = F(-8), prev[1] = B[B_RIP / 4], prev[2] = B[B_RSP / 4], prev[3] = F(-0xC), prev[4] = F(-0x14);
        *(DWORD*)(uintptr_t)(F(-8) + 0x1C) = B[B_CIP / 4];  // caller's throw ip
        F(-0x2C) = (DWORD)(uintptr_t)rec;
        *(DWORD*)(rec + 0x128) = 0, *(DWORD*)(rec + 0x12C) = 0, *(DWORD*)(rec + 0x14) = 0;
        u8* inv = *(u8**)rec;
        const u8* rm = (const u8*)(uintptr_t)B[B_RM / 4];
        if (g_jitNewVt && JitOrigWord((const unsigned short*)(uintptr_t)B[B_CIP / 4]) == 0xF4) {  // B2b newobj.vt: EA's 0xE56174 / 0xE56212 / 0xE56346
            prev[6] = *(const DWORD*)(*(const u8* const*)(rm + 8) + 8);  // caller record +0x18 = class (the post 0xE561B0 reads it)
            prev[8] = B[B_THIS / 4];                                   // +0x20 = the new value's address (the cursor)
            *(DWORD*)(rec + 0x14) = 1;                                 // callee record: newobj pending ([ebp-0x28] = 1)
        }
        *(DWORD*)(inv + 0) = F(-8), *(DWORD*)(inv + 4) = B[B_RM / 4], *(DWORD*)(inv + 0x14) = B[B_ARGS / 4];
        *(DWORD*)(inv + 8) = B[B_RSLOT / 4], *(DWORD*)(inv + 0xC) = B[B_THIS / 4];
        *(DWORD*)(inv + 0x20) = 0, *(DWORD*)(inv + 0x1C) = 0, *(DWORD*)(inv + 0x24) = 0;
        *(DWORD*)(*(u8**)(ebp + 0xC) + 8) = (DWORD)(uintptr_t)inv;
        F(-8) = (DWORD)(uintptr_t)inv, F(-0x10) = B[B_RM / 4];
        *(DWORD*)(inv + 0x10) = ebx;
        DWORD a = ebx + *(const unsigned short*)(rm + 0x3E);  // eval stack base
        *(DWORD*)(rec + 8) = a, *(DWORD*)(inv + 0x18) = a;
        a += *(const unsigned short*)(rm + 0x34);
        *(DWORD*)(rec + 0xC) = a, F(-0xC) = B[B_VT / 4];  // the cursor: the body's value-type moves may have advanced it
        a += *(const unsigned short*)(rm + 0x36);
        *(DWORD*)(rec + 0x10) = a, F(-0x14) = a;
        *(DWORD*)(rec + 4) = *(const DWORD*)rm, F(-4) = *(const DWORD*)rm;
        C.jitLazyFrames++;
    }
    r->ecx = L * (4 + B_SIZE);
    C.jitLazyMats++;
    if (g_jcn) JcnMatHit((const u8*)(uintptr_t)blk[0][B_RM / 4], r->edi, r->eax);  // count mode: blk[0] is the innermost callee
}
static_assert(B_SIZE == 44, "JitLazyMat drops 4 + B_SIZE bytes per pending frame");
static __declspec(naked) void JitLazyMat() {  // edi = exit ip, eax = opcode; [esp] = return address, [esp+4] = block
    __asm {
        pushad
        push esp
        call JitLazyMatC
        add esp, 4
        popad
        add esp, ecx            // the return addresses and blocks of every frame just written (JitLazyMatC: ecx)
        mov [ebp - 4], edi
        mov edx, eax
        mov ecx, g_jitTableP
        jmp dword ptr [ecx + eax * 4]  // the live entry, as EmitExit
    }
}

// on first use per depth: 3 snapshots + the kept copies, 1 MB each. s0 is a GC root: an object only s0 still names (a field
// the compiled pass overwrote) must survive a collection in that pass, or the restore would bring back a freed pointer.
static bool JitVAlloc(JitV& v) {
    JitSnap** ss[3] = {&v.s0, &v.s1, &v.s2};
    for (JitSnap** s : ss) {
        if (*s) continue;
        JitSnap* p = (JitSnap*)VirtualAlloc(NULL, sizeof(JitSnap) + (1 << 20), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (!p) return false;
        p->cap = 1 << 20, p->buf = (u8*)(p + 1), *s = p;
        if (s == &v.s0) g_jitAddRoots(p->buf, p->buf + (1 << 20));
    }
    JitNewSet* n = (JitNewSet*)VirtualAlloc(NULL, sizeof(JitNewSet) + (1 << 20), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!n) return false;
    n->buf = (u8*)(n + 1), v.nw = n;
    return true;
}

static_assert(JIT_VD <= JT_VD, "monojit-time.h keeps one pass record per verified depth");
static LONG g_jtSave = -1;
static void JtTick() {  // sim thread (JitTick): a report every 10 min and after each save
    const DWORD now = GetTickCount();
    const LONG sc = ts3native_counters.saveCount;
    if (g_jtSave < 0) g_jtSave = sc;
    if (sc != g_jtSave) g_jtSave = sc, g_jtLastTick = now, JtReport("save");
    else if (now - g_jtLastTick >= 600000) g_jtLastTick = now, JtReport("interval");
}
static void* JitVerifyStep(JitRegs* r, JitEnt* e, int fromExit);
static void* __cdecl JitVerifySlow(JitRegs* r, JitEnt* e, int fromExit) {
    if (!g_jt || GetCurrentThreadId() != g_jitSimTid) return JitVerifyStep(r, e, fromExit);  // the timing globals are the sim thread's (the host raced without this)
    g_jtStart = __rdtsc(), g_jtEnt++;
    void* const to = JitVerifyStep(r, e, fromExit);
    g_jtOver += __rdtsc() - g_jtStart;  // the verifier's own cycles (from the last pass boundary inside this entry, if any)
    return to;
}
static void* JitVerifyStep(JitRegs* r, JitEnt* e, int fromExit) {
    if (g_jrtV.state && r->edi == (DWORD)(uintptr_t)g_jitRtTrapW) return JitRtTrap(r);  // RetTeardown verify (docs/537 §27)
    if (!e) e = JitFind(r->edi);
    Ts3nCounters& C = ts3native_counters;
    JitMeth* const m = e->m;
    const u8* rm = m->rm;
    if (m->yld) {  // docs/537 §36 R-2: a body that can yield runs once. No pass starts on it, and every pass of this activation
        // ends here (a verified caller reached it): the pass in flight stands as it ran, as after a collection in pass 1
        for (DWORD k = 0; k < JIT_VD; k++) if (g_jitV[k].active && g_jitV[k].ebp == r->ebp) g_jitV[k].active = false, C.jitAbandoned++, C.jitYbAbandon++;
        return fromExit ? JitOrig(r, r->edi, e->orig) : JitNative(r, e);
    }
    DWORD depth = *(const DWORD*)(uintptr_t)(*(const DWORD*)(uintptr_t)(r->ebp + 8) + 0x140);
    if (depth >= JIT_VD) return fromExit ? JitOrig(r, r->edi, e->orig) : JitNative(r, e);
    JitV& v = g_jitV[depth];
    const unsigned short* code = *(const unsigned short* const*)rm;
    const bool mine = v.active && v.rm == rm && v.ebp == r->ebp;  // ebp = the interpreter activation (nested ones restart at depth 0)
    if ((DWORD)(uintptr_t)code == r->edi && v.active && v.ebp != r->ebp) return JitNative(r, e);  // slot held by an outer activation
    // one verification in flight per activation: compiled callees of a verified frame run compiled in its pass 1 and
    // interpreted in its pass 2, so pass 2 is a pure-interpreter reference for the whole call tree (and cost stays 2x)
    int outer = 0;
    for (DWORD k = 0; k < depth; k++) if (g_jitV[k].active && g_jitV[k].ebp == r->ebp) outer = g_jitV[k].phase;
    if (fromExit) {  // a compiled ret
        if (!mine || v.phase != 1) {
            bool busy = false;  // RetTeardown verify only outside every verified call of this activation
            for (DWORD k = 0; k < JIT_VD; k++) busy |= g_jitV[k].active && g_jitV[k].ebp == r->ebp;
            if (void* blk = JitRtBegin(r, e->orig, busy)) return blk;
            return JitOrig(r, r->edi, e->orig);
        }
        if (*g_jvGcNo != v.gc0) { v.active = false, C.jitAbandoned++; return JitOrig(r, r->edi, e->orig); }  // a collection in pass 1: the compiled pass stands, no restore
        JtPass1End(depth);
        v.rn = JitRetBytes(r, e->orig, (const unsigned short*)(uintptr_t)r->edi, v.r1);
        v.s0->Take(*v.s1);
        JitKeepPass(*v.nw, *v.s0, *v.s1, v.r1, v.rn, v.calleeRegion);  // copies of what the compiled pass allocated, before the restore
        v.s0->Restore();
        r->esi = v.sp0;
        for (int i = 0; i < 6; i++) *(DWORD*)(uintptr_t)(r->ebp - 0x8 - 4 * i) = v.fr[i];  // interpreter frame words [ebp-8]..[ebp-0x1C] (vt area cursor [ebp-0xC])
        v.phase = 2;
        JtPass2Start(depth);
        return JitOrig(r, (DWORD)(uintptr_t)code, JitFind((DWORD)(uintptr_t)code)->orig);  // pass 2 from word 0
    }
    if ((DWORD)(uintptr_t)code == r->edi && !(mine && v.phase == 2)) {  // fresh call
        for (DWORD d = depth; d < JIT_VD; d++) if (g_jitV[d].active && g_jitV[d].ebp == r->ebp) g_jitV[d].active = false, C.jitAbandoned++;
        if (outer == 1 && g_jt) g_jtNest++;  // [MonoJit] Time: a compiled method entered inside a timed pass 1 (its row overlaps)
        if (outer) return outer == 2 ? JitOrig(r, r->edi, e->orig) : JitNative(r, e);
        if (!m->verifyOk || ++m->tick % g_jitEvery) return JitNative(r, e);  // one call in VerifyEvery per method
        if (!v.nw && !JitVAlloc(v)) { C.jitLarge++; return JitNative(r, e); }
        v.active = true, v.phase = 1, v.rm = (u8*)rm, v.meth = m, v.sp0 = r->esi, v.ebp = r->ebp, v.clRuns0 = C.clVerRuns;
        for (int i = 0; i < 6; i++) v.fr[i] = *(const DWORD*)(uintptr_t)(r->ebp - 0x8 - 4 * i);
        JitSweep();
        v.gc0 = *g_jvGcNo;
        v.s0->Clear(), v.calleeRegion = -1, v.retried = false;
        const u8* inv = (const u8*)(uintptr_t)*(const DWORD*)(uintptr_t)(r->ebp - 8);
        u8* arena = *(u8* const*)(inv + 0x10);
        DWORD asz = *(const unsigned short*)(rm + 0x38);
        v.s0->Add(arena, asz);
        {  // callee arenas: the same leftover bytes in both passes (ret copies the dead high word of a 4-byte slot); only up to
           // the end of the current arena chunk (state+0x13C -> chunk: +0 top, +4 end), never into other heap memory
            const u8* chunk = *(const u8* const*)(uintptr_t)(*(const DWORD*)(uintptr_t)(r->ebp + 8) + 0x13C);
            const u8* cend = chunk ? *(const u8* const*)(chunk + 4) : NULL;
            if (chunk && arena >= chunk && arena + asz <= cend) {
                DWORD n = (DWORD)(cend - (arena + asz));
                if (n && v.s0->Add(arena + asz, n < 2048 ? n : 2048)) v.calleeRegion = v.s0->n - 1;
            }
        }
        u8* sargs = *(u8* const*)(inv + 0x14);
        int np = rm[0x40];
        if (sargs && np) v.s0->Add(sargs, 8 * np);
        g_jvInv = inv;
        const int walk = v.s0->n;
        JitSnapRef(*v.s0, *(const DWORD*)(inv + 0xC));  // this: object, or a byref for value-type methods
        for (int i = 0; i < np && sargs; i++) JitSnapRef(*v.s0, *(const DWORD*)(sargs + 8 * i));
        JitSnapGraph(*v.s0, walk);
        if (v.s0->full) { v.active = false, C.jitLarge++; return JitNative(r, e); }
        for (int i = 0; i < v.s0->n; i++) memcpy(v.s0->buf + v.s0->r[i].off, v.s0->r[i].at, v.s0->r[i].n);
        JtPass1Start(depth);
        return JitNative(r, e);
    }
    if (mine && v.phase == 2) {  // interpreted pass of a verified call
        if (g_opInfo[e->orig < 0x1C1 ? e->orig : 0].kind == K_RET) {
            u8 rb[64];
            int rn = JitRetBytes(r, e->orig, (const unsigned short*)(uintptr_t)r->edi, rb);
            v.s0->Take(*v.s2);
            g_jvQuiet = !v.retried;
            g_jn = v.nw, g_jvS0 = v.s0;
            bool ok = true;
            DWORD at = 0;
            if (rn != v.rn || !JitSameBytes(v.r1, rb, rn, &at)) ok = false, JitVLog(v, "return value", at);
            // dead memory is restored but not compared: eval-stack slots at or above the ret's sp (EA's superinstructions skip
            // the temporary stores their base sequences make, docs/130 §9.1) and the callee-frame space after the arena
            const u8* arena = v.s0->r[0].at;
            DWORD deadLo = r->esi - (DWORD)(uintptr_t)arena, deadHi = (DWORD)*(const unsigned short*)(rm + 0x3E) + *(const unsigned short*)(rm + 0x34);
            if (deadLo > deadHi) deadLo = deadHi;
            if (!JitSameBytes(v.s1->buf, v.s2->buf, deadLo, &at) ||
                (deadHi < v.s0->r[0].n && !JitSameBytes(v.s1->buf + deadHi, v.s2->buf + deadHi, v.s0->r[0].n - deadHi, &at)))
                ok = false, JitVLog(v, "region 0 (frame arena)", at);
            for (int i = 1; ok && i < v.s0->n; i++)
                if (i != v.calleeRegion && !JitSameBytes(v.s1->buf + v.s0->r[i].off, v.s2->buf + v.s0->r[i].off, JitLiveBytes(v.s0->r[i].at, v.s0->r[i].n, arena), &at)) {
                    ok = false;
                    char what[160];
                    const u8* ra = v.s0->r[i].at;
                    const char* cls = "?";
                    if (GcBase(ra) == ra && *(const DWORD*)ra >= 0x10000) {
                        const u8* kl = *(const u8* const*)(uintptr_t)*(const DWORD*)ra;
                        if (kl) cls = *(const char* const*)(kl + 0x34);
                    }
                    SFmt(what, "region %d (%lu bytes, class %.60s)", i, v.s0->r[i].n, cls ? cls : "?");
                    JitVLog(v, what, at);
                }
            // a collection during pass 2: no retry (its restore could write into reclaimed cells) and no mismatch (the cells the
            // compare read may have been reclaimed and reused between the passes); the interpreted pass stands
            if (!ok && *g_jvGcNo != v.gc0) { v.active = false, C.jitAbandoned++; return JitOrig(r, r->edi, e->orig); }
            if (!ok && !v.retried) {
                // second chance from the same entry state: a one-time effect of the first compiled pass that the restore
                // cannot undo (class init, a transform, a lazily filled cache outside the graph) is then in place for both
                // passes; a real compiler difference repeats
                v.retried = true;
                v.s0->Restore();
                r->esi = v.sp0;
                for (int i = 0; i < 6; i++) *(DWORD*)(uintptr_t)(r->ebp - 0x8 - 4 * i) = v.fr[i];
                v.phase = 1;
                JtPass1Start(depth);
                return JitNative(r, JitFind((DWORD)(uintptr_t)code));
            }
            if (ok) JtPass2End(depth, (int)(v.meth - g_jitMeth));
            (ok ? C.jitVerified : C.jitMismatch)++;
            v.active = false;
            if (!ok) JitKill(*v.meth, r->edi);
            if (!ok && ts3native_counters.clVerRuns != v.clRuns0) JitClauseKill(1, "verify mismatch in a call tree that ran a clause lazy body");  // docs/537 §24
        }
        return JitOrig(r, r->edi, e->orig);
    }
    return outer == 2 ? JitOrig(r, r->edi, e->orig) : JitNative(r, e);  // compiled pass, a callee inside one, or unverified
}
static __declspec(naked) void JitVerifyEnterStub() {  // eax = table entry, edi = ip
    __asm {
        sub esp, 4
        pushad
        mov ecx, esp
        push 0
        push eax
        push ecx
        call JitVerifySlow
        add esp, 12
        mov [esp + 32], eax
        popad
        ret
    }
}
static __declspec(naked) void JitVerifyExitStub() {  // edi = ip of a compiled ret
    __asm {
        sub esp, 4
        pushad
        mov ecx, esp
        push 1
        push 0
        push ecx
        call JitVerifySlow
        add esp, 12
        mov [esp + 32], eax
        popad
        ret
    }
}

#define JC_LOG_NL ""
#define JC_METH(e) ((e)->m)
#define JC_RM(e) ((e)->m->rm)
static JitMeth* JcMethOfRm(const u8* rm) { const JitEnt* en = JitFind(*(const DWORD*)rm); return en ? en->m : NULL; }  // word 0 of a compiled method has its entry
#define JC_METH_RM(rm) JcMethOfRm(rm)
#define JC_OPNAME(op) g_jitOpNames[op]
#define JC_ON_SIM true  // JitEnter already sent every other thread away
#define JC_NEXT(r, e) (g_jitVerifyOn ? JitVerifySlow(r, e, 0) : JitNative(r, e))
#include "monojit-capture.h"  // [MonoJit] Capture=1: real arguments for the host's replay

// ---- the post-pass (ilpatch.cpp's detour, after EA's transform) ----
static bool JitHashKnown(const char* full, const char* mn, DWORD size, const BYTE sha[32]) {
    for (int i = 0; i < g_jitRowN; i++)
        if (g_jitRows[i].size == size && !memcmp(g_jitRows[i].sha, sha, 32) && JitEndsWith(full, g_jitRows[i].key)) return true;
    for (int i = 0; g_jitYRows && i < g_jitYRowCnt; i++)
        if (g_jitYRowP[i].size == size && !memcmp(g_jitYRowP[i].sha, sha, 32) && JitYEnds(full, g_jitYRowP[i].key)) return true;
    for (int i = 0; g_jitYb && i < g_jitYbRowCnt; i++)
        if (g_jitYbRowP[i].size == size && !memcmp(g_jitYbRowP[i].sha, sha, 32) && JitYEnds(full, g_jitYbRowP[i].key)) return true;
    for (int i = 0; JitLrvRowsOn() && i < kJitLrvRowN; i++)
        if (kJitLrvRows[i].size == size && !memcmp(kJitLrvRows[i].sha, sha, 32) && JitEndsWith(full, kJitLrvRows[i].key)) return true;
    for (int i = 0; g_jitCw && i < g_jitCwRowCnt; i++)
        if (g_jitCwRowP[i].size == size && !memcmp(g_jitCwRowP[i].sha, sha, 32) && JitEndsWith(full, g_jitCwRowP[i].key)) return true;
    for (int i = 0; i < kIlpSpecN; i++) {  // a core that carries an [IlPatch] fix in the converter's form (docs/527 §1)
        if (strcmp(mn, kIlpSpecs[i].name)) continue;
        for (DWORD b = 0; b < kIlpSpecs[i].nBuilds; b++) if (!memcmp(kIlpSpecs[i].builds[b].patched, sha, 32)) return true;
    }
    return false;
}
#include "monojit-norm.h"  // docs/537 §34: JnNormSha, JnImageBytes
// docs/537 §34 [MonoJit] CoreModMatch: the body's token-normalized hash is a row's (same name rule as JitHashKnown)
static bool JitCwNormHit(const char* full, const BYTE* sha, DWORD size) {  // the warm normalized rows (selftest: g_jitCwNormP)
    for (int i = 0; g_jitCw && i < g_jitCwNormCnt; i++)
        if (g_jitCwNormP[i].size == size && !memcmp(g_jitCwNormP[i].sha, sha, 32) && JitEndsWith(full, g_jitCwNormP[i].key)) return true;
    return false;
}
static bool JitNormKnown(const char* full, const BYTE* mm, const BYTE* code, DWORD size) {
    const BYTE* b;
    DWORD n;
    BYTE sha[32];
    if ((!g_jitCoreMod && !g_jitCw) || !JnImageBytes(mm, &b, &n) || !JnNormSha(b, n, code, size, sha)) return false;
    // CloudWarm: a Ts3Fixes rebuild renumbers tokens; an unchanged warm body keeps its normalized hash (without CoreModMatch too)
    if (JitCwNormHit(full, sha, size)) return true;
    if (!g_jitCoreMod) return false;
    for (int i = 0; i < g_jitNormRowN; i++)
        if (g_jitNormRows[i].size == size && !memcmp(g_jitNormRows[i].sha, sha, 32) && JitEndsWith(full, g_jitNormRows[i].key)) return true;
    for (int i = 0; g_jitYRows && i < g_jitYNormRowN; i++)
        if (g_jitYNormRows[i].size == size && !memcmp(g_jitYNormRows[i].sha, sha, 32) && JitYEnds(full, g_jitYNormRows[i].key)) return true;
    for (int i = 0; JitLrvRowsOn() && i < kJitLrvNormRowN; i++)  // docs/537 §35: ScriptCore get_Current a core mod re-emits
        if (kJitLrvNormRows[i].size == size && !memcmp(kJitLrvNormRows[i].sha, sha, 32) && JitEndsWith(full, kJitLrvNormRows[i].key)) return true;
    return false;
}
// CloudWarm, under g_jitCs: a warm body that may not compile now waits for JitCwDrain (NULL: queued, or queued already)
static const char* JitCwQueue(BYTE* rm, void* domain) {
    for (int i = g_jitCwPendHead; i < g_jitCwPendN; i++) if (g_jitCwPend[i].rm == rm) return NULL;
    if (g_jitCwPendN == JIT_CW_PEND && g_jitCwPendHead) {  // compact: the drained front is free again
        memmove(g_jitCwPend, g_jitCwPend + g_jitCwPendHead, sizeof(JitCwPend) * (g_jitCwPendN - g_jitCwPendHead));
        g_jitCwPendN -= g_jitCwPendHead, g_jitCwPendHead = 0;
    }
    if (g_jitCwPendN == JIT_CW_PEND) return g_jitCwFull++, "CloudWarm queue full";
    g_jitCwPend[g_jitCwPendN++] = {rm, domain};
    g_jitCwDefer++, g_jitCwEmptyLogged = false;
    return NULL;
}
static void JitCwDone(const char* why, size_t used0, LONGLONG us, bool drained) {  // after a warm JitCompile, under g_jitCs
    if (!JitCwWorldUp()) g_jitCwLoadUs += us;  // the load-screen time: 0 by construction (queued there), kept as the proof
    if (why) { g_jitCwRefused++; return; }
    g_jitCwUsed += g_jitCodeUsed - used0, g_jitCwMeth++;
    if (drained) g_jitCwDrained++, g_jitCwDrainUs += us;
    else g_jitCwFirst++, g_jitCwFirstUs += us;
}
// NULL = compiled or nothing to do; else why not (name and note filled)
static const char* JitOne(BYTE* rm, void* ctx, char* name, int nameN, char* note, int noteN) {
    if (!*(void**)rm) return NULL;
    JitMethodName(rm, name, nameN);
    if (!JitListed(name)) return NULL;
    if (JitFrBanned(name)) return "faulted earlier this session (FaultRecover)";
    const bool cw = JitCwKey(name);  // CloudWarm: another thread's transform waits for the drain instead (below)
    if (g_jitSimTid && GetCurrentThreadId() != g_jitSimTid && !cw) return "another thread";
    if (*g_jitForceJit != 0x75) return "MonoPatcher ForceJIT is on";
    for (int i = 0; i < g_jitMethN; i++) if (g_jitMeth[i].rm == rm) return NULL;  // a repeat transform: compiled once
    if (rm[0x41] && !g_jitWide && !(g_jitYbc && JitYbKey(name))) return "exception clauses";  // before the hash and the callees: nothing here for a lazy site either
    // PR #334 (#295 594a2df), docs/223 §1: EA bound a native body in this transform (0xE645FF, before our post-pass); its calls
    // take that body, not mint, so compiled code (and a lazy cell, set only by JitCompile) would run the wrong one
    if (*(const DWORD*)(rm + 0x24)) return "an EA native body (+0x24)";
    BYTE* mm = *(BYTE**)(rm + 8);
    const BYTE* hdr = mm ? g_ilpHeader(mm) : NULL;
    const DWORD size = hdr ? *(const DWORD*)hdr : 0;
    const BYTE* code = hdr ? *(const BYTE* const*)(hdr + 4) : NULL;
    BYTE sha[32];
    if (!code || !size || size > (1u << 20) || !IlpSha256(code, size, sha)) return "no readable IL body";
    if (!JitHashKnown(name, *(const char* const*)(mm + 0x18), size, sha)) {
        if (!JitNormKnown(name, mm, code, size)) {
            char hex[17];
            SFmt(note, noteN, " (%lu bytes, sha256 %s...)", size, IlpHex(sha, 8, hex));
            return "the IL hash is not a known one";
        }
        if (++g_jitNormHits <= JIT_REF_NAMES) Log("jit: %s matched by the token-normalized IL hash (%lu bytes, CoreModMatch, docs/537 §34)", name, size);
    }
    // CloudWarm: never on the load screen, never off the sim thread; JitTick compiles it later (JitCwDrain)
    if (cw && (!g_jitSimTid || GetCurrentThreadId() != g_jitSimTid || !JitCwWorldUp())) return JitCwQueue(rm, ctx ? *(void**)ctx : NULL);
    g_jitClauseOk = rm[0x41] && JitClauseAllowed(name, size, sha);
    g_jitDomain = ctx ? *(void**)ctx : NULL;
    g_jitObjectClass = *g_jitObjectClassP;
    if (g_jitLazy || g_jitInline || g_jitYbInline) JitPreTransform(rm, ctx);
    const int s0 = g_jcn ? g_jcn->siteN : 0, b0 = g_jcn ? g_jcn->bailN : 0;
    JtTagBegin();
    g_jitHotNow = g_jitHotPend > 0 && JitHotKey(name);
    g_jitYbNow = JitYbKey(name) != NULL;
    g_jitCwNow = cw;
    const LONGLONG t0 = cw ? JitUsNow() : 0;
    const size_t u0 = g_jitCodeUsed;
    const char* why = JitCompile(rm);
    if (cw) JitCwDone(why, u0, JitUsNow() - t0, false);
    g_jitHotNow = false, g_jitYbNow = false, g_jitCwNow = false;
    if (!why) JtTagEnd(g_jitMethN - 1, rm[0x41] ? 1u << 5 : 0);  // [MonoJit] Time: the pieces this method's compile used
    if (why && g_jcn) g_jcn->siteN = s0, g_jcn->bailN = b0;  // count mode: a refused method leaves no rows
    return why;
}
// R1 (docs/537 §20.0): a reason's slot in g_jitRefWhy (== g_jitRefWhyN: not there yet); under g_jitCs
static int JitRefSlot(const char* why) {
    int r = 0;
    while (r < g_jitRefWhyN && strcmp(g_jitRefWhy[r].why, why)) r++;
    return r;
}
static const char* JitNormNote() {  // docs/537 §34: the summary's tail with CoreModMatch=1 (empty without, so old regexes still match)
    static char s[64];
    if (!g_jitCoreMod) return "";
    SFmt(s, "; %ld matched by the normalized hash", g_jitNormHits);
    return s;
}
// one line: every reason with its count, the region and the "code region full" bound; under g_jitCs
static void JitRefSummary(const char* when) {
    char line[2048];  // up to JIT_REF_REASONS reasons
    int n = _snprintf_s(line, _TRUNCATE, "jit: refusals by reason (%s):", when);
    for (int r = 0; r < g_jitRefWhyN && n > 0; r++) {
        const int k = _snprintf_s(line + n, sizeof(line) - n, _TRUNCATE, "%s %s %ld", r ? "," : "", g_jitRefWhy[r].why, g_jitRefWhy[r].n);
        n = k < 0 ? -1 : n + k;
    }
    const Ts3nCounters& C = ts3native_counters;
    Log("%s%s; code region %lu of %ld KB, %d methods, %ld refused \"code region full\" asking %ld KB%s", line, g_jitRefWhyN ? "" : " none",
        (unsigned long)(g_jitCodeUsed >> 10), C.jitRegionKB, g_jitMethN, C.jitFullN, C.jitFullBytes >> 10, JitNormNote());
}
// docs/537 §32: a Y key is settled once compiled or refused for any reason but "another thread" (a later transform can still come);
// the reserve goes back to general compiles when every Y key is settled. Under g_jitCs.
static void JitHotSettle(const char* name, const char* why) {
    const char* key = JitHotKey(name);
    if (!key || (why && !strcmp(why, "another thread"))) return;
    // review 11-29: a hash refusal (e.g. the alias stub under a ts3fixes swap: Sim.DoInteraction before Sim.DoOrig) is not this key's
    // last word, the matching body can still come: settle only on a compile or a refusal of a hash-known body (the deadline covers the rest)
    if (why && !strcmp(why, "the IL hash is not a known one")) return;
    for (int i = 0; i < 16; i++) if (g_jitHotSettled[i] && !strcmp(g_jitHotSettled[i], key)) return;
    for (int i = 0; i < 16; i++) if (!g_jitHotSettled[i]) { g_jitHotSettled[i] = key; break; }
    g_jitHotPos -= JitYbKey(name) ? g_jitHotPosYb : g_jitHotPosY;  // review 11-29: the settled key's positions go back to general compiles
    if (g_jitHotPos < 0) g_jitHotPos = 0;
    if (--g_jitHotPend > 0) return;
    g_jitHotPos = 0;
    Log("jit: HotReserve released (%s %s%s) at code region %lu of %ld KB, %d methods; general compiles held back: %ld", name, why ? "refused: " : "compiled",
        why ? why : "", (unsigned long)(g_jitCodeUsed >> 10), ts3native_counters.jitRegionKB, g_jitMethN, ts3native_counters.jitHotHeld);
    g_jitHotBytes = 0, ts3native_counters.jitHotKB = 0;
}
// docs/537 §32: [MonoJit] HotReserve (default 1) with YRows=1: the room JitCompile's bound asks for one Y body under this session's
// Direct / Count switches (Direct + Count=1: 1800 KB; Direct only: 1352 KB; neither: 456 KB), at most half the region
static void JitHotInit(const wchar_t* ini) {
    g_jitHotPend = 0, g_jitHotBytes = 0, g_jitHotNow = false, g_jitHotT0 = 0, g_jitHotPos = 0, g_jitHotPosY = 0, g_jitHotPosYb = 0;
    memset(g_jitHotSettled, 0, sizeof(g_jitHotSettled));
    if ((!g_jitYRows && !g_jitYb) || !GetPrivateProfileIntW(L"MonoJit", L"HotReserve", 1, ini)) return;
    for (int i = 0; g_jitYRows && i < g_jitYRowCnt; i++) {
        bool dup = false;
        for (int j = 0; j < i; j++) dup |= !strcmp(g_jitYRowP[i].key, g_jitYRowP[j].key);
        g_jitHotPend += !dup;
    }
    const int yKeys = g_jitHotPend;
    for (int i = 0; g_jitYb && i < g_jitYbRowCnt; i++) {  // §36: the yield-body keys wait behind the same ~4k general bodies
        bool dup = false;
        for (int j = 0; j < i; j++) dup |= !strcmp(g_jitYbRowP[i].key, g_jitYbRowP[j].key);
        g_jitHotPend += !dup;
    }
    if (g_jitHotPend > 16) g_jitHotPend = 16;  // g_jitHotSettled's size; kJitYRows has one key, kJitYbRows five, kJitYbcRows three
    if (!g_jitHotPend) return;
    const size_t per = (g_jitLazy ? 768 : 256) + (g_jcn ? 256 : 0);  // JitCompile's bound per position
    if (yKeys) g_jitHotBytes = per * JIT_HOT_POS + 2 * JIT_HOT_WORDS + 512, g_jitHotPos = JIT_HOT_POS, g_jitHotPosY = JIT_HOT_POS / yKeys;
    const int ybPos = JIT_YB_POS + (g_jitYbc ? JIT_YBC_POS : 0), ybWords = JIT_YB_WORDS + (g_jitYbc ? JIT_YBC_WORDS : 0);  // §37: the clause keys' room too
    if (g_jitHotPend > yKeys) g_jitHotBytes += per * ybPos + 2 * ybWords + 512 * (g_jitHotPend - yKeys), g_jitHotPos += ybPos, g_jitHotPosYb = ybPos / (g_jitHotPend - yKeys);
    if (g_jitHotBytes > g_jitCodeBytes / 2) g_jitHotBytes = g_jitCodeBytes / 2;
    ts3native_counters.jitHotKB = (LONG)(g_jitHotBytes >> 10);
    Log("OK   mono jit hot reserve (docs/537 §32): HotReserve=1, %lu KB of the %lu KB region, %d method slots, %d positions held for %d %s keys until they compile",
        (unsigned long)(g_jitHotBytes >> 10), (unsigned long)(g_jitCodeBytes >> 10), g_jitHotPend, g_jitHotPos, g_jitHotPend, g_jitHotPend > yKeys ? "YRows / YieldBodies" : "YRows");
}
// R1: own cap per reason, under g_jitCs (they shared the compile lines' 256 and lost: docs/537 §20.0)
static void JitRefLog(const char* name, const char* why, const char* note) {
    ts3native_counters.jitRefused++;
    const int r = JitRefSlot(why);
    if (r == g_jitRefWhyN && r < JIT_REF_REASONS) g_jitRefWhy[g_jitRefWhyN++].why = why;  // reasons are literals: the pointer lives
    const LONG k = r < g_jitRefWhyN ? ++g_jitRefWhy[r].n : 0;  // 0: a 17th reason, counted in jitRefused only
    if (k && k <= JIT_REF_NAMES) Log("jit: %s refused: %s%s (#%ld of this reason)", name, why, note, k);
    else if (k == JIT_REF_NAMES + 1) Log("jit: refused: more than %d \"%s\", names not logged from here on (counts: jitRefused, the per-reason summary)", JIT_REF_NAMES, why);
}
static void __cdecl JitPostPass(BYTE* rm, void* ctx) {
    if (g_jitDead) return;
    char name[256] = "?", note[64] = "";
    const char* why = NULL;
    EnterCriticalSection(&g_jitCs);
    __try {
        why = JitOne(rm, ctx, name, sizeof(name), note, sizeof(note));
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        g_jitDead = true;
        ts3native_counters.jitFaults++;
        JitProt(g_jitCode, g_jitCodeBytes, PAGE_EXECUTE_READ);
        Log("jit: fault 0x%08lX while compiling %s: no more compiles this session", GetExceptionCode(), name);
    }
    g_jitHotNow = false, g_jitYbNow = false, g_jitCwNow = false;
    if (g_jitHotPend > 0) JitHotSettle(name, why);
    if (why) JitRefLog(name, why, note);
    LeaveCriticalSection(&g_jitCs);
}
// CloudWarm (docs/396): one line, at the first tick, after a save and when the queue ran empty; under g_jitCs
static void JitCwSummary(const char* when) {
    Log("jitwarm: %s: compiled %ld (%ld drained after the load screen, %ld at first call), refused %ld, queued %ld, pending %d, queue full %ld; code %lu of %lu KB "
        "(CloudWarmKB), %d of %d slots; compile us: load screen %lld, drain %lld (max %lld a tick), first call %lld",
        when, g_jitCwDrained + g_jitCwFirst, g_jitCwDrained, g_jitCwFirst, g_jitCwRefused, g_jitCwDefer, g_jitCwPendN - g_jitCwPendHead, g_jitCwFull,
        (unsigned long)(g_jitCwUsed >> 10), (unsigned long)(g_jitCwBytes >> 10), g_jitCwMeth, g_jitCwSlots, g_jitCwLoadUs, g_jitCwDrainUs, g_jitCwTickMaxUs, g_jitCwFirstUs);
}
// one queued warm body, on the sim thread between ticks; its name and hash were checked when it was queued (JitOne). No
// JitPreTransform here (no transform context): a callee not transformed yet is no lazy site (JitLazySite), the call stays EA's
static const char* JitCwOne(const JitCwPend& p, char* name, int n) {
    BYTE* rm = p.rm;
    if (!*(void**)rm) return NULL;
    JitMethodName(rm, name, n);
    if (JitFrBanned(name)) return "faulted earlier this session (FaultRecover)";
    for (int i = 0; i < g_jitMethN; i++) if (g_jitMeth[i].rm == rm) return NULL;
    if (*g_jitForceJit != 0x75) return "MonoPatcher ForceJIT is on";
    if (*(const DWORD*)(rm + 0x24)) return "an EA native body (+0x24)";
    g_jitClauseOk = false, g_jitDomain = p.domain, g_jitObjectClass = *g_jitObjectClassP;
    const int s0 = g_jcn ? g_jcn->siteN : 0, b0 = g_jcn ? g_jcn->bailN : 0;
    JtTagBegin();
    g_jitHotNow = false, g_jitYbNow = false, g_jitCwNow = true;
    const LONGLONG t0 = JitUsNow();
    const size_t u0 = g_jitCodeUsed;
    const char* why = JitCompile(rm);
    JitCwDone(why, u0, JitUsNow() - t0, true);
    g_jitCwNow = false;
    if (!why) JtTagEnd(g_jitMethN - 1, 0);
    if (why && g_jcn) g_jcn->siteN = s0, g_jcn->bailN = b0;
    return why;
}
// JitTick: the queued warm bodies, CloudWarmUs a tick (at least one), CloudWarmDelayMs after the world came up, never on the load screen
static void JitCwDrain() {
    if (g_jitCwPendHead >= g_jitCwPendN || g_jitDead) return;
    if (!JitCwWorldUp()) { g_jitCwUpT0 = 0; return; }
    const DWORD now = GetTickCount();
    if (!g_jitCwUpT0) g_jitCwUpT0 = now ? now : 1;  // 0 = not up yet (now | 1 could lie a tick ahead: the unsigned age wraps)
    if (now - g_jitCwUpT0 < g_jitCwDelayMs) return;
    EnterCriticalSection(&g_jitCs);
    const LONGLONG t0 = JitUsNow();
    while (g_jitCwPendHead < g_jitCwPendN && !g_jitDead && JitUsNow() - t0 < (LONGLONG)g_jitCwBudgetUs) {
        const JitCwPend p = g_jitCwPend[g_jitCwPendHead++];
        char name[256] = "?";
        const char* why = NULL;
        __try {
            why = JitCwOne(p, name, sizeof(name));
        } __except (EXCEPTION_EXECUTE_HANDLER) {
            g_jitDead = true;
            ts3native_counters.jitFaults++;
            JitProt(g_jitCode, g_jitCodeBytes, PAGE_EXECUTE_READ);
            Log("jit: fault 0x%08lX while compiling %s (CloudWarm drain): no more compiles this session", GetExceptionCode(), name);
        }
        g_jitCwNow = false;
        if (why) JitRefLog(name, why, " (CloudWarm drain)");
    }
    const LONGLONG dt = JitUsNow() - t0;
    if (dt > g_jitCwTickMaxUs) g_jitCwTickMaxUs = dt;
    if (g_jitCwPendHead >= g_jitCwPendN && !g_jitCwEmptyLogged) g_jitCwEmptyLogged = true, g_jitCwPendHead = g_jitCwPendN = 0, JitCwSummary("queue drained");
    LeaveCriticalSection(&g_jitCs);
}
// [MonoJit] CloudWarm=0|1 (default 0), CloudWarmKB (default 2048: the census' 1228 bodies; general bodies keep 10 MB, docs/396 §3), CloudWarmSlots
// (default 1536), CloudWarmUs (default 500, the drain's budget a tick), CloudWarmDelayMs (default 3000 after the world is up)
static void JitCwInit(const wchar_t* ini) {
    g_jitCw = g_jitCwNow = false, g_jitCwBytes = g_jitCwUsed = 0, g_jitCwSlots = g_jitCwMeth = 0, g_jitCwPendHead = g_jitCwPendN = 0, g_jitCwUpT0 = 0;
    g_jitCwDefer = g_jitCwDrained = g_jitCwFirst = g_jitCwRefused = g_jitCwFull = 0, g_jitCwLoadUs = g_jitCwDrainUs = g_jitCwFirstUs = g_jitCwTickMaxUs = 0, g_jitCwEmptyLogged = true;
    if (!GetPrivateProfileIntW(L"MonoJit", L"CloudWarm", 0, ini)) return;
    if (!g_jitCwRowCnt) { Log("SKIP mono jit cloud warm: no rows built in"); return; }
    const int kb = (int)GetPrivateProfileIntW(L"MonoJit", L"CloudWarmKB", 2048, ini), slots = (int)GetPrivateProfileIntW(L"MonoJit", L"CloudWarmSlots", 1536, ini);
    g_jitCwBytes = (size_t)(kb < 0 ? 0 : kb) << 10;
    if (g_jitCwBytes > g_jitCodeBytes / 4) g_jitCwBytes = g_jitCodeBytes / 4;  // never more than a quarter of the region
    g_jitCwSlots = slots < 0 ? 0 : slots > g_jitMethCap / 4 ? g_jitMethCap / 4 : slots;
    const int us = (int)GetPrivateProfileIntW(L"MonoJit", L"CloudWarmUs", 500, ini), ms = (int)GetPrivateProfileIntW(L"MonoJit", L"CloudWarmDelayMs", 3000, ini);
    g_jitCwBudgetUs = (DWORD)(us < 50 ? 50 : us > 5000 ? 5000 : us), g_jitCwDelayMs = (DWORD)(ms < 0 ? 0 : ms);
    static_assert(JIT_CW_SET >= 2 * (int)(sizeof(kJitCwRows) / sizeof(kJitCwRows[0])) && JIT_CW_SET <= 32767, "warm key set too small: raise JIT_CW_SET");
    JitCwSetBuild();
    g_jitCw = true;
    Log("OK   mono jit cloud warm (docs/396): CloudWarm=1, %d rows (%d normalized), CloudWarmKB=%lu of the %lu KB region, CloudWarmSlots=%d, CloudWarmUs=%lu, CloudWarmDelayMs=%lu; "
        "no compile on the load screen",
        g_jitCwRowCnt, kJitCwNormRowN, (unsigned long)(g_jitCwBytes >> 10), (unsigned long)(g_jitCodeBytes >> 10), g_jitCwSlots, g_jitCwBudgetUs, g_jitCwDelayMs);
}
static size_t JitCodeBytes(int kb) { return (size_t)(kb < 1024 ? 1024 : kb > 24576 ? 24576 : kb) << 10; }  // [MonoJit] CodeKB, 1-24 MB (kit k2)
// End of every Simulate iteration (sim thread): names the sim thread, applies jitSwitch
static void __cdecl JitTick() {
    if (!g_jitSimTid) {
        EnterCriticalSection(&g_jitCs);  // a compile on the loading thread finishes first: from here on only this thread compiles
        g_jitSimTid = GetCurrentThreadId();
        LeaveCriticalSection(&g_jitCs);
        Log("jit: sim thread %lu, %d methods compiled before the first tick", g_jitSimTid, g_jitMethN);
    }
    if (ts3native_counters.saveCount != g_jitRefSave) {  // R1: the per-reason summary at the first tick and after a save, when it moved
        const bool first = g_jitRefSave < 0;
        g_jitRefSave = ts3native_counters.saveCount;
        EnterCriticalSection(&g_jitCs);
        if (first || ts3native_counters.jitRefused != g_jitRefLogged) JitRefSummary(first ? "first tick" : "save"), g_jitRefLogged = ts3native_counters.jitRefused;
        if (g_jitCw) JitCwSummary(first ? "first tick" : "save");
        LeaveCriticalSection(&g_jitCs);
    }
    if (g_jitCw) JitCwDrain();
    if (g_jitFrOn) JitFrForeignTick();
    const bool on = ts3native_counters.jitSwitch != 0;
    if (on != g_jitPatched) JitSetPatched(on);
    // docs/537 §36: the in-load A/B arm of the yield bodies alone. Between ticks no compiled code runs; a frame suspended in one
    // of them (a call, a sleep) dispatches whatever word its ip holds when it resumes, EA's or 0x1A9, with the same frame
    if (g_jitYb && (ts3native_counters.jitYbOn != 0) != g_jitYbRun) {
        g_jitYbRun = !g_jitYbRun;
        for (int m = 0; m < g_jitMethN; m++) if (g_jitMeth[m].yb) JitPatchMeth(g_jitMeth[m], g_jitPatched);
    }
    if (g_jitTrap) JitTrapTick();
    if (g_jcOn) JcTick();
    if (g_jcn) JcnTick();
    if (g_jt) JtTick();
}
// for the crash report: a fault inside compiled code names its method
static bool JitFaultName(DWORD eip, char* out, int n) {
    for (int i = 0; i < g_jitMethN; i++) {
        const JitMeth& m = g_jitMeth[i];
        if (eip < (DWORD)(uintptr_t)m.native0 || eip >= (DWORD)(uintptr_t)m.native0 + (DWORD)m.bytes) continue;
        ts3native_counters.jitFaults++;
        SFmt(out, n, "%s +0x%lX", m.name, eip - (DWORD)(uintptr_t)m.native0);
        return true;
    }
    return false;
}
// the template table for this build's opcode numbers (names as the host; [MonoJit] Groups = MONOHOST_JITC2's bits: 1 float
// fields + ldflda, 2 static fields, 4 array loads / stores, 8 stobj, 16 cknull / strlen / getchr, 32 div.un.i4 / rem.un.i4 /
// rem.r8, 64 switch, 128 the value-type moves and ceq.i8, 256 initobj / isinst / shr.un.i8 and the direct internal calls, 512 Wide, 1024 VtOps, 2048 I8Tmpl); returns the rows that found their opcode
static int JitTemplates(unsigned groups) {
    int n = 0;
    for (auto& t : kJitTmpl) {
        const unsigned g = t.kind >= K_FARITH ? 512 : t.kind == K_BC8S || t.kind == K_BC8 || t.kind == K_LDC8 ? 2048 : t.kind == K_LDFLDA || !strcmp(t.name, "ldfld.r4") || !strcmp(t.name, "ldfld.r8") || !strcmp(t.name, "stfld.r4") || !strcmp(t.name, "stfld.r8") ? 1
            : t.kind == K_LDSFLD || t.kind == K_LDSFLDA || t.kind == K_STSFLD ? 2
            : t.kind == K_STELEM || t.kind == K_STELEMREF || !strcmp(t.name, "ldelem.r4") || !strcmp(t.name, "ldelem.r8") ? 4
            : t.kind == K_STOBJ ? 8 : t.kind == K_CKNULL || t.kind == K_STRLEN || t.kind == K_GETCHR ? 16
            : t.kind == K_DIVUN || t.kind == K_REMR8 ? 32 : t.kind == K_SWITCH ? 64
            : t.kind == K_LDVT || t.kind == K_STVT || t.kind == K_STINARGVT || t.kind == K_DUPVT || t.kind == K_VTRESULT || t.kind == K_CEQ8 || t.kind == K_LDFLDVT || t.kind == K_LDSFLDVT ? 128
            : t.kind >= K_STFLDVT && t.kind <= K_STOBJVT ? 1024
                : t.kind == K_FCMP || t.kind == K_FBRS || t.kind == K_FBR || t.kind == K_INITOBJ || t.kind == K_ISINST || t.kind == K_SHRUN8 || t.kind == K_LDFP || t.kind == K_STFP || t.kind == K_STINARGFP || t.kind == K_LDCFP ? 256 : 0;
        if (g & ~groups) continue;
        for (DWORD op = 0; op <= 0x1A8; op++)
            if (g_jitOpNames[op] && !strcmp(g_jitOpNames[op], t.name)) { g_opInfo[op] = {t.kind, t.width, t.x}; n++; break; }
    }
    g_jitRetVtOp = 0xFFFF;
    for (DWORD op = 0; op <= 0x1A8; op++)
        if (g_jitOpNames[op] && !strcmp(g_jitOpNames[op], "ret.vt")) { g_jitRetVtOp = op; break; }
    return n;
}
// the region: the tables, the work area and the code, carved from one allocation
static int g_jitAllocFail;  // selftest: fail this many allocations (the fallback path)
static size_t JitDataBytes(int cap) {
    const size_t tab = sizeof(JitEnt) * (JIT_TAB_N + 4096), meth = sizeof(JitMeth) * cap, pos = 2 * sizeof(unsigned short) * cap * JIT_POS_PER;
    const size_t cells = sizeof(JitLazyCell) * cap, guards = sizeof(JitGuardSite) * (cap / 2);
    return (tab + meth + pos + cells + guards + sizeof(JitScratch) + 0xFFF) & ~(size_t)0xFFF;
}
static bool JitAlloc(int cap = JIT_METH_MAX) {
    const size_t tab = sizeof(JitEnt) * (JIT_TAB_N + 4096), meth = sizeof(JitMeth) * cap, pos = 2 * sizeof(unsigned short) * cap * JIT_POS_PER;
    const size_t cells = sizeof(JitLazyCell) * cap, guards = sizeof(JitGuardSite) * (cap / 2);
    const size_t data = JitDataBytes(cap);
    u8* p = g_jitAllocFail > 0 && g_jitAllocFail-- ? NULL : (u8*)VirtualAlloc(NULL, data + g_jitCodeBytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!p) return false;
    g_jitMethCap = cap, g_jitPosCap = cap * JIT_POS_PER, g_jitCellCap = cap, g_jitGuardCap = cap / 2;
    g_jitTab = (JitEnt*)p;
    g_jitMeth = (JitMeth*)(p + tab);
    g_jitPos = (unsigned short*)(p + tab + meth);
    g_jitOrigW = g_jitPos + g_jitPosCap;
    g_jitLazyCell = (JitLazyCell*)(p + tab + meth + pos);
    g_jitGuard = (JitGuardSite*)(p + tab + meth + pos + cells);
    g_js = (JitScratch*)(p + tab + meth + pos + cells + guards);
    g_jitCode = p + data, g_jitCodeEnd = g_jitCode + g_jitCodeBytes, g_jitCodeUsed = 0;
    return true;
}
static_assert(JIT_METH_MAX * JIT_POS_PER <= (int)(JIT_TAB_N * 3 / 4), "the ip table stays under 3/4 full");
static_assert(JIT_TAB_N - 1 == 0x7FFFF, "JitEnter's and-mask immediate is JIT_TAB_N - 1");
static int JitMaxMethods(int n) { return n < 512 ? 512 : n > JIT_METH_MAX ? JIT_METH_MAX : n; }  // [MonoJit] MaxMethods, 512-16384
// T4096: MaxMethods / CodeKB as asked, else R1's 2048 methods / 4096 KB (logged); false = neither fits
static bool JitAllocOrFallback(int cap) {
    if (JitAlloc(cap)) return true;
    const size_t want = JitDataBytes(cap) + g_jitCodeBytes;
    if (g_jitCodeBytes > (4u << 20)) g_jitCodeBytes = 4u << 20;
    if (!JitAlloc(JIT_METH_OLD)) return false;
    Log("jit: no address space for MaxMethods=%d with the code region (%lu KB): fell back to %d methods and %lu KB (%lu KB)", cap,
        (unsigned long)(want >> 10), JIT_METH_OLD, (unsigned long)(g_jitCodeBytes >> 10), (unsigned long)((JitDataBytes(JIT_METH_OLD) + g_jitCodeBytes) >> 10));
    return true;
}
// verify only: GC_malloc_atomic -> GC_malloc (docs/57 §1, the host's JitAtomic), so a new pointer-free block's slack is the
// same in both passes. Not with [MonoThread] GcLock: its detour wants these bytes (the compare stops at the array's last element either way).
static void JitAtomic(const wchar_t* ini) {
    static const u8 kAtomic[9] = {0x8B, 0x44, 0x24, 0x04, 0xB9, 0x00, 0x08, 0x00, 0x00};
    const DWORD at = TS3A(0x00E4BDC0), to = TS3A(0x00E4BE30);
    if (GetPrivateProfileIntW(L"MonoThread", L"GcLock", 0, ini) || !Matches((void*)(uintptr_t)at, kAtomic, sizeof(kAtomic))) {
        Log("jit: GC_malloc_atomic left alone ([MonoThread] GcLock or other bytes)");
        return;
    }
    u8 jmp[5] = {0xE9};
    const LONG rel = (LONG)(to - (at + 5));
    memcpy(jmp + 1, &rel, 4);
    Write((void*)(uintptr_t)at, jmp, 5);
}
static void JitReadList(const wchar_t* ini) {
    wchar_t w[512] = L"";
    GetPrivateProfileStringW(L"MonoJit", L"List", L"", w, 512, ini);
    if (!w[0] || !WideCharToMultiByte(CP_ACP, 0, w, -1, g_jitUserBuf, sizeof(g_jitUserBuf), NULL, NULL)) return;
    char* ctx = NULL;
    for (char* t = strtok_s(g_jitUserBuf, ",", &ctx); t && g_jitUserN < 32; t = strtok_s(NULL, ",", &ctx)) g_jitUser[g_jitUserN++] = t;
}

static void JitCaptureOn(const wchar_t* ini) {
    wchar_t path[MAX_PATH] = L"";
    GetPrivateProfileStringW(L"MonoJit", L"CaptureFile", L"", path, MAX_PATH, ini);
    const auto num = [ini](const wchar_t* k, int d) { return (int)GetPrivateProfileIntW(L"MonoJit", k, d, ini); };
    if (!path[0] || !JcInit(path, num(L"CaptureFirst", 8), num(L"CaptureReservoir", 8), num(L"CaptureDepth", 4), num(L"CaptureObjs", 256), (DWORD)num(L"CaptureBytes", 65536),
                            (DWORD)num(L"CaptureObjMax", 16384), (DWORD)num(L"CaptureBudgetUs", 2000), (DWORD)num(L"CaptureMaxMb", 64) << 20)) {
        Log("SKIP mono jit capture: no CaptureFile, or it cannot be opened (err %lu)", GetLastError());
        return;
    }
    Log("OK   mono jit capture (docs/537 §17, §19): sampled at JitEnter%s%s", g_jitLazy ? ", lazy bodies" : "", g_jitInline ? ", inlined sites" : "");
}

// ts3native.ini [MonoJit] Enabled=1, Mode=1 compiled | 2 verify, VerifyEvery=<n>, CodeKB=<KB> the code region (R1; default 12288 since §28 + time-table merge), MaxMethods=<n> the method table (T4096, 512-8192, default 8192 since §28), Groups=<mask>, List=<names>, Direct=1 lazy frames,
// DirectLeaf=1 leaves only, Trap=1 the reader trap (TrapEvery=<n>), Inline=1|2 tiny callees at compiled call sites, Wide=1 the S5 templates and methods with clauses, Capture=1 argument samples to CaptureFile=<path> (docs/537 §17; CaptureFirst, CaptureReservoir, CaptureDepth, CaptureObjs, CaptureBytes, CaptureObjMax, CaptureBudgetUs, CaptureMaxMb). true = installed (keep the log). After every other code
// patch, before [AutShadow] (docs/527 §4.1), and only on the Steam 1.67 exe (EA build: EA app 1.69.47).
static bool ApplyMonoJit(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"MonoJit", L"Enabled", 0, ini) || S3mmStandsDown("[MonoJit]")) return false;
    Ts3nCounters& C = ts3native_counters;
    const int mode = GetPrivateProfileIntW(L"MonoJit", L"Mode", 1, ini);
    if (mode != 1 && mode != 2) { Log("SKIP mono jit: Mode=%d (1 compiled, 2 verify)", mode); return false; }
    const u8* base = (const u8*)GetModuleHandleW(NULL);
    const IMAGE_NT_HEADERS* nt = (const IMAGE_NT_HEADERS*)(base + ((const IMAGE_DOS_HEADER*)base)->e_lfanew);
    if (nt->FileHeader.TimeDateStamp != JIT_PE_STAMP || !Ts3HostImageOk(nt)) { Log("SKIP mono jit: not the " JIT_EXE_NAME " exe"); return false; }
    for (const auto& c : kMcCode) {  // [GcRootCheck] TailWatch and any other owner of the call path
        u8 ea[0x200];  // EA's bytes: [Interp] Depth128 rewrites record offsets in two of these spans (interpdepth.h)
        const DWORD h = McFnv(IdOrig(c.at, c.n, ea), c.n);
        if (h != c.fnv && (!c.fnv2 || h != c.fnv2)) {
            Log("SKIP mono jit: EA code at 0x%08lX (%lu bytes) is not the stock " JIT_EXE_NAME " bytes", c.at, c.n);
            return false;
        }
    }
    const DWORD ent = (DWORD)(uintptr_t)JitEnter;
    const bool mcChain = g_jitTableP[JIT_OP] == (DWORD)(uintptr_t)McVCatch;  // [MonoFast] CallPath=2: chain behind its verify catch
    if (g_jitTableP[JIT_OP] != JIT_EA_UNIMPLEMENTED && !mcChain) { Log("SKIP mono jit: jump-table entry 0x%03lX is 0x%08lX, not EA's (another owner)", JIT_OP, g_jitTableP[JIT_OP]); return false; }
    if (!IlpShaInit()) { Log("SKIP mono jit: SHA-256 (bcrypt.dll) unavailable"); return false; }
    g_jitGroups = GetPrivateProfileIntW(L"MonoJit", L"Groups", 511, ini);
    g_jitWide = GetPrivateProfileIntW(L"MonoJit", L"Wide", 0, ini) != 0;
    if (g_jitWide) g_jitGroups |= 512, g_jitSse3 = IsProcessorFeaturePresent(13) != 0;  // PF_SSE3_INSTRUCTIONS_AVAILABLE
    if ((g_jitVtOps = GetPrivateProfileIntW(L"MonoJit", L"VtOps", 0, ini) != 0)) g_jitGroups |= 1024;  // docs/537 §20 B1
    const int templates = JitTemplates((unsigned)g_jitGroups);
    if (!templates) { Log("SKIP mono jit: no template matches EA's opcode names"); return false; }
    // docs/537 §39: [MonoJit] I8Tmpl=1 adds group 2048 (kept out of Groups, so the OK line's Groups= stays as queues read it)
    const int i8Tmpl = GetPrivateProfileIntW(L"MonoJit", L"I8Tmpl", 0, ini) ? JitTemplates((unsigned)g_jitGroups | 2048) - templates : 0;
    // R1, docs/537 §20.0; T4096 (§25): 4096 KB held only ~2100 Mode=1 bodies; §30: 12288 KB default (merge: ~5.5k bodies x ~1.7 KB = 9.4 MB, 25% headroom; max 16384), 8192 KB held 4096 Mode=1 bodies
    // (jit-bundle-ab-1113: 6944-6986 KB, ~1.7 KB a method) and ~3860 Mode=2 ones (jit-bundle-verify-1113: full at 8188 KB)
    g_jitCodeBytes = JitCodeBytes(GetPrivateProfileIntW(L"MonoJit", L"CodeKB", 12288, ini));
    const int capWant = JitMaxMethods(GetPrivateProfileIntW(L"MonoJit", L"MaxMethods", JIT_METH_DEF, ini));
    if (!JitAllocOrFallback(capWant)) { Log("SKIP mono jit: no address space for the region (%lu KB)", (unsigned long)(g_jitCodeBytes >> 10)); return false; }
    C.jitRegionKB = (LONG)(g_jitCodeBytes >> 10), C.jitMethCap = g_jitMethCap;
    // docs/537 §27 [MonoJit] RetTeardown: the block takes the region's first page before any compile (RX from here on)
    if ((g_jitRtOn = GetPrivateProfileIntW(L"MonoJit", L"RetTeardown", 0, ini) != 0)) {
        JitEnt* trap = mode == 2 ? JitAdd((DWORD)(uintptr_t)g_jitRtTrapW) : NULL;  // Mode=2: the verify catch word's ip-table entry
        if (trap) trap->native = NULL, trap->orig = 0, trap->m = NULL;
        if ((mode == 2 && !trap) || !JitRtInstall(g_jitCode, 4096)) g_jitRtOn = false, C.rtdOn = 0;
        else g_jitCodeUsed = 4096, JitProt(g_jitCode, 4096, PAGE_EXECUTE_READ);
    }
    if (mode == 2) g_jitV = (JitV*)VirtualAlloc(NULL, sizeof(JitV) * JIT_VD, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (mode == 2 && !g_jitV) { Log("SKIP mono jit: no memory for the verifier"); return false; }
    InitializeCriticalSection(&g_jitCs);
    JitReadList(ini);
    if (!IlpHook()) { Log("SKIP mono jit: the transform prologue differs (another owner of 0xE643B0)"); return false; }
    if (!SimLoopAdd(JitTick, "mono jit: jitSwitch and the sim thread")) { Log("SKIP mono jit: no Simulate iteration hook"); return false; }
    if (mcChain ? !McVChain(g_jitTableP, JIT_OP, JIT_EA_UNIMPLEMENTED, ent) : !Write(g_jitTableP + JIT_OP, &ent, 4)) { Log("FAIL mono jit: jump-table entry (err %lu)", GetLastError()); return false; }
    if (mode == 2) {
        const int every = GetPrivateProfileIntW(L"MonoJit", L"VerifyEvery", 16, ini);
        g_jitEvery = every > 0 ? (DWORD)every : 1;
        g_jitVerifyOn = 1;
        g_jitRtEvery = g_jitEvery;
        JitAtomic(ini);
    }
    g_jitLazy = GetPrivateProfileIntW(L"MonoJit", L"Direct", 0, ini) != 0;
    g_jitLeafOnly = GetPrivateProfileIntW(L"MonoJit", L"DirectLeaf", 1, ini) != 0;
    g_jitInline = GetPrivateProfileIntW(L"MonoJit", L"Inline", 0, ini);
    g_jitYbInline = GetPrivateProfileIntW(L"MonoJit", L"YbInline", 0, ini) != 0;  // docs/537 §39
    g_jitCallExit = GetPrivateProfileIntW(L"MonoJit", L"CallExit", 0, ini) != 0;  // docs/537 §20 A
    g_jitPureIcalls = g_jitCallExit && JitPureIcallsOk();
    if (g_jitCallExit && !g_jitPureIcalls) Log("jit: CallExit: the Array icall bytes differ, pure icalls stay EA calls");
    g_jitNewVt = GetPrivateProfileIntW(L"MonoJit", L"NewVt", 0, ini) != 0;  // docs/537 §20 B2b (needs Direct=1)
    g_jitLazyRetVt = GetPrivateProfileIntW(L"MonoJit", L"LazyRetVt", 0, ini) != 0;  // docs/537 §35 (needs Direct=1)
    if (g_jitLazyRetVt) Log("jit: LazyRetVt=1: ret.vt returns natively from lazy bodies (docs/537 §35)%s; %d get_Current rows %s", g_jitLazy ? "" : "; inert: Direct=0",
        kJitLrvRowN, JitLrvRowsOn() ? "in force" : "off (need Direct=1, NewVt=1 and VtOps=1)");
    g_jitBc = (JitBoundStats*)&C.bcOn;  // docs/537 §22: BoundCall=1 (needs Direct=1, DirectLeaf=0 for guards), BoundCallMask = kJitBound rows
    if (GetPrivateProfileIntW(L"MonoJit", L"BoundCall", 0, ini)) {
        const unsigned want = (unsigned)GetPrivateProfileIntW(L"MonoJit", L"BoundCallMask", (1 << JIT_BOUND_N) - 1, ini);
        const unsigned on = JitBoundInit(want);
        if (on != want) Log("jit: BoundCall: mask 0x%X asked, 0x%X in force (a row's EA bytes differ, or no such row)", want, on);
    }
    if (GetPrivateProfileIntW(L"MonoJit", L"Time", 0, ini)) {  // docs/handoff/jit-paired-timing.md
        if (mode != 2) Log("jit: Time=1 needs Mode=2 (it times the two verify passes), timing off");
        else if (!JtOn(g_jitMethCap)) Log("jit: Time: no memory for the rows, timing off");
    }
    {  // docs/537 §38: the exit-site table cap, 1-64 MB in 512 KB chunks
        const int mb = (int)GetPrivateProfileIntW(L"MonoJit", L"ExitSiteMaxMB", 16, ini);
        g_jcnChunkCap = (mb < 1 ? 1 : mb > 64 ? 64 : mb) * 2;
    }
    if (GetPrivateProfileIntW(L"MonoJit", L"Count", 0, ini) && JcnOn()) Log("OK   mono jit count: exit sites in %d-entry chunks of %u KB, ExitSiteMaxMB=%d (docs/537 §38)", JCN_CHUNK, (unsigned)(sizeof(JcnSite) * JCN_CHUNK >> 10), g_jcnChunkCap / 2);
    else if (GetPrivateProfileIntW(L"MonoJit", L"Count", 0, ini)) Log("jit: Count: no memory for the tables (%u KB), count mode off", (unsigned)(sizeof(JcnTabs) >> 10));
    const bool fcWant = GetPrivateProfileIntW(L"MonoJit", L"FastCopy", 0, ini) != 0;  // docs/537 §20 C3
    g_jitFastCopy = fcWant && JitFastCopyOk();
    if (fcWant && !g_jitFastCopy) Log("jit: FastCopy: EA's Array.FastCopy bytes differ, it stays an EA call");
    g_jitLdsflda = GetPrivateProfileIntW(L"MonoJit", L"Ldsflda", 0, ini) != 0;  // docs/537 §20 C3
    if (GetPrivateProfileIntW(L"MonoJit", L"CellHash", 0, ini)) {  // D2, docs/537 §30
        if (JitCellHashOn(g_jitCellCap)) Log("OK   mono jit cell hash: CellHash=1, %u slots for %d cells (%u KB heap)", g_jitCellHashMask + 1, g_jitCellCap, (unsigned)((g_jitCellHashMask + 1) * 4 >> 10));
        else Log("jit: CellHash: no memory for the index, linear scan");
    }
    g_jitClauseLazy = GetPrivateProfileIntW(L"MonoJit", L"ClauseLazy", 0, ini) != 0;  // handoff C5, guards docs/537 §24
    g_jitYRows = GetPrivateProfileIntW(L"MonoJit", L"YRows", 0, ini) != 0;  // docs/537 §31 M2
    g_jitYb = GetPrivateProfileIntW(L"MonoJit", L"YieldBodies", 0, ini) != 0;  // docs/537 §36 J9
    g_jitYbc = g_jitYb && GetPrivateProfileIntW(L"MonoJit", L"YieldBodiesClauses", 0, ini) != 0;  // docs/537 §37
    JitYbRowsSet();
    C.jitYbOn = g_jitYb ? 1 : 0, C.jitYbRows = g_jitYb ? g_jitYbRowCnt : 0, g_jitYbRun = true;
    C.jitYbcOn = g_jitYbc ? 1 : 0, C.jitYbcRows = g_jitYbc ? kJitYbcRowN : 0;
    C.clOn = g_jitClauseLazy ? 1 : 0;
    C.jitDirect = g_jitLazy ? (g_jitLeafOnly ? 1 : 2) : 0;
    if (g_jitLazy && GetPrivateProfileIntW(L"MonoJit", L"Trap", 0, ini)) {
        const int every = GetPrivateProfileIntW(L"MonoJit", L"TrapEvery", 1024, ini);
        g_jitTrapEvery = every > 0 ? (DWORD)every : 1;
        if (!(g_jitTrapVeh = AddVectoredExceptionHandler(1, JitTrapVeh))) { Log("SKIP mono jit trap: AddVectoredExceptionHandler (err %lu)", GetLastError()); return false; }
        g_jitTrap = true;
        C.jitTrapOn = 1;
    }
    if (GetPrivateProfileIntW(L"MonoJit", L"Capture", 0, ini)) JitCaptureOn(ini);
    JitFrInstall(ini);  // docs/537 §29
    g_jitMode = mode;
    JitHotInit(ini);  // docs/537 §32: its own line; the OK line stays as it is (queues read it)
    JitCwInit(ini);   // docs/396: its own line too
    if ((g_jitCoreMod = GetPrivateProfileIntW(L"MonoJit", L"CoreModMatch", 0, ini) != 0))  // docs/537 §34: its own line too
        Log("OK   mono jit core-mod match (docs/537 §34): CoreModMatch=1, %d normalized rows + %d YRows, form jn1", g_jitNormRowN, g_jitYNormRowN);
    if (i8Tmpl) Log("OK   mono jit i8 templates (docs/537 §39): I8Tmpl=1, %d templates (ldc.i8 and the i8 compare-and-branches, short and long)", i8Tmpl);
    if (g_jitYbInline) Log("OK   mono jit yield-body inlining (docs/537 §39): YbInline=1, %d keys (GameUtils.IsInstalled, Lot.UpdateDoorPrivacy guard, SimClock.get_CurrentTicks bound, List`1.get_Count with Inline=%d)",
                           (int)(sizeof(kJybKeys) / sizeof(kJybKeys[0])), g_jitInline);
    g_jitPatched = true;
    C.jitSwitch = 1;
    C.jitOn = mode;
    g_ilpPost = JitPostPass;
    Log("OK   mono jit (docs/527): Mode=%d, %d templates (Groups=%d), %d list rows%s, VerifyEvery=%lu, code region %lu KB (CodeKB), %d methods (MaxMethods), Direct=%ld (docs/537), Trap=%d, VtOps=%d, CallExit=%d, NewVt=%d, Count=%d, FastCopy=%d, Ldsflda=%d, BoundCall=0x%lX, ClauseLazy=%d, RetTeardown=%d, FaultRecover=%d, YRows=%d", mode, templates, g_jitGroups, g_jitRowN, g_jitUserN ? " narrowed by List=" : "", g_jitEvery, (unsigned long)(g_jitCodeBytes >> 10), g_jitMethCap, C.jitDirect, g_jitTrap ? 1 : 0, g_jitVtOps ? 1 : 0, g_jitCallExit ? 1 : 0, g_jitNewVt ? 1 : 0, g_jcn ? 1 : 0, g_jitFastCopy ? 1 : 0, g_jitLdsflda ? 1 : 0, (unsigned long)C.bcOn, g_jitClauseLazy ? 1 : 0, g_jitRtOn ? 1 : 0, g_jitFrOn ? 1 : 0, g_jitYRows ? g_jitYRowCnt : 0);
    // its own line: the OK line above stays as it is (queues read its end)
    if (g_jitYb && !g_jitYbc) Log("OK   mono jit yield bodies (docs/537 §36): YieldBodies=1, %d rows; region code only (calls, rets and yield opcodes exit to EA), no clause bodies, never verified", g_jitYbRowCnt);
    if (g_jitYbc) Log("OK   mono jit yield bodies (docs/537 §36, §37): YieldBodies=1, %d rows; region code only (calls, rets and yield opcodes exit to EA), YieldBodiesClauses=1 (%d clause rows: handler bodies stay EA's, runs end at clause boundaries), never verified", g_jitYbRowCnt, kJitYbcRowN);
    if (g_jt) Log("OK   mono jit time (docs/handoff/jit-paired-timing.md): Time=1, VerifyEvery=%lu, Count=%d, %d rows, report every 10 min, after saves and at exit", g_jitEvery, g_jcn ? 1 : 0, g_jtCap);  // a separate line: the OK line above stays as it is
    return true;
}
