// [RoomSolve] (2026-12-23): room lighting keeps to one time limit a frame. Included by ts3native.cpp after probelight.cpp.
//
// 0x6A3F80 (room, stopwatch, budget) goes on with a room whose state +0xF0 is 3; 0x6A3C90 resumes at sub-step +0xEC and is done at 9.
// [measured, Icopolis 1223b, slow camera pan: 1608 ms a minute, single steps up to 102 ms, 36 rooms a minute; 132 frames a minute with
// 4 ms and more, 14 with 12 ms and more]
// Two causes. Each lot (and Apex's drain) has its own budget, so they add up in one frame. And 0x69E8A0 looks at the clock only every
// +0x16C texels: 1 + a fifth of the texels the budget held in the pass before (0x69E8EA..0x69E929). After a fast pass (few lamps) or a
// larger budget that number is far too high for a slow one.
// Fix: at most CapUs for all rooms of a frame, and the clock is read every 4 texels. Same work, same light, over more frames.
// A solve that must end now (+0x164 == 0) and one with no world manager running (budget 1000 ms: a load) keep the game's own budget.
//
// The first lighting of a lot that streams in (lot lighting +0x4F, set 0xAEA911, cleared 0xAEB089) gets 30 ms a frame when the lot is the
// one in focus (SceneObjMgr +0x10D0 / +0x10E0; budgets: 0xADB120). [measured, 1223h: 375 such steps, 274 frames of 8 ms and more, up to
// 143 ms; 1223d: 81 ms of work for a middle lot, 222 ms for the largest] RoomFirst: FirstUs a frame for it, clock read as above.
//
// Log=1 also tells how many solves had the inputs of the room's last one.
// Inputs: the room's light list (+0xC8: place, range, colour, strength, lit), its walls (+0x30, +0x40, +0xD8: sizes) and its class (+0xF4).
static const DWORD RSM_SITE = TS3A(0x006A3F96), RSM_SOLVE = TS3A(0x006A3C90), RSM_FRAME = TS3A(0x00ECAA50), RSM_SERVICES = TS3A(0x00588E00), RSM_ELAPSED = TS3A(0x004F33C0);
struct RoomSolveCounters { volatile LONG mode; LONG capUs, log, waits, shorter, often, whole, frames, over4, over8, frameMaxUs, solves, us, stepMaxUs, longSteps, longUs, first, firstUs, same, sameUs, lights, walls, cls, lost, lostUs; };
extern "C" __declspec(dllexport) RoomSolveCounters ts3native_roomsolve = {};
struct RoomFirstCounters { volatile LONG mode; LONG capUs, steps[2], over8[2], maxUs[2], us[2]; };  // [mode]
extern "C" __declspec(dllexport) RoomFirstCounters ts3native_roomfirst = {};
struct RsmPrint { DWORD lights, walls, cls; };
struct RsmLamp { const u8* light; float at[3], range, colour[3], power, lit; };
struct RsmList { DWORD lot, lotHi, level, id; LONG n; RsmLamp l[48]; };       // Log=1: a room's lamps when it was last solved
struct RsmDiff { LONG added, gone, moved, lit, colour; float most; };          // most = largest change of a colour or strength, of 1
struct RsmRun { u8* room; RsmPrint in; LONG us, maxUs, calls; DWORD at; RsmDiff diff; };
struct RsmDone { DWORD lot, lotHi, level, id, at; RsmPrint in; };
typedef DWORD(__fastcall* RsmSolveFn)(u8* room, void*, void* watch, float budget);
typedef float(__fastcall* RsmElapsedFn)(void* watch);
static RsmSolveFn g_rsmSolve;
static RsmElapsedFn g_rsmElapsed;
static LONG g_rsmFrameUs;
static RsmList* g_rsmLists;  // 1024, only with Log=1
static RsmRun g_rsmRun[64];
static RsmDone g_rsmDone[4096];
static DWORD g_rsmLogAt;
static LONG g_rsmLines;

static DWORD RsmMix(DWORD h, DWORD v) { return (h ^ v) * 16777619u; }
static RsmPrint RsmInputs(const u8* room) {
    RsmPrint p = {0, 2166136261u, *(DWORD*)(room + 0xF4)};
    for (const u8* const* l = *(const u8***)(room + 0xC8); l < *(const u8***)(room + 0xCC); l++) {
        DWORD h = RsmMix(2166136261u, *(DWORD*)(*l + 0x10));
        for (int o = 0xF0; o < 0x134; o += 4)
            if (o < 0x100 || o >= 0x120) h = RsmMix(h, *(DWORD*)(*l + o));
        p.lights += RsmMix(h, (*l)[0x100] & 0x21);  // alive, lit; a sum: the order of the list does not matter
    }
    static const int kLists[3] = {0x30, 0x40, 0xD8};
    for (int o : kLists) p.walls = RsmMix(p.walls, *(DWORD*)(room + o + 4) - *(DWORD*)(room + o));
    return p;
}
static RsmDiff RsmCompare(const u8* room) {
    RsmDiff d = {};
    if (!g_rsmLists) return d;
    static RsmList is;
    memset(&is, 0, sizeof(is));
    is.lot = *(DWORD*)(room + 0x10), is.lotHi = *(DWORD*)(room + 0x14), is.level = *(DWORD*)(*(u8**)room + 0x88), is.id = *(DWORD*)(room + 0xC);
    for (const u8* const* l = *(const u8***)(room + 0xC8); l < *(const u8***)(room + 0xCC) && is.n < (LONG)_countof(is.l); l++) {
        const float* f = (const float*)*l;
        is.l[is.n++] = {*l, {f[0x120 / 4], f[0x124 / 4], f[0x128 / 4]}, f[0x130 / 4], {f[0xF0 / 4], f[0xF4 / 4], f[0xF8 / 4]}, f[0x10 / 4], (*l)[0x100] & 0x20 ? 1.0f : 0.0f};
    }
    RsmList& was = g_rsmLists[RsmMix(RsmMix(RsmMix(RsmMix(2166136261u, is.lot), is.lotHi), is.level), is.id) >> 22];
    if (was.n && !memcmp(&was, &is, 16)) {
        for (LONG i = 0; i < is.n; i++) {
            const RsmLamp *a = NULL, &b = is.l[i];
            for (LONG k = 0; k < was.n && !a; k++) if (was.l[k].light == b.light) a = &was.l[k];
            if (!a) { d.added++; continue; }
            d.moved += memcmp(a->at, b.at, sizeof(b.at)) || a->range != b.range, d.lit += a->lit != b.lit;
            float most = 0;
            const float x[4] = {a->colour[0], a->colour[1], a->colour[2], a->power}, y[4] = {b.colour[0], b.colour[1], b.colour[2], b.power};
            for (int c = 0; c < 4; c++) {
                const float dv = fabsf(x[c] - y[c]), top = fabsf(x[c]) > fabsf(y[c]) ? fabsf(x[c]) : fabsf(y[c]);
                if (dv > 0 && dv / top > most) most = dv / top;
            }
            d.colour += most > 0;
            if (most > d.most) d.most = most;
        }
        for (LONG k = 0; k < was.n; k++) {
            bool here = false;
            for (LONG i = 0; i < is.n && !here; i++) here = is.l[i].light == was.l[k].light;
            d.gone += !here;
        }
    }
    was = is;
    return d;
}
static void RsmEnd(RsmRun& r, const u8* room) {
    RoomSolveCounters& c = ts3native_roomsolve;
    const DWORD lot = *(DWORD*)(room + 0x10), hi = *(DWORD*)(room + 0x14), id = *(DWORD*)(room + 0xC), level = *(DWORD*)(*(u8**)room + 0x88), now = GetTickCount();
    RsmDone& d = g_rsmDone[RsmMix(RsmMix(RsmMix(RsmMix(2166136261u, lot), hi), level), id) >> 20];
    const bool was = d.at && d.lot == lot && d.lotHi == hi && d.level == level && d.id == id;
    const bool dl = was && d.in.lights != r.in.lights, dw = was && d.in.walls != r.in.walls, dc = was && d.in.cls != r.in.cls;
    c.solves++;
    if (!was) c.first++, c.firstUs += r.us;
    else if (!dl && !dw && !dc) c.same++, c.sameUs += r.us;
    c.lights += dl, c.walls += dw, c.cls += dc;
    if (g_rsmLines++ < 1500)
        Log("room solve: lot %08lX%08lX level %ld room %ld class %ld: %ld ms in %ld calls, longest %ld ms; %s%s%s%s, %ld lamps (added %ld, gone %ld, moved %ld, switched %ld, colour %ld, most %ld %%), last solve %ld s ago", hi, lot, level, id, r.in.cls, r.us / 1000, r.calls, r.maxUs / 1000,
            !was ? "first" : dl || dw || dc ? "changed:" : "SAME inputs", dl ? " lamps" : "", dw ? " walls" : "", dc ? " class" : "", (LONG)(*(DWORD*)(room + 0xCC) - *(DWORD*)(room + 0xC8)) / 4, r.diff.added, r.diff.gone, r.diff.moved, r.diff.lit, r.diff.colour, (LONG)(r.diff.most * 100), was ? (LONG)(now - d.at) / 1000 : -1);
    d = {lot, hi, level, id, now ? now : 1, r.in};
    r.room = NULL;
}
static void __cdecl RsmFrame(float dt, float real) {  // the main loop's service update: every room of the frame is solved below it
    RoomSolveCounters& c = ts3native_roomsolve;
    if (g_rsmFrameUs) c.frames++, c.over4 += g_rsmFrameUs >= 4000, c.over8 += g_rsmFrameUs >= 8000;
    if (g_rsmFrameUs > c.frameMaxUs) c.frameMaxUs = g_rsmFrameUs;
    g_rsmFrameUs = 0;
    ((void(__cdecl*)(float, float))(uintptr_t)RSM_SERVICES)(dt, real);
}
static DWORD __fastcall RsmSolve(u8* room, void*, void* watch, float budget) {  // render thread
    RoomSolveCounters& c = ts3native_roomsolve;
    RoomFirstCounters& f = ts3native_roomfirst;
    const LONG fm = f.mode ? 1 : 0;
    const bool first = budget > 16.0f && budget < 100.0f && room[0x164];
    if (c.mode && room[0x164]) {
        if (budget > 16.0f && !(first && fm)) c.whole++;
        else {
            const LONG cap = first ? f.capUs : c.capUs;
            if (g_rsmFrameUs >= cap) return c.waits++, 0;
            const float till = g_rsmElapsed(watch) + (cap - g_rsmFrameUs) / 1000.0f;
            if (till < budget) budget = till, c.shorter++;
            if (*(LONG*)(room + 0x16C) > 4) *(LONG*)(room + 0x16C) = 4, c.often++;
        }
    }
    RsmRun* r = NULL;
    for (RsmRun& x : g_rsmRun)
        if (c.log && x.room == room) { r = &x; break; }
    if (c.log && !*(DWORD*)(room + 0xEC)) {  // from the start
        if (r && r->calls) c.lost++, c.lostUs += r->us;
        for (RsmRun& x : g_rsmRun)
            if (!r || (r->room && r->room != room && (!x.room || (LONG)(x.at - r->at) < 0))) r = &x;
        *r = {room, RsmInputs(room), 0, 0, 0, GetTickCount(), RsmCompare(room)};
    }
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const DWORD ret = g_rsmSolve(room, NULL, watch, budget);
    const LONG us = UsSince(t0);
    c.us += us, g_rsmFrameUs += us;
    if (us > c.stepMaxUs) c.stepMaxUs = us;
    if (first) f.steps[fm]++, f.over8[fm] += us >= 8000, f.us[fm] += us, f.maxUs[fm] = us > f.maxUs[fm] ? us : f.maxUs[fm];
    if (us >= 4000) c.longSteps++, c.longUs += us;
    if (r) {
        r->us += us, r->calls++, r->at = GetTickCount();
        if (us > r->maxUs) r->maxUs = us;
        if (*(DWORD*)(room + 0xF0) != 3) RsmEnd(*r, room);
    }
    const DWORD now = GetTickCount();
    if (now - g_rsmLogAt >= 30000) {
        g_rsmLogAt = now;
        Log("room solve: mode %ld, cap %ld us; frames with room lighting %ld, 4 ms and more %ld, 8 ms and more %ld (max %ld.%ld ms); %ld ms; budgets shortened %ld, rooms that waited %ld, clock read more often %ld, edited lots %ld", c.mode, c.capUs, c.frames,
            c.over4, c.over8, c.frameMaxUs / 1000, c.frameMaxUs / 100 % 10, c.us / 1000, c.shorter, c.waits, c.often, c.whole);
        Log("room first: mode %ld, first lighting of the lot in focus: with mode 0 %ld steps in %ld ms (8 ms and more %ld, max %ld us), with mode 1 %ld steps in %ld ms (8 ms and more %ld, max %ld us)", fm,
            f.steps[0], f.us[0] / 1000, f.over8[0], f.maxUs[0], f.steps[1], f.us[1] / 1000, f.over8[1], f.maxUs[1]);
        if (c.log) Log("room solve: rooms %ld in %ld ms, calls of 4 ms and more %ld in %ld ms (max %ld); first solves %ld in %ld ms, same inputs again %ld in %ld ms; changed: lamps %ld, walls %ld, class %ld; started over %ld, %ld ms lost", c.solves,
            c.us / 1000, c.longSteps, c.longUs / 1000, c.stepMaxUs / 1000, c.first, c.firstUs / 1000, c.same, c.sameUs / 1000, c.lights, c.walls, c.cls, c.lost, c.lostUs / 1000);
    }
    return ret;
}

static void InstallRoomSolve(const wchar_t* ini) {
    const CallSite s[] = {{RSM_FRAME, RSM_SERVICES, (void*)RsmFrame}, {RSM_SITE, RSM_SOLVE, (void*)RsmSolve}};
    const int on = GetPrivateProfileIntW(L"RoomSolve", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !s[0].site || !s[1].site) return;
    RoomSolveCounters& c = ts3native_roomsolve;
    g_rsmSolve = (RsmSolveFn)(uintptr_t)RSM_SOLVE, g_rsmElapsed = (RsmElapsedFn)(uintptr_t)RSM_ELAPSED;
    c.capUs = Clamp(GetPrivateProfileIntW(L"RoomSolve", L"CapUs", 3000, ini), 500, 30000), c.log = GetPrivateProfileIntW(L"RoomSolve", L"Log", 0, ini);
    if (c.log) g_rsmLists = (RsmList*)VirtualAlloc(NULL, 1024 * sizeof(RsmList), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    RoomFirstCounters& f = ts3native_roomfirst;
    f.capUs = Clamp(GetPrivateProfileIntW(L"RoomSolve", L"FirstUs", 5000, ini), 500, 30000);
    if (!PatchCalls("room solve", s, 2)) return;
    f.mode = GetPrivateProfileIntW(L"RoomSolve", L"First", 1, ini) == 1;
    c.mode = on == 1 ? 1 : 0;
    Log("room solve: room lighting takes at most %ld us a frame (switch %ld), first lighting of the lot in focus %ld us (switch %ld)", c.capUs, c.mode, f.capUs, f.mode);
}
