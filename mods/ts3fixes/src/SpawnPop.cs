using System;
using System.Collections.Generic;
using System.Globalization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Spawn and population fixes (docs/2043). Three EA defects, each one switch (default on). All three act on NPCs only
    // (wild deer and raccoons, story progression's occult shares, NPC urn ghosts), so there is no hh switch. simler90's
    // core has the same code [verified, decompiled]. Rules: SpawnPopCore.cs, tools/selftest/spawnpop. Nothing saved.
    // Counters (block 23120-23159): [23120] npcanimalbigpark would (switch off, EA's score kept), [23121] big-park score
    // weighted (fixed), [23122] its errors; [23123] occultpopdenom would, [23124] share fixed, [23125] its errors, [23126]
    // occult evaluations (on); [23127] mausoleumghostguard would (busy urn picked, switch off: EA's spawn), [23128] moved to a
    // free urn (fixed), [23129] busy pick with no free urn, no spawn (fixed), [23130] its errors. The would checks are the
    // same read-only tests the on path makes (no list built, no extra walk on the off path but the occult one, which is the
    // same walk the on path makes, once per story-progression read). The per-occult last values stay statics for 'status'.
    //
    // 1. npcanimalbigpark: NPCAnimal.ScoreLot weights a preferred commercial lot only when its index is > 0, so the
    //    first type (kBigPark in the shipped deer and raccoon tuning) keeps weight 1. After EA's method the big-park
    //    score is multiplied by its weight. Deer and Raccoon call base.ScoreLot, so their own factors stay.
    // 2. occultpopdenom: the six occult population demographics divide the count Collect made (special households and
    //    non-playable ghosts skipped) by every human of every household (service NPCs, tourists, aliens, mermaids,
    //    servobots, urn ghosts included). After EA's Value the same count is divided by the humans Collect counts.
    // 3. mausoleumghostguard: Mausoleum.OnFieldtripUpdate spawns the ghost of a random urn on its lot with no
    //    MyGhost == null test: a ghost that is out jumps back to its urn and its return alarm restarts. While EA's update
    //    runs, a GhostSpawn on a busy urn of that lot spawns a random free urn instead (none free: no spawn). EA's chance
    //    and delay stay.
    public static partial class Fixes
    {
        static readonly string[] kSpnOccName = { "vampire", "mermaid", "servobot", "werewolf", "fairy", "witch" };
        static readonly string[] kSpnOccType = { "VampirePopulationDemographic", "MermaidPopulationDemographic", "ServoBotPopulationDemographic",
            "WerewolfPopulationDemographic", "FairyPopulationDemographic", "WitchPopulationDemographic" };
        static readonly long[] sSpnOccN = new long[6];
        static readonly int[] sSpnOccEaDen = new int[6], sSpnOccFixDen = new int[6];
        static readonly float[] sSpnOccEa = new float[6], sSpnOccFix = new float[6];
        static Mausoleum sSpnTrip;  // the mausoleum whose field-trip update is running (mausoleumghostguard on or off)
        const int kSpnParkWould = 23120, kSpnPark = 23121, kSpnParkErr = 23122, kSpnOccWould = 23123, kSpnOcc = 23124, kSpnOccErr = 23125,
            kSpnOccEvals = 23126, kSpnGhostWould = 23127, kSpnGhostMoved = 23128, kSpnGhostNone = 23129, kSpnGhostErr = 23130;

        static void ApplySpawnPop()
        {
            Patch(typeof(NPCAnimal), "ScoreLot", new Type[] { typeof(Lot) }, typeof(SpnParkHook), "ScoreHook", "ScoreOrig");
            Patch(SpType("VampirePopulationDemographic"), "get_Value", null, typeof(SpnOccHook), "VampireHook", "VampireOrig");
            Patch(SpType("MermaidPopulationDemographic"), "get_Value", null, typeof(SpnOccHook), "MermaidHook", "MermaidOrig");
            Patch(SpType("ServoBotPopulationDemographic"), "get_Value", null, typeof(SpnOccHook), "ServoBotHook", "ServoBotOrig");
            Patch(SpType("WerewolfPopulationDemographic"), "get_Value", null, typeof(SpnOccHook), "WerewolfHook", "WerewolfOrig");
            Patch(SpType("FairyPopulationDemographic"), "get_Value", null, typeof(SpnOccHook), "FairyHook", "FairyOrig");
            Patch(SpType("WitchPopulationDemographic"), "get_Value", null, typeof(SpnOccHook), "WitchHook", "WitchOrig");
            Patch(typeof(Mausoleum), "OnFieldtripUpdate", null, typeof(SpnTripHook), "TripHook", "TripOrig");
            Patch(typeof(Urnstone), "GhostSpawn", new Type[] { typeof(bool) }, typeof(SpnTripHook), "SpawnHook", "SpawnOrig");
        }

        // ---- 1. npcanimalbigpark ----------------------------------------------------------------------------------
        // Read-only: the weighted score (EA's when the lot is not the first preferred type).
        static float SpnPark(NPCAnimal role, Lot lot, float ea)
        {
            if (role == null || lot == null || !(ea > 0f) || lot.IsResidentialLot) return ea;
            NPCAnimal.Tuning t = role.NPCAnimalTuning;
            if (t == null || t.PreferredCommercialLots == null) return ea;
            return SpawnPopCore.BigParkScore(false, Array.IndexOf(t.PreferredCommercialLots, lot.CommercialLotSubType), t.PreferredCommercialLotWeights, ea);
        }

        public class SpnParkHook
        {
            public float ScoreHook(Lot lot)
            {
                float ea = ScoreOrig(lot);
                int[] c = PatchCounters();
                try
                {
                    float score = SpnPark((NPCAnimal)(object)this, lot, ea);
                    if (score == ea) return ea;
                    if (!ShortcutOn("npcanimalbigpark")) { c[kSpnParkWould]++; return ea; } // switch flipped off after load: EA's score kept
                    c[kSpnPark]++;
                    return score;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSpnParkErr]++; return ea; }
            }

            // ScoreHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public float ScoreHook_v036(Lot lot)
            {
                float ea = ScoreOrig(lot);
                if (!ShortcutOn("npcanimalbigpark")) return ea;
                try { return SpnPark((NPCAnimal)(object)this, lot, ea); } catch (Exception) { sSpnErrors++; return ea; }
            }
            public float ScoreOrig(Lot lot) { return 0f; } // receives NPCAnimal.ScoreLot's original header
        }

        // ---- 2. occultpopdenom ------------------------------------------------------------------------------------
        // EA's denominator (Household.EveryHumanSimDescription: every household but the previous travellers) and the fixed
        // one (Demographics.Collect's filter: no special household, no non-playable ghost), one walk, no list built.
        static void SpnHumans(out int ea, out int fix)
        {
            ea = 0; fix = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsPreviousTravelerHousehold) continue;
                List<SimDescription> list = h.SimDescriptions;
                if (list == null) continue;
                ea += list.Count;
                if (h.IsSpecialHousehold) continue;
                foreach (SimDescription d in list) if (d != null && !(d.IsGhost && !d.IsPlayableGhost)) fix++;
            }
        }

        // Off: the same walk and share, counted as would when it differs from EA's, EA's share returned.
        static float SpnOcc(int i, float ea, bool on)
        {
            int[] c = PatchCounters();
            try
            {
                int eaDen = 0, fixDen = 0;
                SpnHumans(out eaDen, out fixDen);
                float share = SpawnPopCore.OccultShare(ea, eaDen, fixDen);
                if (!on) { if (share != ea) c[kSpnOccWould]++; return ea; } // switch flipped off after load
                sSpnOccN[i] = SpawnPopCore.Numerator(ea, eaDen); sSpnOccEaDen[i] = eaDen; sSpnOccFixDen[i] = fixDen;
                sSpnOccEa[i] = ea; sSpnOccFix[i] = share;
                c[kSpnOccEvals]++;
                if (share != ea) c[kSpnOcc]++;
                return share;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSpnOccErr]++; return ea; }
        }

        public class SpnOccHook
        {
            public float VampireHook() { return SpnOcc(0, VampireOrig(), ShortcutOn("occultpopdenom")); }

            // VampireHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public float VampireHook_v036() { float ea = VampireOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(0, ea) : ea; }
            public float VampireOrig() { return 0f; } // receives VampirePopulationDemographic.Value's original getter
            public float MermaidHook() { return SpnOcc(1, MermaidOrig(), ShortcutOn("occultpopdenom")); }

            // MermaidHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public float MermaidHook_v036() { float ea = MermaidOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(1, ea) : ea; }
            public float MermaidOrig() { return 0f; } // receives MermaidPopulationDemographic.Value's original getter
            public float ServoBotHook() { return SpnOcc(2, ServoBotOrig(), ShortcutOn("occultpopdenom")); }

            // ServoBotHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public float ServoBotHook_v036() { float ea = ServoBotOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(2, ea) : ea; }
            public float ServoBotOrig() { return 0f; } // receives ServoBotPopulationDemographic.Value's original getter
            public float WerewolfHook() { return SpnOcc(3, WerewolfOrig(), ShortcutOn("occultpopdenom")); }

            // WerewolfHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public float WerewolfHook_v036() { float ea = WerewolfOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(3, ea) : ea; }
            public float WerewolfOrig() { return 0f; } // receives WerewolfPopulationDemographic.Value's original getter
            public float FairyHook() { return SpnOcc(4, FairyOrig(), ShortcutOn("occultpopdenom")); }

            // FairyHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public float FairyHook_v036() { float ea = FairyOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(4, ea) : ea; }
            public float FairyOrig() { return 0f; } // receives FairyPopulationDemographic.Value's original getter
            public float WitchHook() { return SpnOcc(5, WitchOrig(), ShortcutOn("occultpopdenom")); }

            // WitchHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public float WitchHook_v036() { float ea = WitchOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(5, ea) : ea; }
            public float WitchOrig() { return 0f; } // receives WitchPopulationDemographic.Value's original getter
        }

        // ---- 3. mausoleumghostguard -------------------------------------------------------------------------------
        // Read-only: true when this GhostSpawn is the field trip's pick of an urn of the trip's lot whose ghost is out.
        static bool SpnGhostBusy(Urnstone u, bool burialGround)
        {
            Mausoleum m = sSpnTrip;
            if (m == null || u == null) return false;
            Lot lot = m.LotCurrent;
            return lot != null && SpawnPopCore.RedirectBusy(true, burialGround, u.MyGhost != null, u.LotCurrent == lot);
        }

        // A random urn of the trip's lot whose ghost is in (null: none, so no spawn, as EA does for a lot without urns).
        static Urnstone SpnGhostFree()
        {
            List<Urnstone> list = new List<Urnstone>();
            foreach (Urnstone o in sSpnTrip.LotCurrent.GetObjects<Urnstone>()) if (o != null && o.DeadSimsDescription != null && o.MyGhost == null) list.Add(o);
            int[] c = PatchCounters();
            if (list.Count == 0) { c[kSpnGhostNone]++; return null; }
            c[kSpnGhostMoved]++;
            return RandomUtil.GetRandomObjectFromList(list);
        }

        // The v0.3.6 helpers, called only by the kept *_v036 hook bodies (SpnOccHook, SpnTripHook, SpnParkHook): the occult share
        // with the switch on (v0.3.6 asked only then), and the busy-urn test plus the free-urn pick in one call.
        static float SpnOcc(int i, float ea) { return SpnOcc(i, ea, true); }
        static bool SpnGhostRedirect(Urnstone u, bool burialGround, out Urnstone free)
        {
            free = null;
            if (!SpnGhostBusy(u, burialGround)) return false;
            free = SpnGhostFree();
            return true;
        }
        static int sSpnErrors;  // errors caught in a kept *_v036 body (shown in status with the slot counters)

        public class SpnTripHook
        {
            // The trip is remembered with the switch off too, so a busy pick is counted as would (read-only test).
            public TNSNames TripHook(Sim sim, int type, InteractionInstance.LoopData loopData, float totalTime, bool doTNS, bool isAdult)
            {
                if (!isAdult) return TripOrig(sim, type, loopData, totalTime, doTNS, isAdult);
                Mausoleum prev = sSpnTrip;
                sSpnTrip = (Mausoleum)(object)this;
                try { return TripOrig(sim, type, loopData, totalTime, doTNS, isAdult); }
                finally { sSpnTrip = prev; }
            }

            // TripHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public TNSNames TripHook_v036(Sim sim, int type, InteractionInstance.LoopData loopData, float totalTime, bool doTNS, bool isAdult)
            {
                if (!isAdult || !ShortcutOn("mausoleumghostguard")) return TripOrig(sim, type, loopData, totalTime, doTNS, isAdult);
                Mausoleum prev = sSpnTrip;
                sSpnTrip = (Mausoleum)(object)this;
                try { return TripOrig(sim, type, loopData, totalTime, doTNS, isAdult); }
                finally { sSpnTrip = prev; }
            }
            public TNSNames TripOrig(Sim sim, int type, InteractionInstance.LoopData loopData, float totalTime, bool doTNS, bool isAdult) { return default(TNSNames); } // receives Mausoleum.OnFieldtripUpdate's original header

            public bool SpawnHook(bool creatingForBurialGround)
            {
                if (sSpnTrip == null) return SpawnOrig(creatingForBurialGround);
                int[] c = PatchCounters();
                Urnstone free = null;
                try
                {
                    if (!SpnGhostBusy((Urnstone)(object)this, creatingForBurialGround)) return SpawnOrig(creatingForBurialGround);
                    if (!ShortcutOn("mausoleumghostguard")) { c[kSpnGhostWould]++; return SpawnOrig(creatingForBurialGround); } // EA pulls the out ghost back
                    free = SpnGhostFree();
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSpnGhostErr]++; return SpawnOrig(creatingForBurialGround); }
                return free != null && free.GhostSpawn(creatingForBurialGround);  // the free urn comes back here with its ghost in: EA's body
            }

            // SpawnHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public bool SpawnHook_v036(bool creatingForBurialGround)
            {
                if (sSpnTrip == null) return SpawnOrig(creatingForBurialGround);
                Urnstone free = null;
                bool redirect = false;
                try { redirect = SpnGhostRedirect((Urnstone)(object)this, creatingForBurialGround, out free); } catch (Exception) { sSpnErrors++; redirect = false; free = null; }
                if (!redirect) return SpawnOrig(creatingForBurialGround);
                return free != null && free.GhostSpawn(creatingForBurialGround);  // the free urn comes back here with its ghost in: EA's body
            }
            public bool SpawnOrig(bool creatingForBurialGround) { return false; } // receives Urnstone.GhostSpawn(bool)'s original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string SpnF(float v) { return v.ToString("0.0000", CultureInfo.InvariantCulture); }

        static string SpnResult(string sw, int would, int[] fixedSlots, string[] fixedNames, int err)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would];
            for (int i = 0; i < fixedSlots.Length; i++) line += ", " + fixedNames[i] + " " + fixedSlots[i] + "=" + c[fixedSlots[i]];
            line += ", errors " + err + "=" + c[err];
            DiagLine(line);
            return line;
        }

        // 'result': one line per switch "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, ..., errors <slot>=n",
        // also written to ts3native.log (queue logRequire); 'result:<sw>' the line of one switch.
        // 'status': hooks in place (9 on a full install); big-park scores weighted; occult share evaluations and, per
        // occult at its last evaluation, n with EA's denominator and share, then the fixed denominator and share; field-trip
        // spawns moved to a free urn and busy picks with no free urn; the three switches.
        public static string SpawnPopCheck(string op)
        {
            if (op == "result:npcanimalbigpark" || op == "result")
            {
                string park = SpnResult("npcanimalbigpark", kSpnParkWould, new int[] { kSpnPark }, new string[] { "fixed" }, kSpnParkErr);
                if (op != "result") return park;
                return park + " | " + SpnResult("occultpopdenom", kSpnOccWould, new int[] { kSpnOcc, kSpnOccEvals }, new string[] { "fixed", "evals" }, kSpnOccErr)
                    + " | " + SpnResult("mausoleumghostguard", kSpnGhostWould, new int[] { kSpnGhostMoved, kSpnGhostNone }, new string[] { "fixed", "fixed nofree" }, kSpnGhostErr);
            }
            if (op == "result:occultpopdenom") return SpnResult("occultpopdenom", kSpnOccWould, new int[] { kSpnOcc, kSpnOccEvals }, new string[] { "fixed", "evals" }, kSpnOccErr);
            if (op == "result:mausoleumghostguard") return SpnResult("mausoleumghostguard", kSpnGhostWould, new int[] { kSpnGhostMoved, kSpnGhostNone }, new string[] { "fixed", "fixed nofree" }, kSpnGhostErr);
            if (op != "status") return "spawnpop <status|result|result:<switch>>";
            int[] c = PatchCounters();
            int hooks = EpSwapCount(typeof(SpnParkHook)) + EpSwapCount(typeof(SpnOccHook)) + EpSwapCount(typeof(SpnTripHook));
            string missing = "";
            foreach (string n in kSpnOccType) if (SpType(n) == null) missing += " Demographics." + n;
            string occ = "";
            for (int i = 0; i < kSpnOccName.Length; i++)
                occ += " " + kSpnOccName[i] + "=" + sSpnOccN[i] + " ea/" + sSpnOccEaDen[i] + "=" + SpnF(sSpnOccEa[i]) + " fix/" + sSpnOccFixDen[i] + "=" + SpnF(sSpnOccFix[i]);
            return "spawnpop: status hooks=" + hooks + "/9 npcanimalbigpark=" + c[kSpnPark] + " occultpopdenom=" + c[kSpnOccEvals] + occ
                + " mausoleumghostguard=" + c[kSpnGhostMoved] + " no-free-urn=" + c[kSpnGhostNone] + " errors=" + (c[kSpnParkErr] + c[kSpnOccErr] + c[kSpnGhostErr] + sSpnErrors)
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + (ShortcutOn("npcanimalbigpark") ? "1" : "0") + (ShortcutOn("occultpopdenom") ? "1" : "0") + (ShortcutOn("mausoleumghostguard") ? "1" : "0");
        }
    }
}
