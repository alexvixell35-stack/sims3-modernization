using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // gardenrest (docs/12614), ON by default (EA bug fix). No tuning change.
    // [verified, decompiled] GoToGarden's test only asks whether a townsperson has a plant at home. Run brings the Sim home and looks for garden
    // work there; the shipped tuning lets a Sim do little but water alone. With nothing to do the action ends at once, the Sim is not counted
    // as a gardener (Sim.NumSimsDoingGardening), so the town goes on wanting one, and with a score of up to 300 the same Sim is sent again.
    // Fix: when a visit ended without garden work, that Sim is not sent again for MaxLength hours of EA's own Garden row in "Venues", the longest
    // a garden visit lasts. A visit that found work changes nothing.
    // Counters: [120964] would (a rest that a new visit would have broken, once per rest), [120965] done (the same, held), [120966] errors,
    // [120967] visits without work, [120968] visits with work. Checks: GardenRestChecks.cs.
    public static partial class Fixes
    {
        const int kGarWould = 120964;
        const float kGarHours = 4f;  // EA's MaxLength, used when the row cannot be read

        static readonly Dictionary<ulong, long> sGarUntil = new Dictionary<ulong, long>();  // Sim description -> end of the rest
        static readonly Dictionary<ulong, bool> sGarTold = new Dictionary<ulong, bool>();
        static bool sGarOn;

        static void ApplyGardenRest()
        {
            if (sGarOn) return;
            sGarOn = true;
            Type def = typeof(GoToGarden).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            if (def == null) { AppliedLog().Add("gardenrest: GoToGarden.Definition not found, not installed"); return; }
            Patch(typeof(GoToGarden), "Run", Type.EmptyTypes, typeof(GardenRunHook), "RunHook", "RunOrig");
            Patch(def, "Test", new Type[] { typeof(Sim), typeof(GardeningMetaObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(GardenTestHook), "TestHook", "TestOrig");
            World.OnWorldQuitEventHandler += GarWorldQuit;
            AppliedLog().Add("gardenrest: GoToGarden.Run and its test hooked (docs/12614)");
        }

        static void GarWorldQuit(object sender, EventArgs e) { sGarUntil.Clear(); sGarTold.Clear(); }

        static float GarRestHours()
        {
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(MetaAutonomyVenueType.Garden);
            return t == null || t.MaxLength <= 0f ? kGarHours : t.MaxLength;
        }

        // after EA's Run: garden work is the action it queued behind this one
        static void GarVisited(Sim s, bool ran)
        {
            try
            {
                if (!ran || s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.SimDescription == null) return;
                ulong id = s.SimDescription.SimDescriptionId;
                bool work = s.InteractionQueue.Count > 1;
                PatchCounters()[kGarWould + (work ? 4 : 3)]++;
                sGarTold.Remove(id);
                if (work) sGarUntil.Remove(id);
                else sGarUntil[id] = SimClock.CurrentTicks + SimClock.ConvertToTicks(GarRestHours(), TimeUnit.Hours);
            }
            catch (Exception) { PatchCounters()[kGarWould + 2]++; }
        }

        // EA said yes: may this Sim go
        static bool GarMayGo(Sim s)
        {
            try
            {
                if (sGarUntil.Count == 0 || s == null || s.SimDescription == null) return true;
                ulong id = s.SimDescription.SimDescriptionId;
                long until;
                if (!sGarUntil.TryGetValue(id, out until)) return true;
                long now = SimClock.CurrentTicks;
                if (now >= until || until - now > SimClock.ConvertToTicks(GarRestHours(), TimeUnit.Hours)) { sGarUntil.Remove(id); sGarTold.Remove(id); return true; }
                bool on = ShortcutOn("gardenrest");
                if (!sGarTold.ContainsKey(id)) { sGarTold[id] = true; PatchCounters()[kGarWould + (on ? 1 : 0)]++; }
                return !on;
            }
            catch (Exception) { PatchCounters()[kGarWould + 2]++; return true; }
        }

        public abstract class GardenRunHook : GoToGarden
        {
            public bool RunHook()
            {
                bool ran = RunOrig();
                GarVisited(Actor, ran);
                return ran;
            }
            public bool RunOrig() { return false; }
        }

        public class GardenTestHook
        {
            public bool TestHook(Sim a, GardeningMetaObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && GarMayGo(a);
            }
            public bool TestOrig(Sim a, GardeningMetaObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
    }
}
