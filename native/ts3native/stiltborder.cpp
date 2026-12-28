// [StiltBorder] Enabled (default 1), docs/2104, EA-156. A part of a deck on posts is taken away: EA collects the posts in that rectangle
// (0xC1F810) and keeps a post on its border when the deck beside it still needs it. For a rectangle turned by 45 degrees the border test
// 0xAFEAB0 never reads the second coordinate of the point: it compares the sides with 2x and -0.0 instead of x + y and y - x (its sister
// 0xAFE990, "is the point inside", has them right). So all posts count as on the border, or none, and with none the neighbour loses its
// posts. [verified, capstone; run in an emulator] Fix: the function is replaced by the same test with the right two numbers.
static const DWORD SBO_TEST = TS3A(0x00AFEAB0);
static const u8 kSboPro[] = {0x51, 0x8B, 0x44, 0x24, 0x08};
// corner and opposite corner: signed bytes x, y; point: floats x, y. Like the test for a straight rectangle: the four endless lines.
static int __cdecl SboOnBorder(const signed char* c, const signed char* d, const float* p, float tolerance) {
    const float sum = p[0] + p[1], dif = p[1] - p[0];
    return fabsf(sum - (c[0] + c[1])) < tolerance || fabsf(sum - (d[0] + d[1])) < tolerance ||
           fabsf(dif - (c[1] - c[0])) < tolerance || fabsf(dif - (d[1] - d[0])) < tolerance;
}
static void InstallStiltBorder(const wchar_t* ini) {
    if (SBO_TEST && GetPrivateProfileIntW(L"StiltBorder", L"Enabled", 1, ini))
        InstallDetour("LotCornerDiagonalRect_IsPointOnBorder (stilt border)", SBO_TEST, kSboPro, sizeof(kSboPro), (void*)SboOnBorder);
}
