// ---- record skip (docs/370 §57, [Clouded] RecordSkip=1, default 0; needs [Clouded] Born=1) ----
// Included by clouded.cpp after the §56 keep gate. Per-object load / unload on world-file loads.
//
// Index: one row per object record of a lot's object layer: [start, start+len) measured by EA's own reader at the create site
// (start = tell before the u64 id, end = tell after ObjectService_CreateFromStream 0x939B60 returns) plus a 64-bit FNV-1a hash of
// those bytes (read back once per record during the measuring load). Records of a lot are contiguous (record i ends where i+1
// starts) or the lot gets no rows. Written once per world file to lw\clouded\record-index-<world key>-<hash>.bin, <hash> = the
// hash over every lot's record bytes; header carries the world file's size and time. A changed world file (size / time) is a
// new measuring load. Each seek is checked again on the record itself: its start must equal the row's start and its bytes must
// hash to the row's hash, else the reader is put back on the record and EA creates it (vanilla).
//
// Skip at load: lw\clouded\recskip\<world key>.txt ("# <world size> <world time>", "s <lot> <obj>" lines, written through
// RkPick) names the records not to create. Only on a world load from a .world file (never a save load: the save's script
// stream would orphan, docs/370 §51.4), community lots (type 1) that are not the active lot, lots not born whole.
// The gate seeks over the record and returns 0 with the missing-object report byte cleared (no placeholder, no message).
//
// Page-in of a subset: the lot's layer loads again from the world file (ClLayerRun, as the born page-in) with the gate in mode
// 2: a wanted id that is not live is created; every other record is seeked over (rows checked as above). A record without a
// checked row cannot be stepped over; the page-in refuses before it starts when any record of the lot has no row.
// Page-out: ts3fixes destroys the object (managed teardown) after its exemptions and reports it with RkOut; it is then paged
// back in like a skipped record. Saves: ClSavePre pages every skipped / paged-out record back in first (docs/370 §51.4 option a),
// so a save never misses one.
static const int RK_ROWS = 65536, RK_LOTS = 2048, RK_PICK = 4096, RK_VERSION = 1;
struct RkRow { ClU64 lot, obj, hash; DWORD start, len; };
struct RkKey { ClU64 lot, obj; };
static RkRow g_rkRow[RK_ROWS];
static int g_rkRowN;
static RkKey g_rkPick[RK_PICK];  // the skip list of the world file (also what RkPick writes)
static int g_rkPickN;
static RkKey g_rkOut[RK_PICK];   // records not live now (skipped at load, or paged out)
static int g_rkOutN;
static RkKey g_rkWant[RK_PICK];  // page-in in flight
static int g_rkWantN;
static DWORD g_rkMade[4096];  // objects the subset page-in created (mode 2)
static int g_rkMadeN;
static bool g_rkOn;              // [Clouded] RecordSkip=1 and the create gate patched
static ClU64 g_rkLot;            // the lot whose layer runs now
static bool g_rkSkipOk;          // this lot may skip: community, not the active lot (set per lot by RkWorldLot)
static bool g_rkMeasure;         // no index for this world file yet: rows are being taken
static bool g_rkBad;             // this lot's rows are unusable (gap, overflow, read fault)
static int g_rkLotFirst;         // first row of g_rkLot in this measuring load
static DWORD g_rkNext;           // measuring: where the next record must start
static ClU64 g_rkSize, g_rkTime; // the world file the rows / pick list belong to
static wchar_t g_rkFor[MAX_PATH];
static volatile LONG g_rkMeasured, g_rkSkipped, g_rkPagedIn, g_rkSeeked, g_rkRefused, g_rkMismatch, g_rkSavePageIns;

static ClU64 RkFnv(ClU64 h, const u8* p, DWORD n) {
    for (DWORD i = 0; i < n; i++) h = (h ^ p[i]) * 0x100000001B3ull;
    return h;
}
static const ClU64 RK_FNV0 = 0xCBF29CE484222325ull;
static bool RkHas(const RkKey* a, int n, ClU64 lot, ClU64 obj) {
    for (int i = 0; i < n; i++)
        if (a[i].obj == obj && a[i].lot == lot) return true;
    return false;
}
static int RkDrop(RkKey* a, int n, ClU64 lot, ClU64 obj) {  // returns the new count
    for (int i = 0; i < n; i++)
        if (a[i].obj == obj && a[i].lot == lot) return a[i] = a[n - 1], n - 1;
    return n;
}
static ClPairIx g_rkIx;  // docs/389 N1 (d): (lot, obj) -> row
static DWORD g_rkGen;    // bumped at every g_rkRow rewrite that can keep the count (index load, lot rows dropped, quit)
static const RkRow* RkFind(ClU64 lot, ClU64 obj) {
    const int i = ClPairFind(g_rkIx, g_rkRow, g_rkRowN, g_rkGen, lot, obj);
    return i < 0 ? NULL : &g_rkRow[i];
}
static int RkLotRows(ClU64 lot) {
    int n = 0;
    for (int i = 0; i < g_rkRowN; i++) n += g_rkRow[i].lot == lot;
    return n;
}
// The gate's choice for one record. Pure: selftest.
// mode 1: picked + row ok -> 1 seek (skip at load); else 0 EA. mode 2: wanted and not live -> 0 EA (create);
// live, or not wanted -> 1 seek when the row is ok, else 2 (cannot step over: twin path, EA with id 0 + flag).
static int RkAct(int mode, bool picked, bool wanted, bool live, bool rowOk) {
    if (mode == 1) return picked && rowOk ? 1 : 0;
    if (mode == 2) return wanted && !live ? 0 : rowOk ? 1 : 2;
    return 0;
}
// Index file: "RSX1" u32 version u64 world size u64 world time u32 rows, rows as RkRow. Pure parse: selftest.
static int RkParseIndex(const u8* p, DWORD n, ClU64 size, ClU64 time, RkRow* out, int cap) {
    if (!p || n < 28 || memcmp(p, "RSX1", 4) || *(const DWORD*)(p + 4) != RK_VERSION) return -1;
    if (*(const ClU64*)(p + 8) != size || *(const ClU64*)(p + 16) != time) return -2;
    const DWORD rows = *(const DWORD*)(p + 24);
    if (rows > (DWORD)cap || 28 + (ClU64)rows * sizeof(RkRow) != n) return -3;
    memcpy(out, p + 28, rows * sizeof(RkRow));
    return (int)rows;
}
static DWORD RkFormatIndex(u8* out, DWORD cap, ClU64 size, ClU64 time, const RkRow* rows, int n) {
    const DWORD need = 28 + (DWORD)n * sizeof(RkRow);
    if (need > cap) return 0;
    memcpy(out, "RSX1", 4), *(DWORD*)(out + 4) = RK_VERSION, *(ClU64*)(out + 8) = size, *(ClU64*)(out + 16) = time, *(DWORD*)(out + 24) = (DWORD)n;
    memcpy(out + 28, rows, n * sizeof(RkRow));
    return need;
}
static ClU64 RkIndexHash(const RkRow* rows, int n) {
    ClU64 h = RK_FNV0;
    for (int i = 0; i < n; i++) h = RkFnv(h, (const u8*)&rows[i].hash, 8);
    return h;
}
// pick list: "# <size hex> <time hex>" then "s <lot hex> <obj hex>"; -1 header mismatch. Pure: selftest.
static int RkParsePick(const char* p, size_t n, ClU64 size, ClU64 time, RkKey* out, int cap) {
    ClU64 s = 0, t = 0;
    if (!p || n < 2 || sscanf_s(p, "# %I64x %I64x", &s, &t) != 2 || s != size || t != time) return -1;
    int k = 0;
    char line[96];
    for (size_t i = 0; i < n && k < cap;) {
        size_t j = 0;
        while (i < n && p[i] != '\n') {
            if (j + 1 < sizeof line) line[j++] = p[i];
            i++;
        }
        i++, line[j] = 0;
        ClU64 lot = 0, obj = 0;
        if (line[0] != 's' || sscanf_s(line + 1, "%I64x %I64x", &lot, &obj) != 2 || !lot || !obj) continue;
        out[k].lot = lot, out[k].obj = obj, k++;
    }
    return k;
}

// ---- the create-site half (sim thread, inside a lot's layer load) ----
// 0xC71067 args [verified, docs/51 V-660-36..33]: a1 = the stream context (stream at ctx+8, the same one the loop reads the
// u64 id from, so tell - 8 = record start), a10 = the missing-object report byte (preset 1; a 0 return with it 0 is a clean
// continue: nothing pushed, index++). Tell 0x7D8240 (thiscall ctx) -> int, seek 0x7D8260 (thiscall ctx, pos, origin 0 =
// absolute), read = ctx+8 vtable +0x30 (thiscall buf, n) -> bytes read. Only a non-zero create return read the record to its end
// (EA's live-id and error returns stop early): a 0 return while measuring marks the lot's rows unusable.
static const DWORD RK_TELL = TS3A(0x007D8240), RK_SEEK = TS3A(0x007D8260), RK_FIND = TS3A(0x00939560);
static int RkTell(DWORD ctx) { return (int)CL_T0(RK_TELL, ctx); }
static void RkSeek(DWORD ctx, int pos) { CL_T2(RK_SEEK, ctx, pos, 0); }
static bool RkHashAt(DWORD ctx, DWORD start, DWORD len, ClU64* h) {  // reads [start, start+len); leaves the reader at the end
    static u8 buf[4096];
    const DWORD st = CL_RD(ctx + 8);
    if (!st) return false;
    RkSeek(ctx, (int)start);
    ClU64 x = RK_FNV0;
    for (DWORD done = 0; done < len;) {
        const DWORD want = len - done < sizeof buf ? len - done : (DWORD)sizeof buf;
        if (CL_T2(CL_VT(st, 0x30), st, buf, want) != want) return false;
        x = RkFnv(x, buf, want), done += want;
    }
    return *h = x, true;
}
// the record at the reader (tell = start + 8) matches its row: same start, same bytes. Leaves the reader at the record's end
// when it matches, back at start + 8 when not.
static bool RkRowOk(DWORD ctx, const RkRow* row, int start) {
    if (!row || (DWORD)start != row->start || row->len < 8) return false;
    ClU64 h = 0;
    if (RkHashAt(ctx, row->start, row->len, &h) && h == row->hash) return true;
    InterlockedIncrement(&g_rkMismatch);
    RkSeek(ctx, start + 8);
    return false;
}
static bool RkLive(DWORD svc, ClU64 obj) { return svc && obj && CL_T2(RK_FIND, svc, (DWORD)obj, (DWORD)(obj >> 32)) != 0; }  // FindById: thiscall svc, (lo, hi), ret 8
// returns 1 when the gate handled the record (seeked over it, *ret = 0), 0 when EA's create runs
static int RkBefore(DWORD svc, DWORD ctx, ClU64 obj, u8* report, int* start) {
    *start = RkTell(ctx) - 8;
    if (g_rkMeasure && g_rkMode == 1) return 0;
    const RkRow* row = RkFind(g_rkLot, obj);
    const bool picked = g_rkMode == 1 && g_rkSkipOk && RkHas(g_rkPick, g_rkPickN, g_rkLot, obj);
    const bool wanted = g_rkMode == 2 && RkHas(g_rkWant, g_rkWantN, g_rkLot, obj);
    const bool live = g_rkMode == 2 && RkLive(svc, obj);
    const bool needRow = g_rkMode == 1 ? picked : !(wanted && !live);
    const int act = RkAct(g_rkMode, picked, wanted, live, needRow && RkRowOk(ctx, row, *start));
    if (act != 1) return act == 2 ? 2 : 0;
    if (report) *report = 0;  // no missing-object message for a record we stepped over
    InterlockedIncrement(&g_rkSeeked);
    if (g_rkMode == 1) {
        InterlockedIncrement(&g_rkSkipped);
        if (g_rkOutN < RK_PICK && !RkHas(g_rkOut, g_rkOutN, g_rkLot, obj)) g_rkOut[g_rkOutN].lot = g_rkLot, g_rkOut[g_rkOutN++].obj = obj;
    }
    return 1;
}
static void RkAfter(DWORD ctx, ClU64 obj, int start, DWORD created) {
    if (g_rkMode == 2 && created && RkHas(g_rkWant, g_rkWantN, g_rkLot, obj)) {
        g_rkOutN = RkDrop(g_rkOut, g_rkOutN, g_rkLot, obj), InterlockedIncrement(&g_rkPagedIn);
        if (g_rkMadeN < RK_PICK) g_rkMade[g_rkMadeN++] = created;
        return;
    }
    if (!g_rkMeasure || g_rkMode != 1 || g_rkBad) return;
    const int end = RkTell(ctx);
    if (!created || start < 0 || end <= start + 8 || (g_rkNext && (DWORD)start != g_rkNext) || g_rkRowN >= RK_ROWS) {
        g_rkBad = true;  // EA stopped early, a gap, or no room: no rows for this lot
        return;
    }
    RkRow& r = g_rkRow[g_rkRowN];
    r.lot = g_rkLot, r.obj = obj, r.start = (DWORD)start, r.len = (DWORD)(end - start);
    if (!RkHashAt(ctx, r.start, r.len, &r.hash) || RkTell(ctx) != end) {
        g_rkBad = true;
        RkSeek(ctx, end);
        return;
    }
    g_rkRowN++, g_rkNext = (DWORD)end, InterlockedIncrement(&g_rkMeasured);
}
// objects the subset page-in created (mode 2): the fix-up runs on them only, by pointing the lot's object list (+0x14 / +0x18,
// read once at 0xAB5146 / 0xAB5149 [verified]) at this buffer for the call, under the lot lock (docs/51 V-660-41).
static void RkFixupMade(DWORD lot) {
    if (!g_rkMadeN) return;
    const DWORD b = CL_RD(lot + 0x14), e = CL_RD(lot + 0x18);
    *(volatile DWORD*)(uintptr_t)(lot + 0x14) = (DWORD)(uintptr_t)g_rkMade, *(volatile DWORD*)(uintptr_t)(lot + 0x18) = (DWORD)(uintptr_t)(g_rkMade + g_rkMadeN);
    __try {
        CL_T0(CL_FIXUP, lot);
    } __finally {
        *(volatile DWORD*)(uintptr_t)(lot + 0x14) = b, *(volatile DWORD*)(uintptr_t)(lot + 0x18) = e;
    }
}
