using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.Toys;
using BrainMachine = Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine.BrainEnhancingMachine;

namespace Ts3Fixes
{
    // invusereturn (tuning kInvUseReturn, ON by default: an EA bug fix; docs/2170). All Sims.
    //
    // [verified, decompiled] Four EA methods take an object out of the actor's inventory, then yield (animation or route),
    // and put it back only at their own normal end. Their interaction has no Cleanup that puts it back, so a Sim reset or a
    // script error at the yield (and one plain early return) leaves the object in no inventory:
    //  - Gem+CutWithMachine.RunFromInventory: TryToRemove of every gem in mGemsToCut, AnimateSim "Enter" / "Exit", then
    //    TryToAdd. Cleanup only clears the in-use marks and destroys the prop. A reset in the two clips loses the whole
    //    selection ("cut all" = a full stack); the gems stay in the save, out of world, in no inventory.
    //  - MagicFateBall+QuestionBase.RunFromInventory: TryToRemove(Target), then `if (PickResponse() == null) return false`
    //    (no add), then AnimateSim, then TryToAdd. No Cleanup at all.
    //  - FireCrackersBase.PutDownFireworks: TryToRemove(this), FadeOut, RouteToObjectRadius, swipe clip, AddToWorld. EA adds
    //    it back on a failed route only; a reset in the route or the clip leaves it out of the inventory and out of the world.
    //  - BrainEnhancingMachine.PlaceInWorld: RemoveByForce(this), AddToWorld, SetOpacity(0), DoRoute, swipe clip, FadeIn. EA
    //    adds it back (and RemoveFromWorld, opacity 1) on a failed route only; a reset in the route or the clip leaves an
    //    invisible machine standing in the world.
    // Fix, switch on, only when EA's method threw or returned false: every object that was in the actor's inventory when
    // the method started and is now valid, in no inventory, not parented and not in the world goes back with EA's own
    // Inventory.TryToAdd (opacity 1, as EA's failure paths do). For PlaceInWorld, after a throw, the machine EA left in the
    // world goes back the way EA's failed-route path does it (TryToAdd, then RemoveFromWorld, opacity 1). The exception is
    // rethrown and the return value is EA's. A normal `true` return is EA's alone. The hooks go in only when the switch is on
    // at load; a runtime off counts would-fix and leaves EA's result.
    //
    // Counters (fixes-28768): [28768] would (lost objects seen, switch off), [28769] calls put right, [28770] errors,
    // [28771] gem cut, [28772] fate ball, [28773] firecrackers, [28774] brain machine (calls put right per site),
    // [28775] objects put back, [28776] objects the inventory refused (left as EA left them). 28777-28783 spare.
    // Check: InvUseReturnChecks.cs.
    public static partial class Fixes
    {
        const int kIurWould = 28768, kIurFixed = 28769, kIurErrors = 28770, kIurGem = 28771, kIurBall = 28772, kIurCracker = 28773,
            kIurBrain = 28774, kIurItems = 28775, kIurRefused = 28776;
        const BindingFlags kIurNested = BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sIurGemCut = typeof(Gem).GetNestedType("CutWithMachine", kIurNested);
        static readonly Type sIurBallAsk = typeof(MagicFateBall).GetNestedType("QuestionBase", kIurNested);

        static void ApplyInvUseReturn()
        {
            if (!ShortcutOn("invusereturn")) return;
            if (sIurGemCut != null) Patch(typeof(Gem).GetNestedType("CutWithMachine", kIurNested), "RunFromInventory", Type.EmptyTypes, typeof(IurGemHook), "RunHook", "RunOrig");
            else AppliedLog().Add("invusereturn: not found: Gem+CutWithMachine");
            if (sIurBallAsk != null) Patch(typeof(MagicFateBall).GetNestedType("QuestionBase", kIurNested), "RunFromInventory", Type.EmptyTypes, typeof(IurBallHook), "RunHook", "RunOrig");
            else AppliedLog().Add("invusereturn: not found: MagicFateBall+QuestionBase");
            Patch(typeof(FireCrackersBase), "PutDownFireworks", new Type[] { typeof(Sim), typeof(bool) }, typeof(IurCrackerHook), "PutHook", "PutOrig");
            Patch(typeof(BrainMachine), "PlaceInWorld", new Type[] { typeof(Sim) }, typeof(IurBrainHook), "PlaceHook", "PlaceOrig");
        }

        // Pure (also used by the check). Lost: was in the actor's inventory at the start, and now nowhere at all.
        internal static bool IurLost(bool wasInInventory, bool destroyed, bool inAnyInventory, bool parented, bool inWorld)
        {
            return wasInInventory && !destroyed && !inAnyInventory && !parented && !inWorld;
        }

        // Pure. Stranded (PlaceInWorld after a throw): was in the inventory, now standing in the world, in no inventory.
        internal static bool IurStranded(bool wasInInventory, bool destroyed, bool inAnyInventory, bool parented, bool inWorld)
        {
            return wasInInventory && !destroyed && !inAnyInventory && !parented && inWorld;
        }

        static bool IurInAnyInventory(IGameObject o) { return o.InInventory || (o.ItemComp != null && o.ItemComp.InventoryParent != null); }

        // The candidates that are in the actor's inventory right now. Never throws; null = nothing to watch.
        static List<IGameObject> IurHeld(Sim a, IEnumerable<IGameObject> candidates, IGameObject single)
        {
            try
            {
                if (a == null || a.Inventory == null) return null;
                List<IGameObject> held = null;
                if (candidates != null)
                {
                    foreach (IGameObject o in candidates)
                        if (o != null && o.ItemComp != null && o.ItemComp.InventoryParent == a.Inventory) { if (held == null) held = new List<IGameObject>(); if (!held.Contains(o)) held.Add(o); }
                }
                else if (single != null && single.ItemComp != null && single.ItemComp.InventoryParent == a.Inventory) { held = new List<IGameObject>(); held.Add(single); }
                return held;
            }
            catch (Exception) { return null; }
        }

        // The gems this cut will take: the definition's list ("cut all"), else the target. Read before EA's body runs.
        static IEnumerable<IGameObject> IurGems(InteractionInstance ii)
        {
            try
            {
                InteractionDefinition d = ii.InteractionDefinition;
                FieldInfo f = d == null ? null : d.GetType().GetField("mGemsToCut", kInstAll);
                return f == null ? null : f.GetValue(d) as List<IGameObject>;
            }
            catch (Exception) { return null; }
        }

        // Runs after EA's method threw or returned false; never yields, never throws. site = the per-site counter.
        // worldToo: also take back an object EA left standing in the world (PlaceInWorld's own failed-route handling).
        static void IurAfter(Sim a, List<IGameObject> held, int site, bool worldToo)
        {
            if (held == null || held.Count == 0) return;
            try
            {
                if (a == null || a.HasBeenDestroyed || a.Inventory == null) return;
                List<IGameObject> lost = null;
                foreach (IGameObject o in held)
                {
                    bool destroyed = o.HasBeenDestroyed;
                    bool inInv = !destroyed && IurInAnyInventory(o), parented = !destroyed && o.Parent != null, inWorld = !destroyed && o.InWorld;
                    if (IurLost(true, destroyed, inInv, parented, inWorld) || (worldToo && IurStranded(true, destroyed, inInv, parented, inWorld)))
                    { if (lost == null) lost = new List<IGameObject>(); lost.Add(o); }
                }
                if (lost == null) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("invusereturn")) { c[kIurWould]++; return; }
                int put = 0;
                foreach (IGameObject o in lost)
                {
                    bool inWorld = o.InWorld;
                    if (!a.Inventory.TryToAdd(o)) { c[kIurRefused]++; continue; }
                    put++;
                    if (o.HasBeenDestroyed) continue; // an NPC inventory may purge what it takes (EA's rule)
                    if (inWorld && o.InWorld) o.RemoveFromWorld();
                    o.SetOpacity(1f, 0f);
                }
                if (put > 0) { c[kIurFixed]++; c[site]++; c[kIurItems] += put; }
            }
            catch (Exception) { PatchCounters()[kIurErrors]++; }
        }

        public class IurGemHook
        {
            public bool RunHook()
            {
                List<IGameObject> held = null; Sim a = null;
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    a = ii.InstanceActor as Sim;
                    held = IurHeld(a, IurGems(ii), ii.Target);
                }
                catch (Exception) { held = null; }
                bool r;
                try { r = RunOrig(); }
                catch (Exception) { IurAfter(a, held, kIurGem, false); throw; }
                if (!r) IurAfter(a, held, kIurGem, false);
                return r;
            }
            public bool RunOrig() { return false; } // receives Gem+CutWithMachine.RunFromInventory's original body
        }

        public class IurBallHook
        {
            public bool RunHook()
            {
                List<IGameObject> held = null; Sim a = null;
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    a = ii.InstanceActor as Sim;
                    held = IurHeld(a, null, ii.Target);
                }
                catch (Exception) { held = null; }
                bool r;
                try { r = RunOrig(); }
                catch (Exception) { IurAfter(a, held, kIurBall, false); throw; }
                if (!r) IurAfter(a, held, kIurBall, false);
                return r;
            }
            public bool RunOrig() { return false; } // receives MagicFateBall+QuestionBase.RunFromInventory's original body
        }

        public class IurCrackerHook
        {
            public bool PutHook(Sim actor, bool launchMultiple)
            {
                List<IGameObject> held = IurHeld(actor, null, (object)this as IGameObject);
                bool r;
                try { r = PutOrig(actor, launchMultiple); }
                catch (Exception) { IurAfter(actor, held, kIurCracker, false); throw; }
                if (!r) IurAfter(actor, held, kIurCracker, false);
                return r;
            }
            public bool PutOrig(Sim actor, bool launchMultiple) { return false; } // receives FireCrackersBase.PutDownFireworks' original body
        }

        public class IurBrainHook
        {
            public bool PlaceHook(Sim Actor)
            {
                List<IGameObject> held = IurHeld(Actor, null, (object)this as IGameObject);
                try { return PlaceOrig(Actor); }
                catch (Exception) { IurAfter(Actor, held, kIurBrain, true); throw; } // a false return is EA's own handling
            }
            public bool PlaceOrig(Sim Actor) { return false; } // receives BrainEnhancingMachine.PlaceInWorld's original body
        }
    }
}
