// Selftest of [StiltPlace] (stiltplace.cpp, docs/2994): a small copy of EA's 0xCAECA0 with its frame and its two calls, before and after the patch.
static struct { int removed, ended; DWORD lot, diagonal, neighbours, undo, last; StpCell a, b; } g_stpT;
static char __cdecl StptRemove(DWORD lot, const StpCell* a, const StpCell* b, DWORD diagonal, DWORD neighbours, DWORD undo, DWORD last) {
    g_stpT.removed++;
    g_stpT.lot = lot, g_stpT.diagonal = diagonal, g_stpT.neighbours = neighbours, g_stpT.undo = undo, g_stpT.last = last, g_stpT.a = *a, g_stpT.b = *b;
    return 1;
}
static void __cdecl StptEnd(DWORD lot, DWORD arg) { assert(lot == 5 && !arg); g_stpT.ended++; }
static void TestStiltPlace() {
    // place(lot, a, b, written): sub esp,40h; push 9, 8, 0, 3, b, a, lot; call remove; add esp,1Ch; jmp +101h; ...
    static const u8 head[] = {0x83, 0xEC, 0x40, 0x6A, 9, 0x6A, 8, 0x6A, 0, 0x6A, 3, 0xFF, 0x74, 0x24, 0x5C, 0xFF, 0x74, 0x24, 0x5C, 0xFF, 0x74, 0x24, 0x5C, 0xE8, 0, 0, 0, 0, 0x83, 0xC4, 0x1C, 0xE9, 0, 0, 0, 0};
    // mov al,[esp+50h] (written); mov [esp+12h],al; push 0; push lot; call end; add esp,8; mov al,[esp+12h]; add esp,40h; ret
    static const u8 tail[] = {0x8A, 0x44, 0x24, 0x50, 0x88, 0x44, 0x24, 0x12, 0x6A, 0, 0xFF, 0x74, 0x24, 0x48, 0xE8, 0, 0, 0, 0, 0x83, 0xC4, 8, 0x8A, 0x44, 0x24, 0x12, 0x83, 0xC4, 0x40, 0xC3};
    u8* p = (u8*)VirtualAlloc(nullptr, 0x1000, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(p);
    u8 *remove = p + 23, *rest = remove + 0x101, *end = rest + 14;
    memcpy(p, head, sizeof(head)), memcpy(rest, tail, sizeof(tail));
    *(LONG*)(remove + 9) = (LONG)(rest - (remove + 13));
    const DWORD r = (DWORD)(uintptr_t)remove, e = (DWORD)(uintptr_t)end, rf = (DWORD)(uintptr_t)&StptRemove, ef = (DWORD)(uintptr_t)&StptEnd;
    assert(FpRedirect(r, (const void*)&StptRemove) && FpRedirect(e, (const void*)&StptEnd));
    const auto place = (char(__cdecl*)(DWORD, const StpCell*, const StpCell*, DWORD))(uintptr_t)p;
    const StpCell a = {13, 4, 0, 0}, b = {16, 10, 0, 0};
    assert(place(5, &a, &b, 1) && g_stpT.removed == 1 && !g_stpT.neighbours && g_stpT.ended == 1);  // EA: no test for neighbours
    rest[7] = 0x13;
    assert(!StpPatch(r, rf, e, ef));  // other code: refused
    rest[7] = 0x12;
    assert(StpPatch(r, rf, e, ef) && !StpPatch(r, rf, e, ef));
    g_stpT = {};
    assert(place(5, &a, &b, 1) && g_stpT.removed == 1 && g_stpT.neighbours == 1 && g_stpT.ended == 1);
    assert(g_stpT.lot == 5 && g_stpT.diagonal == 3 && g_stpT.undo == 8 && g_stpT.last == 9 && g_stpT.a.x == 13 && g_stpT.b.z == 10);
    assert(!place(5, &a, &b, 0) && g_stpT.removed == 1 && g_stpT.ended == 2 && !g_stpKept.frame);  // tiles not written: nothing goes
    StpEnd(5, 0);  // the delete path calls 0xCA76B0 too: nothing kept back, nothing goes
    assert(g_stpT.removed == 1 && g_stpT.ended == 3);
    VirtualFree(p, 0, MEM_RELEASE);
}
