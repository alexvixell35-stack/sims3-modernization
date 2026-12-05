// docs/971 §5: [SacsReentry] per-thread record of the SACS drivers whose update loop (0x804580) is on the stack (sacsre.cpp),
// free of Windows so sacsre-test.h runs it on fakes. Log only: nothing here changes what the game does.
// A thread's record is a stack of driver addresses, pushed at the update's entry and popped at its return. The driver reset
// (0x8047E0) asks how often its own driver is on that stack (0 = the normal case) and how deep the thread is in total.
// Deeper than SRE_DEPTH: the extra levels are counted (n keeps growing, over counts them) but their drivers are not kept,
// so SreDepthOf sees only the first SRE_DEPTH levels.
#pragma once

enum { SRE_DEPTH = 8 };
struct SreThread {
    unsigned long drv[SRE_DEPTH];  // drivers in update, outermost first
    long n;                        // update levels now on the stack (may exceed SRE_DEPTH)
    long over;                     // pushes that did not fit
    long maxN;                     // deepest n seen
};

static inline void SreEnter(SreThread* t, unsigned long drv) {
    if (t->n < SRE_DEPTH) t->drv[t->n] = drv;
    else t->over++;
    t->n++;
    if (t->n > t->maxN) t->maxN = t->n;
}
static inline void SreLeave(SreThread* t) {
    if (t->n > 0) t->n--;
}
// times `drv` is on the thread's update stack (kept levels only)
static inline int SreDepthOf(const SreThread* t, unsigned long drv) {
    int d = 0;
    const long k = t->n < SRE_DEPTH ? t->n : SRE_DEPTH;
    for (long i = 0; i < k; i++)
        if (t->drv[i] == drv) d++;
    return d;
}
// what a reset of `drv` on this thread is: 0 = no update on the stack, 1 = inside another driver's update only,
// 2 = inside its own driver's update (the B5 shape of docs/971 §3)
enum { SRE_RESET_PLAIN = 0, SRE_RESET_OTHER = 1, SRE_RESET_OWN = 2, SRE_KINDS = 3 };
static inline int SreResetKind(const SreThread* t, unsigned long drv) {
    if (SreDepthOf(t, drv)) return SRE_RESET_OWN;
    return t->n > 0 ? SRE_RESET_OTHER : SRE_RESET_PLAIN;
}
// a nested update of the same driver (the update re-entered for its own driver): 1 when `drv` is already on the stack
static inline bool SreNested(const SreThread* t, unsigned long drv) { return SreDepthOf(t, drv) > 0; }

// up to `cap` return-address candidates in [lo, hi) from the dwords sp[0..words), in stack order; returns the count
static inline int SreRefs(const unsigned long* sp, int words, unsigned long lo, unsigned long hi, unsigned long* out, int cap) {
    int n = 0;
    for (int i = 0; i < words && n < cap; i++)
        if (sp[i] >= lo && sp[i] < hi) out[n++] = sp[i];
    return n;
}
