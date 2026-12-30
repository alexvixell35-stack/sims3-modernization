// Save merge writer (docs/1005 section 8). Job file, UTF-8, one entry a line, record numbers 0-based:
//   savemerge 2
//   work <path of EA's closed working copy>
//   out <path>                    must be <work>.merge and must not exist
//   lot <hex id> npc <page path>  any word but "npc" refuses the whole job (household, selected and unknown-scope lots)
//   map <page record> <save record> <class>   for the lot above: a token record of its page = this live record of the save, an
//                                 object record of that class (the class table's name). The game reads <save record> from EA's own
//                                 writer after EA listed every object, never through AddObject (docs/1005 §10.1 step 4). Every token
//                                 the page uses must have one line; a token, or a save record, named twice in one lot refuses.
//   end
// All memory is one 8 MB arena; the save's script state (OBJS) is streamed, never whole, and its record offset table goes to a spill
// file <out>.offs that the system deletes when it is closed. Format facts: docs/handoff/save-merge-core-1211.md.
#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#else
#include "posix.h"  // build.sh on Linux
#endif
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "savemerge.h"
// Mutants (tools/harness/run-mutants.ts, check: bash native/savemerge/build.sh quick); each must make a test FAIL:
// mutant: ["record order unchecked", "(ri && a <= prev)", "(false)"]
// mutant: ["record inside the header accepted", "if (a < 28 || (ri && a <= prev))", "if ((ri && a <= prev))"]
// mutant: ["last record past the tables", "(B.n && t.prev >= B.off)", "(false)"]
// mutant: ["spill not read back", "spillRead(at, sb, k); put(sb, k);", "put(sb, k);"]
// mutant: ["spill window never moves", "if (i - spFirst >= spCount)", "if (!spCount)"]
// mutant: ["spill stays in the folder", "FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE", "FILE_ATTRIBUTE_TEMPORARY"]
// mutant: ["cap raised to 16 MB", "ARENA = 8u << 20", "ARENA = 16u << 20"]
// mutant: ["full task list accepted", "if (saveFree < 0) REFUSE", "if (false) REFUSE"]
// mutant: ["sleeping task accepted", "if (!pt || !taskFree(pt, ptn, st))", "if (!pt || !taskFree(pt, ptn, 0))"]
// mutant: ["script part of another class accepted", "if (!c || c->nmN != s.nmN || memcmp(c->nm, s.nm, s.nmN))", "if (!c)"]
// mutant: ["object count unchecked", "if (k != L.count || (k && at[0] != L.objs))", "if (false)"]
// mutant: ["two script parts accepted", "if (hits != (has ? 1u : 0u))", "if (hits > 1)"]
// mutant: ["lot not empty in the save accepted", "if (Y.count || Y.end != Y.objs ||", "if ("]
// mutant: ["live native handle kept", "if (i32() != 0xFFFFFFFF && !dry) REFUSE", "if (false) REFUSE"]
// mutant: ["unmapped record kept", "if (x < 0) REFUSE(\"lot %llX: a record of the page points", "if (false) REFUSE(\"lot %llX: a record of the page points"]
// mutant: ["key tables disagree accepted", "if (!ok) REFUSE(\"key tables of lot", "if (false) REFUSE(\"key tables of lot"]
// mutant: ["no verify after the write", "if (code == SM_OK) if (const char* bad = SaveMergeVerify(job))", "if (false) if (const char* bad = SaveMergeVerify(job))"]
// mutant: ["household lot read as a bad line", "else if (!strncmp(s, \"lot \", 4)) REFUSE(\"job: only npc lots are ever merged\");", ""]
// mutant: ["Sim or household record merged", "for (auto s : NEVER) if (g(s)) REFUSE", "for (auto s : NEVER) if (g(s) && false) REFUSE"]
// mutant: ["map to a record that is not an object accepted", "if (hd[0] != Object || c >= B.nc", "if (c >= B.nc"]
// mutant: ["map to a record of another class accepted", "|| !is(B.c[c], m.cn)) REFUSE", ") REFUSE"]
// mutant: ["save record named by two tokens of a lot accepted", "if (x.save == y.save && x.lot == y.lot) REFUSE", "if (x.save == y.save && x.lot == y.lot && false) REFUSE"]
// mutant: ["token mapped twice accepted", "if (x.page == y.page && x.lot == y.lot) REFUSE", "if (x.page == y.page && x.lot == y.lot && false) REFUSE"]
// mutant: ["map line without its class accepted", "if (!*cn || strchr(cn, ' ')) REFUSE", "if (false) REFUSE"]

namespace {
typedef unsigned char u8; typedef unsigned short u16; typedef unsigned u32; typedef unsigned long long u64;
const u32 T_OBJS = 0x06B981ED, T_LOT = 0x4D1A5589, T_KEYS = 0x05ED1226, KEYS_GROUP = 0x00F0B54D, T_SCRIPT = 0x23177498;
const u32 ARENA = 8u << 20, IO = 64u << 10, RING = 256u << 10, RECBUF = 512u << 10;
const u32 NEW_RECORDS = 1u << 17, NEW_CLASS_BYTES = 128u << 10, NEW_CLASSES = 2048, NEW_KEYS = 8192, MAX_LOTS = 512, MAX_MAP = 1u << 16;

struct Fail { int code; };
struct Bad { const char* why; };  // a record does not read this way
char g_why[256]; u32 g_peak;
[[noreturn]] void die(int code, const char* fmt, ...) {
    va_list a; va_start(a, fmt); _vsnprintf_s(g_why, sizeof g_why, _TRUNCATE, fmt, a); va_end(a); throw Fail{code};
}
#define REFUSE(...) die(SM_REFUSED, __VA_ARGS__)
#define FAILED_(...) die(SM_FAILED, __VA_ARGS__)

u16 rd16(const u8* p) { u16 v; memcpy(&v, p, 2); return v; }
u32 rd(const u8* p) { u32 v; memcpy(&v, p, 4); return v; }
u64 rd64(const u8* p) { u64 v; memcpy(&v, p, 8); return v; }
void wr(u8* p, u32 v) { memcpy(p, &v, 4); }

struct Arena {
    u8* b; u32 n;
    Arena() : b((u8*)malloc(ARENA)), n(0) { g_peak = 0; if (!b) FAILED_("no memory"); }
    ~Arena() { free(b); }
    Arena(const Arena&) = delete; Arena& operator=(const Arena&) = delete;
    u8* get(u64 k) {
        k = (k + 7) & ~7ull; if (k > ARENA - n) REFUSE("over the 8 MB cap (%u held, %llu more)", n, k);
        u8* r = b + n; n += (u32)k; if (n > g_peak) g_peak = n;
        return r;
    }
    template <class T> T* of(u64 k) { return (T*)get(k * sizeof(T)); }
};

struct File {
    HANDLE h; u64 size;
    File() : h(INVALID_HANDLE_VALUE), size(0) {}
    ~File() { if (h != INVALID_HANDLE_VALUE) CloseHandle(h); }
    File(const File&) = delete; File& operator=(const File&) = delete;
    void openRead(const wchar_t* p) {
        h = CreateFileW(p, GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, 0, 0);
        if (h == INVALID_HANDLE_VALUE) FAILED_("open for reading: error %lu", GetLastError());
        LARGE_INTEGER s; if (!GetFileSizeEx(h, &s)) FAILED_("size: error %lu", GetLastError());
        size = (u64)s.QuadPart; if (size > 0xFFFF0000ull) REFUSE("file too big");
    }
    void readAt(u64 at, void* p, u32 n) {
        if (at > size || n > size - at) REFUSE("truncated: %u bytes at %llu of %llu", n, at, size);
        OVERLAPPED o = {}; o.Offset = (DWORD)at; DWORD got = 0;
        if (!ReadFile(h, p, n, &got, &o) || got != n) FAILED_("read: error %lu", GetLastError());
    }
};

struct Entry { u32 type, group, hi, lo, off, size, mem, comp; };  // as on disk: size has a top flag bit, comp a 1 in its high half
u32 bytesOf(const Entry& e) { return e.size & 0x7FFFFFFF; }
bool packed(const Entry& e) { return (e.comp & 0xFFFF) != 0; }
u64 instOf(const Entry& e) { return (u64)e.hi << 32 | e.lo; }
struct Pkg { u8 head[96]; Entry* e; u32 n; };

struct Sink { virtual void put(const u8* p, u32 n) = 0; };
struct MemSink : Sink { u8* p; void put(const u8* q, u32 n) override { memcpy(p, q, n); p += n; } };

Pkg readIndex(File& f, Arena& A) {
    Pkg k; f.readAt(0, k.head, 96);
    if (memcmp(k.head, "DBPF", 4) || rd(k.head + 4) != 2 || rd(k.head + 60) != 3) REFUSE("not a DBPF 2 package");
    u32 at = rd(k.head + 64), len = rd(k.head + 44); k.n = rd(k.head + 36);
    if (at < 96 || len < 4 || len > ARENA || k.n > len / 20) REFUSE("bad index: %u entries, %u bytes at %u", k.n, len, at);
    k.e = A.of<Entry>(k.n); u32 mark = A.n; u8* raw = A.get(len); f.readAt(at, raw, len);
    u32 fl = rd(raw), p = 4, c[3] = {0, 0, 0}; if (fl > 7) REFUSE("index flags %u", fl);
    u32 fixed = (fl & 1) + (fl >> 1 & 1) + (fl >> 2 & 1);
    if (4ull + 4 * fixed + (u64)k.n * (32 - 4 * fixed) != len) REFUSE("index size %u for %u entries", len, k.n);
    for (int i = 0; i < 3; i++) if (fl >> i & 1) c[i] = rd(raw + p), p += 4;
    for (u32 i = 0; i < k.n; i++) {
        Entry& e = k.e[i]; u32 w[3];
        for (int j = 0; j < 3; j++) { if (fl >> j & 1) w[j] = c[j]; else w[j] = rd(raw + p), p += 4; }
        u32 v[5]; memcpy(v, raw + p, 20); p += 20;
        e = {w[0], w[1], w[2], v[0], v[1], v[2], v[3], v[4]};
        u32 comp = e.comp & 0xFFFF;
        if (e.off < 96 || (u64)e.off + bytesOf(e) > f.size || (comp && comp != 0xFFFF) || (!comp && e.mem != bytesOf(e)))
            REFUSE("truncated or bad index entry %u", i);
    }
    A.n = mark; return k;
}
const u32 ANY = 0xFFFFFFFF;
Entry* find(Pkg& k, u32 type, u32 group, u64 inst, bool anyInst = false) {
    Entry* hit = 0;
    for (u32 i = 0; i < k.n; i++) {
        Entry& e = k.e[i];
        if (e.type != type || (group != ANY && e.group != group) || (!anyInst && instOf(e) != inst)) continue;
        if (hit) REFUSE("resource %08X twice", type);
        hit = &e;
    }
    return hit;
}

// ---- OBJS tables
struct Cls { const u8 *t, *f, *end, *nm, *a[2]; u32 nmN, an[2]; int nf, na, map; };
struct Rd {  // bounds-checked reader of a table
    const u8 *p, *e;
    u8 b() { if (p >= e) REFUSE("table overrun"); return *p++; }
    u32 vu() { u64 v = 0; u8 c; int k = 0; do { c = b(); v = v << 7 | (c & 127); if (++k > 5) REFUSE("long number"); } while (c & 128); return (u32)v; }
    u32 str() {
        u32 v = 0, s = 0; u8 c; do { c = b(); v |= (u32)(c & 127) << s; s += 7; if (s > 28) REFUSE("long string"); } while (c & 128);
        if (v > (u32)(e - p)) REFUSE("table overrun");
        p += v; return v;
    }
    void type(Cls* c, int depth) {
        if (depth > 16) REFUSE("type depth");
        u8 k = b();
        if (k == 0 || k == 4) { u32 n = str(); if (c) c->nm = p - n, c->nmN = n; return; }
        if (k == 1 || k == 2 || k == 3 || (k & 0xF0) == 16) { if (c) c->nm = (const u8*)"[]", c->nmN = 2; type(0, depth + 1); return; }
        if ((k & 0xF0) != 32) REFUSE("type byte %u", k);
        type(c, depth + 1);
        int n = (k & 15) + 1; if (c) c->na = n;
        for (int i = 0; i < n; i++) { const u8* s = p; type(0, depth + 1); if (c && i < 2) c->a[i] = s, c->an[i] = (u32)(p - s); }
    }
};
struct Objs { u32 nc, n, ct, off, kt, nk, size; const u8 *offs, *cls, *keys; Cls* c; };  // offs: null for the save (spilled, Merge::saveOff)
bool is(const Cls& c, const char* s) { return c.nmN == strlen(s) && !memcmp(c.nm, s, c.nmN); }

void objsHead(const u8* h, u32 size, Objs& S) {
    if (size < 32 || rd(h) != 1280 || memcmp(h + 4, "OBJS", 4)) REFUSE("not OBJS 1280");
    S.nc = rd(h + 8); S.n = rd(h + 12); S.ct = rd(h + 16); S.off = rd(h + 20); S.kt = rd(h + 24); S.size = size;
    if (S.off < 28 || S.off > size || S.n > (size - S.off) / 4 || S.ct != S.off + 4 * S.n || S.kt < S.ct || S.kt > size - 4 || S.nc > size) REFUSE("OBJS table positions");
}
// offs = the offset table (null: the caller checks it as it streams by), ct = bytes from the class table to the end
void objsTables(const u8* offs, const u8* ct, Objs& S, Arena& A) {
    S.offs = offs; S.cls = ct; const u8* kt = ct + (S.kt - S.ct); S.nk = rd(kt); S.keys = kt + 4;
    if ((u64)S.kt + 4 + (u64)S.nk * 16 != S.size) REFUSE("key table size");
    S.c = A.of<Cls>(S.nc); Rd r = {ct, kt};
    for (u32 i = 0; i < S.nc; i++) {
        Cls& c = S.c[i]; memset(&c, 0, sizeof c); c.map = -1; c.t = r.p; r.type(&c, 0); c.f = r.p;
        u32 nf = r.vu(); c.nf = nf == 127 ? -1 : (int)nf;
        for (int j = 0; j < c.nf; j++) r.str(), r.b();
        c.end = r.p;
    }
    if (r.p != kt) REFUSE("class table size");
    if (offs) for (u32 i = 0; i < S.n; i++) { u32 a = rd(offs + 4 * i), b = i + 1 < S.n ? rd(offs + 4 * i + 4) : S.off; if (a < 28 || a >= b || b > S.off) REFUSE("record table"); }
}

// ---- job
#ifdef SAVEMERGE_TEST
bool mapChecks() { return !g_smMapChecksOff; }  // off only to feed the verifier a file the writer would refuse
#else
bool mapChecks() { return true; }
#endif
struct Map { u32 page, save, lot; const char* cn; };  // cn: the class the map line names, inside the job text
struct Lot { u64 id; wchar_t* page; Map* m; u32 nm, firstNew, kept; u32 cand[1], candAt[1]; int nc; u8 got[1][13]; int group; };
struct Add { u32 at, tn, len; };
const Map* g_sortMaps;
int cmp(u32 a, u32 b) { return a != b ? (a < b ? -1 : 1) : 0; }
int byToken(const void* a, const void* b) { const Map &x = g_sortMaps[*(const u32*)a], &y = g_sortMaps[*(const u32*)b]; return x.lot != y.lot ? cmp(x.lot, y.lot) : cmp(x.page, y.page); }
int byRecord(const void* a, const void* b) { const Map &x = g_sortMaps[*(const u32*)a], &y = g_sortMaps[*(const u32*)b]; return x.save != y.save ? cmp(x.save, y.save) : cmp(x.lot, y.lot); }

struct Merge {
    Arena A; File in; HANDLE out, sp; u64 wpos; u8 *wb, *ib, *ring, *sb; u32 wn, sbN, spFirst, spCount; volatile long* cancel;
    wchar_t *work, *outPath; bool made;
    Lot* lots; u32 nLots; Map* mapAll; u32 nMap, *ord, nOrd, mc;  // ord: the maps by (save record, lot), nOrd of them; mc: CopySink's place
    Pkg base; Objs B; Entry* ix; u32 nIx; u32 objsAt;
    u32* newOff; u32 nNew; u8* newCls; u32 newClsN; Add* add; u32 nAdd; u8* newKeys; u32 nNewKeys;
    u8* rec;
    int tscRec; u32 tscAt, tscGot; u8* tscBuf; int saveFree;  // the save's TaskStateCollection: record, body start, first bytes; first free entry
    Merge() : out(INVALID_HANDLE_VALUE), sp(INVALID_HANDLE_VALUE), wpos(0), sb(0), wn(0), sbN(0), spFirst(0), spCount(0), outPath(0), made(false), nLots(0), mapAll(0), nMap(0), ord(0), nOrd(0), mc(0), nIx(0), nNew(0), newClsN(0), nAdd(0), nNewKeys(0), tscRec(-1), tscAt(0), tscGot(0), tscBuf(0), saveFree(-1) {}
    ~Merge() { if (out != INVALID_HANDLE_VALUE) CloseHandle(out); if (sp != INVALID_HANDLE_VALUE) CloseHandle(sp); }
    Merge(const Merge&) = delete; Merge& operator=(const Merge&) = delete;
    void poll() { if (cancel && *cancel) FAILED_("cancelled"); }

    // -- output
    void writeTo(HANDLE h, const u8* p, u32 n) {  // the test hooks count the spill's bytes too
#ifdef SAVEMERGE_TEST
        if (g_smWriteBudget >= 0) { if (n > g_smWriteBudget) FAILED_("write: disk full (test)"); g_smWriteBudget -= n; }
        if (g_smKillAt >= 0 && (g_smKillAt -= n) < 0) TerminateProcess(GetCurrentProcess(), 77);
#endif
        DWORD got = 0; if (!WriteFile(h, p, n, &got, 0) || got != n) FAILED_("write: error %lu", GetLastError());
    }
    void writeNow(const u8* p, u32 n) { writeTo(out, p, n); }
    void flush() { if (wn) writeNow(wb, wn); wn = 0; }
    void put(const void* q, u32 n) {
        const u8* p = (const u8*)q;
        if (wpos + n > 0xFFFF0000ull) REFUSE("output too big");
        wpos += n;
        while (n) { u32 k = IO - wn; if (k > n) k = n; memcpy(wb + wn, p, k); wn += k; p += k; n -= k; if (wn == IO) { poll(); flush(); } }
    }
    void seek(u64 at) { LARGE_INTEGER z; z.QuadPart = (LONGLONG)at; if (!SetFilePointerEx(out, z, 0, FILE_BEGIN)) FAILED_("seek: error %lu", GetLastError()); }
    void putAt(u32 at, const u8* p, u32 n) { flush(); seek(at); writeNow(p, n); seek(wpos); }
    // -- the save's record offset table (4 bytes a record: 4 MB at 1M records) is never held. It goes to <out>.offs as it streams by,
    // a file the system deletes when its handle closes (also when the writer is killed), and comes back through one 64 KB window.
    void spillOpen() {
        size_t n = wcslen(outPath); wchar_t* p = A.of<wchar_t>(n + 6); memcpy(p, outPath, 2 * n); memcpy(p + n, L".offs", 12);
        sp = CreateFileW(p, GENERIC_READ | GENERIC_WRITE, 0, 0, CREATE_NEW, FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE, 0);
        if (sp == INVALID_HANDLE_VALUE) FAILED_("create the spill: error %lu", GetLastError());
    }
    void spillPut(const u8* p, u32 n) {
        while (n) { u32 k = IO - sbN; if (k > n) k = n; memcpy(sb + sbN, p, k); sbN += k; p += k; n -= k; if (sbN == IO) { poll(); writeTo(sp, sb, IO); sbN = 0; } }
    }
    void spillEnd() { if (sbN) writeTo(sp, sb, sbN); sbN = 0; spCount = 0; }
    void spillRead(u64 at, u8* p, u32 n) {
        OVERLAPPED o = {}; o.Offset = (DWORD)at; o.OffsetHigh = (DWORD)(at >> 32); DWORD got = 0;
        if (!ReadFile(sp, p, n, &got, &o) || got != n) FAILED_("read the spill: error %lu", GetLastError());
    }
    u32 saveOff(u32 i) {  // offset of the save's record i < B.n; fast when read in order
        if (i - spFirst >= spCount) { u32 k = B.n - i < IO / 4 ? B.n - i : IO / 4; spillRead(4ull * i, sb, 4 * k); spFirst = i; spCount = k; }
        return rd(sb + 4 * (i - spFirst));
    }
    void addIndex(u32 type, u32 group, u64 inst, u32 at, u32 n) { ix[nIx++] = {type, group, (u32)(inst >> 32), (u32)inst, at, n | 0x80000000, n, 0x10000}; }

    // -- one resource, unpacked, through `s` in pieces of at most 64 KB
    void stream(File& f, const Entry& e, Sink& s) {
        u32 at = e.off, left = bytesOf(e), n = 0, x = 0;
        auto fill = [&] { poll(); n = left < IO ? left : IO; if (!n) REFUSE("truncated packed data"); f.readAt(at, ib, n); at += n; left -= n; x = 0; };
        if (!packed(e)) { while (left) { fill(); s.put(ib, n); } return; }
        auto get = [&]() -> u32 { if (x == n) fill(); return ib[x++]; };
        u32 fl = get(); if (get() != 0xFB) REFUSE("not RefPack");
        int szb = fl & 0x80 ? 4 : 3; if (fl & 1) for (int i = 0; i < szb; i++) get();
        u32 size = 0, o = 0; for (int i = 0; i < szb; i++) size = size << 8 | get();
        if (size != e.mem) REFUSE("packed size %u, index says %u", size, e.mem);
        auto one = [&](u32 b) { if (o == size) REFUSE("packed data too long"); ring[o & (RING - 1)] = (u8)b; if (!(++o & (IO - 1))) s.put(ring + ((o - IO) & (RING - 1)), IO); };
        for (bool more = true; more;) {
            u32 b0 = get(), plain, copy = 0, off = 0;
            if (b0 < 0x80) { u32 b1 = get(); plain = b0 & 3; copy = ((b0 & 0x1C) >> 2) + 3; off = ((b0 & 0x60) << 3) + b1 + 1; }
            else if (b0 < 0xC0) { u32 b1 = get(), b2 = get(); plain = b1 >> 6; copy = (b0 & 0x3F) + 4; off = ((b1 & 0x3F) << 8) + b2 + 1; }
            else if (b0 < 0xE0) { u32 b1 = get(), b2 = get(), b3 = get(); plain = b0 & 3; copy = ((b0 & 0x0C) << 6) + b3 + 5; off = ((b0 & 0x10) << 12) + (b1 << 8) + b2 + 1; }
            else if (b0 < 0xFC) plain = ((b0 & 0x1F) << 2) + 4;
            else { plain = b0 & 3; more = false; }
            while (plain--) one(get());
            if (copy && off > o) REFUSE("packed data refers before its start");
            while (copy--) one(ring[(o - off) & (RING - 1)]);
        }
        if (o != size) REFUSE("packed data too short");
        if (o & (IO - 1)) s.put(ring + ((o & ~(IO - 1)) & (RING - 1)), o & (IO - 1));
    }
    u8* load(File& f, const Entry& e) { u8* p = A.get(e.mem); MemSink s; s.p = p; stream(f, e, s); return p; }

    // -- merged class and key tables
    int mapClass(Cls& c) {
        if (c.map >= 0) return c.map;
        u32 tn = (u32)(c.f - c.t), len = (u32)(c.end - c.t);
        for (u32 i = 0; i < B.nc; i++) {
            Cls& d = B.c[i]; if ((u32)(d.f - d.t) != tn || memcmp(d.t, c.t, tn)) continue;
            if ((u32)(d.end - d.t) != len || memcmp(d.t, c.t, len)) REFUSE("class %.*s has other fields", (int)c.nmN, c.nm);
            return c.map = (int)i;
        }
        for (u32 i = 0; i < nAdd; i++) {
            if (add[i].tn != tn || memcmp(newCls + add[i].at, c.t, tn)) continue;
            if (add[i].len != len || memcmp(newCls + add[i].at, c.t, len)) REFUSE("class %.*s differs between pages", (int)c.nmN, c.nm);
            return c.map = (int)(B.nc + i);
        }
        if (nAdd == NEW_CLASSES || len > NEW_CLASS_BYTES - newClsN) REFUSE("too many new classes");
        memcpy(newCls + newClsN, c.t, len); add[nAdd] = {newClsN, tn, len}; newClsN += len;
        return c.map = (int)(B.nc + nAdd++);
    }
    // shortcut: linear search, each page key once; hash it if a lot with many keys takes over ~50 ms
    u32 mapKey(const u8* k) {
        for (u32 i = 0; i < B.nk; i++) if (!memcmp(B.keys + 16 * i, k, 16)) return i;
        for (u32 i = 0; i < nNewKeys; i++) if (!memcmp(newKeys + 16 * i, k, 16)) return B.nk + i;
        if (nNewKeys == NEW_KEYS) REFUSE("too many new keys");
        memcpy(newKeys + 16 * nNewKeys, k, 16); return B.nk + nNewKeys++;
    }

    void readJob(const wchar_t* path);
    void mapCheck(u32 ri, const u8* hd);
    void readBase();
    u8* page(Lot& L, File& f, Pkg& k, Objs& S, int*& newRec);
    void records(Lot& L);
    void lotRecord(Lot& L);
    void run();
};

// ---- page files. ONE reader, refuses anything unexpected. The format is [inferred]: no real page file has been read yet, capturing
// one (the save-merge-measure-1211 run) is the first live step.
struct Page { Entry *objs, *lot, *keys; };
Page pageOpen(File& f, Arena& A, const Lot& L, Pkg& k) {
    f.openRead(L.page); k = readIndex(f, A); Page p;
    p.objs = find(k, T_OBJS, ANY, 0, true); p.lot = find(k, T_LOT, ANY, 0, true); p.keys = find(k, T_KEYS, KEYS_GROUP, L.id);
    if (!p.objs || !p.lot || !p.keys) REFUSE("page of lot %llX lacks its script state, lot record or key table", L.id);
    if (instOf(*p.lot) != L.id || p.lot->group) REFUSE("page is not lot %llX's", L.id);
    return p;
}

// ---- record relocation
enum { Null, Ref, Bool, Byte, Char, DateTime, Decimal, Double, I16, I32, I64, I8, Single, U16_, U32_, U64_, Object, Array, Type0, Broken, External, BrokenEnum, Protected, Enum, Method, Key, Type1 };
const signed char SIZE_[16] = {0, -1, 1, 1, -1, 8, 16, 8, 2, 4, 8, 1, 4, 2, 4, 8};

struct Reloc {
    Merge& M; Objs& S; const u8* o; const int* newRec; int* keyMap; u8* w; u32 p, end, cp, wn; bool dry; u64 lot;
    Reloc(Merge& m, Objs& s, const u8* b, const int* nr, int* km, u8* buf, u64 id) : M(m), S(s), o(b), newRec(nr), keyMap(km), w(buf), p(0), end(0), cp(0), wn(0), dry(false), lot(id) {}
    Reloc& operator=(const Reloc&) = delete;
    void need(u32 k) { if (p > end || k > end - p) throw Bad{"overrun"}; }
    void raw(u32 to) { u32 k = to - cp; if (k > RECBUF - wn) REFUSE("record too big"); memcpy(w + wn, o + cp, k); wn += k; cp = to; }
    void emit(u32 from, const u8* b, u32 k) { raw(from); if (k > RECBUF - wn) REFUSE("record too big"); memcpy(w + wn, b, k); wn += k; cp = p; }
    void emit32(u32 v) { emit(p - 4, (const u8*)&v, 4); }
    static u32 enc(u8* b, u32 v, bool sign) {  // 7-bit groups, high first; a signed number keeps bit 6 of its first byte clear
        u32 k = 1; while (k < 5 && v >> (7 * k - (sign ? 1 : 0))) k++;
        for (u32 i = 0; i < k; i++) b[i] = (u8)((v >> 7 * (k - 1 - i) & 127) | (i + 1 < k ? 128 : 0));
        return k;
    }
    u32 i32() { need(4); p += 4; return rd(o + p - 4); }
    u32 vu() {
        u64 v = 0; u8 c; int k = 0; do { need(1); c = o[p++]; v = v << 7 | (c & 127); if (++k > 5) throw Bad{"long number"}; } while (c & 128);
        if (v > 0xFFFFFFFF) throw Bad{"long number"};
        return (u32)v;
    }
    void str() { u32 v = 0, s = 0; u8 c; do { need(1); c = o[p++]; v |= (u32)(c & 127) << s; s += 7; } while (c & 128 && s < 28); need(v); p += v; }
    Cls& cls(u32 v) { if (v >= S.nc) throw Bad{"class range"}; return S.c[v]; }
    u32 ref() {
        u32 v = i32(); if (v > S.n) throw Bad{"ref range"};
        if (!dry && v) { int x = newRec[v - 1]; if (x < 0) REFUSE("lot %llX: a record of the page points at a dropped or unmapped record %u (a token with no map line)", lot, v - 1); emit32((u32)x + 1); }
        return v;
    }
    Cls& cls32() { u32 v = i32(); Cls& c = cls(v); if (!dry) emit32((u32)M.mapClass(c)); return c; }
    void vcls(bool sign) { u32 at = p, v = vu(); Cls& c = cls(v); if (!dry) { u8 b[5]; u32 k = enc(b, (u32)M.mapClass(c), sign); emit(at, b, k); } }
    void native() { if (i32() != 0xFFFFFFFF && !dry) REFUSE("live native handle"); }

    u32 elem(int depth) {
        if (depth > 8) throw Bad{"element depth"};
        need(1); u32 c = o[p++];
        if (c == Object) cls32(); else if (c == Enum) vcls(true); else if (c == Array) elem(depth + 1);
        else if (c > Type1 || c == BrokenEnum) throw Bad{"element code"};
        return c;
    }
    void field(u32 code, int depth) {
        if (depth > 40) throw Bad{"depth"};
        if (code < 16 && SIZE_[code] >= 0) { need(SIZE_[code]); p += SIZE_[code]; return; }
        switch (code) {
        case Char: { need(1); u32 b = o[p], k = b < 0x80 ? 1 : b < 0xE0 ? 2 : 3; need(k); p += k; return; }
        case Ref: ref(); return;
        case Object: object(depth); return;
        case Array: {
            u32 k = i32(), c = elem(0); if (c == Array || c == Object) c = Ref;
            if (k > end - p && (c || k > 1u << 20)) throw Bad{"array length"};
            while (k--) field(c, depth + 1);
            return;
        }
        case Type0: vcls(false); return;
        case Type1: {
            u32 at = p, v = vu(); if (!v) return;
            Cls& c = cls(v - 1); if (!dry) { u8 b[5]; u32 k = enc(b, (u32)M.mapClass(c) + 1, false); emit(at, b, k); }
            return;
        }
        case Protected: {
            u32 at = p, k = vu(); if (k > 0x7FFFFFFF) return;
            need(k); u32 q = p + k, from = 0;
            if (!dry) { u32 body = p; raw(at); from = wn; cp = body; }
            object(depth + 1); if (p != q) throw Bad{"protected length"};
            if (!dry) {
                raw(p); u8 b[5]; u32 len = wn - from, h = enc(b, len, false); if (h > RECBUF - wn) REFUSE("record too big");
                memmove(w + from + h, w + from, len); memcpy(w + from, b, h); wn += h;
            }
            return;
        }
        case Enum: { vcls(true); need(1); u32 c = o[p++]; if (!(c == 3 || (c >= 8 && c <= 11) || (c >= 13 && c <= 15))) throw Bad{"enum code"}; field(c, depth + 1); return; }
        case Method: if (ref()) ref(), ref(), ref(); return;
        case Key: {
            u32 v = i32(); if (v >= S.nk) throw Bad{"key range"};
            if (!dry) { if (keyMap[v] < 0) keyMap[v] = (int)M.mapKey(S.keys + 16 * v); emit32((u32)keyMap[v]); }
            return;
        }
        }
        throw Bad{"field code"};
    }
    static u32 argCode(const u8* t, u32 n) {
        if (n < 2 || t[0] || t[1] & 128 || t[1] != n - 2) return Ref;
        char s[130]; memcpy(s, t + 2, n - 2); s[n - 2] = 0;
        static const struct { const char* n; u8 c; } P[] = {{"System.Boolean", Bool}, {"System.Byte", Byte}, {"System.Char", Char}, {"System.DateTime", DateTime}, {"System.Decimal", Decimal}, {"System.Double", Double}, {"System.Int16", I16}, {"System.Int32", I32}, {"System.Int64", I64}, {"System.SByte", I8}, {"System.Single", Single}, {"System.UInt16", U16_}, {"System.UInt32", U32_}, {"System.UInt64", U64_}, {"Sims3.SimIFace.ResourceKey", Key}, {"System.Type", Type1}};
        for (auto& x : P) if (!strcmp(x.n, s)) return x.c;
        return Ref;
    }
    // The class table does not say whether an argument is an enum: every reading is tried dry, exactly one may end at the record's end.
    void mapBody(Cls& c, int depth) {
        if (c.na != 2) throw Bad{"map arguments"};
        u32 start = p, code[2] = {argCode(c.a[0], c.an[0]), argCode(c.a[1], c.an[1])}; int hit = -1; bool wasDry = dry;
        auto read = [&](int m) {
            p = start; u32 k = vu();
            for (u32 j = 0; j < k; j++) for (int x = 0; x < 2; x++) {
                if (!(m >> x & 1)) { field(code[x], depth + 1); continue; }
                u32 at = p; Cls& d = cls(vu()); p = at;
                if ((u32)(d.f - d.t) != c.an[x] || memcmp(d.t, c.a[x], c.an[x])) throw Bad{"enum class"};
                field(Enum, depth + 1);
            }
            if (p != end) throw Bad{"map length"};
            return k;
        };
        dry = true;
        for (int m = 0; m < 4; m++) {
            if ((m & 1 && code[0] != Ref) || (m & 2 && code[1] != Ref)) continue;
            u32 k = 0; try { k = read(m); } catch (Bad&) { continue; }
            if (hit >= 0) REFUSE("a map reads two ways");
            hit = m; if (!k) break;
        }
        dry = wasDry; if (hit < 0) throw Bad{"map reads no way"};
        read(hit);
    }
    void object(int depth) {
        Cls& c = cls32(); auto g = [&](const char* s) { return is(c, s); };
        // records of live things never come from a page: they are household, Sim or world state
        static const char* const NEVER[] = {"Sims3.Gameplay.Actors.Sim", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.CAS.MiniSimDescription", "Sims3.Gameplay.CAS.Household", "ScriptCore.ScriptObjectGroup", "Sims3.Gameplay.Utilities.AlarmManager", "Sims3.Gameplay.Utilities.SimClockUtils", "Sims3.SimIFace.PersistStatic", "Sims3.SimIFace.PersistStatic+PersistVariable", "Sims3.Gameplay.CAS.CASLogic", "ScriptCore.TaskStateCollection"};
        for (auto s : NEVER) if (g(s)) REFUSE("page holds a %s", s);
        if (g("System.Collections.Generic.List`1") || g("System.Collections.Generic.Stack`1") || g("System.Collections.Generic.Queue`1") || g("System.Collections.ArrayList")) { ref(); return; }
        if (g("System.Collections.Generic.Dictionary`2") || g("System.Collections.Generic.SortedList`2")) { mapBody(c, depth); return; }
        auto skip = [&](u32 k) { need(k); p += k; };
        if (g("System.Collections.Hashtable")) { for (u32 k = vu(); k; k--) ref(), ref(); return; }
        if (g("System.String")) { str(); return; }
        if (g("ScriptCore.Simulator") || g("ScriptCore.SACS") || g("Sims3.Gameplay.Core.Terrain")) return;
        if (g("Sims3.Gameplay.Core.Lot") || g("Sims3.Gameplay.Core.WorldLot")) { skip(8); return; }
        if (g("Sims3.SimIFace.StateMachineClient+DriverHandleWrapper")) { skip(4); native(); return; }
        if (g("ScriptCore.RouteHandleWrapper")) { skip(2); native(); return; }
        if (g("Sims3.Gameplay.Socializing.SocialRule")) { skip(2); str(); str(); skip(5); str(); return; }
        if (g("Sims3.Gameplay.CAS.CASSupernaturalData")) { skip(8); return; }
        // these subclasses write numbers and strings only
        if (g("Sims3.Gameplay.CAS.CASFairyData") || g("Sims3.Gameplay.CAS.CASGhostData") || g("Sims3.Gameplay.CAS.CASMermaidData") || g("Sims3.Gameplay.CAS.CASPlantSimData") || g("Sims3.Gameplay.CAS.CASRobotData")) { p = end; return; }
        if (g("Sims3.Gameplay.CAS.OutfitCategoryMap")) { u32 k = i32(); if (k > (end - p) / 20) throw Bad{"outfit count"}; p += 20 * k; return; }
        if (c.nf > 0) {
            Rd r = {c.f, c.end}; r.vu();
            for (int i = 0; i < c.nf; i++) { r.str(); field(r.b(), depth + 1); }
            return;
        }
        if (p == end) return;
        // no fields but bytes follow: a delegate = count, then {target, method} pairs whose method is a method record
        u32 k = vu(); if (k < 1 || k > (end - p) / 8) throw Bad{"unknown format"};
        while (k--) { ref(); u32 m = ref(); if (m && o[rd(S.offs + 4 * (m - 1))] != Method) throw Bad{"unknown format"}; }
    }
    u32 record(u32 i) {  // relocated record in w; returns its length
        p = cp = rd(S.offs + 4 * i); end = i + 1 < S.n ? rd(S.offs + 4 * i + 4) : S.off; wn = 0; dry = false;
        u32 tag = 0xFF, at = p;
        try { tag = o[p++]; field(tag, 0); if (p != end) throw Bad{"length"}; }
        catch (Bad& b) {
            Cls* c = tag == Object && at + 5 <= end && rd(o + at + 1) < S.nc ? &S.c[rd(o + at + 1)] : 0;
            REFUSE("page record %u (%.*s): %s", i, c ? (int)c->nmN : 1, c ? (const char*)c->nm : "?", b.why);
        }
        raw(p); return wn;
    }
};

// Loads the page's script state and numbers its records: a token gets its live record, a kept record the next free number.
u8* Merge::page(Lot& L, File& f, Pkg& k, Objs& S, int*& newRec) {
    Page pg = pageOpen(f, A, L, k); u8* b = load(f, *pg.objs);
    objsHead(b, pg.objs->mem, S); objsTables(b + S.off, b + S.ct, S, A);
    newRec = A.of<int>(S.n); u32 next = L.firstNew; const bool checks = mapChecks();
    for (u32 i = 0; i < S.n; i++) {
        u32 a = rd(S.offs + 4 * i); newRec[i] = -1;
        if (b[a] == External) {
            u32 q = a + 1, v = 0; u8 c = 128;
            while (c & 128 && q < S.off) c = b[q++], v = v << 7 | (c & 127);
            if (v >= S.nc || S.c[v].nmN < 7 || memcmp(S.c[v].nm + S.c[v].nmN - 7, "RcToken", 7)) REFUSE("page record %u is an unknown external", i);
            for (u32 j = 0; j < L.nm; j++) if (L.m[j].page == i) newRec[i] = (int)L.m[j].save;  // one line a token: readBase
            continue;
        }
        if (b[a] == Object && a + 5 <= S.off && rd(b + a + 1) < S.nc && is(S.c[rd(b + a + 1)], "ScriptCore.TaskStateCollection")) continue;
        newRec[i] = (int)next++;
    }
    L.kept = next - L.firstNew;
    for (u32 j = 0; j < L.nm && checks; j++) if (L.m[j].page >= S.n || b[rd(S.offs + 4 * L.m[j].page)] != External) REFUSE("map names record %u, not a token of lot %llX", L.m[j].page, L.id);
    return b;
}

void Merge::records(Lot& L) {
    u32 mark = A.n; File f; Pkg k; Objs S; int* nr; L.firstNew = B.n + nNew;
    const u8* o = page(L, f, k, S, nr);
    if (L.kept > NEW_RECORDS - nNew) REFUSE("too many new records");
    int* km = A.of<int>(S.nk); memset(km, 0xFF, 4 * S.nk);
    Reloc r(*this, S, o, nr, km, rec, L.id);
    for (u32 i = 0; i < S.n; i++) {
        if (nr[i] < (int)L.firstNew) continue;  // dropped, or a token (live records are below B.n)
        u32 n = r.record(i); newOff[nNew++] = (u32)wpos - objsAt; put(rec, n);
    }
    A.n = mark;
}

// ---- lot record 0x4D1A5589 (docs/51 V-827-2). Layout [measured on 4 saves, docs/handoff/save-merge-core-1211.md]: u32 20; two key
// tables (u32 n, n x {u32 type, u32 c, c x 12 bytes}); 16 bytes; u32 0, u32 0; u32 group; u32 span (from after this field); u32 count;
// objects; u16 0x101, u16 n, n x {u32 type, u32 size, bytes}; end. Object: u64 id, u32 10, u32 k, k x type hash, 3 x u16, parts.
// Script part: u32 6, u32 length, class name, u8, i32 script record, i32 task list entry. Parts have no sizes: objects are found by
// their head and must number `count`; the script part by a scan that must find exactly one, named as the class of its record.
const u32 TSC_CAP = 16u << 10;
struct LotLay { u32 group, objs, end, count; };
LotLay lotLayout(const u8* r, u32 n, u64 id) {
    u32 p = 0; auto u = [&]() -> u32 { if (n < 4 || p > n - 4) REFUSE("lot record of %llX is short", id); p += 4; return rd(r + p - 4); };
    if (u() != 20) REFUSE("lot record of %llX: version", id);
    for (int t = 0; t < 2; t++) for (u32 k = u(); k; k--) { u(); u32 c = u(); if (c > (n - p) / 12) REFUSE("lot record of %llX: key table", id); p += 12 * c; }
    if (n - p < 16) REFUSE("lot record of %llX is short", id);
    p += 16;
    if (u() || u()) REFUSE("lot record of %llX holds an embedded script stream", id);
    LotLay L; L.group = p; u(); u32 span = u(); if (span < 4 || span > n - p) REFUSE("lot record of %llX: object section size", id);
    L.end = p + span; L.count = u(); L.objs = p;
    u32 e = L.end; if (n - e < 4 || rd16(r + e) != 0x101) REFUSE("lot record of %llX: shared sections", id);
    u32 k = rd16(r + e + 2); e += 4;
    for (; k; k--) { if (n - e < 8 || rd(r + e + 4) > n - e - 8) REFUSE("lot record of %llX: shared section size", id); e += 8 + rd(r + e + 4); }
    if (e != n) REFUSE("lot record of %llX: bytes after the shared sections", id);
    return L;
}
const u32 HEADS[16] = {0x54CB7EBB, 0x2954E734, 0xEE17C6AD, 0x23177498, 0x1A8FEB14, 0x2EF1E401, 0xDA6C50FD, 0x50B3D17C, 0xC807312A, 0x3FC40859, 0x461922C8, 0x3AE9A8E7, 0x22706EFA, 0x61BD317C, 0xC602CD31, 0x80D91E9E};
u32 headEnd(const u8* r, u32 q, u32 end) {  // end of an object's head at q, 0 = no object starts there
    if (end < q || end - q < 22 || rd(r + q + 8) != 10) return 0;
    u32 k = rd(r + q + 12); if (k < 1 || k > 16 || 4 * k > end - q - 22) return 0;
    for (u32 i = 0; i < k; i++) { u32 t = rd(r + q + 16 + 4 * i); bool ok = false; for (u32 h : HEADS) ok |= h == t; if (!ok) return 0; }
    return q + 22 + 4 * k;
}
// object starts, then lay.end
u32* lotObjects(Arena& A, const u8* r, const LotLay& L, u64 id) {
    if (L.count > (L.end - L.objs) / 22) REFUSE("lot record of %llX: object count", id);
    u32* at = A.of<u32>(L.count + 1); u32 k = 0;
    for (u32 q = L.objs; q < L.end; q++) if (headEnd(r, q, L.end)) { if (k == L.count) REFUSE("lot record of %llX: more objects than %u", id, L.count); at[k++] = q; }
    if (k != L.count || (k && at[0] != L.objs)) REFUSE("lot record of %llX: %u objects of %u", id, k, L.count);
    at[k] = L.end; return at;
}
struct Part { u32 at; const u8* nm; u32 nmN; };  // at = offset of the script number, 0 = no script part
bool className(const u8* s, u32 n) {
    for (u32 i = 0; i < n; i++) { u8 c = s[i]; bool a = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '_'; if (!a && !(i && ((c >= '0' && c <= '9') || c == '.' || c == '+' || c == '`'))) return false; }
    return true;
}
Part scriptPart(const u8* r, u32 q, u32 to, u64 id) {
    u32 b = headEnd(r, q, to), k = rd(r + q + 12); bool has = false; for (u32 i = 0; i < k; i++) has |= rd(r + q + 16 + 4 * i) == T_SCRIPT;
    Part s = {0, 0, 0}; u32 hits = 0;
    if (has) for (u32 x = b; to >= 17 && x <= to - 17; x++) {
        if (rd(r + x) != 6) continue;
        u32 n = rd(r + x + 4); if (n > to - x - 17) continue;
        // an empty name comes only with script and task entry -1 (an object without a script object) [measured]
        if (n ? !className(r + x + 8, n) : rd(r + x + 9) != 0xFFFFFFFF || rd(r + x + 13) != 0xFFFFFFFF) continue;
        hits++; s = {x + 9 + n, r + x + 8, n};
    }
    if (hits != (has ? 1u : 0u)) REFUSE("object %llX of lot %llX has %u script parts", rd64(r + q), id, hits);
    return s;
}
// ScriptCore.TaskStateCollection body (decompiled Write/Read): u32 257, u32 count, u32 list offset, u32 methods, u32 method offset,
// then the list: -1 = not sleeping, which load takes as "nothing to restore" (LoadSaveManager.LoadObjectStack); 0 failed; else a task.
bool taskFree(const u8* t, u32 n, u32 i) {
    if (n < 20 || rd(t) != 257 || i >= rd(t + 4)) return false;
    u32 lo = rd(t + 8); return lo >= 20 && lo <= n && i < (n - lo) / 4 && rd(t + lo + 4 * i) == 0xFFFFFFFF;
}
u32 keyCount(const u8* t, u32 len) {
    if (len < 11 || rd16(t) != 3) REFUSE("key table format");
    u32 c = rd(t + 3); if (c > (len - 11) / 18) REFUSE("key table format");
    if ((u64)11 + 18ull * c + 2ull * rd(t + 7 + 18 * c) != len) REFUSE("key table format");
    return c;
}
void Merge::lotRecord(Lot& L) {
    u32 mark = A.n; File f; Pkg k; Objs S; int* nr; u32 kept = L.kept; const u8* o = page(L, f, k, S, nr);
    if (kept != L.kept) FAILED_("page changed while it was read");
    Entry *le = find(k, T_LOT, 0, L.id), *ke = find(k, T_KEYS, KEYS_GROUP, L.id);
    u32 n = le->mem; u8* r = load(f, *le);
    // the page's task list
    const u8* pt = 0; u32 ptn = 0;
    for (u32 i = 0; i < S.n; i++) {
        u32 a = rd(S.offs + 4 * i), e = i + 1 < S.n ? rd(S.offs + 4 * i + 4) : S.off;
        if (o[a] != Object || e - a < 5 || rd(o + a + 1) >= S.nc || !is(S.c[rd(o + a + 1)], "ScriptCore.TaskStateCollection")) continue;
        if (pt) REFUSE("page of lot %llX has two task lists", L.id);
        pt = o + a + 5; ptn = e - a - 5;
    }
    LotLay Y = lotLayout(r, n, L.id); u32* at = lotObjects(A, r, Y, L.id);
    wr(r + Y.group, (u32)L.group);  // a page is saved with no group: the save's empty record named it
    for (u32 i = 0; i < Y.count; i++) {
        Part s = scriptPart(r, at[i], at[i + 1], L.id); if (!s.at) continue;
        u32 v = rd(r + s.at), st = rd(r + s.at + 4); u64 id = rd64(r + at[i]);
        if (!s.nmN) continue;  // no script object: -1 / -1 stay
        if (v >= S.n || nr[v] < (int)L.firstNew) REFUSE("object %llX: script record %d is not the lot's", id, (int)v);
        u32 a = rd(S.offs + 4 * v); const Cls* c = o[a] == Object && rd(o + a + 1) < S.nc ? &S.c[rd(o + a + 1)] : 0;
        if (!c || c->nmN != s.nmN || memcmp(c->nm, s.nm, s.nmN)) REFUSE("object %llX: script part names %.*s, record %u is another class", id, (int)s.nmN, (const char*)s.nm, v);
        wr(r + s.at, (u32)nr[v]);
        if (st == 0xFFFFFFFF) continue;  // the page itself says "reset at load": keep it
        if (!pt || !taskFree(pt, ptn, st)) REFUSE("object %llX: task entry %d is a sleeping task or missing", id, (int)st);
        if (saveFree < 0) REFUSE("the save's task list has no free entry");
        wr(r + s.at + 4, (u32)saveFree);  // any free entry: load only reads it (TaskStateCollection.TakeState) [verified]
    }
    u32 pos = (u32)wpos; put(r, n); addIndex(T_LOT, 0, L.id, pos, n);
    // key table: the page's, if it has every entry of the save's at the same handle
    u32 kn = ke->mem; u8* a = load(f, *ke); u32 an = keyCount(a, kn);
    if (Entry* be = find(base, T_KEYS, KEYS_GROUP, L.id)) {
        u8* t = load(in, *be); u32 bn = keyCount(t, be->mem);
        for (u32 i = 0; i < bn; i++) {
            bool ok = false; for (u32 j = 0; j < an && !ok; j++) ok = !memcmp(t + 7 + 18 * i, a + 7 + 18 * j, 18);
            if (!ok) REFUSE("key tables of lot %llX disagree", L.id);
        }
    }
    pos = (u32)wpos; put(a, kn); addIndex(T_KEYS, KEYS_GROUP, L.id, pos, kn);
    A.n = mark;
}

// ---- the save's side
struct TailSink : Sink {  // the header; the offset table to the spill, checked as it passes; the class and key tables kept
    Merge& M; Objs& S; u32 size, at, ri, prev; u8 part[4], *tail;
    TailSink(Merge& m, Objs& s, u32 n) : M(m), S(s), size(n), at(0), ri(0), prev(0), tail(0) {}
    TailSink& operator=(const TailSink&) = delete;
    void put(const u8* p, u32 n) override {
        if (!at) { if (n < 28) REFUSE("OBJS too short"); objsHead(p, size, S); tail = M.A.get(size - S.ct); }
        u32 e = at + n, s = at > S.off ? at : S.off, t = e < S.ct ? e : S.ct;
        if (s < t) {
            M.spillPut(p + (s - at), t - s);
            for (u32 x = s; x < t; x++) {
                u32 j = (x - S.off) & 3; part[j] = p[x - at]; if (j < 3) continue;
                u32 a = rd(part); if (a < 28 || (ri && a <= prev)) REFUSE("record table");  // every record after the header, in order
                prev = a; ri++;
            }
        }
        s = at > S.ct ? at : S.ct; if (e > s) memcpy(tail + (s - S.ct), p + (s - at), e - s);
        at = e;
    }
};
struct CopySink : Sink {  // records straight to the output; keeps the first bytes of the lots' group records and of the task list
    Merge& M; u32 at, ri, tsc, tscEnd; u8 hd[5];
    CopySink(Merge& m, u32 t) : M(m), at(0), ri(0), tsc(t), tscEnd(0) {}
    CopySink& operator=(const CopySink&) = delete;
    void put(const u8* p, u32 n) override {
        u32 e = at + n, s = at > 28 ? at : 28, t = e < M.B.off ? e : M.B.off; if (s < t) M.put(p + (s - at), t - s);
        for (u32 i = 0; i < M.nLots; i++) for (int j = 0; j < M.lots[i].nc; j++) {
            u32 a = M.lots[i].candAt[j]; for (u32 x = 0; x < 13; x++) if (a + x >= at && a + x < e) M.lots[i].got[j][x] = p[a + x - at];
        }
        for (; ri < M.B.n; ri++) {  // tag and class of each record; a record's head may span two pieces
            u32 a = M.saveOff(ri); if (a >= e) break;
            for (u32 x = 0; x < 5; x++) if (a + x >= at && a + x < e) hd[x] = p[a + x - at];
            if (a + 5 > e) break;
            M.mapCheck(ri, hd);
            if (hd[0] != Object || rd(hd + 1) != tsc) continue;
            if (M.tscRec >= 0) REFUSE("the save has two task lists");
            M.tscRec = (int)ri; M.tscAt = a + 5; tscEnd = ri + 1 < M.B.n ? M.saveOff(ri + 1) : M.B.off;
            if (tscEnd < M.tscAt) REFUSE("task list record");
            if (tscEnd - M.tscAt > TSC_CAP) tscEnd = M.tscAt + TSC_CAP;
        }
        if (M.tscRec >= 0) for (u32 x = M.tscAt > at ? M.tscAt : at; x < e && x < tscEnd; x++) M.tscBuf[x - M.tscAt] = p[x - at], M.tscGot = x - M.tscAt + 1;
        at = e;
    }
};
// The save records the maps name, as they stream by: each must be an object record of the class its map line names. EA's own entry
// for an object listed twice is a reference record (docs/handoff/save-merge-re-1222.md B1), an object that threw an empty record.
void Merge::mapCheck(u32 ri, const u8* hd) {
    for (; mc < nOrd && mapAll[ord[mc]].save == ri; mc++) {
        const Map& m = mapAll[ord[mc]]; u32 c = rd(hd + 1);
        if (hd[0] != Object || c >= B.nc || !is(B.c[c], m.cn)) REFUSE("lot %llX: map names save record %u, which is not an object of class %s", lots[m.lot].id, ri, m.cn);
    }
}
Entry* must(Entry* e, const char* what) { if (!e) REFUSE("the save has no %s", what); return e; }

void Merge::readBase() {
    base = readIndex(in, A); Entry* oe = must(find(base, T_OBJS, ANY, 0, true), "OBJS");
    spillOpen(); TailSink t(*this, B, oe->mem); stream(in, *oe, t); if (!t.tail || t.at != oe->mem) REFUSE("OBJS size");
    if (t.ri != B.n || (B.n && t.prev >= B.off)) REFUSE("record table");
    spillEnd(); objsTables(0, t.tail, B, A);
    for (u32 i = 0; i < nLots; i++) {
        Lot& L = lots[i];
        for (u32 j = 0; j < L.nm && mapChecks(); j++) if (L.m[j].save >= B.n) REFUSE("lot %llX: map names save record %u of %u", L.id, L.m[j].save, B.n);
        u32 mark = A.n; Entry* e = must(find(base, T_LOT, 0, L.id), "record for a lot of the job"); u8* r = load(in, *e);
        // an empty record; its group must be a ScriptObjectGroup holding this lot's id (run(), after the records were streamed)
        LotLay Y = lotLayout(r, e->mem, L.id);
        if (Y.count || Y.end != Y.objs || rd(r + Y.group) >= B.n) REFUSE("lot %llX is not empty in the save", L.id);
        L.cand[0] = rd(r + Y.group); L.nc = 1;
        A.n = mark;
    }
    if (!mapChecks()) return;
    ord = A.of<u32>(nMap); nOrd = nMap; for (u32 i = 0; i < nMap; i++) ord[i] = i;
    g_sortMaps = mapAll; qsort(ord, nOrd, sizeof *ord, byToken);
    for (u32 i = 1; i < nOrd; i++) {
        const Map &x = mapAll[ord[i - 1]], &y = mapAll[ord[i]];
        if (x.page == y.page && x.lot == y.lot) REFUSE("lot %llX: token %u mapped twice", lots[x.lot].id, x.page);
    }
    qsort(ord, nOrd, sizeof *ord, byRecord);
    for (u32 i = 1; i < nOrd; i++) {
        const Map &x = mapAll[ord[i - 1]], &y = mapAll[ord[i]];
        if (x.save == y.save && x.lot == y.lot) REFUSE("lot %llX: save record %u is named by two tokens", lots[x.lot].id, x.save);
    }
}
void Merge::readJob(const wchar_t* path) {
    File f; f.openRead(path); if (f.size > 1u << 20) REFUSE("job too big");
    u32 n = (u32)f.size; char* t = (char*)A.get(n + 1); f.readAt(0, t, n); t[n] = 0;
    auto wide = [&](const char* s) { int k = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, s, -1, 0, 0); if (k < 2) REFUSE("job: bad path"); wchar_t* w = A.of<wchar_t>(k); MultiByteToWideChar(CP_UTF8, 0, s, -1, w, k); return w; };
    u32 left = 0; for (u32 i = 0; i + 4 < n; i++) left += !memcmp(t + i, "map ", 4);
    if (left > MAX_MAP) REFUSE("job: too many maps");
    lots = A.of<Lot>(MAX_LOTS); Map* maps = A.of<Map>(left); mapAll = maps; bool first = true, done = false; work = 0;
    for (char *s = t, *nx; *s && !done; s = nx) {
        char* e = strchr(s, '\n'); nx = e ? e + 1 : s + strlen(s); if (e) *e = 0; else e = nx;
        if (e > s && e[-1] == '\r') e[-1] = 0;
        u64 id = 0; u32 a = 0, b = 0; int k = 0; Lot* L = nLots ? &lots[nLots - 1] : 0;
        if (first) { if (strcmp(s, "savemerge 2")) REFUSE("job version"); first = false; }
        else if (!strncmp(s, "work ", 5) && !work) work = wide(s + 5);
        else if (!strncmp(s, "out ", 4) && !outPath) outPath = wide(s + 4);
        else if (sscanf_s(s, "lot %llx npc %n", &id, &k) == 1 && k && s[k]) {
            if (nLots == MAX_LOTS) REFUSE("job: too many lots");
            for (u32 i = 0; i < nLots; i++) if (lots[i].id == id) REFUSE("job: lot %llX twice", id);
            L = &lots[nLots++]; memset(L, 0, sizeof *L); L->id = id; L->m = maps; L->page = wide(s + k);
        }
        else if (!strncmp(s, "lot ", 4)) REFUSE("job: only npc lots are ever merged");
        else if (L && sscanf_s(s, "map %u %u %n", &a, &b, &k) == 2 && k && left) {
            const char* cn = s + k; if (!*cn || strchr(cn, ' ')) REFUSE("job: a map line without its class");
            Map& m = *maps++; left--; m.page = a; m.save = b; m.lot = nLots - 1; m.cn = cn; L->nm++; nMap++;
        }
        else if (!strcmp(s, "end")) done = true;
        else REFUSE("job: bad line");
    }
#ifdef SAVEMERGE_TEST
    const bool noLots = g_smNoLots;
#else
    const bool noLots = false;
#endif
    if (!done || !work || !outPath || (!nLots && !noLots)) REFUSE("job is incomplete");
    size_t wl = wcslen(work); if (wcslen(outPath) != wl + 6 || wcsncmp(outPath, work, wl) || wcscmp(outPath + wl, L".merge")) REFUSE("job: out is not <work>.merge");
}
void Merge::run() {
    wb = A.get(IO); ib = A.get(IO); ring = A.get(RING); rec = A.get(RECBUF); sb = A.get(IO);
    in.openRead(work); readBase();
    ix = A.of<Entry>(base.n + nLots);
    newOff = A.of<u32>(NEW_RECORDS); newCls = A.get(NEW_CLASS_BYTES); add = A.of<Add>(NEW_CLASSES); newKeys = A.get(16 * NEW_KEYS);
    out = CreateFileW(outPath, GENERIC_WRITE, 0, 0, CREATE_NEW, 0, 0);
    if (out == INVALID_HANDLE_VALUE) FAILED_("create: error %lu", GetLastError());
    made = true;
    const u8 zero[96] = {0}; put(zero, 96);  // the real header is written last: a killed writer leaves no valid package
    auto merged = [&](const Entry& e) {
        if (e.type == T_OBJS) return true;
        for (u32 i = 0; i < nLots; i++) if (instOf(e) == lots[i].id && ((e.type == T_LOT && !e.group) || (e.type == T_KEYS && e.group == KEYS_GROUP))) return true;
        return false;
    };
    for (u32 i = 0; i < base.n; i++) {
        Entry e = base.e[i]; if (merged(e)) continue;
        u32 from = e.off, left = bytesOf(e); e.off = (u32)wpos; ix[nIx++] = e;
        while (left) { u32 n = left < IO ? left : IO; in.readAt(from, ib, n); put(ib, n); from += n; left -= n; }
    }
    objsAt = (u32)wpos; put(zero, 28);
    u32 tsc = ANY; for (u32 i = 0; i < B.nc; i++) if (is(B.c[i], "ScriptCore.TaskStateCollection")) tsc = i;
    tscBuf = A.get(TSC_CAP);
    for (u32 i = 0; i < nLots; i++) for (int j = 0; j < lots[i].nc; j++) lots[i].candAt[j] = saveOff(lots[i].cand[j]);
    Entry* oe = find(base, T_OBJS, ANY, 0, true); CopySink cs(*this, tsc); stream(in, *oe, cs);
    if (mc != nOrd) FAILED_("map check: %u of %u maps seen", mc, nOrd);
    if (tscRec >= 0) for (u32 i = 0; saveFree < 0 && i < tscGot / 4; i++) if (taskFree(tscBuf, tscGot, i)) saveFree = (int)i;
    for (u32 i = 0; i < nLots; i++) {
        Lot& L = lots[i]; L.group = -1;
        for (int j = 0; j < L.nc; j++) {
            u8* g = L.got[j]; u32 c = rd(g + 1); if (g[0] != Object || c >= B.nc || !is(B.c[c], "ScriptCore.ScriptObjectGroup") || rd64(g + 5) != L.id) continue;
            if (L.group >= 0 && L.group != (int)L.cand[j]) REFUSE("lot %llX has two script groups", L.id);
            L.group = (int)L.cand[j];
        }
        if (L.group < 0) REFUSE("lot %llX has no script group in the save", L.id);
    }
    for (u32 i = 0; i < nLots; i++) records(lots[i]);
    u32 h[7] = {1280, 0, B.nc + nAdd, B.n + nNew, 0, 0, 0}, nk = B.nk + nNewKeys; memcpy(&h[1], "OBJS", 4);
    h[5] = (u32)wpos - objsAt;
    for (u64 at = 0, left = 4ull * B.n; left;) { u32 k = left < IO ? (u32)left : IO; spillRead(at, sb, k); put(sb, k); at += k; left -= k; }
    spCount = 0; CloseHandle(sp); sp = INVALID_HANDLE_VALUE; put(newOff, 4 * nNew);
    h[4] = (u32)wpos - objsAt; put(B.cls, B.kt - B.ct); put(newCls, newClsN);
    h[6] = (u32)wpos - objsAt; put(&nk, 4); put(B.keys, 16 * B.nk); put(newKeys, 16 * nNewKeys);
    putAt(objsAt, (const u8*)h, 28);
    addIndex(oe->type, oe->group, instOf(*oe), objsAt, (u32)wpos - objsAt);
    for (u32 i = 0; i < nLots; i++) lotRecord(lots[i]);
    u32 at = (u32)wpos, noFlags = 0; put(&noFlags, 4); put(ix, nIx * (u32)sizeof(Entry));
    u8 head[96]; memcpy(head, base.head, 96); wr(head + 36, nIx); wr(head + 44, (u32)wpos - at); wr(head + 64, at);
    flush(); if (!FlushFileBuffers(out)) FAILED_("flush: error %lu", GetLastError());
    poll(); putAt(0, head, 96); if (!FlushFileBuffers(out)) FAILED_("flush: error %lu", GetLastError());
    if (!CloseHandle(out)) FAILED_("close: error %lu", GetLastError());
    out = INVALID_HANDLE_VALUE;
}
}  // namespace

#ifdef SAVEMERGE_TEST
bool g_smNoLots = false, g_smMapChecksOff = false;
long long g_smWriteBudget = -1, g_smKillAt = -1;
#endif
const char* SaveMergeWhy() { return g_why; }
unsigned SaveMergePeak() { return g_peak; }

int SaveMergeRun(const wchar_t* job, volatile long* cancel) {
    g_why[0] = 0; int code = SM_OK; wchar_t made[1024] = {0};
    try {
        Merge m; m.cancel = cancel;
        try { m.readJob(job); if (wcslen(m.outPath) >= 1024) REFUSE("job: path too long"); m.run(); }
        catch (Fail& f) { code = f.code; }
        if (m.made) wcscpy_s(made, m.outPath);
    } catch (Fail& f) { code = f.code; }
    // the writer's arena is freed by now
    if (code == SM_OK) if (const char* bad = SaveMergeVerify(job)) { strncpy_s(g_why, bad, _TRUNCATE); code = SM_REFUSED; }
    if (code != SM_OK && made[0]) DeleteFileW(made);
    return code;
}
