using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // dishnoiseactor (tuning kDishNoiseActor, default ON: EA intent; docs/5701).
    //
    // [verified, decompiled Dishwasher.CreateDiswasherNoiseBroadcaster / ReactToDisturbance.NoiseBroadcastCallback]
    // A dishwasher run starts its noise reaction broadcaster with the Sim who loads it (StartDishwasher(s) ->
    // CreateDiswasherNoiseBroadcaster(s)), and EA makes none when that Sim has the Heavy Sleeper trait or the Turbo Sleep
    // buff. The loader is awake; the sleep tests belong to the Sims who hear it, and EA's NoiseBroadcastCallback already
    // skips a Heavy Sleeper or Turbo Sleep Sim per reacting Sim. So a Heavy Sleeper who loads the dishwasher at night never
    // wakes the light sleepers, gives nobody the noise thought and no pet a bark trigger, while anyone else loading it does.
    // The only `new ReactionBroadcaster` in the tree gated on the actor's sleep trait (sweep: grep -B4 'new
    // ReactionBroadcaster' for HeavySleeper / TurboSleep, 1 hit).
    // Fix (switch on): when only the actor's sleep tests stop EA's broadcaster, it is made as EA makes it for any other
    // loader (same params by volume, same callback); the volume and silent-upgrade tests stay. Every other call is EA's.
    //
    // Counters: [47810] would (broadcaster missing for the actor's sleep trait, runtime switch off), [47811] made,
    // [47812] errors. Check: DishNoiseActorCheck (below).
    public static partial class Fixes
    {
        const int kDnaWould = 47810, kDnaMade = 47811, kDnaErrors = 47812;
        static FieldInfo sDnaField, sDnaNormal, sDnaLoud;

        static void ApplyDishNoiseActor()
        {
            if (!ShortcutOn("dishnoiseactor")) return;  // swaps Dishwasher.CreateDiswasherNoiseBroadcaster only when on at load
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            sDnaField = typeof(Dishwasher).GetField("mDishwasherNoiseBroadcast", all);
            sDnaNormal = typeof(Dishwasher).GetField("kNormalDishwasherBroadcastParams", all);
            sDnaLoud = typeof(Dishwasher).GetField("kLoudDishwasherBroadcastParams", all);
            if (sDnaField == null || sDnaNormal == null || sDnaLoud == null) { AppliedLog().Add("dishnoiseactor: Dishwasher broadcaster fields not found"); return; }
            Patch(typeof(Dishwasher), "CreateDiswasherNoiseBroadcaster", new Type[] { typeof(Sim) }, typeof(DnaHook), "CreateHook", "CreateOrig");
        }

        // Pure (also used by the check): make the broadcaster EA skipped? Only when the washer is not silent and the actor's
        // sleep trait or buff is what stopped EA.
        internal static bool DnaMake(bool quiet, bool actorSleepBlocks, bool on)
        {
            return on && !quiet && actorSleepBlocks;
        }

        public class DnaHook
        {
            public void CreateHook(Sim s)
            {
                try
                {
                    Dishwasher d = (object)this as Dishwasher;
                    if (d != null && s != null && s.TraitManager != null && s.BuffManager != null)
                    {
                        bool blocks = s.TraitManager.HasElement(TraitNames.HeavySleeper) || s.BuffManager.HasElement(BuffNames.TurboSleep);
                        bool quiet = d.WasherVolume == Dishwasher.Volume.Silent || (d.Upgradable != null && d.Upgradable.Silent);
                        if (blocks && !quiet)
                        {
                            bool on = ShortcutOn("dishnoiseactor");
                            int[] c = PatchCounters();
                            if (DnaMake(quiet, blocks, on))
                            {
                                ReactionBroadcasterParams p = (ReactionBroadcasterParams)(d.WasherVolume != Dishwasher.Volume.Loud ? sDnaNormal : sDnaLoud).GetValue(null);
                                sDnaField.SetValue(d, new ReactionBroadcaster(d, p, ReactToDisturbance.NoiseBroadcastCallback));  // EA's own line
                                c[kDnaMade]++;
                                return;
                            }
                            c[kDnaWould]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnaErrors]++; }
                CreateOrig(s);
            }
            public void CreateOrig(Sim s) { } // receives Dishwasher.CreateDiswasherNoiseBroadcaster's original body
        }

        // DishNoiseActorCheck run: the rule rows. result: one line "dishnoiseactor result (switch on|off): would 47810=,
        //   made 47811=, errors 47812=" (also to ts3native.log for the queue's logRequire).
        public static object DishNoiseActorCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("dishnoiseactor");
            string counters = "would 47810=" + c[kDnaWould] + ", made 47811=" + c[kDnaMade] + ", errors 47812=" + c[kDnaErrors];
            if (what == "result")
            {
                string line = "dishnoiseactor result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "dishnoiseactor <run|result>";
            bool rows = DnaMake(false, true, true) && !DnaMake(true, true, true) && !DnaMake(false, false, true) && !DnaMake(false, true, false);
            return "dishnoiseactor check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
