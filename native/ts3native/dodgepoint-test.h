// docs/12633 dodgepoint.cpp: the three stubs run on a frame like the game's; the return targets are landing pads.
static DWORD g_dptSp, g_dptEsp;
alignas(16) static float g_dptFrame[0x120 / 4], g_dptX0[4], g_dptX1[4], g_dptX2[4];
static __declspec(naked) void DptBack() {
    __asm {
        movups xmmword ptr [g_dptX0], xmm0
        movups xmmword ptr [g_dptX1], xmm1
        movups xmmword ptr [g_dptX2], xmm2
        mov g_dptEsp, esp
        mov esp, g_dptSp
        pop ebp
        pop edi
        pop esi
        pop ebx
        ret
    }
}
// esp = the frame itself (16-byte aligned, below it nothing is pushed by the stubs)
static __declspec(naked) void __cdecl DptRun(const void* /*stub*/, const float* /*point*/, DWORD /*bl*/) {
    __asm {
        push ebx
        push esi
        push edi
        push ebp
        mov g_dptSp, esp
        mov eax, [esp + 20]
        mov ecx, [esp + 24]
        mov ebx, [esp + 28]
        movups xmm1, xmmword ptr [ecx]
        movups xmm2, xmmword ptr [ecx]
        lea esp, g_dptFrame
        jmp eax
    }
}
static void TestDodgePoint() {
    const DWORD c0[3] = {g_dpTry2C, g_dpTry3C, g_dpOutC};
    g_dpTry2C = g_dpTry3C = g_dpOutC = (DWORD)(uintptr_t)&DptBack;
    float* const kept = g_dptFrame + 0x100 / 4;
    float* const mid = g_dptFrame + 0x40 / 4;
    const float pt[4] = {5, 6, 7, 0}, first[4] = {1, 2, 3, 0}, centre[4] = {4, 4, 4, 0};
    for (int arm = 0; arm < 2; arm++) {
        g_dpOn = arm, g_dpN2 = g_dpN3 = g_dpHalf = g_dpClear = g_dpClose = 0, g_dpMin = 1.0f;
        for (int t = 0; t < 2; t++) {
            memcpy(kept, first, 16), memcpy(mid, centre, 16);
            DptRun(t ? (const void*)&DpStub3 : (const void*)&DpStub2, pt, 0);
            const float* d = t ? g_dptX1 : g_dptX2;
            assert(d[0] == 1 && d[1] == 2 && d[2] == 3 && g_dptEsp == (DWORD)(uintptr_t)g_dptFrame);  // the game's subtraction, esp kept
            assert(kept[0] == (arm ? 5.0f : 1.0f) && kept[1] == (arm ? 6.0f : 2.0f) && kept[2] == (arm ? 7.0f : 3.0f));
        }
        assert(g_dpN2 == 1 && g_dpN3 == 1);
    }
    // the write: distance^2 from pt to the centre is 14
    memcpy(kept, pt, 16);
    g_dptFrame[0x6C / 4] = 13.0f, DptRun((const void*)&DpStubOut, first, 0);
    assert(g_dpClear == 1 && g_dpClose == 0 && g_dptX0[0] == 5 && g_dptX0[1] == 6 && g_dptX0[2] == 7);
    g_dptFrame[0x6C / 4] = 28.0f, DptRun((const void*)&DpStubOut, first, 0);
    assert(g_dpClear == 1 && g_dpClose == 1 && g_dpMin == 0.5f && g_dptX0[2] == 7);
    DptRun((const void*)&DpStubOut, first, 1);  // a half turn after a footprint hit is not tested by the game either
    assert(g_dpHalf == 1 && g_dpClear == 1 && g_dpClose == 1);
    // the patch: all three sites or none
    u8* code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(code, kDpTry2, 5), memcpy(code + 16, kDpTry3, 5), memcpy(code + 32, kDpOut, 8);
    code[33] = 0x29;
    assert(!DpPatch(code, code + 16, code + 32) && code[0] == 0x0F && code[16] == 0x0F);
    code[33] = 0x28;
    assert(DpPatch(code, code + 16, code + 32) && code[0] == 0xE9 && code[16] == 0xE9 && code[32] == 0xE9 && code[39] == 0x90);
    assert((uintptr_t)code + 5 + *(LONG*)(code + 1) == (uintptr_t)&DpStub2 && (uintptr_t)code + 16 + 5 + *(LONG*)(code + 17) == (uintptr_t)&DpStub3);
    VirtualFree(code, 0, MEM_RELEASE);
    g_dpTry2C = c0[0], g_dpTry3C = c0[1], g_dpOutC = c0[2];
    g_dpOn = g_dpN2 = g_dpN3 = g_dpHalf = g_dpClear = g_dpClose = 0, g_dpMin = 1.0f;
}
