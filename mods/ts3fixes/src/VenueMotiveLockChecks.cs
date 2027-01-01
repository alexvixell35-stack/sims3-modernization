using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // venuemotivelock harness check (docs/2196). run and result change nothing in the world.
    public static partial class Fixes
    {
        // VenueMotiveLockCheck run: the restore rule. Rows: no memory (EA's rule) restores every frozen lock kind once; with a
        //   memory only the remembered kinds go, the others are kept (counted); an empty memory restores nothing.
        //   result  one line "venuemotivelock result (switch on|off, own on|off): would leave 29608=, fixed leave 29609=,
        //           would select 29610=, fixed select 29611=, kinds 29612=, kept 29613=, no memory 29614=, errors 29615="
        //           (also to ts3native.log for the queue's logRequire)
        //   loaded  a townsperson enters a venue with the lock, the memory is emptied as by a load, EA places him there again with no
        //           old lot, then he leaves: both needs must run again. Everything is put back.
        delegate void VmlFreezeFn(Lot oldLot, MetaAutonomyVenueType venueType);

        static string VmlLoaded()
        {
            Lot venue = null;
            MetaAutonomyVenueType free = default(MetaAutonomyVenueType);
            bool found = false;
            foreach (MetaAutonomyVenueType v in Enum.GetValues(typeof(MetaAutonomyVenueType)))
            {
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                if (t == null || !t.HasSpecialMotiveLockForNpcs) { free = v; found = true; break; }
            }
            foreach (Lot l in LotManager.AllLots) if (VmlLockVenue(l)) { venue = l; break; }
            Sim s = null;
            foreach (Sim x in LotManager.Actors)
                if (x != null && !x.HasBeenDestroyed && x.IsHuman && !x.IsSelectable && x.SimDescription != null && x.SimDescription.YoungAdultOrAbove && x.SimDescription.AssignedRole == null
                    && x.Motives != null && VmlFrozenKinds(x.Motives).Count == 0 && !VmlLockVenue(x.LotCurrent)) { s = x; break; }
            string line = "a place with the lock " + (venue != null) + ", a townsperson with both needs running " + (s != null) + ", a kind of lot without it " + found;
            if (venue == null || s == null || !found) return line + "; verdict: SETUP";
            VmlFreezeFn move = (VmlFreezeFn)Bind(typeof(VmlFreezeFn), s, typeof(Sim).GetMethod("FreezeVenueSpecificMotivesForNpcs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
            CommodityKind[] kinds = MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives;
            float[] was = new float[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) was[i] = s.Motives.HasMotive(kinds[i]) ? s.Motives.GetValue(kinds[i]) : 0f;
            try
            {
                MetaAutonomyVenueType type = venue.GetMetaAutonomyVenueType();
                move(null, type);
                int held = VmlFrozenKinds(s.Motives).Count;
                move(venue, free);
                int plain = VmlFrozenKinds(s.Motives).Count;
                move(null, type);
                sVmlOwn.Remove(s.SimDescription.SimDescriptionId);  // not saved
                move(null, type);  // the load puts him there
                int again = VmlFrozenKinds(s.Motives).Count;
                move(venue, free);
                int after = VmlFrozenKinds(s.Motives).Count;
                return line + "; standing still inside " + held + ", after leaving " + plain + "; loaded inside " + again + ", after leaving " + after
                    + "; verdict: " + (held == 0 || plain != 0 || again != held ? "SETUP" : after == 0 ? "FIXED" : "BROKEN");
            }
            finally
            {
                foreach (CommodityKind k in VmlFrozenKinds(s.Motives)) s.Motives.RestoreDecay(k);
                sVmlOwn.Remove(s.SimDescription.SimDescriptionId);
                for (int i = 0; i < kinds.Length; i++) if (s.Motives.HasMotive(kinds[i])) s.Motives.SetValue(kinds[i], was[i]);
            }
        }

        public static object VenueMotiveLockCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("venuemotivelock"), own = ShortcutOn("venuemotivelockown");
            string counters = "would leave 29608=" + c[kVmlWouldLeave] + ", fixed leave 29609=" + c[kVmlFixedLeave] + ", would select 29610=" + c[kVmlWouldSel]
                + ", fixed select 29611=" + c[kVmlFixedSel] + ", kinds 29612=" + c[kVmlKinds] + ", kept 29613=" + c[kVmlKept] + ", no memory 29614=" + c[kVmlNoMemory]
                + ", errors 29615=" + c[kVmlErrors];
            string sw = "switch " + (on ? "on" : "off") + ", own " + (own ? "on" : "off");
            if (what == "result")
            {
                string line = "venuemotivelock result (" + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what == "loaded")
            {
                string line = "venuemotivelock loaded (" + sw + "): " + VmlLoaded();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "venuemotivelock <run|loaded|result>";
            string energy = "Energy", hygiene = "Hygiene";
            List<string> frozen = new List<string>(new string[] { energy, hygiene, energy });
            int kept, kept2, kept3;
            List<string> all = VmlToRestore(frozen, null, out kept);
            List<string> mine = VmlToRestore(frozen, new List<string>(new string[] { hygiene }), out kept2);
            List<string> none = VmlToRestore(frozen, new List<string>(), out kept3);
            bool rows = all.Count == 2 && all[0] == energy && all[1] == hygiene && kept == 0
                && mine.Count == 1 && mine[0] == hygiene && kept2 == 2
                && none.Count == 0 && kept3 == 3;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "venuemotivelock check (" + sw + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
