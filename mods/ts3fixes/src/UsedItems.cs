using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Rewards;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Used-up inventory items (docs/6500), all ON by default (EA bug fixes). No tuning value changes. [verified, decompiled] each.
    //
    // Inventory.TryToRemove / RemoveByForce only take an object out of the inventory: RemoveInternal puts it back in the scene
    // (it stays at OutOfWorld, not InWorld). A caller that has used the object up must destroy it. These never do, so every use
    // leaves one object that nothing can reach and that is saved with the world.
    //
    // fairydustdestroy (kFairyDustDestroy): FairyDust.FairyDustUseOnSelf / UseOnOther.RunFromInventory. Fix: the jar EA took out is
    //   destroyed after EA's run. Counters [54000] would, [54001] fixed, [54002] errors.
    // fairydustcheck (kFairyDustCheck): both ignore the result of AddElement(FlightOfFelicity), so the jar is used up on a Sim the
    //   moodlet refuses (pregnant, aging up, outfit pending, clothes that cannot change, baby, toddler, a stronger transformation).
    //   "Use on self" has no test at all. Fix: EA's own refusal tests of BuffManager.AddBuff, asked before the jar is used: no menu
    //   entry on self, no row in the picker, no start; a jar taken out although the moodlet was refused goes back.
    //   Counters [54003] would, [54004] fixed, [54005] errors.
    // useditemleak (kUsedItemLeak): the same leak in seven other places: NectarMaker.NectarFinishTask (every ingredient of every
    //   batch), SculptingStation.CreateSculpture.Run (metal: the scrap), FutureTrashPile.CleanWithNanites.Run (the terrarium),
    //   MarineLifeSurfaceSpawner.SurfaceAttack.Run (the food a shark takes), Urnstone.GhostToPlayableGhost (the diploma) and in the
    //   Store SaunaClassic.SteamVeggies.Run (the vegetables) and LemonadeStand.Purchase.Run (the ingredient). Fix: the objects that
    //   were in the inventory before EA's method and are nowhere after it are destroyed.
    //   Counters [54006] would, [54007] fixed, [54008] errors. 54009-54019 spare.
    public static partial class Fixes
    {
        const int kFddqWould = 54000, kFddqFixed = 54001, kFddqErrors = 54002;
        const int kFdcWould = 54003, kFdcFixed = 54004, kFdcErrors = 54005;
        const int kUilWould = 54006, kUilFixed = 54007, kUilErrors = 54008;
        static FieldInfo sUilScrap;  // CreateSculpture.mListOfScrapInUse

        static void ApplyUsedItems()
        {
            const BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
            bool check = ShortcutOn("fairydustcheck");
            if (check || ShortcutOn("fairydustdestroy"))
            {
                Type self = typeof(FairyDust).GetNestedType("FairyDustUseOnSelf", nb), other = typeof(FairyDust).GetNestedType("FairyDustUseOnOther", nb);
                Type def = self != null ? self.GetNestedType("Definition", nb) : null;
                if (def == null || other == null) AppliedLog().Add("fairydustdestroy: not found: FairyDust interactions");
                else
                {
                    Patch(self, "RunFromInventory", Type.EmptyTypes, typeof(FdsHook), "RunHook", "RunOrig");
                    Patch(other, "RunFromInventory", Type.EmptyTypes, typeof(FdoHook), "RunHook", "RunOrig");
                    if (check)
                    {
                        Patch(def, "Test", new Type[] { typeof(Sim), typeof(FairyDust), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FdtHook), "TestHook", "TestOrig");
                        Patch(other, "GetValidFairyDustables", new Type[] { typeof(Sim), typeof(Sim) }, typeof(FdlHook), "ListHook", "ListOrig");
                    }
                }
            }
            if (ShortcutOn("useditemleak"))
            {
                Patch(typeof(NectarMaker), "NectarFinishTask", Type.EmptyTypes, typeof(UilNectarHook), "TaskHook", "TaskOrig");
                Patch(typeof(Urnstone), "GhostToPlayableGhost", new Type[] { typeof(Household), typeof(Vector3) }, typeof(UilGhostHook), "GhostHook", "GhostOrig");
                Patch(typeof(FutureTrashPile).GetNestedType("CleanWithNanites", nb), "Run", Type.EmptyTypes, typeof(UilNaniteHook), "RunHook", "RunOrig");
                Patch(typeof(MarineLifeSurfaceSpawner).GetNestedType("SurfaceAttack", nb), "Run", Type.EmptyTypes, typeof(UilSharkHook), "RunHook", "RunOrig");
                Patch(typeof(SaunaClassic).GetNestedType("SteamVeggies", nb), "Run", Type.EmptyTypes, typeof(UilSaunaHook), "RunHook", "RunOrig");
                Patch(typeof(LemonadeStand).GetNestedType("Purchase", nb), "Run", Type.EmptyTypes, typeof(UilLemonHook), "RunHook", "RunOrig");
                Type sculpt = typeof(SculptingStation).GetNestedType("CreateSculpture", nb);
                sUilScrap = sculpt != null ? sculpt.GetField("mListOfScrapInUse", kInstAll) : null;
                if (sUilScrap == null) AppliedLog().Add("useditemleak: not found: SculptingStation+CreateSculpture.mListOfScrapInUse");
                else Patch(sculpt, "Run", Type.EmptyTypes, typeof(UilSculptHook), "RunHook", "RunOrig");
            }
        }

        // Pure (also used by the check): an object that was in an inventory and now is nowhere.
        internal static bool UilNowhere(bool destroyed, bool inInventory, bool inWorld, bool hasParent) { return !destroyed && !inInventory && !inWorld && !hasParent; }

        static bool UilOrphan(IGameObject o)
        {
            return o != null && UilNowhere(o.HasBeenDestroyed, o.InInventory, o.InWorld, o.Parent != null);
        }

        // The inventory's objects of type T; null when there is nothing to watch. checkInUse false: reserved ones too.
        static List<IGameObject> UilHeld<T>(Inventory inv) where T : class, IGameObject
        {
            try
            {
                List<T> l = inv != null ? inv.FindAll<T>(false) : null;
                if (l == null || l.Count == 0) return null;
                List<IGameObject> r = new List<IGameObject>(l.Count);
                foreach (T o in l) r.Add(o);
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUilErrors]++; return null; }
        }

        static void UilAfter(List<IGameObject> held)
        {
            if (held == null) return;
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("useditemleak");
                foreach (IGameObject o in held)
                {
                    if (!UilOrphan(o)) continue;
                    c[on ? kUilFixed : kUilWould]++;
                    if (on) o.Destroy();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kUilErrors]++; }
        }

        // Would BuffManager.AddBuff refuse Flight of Felicity for this Sim? EA's tests in EA's order, no side effect.
        internal static bool FdcRefuses(Sim s)
        {
            BuffInstance bi;
            if (s == null || s.BuffManager == null || s.SimDescription == null || !BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.FlightOfFelicity, out bi) || bi == null) return false;
            Buff b = bi.mBuff;
            if ((s.SimDescription.GetCASAGSAvailabilityFlags() & b.AvailabilityFlags) == 0) return true;
            if (s.IsEP11Bot)
            {
                bool needed = false;
                foreach (TraitNames t in b.NeededTraitList) if (s.TraitManager.HasElement(t)) { needed = true; break; }
                if (!needed) return true;
            }
            if (s.SimDescription.DeathStyle != SimDescription.DeathType.None && !s.SimDescription.IsGhost) return true;
            if (!b.ShouldAdd(s.BuffManager, MoodAxis.None, int.MaxValue)) return true;
            foreach (BuffInstance has in s.BuffManager.List) if (has.mBuff.ShouldBlock(b)) return true;
            return false;
        }

        // Before EA's run. True: do not start (the moodlet would be refused, the jar stays).
        static bool FdcStop(Sim receiver)
        {
            int[] c = PatchCounters();
            try
            {
                if (!FdcRefuses(receiver)) return false;
                bool on = ShortcutOn("fairydustcheck");
                c[on ? kFdcFixed : kFdcWould]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFdcErrors]++; return false; }
        }

        // After EA's run: the jar EA took out of the inventory.
        static void FddqAfter(Sim user, Sim receiver, List<IGameObject> held)
        {
            if (held == null) return;
            int[] c = PatchCounters();
            try
            {
                bool got = receiver == null || receiver.BuffManager == null || receiver.BuffManager.HasElement(BuffNames.FlightOfFelicity);
                foreach (IGameObject jar in held)
                {
                    if (!UilOrphan(jar)) continue;
                    // the Sim changed during the animation (rare: the test above passed)
                    if (!got && ShortcutOn("fairydustcheck") && user.Inventory != null && user.Inventory.TryToAdd(jar)) { c[kFdcFixed]++; continue; }
                    bool on = ShortcutOn("fairydustdestroy");
                    c[on ? kFddqFixed : kFddqWould]++;
                    if (on) jar.Destroy();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFddqErrors]++; }
        }

        public class FdsHook
        {
            public bool RunHook()
            {
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                if (FdcStop(a)) return false;
                List<IGameObject> held = UilHeld<FairyDust>(a.Inventory);
                bool r = RunOrig();
                FddqAfter(a, a, held);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class FdoHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor, to = i.GetSelectedObject() as Sim;
                if (FdcStop(to)) return false;
                List<IGameObject> held = UilHeld<FairyDust>(a.Inventory);
                bool r = RunOrig();
                FddqAfter(a, to, held);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class FdtHook
        {
            public bool TestHook(Sim a, FairyDust target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !FdcStop(a);
            }
            public bool TestOrig(Sim a, FairyDust target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class FdlHook
        {
            public static List<Sim> ListHook(Sim actor, Sim excludeSim)
            {
                List<Sim> l = ListOrig(actor, excludeSim);
                if (l != null) for (int i = l.Count - 1; i >= 0; i--) if (FdcStop(l[i])) l.RemoveAt(i);
                return l;
            }
            public static List<Sim> ListOrig(Sim actor, Sim excludeSim) { return null; }
        }

        public class UilNectarHook
        {
            public void TaskHook()
            {
                List<IGameObject> held = UilHeld<Ingredient>(((NectarMaker)(object)this).Inventory);
                TaskOrig();
                UilAfter(held);
            }
            public void TaskOrig() { }
        }

        public class UilGhostHook
        {
            public bool GhostHook(Household newHousehold, Vector3 ghostPosition)
            {
                SimDescription d = ((Urnstone)(object)this).DeadSimsDescription;
                List<IGameObject> held = d != null && d.CreatedSim != null ? UilHeld<Diploma>(d.CreatedSim.Inventory) : null;
                bool r = GhostOrig(newHousehold, ghostPosition);
                UilAfter(held);
                return r;
            }
            public bool GhostOrig(Household newHousehold, Vector3 ghostPosition) { return false; }
        }

        public class UilNaniteHook
        {
            public bool RunHook()
            {
                List<IGameObject> held = UilHeld<NaniteTerrarium>(((InteractionInstance)(object)this).InstanceActor.Inventory);
                bool r = RunOrig();
                UilAfter(held);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class UilSharkHook
        {
            public bool RunHook()
            {
                List<IGameObject> held = UilHeld<Ingredient>(((InteractionInstance)(object)this).InstanceActor.Inventory);
                bool r = RunOrig();
                UilAfter(held);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class UilSaunaHook
        {
            public bool RunHook()
            {
                List<IGameObject> held = UilHeld<Ingredient>(((InteractionInstance)(object)this).InstanceActor.Inventory);
                bool r = RunOrig();
                UilAfter(held);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class UilLemonHook
        {
            public bool RunHook()
            {
                List<IGameObject> held = UilHeld<Ingredient>(((LemonadeStand)((InteractionInstance)(object)this).Target).Inventory);
                bool r = RunOrig();
                UilAfter(held);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class UilSculptHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                List<Scrap> used = sUilScrap.GetValue(this) as List<Scrap>;
                if (used == null || used.Count == 0) return r;
                List<IGameObject> held = new List<IGameObject>(used.Count);
                foreach (Scrap s in used) held.Add(s);
                UilAfter(held);
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
