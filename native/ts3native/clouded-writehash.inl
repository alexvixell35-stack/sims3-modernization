// docs/12390 job 5 step 1: hash of what one lot record reads = the object from +4 (I-119-10) plus every array reachable from
// it through arrays; no other objects. Read only: no allocation, no Mono call (none of them may run a GC or a class setup).
// Fields are not enumerated: every aligned word that passes the array test is followed (a false hit only hashes more).
// Layout: object +0 vtable, vtable +0 class; class +0x10 rank, +0x34 name, +0x38 namespace, +0x54 instance_size, +0x5C element
// size [verified, docs/207, monojit.cpp]; class +0xA6 MonoType.type [verified, arenatail.cpp]; array +8 length, +16 data.
typedef unsigned __int64 ClRwhU64;
enum { kRwhFmtNone = 0, kRwhFmtString = 1, kRwhFmtChecked = 2 };  // anything else = an unread formatter: refused
enum { kRwhOk = 0, kRwhFormatter = 1, kRwhType = 2, kRwhUnreadable = 3, kRwhTooBig = 4 };
static const unsigned kRwhMaxArrays = 1024, kRwhMaxBytes = 16u << 20, kRwhMaxInstance = 1u << 20;
struct ClRwhOut { ClRwhU64 hash; unsigned bytes; int status; int arrlen; };  // arrlen: the record itself read as an array, else -1
// Readable regions seen, one cache per hashing thread and per call: VirtualQuery costs as much as the pages left in the region
// (about 1 ms in a 256 MB one, measured offline), so each region is asked from its allocation base and only once.
static const unsigned kRwhRegions = 64;
struct ClRwhPages { uintptr_t lo[kRwhRegions], hi[kRwhRegions]; unsigned next; };

static bool ClRwhCommitted(const MEMORY_BASIC_INFORMATION& m) { return m.State == MEM_COMMIT && !(m.Protect & (PAGE_NOACCESS | PAGE_GUARD)); }
static bool ClRwhReadable(ClRwhPages& c, const void* p, size_t n) {
    const uintptr_t a = (uintptr_t)p;
    for (unsigned i = 0; i < kRwhRegions; i++)
        if (a >= c.lo[i] && a + n <= c.hi[i]) return true;
    MEMORY_BASIC_INFORMATION m, b;
    if (!VirtualQuery(p, &m, sizeof(m)) || !ClRwhCommitted(m)) return false;
    if (m.AllocationBase != m.BaseAddress && VirtualQuery(m.AllocationBase, &b, sizeof(b)) && ClRwhCommitted(b) &&
        (uintptr_t)b.BaseAddress + b.RegionSize >= (uintptr_t)m.BaseAddress + m.RegionSize)
        m = b;
    const unsigned i = c.next++ % kRwhRegions;
    c.lo[i] = (uintptr_t)m.BaseAddress, c.hi[i] = c.lo[i] + m.RegionSize;
    return a + n <= c.hi[i];
}
// Exact end of the GC block around p (set by the asi; NULL in a test without it): bytes from p to the end, 0 = no GC block.
static unsigned (*g_clRwhRoom)(const void*) = NULL;
static volatile long g_clRwhOdd;  // candidates whose class has a rank without the array type, or the reverse
static bool ClRwhInBlock(const void* p, size_t n) { return !g_clRwhRoom || n <= g_clRwhRoom(p); }
// The class of the array at word w, or NULL when w is not an array object.
static const u8* ClRwhArray(ClRwhPages& c, uintptr_t w) {
    if (w < 0x10000 || (w & 7)) return NULL;
    // GC header lookup first: most words are not heap pointers, and VirtualQuery per such word stalls the sim thread for seconds
    if (g_clRwhRoom && g_clRwhRoom((const void*)w) < 16) return NULL;
    if (!ClRwhReadable(c, (const void*)w, 16)) return NULL;
    const u8* vt = *(const u8* const*)w;
    if ((uintptr_t)vt < 0x10000 || ((uintptr_t)vt & 3) || !ClRwhReadable(c, vt, 4)) return NULL;
    const u8* k = *(const u8* const*)vt;
    if ((uintptr_t)k < 0x10000 || ((uintptr_t)k & 3) || !ClRwhReadable(c, k, 0xA8)) return NULL;
    const bool type = k[0xA6] == 0x1D || k[0xA6] == 0x14;  // SZARRAY / ARRAY
    if (type != (k[0x10] != 0)) InterlockedIncrement(&g_clRwhOdd);
    return k[0x10] && type ? k : NULL;
}
static ClRwhU64 ClRwhMix(ClRwhU64 h, const u8* p, unsigned n) {
    for (; n >= 4; n -= 4, p += 4) h = (h ^ *(const unsigned*)p) * 0x100000001B3ull;
    for (; n; n--, p++) h = (h ^ *p) * 0x100000001B3ull;
    return h;
}
static int ClRwhHashBody(const u8* obj, int fmt, ClRwhOut& o, ClRwhPages& pages) {
    const u8* seen[kRwhMaxArrays];
    unsigned count = 0, next = 0;
    if (fmt < kRwhFmtNone || fmt > kRwhFmtChecked) return kRwhFormatter;
    if (!obj || !ClRwhReadable(pages, obj, 8)) return kRwhUnreadable;
    const u8* k = *(const u8* const*)*(const u8* const*)obj;
    if (ClRwhArray(pages, (uintptr_t)obj)) seen[count++] = obj;
    else {
        unsigned size;
        if (fmt == kRwhFmtString) {
            const unsigned len = *(const unsigned*)(obj + 4);
            if (len > kRwhMaxBytes / 2) return kRwhTooBig;
            size = 8 + 2 * len;
        } else {
            size = *(const unsigned*)(k + 0x54);
            if (k[0x10] || size < 4 || size > kRwhMaxInstance) return kRwhType;
        }
        if (!ClRwhReadable(pages, obj, size) || !ClRwhInBlock(obj, size)) return kRwhUnreadable;
        o.hash = ClRwhMix(o.hash, obj + 4, size - 4), o.bytes = size - 4;
        if (fmt != kRwhFmtString)
            for (unsigned at = 4; at + 4 <= size; at += 4) {
                const uintptr_t w = *(const unsigned*)(obj + at);
                if (!ClRwhArray(pages, w)) continue;
                unsigned i = 0;
                while (i < count && seen[i] != (const u8*)w) i++;
                if (i < count) continue;
                if (count == kRwhMaxArrays) return kRwhTooBig;
                seen[count++] = (const u8*)w;
            }
    }
    for (; next < count; next++) {
        const u8* a = seen[next];
        const u8* ak = *(const u8* const*)*(const u8* const*)a;
        const unsigned len = *(const unsigned*)(a + 8), el = *(const unsigned*)(ak + 0x5C);
        if (!el || el > kRwhMaxInstance) return kRwhType;
        if (len > kRwhMaxBytes / el || o.bytes + len * el > kRwhMaxBytes) return kRwhTooBig;
        const unsigned n = len * el;
        if (!ClRwhInBlock(a, 16 + (size_t)n)) return kRwhUnreadable;  // a wrong array guess stops here, unread
        if (a == obj) o.arrlen = (int)len;
        o.hash = ClRwhMix(ClRwhMix(o.hash, a + 4, 8), a + 16, n), o.bytes += n;  // +4 bounds, +8 length
        for (unsigned at = 0; at + 4 <= n; at += 4) {
            const uintptr_t w = *(const unsigned*)(a + 16 + at);
            if (!ClRwhArray(pages, w)) continue;
            unsigned i = 0;
            while (i < count && seen[i] != (const u8*)w) i++;
            if (i < count) continue;
            if (count == kRwhMaxArrays) return kRwhTooBig;
            seen[count++] = (const u8*)w;
        }
    }
    return kRwhOk;
}
static void ClRwhHashOne(const u8* obj, int fmt, ClRwhOut& o, ClRwhPages& pages) {
    o.hash = 0xCBF29CE484222325ull, o.bytes = 0, o.arrlen = -1;
    __try {
        o.status = ClRwhHashBody(obj, fmt, o, pages);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        o.status = kRwhUnreadable;
    }
}
#pragma warning(disable : 4505)  // ClRwhTypeName: used by the test only, the log takes type names in ts3fixes
// "Namespace.Name" of the object's class for the log; "?" when unreadable.
static void ClRwhTypeName(const u8* obj, char* out, size_t cap) {
    if (!cap) return;
    size_t n = 0;
    __try {
        const u8* k = *(const u8* const*)*(const u8* const*)obj;
        for (const char* s = *(const char* const*)(k + 0x38); s && *s && n + 2 < cap; s++) out[n++] = *s;
        if (n) out[n++] = '.';
        for (const char* s = *(const char* const*)(k + 0x34); s && *s && n + 1 < cap; s++) out[n++] = *s;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        n = 0;
    }
    if (!n && cap > 1) out[n++] = '?';
    out[n] = 0;
}
// All records, on up to 8 threads while the caller waits. The threads only read and have ended when this returns.
struct ClRwhJob { const u8* const* objs; const int* fmts; ClRwhOut* out; long n; volatile long next; };
static DWORD WINAPI ClRwhWorker(void* p) {
    ClRwhJob& j = *(ClRwhJob*)p;
    ClRwhPages pages = {};
    for (long i; (i = InterlockedIncrement(&j.next) - 1) < j.n;) ClRwhHashOne(j.objs[i], j.fmts[i], j.out[i], pages);
    return 0;
}
static void ClRwhHashAll(const u8* const* objs, const int* fmts, int n, ClRwhOut* out, int threads) {
    ClRwhJob j = {objs, fmts, out, n, 0};
    HANDLE h[7];
    int made = 0;
    for (; made < threads - 1 && made < 7; made++)
        if (!(h[made] = CreateThread(NULL, 0, ClRwhWorker, &j, 0, NULL))) break;
    ClRwhWorker(&j);  // the caller works too, so no thread at all is still a full pass
    if (made) WaitForMultipleObjects((DWORD)made, h, TRUE, INFINITE);
    while (made) CloseHandle(h[--made]);
}
