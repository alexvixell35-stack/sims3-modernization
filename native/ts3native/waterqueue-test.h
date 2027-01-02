// docs/12636 waterqueue.cpp: both byte rows run on a stand-in stack frame with a heap and its copy.
struct WqtCell { DWORD cell; float pri; };
typedef WqtCell*(__cdecl* WqtRun)(void* frame, WqtCell* copy, DWORD index);
static void TestWaterQueue() {
    static const u8 in[] = {0x55, 0x8B, 0xEC, 0x8B, 0x45, 0x10, 0x8B, 0x4D, 0x0C,   // push ebp; mov ebp,esp; mov eax,[ebp+10h]; mov ecx,[ebp+0Ch]
                            0x8B, 0x65, 0x08, 0xF3, 0x0F, 0x10, 0x44, 0x24, 0x10};  // mov esp,[ebp+8]; movss xmm0,[esp+10h]
    static const u8 out[] = {0x89, 0x54, 0x24, 0x08, 0x8B, 0xE5, 0x5D, 0xC3};       // mov [esp+8],edx (= frame +0); mov esp,ebp; pop ebp; ret
    static DWORD room[0x600];  // space below the frame for the pushes and an interrupt
    DWORD* const f = room + 0x400;
    u8* const m = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(m);
    for (int k = 0; k < 2; k++) {
        WqtCell heap[4] = {{7, 1.f}, {8, 5.f}, {9, 9.f}, {10, 6.f}}, copy[4];
        memcpy(copy, heap, sizeof(heap));
        memcpy(m, in, sizeof(in)), memcpy(m + sizeof(in), k ? kWqNew : kWqOld, 35), memcpy(m + sizeof(in) + 35, out, sizeof(out));
        *(float*)&f[0x10 / 4] = -4.f;  // new cost - old cost
        f[0x7C / 4] = (DWORD)(uintptr_t)heap, f[0x80 / 4] = (DWORD)(uintptr_t)(heap + 4), f[0x8C / 4] = 0x1234;
        WqtCell* const base = ((WqtRun)(void*)m)(f, copy, 2);
        assert(base == heap && f[0] == (DWORD)(uintptr_t)(heap + 4) && f[-1] == 0x1234 && f[-2] == 2);  // what the sort call gets
        assert(heap[2].pri == (k ? 5.f : 9.f) && copy[2].pri == (k ? 9.f : 5.f));
        assert(heap[0].pri == 1.f && heap[1].pri == 5.f && heap[3].pri == 6.f && heap[2].cell == 9);
    }
    VirtualFree(m, 0, MEM_RELEASE);
}
