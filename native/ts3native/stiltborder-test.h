// Selftest of [StiltBorder] (stiltborder.cpp, docs/2104): every point in a turned rectangle, against the count of an emulator run of EA's code.
static int SbxEa(const signed char* c, const signed char* d, const float* p, float tolerance) {  // what 0xAFEAB0 does
    const bool steep = abs(d[0] - c[0]) < abs(d[1] - c[1]);
    const float two = 2 * p[0], none = -0.0f;
    const float s1 = (float)(steep ? d[1] - d[0] : c[1] - c[0]), s2 = (float)(d[1] + d[0]), s3 = (float)(c[1] + c[0]), s4 = (float)(steep ? c[1] - c[0] : d[1] - d[0]);
    return fabsf(none - s1) < tolerance || fabsf(two - s2) < tolerance || fabsf(none - s3) < tolerance || fabsf(two - s4) < tolerance;
}
static int SbxCount(int(__cdecl* f)(const signed char*, const signed char*, const float*, float), signed char x0, signed char y0, signed char x1, signed char y1) {
    const signed char c[4] = {x0, y0}, d[4] = {x1, y1};
    int n = 0;
    for (int x = 0; x < 30; x++)
        for (int y = 0; y < 30; y++) {
            const int s = x + y, t = y - x, t0 = min(y0 - x0, y1 - x1), t1 = max(y0 - x0, y1 - x1);
            const float p[2] = {(float)x, (float)y};
            if (s >= x0 + y0 && s <= x1 + y1 && t >= t0 && t <= t1) n += f(c, d, p, 0.001f);
        }
    return n;
}
static void TestStiltBorder() {
    assert(SbxCount(SbxEa, 10, 10, 16, 12) == 23 && SbxCount(SboOnBorder, 10, 10, 16, 12) == 12);  // EA: every post is on the border
    assert(SbxCount(SbxEa, 10, 10, 12, 18) == 1 && SbxCount(SboOnBorder, 10, 10, 12, 18) == 16);   // EA: nearly none
    assert(SbxCount(SbxEa, 3, 20, 9, 22) == 0 && SbxCount(SboOnBorder, 3, 20, 9, 22) == 12);       // EA: none
}
