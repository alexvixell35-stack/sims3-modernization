// Selftest of [PackFiles] (packfiles.cpp, docs/2097): the real hooks on copies of the three places, with streams that fail as told.
struct PkxStream {
    void* const* vt;
    HANDLE file;
    DWORD left, readMax;  // bytes to give, at most this many per read; readMax 0 = gives nothing
    DWORD put, putMax;    // bytes taken, "no" once this is passed
};
static DWORD __fastcall PkxLeft(PkxStream* s) { return s->left; }
static int __fastcall PkxRead(PkxStream* s, int, void* p, DWORD n) {
    n = min(n, min(s->left, s->readMax));
    memset(p, 0x5A, n), s->left -= n;
    return (int)n;
}
static bool __fastcall PkxPut(PkxStream* s, int, const void* p, DWORD n) {
    assert(((const u8*)p)[n - 1] == 0x5A);
    return s->put + n <= s->putMax && (s->put += n, true);
}
static void* g_pkxVt[15];
static LONG g_pkxClosed;
static bool __fastcall PkxClose(void*) { return ++g_pkxClosed, true; }
static __declspec(naked) bool __cdecl PkxCallClose(void* /*at*/, void* /*stream*/, int /*good*/) {  // what 0x9C8310 does: ecx = stream, call, look at bl
    __asm {
        push ebx
        mov ebx, [esp + 10h]
        mov ecx, [esp + 0Ch]
        call dword ptr [esp + 8]
        mov al, bl
        pop ebx
        ret
    }
}
static void TestPackFiles() {
    PackFilesCounters& c = ts3native_packfiles;
    const DWORD close = g_pkfCloseFn;
    u8* const code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    u8 *const copy = code, *const site = code + 0x100, *const read = code + 0x200;
    g_pkfCloseFn = (DWORD)(uintptr_t)PkxClose;
    const auto fresh = [&]() {
        memcpy(copy, PKF_COPY_WAS, 5), memcpy(read, PKF_READ_WAS, 4);
        site[0] = 0xE8, *(DWORD*)(site + 1) = g_pkfCloseFn - (DWORD)(uintptr_t)site - 5, site[5] = 0xC3;
    };
    fresh(), read[1] ^= 1;
    assert(!PkfApply(copy, site, read) && copy[0] == 0xB8 && site[5] == 0xC3);  // other code at one place: nothing is written anywhere
    fresh();
    assert(PkfApply(copy, site, read) && !memcmp(read, PKF_READ_NOW, 4));

    g_pkxVt[11] = (void*)PkxLeft, g_pkxVt[12] = (void*)PkxRead, g_pkxVt[14] = (void*)PkxPut;
    const auto run = [&](DWORD bytes, DWORD readMax, DWORD putMax, DWORD* put) {
        PkxStream from = {g_pkxVt, NULL, bytes, readMax, 0, 0}, to = {g_pkxVt, NULL, 0, 0, 0, putMax};
        const bool good = ((bool(__thiscall*)(void*, void*, void*))copy)(NULL, &from, &to);
        *put = to.put;
        return good;
    };
    DWORD put;
    memset(&c, 0, sizeof(c)), c.mode = 1;
    assert(run(150000, ~0u, ~0u, &put) && put == 150000);        // several blocks
    assert(run(150000, 1000, ~0u, &put) && put == 150000);       // short reads that go on
    assert(run(0, ~0u, ~0u, &put) && !put && !c.failed);         // nothing to copy is no failure
    assert(!run(150000, ~0u, 100000, &put) && put == 0x10000);   // the second write fails: "no", and no third one
    assert(!run(150000, 0, ~0u, &put) && !put && c.failed == 2); // a read that gives nothing: EA goes round for ever
    PkxStream one = {g_pkxVt, NULL, 5, ~0u, 0, ~0u};
    const auto copyTo = (bool(__thiscall*)(void*, void*, void*))copy;
    assert(!copyTo(NULL, NULL, &one) && !copyTo(NULL, &one, NULL));
    c.mode = 0;
    assert(run(150000, ~0u, 100000, &put) && c.failed == 3);     // switch off: EA's answer

    static u8 stream[0x400];
    memset(stream, 0, sizeof(stream)), c.mode = 1;
    assert(PkxCallClose(site, stream, 1) && !PkxCallClose(site, stream, 0));  // no error: the answer so far stays
    *(DWORD*)(stream + 0x224) = ERROR_DISK_FULL;
    assert(!PkxCallClose(site, stream, 1) && c.stopped == 1 && c.lastError == ERROR_DISK_FULL);  // only the header or the list failed
    c.mode = 0;
    assert(PkxCallClose(site, stream, 1) && c.stopped == 1 && g_pkxClosed == 4);  // closed every time

    // the short read: the game's bytes around the place, with the number of bytes read in eax and the block in esi
    static const u8 frame[] = {0x56, 0x8B, 0x44, 0x24, 0x08, 0x8B, 0x74, 0x24, 0x0C};  // push esi; mov eax, [esp+8]; mov esi, [esp+0Ch]
    static const u8 yes[] = {0xB0, 0x01, 0x5E, 0xC3}, no[] = {0x30, 0xC0, 0x5E, 0xC3};  // mov al, 1 / xor al, al; pop esi; ret
    const auto ask = [&](const u8* place, int got, int wanted) {
        memcpy(code + 0x300, frame, 9), memcpy(code + 0x309, place, 4), memcpy(code + 0x30D, yes, 4), memcpy(code + 0x30D + place[3], no, 4);
        FlushInstructionCache(GetCurrentProcess(), code, 4096);
        return ((bool(__cdecl*)(int, int))(code + 0x300))(got, wanted);
    };
    assert(ask(PKF_READ_WAS, 100, 0x1000) && ask(PKF_READ_WAS, -1, 0x1000));    // EA: a short or failed read passes for a full block
    assert(!ask(read, 100, 0x1000) && !ask(read, -1, 0x1000) && !ask(read, 0, 0x1000));
    assert(ask(read, 0x1000, 0x1000) && ask(read, 7, 7));                       // full blocks and the last, smaller one
    memset(&c, 0, sizeof(c));
    g_pkfCloseFn = close;
    VirtualFree(code, 0, MEM_RELEASE);
}
