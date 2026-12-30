using System;
using Sims3.SimIFace;
using Wbd = Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject;

namespace Ts3Fixes
{
    // docs/389 N2 (ts3native [Clouded] LotJournal=1, ic version 9; off or older ts3native = CbWbdNote every frame as before):
    // CbRunChecks' per-frame data-object note reads the create ring and queries the world only when a create may be a data
    // object (rules: LotJournalCore). Runs only inside CbRunChecks (clouding live, a page-in waiting for its replay, not edit
    // town). Changes no game state: the same ids reach sCbWbdOurs as with a query every frame. Cost line (R2), one per window
    // (CbWbdSweep) or per 60 s, at most 200 per world: `clouded: cost wbdnote frames= skipped= queries= checks= creates= maybes=
    // misses= us=` (before: one query per frame); once per world when its notes so far made >= 10x fewer queries than frames
    // (>= 20 frames, no miss): `clouded: cost wbdnote hit world-frames= world-queries=`.
    public static partial class Fixes
    {
        static readonly LotJournalCore sCbJn = new LotJournalCore();
        static long sCbJnUs, sCbJnLogAt;
        static int sCbJnLines, sCbJnWorldFrames, sCbJnWorldQueries;
        static bool sCbJnHit;

        static void CbWbdJReset() { sCbJn.Reset(); sCbJnLines = sCbJnWorldFrames = sCbJnWorldQueries = 0; sCbJnHit = false; sCbJnLogAt = 0; CbWbdJClear(); }
        static void CbWbdJClear() { sCbJn.Frames = sCbJn.Skipped = sCbJn.Queries = sCbJn.Checks = sCbJn.Creates = sCbJn.Maybes = sCbJn.Misses = 0; sCbJnUs = 0; }

        // kNotData: a proxy that is not a data object; kData: a data object; kNoProxy: none yet (or gone)
        static int CbWbdKind(ulong id)
        {
            IScriptProxy p = Simulator.GetProxyPreInit(new ObjectGuid(id));
            object t = p != null ? p.Target : null;
            return t == null ? LotJournalCore.kNoProxy : t is Wbd ? LotJournalCore.kData : LotJournalCore.kNotData;
        }

        static void CbWbdNoteJ()
        {
            int head = CloudedIc.LotJournal(0, 0);
            if (head < 0) { CbWbdNote(sCbWbdOurs, sCbWbdForeign); return; }   // ring off or older ts3native: today's query
            long t0 = CbNowUs();
            bool ok = sCbJn.Read(head, CloudedIc.LotJournal(2, 0), CloudedIc.LotJournalId, CbWbdKind);
            if (sCbJn.NeedQuery(ok, CbWbdKind))
            {
                foreach (Wbd o in Sims3.Gameplay.Queries.GetObjects<Wbd>())
                {
                    if (o == null) continue;
                    bool announced = sCbJn.Seen(o.ObjectId.Value);
                    if (sCbWbdForeign.ContainsKey(o.ObjectId)) continue;
                    if (!sCbWbdOurs.ContainsKey(o.ObjectId) && sCbJn.Added(announced))
                        CloudedIc.Log("clouded: lot-journal miss id=0x" + o.ObjectId.Value.ToString("X16") + ": a data object no create announced; world query every frame from now");
                    sCbWbdOurs[o.ObjectId] = true;
                }
                sCbJn.After(head);
            }
            sCbJnUs += CbNowUs() - t0;
            CbWbdJCost(false);
        }

        // windowEnd: the window's last line (CbWbdSweep); else at most one per 60 s
        static void CbWbdJCost(bool windowEnd)
        {
            long now = CbNowUs();
            if (sCbJnLogAt == 0) sCbJnLogAt = now;
            if (sCbJn.Frames == 0 || (!windowEnd && now - sCbJnLogAt < 60000000L)) return;
            sCbJnLogAt = now;
            string n = " frames=" + sCbJn.Frames + " skipped=" + sCbJn.Skipped + " queries=" + sCbJn.Queries + " checks=" + sCbJn.Checks + " creates=" + sCbJn.Creates
                + " maybes=" + sCbJn.Maybes + " misses=" + sCbJn.Misses + " us=" + sCbJnUs;
            if (sCbJnLines < 200) { sCbJnLines++; CloudedIc.Log("clouded: cost wbdnote" + n); }
            sCbJnWorldFrames += sCbJn.Frames; sCbJnWorldQueries += sCbJn.Queries;
            if (!sCbJnHit && !sCbJn.Miss && sCbJnWorldFrames >= 20 && sCbJnWorldFrames >= 10 * sCbJnWorldQueries)
            {
                sCbJnHit = true;
                CloudedIc.Log("clouded: cost wbdnote hit world-frames=" + sCbJnWorldFrames + " world-queries=" + sCbJnWorldQueries);
            }
            CbWbdJClear();
        }
    }
}
