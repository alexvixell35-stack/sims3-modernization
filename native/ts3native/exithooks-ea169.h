// [Fixes] ExitHookDiag / ExitStaleHooks: the EA app 1.69.47 addresses (docs/67 §47.1), included by exithooks.cpp in its EA-only
// block. Raw EA addresses, as eadiag.cpp: TS3A literals would need retail rows, and the retail asi carries its address table
// (stallwatch.cpp names), so it would change. ts3addr-ea169.h has the same pairs. Not scanned by tools/patch-bytes-check.ts
// (EA addresses have no Steam meaning).
#pragma once
static const DWORD XH_SHUT_SLOT = 0x01069778, XH_SHUT = 0x007F1000, XH_REMOVE = 0x007F0E40,
                   XH_CALL_IC = 0x0077A8F0, XH_CALL_SHUT = 0x007F103F, XH_ADD_SLOT = 0x011B7DE8, XH_ADD = 0x0077DD70;
