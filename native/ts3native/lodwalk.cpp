// lodwalk.cpp: [LodWalk] the every-fourth-frame walk of the scene LOD scheduler (0x6E7DB0) over ALL scene objects.
// The walk asks SceneObject_GetWorldTransform (0x6FAF40) for a whole 4x4 matrix per object and reads only its last row
// (the position). Each object costs up to three memory waits. Here, at that one call site (0x6E7F3E):
//  - an object with no parent slot (+0x38 == 0) gives a pointer to its own matrix (+0x80), nothing is copied;
//  - the object 8 places further in the scheduler's flat pointer list is fetched ahead.
//  - an object that sits exactly on its parent slot (own row 3 = 0 0 0 1, slot +0x50 -> +8 = owner): its position is the slot's
//    local row 3 times the owner's matrix, in the game's order of additions. The game builds two full matrices for it.
// All others go to the game's function. No state is kept, so nothing can become stale.
// Enabled: 0 off, 1 on, 2 compare (the game's answer is used), 3 on/off in turns per walk, with cycles.
static const DWORD LW_POS = 0x006FAF40, LW_WALK = 0x006E7DB0;
static const u8 kLwPosBytes[] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0};
static const u8 kLwBefore[] = {0x8D, 0x94, 0x24, 0xC0, 0x00, 0x00, 0x00, 0x52, 0x8B, 0xCE};  // 0x6E7F34: lea edx,[esp+C0]; push edx; mov ecx,esi
static const u8 kLwAfter[] = {0x0F, 0x28, 0x48, 0x30};                                       // 0x6E7F43: movaps xmm1,[eax+30]
static const u8 kLwCount[] = {0x3B, 0x44, 0x24, 0x54};                                       // 0x6E8296: cmp eax,[esp+54] (blocks)
typedef float*(__fastcall* LwPosFn)(u8* obj, void* edx, float* out);
typedef void(__fastcall* LwWalkFn)(u8* self, void* edx, DWORD a, void* view, void* cam, void* sight, DWORD force, DWORD f);

static LONG g_lwOn;  // read by the stub
static DWORD g_lwPosOrig = LW_POS, g_lwWalkOrig = LW_WALK;
static UINT g_lwMode;
static DWORD g_lwTick;
static LONG g_lwWalks[2], g_lwSame, g_lwWrong, g_lwParent;
__declspec(align(16)) static const float kLwOrigin[4] = {0.0f, 0.0f, 0.0f, 1.0f};
static unsigned __int64 g_lwCyc[2], g_lwObjs[2];

// ecx = object, [esp+4] = out (16-byte aligned); only [eax+0x30] of the answer is good, the walk reads nothing else.
__declspec(naked) static void LwPosCore() {
    __asm {
        mov eax, [ecx + 0x38]
        test eax, eax
        je own
        mov eax, [eax + 0x50]
        test eax, eax
        je own
        mov edx, [eax + 8]
        test edx, edx
        je game
        movaps xmm0, [ecx + 0xB0]
        pcmpeqd xmm0, xmmword ptr [kLwOrigin]
        pmovmskb eax, xmm0
        cmp eax, 0xFFFF
        jne game
        mov eax, [ecx + 0x38]
        mov eax, [eax + 0x50]
        movaps xmm0, [eax + 0x40]
        movaps xmm1, xmm0
        shufps xmm1, xmm1, 0x00
        mulps xmm1, [edx + 0x80]
        movaps xmm2, xmm0
        shufps xmm2, xmm2, 0x55
        mulps xmm2, [edx + 0x90]
        addps xmm1, xmm2
        movaps xmm2, xmm0
        shufps xmm2, xmm2, 0xAA
        mulps xmm2, [edx + 0xA0]
        addps xmm1, xmm2
        shufps xmm0, xmm0, 0xFF
        mulps xmm0, [edx + 0xB0]
        addps xmm0, xmm1
        mov eax, [esp + 4]
        movaps [eax + 0x30], xmm0
        ret 4
    own:
        lea eax, [ecx + 0x80]
        ret 4
    game:
        jmp dword ptr [g_lwPosOrig]
    }
}

// ecx = object, ebx = its place in the block of 32, [esp] = return, [esp+4] = out. The walk's frame F = esp+8:
// [F+24] = the block's 32 pointers, [F+2C] = block number, [F+54] = number of blocks (the game reads all 32 of each).
__declspec(naked) static void LwPosStub() {
    __asm {
        cmp dword ptr [g_lwOn], 0
        je game
        lea eax, [ebx + 8]
        cmp eax, 32
        jb inside
        mov edx, [esp + 0x34]
        add edx, 1
        cmp edx, [esp + 0x5C]
        jae noahead
    inside:
        mov edx, [esp + 0x2C]
        mov eax, [edx + eax * 4]
        test eax, eax
        je noahead
        prefetcht0 [eax + 0x38]
        prefetcht0 [eax + 0x48]
        prefetcht0 [eax + 0xB0]
    noahead:
        jmp LwPosCore
    game:
        jmp dword ptr [g_lwPosOrig]
    }
}

// true when LwPosCore answers without the game's function
static bool LwPosOurs(const u8* obj) {
    const u8* const node = *(const u8* const*)(obj + 0x38);
    const u8* const slot = node ? *(const u8* const*)(node + 0x50) : NULL;
    return !slot || (*(const DWORD*)(slot + 8) != 0 && memcmp(obj + 0xB0, kLwOrigin, 16) == 0);
}

static float* __fastcall LwPosShadow(u8* obj, void* edx, float* out) {
    float* const r = ((LwPosFn)(uintptr_t)g_lwPosOrig)(obj, edx, out);
    if (!LwPosOurs(obj)) { ++g_lwParent; return r; }
    __declspec(align(16)) float mine[16];
    const float* const m = ((LwPosFn)(uintptr_t)LwPosCore)(obj, edx, mine);
    if (m[12] == r[12] && m[13] == r[13] && m[14] == r[14] && m[15] == r[15]) ++g_lwSame;
    else if (++g_lwWrong <= 10) Log("lodwalk MISMATCH object %p: %f %f %f, game %f %f %f", obj, m[12], m[13], m[14], r[12], r[13], r[14]);
    return r;
}

static void LwLine() {
    const DWORD now = GetTickCount();
    if (now - g_lwTick < 60000) return;
    g_lwTick = now;
    for (int i = 0; i < 2; i++)
        if (g_lwWalks[i])
            Log("lodwalk: %s: %ld full walks, %lu objects a walk, %lu cycles an object", i ? "on" : "game", g_lwWalks[i],
                (DWORD)(g_lwObjs[i] / g_lwWalks[i]), (DWORD)(g_lwObjs[i] ? g_lwCyc[i] / g_lwObjs[i] : 0));
    if (g_lwMode == 2) Log("lodwalk: compared: same %ld, wrong %ld, left to the game %ld", g_lwSame, g_lwWrong, g_lwParent);
}

static void __fastcall LwWalkHook(u8* self, void* edx, DWORD a, void* view, void* cam, void* sight, DWORD force, DWORD f) {
    const LwWalkFn game = (LwWalkFn)(uintptr_t)g_lwWalkOrig;
    if ((((*(const DWORD*)(self + 0x1C)) + 1) & 3) != 0 && (force & 0xFF) == 0) {  // three of four frames: it returns at once
        game(self, edx, a, view, cam, sight, force, f);
        return;
    }
    if (g_lwMode == 3) g_lwOn = !g_lwOn;
    const int k = g_lwOn ? 1 : 0;
    const u8* const list = *(const u8* const*)(self + 0x20);
    const DWORD n = (DWORD)(*(const LONG*)(list + 8) - *(const LONG*)(list + 4)) / 4;
    const unsigned __int64 t = __rdtsc();
    game(self, edx, a, view, cam, sight, force, f);
    g_lwCyc[k] += __rdtsc() - t, g_lwObjs[k] += n, ++g_lwWalks[k];
    LwLine();
}

static bool ApplyLodWalk(const wchar_t* ini) {
    g_lwMode = GetPrivateProfileIntW(L"LodWalk", L"Enabled", 0, ini);
    if (!g_lwMode) return false;
    if (g_lwMode > 3) { Log("SKIP lodwalk: Enabled=%u is not 0 to 3", g_lwMode); return false; }
    if (!Matches((const void*)(uintptr_t)LW_POS, kLwPosBytes, sizeof(kLwPosBytes)) || !Matches((const void*)(uintptr_t)0x006E7F34, kLwBefore, sizeof(kLwBefore)) ||
        !Matches((const void*)(uintptr_t)0x006E7F43, kLwAfter, sizeof(kLwAfter)) || !Matches((const void*)(uintptr_t)0x006E8296, kLwCount, sizeof(kLwCount))) {
        Log("SKIP lodwalk: bytes of 0x6FAF40 or 0x6E7DB0 differ: not installed");
        return false;
    }
    g_lwOn = g_lwMode == 1;
    g_lwTick = GetTickCount();
    const CallSite s[] = {
        {0x006E7F3E, LW_POS, g_lwMode == 2 ? (void*)LwPosShadow : (void*)LwPosStub},
        {0x006F20AB, LW_WALK, (void*)LwWalkHook},
        {0x006F3D27, LW_WALK, (void*)LwWalkHook},
    };
    if (!PatchCalls("lodwalk (scene LOD scheduler)", s, 3)) return false;
    Log("OK   lodwalk: mode %u", g_lwMode);
    return true;
}
