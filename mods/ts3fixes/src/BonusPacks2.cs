using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Traits and rewards that later packs and Store items forget (docs/12354). All ON, EA's own values, read per call.
    // [verified in decompiled C# and IL]
    //  neatcleanpacks       a Neat Sim has fun while cleaning (TraitFunctions.SetFunMotive: no Fun loss, plus TraitTuning.NeatCleaningFun
    //                       per hour). EA calls it through CleanableComponent.ICleaningInteractionDefinition only, and seven later
    //                       cleaning orders do not carry that interface: box stall, beekeeping box, fish bowl, Plumbot oil puddle and the
    //                       Store's teppanyaki grill, deep fryer and ice cream maker. The call goes in BEFORE BeginCommodityUpdates, as at
    //                       the stove: a motive that is already running is not begun again, so after it the grill's Fun loss would stay.
    //                       The change belongs to the running order (InteractionInstance.MotiveDeltas) and is gone with it.
    //  routinerepairshock   Store RoutineMachine.Repair throws StartRepair's answer away and shocks everybody whose repair is not finished.
    //                       With the fix it asks as every other machine does: only a repair that StartRepair fails shocks.
    //  brushmasterdrawing   a Brushmaster paints twice as fast at the easel (Easel.GetTotalPaintTime: / 2); the same at the sketch book and
    //                       the drafting table. Skill and career experience there go by the minute and stay the same per hour.
    // Slots 118111-118140, prefix Bpk. Check: BonusPacks2Checks.cs.
    public static partial class Fixes
    {
        const int kBpkNeat = 118111, kBpkShock = 118114, kBpkDraw = 118117;  // would, +1 done, +2 errors
        const float kBpkBrush = 2f;  // Easel.GetTotalPaintTime: num /= 2f

        // The seven orders. Exactly these types: BoxStallSelfCleaning.CollectFertilizer derives from BoxStall.Clean and is no cleaning.
        static readonly Type[] sBpkClean =
        {
            BpkNested(typeof(BoxStall), "Clean"), BpkNested(typeof(BeekeepingBox), "Clean"), BpkNested(typeof(FishBowlBase), "CleanOut"),
            BpkNested(typeof(ServoBotOilPuddle), "CleanUp"), BpkNested(typeof(TeppanyakiGrill), "CleanUpGrill"),
            BpkNested(typeof(DeepFryerVegas), "CleanUpFryer"), BpkNested(typeof(IceCreamMaker), "CleanOut")
        };

        static Type BpkNested(Type t, string name) { return t.GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic); }

        static bool BpkCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void BpkError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyBonusPacks2()
        {
            foreach (Type t in sBpkClean) if (t == null) { AppliedLog().Add("neatcleanpacks: one of the seven orders not found, that one is left to EA"); break; }
            Patch(typeof(InteractionInstance), "BeginCommodityUpdates", Type.EmptyTypes, typeof(BpkCleanHook), "Hook", "Orig");
            Patch(typeof(RoutineMachine.Repair), "Run", Type.EmptyTypes, typeof(BpkRepairHook), "RunHook", "RunOrig");
            Type[] draw = { typeof(Sim), typeof(float) };
            Patch(typeof(SketchBook), "DoPracticeSketching", draw, typeof(BpkSketchHook), "Hook", "Orig");
            Patch(typeof(DraftingTable.Canvas), "DoResearch", draw, typeof(BpkDraftHook), "Hook", "Orig");
        }

        // ---- neatcleanpacks

        internal static bool BpkIsLateCleaning(Type order)
        {
            for (int i = 0; i < sBpkClean.Length; i++) if ((object)sBpkClean[i] == (object)order) return true;
            return false;
        }

        public abstract class BpkCleanHook : InteractionInstance
        {
            public void Hook()
            {
                if (BpkIsLateCleaning(GetType())) BpkCleanFun(this);
                Orig();
            }
            public void Orig() { }
        }

        static void BpkCleanFun(InteractionInstance order)
        {
            try
            {
                Sim s = order.InstanceActor;
                if (s != null && s.HasTrait(TraitNames.Neat) && BpkCase("neatcleanpacks", kBpkNeat)) TraitFunctions.SetFunMotive(s, order);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BpkError("neatcleanpacks", kBpkNeat, e); }
        }

        // ---- routinerepairshock

        public class BpkRepairHook  // `this` is the order
        {
            protected bool RunHook()
            {
                if (ShortcutOn("routinerepairshock")) return BpkRepair((RoutineMachine.Repair)(object)this);
                RoutineMachine.Repair order = (RoutineMachine.Repair)(object)this;
                bool done = RunOrig();
                // Off: EA shocks for every repair that is not finished, one StartRepair failed or one merely stopped.
                if (!done && order.StandardEntryCalled) PatchCounters()[kBpkShock]++;
                return done;
            }
            protected bool RunOrig() { return false; }
        }

        // The repair with StartRepair's answer kept. A failed one gets this machine's own shock at once, a stopped one just ends.
        static bool BpkRepair(RoutineMachine.Repair order)
        {
            Sim sim = order.Actor;
            RoutineMachine machine = order.Target;
            if (!sim.RouteToSlotAndCheckInUse(machine, Slot.RoutingSlot_0))
            {
                sim.PlayRouteFailure();
                return false;
            }
            RepairableComponent repair = machine.Repairable;
            if (!repair.Broken)
            {
                sim.PlayRouteFailThoughtBalloon(machine.GetThumbnailKey());
                return false;
            }
            order.StandardEntry();
            sim.LookAtManager.DisableLookAts();
            order.EnterStateMachine("routinemachine_store", "EnterFixMachine", "x", "routinemachine");
            bool safe = repair.StartRepair(order);
            order.BeginCommodityUpdates();
            order.AnimateSim("FixMachine");
            bool ended = safe && order.DoLoop(ExitReason.Default);
            order.EndCommodityUpdates(ended);
            repair.StopRepair(sim);  // once: EA calls it a second time after a finished repair, when the times it counts with are already cleared
            bool done = !repair.Broken;
            if (!safe) BpkShock(order, sim, machine);
            else if (!done) PatchCounters()[kBpkShock + 1]++;  // stopped: EA shocks here
            sim.LookAtManager.EnableLookAts();
            order.AnimateSim("ExitFixMachine");
            if (done) machine.StopBrokenVisualEffects();
            order.StandardExit();
            return done;
        }

        static void BpkShock(RoutineMachine.Repair order, Sim sim, RoutineMachine machine)
        {
            if (sim.SimDescription.IsRobot)
            {
                order.AnimateSim("Shocked");
                sim.BuffManager.AddElement(BuffNames.Energized, Origin.FromElectricity);
            }
            else
            {
                BuffSinged.SingeViaInteraction(order, Origin.FromFailedRepair);
                order.AnimateSim("Shocked");
                sim.BuffManager.AddElement(BuffNames.SingedElectricity, Origin.FromFailedRepair);
            }
            FireManager.SimShockedBy(sim, machine);
        }

        // ---- brushmasterdrawing

        // Pure: the minutes of work done in dt minutes.
        internal static float BpkWork(float dt, bool brushmaster) { return brushmaster ? dt * kBpkBrush : dt; }

        static float BpkDraw(Sim s, float dt)
        {
            try
            {
                PaintingSkill skill = s != null && s.SkillManager != null ? s.SkillManager.GetSkill<PaintingSkill>(SkillNames.Painting) : null;
                return skill != null && skill.IsBrushmaster && BpkCase("brushmasterdrawing", kBpkDraw) ? BpkWork(dt, true) : dt;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BpkError("brushmasterdrawing", kBpkDraw, e); return dt; }
        }

        public class BpkSketchHook  // `this` is the sketch book
        {
            internal void Hook(Sim actor, float dt) { Orig(actor, BpkDraw(actor, dt)); }
            internal void Orig(Sim actor, float dt) { }
        }

        public class BpkDraftHook  // `this` is the draft
        {
            internal void Hook(Sim actor, float dt) { Orig(actor, BpkDraw(actor, dt)); }
            internal void Orig(Sim actor, float dt) { }
        }
    }
}
