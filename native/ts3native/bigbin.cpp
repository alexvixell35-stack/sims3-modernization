// [BigBin]: the two size-ordered large-bin walks of EA's GeneralAllocator_MallocCore 0x4E5E40, from both ends at once. Included by
// ts3native.cpp.
//
// The allocator is a dlmalloc 2.7 derivative. Chunk: {+0 previous size, +4 size | flags, +8 bk, +Ch fd}, user data at +10h. Bin i is
// the list head at heap + i * 8 + 28h, read as a chunk. Large bins (chunk size >= 512) run from the largest chunk (head +Ch, along
// +Ch) to the smallest (head +8, along +8). Every chunk is a cache miss [verified disassembly]:
//   0x4E6060 sort a freed chunk in: from the LARGEST chunk down to the first one that is not larger. The code before it has already
//            compared the smallest chunk, so the walk always ends inside the bin.
//   0x4E60C0 look for a chunk: from the SMALLEST chunk up to the first one that is large enough; a bin whose largest chunk is too
//            small is walked from end to end for nothing.
// The bin is always in size order (0x4E6093 is the only place that puts a chunk into a large bin), so the place asked for can be
// reached from either end: both walks here take one step from each end in turn. The two chains of cache misses do not depend on each
// other, so the CPU runs them together, and the shorter one ends the walk. Same place, same chunk. Nothing is stored between calls;
// the caller holds the heap's lock as before.
static const DWORD BB_SORT = TS3A(0x004E6055), BB_SORT_BACK = TS3A(0x004E6070);
static const DWORD BB_FIND = TS3A(0x004E60C0), BB_FIND_HIT = TS3A(0x004E62D2), BB_FIND_NONE = TS3A(0x004E60D8);
// jmp 4E6060 ; lea esp,[esp+0] ; mov edi,edi ; loop: mov edx,[edx+0Ch] ; mov esi,[edx+4] ; and esi,7FFFFFF8h ; cmp eax,esi ; jb loop ; mov esi,[edx+8]
static const u8 kBbSort[] = {0xEB, 0x09, 0x8D, 0xA4, 0x24, 0x00, 0x00, 0x00, 0x00, 0x8B, 0xFF, 0x8B, 0x52, 0x0C, 0x8B,
                             0x72, 0x04, 0x81, 0xE6, 0xF8, 0xFF, 0xFF, 0x7F, 0x3B, 0xC6, 0x72, 0xF0, 0x8B, 0x72, 0x08};
// loop: mov ecx,[eax+4] ; and ecx,7FFFFFF8h ; cmp ecx,esi ; jae 4E62D2 ; mov eax,[eax+8] ; cmp eax,edx ; jne loop
static const u8 kBbFind[] = {0x8B, 0x48, 0x04, 0x81, 0xE1, 0xF8, 0xFF, 0xFF, 0x7F, 0x3B, 0xCE, 0x0F,
                             0x83, 0x01, 0x02, 0x00, 0x00, 0x8B, 0x40, 0x08, 0x3B, 0xC2, 0x75, 0xE8};

struct BbChunk { DWORD prevSize, size; BbChunk *bk, *fd; };
static __forceinline DWORD BbSize(const BbChunk* c) { return c->size & 0x7FFFFFF8; }

// The first chunk from the large end with size <= n. first = the largest chunk, known to be > n; the smallest is known to be <= n.
static BbChunk* BbSortFast(BbChunk* first, const BbChunk* bin, DWORD n) {
    BbChunk *a = first, *b = bin->bk;
    for (;;) {
        a = a->fd;
        BbChunk* const up = b->bk;
        _mm_prefetch((const char*)up, _MM_HINT_T0);  // both misses under way before either size is looked at
        if (BbSize(a) <= n) return a;
        if (BbSize(up) > n) return b;
        b = up;
    }
}
// The first chunk from the small end with size >= n, NULL = none. last = the smallest chunk; the bin is not empty.
static BbChunk* BbFindFast(BbChunk* last, const BbChunk* bin, DWORD n) {
    BbChunk *a = last, *b = bin->fd;
    _mm_prefetch((const char*)b, _MM_HINT_T0);
    if (BbSize(a) >= n) return a;
    if (BbSize(b) < n) return NULL;  // even the largest is too small
    for (;;) {
        a = a->bk;
        BbChunk* const down = b->fd;
        _mm_prefetch((const char*)down, _MM_HINT_T0);
        if (BbSize(a) >= n) return a;
        if (BbSize(down) < n) return b;
        b = down;
    }
}

// Enabled=2: the game's own walk gives the answer; the new one is compared, and the lengths are counted. "kinds" = how many different
// sizes the game's walk passed: what a list that skips equal sizes would still have to visit.
struct BbStat { volatile LONG calls, wrong, steps, best, kinds, over[4]; };  // over: walks longer than 4, 16, 64, 256 steps
static BbStat g_bbSort, g_bbFind;
static int g_bbMode;
static void BbNote(BbStat& s, const char* what, LONG steps, LONG best, LONG kinds, bool same) {
    InterlockedExchangeAdd(&s.steps, steps), InterlockedExchangeAdd(&s.best, best), InterlockedExchangeAdd(&s.kinds, kinds);
    for (int i = 0; i < 4; i++)
        if (steps > (4 << (2 * i))) InterlockedIncrement(&s.over[i]);
    const LONG wrong = same ? s.wrong : InterlockedIncrement(&s.wrong), n = InterlockedIncrement(&s.calls);
    if ((!same && wrong <= 20) || n % 500000 == 0) {
        Log("bigbin %s: %ld walks, %ld WRONG; chunks passed %ld, from the nearer end %ld, different sizes %ld; walks over 4/16/64/256: "
            "%ld/%ld/%ld/%ld", what, n, wrong, s.steps, s.best, s.kinds, s.over[0], s.over[1], s.over[2], s.over[3]);
        if (n % 500000 == 0) s.steps = s.best = s.kinds = 0;  // the sums are per 500,000 walks, so that they fit
    }
}
static BbChunk* __fastcall BbSort(BbChunk* first, const BbChunk* bin, DWORD n) {
    if (g_bbMode != 2) return BbSortFast(first, bin, n);
    BbChunk* c = first;
    LONG steps = 0, kinds = 1, rest = 0;
    do {
        const DWORD was = BbSize(c);
        c = c->fd, steps++;
        if (BbSize(c) != was) kinds++;
    } while (n < BbSize(c));
    for (const BbChunk* p = c; p != bin && rest < steps; p = p->fd) rest++;
    BbNote(g_bbSort, "sort", steps, rest < steps ? rest : steps, kinds, BbSortFast(first, bin, n) == c);
    return c;
}
static BbChunk* __fastcall BbFind(BbChunk* last, const BbChunk* bin, DWORD n) {
    if (g_bbMode != 2) return BbFindFast(last, bin, n);
    BbChunk* c = last;
    LONG steps = 0, kinds = 1, rest = 0;
    DWORD was = BbSize(c);
    while (c != bin && BbSize(c) < n) {
        if (BbSize(c) != was) kinds++, was = BbSize(c);
        c = c->bk, steps++;
    }
    for (const BbChunk* p = c; p != bin && rest < steps; p = p->bk) rest++;
    BbChunk* const hit = c == bin ? NULL : c;
    BbNote(g_bbFind, "find", steps, rest < steps ? rest : steps, kinds, BbFindFast(last, bin, n) == hit);
    return hit;
}

// 0x4E6055: eax = size, ecx = bin number, edx = largest chunk (> size), ebp = heap, edi = the freed chunk. Back at 0x4E6070 with
// edx = the place; ecx, ebp, edi kept, eax / ebx / esi are written before they are read there.
static __declspec(naked) void BbSortEntry() {
    __asm {
        push ecx
        push eax
        lea eax, [ebp + ecx * 8 + 0x28]
        mov ecx, edx
        mov edx, eax
        call BbSort
        mov edx, eax
        pop ecx
        jmp dword ptr [BB_SORT_BACK]
    }
}
// 0x4E60C0: eax = smallest chunk, edx = bin, esi = size, ebx = bin number. Hit: 0x4E62D2 with eax = chunk, ecx = its size. None:
// 0x4E60D8 (reads ebx and ebp only).
static __declspec(naked) void BbFindEntry() {
    __asm {
        push esi
        mov ecx, eax
        call BbFind
        test eax, eax
        jz none
        mov ecx, dword ptr [eax + 4]
        and ecx, 0x7FFFFFF8
        jmp dword ptr [BB_FIND_HIT]
    none:
        jmp dword ptr [BB_FIND_NONE]
    }
}
static bool BbJump(DWORD at, void* to) {  // 5 bytes that no other jump lands inside [verified]
    u8 j[5] = {0xE9};
    const DWORD rel = (DWORD)(uintptr_t)to - (at + 5);
    memcpy(j + 1, &rel, 4);
    return Write((void*)(uintptr_t)at, j, sizeof(j));
}

static bool ApplyBigBin(const wchar_t* ini) {
    g_bbMode = GetPrivateProfileIntW(L"BigBin", L"Enabled", 0, ini);
    if (!g_bbMode) return false;
    const void *a = (const void*)(uintptr_t)BB_SORT, *b = (const void*)(uintptr_t)BB_FIND;
    if (!a || !b || !Matches(a, kBbSort, sizeof(kBbSort)) || !Matches(b, kBbFind, sizeof(kBbFind))) {
        Log("SKIP bigbin: bytes at 0x%08lX or 0x%08lX differ: not installed", BB_SORT, BB_FIND);
        return false;
    }
    const bool s = BbJump(BB_SORT, (void*)BbSortEntry), f = BbJump(BB_FIND, (void*)BbFindEntry);  // each one is complete on its own
    Log("%s bigbin: large-bin walks of the EA heap from both ends%s", s && f ? "OK  " : "PARTIAL", g_bbMode == 2 ? " (compare only)" : "");
    return s || f;
}
