// lodwalk.cpp: the stub in a copy of the walk's stack frame, the end of the list, the compare mode and the walk hook.
static LONG g_lwtGame, g_lwtWalks;
static float* __fastcall LwtPos(u8* obj, void*, float* out) {
    ++g_lwtGame;
    memcpy(out, obj + 0x80, 64);
    if (*(DWORD*)(obj + 0x38)) out[12] += 1000.0f;
    return out;
}
static void __fastcall LwtWalk(u8* self, void*, DWORD, void*, void*, void*, DWORD, DWORD) { ++*(DWORD*)(self + 0x1C); ++g_lwtWalks; }
__declspec(naked) static float* __cdecl LwtCall(u8* /*obj*/, DWORD /*idx*/, void** /*block*/, DWORD /*no*/, DWORD /*count*/, float* /*out*/) {
    __asm {
        push ebp
        mov ebp, esp
        push ebx
        sub esp, 0x100
        mov eax, [ebp + 16]
        mov [esp + 0x24], eax
        mov eax, [ebp + 20]
        mov [esp + 0x2C], eax
        mov eax, [ebp + 24]
        mov [esp + 0x54], eax
        mov ebx, [ebp + 12]
        mov ecx, [ebp + 8]
        push dword ptr [ebp + 28]
        call LwPosStub
        add esp, 0x100
        pop ebx
        pop ebp
        ret
    }
}
static void TestLodWalk() {
    const DWORD so = g_lwPosOrig, sw = g_lwWalkOrig;
    g_lwPosOrig = (DWORD)(uintptr_t)LwtPos, g_lwWalkOrig = (DWORD)(uintptr_t)LwtWalk;
    static u8 raw[64 * 0x200 + 16];
    u8* const objs = (u8*)(((uintptr_t)raw + 15) & ~(uintptr_t)15);
    // the list ends exactly at a page that must not be read
    u8* const pages = (u8*)VirtualAlloc(NULL, 0x2000, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    assert(pages);
    DWORD old;
    assert(VirtualProtect(pages + 0x1000, 0x1000, PAGE_NOACCESS, &old));
    void** const list = (void**)(pages + 0x1000) - 64;
    // node -> slot -> owner; the slot's local row 3 is (1, 2, 4, 1), the owner turns and moves
    __declspec(align(16)) static u8 node[0x60], slot[0x60], owner[0x100];
    static const float turn[16] = {0, 0, -1, 0, 0, 1, 0, 0, 1, 0, 0, 0, 100, 200, 300, 1};
    *(DWORD*)(node + 0x50) = (DWORD)(uintptr_t)slot, *(DWORD*)(slot + 8) = (DWORD)(uintptr_t)owner;
    ((float*)(slot + 0x40))[0] = 1, ((float*)(slot + 0x40))[1] = 2, ((float*)(slot + 0x40))[2] = 4, ((float*)(slot + 0x40))[3] = 1;
    memcpy(owner + 0x80, turn, 64);
    for (int i = 0; i < 64; i++) {
        u8* const o = objs + i * 0x200;
        for (int j = 0; j < 16; j++) ((float*)(o + 0x80))[j] = (float)(i * 16 + j);
        *(DWORD*)(o + 0x38) = i % 7 == 3 ? (DWORD)(uintptr_t)node : 0;
        list[i] = i % 5 == 4 ? NULL : o;
    }
    __declspec(align(16)) float out[16];
    for (LONG on = 0; on < 2; on++) {
        g_lwOn = on, g_lwtGame = 0;
        LONG want = 0;
        for (int i = 0; i < 64; i++) {
            u8* const o = (u8*)list[i];
            if (!o) continue;
            const bool parent = i % 7 == 3;
            const float* const r = LwtCall(o, i & 31, list + (i & ~31), i >> 5, 2, out);
            assert(r[12] == (float)(i * 16 + 12) + (parent ? 1000.0f : 0.0f) && r[13] == (float)(i * 16 + 13) && r[14] == (float)(i * 16 + 14));
            if (!on || parent) ++want;
        }
        assert(g_lwtGame == want);
    }
    g_lwSame = g_lwWrong = g_lwParent = 0;
    assert(LwPosShadow(objs, NULL, out) == out && LwPosShadow(objs + 3 * 0x200, NULL, out) == out);
    assert(g_lwSame == 1 && g_lwWrong == 0 && g_lwParent == 1);
    // on its slot: ours, without the game; no owner: the game
    memcpy(objs + 3 * 0x200 + 0xB0, kLwOrigin, 16);
    g_lwOn = 1, g_lwtGame = 0;
    const float* const s = LwtCall(objs + 3 * 0x200, 3, list, 0, 2, out);
    assert(g_lwtGame == 0 && s[12] == 104.0f && s[13] == 202.0f && s[14] == 299.0f && s[15] == 1.0f);
    assert(LwPosOurs(objs + 3 * 0x200));
    *(DWORD*)(slot + 8) = 0;
    LwtCall(objs + 3 * 0x200, 3, list, 0, 2, out);
    assert(g_lwtGame == 1 && !LwPosOurs(objs + 3 * 0x200));
    // walk hook: only full walks count; mode 3 takes turns
    DWORD self[16] = {0}, l[3] = {0, 0, 40};
    self[8] = (DWORD)(uintptr_t)l;
    g_lwMode = 3, g_lwOn = 0, g_lwTick = GetTickCount();
    g_lwWalks[0] = g_lwWalks[1] = 0, g_lwObjs[0] = g_lwObjs[1] = 0;
    for (int i = 0; i < 16; i++) LwWalkHook((u8*)self, NULL, 0, NULL, NULL, NULL, 0, 0);
    assert(g_lwtWalks == 16 && g_lwWalks[0] == 2 && g_lwWalks[1] == 2 && g_lwObjs[0] == 20 && g_lwObjs[1] == 20);
    LwWalkHook((u8*)self, NULL, 0, NULL, NULL, NULL, 1, 0);
    assert(g_lwWalks[0] + g_lwWalks[1] == 5);
    VirtualFree(pages, 0, MEM_RELEASE);
    g_lwPosOrig = so, g_lwWalkOrig = sw, g_lwMode = 0, g_lwOn = 0;
    g_lwWalks[0] = g_lwWalks[1] = 0, g_lwObjs[0] = g_lwObjs[1] = 0, g_lwCyc[0] = g_lwCyc[1] = 0;
    g_lwSame = g_lwWrong = g_lwParent = 0;
}
