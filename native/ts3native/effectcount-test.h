// TestEffectCount ([EffectCount], docs/2305): runs the game's own instructions before and after the change.
static void TestEffectCount() {
    // push ebp / push esi / mov esi,[esp+10h] / mov eax,[esp+0Ch] / the game's 9 bytes / rel32 / setg al / movzx eax,al / pop esi / pop ebp / ret
    static const u8 body[] = {0x55, 0x56, 0x8B, 0x74, 0x24, 0x10, 0x8B, 0x44, 0x24, 0x0C, 0x2B, 0x46, 0x24, 0x8B, 0xE8, 0x85, 0xED,
                              0x0F, 0x8E, 0, 0, 0, 0, 0x0F, 0x9F, 0xC0, 0x0F, 0xB6, 0xC0, 0x5E, 0x5D, 0xC3};
    u8* code = (u8*)VirtualAlloc(nullptr, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(code);
    memcpy(code, body, sizeof body);
    int emitter[10] = {};
    const auto creates = [&](int wanted, int alive) { return emitter[9] = alive, ((int(__cdecl*)(int, int*))code)(wanted, emitter); };
    assert(creates(INT_MIN, 1) == 1 && creates(INT_MIN, 0) == 0);  // EA: a NaN count starts the loop once a particle lives
    u8 other[sizeof kEfcWas] = {};
    assert(!EfcApply(other) && !other[5]);
    assert(EfcApply(code + 10) && !EfcApply(code + 10));
    assert(!creates(INT_MIN, 1) && !creates(INT_MIN, 0) && !creates(INT_MIN, 5000));
    assert(creates(5, 4) && !creates(4, 4) && !creates(3, 4) && creates(1, 0) && !creates(0, 0));
    VirtualFree(code, 0, MEM_RELEASE);
}
