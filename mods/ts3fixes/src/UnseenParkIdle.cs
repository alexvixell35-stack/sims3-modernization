using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // unseenparkidle (docs/897, player rule of 2026-12-11): an NPC nobody can see, idle on a lot nobody can see, makes no
    // autonomy decision until it is seen or 30-60 sim-minutes have passed (kUnseenParkIdleMinMinutes..MaxMinutes, a length
    // fixed per Sim and park). Default off. NPCs only: household, selected and unknown-scope Sims never reach a hold.
    //
    // Where: AutonomyManager.Add, the idle path's request for a search (Sim.DoInteraction, two call sites, docs/243 §9.1).
    // No swap of its own: UnseenParkHook.AddHook (UnseenThrottle.cs) asks UpiGate first, and only when the tuning was True
    // at load (ApplyUnseenParkIdle, from ApplyTuned; default off arms nothing). The switch is read again per request, so
    // an A/B arm can turn it off (all parks end). With it on, the older min-gap gate `unseenpark` is not asked.
    //
    // Unseen = UfWhy == 0 (not household, lot not seen, not on screen, far from viewers, not held, not talking to a seen
    // Sim) on every request, and TownieUnseen (standing, on foot, out of tombs) when a park starts.
    //
    // A parked Sim wakes on the first request (every 2 ticks) that finds it seen, its lot seen, high-LOD, in a situation,
    // on a role or service, or in a conversation; a pushed interaction runs at once because the queue is served before the
    // idle path, and the first request after it goes through (the record is stale). Nothing yields here: Add, this gate
    // and its helpers only read, so no frame of ours can sit on a saved stack.
    //
    // Motives and moodlets: EA updates a low-LOD Sim only in RunAutonomy's refresh before a search (Autonomy.Update with
    // the whole gap, Motive.AutoSatisfyMotive). A parked Sim has no update at all, so nothing decays or fails while it is
    // parked; the search that ends the park applies the whole gap in one step with EA's own code. A Sim that is seen
    // inside the park may get a real decay step of under one sim-hour, so a Sim with a failure motive under
    // UnseenParkIdleCore.kMotiveFloor or any negative moodlet is not parked (docs/897 §4).
    // Counters 6988-6999 (UnseenParkIdleCore.kC*). Check: UnseenParkIdleCheck.
    public static partial class Fixes
    {
        static bool sUpiArmed;
        static readonly Dictionary<ulong, UnseenParkIdleCore.Rec> sUpi = new Dictionary<ulong, UnseenParkIdleCore.Rec>();
        static readonly CommodityKind[] kUpiMotives = { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene,
            CommodityKind.VampireThirst, CommodityKind.AlienBrainPower, CommodityKind.MermaidDermalHydration };
        static readonly float[] sUpiValues = new float[kUpiMotives.Length];  // sim thread only

        static void ApplyUnseenParkIdle()
        {
            // called from ApplyTuned: the package tuning is set there. Default off: nothing is armed.
            if (sUpiArmed || !Instantiator.kUnseenParkIdle) return;
            World.OnWorldQuitEventHandler += delegate { sUpi.Clear(); };
            sUpiArmed = true;
            AppliedLog().Add("unseenparkidle: armed in AutonomyManager.Add's hook (" + Instantiator.kUnseenParkIdleMinMinutes + "-" + Instantiator.kUnseenParkIdleMaxMinutes + " sim-min)");
        }

        // One search request of an idle Sim. 1 = held (the request is dropped, the Sim asks again in 2 ticks), 0 = let through,
        // -1 = the switch is off (the caller's older logic decides). Any doubt lets the request through.
        static int UpiGate(Autonomy a)
        {
            if (!ShortcutOn("unseenparkidle")) { if (sUpi.Count != 0) sUpi.Clear(); return -1; }
            int[] c = PatchCounters();
            try
            {
                Sim s = a.Actor;
                SimDescription d = s != null ? s.SimDescription : null;
                if (d == null) return 0;
                ulong id = d.SimDescriptionId;
                UnseenParkIdleCore.Rec r;
                sUpi.TryGetValue(id, out r);
                UnseenParkIdleCore.Poll p = new UnseenParkIdleCore.Poll();
                p.HighLod = a.IsRunningLocalAutonomy;  // DoInteraction has just refreshed it (CanRunAutonomyImmediately)
                if (p.HighLod && r == null) return 0;  // the visible path: no test, no counter
                p.Player = IsPlayerSim(s);             // household rule (PlayerSims.cs): true on any doubt
                p.Why = p.Player ? UnseenFallbackCore.kHousehold : SafeUfWhy(s);
                p.Exempt = UpiExempt(a, s, d);
                p.NowMin = SimClock.ElapsedTime(TimeUnit.Minutes);
                p.Tick = SimClock.CurrentTicks;
                int v = UnseenParkIdleCore.Step(r, p);
                if (v == UnseenParkIdleCore.kAdmit)
                {
                    float len = UnseenParkIdleCore.Length(id, p.NowMin, Instantiator.kUnseenParkIdleMinMinutes, Instantiator.kUnseenParkIdleMaxMinutes);
                    bool plain = UpiPlain(s, d);
                    v = UnseenParkIdleCore.Admit(plain, plain && UpiNeedsOk(s), len);
                    if (v == UnseenParkIdleCore.kStart)
                    {
                        if (sUpi.Count >= UnseenParkIdleCore.kMaxSims) { sUpi.Clear(); c[UnseenParkIdleCore.kSlot + UnseenParkIdleCore.kCErrors]++; }
                        r = new UnseenParkIdleCore.Rec();
                        r.StartMin = p.NowMin;
                        r.UntilMin = p.NowMin + len;
                        sUpi[id] = r;
                    }
                }
                int k = UnseenParkIdleCore.CounterOf(v);
                if (k >= 0) c[UnseenParkIdleCore.kSlot + k]++;
                if (UnseenParkIdleCore.Holds(v)) { r.LastTick = p.Tick; return 1; }
                if (r != null)
                {
                    c[UnseenParkIdleCore.kSlot + UnseenParkIdleCore.kCHeldMinutes] += UnseenParkIdleCore.HeldMinutes(r, p.NowMin, v);
                    sUpi.Remove(id);
                }
                return 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[UnseenParkIdleCore.kSlot + UnseenParkIdleCore.kCErrors]++; return 0; }
        }

        // Asked on every request, parked or not: Sims EA or a situation steers by autonomy. Service and role Sims skip EA's
        // own idle delay; a Sim with an assigned role is left alone off duty too; a situation (party, visit, date, group,
        // wedding, service job) drives its Sims partly by autonomy; a conversation is a social in progress.
        static bool UpiExempt(Autonomy a, Sim s, SimDescription d)
        {
            SituationComponent sc = a.SituationComponent;
            return s.Service != null || d.HasActiveRole || d.AssignedRole != null || sc == null || sc.Situations.Count > 0 || s.Conversation != null;
        }

        // Asked when a park would start. Babies and toddlers, pets, ghosts, bots, pregnant Sims and the special households
        // (service NPCs, tourists, the pet pool, aliens, mermaids, descendants, servobots) are never parked.
        static bool UpiPlain(Sim s, SimDescription d)
        {
            Household h = d.Household;
            if (h == null || h.IsSpecialHousehold || h == Household.ActiveHousehold) return false;
            if (!d.IsHuman || d.ToddlerOrBelow || d.IsDead || d.IsGhost || d.IsPregnant || d.IsEP11Bot) return false;
            return s.LotCurrent != null && TownieUnseen(s, null);
        }

        static bool UpiNeedsOk(Sim s)
        {
            Motives m = s.Motives;
            BuffManager bm = s.BuffManager;
            if (m == null || bm == null) return false;
            for (int i = 0; i < kUpiMotives.Length; i++) sUpiValues[i] = m.GetMotiveValue(kUpiMotives[i]);  // 0 when the Sim has no such motive
            if (!UnseenParkIdleCore.MotivesOk(sUpiValues, UnseenParkIdleCore.kMotiveFloor)) return false;
            foreach (BuffInstance b in bm.Buffs) if (b != null && b.EffectValue < 0) return false;
            return true;
        }

        public static object UnseenParkIdleCheck(string what)
        {
            int[] c = PatchCounters();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("unseenparkidle armed=").Append(sUpiArmed).Append(" on=").Append(ShortcutOn("unseenparkidle")).Append(" parked=").Append(sUpi.Count);
            sb.Append(" len=").Append(Instantiator.kUnseenParkIdleMinMinutes).Append('-').Append(Instantiator.kUnseenParkIdleMaxMinutes).Append(" c=");
            for (int i = 0; i < UnseenParkIdleCore.kSlots; i++) sb.Append(i == 0 ? "" : ",").Append(c[UnseenParkIdleCore.kSlot + i]);
            return sb.ToString();
        }
    }
}
