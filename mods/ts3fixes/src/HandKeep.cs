using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Things that vanish in the hand, and two small ones (docs/12678), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // Inventory.TryToAdd destroys most things that go to a Sim who is not played, and still answers "added", so that nothing piles up in townspeople's pockets.
    // Four actions give a Sim a thing in this way and then want to use it. They get EA's TryToAddTemporary, which adds it without that; afterwards it goes again.
    //   paperread    the newspaper a townsperson takes out to read. EA's own end of the reading takes it away again.
    //   saleeat      what a customer buys at a bake sale.
    //   jailpockets  a Sim's own things when he leaves jail.
    //   rawpick      raw food, candy and honey that lie about, and the sample for an experiment.
    // All four are recognised where the thing would be destroyed (HkpKind), by the action that gives it. So no action is replaced, and other hooks on them
    // (the bake sale's in PR 2007) work in any order.
    // sculptworth: a request for a sculpture of at least 3000 has its number where the test expects a quality, so any sculpture was taken.
    // springbubbles: the number of a spring's alarm is saved, the alarm is not; the spring believes it still has one.
    public static partial class Fixes
    {
        const int kPpr = 122020;  // papers lost (off) / kept (on) / errors / taken away after a reading that was broken off
        const int kSle = 122030;  // pastries lost (off) / kept (on) / errors / taken away uneaten
        const int kJpk = 122040;  // things lost (off) / given back (on) / errors
        const int kRpk = 122050;  // things lost (off) / kept (on) / errors / samples put back or remains taken away
        const int kSwt = 122060;  // too cheap sculptures taken (off) / refused (on) / errors
        const int kSpb = 122070;  // springs left still (off) / set going (on) / errors

        static readonly Type sJpkRun = typeof(PoliceStation).GetNestedType("GoToJail", kInstAll), sRpkRaw = typeof(Ingredient).Assembly.GetType("Sims3.Gameplay.Objects.FoodObjects.EatRaw", false),
            sRpkBar = typeof(CandyBar).GetNestedType("EatCandyBar", kInstAll), sRpkCandy = typeof(Candy).GetNestedType("EatCandy", kInstAll), sRpkHoney = typeof(Honey).GetNestedType("Drink", kInstAll);
        static readonly FieldInfo sJpkList = sJpkRun == null ? null : sJpkRun.GetField("mInmatesObjects", kInstAll), sPprOurs = typeof(Newspaper).GetField("mFromReadSomethingInInventory", kInstAll),
            sSpbFx = typeof(BubblingSprings).GetField("mBubbleVfx", kInstAll);

        static readonly MethodInfo sSleFlag = typeof(InteractionInstance).GetMethod("LoadFieldAutonomous", kInstAll);  // on his own (true) or as an order (false)

        static void ApplyHandKeep()
        {
            if (sJpkRun == null || sJpkList == null) AppliedLog().Add("jailpockets: not found: PoliceStation+GoToJail or its mInmatesObjects");
            if (sRpkRaw == null || sRpkBar == null || sRpkCandy == null || sRpkHoney == null) AppliedLog().Add("rawpick: not found: one of EatRaw, CandyBar+EatCandyBar, Candy+EatCandy, Honey+Drink");
            if (sPprOurs == null) AppliedLog().Add("paperread: not found: Newspaper.mFromReadSomethingInInventory");
            if (sSleFlag == null) AppliedLog().Add("saleeat: not found: InteractionInstance.LoadFieldAutonomous");
            Patch(typeof(Inventory), "TryToAdd", new Type[] { typeof(IGameObject), typeof(bool) }, typeof(HkpHook), "AddHook", "AddOrig");
            if (sJpkList != null) Patch(sJpkRun, "Cleanup", Type.EmptyTypes, typeof(JpkHook), "EndHook", "EndOrig");
            World.OnWorldLoadFinishedEventHandler += HkpLoaded;
            Patch(typeof(OpportunitiesTestFunctions), "IsSculptureOfType", new Type[] { typeof(IGameObject), typeof(object) }, typeof(SwtHook), "TypeHook", "TypeOrig");
            if (sSpbFx == null) AppliedLog().Add("springbubbles: not found: BubblingSprings.mBubbleVfx");
            else Patch(typeof(BubblingSprings), "OnStartup", Type.EmptyTypes, typeof(SpbHook), "StartHook", "StartOrig");
        }

        // ---- a thing for a Sim who is not played

        // Home: the lot whose thing it is. Table, Place: where it stood, if it stood on something.
        class HkpNote { public int Slot, Idle; public GameObject Thing, Table; public Slot Place; public Sim Who; public Lot Home; public Vector3 Pos, Fwd; }
        static readonly List<HkpNote> sHkp = new List<HkpNote>();  // things in use, never saved
        static AlarmManager sHkpClock;  // where our next look is set
        static Sim sJpkWho;  // whose jail action is being cleaned up

        static bool HkpOn(int slot)
        {
            return slot == kPpr ? ShortcutOn("paperread") : slot == kSle ? ShortcutOn("saleeat") : slot == kJpk ? ShortcutOn("jailpockets") : ShortcutOn("rawpick");
        }

        static bool HkpSample(InteractionInstance i) { return i is HorticultureExperiment || i is GeneSplicingExperiment || i is Herb.HerbalMedicineExperiment || i is Terrarium.RadiationExperiment; }

        // Which of the four gives this Sim this thing (the first counter of its switch), 0 for none.
        static int HkpKind(Sim s, IGameObject o)
        {
            if (ReferenceEquals(s, sJpkWho)) return kJpk;
            // a reset takes the action away first and then the sample from the station
            HkpNote had = HkpFind(o);
            if (had != null && had.Slot == kRpk && ReferenceEquals(had.Who, s)) return kRpk;
            if (s.InteractionQueue == null) return 0;
            InteractionInstance i = s.InteractionQueue.RunningInteraction;
            if (i == null) i = s.InteractionQueue.GetCurrentInteraction();
            if (i == null) return 0;
            if (i is Sim.ReadSomethingInInventory) return o is INewspaper && sPprOurs != null ? kPpr : 0;
            BakeSaleTable.BrowseOrPurchaseFromSim sale = i as BakeSaleTable.BrowseOrPurchaseFromSim;
            if (sale != null) return sale.Table != null && o is PreparedFood ? kSle : 0;
            Type t = i.GetType();
            if (sJpkList != null && t == sJpkRun)
            {
                List<GameObject> his = (List<GameObject>)sJpkList.GetValue(i);
                return his != null && his.Contains(o as GameObject) ? kJpk : 0;
            }
            if (!ReferenceEquals(i.Target, o)) return 0;
            if (t == sRpkRaw || t == sRpkBar || t == sRpkCandy || t == sRpkHoney) return kRpk;
            // later it is a sample of his own that comes back from the station: the game's way
            return HkpSample(i) && !i.StandardEntryCalled ? kRpk : 0;
        }

        static HkpNote HkpFind(IGameObject o)
        {
            foreach (HkpNote n in sHkp) if (ReferenceEquals(n.Thing, o)) return n;
            return null;
        }

        static HkpNote HkpNew(int slot, Sim s, GameObject o)
        {
            HkpNote n = new HkpNote();
            n.Slot = slot; n.Who = s; n.Thing = o;
            if (slot != kRpk) return n;
            n.Pos = o.Position; n.Fwd = o.ForwardVector;
            n.Home = o.GetOwnerLot() ?? o.LotCurrent;
            n.Table = o.Parent as GameObject;
            if (n.Table == null) return n;
            n.Pos.y = n.Table.Position.y;  // for a place on the floor beside it
            foreach (Slot x in n.Table.GetContainmentSlots()) if (ReferenceEquals(n.Table.GetContainedObject(x), o)) { n.Place = x; return n; }
            n.Table = null;
            return n;
        }

        // Null: nothing of ours, the game's way.
        static HkpNote HkpAsk(Inventory bag, IGameObject obj)
        {
            Sim s = bag.Owner as Sim;
            GameObject o = obj as GameObject;
            if (s == null || o == null || !s.IsNPC || obj is INonPurgeableFromNPCInventory) return null;
            int slot = 0;
            try
            {
                slot = HkpKind(s, obj);
                return slot == 0 ? null : HkpFind(o) ?? HkpNew(slot, s, o);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[(slot == 0 ? kPpr : slot) + 2]++; return null; }
        }

        static void HkpDone(HkpNote n, bool kept)
        {
            if (sHkp.Contains(n)) return;  // the sample back from the station, counted when it was picked up
            PatchCounters()[n.Slot + (kept ? 1 : 0)]++;
            if (!kept || n.Slot == kJpk) return;
            sHkp.Add(n);
            // another customer at the table has marked every plate as his too, and a pastry in use cannot be eaten
            if (n.Slot == kSle) for (int i = n.Thing.ActorsUsingMe.Count - 1; i >= 0; i--) n.Thing.RemoveFromUseList(n.Thing.ActorsUsingMe[i]);
            if (n.Slot == kSle) SleEatHere(n.Who);
            HkpWake();
        }

        // Somebody who passes by may buy at a sale in front of a house, but what he does on his own he may not do there as long as nobody has asked him in:
        // he would put the pastry down. As an order he may, outside. The seller's half of the sale hands this on to the eating.
        static void SleEatHere(Sim s)
        {
            Lot lot = s.LotCurrent;
            if (lot == null || !lot.IsResidentialLot || s.IsGreetedOnLot(lot) || s.SimDescription.IsVampire || s.SimDescription.IsRobot) return;
            if (sSleFlag == null) return;
            InteractionInstance half = s.InteractionQueue.RunningInteraction, sale = half == null ? null : half.LinkedInteractionInstance;
            if (sale is BakeSaleTable.BrowseOrPurchaseFromSim) sSleFlag.Invoke(sale, new object[] { false });
        }

        static void HkpWake()
        {
            if (sHkp.Count == 0 || sHkpClock != null && ReferenceEquals(sHkpClock, AlarmManager.Global)) return;
            sHkpClock = AlarmManager.Global;
            sHkpClock.AddAlarm(1f, TimeUnit.Minutes, HkpLook, "ts3fixes things in use", AlarmType.NeverPersisted, null);
        }

        // Once a minute, only while such a thing is in use.
        static void HkpLook()
        {
            sHkpClock = null;
            for (int i = sHkp.Count - 1; i >= 0; i--)
            {
                HkpNote n = sHkp[i];
                bool over = true;
                try { over = HkpOver(n); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[n.Slot + 2]++; }
                if (over) sHkp.Remove(n);
            }
            HkpWake();
        }

        static bool HkpBusy(HkpNote n)
        {
            InteractionQueue q = n.Who.InteractionQueue;
            if (q == null) return false;
            InteractionInstance now = q.RunningInteraction;
            if (now != null && ReferenceEquals(now.Target, n.Thing)) return true;
            foreach (InteractionInstance i in q.InteractionList)
                if (i != null && (ReferenceEquals(i.Target, n.Thing) || n.Slot == kSle && i is BakeSaleTable.BrowseOrPurchaseFromSim || n.Slot == kPpr && i is Sim.ReadSomethingInInventory)) return true;
            return false;
        }

        // True: nothing more to do for it. Two looks in a row without an action that uses it count as the end.
        static bool HkpOver(HkpNote n)
        {
            GameObject o = n.Thing;
            Sim s = n.Who;
            if (o.HasBeenDestroyed) return true;
            bool gone = s.HasBeenDestroyed;
            if (!gone && s.IsSelectable) return true;  // he is played now: what he has is the player's
            if (!gone && HkpBusy(n)) { n.Idle = 0; return false; }
            if (++n.Idle < 2) return false;
            if (o.InInventory)
            {
                ItemComponent c = o.ItemComp;
                if (c == null || c.InventoryParent == null || !ReferenceEquals(c.InventoryParent.Owner, s)) return true;  // somebody else has it
                c.InventoryParent.SetNotInUse(o);
                if (n.Slot == kRpk && n.Home != null && n.Home.Household != null && !(o is Candy)) { HkpBack(n, c.InventoryParent); PatchCounters()[kRpk + 3]++; return true; }  // candy stays in the pocket while it is eaten
                c.InventoryParent.RemoveByForce(o);
            }
            else
            {
                foreach (Sim u in o.ActorsUsingMe) if (!ReferenceEquals(u, s)) return true;
                if (o.Parent is Sim)
                {
                    if (gone || !ReferenceEquals(o.Parent, s) || n.Slot != kPpr) return true;  // the game ends a meal itself
                    if (n.Idle < 10) return false;  // the game puts away what is in the hand before the next action
                    // as Sim.DoReset does it: CarrySystem.ExitCarry waits for the animation, and all alarms of the town would wait with it
                    if (s.CarryStateMachine != null) { s.CarryStateMachine.Dispose(); s.CarryStateMachine = null; }
                    if (o.IsActorUsingMe(s)) o.RemoveFromUseList(s);
                }
                else if (n.Slot == kSle && o.InWorld || n.Slot == kRpk && !(o is CandyBar || o is Candy) && !(o is Ingredient && !o.InWorld)) return true;
            }
            o.UnParent();
            o.Destroy();
            PatchCounters()[n.Slot + 3]++;
            return true;
        }

        // A sample, or food he did not get to eat: where it was, else on free floor near there, else into the family inventory.
        static void HkpBack(HkpNote n, Inventory his)
        {
            GameObject o = n.Thing;
            his.RemoveByForce(o);
            if (o.IsActorUsingMe(n.Who)) o.RemoveFromUseList(n.Who);
            o.SetOpacity(1f, 0f);
            o.SetOwnerLot(n.Home);
            if (n.Table != null && !n.Table.HasBeenDestroyed && n.Table.InWorld && n.Table.GetContainedObject(n.Place) == null)
            {
                o.AddToWorld();
                if (o.ParentToSlot(n.Table, n.Place)) return;
            }
            Vector3 pos = n.Pos, fwd = n.Fwd;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd, 0.35f, GlobalFunctions.FindGoodLocationStrategies.SameLot | GlobalFunctions.FindGoodLocationStrategies.AdjacentRooms
                | GlobalFunctions.FindGoodLocationStrategies.Indoors | GlobalFunctions.FindGoodLocationStrategies.Outdoors, FindGoodLocationBooleans.None))
            {
                Household h = n.Home.Household;
                if (h != null && h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory != null && h.SharedFamilyInventory.Inventory.TryToAdd(o)) return;
                pos = n.Pos; fwd = n.Fwd;
            }
            o.SetPosition(pos);
            o.SetForward(fwd);
            o.AddToWorld();
        }

        // Who has this paper in an action, also while it is in no pocket and no hand.
        static Sim PprReader(Newspaper p)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                InteractionInstance i = s.InteractionQueue == null ? null : s.InteractionQueue.RunningInteraction;
                if (i != null && ReferenceEquals(i.Target, p)) return s;
            }
            return null;
        }

        // A save made in the middle of a reading: the reader goes on with his paper. One that is nowhere and that nobody has goes away.
        static void HkpLoaded(object sender, EventArgs e)
        {
            sHkp.Clear();
            sHkpClock = null;
            if (sPprOurs == null || !ShortcutOn("paperread")) return;
            try
            {
                foreach (Newspaper p in Sims3.Gameplay.Queries.GetObjects<Newspaper>())
                {
                    if (!(bool)sPprOurs.GetValue(p)) continue;
                    Sim s = p.Parent as Sim;
                    if (s == null && p.InInventory && p.ItemComp != null && p.ItemComp.InventoryParent != null) s = p.ItemComp.InventoryParent.Owner as Sim;
                    if (s == null && p.ActorsUsingMe.Count > 0) s = p.ActorsUsingMe[0];
                    bool nowhere = s == null && !p.InWorld && !p.InInventory && p.Parent == null;
                    if (nowhere) s = PprReader(p);
                    if (s != null) { if (!s.IsSelectable) sHkp.Add(HkpNew(kPpr, s, p)); }
                    else if (nowhere) { p.Destroy(); PatchCounters()[kPpr + 3]++; }
                }
                HkpWake();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPpr + 2]++; }
        }

        static long HkpTake(Inventory to, IGameObject obj)
        {
            HkpNote n = HkpAsk(to, obj);
            return n == null ? 0 : SaveHold.Put(n);
        }

        public class HkpHook
        {
            public bool AddHook(IGameObject obj, bool testPurge)
            {
                long h = testPurge ? HkpTake((Inventory)(object)this, obj) : 0;  // EA's step can wait: no type of ours may stand here meanwhile
                if (h == 0) return AddOrig(obj, testPurge);
                try
                {
                    bool keep = HkpOn(SaveHold.Get<HkpNote>(h).Slot), r = AddOrig(obj, !keep);
                    if (r) HkpDone(SaveHold.Get<HkpNote>(h), keep);
                    return r;
                }
                finally { SaveHold.Drop(h); }
            }
            public bool AddOrig(IGameObject obj, bool testPurge) { return false; } // receives Inventory.TryToAdd(IGameObject, bool)
        }

        public class JpkHook
        {
            public void EndHook()
            {
                Sim was = sJpkWho;
                sJpkWho = ((InteractionInstance)(object)this).InstanceActor;
                try { EndOrig(); }
                finally { sJpkWho = was; }
            }
            public void EndOrig() { } // receives PoliceStation.GoToJail.Cleanup
        }

        // ---- sculptworth

        // EA's test has said yes. Its list is material, kind, quality, worth; this request has a number in the third place.
        static bool SwtCheap(IGameObject obj, object customData)
        {
            Pair<Opportunity, Opportunity.OpportunitySharedData.RequiredItem> ask = (Pair<Opportunity, Opportunity.OpportunitySharedData.RequiredItem>)customData;
            string[] list = ask.Second.mTargetInteractionItemData.Split(',');
            int worth;
            if (list.Length < 3 || !int.TryParse(list[2].Trim(), out worth)) return false;
            GameObject piece = (GameObject)obj;
            SimSculptureBase stand = piece as SimSculptureBase;
            if (stand != null && stand.Target != null && stand.Target.SculptureComponent != null) piece = stand.Target;
            return piece.SculptureComponent.Value < worth;
        }

        public class SwtHook
        {
            public static bool TypeHook(IGameObject obj, object customData)
            {
                if (!TypeOrig(obj, customData)) return false;
                int[] c = PatchCounters();
                try
                {
                    if (!SwtCheap(obj, customData)) return true;
                    if (!ShortcutOn("sculptworth")) { c[kSwt]++; return true; }
                    c[kSwt + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSwt + 2]++; return true; }
            }
            public static bool TypeOrig(IGameObject obj, object customData) { return false; } // receives OpportunitiesTestFunctions.IsSculptureOfType
        }

        // ---- springbubbles

        public class SpbHook
        {
            public void StartHook()
            {
                BubblingSprings b = (BubblingSprings)(object)this;
                // runs once for a new spring, which has no number yet, and once after each load
                if (b.mBubblesToggleAlarm != AlarmHandle.kInvalidHandle)
                {
                    if (!ShortcutOn("springbubbles")) PatchCounters()[kSpb]++;
                    else SpbClear(b);
                }
                StartOrig();
            }
            public void StartOrig() { } // receives BubblingSprings.OnStartup
        }

        // The number is only forgotten, not removed: after a load it can be the number of another object's alarm.
        static void SpbClear(BubblingSprings b)
        {
            b.mBubblesToggleAlarm = AlarmHandle.kInvalidHandle;
            PatchCounters()[kSpb + 1]++;
            try
            {
                VisualEffect fx = (VisualEffect)sSpbFx.GetValue(b);  // saved while it bubbled: nothing would ever stop it
                if (fx == null) return;
                sSpbFx.SetValue(b, null);
                fx.Stop();
                fx.Dispose();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSpb + 2]++; }
        }
    }
}
