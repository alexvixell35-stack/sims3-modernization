using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12342: plasma dish, Store grill and wood fire oven, dryer. All ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   plasmadishtrip   [117711-117713] a plasma dish that comes back from a trip or a move is a plasma dish again
    //   storegrillinuse  [117714-117716] the Store grill and wood fire oven count as in use while somebody cooks there
    //   storeplatterleak [117717-117719] the platter these two make only for its food picture goes when the cook order ends
    //   dryerreset       [117720-117722] a dryer whose end was lost to a reset is done after all, also in old saves
    public static partial class Fixes
    {
        const int kFskqDish = 117711, kFskqUse = 117714, kFskqPlate = 117717, kFskqDryer = 117720;
        const BindingFlags kFskqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sFskqGrillCook = typeof(TeppanyakiGrill).GetNestedType("TGCook", kFskqAll);
        static readonly Type sFskqGrillClean = typeof(TeppanyakiGrill).GetNestedType("CleanUpGrill", kFskqAll);
        static readonly Type sFskqOvenCook = typeof(WoodFireOven).GetNestedType("WOBake", kFskqAll);
        static readonly FieldInfo sFskqDrySmc = typeof(Dryer).GetField("mDryerStateMachine", kFskqAll);
        static readonly FieldInfo sFskqDryState = typeof(Dryer).GetField("mCurDryerState", kFskqAll);
        static readonly FieldInfo sFskqDryAlarm = typeof(Dryer).GetField("mRunCycleHandler", kFskqAll);
        static readonly FieldInfo sFskqDrySound = typeof(Dryer).GetField("mRunningSound", kFskqAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool FskqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void FskqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyFoodStore()
        {
            Patch(typeof(CookingProcess), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(FskqImportHook), "Hook", "Orig");

            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            Patch(typeof(TeppanyakiGrill), "get_InUse", Type.EmptyTypes, typeof(FskqGrillUseHook), "Hook", "Orig");
            Patch(typeof(WoodFireOven), "get_InUse", Type.EmptyTypes, typeof(FskqOvenUseHook), "Hook", "Orig");
            FskqPatchNested(sFskqGrillCook, "SpecificTest", new Type[] { typeof(Sim), typeof(TeppanyakiGrill), typeof(bool), tip }, typeof(FskqGrillTestHook));
            FskqPatchNested(sFskqOvenCook, "SpecificTest", new Type[] { typeof(Sim), typeof(WoodFireOven), typeof(bool), tip }, typeof(FskqOvenTestHook));
            FskqPatchNested(sFskqGrillClean, "Test", new Type[] { typeof(Sim), typeof(TeppanyakiGrill), typeof(bool), tip }, typeof(FskqGrillCleanHook));

            if (sFskqGrillCook == null || sFskqOvenCook == null) AppliedLog().Add("storegrillinuse, storeplatterleak: cook order not found, not patched");
            else
            {
                Patch(sFskqGrillCook, "Cleanup", Type.EmptyTypes, typeof(FskqGrillEndHook), "Hook", "Orig");
                Patch(sFskqOvenCook, "Cleanup", Type.EmptyTypes, typeof(FskqOvenEndHook), "Hook", "Orig");
            }

            if (sFskqDrySmc == null || sFskqDryState == null || sFskqDryAlarm == null || sFskqDrySound == null) AppliedLog().Add("dryerreset: a field of Dryer not found, not patched");
            else
            {
                Patch(typeof(Dryer), "DryerFinishedCallback", Type.EmptyTypes, typeof(FskqDryerHook), "Hook", "Orig");
                World.OnWorldLoadFinishedEventHandler += delegate { FskqDryersAfterLoad(); };
            }
        }

        static void FskqPatchNested(Type order, string method, Type[] args, Type hook)
        {
            Type def = order == null ? null : order.GetNestedType("Definition", kFskqAll);
            if (def == null) AppliedLog().Add("storegrillinuse: definition for " + hook.Name + " not found, not patched");
            else Patch(def, method, args, hook, "Hook", "Orig");
        }

        // ---- plasmadishtrip

        // EA's rule for dishes made without cooking (ServingContainer.CreateFinishedFoodFromRecipe): the recipe's first ingredient decides.
        internal static bool FskqPlasma(string firstIngredient) { return firstIngredient == "VampireFruit"; }

        public class FskqImportHook  // `this` is the CookingProcess
        {
            protected bool Hook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool ok = Orig(resKeyTable, objIdTable, reader);
                if (!ok) return ok;
                try
                {
                    CookingProcess cp = (CookingProcess)(object)this;
                    if (!cp.IsVampireFood && cp.Recipe != null && cp.Recipe.Ingredient1 != null && FskqPlasma(cp.Recipe.Ingredient1.Key) && FskqCase("plasmadishtrip", kFskqDish)) cp.IsVampireFood = true;
                }
                catch (Exception e) { FskqError("plasmadishtrip", kFskqDish, e); }
                return ok;
            }
            protected bool Orig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- storegrillinuse

        static Sim sFskqAsks;  // set only while EA's clean test runs: it never waits, so nobody else runs in between

        // Is a Sim other than this one cooking here? EA compares the running order with its definition, which is never the same object.
        internal static bool FskqCooksHere(GameObject o, Type order, Sim except)
        {
            if (o == null || order == null) return false;
            foreach (Sim s in o.ActorsUsingMe)
            {
                if (s == null || object.ReferenceEquals(s, except)) continue;
                InteractionInstance i = s.CurrentInteraction;
                if (i != null && order.IsInstanceOfType(i) && object.ReferenceEquals(i.Target, o)) return true;
            }
            return false;
        }

        static bool FskqBusy(GameObject o, Type order, Sim except)
        {
            try { return FskqCooksHere(o, order, except) && FskqCase("storegrillinuse", kFskqUse); }
            catch (ResetException) { throw; }
            catch (Exception e) { FskqError("storegrillinuse", kFskqUse, e); return false; }
        }

        public class FskqGrillUseHook
        {
            protected bool Hook() { return Orig() || FskqBusy((GameObject)(object)this, sFskqGrillCook, sFskqAsks); }
            protected bool Orig() { return false; }
        }

        public class FskqOvenUseHook
        {
            protected bool Hook() { return Orig() || FskqBusy((GameObject)(object)this, sFskqOvenCook, null); }
            protected bool Orig() { return false; }
        }

        // The cook may line up the cleaning while he cooks: his own use does not count. The test is asked again when the order starts.
        public class FskqGrillCleanHook
        {
            protected bool Hook(Sim a, TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                Sim before = sFskqAsks;
                sFskqAsks = a;
                try { return Orig(a, target, isAutonomous, ref tip); }
                finally { sFskqAsks = before; }
            }
            protected bool Orig(Sim a, TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // EA's cook tests never ask who cooks already. The cook himself may line up the next meal. Asked first: EA's test writes the asked recipe
        // into the grill, also while another one is being cooked there.
        public class FskqGrillTestHook
        {
            protected bool Hook(Sim actor, TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return !FskqBusy(target, sFskqGrillCook, actor) && Orig(actor, target, isAutonomous, ref tip); }
            protected bool Orig(Sim actor, TeppanyakiGrill target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class FskqOvenTestHook
        {
            protected bool Hook(Sim actor, WoodFireOven target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return !FskqBusy(target, sFskqOvenCook, actor) && Orig(actor, target, isAutonomous, ref tip); }
            protected bool Orig(Sim actor, WoodFireOven target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- storeplatterleak

        public class FskqGrillEndHook  // `this` is the cook's order
        {
            protected void Hook() { Orig(); FskqDropPlatter((InteractionInstance)(object)this, sFskqGrillCook); }
            protected void Orig() { }
        }

        public class FskqOvenEndHook
        {
            protected void Hook() { Orig(); FskqDropPlatter((InteractionInstance)(object)this, sFskqOvenCook); }
            protected void Orig() { }
        }

        // EA keeps the food of the first platter in mCookedFood and the served platter in mFoodContainer.
        static void FskqDropPlatter(InteractionInstance order, Type kind)
        {
            try
            {
                GameObject o = order.Target as GameObject;
                if (o == null) return;
                FieldInfo food = o is TeppanyakiGrill ? typeof(TeppanyakiGrill).GetField("mCookedFood", kFskqAll) : typeof(WoodFireOven).GetField("mCookedFood", kFskqAll);
                FieldInfo served = o is TeppanyakiGrill ? typeof(TeppanyakiGrill).GetField("mFoodContainer", kFskqAll) : typeof(WoodFireOven).GetField("mFoodContainer", kFskqAll);
                if (food == null || served == null) return;
                FoodProp picture = food.GetValue(o) as FoodProp;
                if (picture == null || FskqCooksHere(o, kind, order.InstanceActor as Sim)) return;  // another cook's picture: his order takes it away
                ServingContainer plate = FskqPlatterOf(picture);
                // Only a platter nobody holds: still out of the world, where it was made, served to nobody and in no inventory.
                if (plate == null || plate.HasBeenDestroyed || object.ReferenceEquals(plate, served.GetValue(o)) || plate.Parent != null || plate.InInventory || plate.ActorsUsingMe.Count > 0 || plate.PositionOnFloor != Vector3.OutOfWorld) return;
                if (!FskqCase("storeplatterleak", kFskqPlate)) return;
                food.SetValue(o, null);
                plate.Destroy();  // takes its food picture along
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FskqError("storeplatterleak", kFskqPlate, e); }
        }

        // The oven's animation may have taken the picture off its platter: then ask the platters.
        static ServingContainer FskqPlatterOf(FoodProp picture)
        {
            ServingContainer plate = picture.HasBeenDestroyed ? null : picture.Parent as ServingContainer;
            if (plate != null) return plate;
            foreach (ServingContainer p in Sims3.Gameplay.Queries.GetObjects<ServingContainer>())
                if (p != null && object.ReferenceEquals(p.GetContainedFood(), picture)) return p;
            return null;
        }

        // ---- dryerreset

        // Only a task that a reset of the dryer kills (OneShotFunctionDisposeFlag.OnReset) sets "Done" after the drying alarm. EA's washer ends its
        // cycle in DoReset; the dryer has no DoReset, and the one it inherits belongs to every object. So the look is here, at the dryer's own alarm.
        public class FskqDryerHook  // `this` is the dryer
        {
            protected void Hook()
            {
                Orig();
                FskqDryerWatch((Dryer)(object)this);
            }
            protected void Orig() { }
        }

        const float kFskqDryerWait = 30f;  // Sim minutes, our number: the end animation takes seconds

        // The world's alarm without an owner: a reset of the dryer drops every alarm of its own that is not saved (Timer.DeletedOnReset).
        // Never saved: after a load the pass below starts it again.
        static void FskqDryerWatch(Dryer d)
        {
            try
            {
                object run = sFskqDrySmc.GetValue(d);  // each drying has its own: a later one is not ours to end
                AlarmManager.Global.AddAlarm(kFskqDryerWait, TimeUnit.Minutes, delegate { FskqDryerLook(d, run); }, "ts3fixes dryerreset", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FskqError("dryerreset", kFskqDryer, e); }
        }

        // Its alarm is gone, so nothing is left that could end this drying.
        static bool FskqDryerStuck(Dryer d)
        {
            return d != null && !d.HasBeenDestroyed && d.CurDryerState == Dryer.DryerState.Running && (AlarmHandle)sFskqDryAlarm.GetValue(d) == AlarmHandle.kInvalidHandle;
        }

        static void FskqDryerLook(Dryer d, object run)
        {
            try
            {
                if (!FskqDryerStuck(d) || !object.ReferenceEquals(run, sFskqDrySmc.GetValue(d)) || !FskqCase("dryerreset", kFskqDryer)) return;
                sFskqDryState.SetValue(d, Dryer.DryerState.Done);
                ObjectSound sound = sFskqDrySound.GetValue(d) as ObjectSound;
                sFskqDrySound.SetValue(d, null);
                if (sound != null) { sound.Stop(); sound.Dispose(); }
                sFskqDrySmc.SetValue(d, null);
                if (run != null) ((StateMachineClient)run).Dispose();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FskqError("dryerreset", kFskqDryer, e); }
        }

        // Old saves: once after a load, the dryers that are stuck already.
        static void FskqDryersAfterLoad()
        {
            try
            {
                foreach (Dryer d in Sims3.Gameplay.Queries.GetObjects<Dryer>())
                    if (FskqDryerStuck(d)) FskqDryerWatch(d);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { FskqError("dryerreset", kFskqDryer, e); }
        }
    }
}
