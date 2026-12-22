using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/982 (sibling sweep of docs/993 + docs/996, 2026-12-05): per-Sim entries in an object's shared list that EA
    // removes only on the normal path of an interaction's Run. All switches are off by default.
    //
    // A Sim reset runs the interaction's Cleanup (InteractionQueue.OnReset > CleanupInteraction / Cleanup) but not the rest
    // of its Run, so an entry Run adds before a yield and removes after it stays behind when the Sim is reset (or the Run
    // throws) during that yield. [verified, decompiled; found by tools/static/sib-shapes SIMSTATE and sib-shapes.astgrep.yml
    // sim-list-add-in-run; EA's other "watcher" lists (TV, MovieScreen, HalfPipe, MechanicalBull, ElectroDanceSphere,
    // UnderwaterCave) are removed in Cleanup, these three are not]
    //
    // portalbeamgone. AncientPortal.CatchABeam.Run: mRoutingSims.Add(Actor); RouteToPortal (yields); Remove on both route
    // outcomes. A Sim reset during the walk to the portal stays in the list, and CatchABeam's Test refuses that Sim at
    // that portal for good ("PortalInUse"; the list is an ordinary field, so it is saved with the portal).
    // Fix: after EA's Cleanup, the Actor is taken off Target.mRoutingSims. Run removes it before anything else happens,
    // so after Cleanup the entry is never one EA still needs.
    // Counters: [7400] stale entries removed, [7401] the same seen and left (switch off or household without sibstalehh),
    // [7402] errors.
    //
    // waterjumpgone. WaterJump.Drink.Run and WaterJump.MountedDrink.Run: StartleSims.Add(Actor) before the drink loop,
    // Remove after it. Left behind by a reset, the Sim is "startled by the splash" at every good jump over that water jump
    // (HorseJump: foreach mStartleSims > PetStartleBehavior.StartlePet), wherever it is, and a pet that left the world
    // (destroyed) is still in the list. EA clears the list only in HorseJump.DoReset (object reset).
    // Fix: after EA's Cleanup of either interaction, the Actor is taken off the water jump's StartleSims.
    // Counters: [7403] stale entries removed, [7404] seen and left, [7405] errors.
    //
    // watchfirefail. FireSource.WatchFire.Run adds the Actor to the fire's mSimsWatchingFire first, then routes. EA
    // removes it again on its "daredevil, does not watch" return and after the at-home panic loop, but not on the route
    // failure returns (a cancelled walk is one), nor when Run throws (reset). The fire's ReactToFire broadcaster skips
    // every Sim in that list (FireSource: `if (mSimsWatchingFire.Contains(s) ...) return;`), so a Sim whose walk to watch
    // was cancelled is never told to react to that fire again. Fix: when Run returned false or threw, the Actor is taken
    // off the list. A Run that watched (returned true) is left exactly as EA has it: EA's watch path keeps the watcher
    // in the list on purpose or not, that is not clear from the code, so it is not changed.
    // Counters: [7406] Sims taken off after a failed Run, [7407] seen and left, [7408] errors.
    //
    // sibstalehh: household gate of all three (household and selected Sims). Split because for a player's Sim the
    // portal becomes usable again and a fire is reacted to again, which a player sees.
    public static partial class Fixes
    {
        static readonly Type sPbCatch = typeof(AncientPortal).GetNestedType("CatchABeam", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPbRouting = typeof(AncientPortal).GetField("mRoutingSims", kInstAll);
        static readonly Type sWjDrink = typeof(WaterJump).GetNestedType("Drink", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sWjMounted = typeof(WaterJump).GetNestedType("MountedDrink", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sWfList = typeof(FireSource).GetField("mSimsWatchingFire", kInstAll);

        static void ApplySib1205()
        {
            string miss = ((sPbCatch == null ? "AncientPortal.CatchABeam " : "") + (sPbRouting == null ? "AncientPortal.mRoutingSims " : "")).Trim();
            if (miss.Length > 0) AppliedLog().Add("portalbeamgone: not found: " + miss);
            else Patch(sPbCatch, "Cleanup", Type.EmptyTypes, typeof(PbCatchHook), "CleanupHook", "CleanupOrig");

            miss = ((sWjDrink == null ? "WaterJump.Drink " : "") + (sWjMounted == null ? "WaterJump.MountedDrink" : "")).Trim();
            if (miss.Length > 0) AppliedLog().Add("waterjumpgone: not found: " + miss);
            else
            {
                Patch(sWjDrink, "Cleanup", Type.EmptyTypes, typeof(WjDrinkHook), "CleanupHook", "CleanupOrig");
                Patch(sWjMounted, "Cleanup", Type.EmptyTypes, typeof(WjMountedHook), "CleanupHook", "CleanupOrig");
            }

            if (sWfList == null) AppliedLog().Add("watchfirefail: not found: FireSource.mSimsWatchingFire");
            else Patch(typeof(FireSource.WatchFire), "Run", Type.EmptyTypes, typeof(WfRunHook), "RunHook", "RunOrig");
        }

        static bool SibActs(bool on, Sim a)
        {
            return Sib1205Core.Acts(on, true, false);  // docs/1024: EA bug fix for every Sim
        }

        // Takes `a` off `list` when the switch (on) acts for it; counts removed / left. Only list work: safe in a Cleanup that
        // runs during a reset.
        static void SibDrop(bool on, List<Sim> list, Sim a, int slot)
        {
            int[] c = PatchCounters();
            try
            {
                if (list == null || a == null || !list.Contains(a)) return;
                if (SibActs(on, a)) { list.Remove(a); c[slot]++; }
                else c[slot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[slot + 2]++; }
        }

        public class PbCatchHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                InteractionInstance ii = (object)this as InteractionInstance;
                AncientPortal p = ii != null ? ii.Target as AncientPortal : null;
                if (p == null) return;
                SibDrop(ShortcutOn("portalbeamgone"), sPbRouting.GetValue(p) as List<Sim>, ii.InstanceActor, 7400);
            }
            public void CleanupOrig() { } // receives AncientPortal.CatchABeam.Cleanup's original body
        }

        static void WjDrop(object me)
        {
            InteractionInstance ii = me as InteractionInstance;
            HorseJump j = ii != null ? ii.Target as HorseJump : null;
            if (j == null) return;
            bool other = false;
            try
            {
                Sim a = ii.InstanceActor;
                InteractionInstance cur = a != null && a.InteractionQueue != null ? a.InteractionQueue.GetCurrentInteraction() : null;
                other = cur != null && !object.ReferenceEquals(cur, ii) && (cur.GetType() == sWjDrink || cur.GetType() == sWjMounted) && object.ReferenceEquals(cur.Target, ii.Target);
            }
            catch (ResetException) { throw; }
            catch (Exception) { other = true; }  // unknown: leave the entry
            if (!Sib1205Core.WjDrop(other)) return;
            SibDrop(ShortcutOn("waterjumpgone"), j.StartleSims, ii.InstanceActor, 7403);
        }

        public class WjDrinkHook
        {
            public void CleanupHook() { CleanupOrig(); WjDrop(this); }
            public void CleanupOrig() { } // receives WaterJump.Drink.Cleanup's original body
        }

        public class WjMountedHook
        {
            public void CleanupHook() { CleanupOrig(); WjDrop(this); }
            public void CleanupOrig() { } // receives WaterJump.MountedDrink.Cleanup's original body
        }

        public class WfRunHook
        {
            public bool RunHook()
            {
                bool returned = false, result = false;
                try
                {
                    result = RunOrig();
                    returned = true;
                    return result;
                }
                finally
                {
                    InteractionInstance ii = (object)this as InteractionInstance;
                    FireSource f = ii != null ? ii.Target as FireSource : null;
                    Sim a = ii != null ? ii.InstanceActor : null;
                    if (f != null && a != null && Sib1205Core.WfRemove(true, returned, result))
                    {
                        int[] c = PatchCounters();
                        try
                        {
                            List<Sim> l = sWfList.GetValue(f) as List<Sim>;
                            if (l != null && l.Contains(a))
                            {
                                if (SibActs(ShortcutOn("watchfirefail"), a)) { l.Remove(a); c[7406]++; }
                                else c[7407]++;
                            }
                        }
                        catch (Exception) { c[7408]++; }  // never replaces the exception Run threw (if any)
                    }
                }
            }
            public bool RunOrig() { return false; } // receives FireSource.WatchFire.Run's original body
        }
    }
}
