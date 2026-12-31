// docs/12635 [PondEdge]: a Sim is sent to the edge of a pond on a lot, not 1.75 m further back. Included by ts3native.cpp.
//
// World.FindPlacesOnShoreline (0xC75920) looks for places on the shore in 12 directions. Per
// direction it finds the edge (esp+80h / esp+90h), steps back from it by the shore distance (1.75 m for people) to P (esp+0E0h /
// esp+34h) and asks the router whether P can be used. At 0xC76496 it takes P as the working point, and the common end at 0xC7651A
// adds the shore distance to the working point once more. So the place handed out is 3.5 m from the edge, and it is not the one that
// was tested. The other ways to that common end (sea, ponds of the world) hold the water point there: one step back [verified
// disassembly]. Fix: the working point becomes the edge, so the result is P. Same length, no code added.
// The 42 bytes hold no address, so they are searched between two mapped functions: that covers the EA 1.69 and retail builds.
static const DWORD PDE_FROM = TS3A(0x00C6D9E8), PDE_TO = TS3A(0x00C7BF70);
static const u8 kPdeOld[42] = {0xF3, 0x0F, 0x10, 0x84, 0x24, 0xE0, 0, 0, 0,        // movss xmm0,[esp+0E0h]   P.x
                               0x8B, 0x94, 0x24, 0x0C, 0x01, 0, 0,                 // mov edx,[esp+10Ch]
                               0xF3, 0x0F, 0x11, 0x44, 0x24, 0x38,                 // movss [esp+38h],xmm0    working point x
                               0xF3, 0x0F, 0x10, 0x44, 0x24, 0x34,                 // movss xmm0,[esp+34h]    P.z
                               0x52,                                               // push edx
                               0x8D, 0x8C, 0x24, 0x04, 0x01, 0, 0,                 // lea ecx,[esp+104h]
                               0xF3, 0x0F, 0x11, 0x44, 0x24, 0x34};                // movss [esp+34h],xmm0    working point z (after the push)
static const u8 kPdeNew[42] = {0x8B, 0x84, 0x24, 0x80, 0, 0, 0,                    // mov eax,[esp+80h]       edge x
                               0x8B, 0x94, 0x24, 0x0C, 0x01, 0, 0,                 // mov edx,[esp+10Ch]
                               0x89, 0x44, 0x24, 0x38,                             // mov [esp+38h],eax
                               0x8B, 0x84, 0x24, 0x90, 0, 0, 0,                    // mov eax,[esp+90h]       edge z
                               0x52,                                               // push edx
                               0x8D, 0x8C, 0x24, 0x04, 0x01, 0, 0,                 // lea ecx,[esp+104h]
                               0x89, 0x44, 0x24, 0x34,                             // mov [esp+34h],eax
                               0x0F, 0x1F, 0x44, 0, 0};                            // nop

// the only place in [from, to) that holds `pat`; NULL when there is none or more than one
static const u8* PdeFind(const u8* from, const u8* to, const u8* pat, size_t n) {
    const u8* hit = NULL;
    for (const u8* p = from; p + n <= to; p++) {
        if (*p != *pat || memcmp(p, pat, n)) continue;
        if (hit) return NULL;
        hit = p;
    }
    return hit;
}

static bool ApplyPondEdge(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"PondEdge", L"Enabled", 0, ini)) return false;
    const u8* at = PDE_FROM && PDE_TO ? PdeFind((const u8*)(uintptr_t)PDE_FROM, (const u8*)(uintptr_t)PDE_TO, kPdeOld, sizeof(kPdeOld)) : NULL;
    if (!at) {
        Log("SKIP pondedge: the bytes were not found between 0x%08lX and 0x%08lX: not installed", PDE_FROM, PDE_TO);
        return false;
    }
    const bool ok = Write((void*)at, kPdeNew, sizeof(kPdeNew));
    Log("%s pondedge 0x%08lX (docs/12635): places on the shore of a pond on a lot are one step from the edge, not two", ok ? "OK  " : "FAIL",
        (DWORD)(uintptr_t)at);
    return ok;
}
