// docs/971 §5: [SacsReentry] counting logic (sacsre-core.h) on fakes. No Windows calls.
#pragma once

static void TestSacsReentry() {
    SreThread t = {};
    const unsigned long A = 0x30000000, B = 0x31000000;
    // no update on the stack: a reset is plain
    assert(SreResetKind(&t, A) == SRE_RESET_PLAIN && SreDepthOf(&t, A) == 0 && !SreNested(&t, A));
    // inside A's update: a reset of A is the B5 shape, a reset of B is inside another driver's update
    SreEnter(&t, A);
    assert(t.n == 1 && SreDepthOf(&t, A) == 1 && SreResetKind(&t, A) == SRE_RESET_OWN && SreResetKind(&t, B) == SRE_RESET_OTHER);
    // B's update nested in A's, then A re-entered: depth per driver and per thread
    SreEnter(&t, B);
    assert(SreNested(&t, A) && !SreNested(&t, 0x32000000));
    SreEnter(&t, A);
    assert(t.n == 3 && t.maxN == 3 && SreDepthOf(&t, A) == 2 && SreDepthOf(&t, B) == 1);
    SreLeave(&t);
    SreLeave(&t);
    assert(t.n == 1 && SreDepthOf(&t, B) == 0 && SreResetKind(&t, B) == SRE_RESET_OTHER);
    SreLeave(&t);
    assert(t.n == 0 && SreResetKind(&t, A) == SRE_RESET_PLAIN);
    // an unmatched leave never goes negative
    SreLeave(&t);
    assert(t.n == 0);
    // past SRE_DEPTH: levels are counted, drivers beyond the cap are not kept, the stack unwinds back to 0
    for (int i = 0; i < SRE_DEPTH + 3; i++) SreEnter(&t, 0x40000000 + (unsigned long)i);
    assert(t.n == SRE_DEPTH + 3 && t.over == 3 && t.maxN == SRE_DEPTH + 3);
    assert(SreDepthOf(&t, 0x40000000) == 1 && SreDepthOf(&t, 0x40000000 + SRE_DEPTH) == 0);
    for (int i = 0; i < SRE_DEPTH + 3; i++) SreLeave(&t);
    assert(t.n == 0 && SreResetKind(&t, 0x40000000) == SRE_RESET_PLAIN);
    // stack refs: only values in the code range, in order, capped
    const unsigned long sp[8] = {0x12345678, 0x00804A75, 0x00000000, 0x00805098, 0x00F95000, 0x00401000, 0x0080510F, 0x0094EA02};
    unsigned long out[4];
    assert(SreRefs(sp, 8, 0x00401000, 0x00F95000, out, 4) == 4 && out[0] == 0x00804A75 && out[1] == 0x00805098 && out[2] == 0x00401000 &&
           out[3] == 0x0080510F);
    assert(SreRefs(sp, 8, 0x00401000, 0x00F95000, out, 0) == 0 && SreRefs(sp, 1, 0x00401000, 0x00F95000, out, 4) == 0);
}
