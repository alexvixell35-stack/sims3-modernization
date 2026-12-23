using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Three fixes for code that forgets which food motive a vampire has (docs/6601), each behind its own switch, all ON by default
    // (EA bug fixes). A vampire that is young adult or older has VampireThirst and no Hunger motive; a vampire teen or child has
    // Hunger. No tuning value changes, every Sim (docs/1024). [verified, decompiled] each.
    //
    // vampthirstchecks (kVampThirstChecks): five places test the hunger moodlets or the Hunger value only. Jail never feeds an adult
    //   vampire (EA's plasma branch cannot run); a thirsty vampire puts down the plasma meal it cooked and takes no serving of it;
    //   the portrait colour never shows thirst; an idle vampire is not let home for thirst. Counters [55020] would, [55021] fixed,
    //   [55022] errors.
    // vampmotivefill (kVampMotiveFill): EA fills Hunger for a Sim that has no such motive (Power Nap, experimental drugs, the
    //   Teppanyaki grill, NPC top-ups, guests), and a vampire child or teen gets no hunger from a picnic serving. Fix: the motive the
    //   Sim has. Counters [55023] would, [55024] fixed, [55025] errors.
    // teenstarvedeath (kTeenStarveDeath): a starving vampire teen dies of Thirst, which only an adult vampire can have. Fix: Starve.
    //   Counters [55026] would, [55027] fixed, [55028] errors. 55029-55039 spare.
    public static partial class Fixes
    {
        const int kVtcWould = 55020, kVtcFixed = 55021, kVtcErrors = 55022;
        const int kVmfWould = 55023, kVmfFixed = 55024, kVmfErrors = 55025;
        const int kTsdqWould = 55026, kTsdqFixed = 55027, kTsdqErrors = 55028;
        static readonly FieldInfo sVmfSim = typeof(Motives).GetField("mSim", kInstAll);
        static readonly FieldInfo sVmfUnits = typeof(ServingContainerSingle).GetField("FoodUnitsLeft", kInstAll);
        static readonly FieldInfo sVtcBad = typeof(MoodManager).GetField("kSkewerColorForMotiveDistress", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sVtcBadAlpha = typeof(MoodManager).GetField("kSkewerAlphaForMotiveDistress", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sVtcPoor = typeof(MoodManager).GetField("kSkewerColorForMotiveProblems", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sVtcPoorAlpha = typeof(MoodManager).GetField("kSkewerAlphaForMotiveProblems", BindingFlags.Static | BindingFlags.NonPublic);

        static void ApplyVampMotives()
        {
            if (ShortcutOn("vampthirstchecks"))
            {
                Type jail = typeof(PoliceStation).GetNestedType("GoToJail", BindingFlags.Public | BindingFlags.NonPublic);
                if (jail == null) AppliedLog().Add("vampthirstchecks: not found: PoliceStation+GoToJail");
                else Patch(jail, "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(VtcJailHook), "LoopHook", "LoopOrig");
                Patch(typeof(ServingContainerSingle), "PushFollowUpEatOrPutDownAfterFinishedPreparation", new Type[] { typeof(Sim) }, typeof(VtcSingleHook), "PushHook", "PushOrig");
                Patch(typeof(ServingContainerGroup), "TryPushGrabAServingIfSimHungry", new Type[] { typeof(Sim) }, typeof(VtcGroupHook), "GrabHook", "GrabOrig");
                Patch(typeof(Lot), "SelectableSimsCanGoHomeAutonomously", new Type[] { typeof(Sim) }, typeof(VtcHomeHook), "HomeHook", "HomeOrig");
                if (sVtcBad == null || sVtcBadAlpha == null || sVtcPoor == null || sVtcPoorAlpha == null) AppliedLog().Add("vampthirstchecks: not found: MoodManager.kSkewer...ForMotive...");
                else Patch(typeof(MoodManager), "GetMotiveSingleColor", new Type[] { typeof(Vector3).MakeByRefType(), typeof(float).MakeByRefType() }, typeof(VtcColorHook), "ColorHook", "ColorOrig");
            }
            if (ShortcutOn("vampmotivefill"))
            {
                Patch(typeof(Motives), "SetMax", new Type[] { typeof(CommodityKind) }, typeof(VmfMaxHook), "MaxHook", "MaxOrig");
                if (sVmfSim == null) AppliedLog().Add("vampmotivefill: not found: Motives.mSim");
                else Patch(typeof(Motives), "ForceSetMax", new Type[] { typeof(CommodityKind) }, typeof(VmfForceHook), "ForceHook", "ForceOrig");
                Patch(typeof(VisitSituation), "Create", new Type[] { typeof(Sim), typeof(Lot) }, typeof(VmfVisitHook), "CreateHook", "CreateOrig");
                if (sVmfUnits == null) AppliedLog().Add("vampmotivefill: not found: ServingContainerSingle.FoodUnitsLeft");
                else Patch(typeof(ServingContainerSingle), "DecrementFoodUnitsAndSatisfyHunger", new Type[] { typeof(Sim) }, typeof(VmfEatHook), "EatHook", "EatOrig");
            }
            if (ShortcutOn("teenstarvedeath"))
                Patch(typeof(Sim), "Kill", new Type[] { typeof(SimDescription.DeathType), typeof(GameObject), typeof(bool) }, typeof(TsdqHook), "KillHook", "KillOrig");
        }

        // The Sim lives on plasma: a vampire that is young adult or older. EA's own test for the VampireThirst motive.
        static bool VmtThirster(Sim s)
        {
            SimDescription d = s != null ? s.SimDescription : null;
            return d != null && d.IsVampire && d.YoungAdultOrAbove;
        }

        static bool VmtThirsty(Sim s) { return VmtThirster(s) && s.BuffManager.HasAnyElement(BuffNames.Thirsty, BuffNames.VeryThirsty, BuffNames.MadlyThirsty); }

        // Pure (also used by the check): the wrong death. EA asks for Thirst for any vampire; only an adult one has that motive.
        internal static bool TsdqWrong(bool thirst, bool vampire, bool adult, bool hungerAtMin) { return thirst && vampire && !adult && hungerAtMin; }

        // Counts one case; true = the switch is on and the caller acts.
        static bool VmtAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        public class VtcJailHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (!VmtThirster(s) || !s.BuffManager.HasElement(BuffNames.MadlyThirsty) || !VmtAct("vampthirstchecks", kVtcWould)) return;
                    s.Motives.SetMax(CommodityKind.VampireThirst);  // EA's starving branch, with the vampire's moodlet
                    s.BuffManager.RemoveElement(BuffNames.MadlyThirsty);
                    s.BuffManager.AddElement(BuffNames.Nauseous, Origin.FromJailPlasma);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVtcErrors]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        public class VtcSingleHook
        {
            public void PushHook(Sim sim)
            {
                try
                {
                    ServingContainerSingle f = (ServingContainerSingle)(object)this;
                    if (f.IsVampireFood && VmtThirsty(sim) && !sim.HasExitReason(ExitReason.Canceled) && f.CookingProcess.Destination != Recipe.MealDestination.SurfaceOnly
                        && f.CookingProcess.FoodState != FoodCookState.Burnt && VmtAct("vampthirstchecks", kVtcWould))
                    {
                        // EA's two branches for a hungry Sim
                        sim.InteractionQueue.PushAsContinuation(f.Parent == sim ? EatHeldFood.Singleton : Eat.Singleton, f, false);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVtcErrors]++; }
                PushOrig(sim);
            }
            public void PushOrig(Sim sim) { }
        }

        public class VtcGroupHook
        {
            public void GrabHook(Sim simToPushOn)
            {
                GrabOrig(simToPushOn);
                try
                {
                    ServingContainerGroup g = (ServingContainerGroup)(object)this;
                    if (g.CookingProcess == null || !g.CookingProcess.IsVampireFood || !VmtThirsty(simToPushOn) || !g.HasFoodLeft()
                        || g.CookingProcess.FoodState == FoodCookState.Burnt || !VmtAct("vampthirstchecks", kVtcWould)) return;
                    simToPushOn.InteractionQueue.PushAsContinuation(ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton, g, false);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVtcErrors]++; }
            }
            public void GrabOrig(Sim simToPushOn) { }
        }

        public class VtcHomeHook
        {
            // An idle Sim may go home by itself after EA's short wait when a motive is low. EA reads Hunger, 0 for a vampire.
            public bool HomeHook(Sim sim)
            {
                if (HomeOrig(sim)) return true;
                try
                {
                    return VmtThirster(sim) && sim.Motives.HasMotive(CommodityKind.VampireThirst)
                        && sim.Motives.GetValue(CommodityKind.VampireThirst) < Sims3.Gameplay.Autonomy.Autonomy.HungerThresholdForGoingHome
                        && SimClock.ElapsedTime(TimeUnit.Hours) - sim.TimeOfLastUserDirectedAction >= Lot.kTimeToWaitForInstructionsWhenInNegativeMood
                        && VmtAct("vampthirstchecks", kVtcWould);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVtcErrors]++; }
                return false;
            }
            public bool HomeOrig(Sim sim) { return false; }
        }

        public class VtcColorHook
        {
            public bool ColorHook(ref Vector3 motiveColor, ref float motiveAlpha)
            {
                try
                {
                    Sim s = ((MoodManager)(object)this).Actor;
                    bool bad = VmtThirster(s) && s.BuffManager.HasElement(BuffNames.MadlyThirsty);
                    if (bad || (VmtThirster(s) && s.BuffManager.HasElement(BuffNames.VeryThirsty)))
                    {
                        // EA's order: any distress first, then any problem
                        Vector3 had = motiveColor; float hadAlpha = motiveAlpha;
                        bool found = ColorOrig(ref motiveColor, ref motiveAlpha);
                        float[] k = (float[])(bad ? sVtcBad : sVtcPoor).GetValue(null);
                        if (found && (!bad || (motiveColor.x == k[0] && motiveColor.y == k[1] && motiveColor.z == k[2]))) return true;
                        if (!VmtAct("vampthirstchecks", kVtcWould)) return found;
                        motiveColor = new Vector3(k[0], k[1], k[2]);
                        motiveAlpha = (float)(bad ? sVtcBadAlpha : sVtcPoorAlpha).GetValue(null);
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVtcErrors]++; }
                return ColorOrig(ref motiveColor, ref motiveAlpha);
            }
            public bool ColorOrig(ref Vector3 motiveColor, ref float motiveAlpha) { return false; }
        }

        // Hunger asked for, but this Sim lives on VampireThirst.
        static bool VmfOther(Motives m, CommodityKind commodity)
        {
            return commodity == CommodityKind.Hunger && !m.HasMotive(CommodityKind.Hunger) && m.HasMotive(CommodityKind.VampireThirst);
        }

        public class VmfMaxHook
        {
            public void MaxHook(CommodityKind commodity)
            {
                if (VmfOther((Motives)(object)this, commodity) && VmtAct("vampmotivefill", kVmfWould)) commodity = CommodityKind.VampireThirst;
                MaxOrig(commodity);
            }
            public void MaxOrig(CommodityKind commodity) { }
        }

        public class VmfForceHook
        {
            // NPCs only: all of EA's NPC top-ups use this method; its one other Hunger caller is Pemmican, which is no vampire food.
            public void ForceHook(CommodityKind commodity)
            {
                if (VmfOther((Motives)(object)this, commodity))
                {
                    Sim s = sVmfSim.GetValue(this) as Sim;
                    if (s != null && !s.IsSelectable && VmtAct("vampmotivefill", kVmfWould)) commodity = CommodityKind.VampireThirst;
                }
                ForceOrig(commodity);
            }
            public void ForceOrig(CommodityKind commodity) { }
        }

        public class VmfVisitHook
        {
            // EA's constructor sets Hunger to 100 for an NPC guest. Only a new visit gets here with another situation than before.
            public static VisitSituation CreateHook(Sim guest, Lot lot)
            {
                bool thirster = false;
                VisitSituation old = null;
                try
                {
                    thirster = VmtThirster(guest) && guest.IsNPC;
                    if (thirster) old = VisitSituation.FindVisitSituationInvolvingGuest(guest);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmfErrors]++; thirster = false; }
                VisitSituation v = CreateOrig(guest, lot);
                try
                {
                    if (thirster && v != null && v != old && VmfOther(guest.Motives, CommodityKind.Hunger) && VmtAct("vampmotivefill", kVmfWould))
                        guest.Motives.SetValue(CommodityKind.VampireThirst, 100f);  // EA's own number for Hunger
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmfErrors]++; }
                return v;
            }
            public static VisitSituation CreateOrig(Sim guest, Lot lot) { return null; }
        }

        public class VmfEatHook
        {
            // EA gives no hunger to any vampire; a child or teen vampire still has Hunger. EA's own sum.
            public void EatHook(Sim sim)
            {
                EatOrig(sim);
                try
                {
                    if (!sim.SimDescription.IsVampire || VmtThirster(sim) || !sim.Motives.HasMotive(CommodityKind.Hunger) || !VmtAct("vampmotivefill", kVmfWould)) return;
                    float value = sim.Motives.GetValue(CommodityKind.Hunger), max = sim.Motives.GetMax(CommodityKind.Hunger);
                    sim.Motives.ChangeValue(CommodityKind.Hunger, (max - value) / ((int)sVmfUnits.GetValue(this) + 1));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmfErrors]++; }
            }
            public void EatOrig(Sim sim) { }
        }

        public class TsdqHook
        {
            public bool KillHook(SimDescription.DeathType deathType, GameObject target, bool playDeathAnim)
            {
                if (deathType == SimDescription.DeathType.Thirst)
                    try
                    {
                        Sim s = (Sim)(object)this;
                        Motives m = s.Motives;
                        if (TsdqWrong(true, s.SimDescription.IsVampire, s.SimDescription.YoungAdultOrAbove,
                                m.HasMotive(CommodityKind.Hunger) && m.GetValue(CommodityKind.Hunger) <= m.GetMin(CommodityKind.Hunger))
                            && VmtAct("teenstarvedeath", kTsdqWould)) deathType = SimDescription.DeathType.Starve;
                        AppDomain.CurrentDomain.SetData("ts3fixes.teenstarvedeath.asked", deathType.ToString());  // read by the forced repro
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTsdqErrors]++; }
                return KillOrig(deathType, target, playDeathAnim);
            }
            public bool KillOrig(SimDescription.DeathType deathType, GameObject target, bool playDeathAnim) { return false; }
        }
    }
}
