using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of the household-move hang fixes (MoveHang.cs, docs/2048). Counters 23320/23321 movefinish would /
    // teleported, 23330/23331 movereachguard would / caught, 23333/23334 moveflagkeep would / kept; errors per fix 23336 movefinish, 23337
    // movereachguard, 23338 moveflagkeep.
    // Each step: {op: "setup"} picks NPC Sims (never household Sims: the base switches cover them), {op: "trigger"} runs EA's
    // own code once (synchronous; the counters are taken right around it), {op: "read"} returns "line" =
    // "<switch> force (switch off|on): <facts>; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG" and the deltas.
    //   movefinish_force      EA's public MovingSituation(lot, [NPC], []) for an NPC more than 20 m off the lot, then EA's
    //                         Exit(): CleanUp ends the move where the mover stands (as a reset or failed leader route does).
    //                         BROKEN = no teleport queued and the Sim still off the lot; FIXED = EA's TeleportMeHere queued.
    //   movereachguard_force  the same move with NewSims = [null] and its NPCsMovingToActiveLot state; EA's ReachedLot
    //                         (OnMovingRouteToLotComplete -> AddMovingBuffsToSim(null)) throws. BROKEN = the throw comes
    //                         out and the move stays live; FIXED = the guard caught it and EA's Exit() ended the move. The
    //                         step ends a move left live with EA's Exit().
    //   moveflagkeep_force    two such moves for two NPCs; EA's Exit() of the first. BROKEN = MovingInProgress false while
    //                         the second still walks; FIXED = it stays true. The second move is ended right after.
    public static partial class Handlers
    {
        static void RegisterForceMoveHang()
        {
            Dispatcher.Register("movefinish_force", ForceMoveFinish);
            Dispatcher.Register("movereachguard_force", ForceMoveReachGuard);
            Dispatcher.Register("moveflagkeep_force", ForceMoveFlagKeep);
        }

        const int kMhxLastSlot = 23338;  // moveflagkeep errors, the highest slot read here
        static Sim sMhxA, sMhxB;
        static Lot sMhxLot;
        static int[] sMhxBase, sMhxAfter;
        static string sMhxFacts;
        static bool sMhxBug, sMhxFix;

        static int[] MhxCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMhxLastSlot) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // An instantiated NPC (not of the active household, not selectable) with a home lot of its own household, free to move.
        static bool MhxNpc(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || s.IsSelectable || s.Autonomy == null || s.InteractionQueue == null) return false;
            Household h = s.Household;
            if (h == null || h == Household.ActiveHousehold || h.LotHome == null || h.LotHome.Household != h) return false;
            return s.RabbitHoleCurrent == null && !s.IsDying() && !s.MovingToOtherLot;
        }

        static List<Sim> MhxNpcs()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in LotManager.Actors) if (MhxNpc(s)) l.Add(s);
            return l;
        }

        static void MhxNoMove(string sw)
        {
            foreach (Situation s in Situation.sAllSituations)
                if (s is MovingSituation && !s.SituationExited) throw new McpException(sw + "_force: a real household move is live; run it in a quiet world");
            if (MovingSituation.MovingInProgress) throw new McpException(sw + "_force: MovingInProgress is already set");
        }

        static object MhxRead(string sw, int would, int errors, Args a)
        {
            if (a.Str("op", "read") != "read") throw new McpException(sw + "_force: op setup|trigger|read");
            if (sMhxAfter == null || sMhxBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = sMhxAfter[would] - sMhxBase[would], f = sMhxAfter[would + 1] - sMhxBase[would + 1], err = sMhxAfter[errors] - sMhxBase[errors];
            string verdict = err > 0 ? "NOBUG" : w > 0 && f == 0 && sMhxBug ? "BROKEN" : f > 0 && w == 0 && sMhxFix ? "FIXED" : "NOBUG";
            bool? on = ModOn(sw);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sMhxFacts + "; would " + w + ", fixed " + f + ", errors " + err + "; verdict: " + verdict;
            r["would_" + would] = w; r["fixed_" + (would + 1)] = f; r["errors_" + errors] = err;
            return r;
        }

        static object ForceMoveFinish(Args a)
        {
            RequireLive();
            const string sw = "movefinish";
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                MhxNoMove(sw);
                sMhxA = null; sMhxLot = null; sMhxAfter = null;
                foreach (Sim s in MhxNpcs())
                {
                    Lot home = s.Household.LotHome;
                    if (s.LotCurrent != home && home.GetDistanceToLotBoundary(s.Position) > 20f) { sMhxA = s; sMhxLot = home; break; }
                }
                if (sMhxA == null)  // every NPC is at home: an empty residential lot far from one of them
                    foreach (Sim s in MhxNpcs())
                    {
                        foreach (Lot l in LotManager.AllLots)
                            if (l != null && l.LotType == LotType.Residential && l.Household == null && !l.IsApartmentLot && s.LotCurrent != l && l.GetDistanceToLotBoundary(s.Position) > 20f) { sMhxLot = l; break; }
                        if (sMhxLot != null) { sMhxA = s; break; }
                    }
                if (sMhxA == null) throw new McpException(sw + "_force: no instantiated NPC more than 20 m off its home lot or an empty residential lot");
                sMhxBase = (int[])MhxCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["npc"] = sMhxA.FullName; r["lot"] = sMhxLot.LotId.ToString("X"); r["metres_off"] = (int)sMhxLot.GetDistanceToLotBoundary(sMhxA.Position);
                return r;
            }
            if (op == "trigger")
            {
                if (sMhxA == null || sMhxLot == null) throw new McpException(sw + "_force: run op setup first");
                int off = (int)sMhxLot.GetDistanceToLotBoundary(sMhxA.Position);
                sMhxBase = (int[])MhxCounters().Clone();
                MovingSituation m = new MovingSituation(sMhxLot, new List<Sim>(new Sim[] { sMhxA }), new List<Sim>());
                m.Exit();  // EA's end of the move: CleanUp with the mover where it stands
                sMhxAfter = (int[])MhxCounters().Clone();
                bool tp = sMhxA.InteractionQueue != null && sMhxA.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere));
                bool there = sMhxA.LotCurrent == sMhxLot;
                sMhxBug = !tp && !there; sMhxFix = tp;
                sMhxFacts = "an NPC " + off + " m off the move's lot, EA's MovingSituation ended by Exit; teleport queued " + (tp ? "yes" : "no") + ", on the lot " + (there ? "yes" : "no");
                Dictionary<string, object> t = Util.Obj();
                t["teleport_queued"] = tp; t["exited"] = m.SituationExited;
                return t;
            }
            return MhxRead(sw, 23320, 23336, a);
        }

        delegate void MhxReachFn(Sim s, float x);  // EA's private ReachedLot called like EA's route callback calls it, so the swapped hook runs

        static object ForceMoveReachGuard(Args a)
        {
            RequireLive();
            const string sw = "movereachguard";
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                MhxNoMove(sw);
                List<Sim> l = MhxNpcs();
                if (l.Count == 0) throw new McpException(sw + "_force: no instantiated NPC with a home lot");
                sMhxA = l[0]; sMhxLot = sMhxA.Household.LotHome; sMhxAfter = null;
                sMhxBase = (int[])MhxCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["npc"] = sMhxA.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sMhxA == null) throw new McpException(sw + "_force: run op setup first");
                const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Type st = typeof(MovingSituation).GetNestedType("NPCsMovingToActiveLot", BindingFlags.Public | BindingFlags.NonPublic);
                ConstructorInfo ctor = st == null ? null : st.GetConstructor(inst, null, new Type[] { typeof(MovingSituation) }, null);
                MethodInfo reached = st == null ? null : st.GetMethod("ReachedLot", inst, null, new Type[] { typeof(Sim), typeof(float) }, null);
                if (ctor == null || reached == null) throw new McpException(sw + "_force: MovingSituation+NPCsMovingToActiveLot(.ctor / ReachedLot) not found");
                // NewSims [null]: EA's OnMovingRouteToLotComplete reaches AddMovingBuffsToSim(null) and throws (the NPC's home has a household)
                MovingSituation m = new MovingSituation(sMhxLot, new List<Sim>(new Sim[] { sMhxA }), new List<Sim>(new Sim[] { null }));
                object child = ctor.Invoke(new object[] { m });
                string thrown = "nothing";
                sMhxBase = (int[])MhxCounters().Clone();
                MhxReachFn reachFn = (MhxReachFn)Delegate.CreateDelegate(typeof(MhxReachFn), child, reached);  // bind-ok: private non-virtual method of NPCsMovingToActiveLot; MethodInfo.Invoke on the swapped body throws TargetException
                try { reachFn(sMhxA, 0f); }
                catch (ResetException) { throw; }
                catch (Exception e) { thrown = e.GetType().Name; }  // a delegate call throws EA's exception itself (no TargetInvocationException wrap)
                sMhxAfter = (int[])MhxCounters().Clone();
                bool exited = m.SituationExited;
                if (!exited) m.Exit();  // the repro's own cleanup of the move EA left live
                sMhxBug = thrown != "nothing" && !exited; sMhxFix = thrown == "nothing" && exited;
                sMhxFacts = "EA's NPCsMovingToActiveLot.ReachedLot threw inside (AddMovingBuffsToSim(null)); thrown out: " + thrown + "; move ended by EA's Exit " + (exited ? "yes" : "no");
                Dictionary<string, object> t = Util.Obj();
                t["thrown_out"] = thrown; t["exited"] = exited;
                return t;
            }
            return MhxRead(sw, 23330, 23337, a);
        }

        static object ForceMoveFlagKeep(Args a)
        {
            RequireLive();
            const string sw = "moveflagkeep";
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                MhxNoMove(sw);
                List<Sim> l = MhxNpcs();
                if (l.Count < 2) throw new McpException(sw + "_force: fewer than two instantiated NPCs with a home lot");
                sMhxA = l[0]; sMhxB = l[1]; sMhxAfter = null;
                sMhxBase = (int[])MhxCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["npcs"] = sMhxA.FullName + ", " + sMhxB.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sMhxA == null || sMhxB == null) throw new McpException(sw + "_force: run op setup first");
                MovingSituation m1 = new MovingSituation(sMhxA.Household.LotHome, new List<Sim>(new Sim[] { sMhxA }), new List<Sim>());
                MovingSituation m2 = new MovingSituation(sMhxB.Household.LotHome, new List<Sim>(new Sim[] { sMhxB }), new List<Sim>());
                bool flag;
                try
                {
                    sMhxBase = (int[])MhxCounters().Clone();
                    m1.Exit();  // EA's CleanUp clears the flag while m2 still walks
                    flag = MovingSituation.MovingInProgress;
                    sMhxAfter = (int[])MhxCounters().Clone();
                }
                finally { if (!m2.SituationExited) m2.Exit(); }
                sMhxBug = !flag; sMhxFix = flag;
                sMhxFacts = "two NPC moves, the first ended by EA's Exit while the second still walks; MovingInProgress " + (flag ? "true" : "false")
                    + " (after the second ended: " + (MovingSituation.MovingInProgress ? "true" : "false") + ")";
                Dictionary<string, object> t = Util.Obj();
                t["moving_in_progress"] = flag;
                return t;
            }
            return MhxRead(sw, 23333, 23338, a);
        }
    }
}
