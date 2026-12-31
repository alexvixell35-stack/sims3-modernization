// docs/12636 [WaterQueue]: the search for a way over water keeps its queue in order. Included by ts3native.cpp.
//
// The search 0x620560 (boats, houseboats, swimmers) keeps the cells still to visit in a heap of {cell, priority}, base esp+7Ch, end
// esp+80h. When it finds a cheaper way to a cell that is already in the heap, it copies the heap (0x90B690, copy at esp+0B8h), looks
// for the cell in the copy, writes the better priority INTO THE COPY (0x620999) and then sorts the original, in which the cell still
// has its old priority (0x6209B6). The copy is freed. So the cell is visited too late, and since visited cells are never opened again,
// a longer way can win [verified disassembly]. Fix: the priority goes into the original at the same index. Same length, no code added.
// The 35 bytes hold no address, so they are searched between two mapped functions: that covers the EA 1.69 and retail builds.
static const DWORD WQ_FROM = TS3A(0x006207FB), WQ_TO = TS3A(0x00620CC0);
static const u8 kWqOld[35] = {0xF3, 0x0F, 0x58, 0x44, 0xC1, 0x04,    // addss xmm0,[ecx+eax*8+4]   the copy's old priority
                              0x8B, 0x94, 0x24, 0x80, 0, 0, 0,       // mov edx,[esp+80h]          the heap's end
                              0xF3, 0x0F, 0x11, 0x44, 0xC1, 0x04,    // movss [ecx+eax*8+4],xmm0   into the copy
                              0x8B, 0x8C, 0x24, 0x8C, 0, 0, 0,       // mov ecx,[esp+8Ch]
                              0x51, 0x50,                            // push ecx ; push eax        compare, index
                              0x8B, 0x84, 0x24, 0x84, 0, 0, 0};      // mov eax,[esp+84h]          the heap's base
static const u8 kWqNew[35] = {0xF3, 0x0F, 0x58, 0x44, 0xC1, 0x04,    // addss xmm0,[ecx+eax*8+4]
                              0x8B, 0x94, 0x24, 0x80, 0, 0, 0,       // mov edx,[esp+80h]
                              0x8B, 0x4C, 0x24, 0x7C,                // mov ecx,[esp+7Ch]          the heap's base
                              0xF3, 0x0F, 0x11, 0x44, 0xC1, 0x04,    // movss [ecx+eax*8+4],xmm0   into the heap
                              0xFF, 0xB4, 0x24, 0x8C, 0, 0, 0, 0x50, // push [esp+8Ch] ; push eax
                              0x8B, 0xC1, 0x66, 0x90};               // mov eax,ecx ; nop

static bool ApplyWaterQueue(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"WaterQueue", L"Enabled", 0, ini)) return false;
    const u8* at = NULL;
    DWORD hits = 0;
    for (DWORD a = WQ_FROM; WQ_FROM && a + sizeof(kWqOld) <= WQ_TO; a++)
        if (!memcmp((const void*)(uintptr_t)a, kWqOld, sizeof(kWqOld))) at = (const u8*)(uintptr_t)a, hits++;
    if (hits != 1) {
        Log("SKIP waterqueue: the bytes were found %lu times between 0x%08lX and 0x%08lX: not installed", hits, WQ_FROM, WQ_TO);
        return false;
    }
    const bool ok = Write((void*)at, kWqNew, sizeof(kWqNew));
    Log("%s waterqueue 0x%08lX (docs/12636): a cheaper way over water moves its cell forward in the queue", ok ? "OK  " : "FAIL", (DWORD)(uintptr_t)at);
    return ok;
}
