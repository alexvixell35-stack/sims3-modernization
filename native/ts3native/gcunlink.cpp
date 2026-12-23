// [GcUnlink] (2026-12-23): the garbage collector's sweep takes emptied blocks off a free list in one walk. Included by ts3native.cpp after wastar.cpp. docs/2059.
//
// The game's collector keeps its free lists from one collection to the next. A block of small objects in which nothing lives any more goes back to
// the heap, and its free slots must leave the list first: 0xE50070 calls 0xE4FF00, which walks the list from its head until it has met them all.
// That is one walk for each emptied block. With a long list and many emptied blocks (after a save, or when a crowd of objects dies at once) the
// sweep of one size takes seconds. The collector looks at its time limit only between two blocks.
// [measured, Icopolis: 7.2 s of the sim thread in this loop during one save; stall traces inside it of 0.5 to 1.3 s in play]
// Fix: when the walks of one size have passed BatchAfter entries in a sweep, its emptied blocks wait. One walk takes the slots of all of them off
// the list, then the blocks go to the heap: when the sweep comes to another size, or at its end. The same list and the same blocks as before.
// Between two time slices the game may use a slot of a block that waits: that marks the block with the collection's number (+0x18), and it stays.
// A collection starts only after the sweep before it has ended (0xE49F10), so nothing waits across two of them.
// Block header (docs/199, docs/290): +0 words of a slot, +0x14 kind, +0x18 number of the last collection it was used in, +0x1C marks, +0x9C free slots.
// Export ts3native_gcunlink (first LONG = runtime switch, --ab gcunlink; 0 = the game's walk, timed). Log "gc unlink:".
static const DWORD GUL_WALK_SITE = TS3A(0x00E500FF), GUL_WALK = TS3A(0x00E4FF00), GUL_FREE_SITE = TS3A(0x00E50108), GUL_FREE = TS3A(0x00E49730),
                   GUL_SWEEP_SITE = TS3A(0x00E49F81), GUL_SWEEP = TS3A(0x00E50380), GUL_COUNT = TS3A(0x00E4FEB0), GUL_KINDS = TS3A(0x01194868),
                   GUL_TOP = TS3A(0x01233318), GUL_NUMBER = TS3A(0x011F2F90);
struct GcUnlinkCounters { volatile LONG mode; LONG batchAfter, sweeps, blocks[2], us[2], stepMaxUs[2], sweepMaxUs[2], batches, batched, stayed, lost, mostEntries; };  // [mode]
extern "C" __declspec(dllexport) GcUnlinkCounters ts3native_gcunlink = {};
typedef void*(__cdecl* GulWalkFn)(u8* block, u8* header, DWORD words, void* list);
typedef LONG(__cdecl* GulCountFn)(u8* header, DWORD words);
typedef void(__cdecl* GulFreeFn)(u8* block);
typedef int(__cdecl* GulSweepFn)(void* stop, int ignoreOld);
static GulFreeFn g_gulFree;
static struct { u8* block[32768]; LONG n, entries, sweepUs, sweepBlocks, sweepBatched; DWORD kind, words, number; bool waits; } g_gul;  // under the collector's lock
static DWORD g_gulPages[0x8000];  // a bit for each 4 KB page: its block goes

static u8* GulHeader(const u8* block) {
    const DWORD a = (DWORD)(uintptr_t)block;
    return ((u8***)(uintptr_t)GUL_TOP)[a >> 22][a >> 12 & 0x3FF];
}
static bool GulPage(const void* p) { return (g_gulPages[(DWORD)(uintptr_t)p >> 17] >> ((DWORD)(uintptr_t)p >> 12 & 31) & 1) != 0; }

// All blocks that wait leave `list`; returns its new head
static void* GulDrop(void* list) {
    GcUnlinkCounters& c = ts3native_gcunlink;
    LONG n = 0, slots = 0, passed = 0;
    for (LONG i = 0; i < g_gul.n; i++) {
        u8 *const b = g_gul.block[i], *const h = GulHeader(b);
        const DWORD *const marks = (DWORD*)(h + 0x1C), *const freeSlots = (DWORD*)(h + 0x9C);
        bool dead = *(DWORD*)(h + 0x18) != g_gul.number;
        for (int w = 0; dead && w < 32; w++) dead = !(marks[w] & ~freeSlots[w]);
        if (!dead) { c.stayed++; continue; }
        g_gulPages[(DWORD)(uintptr_t)b >> 17] |= 1u << ((DWORD)(uintptr_t)b >> 12 & 31);
        slots += ((GulCountFn)(uintptr_t)GUL_COUNT)(h, g_gul.words);
        g_gul.block[n++] = b;
    }
    void** link = &list;
    for (void** p = (void**)list; p && slots; passed++) {
        void** const next = (void**)*p;
        if (GulPage(p)) *link = next, *p = NULL, slots--;
        else link = p;
        p = next;
    }
    Max(&c.mostEntries, passed);
    c.batches++, c.batched += n, c.lost += slots, g_gul.sweepBatched += n;
    g_gul.n = 0;
    for (LONG i = 0; i < n; i++) {
        u8* const b = g_gul.block[i];
        g_gulPages[(DWORD)(uintptr_t)b >> 17] &= ~(1u << ((DWORD)(uintptr_t)b >> 12 & 31));
        g_gulFree(b);
    }
    return list;
}
static void GulDropOwn() {  // the list of the size that waits, from its place in the collector's table
    void** const list = *(void***)(uintptr_t)(GUL_KINDS + g_gul.kind * 0x14) + g_gul.words;
    *list = GulDrop(*list);
}
static void GulTime(int m, const LARGE_INTEGER& t0) {
    const LONG us = UsSince(t0);
    ts3native_gcunlink.us[m] += us, g_gul.sweepUs += us;
    Max(&ts3native_gcunlink.stepMaxUs[m], us);
}
static void* __cdecl GulWalk(u8* block, u8* header, DWORD words, void* list) {
    GcUnlinkCounters& c = ts3native_gcunlink;
    const int m = c.mode == 1;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    c.blocks[m]++, g_gul.sweepBlocks++;
    if (!m) list = ((GulWalkFn)(uintptr_t)GUL_WALK)(block, header, words, list);
    else {
        const DWORD number = *(DWORD*)(uintptr_t)GUL_NUMBER, kind = header[0x14];
        if (number != g_gul.number) g_gul.n = 0;  // cannot happen; what waited is on the sweep lists again
        if (number != g_gul.number || kind != g_gul.kind || words != g_gul.words) {
            if (g_gul.n) GulDropOwn();
            g_gul.number = number, g_gul.kind = kind, g_gul.words = words, g_gul.entries = 0;
        }
        LONG slots = ((GulCountFn)(uintptr_t)GUL_COUNT)(header, words);
        if (slots && g_gul.entries >= c.batchAfter) {
            if (g_gul.n == (LONG)_countof(g_gul.block)) list = GulDrop(list);
            g_gul.block[g_gul.n++] = block, g_gul.waits = true;
        } else {
            void** link = &list;
            for (void** p = (void**)list; p && slots; g_gul.entries++) {
                void** const next = (void**)*p;
                if (((DWORD)(uintptr_t)p ^ (DWORD)(uintptr_t)block) < 0x1000) *link = next, *p = NULL, slots--;
                else link = p;
                p = next;
            }
        }
    }
    GulTime(m, t0);
    return list;
}
static void __cdecl GulFree(u8* block) {  // the game's next call after the walk
    if (g_gul.waits) g_gul.waits = false;
    else g_gulFree(block);
}
static int __cdecl GulSweep(void* stop, int ignoreOld) {
    GcUnlinkCounters& c = ts3native_gcunlink;
    if (g_gul.n && g_gul.number != *(DWORD*)(uintptr_t)GUL_NUMBER) g_gul.n = 0;
    const int done = ((GulSweepFn)(uintptr_t)GUL_SWEEP)(stop, ignoreOld);
    if (!done) return done;
    const int m = c.mode == 1;
    if (g_gul.n) {
        LARGE_INTEGER t0;
        QueryPerformanceCounter(&t0);
        GulDropOwn();
        GulTime(m, t0);
    }
    c.sweeps++;
    Max(&c.sweepMaxUs[m], g_gul.sweepUs);
    if (g_gul.sweepUs >= 20000 || c.sweeps == 1 || !(c.sweeps & 63))
        Log("gc unlink: mode %d, sweep %ld took %ld emptied blocks off their lists in %ld us, %ld of them together; so far game %ld ms (longest step %ld us, sweep %ld), ours %ld ms (%ld, %ld), longest list walked %ld, stayed %ld, lost %ld",
            m, c.sweeps, g_gul.sweepBlocks, g_gul.sweepUs, g_gul.sweepBatched, c.us[0] / 1000, c.stepMaxUs[0], c.sweepMaxUs[0], c.us[1] / 1000, c.stepMaxUs[1], c.sweepMaxUs[1],
            c.mostEntries, c.stayed, c.lost);
    g_gul.sweepUs = g_gul.sweepBlocks = g_gul.sweepBatched = 0;
    return done;
}
static void InstallGcUnlink(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"GcUnlink", L"Enabled", 1, ini);  // 2 = installed and timed, switch off
    if (!on || !GUL_WALK_SITE || !GUL_SWEEP_SITE || !GUL_COUNT) return;
    ts3native_gcunlink.batchAfter = Clamp(GetPrivateProfileIntW(L"GcUnlink", L"BatchAfter", 4096, ini), 0, 10000000);
    g_gulFree = (GulFreeFn)(uintptr_t)GUL_FREE;
    const CallSite s[] = {{GUL_SWEEP_SITE, GUL_SWEEP, (void*)GulSweep}, {GUL_WALK_SITE, GUL_WALK, (void*)GulWalk}, {GUL_FREE_SITE, GUL_FREE, (void*)GulFree}};
    if (!PatchCalls("gc unlink", s, 3)) return;  // [GC] SubTimers=1 holds the first one: then this stays out
    ts3native_gcunlink.mode = on == 1;
    Log("gc unlink: emptied blocks leave their free list together once a size has passed %ld entries (switch %ld)", ts3native_gcunlink.batchAfter, ts3native_gcunlink.mode);
}
