using System;
using Sims3.Gameplay.Core;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // venueintensity (tuning kVenueIntensity, default on; docs/661 §3.2). MetaAutonomyTuning.GetIntensity, the per-Sim
    // weight of every venue, park, pool, graveyard, rabbit hole, pond and garden in meta-autonomy (Lot.HowMuchItWantsSimToCome,
    // RabbitHole, WorldPondHelper, GardeningMetaObject, GoHome), reads
    //   float num = IsDowntownWorld() ? Intensity : Intensity_Downtown;
    // [verified IL IL_0072 call IsDowntownWorld, brfalse -> Intensity_Downtown, else Intensity]: the Venues XML's
    // Intensity_Downtown column is used in every world except a downtown one (Bridgeport), and the plain Intensity column
    // only in Bridgeport. A venue whose two columns differ is weighted with the other world's value.
    // Fix: for any Sim, when the right column for this world is set (> 0) and differs from what EA reads
    // (LotGameplayCore.ShouldSwap), EA's own body runs on a copy of the venue type's tuning in which both columns hold the
    // right value, so every other factor (traits, days, rich, celebrity, pets, the active-Sim 2000) stays EA's. Household,
    // selected and unknown-scope Sims get it too (docs/1024: an EA bug fix). EA's own object is never written: until
    // 1 Jan 2027 its two columns were exchanged for the length of the call, and two threads in it at once could leave them
    // exchanged (docs/12739). The copies are made on the game's thread (at the first call, and for all venue types before a
    // search goes to the second thread, ViReady). On the second thread: no copy made, no table of switches read, no log; a
    // copy that is missing or no longer fits hands the pair back to the game's thread.
    // A venue type's two columns are logged once a session while on, if they differ ("venueintensity: <type> Intensity a,
    // Intensity_Downtown b").
    // Counters [4236] venue types logged, [4237] calls answered with the right column (game's thread), [4239] errors;
    // [124380-124383] see ScoreThread.cs. Log capped at 40 lines a minute.
    public static partial class Fixes
    {
        // an EA tuning and the copy made from it: never changed once it is in the table, so a reader sees a whole pair or none
        sealed class ViPair { public MetaAutonomyTuning Src; public VenueIntensityHook Copy; }
        static readonly ViPair[] sViKept = new ViPair[512];  // by venue type
        static readonly bool[] sViLogged = new bool[512];
        static volatile bool sViOn, sViAgain;  // the switch as the game's thread last read it; a copy was missing on the second thread
        static WorldName sViWorld = WorldName.Undefined;
        static int sViMinute = -1, sViLines;

        static void ApplyVenueIntensity()
        {
            Patch(typeof(MetaAutonomyTuning), "GetIntensity", new Type[] { typeof(IMetaObject), typeof(Sim) }, typeof(VenueIntensityHook), "IntensityHook", "IntensityOrig");
        }

        static void ViLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sViMinute) { sViMinute = minute; sViLines = 0; }
            if (sViLines++ < 40) DiagLine("venueintensity: " + s);
        }

        public class VenueIntensityHook : MetaAutonomyTuning
        {
            // In the hook `this` is EA's tuning. A real object of this class is one of our copies (ViKeep): only on such a one
            // can the code name EA's body (IntensityOrig) without going through GetIntensity again, which other fixes hook too.
            internal VenueIntensityHook(MetaAutonomyVenueType type) : base(type) { }

            public float IntensityHook(IMetaObject metaObject, Sim sim)
            {
                if (sim == null) return IntensityOrig(metaObject, sim);
                VenueIntensityHook copy = null;
                bool second = StSecond();
                try
                {
                    bool on = second ? sViOn : (sViOn = ShortcutOn("venueintensity"));
                    bool downtown = GameUtils.IsDowntownWorld();
                    if (on && !second) ViLogOnce(this, downtown);
                    if (LotGameplayCore.ShouldSwap(downtown, Intensity, Intensity_Downtown))
                    {
                        float right = downtown ? Intensity_Downtown : Intensity;
                        if (!on) StCount(kStViWould, second);
                        else if ((copy = ViCopyOf(this, right)) == null)
                        {
                            if (second) StHandBack(kStViBack);
                            else copy = ViKeep(this, right);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { copy = null; StCount(kStViErr, second); if (!second) PatchCounters()[4239]++; }
                if (copy == null) return IntensityOrig(metaObject, sim);
                float r = copy.IntensityOrig(metaObject, sim);  // EA's body, once
                StCount(kStViDone, second);
                if (!second) PatchCounters()[4237]++;
                return r;
            }
            public float IntensityOrig(IMetaObject metaObject, Sim sim) { return 0f; } // receives MetaAutonomyTuning.GetIntensity's original body
        }

        static void ViLogOnce(MetaAutonomyTuning t, bool downtown)
        {
            int key = (int)t.Type;
            if ((uint)key >= (uint)sViLogged.Length || sViLogged[key] || t.Intensity == t.Intensity_Downtown) return;  // equal: nothing to tell
            sViLogged[key] = true;
            PatchCounters()[4236]++;
            ViLog(t.Type + " Intensity " + t.Intensity + ", Intensity_Downtown " + t.Intensity_Downtown + (downtown ? " (downtown world)" : "")
                + (LotGameplayCore.ShouldSwap(downtown, t.Intensity, t.Intensity_Downtown) ? ": swapped for NPCs" : ""));
        }

        // the kept copy of this very tuning if it still fits: everything GetIntensity reads is compared (a mod may change it). Reads only.
        static VenueIntensityHook ViCopyOf(MetaAutonomyTuning t, float right)
        {
            int key = (int)t.Type;
            ViPair p = (uint)key < (uint)sViKept.Length ? sViKept[key] : null;
            if (p == null || (object)p.Src != (object)t) return null;
            VenueIntensityHook k = p.Copy;
            return k.Intensity == right && k.Intensity_Downtown == right && k.ExcludingTraits == t.ExcludingTraits && k.EncouragedDays == t.EncouragedDays
                && k.EncouragedTraits == t.EncouragedTraits && k.RichMultiplier == t.RichMultiplier && k.CelebrityMultipliers == t.CelebrityMultipliers
                && k.mAllowedPetSpecies == t.mAllowedPetSpecies ? k : null;
        }

        // every field but Type (read-only, set when the object is made): another mod's body may read more than EA's
        static void ViFill(MetaAutonomyTuning src, MetaAutonomyTuning to, float both)
        {
            foreach (FieldInfo x in typeof(MetaAutonomyTuning).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (!x.IsInitOnly) x.SetValue(to, x.GetValue(src));
            to.Intensity = to.Intensity_Downtown = both;
        }

        // game's thread: the copy gets both columns first and goes into the table last, in one store
        static VenueIntensityHook ViKeep(MetaAutonomyTuning src, float right)
        {
            VenueIntensityHook copy = new VenueIntensityHook(src.Type);
            ViFill(src, copy, right);
            int key = (int)src.Type;
            if ((uint)key < (uint)sViKept.Length)
            {
                ViPair p = new ViPair();
                p.Src = src; p.Copy = copy;
                sViKept[key] = p;
                PatchCounters()[kCStCopies]++;
            }
            return copy;
        }

        // game's thread, before a search goes to the second thread: every venue type of this world has its copy. Once a world,
        // and again when one was missing there.
        static void ViReady(Sim sim)
        {
            try
            {
                if (!(sViOn = ShortcutOn("venueintensity")) || sim == null) return;
                WorldName w = GameUtils.GetCurrentWorld();
                if (w == sViWorld && !sViAgain) return;
                sViWorld = w; sViAgain = false;
                bool downtown = GameUtils.IsDowntownWorld();
                foreach (MetaAutonomyVenueType v in Enum.GetValues(typeof(MetaAutonomyVenueType)))
                {
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                    if (t == null || !LotGameplayCore.ShouldSwap(downtown, t.Intensity, t.Intensity_Downtown)
                        || ViCopyOf(t, downtown ? t.Intensity_Downtown : t.Intensity) != null) continue;
                    try { t.GetIntensity(null, sim); }  // the hook makes the copy before EA's body runs
                    catch (ResetException) { throw; }
                    catch (Exception) { }  // EA's body did not like this Sim; the copy is there
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCSt + kStViErr]++; }
        }

        // for the checks: a tuning of our own with one value in both columns, so EA's body gives the answer for that value
        // whatever the world and the hook
        static MetaAutonomyTuning ViPlain(MetaAutonomyTuning t, float value)
        {
            MetaAutonomyTuning p = new MetaAutonomyTuning(t.Type);
            ViFill(t, p, value);
            return p;
        }

        // Forced live check (repro venueintensity-check, agent reflect_call); returns a text with a "verdict:" line.
        // run: for one NPC, every venue type whose two intensity columns differ in a way LotGameplayCore.ShouldSwap fixes:
        // GetIntensity(null, npc) through the hook vs EA's body for the value EA reads (ea) and the right one (right).
        // Off: hook == ea != right (BROKEN). On: hook == right (FIXED). No such type: N/A (the columns agree in this install).
        public static object VenueIntensityCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "4236 types logged " + c[4236] + ", 4237 swapped " + c[4237] + ", 4238 exempt " + c[4238] + ", 4239 errors " + c[4239];
            if (what == "result") return StResult("venueintensity", kCSt + kStViWould) + "; " + counters;
            if (what == "force") return ViForce();
            if (what != "run") return "venueintensity <run|force|result>";
            try
            {
                Sim npc = null;
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && !IsPlayerSim(s)) { npc = s; break; }
                if (npc == null) return "verdict: N/A (no NPC instantiated)\n" + counters;
                bool downtown = GameUtils.IsDowntownWorld();
                List<string> rows = new List<string>();
                int broken = 0, fixd = 0;
                foreach (MetaAutonomyVenueType t in Enum.GetValues(typeof(MetaAutonomyVenueType)))
                {
                    MetaAutonomyTuning tu = MetaAutonomyManager.GetTuning(t);
                    if (tu == null || !LotGameplayCore.ShouldSwap(downtown, tu.Intensity, tu.Intensity_Downtown)) continue;
                    float hook = tu.GetIntensity(null, npc), ea, right;
                    float a = tu.Intensity, b = tu.Intensity_Downtown;
                    ea = ViPlain(tu, downtown ? a : b).GetIntensity(null, npc);
                    right = ViPlain(tu, downtown ? b : a).GetIntensity(null, npc);
                    if (ea == right) continue;  // other factors zeroed both (excluded trait, active Sim here)
                    if (hook == right) fixd++; else if (hook == ea) broken++;
                    if (rows.Count < 25) rows.Add(t + ": Intensity " + a + ", Intensity_Downtown " + b + " -> hook " + hook + ", ea " + ea + ", right " + right);
                }
                string head = (downtown ? "downtown world" : "not a downtown world") + ", NPC " + npc.FullName + "\n" + string.Join("\n", rows.ToArray());
                string verdict = broken + fixd == 0 ? "N/A (no venue type whose columns differ in this install)" : broken > 0 ? "BROKEN (" + broken + " venue types use the other world's intensity)" : "FIXED (" + fixd + " venue types)";
                return head + "\nswitch " + (ShortcutOn("venueintensity") ? "on" : "off") + "\nverdict: " + verdict + "\n" + counters;
            }
            catch (Exception ex) { return "verdict: N/A (error " + ex.GetType().Name + ": " + ex.Message + ")\n" + counters; }
        }
    }
}
