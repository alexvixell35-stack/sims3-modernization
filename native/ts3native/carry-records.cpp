// Offline test of the carry-save record reader (clouded-carry.inl, pure part) on real lot records; built and run by tools/carry-records.ts.
//   carry-records.exe <package copy> <instances.txt> <patched.bin>
// One JSON line per instance; the patched record of every lot that patches is appended to patched.bin.
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef unsigned char u8;
typedef unsigned __int64 ClU64;
#include CARRY_DEPS  // ClDbpf and RefpackRef, cut out of clouded.cpp / decompress.cpp by carry-records.ts
#define CL_CARRY_PURE
#include CARRY_INL

enum { CAP = 64 << 20, STACK = 0x123457, GROUP = 0x54321, SHIFT = 1000003 };
static u8 *rec, *keep;
static ClCarryTab t;
static int oldIdx[CL_CARRY_MAXOBJ], newIdx[CL_CARRY_MAXOBJ];
// the patch must refuse with rc and change nothing
static bool refuses(DWORD n, int group, int stack, int nMap, int rc) {
    return ClCarryPatch(rec, n, &t, group, stack, oldIdx, newIdx, nMap) == rc && !memcmp(rec, keep, n);
}
int main(int argc, char** argv) {
    if (argc != 4) return 2;
    FILE *f = fopen(argv[1], "rb"), *in = fopen(argv[2], "r"), *out = fopen(argv[3], "wb");
    if (!f || !in || !out) return 2;
    fseek(f, 0, SEEK_END);
    const size_t size = (size_t)ftell(f);
    rewind(f);
    u8* pkg = (u8*)malloc(size);
    rec = (u8*)malloc(CAP), keep = (u8*)malloc(CAP);
    if (!pkg || !rec || !keep || fread(pkg, 1, size, f) != size) return 2;
    for (ClU64 inst; fscanf(in, "%I64x", &inst) == 1;) {
        const int n = ClCarryRes(pkg, size, 0x4D1A5589, inst, rec, CAP);
        memset(&t, 0, sizeof t);
        const int rc = n < 0 ? n - 100 : ClCarryBuild(rec, (DWORD)n, &t);
        printf("{\"inst\":\"%016I64X\",\"len\":%d,\"rc\":%d", inst, n, rc);
        if (!rc) {
            printf(",\"groupOff\":%d,\"offs\":[", t.groupOff);
            for (int i = 0; i < t.n; i++) printf(i ? ",%d" : "%d", t.off[i]);
            printf("],\"lens\":[");
            for (int i = 0; i < t.n; i++) printf(i ? ",%d" : "%d", t.nameLen[i]);
            printf("],\"hashes\":[");
            for (int i = 0; i < t.n; i++) printf(i ? ",%d" : "%d", ClCarryNameHash(rec, &t, i));
            for (int i = 0; i < t.n; i++) oldIdx[i] = ClCarryRd(rec + t.off[i]), newIdx[i] = oldIdx[i] + SHIFT;
            memcpy(keep, rec, n);
            bool ref = refuses(n, -1, STACK, t.n, -6) && refuses(n, GROUP, -1, t.n, -7) && refuses(n, GROUP, STACK, t.n - 1, -5);
            u8* stack = rec + t.off[t.n - 1] + 4;  // the last object's stack index below 0 in the record
            const int was = ClCarryRd(stack);
            ClCarryWr(stack, -1), memcpy(keep, rec, n);
            ref = ref && refuses(n, GROUP, STACK, t.n, -4);
            ClCarryWr(stack, was), memcpy(keep, rec, n);
            const int patch = ClCarryPatch(rec, n, &t, GROUP, STACK, oldIdx, newIdx, t.n);
            fwrite(rec, 1, n, out);
            // patch back with the map turned round; the stack numbers were one per object, so they go back by hand
            int undo = ClCarryPatch(rec, n, &t, ClCarryRd(keep + t.groupOff), 0, newIdx, oldIdx, t.n);
            for (int i = 0; i < t.n; i++) ClCarryWr(rec + t.off[i] + 4, ClCarryRd(keep + t.off[i] + 4));
            if (memcmp(rec, keep, n)) undo = -100;
            printf("],\"refuses\":%d,\"patch\":%d,\"undo\":%d", ref, patch, undo);
        }
        printf("}\n");
    }
    fclose(out);
    return 0;
}
