using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // foreignvisitdup (tuning kForeignVisitDup, ON by default, EA bug guard; docs/2753).
    //
    // [verified, decompiled ForeignVisitorsSituation, Annex, MiniSimDescription] An invited foreign friend is unpacked from
    // the MiniSim by ForeignVisitorsSituation.UnpackForeignVisitors: for every guest MiniSim it calls UnpackSimAndUpdateRel
    // (a NEW SimDescription with the MiniSim's id), adds it to the tourist household and sets Instantiated. There is no
    // test whether a description with that id is already in the world. The phone tests !Instantiated only when the call is
    // made; the unpack runs later from the TryInvite alarm, which retries while no host is at home. In between the same
    // friend can arrive another way (RoleManagerTask's tourist / explorer pick, the University graduation guests, a second
    // invite), and the unpack then makes a second Sim with the same id. EA's sibling for the same job, Annex's graduation
    // guests, does test: SimDescription.Find(id) first, unpack only when it finds nothing, and use what it found.
    // Guard: the same test, before EA's method. A guest whose description is already in the world is kept out of the
    // list EA's loop unpacks and that description joins the guest list instead (once); the MiniSim list is put back after
    // EA's method. Guests not in the world are unpacked by EA as before.
    // Scope: NPC visitors from another world; no teleport, no fake, no save change. The hook goes in only when the
    // switch is on at load.
    //
    // Counters: [28840] would (switch off: a guest already in the world, EA unpacks a second copy), [28841] fixed (the
    // existing description used), [28842] errors. Check: ForeignVisitDupCheck (below).
    public static partial class Fixes
    {
        const int kFvdqWould = 28840, kFvdqFixed = 28841, kFvdqErrors = 28842;
        static readonly FieldInfo sFvdqGuests = typeof(HostedSituation).GetField("GuestDescriptions", kInstAll);

        static void ApplyForeignVisitDup()
        {
            if (!ShortcutOn("foreignvisitdup")) return;
            if (sFvdqGuests == null) AppliedLog().Add("foreignvisitdup: not found: HostedSituation.GuestDescriptions");
            Patch(typeof(ForeignVisitorsSituation), "UnpackForeignVisitors", Type.EmptyTypes, typeof(FvdqHook), "UnpackHook", "UnpackOrig");
        }

        // Pure (also used by the check): what happens to one guest. 0 = EA unpacks it (not in the world, or the switch is
        // off), 1 = the description in the world is used and the MiniSim is kept out of EA's loop.
        internal static int FvdqPlan(bool inWorld, bool on) { return inWorld && on ? 1 : 0; }

        // The guard step. Guests already in the world: counted (off) or moved from the unpack list to the guest list (on).
        // Returns the full MiniSim list to put back after EA's method, null when nothing was taken out.
        static List<MiniSimDescription> FvdqPrepare(List<MiniSimDescription> minis, List<SimDescription> guests)
        {
            if (minis == null || guests == null) return null;
            int[] c = PatchCounters();
            bool on = ShortcutOn("foreignvisitdup");
            List<MiniSimDescription> all = null;
            for (int i = minis.Count - 1; i >= 0; i--)
            {
                MiniSimDescription m = minis[i];
                if (m == null) continue;
                SimDescription have = SimDescription.Find(m.SimDescriptionId);
                if (FvdqPlan(have != null, on) == 0) { if (have != null) c[kFvdqWould]++; continue; }
                if (all == null) all = new List<MiniSimDescription>(minis);
                minis.RemoveAt(i);
                if (!guests.Contains(have)) guests.Add(have);
                c[kFvdqFixed]++;
            }
            return all;
        }

        static void FvdqRestore(List<MiniSimDescription> minis, List<MiniSimDescription> all)
        {
            if (all == null) return;
            minis.Clear();
            minis.AddRange(all);
        }

        public class FvdqHook
        {
            public bool UnpackHook()
            {
                List<MiniSimDescription> minis = null, all = null;
                try
                {
                    ForeignVisitorsSituation s = (ForeignVisitorsSituation)(object)this;
                    minis = s.GuestMiniDescriptions;
                    all = FvdqPrepare(minis, sFvdqGuests == null ? null : sFvdqGuests.GetValue(s) as List<SimDescription>);
                }
                catch (Exception) { PatchCounters()[kFvdqErrors]++; }
                try { return UnpackOrig(); }  // true when the guest list is not empty, so the guests added above count
                finally { try { FvdqRestore(minis, all); } catch (Exception) { PatchCounters()[kFvdqErrors]++; } }
            }
            public bool UnpackOrig() { return false; } // receives ForeignVisitorsSituation.UnpackForeignVisitors
        }

        // ForeignVisitDupCheck (harness, docs/2753).
        //   force   forced repro: a throw-away MiniSim (never registered) with the id of an NPC who is in the world, in a
        //           throw-away guest MiniSim list; the guard step runs on it (EA's unpack itself is not run: off it would make
        //           the duplicate). One line "foreignvisitdup force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
        //   result  one line "foreignvisitdup result (switch on|off): would 28840=, fixed 28841=, errors 28842=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object ForeignVisitDupCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("foreignvisitdup");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "foreignvisitdup result " + sw + ": would " + kFvdqWould + "=" + c[kFvdqWould] + ", fixed " + kFvdqFixed + "=" + c[kFvdqFixed]
                    + ", errors " + kFvdqErrors + "=" + c[kFvdqErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "foreignvisitdup <force|result>";
            bool rows = FvdqPlan(true, true) == 1 && FvdqPlan(true, false) == 0 && FvdqPlan(false, true) == 0 && FvdqPlan(false, false) == 0;
            SimDescription npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                if (SimDescription.Find(s.SimDescription.SimDescriptionId) == s.SimDescription) { npc = s.SimDescription; break; }
            }
            if (npc == null) return "foreignvisitdup force " + sw + ": no NPC Sim in the world; verdict: NOBUG";
            ConstructorInfo ctor = typeof(MiniSimDescription).GetConstructor(kInstAll, null, new Type[] { typeof(ulong), typeof(Sims3.Gameplay.Socializing.Genealogy), typeof(bool) }, null);
            if (ctor == null) return "foreignvisitdup force " + sw + ": MiniSimDescription constructor not found; verdict: NOBUG";
            MiniSimDescription mini = (MiniSimDescription)ctor.Invoke(new object[] { npc.SimDescriptionId, null, false });
            List<MiniSimDescription> minis = new List<MiniSimDescription>();
            minis.Add(mini);
            List<SimDescription> guests = new List<SimDescription>();
            int w0 = c[kFvdqWould], f0 = c[kFvdqFixed], e0 = c[kFvdqErrors];
            List<MiniSimDescription> all = FvdqPrepare(minis, guests);
            bool leftForEa = minis.Contains(mini), used = guests.Count == 1 && guests[0] == npc;
            FvdqRestore(minis, all);
            bool back = minis.Count == 1 && minis[0] == mini;
            int would = c[kFvdqWould] - w0, fixd = c[kFvdqFixed] - f0, err = c[kFvdqErrors] - e0;
            string verdict = !rows || !back || err > 0 ? "NOBUG" : would > 0 && fixd == 0 && leftForEa && !used ? "BROKEN"
                : fixd > 0 && would == 0 && !leftForEa && used ? "FIXED" : "NOBUG";
            return "foreignvisitdup force " + sw + ": rows=" + rows + ", guest MiniSim of an NPC already in the world: left for EA's unpack=" + leftForEa
                + ", existing description used=" + used + ", list put back=" + back + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
