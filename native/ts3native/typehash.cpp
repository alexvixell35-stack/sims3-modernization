// [TypeHash] Enabled (docs/12584): the runtime's MonoType -> System.Type table groups classes by address instead of by name.
// Included by ts3native.cpp (one translation unit) after interpdepth.cpp.
//
// mono_type_get_object 0xEA8A00 (every Object.GetType and typeof) finds the System.Type in a hash table per domain, made on its
// first call with the hash 0xEA8880 and the compare 0xEA8720. For a class the hash is the type byte and the class NAME without
// namespace or outer class. Some 4,500 of the game's classes are called "Definition", so they share one bucket and a lookup
// walks through it. The compare takes two classes (0x12), value types (0x11) or vectors (0x1D) for equal only when their
// data pointer is the same [verified: disassembly, jump table 0xEA8860], so a hash of that pointer keeps every answer.
//
// What changes: the hash operand of the call that makes the table (push imm32 at 0xEA8A2B, the only reference to 0xEA8880).
// A table that exists keeps its hash, so the change must come before the first one: refused once the GC is up.
// S3PP's Mono Type EHash Probe hooks the lookup itself and knows the table by its compare function: both work together.

#ifndef TS3A_TABLE  // Steam 1.67 only so far: no address rows for EA 1.69 and retail
typedef DWORD(__cdecl* ThHashFn)(const u8* type);
static ThHashFn g_thOrig = (ThHashFn)(uintptr_t)0x00EA8880;

static DWORD __cdecl ThHash(const u8* type) {
    const DWORD kind = type[6];
    if (kind != 0x12 && kind != 0x11 && kind != 0x1D) return g_thOrig(type);  // same numbers as before for all others
    DWORD h = (*(const DWORD*)type >> 3) * 0x9E3779B1u;                         // MonoClass*, heap blocks of 8 bytes
    h ^= h >> 15;                                                             // the table divides by its size: use the high bits too
    return h ^ ((kind | (type[7] & 0x40)) * 31);                              // type byte and by-ref bit, as EA mixes them
}

static const DWORD TH_MAKE = 0x00EA8A24, TH_HASH = 0x00EA8880, TH_KINDS = 0x00EA8860;
static const u8 kThMake[12] = {0x6A, 0x02, 0x68, 0x20, 0x87, 0xEA, 0x00, 0x68, 0x80, 0x88, 0xEA, 0x00};  // push 2; push compare; push hash
static const u8 kThHash[12] = {0x8B, 0x44, 0x24, 0x04, 0x0F, 0xB6, 0x50, 0x07, 0x0F, 0xB6, 0x48, 0x06};  // mov eax,[esp+4]; movzx edx,[eax+7]; movzx ecx,[eax+6]
#endif

static bool ApplyTypeHash(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"TypeHash", L"Enabled", 0, ini)) return false;
#ifdef TS3A_TABLE
    Log("SKIP type hash ([TypeHash] Enabled): Steam 1.67 only so far, docs/12584");
    return false;
#else
    if (*(const DWORD*)(uintptr_t)GC_IS_INITIALIZED) {
        Log("SKIP type hash: the GC is up, the type table may exist already; nothing written");
        return false;
    }
    const u8* kinds = (const u8*)(uintptr_t)TH_KINDS;  // case per type byte - 1; case 2 = same data pointer
    if (!Matches((void*)(uintptr_t)TH_MAKE, kThMake, sizeof(kThMake)) || !Matches((void*)(uintptr_t)TH_HASH, kThHash, sizeof(kThHash)) ||
        !Readable((void*)(uintptr_t)TH_KINDS, 0x1E) || kinds[0x10] != 2 || kinds[0x11] != 2 || kinds[0x1C] != 2) {
        Log("SKIP type hash: bytes at 0x%08lX, 0x%08lX or 0x%08lX differ, nothing written", TH_MAKE, TH_HASH, TH_KINDS);
        return false;
    }
    void* const at = (void*)(uintptr_t)(TH_MAKE + 8);
    const DWORD now = (DWORD)(uintptr_t)&ThHash;
    DWORD old;
    if (!VirtualProtect(at, 4, PAGE_EXECUTE_READWRITE, &old)) {
        Log("FAIL type hash: VirtualProtect (err %lu), nothing written", GetLastError());
        return false;
    }
    memcpy(at, &now, 4);
    VirtualProtect(at, 4, old, &old);
    FlushInstructionCache(GetCurrentProcess(), at, 4);
    Log("OK   type hash ([TypeHash] Enabled): System.Type table groups classes by address (EA: by name), operand at 0x%08lX", TH_MAKE + 8);
    return true;
#endif
}
