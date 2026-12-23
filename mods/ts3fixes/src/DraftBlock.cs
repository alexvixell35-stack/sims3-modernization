using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12371. draftblock [118651-118653, would / fixed / errors], ON: a finished sheet on a drafting table stops everybody from drawing there, and
    // EA lets only the player take it away. A Sim nobody plays now takes his own finished sheet with him, as EA's order for the player does.
    // The sheet always ends up in that Sim's inventory; it is never destroyed. EA's own order would destroy it there, because Inventory.TryToAdd
    // throws away what a Sim nobody plays is given. [verified, decompiled]
    // So that they do not pile up: an NPC who was never played keeps kDfbKeep older sheets of his own; with more, the oldest is sold as EA's NPCs sell
    // what they paint on an easel (ImageObject.SellImageObject, the money goes to his household) [118666, sold].
    public static partial class Fixes
    {
        const int kDfb = 118651, kDfbSold = 118666;
        internal const int kDfbKeep = 2;  // our number, not EA's: older sheets of his own he keeps beside the new one
        const BindingFlags kDfbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void ApplyDraftBlock()
        {
            Type run = typeof(DraftingTable).GetNestedType("Research", kDfbAll), def = run == null ? null : run.GetNestedType("Definition", kDfbAll);
            if (def == null) { AppliedLog().Add("draftblock: EA members not found"); return; }
            // the order first: a test that lets a Sim in is only right when the order clears the table
            if (Patch(run, "Run", Type.EmptyTypes, typeof(DfbHook), "RunHook", "RunOrig"))
                Patch(def, "Test", new Type[] { typeof(Sim), typeof(DraftingTable), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DfbHook), "TestHook", "TestOrig");
        }

        static bool DfbTry()
        {
            if (ShortcutOn("draftblock")) return true;
            PatchCounters()[kDfb]++;
            return false;
        }

        // The played household's home (also the base camp on a trip) and the places it owns.
        static bool DfbPlayed(Lot l)
        {
            Household h = Household.ActiveHousehold;
            return l == null || h == null || l.Household == h || l == h.LotHome || l == h.VirtualLotHome || (h.RealEstateManager != null && h.RealEstateManager.FindProperty(l) != null);
        }

        // May this Sim take the finished sheet away?
        //  - never a Sim of the played household (the player does that himself), never on a table the household owns, never a sheet without a painter's id
        //  - the painter: always, also in the dorm the played household lives in. He is not of the played household, so neither is the sheet
        //  - somebody else: only when the painter is nowhere any more (not alive, no grave, no ghost, not in another world), and not from another family's home
        internal static bool DfbMay(Sim a, DraftingTable t)
        {
            DraftingTable.Canvas c = t == null ? null : t.Draft;
            if (c == null || !c.IsComplete || c.InUse || a == null || a.SimDescription == null || a.Inventory == null) return false;
            Household own = a.Household;
            if (!a.IsNPC || own == null || own.IsActive || c.PainterSimId == 0 || t.LotCurrent == null || Household.ActiveHousehold == null) return false;
            bool his = c.PainterSimId == a.SimDescription.SimDescriptionId;
            if (DfbPlayed(t.LotCurrent) && !(his && t.LotCurrent.IsDormitoryLot && t.LotCurrent == Household.ActiveHousehold.LotHome)) return false;
            if (his) return true;
            Household home = t.LotCurrent.Household;
            return (home == null || home == own) && SimDescription.Find(c.PainterSimId) == null && MiniSimDescription.Find(c.PainterSimId) == null;
        }

        // What EA's TakeDraft does, with the way into the inventory that keeps the thing.
        static bool DfbTake(Sim a, DraftingTable t)
        {
            DraftingTable.Canvas c = t.Draft;
            if (!a.Inventory.CanAdd(c)) return false;
            bool mine = !t.IsActorUsingMe(a), ok = false;
            if (mine) t.AddToUseList(a);
            try
            {
                c.FadeOut(true);
                ok = !c.HasBeenDestroyed && t.Draft == c && a.Inventory.TryToAddTemporary(c) && a.Inventory.Contains(c);
                return ok;
            }
            finally
            {
                if (mine) t.RemoveFromUseList(a);
                if (!ok && !c.HasBeenDestroyed) c.FadeIn();
                if (ok)
                {
                    PatchCounters()[kDfb + 1]++;
                    // at the end of the tick, not under the order that still holds the table
                    if (DfbOldest(a) != null) Simulator.AddObject(new OneShotFunctionTask(delegate { DfbSell(a); }));
                }
            }
        }

        // Was this Sim never playable? EA gives every human who becomes playable a MidlifeCrisisManager, saves it with him and never takes it away; only
        // a wedding gives one to others. So without one he was never played. [verified, decompiled] Two gaps, both closed as far as the save tells:
        // a visitor from another world is built anew without it, and a save last played before EA added it does not have it (lifetime points: only
        // playable Sims earn them). Our own list of played households comes on top.
        internal static bool DfbNeverPlayed(SimDescription d)
        {
            return d != null && d.IsHuman && d.MidlifeCrisisManager == null && d.LifetimeHappiness == 0 && d.SpendableHappiness == 0 && d.HomeWorld == GameUtils.GetCurrentWorld()
                && d.Household != null && !d.Household.IsActive && d.Household != GameStates.TravelHousehold && !HouseholdPlayed(d.Household);
        }

        // The sheet to sell, or null. Stack numbers of an inventory only count up, so the lowest is the oldest.
        internal static DraftingTable.Canvas DfbOldest(Sim a)
        {
            if (a == null || a.HasBeenDestroyed || !a.IsNPC || a.Inventory == null || !DfbNeverPlayed(a.SimDescription)) return null;
            DraftingTable.Canvas old = null; int n = 0; uint low = uint.MaxValue;
            foreach (DraftingTable.Canvas c in a.Inventory.FindAll<DraftingTable.Canvas>(true))
            {
                if (c.HasBeenDestroyed || !c.IsComplete || c.InUse || c.PainterSimId != a.SimDescription.SimDescriptionId) continue;
                n++;
                uint k = a.Inventory.GetStackNumber(c);
                if (k < low) { low = k; old = c; }
            }
            return n > kDfbKeep + 1 ? old : null;
        }

        static void DfbSell(Sim a)
        {
            try
            {
                DraftingTable.Canvas c = ShortcutOn("draftblock") ? DfbOldest(a) : null;  // asked again: a tick has passed
                if (c == null) return;
                c.SellImageObject(a, c.Value, false);
                c.Destroy();
                PatchCounters()[kDfbSold]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DfbFailed(e); }
        }

        static void DfbFailed(Exception e) { if (PatchCounters()[kDfb + 2]++ < 5) DiagLine("draftblock: error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace); }

        public class DfbHook
        {
            // Only free will: the player's menu stays as it is. Everything else EA asks for (stool there, table free) is asked here again.
            public bool TestHook(Sim actor, DraftingTable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                if (!isAutonomous) return false;
                try { return target.Stool != null && !target.InUse && DfbMay(actor, target) && DfbTry(); }
                catch (ResetException) { throw; }
                catch (Exception e) { DfbFailed(e); return false; }
            }
            public bool TestOrig(Sim actor, DraftingTable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }

            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor;
                DraftingTable t = i.Target as DraftingTable;
                try
                {
                    // an old finished sheet: away with it first. Still there = no drawing, or EA would pay for the finished sheet a second time
                    if (DfbMay(a, t) && ShortcutOn("draftblock") && !DfbTake(a, t)) return false;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DfbFailed(e); return false; }
                bool r = RunOrig();
                try
                {
                    // his new one: he takes it along when it is done
                    if (t != null && DfbMay(a, t) && t.Draft.PainterSimId == a.SimDescription.SimDescriptionId && DfbTry()) DfbTake(a, t);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DfbFailed(e); }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // DraftBlockCheck run: both hooks are in. result: the counters (also to ts3native.log).
        public static object DraftBlockCheck(string what)
        {
            if (what == "run") { int n = EpSwapCount(typeof(DfbHook)); return "draftblock check: hooks " + n + " of 2; verdict: " + (n == 2 ? "OK" : "UNEXPECTED"); }
            if (what != "result") return "draftblock <run|result>";
            return SmkLine("draftblock", kDfb);
        }
    }
}
