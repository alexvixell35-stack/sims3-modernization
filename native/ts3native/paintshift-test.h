// Selftest of [PaintShift] (paintshift.cpp, docs/2993): a call to a copy of EA's 0xCB3120 / 0xCB3080, before and after the patch.
static void __fastcall PshxEa(PshXf* t, void*, LONG plotW, LONG plotD, LONG lotW, LONG lotD, LONG rot, LONG pos) {
    t->rot = rot, t->pos = pos;
    if ((DWORD)rot > 3) return;
    const LONG w = rot & 1 ? lotD : lotW, d = rot & 1 ? lotW : lotD;
    if ((DWORD)pos <= 8) {
        t->x = pos % 3 == 0 ? 0 : pos % 3 == 1 ? (plotW - w) >> 1 : plotW - w;
        t->z = pos / 3 == 0 ? plotD - d : pos / 3 == 1 ? (plotD - d) >> 1 : 0;
    }
    if (rot == 1) t->z += lotW - 1;
    if (rot == 2) t->x += lotW - 1, t->z += lotD - 1;
    if (rot == 3) t->x += lotD - 1;
}
static void TestPaintShift() {
    u8* call = (u8*)VirtualAlloc(nullptr, 0x1000, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(call);
    call[0] = 0xE9;  // not a call: refused
    assert(!PshPatch((DWORD)(uintptr_t)call, (DWORD)(uintptr_t)&PshxEa) && call[0] == 0xE9);
    call[0] = 0xE8;
    assert(FpRedirect((DWORD)(uintptr_t)call, (const void*)&PshxEa));
    int wrong[2] = {};
    for (int on = 0; on < 2; on++) {
        if (on) assert(PshPatch((DWORD)(uintptr_t)call, (DWORD)(uintptr_t)&PshxEa));
        const PshFn site = (PshFn)((uintptr_t)call + 5 + *(LONG*)(call + 1));
        for (LONG plot = 20; plot <= 26; plot++)
            for (LONG rot = 0; rot < 4; rot++)
                for (LONG pos = 0; pos < 9; pos++) {
                    PshXf paint, objects;
                    site(&paint, nullptr, plot * 4 + 1, 30 * 4 + 1, 20 * 4 + 1, 15 * 4 + 1, rot, pos);
                    PshxEa(&objects, nullptr, plot + 1, 30 + 1, 20 + 1, 15 + 1, rot, pos);
                    if (paint.x != objects.x * 4 || paint.z != objects.z * 4) wrong[on]++;
                    assert(paint.rot == rot && paint.pos == pos);
                }
        PshXf t = {7, 7, 7, 7};
        site(&t, nullptr, 101, 101, 81, 61, 5, 4);  // no such turn: EA leaves the offsets
        assert(t.x == 7 && t.z == 7);
    }
    assert(wrong[0] > 0 && !wrong[1]);
    VirtualFree(call, 0, MEM_RELEASE);
}
