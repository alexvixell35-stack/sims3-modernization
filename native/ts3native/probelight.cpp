// [ProbeLight] (2026-12-23): capturing a light probe no longer switches every lot lamp in town. Included by ts3native.cpp after
// terrainkeep.cpp.
//
// The light manager takes one probe a frame from its queue (0x6AE580). It sets the sky to the probe's hour (override sky+0x884),
// captures, and sets the sky back (-1). Both steps run the sky update 0xC130B0. The lot lamps' level it hands over (0x6ADE40, light
// manager +0xF4) comes from the height of the sun, so near dusk and dawn the probe's hour crosses the 0.2 step: every light in town is
// faded again and every light rig marked as changed, and the way back does all of it a second time. The street lamps' level (+0xF0)
// keeps its live value in the same capture. [measured, Icopolis 1222y: 22 frames a minute with 12 ms and more in the light update,
// mean 18; half of the probe's time is these two passes, and the marked rigs cost 5 ms more]
// Fix: while the override is set, the lot lamps' level keeps its live value too.
// Log "probe light:". Runtime switch: export ts3native_probelight (--ab probelight).
static const DWORD PRL_SITE = TS3A(0x00C11B4E), PRL_SET = TS3A(0x006ADE40);
struct ProbeLightCounters { volatile LONG mode; LONG probes, held, switched, switchUs, switchMaxUs; };
extern "C" __declspec(dllexport) ProbeLightCounters ts3native_probelight = {};
typedef void(__fastcall* PrlSetFn)(u8* mgr, void*, float level);
static PrlSetFn g_prlSet;
static DWORD g_prlLogAt;

static bool PrlSwitches(float now, float next) {  // 0x6ADE40 fades every light for this step
    const float d = next - now;
    return (next > 0.8f && 0.8f > now) || (0.2f > next && now > 0.2f) || d > 0.2f || d < -0.2f;
}
static void __fastcall PrlSet(u8* mgr, void*, float level) {  // render thread
    ProbeLightCounters& c = ts3native_probelight;
    const u8* const sky = *(u8**)(mgr + 0xD0);  // sky + 0x210
    const bool probe = sky && *(float*)(sky + 0x674) >= 0.0f, sw = PrlSwitches(*(float*)(mgr + 0xF4), level);
    if (probe) c.probes++;
    if (probe && c.mode) {
        if (sw) c.held++;
    } else {
        LARGE_INTEGER t0;
        QueryPerformanceCounter(&t0);
        g_prlSet(mgr, NULL, level);
        if (sw) {
            const LONG us = UsSince(t0);
            c.switched++, c.switchUs += us;
            if (us > c.switchMaxUs) c.switchMaxUs = us;
        }
    }
    const DWORD now = GetTickCount();
    if (now - g_prlLogAt < 30000) return;
    g_prlLogAt = now;
    Log("probe light: mode %ld, probes at another hour %ld, lamp switches held %ld, done %ld in %ld ms (max %ld.%ld)", c.mode, c.probes, c.held, c.switched, c.switchUs / 1000, c.switchMaxUs / 1000,
        c.switchMaxUs / 100 % 10);
}

static void InstallProbeLight(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"ProbeLight", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !PRL_SITE) return;
    g_prlSet = (PrlSetFn)(uintptr_t)PRL_SET;
    const CallSite s[] = {{PRL_SITE, PRL_SET, (void*)PrlSet}};
    if (!PatchCalls("probe light", s, 1)) return;
    ts3native_probelight.mode = on == 1 ? 1 : 0;
    Log("probe light: a light probe's hour does not switch the lot lamps (switch %ld)", ts3native_probelight.mode);
}
