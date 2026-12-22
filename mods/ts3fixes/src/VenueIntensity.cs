using System;
using Sims3.Gameplay.Core;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // venueintensity (tuning kVenueIntensity, default on; docs/661 §3.2, docs/11500). MetaAutonomyTuning.GetIntensity, the per-Sim
    // weight of every venue, park, pool, graveyard, rabbit hole, pond and garden in meta-autonomy (Lot.HowMuchItWantsSimToCome,
    // RabbitHole, WorldPondHelper, GardeningMetaObject, GoHome), reads
    //   float num = IsDowntownWorld() ? Intensity : Intensity_Downtown;
    // [verified IL IL_0072 call IsDowntownWorld, brfalse -> Intensity_Downtown, else Intensity]: the Venues XML's
    // Intensity_Downtown column is used in every world except a downtown one (Bridgeport), and the plain Intensity column
    // only in Bridgeport. A venue whose two columns differ is weighted with the other world's value.
    // Fix: for any Sim, when the right column for this world is set (> 0) and differs from what EA reads
    // (LotGameplayCore.ShouldSwap), the two fields are swapped around EA's own GetIntensity body and swapped back in a
    // finally (the body does not yield; sim thread), so every other factor (traits, days, rich, celebrity, pets, the
    // active-Sim 2000) stays EA's. Household, selected and unknown-scope Sims get the swap too (docs/1024: an EA bug fix). Each venue
    // type's two columns are logged once a session while on ("venueintensity: <type> Intensity a, Intensity_Downtown b"),
    // so the first run shows which venues the swap changes (the Venues XML is not in game-copy).
    // A core mod can replace GetIntensity by a body that reads the right column; a swap around that one would bring EA's bug back
    // (docs/11500). So the body that is really installed is asked once, at its first call after the load: two marker values on a
    // tuning object of our own. Only a body that answers with the wrong one gets the swap.
    // Counters [102000] first calls answered: the wrong column, [102001] the right column (nothing to do), [102002] neither (left alone).
    // Counters [4236] venue types logged, [4237] calls swapped, [4238] unused (was exempt calls),
    // [4239] errors. Log capped at 40 lines a minute (the type dump).
    public static partial class Fixes
    {
        static readonly Dictionary<int, bool> sViLogged = new Dictionary<int, bool>();
        static int sViMinute = -1, sViLines;
        const int kViWrong = 102000, kViRight = 102001, kViOther = 102002;
        const float kViMarkA = 1f, kViMarkB = 2f;
        static MetaAutonomyTuning sViProbe;      // never in the game's tuning lists: no days, traits or other factors, only the two markers
        static volatile int sViBody;             // 0 not asked yet, else LotGameplayCore.kBody*

        static void ApplyVenueIntensity()
        {
            Patch(typeof(MetaAutonomyTuning), "GetIntensity", new Type[] { typeof(IMetaObject), typeof(Sim) }, typeof(VenueIntensityHook), "IntensityHook", "IntensityOrig");
        }

        // Which column does the installed GetIntensity read? The answer belongs to the code, not to the world: asked once a session.
        static int ViBody(Sim sim)
        {
            int body = sViBody;
            if (body != 0) return body;
            MetaAutonomyTuning t = sViProbe;
            if (t == null)
            {
                t = new MetaAutonomyTuning(MetaAutonomyVenueType.Restaurant);
                t.Intensity = kViMarkA;
                t.Intensity_Downtown = kViMarkB;
                sViProbe = t;
            }
            float got = t.GetIntensity(null, sim);  // the hook lets this object through
            body = LotGameplayCore.BodyReads(GameUtils.IsDowntownWorld(), kViMarkA, kViMarkB, got);
            sViBody = body;
            PatchCounters()[body == LotGameplayCore.kBodyWrong ? kViWrong : body == LotGameplayCore.kBodyRight ? kViRight : kViOther]++;
            DiagLine("venueintensity: the installed GetIntensity reads " + ViBodyText(body));
            return body;
        }

        static string ViBodyText(int body)
        {
            return body == LotGameplayCore.kBodyWrong ? "the other world's column: corrected while the switch is on"
                : body == LotGameplayCore.kBodyRight ? "this world's column: nothing to correct" : "neither column: left alone";
        }

        static void ViLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sViMinute) { sViMinute = minute; sViLines = 0; }
            if (sViLines++ < 40) DiagLine("venueintensity: " + s);
        }

        public class VenueIntensityHook : MetaAutonomyTuning
        {
            VenueIntensityHook() : base(MetaAutonomyVenueType.Restaurant) { }  // never constructed: the class only lends `this`

            public float IntensityHook(IMetaObject metaObject, Sim sim)
            {
                if (sViBypass || (object)this == (object)sViProbe || sim == null || !ShortcutOn("venueintensity")) return IntensityOrig(metaObject, sim);  // sViBypass: VenueIntensityCheck's EA reference calls
                bool swap = false;
                int[] c = PatchCounters();
                try
                {
                    bool downtown = GameUtils.IsDowntownWorld();
                    swap = ViBody(sim) == LotGameplayCore.kBodyWrong;  // no local of its own: a saved frame keeps the locals of this method
                    int key = (int)Type;
                    if (swap && !sViLogged.ContainsKey(key) && sViLogged.Count < 512)
                    {
                        sViLogged[key] = true;
                        c[4236]++;
                        ViLog(Type + " Intensity " + Intensity + ", Intensity_Downtown " + Intensity_Downtown + (downtown ? " (downtown world)" : "")
                            + (LotGameplayCore.ShouldSwap(downtown, Intensity, Intensity_Downtown) ? ": swapped" : ""));
                    }
                    swap = swap && LotGameplayCore.ShouldSwap(downtown, Intensity, Intensity_Downtown);
                }
                catch (Exception) { c[4239]++; swap = false; }
                if (!swap) return IntensityOrig(metaObject, sim);
                float a = Intensity, b = Intensity_Downtown;
                Intensity = b; Intensity_Downtown = a;
                try
                {
                    float r = IntensityOrig(metaObject, sim);
                    c[4237]++;
                    return r;
                }
                finally { Intensity = a; Intensity_Downtown = b; }
            }
            public float IntensityOrig(IMetaObject metaObject, Sim sim) { return 0f; } // receives MetaAutonomyTuning.GetIntensity's original body
        }

        // Forced live check (repro venueintensity-check, agent reflect_call); returns a text with a "verdict:" line.
        // run: for one NPC, every venue type whose two columns differ: GetIntensity(null, npc) through the hook, and the value this
        // world's column gives: the installed body with that column in both fields, so it does not matter which one the body reads.
        // BROKEN = a venue type comes out with another value; FIXED = all right, and the installed body reads the wrong column;
        // RIGHT ALREADY = all right without us (a core mod corrected the body). No such type: N/A.
        static bool sViBypass;
        public static object VenueIntensityCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "4236 types logged " + c[4236] + ", 4237 swapped " + c[4237] + ", 4239 errors " + c[4239]
                + ", body wrong " + kViWrong + "=" + c[kViWrong] + ", right " + kViRight + "=" + c[kViRight] + ", other " + kViOther + "=" + c[kViOther];
            string sw = "switch " + (ShortcutOn("venueintensity") ? "on" : "off");
            if (what == "result") { DiagLine("venueintensity result (" + sw + "): " + counters); return counters; }
            if (what != "run") return "venueintensity <run|result>";
            try
            {
                Sim npc = null;
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && !IsPlayerSim(s)) { npc = s; break; }
                if (npc == null) return "verdict: N/A (no NPC instantiated)\n" + counters;
                bool downtown = GameUtils.IsDowntownWorld();
                int body = ViBody(npc);
                List<string> rows = new List<string>();
                int broken = 0, good = 0;
                string restaurant = "no Restaurant row";
                foreach (MetaAutonomyVenueType t in Enum.GetValues(typeof(MetaAutonomyVenueType)))
                {
                    MetaAutonomyTuning tu = MetaAutonomyManager.GetTuning(t);
                    if (tu == null) continue;
                    float a = tu.Intensity, b = tu.Intensity_Downtown, column = downtown ? b : a;
                    if (a == b || !(column > 0f)) continue;
                    float hook = tu.GetIntensity(null, npc), right;
                    sViBypass = true;
                    try
                    {
                        tu.Intensity = column; tu.Intensity_Downtown = column;
                        right = tu.GetIntensity(null, npc);
                    }
                    finally { tu.Intensity = a; tu.Intensity_Downtown = b; sViBypass = false; }
                    if (right == 0f) continue;  // a trait of this Sim excludes the venue
                    if (hook == right) good++; else broken++;
                    string row = t + ": Intensity " + a + ", Intensity_Downtown " + b + " -> pull " + hook + ", right " + right;
                    if (t == MetaAutonomyVenueType.Restaurant) restaurant = row;
                    if (rows.Count < 40) rows.Add(row);
                }
                string verdict = broken + good == 0 ? "N/A (no venue type whose columns differ in this install)"
                    : broken > 0 ? "BROKEN (" + broken + " venue types with the other world's pull)"
                    : (body == LotGameplayCore.kBodyRight ? "RIGHT ALREADY (" : "FIXED (") + good + " venue types)";
                DiagLine("venueintensity check (" + sw + ", " + (downtown ? "downtown world" : "not a downtown world") + "): " + restaurant + "; verdict: " + verdict);
                return (downtown ? "downtown world" : "not a downtown world") + ", NPC " + npc.FullName + "\n" + string.Join("\n", rows.ToArray())
                    + "\nthe installed body reads " + ViBodyText(body) + "\n" + sw + "\nverdict: " + verdict + "\n" + counters;
            }
            catch (Exception ex) { sViBypass = false; return "verdict: N/A (error " + ex.GetType().Name + ": " + ex.Message + ")\n" + counters; }
        }
    }
}
