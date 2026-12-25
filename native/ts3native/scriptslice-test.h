// Self-test of scriptslice.cpp: EA's limit below MaxMs, MaxMs above it, EA's again with the switch off; the stub hands it over in st(0).
#pragma once
static float SlctAsk(float scale) {
    float r;
    __asm {
        push esi
        lea esi, scale
        call SlcStub
        fstp r
        pop esi
    }
    return r;
}
static void TestScriptSlice() {
    ScriptSliceCounters& c = ts3native_scriptslice;
    const ScriptSliceCounters keep = c;
    c.mode = 1, c.maxUs = 20000, c.capped[0] = c.capped[1] = 0;
    assert(SlctAsk(1.0f) == 5000.0f && SlctAsk(3.0f) == 15000.0f && SlctAsk(20.0f) == 20000.0f && c.capped[1] == 1);
    c.passUs = 30000, c.minUs = 5000;
    assert(SlctAsk(20.0f) == 20000.0f && !c.late[1]);  // step start not known: MaxMs
    LARGE_INTEGER now;
    QueryPerformanceCounter(&now);
    g_slcPass.QuadPart = now.QuadPart - g_qpf.QuadPart * 18 / 1000;  // 18 ms gone: about 12 ms left
    const float left = SlctAsk(20.0f);
    assert(left > 5000.0f && left <= 12000.0f && c.late[1] == 1 && !g_slcPass.QuadPart);
    g_slcPass.QuadPart = now.QuadPart - g_qpf.QuadPart;  // a second gone: MinMs
    assert(SlctAsk(20.0f) == 5000.0f && c.late[1] == 2);
    g_slcPass.QuadPart = now.QuadPart - g_qpf.QuadPart;
    assert(SlctAsk(1.0f) == 5000.0f);  // EA's limit at normal speed stays
    c.mode = 0;
    assert(SlctAsk(20.0f) == 100000.0f && c.capped[0] == 1);
    memcpy((void*)&c, &keep, sizeof(keep));
}
