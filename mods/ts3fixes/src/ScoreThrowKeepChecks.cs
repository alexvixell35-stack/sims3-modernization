using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // scorethrowkeep harness check (docs/3204).
    //   run     pure rows of StkqRule.
    //   force   a private CommodityInteractionMap (disposed again) with the pairs of one object on the active Sim's lot; the
    //           keep loop (StkqLoop, the code the swap runs) with a scorer that throws once per pair per pass for its first
    //           pair: pass 1 as actor A, pass 2 as actor B. Line "scorethrowkeep check (switch off|on): object <name>, pairs <n>,
    //           after A <a>, after B <b>; kept +k, removed +r, would +w; verdict: BROKEN|FIXED|NOOBJ|UNEXPECTED". BROKEN = the
    //           pair left the map after one actor's throw (EA); FIXED = it stayed after A and left after B.
    //   result  one line "scorethrowkeep result (switch on|off): throws 32848=, kept 32849=, removed 32850=, would 32851=, capped 32852="
    public static partial class Fixes
    {
        public static object ScoreThrowKeepCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("scorethrowkeep");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "throws 32848=" + c[kStkqThrows] + ", kept 32849=" + c[kStkqKept] + ", removed 32850=" + c[kStkqRemoved] + ", would 32851=" + c[kStkqWould] + ", capped 32852=" + c[kStkqCapped];
            string line;
            if (what == "result") { line = "scorethrowkeep result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                bool rows = StkqRule(false, 1) && StkqRule(false, 4) && !StkqRule(false, 5) && !StkqRule(true, 2) && !StkqRule(true, 1);
                return "scorethrowkeep check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "scorethrowkeep <run|force|result>";
            Sim active = Sim.ActiveActor;
            Lot lot = active != null ? active.LotCurrent : null;
            GameObject obj = null;
            CommodityKind ck = CommodityKind.None;
            CommodityInteractionMap map = null;
            if (lot != null)
                foreach (GameObject o in lot.GetObjects<GameObject>())
                {
                    if (o == null || o is Sim || o.Interactions == null || o.Interactions.Count == 0) continue;
                    map = new CommodityInteractionMap(null, "ts3fixes scorethrowkeep check");
                    map.AddObject(o);
                    foreach (ulong k in map.CommoditiesSatisfied) { List<InteractionObjectPair> l = map.InteractionsForCommodity((CommodityKind)k); if (l != null && l.Count > 0) { ck = (CommodityKind)k; break; } }
                    if (ck != CommodityKind.None) { obj = o; break; }
                    map.Dispose(); map = null;
                }
            if (map == null) { line = "scorethrowkeep check " + sw + ": no object with a commodity ad on the active lot; verdict: NOOBJ"; DiagLine(line); return line; }
            try
            {
                List<InteractionObjectPair> list = map.InteractionsForCommodity(ck);
                InteractionObjectPair victim = list[0];
                int n = list.Count, k0 = c[kStkqKept], r0 = c[kStkqRemoved], w0 = c[kStkqWould];
                sStkqRecs.Remove(victim);
                Dictionary<InteractionObjectPair, bool> seen = new Dictionary<InteractionObjectPair, bool>();
                StkqScore thrower = delegate (InteractionObjectPair p) { if (p == victim && !seen.ContainsKey(p)) { seen[p] = true; throw new InvalidOperationException("scorethrowkeep check"); } };
                StkqLoop(map, ck, 0x7EA0000000000001uL, thrower);
                int a = StkCount(map, ck, victim);
                seen.Clear();
                StkqLoop(map, ck, 0x7EA0000000000002uL, thrower);
                int b = StkCount(map, ck, victim);
                sStkqRecs.Remove(victim);
                int kk = c[kStkqKept] - k0, rr = c[kStkqRemoved] - r0, ww = c[kStkqWould] - w0;
                string v = !on && a == 0 && ww == 1 ? "BROKEN" : on && a == 1 && b == 0 && kk == 1 && rr == 1 ? "FIXED" : "UNEXPECTED";
                line = "scorethrowkeep check " + sw + ": object " + obj.GetType().Name + ", pairs " + n + ", after A " + a + ", after B " + b + "; kept +" + kk + ", removed +" + rr + ", would +" + ww + "; verdict: " + v;
            }
            finally { map.Dispose(); }
            DiagLine(line);
            return line;
        }

        static int StkCount(CommodityInteractionMap map, CommodityKind ck, InteractionObjectPair p)
        {
            List<InteractionObjectPair> l = map.InteractionsForCommodity(ck);
            return l != null && l.Contains(p) ? 1 : 0;
        }
    }
}
