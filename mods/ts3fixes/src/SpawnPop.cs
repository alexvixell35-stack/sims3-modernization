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

namespace Ts3Fixes
{
    // Spawn and population fixes (docs/2043). Three EA defects, each one switch (default on). All three act on NPCs only
    // (wild deer and raccoons, story progression's occult shares, NPC urn ghosts), so there is no hh switch. simler90's
    // core has the same code [verified, decompiled]. Rules: SpawnPopCore.cs, tools/selftest/spawnpop. No counters,
    // nothing saved; the numbers are statics read by SpawnPopCheck.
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
        static Mausoleum sSpnTrip;  // the mausoleum whose field-trip update is running (mausoleumghostguard on)
        static int sSpnPark, sSpnOccEvals, sSpnGhostMoved, sSpnGhostNone, sSpnErrors;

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
        static float SpnPark(NPCAnimal role, Lot lot, float ea)
        {
            if (role == null || lot == null || !(ea > 0f) || lot.IsResidentialLot) return ea;
            NPCAnimal.Tuning t = role.NPCAnimalTuning;
            if (t == null || t.PreferredCommercialLots == null) return ea;
            float score = SpawnPopCore.BigParkScore(false, Array.IndexOf(t.PreferredCommercialLots, lot.CommercialLotSubType), t.PreferredCommercialLotWeights, ea);
            if (score != ea) sSpnPark++;
            return score;
        }

        public class SpnParkHook
        {
            public float ScoreHook(Lot lot)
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

        static float SpnOcc(int i, float ea)
        {
            try
            {
                int eaDen = 0, fixDen = 0;
                SpnHumans(out eaDen, out fixDen);
                float share = SpawnPopCore.OccultShare(ea, eaDen, fixDen);
                sSpnOccN[i] = SpawnPopCore.Numerator(ea, eaDen); sSpnOccEaDen[i] = eaDen; sSpnOccFixDen[i] = fixDen;
                sSpnOccEa[i] = ea; sSpnOccFix[i] = share;
                sSpnOccEvals++;
                return share;
            }
            catch (Exception) { sSpnErrors++; return ea; }
        }

        public class SpnOccHook
        {
            public float VampireHook() { float ea = VampireOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(0, ea) : ea; }
            public float VampireOrig() { return 0f; } // receives VampirePopulationDemographic.Value's original getter
            public float MermaidHook() { float ea = MermaidOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(1, ea) : ea; }
            public float MermaidOrig() { return 0f; } // receives MermaidPopulationDemographic.Value's original getter
            public float ServoBotHook() { float ea = ServoBotOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(2, ea) : ea; }
            public float ServoBotOrig() { return 0f; } // receives ServoBotPopulationDemographic.Value's original getter
            public float WerewolfHook() { float ea = WerewolfOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(3, ea) : ea; }
            public float WerewolfOrig() { return 0f; } // receives WerewolfPopulationDemographic.Value's original getter
            public float FairyHook() { float ea = FairyOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(4, ea) : ea; }
            public float FairyOrig() { return 0f; } // receives FairyPopulationDemographic.Value's original getter
            public float WitchHook() { float ea = WitchOrig(); return ShortcutOn("occultpopdenom") ? SpnOcc(5, ea) : ea; }
            public float WitchOrig() { return 0f; } // receives WitchPopulationDemographic.Value's original getter
        }

        // ---- 3. mausoleumghostguard -------------------------------------------------------------------------------
        // True when this GhostSpawn is the field trip's pick of an urn whose ghost is out; free = a random urn of the lot
        // whose ghost is in (null: none, so no spawn, as EA does for a lot without urns).
        static bool SpnGhostRedirect(Urnstone u, bool burialGround, out Urnstone free)
        {
            free = null;
            Mausoleum m = sSpnTrip;
            if (m == null || u == null) return false;
            Lot lot = m.LotCurrent;
            if (!SpawnPopCore.RedirectBusy(true, burialGround, u.MyGhost != null, lot != null && u.LotCurrent == lot)) return false;
            List<Urnstone> list = new List<Urnstone>();
            foreach (Urnstone o in lot.GetObjects<Urnstone>()) if (o != null && o.DeadSimsDescription != null && o.MyGhost == null) list.Add(o);
            if (list.Count > 0) { free = RandomUtil.GetRandomObjectFromList(list); sSpnGhostMoved++; }
            else sSpnGhostNone++;
            return true;
        }

        public class SpnTripHook
        {
            public TNSNames TripHook(Sim sim, int type, InteractionInstance.LoopData loopData, float totalTime, bool doTNS, bool isAdult)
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

        // 'status': hooks in place (9 on a full install); big-park scores weighted; occult share evaluations and, per
        // occult at its last evaluation, n with EA's denominator and share, then the fixed denominator and share; field-trip
        // spawns moved to a free urn and busy picks with no free urn; the three switches.
        public static string SpawnPopCheck(string op)
        {
            if (op != "status") return "spawnpop <status>";
            int hooks = EpSwapCount(typeof(SpnParkHook)) + EpSwapCount(typeof(SpnOccHook)) + EpSwapCount(typeof(SpnTripHook));
            string missing = "";
            foreach (string n in kSpnOccType) if (SpType(n) == null) missing += " Demographics." + n;
            string occ = "";
            for (int i = 0; i < kSpnOccName.Length; i++)
                occ += " " + kSpnOccName[i] + "=" + sSpnOccN[i] + " ea/" + sSpnOccEaDen[i] + "=" + SpnF(sSpnOccEa[i]) + " fix/" + sSpnOccFixDen[i] + "=" + SpnF(sSpnOccFix[i]);
            return "spawnpop: status hooks=" + hooks + "/9 npcanimalbigpark=" + sSpnPark + " occultpopdenom=" + sSpnOccEvals + occ
                + " mausoleumghostguard=" + sSpnGhostMoved + " no-free-urn=" + sSpnGhostNone + " errors=" + sSpnErrors
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + (ShortcutOn("npcanimalbigpark") ? "1" : "0") + (ShortcutOn("occultpopdenom") ? "1" : "0") + (ShortcutOn("mausoleumghostguard") ? "1" : "0");
        }
    }
}
