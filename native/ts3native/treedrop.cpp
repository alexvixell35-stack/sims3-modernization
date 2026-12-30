// [Clouded] TreeDropDiag (docs/370 §107/§108, default 0): names which EA path drops a world-file tree twin across save and
// reload. Logging only, sim thread, no behaviour change. Steam 1.67 and EA 1.69 (docs/51 §725); retail: SKIP line.
// Sites [verified, Capstone, TS3W 1.67]:
//   W  0xC6F9B4 `call 0x939220` inside the lot object-layer writer 0xC6F520: thiscall(ecx = object service from 0x938b50,
//      frame +0x5C; obj = edi, stream = esi, a3), ret 0xC; the lot is frame +0x58 (edi at 0xC6F531), read by TdWriteThunk. On a false return EA rolls the stream back at 0xC6F9C4 and drops the
//      record silently. Wrapper: calls it, logs a false return (lot, id, vtable, flags), and keeps the per-pass id set of the
//      watched lots (pass start = first element of lot+0x14, end = last element).
//   P  0xC7122A `call 0x939420` (DestroyById, thiscall(svc; idLo, idHi), ret 8), reached only from the placeholder branch at
//      0xC71215 (obj+0x28 bit 0x400000 set by a record whose keys did not resolve). Thunk: eax = the object, ebx = the lot
//      (this of the lot vcall +0x30 at 0xC71231); logs, then jumps to the call's target (rtsites / verify detours stay).
//   L  lot vtable +0x24 slot 0x0106528C (holds EA 0x00C70320 or the [Clouded] Born thunk): chained after ApplyClouded; after
//      the load returns, a watched lot with objects logs its id set against the last writer pass (vanilla reload and our
//      page-in both come through this slot; a clouded skip leaves the vector empty and logs nothing).
// Lines: events (W, P) up to MaxLines (default 64) a session, then counted only; summary lines (save / compare / total) per
// watched lot pass. Lots: [Clouded] TreeDropLots (hex ids, comma separated, max 4; empty = the two docs/370 §107 lots).
// Version 2 (docs/370 §119): who drops a watched object after the load slot. [Clouded] TreeDropIds (hex, max 4; empty = the
// two §107 trees). Sites [verified, Capstone, TS3W 1.67]:
//   B  0x94F08B in the script pending-list drain 0x94EF80: eax:edx = host vtable 0x108B690 slot +0xEC (0xD7EC50, invokes
//      managed LoadSaveManager.BindLoadedObject, handle host+0x1624) for the entry esi = {idLo, idHi, index, stackIdx},
//      edi = the object; 0 = bind failed (saved script object null) and EA sets obj+0x28 |= 0x400000 at 0x94F0CB. 7 bytes
//      `or eax,edx; je 0x94F0CB; mov eax,[esi+0xC]` -> jmp TdBindThunk + 2 nop; the thunk replays them. Logs every fail and
//      every watched id.
//   D  every direct `call 0x939420` (DestroyById; 18 sites, 0xC7122A through the placeholder thunk): a watched id logs the
//      call site, the object's flags (FindById 0x939560) and up to 6 return addresses found on the stack.
// Version 3 (docs/370 §120): the save-time SpeedTree merge, and the drain's save-load skip. Sites [verified, Capstone, TS3W 1.67]:
//   M  0x95EFB6 in the tree merge 0x95EC10 (lot imposter build 0xACB8A0 -> 0xC6DE80(lot, 1, 1, 0, 0)): per group of trees
//      with the same model key (tree component +0x10..+0x1F) and cell, member 0 (ebx) is kept and members 1..n (edi) are
//      merged into it (0x95C810) and destroyed through the lot vcall +0x3C (0xACE060 -> 0xC70150 -> 0x939420). 8 bytes
//      `mov eax,[eax+0x3C]; push 1; push edx; call eax` -> `push 1; push edx; call TdMergeThunk`; the thunk logs and records
//      (lot, removed, kept), then jumps to [eax+0x3C] with the same stack. The census reads the records (icall TreeMerge).
//   S  0x94EFEE `jne 0x94F10C` in the drain 0x94EF80: taken when host vt+0x3C (0xD7CF90: host+0xA20 != 0) says a saved
//      game's script state is loading, so the bind loop at 0x94F030 does not run. The jump goes through a thunk that logs
//      the queue size and every watched id in the queue (id, index), then continues at 0x94F10C.
// the merge records live outside the Steam-only block: the icall table (clouded.cpp) names TdIcMerge on every build
static const int kTdMergeMax = 256;
struct TdMerge { unsigned __int64 lot, removed, kept; };  // not ClU64: that typedef is Steam-only (the retail build failed here)
static TdMerge g_tdMerge[kTdMergeMax];
static volatile LONG g_tdMergeN;
static DWORD __cdecl TdIcMerge(int i, int what) {  // i < 0: count; what 0/1 removed lo/hi, 2/3 kept lo/hi, 4/5 lot lo/hi
    const LONG n = g_tdMergeN < kTdMergeMax ? g_tdMergeN : kTdMergeMax;
    if (i < 0) return (DWORD)n;
    if (i >= n || what < 0 || what > 5) return 0;
    const unsigned __int64 v = what < 2 ? g_tdMerge[i].removed : what < 4 ? g_tdMerge[i].kept : g_tdMerge[i].lot;
    return (what & 1) ? (DWORD)(v >> 32) : (DWORD)v;
}
static void TdAddMerge(unsigned __int64 lot, unsigned __int64 removed, unsigned __int64 kept) {  // sim thread only (the save), so no lock
    if (g_tdMergeN >= kTdMergeMax) return;
    g_tdMerge[g_tdMergeN].lot = lot, g_tdMerge[g_tdMergeN].removed = removed, g_tdMerge[g_tdMergeN].kept = kept;
    InterlockedIncrement(&g_tdMergeN);
}
#ifndef TS3A_RETAIL
struct Ts3nTreeDrop { LONG version, on, saveFails, placeholders, linesDropped, passes, compares, differs, binds, bindFails, watchedEvents, destroySites, merges, bindSkips, countSaves, countReloads, countDiffers; };
extern "C" __declspec(dllexport) Ts3nTreeDrop ts3native_treedrop = {4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0};

static const DWORD TD_WRITE_SITE = TS3A(0x00C6F9B4), TD_WRITE_FN = TS3A(0x00939220);
static const DWORD TD_PH_SITE = TS3A(0x00C7122A), TD_DESTROY_FN = TS3A(0x00939420);
static const DWORD TD_LOT_VT = TS3A(0x01065268);  // plain lot vtable (clouded.cpp CL_SLOT = +0x24)
static const int kTdLotMax = 4, kTdIdMax = 2048, kTdListMax = 8;
static const ClU64 kTdDefaultLots[2] = {0xF59000345CBEA780ull, 0xF5900033449658C0ull};

struct TdLot { ClU64 id; int n, cur; bool saved, inPass; int fails; ClU64 ids[kTdIdMax], pass[kTdIdMax]; };
static TdLot g_tdLot[kTdLotMax];
static int g_tdLotN;
static LONG g_tdMaxLines = 64, g_tdLines;
static DWORD g_tdPrevLoad;  // the slot's value before ours

// "0xA,0xB" -> ids; returns the count, -1 on a bad token or more than `max` ids (nothing used then)
static int TdParseLots(const wchar_t* s, ClU64* out, int max) {
    int n = 0;
    while (*s) {
        while (*s == L' ' || *s == L',' || *s == L'\t') s++;
        if (!*s) break;
        if (s[0] != L'0' || (s[1] != L'x' && s[1] != L'X')) return -1;
        s += 2;
        ClU64 v = 0;
        int d = 0;
        for (; iswxdigit(*s); s++, d++) v = v * 16 + (ClU64)(iswdigit(*s) ? *s - L'0' : (towlower(*s) - L'a' + 10));
        if (d < 1 || d > 16 || (*s && *s != L',' && *s != L' ' && *s != L'\t') || n >= max) return -1;
        out[n++] = v;
    }
    return n;
}

// saved vs loaded (both unsorted): ids missing after the reload / extra after the reload; returns missing + extra
static int TdDiff(const ClU64* saved, int ns, const ClU64* loaded, int nl, ClU64* miss, int* nm, ClU64* extra, int* ne) {
    *nm = *ne = 0;
    for (int i = 0; i < ns; i++) {
        bool f = false;
        for (int j = 0; j < nl && !f; j++) f = loaded[j] == saved[i];
        if (!f) miss[(*nm)++] = saved[i];
    }
    for (int j = 0; j < nl; j++) {
        bool f = false;
        for (int i = 0; i < ns && !f; i++) f = saved[i] == loaded[j];
        if (!f) extra[(*ne)++] = loaded[j];
    }
    return *nm + *ne;
}

// one event line (selftested): kind "save-fail" (W) or "placeholder-destroy" (P)
static void TdFmtEvent(char* out, size_t n, const char* kind, LONG nr, ClU64 lot, ClU64 id, DWORD vt, DWORD flags) {
    _snprintf_s(out, n, _TRUNCATE, "treedrop: %s #%ld lot=0x%016I64X id=0x%016I64X vt=0x%08X flags=0x%08X", kind, nr, lot, id, vt, flags);
}
// "a,b,c (+n more)" of up to kTdListMax ids, "-" when empty
static void TdFmtIds(char* out, size_t n, const ClU64* ids, int c) {
    size_t w = 0;
    out[0] = 0;
    if (!c) { strcpy_s(out, n, "-"); return; }
    for (int i = 0; i < c && i < kTdListMax && w < n; i++) {
        const int r = _snprintf_s(out + w, n - w, _TRUNCATE, "%s0x%016I64X", i ? "," : "", ids[i]);
        w = r < 0 ? n : w + (size_t)r;
    }
    if (c > kTdListMax && w < n) _snprintf_s(out + w, n - w, _TRUNCATE, " (+%d more)", c - kTdListMax);
}
static void TdFmtCompare(char* out, size_t n, ClU64 lot, int saved, int loaded, const ClU64* miss, int nm, const ClU64* extra, int ne) {
    char a[256], b[256];
    TdFmtIds(a, sizeof a, miss, nm), TdFmtIds(b, sizeof b, extra, ne);
    _snprintf_s(out, n, _TRUNCATE, "treedrop: compare lot=0x%016I64X saved=%d loaded=%d missing=%d extra=%d %s missing-ids %s extra-ids %s", lot,
                saved, loaded, nm, ne, nm || ne ? "differs" : "equal", a, b);
}

static TdLot* TdWatched(ClU64 id) {
    for (int i = 0; i < g_tdLotN; i++)
        if (g_tdLot[i].id == id) return &g_tdLot[i];
    return NULL;
}
static ClU64 TdId(DWORD o) { return o ? ((ClU64)CL_RD(o + 0xC) << 32) | CL_RD(o + 8) : 0; }
static bool g_tdFull;  // TreeDropDiag=1 (all of v1..v3); false = TreeCountLog only
static bool TdLine() {
    if (InterlockedIncrement(&g_tdLines) <= g_tdMaxLines) return true;
    InterlockedIncrement(&ts3native_treedrop.linesDropped);
    return false;
}
static void TdTotal(const char* when) {
    const Ts3nTreeDrop& k = ts3native_treedrop;
    Log("treedrop: total when=%s save-fails=%ld placeholder-destroys=%ld lines-dropped=%ld passes=%ld compares=%ld differs=%ld", when, k.saveFails,
        k.placeholders, k.linesDropped, k.passes, k.compares, k.differs);
}

// ecx of 0x939220 is the object service (0x938b50's return, frame +0x5C), not the lot: the lot is frame +0x58, stored at
// 0xC6F531 (V-691-1 corrected, docs/370 §109). TdWriteThunk takes it from the caller's frame: [esp+0x68] at the call.
static DWORD g_tdWriteLot, g_tdWriteFn = TD_WRITE_FN;
typedef bool(__fastcall* TdWriteFn)(void* svc, void* edx, void* obj, void* stream, DWORD a3);
static bool __fastcall TdWrite(void* svcP, void*, void* objP, void* stream, DWORD a3) {
    const bool r = ((TdWriteFn)(uintptr_t)g_tdWriteFn)(svcP, NULL, objP, stream, a3);
    const DWORD lot = g_tdWriteLot, obj = (DWORD)(uintptr_t)objP;
    __try {
        const ClU64 lotId = lot ? ((ClU64)CL_RD(lot + 0x4C) << 32) | CL_RD(lot + 0x48) : 0;
        const ClU64 id = TdId(obj);
        if (!r) {
            const LONG nr = InterlockedIncrement(&ts3native_treedrop.saveFails);
            if (TdLine()) {
                char line[256];
                TdFmtEvent(line, sizeof line, "save-fail", nr, lotId, id, obj ? CL_RD(obj) : 0, obj ? CL_RD(obj + 0x28) : 0);
                Log("%s", line);
            }
        }
        TdLot* w = TdWatched(lotId);
        const DWORD b = CL_RD(lot + 0x14), e = CL_RD(lot + 0x18);
        if (!w || !b || e <= b) return r;
        if (CL_RD(b) == obj) w->inPass = true, w->cur = 0, w->fails = 0;  // the writer's first record of this lot
        if (!w->inPass) return r;
        if (r && w->cur < kTdIdMax) w->pass[w->cur++] = id;
        if (!r) w->fails++;
        if (CL_RD(e - 4) == obj) {  // its last record: the pass is the lot's saved set
            memcpy(w->ids, w->pass, (size_t)w->cur * sizeof(ClU64));
            w->n = w->cur, w->saved = true, w->inPass = false;
            InterlockedIncrement(&ts3native_treedrop.passes);
            const DWORD wm = ClWorld();
            Log("treedrop: save lot=0x%016I64X objects=%d written=%d failed=%d saving=%d", lotId, (int)((e - b) / 4), w->n, w->fails,
                wm && Readable((const void*)(uintptr_t)wm, 0x48) ? CL_RB(wm + 0x45) : -1);
            TdTotal("save");
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
    return r;
}
// at 0xC6F9B4: stack = ret, obj, stream, a3, then the writer's frame base (3 pushes + ret = 0x10), lot at base +0x58
static __declspec(naked) void TdWriteThunk() {
    __asm {
        mov eax, dword ptr [esp + 0x68]
        mov g_tdWriteLot, eax
        jmp TdWrite
    }
}

static void __cdecl TdOnPlaceholder(DWORD obj, DWORD lot) {
    __try {
        const LONG nr = InterlockedIncrement(&ts3native_treedrop.placeholders);
        if (!TdLine()) return;
        const ClU64 lotId = lot && CL_RD(lot) == TD_LOT_VT ? ((ClU64)CL_RD(lot + 0x4C) << 32) | CL_RD(lot + 0x48) : 0;
        char line[256];
        TdFmtEvent(line, sizeof line, "placeholder-destroy", nr, lotId, TdId(obj), obj ? CL_RD(obj) : 0, obj ? CL_RD(obj + 0x28) : 0);
        Log("%s", line);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}
static DWORD g_tdDestroy = TD_DESTROY_FN;  // the placeholder thunk's next hop: EA, or TdDestroyThunk when D is on

// --- version 2: bind result (B) and every DestroyById of a watched id (D) ---
static const DWORD TD_BIND_SITE = TS3A(0x0094F08B), TD_BIND_BACK = TS3A(0x0094F092), TD_BIND_FAIL = TS3A(0x0094F0CB), TD_FIND_FN = TS3A(0x00939560);
static const u8 kTdBindBytes[7] = {0x0B, 0xC2, 0x74, 0x3C, 0x8B, 0x46, 0x0C};
static const DWORD kTdDestroySites[] = {TS3A(0x571AB4), TS3A(0x5816F2), TS3A(0x84CEA4), TS3A(0x939544), TS3A(0xB397B5), TS3A(0xC63EAC), TS3A(0xC63F4D), TS3A(0xC701FB), TS3A(0xCDBDAC),
                                        TS3A(0xD27FA3), TS3A(0xD4C7E1), TS3A(0xD6810C), TS3A(0xD683B7), TS3A(0xD686A0), TS3A(0xD70BAE), TS3A(0xD7BC70), TS3A(0xECBE99)};
static ClU64 g_tdIds[kTdLotMax] = {0x2859003729D21E80ull, 0x285900372A34AA10ull};
static int g_tdIdN = 2;
static DWORD g_tdBindBack = TD_BIND_BACK, g_tdBindFail = TD_BIND_FAIL, g_tdDestroyEa = TD_DESTROY_FN, g_tdFind = TD_FIND_FN;

static bool TdWatchedId(ClU64 id) {
    for (int i = 0; i < g_tdIdN; i++)
        if (g_tdIds[i] == id) return true;
    return false;
}
static void TdFmtBind(char* out, size_t n, LONG nr, ClU64 id, LONG index, LONG stack, bool ok, bool watched) {
    _snprintf_s(out, n, _TRUNCATE, "treedrop: bind #%ld id=0x%016I64X index=%ld stack=%ld result=%s watched=%d", nr, id, index, stack,
                ok ? "ok" : "fail", watched ? 1 : 0);
}
static void __cdecl TdOnBind(DWORD e, DWORD rlo, DWORD rhi) {
    __try {
        const ClU64 id = ((ClU64)CL_RD(e + 4) << 32) | CL_RD(e);
        const bool ok = (rlo | rhi) != 0, watch = TdWatchedId(id);
        const LONG nr = InterlockedIncrement(ok ? &ts3native_treedrop.binds : &ts3native_treedrop.bindFails);
        if (watch) InterlockedIncrement(&ts3native_treedrop.watchedEvents);
        if (ok && !watch) return;
        if (!watch && !TdLine()) return;  // fails of other ids share the line cap; watched ids always log
        char line[256];
        TdFmtBind(line, sizeof line, nr, id, (LONG)CL_RD(e + 8), (LONG)CL_RD(e + 0xC), ok, watch);
        Log("%s", line);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}
static __declspec(naked) void TdBindThunk() {  // at 0x94F08B: eax:edx = bind result, esi = queue entry, edi = object
    __asm {
        pushad
        push edx
        push eax
        push esi
        call TdOnBind
        add esp, 12
        popad
        or eax, edx
        je fail
        mov eax, dword ptr [esi + 0xC]
        jmp dword ptr [g_tdBindBack]
    fail:
        jmp dword ptr [g_tdBindFail]
    }
}

// return addresses on the stack above sp: a code value right after an E8 or FF /2 call (heuristic, EA code has no frames)
static int TdCallers(const DWORD* sp, DWORD* out, int max) {
    int n = 0;
    for (int i = 0; i < 128 && n < max; i++) {
        if (!Readable(sp + i, 4)) break;
        const DWORD v = sp[i];
        if (v < 0x00401000 || v >= TS3A_PICK(0x00F90000u, 0x00FDF000u, 0x00F90000u) || !Readable((const void*)(uintptr_t)(v - 6), 6)) continue;
        const u8* p = (const u8*)(uintptr_t)v;
        if (p[-5] == 0xE8 || (p[-2] == 0xFF && (p[-1] & 0x38) == 0x10) || (p[-3] == 0xFF && (p[-2] & 0x38) == 0x10) ||
            (p[-6] == 0xFF && (p[-5] & 0x38) == 0x10))
            out[n++] = v;
    }
    return n;
}
typedef DWORD(__fastcall* TdFindFn)(DWORD svc, void* edx, DWORD lo, DWORD hi);
static void __cdecl TdOnDestroy(DWORD svc, const DWORD* sp) {  // sp = ret, idLo, idHi of a DestroyById call
    __try {
        const ClU64 id = ((ClU64)sp[2] << 32) | sp[1];
        if (!TdWatchedId(id)) return;
        const LONG nr = InterlockedIncrement(&ts3native_treedrop.watchedEvents);
        const DWORD obj = ((TdFindFn)(uintptr_t)g_tdFind)(svc, NULL, sp[1], sp[2]);
        DWORD c[6];
        const int nc = TdCallers(sp + 3, c, 6);
        char cs[96] = "-";
        for (int i = 0, w = 0; i < nc; i++) {
            const int r = _snprintf_s(cs + w, sizeof cs - w, _TRUNCATE, "%s0x%08X", i ? "," : "", c[i]);
            if (r < 0) break;
            w += r;
        }
        Log("treedrop: destroy #%ld id=0x%016I64X site=0x%08X obj=%s vt=0x%08X flags=0x%08X callers %s", nr, id, sp[0] - 5,
            obj ? "yes" : "no", obj ? CL_RD(obj) : 0, obj ? CL_RD(obj + 0x28) : 0, cs);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}
static __declspec(naked) void TdDestroyThunk() {  // a `call 0x939420` site: ecx = service, stack = ret, idLo, idHi
    __asm {
        pushad
        lea eax, [esp + 32]
        push eax
        push ecx
        call TdOnDestroy
        add esp, 8
        popad
        jmp dword ptr [g_tdDestroyEa]
    }
}
// each site on its own: a site some other module moved is skipped (and named), the rest are hooked
static int TdPatchDestroySites(char* skipped, size_t n) {
    int ok = 0;
    size_t w = 0;
    skipped[0] = 0;
    for (DWORD s : kTdDestroySites) {
        const u8* p = (const u8*)(uintptr_t)s;
        const LONG rel = (LONG)((uintptr_t)TdDestroyThunk - (s + 5));
        if (Readable(p, 5) && p[0] == 0xE8 && (DWORD)(s + 5 + *(const LONG*)(p + 1)) == TD_DESTROY_FN && Write((u8*)p + 1, &rel, 4)) {
            ok++;
            continue;
        }
        const int r = w < n ? _snprintf_s(skipped + w, n - w, _TRUNCATE, " 0x%08X", s) : -1;
        if (r > 0) w += (size_t)r;
    }
    return ok;
}
static bool TdPatchBind() {
    const u8* p = (const u8*)(uintptr_t)TD_BIND_SITE;
    if (!Readable(p, 7) || memcmp(p, kTdBindBytes, 7) != 0) return false;
    u8 j[7] = {0xE9, 0, 0, 0, 0, 0x90, 0x90};
    *(LONG*)(j + 1) = (LONG)((uintptr_t)TdBindThunk - (TD_BIND_SITE + 5));
    return Write((u8*)p, j, 7);
}

// M: the save-time tree merge (docs/370 §120)
static const DWORD TD_MERGE_SITE = TS3A(0x0095EFB6);
static const u8 kTdMergeBytes[8] = {0x8B, 0x40, 0x3C, 0x6A, 0x01, 0x52, 0xFF, 0xD0};
static void TdTreePos(DWORD comp, float* x, float* z) {  // instance 0 of the component's tree data (comp+8 -> +8)
    const DWORD p = CL_RD(CL_RD(comp + 8) + 8);
    *x = *(const float*)(uintptr_t)p, *z = *(const float*)(uintptr_t)(p + 8);
}
// Version 4 (docs/370 §120 verdict, ledger I-703-1): tree instance counts. [Clouded] TreeCountLog (default 1, logging only, no
// gameplay change) hooks site M and the load slot even with TreeDropDiag=0. At each merge (after 0x95C810 appended the removed
// tree) it records the kept tree's instance count (0x95BBE0: (list+0xC - list+8) / 0x50, list = component +8) per (lot, kept);
// after a lot loads, each recorded kept tree on that lot logs its count against the save's. Lines: `treecount: save`, `treecount:
// reload`, and `treecount: load ... tree= count=` for each tree with more than 1 instance on a watched or recorded lot.
static const DWORD TD_TREE_KEY = TS3A(0x011E9290), TD_COMP_FN = TS3A(0x00935770);  // tree component key; Object_GetComponent thiscall(obj; key), ret 4
typedef DWORD(__fastcall* TdCompFn)(DWORD obj, void* edx, DWORD key);
static TdCompFn g_tcComp = (TdCompFn)(uintptr_t)TD_COMP_FN;
static DWORD g_tcKeyAt = TD_TREE_KEY;
static bool g_tcOn;
struct TcRec { ClU64 lot, kept; LONG count; };
static TcRec g_tc[kTdMergeMax];
static int g_tcN;
static LONG TdTreeCount(DWORD comp) {  // 0x95BBE0 without calling it; 0 for no list or a bad range
    const DWORD l = CL_RD(comp + 8);
    if (!l) return 0;
    const DWORD b = CL_RD(l + 8), e = CL_RD(l + 0xC);
    return e > b ? (LONG)((e - b) / 0x50) : 0;
}
static void TcRecord(ClU64 lot, ClU64 kept, LONG count) {  // sim thread (the save); the latest count of a kept tree wins
    for (int i = 0; i < g_tcN; i++)
        if (g_tc[i].lot == lot && g_tc[i].kept == kept) {
            g_tc[i].count = count;
            return;
        }
    if (g_tcN < kTdMergeMax) g_tc[g_tcN].lot = lot, g_tc[g_tcN].kept = kept, g_tc[g_tcN].count = count, g_tcN++;
}
static void TcFmtSave(char* out, size_t n, ClU64 lot, ClU64 kept, LONG count) {
    _snprintf_s(out, n, _TRUNCATE, "treecount: save lot=0x%016I64X kept=0x%016I64X count=%ld", lot, kept, count);
}
static void TcFmtReload(char* out, size_t n, ClU64 lot, ClU64 kept, LONG count, LONG saved) {  // count -1: kept tree not on the lot
    _snprintf_s(out, n, _TRUNCATE, "treecount: reload lot=0x%016I64X kept=0x%016I64X count=%ld save=%ld %s", lot, kept, count, saved,
                count == saved ? "equal" : "differs");
}
static void TcFmtLoad(char* out, size_t n, ClU64 lot, ClU64 tree, LONG count) {
    _snprintf_s(out, n, _TRUNCATE, "treecount: load lot=0x%016I64X tree=0x%016I64X count=%ld", lot, tree, count);
}
static DWORD TcTreeComp(DWORD obj) {
    const DWORD key = CL_RD(g_tcKeyAt);
    return obj && key ? g_tcComp(obj, NULL, key) : 0;
}
static bool TcWatchedOrLine(bool watched) { return watched || TdLine(); }
static void TcAfterLoad(DWORD lot, ClU64 lotId, bool watched) {  // lot vector +0x14/+0x18 is non-empty here
    if (!g_tcOn) return;
    bool recorded = false;
    for (int i = 0; i < g_tcN; i++) recorded = recorded || g_tc[i].lot == lotId;
    if (!watched && !recorded) return;
    const DWORD b = CL_RD(lot + 0x14), e = CL_RD(lot + 0x18);
    char line[200];
    for (DWORD p = b; p < e; p += 4) {
        const DWORD comp = TcTreeComp(CL_RD(p));
        const LONG c = comp ? TdTreeCount(comp) : 0;
        if (c > 1 && TcWatchedOrLine(watched)) TcFmtLoad(line, sizeof line, lotId, TdId(CL_RD(p)), c), Log("%s", line);
    }
    for (int i = 0; i < g_tcN; i++) {
        if (g_tc[i].lot != lotId) continue;
        LONG c = -1;
        for (DWORD p = b; p < e && c < 0; p += 4)
            if (TdId(CL_RD(p)) == g_tc[i].kept) {
                const DWORD comp = TcTreeComp(CL_RD(p));
                c = comp ? TdTreeCount(comp) : 0;
            }
        InterlockedIncrement(&ts3native_treedrop.countReloads);
        if (c != g_tc[i].count) InterlockedIncrement(&ts3native_treedrop.countDiffers);
        TcFmtReload(line, sizeof line, lotId, g_tc[i].kept, c, g_tc[i].count);
        Log("%s", line);
    }
}
static void TdFmtMerge(char* out, size_t n, LONG nr, ClU64 lot, ClU64 kept, ClU64 removed, const DWORD* key, float kx, float kz, float rx, float rz) {
    _snprintf_s(out, n, _TRUNCATE, "treedrop: merge #%ld lot=0x%016I64X kept=0x%016I64X removed=0x%016I64X key=%08X:%08X:%08X%08X kept-pos=%.2f,%.2f removed-pos=%.2f,%.2f",
                nr, lot, kept, removed, key[0], key[1], key[2], key[3], kx, kz, rx, rz);
}
static void __cdecl TdOnMerge(DWORD lot, DWORD keptComp, DWORD remComp) {
    __try {
        const ClU64 lotId = ((ClU64)CL_RD(lot + 0x4C) << 32) | CL_RD(lot + 0x48);
        const ClU64 kept = TdId(CL_RD(keptComp + 4)), removed = TdId(CL_RD(remComp + 4));
        TdAddMerge(lotId, removed, kept);
        if (g_tcOn) {
            const LONG c = TdTreeCount(keptComp);
            TcRecord(lotId, kept, c);
            InterlockedIncrement(&ts3native_treedrop.countSaves);
            if (TcWatchedOrLine(TdWatched(lotId) != NULL)) {
                char cl[160];
                TcFmtSave(cl, sizeof cl, lotId, kept, c);
                Log("%s", cl);
            }
        }
        const LONG nr = InterlockedIncrement(&ts3native_treedrop.merges);
        if (!TdWatched(lotId) && !TdWatchedId(removed) && !TdLine()) return;  // watched lots and ids always log
        DWORD key[4];
        for (int i = 0; i < 4; i++) key[i] = CL_RD(remComp + 0x10 + 4 * i);
        float kx = 0, kz = 0, rx = 0, rz = 0;
        TdTreePos(keptComp, &kx, &kz);
        TdTreePos(remComp, &rx, &rz);
        char line[256];
        TdFmtMerge(line, sizeof line, nr, lotId, kept, removed, key, kx, kz, rx, rz);
        Log("%s", line);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}
static __declspec(naked) void TdMergeThunk() {  // eax = lot vtable, ecx = lot, ebx = kept component, edi = removed component
    __asm {
        pushad
        push edi
        push ebx
        push ecx
        call TdOnMerge
        add esp, 12
        popad
        jmp dword ptr [eax + 0x3C]
    }
}
static bool TdPatchMerge() {
    const u8* p = (const u8*)(uintptr_t)TD_MERGE_SITE;
    if (!Readable(p, 8) || memcmp(p, kTdMergeBytes, 8) != 0) return false;
    u8 j[8] = {0x6A, 0x01, 0x52, 0xE8, 0, 0, 0, 0};
    *(LONG*)(j + 4) = (LONG)((uintptr_t)TdMergeThunk - (TD_MERGE_SITE + 8));
    return Write((u8*)p, j, 8);
}

// S: the drain's save-load skip (docs/370 §120)
static const DWORD TD_SKIP_SITE = TS3A(0x0094EFEE), TD_SKIP_TO = TS3A(0x0094F10C);
static DWORD g_tdSkipTo = TD_SKIP_TO;
static void __cdecl TdOnBindSkip(DWORD drain) {
    __try {
        const DWORD b = CL_RD(drain + 0x18), e = CL_RD(drain + 0x1C);
        const LONG q = e > b ? (LONG)((e - b) >> 4) : 0, nr = InterlockedIncrement(&ts3native_treedrop.bindSkips);
        int w = 0;
        for (DWORD p = b; q <= 100000 && p < e; p += 16) {  // a torn vector (q huge) is not walked
            const ClU64 id = ((ClU64)CL_RD(p + 4) << 32) | CL_RD(p);
            if (!TdWatchedId(id)) continue;
            w++;
            Log("treedrop: bind-skip #%ld queued id=0x%016I64X index=%ld stack=%ld", nr, id, (LONG)CL_RD(p + 8), (LONG)CL_RD(p + 0xC));
        }
        if (q > 0 && (w > 0 || TdLine())) Log("treedrop: bind-skip #%ld queued=%ld watched=%d (host+0xA20 set: the drain's bind loop does not run)", nr, q, w);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}
static __declspec(naked) void TdBindSkipThunk() {  // ebx = the drain
    __asm {
        pushad
        push ebx
        call TdOnBindSkip
        add esp, 4
        popad
        jmp dword ptr [g_tdSkipTo]
    }
}
static bool TdPatchBindSkip() {
    const u8* p = (const u8*)(uintptr_t)TD_SKIP_SITE;
    if (!Readable(p, 6) || p[0] != 0x0F || p[1] != 0x85 || (DWORD)(TD_SKIP_SITE + 6 + *(const LONG*)(p + 2)) != TD_SKIP_TO) return false;
    const LONG rel = (LONG)((uintptr_t)TdBindSkipThunk - (TD_SKIP_SITE + 6));
    return Write((u8*)p + 2, &rel, 4);
}

static __declspec(naked) void TdPlaceholderThunk() {  // at 0xC7122A: eax = object, ebx = lot, stack = ret, idLo, idHi
    __asm {
        pushad
        push ebx
        push eax
        call TdOnPlaceholder
        add esp, 8
        popad
        jmp dword ptr [g_tdDestroy]
    }
}

static void TdAfterLoad(DWORD lot) {
    __try {
        const ClU64 lotId = ((ClU64)CL_RD(lot + 0x4C) << 32) | CL_RD(lot + 0x48);
        TdLot* w = TdWatched(lotId);
        const DWORD b = CL_RD(lot + 0x14), e = CL_RD(lot + 0x18);
        if (!b || e <= b) return;  // skipped (clouded): nothing loaded
        TcAfterLoad(lot, lotId, w != NULL);
        if (!w || !g_tdFull) return;  // not watched, or count log only
        static ClU64 now[kTdIdMax], miss[kTdIdMax], extra[kTdIdMax];
        int nl = 0;
        for (DWORD p = b; p < e && nl < kTdIdMax; p += 4) now[nl++] = TdId(CL_RD(p));
        if (!w->saved) {
            Log("treedrop: load lot=0x%016I64X objects=%d (no writer pass yet)", lotId, nl);
            return;
        }
        int nm, ne;
        InterlockedIncrement(&ts3native_treedrop.compares);
        if (TdDiff(w->ids, w->n, now, nl, miss, &nm, extra, &ne)) InterlockedIncrement(&ts3native_treedrop.differs);
        char line[1024];
        TdFmtCompare(line, sizeof line, lotId, w->n, nl, miss, nm, extra, ne);
        Log("%s", line);
        TdTotal("load");
    } __except (EXCEPTION_EXECUTE_HANDLER) {
    }
}
static DWORD __fastcall TdLoad(ClP lot, ClP, DWORD ctx, DWORD table, DWORD set, u8* flag) {
    const DWORD r = CL_T4(g_tdPrevLoad, lot, ctx, table, set, flag);
    TdAfterLoad((DWORD)(uintptr_t)lot);
    return r;
}

static const CallSite kTdWriteSite[] = {{TD_WRITE_SITE, TD_WRITE_FN, (void*)TdWriteThunk}};
static const CallSite kTdPhSite[] = {{TD_PH_SITE, TD_DESTROY_FN, (void*)TdPlaceholderThunk}};

static bool ApplyTreeDropDiag(const wchar_t* ini) {  // after ApplyClouded (the load slot may hold its thunk)
    const bool full = GetPrivateProfileIntW(L"Clouded", L"TreeDropDiag", 0, ini) == 1;
    g_tcOn = GetPrivateProfileIntW(L"Clouded", L"TreeCountLog", 1, ini) == 1;  // v4, logging only: default on (I-703-1)
    if (!full && !g_tcOn) return false;
    g_tdFull = full;
    g_tdMaxLines = Clamp(GetPrivateProfileIntW(L"Clouded", L"TreeDropMaxLines", 64, ini), 0, 10000);
    wchar_t lots[256] = L"";
    GetPrivateProfileStringW(L"Clouded", L"TreeDropLots", L"", lots, 256, ini);
    ClU64 ids[kTdLotMax];
    int n = TdParseLots(lots, ids, kTdLotMax);
    if (n < 0) Log("treedrop: TreeDropLots \"%S\" not a list of up to %d hex ids: the two docs/370 §107 lots", lots, kTdLotMax);  // log-path: ok [Clouded] TreeDropLots ini value (hex ids)
    if (n <= 0) n = 2, ids[0] = kTdDefaultLots[0], ids[1] = kTdDefaultLots[1];
    g_tdLotN = n;
    for (int i = 0; i < n; i++) g_tdLot[i].id = ids[i];
    bool w = false, p = false, b = false, sk = false;
    int nd = 0;
    if (full) {
        w = PatchCalls("treedrop: save writer fail (0x939220 at 0xC6F9B4)", kTdWriteSite, 1);
        p = PatchCalls("treedrop: placeholder destroy (0x939420 at 0xC7122A)", kTdPhSite, 1);
        wchar_t wids[256] = L"";
        GetPrivateProfileStringW(L"Clouded", L"TreeDropIds", L"", wids, 256, ini);
        ClU64 tids[kTdLotMax];
        const int ni = TdParseLots(wids, tids, kTdLotMax);
        if (ni < 0) Log("treedrop: TreeDropIds \"%S\" not a list of up to %d hex ids: the two docs/370 §107 trees", wids, kTdLotMax);  // log-path: ok [Clouded] TreeDropIds ini value (hex ids)
        if (ni > 0) g_tdIdN = ni, memcpy(g_tdIds, tids, (size_t)ni * sizeof(ClU64));
        b = TdPatchBind(), sk = TdPatchBindSkip();
    }
    const bool m = TdPatchMerge();
    if (full) {
        Log("%s treedrop: v3 tree merge (0x95EFB6 in 0x95EC10) %s; bind skip (0x94EFEE) %s", m && sk ? "OK  " : "SKIP",
            m ? "hooked" : "bytes differ, not hooked", sk ? "hooked" : "bytes differ, not hooked");
        char skipped[200];
        nd = TdPatchDestroySites(skipped, sizeof skipped);
        ts3native_treedrop.destroySites = nd;
        if (p && nd) g_tdDestroy = (DWORD)(uintptr_t)TdDestroyThunk;  // 0xC7122A logs its placeholder line, then the destroy line
        char idsA[160];
        TdFmtIds(idsA, sizeof idsA, g_tdIds, g_tdIdN);
        Log("%s treedrop: v2 ids %s; bind result (0x94F08B in 0x94EF80) %s; DestroyById call sites %d/%d%s%s", b && nd == 17 ? "OK  " : "SKIP",
            idsA, b ? "hooked" : "bytes differ, not hooked", nd + (p ? 1 : 0), 18, skipped[0] ? " skipped" : "", skipped);
    }
    const DWORD cur = Readable((const void*)(uintptr_t)CL_SLOT, 4) ? CL_RD(CL_SLOT) : 0;
    const char* why = cur != CL_EA_LOAD && cur != (DWORD)(uintptr_t)ClThunk ? "slot holds another module's function" : NULL;
    if (!why) g_tdPrevLoad = cur, why = ClSwap(CL_SLOT, cur, (DWORD)(uintptr_t)TdLoad);
    ts3native_treedrop.on = (w ? 1 : 0) | (p ? 2 : 0) | (why ? 0 : 4) | (b ? 8 : 0) | (nd ? 16 : 0) | (m ? 32 : 0) | (sk ? 64 : 0) | (g_tcOn ? 128 : 0);
    char lotsA[160];
    TdFmtIds(lotsA, sizeof lotsA, ids, n);
    if (g_tcOn)
        Log("%s treedrop: v4 TreeCountLog=1 tree merge %s, load slot %s", m && !why ? "OK  " : "SKIP", m ? "hooked" : "bytes differ, not hooked",
            why ? why : "chained");
    Log("%s treedrop: diag version %ld TreeDropDiag=%d sites=%ld lots %s MaxLines %ld; load slot 0x%08X %s", (!full || (w && p)) && !why ? "OK  " : "SKIP",
        ts3native_treedrop.version, full ? 1 : 0, ts3native_treedrop.on, lotsA, g_tdMaxLines, CL_SLOT,
        why ? why : cur == CL_EA_LOAD ? "chained to EA" : "chained to clouded born");
    return full;  // TreeCountLog alone does not keep the log open for players
}
#else
extern const void* const kTdRetailKeep[] = {(const void*)TdIcMerge, (const void*)TdAddMerge};  // retail: no caller (C4505 /WX)
static bool ApplyTreeDropDiag(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"Clouded", L"TreeDropDiag", 0, ini) == 1) Log("SKIP treedrop: compiled out on retail 1.67 (no rows for this build)");
    return false;
}
#endif
