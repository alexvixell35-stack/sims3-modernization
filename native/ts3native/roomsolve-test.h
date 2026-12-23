// Selftest of [RoomSolve] (roomsolve.cpp): a solve over several calls counts once; the same inputs, a changed lamp and a restart are told apart;
// the frame's limit shortens a budget, makes a room wait, and leaves a load alone; the first lighting of the lot in focus has its own limit.
static DWORD g_rsmtLeft;
static float g_rsmtBudget;
static float __fastcall RsmtElapsed(void*) { return 2.0f; }
static DWORD __fastcall RsmtSolve(u8* room, void*, void*, float budget) { g_rsmtBudget = budget, *(DWORD*)(room + 0xEC) = --g_rsmtLeft ? 5 : 9, *(DWORD*)(room + 0xF0) = g_rsmtLeft ? 3 : 4; return 1; }
static void TestRoomSolve() {
    static u8 room[0x200], manager[0x100], lamp[0x140];
    static u8* list[1] = {lamp};
    RoomSolveCounters& c = ts3native_roomsolve;
    g_rsmSolve = RsmtSolve, g_rsmElapsed = RsmtElapsed, g_rsmLogAt = GetTickCount(), c.log = 1;
    *(u8**)room = manager, *(u8***)(room + 0xC8) = list, *(u8***)(room + 0xCC) = list + 1, *(DWORD*)(room + 0xC) = 7;
    const auto run = [&](DWORD calls, DWORD of) {
        *(DWORD*)(room + 0xEC) = 0, *(DWORD*)(room + 0xF0) = 3, g_rsmtLeft = of;
        while (calls--) RsmSolve(room, NULL, NULL, 15.0f);
    };
    run(3, 3), assert(c.solves == 1 && c.first == 1);
    run(2, 2), assert(c.solves == 2 && c.same == 1);
    static RsmList lists[1024];
    g_rsmLists = lists, RsmCompare(room), *(float*)(lamp + 0xF4) = 0.5f, lamp[0x100] = 0x20;
    const RsmDiff d = RsmCompare(room);
    assert(d.colour == 1 && d.lit == 1 && d.most == 1.0f && !d.added && !d.gone && !d.moved);
    g_rsmLists = NULL, *(float*)(lamp + 0xF4) = 0, lamp[0x100] = 0;
    lamp[0xF1] = 1, run(1, 1), assert(c.solves == 3 && c.same == 1 && c.lights == 1);
    *(DWORD*)(room + 0xF4) = 2, run(1, 1), assert(c.solves == 4 && c.cls == 1);
    run(1, 3), run(1, 1), assert(c.solves == 5 && c.same == 2 && c.lost == 1);
    c.mode = 1, c.capUs = 3000, room[0x164] = 1, *(LONG*)(room + 0x16C) = 90, g_rsmFrameUs = 1000;
    run(1, 1), assert(g_rsmtBudget > 3.9f && g_rsmtBudget < 4.1f && c.shorter == 1 && *(LONG*)(room + 0x16C) == 4);
    g_rsmFrameUs = 3000, g_rsmtBudget = 0, run(1, 1), assert(g_rsmtBudget == 0 && c.waits == 1);
    room[0x164] = 0, run(1, 1), assert(g_rsmtBudget == 15.0f);  // a load
    room[0x164] = 1, RsmSolve(room, NULL, NULL, 30.0f), assert(g_rsmtBudget == 30.0f && c.whole == 1);
    RoomFirstCounters& f = ts3native_roomfirst;
    const LONG firstUs = f.capUs;
    assert(f.steps[0] == 1);
    f.mode = 1, f.capUs = 5000, g_rsmFrameUs = 3000, *(LONG*)(room + 0x16C) = 90, *(DWORD*)(room + 0xEC) = 0;
    RsmSolve(room, NULL, NULL, 30.0f), assert(g_rsmtBudget > 3.9f && g_rsmtBudget < 4.1f && c.whole == 1 && f.steps[1] == 1 && *(LONG*)(room + 0x16C) == 4);
    g_rsmFrameUs = 5000, g_rsmtBudget = 0, RsmSolve(room, NULL, NULL, 30.0f), assert(g_rsmtBudget == 0 && f.steps[1] == 1);
    RsmSolve(room, NULL, NULL, 1000.0f), assert(g_rsmtBudget == 1000.0f && c.whole == 2 && f.steps[1] == 1);  // no world manager: a load
    memset(&f, 0, sizeof(f)), f.capUs = firstUs;
    g_rsmFrameUs = 0, g_rsmElapsed = NULL;
    memset(&c, 0, sizeof(c)), memset(g_rsmDone, 0, sizeof(g_rsmDone)), memset(g_rsmRun, 0, sizeof(g_rsmRun)), g_rsmLines = 0, g_rsmSolve = NULL;
    printf("room solve: same inputs, a changed lamp or class and a restart are told apart; one limit a frame, not for a load; first lighting has its own\n");
}
