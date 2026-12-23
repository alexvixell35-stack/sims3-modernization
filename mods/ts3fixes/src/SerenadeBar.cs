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
        const int kSbrqNoise = 109230, kSbrqBar = 109233;
        const BindingFlags kSbrqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SbrqDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SbrqTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SbrqDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SbrqHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void SbrqStopFn(Sim actor);
        static readonly Type sSbrqSer = typeof(BandInstrument).GetNestedType("Serenade", kSbrqAll);
        static readonly FieldInfo sSbrqTool = sSbrqSer == null ? null : sSbrqSer.GetField("InstrumentToUse", kSbrqAll), sSbrqPlays = sSbrqSer == null ? null : sSbrqSer.GetField("mInstrumentSound", kSbrqAll), sSbrqSound = typeof(MusicalInstrument).GetField("mSoundBroadcaster", kSbrqAll), sSbrqAnnoy = typeof(MusicalInstrument).GetField("mAnnoyBroadcaster", kSbrqAll);
        static readonly MethodInfo sSbrqStop = typeof(MusicalInstrument).GetMethod("StopBroadcast", kSbrqAll, null, new Type[] { typeof(Sim) }, null);

        static void ApplySerenadeBar()
        {
            if (ShortcutOn("serenadenoise") && SbrqHave("serenadenoise", sSbrqTool, "Serenade.InstrumentToUse") && SbrqHave("serenadenoise", sSbrqPlays, "Serenade.mInstrumentSound") && SbrqHave("serenadenoise", sSbrqSound, "MusicalInstrument.mSoundBroadcaster") && SbrqHave("serenadenoise", sSbrqAnnoy, "MusicalInstrument.mAnnoyBroadcaster") && SbrqHave("serenadenoise", sSbrqStop, "MusicalInstrument.StopBroadcast"))
            {
                Patch(sSbrqSer, "Cleanup", Type.EmptyTypes, typeof(SbrqSerenadeHook), "CleanupHook", "CleanupOrig");
                World.OnWorldLoadFinishedEventHandler -= SbrqWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += SbrqWorldLoaded;
            }
            if (ShortcutOn("barcounters"))
                Patch(typeof(BarProfessional), "RouteToBar", new Type[] { typeof(Sim), typeof(bool), typeof(BarAdvanced.BarDestination).MakeByRefType(), typeof(bool), typeof(Vector3), typeof(bool), typeof(InteractionPriority) }, typeof(SbrqBarHook), "RouteHook", "RouteOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A noise nobody will stop: it is on, and no Sim plays the instrument or has it in an order.
        internal static bool SbrqLeft(bool noise, bool inUse, bool ordered) { return noise && !inUse && !ordered; }

        // A serenade that is cut off: the noise is on and this serenade made it. EA starts sound and noise in the same event and ends
        // both in the same event, so a serenade that still has its sound is the one. One that only waited has none.
        internal static bool SbrqCut(bool noise, bool ownSound) { return noise && ownSound; }

        internal static bool SbrqAskCounters(bool already, bool ordering) { return !already && ordering; }

        // ---- serenadenoise -----------------------------------------------------------------------------------------------

        static bool SbrqNoise(MusicalInstrument m) { return sSbrqSound.GetValue(m) != null || sSbrqAnnoy.GetValue(m) != null; }

        static void SbrqQuiet(MusicalInstrument m, Sim player)
        {
            if (!SbrqTry("serenadenoise", kSbrqNoise)) return;
            // EA takes the moodlet from the player there; without a player (he is gone) only the broadcasters are left to end
            if (player != null && player.BuffManager != null) ((SbrqStopFn)Bind(typeof(SbrqStopFn), m, sSbrqStop))(player);
            else
                foreach (FieldInfo f in new FieldInfo[] { sSbrqSound, sSbrqAnnoy })
                {
                    Sims3.Gameplay.Autonomy.ReactionBroadcaster rb = f.GetValue(m) as Sims3.Gameplay.Autonomy.ReactionBroadcaster;
                    f.SetValue(m, null);
                    if (rb != null) rb.Dispose();
                }
            SbrqDone(!SbrqNoise(m), kSbrqNoise);
        }

        public class SbrqSerenadeHook
        {
            public void CleanupHook()
            {
                MusicalInstrument m = null;
                try
                {
                    m = sSbrqTool.GetValue(this) as MusicalInstrument;
                    // before EA's clean-up, which forgets the sound: a serenade that has run to its end has stopped both already, and
                    // one that only waited has made no noise (the noise is that of the Sim who plays)
                    if (m != null && SbrqCut(SbrqNoise(m), sSbrqPlays.GetValue(this) != null)) SbrqQuiet(m, ((InteractionInstance)(object)this).InstanceActor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbrqNoise + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        static void SbrqWorldLoaded(object sender, EventArgs e) { SbrqPass(); }

        // What a load runs (also called by the repro).
        public static object SerenadePass(string what) { return SbrqPass(); }

        static int SbrqPass()
        {
            int n = 0;
            foreach (MusicalInstrument m in Sims3.Gameplay.Queries.GetObjects<MusicalInstrument>())
                try
                {
                    if (m == null || m.HasBeenDestroyed || !SbrqNoise(m)) continue;
                    bool ordered = false;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && s.InteractionQueue != null)
                            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                                if ((object)i.Target == (object)m || sSbrqSer.IsInstanceOfType(i) && sSbrqTool.GetValue(i) == (object)m) ordered = true;
                    if (!SbrqLeft(true, m.InUse, ordered)) continue;
                    n++;
                    Sims3.Gameplay.Autonomy.ReactionBroadcaster rb = (sSbrqSound.GetValue(m) ?? sSbrqAnnoy.GetValue(m)) as Sims3.Gameplay.Autonomy.ReactionBroadcaster;
                    SbrqQuiet(m, rb == null ? null : rb.BroadcastingObject as Sim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbrqNoise + 2]++; }
            return n;
        }

        // ---- barcounters -------------------------------------------------------------------------------------------------

        // Only EA's order at the bar (BarInteraction.Run). The drinks of a mixologist's practice name the bar itself on purpose.
        // simler90's core passes true there: the hook then changes nothing.
        public class SbrqBarHook
        {
            public bool RouteHook(Sim actor, bool useExtendedBar, out BarAdvanced.BarDestination destination, bool preferToStand, Vector3 hitLocation, bool autonomous, InteractionPriority priority)
            {
                bool ask = false;
                try
                {
                    BarAdvanced.BarInteraction i = actor == null ? null : actor.CurrentInteraction as BarAdvanced.BarInteraction;
                    if (SbrqAskCounters(useExtendedBar, i != null && (object)i.Target == (object)this) && SbrqCounters(this) > 0) ask = SbrqTry("barcounters", kSbrqBar);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbrqBar + 2]++; }
                if (!ask) return RouteOrig(actor, useExtendedBar, out destination, preferToStand, hitLocation, autonomous, priority);
                bool r = RouteOrig(actor, true, out destination, preferToStand, hitLocation, autonomous, priority);
                CounterIsland c = destination.Object as CounterIsland;
                if (r && c != null) SbrqDone(true, kSbrqBar);
                // EA says yes for a counter without a stool even when the walk there failed: then the bar itself, as before
                if (r && c != null && actor.GetDistanceToObject(c) > 3f) return RouteOrig(actor, false, out destination, preferToStand, hitLocation, autonomous, priority);
                return r;
            }
            public bool RouteOrig(Sim actor, bool useExtendedBar, out BarAdvanced.BarDestination destination, bool preferToStand, Vector3 hitLocation, bool autonomous, InteractionPriority priority) { destination = default(BarAdvanced.BarDestination); return false; }
        }

        static readonly FieldInfo sSbrqCounters = typeof(BarProfessional).GetField("mBarCounters", kSbrqAll);
        static int SbrqCounters(object bar) { List<CounterIsland> l = sSbrqCounters == null ? null : sSbrqCounters.GetValue(bar) as List<CounterIsland>; return l == null ? 0 : l.Count; }
    }
}
