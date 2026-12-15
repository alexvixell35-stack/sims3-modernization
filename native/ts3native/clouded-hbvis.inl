// docs/394 §14 [Clouded] HouseboatVisual (default 0; needs Born live and ts3fixes kCloudedHouseboats, which marks the units):
// a clouded docked NPC houseboat unit (dock + hull + houseboat lot all paged out) shows the boat: EA's houseboat-lot imposter
// linked to the docked pose, plus the hull's own EA model as one plain scene model object. Render-only: no game object, nothing
// reaches a save (the pose and model key ride in our own skip list, lw/clouded/skip, as 'h' lines).
//
// Mark (sim thread, the hull live and docked): Mark op 10 (lot = houseboat lot, count/census = hull id) reads the hull's scene
// object (SceneObjMgr 0x6FDE10 / find 0x6FE3B0; class check vtable 0xFF97F8 = the 0x2D0 model class [inferred]) for its model
// key (+0x238..+0x247, {instLo, instHi, type, group}, written by 0x6DB7E0) and its transform (+0x80, 4x4), and the lot
// renderer's link object (renderer lot+0x364, +0x2A4, EA's 0x220 object) transform (+0x80) the deck follows [T0 RE, docs/394 §14].
// Show (main thread): the call of LotRenderer_HouseboatAttachment 0xAE3CD0 at 0xAEA20F (the renderer update; EA only calls it
// while renderer +0x3D5 is set and boat id +0x2A8/+0x2AC is non-zero) is ours: EA's attach first, then, for a listed lot that
// is still clouded and whose hull EA cannot find, EA's own link (+0x2A0, 0x50, 0xA44320) and 0x220 object (+0x2A4, 0xA44230)
// are made as 0xAE3CD0 makes them, groups +0x264 / +0x268 / +0x26C linked (0x6FAA90), the 0x220 object set to the captured deck
// pose (vtable +0x20 = 0xA44260), and one 0x2D0 model object (ctor 0x6F5B40, key 0x6F4860, scene add 0x6E84B0) placed at the
// captured hull pose. Page-in (hull found again, or the lot left the clouded set): the model leaves the scene (0x6E4920) and is
// released; EA's own attach re-binds +0x2A4 to the fresh hull (T0: it reuses non-null +0x2A0 / +0x2A4).
// Household: units are household-exempt at the mark (CloudedHouseboatsCore.Candidate); here the household lot (WM+0xB0) and the
// active lot (WM+0x170) never show ours, and the household-sails rule pages every unit in (EA's hull is then found).
// shortcut: our <= CL_HBV_MAX model refs are not released at a world quit (no main-thread quit point read yet), upgrade with one.
// shortcut: the renderer's +0x278 group list is not relinked (EA links later groups to +0x2A0 itself, 0xAE5F1D), upgrade if a
// run shows deck parts left behind.
static const DWORD CL_HBV_SITE = TS3A(0x00AEA20F), CL_HBV_ATTACH = TS3A(0x00AE3CD0), CL_HBV_ALLOC = TS3A(0x004E3F90);
static const DWORD CL_HBV_LINK_CTOR = TS3A(0x00A44320), CL_HBV_C_CTOR = TS3A(0x00A44230), CL_HBV_LINK_SET = TS3A(0x00A443D0);
static const DWORD CL_HBV_RAWPTR = TS3A(0x00CF3C70), CL_HBV_COMPTR = TS3A(0x009DC510), CL_HBV_GROUP_LINK = TS3A(0x006FAA90);
static const DWORD CL_HBV_SCENE_ADD = TS3A(0x006E84B0), CL_HBV_SCENE_REM = TS3A(0x006E4920), CL_HBV_SCENE = TS3A(0x011D1860);
static const DWORD CL_HBV_MODEL_CTOR = TS3A(0x006F5B40), CL_HBV_MODEL_KEY = TS3A(0x006F4860), CL_HBV_MODEL_FLAG = TS3A(0x006F4840);
static const DWORD CL_HBV_RESMGR = TS3A(0x004AFD20), CL_HBV_SOM = TS3A(0x006FDE10), CL_HBV_SOM_FIND = TS3A(0x006FE3B0);
static const DWORD CL_HBV_NAME_LINK = TS3A(0x01068D7C), CL_HBV_NAME_OBJ = TS3A(0x01068D58), CL_HBV_MODEL_VT = TS3A(0x00FF97F8);
// an exe build whose table leaves any row 0 (unresolved) never installs the visual (docs/370 §172)
static bool ClHbvRowsMapped() {
    const DWORD r[] = { CL_HBV_SITE, CL_HBV_ATTACH, CL_HBV_ALLOC, CL_HBV_LINK_CTOR, CL_HBV_C_CTOR, CL_HBV_LINK_SET, CL_HBV_RAWPTR,
        CL_HBV_COMPTR, CL_HBV_GROUP_LINK, CL_HBV_SCENE_ADD, CL_HBV_SCENE_REM, CL_HBV_SCENE, CL_HBV_MODEL_CTOR, CL_HBV_MODEL_KEY,
        CL_HBV_MODEL_FLAG, CL_HBV_RESMGR, CL_HBV_SOM, CL_HBV_SOM_FIND, CL_HBV_NAME_LINK, CL_HBV_NAME_OBJ, CL_HBV_MODEL_VT };
    for (DWORD a : r) if (!a) return false;
    return true;
}
enum { CL_HBV_MAX = 16 };
struct ClHbv { ClU64 lot, hull; DWORD key[4]; DWORD hm[16], cm[16]; DWORD obj; u8 state; };  // state 0 none, 1 shown, 2 refused (logged)
static ClHbv g_clMarkHbv[CL_HBV_MAX];
static int g_clMarkHbvN;
static ClHbv g_clHbv[CL_HBV_MAX];  // from the list (sim thread at the load); state / obj are the main thread's
static volatile LONG g_clHbvN;
static bool g_clHbvOn;
static volatile LONG g_clHbvShown, g_clHbvHidden, g_clHbvFaults, g_clHbvLogged;

// "h <lot> <hull> <key x4> <hull 4x4 x16> <deck 4x4 x16>" (hex words; old readers skip 'h' lines: not a hex digit)
static int ClHbvFormat(char* out, size_t cap, const ClHbv& h) {
    int k = _snprintf_s(out, cap, _TRUNCATE, "h %016I64x %016I64x %lx %lx %lx %lx", h.lot, h.hull, h.key[0], h.key[1], h.key[2], h.key[3]);
    for (int i = 0; i < 32 && k > 0; i++) {
        const int m = _snprintf_s(out + k, cap - k, _TRUNCATE, " %lx", i < 16 ? h.hm[i] : h.cm[i - 16]);
        k = m < 0 ? -1 : k + m;
    }
    const int m = k > 0 ? _snprintf_s(out + k, cap - k, _TRUNCATE, "\n") : -1;
    return m < 0 ? -1 : k + m;
}
static int ClParseHbv(const char* p, size_t n, ClHbv* out, int cap) {
    int k = 0;
    char line[512];
    for (size_t i = 0; i < n && k < cap;) {
        size_t j = 0;
        while (i < n && p[i] != '\n') {
            if (j + 1 < sizeof line) line[j++] = p[i];
            i++;
        }
        i++;
        line[j] = 0;
        if (line[0] != 'h' || line[1] != ' ') continue;
        ClHbv h = {};
        const char* s = line + 2;
        char* e = NULL;
        h.lot = _strtoui64(s, &e, 16), s = e;
        h.hull = _strtoui64(s, &e, 16), s = e;
        int got = 0;
        for (int w = 0; w < 36 && s && *s; w++, got++) {
            const DWORD v = strtoul(s, &e, 16);
            if (e == s) break;
            (w < 4 ? h.key[w] : w < 20 ? h.hm[w - 4] : h.cm[w - 20]) = v, s = e;
        }
        if (got != 36 || !h.lot || !h.hull) continue;  // a short or damaged line: that boat shows nothing (vanilla clouded look)
        out[k++] = h;
    }
    return k;
}

// capture the live hull's key and pose for houseboat lot `lot` into h. <0 = not captured.
static int ClHbvCapture(ClHbv& h, ClU64 lot, ClU64 hull, const char* when) {
    const DWORD som = ((DWORD(__cdecl*)())(uintptr_t)CL_HBV_SOM)();
    const DWORD o = som ? CL_T2(CL_HBV_SOM_FIND, som, (DWORD)hull, (DWORD)(hull >> 32)) : 0;
    if (!o || !Readable((const void*)(uintptr_t)o, 0x248) || CL_RD(o) != CL_HBV_MODEL_VT) return -3;
    h = ClHbv{}, h.lot = lot, h.hull = hull;
    memcpy(h.key, (const void*)(uintptr_t)(o + 0x238), sizeof h.key);
    memcpy(h.hm, (const void*)(uintptr_t)(o + 0x80), sizeof h.hm);
    memcpy(h.cm, h.hm, sizeof h.cm);  // no EA link object yet: the deck takes the hull pose
    const DWORD l = ClFindLot(lot), r = l ? CL_RD(l + 0x364) : 0;
    const DWORD c = r && Readable((const void*)(uintptr_t)r, 0x3D8) ? CL_RD(r + 0x2A4) : 0;
    if (c && Readable((const void*)(uintptr_t)c, 0xC0)) memcpy(h.cm, (const void*)(uintptr_t)(c + 0x80), sizeof h.cm);
    if (!h.key[0] && !h.key[1]) return -4;
    Log("clouded: hbvis %s lot=0x%016I64X hull=0x%016I64X key %08lX:%08lX:%08lX%08lX deck %s", when, lot, hull, h.key[2], h.key[3], h.key[1], h.key[0], c ? "link" : "hull");
    return 0;
}
// Mark op 10 (sim thread, inside a mark): the born list's record (written to the skip list).
static int ClHbvMark(ClU64 lot, ClU64 hull) {
    if (!g_clHbvOn) return -1;
    if (g_clMarkHbvN >= CL_HBV_MAX) return -2;
    const int rc = ClHbvCapture(g_clMarkHbv[g_clMarkHbvN], lot, hull, "mark");
    return rc < 0 ? rc : ++g_clMarkHbvN;
}
// Mark op 14 (sim thread, read-only, docs/394 §15 H0): what the engine holds for a born deck lot while its hull stays live.
// Bits: 1 lot renderer (+0x364), 2 renderer byte +0x3D5 set, 4 renderer +0x2A8/+0x2AC == hull, 8 link object (+0x2A4),
// 16 link translation (+0x80 floats 12-14) within 0.05 of the hull scene object's [layout inferred], 32 hull scene object found.
// A fault reading any of it = -9.
static int ClHbH0(ClU64 lot, ClU64 hull) {
    __try {
        int b = 0;
        float hx = 0, hz = 0, ix = 0, iz = 0;
        const DWORD l = ClFindLot(lot), r = l ? CL_RD(l + 0x364) : 0;
        if (r && Readable((const void*)(uintptr_t)r, 0x3D8)) {
            b |= 1;
            if (*(const BYTE*)(uintptr_t)(r + 0x3D5)) b |= 2;
            if (CL_RD(r + 0x2A8) == (DWORD)hull && CL_RD(r + 0x2AC) == (DWORD)(hull >> 32)) b |= 4;
        }
        const DWORD c = (b & 1) ? CL_RD(r + 0x2A4) : 0;
        if (c && Readable((const void*)(uintptr_t)c, 0xC0)) {
            b |= 8;
            const float* p = (const float*)(uintptr_t)(c + 0x80);
            ix = p[12], iz = p[14];
        }
        const DWORD som = ClHbvRowsMapped() ? ((DWORD(__cdecl*)())(uintptr_t)CL_HBV_SOM)() : 0;
        const DWORD o = som ? CL_T2(CL_HBV_SOM_FIND, som, (DWORD)hull, (DWORD)(hull >> 32)) : 0;
        if (o && Readable((const void*)(uintptr_t)o, 0xC0)) {
            b |= 32;
            const float* m = (const float*)(uintptr_t)(o + 0x80);
            hx = m[12], hz = m[14];
            if (b & 8) {
                const float* p = (const float*)(uintptr_t)(c + 0x80), *q = (const float*)(uintptr_t)(o + 0x80);
                bool same = true;
                for (int i = 12; i < 15; i++) { const float d = p[i] - q[i]; if (d > 0.05f || d < -0.05f) same = false; }
                if (same) b |= 16;
            }
        }
        Log("clouded: hbsail H0 lot=0x%016I64X hull=0x%016I64X bits=%d hull-x=%.1f hull-z=%.1f imposter-x=%.1f imposter-z=%.1f dist=%.1f", lot, hull, b, hx, hz, ix, iz,
            (b & 40) == 40 ? sqrtf((hx - ix) * (hx - ix) + (hz - iz) * (hz - iz)) : -1.0f);
        return b;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return -9; }
}
// Op 11 (writer: sim thread via CloudedIc.Mark; reader: ClHbvStep on the render update thread; docs/370 §172): a unit re-cloud captures its docked hull before the page-out, straight into the live list
// (never the skip list or a save). The entry is written before the count grows, so the main thread never reads a half record;
// a lot already listed keeps its entry (the main thread owns its state). <0 = not captured.
static int ClHbvLive(ClU64 lot, ClU64 hull) {
    if (!g_clHbvOn) return -1;
    const LONG n = g_clHbvN;
    for (LONG i = 0; i < n; i++) if (g_clHbv[i].lot == lot) return g_clHbv[i].hull == hull ? (int)i + 1 : -5;
    if (n >= CL_HBV_MAX) return -2;
    const int rc = ClHbvCapture(g_clHbv[n], lot, hull, "live");
    if (rc < 0) return rc;
    InterlockedExchange(&g_clHbvN, n + 1);
    return (int)n + 1;
}
static void ClHbvRead(const char* p, size_t n) {  // sim thread, ClReadList (the world load)
    InterlockedExchange(&g_clHbvN, 0);
    if (!g_clHbvOn || !p) return;
    static ClHbv tmp[CL_HBV_MAX];
    const int k = ClParseHbv(p, n, tmp, CL_HBV_MAX);
    for (int i = 0; i < k; i++) g_clHbv[i] = tmp[i];
    InterlockedExchange(&g_clHbvN, k);
    if (k) Log("clouded: hbvis list boats=%d", k);
}

// main thread: show / hide one listed boat
static void ClHbvShow(DWORD r, ClHbv& h) {
    typedef DWORD(__cdecl * AllocFn)(DWORD, DWORD, DWORD, DWORD, DWORD, DWORD);
    const AllocFn alloc = (AllocFn)(uintptr_t)CL_HBV_ALLOC;
    if (!CL_RD(r + 0x2A0)) {
        const DWORD p = alloc(0x50, CL_HBV_NAME_LINK, 0, 0, 0, 0);
        if (!p) return;
        CL_T0(CL_HBV_LINK_CTOR, p), CL_T1(CL_HBV_RAWPTR, r + 0x2A0, p);
    }
    if (!CL_RD(r + 0x2A4)) {
        const DWORD p = alloc(0x220, CL_HBV_NAME_OBJ, 0, 0, 0, 0);
        if (!p) return;
        CL_T2(CL_HBV_C_CTOR, p, 0, 0), CL_T1(CL_HBV_COMPTR, r + 0x2A4, p);
        CL_RD(p + 0x210) = CL_RD(r + 0x264);
    }
    const DWORD link = CL_RD(r + 0x2A0), c = CL_RD(r + 0x2A4);
    if (!link || !c) return;
    CL_T2(CL_HBV_LINK_SET, link, c, r + 0x2B0);
    for (DWORD g = 0x264; g <= 0x26C; g += 4)
        if (CL_RD(r + g)) CL_T1(CL_HBV_GROUP_LINK, CL_RD(r + g), link);
    // 0x6FCF50 copies the pose with movaps: pass a 16-byte aligned copy (ClHbv rows are 168 bytes, odd rows sit 8 off; T0 12-11)
    alignas(16) DWORD mx[16];
    memcpy(mx, h.cm, sizeof mx);
    CL_T1(CL_VT(c, 0x20), c, mx);  // the deck: EA's link pose captured at the mark
    // the hull: one EA scene model object, as 0xAD9F80 makes the imposter models
    const DWORD res = ((DWORD(__cdecl*)())(uintptr_t)CL_HBV_RESMGR)();
    if (!res || !CL_T1(CL_VT(res, 0x44), res, h.key)) {
        h.state = 2;
        Log("clouded: hbvis lot=0x%016I64X hull model key not found (deck only)", h.lot);
        return;
    }
    const DWORD m = alloc(0x2D0, CL_HBV_NAME_OBJ, 0, 0, 0, 0);
    if (!m) return;
    CL_T2(CL_HBV_MODEL_CTOR, m, 0, 0), CL_T0(CL_VT(m, 0), m);  // our one ref
    CL_T4(CL_HBV_MODEL_KEY, m, h.key, 1, 0, 0), CL_T1(CL_HBV_MODEL_FLAG, m, 0);
    CL_T2(CL_VT(m, 0x34), m, 0x7FFFF000, 0x2000), CL_T2(CL_VT(m, 0x34), m, 2, 0xFFFFFFFF);
    memcpy(mx, h.hm, sizeof mx);
    CL_T1(CL_VT(m, 0x20), m, mx);
    CL_T2(CL_HBV_SCENE_ADD, CL_RD(CL_HBV_SCENE), m, 0);
    CL_T2(CL_VT(m, 0x34), m, 1, 0xFFFFFFFF);
    h.obj = m, h.state = 1;
    InterlockedIncrement(&g_clHbvShown);
    if (InterlockedIncrement(&g_clHbvLogged) <= 40) Log("clouded: hbvis shown lot=0x%016I64X hull=0x%016I64X", h.lot, h.hull);
}
static void ClHbvHide(ClHbv& h, const char* why) {
    const DWORD m = h.obj;
    h.obj = 0, h.state = 0;
    if (!m) return;
    if (CL_RD(m + 0x30)) CL_T1(CL_HBV_SCENE_REM, CL_RD(m + 0x30), m);
    CL_T0(CL_VT(m, 4), m);
    InterlockedIncrement(&g_clHbvHidden);
    if (InterlockedIncrement(&g_clHbvLogged) <= 40) Log("clouded: hbvis hidden lot=0x%016I64X (%s)", h.lot, why);
}
// 0 = show; else why not: 1 not listed, 2 not clouded, 3 EA finds the hull, 4 the lot names another hull, 5 household / active lot
static int ClHbvWhy(bool listed, bool clouded, bool hullFound, bool sameHull, bool household) {
    if (!listed) return 1;
    if (household) return 5;
    if (!clouded) return 2;
    if (hullFound) return 3;
    return sameHull ? 0 : 4;
}
static void ClHbvStep(DWORD r) {
    const DWORD lot = CL_RD(r + 0x18);
    if (!lot || CL_RD(lot) != CL_LOT_VT || CL_RD(lot + 0x364) != r) return;
    const ClU64 id = CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32;
    const LONG n = g_clHbvN;
    ClHbv* h = NULL;
    for (LONG i = 0; i < n && i < CL_HBV_MAX; i++)
        if (g_clHbv[i].lot == id) h = &g_clHbv[i];
    if (!h) return;
    const ClU64 hull = CL_RD(r + 0x2A8) | (ClU64)CL_RD(r + 0x2AC) << 32;
    const DWORD som = ((DWORD(__cdecl*)())(uintptr_t)CL_HBV_SOM)();
    const bool found = som && CL_T2(CL_HBV_SOM_FIND, som, (DWORD)hull, (DWORD)(hull >> 32)) != 0;
    const DWORD wm = ClWorld();
    const bool hh = !wm || CL_RD(wm + 0xB0) == lot || CL_RD(wm + 0x170) == lot;  // unknown world = household scope
    const int why = ClHbvWhy(true, ClFind(g_clSet, g_clSetN, id) >= 0, found, hull == h->hull, hh);
    if (why) {
        if (h->state == 1) ClHbvHide(*h, why == 3 ? "hull back" : why == 2 ? "paged in" : why == 5 ? "household" : "other hull");
        else if (why == 4 && h->state == 0) h->state = 2, Log("clouded: hbvis lot=0x%016I64X names hull 0x%016I64X, list 0x%016I64X: not shown", id, hull, h->hull);
        return;
    }
    if (h->state == 0) ClHbvShow(r, *h);
}
static void __fastcall ClHbvAttach(DWORD r, DWORD) {
    CL_T0(CL_HBV_ATTACH, r);
    if (!g_clHbvOn) return;
    __try {
        ClHbvStep(r);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        if (InterlockedIncrement(&g_clHbvFaults) == 1) Log("clouded: hbvis fault in the attach step: HouseboatVisual stands down");
        g_clHbvOn = false;
    }
}
static const CallSite kClHbvSite[] = {{CL_HBV_SITE, CL_HBV_ATTACH, (void*)ClHbvAttach}};
static void ClHbvLog(const char* when) {
    if (g_clHbvOn || g_clHbvFaults) Log("clouded: hbvis %s shown=%ld hidden=%ld faults=%ld", when, (long)g_clHbvShown, (long)g_clHbvHidden, (long)g_clHbvFaults);
}
