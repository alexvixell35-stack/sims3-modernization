// Selftest of [StiltKey] (stiltkey.cpp, docs/2983): EA's own instructions run on a made-up stack, before and after the patch.
static __declspec(naked) float* __cdecl StkxRun(void*, float*, int) {  // (code, what esp points at in the game, version of the file)
    __asm {
        push ebp
        mov ebp, esp
        mov ecx, [ebp + 8]
        mov esp, [ebp + 0Ch]
        xor eax, eax
        add esp, 4
        call ecx
        mov esp, ebp
        pop ebp
        ret
    }
}
static void TestStiltKey() {
    u8* mem = (u8*)VirtualAlloc(nullptr, 0x1000, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(mem);
    u8 *grid = mem, *key = mem + 0x100, *load = mem + 0x200;
    memcpy(grid, kStkGrid, sizeof(kStkGrid));
    memcpy(key, kStkKey, sizeof(kStkKey));
    static const u8 keyEnd[] = {0x58, 0xC3}, made[] = {0xB8, 1, 0, 0, 0, 0xC3};  // pop eax (the pushed edx); ret / mov eax,1; ret
    memcpy(key + sizeof(kStkKey), keyEnd, sizeof(keyEnd));
    memcpy(load, kStkLoad, 6);
    memcpy(load + 6, made, sizeof(made));
    load[6 + 0x37] = 0xC3;
    float room[256] = {}, *f = room + 128;  // f[n] = [esp + 4n]
    f[7] = 12.8f; f[16] = 3.2f;    // the place of the post
    f[25] = 13.0f; f[26] = 3.0f;   // its grid point
    assert(StkxRun(key, f, 0) == f + 30 && f[30] == 12.8f && f[31] == 3.2f);  // EA: the place goes into the key
    assert(!StkxRun(load, f, 3) && StkxRun(load, f, 2));                        // EA: only an old file gets a new key
    assert(!StkPatch(grid, key, load) && key[5] == 0x1C);                       // the load site is not complete: nothing is changed
    u8 rest[sizeof(kStkLoad)];
    memcpy(rest, load, sizeof(rest));
    memcpy(load, kStkLoad, sizeof(kStkLoad));
    assert(StkPatch(grid, key, load));
    memcpy(load + 6, rest + 6, sizeof(rest) - 6);
    f[30] = f[31] = 0;
    assert(StkxRun(key, f, 0) == f + 30 && f[30] == 13.0f && f[31] == 3.0f);   // the grid point
    assert(StkxRun(load, f, 3) && StkxRun(load, f, 2));
    VirtualFree(mem, 0, MEM_RELEASE);
}
