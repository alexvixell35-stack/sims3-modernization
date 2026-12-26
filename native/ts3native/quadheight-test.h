// Selftest of [QuadHeight] (quadheight.cpp): the range of a cell grows to the new box, inside the bounds of the tree, and never shrinks.
static void TestQuadHeight() {
    alignas(16) u8 tree[0xA0] = {}, cell[0x30] = {};
    float *const t = (float*)tree, *const n = (float*)cell;
    t[0x54 / 4] = -10, t[0x34 / 4] = 110;  // from -10 to 100 m
    t[0x64 / 4] = 0, t[0x68 / 4] = 5, n[0x24 / 4] = 0, n[0x28 / 4] = 5;
    assert(QhGrow(tree, cell, 1, 4) == 0 && n[0x24 / 4] == 0 && n[0x28 / 4] == 5);
    assert(QhGrow(tree, cell, 6, 9) == 4 && n[0x24 / 4] == 0 && n[0x28 / 4] == 9 && t[0x68 / 4] == 9);
    assert(QhGrow(tree, cell, -2, 1) == 2 && n[0x24 / 4] == -2 && n[0x28 / 4] == 9 && t[0x64 / 4] == -2);
    assert(QhGrow(tree, cell, 200, 300) == 91 && n[0x28 / 4] == 100);   // cut at the top of the tree
    assert(QhGrow(tree, cell, 200, 300) == 0);
    printf("quad height: a cell takes in what goes up or down in it\n");
}
