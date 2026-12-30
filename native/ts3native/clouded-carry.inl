// docs/1001 [Clouded] CarrySave (LAZY carry, docs/418 §9-10): pure parts, then the save-time writer. A save-load deferred lot's record (its lot resource as EA
// wrote it into the save it was loaded from, read from the held .nhd copy) is written into the new save unchanged except the
// per-save fields docs/418 §9.4 names: the lot's script group index (u32) and per object the script index and stack index (the
// last 8 bytes of its script component record, 0x94F280; about 9% of the objects have none). The new indexes come from ts3fixes (PersistWriter.AddObject during the
// save, ClCarryMap), keyed by the old index the record holds. All-or-nothing: the record is checked whole before one byte changes.
// Included by clouded.cpp.

enum { CL_CARRY_MAXOBJ = 4096 };
// a lot's patch table: positions inside its resource (resource-relative) of the group index and of each scripted object's script
// index (the stack index follows it); the class name of object i is nameLen[i] bytes ending one byte before off[i]
struct ClCarryTab { int groupOff; int n; int off[CL_CARRY_MAXOBJ], nameLen[CL_CARRY_MAXOBJ]; };

// old -> new index; -1 = no new index (the object was not re-emitted)
static int ClCarryFind(const int* oldIdx, const int* newIdx, int n, int old) {
    for (int i = 0; i < n; i++) if (oldIdx[i] == old) return newIdx[i];
    return -1;
}
static int ClCarryRd(const u8* p) { return (int)(p[0] | p[1] << 8 | p[2] << 16 | (DWORD)p[3] << 24); }
static void ClCarryWr(u8* p, int v) { p[0] = (u8)v, p[1] = (u8)(v >> 8), p[2] = (u8)(v >> 16), p[3] = (u8)((DWORD)v >> 24); }

// 0 = patched. < 0 = refused, rec untouched: -1 bad args, -2 a field outside the record, -3 two fields overlap, -4 a script or stack
// index below 0 (the table holds scripted objects only), -5 an old index with no new one, -6 no new group index, -7 no new stack
// index. Every object gets the same newStack: an entry of this save's TaskStateCollection that reads "not sleeping" (docs/51 V-827-12).
static inline int ClCarryPatch(u8* rec, DWORD size, const ClCarryTab* t, int newGroup, int newStack, const int* oldIdx, const int* newIdx, int nMap) {
    if (!rec || !t || t->n < 0 || t->n > CL_CARRY_MAXOBJ || nMap < 0) return -1;
    if (t->groupOff < 0 || (DWORD)t->groupOff + 4 > size) return -2;
    if (newGroup < 0) return -6;
    if (newStack < 0) return -7;
    for (int i = 0; i < t->n; i++) {
        const int o = t->off[i];
        if (o < 0 || (DWORD)o + 8 > size) return -2;
        if (o < t->groupOff + 4 && t->groupOff < o + 8) return -3;
        if (i > 0 && o < t->off[i - 1] + 8) return -3;  // ascending, one 8-byte pair each
        if (ClCarryRd(rec + o) < 0 || ClCarryRd(rec + o + 4) < 0) return -4;
        if (ClCarryFind(oldIdx, newIdx, nMap, ClCarryRd(rec + o)) < 0) return -5;
    }
    ClCarryWr(rec + t->groupOff, newGroup);
    for (int i = 0; i < t->n; i++) {
        ClCarryWr(rec + t->off[i], ClCarryFind(oldIdx, newIdx, nMap, ClCarryRd(rec + t->off[i])));
        ClCarryWr(rec + t->off[i] + 4, newStack);
    }
    return 0;
}

// defer row t0 column (docs/1001 §3): a carried lot keeps the clock its state froze at; 0 = none (the load's save clock)
static ClU64 ClCarryRowT0(bool carried, ClU64 lotT0) { return carried ? lotT0 : 0; }

// a resource's stored bytes unpacked into out (loc as ClDbpf gives it: [1] memory size, [2] 0 none / 0xFFFF RefPack): its length;
// -2 bigger than cap, -3 bad or unknown packing
static inline int ClCarryUnpack(const u8* stored, DWORD sz, const DWORD* loc, u8* out, DWORD cap) {
    if (loc[1] > cap || loc[1] > 0x7FFFFFFF) return -2;
    if (loc[2] == 0) {
        if (sz != loc[1]) return -3;
        memcpy(out, stored, sz);
        return (int)sz;
    }
    if (loc[2] != 0xFFFF) return -3;
    return RefpackRef(out, cap, stored, sz) == (int)loc[1] ? (int)loc[1] : -3;
}
// a resource of the held .nhd copy, unpacked into out: its length; -1 missing, else as ClCarryUnpack
static inline int ClCarryRes(const u8* pkg, size_t n, DWORD type, ClU64 inst, u8* out, DWORD cap) {
    DWORD sz = 0, loc[3] = {0, 0, 0};
    if (!pkg || !out || ClDbpf(pkg, n, type, inst, &sz, loc) <= 0 || !sz) return -1;
    return ClCarryUnpack(pkg + loc[0], sz, loc, out, cap);
}

enum { CL_CARRY_SCRIPT_TYPE = 0x23177498 };  // the script component's type id (V-827-5)
// every component type seen in real lot records (docs/51 V-827-11); an object with any other type is not recognised: the lot is refused
static const DWORD kClCarryTypes[16] = {0x54cb7ebb, 0x2954e734, 0xee17c6ad, CL_CARRY_SCRIPT_TYPE, 0x1a8feb14, 0x2ef1e401, 0xda6c50fd, 0x50b3d17c,
                                        0xc807312a, 0x3fc40859, 0x461922c8, 0x3ae9a8e7, 0x22706efa, 0x61bd317c, 0xc602cd31, 0x80d91e9e};
// an object header at p of a section ending at end: u64 id, u32 0xA, u32 nComp (1..16), nComp known type ids, three u16 key handles.
// 0 = none, else where the component bodies start; *scripts = script components (an object without one has no script part)
static DWORD ClCarryObjAt(const u8* rec, DWORD p, DWORD end, int* scripts) {
    if ((ClU64)p + 16 > end || ClCarryRd(rec + p + 8) != 0xA) return 0;
    const DWORD nc = (DWORD)ClCarryRd(rec + p + 12);
    if (nc < 1 || nc > 16 || (ClU64)p + 16 + 4 * nc + 6 > end) return 0;
    *scripts = 0;
    for (DWORD i = 0; i < nc; i++) {
        const DWORD ty = (DWORD)ClCarryRd(rec + p + 16 + 4 * i);
        int k = 0;
        while (k < 16 && kClCarryTypes[k] != ty) k++;
        if (k == 16) return 0;
        *scripts += ty == CL_CARRY_SCRIPT_TYPE;
    }
    return p + 16 + 4 * nc + 6;
}
// a script part at q, inside an object ending at end: u32 6, u32 len, len bytes of class name (all printable ASCII), u8, u32 script index,
// u32 stack index. Its name length (0 only when both indexes are -1: an object whose script was gone at the save), -1 = none
static int ClCarryScriptAt(const u8* rec, DWORD q, DWORD end) {
    if ((ClU64)q + 17 > end || ClCarryRd(rec + q) != 6) return -1;
    const DWORD len = (DWORD)ClCarryRd(rec + q + 4);
    if ((ClU64)q + 17 + len > end) return -1;
    for (DWORD i = 0; i < len; i++) if (rec[q + 8 + i] < 0x21 || rec[q + 8 + i] > 0x7E) return -1;
    return len || (ClCarryRd(rec + q + 9) == -1 && ClCarryRd(rec + q + 13) == -1) ? (int)len : -1;
}
// The patch table of a lot record, from the layout measured on real saves (docs/51 V-827-11): u32 20; two key tables (u32 n, n x {u32
// type, u32 c, c x 12 bytes}); 16 bytes; u32 0, u32 0; u32 group; u32 span (from just after itself); u32 count; the objects; u16
// 0x101, u16 k, k x {u32 type, u32 size, bytes}; end. Objects have no size, so headers are found by ClCarryObjAt and their number must equal
// count; an object with a script component must hold exactly one script part, one without gets no entry. A false match anywhere makes a
// count wrong, and managed checks the class name of every entry against the loaded object before the pick: anything else is refused.
// 0 = built; < 0 refused: -1 args, -2 head, -3 objects differ from count, -4 an object's script part, -5 tail, -6 nothing scripted.
static inline int ClCarryBuild(const u8* rec, DWORD size, ClCarryTab* t) {
    if (!rec || !t) return -1;
    t->n = 0;
    ClU64 p = 4;
    if (size < 8 || ClCarryRd(rec) != 20) return -2;
    for (int k = 0; k < 2; k++) {
        if (p + 4 > size) return -2;
        DWORD n = (DWORD)ClCarryRd(rec + p);
        for (p += 4; n; n--) {
            if (p + 8 > size) return -2;
            p += 8 + 12ull * (DWORD)ClCarryRd(rec + p + 4);
        }
    }
    p += 16;
    if (p + 20 > size || ClCarryRd(rec + p) || ClCarryRd(rec + p + 4)) return -2;
    t->groupOff = (int)p + 8;
    const ClU64 endAt = p + 16 + (DWORD)ClCarryRd(rec + p + 12);
    const DWORD want = (DWORD)ClCarryRd(rec + p + 16), sec = (DWORD)p + 20;
    if (endAt < sec || endAt + 4 > size) return -2;
    const DWORD end = (DWORD)endAt;
    ClU64 e = (ClU64)end + 4;  // the shared sections run to the last byte
    if ((rec[end] | rec[end + 1] << 8) != 0x101) return -5;
    for (DWORD k = rec[end + 2] | rec[end + 3] << 8; k; k--) {
        if (e + 8 > size) return -5;
        e += 8ull + (DWORD)ClCarryRd(rec + e + 4);
    }
    if (e != size) return -5;
    DWORD seen = 0;
    for (DWORD at = sec; at < end;) {
        int scripts = 0, hits = 0;
        const DWORD body = ClCarryObjAt(rec, at, end, &scripts);
        if (!body || ++seen > want) return -3;
        DWORD next = body;
        for (int x = 0; next < end && !ClCarryObjAt(rec, next, end, &x);) next++;
        if (scripts > 1) return -4;
        for (DWORD q = body; scripts && q + 17 <= next; q++) {
            const int len = ClCarryScriptAt(rec, q, next);
            if (len < 0) continue;
            if (++hits > 1) return -4;
            if (!len) continue;  // both indexes -1: nothing to change
            if (t->n >= CL_CARRY_MAXOBJ) return -3;
            t->off[t->n] = (int)q + 9 + len, t->nameLen[t->n++] = len;
        }
        if (hits != scripts) return -4;
        at = next;
    }
    if (seen != want) return t->n = 0, -3;
    return t->n ? 0 : -6;
}
// FNV-1a of entry i's class name (managed hashes the loaded object's type name the same way)
static int ClCarryNameHash(const u8* rec, const ClCarryTab* t, int i) {
    DWORD h = 2166136261u;
    for (int k = t->off[i] - 1 - t->nameLen[i]; k < t->off[i] - 1; k++) h = (h ^ rec[k]) * 16777619u;
    return (int)h;
}

// The lot's resource-key table resource (type 0x05ED1226, group 0x00F0B54D, instance lot id; written by 0x7D6710 at 0xACBABD):
// u16 3, u8 flag, u32 n, n x {u32 type, u32 group, u32 inst lo, u32 inst hi, u16 handle}, u32 m, m x u16. keys[4 * h + 0..3] =
// type, group, inst lo, inst hi of handle h (0..n-1, each exactly once). n = the count; < 0 refused: -1 args / version, -2 short,
// -3 a handle out of range or twice. local (optional, n bytes): 1 for each handle the m-list names (the replay's "local" argument of
// 0x7D6E40, I-827-4), a list entry out of range is -3.
static inline int ClCarryKeys(const u8* r, DWORD size, DWORD* keys, int cap, u8* local = NULL) {
    if (!r || !keys || size < 7 || (r[0] | r[1] << 8) != 3) return -1;
    const DWORD n = (DWORD)ClCarryRd(r + 3);
    if (n > (DWORD)cap) return -1;
    if ((ClU64)7 + 18ull * n + 4 > size) return -2;
    for (DWORD i = 0; i < n; i++) keys[4 * i] = 0xFFFFFFFF, keys[4 * i + 1] = 0xFFFFFFFF;
    for (DWORD i = 0; i < n; i++) {
        const u8* e = r + 7 + 18 * i;
        const DWORD h = (DWORD)(e[16] | e[17] << 8);
        if (h >= n || keys[4 * h + 1] != 0xFFFFFFFF || keys[4 * h] != 0xFFFFFFFF) return -3;
        for (int j = 0; j < 4; j++) keys[4 * h + j] = (DWORD)ClCarryRd(e + 4 * j);
    }
    const DWORD m = (DWORD)ClCarryRd(r + 7 + 18 * n);
    if ((ClU64)7 + 18ull * n + 4 + 2ull * m > size) return -2;
    if (local) {
        memset(local, 0, n);
        for (DWORD i = 0; i < m; i++) {
            const u8* e = r + 7 + 18 * n + 4 + 2 * i;
            const DWORD h = (DWORD)(e[0] | e[1] << 8);
            if (h >= n) return -3;
            local[h] = 1;
        }
    }
    return (int)n;
}

// What the 0xAB4A06 thunk does with one lot (pure, TestClCarry): 0 = write the carried record; 1 = EA's own write (not carried);
// 2 = EA's own write AND the save marked failed (ctx+0x14 = 0): a carried lot that cannot be written after the pick (the live lot
// is empty, EA's write would drop its objects: never a silent empty lot, docs/1001 §5).
static int ClCarryWritePlan(bool marked, bool prepared, bool emitOk, int patchRc) {
    if (!marked) return 1;
    return prepared && emitOk && patchRc == 0 ? 0 : 2;
}
// How a carried write (plan 0) ended (pure, TestClCarry; docs/1001 §10): 0 = written; 1 = OUR write broke (key handles differ or a
// fault): the save is marked failed and g_clCarryBroken set, so op 18 allows the redo; 2 = EA's stream refused the raw record (its
// own failure, most likely the disk): EA's flag already fails the save (ctx+0x14 &= ok), g_clCarryBroken stays 0 and there is no redo.
// mutant: ["EA's raw write failure counted as our break", "return !keysOk ? 1 : rawOk ? 0 : 2;", "return !keysOk || !rawOk ? 1 : 0;"]
// mutant: ["EA's raw write failure read as written", "return !keysOk ? 1 : rawOk ? 0 : 2;", "return !keysOk ? 1 : 0;"]
static int ClCarryWriteEnd(bool keysOk, bool rawOk) { return !keysOk ? 1 : rawOk ? 0 : 2; }
#ifndef CL_CARRY_PURE  // carry-records.cpp (tools/carry-records.ts) compiles only the pure part above
// MonoMethod name (Mono 2.x layout: u16 flags, u16 iflags, u32 token, klass, signature, name at +0x10) equals want
static bool ClCarryMethodIs(DWORD m, const char* want) {
    if (!m || !Readable((const void*)(uintptr_t)m, 0x14)) return false;
    const DWORD n = CL_RD(m + 0x10);
    const size_t l = strlen(want) + 1;
    return n && Readable((const void*)(uintptr_t)n, l) && !memcmp((const void*)(uintptr_t)n, want, l);
}

// [Clouded] CarrySave (needs SaveLoad). Before the pick (op 0) the lot's record and key table are read from the held .nhd copy, the
// ids found, the patch table built and the key table parsed; managed then checks the old -> held map (ops 7, CarryMapOk). The thunk
// at 0xAB4A06 (EA: `mov eax,[esi]; mov eax,[eax+0x28]` before `push ecx; push edx; push edi; mov ecx,esi; call eax`) becomes
// `mov eax, ClCarryWrite`: for a marked lot it re-emits through managed (CarryEmit, op 8), patches, replays the keys and writes.
static int g_clCarryOn, g_clCarryHook, g_clCarryArmed, g_clCarryFailTest;  // FailTest: [Clouded] CarryFailTest=1 (test only, default 0) fails every carried emit after the pick  // armed: [Clouded] CarrySaveArmed=1 (default 0 everywhere until the abort test passes)
// the managed emitter's name is the handshake: a ts3fixes older than CL_IC_VERSION 15 (method "CarryEmit": op 1 read as a flag, no shared
// entry) gets no op 6, so op 0 is never ready and every lot pages in
#define CL_CARRY_EMIT_NAME "CarryEmit15"
static DWORD g_clCarryEmit;  // MonoMethod* of Fixes.CarryEmit15 (op 6, name checked)
static int g_clCarryBroken;  // a carried write failed and failed its save: no more carry this session, so the next save pages every lot in
enum { CL_CARRY_MARKS = CL_MAX, CL_CARRY_KEYS = 3 * CL_CARRY_MAXOBJ + 64 };  // keys: three per object plus the lot's own
static ClU64 g_clCarryMark[CL_CARRY_MARKS];
static int g_clCarryMarkN;
struct ClCarryLot {  // ~32 KB + the record + n and key sized arrays
    ClU64 id;
    u8* rec; DWORD size;
    int nKeys; DWORD* keys; u8* local;
    int *oldIdx, *newIdx, oldGroup, newGroup, newStack;
    int rawLogged;  // EA's raw write failure is logged once per lot per save (the lot is freed at op 3)
    ClCarryTab tab;
};
static ClCarryLot* g_clCarryLot[CL_CARRY_MARKS];  // prepared this save (freed at op 3)
static int g_clCarryLotN;
static ClCarryLot* g_clCarryCur;  // the lot ops 7 / 8 answer for (op 0 sets it, the thunk sets it)
static const DWORD CL_CARRY_SITE = TS3A(0x00AB4A06), CL_CARRY_OPEN = TS3A(0x007D8290), CL_CARRY_RAW = TS3A(0x004DDAB0),
                   CL_CARRY_CLOSE = TS3A(0x007D7840), CL_CARRY_ADDKEY = TS3A(0x007D6E40), CL_CARRY_INVOKE = TS3A(0x00EA1090);
static const u8 kClCarrySite[12] = {0x8B, 0x06, 0x8B, 0x40, 0x28, 0x51, 0x52, 0x57, 0x8B, 0xCE, 0xFF, 0xD0};

static const wchar_t* ClSnapHeld();  // clouded.cpp (lw\clouded\saveload-source.nhd, only this load's pinned copy)
// a resource of the held .nhd copy read from the file (header + index only, then the resource's bytes): malloc'd, *len its size
static u8* ClCarryFileRes(DWORD type, ClU64 inst, DWORD* len) {
    *len = 0;
    const wchar_t* path = ClSnapHeld();
    if (!path) return NULL;
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return NULL;
    u8 *idx = NULL, *stored = NULL, *out = NULL;
    DWORD got = 0, sz = 0, loc[3] = {0, 0, 0};
    const DWORD fsz = GetFileSize(f, NULL);
    u8 hdr[96];
    if (fsz != INVALID_FILE_SIZE && ReadFile(f, hdr, 96, &got, NULL) && got == 96) {
        const DWORD isize = *(const DWORD*)(hdr + 44), ioff = *(const DWORD*)(hdr + 64);
        if (isize >= 4 && isize < 0x4000000 && (ClU64)ioff + isize <= fsz && (idx = (u8*)malloc(96 + isize)) != NULL) {
            memcpy(idx, hdr, 96), *(DWORD*)(idx + 64) = 96;  // the index moved behind the header; ClDbpf reads nothing else
            if (SetFilePointer(f, (LONG)ioff, NULL, FILE_BEGIN) == ioff && ReadFile(f, idx + 96, isize, &got, NULL) && got == isize &&
                ClDbpf(idx, fsz, type, inst, &sz, loc) > 0 && sz && loc[1] && loc[1] < 0x4000000 && (stored = (u8*)malloc(sz)) != NULL &&
                SetFilePointer(f, (LONG)loc[0], NULL, FILE_BEGIN) == loc[0] && ReadFile(f, stored, sz, &got, NULL) && got == sz &&
                (out = (u8*)malloc(loc[1])) != NULL) {
                if (ClCarryUnpack(stored, sz, loc, out, loc[1]) == (int)loc[1]) *len = loc[1];
                else free(out), out = NULL;
            }
        }
    }
    free(idx), free(stored);
    CloseHandle(f);
    return out;
}
static void ClCarryDrop(ClCarryLot* c) {
    if (c) free(c->rec), free(c->keys), free(c->local), free(c->oldIdx), free(c);
}
static void ClCarryFree() {
    for (int i = 0; i < g_clCarryLotN; i++) ClCarryDrop(g_clCarryLot[i]);
    g_clCarryLotN = 0, g_clCarryCur = NULL;
}
static ClCarryLot* ClCarryGet(ClU64 id) {
    for (int i = 0; i < g_clCarryLotN; i++) if (g_clCarryLot[i]->id == id) return g_clCarryLot[i];
    return NULL;
}
// op 0: record, ids, patch table and key table of a deferred lot; 1 = ready (managed checks the map next), 0 = page in (logged)
static int ClCarryPrepare(ClU64 id) {
    g_clCarryCur = NULL;
    if (!g_clCarryArmed || !g_clCarryHook || !g_clCarryEmit || g_clCarryBroken) return 0;  // not armed: every deferred lot pages in (today's behaviour)
    ClCarryLot* c = ClCarryGet(id);
    if (c) return g_clCarryCur = c, 1;
    if (g_clCarryLotN >= CL_CARRY_MARKS) return 0;
    int why = 0;
    DWORD klen = 0;
    u8* kres = NULL;
    c = (ClCarryLot*)calloc(1, sizeof(ClCarryLot));
    if (!c) why = -10;
    else if (!(c->rec = ClCarryFileRes(0x4D1A5589, id, &c->size))) why = -11;
    else if (!(kres = ClCarryFileRes(0x05ED1226, id, &klen))) why = -12;
    if (!why) {  // why: -3x patch table, -4x key table, -5x memory
        why = ClCarryBuild(c->rec, c->size, &c->tab);
        const int n = c->tab.n;
        if (why < 0) why -= 30;
        const DWORD kn = klen >= 7 ? (DWORD)ClCarryRd(kres + 3) : 0;
        if (!why && (kn > CL_CARRY_KEYS || !(c->keys = (DWORD*)malloc(16 * kn + 16)) || !(c->local = (u8*)malloc(kn + 1)) ||
                     !(c->oldIdx = (int*)malloc(8 * (size_t)n + 8))))
            why = -50;
        if (!why) why = (c->nKeys = ClCarryKeys(kres, klen, c->keys, CL_CARRY_KEYS, c->local)) < 0 ? c->nKeys - 40 : 0;
        if (!why) c->newIdx = c->oldIdx + n;
    }
    free(kres);
    if (why) {
        Log("clouded: carry lot=0x%016I64X not ready why=%d (page-in)", id, why);
        ClCarryDrop(c);
        return 0;
    }
    c->id = id, c->oldGroup = ClCarryRd(c->rec + c->tab.groupOff);
    for (int i = 0; i < c->tab.n; i++) c->oldIdx[i] = ClCarryRd(c->rec + c->tab.off[i]);
    g_clCarryLot[g_clCarryLotN++] = c, g_clCarryCur = c;
    Log("clouded: carry lot=0x%016I64X ready objects=%d keys=%d bytes=%lu", id, c->tab.n, c->nKeys, c->size);
    return 1;
}
static const int CL_CARRY_END = (int)0x80000000;  // managed int.MinValue
// ops 1 / 11 on the current lot: object i's stack index in the cached record / its class name's hash (managed checks both)
static int ClCarryStack(const ClCarryLot* c, int i) { return c && i >= 0 && i < c->tab.n ? ClCarryRd(c->rec + c->tab.off[i] + 4) : CL_CARRY_END; }
static int ClCarryClass(const ClCarryLot* c, int i) { return c && i >= 0 && i < c->tab.n ? ClCarryNameHash(c->rec, &c->tab, i) : 0; }
// op 7 / 8 on the current lot: i = object (0..n-1), hi = 1 the group; past the last object int.MinValue
static int ClCarryOld(const ClCarryLot* c, int i, bool group) {
    if (!c) return CL_CARRY_END;
    if (group) return c->oldGroup;
    return i >= 0 && i < c->tab.n ? c->oldIdx[i] : CL_CARRY_END;
}
static int ClCarrySetNew(ClCarryLot* c, DWORD i, int v) {
    if (!c || v < 0) return 0;
    if (i == 0x7FFFFFFF) return c->newGroup = v, 1;
    if (i == 0x7FFFFFFE) return c->newStack = v, 1;
    return i < (DWORD)c->tab.n ? (c->newIdx[i] = v, 1) : 0;
}

typedef DWORD(__cdecl* ClCarryInvokeFn)(DWORD method, DWORD obj, void** params, DWORD* exc);
// Fixes.CarryEmit15(lo, hi) through mono_runtime_invoke (sim thread, inside EA's save session): 1 = every index re-emitted
static bool ClCarryEmitRun(ClU64 id) {
    int lo = (int)(DWORD)id, hi = (int)(DWORD)(id >> 32);
    void* args[2] = {&lo, &hi};
    DWORD exc = 0;
    const DWORD r = ((ClCarryInvokeFn)(uintptr_t)CL_CARRY_INVOKE)(g_clCarryEmit, 0, args, &exc);
    return !exc && r && Readable((const void*)(uintptr_t)r, 12) && CL_RD(r + 8) == 1;  // boxed int: MonoObject header 8 bytes
}

// the per-lot write (EA: lot vt +0x28, thiscall, 3 args, ret 0xC; ecx = lot, edi/edx/ecx pushed = ctx, key table, script io set)
static void __fastcall ClCarryWrite(DWORD lot, DWORD, DWORD ctx, DWORD keytab, DWORD ioset) {
    typedef void(__fastcall * Orig)(DWORD, DWORD, DWORD, DWORD, DWORD);
    ClU64 id = 0;
    bool marked = false;
    __try { id = CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32; } __except (EXCEPTION_EXECUTE_HANDLER) { id = 0; }
    for (int i = 0; id && i < g_clCarryMarkN; i++) if (g_clCarryMark[i] == id) marked = ClFind(g_clSet, g_clSetN, id) >= 0;  // paged in after the pick: EA writes the live lot
    ClCarryLot* c = marked ? ClCarryGet(id) : NULL;
    bool emit = false, keysOk = false;
    u8 ok = 0;  // EA's raw write of our record (1 = written)
    int rc = -1;
    if (c) {
        g_clCarryCur = c, c->newGroup = c->newStack = -1;
        for (int i = 0; i < c->tab.n; i++) c->newIdx[i] = -1;
        emit = !g_clCarryFailTest && ClCarryEmitRun(id);  // pairs oldIdx[i] -> newIdx[i]; ClCarryPatch looks each old index up (ClCarryFind)
        if (emit) rc = ClCarryPatch(c->rec, c->size, &c->tab, c->newGroup, c->newStack, c->oldIdx, c->newIdx, c->tab.n);
    }
    const int plan = ClCarryWritePlan(marked, c != NULL, emit, rc);
    if (plan == 0) {
        __try {
            keysOk = true;
            for (int h = 0; h < c->nKeys; h++) {  // handle order: the same handles as the cached table (I-827-1)
                DWORD key[4] = {c->keys[4 * h + 2], c->keys[4 * h + 3], c->keys[4 * h], c->keys[4 * h + 1]};  // {inst lo, inst hi, type, group}
                const DWORD got = ((DWORD(__fastcall*)(DWORD, DWORD, DWORD*, DWORD))(uintptr_t)CL_CARRY_ADDKEY)(keytab, 0, key, c->local[h]) & 0xFFFF;
                if (got != (DWORD)h) keysOk = false;
            }
            DWORD key[4] = {(DWORD)id, (DWORD)(id >> 32), 0x4D1A5589, 0};
            ((DWORD(__fastcall*)(DWORD, DWORD, DWORD*, DWORD))(uintptr_t)CL_CARRY_OPEN)(ctx, 0, key, 1);
            ok = (u8)((DWORD(__cdecl*)(DWORD, const void*, DWORD))(uintptr_t)CL_CARRY_RAW)(CL_RD(ctx + 8), c->rec, c->size);
            CL_RB(ctx + 0x14) &= ok;
            ((void(__fastcall*)(DWORD, DWORD))(uintptr_t)CL_CARRY_CLOSE)(ctx, 0);
        } __except (EXCEPTION_EXECUTE_HANDLER) { keysOk = false, CL_RB(ctx + 0x14) = 0; }
        const int end = ClCarryWriteEnd(keysOk, ok != 0);
        if (end == 2) {  // EA's own failure: not our break (no g_clCarryBroken, no redo); the line explains the failed save
            if (!c->rawLogged)
                c->rawLogged = 1, Log("FAIL clouded: carry: raw write failed (EA stream) lot=0x%016I64X ok=%d objects=%d keys=%d bytes=%lu: EA's "
                                      "own failure, save marked failed by EA, no carry redo", id, ok, c->tab.n, c->nKeys, c->size);
        } else
            Log("%s clouded: carry write lot=0x%016I64X ok=%d objects=%d keys=%d bytes=%lu%s", end == 0 ? "OK  " : "FAIL", id, ok, c->tab.n, c->nKeys,
                c->size, end == 0 ? "" : " (key handles differ or a fault: save marked failed)");
        if (end == 1) CL_RB(ctx + 0x14) = 0, g_clCarryBroken = 1;
        return;
    }
    ((Orig)(uintptr_t)CL_RD(CL_RD(lot) + 0x28))(lot, 0, ctx, keytab, ioset);
    if (g_clCarryFailTest == 2 && g_clCarryBroken && plan != 2) {  // TEST ONLY (CarryFailTest=2): the write after the failed carry fails as well, the old save must stay
        CL_RB(ctx + 0x14) = 0;
        Log("FAIL clouded: carry write lot=0x%016I64X test: second write failed on purpose (CarryFailTest=2)", id);
    }
    if (plan == 2) {
        CL_RB(ctx + 0x14) = 0, g_clCarryBroken = 1;
        Log("FAIL clouded: carry write lot=0x%016I64X emit=%d patch=%d: EA wrote the live (empty) lot, save marked failed, the next save pages every lot in", id, emit ? 1 : 0, rc);
    }
}
// the 5-byte site patch (B8 imm32); the call and the arg pushes stay EA's
static const char* ClCarryInstall() {
    const DWORD at = CL_CARRY_SITE;
    if (!Readable((const void*)(uintptr_t)at, sizeof kClCarrySite)) return "site not mapped";
    if (memcmp((const void*)(uintptr_t)at, kClCarrySite, sizeof kClCarrySite)) return "site bytes differ (another build or another module's patch)";
    u8 code[5] = {0xB8};
    const DWORD fn = (DWORD)(uintptr_t)&ClCarryWrite;
    memcpy(code + 1, &fn, 4);
    DWORD old = 0;
    if (!VirtualProtect((void*)(uintptr_t)at, 5, PAGE_EXECUTE_READWRITE, &old)) return "VirtualProtect failed";
    memcpy((void*)(uintptr_t)at, code, 5);
    VirtualProtect((void*)(uintptr_t)at, 5, old, &old);
    FlushInstructionCache(GetCurrentProcess(), (void*)(uintptr_t)at, 5);
    return memcmp((const void*)(uintptr_t)at, code, 5) ? "read-back differs" : NULL;
}

static int UdSavePeak(bool start);  // userdiag.cpp
// mutant: ["an older refusal is still the answer", "return g_clPendRes = 0, g_clPendStrict = id == 1, 1;", "return g_clPendStrict = id == 1, 1;"]
// mutant: ["any id arms the refusal", "g_clPendStrict = id == 1, 1;", "g_clPendStrict = 1, 1;"]
// mutant: ["op 18 always says our carry broke", "if (op == 18) return g_clCarryBroken ? 1 : 0;", "if (op == 18) return 1;"]
// mutant: ["op 18 never says our carry broke", "if (op == 18) return g_clCarryBroken ? 1 : 0;", "if (op == 18) return 0;"]
static int ClReread();
static bool g_clOweBad;  // set at each read of the list (clouded.cpp ClListBroken)
static int ClLate();
static int ClCarryImpl(int op, ClU64 id) {
    if (op == 32) return ClReread();  // read the owed list again (guarded inside)
    if (op == 37) return g_clOweBad;  // after a -3 from the load or op 32: 1 = the list is damaged, not only held
    if (op == 36) return ClLate();  // a list that failed to write at its save: 0 nothing waits, 1 written now, -1 still failing
    if (op == 10) return UdSavePeak(!id);  // report only: the save-memory sampler, with CarrySave off too
    // id 1 = drop an arm no save used (ts3fixes threw between arming and EA's write): a later trip or town move must not be refused for it.
    // A copy-only request stays. An older native answers its last result and drops nothing.
    if (op == 13 && id == 1) {
        if (g_swKeepStrict != 2) g_swKeepArm = g_swKeepStrict = 0, g_swKeepName[0] = 0;
        g_swRkRes = 0;
        // mutant: ["a dropped new-name arm refuses a later save", "g_swMustBeNew = g_swTaken = false;  // op 13", ";  // op 13"]
        g_swMustBeNew = g_swTaken = false;  // op 13 id 3 of a save that never reached its write
        return 0;
    }
    // op 13 id 3 = the next save's name must be new, 4 = was it taken
    // mutant: ["the new-name arm and answer never reach SwKeep", "id <= (op == 13 ? 4u : 2u)", "id <= 2u"]
    if (op == 12 || op == 13) return SwKeep(op == 12, id <= (op == 13 ? 4u : 2u) ? (int)id : 0);
    if (op == 14) return g_swKeepRefused;  // refused saves (copy failed)
    if (op == 15) return g_clPendRes = 0, g_clPendStrict = id == 1, 1;  // the next save: id 1 = refused when its born manifest cannot be written
    if (op == 16) return g_clPendRes;  // its result: 1 / 0 no problem, -1 refused, -2 written without its manifest
    if (op == 17) return SwKeepThere();  // 1 = the copy-only copy is still on disk, 2 = not
    // docs/1001 §10: did OUR carry write break (ClCarryWrite set g_clCarryBroken)? The managed save barrier redoes a failed save only
    // then, never on EA's own failure (its copy over the old save returns the same codes). Answered with CarrySave off too; a native
    // older than this op answers -1 (unknown op), which managed reads as "no redo".
    if (op == 18) return g_clCarryBroken ? 1 : 0;
    // lot-source-keep-1227: ts3fixes' short / no-scripts mark, cleared by a whole load. Mark, query and the earlier save's copy (op 19)
    // answer under the [Clouded] master switch alone, whatever CarrySave says
    if (op == 20 || op == 21) return ClBadSet(id, op == 20), 1;
    if (op == 22) return ClBadAsk(id);
    // the last load: 1 lot restored from a page its list did not name, 2 page kept, lot may miss contents, 3 restored from an older
    // page, 4 the same with no duplicate filter here
    if (op == 30) return ClStaleOf(id) == 3 && !g_clOlderOk ? 4 : ClStaleOf(id);
    if (op == 31) return id == g_clOlderIn;  // the last started page-in of this lot reads an older page
    if (op == 24) return SwLost(ClRoot() ? g_clRoot : L"", (int)(DWORD)id, (int)(id >> 32));  // the lost-save note
    // mutant: ["op 25 copies", "SwKeepNow(ClRoot() ? g_clRoot : L\"\", true)", "SwKeepNow(ClRoot() ? g_clRoot : L\"\")"]
    if (op == 25) return SwKeepNow(ClRoot() ? g_clRoot : L"", true);  // the replaced save kept under a .keep name, docs/1071
    if (op == 33) return SwUrnMiss(id);  // a save without a grave urn: keep the file it is written over
    if (op == 34 || op == 35) return SwUrnKeep(ClRoot() ? g_clRoot : L"", op, (int)id);
    // op 26 id 1 / 3: ts3fixes told that answer already (from op 13 or 28), so it is not told again; any other answer stays
    // mutant: ["a told rename is told again", "if (g_swKept == (int)id) g_swKept = 0;", ";"]
    // mutant: ["a split save is dropped as told", "if (g_swKept == (int)id) g_swKept = 0;", "g_swKept = 0;"]
    if (op == 26 && id) { if (g_swKept == (int)id) g_swKept = 0; return 0; }
    if (op == 26) { const int k = g_swKept; g_swKept = 0; return k; }  // the old save was kept aside: told once
    if (op == 27) return id < MAX_PATH ? (int)g_swKeptName[(size_t)id] : 0;  // the kept folder's name
    if (op == 19) return SwKeepNow(ClRoot() ? g_clRoot : L"");  // the named save's full copy now, before a trip destroys an urn
    if (op == 28) { const int r = g_swRkRes; g_swRkRes = 0; return r; }  // what the backstop did by itself (3 renamed, -2 not written), once
    if (!g_clCarryOn || !g_clSaveLoad) return -1;
    switch (op) {
    case 0: return ClFind(g_clSet, g_clSetN, id) >= 0 ? ClCarryPrepare(id) : 0;
    case 1: return ClCarryStack(g_clCarryCur, (int)(DWORD)id);
    case 11: return ClCarryClass(g_clCarryCur, (int)(DWORD)id);
    case 2:
        if (!ClCarryGet(id)) return -3;  // not prepared: never marked
        for (int i = 0; i < g_clCarryMarkN; i++) if (g_clCarryMark[i] == id) return 1;
        if (g_clCarryMarkN >= CL_CARRY_MARKS) return -2;
        g_clCarryMark[g_clCarryMarkN++] = id;
        return 1;
    case 3: g_clCarryMarkN = 0, ClCarryFree(); return 0;
    case 6: g_clCarryEmit = ClCarryMethodIs((DWORD)id, CL_CARRY_EMIT_NAME) ? (DWORD)id : 0; return g_clCarryEmit ? 1 : 0;
    case 7: return ClCarryOld(g_clCarryCur, (int)(DWORD)id, (id >> 32) != 0);
    case 8: return ClCarrySetNew(g_clCarryCur, (DWORD)id, (int)(DWORD)(id >> 32));
    case 9: { const ClCarryLot* c = ClCarryGet(id); return c ? (int)((c->size + 1023) / 1024) : 0; }
    }
    return -1;
}
static int __cdecl ClIcCarry(int op, DWORD lo, DWORD hi) { return ClCarryImpl(op, lo | (ClU64)hi << 32); }
#endif  // CL_CARRY_PURE
