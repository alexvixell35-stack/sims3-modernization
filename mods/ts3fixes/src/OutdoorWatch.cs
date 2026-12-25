using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // outdoorwatch (docs/12310), ON by default, no tuning value changes. [verified, decompiled] An order whose five lot flags are all off is
    // still allowed away from home when the Sim stands INDOORS on that lot (Autonomy.CheckAvailabilityOnLot, last test). For the seven
    // orders below that shuts out the terrace, the lawn and the open pavilion, while their partner orders are open everywhere. On a public
    // lot a Sim who stands outdoors there is now asked again as if the order were marked for public lots: every other test of EA's (closed
    // venue, room, stray) runs again and counts. Home lots, other lots and Sims indoors keep EA's answer.
    // Counters: would (switch off) / fixed / errors [119986-119988].
    // The background scorer (AutShadow) runs the same swapped body: reads only, the two statics are set once and never changed.
    public static partial class Fixes
    {
        const int kOdw = 119986;
        const string kOdwO = "Sims3.Gameplay.Objects.";
        static readonly string[] kOdwOrders =
        {
            kOdwO + "Entertainment.KaraokeMachine+WatchKaraokeMachine", kOdwO + "Entertainment.KaraokeMachine+DanceKaraokeMachine", kOdwO + "Electronics.WallMountedSpeaker+Dance",
            kOdwO + "HobbiesSkills.PoolTable+WatchPool", kOdwO + "Decorations.ScanWorkOfArt", kOdwO + "HobbiesSkills.HackySack+PlayHackyWith", "Sims3.Gameplay.Actors.Sim+AutonomousSplashInPuddle",
        };
        static Dictionary<Type, bool> sOdwOrders = new Dictionary<Type, bool>();
        static Availability sOdwPublic;  // only "allowed on public lots" is set, as on the partner orders
        static string sOdwMissing = "";

        static void ApplyOutdoorWatch()
        {
            FieldInfo flags = typeof(Availability).GetField("mFlags", BindingFlags.Instance | BindingFlags.NonPublic);
            if (flags == null) { AppliedLog().Add("outdoorwatch: Availability.mFlags was not found, not patched"); return; }
            Availability open = new Availability();
            flags.SetValue(open, Enum.Parse(flags.FieldType, "AllowOnCommunityLots"));
            Dictionary<Type, bool> d = new Dictionary<Type, bool>();
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            foreach (string n in kOdwOrders)
            {
                Type t = null;
                for (int i = 0; i < all.Length && t == null; i++) t = all[i].GetType(n + "+Definition", false);
                if (t == null) sOdwMissing += " " + n; else d[t] = true;
            }
            sOdwPublic = open;
            sOdwOrders = d;
            Patch(typeof(AutonomyT), "CheckAvailabilityOnLot", new Type[] { typeof(InteractionObjectPair), typeof(Availability), typeof(Lot), typeof(bool) }, typeof(OdwLotHook), "LotHook", "LotOrig");
        }

        // Only asked after EA said no: one of the seven orders, a public lot that is not his home, and he stands outdoors on it.
        static bool OdwOutdoors(Sim actor, InteractionObjectPair iop, Lot lot)
        {
            return sOdwOrders.ContainsKey(iop.InteractionDefinition.GetType()) && actor != null && lot != null && lot.IsCommunityLot && lot != actor.LotHome && actor.LotCurrent == lot && actor.IsOutside;
        }

        public class OdwLotHook
        {
            public bool LotHook(InteractionObjectPair iop, Availability availability, Lot lot, bool autonomous)
            {
                if (LotOrig(iop, availability, lot, autonomous)) return true;
                try
                {
                    if (!OdwOutdoors(((AutonomyT)(object)this).Actor, iop, lot) || !LotOrig(iop, sOdwPublic, lot, autonomous)) return false;
                    bool on = ShortcutOn("outdoorwatch");
                    PatchCounters()[on ? kOdw + 1 : kOdw]++;
                    return on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOdw + 2]++; return false; }
            }
            public bool LotOrig(InteractionObjectPair iop, Availability availability, Lot lot, bool autonomous) { return false; } // receives Autonomy.CheckAvailabilityOnLot's body
        }

        public static object OutdoorwatchCheck(string what)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn("outdoorwatch") ? "on" : "off") + ")";
            if (what != "result")
            {
                bool ok = EpSwapCount(typeof(OdwLotHook)) == 1 && sOdwPublic != null && sOdwOrders.Count == kOdwOrders.Length;
                return "outdoorwatch check " + on + ": rows " + ok + "; orders " + sOdwOrders.Count + " of " + kOdwOrders.Length + ", not found:" + (sOdwMissing.Length == 0 ? " none" : sOdwMissing) + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
            }
            string line = "outdoorwatch result " + on + ": would " + kOdw + "=" + c[kOdw] + ", fixed " + (kOdw + 1) + "=" + c[kOdw + 1] + ", errors " + (kOdw + 2) + "=" + c[kOdw + 2];
            DiagLine(line);
            return line;
        }
    }
}
