// docs/890: [DirWatchGuard] record walk check (dirwatch.cpp), free of Windows so dirwatch-test.h runs it on fakes.
// EA's directory-watch thread 0x4DAE40 reads FILE_NOTIFY_INFORMATION records into an 8 KB stack buffer (overlapped
// ReadDirectoryChangesW, the byte count is never read) and walks them by NextEntryOffset, copying each FileName
// (FileNameLength bytes) into a 0x200-byte stack buffer with no check. DwgWalk bounds that walk before the game's loop runs:
// the walk stops at the bytes returned (when the request succeeded with a usable count) or at the buffer's end, and a record
// whose header or name would leave that range, or whose name would not fit the 0x200 buffer with its terminator, ends the
// batch: the last good record's NextEntryOffset is set to 0, so the game's own loop stops after it. Records the game walks
// in bounds today are untouched.
#pragma once

enum { DWG_BUF = 0x2000, DWG_NAME_BUF = 0x200, DWG_HDR = 12, DWG_NAME_MAX = DWG_NAME_BUF - 1 };
// why a batch was cut: the record's 12-byte header leaves the range (or NextEntryOffset points out of it), its name leaves
// the range, or its name is longer than the game's 0x200 buffer can hold with the terminator the game writes at (len & ~1)
enum { DWG_OK = 0, DWG_HDR_OUT = 1, DWG_NAME_OUT = 2, DWG_NAME_LONG = 3, DWG_REASONS = 4 };

struct DwgWalkResult {
    unsigned long kept;     // records the game will walk (0 = none: the batch is skipped)
    unsigned long limit;    // the range used
    unsigned long badAt;    // offset of the rejected record (or of the out-of-range NextEntryOffset target)
    unsigned long badLen;   // its FileNameLength when it was readable, else 0
    int reason;             // DWG_OK when the chain ended in range by itself
};

// status / info: the request's OVERLAPPED Internal (NTSTATUS) and InternalHigh (bytes). A successful request with a count of
// at least one header and at most the buffer bounds the walk; anything else (an overflow completes with 0 bytes and
// a non-success status, the buffer then holds stale or partial records) leaves the buffer's own end as the bound.
static unsigned long DwgLimit(unsigned long status, unsigned long info) {
    return status == 0 && info >= DWG_HDR && info <= DWG_BUF ? info : DWG_BUF;
}

static unsigned long DwgRd(const unsigned char* p) {
    return (unsigned long)p[0] | ((unsigned long)p[1] << 8) | ((unsigned long)p[2] << 16) | ((unsigned long)p[3] << 24);
}

// buf: the game's 0x2000-byte record buffer; limit from DwgLimit (DWG_HDR..DWG_BUF). Writes at most one NextEntryOffset (0).
// Bounded: every step moves forward by at least one byte inside limit.
static void DwgWalk(unsigned char* buf, unsigned long limit, DwgWalkResult* r) {
    r->kept = 0, r->limit = limit, r->badAt = 0, r->badLen = 0, r->reason = DWG_OK;
    unsigned long o = 0, last = 0;
    for (;;) {
        if (o > limit - DWG_HDR) { r->reason = DWG_HDR_OUT; break; }
        const unsigned long next = DwgRd(buf + o), len = DwgRd(buf + o + 8);
        if (len > DWG_NAME_MAX) { r->reason = DWG_NAME_LONG; r->badLen = len; break; }
        if (len > limit - o - DWG_HDR) { r->reason = DWG_NAME_OUT; r->badLen = len; break; }
        r->kept++, last = o;
        if (next == 0) return;
        if (next >= limit - o) { r->reason = DWG_HDR_OUT; o += next; break; }  // the next header cannot fit (badAt: its offset, mod 2^32)
        o += next;
    }
    r->badAt = o;
    if (r->kept) buf[last] = buf[last + 1] = buf[last + 2] = buf[last + 3] = 0;  // the game stops after the last good record
}
