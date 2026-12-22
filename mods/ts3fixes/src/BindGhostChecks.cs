using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;

namespace Ts3Fixes
{
    // Harness checks for BindGhost.cs (docs/5800), called by reflect_call from the repros.
    public static partial class Fixes
    {
        // BindGhostCheck
        //   rows      the pure rules (BindGhostCore.BgAlarmRule / BindGhostCore.BgPlayableRule / BindGhostCore.BgCapRule) on fixed inputs: "rows=True" or "rows=False".
        //   playable  an in-world urn of a Sim outside the active household is marked CanBecomePlayable = false (what EA's
        //             AgingManager sets when a playable elder ghost ages out), the Bind Ghost list is built the way
        //             PhilosopherStone.BindGhost.Run builds it (every urn with a dead Sim, not in an inventory), and the filter the
        //             PopPicker hook runs before EA's picker is applied for the active Sim. The flag is restored afterwards.
        //             Line "bindghost playable (switch on|off): <name> listed=<b>".
        //   result    "bindghost result (switch alarm=<b> playable=<b> cap=<b>): alarm 48400=, would 48401=, err 48402=; playable
        //             48403=, would 48404=, err 48405=; cap picker 48406=, refused 48407=, would 48408=, err 48409=" (also to
        //             ts3native.log for the queue's logRequire).
        public static string BindGhostCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "rows")
            {
                bool rows = BindGhostCore.BgAlarmRule(true, true, true, true) == BindGhostCore.kBgFix && BindGhostCore.BgAlarmRule(false, true, true, true) == BindGhostCore.kBgWould
                    && BindGhostCore.BgAlarmRule(true, false, true, true) == BindGhostCore.kBgKeep && BindGhostCore.BgAlarmRule(true, true, true, false) == BindGhostCore.kBgKeep
                    && BindGhostCore.BgPlayableRule(true, false) == BindGhostCore.kBgFix && BindGhostCore.BgPlayableRule(false, false) == BindGhostCore.kBgWould && BindGhostCore.BgPlayableRule(true, true) == BindGhostCore.kBgKeep
                    && BindGhostCore.BgCapRule(true, false, false, true) == BindGhostCore.kBgFix && BindGhostCore.BgCapRule(false, false, false, true) == BindGhostCore.kBgWould
                    && BindGhostCore.BgCapRule(true, true, false, true) == BindGhostCore.kBgKeep && BindGhostCore.BgCapRule(true, false, true, true) == BindGhostCore.kBgKeep && BindGhostCore.BgCapRule(true, false, false, false) == BindGhostCore.kBgKeep;
                return "bindghost rows=" + rows;
            }
            if (what == "playable")
            {
                Sim actor = Sim.ActiveActor;
                if (actor == null) return "bindghost playable: no active Sim";
                List<Urnstone> list = new List<Urnstone>();
                Urnstone mark = null;
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                {
                    if (u == null || u.DeadSimsDescription == null || u.InInventory) continue;
                    list.Add(u);
                    if (mark == null && u.CanBecomePlayable && u.DeadSimsDescription.Household != actor.Household) mark = u;
                }
                if (mark == null) return "bindghost playable: no in-world urn of a Sim outside the active household (kill_sim first)";
                string name = mark.DeadSimsDescription.FullName;
                bool listed;
                mark.CanBecomePlayable = false;
                try { BgFilter(actor, list); listed = list.Contains(mark); }
                finally { mark.CanBecomePlayable = true; }
                return "bindghost playable (switch " + (ShortcutOn("bindghostplayable") ? "on" : "off") + "): " + name + " listed=" + listed;
            }
            if (what == "result")
            {
                string line = "bindghost result (switch alarm=" + ShortcutOn("bindghostalarm") + " playable=" + ShortcutOn("bindghostplayable")
                    + " cap=" + ShortcutOn("bindghostcap") + "): alarm 48400=" + c[kBgAlarm] + ", would 48401=" + c[kBgAlarmWould]
                    + ", err 48402=" + c[kBgAlarmErr] + "; playable 48403=" + c[kBgPlay] + ", would 48404=" + c[kBgPlayWould] + ", err 48405="
                    + c[kBgPlayErr] + "; cap picker 48406=" + c[kBgCapPick] + ", refused 48407=" + c[kBgCapBind] + ", would 48408="
                    + c[kBgCapWould] + ", err 48409=" + c[kBgCapErr] + (sBgWhy.Length > 0 ? "; note " + sBgWhy : "");
                DiagLine(line);
                return line;
            }
            return "bindghost <rows|playable|result>";
        }
    }
}
