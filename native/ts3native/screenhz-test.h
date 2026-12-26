// Selftest of [ScreenHz] (screenhz.cpp): only a faster screen is changed, never the driver's default rate.
static void TestScreenHz() {
    assert(ShzWanted(240, 60) && ShzWanted(61, 60) && !ShzWanted(60, 60) && !ShzWanted(59, 60) && !ShzWanted(1, 60) && !ShzWanted(0, 60) && !ShzWanted(240, 0));
    printf("screen rate: only a faster screen is changed\n");
}
