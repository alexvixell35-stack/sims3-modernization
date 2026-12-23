using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Serenades that are cut off, counters beside a bar (docs/12211). Two switches, both ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   serenadenoise    [109230-109232] a serenade that is cut off stops its noise, also in saves that have such a noise
    //   barcounters      [109233-109235] counters that belong to a bar are used for ordering
    public static partial class Fixes
    {
        const int kSbrNoise = 109230, kSbrBar = 109233;
        const BindingFlags kSbrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SbrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SbrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SbrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SbrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void SbrStopFn(Sim actor);
        static readonly Type sSbrSer = typeof(BandInstrument).GetNestedType("Serenade", kSbrAll);
        static readonly FieldInfo sSbrTool = sSbrSer == null ? null : sSbrSer.GetField("InstrumentToUse", kSbrAll), sSbrSound = typeof(MusicalInstrument).GetField("mSoundBroadcaster", kSbrAll), sSbrAnnoy = typeof(MusicalInstrument).GetField("mAnnoyBroadcaster", kSbrAll);
        static readonly MethodInfo sSbrStop = typeof(MusicalInstrument).GetMethod("StopBroadcast", kSbrAll, null, new Type[] { typeof(Sim) }, null);

        static void ApplySerenadeBar()
        {
            if (ShortcutOn("serenadenoise") && SbrHave("serenadenoise", sSbrTool, "Serenade.InstrumentToUse") && SbrHave("serenadenoise", sSbrSound, "MusicalInstrument.mSoundBroadcaster") && SbrHave("serenadenoise", sSbrAnnoy, "MusicalInstrument.mAnnoyBroadcaster") && SbrHave("serenadenoise", sSbrStop, "MusicalInstrument.StopBroadcast"))
            {
                Patch(sSbrSer, "Cleanup", Type.EmptyTypes, typeof(SbrSerenadeHook), "CleanupHook", "CleanupOrig");
                World.OnWorldLoadFinishedEventHandler -= SbrWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += SbrWorldLoaded;
            }
            if (ShortcutOn("barcounters"))
                Patch(typeof(BarProfessional), "RouteToBar", new Type[] { typeof(Sim), typeof(bool), typeof(BarAdvanced.BarDestination).MakeByRefType(), typeof(bool), typeof(Vector3), typeof(bool), typeof(InteractionPriority) }, typeof(SbrBarHook), "RouteHook", "RouteOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A noise nobody will stop: it is on, and no Sim plays the instrument or has it in an order.
        internal static bool SbrLeft(bool noise, bool inUse, bool ordered) { return noise && !inUse && !ordered; }

        internal static bool SbrAskCounters(bool already, bool ordering) { return !already && ordering; }

        // ---- serenadenoise -----------------------------------------------------------------------------------------------

        static bool SbrNoise(MusicalInstrument m) { return sSbrSound.GetValue(m) != null || sSbrAnnoy.GetValue(m) != null; }

        static void SbrQuiet(MusicalInstrument m, Sim player)
        {
            if (!SbrTry("serenadenoise", kSbrNoise)) return;
            // EA takes the moodlet from the player there; without a player (he is gone) only the broadcasters are left to end
            if (player != null && player.BuffManager != null) ((SbrStopFn)Bind(typeof(SbrStopFn), m, sSbrStop))(player);
            else
                foreach (FieldInfo f in new FieldInfo[] { sSbrSound, sSbrAnnoy })
                {
                    Sims3.Gameplay.Autonomy.ReactionBroadcaster rb = f.GetValue(m) as Sims3.Gameplay.Autonomy.ReactionBroadcaster;
                    f.SetValue(m, null);
                    if (rb != null) rb.Dispose();
                }
            SbrDone(!SbrNoise(m), kSbrNoise);
        }

        public class SbrSerenadeHook
        {
            public void CleanupHook()
            {
                MusicalInstrument m = null;
                try
                {
                    m = sSbrTool.GetValue(this) as MusicalInstrument;
                    // before EA's clean-up: a serenade that has run to its end has stopped the noise already
                    if (m != null && SbrNoise(m)) SbrQuiet(m, ((InteractionInstance)(object)this).InstanceActor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbrNoise + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        static void SbrWorldLoaded(object sender, EventArgs e) { SbrPass(); }

        // What a load runs (also called by the repro).
        public static object SerenadePass(string what) { return SbrPass(); }

        static int SbrPass()
        {
            int n = 0;
            foreach (MusicalInstrument m in Sims3.Gameplay.Queries.GetObjects<MusicalInstrument>())
                try
                {
                    if (m == null || m.HasBeenDestroyed || !SbrNoise(m)) continue;
                    bool ordered = false;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && s.InteractionQueue != null)
                            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                                if ((object)i.Target == (object)m || sSbrSer.IsInstanceOfType(i) && sSbrTool.GetValue(i) == (object)m) ordered = true;
                    if (!SbrLeft(true, m.InUse, ordered)) continue;
                    n++;
                    Sims3.Gameplay.Autonomy.ReactionBroadcaster rb = (sSbrSound.GetValue(m) ?? sSbrAnnoy.GetValue(m)) as Sims3.Gameplay.Autonomy.ReactionBroadcaster;
                    SbrQuiet(m, rb == null ? null : rb.BroadcastingObject as Sim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbrNoise + 2]++; }
            return n;
        }

        // ---- barcounters -------------------------------------------------------------------------------------------------

        // Only EA's order at the bar (BarInteraction.Run). The drinks of a mixologist's practice name the bar itself on purpose.
        // simler90's core passes true there: the hook then changes nothing.
        public class SbrBarHook
        {
            public bool RouteHook(Sim actor, bool useExtendedBar, out BarAdvanced.BarDestination destination, bool preferToStand, Vector3 hitLocation, bool autonomous, InteractionPriority priority)
            {
                bool ask = false;
                try
                {
                    BarAdvanced.BarInteraction i = actor == null ? null : actor.CurrentInteraction as BarAdvanced.BarInteraction;
                    if (SbrAskCounters(useExtendedBar, i != null && (object)i.Target == (object)this) && SbrCounters(this) > 0) ask = SbrTry("barcounters", kSbrBar);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbrBar + 2]++; }
                if (!ask) return RouteOrig(actor, useExtendedBar, out destination, preferToStand, hitLocation, autonomous, priority);
                bool r = RouteOrig(actor, true, out destination, preferToStand, hitLocation, autonomous, priority);
                CounterIsland c = destination.Object as CounterIsland;
                if (r && c != null) SbrDone(true, kSbrBar);
                // EA says yes for a counter without a stool even when the walk there failed: then the bar itself, as before
                if (r && c != null && actor.GetDistanceToObject(c) > 3f) return RouteOrig(actor, false, out destination, preferToStand, hitLocation, autonomous, priority);
                return r;
            }
            public bool RouteOrig(Sim actor, bool useExtendedBar, out BarAdvanced.BarDestination destination, bool preferToStand, Vector3 hitLocation, bool autonomous, InteractionPriority priority) { destination = default(BarAdvanced.BarDestination); return false; }
        }

        static readonly FieldInfo sSbrCounters = typeof(BarProfessional).GetField("mBarCounters", kSbrAll);
        static int SbrCounters(object bar) { List<CounterIsland> l = sSbrCounters == null ? null : sSbrCounters.GetValue(bar) as List<CounterIsland>; return l == null ? 0 : l.Count; }
    }
}
