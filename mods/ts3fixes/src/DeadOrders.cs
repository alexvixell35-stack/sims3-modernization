using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Orders the player gives that vanish or can't work (docs/12669). Five switches, all ON by default (EA bugs). No tuning change, nothing new in a save, all Sims.
    //
    // giftwho: Give Gift on an inventory item lists everybody of child age or older the Sim knows, pets and service Sims at work too. EA's row for this social
    //   allows people only, and its own test for it refuses service Sims at work. Sim.GiveGift.Test() always says yes, so nothing stops the order later. Here the
    //   list asks these two rules. The other limits of the normal social menu (liking, who gives, the lot) stay out: those gifts can start from the item today.
    // tubequeue: TubeElevator.GotoFloor asks at the start of the ride whether another ride is ordered, but finds itself, and any other order behind it then
    //   ends the ride. Here only another floor order counts, as meant.
    // sprayhuman: the mosquito spray lists everybody on the lot, but the second half, which the sprayed Sim does, has rules of its own (EA's tuning): people only,
    //   and on a home lot that is not theirs only indoors. For the others nothing is sprayed. Here the list asks EA's test of that half.
    // wallmailreturn: a wall mailbox has no door for a Sim who doesn't live there. Returning a stolen item then ends at once. The donation beside it takes any door.
    // floorservo: a Plumbot walks to what the servo juice stands on. On the floor that is nothing. Here it picks the juice up first, then EA's order for a juice in
    //   the inventory goes on.
    public static partial class Fixes
    {
        const int kGwh = 121640, kTbq = 121650, kSph = 121660, kWmr = 121670, kFsv = 121680;  // each: would (off) / done (on) / errors
        const BindingFlags kDodAll = BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sTbqDef = DodDefinition(typeof(TubeElevator), "GotoFloor"), sSphDef = DodDefinition(typeof(MosquitoRepellent), "SpraySim"),
            sSphHalf = DodNested(typeof(MosquitoRepellent), "SpraySocialB", "SpraySocialBDefinition"),
            sWmrRun = typeof(Mailbox).GetNestedType("ReturnStolenItem", kDodAll);

        static Type DodDefinition(Type owner, string order) { return DodNested(owner, order, "Definition"); }

        static Type DodNested(Type owner, string outer, string inner)
        {
            Type t = owner.GetNestedType(outer, kDodAll);
            return t == null ? null : t.GetNestedType(inner, kDodAll);
        }

        static void ApplyDeadOrders()
        {
            // a type that is not found: Patch logs it and goes on
            Patch(typeof(Sim.GiveGiftObjectVersion.Definition), "GetSimsCanGiveGiftTo", typeof(GwhHook), "ListHook", "ListOrig");
            Patch(typeof(Sim.GiveGiftObjectVersion.Definition), "DoesSimExistCanGiveGiftTo", typeof(GwhExistHook), "ExistHook", "ExistOrig");
            Patch(sTbqDef, "Test", new Type[] { typeof(Sim), typeof(TubeElevator), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(TbqHook), "TestHook", "TestOrig");
            Patch(sSphDef, "Test", new Type[] { typeof(Sim), typeof(MosquitoRepellent), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(SphTestHook), "TestHook", "TestOrig");
            Patch(sSphDef, "PopulatePieMenuPicker", typeof(SphPickHook), "PickHook", "PickOrig");
            Patch(sWmrRun, "Run", Type.EmptyTypes, typeof(WmrHook), "RunHook", "RunOrig");  // the door itself: PrivateEyeCase.cs, PeMailboxHook
            Patch(typeof(FutureBar.FutureBarGlass.DrinkServoJuice), "RunCommon", Type.EmptyTypes, typeof(FsvHook), "RunHook", "RunOrig");
        }

        // ---- giftwho ----
        // What makes this gift impossible or unwanted by EA for the one who gets it: age and species of the social's row, and a service Sim at work.
        static bool GwhAllowed(Sim to)
        {
            if (SocialComponent.IsInServicePreventingSocialization(to)) return false;  // as in EA's GiveGiftProceduralTest
            ActionData row = ActionData.Get("Give Gift");
            return row == null || (to.SimDescription.GetCASAGSAvailabilityFlags() & row.TargetAgeSpeciesAllowed) != 0;  // as in SocialInteractionA.Definition.Test
        }

        static bool DodPasses(InteractionDefinition d, Sim actor, GameObject target)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, target), actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback why = null;
            return InteractionDefinitionUtilities.IsPass(d.Test(ref p, ref why));
        }

        static int GwhRefused(List<Sim> list, bool drop)
        {
            int n = 0;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (GwhAllowed(list[i])) continue;
                n++;
                if (drop) list.RemoveAt(i);
            }
            return n;
        }

        public class GwhHook
        {
            public static List<Sim> ListHook(Sim giftGiver, GameObject gift)
            {
                List<Sim> list = ListOrig(giftGiver, gift);
                try
                {
                    bool on = ShortcutOn("giftwho");
                    int n = GwhRefused(list, on);
                    PatchCounters()[on ? kGwh + 1 : kGwh] += n;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGwh + 2]++; }
                return list;
            }
            public static List<Sim> ListOrig(Sim giftGiver, GameObject gift) { return null; } // receives Sim.GiveGiftObjectVersion.Definition.GetSimsCanGiveGiftTo
        }

        public class GwhExistHook
        {
            public static bool ExistHook(Sim giftGiver, GameObject gift)
            {
                if (!ExistOrig(giftGiver, gift)) return false;
                if (!ShortcutOn("giftwho")) return true;
                try
                {
                    List<Sim> list = GwhHook.ListOrig(giftGiver, gift);
                    if (list == null) return true;  // the list itself is not hooked
                    for (int i = 0; i < list.Count; i++) if (GwhAllowed(list[i])) return true;
                    return false;  // EA then shows the greyed entry "nobody to give it to"
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGwh + 2]++; }
                return true;
            }
            public static bool ExistOrig(Sim giftGiver, GameObject gift) { return false; } // receives Sim.GiveGiftObjectVersion.Definition.DoesSimExistCanGiveGiftTo
        }

        // ---- tubequeue ----
        // EA said no. True: this ride is in the queue itself and no other floor order is, so only an order of another kind was in the way.
        static bool TbqKeep(Sim s, object ride)
        {
            bool mine = false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null || i.InteractionDefinition == null || i.InteractionDefinition.GetType() != sTbqDef) continue;
                if (!ReferenceEquals(i.InteractionDefinition, ride)) return false;
                mine = true;
            }
            return mine;
        }

        public class TbqHook
        {
            public bool TestHook(Sim a, TubeElevator target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                try
                {
                    if (!TbqKeep(a, this)) return false;
                    bool on = ShortcutOn("tubequeue");
                    PatchCounters()[on ? kTbq + 1 : kTbq]++;
                    return on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTbq + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, TubeElevator target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives TubeElevator.GotoFloor.Definition.Test
        }

        // ---- sprayhuman ----
        static InteractionDefinition sSphSecond;

        // EA's own test of the half the sprayed Sim does; its queue asks the same one before anything is sprayed.
        static bool SphCan(Sim sprayer, Sim s)
        {
            if (sSphSecond == null) sSphSecond = (InteractionDefinition)Activator.CreateInstance(sSphHalf, new object[] { "" });
            return DodPasses(sSphSecond, s, sprayer);
        }

        static bool SphSomebody(Sim a)
        {
            foreach (Sim s in a.LotCurrent.GetSims()) if (s != a && !s.SimDescription.ToddlerOrBelow && SphCan(a, s)) return true;
            return false;
        }

        static int SphRefused(Sim sprayer, List<ObjectPicker.TabInfo> tabs, bool drop)
        {
            int n = 0;
            foreach (ObjectPicker.TabInfo tab in tabs)
                for (int i = tab.RowInfo.Count - 1; i >= 0; i--)
                {
                    Sim s = tab.RowInfo[i].Item as Sim;
                    if (s == null || SphCan(sprayer, s)) continue;
                    n++;
                    if (drop) tab.RowInfo.RemoveAt(i);
                }
            return n;
        }

        public class SphTestHook
        {
            public bool TestHook(Sim a, MosquitoRepellent target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    if (!ShortcutOn("sprayhuman") || SphSomebody(a)) return true;
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(MosquitoRepellent.LocalizeString(a.IsFemale, "NoValidSimsOnLot"));  // as EA with nobody there
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSph + 2]++; }
                return true;
            }
            public bool TestOrig(Sim a, MosquitoRepellent target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives MosquitoRepellent.SpraySim.Definition.Test
        }

        public class SphPickHook
        {
            public void PickHook(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                PickOrig(ref parameters, out listObjs, out headers, out NumSelectableRows);
                try
                {
                    bool on = ShortcutOn("sprayhuman");
                    int n = SphRefused((Sim)parameters.Actor, listObjs, on);
                    PatchCounters()[on ? kSph + 1 : kSph] += n;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSph + 2]++; }
            }
            public void PickOrig(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int NumSelectableRows)
            {
                listObjs = null; headers = null; NumSelectableRows = 0; // receives MosquitoRepellent.SpraySim.Definition.PopulatePieMenuPicker
            }
        }

        // ---- wallmailreturn ----
        static Sim sWmrSim;  // set only while EA's Run asks for the door, its first step; nothing waits in between

        public class WmrHook
        {
            public bool RunHook()
            {
                Interaction<Sim, Mailbox> i = (Interaction<Sim, Mailbox>)(object)this;
                sWmrSim = i.Target is MailboxWall ? i.Actor : null;  // DoorHook takes it back
                return RunOrig();
            }
            // PeMailboxHook asks this when EA found no door for that Sim.
            public static MailboxDoor AnyDoor(MailboxWall box)
            {
                bool on = ShortcutOn("wallmailreturn");
                PatchCounters()[on ? kWmr + 1 : kWmr]++;
                return on && box != null ? box.GetAnyDoor() : null;
            }
            public bool RunOrig() { return false; } // receives Mailbox.ReturnStolenItem.Run
        }

        // ---- floorservo ----
        // EA's steps after its walk; PickUp walks to a thing on the floor by itself.
        static bool FsvTake(Sim bot, FutureBar.FutureBarGlass juice)
        {
            if (!CarrySystem.PickUp(bot, juice)) return false;
            bool kept = bot.Inventory.TryToAdd(juice);
            juice.RemoveFromUseList(bot);
            CarrySystem.ExitCarry(bot);
            return kept;
        }

        public class FsvHook
        {
            public bool RunHook()
            {
                FutureBar.FutureBarGlass.DrinkServoJuice i = (object)this as FutureBar.FutureBarGlass.DrinkServoJuice;
                if (OnFloor(i))
                {
                    if (!FsvTake(i.Actor, i.Target)) return false;
                    i.mRanFromInventory = true;
                    PatchCounters()[kFsv + 1]++;
                }
                return RunOrig();
            }
            static bool OnFloor(FutureBar.FutureBarGlass.DrinkServoJuice i)
            {
                if (i == null || i.mRanFromInventory || i.Target == null || i.Target.Parent != null || i.Target.InInventory) return false;
                bool on = ShortcutOn("floorservo");
                if (!on) PatchCounters()[kFsv]++;
                return on;
            }
            public bool RunOrig() { return false; } // receives FutureBar.FutureBarGlass.DrinkServoJuice.RunCommon
        }
    }
}
