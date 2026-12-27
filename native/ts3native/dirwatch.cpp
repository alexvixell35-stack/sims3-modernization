// [DirWatchGuard] (docs/890): bounds EA's directory-watch record walk. Code default 0, shipped ini Enabled=1 (#833). Included by ts3native.cpp after savewrite.cpp.
//
// EA's watch thread 0x4DAE40 (started by 0x4DB290 for EAIO watchers: the resource system's ShadowWatcher 0x737950, ArgScript
// 0x409820, a config watcher 0x4A43C0) loops: overlapped ReadDirectoryChangesW (resolved into 0x11C7BD4) into an 8 KB stack
// buffer [esp+0x3D4], WaitForMultipleObjectsEx on {completion event, stop event}, then walks the FILE_NOTIFY_INFORMATION
// records. The byte count (OVERLAPPED.InternalHigh at obj+0x230) is never read, and each record's FileNameLength is memcpy'd
// (call 0xF7E8A6 at 0x4DAF32) into the 0x200-byte stack buffer [esp+0x1D4] that sits right below the record buffer. A record
// whose header straddles the buffer end (seen at offset 0x1FF8 in every logged case) has its length read from the stack above
// the buffer: memcpy copies upward until its source leaves the mapping, overwriting the thread's own stack above the 0x200
// buffer (SEH chain included) and the 1 MB region mapped right above that stack, and the thread dies in later AVs at eip 0.
// Fix: the 6-byte `mov al,[ebx+0x240]` at 0x4DAF06 (the "still running" check between the wait and the walk) becomes a call to
// DwgStub. DwgBatch walks the chain first (dirwatch-core.h) and cuts it at the last record that is in bounds; al is the game's
// own flag, or 0 when no record is good, which takes the game's `je 0x4DB1EA`: that path reads the flag again and, the watcher
// still running, issues the next ReadDirectoryChangesW (the path the game takes when it is told to stop, minus the stop).
static const DWORD DWG_SITE = TS3A(0x004DAF06), DWG_READ = TS3A(0x004DAED1), DWG_COPY = TS3A(0x004DAF22), DWG_THREAD = TS3A(0x004DAE40);
// mov al,[ebx+240h]; test al,al; je 0x4DB1EA (rel 0x2D6); lea edi,[esp+3D4h]; lea ebp,[ebx+0Ch]; jmp short 0x4DAF22
static const u8 kDwgSite[24] = {0x8A, 0x83, 0x40, 0x02, 0x00, 0x00, 0x84, 0xC0, 0x0F, 0x84, 0xD6, 0x02,
                                0x00, 0x00, 0x8D, 0xBC, 0x24, 0xD4, 0x03, 0x00, 0x00, 0x8D, 0x6B, 0x0C};
// push 2000h; lea ecx,[esp+3ECh] (the read's buffer size and the same buffer, 6 pushes deeper)
static const u8 kDwgRead[12] = {0x68, 0x00, 0x20, 0x00, 0x00, 0x8D, 0x8C, 0x24, 0xEC, 0x03, 0x00, 0x00};
// mov ecx,[edi+8]; push ecx; lea edx,[edi+0Ch]; push edx; lea eax,[esp+1DCh]; push eax; call (the 0x200 name buffer)
static const u8 kDwgCopy[17] = {0x8B, 0x4F, 0x08, 0x51, 0x8D, 0x57, 0x0C, 0x52, 0x8D, 0x84, 0x24, 0xDC, 0x01, 0x00, 0x00, 0x50, 0xE8};

enum { DWG_LINES = 32, DWG_PATH_LINES = 16, DWG_OBJS = 32 };
// on: the site is patched. batches: walks checked; records: records left for the game; cut: batches cut after >= 1 record;
// skipped: batches with no good record (the game reads again); reason[]: cut + skipped by DWG_* reason; notOk: batches whose
// request had a non-success status or an unusable count (bounded by the buffer's end); lines / pathLines: cut and
// skip lines / first-batch lines written
static struct DwgCounters { LONG on, batches, records, cut, skipped, reason[DWG_REASONS], notOk, lines, pathLines; } g_dwgk;
static volatile LONG g_dwgObj[DWG_OBJS];  // watcher objects whose path was logged

static size_t CrScrub(const char* in, size_t n, char* out, size_t cap);  // crashreport.cpp (included later)

static void DwgPath(const u8* obj, char* out, int n) {
    // obj+0xC: the watched directory, a NUL-terminated UTF-16 string the thread itself reads at 0x4DAF1B (room up to obj+0x20C)
    wchar_t w[257];
    int i = 0;
    for (; i < 256; i++) { w[i] = ((const wchar_t*)(obj + 0xC))[i]; if (!w[i]) break; }
    w[i] = 0;
    char raw[260 * 3];
    if (!WideCharToMultiByte(CP_UTF8, 0, w, -1, raw, sizeof(raw), nullptr, nullptr)) raw[0] = '?', raw[1] = 0;
    // players share ts3native.log: the profile path never goes in it (<TS3User>, <home>, \Users\<user>; needles from
    // [UserDiag]/[CrashReport], the \Users\ rule always)
    CrScrub(raw, strlen(raw), out, (size_t)n);
}

// Called by DwgStub on the watch thread after a completed read. Returns the byte the game's `mov al` would load, or 0.
static BYTE __stdcall DwgBatch(u8* obj, u8* buf) {
    const BYTE flag = obj[0x240];
    if (!flag) return 0;  // stopping: the game exits without walking
    InterlockedIncrement(&g_dwgk.batches);
    const unsigned long status = *(const DWORD*)(obj + 0x22C), info = *(const DWORD*)(obj + 0x230);
    if (!(status == 0 && info >= DWG_HDR && info <= DWG_BUF)) InterlockedIncrement(&g_dwgk.notOk);
    DwgWalkResult r;
    DwgWalk(buf, DwgLimit(status, info), &r);
    InterlockedExchangeAdd(&g_dwgk.records, (LONG)r.kept);
    bool first = false;
    for (int i = 0; i < DWG_OBJS; i++) {
        const LONG v = g_dwgObj[i];
        if (v == (LONG)(uintptr_t)obj) break;
        if (!v && InterlockedCompareExchange(&g_dwgObj[i], (LONG)(uintptr_t)obj, 0) == 0) { first = true; break; }
    }
    if (r.reason == DWG_OK && !first) return flag;
    if (r.reason != DWG_OK) {
        InterlockedIncrement(r.kept ? &g_dwgk.cut : &g_dwgk.skipped);
        InterlockedIncrement(&g_dwgk.reason[r.reason]);
    }
    if (InterlockedIncrement(r.reason == DWG_OK ? &g_dwgk.pathLines : &g_dwgk.lines) <= (r.reason == DWG_OK ? DWG_PATH_LINES : DWG_LINES)) {
        char path[520];
        DwgPath(obj, path, sizeof(path));
        static const char* const kWhy[DWG_REASONS] = {"ok", "record header past the end", "name past the end", "name longer than 0x1FF bytes"};
        if (r.reason == DWG_OK)
            Log("dir watch guard: watcher 0x%08lX watches \"%s\" (filter flags 0x%lX, subtree %lu); first batch %lu records, status 0x%08lX, "  // log-path: ok DwgPath scrubs (CrScrub)
                "bytes %lu", (DWORD)(uintptr_t)obj, path, *(const DWORD*)(obj + 0x20C), *(const DWORD*)(obj + 0x210) & 1, r.kept, status, info);
        else
            Log("dir watch guard: watcher 0x%08lX \"%s\": batch %s after %lu good records: %s at offset 0x%lX (name length 0x%lX), "  // log-path: ok DwgPath scrubs (CrScrub)
                "status 0x%08lX, bytes %lu, walked to 0x%lX; totals batches %ld cut %ld skipped %ld", (DWORD)(uintptr_t)obj, path,
                r.kept ? "cut" : "skipped", r.kept, kWhy[r.reason], r.badAt, r.badLen, status, info, r.limit, g_dwgk.batches, g_dwgk.cut,
                g_dwgk.skipped);
    }
    return r.kept ? flag : 0;
}

// Replaces `mov al,[ebx+240h]` (6 bytes, call + nop). ebx = the watcher object; the record buffer is the game's [esp+3D4h],
// here [esp + 36 (pushad + return address) + 3D4h]. Only al changes, as with the original instruction; flags are set by the
// game's `test al,al` that follows.
static __declspec(naked) void DwgStub() {
    __asm {
        pushad
        lea eax, [esp + 36 + 0x3D4]
        push eax
        push ebx
        call DwgBatch
        mov byte ptr [esp + 28], al
        popad
        ret
    }
}

static void InstallDirWatchGuard(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"DirWatchGuard", L"Enabled", 0, ini)) return;
    // no ts3a_noaddr return: EA 1.69.47 has all four rows (docs/890 §7); a 0 row (retail) or other bytes fail Matches and SKIP
    if (!Matches((const void*)(uintptr_t)DWG_SITE, kDwgSite, sizeof(kDwgSite)) ||
        !Matches((const void*)(uintptr_t)DWG_READ, kDwgRead, sizeof(kDwgRead)) ||
        !Matches((const void*)(uintptr_t)DWG_COPY, kDwgCopy, sizeof(kDwgCopy))) {
        Log("SKIP dir watch guard: watch thread 0x%08lX differs at 0x%08lX / 0x%08lX / 0x%08lX (another build or mod), nothing written",
            DWG_THREAD, DWG_SITE, DWG_READ, DWG_COPY);
        return;
    }
    u8 code[6] = {0xE8, 0, 0, 0, 0, 0x90};
    const LONG rel = (LONG)((uintptr_t)DwgStub - (DWG_SITE + 5));
    memcpy(code + 1, &rel, 4);
    if (!Write((void*)(uintptr_t)DWG_SITE, code, sizeof(code))) {
        Log("FAIL dir watch guard: VirtualProtect at 0x%08lX (err %lu)", DWG_SITE, GetLastError());
        return;
    }
    g_dwgk.on = 1;
    Log("OK   dir watch guard: 0x%08lX -> DwgStub (watch thread 0x%08lX: records walked only inside the bytes read and the 8 KB buffer, "
        "names only up to 0x1FF bytes; a bad record ends the batch; docs/890)", DWG_SITE, DWG_THREAD);
}

static void DwgLogCounters() {
    if (!g_dwgk.on) return;
    Log("dir watch guard: batches %ld, records walked %ld, batches cut %ld, skipped %ld (header out %ld, name out %ld, name too long %ld), "
        "bounded by the buffer end (no usable count) %ld", g_dwgk.batches, g_dwgk.records, g_dwgk.cut, g_dwgk.skipped,
        g_dwgk.reason[DWG_HDR_OUT], g_dwgk.reason[DWG_NAME_OUT], g_dwgk.reason[DWG_NAME_LONG], g_dwgk.notOk);
}
