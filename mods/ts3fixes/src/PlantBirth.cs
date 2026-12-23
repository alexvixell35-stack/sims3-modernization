using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Plants, home births and the pie contest (docs/12231). Four switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   plantbareripe  [114600-114602] a plant without a bare look bears fruit while the trees are bare; one left empty by it grows again after a load
    //   birthbabyshow  [114603-114605] a home birth that is broken off shows the baby
    //   piefacefresh   [114606-114608] each pie contest starts from the clothes and hair of that day
    //   mushroomrevive [114609-114611] a revived mushroom looks alive at once
    public static partial class Fixes
    {
        const int kPbiBare = 114600, kPbiBaby = 114603, kPbiPie = 114606, kPbiShroom = 114609;
        const BindingFlags kPbiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PbiDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PbiTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PbiDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PbiHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate bool PbiAsk();
        static readonly FieldInfo sPbiLeafless = typeof(Plant).GetField("mLeaflessState", kPbiAll), sPbiDormant = typeof(Plant).GetField("mDormant", kPbiAll),
            sPbiTimer = typeof(HarvestPlant).GetField("mHarvestStateTimeoutAlarm", kPbiAll);
        static readonly MethodInfo sPbiBareAsk = typeof(Plant).GetMethod("HasLeaflessVisualState", kPbiAll, null, Type.EmptyTypes, null);
        // EA's own question: does this plant have a bare look? Only the large trees do. Bound to the plant for each question: the
        // game's Delegate.CreateDelegate throws for an instance method without a target.
        static bool PbiHasBare(Plant p) { return ((PbiAsk)Bind(typeof(PbiAsk), p, sPbiBareAsk))(); }

        static void ApplyPlantBirth()
        {
            if (PbiHave("plantbareripe", sPbiBareAsk, "Plant.HasLeaflessVisualState") && PbiHave("plantbareripe", sPbiLeafless, "Plant.mLeaflessState")
                && PbiHave("plantbareripe", sPbiDormant, "Plant.mDormant") && PbiHave("plantbareripe", sPbiTimer, "HarvestPlant.mHarvestStateTimeoutAlarm"))
            {
                // Not behind its switch: the pass asks for it at each load.
                World.OnWorldLoadFinishedEventHandler -= PbiLoaded;
                World.OnWorldLoadFinishedEventHandler += PbiLoaded;
                if (ShortcutOn("plantbareripe")) Patch(typeof(HarvestPlant), "CreateHarvestables", Type.EmptyTypes, typeof(PbiFruitHook), "FruitHook", "FruitOrig");
            }
            if (ShortcutOn("birthbabyshow"))
            {
                Type one = typeof(Pregnancy).GetNestedType("InternalHaveBabyHome", kPbiAll);
                if (PbiHave("birthbabyshow", one, "Pregnancy.InternalHaveBabyHome")) Patch(one, "Cleanup", Type.EmptyTypes, typeof(PbiOneHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(Pregnancy.HaveBabyHome), "Cleanup", Type.EmptyTypes, typeof(PbiAllHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("piefacefresh"))
            {
                Type eat = typeof(Sims3.Gameplay.Objects.Appliances.Fridge).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.EatingContestStand+ParticipateInContest", false);  // EA's class is internal
                if (PbiHave("piefacefresh", eat, "EatingContestStand.ParticipateInContest")) Patch(eat, "CreatePieFace", Type.EmptyTypes, typeof(PbiPieHook), "PieHook", "PieOrig");
            }
            if (ShortcutOn("mushroomrevive")) Patch(typeof(Plant), "SetAlive", Type.EmptyTypes, typeof(PbiAliveHook), "AliveHook", "AliveOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Fruit although the trees are bare: only for a plant without a bare look, and never while frost holds it dormant.
        internal static bool PbiBears(bool leafless, bool dormant, bool hasBareLook) { return leafless && !dormant && !hasBareLook; }

        // Ripe, alive, nothing on it, no timer that ends the ripe state, no removal under way: nothing moves this plant on. One that has
        // given its whole yield stays as it is: EA's state change would kill it.
        internal static bool PbiIsStuck(bool alive, bool ripe, bool empty, bool timer, bool removing, bool canBear) { return alive && ripe && empty && !timer && !removing && canBear; }

        // The old pie look goes when the Sim can get one, has one, and wears no special outfit whose number would move.
        internal static bool PbiPieStale(bool allowed, int old, bool wearsSpecial, int worn) { return allowed && old >= 0 && !(wearsSpecial && worn >= old); }

        // ---- plantbareripe: cause ----------------------------------------------------------------------------------------

        static int PbiHanging(HarvestPlant p)
        {
            int n = 0;
            foreach (Slot s in p.GetContainmentSlots()) if (p.GetContainedObject(s) != null) n++;
            return n;
        }

        // Money trees and crystal plants have their own CreateHarvestables and never come here.
        public class PbiFruitHook
        {
            public void FruitHook()
            {
                HarvestPlant p = (HarvestPlant)(object)this;
                bool lift = false;
                try { lift = PbiBears((bool)sPbiLeafless.GetValue(p), (bool)sPbiDormant.GetValue(p), PbiHasBare(p)) && PbiTry("plantbareripe", kPbiBare); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPbiBare + 2]++; }
                if (!lift) { FruitOrig(); return; }
                sPbiLeafless.SetValue(p, false);
                try { FruitOrig(); }
                finally { sPbiLeafless.SetValue(p, true); }
                if (PbiHanging(p) > 0) PbiDone(true, kPbiBare);  // none: an omni plant that was never fed
            }
            public void FruitOrig() { }
        }

        // ---- plantbareripe: plants already stuck in a save ---------------------------------------------------------------

        // Money trees are left to moneytreestuck (docs/12200).
        internal static bool PbiStuck(HarvestPlant p)
        {
            if (p == null || p is MoneyTree || p.HasBeenDestroyed || !p.InWorld || p.PlantDef == null || p.LotCurrent == null) return false;
            return PbiIsStuck(p.Alive, p.GrowthState == PlantGrowthState.Harvest, PbiHanging(p) == 0, (AlarmHandle)sPbiTimer.GetValue(p) != AlarmHandle.kInvalidHandle,
                p.HarvestableDeletionInProgress, !p.Barren && p.CanProduceMoreHarvestables());
        }

        // One minute after the load (our number): by then the fruit hangs on its plants again.
        static void PbiLoaded(object sender, EventArgs e)
        {
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, PbiPass, "Ts3Fixes.PlantBareRipe", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPbiBare + 2]++; }
        }

        // DeleteHarvestables is what EA calls when fruit has hung too long, and for the large trees when their leaves fall: back to
        // Mature (mushrooms: Mycelium). Not PostHarvest: that is the end of a harvest, and kills a death flower bush.
        public static void PbiPass()
        {
            try
            {
                foreach (HarvestPlant p in new List<HarvestPlant>(Sims3.Gameplay.Queries.GetObjects<HarvestPlant>()))
                    try
                    {
                        if (!PbiStuck(p) || !PbiTry("plantbareripe", kPbiBare)) continue;
                        p.DeleteHarvestables();
                        PbiDone(p.Alive && p.GrowthState != PlantGrowthState.Harvest, kPbiBare);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPbiBare + 2]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPbiBare + 2]++; }
        }

        // ---- birthbabyshow -----------------------------------------------------------------------------------------------

        static bool PbiHidden(Sim b) { return b != null && !b.HasBeenDestroyed && (!b.InWorld || b.GetHiddenFlags() != HiddenFlags.Nothing); }

        // EA's own two steps: a safe place, then MakeBabyVisible (which also gives back the footprint and a fairy's wings).
        static void PbiShow(Sim b)
        {
            if (b == null || b.HasBeenDestroyed || GameStates.IsWorldShuttingDown || GameStates.IsGameShuttingDown || !PbiTry("birthbabyshow", kPbiBaby)) return;
            if (PbiHidden(b) && b.LotHome != null)
            {
                b.UnParent();
                b.AttemptToPutInSafeLocation(true);
            }
            Pregnancy.MakeBabyVisible(b);
            PbiDone(!PbiHidden(b), kPbiBaby);
        }

        // One baby's own order. It was not shown yet when it is still hidden as the Cleanup begins.
        public class PbiOneHook
        {
            public void CleanupHook()
            {
                Sim b = ((Interaction<Sim, Sim>)(object)this).Target;
                bool hidden = PbiHidden(b);
                try { CleanupOrig(); }
                finally
                {
                    try { if (hidden) PbiShow(b); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPbiBaby + 2]++; }
                }
            }
            public void CleanupOrig() { }
        }

        // The order around them, with the father's of an alien birth: a baby whose own order never got into the queue.
        public class PbiAllHook
        {
            public void CleanupHook()
            {
                Pregnancy.HaveBabyHome h = (Pregnancy.HaveBabyHome)(object)this;
                List<Sim> lost = null;
                try
                {
                    if (h.mNewborns != null) foreach (Sim b in h.mNewborns) if (PbiHidden(b) && !PbiWaiting(h.Actor, b)) (lost ?? (lost = new List<Sim>())).Add(b);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPbiBaby + 2]++; }
                try { CleanupOrig(); }
                finally
                {
                    if (lost != null)
                        foreach (Sim b in lost)
                            try { PbiShow(b); }
                            catch (ResetException) { throw; }
                            catch (Exception) { PatchCounters()[kPbiBaby + 2]++; }
                }
            }
            public void CleanupOrig() { }
        }

        static bool PbiWaiting(Sim parent, Sim baby)
        {
            if (parent == null || parent.InteractionQueue == null) return false;
            foreach (InteractionInstance i in parent.InteractionQueue.InteractionList) if (i != null && i.Target == baby) return true;
            return false;
        }

        // ---- piefacefresh ------------------------------------------------------------------------------------------------

        public class PbiPieHook
        {
            public bool PieHook()
            {
                bool renew = false;
                SimDescription d = null;
                try
                {
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    d = a.SimDescription;
                    renew = PbiPieStale(!d.IsRobot && !d.IsMummy && !d.IsImaginaryFriend && !d.IsVisuallyPregnant, d.GetSpecialOutfitIndexFromKey(ResourceUtils.HashString32("PieFace")),
                        a.CurrentOutfitCategory == OutfitCategories.Special, a.CurrentOutfitIndex) && PbiTry("piefacefresh", kPbiPie);
                    if (renew) d.RemoveSpecialOutfit("PieFace");  // as EA does for the half pipe; the body makes a new one
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPbiPie + 2]++; }
                bool r = PieOrig();
                if (renew) PbiDone(d.GetSpecialOutfitIndexFromKey(ResourceUtils.HashString32("PieFace")) >= 0, kPbiPie);
                return r;
            }
            public bool PieOrig() { return false; }
        }

        // ---- mushroomrevive ----------------------------------------------------------------------------------------------

        public class PbiAliveHook
        {
            public void AliveHook()
            {
                Plant p = (Plant)(object)this;
                bool was = p.Alive;
                PlantGrowthState stage = p.GrowthState;
                AliveOrig();
                try
                {
                    // Another stage: SetGrowthState has set the shape already. Ripe and still ripe: used up, left as EA leaves it.
                    if (was || !p.Alive || p.GrowthState != stage || stage == PlantGrowthState.Harvest || !Plant.IsMushroom(p.Seed) || !PbiTry("mushroomrevive", kPbiShroom)) return;
                    p.SetGeometryState(Plant.kGeoStateNames[(int)stage]);
                    PbiDone(true, kPbiShroom);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPbiShroom + 2]++; }
            }
            public void AliveOrig() { }
        }
    }
}
