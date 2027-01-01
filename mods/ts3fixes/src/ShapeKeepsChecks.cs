using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of ShapeKeeps.cs (docs/12708). "make" puts a woman of our own beside the selected Sim, "clean" takes her away. Test game only, never saved.
    //   shapekeeps   force: another shape than the original one and a real transformation moodlet. look: both shapes with the moodlet and after EA's removal of it.
    //   clawmarks    EA's own shockwave, failed Restoration and failed experiment on a dining chair and a television, in one step. Forced: the break chance, the radius
    //                (the two things only), no trash piles. What broke on the lot is repaired and cleaned in the same step; food stays spoiled.
    //   cageflies    EA's ForceDirty / ForceClean / ForceSemiDirty on a bird cage, then the step after a load with flies left from before.
    //   unbreakable  EA's failed experiment on a television without and with the upgrade, and the question EA's Plumbot action asks.
    //   tubefree     EA's lock and EA's Cleanup of a fairy's repair that did not work, then a repair by magic; the step after a load with the lock
    //                left, once with a Sim who has an order on the tub and once with one who uses it. Forced: her place at the tub, no animation.
    public static partial class Fixes
    {
        delegate void ShkVoid();
        delegate ScienceComponent.OutcomeResult ShkFail(Sim actor, GameObject target, ScienceComponent component, InteractionInstance ii, bool testOnly);
        static readonly List<Sim> sShkSims = new List<Sim>();
        static BuffNames sShkBuff;
        static string sShkSeen;  // the answer of look: it takes the moodlet off, so a second question gets the same answer

        static bool ShkWoman(Sim near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return false;
            Household.NpcHousehold.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s == null) return false;
            sShkSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            Vector3 pos, fwd;
            if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near.Position), out pos, out fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return true;
        }

        static string ShkClean()
        {
            int bad = 0;
            foreach (Sim s in sShkSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sShkSims.Clear();
            return "test Sim taken away, failed " + bad;
        }

        static string ShkVerdict(bool broken, bool good) { return "; verdict: " + (broken ? "BROKEN" : good ? "FIXED" : "WRONG"); }

        static InteractionInstance ShkOrder(InteractionDefinition what, Sims3.Gameplay.Interfaces.IGameObject target, Sim s)
        {
            return what.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // ---- shapekeeps ------------------------------------------------------------------------------------------------------------

        static string ShkShape(SimDescriptionCore.BodyShape b) { return b.Weight.ToString("0.0") + "/" + b.Fit.ToString("0.0"); }
        static string ShkFirst(SimDescription d) { return ShkShape((SimDescriptionCore.BodyShape)sShkFirst.GetValue(d)); }
        static string ShkToday(SimDescription d) { return d.Weight.ToString("0.0") + "/" + d.Fitness.ToString("0.0"); }

        static string ShkForce(Sim she)
        {
            SimDescription d = she.SimDescription;
            sShkSeen = null;
            d.ForceSetBodyShape(0.1f, 0.2f);
            d.SetBodyShape(0.6f, 0.7f);
            string line = "original " + ShkFirst(d) + ", today " + ShkToday(d);
            bool on = false;
            foreach (BuffNames b in new BuffNames[] { BuffNames.FeelingBlue, BuffNames.Greenified, BuffNames.Zombie })
                if (she.BuffManager.AddElement(b, Origin.None) && she.BuffManager.TransformBuffInst != null) { on = true; sShkBuff = b; break; }
            return line + ", moodlet added " + on + (on && d.IsInitialBodyShape() == false ? "" : "; verdict: SETUP");
        }

        static string ShkLook(Sim she)
        {
            if (sShkSeen != null) return sShkSeen;
            SimDescription d = she.SimDescription;
            BuffTransformation.BuffTransformationInstance i = she.BuffManager.TransformBuffInst;
            if (i == null) return "the moodlet is gone; verdict: SETUP";
            if (!i.EffectsApplied) return sShkBuff + " has not changed her yet; verdict: SETUP";
            string first = ShkFirst(d), line = "with the moodlet: original " + first + ", today " + ShkToday(d);
            she.BuffManager.RemoveElement(sShkBuff);
            if (she.BuffManager.HasElement(sShkBuff)) return line + "; it could not be taken off; verdict: SETUP";
            string after = ShkFirst(d), today = ShkToday(d);
            bool same = d.IsInitialBodyShape();
            return sShkSeen = line + "; without it: original " + after + ", today " + today + ", \"has her original shape\" " + same
                + ShkVerdict(first == "0.6/0.7" && after == "0.6/0.7" && same, first == "0.1/0.2" && after == "0.1/0.2" && today == "0.6/0.7" && !same);
        }

        // ---- clawmarks, unbreakable -------------------------------------------------------------------------------------------------

        static readonly FieldInfo sClwTime = typeof(RepairableComponent).GetField("mCanBeBrokenTime", kShkAll);

        static readonly FieldInfo sClwHead = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kShkAll), sClwOrders = typeof(InteractionQueue).GetField("mInteractionList", kShkAll);

        static List<InteractionInstance> ClwList(Sim s) { return (List<InteractionInstance>)sClwOrders.GetValue(s.InteractionQueue); }

        static void ClwOut(Sim s, InteractionInstance i, bool headWas)
        {
            ClwList(s).Remove(i);
            sClwHead.SetValue(s.InteractionQueue, headWas);
        }

        static void ClwReady(GameObject o)
        {
            if (o.Repairable.Broken) o.Repairable.ForceRepaired(null);
            sClwTime.SetValue(o.Repairable, new DateAndTime(0L));  // a repair protects for a day
        }

        static T ClwFind<T>(Lot home, bool scratch) where T : GameObject
        {
            foreach (T o in home.GetObjects<T>())
                if (!o.InUse && o.InWorld && o.Repairable != null && o.Repairable is ScratchableRepairable == scratch) return o;
            return null;
        }

        static bool ClwFail(Sim she, GameObject o)
        {
            ClwReady(o);
            ((ShkFail)Bind(typeof(ShkFail), null, typeof(ScienceComponent).GetMethod("FailureBreak", kShkAll)))(she, o, null, null, false);
            return o.Repairable.Broken;
        }

        static bool ClwBlast(Sim she, GameObject o)
        {
            ClwReady(o);
            she.SetPosition(o.Position);
            InteractionInstance i = ShkOrder(AlienUtils.AlienShockwave.Singleton, she, she);
            ((ShkVoid)Bind(typeof(ShkVoid), i, typeof(AlienUtils.AlienShockwave).GetMethod("ApplyShockwave", kShkAll)))();
            return o.Repairable.Broken;
        }

        static string ClwForce(Sim me, Sim she)
        {
            GameObject chair = ClwFind<ChairDining>(me.LotHome, true), tv = ClwFind<TV>(me.LotHome, false);
            if (chair == null || tv == null) return "dining chair that can be scratched " + (chair != null) + ", television " + (tv != null) + "; verdict: SETUP";
            Type wave = typeof(AlienUtils.AlienShockwave), cast = typeof(MagicWand.CastRestoration);
            FieldInfo chance = wave.GetField("kBreakObjectChance", kShkAll), far = wave.GetField("kShockwaveDistance", kShkAll), piles = cast.GetField("kTrashPilesCreatedOnEpicFail", kShkAll);
            object chanceWas = chance.GetValue(null), farWas = far.GetValue(null), pilesWas = piles.GetValue(null);
            Vector3 pos = she.Position;
            List<GameObject> whole = new List<GameObject>(), clean = new List<GameObject>();
            foreach (GameObject o in me.LotHome.GetObjects<GameObject>())
            {
                if (o.Repairable != null && !o.Repairable.Broken) whole.Add(o);
                if (o.IsCleanable && !o.Cleanable.VisuallyDirty) clean.Add(o);
            }
            InteractionInstance spell = null;
            bool headWas = (bool)sClwHead.GetValue(she.InteractionQueue);
            try
            {
                chance.SetValue(null, 1f);
                far.SetValue(null, 1);
                piles.SetValue(null, 0f);
                bool c1 = ClwBlast(she, chair), t1 = ClwBlast(she, tv);
                she.SetPosition(pos);
                ClwReady(chair);
                ClwReady(tv);
                spell = ShkOrder(MagicWand.CastRestoration.Singleton, Terrain.Singleton, she);
                ClwList(she).Insert(0, spell);  // as while it runs; nothing else runs within this step
                sClwHead.SetValue(she.InteractionQueue, true);
                if (!(she.CurrentInteraction is MagicWand.CastRestoration)) return "the spell is not her current order; verdict: SETUP";
                if (she.LotCurrent != me.LotHome) return "she does not stand on the home lot; verdict: SETUP";
                ((ShkVoid)Bind(typeof(ShkVoid), spell, cast.GetMethod("OnSpellEpicFailure", kShkAll)))();
                bool c2 = chair.Repairable.Broken, t2 = tv.Repairable.Broken;
                ClwOut(she, spell, headWas);
                spell = null;
                bool c3 = ClwFail(she, chair), t3 = ClwFail(she, tv);
                ClwReady(chair);
                chair.Repairable.UpdateBreakage(1000, null);  // what a cat's scratching calls, with certain success
                bool cat = chair.Repairable.Broken, control = t1 && t2 && t3 && cat;
                return "shockwave: chair scratched " + c1 + ", television broken " + t1 + "; failed spell: " + c2 + ", " + t2 + "; failed experiment: " + c3 + ", " + t3 + "; a cat still scratches the chair " + cat
                    + ShkVerdict(control && c1 && c2 && c3, control && !c1 && !c2 && !c3);
            }
            finally
            {
                chance.SetValue(null, chanceWas);
                far.SetValue(null, farWas);
                piles.SetValue(null, pilesWas);
                she.SetPosition(pos);
                if (spell != null) ClwOut(she, spell, headWas);
                foreach (GameObject o in whole) if (!o.HasBeenDestroyed && o.Repairable != null && o.Repairable.Broken) o.Repairable.ForceRepaired(null);
                foreach (GameObject o in clean) if (!o.HasBeenDestroyed && o.Cleanable != null && o.Cleanable.VisuallyDirty) o.Cleanable.ForceClean();
            }
        }

        static string UbrForce(Sim me, Sim she)
        {
            GameObject tv = ClwFind<TV>(me.LotHome, false);
            if (tv == null || tv.Upgradable == null) return "television " + (tv != null) + ", it can be upgraded " + (tv != null && tv.Upgradable != null) + "; verdict: SETUP";
            Upgrade was = tv.Upgradable.CurrentUpgrade;
            try
            {
                tv.Upgradable.CurrentUpgrade = Upgrade.None;
                bool plain = ClwFail(she, tv);
                ClwReady(tv);
                bool plainBot = tv.Repairable.CanBreak();
                tv.Upgradable.CurrentUpgrade = Upgrade.Unbreakable;
                if (!tv.Upgradable.Unbreakable) return "the upgrade was not taken; verdict: SETUP";
                bool solid = ClwFail(she, tv);
                ClwReady(tv);
                bool solidBot = tv.Repairable.CanBreak();
                return "no upgrade: a failed experiment breaks it " + plain + ", a Plumbot may " + plainBot + "; Unbreakable: " + solid + ", " + solidBot + ShkVerdict(plain && plainBot && solid && solidBot, plain && plainBot && !solid && !solidBot);
            }
            finally
            {
                tv.Upgradable.CurrentUpgrade = was;
                if (tv.Repairable.Broken) tv.Repairable.ForceRepaired(null);
            }
        }

        // ---- cageflies ---------------------------------------------------------------------------------------------------------------

        static string CgfForce(Sim me)
        {
            BirdCage b = null;
            foreach (BirdCage x in me.LotHome.GetObjects<BirdCage>()) if (!x.Charred && x.Cleanable != null) { b = x; break; }
            if (b == null) return "no bird cage at home; verdict: SETUP";
            b.StopStinkCloud();
            b.Cleanable.ForceDirty();
            bool dirty = sCgfFlies.GetValue(b) != null;
            b.Cleanable.ForceClean();
            bool clean = sCgfFlies.GetValue(b) != null, isClean = !b.Cleanable.VisuallyDirty;
            b.Cleanable.ForceDirty();
            b.Cleanable.ForceSemiDirty();
            bool half = sCgfFlies.GetValue(b) != null;
            b.Cleanable.ForceClean();
            b.StartStinkCloud();
            ShkLoaded(null, null);
            bool loaded = sCgfFlies.GetValue(b) != null;
            b.Cleanable.ForceDirty();
            ShkLoaded(null, null);
            bool still = sCgfFlies.GetValue(b) != null;
            b.Cleanable.ForceClean();
            b.StopStinkCloud();
            bool control = dirty && isClean && still;
            return "flies when very dirty " + dirty + ", made clean " + isClean + ": flies " + clean + ", half dirty: flies " + half + "; old flies round a clean cage after a load " + loaded + ", round a very dirty one " + still
                + ShkVerdict(control && clean && half && loaded, control && !clean && !half && !loaded);
        }

        // ---- tubefree ----------------------------------------------------------------------------------------------------------------

        static string TbfForce(Sim me, Sim she)
        {
            HotTubBase t = null;
            foreach (HotTubBase x in me.LotHome.GetObjects<HotTubBase>()) if (!x.InUse && x.ReferenceList.Count == 0) { t = x; break; }
            if (t == null)
            {
                string why = "";
                foreach (HotTubBase x in me.LotHome.GetObjects<HotTubBase>()) why += " [in use " + x.InUse + ", held by " + x.ReferenceList.Count + "]";
                return "no free hot tub at home" + why + "; verdict: SETUP";
            }
            InteractionDefinition def = (InteractionDefinition)sTbfRun.GetField("Singleton", kShkAll).GetValue(null);
            try
            {
                if (!t.Repairable.Broken) t.Repairable.BreakObject(null, false);
                bool broken = t.Repairable.Broken;
                InteractionInstance hers = ShkOrder(def, t, she), early = ShkOrder(def, t, she);
                sTbfBegun.SetValue(hers, new Vector3(1f, 0f, 0f));
                t.StartRepairVFX();
                bool busy = (bool)sTbfLock.GetValue(t);
                early.Cleanup();  // a fairy who never got to the tub, while another works on it
                bool other = (bool)sTbfLock.GetValue(t);
                hers.Cleanup();
                t.Repairable.ForceRepaired(null);
                bool repaired = !t.Repairable.Broken, locked = (bool)sTbfLock.GetValue(t);
                t.StartRepairVFX();
                t.ActorsUsingMe.Add(she);
                ShkLoaded(null, null);
                bool worked = (bool)sTbfLock.GetValue(t);
                t.ActorsUsingMe.Remove(she);
                t.AddToReferenceList(she);  // as EA does for every order in a queue
                bool waits = t.ReferenceList.Count != 0 && !t.InUse;
                ShkLoaded(null, null);
                bool loaded = (bool)sTbfLock.GetValue(t), control = broken && busy && other && repaired && worked && waits;
                return "broken " + broken + ", she works on it " + busy + ", another fairy gives up on the way: still hers " + other + "; her repair fails, magic repairs it " + repaired + ": nobody may get in " + locked
                    + "; after a load, one who works on it keeps it " + worked + ", one only has an order on it " + waits + ": nobody may get in " + loaded + ShkVerdict(control && locked && loaded, control && !locked && !loaded);
            }
            finally
            {
                sTbfLock.SetValue(t, false);
                t.ActorsUsingMe.Remove(she);
                t.RemoveFromReferenceList(she);
                if (t.Repairable.Broken) t.Repairable.ForceRepaired(null);
            }
        }

        static object ShkCheck(string sw, string what, int slot)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = CkLive("shapekeeps");  // one entry for the hooks of all five
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += ShkClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome) line += "no selected Sim on its home lot; verdict: SETUP";
                else if (what == "make")
                {
                    ShkClean();
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    bool ok = ShkWoman(me);
                    line += "test Sim ready " + ok + (ok ? "" : "; verdict: SETUP");
                }
                else if (sShkSims.Count == 0) line += "\"make\" comes first; verdict: SETUP";
                else if (sShkSims[0].HasBeenDestroyed) line += "the test Sim is gone; verdict: SETUP";
                else if (what == "look" && slot == kShk) line += ShkLook(sShkSims[0]);
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else line += slot == kShk ? ShkForce(sShkSims[0]) : slot == kClw ? ClwForce(me, sShkSims[0]) : slot == kCgf ? CgfForce(me) : slot == kUbr ? UbrForce(me, sShkSims[0]) : TbfForce(me, sShkSims[0]);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object ShapeKeepsCheck(string what) { return ShkCheck("shapekeeps", what, kShk); }
        public static object ClawMarksCheck(string what) { return ShkCheck("clawmarks", what, kClw); }
        public static object CageFliesCheck(string what) { return ShkCheck("cageflies", what, kCgf); }
        public static object UnbreakableCheck(string what) { return ShkCheck("unbreakable", what, kUbr); }
        public static object TubeFreeCheck(string what) { return ShkCheck("tubefree", what, kTbf); }
    }
}
