// lodwalk.cpp: [LodWalk] the every-fourth-frame walk of the scene LOD scheduler (0x6E7DB0) over ALL scene objects.
// The walk asks SceneObject_GetWorldTransform (0x6FAF40) for a whole 4x4 matrix per object and reads only its last row
// (the position). Each object costs up to three memory waits. Here, at that one call site (0x6E7F3E):
//  - an object with no parent slot (+0x38 == 0) gives a pointer to its own matrix (+0x80), nothing is copied;
//  - the object 8 places further in the scheduler's flat pointer list is fetched ahead.
// Objects with a parent slot go to the game's function. No state is kept, so nothing can become stale.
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
static unsigned __int64 g_lwCyc[2], g_lwObjs[2];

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
        cmp dword ptr [ecx + 0x38], 0
        jne game
        lea eax, [ecx + 0x80]
        ret 4
    game:
        jmp dword ptr [g_lwPosOrig]
    }
}

static float* __fastcall LwPosShadow(u8* obj, void* edx, float* out) {
    float* const r = ((LwPosFn)(uintptr_t)g_lwPosOrig)(obj, edx, out);
    if (*(const DWORD*)(obj + 0x38) != 0) ++g_lwParent;
    else if (memcmp(r + 12, obj + 0xB0, 16) == 0) ++g_lwSame;
    else if (++g_lwWrong <= 10) Log("lodwalk MISMATCH object %p", obj);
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
    if (g_lwMode == 2) Log("lodwalk: compared: same %ld, wrong %ld, with parent slot (not compared) %ld", g_lwSame, g_lwWrong, g_lwParent);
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
