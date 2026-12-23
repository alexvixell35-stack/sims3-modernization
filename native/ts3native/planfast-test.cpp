// Offline test of planfast.cpp: the game's own table clear (0x61C020), polygon test (0x67B190) and footprint set (insert 0x628340), copied read-only from TS3W.exe to their
// own addresses, against ours. The memory after a clear and every polygon answer must be the same; both are timed.
//   out\planfast-test.exe "<path>\TS3W.exe" [rounds, default 20]
#define TS3NATIVE_NO_DLLMAIN
#include "ts3native.cpp"
#include <assert.h>

static DWORD g_seed = 7;
static DWORD Rnd(DWORD n) { g_seed = g_seed * 1103515245 + 12345; return ((g_seed >> 8) & 0xFFFFFF) % n; }
static const u8* g_img;
static const u8* At(DWORD va) {
    const DWORD pe = *(const DWORD*)(g_img + 0x3C), base = *(const DWORD*)(g_img + pe + 0x34);
    const u8* s = g_img + pe + 24 + *(const WORD*)(g_img + pe + 20);
    for (int i = 0; i < *(const WORD*)(g_img + pe + 6); i++, s += 40)
        if (va - base - *(const DWORD*)(s + 12) < *(const DWORD*)(s + 16)) return g_img + *(const DWORD*)(s + 20) + (va - base - *(const DWORD*)(s + 12));
    return NULL;
}
static const DWORD kAreas[] = {0x4E0000, 0x610000, 0x620000, 0x670000, 0x7C0000, 0xF70000, 0xF90000, 0x1060000, 0x1070000};
static int Parent() {
    for (int i = 0; i < 40; i++) {
        STARTUPINFOW si = {sizeof(si)};
        PROCESS_INFORMATION pi;
        wchar_t cmd[2000];
        swprintf_s(cmd, L"%s mapped", GetCommandLineW());
        if (!CreateProcessW(NULL, cmd, NULL, NULL, TRUE, CREATE_SUSPENDED, NULL, NULL, &si, &pi)) return 2;
        bool ok = true;
        for (DWORD at : kAreas) ok = ok && VirtualAllocEx(pi.hProcess, (void*)(uintptr_t)at, 0x10000, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE);
        DWORD r = 2;
        if (ok) ResumeThread(pi.hThread), WaitForSingleObject(pi.hProcess, INFINITE), GetExitCodeProcess(pi.hProcess, &r);
        else TerminateProcess(pi.hProcess, 2);
        CloseHandle(pi.hThread), CloseHandle(pi.hProcess);
        if (ok) return (int)r;
    }
    printf("the game's addresses stayed taken\n");
    return 2;
}
static double Ms(LONGLONG t) { LARGE_INTEGER f; QueryPerformanceFrequency(&f); return (double)t * 1000 / (double)f.QuadPart; }

enum { CELL = 0x50, NODE = 0x50, BUCKETS = 10007, AREA = 48 << 20 };
static DWORD g_nodeVt[16], g_cellVt[2], g_deleted;
static void __fastcall Deleted(void*, void*, DWORD) { g_deleted++; }
static void Table(u8* m, int cells) {  // [0 .. 0x9C90) the table, then cells and nodes at random places
    memset(m, 0, AREA);
    *(DWORD*)(m + 0x9C84) = 0xFFFFFFFF, *(DWORD*)(m + 0x9C88) = cells;
    static u8* slot[2 * 60000];
    const int slots = (AREA - 0x10000) / 0x60;
    static bool used[(AREA - 0x10000) / 0x60];
    memset(used, 0, sizeof(used));
    for (int i = 0; i < cells * 2; i++) {
        DWORD k;
        do k = Rnd(slots); while (used[k]);
        used[k] = true, slot[i] = m + 0x10000 + k * 0x60;
    }
    for (int i = 0; i < cells; i++) {
        u8 *c = slot[i], *n = slot[cells + i];
        const DWORD b = Rnd(BUCKETS);
        u8** head = (u8**)(m + 0x28 + b * 4);
        *(void**)c = g_cellVt, *(void**)(c + 0x24) = g_cellVt;
        *(LONG*)(c + 0x28) += 1;
        *(u8**)(c + 0x2C) = *head ? *head + 0x2C : NULL, *head = c;
        *(u8**)(c + 0x38) = n;
        *(void**)n = g_nodeVt, *(DWORD*)(n + 0x30) = 0x00F00000 | Rnd(0x10000);
        *(float*)(n + 0x20) = 3.0f, *(float*)(n + 0x24) = 4.0f;
        *(DWORD*)(n + 0x34) = 1, *(DWORD*)(n + 0x38) = 2, *(DWORD*)(n + 0x3C) = 3;
        if (i && Rnd(4)) {  // the parent, held once more
            u8* p = slot[Rnd(i)];
            *(u8**)(n + 0x1C) = p, ++*(LONG*)(p + 0x28);
        }
    }
}
typedef void(__fastcall* ClearFn)(void*, void*, DWORD);
static void Clears(int rounds) {
    u8* m = (u8*)VirtualAlloc(NULL, AREA, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    u8* start = (u8*)VirtualAlloc(NULL, AREA, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    u8* want = (u8*)VirtualAlloc(NULL, AREA, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    assert(m && start && want);
    g_nodeVt[1] = 0x61B440, g_nodeVt[15] = 0x61B170, g_cellVt[0] = (DWORD)(uintptr_t)&Deleted;
    const ClearFn clear = (ClearFn)(uintptr_t)0x61C020;
    static const int kCells[] = {0, 1, 3, 12, 17, 40, 400, 4000, 20000, 60000};
    u8 old[8], jump[8] = {0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90};
    memcpy(old, (void*)(uintptr_t)PLF_LOOP, 8);
    *(LONG*)(jump + 1) = (LONG)((uintptr_t)PlfClearStub - (PLF_LOOP + 5));
    g_plfLoopEnd = PLF_LOOPEND;
    for (int cells : kCells) {
        double ms[3] = {};
        for (int r = 0; r < rounds; r++) {
            Table(m, cells);
            memcpy(start, m, AREA);
            DWORD deleted = 0;
            for (int way = 0; way < 3; way++) {  // the game's loop, ours in its order, ours loading ahead
                memcpy(m, start, AREA);
                memcpy((void*)(uintptr_t)PLF_LOOP, way ? jump : old, 8);
                FlushInstructionCache(GetCurrentProcess(), (void*)(uintptr_t)PLF_LOOP, 8);
                ts3native_planfast.mode = way == 2;
                g_deleted = 0;
                const LONGLONG t = PdNow();
                clear(m, NULL, 0);
                ms[way] += Ms(PdNow() - t);
                if (!way) memcpy(want, m, AREA), deleted = g_deleted;
                else assert(g_deleted == deleted && !memcmp(want, m, AREA));
            }
            assert(deleted == (DWORD)cells);
        }
        printf("clear, %5d cells: game %.3f ms, our loop %.3f ms, loading ahead %.3f ms; same memory\n", cells, ms[0] / rounds, ms[1] / rounds, ms[2] / rounds);
    }
    memcpy((void*)(uintptr_t)PLF_LOOP, old, 8);
}
static void Polys(int rounds) {
    g_plfPoly = (PlfPolyFn)(uintptr_t)PLF_POLY, g_plfInside = (PlfInsideFn)(uintptr_t)PLF_INSIDE, g_plfCross = (PlfCrossFn)(uintptr_t)PLF_CROSS;
    g_plfEps = *(const float*)(uintptr_t)PLF_EPS;
    static float v[3][64][2], seg[4096][4];
    static u8 a[4096], b[4096];
    double ns[2] = {};
    int hits = 0, n = 0;
    for (int r = 0; r < rounds * 50; r++) {
        u8* polys[3][4];
        const int count = 1 + Rnd(3), pts = 3 + Rnd(r & 1 ? 5 : 60);
        for (int k = 0; k < count; k++) {
            const float cx = (float)Rnd(100), cy = (float)Rnd(100), size = 5.0f + Rnd(40);
            for (int i = 0; i < pts; i++) {
                const double w = 6.2831853 * i / pts, len = size * (0.6 + Rnd(40) / 100.0);
                v[k][i][0] = cx + (float)(cos(w) * len), v[k][i][1] = cy + (float)(sin(w) * len);
                if (r % 5 == 0) v[k][i][0] = floorf(v[k][i][0]), v[k][i][1] = floorf(v[k][i][1]);  // straight and touching edges
            }
            polys[k][0] = (u8*)v[k], polys[k][1] = polys[k][2] = (u8*)v[k][pts];
        }
        u8* set[2] = {(u8*)polys, (u8*)(polys + count)};
        for (int i = 0; i < 4096; i++) {
            float* s = seg[i];
            s[0] = Rnd(12000) / 100.0f - 10, s[1] = Rnd(12000) / 100.0f - 10;
            s[2] = s[0] + (float)((int)Rnd(2000) - 1000) / 100.0f, s[3] = s[1] + (float)((int)Rnd(2000) - 1000) / 100.0f;
            if (r % 5 == 0) for (int k = 0; k < 4; k++) s[k] = floorf(s[k]);
            if (i % 64 == 0) s[2] = s[0], s[3] = s[1];
        }
        LONGLONG t = PdNow();
        for (int i = 0; i < 4096; i++) a[i] = g_plfPoly(NULL, NULL, set, seg[i], seg[i] + 2);
        ns[0] += Ms(PdNow() - t) * 1e6, t = PdNow();
        for (int i = 0; i < 4096; i++) b[i] = PlfCrosses(NULL, set, seg[i], seg[i] + 2);
        ns[1] += Ms(PdNow() - t) * 1e6;
        for (int i = 0; i < 4096; i++, n++) {
            hits += a[i];
            if (a[i] != b[i]) printf("segment %g %g to %g %g: game %d, ours %d\n", seg[i][0], seg[i][1], seg[i][2], seg[i][3], a[i], b[i]);
            assert(a[i] == b[i]);
        }
    }
    printf("polygons: %d answers the same (%d hits), game %.0f ns, ours %.0f ns\n", n, hits, ns[0] / n, ns[1] / n);
}
// The lot edges, on sets that the game fills, walks and frees itself: every tile gets the answer of its own rectangle.
struct EdgeThing { void **vt, **ask; int kind, says, tile, refs; };
static EdgeThing g_things[64];
static int g_thingN, g_nodes, g_walks, g_alongY;
static DWORD __fastcall EdgeHold(EdgeThing* t) { return ++t->refs; }
static DWORD __fastcall EdgeDrop(EdgeThing* t) { return --t->refs; }
static DWORD __fastcall EdgeKind(u8* p) { return ((EdgeThing*)(p - 4))->kind; }
static DWORD __fastcall EdgeAsk(u8* p, void*, DWORD) { return ((EdgeThing*)(p - 4))->says; }
static void* __cdecl EdgeNew(DWORD size) { g_nodes++; return malloc(size); }
static void __cdecl EdgeFree(void* p) { if (p) g_nodes--, free(p); }
static DWORD __fastcall EdgeRect(void*, void*, void*, float x0, float y0, float x1, float y1, u8* list, DWORD) {
    typedef void(__fastcall* InsertFn)(void* set, void*, void* at, EdgeThing** what, DWORD);
    const float from = g_alongY ? y0 : x0, to = g_alongY ? y1 : x1;
    assert(!*(DWORD*)(list + 0x14));  // the game's rectangle search says "found" by this count
    g_walks++;
    for (int i = 0; i < g_thingN; i++) {
        EdgeThing* t = &g_things[i];
        DWORD at[2];
        if (t->tile + 0.6f > from && t->tile + 0.4f < to) ((InsertFn)(uintptr_t)0x628340)(list, NULL, at, &t, 0);
    }
    return *(DWORD*)(list + 0x14) != 0;
}
static void Jump(DWORD at, void* to) { *(u8*)(uintptr_t)at = 0xE9, *(LONG*)(uintptr_t)(at + 1) = (LONG)((uintptr_t)to - (at + 5)); }
static void Edges(int rounds) {
    static void *vt[64], *ask[8];
    Jump(0x4E3F90, (void*)EdgeNew), Jump(0x4E3F70, (void*)EdgeFree);
    vt[0x90 / 4] = (void*)EdgeHold, vt[0x94 / 4] = (void*)EdgeDrop, ask[2] = (void*)EdgeKind, ask[7] = (void*)EdgeAsk;
    g_plfRect = EdgeRect, g_plfFree = (PlfFreeFn)(uintptr_t)PLF_FREE, g_plfNext = (PlfNextFn)(uintptr_t)PLF_NEXT;
    ts3native_planfast.check = 1;
    int tiles = 0, blocked = 0, walks[2] = {};
    for (int r = 0; r < rounds * 100; r++) {
        const int end = 2 + Rnd(63), edge = Rnd(4);
        g_thingN = Rnd(4) ? Rnd(12) : Rnd(64), g_alongY = edge & 1;
        for (int i = 0; i < g_thingN; i++) g_things[i] = {vt, ask, (int)Rnd(32), (int)Rnd(2), (int)Rnd(end), 0};
        for (int mode = 0; mode < 2; mode++) {
            u8 list[0x1C] = {};
            *(u8**)(list + 4) = *(u8**)(list + 8) = list + 4;
            ts3native_planfast.mode = mode, t_plf.list = NULL, g_walks = 0;
            for (int t = 1; t < end; t++) {
                PlfEmpty(list);
                const float a = (float)t, b = a + 1;
                const DWORD hit = g_alongY ? PlfTile(NULL, NULL, -0.1f, a, 0.5f, b, list, 0, edge, t, end) : PlfTile(NULL, NULL, a, -0.1f, b, 0.5f, list, 0, edge, t, end);
                bool want = false;
                for (int i = 0; i < g_thingN; i++) {
                    const EdgeThing& g = g_things[i];
                    const DWORD kind = (DWORD)g.kind - 1;
                    if (g.tile == t && kind <= 0x1C) want |= kPlfKinds[kind] == 0 || (kPlfKinds[kind] == 1 && g.says);
                }
                assert(((u8)hit && PlfBlocks(list)) == want);
                tiles++, blocked += want;
            }
            PlfEmpty(list), walks[mode] += g_walks;
            assert(!g_nodes);
            for (int i = 0; i < g_thingN; i++) assert(!g_things[i].refs);
        }
    }
    assert(!ts3native_planfast.bad && ts3native_planfast.checks);
    ts3native_planfast.check = 0;
    printf("lot edges: %d tiles the same (%d blocked), walks %d -> %d; the game's sets are left empty\n", tiles, blocked, walks[0], walks[1]);
}
static LONG WINAPI Fault(EXCEPTION_POINTERS* e) {
    const DWORD* sp = (const DWORD*)(uintptr_t)e->ContextRecord->Esp;
    printf("fault %08lX at %08lX, address %08lX, eax %08lX ecx %08lX esi %08lX, stack %08lX %08lX %08lX\n", e->ExceptionRecord->ExceptionCode, e->ContextRecord->Eip,
           (DWORD)e->ExceptionRecord->ExceptionInformation[1], e->ContextRecord->Eax, e->ContextRecord->Ecx, e->ContextRecord->Esi, sp[0], sp[1], sp[2]);
    return EXCEPTION_EXECUTE_HANDLER;
}
int wmain(int argc, wchar_t** argv) {
    setvbuf(stdout, NULL, _IONBF, 0);
    SetUnhandledExceptionFilter(Fault);
    if (argc < 2) return printf("planfast-test <TS3W.exe> [rounds]\n"), 1;
    if (wcscmp(argv[argc - 1], L"mapped")) return Parent();
    HANDLE f = CreateFileW(argv[1], GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    HANDLE m = f == INVALID_HANDLE_VALUE ? NULL : CreateFileMappingW(f, NULL, PAGE_READONLY, 0, 0, NULL);
    g_img = m ? (const u8*)MapViewOfFile(m, FILE_MAP_READ, 0, 0, 0) : NULL;
    if (!g_img) return printf("cannot read the exe\n"), 1;
    for (DWORD area : kAreas)
        for (DWORD at = area; at < area + 0x10000; at += 0x200)
            if (const u8* p = At(at)) memcpy((void*)(uintptr_t)at, p, 0x200);
    *(u8*)(uintptr_t)0xF7E8B8 = 0xE9;  // the game's memset sits in MSVCR80, which is not loaded here
    *(LONG*)(uintptr_t)0xF7E8B9 = (LONG)((uintptr_t)&memset - 0xF7E8BD);
    const int rounds = argc > 3 ? _wtoi(argv[2]) : 20;
    QueryPerformanceFrequency(&g_qpf);
    Edges(rounds);
    Polys(rounds);
    Clears(rounds);
    printf("ok\n");
    return 0;
}
