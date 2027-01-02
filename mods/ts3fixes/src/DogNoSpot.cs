using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.PetObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // dognospot / dognospothh (tunings kDogNoSpot, kDogNoSpotHh, default on since 2027-01-02; built 2026-12-04).
    // Natural runs 12-02..12-04: fglnonescan logged 2694 DogDigHole placement searches that found no spot on the whole lot
    // ("EA's anywhere stage failed"), about 25 ms of sim thread each, 69 s in all, in 24 one-hour SV and BP jobs (up to 284
    // in one job, in bursts on the same lots).
    // [verified, decompiled] Sim.DogDig.Definition.Test for an autonomous pick runs only PetManager.PetSkillFatigueTest
    // (the surface test IsOnRightSurface is for the player's click). DogDig.Run makes its hole object out of the world and
    // asks GlobalFunctions.FindGoodLocationNearby for a spot (LocatorMustBeOnGrassDirtOrSand | Routable | PreferEmptyTiles,
    // every strategy but SamePosition for an autonomous dig); with no such spot on the lot it returns false before any
    // route, Cleanup destroys the hole, and nothing remembers the failure: no route failed, so neither EA's object block
    // (Terrain) nor autonomyfailcooldown sees it, and autonomy offers DogDig again at once.
    // Fix: when that search finds nothing for a dog's autonomous DogDig, the dog is not offered DogDig on that lot for
    // kDnsMin sim-minutes: autonomy's scoring of the pair answers 0 (the scoring swap of AutonomyFailCooldown.cs), so the
    // dog picks something else. Another lot, the player's click and every other interaction are unchanged.
    // The search result is taken in the FindGoodLocationNearby swap (FglInBound.cs FibNearbyHook): a DogDigHole search
    // runs the swap once more under a guard and is recorded when it finds nothing; the answer is the swap's own.
    // Scope (HhSharedCore.Scope with IsPlayerSim, as jamexitstuck / cleandefer): dognospot = NPC dogs, dognospothh =
    // household and selected; a dog of unknown scope counts as household.
    // Counters [4255] no-spot searches remembered, [4256] DogDig offers refused, [4257] no-spot searches left (scope switch
    // off), [4258] errors. Log "dognospot: ..." capped at 50 lines a session, no names. Check: DogNoSpotCheck.
    public static partial class Fixes
    {
        const int kDns = 4255;
        const float kDnsMin = 120f;
        const int kDnsSims = 256;

        // dog object id -> the lot it found no dig spot on, and until when (sim ticks)
        sealed class DnsRow { public ulong Lot; public long Until; }
        static readonly Dictionary<ulong, DnsRow> sDns = new Dictionary<ulong, DnsRow>();
        static long sDnsUntilMax;   // 0 = no live row: the scoring swap's only cost then
        static bool sDnsIn;         // the guarded second pass of the FindGoodLocationNearby swap is running
        static int sDnsLines;
        static Type sDnsDefType, sDnsAutType;

        // FibNearbyHook, first line: true = this call is a DogDigHole search and was answered here.
        static bool DnsTake(IGameObject obj)
        {
            return !sDnsIn && obj is DogDigHole;
        }

        static bool DnsNearby(IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools)
        {
            bool found;
            sDnsIn = true;
            try { found = GlobalFunctions.FindGoodLocationNearby(obj, ids, ref position, ref forward, offset, searches, bools); }
            finally { sDnsIn = false; }
            if (!found) DnsNoSpot(FibTaskSim());
            return found;
        }

        // 0 nothing, 1 remember, 2 left (scope off)
        static int DnsDecide(bool dogDig, bool autonomous, int scope)
        {
            if (!dogDig || !autonomous) return 0;
            return scope == HhSharedCore.kGo ? 1 : 2;
        }

        static void DnsNoSpot(Sim s)
        {
            InteractionInstance cur = s != null ? s.CurrentInteraction : null;
            DnsNoSpotAt(s, cur is Sim.DogDig, cur != null && cur.Autonomous);
        }

        // the miss of a dog's dig-hole search (the forced repro calls it with a real dog, as the swap would)
        static void DnsNoSpotAt(Sim s, bool dogDig, bool autonomous)
        {
            try
            {
                if (s == null || s.LotCurrent == null) return;
                bool player = IsPlayerSim(s);
                int v = DnsDecide(dogDig, autonomous,
                    HhSharedCore.Scope(true, true, player, ShortcutOn("dognospot"), ShortcutOn("dognospothh")));
                if (v == 0) return;
                int[] c = PatchCounters();
                if (v == 2) { c[kDns + 2]++; return; }
                long until = DnsRemember(s.ObjectId.Value, s.LotCurrent.LotId, SimClock.CurrentTicks);
                c[kDns]++;
                if (sDnsLines++ < 50)
                    DiagLine("dognospot: " + (player ? "household" : "NPC") + " dog, no dig spot on its lot, DogDig not offered there for "
                        + kDnsMin + " sim-min (until tick " + until + ")");
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDns + 3]++; }
        }

        static bool sDnsQuit;   // the world-quit handler is in

        static long DnsRemember(ulong sim, ulong lot, long now)
        {
            // Another save loaded in the same game start may be earlier: the note would lie in the future there.
            if (!sDnsQuit) { sDnsQuit = true; World.OnWorldQuitEventHandler += delegate { sDns.Clear(); sDnsUntilMax = 0; }; }
            long until = now + SimClock.ConvertToTicks(kDnsMin, TimeUnit.Minutes);
            if (sDns.Count >= kDnsSims && !sDns.ContainsKey(sim)) sDns.Clear();  // bounded; a cleared dog just fails once more
            DnsRow r = new DnsRow();
            r.Lot = lot;
            r.Until = until;
            sDns[sim] = r;
            if (until > sDnsUntilMax) sDnsUntilMax = until;
            return until;
        }

        static bool DnsCooling(ulong sim, ulong lot, long now)
        {
            DnsRow r;
            return sDns.TryGetValue(sim, out r) && r.Lot == lot && now < r.Until;
        }

        // [verified, decompiled] autonomy reaches DogDig through the pet solo interaction Sim.DogDigAutonomy (Sim.AddPetSoloInteractions;
        // Autonomy.ScoreSoloSimInteractions -> CalculateScoreAndAddToCandidates -> InteractionObjectPair.TestAndCalculateScore),
        // whose Run pushes DogDig on Terrain.Singleton with its own Autonomous flag. DogDig itself is a Terrain pair, which no
        // scored map was seen to hold, so both definitions are matched.
        static bool DnsIsDig(Type t)
        {
            if (sDnsDefType == null) { sDnsDefType = Sim.DogDig.Singleton.GetType(); sDnsAutType = Sim.DogDigAutonomy.Singleton.GetType(); }
            return t != null && (t == sDnsDefType || t == sDnsAutType);
        }

        // AutonomyFailCooldownHook.ScoreHook: true = answer 0 (DogDig not offered)
        static bool DnsRefuse(InteractionObjectPair p, AutonomyT a, AutonomySearchType search, InteractionFlags flags)
        {
            try
            {
                long now = SimClock.CurrentTicks;
                if (now >= sDnsUntilMax) { sDns.Clear(); sDnsUntilMax = 0; return false; }
                InteractionDefinition d = p.InteractionDefinition;
                if (d == null) return false;
                if (search != AutonomySearchType.Autonomy) return false;  // a click on a need moodlet asks with the Autonomous flag too, but with another type
                if (!DnsIsDig(d.GetType())) return false;
                if (a.OverrideInteractionParameters.HasValue) flags |= a.OverrideInteractionParameters.Value.Flags;  // as EA's body does
                if (!AfcRow.AutonomousOffer((flags & InteractionFlags.Autonomous) != 0, (flags & InteractionFlags.UserDirected) != 0)) return false;
                Sim s = a.Actor;
                if (s == null || s.LotCurrent == null || !DnsCooling(s.ObjectId.Value, s.LotCurrent.LotId, now)) return false;
                // the scope again: a dog may have joined the household, or a switch gone off, since its row was made
                if (HhSharedCore.Scope(true, true, IsPlayerSim(s), ShortcutOn("dognospot"), ShortcutOn("dognospothh")) != HhSharedCore.kGo) return false;
                PatchCounters()[kDns + 1]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kDns + 3]++; return false; }
        }

        // DogNoSpotCheck run: the live row code on a throwaway id pair (an id no object has, removed after) and the decision
        // for an NPC dog and a household dog under the live switches; both host swaps must be live. Fixed: the row refuses on
        // its lot while live for each scope whose switch is on. Controls: another lot, an expired row, a player's (not
        // autonomous) dig, another interaction and a scope switched off are left alone. Nothing in the world changes.
        public static object DogNoSpotCheck(string what)
        {
            // both host swaps must be in place: the search side (FibNearbyHook) and the scoring side (AutonomyFailCooldownHook)
            string missing = EpJoin(EpLive(typeof(FibNearbyHook), 0), EpLive(typeof(AutonomyFailCooldownHook), 1));
            string counters = B582Counters("dognospot", kDns, new string[] { "no-spot searches remembered", "offers refused", "left (scope off)", "errors" }, missing);
            if (what == "result")
            {
                int[] k = PatchCounters();
                string res = "dognospot result (switch " + DnsSwitch() + "): would 4257=" + k[kDns + 2] + ", fixed 4255=" + k[kDns] + ", errors 4258=" + k[kDns + 3]
                    + ", offers refused 4256=" + k[kDns + 1];
                DiagLine(res);
                return res + " | " + counters;
            }
            if (what == "force") return DnsForce();
            if (what != "run") return "dognospot <run|result|force>";
            bool on = ShortcutOn("dognospot"), hh = ShortcutOn("dognospothh");
            bool npcFixed = false, hhFixed = false, controls = false;
            const ulong kSim = 0xFFFFFFFFFFFFFFF1UL, kLot = 0xFFFFFFFFFFFFFFF2UL;
            long keepMax = sDnsUntilMax;
            try
            {
                long now = SimClock.CurrentTicks;
                long until = DnsRemember(kSim, kLot, now);
                bool live = DnsCooling(kSim, kLot, now) && DnsCooling(kSim, kLot, until - 1);
                npcFixed = live && DnsDecide(true, true, HhSharedCore.Scope(true, true, false, on, hh)) == 1;
                hhFixed = live && DnsDecide(true, true, HhSharedCore.Scope(true, true, true, on, hh)) == 1;
                bool types = DnsIsDig(Sim.DogDigAutonomy.Singleton.GetType()) && DnsIsDig(Sim.DogDig.Singleton.GetType());
                npcFixed &= types; hhFixed &= types;
                controls = !DnsCooling(kSim, kLot + 1, now) && !DnsCooling(kSim, kLot, until) && !sDnsIn
                    && !DnsIsDig(Sim.DogPeeStart.Singleton.GetType())
                    && DnsDecide(true, false, HhSharedCore.kGo) == 0
                    && DnsDecide(false, true, HhSharedCore.kGo) == 0
                    && DnsDecide(true, true, HhSharedCore.kExempt) == 2
                    && DnsDecide(true, true, HhSharedCore.kWould) == 2;
            }
            catch (Exception) { PatchCounters()[kDns + 3]++; }
            finally { sDns.Remove(kSim); sDnsUntilMax = keepMax; }
            bool any = on || hh;
            bool fixedNow = any && npcFixed == on && hhFixed == hh;  // each part follows its own switch
            return B582Line("dognospot", any, "no-spot dig remembered and refused on its lot (NPC part " + npcFixed + ", household part " + hhFixed
                + ", switches " + (on ? "on" : "off") + "/" + (hh ? "on" : "off") + ")", fixedNow,
                "another lot, expired row, player's dig, other interaction, scope off: untouched", controls, missing, counters);
        }

        static string DnsSwitch() { return ShortcutOn("dognospot") || ShortcutOn("dognospothh") ? "on" : "off"; }

        // forced repro (dognospot-force): an NPC dog and a household dog, each at its lot, get the miss of an autonomous
        // DogDig's dig-hole search as FibNearbyHook records it (DnsNoSpotAt with the live switches), then autonomy's offer of
        // DogDigAutonomy is scored through the scoring swap's test (DnsRefuse, the dog's own Autonomy, flag Autonomous).
        // BROKEN: both dogs are offered DogDig again at once (EA); FIXED: both offers refused. The rows made here are removed
        // afterwards. The lot with no dig spot itself is not built: the search's miss is handed in.
        static string DnsForce()
        {
            int[] c = PatchCounters();
            Sim npc = null, hhDog = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsADogSpecies || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                if (IsPlayerSim(s)) { if (hhDog == null) hhDog = s; }
                else if (npc == null) npc = s;
            }
            if (npc == null || hhDog == null) return "dognospot force: no " + (npc == null ? "NPC" : "household") + " dog on a lot (setup failed)";
            int w0 = c[kDns + 2], f0 = c[kDns], r0 = c[kDns + 1], e0 = c[kDns + 3];
            long keepMax = sDnsUntilMax;
            bool npcRefused = false, hhRefused = false, clickFree = false;
            try
            {
                sDns.Remove(npc.ObjectId.Value); sDns.Remove(hhDog.ObjectId.Value);
                DnsNoSpotAt(npc, true, true);
                DnsNoSpotAt(hhDog, true, true);
                npcRefused = DnsRefuse(new InteractionObjectPair((InteractionDefinition)(object)Sim.DogDigAutonomy.Singleton, npc), npc.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous);
                hhRefused = DnsRefuse(new InteractionObjectPair((InteractionDefinition)(object)Sim.DogDigAutonomy.Singleton, hhDog), hhDog.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous);
                clickFree = !DnsRefuse(new InteractionObjectPair((InteractionDefinition)(object)Sim.DogDigAutonomy.Singleton, hhDog), hhDog.Autonomy, AutonomySearchType.BuffAutoSolve, InteractionFlags.Autonomous);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDns + 3]++; }
            finally { sDns.Remove(npc.ObjectId.Value); sDns.Remove(hhDog.ObjectId.Value); if (sDns.Count == 0) sDnsUntilMax = keepMax; }
            int w = c[kDns + 2] - w0, f = c[kDns] - f0;
            string v = npcRefused && hhRefused && f >= 2 ? (clickFree ? "FIXED" : "WRONG") : !npcRefused && !hhRefused && w >= 2 ? "BROKEN" : "NOBUG";
            return "dognospot force (switch " + DnsSwitch() + "): NPC dog " + (npcRefused ? "refused" : "offered DogDig again") + ", household dog "
                + (hhRefused ? "refused" : "offered DogDig again") + "; would +" + w + ", fixed +" + f + " (refused +" + (c[kDns + 1] - r0) + "), errors +" + (c[kDns + 3] - e0) + ", a click on a moodlet let through " + clickFree + "; verdict: " + v;
        }
    }
}
