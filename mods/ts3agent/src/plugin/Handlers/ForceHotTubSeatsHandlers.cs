using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hottubseats_force (repro hottubseats-force, docs/2157): EA's hot tub GetIn routes arrivals to taken seats, lets more Sims
    // head for a tub than it has seats, and an arriving NPC pushes ChangeSeat onto a household Sim's player order.
    //   {op: "setup"}    the hot tub nearest the active Sim (bought by the step before), the active Sim H and the nearest NPCs
    //                    (seats + 2: fillers, one evicting NPC, three arrivals), all stood next to the tub with setup_sims' own
    //                    helper (motives and moodlets kept, autonomy off; autonomy {enabled: true} restores it).
    //   {op: "seed"}     player orders (non-autonomous GetIn) for H and seats - 2 fillers: the tub ends with one free seat.
    //   {op: "state"}    seats, Sims using the tub, H seated, ready (= seats - 1 seated with H), evict done.
    //   {op: "evict"}    case (c): an autonomous GetIn of the evicting NPC asks EA's MoveSimToDifferentSeat for H's seat (in a
    //                    script task: EA waits there for the seat). Off: EA pushes ChangeSeat on H and H moves. On: not pushed.
    //   {op: "trigger"}  cases (a) and (b), part 1: autonomous GetIn pushed on arrivals A1 and A2 (EA's InteractionQueue.Add).
    //   {op: "trigger3"} part 2, once A1 and A2 walk: autonomous GetIn pushed on A3; EA's Add runs the GetIn test (one free seat,
    //                    two Sims on their way). Off: added. On: refused.
    //   {op: "read"}     line "hottubseats force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //   {op: "undo"}     resets the Sims used (they leave the tub) and, with destroy: true, removes the tub.
    public static partial class Handlers
    {
        delegate bool HtfMoveFn(HotTubSeat seat);
        static void RegisterForceHotTubSeats() { Dispatcher.Register("hottubseats_force", ForceHotTubSeats); }

        const int kHtfPlanWould = 28680, kHtfPlanFree = 28681, kHtfTestWould = 28683, kHtfTestRefused = 28684, kHtfSeatWould = 28685,
            kHtfSeatKept = 28686, kHtfErr = 28687;
        static HotTubBase sHtfTub;
        static Sim sHtfH, sHtfE;
        static List<Sim> sHtfFill = new List<Sim>(), sHtfArr = new List<Sim>();
        static int[] sHtfEvBase, sHtfEvAfter, sHtfTrBase;
        static bool sHtfEvDone, sHtfMoved, sHtfA3Added;
        static int sHtfA3Seated;
        static object sHtfHSeatBefore;

        static int[] HtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static HotTubBase.GetIn HtfGetIn(Sim s, bool autonomous)
        {
            return HotTubBase.GetIn.Singleton.CreateInstance(sHtfTub, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), autonomous, true) as HotTubBase.GetIn;
        }

        static object ForceHotTubSeats(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sHtfTub != null; HtfUndo(a.Bool("destroy", false)); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                HtfUndo(false);
                Sim h = Util.ActiveSim();
                if (h == null) throw new McpException("hottubseats_force: no active Sim");
                HotTubBase tub = null; float best = float.MaxValue;
                foreach (HotTubBase t in Sims3.Gameplay.Queries.GetObjects<HotTubBase>())
                {
                    if (t == null || t.HasBeenDestroyed || !t.InWorld) continue;
                    float d = (t.Position - h.Position).LengthSqr();
                    if (d < best) { best = d; tub = t; }
                }
                if (tub == null) throw new McpException("hottubseats_force: no hot tub in the world (buy_object type HotTubBase first)");
                int seats = tub.SeatingGroup.Count;
                if (seats < 3) throw new McpException("hottubseats_force: the tub has " + seats + " seats, needs 3 or more");
                List<Sim> npcs = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || s.IsSelectable) continue;
                    if (s.Household == Household.ActiveHousehold || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove) continue;
                    if (s.Service != null) continue;
                    npcs.Add(s);
                }
                Vector3 at = tub.Position;
                npcs.Sort(delegate(Sim x, Sim y) { return (x.Position - at).LengthSqr().CompareTo((y.Position - at).LengthSqr()); });
                int need = seats + 2;
                if (npcs.Count < need) throw new McpException("hottubseats_force: " + npcs.Count + " NPCs in the world, need " + need + " (spawn_sims first)");
                sHtfTub = tub; sHtfH = h;
                for (int i = 0; i < seats - 2; i++) sHtfFill.Add(npcs[i]);
                sHtfE = npcs[seats - 2];
                for (int i = seats - 1; i < need; i++) sHtfArr.Add(npcs[i]);
                List<Sim> all = new List<Sim>(); all.Add(h); all.AddRange(sHtfFill); all.Add(sHtfE); all.AddRange(sHtfArr);
                Vector3 spot = at; spot.x += 2.5f;
                Dictionary<string, object> r = Util.Obj();
                r["tub"] = tub.ObjectId.ToString(); r["seats"] = seats; r["household"] = h.FullName;
                r["sims"] = SetupSimsAt(all, null, spot, true, false, false, false);
                return r;
            }
            if (sHtfTub == null || sHtfTub.HasBeenDestroyed) throw new McpException("hottubseats_force: run op setup first");
            if (op == "seed")
            {
                int added = 0;
                List<Sim> seed = new List<Sim>(); seed.Add(sHtfH); seed.AddRange(sHtfFill);
                foreach (Sim s in seed) if (s.InteractionQueue.Add(HtfGetIn(s, false))) added++;
                Dictionary<string, object> r = Util.Obj(); r["added"] = added; r["of"] = seed.Count;
                return r;
            }
            if (op == "state")
            {
                int seats = sHtfTub.SeatingGroup.Count, used = sHtfTub.UseCount;
                bool hIn = sHtfTub.IsActorUsingMe(sHtfH) && sHtfH.Posture is HotTubPosture;
                Dictionary<string, object> r = Util.Obj();
                r["seats"] = seats; r["using"] = used; r["household_seated"] = hIn; r["ready"] = hIn && used == seats - 1; r["evict_done"] = sHtfEvDone;
                return r;
            }
            if (op == "evict")
            {
                HotTubSeat seat = sHtfTub.PartComponent.GetPartSimIsIn(sHtfH) as HotTubSeat;
                if (seat == null) throw new McpException("hottubseats_force: the household Sim is not in a seat yet (op state until ready)");
                MethodInfo move = typeof(HotTubBase.GetIn).GetMethod("MoveSimToDifferentSeat", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (move == null) throw new McpException("hottubseats_force: GetIn.MoveSimToDifferentSeat not found");
                HotTubBase.GetIn gi = HtfGetIn(sHtfE, true);
                sHtfHSeatBefore = seat; sHtfEvDone = false; sHtfMoved = false;
                sHtfEvBase = (int[])HtfCounters().Clone();
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { ((HtfMoveFn)Delegate.CreateDelegate(typeof(HtfMoveFn), gi, move))(seat); } catch (Exception) { }  // bind-ok: concrete; hooked, so Invoke would throw
                    sHtfEvAfter = (int[])HtfCounters().Clone();
                    object now = sHtfH.HasBeenDestroyed ? null : sHtfTub.PartComponent.GetPartSimIsIn(sHtfH);
                    sHtfMoved = now != null && now != sHtfHSeatBefore;
                    sHtfEvDone = true;
                }));
                Dictionary<string, object> r = Util.Obj(); r["started"] = true; r["evicting"] = sHtfE.FullName; r["household"] = sHtfH.FullName;
                return r;
            }
            if (op == "trigger")
            {
                sHtfTrBase = (int[])HtfCounters().Clone();
                int added = 0;
                for (int i = 0; i < 2; i++) if (sHtfArr[i].InteractionQueue.Add(HtfGetIn(sHtfArr[i], true))) added++;
                Dictionary<string, object> r = Util.Obj(); r["added"] = added;
                return r;
            }
            if (op == "trigger3")
            {
                sHtfA3Seated = sHtfTub.UseCount;
                sHtfA3Added = sHtfArr[2].InteractionQueue.Add(HtfGetIn(sHtfArr[2], true));
                Dictionary<string, object> r = Util.Obj(); r["added"] = sHtfA3Added; r["using"] = sHtfA3Seated;
                return r;
            }
            if (op != "read") throw new McpException("hottubseats_force: op setup|seed|state|evict|trigger|trigger3|read|undo");
            if (!sHtfEvDone || sHtfEvAfter == null || sHtfTrBase == null) throw new McpException("hottubseats_force: run evict (until evict_done), trigger and trigger3 before read");
            int[] now2 = HtfCounters();
            int seatWould = sHtfEvAfter[kHtfSeatWould] - sHtfEvBase[kHtfSeatWould], seatKept = sHtfEvAfter[kHtfSeatKept] - sHtfEvBase[kHtfSeatKept];
            int planWould = now2[kHtfPlanWould] - sHtfTrBase[kHtfPlanWould], planFree = now2[kHtfPlanFree] - sHtfTrBase[kHtfPlanFree];
            int testWould = now2[kHtfTestWould] - sHtfTrBase[kHtfTestWould], testRef = now2[kHtfTestRefused] - sHtfTrBase[kHtfTestRefused];
            int err = now2[kHtfErr] - sHtfEvBase[kHtfErr];
            bool? on = ModOn("hottubseats");
            string verdict = err > 0 ? "NOBUG"
                : seatWould > 0 && sHtfMoved && testWould > 0 && sHtfA3Added && planWould > 0 && seatKept == 0 && testRef == 0 && planFree == 0 ? "BROKEN"
                : seatKept > 0 && !sHtfMoved && testRef > 0 && !sHtfA3Added && planFree > 0 && seatWould == 0 && testWould == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hottubseats force (switch " + (on == true ? "on" : "off") + "): " + sHtfTub.SeatingGroup.Count + " seats; evict: household Sim moved "
                + sHtfMoved + ", seat would " + seatWould + ", kept " + seatKept + "; arrivals: plan would " + planWould + ", planned free " + planFree
                + "; third arrival with " + sHtfA3Seated + " using: added " + sHtfA3Added + ", test would " + testWould + ", refused " + testRef
                + "; errors " + err + "; verdict: " + verdict;
            res["seat_would_28685"] = seatWould; res["seat_kept_28686"] = seatKept; res["plan_would_28680"] = planWould; res["plan_free_28681"] = planFree;
            res["test_would_28683"] = testWould; res["test_refused_28684"] = testRef; res["errors_28687"] = err;
            return res;
        }

        static void HtfUndo(bool destroy)
        {
            List<Sim> all = new List<Sim>(); if (sHtfH != null) all.Add(sHtfH); all.AddRange(sHtfFill); if (sHtfE != null) all.Add(sHtfE); all.AddRange(sHtfArr);
            foreach (Sim s in all) { try { if (s != null && !s.HasBeenDestroyed) s.SetObjectToReset(); } catch (Exception) { } }
            if (destroy && sHtfTub != null && !sHtfTub.HasBeenDestroyed) { try { sHtfTub.Destroy(); } catch (Exception) { } }
            sHtfTub = null; sHtfH = sHtfE = null; sHtfFill.Clear(); sHtfArr.Clear();
            sHtfEvBase = sHtfEvAfter = sHtfTrBase = null; sHtfEvDone = sHtfMoved = sHtfA3Added = false; sHtfHSeatBefore = null;
        }
    }
}
