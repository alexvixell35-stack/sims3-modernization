// docs/890: [DirWatchGuard] record walk (dirwatch-core.h) on fake FILE_NOTIFY_INFORMATION buffers; DwgPath scrub on a fake watcher.
#pragma once

// one record at o: NextEntryOffset, Action, FileNameLength (no name bytes needed)
static void DwgPut(unsigned char* b, unsigned long o, unsigned long next, unsigned long len) {
    const unsigned long v[3] = {next, 1, len};
    for (int i = 0; i < 3; i++)
        for (int k = 0; k < 4; k++) b[o + 4 * i + k] = (unsigned char)(v[i] >> (8 * k));
}

static void TestDirWatchGuard() {
    static unsigned char b[DWG_BUF + 16];
    DwgWalkResult r;
    // the bound: a successful request with a usable count, else the buffer's end
    assert(DwgLimit(0, 40) == 40 && DwgLimit(0, 0) == DWG_BUF && DwgLimit(0x10C, 40) == DWG_BUF && DwgLimit(0, DWG_BUF + 4) == DWG_BUF);
    assert(DwgLimit(0, 11) == DWG_BUF);
    // a valid chain in bounds is untouched
    memset(b, 0xCC, sizeof(b));
    DwgPut(b, 0, 40, 26); DwgPut(b, 40, 44, 30); DwgPut(b, 84, 0, 26);
    DwgWalk(b, 124, &r);
    assert(r.reason == DWG_OK && r.kept == 3 && DwgRd(b) == 40 && DwgRd(b + 40) == 44);
    // the logged crash: a chain that ends in a header at 0x1FF8 (its FileNameLength would be read past the buffer)
    memset(b, 0, sizeof(b));
    DwgPut(b, 0, 0x1FC0, 20); DwgPut(b, 0x1FC0, 0x38, 20); b[0x1FF8] = 0x10;
    DwgWalk(b, DWG_BUF, &r);
    assert(r.reason == DWG_HDR_OUT && r.kept == 2 && r.badAt == 0x1FF8 && DwgRd(b + 0x1FC0) == 0 && DwgRd(b) == 0x1FC0);
    // bytes returned bound the walk: a stale chain past the count is cut at the last record inside it
    memset(b, 0, sizeof(b));
    DwgPut(b, 0, 40, 26); DwgPut(b, 40, 40, 26); DwgPut(b, 80, 0, 26);
    DwgWalk(b, DwgLimit(0, 80), &r);
    assert(r.reason == DWG_HDR_OUT && r.kept == 2 && DwgRd(b + 40) == 0 && DwgRd(b) == 40);
    // a name that leaves the range: cut before it
    memset(b, 0, sizeof(b));
    DwgPut(b, 0, 0x1FE0, 20); DwgPut(b, 0x1FE0, 0, 0x40);
    DwgWalk(b, DWG_BUF, &r);
    assert(r.reason == DWG_NAME_OUT && r.kept == 1 && r.badAt == 0x1FE0 && r.badLen == 0x40 && DwgRd(b) == 0);
    // a name longer than the game's 0x200 buffer (with its terminator) ends the batch; 0x1FF still fits
    memset(b, 0, sizeof(b));
    DwgPut(b, 0, 0x210, 0x1FF); DwgPut(b, 0x210, 0, 0x200);
    DwgWalk(b, DWG_BUF, &r);
    assert(r.reason == DWG_NAME_LONG && r.kept == 1 && r.badLen == 0x200 && DwgRd(b) == 0);
    // first record bad: nothing kept (the batch is skipped), nothing written
    memset(b, 0, sizeof(b));
    DwgPut(b, 0, 0, 0x011C0DD2);
    DwgWalk(b, DWG_BUF, &r);
    assert(r.reason == DWG_NAME_LONG && r.kept == 0 && DwgRd(b + 8) == 0x011C0DD2);
    // a huge NextEntryOffset (wraps a 32-bit add) is out of range, not a jump back
    memset(b, 0, sizeof(b));
    DwgPut(b, 0, 0xFFFFFFF0, 10);
    DwgWalk(b, DWG_BUF, &r);
    assert(r.reason == DWG_HDR_OUT && r.kept == 1 && r.badAt == 0xFFFFFFF0 && DwgRd(b) == 0);
    // the logged watch path never holds the profile path (players share ts3native.log): \Users\ rule with no needles,
    // <TS3User> with them
    static unsigned char obj[0x244];
    const wchar_t* const kWatched = L"C:\\Users\\<user>\\Documents\\Electronic Arts\\The Sims 3\\Mods";
    memset(obj, 0, sizeof(obj));
    memcpy(obj + 0xC, kWatched, (wcslen(kWatched) + 1) * sizeof(wchar_t));
    const int saved = g_crNeedleN;
    char p[520];
    g_crNeedleN = 0;
    DwgPath(obj, p, sizeof(p));
    assert(!strstr(p, "Alice") && !strcmp(p, "C:\\Users\\<user>\\Documents\\Electronic Arts\\The Sims 3\\Mods"));
    CrAddNeedle(L"C:\\Users\\<user>\\Documents\\Electronic Arts\\The Sims 3\\", "<TS3User>", 4);
    CrAddNeedle(L"C:\\Users\\<user>", "<home>", 4);
    DwgPath(obj, p, sizeof(p));
    assert(!strcmp(p, "<TS3User>\\Mods"));
    g_crNeedleN = saved;
}
