// [PackageCompact] (2027-01-01, EA-119 of issue #2099): a package whose compaction fails keeps its records. docs/2294.
//
// 0x4A9B70 writes a changed package. When more than 15% of the file is free space it first calls 0x4A9150, which copies all records to a
// TempDBPF_ file and puts that file in place of the old one. [disassembly, run in an emulator]
// KeepIndex. The copy of one record (0x4AE510) deletes the record from the source when it is told NOT to: the quick path tests the flag the
// wrong way round, the slow path (0x4AE6A6) the right way. So the source has no records left, and the next write stores it that way: the
// write that follows a failed copy, or the one that closes the source before the files are swapped. Fix: jne -> je.
// Copied. The copy counts as good unless it gives -1, which it never does: records that could not be read or written are left out without a
// word, and the commit of the new file never says that its index was not written. Fix: as many records as the source has, no error kept in
// the file stream (package + 0x258) and no mark "index not written" (+0x2D8), or the old file stays.
// Closed. When the swap fails the source stays closed. Fix: it is opened again. If the old file is missing, its moved copy is not deleted.
// A package whose compaction failed is not tried again until the game opens it anew (bit 0 of +0x33C).
static const DWORD PKC_KEEP = TS3A(0x004AE5AD), PKC_COPIED = TS3A(0x004A9304), PKC_CLOSED = TS3A(0x004A93C5);
static const u8 PKC_KEEP_WAS[7] = {0x80, 0x7C, 0x24, 0x34, 0x00, 0x75, 0x0A};  // cmp byte ptr [esp+34h], 0; jne 0x4AE5BE
static const u8 PKC_KEEP_NOW[7] = {0x80, 0x7C, 0x24, 0x34, 0x00, 0x74, 0x0A};
static const u8 PKC_COPIED_WAS[36] = {  // cmp eax, -1; je failed; [edi+33Ch] = 2; call [[edi]+1Ch]; test al, al; je failed
    0x83, 0xF8, 0xFF, 0x0F, 0x84, 0xBE, 0, 0, 0, 0x8B, 0x17, 0x8B, 0x42, 0x1C, 0x8B, 0xCF, 0xC7, 0x87,
    0x3C, 0x03, 0, 0, 0x02, 0, 0, 0, 0xFF, 0xD0, 0x84, 0xC0, 0x0F, 0x84, 0xA3, 0, 0, 0};
static const u8 PKC_CLOSED_WAS[6] = {0x89, 0x9E, 0x3C, 0x03, 0, 0};  // mov [esi+33Ch], ebx
static DWORD g_pkcGood = TS3A(0x004A9328), g_pkcOut = TS3A(0x004A93CB);

static const wchar_t* PkcName(u8* pkg) {  // without the folders
    const wchar_t* path = *(const wchar_t**)(pkg + 0x24);
    const wchar_t* slash = wcsrchr(path, L'\\');
    return slash ? slash + 1 : path;
}
static bool __cdecl PkcCopied(u8* temp, u8* src, LONG copied) {
    void* const index = *(void**)(src + 0x2D0);
    const LONG records = (*(LONG(__fastcall***)(void*))index)[3](index);
    *(DWORD*)(temp + 0x33C) = 2;
    const bool done = (*(bool(__fastcall***)(void*))temp)[7](temp);
    const LONG io = *(const LONG*)(temp + 0x258);
    if (done && copied == records && !io && !temp[0x2D8]) return true;
    *(DWORD*)(src + 0x33C) &= ~1u;
    Log("package compact: %ls is not compacted, the file stays: %ld of %ld records copied, Windows error %ld",  // log-path: ok file name only
        PkcName(src), copied, records, io);
    return false;
}
static void __cdecl PkcClosed(u8* src, wchar_t* moved, DWORD mode) {  // moved = where the old file goes before the new one takes its place
    if (*(DWORD*)(src + 0x14)) return Log("package compact: %ls compacted", PkcName(src));  // log-path: ok file name only
    *(DWORD*)(src + 0x33C) &= ~1u;
    if (GetFileAttributesW(*(wchar_t**)(src + 0x24)) == INVALID_FILE_ATTRIBUTES) {
        if (GetFileAttributesW(moved) == INVALID_FILE_ATTRIBUTES) return;
        Log("package compact: %ls could not be put back, it is in the temp folder as %ls", PkcName(src), wcsrchr(moved, L'\\') + 1);  // log-path: ok file name only
        moved[0] = 0;  // EA's code deletes the file with this name next
        return;
    }
    const bool open = (*(bool(__thiscall***)(void*, DWORD, DWORD, DWORD))src)[6](src, mode, 6, 0);  // as EA after a good swap
    Log("package compact: %ls is in use, not compacted, %s", PkcName(src), open ? "opened again" : "could not be opened again");  // log-path: ok file name only
}
static __declspec(naked) void PkcCopiedStub() {  // edi = the new package, esi = the source, eax = the records copied
    __asm {
        push eax
        push esi
        push edi
        call PkcCopied
        add esp, 12
        test al, al
        je failed
        jmp dword ptr [g_pkcGood]
    failed:
        jmp dword ptr [g_pkcOut]
    }
}
static __declspec(naked) void PkcClosedStub() {  // esi = the source, ebx = its flags, ebp = how it was open
    __asm {
        mov [esi + 33Ch], ebx
        lea eax, [esp + 18h]
        push ebp
        push eax
        push esi
        call PkcClosed
        add esp, 12
        jmp dword ptr [g_pkcOut]
    }
}
static bool PkcApply(u8* keep, u8* copied, u8* closed) {  // all three or none
    if (!Matches(keep, PKC_KEEP_WAS, 7) || !Matches(copied, PKC_COPIED_WAS, 36) || !Matches(closed, PKC_CLOSED_WAS, 6))
        return Log("SKIP package compact: other code, nothing written"), false;
    u8 a[36], b[6];
    memset(a, 0x90, sizeof(a)), memset(b, 0x90, sizeof(b)), a[0] = b[0] = 0xE9;
    *(DWORD*)(a + 1) = (DWORD)(uintptr_t)PkcCopiedStub - (DWORD)(uintptr_t)copied - 5;
    *(DWORD*)(b + 1) = (DWORD)(uintptr_t)PkcClosedStub - (DWORD)(uintptr_t)closed - 5;
    if (!Write(keep, PKC_KEEP_NOW, 7) || !Write(closed, b, 6) || !Write(copied, a, 36))
        return Log("FAIL package compact: VirtualProtect (err %lu)", GetLastError()), false;
    return Log("OK   package compact at 0x%08X, 0x%08X, 0x%08X", PKC_KEEP, PKC_COPIED, PKC_CLOSED), true;
}
static void InstallPackageCompact(const wchar_t* ini) {
    if (PKC_KEEP && GetPrivateProfileIntW(L"PackageCompact", L"Enabled", 1, ini))
        PkcApply((u8*)(uintptr_t)PKC_KEEP, (u8*)(uintptr_t)PKC_COPIED, (u8*)(uintptr_t)PKC_CLOSED);
}
