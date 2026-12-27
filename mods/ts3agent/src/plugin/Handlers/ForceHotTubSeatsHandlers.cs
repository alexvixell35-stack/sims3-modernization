using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hottubseats_force (repro hottubseats-force, docs/2157): EA's hot tub GetIn routes arrivals to taken seats, lets more Sims
    // head for a tub than it has seats, and an arriving NPC pushes ChangeSeat onto a household Sim's player order.
    //   {op: "setup"}    the hot tub nearest the active Sim (bought by the step before), the active Sim H and the nearest NPCs
    //                    (seats + 2: fillers, one evicting NPC, three arrivals), all stood next to the tub with setup_sims' own
    //                    helper (motives and moodlets kept, autonomy off; autonomy {enabled: true} restores it).
    //   {op: "seed"}     player order (non-autonomous GetIn) for H; once H sits, the seats - 2 fillers hold a seat each without
    //                    sitting in it (EA's seat and use list say so): seated guests get out again before the tub is full.
    //   {op: "state"}    seats, Sims using the tub, H seated, ready (= seats - 1 seated with H), evict done.
    //   {op: "evict"}    case (c): an autonomous GetIn of the evicting NPC asks EA's MoveSimToDifferentSeat for H's seat (in a
    //                    script task: EA waits there for the seat). Off: EA pushes ChangeSeat on H and H moves. On: not pushed.
    //   {op: "trigger"}  cases (a) and (b), part 1: autonomous GetIn pushed on arrivals A1 and A2 (EA's InteractionQueue.Add).
    //   {op: "trigger3"} part 2, asked by the task of op trigger once A1 and A2 walk: autonomous GetIn pushed on A3; EA's Add runs the GetIn test (one free seat,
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
        static bool sHtfEvDone, sHtfMoved, sHtfA3Added, sHtfA3Asked;
        static int sHtfA3Seated;
        static object sHtfHSeatBefore;

        static int[] HtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool HtfGone(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.SimDescription == null; }

        static List<Sim> HtfAll()
        {
            List<Sim> l = new List<Sim>(); l.Add(sHtfH); l.AddRange(sHtfFill); l.Add(sHtfE); l.AddRange(sHtfArr);
            return l;
        }

        static Sim HtfOther()
        {
            List<Sim> used = HtfAll();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (!HtfGone(s) && s.InWorld && !s.IsSelectable && s.Household != Household.ActiveHousehold && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && !used.Contains(s))
                {
                    s.Autonomy.IncrementAutonomyDisabled();
                    s.GreetSimOnLot(sHtfTub.LotCurrent);
                    return s;
                }
            throw new McpException("hottubseats_force: no NPC left to take the place of one who is gone");
        }

        // Next to the tub? If not he is put there: the lot and the room of a Sim change with the next tick, so ask again.
        static bool HtfThere(Sim s)
        {
            if (s.LotCurrent == sHtfTub.LotCurrent && (s.Position - sHtfTub.Position).Length() < 12f) return true;
            s.InteractionQueue.CancelAllInteractions();
            GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(sHtfTub.Position), false);
            return false;
        }

        // Each filler gets a free seat and a place in the use list, as EA's SitDown writes them; seats that hold a filler stay as they are.
        static void HtfHold()
        {
            List<PartData> seats = new List<PartData>(sHtfTub.PartComponent.PartDataList.Values);
            for (int i = 0; i < sHtfFill.Count; i++)
            {
                if (HtfGone(sHtfFill[i])) { HtfLet(sHtfFill[i]); sHtfFill[i] = HtfOther(); }
                Sim s = sHtfFill[i];
                if (seats.Exists(delegate(PartData p) { return p.ContainedSim == s; })) continue;
                PartData free = seats.Find(delegate(PartData p) { return !p.InUse; });
                if (free == null) return;
                free.SetContainedSim(s, sHtfTub.PartComponent);
                sHtfTub.AddToUseList(s);
            }
        }

        static void HtfLet(Sim s)
        {
            foreach (PartData p in sHtfTub.PartComponent.PartDataList.Values) if (p.ContainedSim == s) p.SetContainedSim(null, sHtfTub.PartComponent);
            sHtfTub.RemoveFromUseList(s);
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
                    if (s.Service != null || s.SimDescription.AssignedRole != null) continue;  // a paparazzo walks off after a celebrity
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
                foreach (Sim s in all) if (s != h) s.GreetSimOnLot(tub.LotCurrent);  // else the NPCs leave the home lot before they reach the tub
                return r;
            }
            if (sHtfTub == null || sHtfTub.HasBeenDestroyed) throw new McpException("hottubseats_force: run op setup first");
            if (op == "seed")
            {
                int added = 0;
                string away = "";
                for (int i = 0; i < sHtfFill.Count; i++) if (HtfGone(sHtfFill[i])) sHtfFill[i] = HtfOther();  // the game can take a townie off the map
                if (HtfGone(sHtfE)) sHtfE = HtfOther();
                for (int i = 0; i < sHtfArr.Count; i++) if (HtfGone(sHtfArr[i])) sHtfArr[i] = HtfOther();
                foreach (Sim s in HtfAll()) if (!sHtfFill.Contains(s) && !HtfThere(s)) away += " " + s.FullName;
                if (away.Length > 0) throw new McpException("hottubseats_force: not at the tub yet:" + away);
                List<Sim> seed = new List<Sim>(); seed.Add(sHtfH);
                sHtfH.Motives.MaxEverything(); sHtfH.Motives.SetValue(CommodityKind.Fun, -60f); sHtfH.Motives.SetValue(CommodityKind.Hygiene, -20f);  // else H has enough of the tub at once
                foreach (Sim s in seed) if (s.InteractionQueue.Add(HtfGetIn(s, false))) added++;
                Dictionary<string, object> r = Util.Obj(); r["added"] = added; r["of"] = seed.Count;
                return r;
            }
            if (op == "state")
            {
                bool hIn = sHtfTub.IsActorUsingMe(sHtfH) && sHtfH.Posture is HotTubPosture;
                if (sHtfTub.Repairable.Broken) sHtfTub.Repairable.ForceRepaired(sHtfH);
                if (hIn && sHtfEvBase == null) HtfHold();
                int seats = sHtfTub.SeatingGroup.Count, used = sHtfTub.UseCount;
                bool order = sHtfH.CurrentInteraction != null && !sHtfH.CurrentInteraction.Autonomous && !(sHtfH.CurrentInteraction is HotTubBase.GetIn);  // H relaxes there by a player order: only that one is protected
                if (hIn && !order && sHtfEvBase == null && sHtfH.InteractionQueue.Count == 0) sHtfH.InteractionQueue.Add(HotTubBase.Relax.Singleton.CreateInstance(sHtfTub, sHtfH, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                Dictionary<string, object> r = Util.Obj();
                r["seats"] = seats; r["using"] = used; r["household_seated"] = hIn; r["ready"] = hIn && order && used == seats - 1; r["evict_done"] = sHtfEvDone;
                if (!sHtfEvDone && sHtfEvBase == null && !(hIn && used == seats - 1))  // still filling: an order that ended without a seat is given again
                {
                    List<Sim> wait = new List<Sim>(); wait.Add(sHtfH);
                    foreach (Sim s in wait)
                        if (!HtfGone(s) && !sHtfTub.IsActorUsingMe(s) && s.InteractionQueue.Count == 0 && HtfThere(s)) s.InteractionQueue.Add(HtfGetIn(s, false));
                }
                List<object> who = new List<object>();
                List<Sim> seed = new List<Sim>(); seed.Add(sHtfH);
                foreach (Sim s in seed)
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) { who.Add("a Sim is gone"); continue; }
                    string q = "";
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList) q += " " + i.GetType().Name;
                    string seat = "";
                    foreach (Sims3.Gameplay.ObjectComponents.PartData p in new List<Sims3.Gameplay.ObjectComponents.PartData>(sHtfTub.PartComponent.PartDataList.Values))
                    {
                        if (p == null || p.RoutingSlot == null || p.RoutingSlot.Length == 0) { seat += " no slot"; continue; }
                        Route rt = s.CreateRoute();
                        rt.PlanToSlot(sHtfTub, p.RoutingSlot[0]);
                        seat += " " + (p.InUse ? "taken" : rt.PlanResult.mType.ToString());
                    }
                    who.Add(s.FullName + " " + (s.Position - sHtfTub.Position).Length().ToString("0.0") + " m, same lot " + (s.LotCurrent == sHtfTub.LotCurrent) + ", " + (s.Posture == null ? "-" : s.Posture.GetType().Name) + ", seats:" + seat + ", now " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name) + ", exit " + s.ExitReason + ", queue:" + q);
                }
                r["who"] = who;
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
                // two minutes have gone by since the setup: guests go home, and a tub in use can break
                string away = "", no = "";
                for (int i = 0; i < sHtfArr.Count; i++)
                {
                    if (HtfGone(sHtfArr[i])) sHtfArr[i] = HtfOther();
                    if (!HtfThere(sHtfArr[i])) away += " " + sHtfArr[i].FullName;
                    sHtfArr[i].GreetSimOnLot(sHtfTub.LotCurrent);
                }
                if (away.Length > 0) throw new McpException("hottubseats_force: not at the tub yet:" + away);
                if (sHtfTub.Repairable.Broken) sHtfTub.Repairable.ForceRepaired(sHtfH);
                sHtfTrBase = (int[])HtfCounters().Clone();
                int added = 0;
                for (int i = 0; i < 2; i++)
                {
                    HotTubBase.GetIn gi = HtfGetIn(sHtfArr[i], true);
                    if (sHtfArr[i].InteractionQueue.HasInteractionOfType(HotTubBase.GetIn.Singleton) || sHtfArr[i].InteractionQueue.Add(gi)) { added++; continue; }
                    InteractionInstanceParameters ip = gi.GetInteractionParameters(); GreyedOutTooltipCallback tip = null;
                    no += " " + sHtfArr[i].FullName + ": " + gi.InteractionDefinition.Test(ref ip, ref tip) + (tip == null ? "" : " (" + tip() + ")") + ", wears " + sHtfArr[i].CurrentOutfitCategory + ", orders " + sHtfArr[i].InteractionQueue.Count + ";";
                }
                if (added < 2) throw new McpException("hottubseats_force: the arrivals have not taken the order yet:" + no + " broken " + sHtfTub.Repairable.Broken + ", using " + sHtfTub.UseCount);
                sHtfA3Asked = false;
                HotTubBase tub = sHtfTub;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    // the third one asks as soon as the first has planned its walk: from beside the tub it sits within seconds
                    int[] first = sHtfTrBase;
                    for (int n = 0; n < 1800 && sHtfTub == tub; n++)
                    {
                        int[] at = HtfCounters();
                        if (at[kHtfPlanWould] + at[kHtfPlanFree] > first[kHtfPlanWould] + first[kHtfPlanFree]) break;
                        Simulator.Sleep(1u);
                    }
                    if (sHtfTub != tub) return;
                    sHtfA3Seated = tub.UseCount;
                    sHtfA3Added = sHtfArr[2].InteractionQueue.Add(HtfGetIn(sHtfArr[2], true));
                    sHtfA3Asked = true;
                }));
                Dictionary<string, object> r = Util.Obj(); r["added"] = added;
                return r;
            }
            if (op == "trigger3")
            {
                if (!sHtfA3Asked) throw new McpException("hottubseats_force: the third arrival has not asked yet");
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
                + ", now in the tub " + ((sHtfTub.IsActorUsingMe(sHtfArr[0]) ? 1 : 0) + (sHtfTub.IsActorUsingMe(sHtfArr[1]) ? 1 : 0)) + "; third arrival with " + sHtfA3Seated + " using: added " + sHtfA3Added + ", test would " + testWould + ", refused " + testRef
                + "; errors " + err + "; verdict: " + verdict;
            res["seat_would_28685"] = seatWould; res["seat_kept_28686"] = seatKept; res["plan_would_28680"] = planWould; res["plan_free_28681"] = planFree;
            res["test_would_28683"] = testWould; res["test_refused_28684"] = testRef; res["errors_28687"] = err;
            return res;
        }

        static void HtfUndo(bool destroy)
        {
            List<Sim> all = new List<Sim>(); if (sHtfH != null) all.Add(sHtfH); all.AddRange(sHtfFill); if (sHtfE != null) all.Add(sHtfE); all.AddRange(sHtfArr);
            if (sHtfTub != null && !sHtfTub.HasBeenDestroyed) foreach (Sim s in sHtfFill) if (s != null) HtfLet(s);
            foreach (Sim s in all) { try { if (s != null && !s.HasBeenDestroyed) s.SetObjectToReset(); } catch (Exception) { } }
            if (destroy && sHtfTub != null && !sHtfTub.HasBeenDestroyed) { try { sHtfTub.Destroy(); } catch (Exception) { } }
            sHtfTub = null; sHtfH = sHtfE = null; sHtfFill.Clear(); sHtfArr.Clear();
            sHtfEvBase = sHtfEvAfter = sHtfTrBase = null; sHtfEvDone = sHtfMoved = sHtfA3Added = false; sHtfHSeatBefore = null;
        }
    }
}
