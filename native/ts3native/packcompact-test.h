// Selftest of [PackageCompact] (packcompact.cpp, docs/2294): the real patch and stubs on copies of the three sites, with stand-in packages.
static u8* g_pkxCode;
static u8 g_pkxSrc[0x400], g_pkxTemp[0x400];
static DWORD g_pkxSp, g_pkxOut, g_pkxOpened;
static LONG g_pkxIo;
static DWORD g_pkxFrame;
static __declspec(naked) void PkxGood() { __asm { mov g_pkxOut, 1 } __asm { jmp dword ptr [g_pkxSp] } }
static __declspec(naked) void PkxOut() { __asm { mov g_pkxOut, 2 } __asm { jmp dword ptr [g_pkxSp] } }
static LONG __fastcall PkxCount(void*) { return 5; }
static bool __fastcall PkxCommit(u8* p) {  // as EA: yes, whatever happened
    *(LONG*)(p + 0x258) = g_pkxIo;
    return true;
}
static bool __fastcall PkxOpen(u8* p, void*, DWORD mode, DWORD how, DWORD) {
    assert(mode == 3 && how == 6);
    *(DWORD*)(p + 0x14) = mode, g_pkxOpened++;
    return true;
}
#pragma warning(push)
#pragma warning(disable : 4740 4731)  // the jump back into the asm block is meant
static DWORD PkxRun(u8* at, LONG copied, DWORD flags, wchar_t* frame) {  // frame = the stack of 0x4A9150, its first name is at + 0x18
    DWORD before = 0, after = 0;
    g_pkxOut = 0;
    __asm {
        pushad
        mov before, esp
        mov eax, offset back
        mov g_pkxSp, eax
        mov ecx, at
        mov eax, copied
        mov ebx, flags
        mov edx, frame
        mov edi, offset g_pkxTemp
        mov esi, offset g_pkxSrc
        push ebp
        mov g_pkxFrame, esp
        mov esp, edx
        mov ebp, 3
        jmp ecx
    back:
        mov esp, g_pkxFrame
        pop ebp
        mov after, esp
        popad
    }
    assert(before == after);
    return g_pkxOut;
}
#pragma warning(pop)
static void TestPackageCompact() {
    const DWORD good = g_pkcGood, out = g_pkcOut;
    assert(!PKC_KEEP || (good == PKC_COPIED + 36 && out == PKC_CLOSED + 6));
    u8* const code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    u8 *const keep = code, *const copied = code + 64, *const closed = code + 128;
    memcpy(keep, PKC_KEEP_WAS, 7), memcpy(copied, PKC_COPIED_WAS, 36), memcpy(closed, PKC_CLOSED_WAS, 6);
    closed[5] ^= 1;
    assert(!PkcApply(keep, copied, closed) && keep[5] == 0x75 && copied[0] == 0x83);  // one site with other code: none is written
    closed[5] ^= 1;
    assert(PkcApply(keep, copied, closed) && keep[5] == 0x74 && copied[0] == 0xE9 && closed[0] == 0xE9);
    g_pkcGood = (DWORD)(uintptr_t)PkxGood, g_pkcOut = (DWORD)(uintptr_t)PkxOut;

    wchar_t dir[MAX_PATH], path[MAX_PATH], other[MAX_PATH];
    assert(GetTempPathW(MAX_PATH, dir) && GetTempFileNameW(dir, L"pkc", 0, path) && GetTempFileNameW(dir, L"pkc", 0, other));
    static void *vt[8], *ivt[4];
    void* index = ivt;
    vt[6] = (void*)PkxOpen, vt[7] = (void*)PkxCommit, ivt[3] = (void*)PkxCount;
    *(void**)g_pkxSrc = *(void**)g_pkxTemp = vt;
    *(void**)(g_pkxSrc + 0x2D0) = &index, *(wchar_t**)(g_pkxSrc + 0x24) = path;
    DWORD& flags = *(DWORD*)(g_pkxSrc + 0x33C);
    static wchar_t stack[65536];
    wchar_t* const frame = stack + 60000;  // the stubs and Log run below it
    wchar_t* const moved = frame + 0x18 / 2;
    const auto copy = [&](LONG n, LONG io, u8 mark) {
        flags = 0x13, g_pkxIo = io, g_pkxTemp[0x2D8] = mark;
        return PkxRun(copied, n, 0, frame);
    };
    assert(copy(5, 0, 0) == 1 && flags == 0x13 && *(DWORD*)(g_pkxTemp + 0x33C) == 2);  // all there: the files are swapped
    assert(copy(4, 0, 0) == 2 && flags == 0x12);                                       // a record was left out
    assert(copy(5, ERROR_DISK_FULL, 0) == 2 && flags == 0x12);                         // the index does not fit on the disk
    assert(copy(5, 0, 1) == 2 && copy(-1, 0, 0) == 2);
    const auto swapped = [&](DWORD isOpen) {
        *(DWORD*)(g_pkxSrc + 0x14) = isOpen, flags = 0, g_pkxOpened = 0;
        wcscpy_s(moved, MAX_PATH, other);
        assert(PkxRun(closed, 0, 0x13, frame) == 2);
        return g_pkxOpened;
    };
    assert(swapped(3) == 0 && flags == 0x13 && moved[0]);  // a good swap: as EA
    assert(swapped(0) == 1 && flags == 0x12 && moved[0]);  // the old file is there: opened again
    DeleteFileW(path);
    assert(swapped(0) == 0 && !moved[0]);  // it is not: nothing is opened, the moved copy is kept
    DeleteFileW(other);
    assert(swapped(0) == 0 && moved[0]);
    g_pkcGood = good, g_pkcOut = out;
    VirtualFree(code, 0, MEM_RELEASE);
}
