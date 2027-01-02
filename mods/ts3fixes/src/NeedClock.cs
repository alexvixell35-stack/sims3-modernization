using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12800. needclock (kNeedClock, ON, EA bug fix) and petlonghomeall (kPetLongHomeAll, ON, widens petlonghome).
    // needclock: gallop, trough, pond, water jump, hay, naps and the sleep of cats end when CommodityStage.IsComplete says that the need is full. It reads the need itself. For a Sim in
    // low detail only Autonomy.RunAutonomy updates the needs, and that runs between orders, so during the order the need stands still and the answer stays no.
    // CommodityStage works out at its start how long it takes (TotalTime). For a gallop that is wrong, see NclMinutes. When the time is over and nobody sees the animal, the stage is done. The need is set to
    // full, so that the stage and EA's own question agree. That does not last: at the next decision the need follows the game's day curve again (Motive.AutoSatisfyMotive), as it does for everybody in low detail.
    // petlonghomeall: petlonghome asks only for owned pets on the way home and for wild horses. PlaBefore asks the same for raccoons and deer (GoToLot, GoToCommunityLot) and for an owned
    // animal that visits a house (VisitLot). An animal in a group, or with an order of a played Sim on it, is left alone. PlaStray ends the walk of a stray that was seen at the start and is unseen now, as virtualhome does at the start.
    // The game sends a stray home with Sim.ForcePushPriority, which is High and so above UserDirected: the priority says nothing about a player here, ScPlayerBusy does.
    public static partial class Fixes
    {
        const int kNeedClockSlot = 126240, kPetAllSlot = 126245;  // would (off) / done (on) / errors; 126248 refused, 126249 strays
        const float kPlaRestHours = 6f, kPlaWildRestHours = 1f;  // one placing per animal in this time; a raccoon or deer stays only 1 to 2 hours on a lot (NPCAnimal, StayOnLotLength)
        const int kPlaMax = 512;

        static readonly FieldInfo sNclStart = typeof(CommodityStage).GetField("mStartingTime", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sNclKind = typeof(CommodityStage).GetField("mKind", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sNclGain = typeof(CommodityStage).GetField("mGainRate", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sNclLeast = typeof(CommodityStage).GetField("mMinStageTime", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sNclPace = typeof(Motive).GetField("kHorseExerciseIncreaseGalloping", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly Dictionary<ulong, long> sPlaLast = new Dictionary<ulong, long>();
        static bool sPlaOldRules;  // only the check sets it: the two rules before the repair (strays with a High order refused, 6 hours of rest for everybody)
        const string kPlaSoon = "placed a short time ago", kPlaBusy = "a played Sim has an order on it";
        static Sim sPlaAsked;  // only the check sets it: the animal it asks about
        static string sPlaWhy = "";  // the last refusal of that animal

        static void ApplyNeedClock()
        {
            if (sNclStart == null || sNclKind == null || sNclGain == null || sNclLeast == null || sNclPace == null) { AppliedLog().Add("needclock: the fields of CommodityStage or Motive not found, not patched"); return; }
            Patch(typeof(CommodityStage), "IsComplete", new Type[] { typeof(InteractionInstance) }, typeof(NclStageHook), "CompleteHook", "CompleteOrig");
        }

        public class NclStageHook : CommodityStage
        {
            public bool CompleteHook(InteractionInstance instance) { return CompleteOrig(instance) || NclTimeUp(this, instance); }
            public bool CompleteOrig(InteractionInstance instance) { return false; }  // receives CommodityStage.IsComplete's original header
        }

        // How long the order takes when somebody looks. For a gallop TotalTime counts only the 5 an hour of the order itself, which is 30 hours from -50. What fills the need is
        // Motive.UpdateMotiveWithDecay: 2 more at each update of a galloping horse, and there is at most one a minute. That is 72 minutes from -50.
        static float NclMinutes(CommodityStage stage, CommodityKind kind)
        {
            float total = stage.TotalTime();
            if (kind != CommodityKind.HorseExercise) return total;
            float gain = (float)sNclGain.GetValue(stage), pace = 60f * (float)sNclPace.GetValue(null);
            if (gain <= 0f || pace <= 0f) return total;
            return Math.Max((float)sNclLeast.GetValue(stage), total * gain / (gain + pace));
        }

        // Cheap tests first: this is asked for every Sim with such a stage, about once a minute.
        static bool NclTimeUp(CommodityStage stage, InteractionInstance ii)
        {
            try
            {
                Sim s = ii == null ? null : ii.InstanceActor;
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsPet || s.Autonomy == null || s.Motives == null) return false;
                if (!ii.Autonomous || ii.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return false;
                CommodityKind kind = (CommodityKind)sNclKind.GetValue(stage);
                float total = NclMinutes(stage, kind);
                if (float.IsNaN(total) || float.IsInfinity(total) || total <= 0f) return false;  // an order that does not fill its need: no time to go by
                if (SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)sNclStart.GetValue(stage)) < total) return false;
                if (HouseholdExempt(s) || IsPlayerSim(s) || UfHeld(s) || s.Autonomy.IsSufficientlyOnScreenForHighLODSimulation) return false;
                if (!ShortcutOn("needclock")) { PatchCounters()[kNeedClockSlot]++; return false; }
                float max = s.Motives.GetMax(kind);
                if (s.Motives.GetValue(kind) < max) s.Motives.SetValue(kind, max);
                PatchCounters()[kNeedClockSlot + 1]++;
                PlhLog("needclock: " + s.FullName + " " + ii.GetType().Name + " done after " + (int)total + " sim-min, " + kind);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { PatchCounters()[kNeedClockSlot + 2]++; PlhLog("needclock error " + ex.GetType().Name); return false; }
        }

        // ---- petlonghomeall ----

        static bool PlaWanted(SimDescription d, Lot lot, string via)
        {
            if (via != "visitlot") return d.IsRaccoon || d.IsDeer;
            return !d.IsUnicorn && !d.IsStray && d.Household != null && !d.Household.IsPetHousehold && lot.IsResidentialLot;
        }

        static bool PlaLotOk(Lot lot)
        {
            return lot != Household.ActiveHouseholdLot && HouseboatOk(lot) && lot.BuildableShells.Length == 0
                && lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort && lot.CommercialLotSubType != CommercialLotSubType.kEP10_Diving;
        }

        static bool PlaHidden(Sim sim, Lot lot, Vector3 entry)
        {
            return !sim.HasBeenDestroyed && TownieUnseen(sim, null) && FarFromViewers(lot.Position) && FarFromViewers(entry) && UfGoalUnseen(entry);
        }

        static bool PlaRested(ulong id, long now, string via)
        {
            long last;
            float hours = via == "visitlot" || sPlaOldRules ? kPlaRestHours : kPlaWildRestHours;
            return !sPlaLast.TryGetValue(id, out last) || now < last || now - last >= SimClock.ConvertToTicks(hours, TimeUnit.Hours);
        }

        // null = the animal may be placed. ScPlayerBusy looks through the orders of the whole played family, so it comes last.
        static string PlaWhyNot(Sim sim, Lot lot, Vector3 entry, string via)
        {
            if (!PlaLotOk(lot)) return "this lot is left out";
            if (!PlaRested(sim.ObjectId.Value, SimClock.CurrentTicks, via)) return kPlaSoon;
            if (!PlaHidden(sim, lot, entry)) return sim.HasBeenDestroyed ? "animal gone" : TownieUnseen(sim, null) ? "goal seen" : "animal seen";
            return ScPlayerBusy(sim) ? kPlaBusy : null;
        }

        // " (x,z)": many houses have no name
        static string PlaAt(Vector3 p) { return " (" + (int)p.x + "," + (int)p.z + ")"; }

        static void PlaRefuse(Sim sim, Lot lot, string via, float dist, string why)
        {
            PatchCounters()[kPetAllSlot + 3]++;
            if (sim == sPlaAsked) sPlaWhy = why;
            if (!sim.HasBeenDestroyed && ShortcutOn("petlonghomeall")) PlhLog("petlonghomeall: refused " + sim.FullName + " (" + sim.SimDescription.Species + ") at" + PlaAt(sim.Position) + " to " + lot.Name + PlaAt(lot.Position) + " via " + via + ", " + (int)dist + " m away: " + why);
        }

        // Before EA's Run, in the animal's own task. EA's Run then walks the last metres.
        static void PlaBefore(Sim sim, Lot lot, bool alone, string via, InteractionInstance ii)
        {
            if (sim == null || lot == null || !alone || sim.SimDescription == null || !sim.SimDescription.IsPet) return;
            if (sim.GetSituationOfType<GroupingSituation>() != null) return;  // EA takes the others of the group along (Terrain.GoHereWith), whatever SelectedObjects says
            int[] c = PatchCounters();
            try
            {
                if (lot.IsWorldLot || sim.LotCurrent == lot || !PlaWanted(sim.SimDescription, lot, via)) return;
                if (ii != null && ii.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return;
                float dist = (sim.Position - lot.Position).Length();
                if (dist <= Instantiator.kPetLongHomeMeters || HouseholdExempt(sim) || IsPlayerSim(sim)) return;
                Vector3 entry = lot.EntryPoint(), pos, fwd;
                string why = UfHeld(sim) || sim.Parent != null ? "held, ridden or carried" : PlaWhyNot(sim, lot, entry, via);
                if (why != null) { PlaRefuse(sim, lot, via, dist, why); return; }
                if (!ShortcutOn("petlonghomeall")) { c[kPetAllSlot]++; return; }
                // the search may wait: everything is asked again after it
                if (!SafeSpot(sim, lot, entry, out pos, out fwd, "petlonghome", true)) why = "no safe place";
                else if (!UfGoalUnseen(pos)) why = "goal seen";
                else if (ii != null && sim.HasExitReason(ExitReason.Default)) why = "order cancelled";
                else why = PlaWhyNot(sim, lot, entry, via);
                if (why != null) { PlaRefuse(sim, lot, via, dist, why); return; }
                PlaceSim(sim, pos, fwd, "petlonghomeall " + lot.Name);
                if (sPlaLast.Count >= kPlaMax) sPlaLast.Clear();
                sPlaLast[sim.ObjectId.Value] = SimClock.CurrentTicks;
                c[kPetAllSlot + 1]++;
                PlhLog("petlonghomeall: placed " + sim.FullName + " (" + sim.SimDescription.Species + ") at " + lot.Name + PlaAt(lot.Position) + " via " + via + ", " + (int)dist + " m away");
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { c[kPetAllSlot + 2]++; PlhLog("petlonghomeall error " + ex.GetType().Name); }
        }

        // From the watchdog's pass over the Sims on the way home; TownieUnseen was asked there. A stray without a home walks to some lot only to fade out on it.
        static bool PlaStray(Sim s, InteractionInstance cur)
        {
            if (!(cur is Sim.GoToVirtualHome.GoToVirtualHomeInternal) || !s.SimDescription.IsPet || !s.SimDescription.IsStray) return false;
            if (s.LotHome != null || s.SimDescription.VirtualLotHome != null || HouseholdExempt(s) || UfHeld(s)) return false;
            if (sPlaOldRules && cur.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return false;
            if (ScPlayerBusy(s)) { PatchCounters()[kPetAllSlot + 3]++; return false; }  // a played Sim wants something of it
            if (!ShortcutOn("petlonghomeall")) { PatchCounters()[kPetAllSlot]++; return false; }
            PatchCounters()[kPetAllSlot + 4]++;
            DiagLine("petlonghome: petlonghomeall: stray " + s.FullName + " faded on the way, unseen");  // once per stray, so outside the limit of PlhLog
            s.FadeOut(false, true);
            return true;
        }
    }
}
