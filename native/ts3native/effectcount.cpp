// [EffectCount] (2027-01-01): an effect with a broken particle count no longer fills the memory. docs/2305.
//
// An effect that keeps a fixed number of particles alive creates "wanted - alive" new ones per update (0x8FE010). When its strength is NaN,
// "wanted" is 0x80000000. The subtraction at 0x8FE06A overflows, and the jle behind it would still see that; but the "test ebp, ebp" between
// them clears the overflow flag, so the game creates two thousand million particles and dies out of memory. [disassembly, crash stacks]
// Without the test the jle uses the flags of the subtraction. Every count that does not overflow gives the same answer as before.
static const DWORD EFC_SUB = TS3A(0x008FE06A);
static const u8 kEfcWas[] = {0x2B, 0x46, 0x24, 0x8B, 0xE8, 0x85, 0xED, 0x0F, 0x8E};  // sub eax,[esi+24h] / mov ebp,eax / test ebp,ebp / jle
static const u8 kEfcNop[] = {0x66, 0x90};
static bool EfcApply(u8* site) {
    if (!Matches(site, kEfcWas, sizeof kEfcWas)) return Log("SKIP effect count: other code, nothing written"), false;
    if (!Write(site + 5, kEfcNop, sizeof kEfcNop)) return Log("FAIL effect count: VirtualProtect (err %lu)", GetLastError()), false;
    return Log("OK   effect count: a broken particle count creates nothing (0x%08X)", EFC_SUB), true;
}
static void InstallEffectCount(const wchar_t* ini) {
    if (EFC_SUB && GetPrivateProfileIntW(L"EffectCount", L"Enabled", 1, ini)) EfcApply((u8*)(uintptr_t)EFC_SUB);
}
