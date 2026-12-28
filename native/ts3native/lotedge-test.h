// Selftest of [LotEdge] (lotedge.cpp, docs/2105): a lot of 3 x 2 tiles with a floor 0.75 m up that reaches the border, put back as it is and turned.
static int g_loxTurn;
static void __fastcall LoxTurn(void*, void*, int x, int z, int* tx, int* tz) {  // corners of 3 x 2 tiles, as 0xCB3210
    if (g_loxTurn == 0) { *tx = x; *tz = z; }
    else if (g_loxTurn == 1) { *tx = z; *tz = 3 - x; }
    else { *tx = 3 - x; *tz = 2 - z; }
}
static void TestLotEdge() {
    const int nx = 4, nz = 3, levels = 3;  // a basement level, the ground, one upper level
    const float raise = 2.0f;
    float saved[nx * nz * levels];
    for (int x = 0; x < nx; x++)
        for (int z = 0; z < nz; z++) {
            const float ground = 0.1f * x;
            saved[x * nz + z] = ground - 3; saved[nx * nz + x * nz + z] = ground;
            saved[2 * nx * nz + x * nz + z] = z == 2 ? 0.75f : ground + 3;  // the floor's outer side lies on the border z = 2
        }
    for (g_loxTurn = 0; g_loxTurn < 3; g_loxTurn++) {
        const int w = g_loxTurn == 1 ? nz : nx, d = g_loxTurn == 1 ? nx : nz;
        float out[nx * nz * levels];
        u8 grid[0x14] = {}, head[0x74] = {};
        *(int*)(grid + 4) = w; *(int*)(grid + 8) = d; *(int*)(grid + 0xC) = levels; *(float**)(grid + 0x10) = out;
        *(int*)(head + 0x24) = -1; *(float*)(head + 0x34) = raise;
        for (int l = 0; l < levels; l++)
            for (int i = 0; i < w * d; i++) out[l * w * d + i] = 5.0f + 3 * (l - 1);  // what 0xA99190 leaves: the ground here is 5 m high
        for (int l = 0; l < levels; l++)  // EA's loop: corners inside the lot only
            for (int x = 0; x < nx; x++)
                for (int z = 0; z < nz; z++) {
                    int tx, tz; LoxTurn(0, 0, x, z, &tx, &tz);
                    if (tx > 0 && tz > 0 && tx < w - 1 && tz < d - 1) out[(l * w + tx) * d + tz] = saved[(l * nx + x) * nz + z] + raise;
                }
        int tx, tz; LoxTurn(0, 0, 1, 2, &tx, &tz);
        assert(out[(2 * w + tx) * d + tz] == 8.0f);  // EA: the floor's side on the border is 5.25 m too high
        assert(LoeBorder(grid, saved, head, nx, nz, LoxTurn) == nx);
        for (int x = 0; x < nx; x++)
            for (int z = 0; z < nz; z++) {
                LoxTurn(0, 0, x, z, &tx, &tz);
                const bool border = !tx || !tz || tx == w - 1 || tz == d - 1;
                assert(!border || out[(1 * w + tx) * d + tz] == 5.0f);  // the ground still meets the terrain
                assert(z != 2 || out[(2 * w + tx) * d + tz] == 2.75f);  // the floor is level again
                assert(z == 2 || !border || out[(2 * w + tx) * d + tz] == 8.0f);  // nothing was built there: as EA leaves it
            }
    }
}
