using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three small full-moon bugs (docs/6705), each behind its own switch, all ON by default. No tuning value changes. Counters:
    // would / fixed / errors. [verified, decompiled and EA's wish data] each.
    //   lunacywitness   [56100-56102] Sim.LunacyFreakOut.Run makes its reaction broadcaster at the end and disposes it at once. A
    //     broadcaster acts when its lot next simulates it, so nobody ever reacts. EA's one-shot pulse is sent with the same tuning.
    //   moondiallight   [56103-56105] a moon dial sets the brightness for tonight's moon only from the morning's event, not when it is
    //     placed or reset, so it shines with the wrong strength until then.
    //   harvestmoonwish [56106-56108] the wish "Harvest a Plant During a Full Moon" (primitive 203587028) waits for the event of picking
    //     up a rock. It now waits for EA's harvest event, as "Harvest a wild plant" does.
    public static partial class Fixes
    {
        const int kSmWitness = 56100, kSmDial = 56103, kSmWish = 56106;
        const uint kSmHarvestWish = 203587028u;  // DreamNames.collect_a_var_plantable_during_a_full_moon
        const BindingFlags kSmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSmParams = typeof(Sim.LunacyFreakOut).GetField("kLunacyFreakOutBroadcasterParams", kSmAll);
        static readonly MethodInfo sSmSaw = typeof(Sim.LunacyFreakOut).GetMethod("OnWitnessLunacyFreakOut", kSmAll);
        static readonly FieldInfo sSmTrigger = typeof(DreamNodePrimitive).GetField("mTriggerEvent", kSmAll);
        static ReactionBroadcaster.BroadcastCallback sSmReact;

        // One would / fixed count; true when the switch is on.
        static bool SmOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyMoonSmall()
        {
            if (ShortcutOn("lunacywitness"))
            {
                if (sSmParams == null || sSmSaw == null) AppliedLog().Add("lunacywitness: not found: Sim.LunacyFreakOut's broadcaster tuning or callback");
                else
                {
                    sSmReact = (ReactionBroadcaster.BroadcastCallback)Delegate.CreateDelegate(typeof(ReactionBroadcaster.BroadcastCallback), sSmSaw);
                    Patch(typeof(Sim.LunacyFreakOut), "Run", Type.EmptyTypes, typeof(SmLunacyHook), "FreakHook", "FreakOrig");
                }
            }
            if (ShortcutOn("moondiallight"))
            {
                Type info = typeof(GameObject).GetNestedType("ResetInformation", BindingFlags.Public | BindingFlags.NonPublic);  // protected: the hook takes an object
                Patch(typeof(MoonDial), "OnStartup", Type.EmptyTypes, typeof(SmDialStartHook), "DialStartHook", "DialStartOrig");
                if (info == null) AppliedLog().Add("moondiallight: not found: GameObject.ResetInformation, resets not covered");
                else Patch(typeof(MoonDial), "DoReset", new Type[] { info }, typeof(SmDialResetHook), "DialResetHook", "DialResetOrig");
            }
            if (ShortcutOn("harvestmoonwish"))
            {
                if (sSmTrigger == null) AppliedLog().Add("harvestmoonwish: not found: DreamNodePrimitive.mTriggerEvent");
                else
                {
                    World.OnWorldLoadFinishedEventHandler -= SmWorldLoaded;
                    World.OnWorldLoadFinishedEventHandler += SmWorldLoaded;
                }
            }
        }

        // Pure: is this dimmer value the one for the phase?
        internal static bool SmSameLight(float now, float want) { return Math.Abs(now - want) < 0.001f; }

        public class SmLunacyHook
        {
            public bool FreakHook()
            {
                bool done = FreakOrig();
                if (!done) return false;
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s != null && SmOn("lunacywitness", kSmWitness)) ReactionBroadcaster.CreateOneShotPulse(s, (ReactionBroadcasterParams)sSmParams.GetValue(null), sSmReact);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmWitness + 2]++; }
                return true;
            }
            public bool FreakOrig() { return true; }
        }

        static void SmDialLight(MoonDial dial)
        {
            try
            {
                float want = MoonDial.kLunarLightIntensity[World.GetLunarPhase()];
                if (!SmSameLight(World.LightGetDimmer(dial.ObjectId), want) && SmOn("moondiallight", kSmDial)) World.LightSetDimmer(dial.ObjectId, want);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmDial + 2]++; }
        }

        public class SmDialStartHook
        {
            public void DialStartHook() { DialStartOrig(); SmDialLight((MoonDial)(object)this); }
            public void DialStartOrig() { }
        }

        public class SmDialResetHook
        {
            public void DialResetHook(object info) { DialResetOrig(info); SmDialLight((MoonDial)(object)this); }
            public void DialResetOrig(object info) { }
        }

        static void SmWorldLoaded(object sender, EventArgs e) { HarvestMoonWishSync(); }

        // Sets the wish's event for the switch and has the wishes Sims already hold listen for it (EA files a listener under the event it
        // was made with). With the switch off EA's event is put back. Runs at world load and from the repro.
        public static object HarvestMoonWishSync()
        {
            int rearmed = 0;
            try
            {
                DreamNodePrimitive p;
                if (sSmTrigger == null || !DreamsAndPromisesManager.sNodePrimitves.TryGetValue(kSmHarvestWish, out p)) return "harvestmoonwish: no such wish (Supernatural not installed)";
                bool on = ShortcutOn("harvestmoonwish"), changed = false;
                if (p.TriggerEvent == EventTypeId.kCollectedRock) { SmOn("harvestmoonwish", kSmWish); if (on) { sSmTrigger.SetValue(p, EventTypeId.kHarvestedHarvestable); changed = true; } }
                else if (!on && p.TriggerEvent == EventTypeId.kHarvestedHarvestable) { sSmTrigger.SetValue(p, EventTypeId.kCollectedRock); PatchCounters()[kSmWish]++; changed = true; }
                if (on || changed)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        DreamsAndPromisesManager m = s == null ? null : s.DreamsAndPromisesManager;
                        if (m == null) continue;
                        List<ActiveDreamNode> held = new List<ActiveDreamNode>();
                        foreach (ActiveNodeBase n in m.ActiveNodes)
                        {
                            ActiveDreamNode d = n as ActiveDreamNode;
                            if (d != null && d.NodeInstance != null && d.NodeInstance.PrimitiveId == kSmHarvestWish && !d.IsComplete) held.Add(d);
                        }
                        foreach (ActiveDreamNode d in held) { d.ResetListener(); rearmed++; }
                    }
                return "harvestmoonwish: the wish waits for " + p.TriggerEvent + ", wishes re-armed " + rearmed;
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { PatchCounters()[kSmWish + 2]++; return "harvestmoonwish: " + ex.GetType().Name; }
        }
    }
}
