using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two faults of the Murphy bed's Pull Down (docs/12639), both ON by default (EA bugs). No tuning change, nothing new in a save. [verified, decompiled]
    //   murphybedopen: PullDown.Run spares a Sim who pulls the bed down on his own (flag3 && !Autonomous), but afterwards still reads the death roll: the
    //     Exit animation is skipped and the bed that lies on the floor is marked closed. Here SimWillDie answers "no" for him, so EA's own path for a
    //     survived fall runs. The roll itself is still made. Ordered pull-downs are untouched: they can still kill.
    //   murphybedclear: PullDown.WaitUntilClearToOpen empties the caller's list and puts the Sims who are still there into a new one, so the caller's
    //     "somebody is in the way" (route failure, bed stays up) can never happen. Here the caller's list gets them.
    // Counters: murphybedopen [121148] would / [121149] done / [121150] errors; murphybedclear [121151] would / [121152] done / [121153] errors.
    public static partial class Fixes
    {
        const int kMboOpen = 121148, kMboClear = 121151;
        const BindingFlags kMboAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sMboPull = typeof(MurphyBed).GetNestedType("PullDown", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sMboHash = typeof(MurphyBed).GetField("kFootprintHash", kMboAny);

        static void ApplyMurphyBedOpen()
        {
            Patch(typeof(MurphyBed), "SimWillDie", new Type[] { typeof(Sim) }, typeof(MboDieHook), "DieHook", "DieOrig");
            if (sMboPull == null || sMboHash == null) { AppliedLog().Add("murphybedclear: PullDown or kFootprintHash not found, not patched"); return; }
            Patch(sMboPull, "WaitUntilClearToOpen", new Type[] { typeof(List<Sim>) }, typeof(MboClearHook), "ClearHook", "ClearOrig");
        }

        // the Sims under the bed when it is down, without the one who pulls: the same question as in PullDown.Run
        static List<Sim> MboUnder(IGameObject bed, Sim puller)
        {
            List<Sim> under = new List<Sim>(Sims3.Gameplay.Queries.GetSimsIntersectingFootprint(bed.ObjectId, (uint)sMboHash.GetValue(null), 0f));
            under.Remove(puller);
            return under;
        }

        public class MboDieHook
        {
            public bool DieHook(Sim actor)
            {
                if (!DieOrig(actor)) return false;
                try
                {
                    InteractionInstance now = actor.CurrentInteraction;
                    if (now == null || !now.Autonomous || now.Target != (object)this) return true;
                    bool on = ShortcutOn("murphybedopen");
                    PatchCounters()[on ? kMboOpen + 1 : kMboOpen]++;
                    return !on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMboOpen + 2]++; return true; }
            }

            public bool DieOrig(Sim actor) { return false; } // receives MurphyBed.SimWillDie
        }

        public class MboClearHook
        {
            public bool ClearHook(List<Sim> simsInFootprint)
            {
                bool waited = ClearOrig(simsInFootprint);
                if (!waited) return false;  // nobody was in the way, the list is as the caller made it
                try
                {
                    InteractionInstance pull = (InteractionInstance)(object)this;
                    List<Sim> under = MboUnder(pull.Target, pull.InstanceActor);
                    if (under.Count == 0) return true;
                    bool on = ShortcutOn("murphybedclear");
                    PatchCounters()[on ? kMboClear + 1 : kMboClear]++;
                    if (!on) return true;
                    simsInFootprint.Clear();
                    simsInFootprint.AddRange(under);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMboClear + 2]++; }
                return true;
            }

            public bool ClearOrig(List<Sim> simsInFootprint) { return false; } // receives MurphyBed.PullDown.WaitUntilClearToOpen
        }
    }
}
