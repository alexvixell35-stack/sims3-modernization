// [PackFiles] (2026-12-27, EA-085, EA-082, EA-029): a .Sims3Pack that could not be written or read to the end is not taken for a good one. docs/2097.
//
// Sharing a Sim, household or lot writes a .Sims3Pack (Sims3PackFile_Write 0x9C80D0). Its data goes through Stream_CopyInBlocks 0x9C5960, which
// drops the answer of every write and always says yes; the answers for the header and the list are dropped as well. So with a full disk the game
// says that the Sim is shared, and the file is cut off. EA has the path for a failure (0x9C831E deletes the file, the answer is no), it is only
// never taken. A read that gives nothing while bytes are left goes round for ever. [disassembly]
// The other way, Sims3PackFile_CopyEntryData 0x9C6630 takes every read that is not 0 bytes for a full block, so the end of a cut off file is
// filled with what was in the buffer before. [disassembly]
// Fix: the copy stops with "no" at the first write or read that fails; before the new file is closed, the Windows error that its stream keeps
// (+0x224, set at 0x4DB8D3) is asked, which covers the header and the list; a short read counts as a failure. Log "pack files:".
static const DWORD PKF_COPY = TS3A(0x009C5960), PKF_CLOSE = TS3A(0x009C8314), PKF_READ = TS3A(0x009C670E);
static DWORD g_pkfCloseFn = TS3A(0x004DB600);  // FileStream_Close; a variable for the selftest
static const u8 PKF_COPY_WAS[5] = {0xB8, 0x00, 0x00, 0x01, 0x00};                                          // mov eax, 10000h
static const u8 PKF_READ_WAS[4] = {0x85, 0xC0, 0x74, 0x2A}, PKF_READ_NOW[4] = {0x3B, 0xC6, 0x75, 0x2A};  // test eax, eax; je no -> cmp eax, esi; jne no
struct PackFilesCounters {
    volatile LONG mode;  // 1 = on; + 2 = test, for one copy into a .Sims3Pack: it gets a handle that may not write
    LONG copies, failed, files, stopped, lastError;
};
extern "C" __declspec(dllexport) PackFilesCounters ts3native_packfiles = {};

struct PkfStream {  // the stream interface as far as it is used here
    void* const* vt;
    HANDLE file;  // of a FileStream
    DWORD Left() { return ((DWORD(__thiscall*)(PkfStream*))vt[11])(this); }
    int Read(void* p, DWORD n) { return ((int(__thiscall*)(PkfStream*, void*, DWORD))vt[12])(this, p, n); }
    bool Put(const void* p, DWORD n) { return ((bool(__thiscall*)(PkfStream*, const void*, DWORD))vt[14])(this, p, n); }
};
static bool __fastcall PkfCopy(void*, int, PkfStream* from, PkfStream* to) {  // all three callers give a FileStream as "to"
    if (!from || !to) return false;
    PackFilesCounters& c = ts3native_packfiles;
    HANDLE full = NULL, reader = NULL;
    const bool test = c.mode & 2 && (DWORD)(uintptr_t)_ReturnAddress() < PKF_CLOSE;  // not the copy into a file of its own at 0x9C9DAC
    if (test && DuplicateHandle(GetCurrentProcess(), to->file, GetCurrentProcess(), &reader, SYNCHRONIZE, FALSE, 0))
        full = to->file, to->file = reader;
    if (test) c.mode &= 1;
    u8 block[0x10000];
    bool good = true;
    c.copies++;
    while (from->Left()) {
        const int n = from->Read(block, sizeof(block));
        if (n > 0 && to->Put(block, n)) continue;
        good = false;
        if (c.mode & 1) break;
    }
    if (full) CloseHandle(reader), to->file = full;
    if (good) return true;
    if (c.failed++ < 20) Log("pack files: a copy was cut off, called from 0x%08X", (DWORD)(uintptr_t)_ReturnAddress());
    return !(c.mode & 1);
}
static bool __cdecl PkfClose(u8* stream) {  // the new .Sims3Pack: false = something in it was not written
    PackFilesCounters& c = ts3native_packfiles;
    const LONG error = *(const LONG*)(stream + 0x224);
    ((bool(__thiscall*)(void*))(uintptr_t)g_pkfCloseFn)(stream);
    c.files++, c.lastError = error;
    if (!error) return true;
    Log("pack files: the .Sims3Pack is not complete (Windows error %ld)%s", error, c.mode & 1 ? ": deleted, the game says so" : "; switch off, the game goes on");
    if (!(c.mode & 1)) return true;
    c.stopped++;
    return false;
}
static __declspec(naked) void PkfCloseStub() {  // ecx = the stream, bl = good so far
    __asm {
        push ecx
        call PkfClose
        add esp, 4
        and bl, al
        ret
    }
}
static bool PkfApply(u8* copy, u8* close, u8* read) {
    const DWORD target = (DWORD)(uintptr_t)close + 5 + *(DWORD*)(close + 1);
    if (!Matches(copy, PKF_COPY_WAS, 5) || *close != 0xE8 || target != g_pkfCloseFn || !Matches(read, PKF_READ_WAS, 4))
        return Log("SKIP pack files: other code at 0x%08X, 0x%08X or 0x%08X, nothing written", PKF_COPY, PKF_CLOSE, PKF_READ), false;
    u8 jump[5] = {0xE9}, call[5] = {0xE8};
    *(DWORD*)(jump + 1) = (DWORD)(uintptr_t)PkfCopy - (DWORD)(uintptr_t)copy - 5;
    *(DWORD*)(call + 1) = (DWORD)(uintptr_t)PkfCloseStub - (DWORD)(uintptr_t)close - 5;
    if (!Write(copy, jump, 5) || !Write(close, call, 5) || !Write(read, PKF_READ_NOW, 4))
        return Log("FAIL pack files: VirtualProtect (err %lu)", GetLastError()), false;
    return Log("OK   pack files at 0x%08X, 0x%08X, 0x%08X", PKF_COPY, PKF_CLOSE, PKF_READ), true;
}
static void InstallPackFiles(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"PackFiles", L"Enabled", 1, ini);  // 2 = installed, switch off (the short read stays a failure)
    if (on && PKF_COPY && PkfApply((u8*)(uintptr_t)PKF_COPY, (u8*)(uintptr_t)PKF_CLOSE, (u8*)(uintptr_t)PKF_READ)) ts3native_packfiles.mode = on == 1;
}
