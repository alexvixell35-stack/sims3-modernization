using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of BathWaitFamily.cs (docs/12628). Real: a home of the town with one toilet, someone of the family takes a shower or bath there.
    // Forced: who bathes and that both are at home; then bathroomwait's search is asked for a second member of the family. Nobody is sent.
    public static partial class Fixes
    {
        static Lot sBwfLot; static Sim sBwfWash, sBwfWait; static GameObject sBwfToilet;

        static bool BwfFit(Sim s) { return s != null && !s.HasBeenDestroyed && LswHuman(s) && s.SimDescription.TeenOrAbove && s.Parent == null && !FbModest(s) && !s.SimDescription.IsVisuallyPregnant; }
        static string BwfMake()
        {
            Lot last = sBwfLot; sBwfLot = null; sBwfWash = sBwfWait = null;
            int one = 0, near = 0;
            System.Collections.Generic.List<Lot> lots = new System.Collections.Generic.List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (l != last) lots.Add(l);
            if (last != null) lots.Add(last);  // another home first
            foreach (Lot lot in lots)
            {
                if (lot.IsWorldLot || lot.Household == null || lot == Household.ActiveHouseholdLot || lot.HasVirtualResidentialSlots) continue;
                GameObject[] toilets = FpObjects(lot, FacilityPlanCore.kToilet);
                if (toilets == null || toilets.Length != 1 || toilets[0].InUse) continue;
                one++;
                GameObject wash = null; bool shower = false;
                foreach (int k in new int[] { FacilityPlanCore.kShower, FacilityPlanCore.kBath })
                {
                    GameObject[] all = FpObjects(lot, k);
                    if (all != null && wash == null) foreach (GameObject o in all) if (o.RoomId == toilets[0].RoomId && o.RoomId > 0 && !o.InUse && (o.Repairable == null || !o.Repairable.Broken)) { wash = o; shower = k == FacilityPlanCore.kShower; break; }
                }
                if (wash == null) continue;
                near++;
                Sim a = null, b = null;
                foreach (Sim s in lot.Household.AllActors) if (BwfFit(s)) { if (a == null) a = s; else if (b == null) b = s; }
                if (b == null) continue;
                a.InteractionQueue.CancelAllInteractions(); b.InteractionQueue.CancelAllInteractions();
                a.Posture = a.Standing; b.Posture = b.Standing;
                a.SetPosition(wash.GetPositionOfSlot(Slot.RoutingSlot_0));
                a.Motives.SetValue(CommodityKind.Hygiene, -80f);
                b.SetPosition(lot.EntryPoint());
                InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                InteractionInstance ii = shower ? Shower.TakeShower.Singleton.CreateInstance(wash, a, pr, false, true) : Bathtub.TakeBath.Singleton.CreateInstance(wash, a, pr, false, true);
                if (ii == null || !a.InteractionQueue.AddNext(ii)) continue;
                b.Autonomy.IncrementAutonomyDisabled();  // he must not go by himself before he is asked about
                sBwfLot = lot; sBwfWash = a; sBwfWait = b; sBwfToilet = toilets[0];
                DiagLine("bathwaitfamily numbers: homes with one toilet " + one + ", with a shower or bath beside it " + near + ", uses " + wash.GetType().Name);
                return "a family member goes to wash: True";
            }
            return "no home fits: one toilet " + one + ", washing place beside it " + near;
        }
        static string BwfForce()
        {
            if (sBwfLot == null || sBwfWash == null || sBwfWait == null) return "nobody washes; verdict: SETUP";
            sBwfWait.Autonomy.DecrementAutonomyDisabled();
            bool held = sBwfLot.RoomLockedByPrivacy(sBwfWait, sBwfToilet.RoomId), open = FbOpenFor(sBwfWait, sBwfToilet, false);
            GameObject go = FpBwPick(sBwfWait, sBwfLot);
            if (!held || !open) DiagLine("bathwaitfamily numbers: he does " + (sBwfWash.CurrentInteraction == null ? "nothing" : sBwfWash.CurrentInteraction.GetType().Name) + ", room " + sBwfWash.RoomId + ", toilet room " + sBwfToilet.RoomId + ", toilet in use " + sBwfToilet.InUse + ", the other one does " + (sBwfWait.CurrentInteraction == null ? "nothing" : sBwfWait.CurrentInteraction.GetType().Name));
            return "bathroom held by the family member: " + held + ", family rule lets the other one in: " + open + ", the wait offers the toilet: " + (go == sBwfToilet) + "; verdict: " + (!held || !open ? "SETUP" : go == sBwfToilet ? "FIXED" : "BROKEN");
        }

        public static object BathWaitFamilyCheck(string what)
        {
            string line = "bathwaitfamily " + what + " (switch " + (ShortcutOn("bathwaitfamily") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kBwfWould + "=" + (c[kBwfWould] > 0 ? 1 : 0) + ", done " + (kBwfWould + 1) + "=" + (c[kBwfWould + 1] > 0 ? 1 : 0) + ", errors " + (kBwfWould + 2) + "=" + c[kBwfWould + 2];
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[kBwfWould + i] = 0;
                    line += BwfMake();
                }
                else line += BwfForce();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
