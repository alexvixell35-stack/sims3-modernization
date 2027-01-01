using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // ---- nearvenue (ON 2026-11-20; townies only) ----
        // How EA picks the lot of a community visit [verified, IL]: Autonomy.ScoreInteractionsForMetaAutonomy scores every lot it
        // knows through the lot's MetaAds -> CalculateScoreAndAddToCandidates -> MetaInteractionScoredByVenue`3.CalculateScore
        // = IMetaObject.HowMuchItWantsSimToCome(sim, hour of day) (times a celebrity factor) -> BestScores picks among the best.
        // For a Lot that score (Autonomy.ScoreMetaObject: chance once a day, Sims there or going, Sims wanted at this hour, rain,
        // resort) has no distance term, so a townie crosses the map, or the water, for a venue type that is also next door.
        // nearvenue multiplies Lot.HowMuchItWantsSimToCome for a community lot by a gravity factor (TripStageCore.Weight / Factor):
        // weight 1/(d + water penalty)^2 against the other community lots of the same venue type (Lot.GetMetaAutonomyType) that
        // pass EA's own open test (VisitCommunityLot.SharedVisitVenueTests: hours, closed resorts, ...), normalised so lots EA
        // scores alike keep their summed score. Earliest clean point: the score, before the pick, any interaction instance, lot
        // reference count (NumSimsGoingToOrAtThisLot) or route. Its only game caller is that CalculateScore (VisitCommunityLot,
        // VisitCommunityLotWith, GoToCommunityLot on community lots; VisitLot / VisitLotWithDate target homes and are left alone).
        // Household, selected and no-household Sims, Sims with a role and Sims in a situation keep EA's score; so does a lot not
        // in its group (closed now, the active household's lot, no venue type). The flood-colour asks and caches here are for the
        // game's thread only. For a search the AutShadow worker scores, NvFill works the factors out on the game's thread when the
        // request is built (Request.Nv, one number per lot) and the worker multiplies (NvSecond, docs/12739); until 1 Jan 2027 it
        // handed every such lot back to the game's thread. Only a lot that is not the one being scored is still handed back.
        // Counters 1431 community-lot factors asked (switch on; a score > 0, or a lot of a request for the worker), 1432 lowered, 1433 raised, 1434 kept, 1435 Sim out of
        // scope, 1436 lot with no venue type, 1437 group lots across water (penalised), 1438 Sim colour unknown (no water
        // penalty), 1439 lots the worker handed back, 1440 groups built, 124384-124387 ScoreThread.cs; docs/321 H3: 1523 groups with more than kNvGroupMax open lots (the
        // nearest kNvGroupMax kept), 1524 most open lots of one venue type seen in a group (high water).
        static void ApplyNearVenue()
        {
            Patch(typeof(Lot), "HowMuchItWantsSimToCome", new Type[] { typeof(Sim), typeof(float) }, typeof(NvLotHook), "WantHook", "WantOrig");
        }

        // plain class (Lot's constructors are not ours to call); `this` is the Lot at run time
        public class NvLotHook
        {
            public float WantHook(Sim sim, float hours24)
            {
                // the AutShadow worker reads the request, never the switch table (the sim thread may be adding a key to it)
                if (StSecond()) return NvSecond(sim, (Lot)(object)this, WantOrig(sim, hours24));
                return WantHook_v037(sim, hours24);
            }
            // the released body (docs/1016 §14.2); only the game's thread comes here now
            public float WantHook_v037(Sim sim, float hours24)
            {
                float s = WantOrig(sim, hours24);
                if (!(s > 0f)) return s;
                // the AutShadow worker reads one bool, never the switch table (the sim thread may be adding a key to it)
                if (OnWorker()) { if (sNvOn) NvWorker(sim, (Lot)(object)this); return s; }
                if (!(sNvOn = ShortcutOn("nearvenue"))) return s;
                return s * NvFactor(sim, (Lot)(object)this);
            }
            public float WantOrig(Sim sim, float hours24) { return 0f; } // receives Lot.HowMuchItWantsSimToCome(Sim, float)'s original header
        }

        sealed class NvGroup
        {
            public ulong Sim; public long Tick; public int Type; public float Sum; public int N;
            public readonly Dictionary<ulong, float> W = new Dictionary<ulong, float>();
        }
        // one Sim's autonomy pass asks a few venue types in one tick: a small ring, reused
        const int kNvRing = 4;
        static readonly NvGroup[] sNvRing = new NvGroup[kNvRing];
        static int sNvNext;
        // the open lots of one group walk (sim thread only), grown at use: a world has as many community lots as it has
        static ulong[] sNvIds = new ulong[64];
        static float[] sNvW = new float[64];
        static bool[] sNvKeep = new bool[64];
        const int kCNvOverCap = 1523, kCNvGroupHw = 1524;

        static float NvFactor(Sim sim, Lot lot)
        {
            try
            {
                if (sim == null || lot == null || lot.IsWorldLot || !lot.IsCommunityLot) return 1f;
                int[] c = PatchCounters();
                c[1431]++;
                if (NvOutOfScope(sim)) { c[1435]++; return 1f; }
                int type = (int)lot.GetMetaAutonomyType;
                if (type == 0) { c[1436]++; return 1f; }
                NvGroup g = NvGroupOf(sim, type);
                float w;
                if (!g.W.TryGetValue(lot.LotId, out w)) { c[1434]++; return 1f; }
                float f = TripStageCore.Factor(w, g.Sum, g.N);
                c[f < 1f ? 1432 : f > 1f ? 1433 : 1434]++;
                if (f != 1f)
                    TsLog(1, "nearvenue sim " + sim.ObjectId.Value + " lot " + lot.LotId + " type " + type + " d " + (int)(lot.EntryPoint() - sim.Position).Length()
                        + " m, group " + g.N + ", factor " + f.ToString("0.00"));
                return f;
            }
            catch (ResetException) { throw; }
            catch (Exception) { return 1f; }  // on any doubt EA's score
        }

        static readonly int[] sNvTypes = new int[kMaxObjs];  // NvFill's own: the venue type of each lot of the request, 0 = nothing to do

        // game's thread, when a request is built (and again at the cut of a compare run): the factor of every lot in it. It asks
        // NvFactor, the one place with the rule, so a lot that is exempt there is exempt on the second thread too. One venue type
        // after the other: a group is built once, however few NvGroupOf keeps.
        static void NvFill(Request q)
        {
            q.NvOn = false;
            try
            {
                if (!(sNvOn = ShortcutOn("nearvenue"))) return;
                bool scope = q.Objs > 0 && q.Actor != null && !NvOutOfScope(q.Actor);
                for (int o = 0; o < q.Objs; o++)
                {
                    q.Nv[o] = 1f;
                    sNvTypes[o] = 0;
                    Lot lot = scope ? q.Obj[o] as Lot : null;
                    if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot) continue;
                    try { sNvTypes[o] = (int)lot.GetMetaAutonomyType; }
                    catch (ResetException) { throw; }
                    catch (Exception) { }  // EA's score, as in NvFactor
                }
                for (int o = 0; scope && o < q.Objs; o++)
                {
                    int type = sNvTypes[o];
                    if (type == 0) continue;
                    for (int k = o; k < q.Objs; k++)
                    {
                        if (sNvTypes[k] != type) continue;
                        sNvTypes[k] = 0;
                        q.Nv[k] = NvFactor(q.Actor, (Lot)q.Obj[k]);
                    }
                }
                q.NvOn = true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCSt + kStNvErr]++; }  // not filled: the second thread hands the lots back
        }

        // second thread: EA's score times the factor the request carries. ScoreMeta notes which lot it is at; any other lot or Sim
        // is handed back to the game's thread.
        static float NvSecond(Sim sim, Lot lot, float s)
        {
            if (sim == null || lot == null || !(s > 0f)) return s;
            Result r = sCurRes;
            Request q = r != null ? r.Req : null;
            if (!sNvOn) { if (lot.IsCommunityLot) StCount(kStNvWould, true); return s; }
            if (q == null || !q.NvOn || r.At < 0 || r.At >= q.Objs || (object)q.Actor != (object)sim || (object)q.Obj[r.At] != (object)lot)
            {
                NvWorker(sim, lot);
                return s;
            }
            float f = q.Nv[r.At];
            if (f == 1f) return s;
            StCount(kStNvDone, true);
            return s * f;
        }

        // sim-thread copy of the switch, refreshed by every sim-thread lot score; a stale true costs one aborted worker pass
        static volatile bool sNvOn;
        // on the worker, with no factor at hand: the score goes back to the sim thread (reason: a call the worker cannot make)
        static void NvWorker(Sim sim, Lot lot)
        {
            try
            {
                if (sim == null || lot == null || lot.IsWorldLot || !lot.IsCommunityLot || NvOutOfScope(sim)) return;
                StHandBack(kStNvBack);
            }
            catch (Exception) { StHandBack(kStNvBack); }  // unsure on the worker: let the sim thread score it
        }

        // the household rule plus Sims whose visits are driven by something else (a role, a situation)
        static bool NvOutOfScope(Sim sim)
        {
            if (IsPlayerSim(sim) || sim.Household == null) return true;
            if (sim.SimDescription.AssignedRole != null) return true;
            Sims3.Gameplay.Autonomy.Autonomy aut = sim.Autonomy;
            return aut != null && aut.SituationComponent != null && aut.SituationComponent.Situations.Count > 0;
        }

        static NvGroup NvGroupOf(Sim sim, int type)
        {
            ulong id = sim.ObjectId.Value;
            long now = SimClock.CurrentTicks;
            foreach (NvGroup x in sNvRing) if (x != null && x.Sim == id && x.Tick == now && x.Type == type) return x;
            NvGroup g = sNvRing[sNvNext];
            if (g == null) sNvRing[sNvNext] = g = new NvGroup();
            sNvNext = (sNvNext + 1) % kNvRing;
            g.Sim = id; g.Tick = now; g.Type = type; g.Sum = 0f; g.N = 0;
            g.W.Clear();
            int[] c = PatchCounters();
            c[1440]++;
            Vector3 at = sim.Position;
            bool colour = UfColourA(at, sim.LotCurrent);  // A = the Sim's colour; a lot proven in another one has no land path
            if (!colour) c[1438]++;
            Lot home = Household.ActiveHouseholdLot;
            int n = 0;
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l == home || (int)l.GetMetaAutonomyType != type) continue;
                GreyedOutTooltipCallback tip = null;
                if (!Sims3.Gameplay.Core.VisitCommunityLot.SharedVisitVenueTests(sim, l, ref tip)) continue;  // open now, by EA's rules
                Vector3 e = l.EntryPoint();
                bool water = colour && UfColourB(e, l) < 0;
                if (water) c[1437]++;
                if (n == sNvIds.Length)
                {
                    Array.Resize(ref sNvIds, n * 2); Array.Resize(ref sNvW, n * 2); Array.Resize(ref sNvKeep, n * 2);
                }
                sNvIds[n] = l.LotId;
                sNvW[n++] = TripStageCore.Weight((e - at).Length(), water);
            }
            // docs/321 H3: the nearest kNvGroupMax, not the first in AllLots order; at or under the cap every open lot, as before
            if (n > TripStageCore.kNvGroupMax) c[kCNvOverCap]++;
            CapHw(kCNvGroupHw, n);
            TripStageCore.KeepNearest(sNvW, n, TripStageCore.kNvGroupMax, sNvKeep);
            for (int i = 0; i < n; i++)
            {
                if (!sNvKeep[i]) continue;
                g.W[sNvIds[i]] = sNvW[i];
                g.Sum += sNvW[i];
                g.N++;
            }
            return g;
        }
    }
}
