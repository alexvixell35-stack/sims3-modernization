using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Seating;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros of ts3fixes rslot (RouteSlot.cs, docs/981): rslotfull-force, rslotclaim-force, rslotnear-force,
    // rslotlist-force, rslothide-force, rslotdust-force. Test set-up only. The walks are EA's own methods, run on the Sim's
    // own thread from an autonomous interaction (the fix's hooks need Simulator.CurrentTask == the Sim and treat a
    // non-autonomous action as a player order).
    // rslot_force {op: "setup", case: full|claim|near|list|hide|dust, who: "npc"|"hh"}: on the active household's home lot,
    //   picks the object (a bed with two or more sides; dust: a sofa or picnic table with two or more seats; hide: a seat
    //   or bed a pet can hide under, two or more free parts) and the Sim (npc: a human, or for hide a pet, outside the
    //   active household; hh: one of the active household), teleports it next to the object (autonomy off), snapshots the
    //   counters. list also picks a second human, the walker.
    // {op: "trigger"}: queues the case's walk (hide: EA's HideUnderObject, autonomous). {op: "state"}: done true when the walk
    //   ended. {op: "read"}: "line" = "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|LEFT ALONE|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceRouteSlot() { Dispatcher.Register("rslot_force", ForceRouteSlot); }

        // per case: switch, would, fixed, cases, exempt (RouteSlot.cs counters); errors 6610 is shared
        static readonly string[] kRsfCases = { "full", "claim", "near", "list", "hide", "dust" };
        static readonly int[,] kRsfSlots = { { 6582, 6581, 6580, 6584 }, { 6595, 6594, 6590, 6596 }, { 6602, 6601, 6600, 6605 },
            { 6614, 6613, 6612, 6615 }, { 6702, 6701, 6700, 6703 }, { 6712, 6711, 6710, 6713 } };
        const int kRsfErrors = 6610, kRsfClaimSelf = 6591;

        static string sRsfCase = "", sRsfWho = "", sRsfFacts = "", sRsfVerdictHint = "";
        static Sim sRsfSim, sRsfWalker;
        static GameObject sRsfTarget;
        static int[] sRsfC0;
        static bool sRsfDone, sRsfQueued;
        static InteractionInstance sRsfHide;
        static SimDescription sRsfDesc;   // hide: the pet, also after it was sent home
        static string sRsfTrace = "";
        static RsfWalk sRsfWalk;
        static int sRsfWait;

        static int[] RsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6713) throw new McpException("rslot_force: ts3fixes counters 6580-6713 missing (ts3fixes without rslot loaded?)");
            return c;
        }

        static int RsfIndex(string k)
        {
            int i = Array.IndexOf(kRsfCases, k);
            if (i < 0) throw new McpException("rslot_force: case must be one of full, claim, near, list, hide, dust");
            return i;
        }

        static List<PartData> RsfParts(GameObject o)
        {
            return o != null && o.PartComponent != null ? o.PartComponent.GetParts() : null;
        }

        static bool RsfAllFree(List<PartData> ps)
        {
            if (ps == null || ps.Count < 2) return false;
            foreach (PartData p in ps)
                if (p == null || p.InUse || p.RouteTarget == null || p.RoutingSlot == null || p.RoutingSlot.Length == 0) return false;
            return true;
        }

        // The bug is the walk to the first seat; against a wall or a table EA has to take another one.
        static bool RsfFirstSeatOpen(GameObject o)
        {
            foreach (PartData p in RsfParts(o))
            {
                if (Array.IndexOf(p.RoutingSlot, Slot.RoutingSlot_0) < 0) continue;
                Route r = Sim.ActiveActor.CreateRoute();
                r.DoRouteFail = false;
                return r.PlanToSlot(p.RouteTarget, p.RoutingSlot[0]).Succeeded();
            }
            return false;
        }

        // hide: the seat the pet itself can walk to, from where it stands
        static GameObject RsfPetSeat(Sim s)
        {
            string why = "";
            List<GameObject> all = new List<GameObject>(s.LotCurrent.GetObjects<GameObject>());
            all.Sort(delegate(GameObject x, GameObject y) { return (y.IsOutside ? 1 : 0) - (x.IsOutside ? 1 : 0); });  // the bed bought for the test stands free in the yard
            foreach (GameObject o in all)
            {
                if (o == null || o.HasBeenDestroyed || !o.InWorld || !RsfAllFree(RsfParts(o)) || !(o.Sittable != null || o is IBed) || !o.CanPetSitUnder || o is IMurphyBed) continue;
                why += "; " + o.GetType().Name + (o.IsOutside ? " outside" : " room " + o.RoomId);
                foreach (PartData p in RsfParts(o))
                    foreach (Slot sl in p.RoutingSlot)
                    {
                        SitData sd = p as SitData;
                        if (sd != null && sd.GetSitDirection(sl) != SitDirection.N) continue;  // EA walks to the front slot only
                        Route r = s.CreateRoute();
                        r.DoRouteFail = false;
                        if (r.PlanToSlot(o, sl).Succeeded()) return o;
                        why += " " + r.PlanResult.mType;
                    }
            }
            throw new McpException("rslot_force trigger: " + s.FullName + " (room " + s.RoomId + ", outside " + s.IsOutside + ") can walk to no seat yet" + why);
        }

        // hide: a seat no part of which can be walked to shows no walk, only the plans
        static bool RsfAnySeatOpen(GameObject o)
        {
            foreach (PartData p in RsfParts(o))
                foreach (Slot sl in p.RoutingSlot)
                {
                    Route r = Sim.ActiveActor.CreateRoute();
                    r.DoRouteFail = false;
                    if (r.PlanToSlot(p.RouteTarget, sl).Succeeded()) return true;
                }
            return false;
        }

        static GameObject RsfPickTarget(Lot lot, string k)
        {
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed || !o.InWorld || !RsfAllFree(RsfParts(o))) continue;
                if (k == "dust") { if ((o is MultiSeatObject || o is PicnicTable) && RsfFirstSeatOpen(o)) return o; continue; }
                if (k == "hide") { if ((o.Sittable != null || o is IBed) && o.CanPetSitUnder && !(o is IMurphyBed) && RsfAnySeatOpen(o)) return o; continue; }
                if (o is IBed && !(o is IMurphyBed)) return o;
            }
            return null;
        }

        static bool RsfFree(Sim x, bool pet)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.Household != null
                && (pet ? x.IsPet && x.SimDescription.ChildOrAbove : x.SimDescription.IsHuman && x.SimDescription.TeenOrAbove)
                && !x.IsInBeingRiddenPosture && x.SimDescription.AssignedRole == null;  // a paparazzo walks off after a celebrity
        }

        static Sim RsfPickSim(Household hh, bool wantHh, bool pet, Sim not)
        {
            foreach (Sim x in new List<Sim>(LotManager.Actors))
            {
                if (x == not || !RsfFree(x, pet) || (pet && !x.SimDescription.IsCat)) continue;  // EA's tuning refuses the hide order for dogs
                bool inHh = x.Household == hh;
                if (wantHh ? inHh : !inHh && !x.IsSelectable && x != PlumbBob.SelectedActor) return x;
            }
            return null;
        }

        static object ForceRouteSlot(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = RsfCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                string k = a.Str("case", "");
                RsfIndex(k);
                bool hhArm = a.Str("who", "npc") == "hh";
                Household hh = Household.ActiveHousehold;
                Lot lot = hh != null ? hh.LotHome : null;
                if (lot == null) throw new McpException("rslot_force setup: no active household home lot");
                GameObject t = RsfPickTarget(lot, k);
                if (k == "hide") foreach (BedDouble b in lot.GetObjects<BedDouble>()) if (b.IsOutside && b.InWorld && RsfAllFree(RsfParts(b)) && b.CanPetSitUnder) t = b;
                if (t == null && k == "dust")  // somebody sat down at the table: they get up, and the step is asked again
                {
                    int users = 0;
                    foreach (PicnicTable p in lot.GetObjects<PicnicTable>())
                        foreach (Sim u in new List<Sim>(p.ActorsUsingMe)) if (u != null) { users++; u.InteractionQueue.CancelAllInteractions(); }
                    if (users > 0) throw new McpException("rslot_force setup: the picnic table is still in use by " + users);
                    string why = "";
                    foreach (PicnicTable p in lot.GetObjects<PicnicTable>())
                    {
                        why += "; " + p.GetType().Name + " in the world " + p.InWorld + ", parts";
                        foreach (PartData d in RsfParts(p)) { Route way = Sim.ActiveActor.CreateRoute(); way.DoRouteFail = false; why += " " + (d.InUse ? "used by " + d.ContainedSim : d.RoutingSlot == null || d.RoutingSlot.Length == 0 ? "no slot" : way.PlanToSlot(d.RouteTarget, d.RoutingSlot[0]).mType.ToString()); }
                    }
                    // a seat with something in front of it cannot be reached: the bought table goes to another spot of the yard, and the step is asked again
                    foreach (PicnicTable p in lot.GetObjects<PicnicTable>())
                        if (p.IsOutside) GlobalFunctions.PlaceAtGoodLocation(p, new World.FindGoodLocationParams(lot.GetRandomPosition(false, true)), false);
                    throw new McpException("rslot_force setup: no free table yet for " + Sim.ActiveActor.FullName + " (outside " + Sim.ActiveActor.IsOutside + ", at home " + (Sim.ActiveActor.LotCurrent == lot) + ", does " + Sim.ActiveActor.CurrentInteraction + ")" + why);
                }
                if (t == null) throw new McpException("rslot_force setup: no " + (k == "dust" ? "sofa or picnic table" : k == "hide" ? "seat or bed a pet can hide under" : "bed") + " with two or more free parts on " + lot.Name);
                Sim s = RsfPickSim(hh, hhArm, k == "hide", null);
                if (s == null) throw new McpException("rslot_force setup: no " + (k == "hide" ? "pet" : "teen-or-older human") + " " + (hhArm ? "in the active household" : "outside the active household") + " in the world" + (k == "hide" ? " (pet_adopt first)" : ""));
                Sim w = null;
                if (k == "list")
                {
                    w = RsfPickSim(hh, false, false, s);
                    if (w == null) w = RsfPickSim(hh, true, false, s);
                    if (w == null) throw new McpException("rslot_force setup: no second human for the walker");
                }
                Vector3 f = t.ForwardVector; f.y = 0f;
                if (f.LengthSqr() < 0.0001f) f = new Vector3(1f, 0f, 0f);
                f.Normalize();
                Vector3 spot = t.Position + f * 2f;
                List<Sim> move = new List<Sim>(); move.Add(s); if (w != null) move.Add(w);
                if (k == "hide")
                {
                    Vector3 good, dir;
                    if (GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(spot), out good, out dir)) spot = good;  // a cat inside a coffee table's footprint walks nowhere
                    if (!hhArm) s.GreetSimOnLot(lot);  // a pet nobody let in goes home
                }
                SetupSimsAt(move, lot, spot, true, true, true, false);
                sRsfCase = k; sRsfWho = hhArm ? "household" : "npc"; sRsfSim = s; sRsfWalker = w; sRsfTarget = t;
                sRsfTrace = ""; sRsfDesc = s.SimDescription; sRsfFacts = ""; sRsfVerdictHint = ""; sRsfDone = false; sRsfQueued = false; sRsfHide = null;
                sRsfC0 = (int[])c.Clone();
                r["sim"] = s.FullName; r["who"] = sRsfWho; r["target"] = t.GetType().Name; r["parts"] = RsfParts(t).Count;
                if (w != null) r["walker"] = w.FullName;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sRsfSim;
                if (s == null || sRsfTarget == null || !RsfFree(s, sRsfCase == "hide")) throw new McpException("rslot_force trigger: run setup first (the picked Sim is gone)");
                if (s.LotCurrent != sRsfTarget.LotCurrent) throw new McpException("rslot_force trigger: " + s.FullName + " is not on the object's lot yet (teleport not done)");
                if (sRsfCase == "hide") sRsfTarget = RsfPetSeat(s);
                if (!RsfAllFree(RsfParts(sRsfTarget)))
                {
                    foreach (Sim u in new List<Sim>(sRsfTarget.ActorsUsingMe)) if (u != null && u != s) u.InteractionQueue.CancelAllInteractions();  // somebody sat down after the setup
                    throw new McpException("rslot_force trigger: a part of " + sRsfTarget.GetType().Name + " is still in use");
                }
                s.InteractionQueue.CancelAllInteractions();
                InteractionPriority pr = new InteractionPriority(sRsfCase == "hide" ? InteractionPriorityLevel.RequiredNPCBehavior : InteractionPriorityLevel.High);  // a visiting pet's Go Home pushes a lower order out
                InteractionInstance ii;
                sRsfWait = 0;
                if (sRsfCase == "hide") ii = sRsfHide = Sim.HideUnderObject.Singleton.CreateInstance(sRsfTarget, s, pr, true, true);
                else
                {
                    if (sRsfWalker != null)
                    {
                        sRsfWalker.InteractionQueue.CancelAllInteractions();
                        RsfWalk wi = RsfWalk.Singleton.CreateInstance(sRsfTarget, sRsfWalker, pr, true, true) as RsfWalk;
                        wi.Role = "walker";
                        if (!sRsfWalker.InteractionQueue.Add(wi)) throw new McpException("rslot_force trigger: the game refused the walker's walk");
                    }
                    RsfWalk mi = RsfWalk.Singleton.CreateInstance(sRsfTarget, s, pr, true, true) as RsfWalk;
                    mi.Role = sRsfCase;
                    ii = sRsfWalk = mi;
                }
                if (ii == null || !s.InteractionQueue.Add(ii)) 
                {
                    string no = "no action";
                    if (ii != null) { InteractionInstanceParameters ip = ii.GetInteractionParameters(); GreyedOutTooltipCallback tip = null; no = ii.InteractionDefinition.Test(ref ip, ref tip).ToString(); InteractionTuning tu = ii.InteractionObjectPair != null ? ii.InteractionObjectPair.Tuning : null; if (tu != null) no += ", allowed for " + tu.Availability.AgeSpeciesAvailabilityFlags + ", it is " + s.SimDescription.Species + " " + s.SimDescription.Age; }
                    throw new McpException("rslot_force trigger: the game has not accepted the " + sRsfCase + " action for " + s.FullName + " yet: " + no + ", " + sRsfTarget.GetType().Name + " outside " + sRsfTarget.IsOutside + ", in the world " + sRsfTarget.InWorld + ", in use " + sRsfTarget.InUse);
                }
                sRsfQueued = true;
                r["queued"] = sRsfCase; r["actor"] = s.FullName;
                return r;
            }
            if (op == "state")
            {
                if (sRsfCase == "hide" && sRsfQueued && !sRsfDone && sRsfSim != null)
                {
                    if (sRsfSim.HasBeenDestroyed)  // sent home, out of the world: back beside the seat
                    {
                        sRsfTrace += " | gone";
                        Vector3 good, dir;
                        if (!GlobalFunctions.FindGoodLocation(sRsfTarget, new World.FindGoodLocationParams(sRsfTarget.Position), out good, out dir)) good = sRsfTarget.Position;
                        sRsfSim = sRsfDesc.CreatedSim ?? sRsfDesc.Instantiate(good);
                        if (sRsfWho == "npc") sRsfSim.GreetSimOnLot(sRsfTarget.LotCurrent);
                        sRsfHide = null; r["now"] = sRsfTrace;
                        r["done"] = false; r["case"] = sRsfCase; r["facts"] = "";
                        return r;
                    }
                    PartData at = sRsfTarget.PartComponent != null ? sRsfTarget.PartComponent.GetPartSimIsIn(sRsfSim) : null;
                    bool queued = sRsfHide != null && (sRsfSim.InteractionQueue.HasInteraction(sRsfHide) || sRsfSim.CurrentInteraction is Sim.HideUnderObject);  // the running order is not in the list
                    bool ran = c[kRsfSlots[RsfIndex("hide"), 2]] != sRsfC0[kRsfSlots[RsfIndex("hide"), 2]];
                    if (at == null && (sRsfWait < 4 || !ran && sRsfWait < 20) && RsfFree(sRsfSim, true))
                    {
                        // the pet's own plans pushed the order out, cut the walk short or keep running: order it again
                        ++sRsfWait;
                        if (!queued) { sRsfHide = Sim.HideUnderObject.Singleton.CreateInstance(sRsfTarget, sRsfSim, new InteractionPriority(InteractionPriorityLevel.RequiredNPCBehavior), true, true); sRsfSim.InteractionQueue.Add(sRsfHide); }
                        string way = "";
                        try
                        {
                            way = "at " + sRsfSim.Position + " room " + sRsfSim.RoomId + " (seat " + sRsfTarget.RoomId + "), exit " + sRsfSim.ExitReason + ", ways";
                            foreach (PartData p in RsfParts(sRsfTarget))
                            {
                                if (p.RoutingSlot == null) { way += " no slots"; continue; }
                                foreach (Slot sl in p.RoutingSlot) { Route w = sRsfSim.CreateRoute(); if (w == null) { way += " no route"; continue; } w.DoRouteFail = false; way += " " + sl + " " + w.PlanToSlot(sRsfTarget, sl).mType; }
                            }
                        }
                        catch (Exception e) { way += " " + e.GetType().Name; }
                        sRsfTrace += " | " + sRsfWait + (ran ? " ran" : "") + (queued ? " queued" : "") + " does " + sRsfSim.CurrentInteraction + ", " + way;
                        r["now"] = sRsfTrace.Length > 1400 ? sRsfTrace.Substring(0, 700) + " ... " + sRsfTrace.Substring(sRsfTrace.Length - 700) : sRsfTrace;
                    }
                    else if (at != null || !queued)
                    {
                        sRsfDone = true;
                        sRsfFacts = sRsfSim.FullName + " (" + sRsfWho + " pet) -> " + sRsfTarget.GetType().Name + " (" + RsfParts(sRsfTarget).Count + " free parts): " + (at != null ? "under a part after " : "not under a part after ") + (sRsfWait + 1) + " orders";
                    }
                }
                if (sRsfCase != "hide" && sRsfQueued && !sRsfDone && RsfFree(sRsfSim, false) && sRsfWalk != null)
                {
                    // a passer-by's own plans can push the order out or keep running: order it again, and after a while stop what the Sim does
                    Sim s = sRsfSim;
                    bool has = s.InteractionQueue.HasInteraction(sRsfWalk), runs = s.CurrentInteraction == sRsfWalk;
                    if (!runs && ++sRsfWait % 8 == 0) { s.SetObjectToReset(); has = false; }
                    if (!has)
                    {
                        string role = sRsfWalk.Role;
                        sRsfWalk = RsfWalk.Singleton.CreateInstance(sRsfTarget, s, new InteractionPriority(InteractionPriorityLevel.High), true, true) as RsfWalk;
                        sRsfWalk.Role = role;
                        s.InteractionQueue.Add(sRsfWalk);
                    }
                    r["now"] = s.FullName + (runs ? " walks" : " does " + s.CurrentInteraction) + ", at the table's lot " + (s.LotCurrent == sRsfTarget.LotCurrent) + ", waits " + sRsfWait;
                }
                r["done"] = sRsfDone; r["case"] = sRsfCase; r["facts"] = sRsfFacts;
                return r;
            }
            if (sRsfC0 == null) throw new McpException("rslot_force read: run setup and trigger first");
            int i = RsfIndex(sRsfCase);
            int dWould = c[kRsfSlots[i, 0]] - sRsfC0[kRsfSlots[i, 0]], dFixed = c[kRsfSlots[i, 1]] - sRsfC0[kRsfSlots[i, 1]];
            int dCases = c[kRsfSlots[i, 2]] - sRsfC0[kRsfSlots[i, 2]], dExempt = c[kRsfSlots[i, 3]] - sRsfC0[kRsfSlots[i, 3]];
            int dErr = c[kRsfErrors] - sRsfC0[kRsfErrors], dSelf = c[kRsfClaimSelf] - sRsfC0[kRsfClaimSelf];
            string sw = "rslot" + sRsfCase;
            bool on = ModOn(sw) == true || ModOn(sw + "hh") == true;
            string verdict = "NOBUG";
            if (sRsfDone)
            {
                bool broken = sRsfVerdictHint == "BROKEN", fixd = sRsfVerdictHint == "FIXED";
                if (sRsfCase == "hide") { broken = true; fixd = true; }  // EA's per-part loop vs one plan: told by the counters
                if (sRsfCase == "claim") broken = broken && dSelf > 0;
                // a household Sim with only the base switch on: the fix leaves it to EA's code on purpose
                // (claim: other walkers in town count too; that this Sim changed sides on the way is EA's own answer)
                if (on && dExempt > 0 && dWould == 0 && (dFixed == 0 || sRsfCase == "claim") && sRsfWho == "household" && ModOn(sw + "hh") != true && broken) verdict = "LEFT ALONE";
                else if (dWould > 0 && dFixed == 0 && broken) verdict = "BROKEN";
                else if (dFixed > 0 && dWould == 0 && fixd) verdict = "FIXED";
            }
            string line = sw + " force (switch " + (on ? "on" : "off") + "): " + sRsfWho + ", hh " + (ModOn(sw + "hh") == true ? "on" : "off") + ", "
                + (sRsfFacts.Length > 0 ? sRsfFacts : sRsfDone ? "no facts" : "walk not finished")
                + ", counters would +" + dWould + " fixed +" + dFixed + " cases +" + dCases + " exempt +" + dExempt + " errors +" + dErr
                + (sRsfCase == "claim" ? " own walk +" + dSelf : "") + "; verdict: " + verdict;
            DiagLine(line);
            if (sRsfSim != null && !sRsfSim.HasBeenDestroyed) sRsfSim.InteractionQueue.CancelAllInteractions();
            if (sRsfWalker != null && !sRsfWalker.HasBeenDestroyed) sRsfWalker.InteractionQueue.CancelAllInteractions();
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["cases"] = dCases; r["exempt"] = dExempt; r["errors"] = dErr;
            return r;
        }

        static float RsfFlat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return (a - b).Length(); }

        // a start 6-12 m from the object on its lot that the Sim can reach; otherRoom: one in another room if any (the walk then
        // has a portal, and with it a completed segment). Sim thread: stands the Sim there.
        static bool RsfFarStart(Sim s, GameObject t, bool otherRoom)
        {
            Vector3 best = Vector3.Invalid;
            float bestD = 0f;
            float[] radii = { 9f, 12f, 6f };
            foreach (float rad in radii)
                for (int k = 0; k < 16; k++)
                {
                    double ang = k * Math.PI / 8;
                    Vector3 p = t.Position + new Vector3((float)Math.Cos(ang) * rad, 0f, (float)Math.Sin(ang) * rad);
                    if (LotManager.GetLotAtPoint(p) != t.LotCurrent) continue;
                    p.y = t.Position.y;
                    Route rt = s.CreateRoute();
                    rt.PlanToPoint(p);
                    if (!rt.PlanResult.Succeeded() || RsfFlat(rt.PlanResult.mDestination, p) > 0.5f) continue;
                    p = rt.PlanResult.mDestination;
                    if (!otherRoom) { s.SetPosition(p); return true; }
                    s.SetPosition(p);
                    Simulator.Sleep(1);
                    if (s.RoomId != t.RoomId) return true;
                    if (rad > bestD) { bestD = rad; best = p; }
                }
            if (best == Vector3.Invalid) return false;
            s.SetPosition(best);
            return true;
        }

        static int RsfPartAt(List<PartData> ps, Vector3 pos)
        {
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < ps.Count; i++)
                foreach (Slot sl in ps[i].RoutingSlot)
                {
                    float d = (ps[i].RouteTarget.GetPositionOfSlot(sl) - pos).LengthSqr();
                    if (d < bd) { bd = d; best = i; }
                }
            return best;
        }

        static float RsfPathLen(Route rt)
        {
            if (!rt.PlanResult.Succeeded()) return float.MaxValue;
            float len = 0f;
            for (uint i = 0; i < rt.GetNumPaths(); i++) len += rt.GetPathLength(i);
            return len;
        }

        // The case's walk on the Sim's own thread. Sets sRsfFacts and the outcome hint (BROKEN / FIXED / "" = no case).
        internal static bool RsfRun(RsfWalk ii)
        {
            Sim s = ii.Actor;
            GameObject t = ii.Target;
            List<PartData> ps = RsfParts(t);
            string who = s.FullName + " (" + sRsfWho + ") -> " + t.GetType().Name + " (" + ps.Count + " parts)";
            if (ii.Role == "walker")
            {
                // the other Sim of the list case: from far away to the first slot of the first part (filed under the object by DoRoute)
                if (!RsfFarStart(s, t, false)) return false;
                int idx;
                return s.RouteToSlot(t, new Slot[] { ps[0].RoutingSlot[0] }, out idx);
            }
            Slot routed; PartData part;
            if (ii.Role == "full")
            {
                if (!RsfFarStart(s, t, false)) { sRsfFacts = who + ": no reachable start 6-12 m away"; sRsfDone = true; return false; }
                Sim other = RsfPickSim(Household.ActiveHousehold, false, false, s) ?? RsfPickSim(Household.ActiveHousehold, true, false, s);
                if (other == null) { sRsfFacts = who + ": no other Sim to hold the parts"; sRsfDone = true; return false; }
                Vector3 from = s.Position;
                bool ok;
                try
                {
                    foreach (PartData p in ps) p.SetContainedSim(other, null);  // every part held (test state, put back below)
                    ok = s.RouteToUnusedPart(ps, null, out routed, out part);
                }
                finally { foreach (PartData p in ps) if (p.ContainedSim == other) p.SetContainedSim(null, null); }
                float walked = RsfFlat(from, s.Position);
                sRsfFacts = who + ", every part held by another Sim: result " + ok + ", walked " + walked.ToString("0.0") + " m";
                sRsfVerdictHint = walked >= 1f ? "BROKEN" : walked < 0.5f && !ok ? "FIXED" : "";
                sRsfDone = true;
                return false;
            }
            if (ii.Role == "near")
            {
                // a start where the side nearest by air is not the side nearest by walk (a wall between)
                Vector3 start = Vector3.Invalid;
                int air = -1, walk = -1;
                float[] radii = { 3f, 5f, 8f };
                foreach (float rad in radii)
                {
                    for (int k = 0; k < 16 && start == Vector3.Invalid; k++)
                    {
                        double ang = k * Math.PI / 8;
                        Vector3 p = t.Position + new Vector3((float)Math.Cos(ang) * rad, 0f, (float)Math.Sin(ang) * rad);
                        if (LotManager.GetLotAtPoint(p) != t.LotCurrent) continue;
                        p.y = t.Position.y;
                        Route rt = s.CreateRoute();
                        rt.PlanToPoint(p);
                        if (!rt.PlanResult.Succeeded() || RsfFlat(rt.PlanResult.mDestination, p) > 0.5f) continue;
                        p = rt.PlanResult.mDestination;
                        Vector3 back = s.Position;
                        s.SetPosition(p);
                        Slot ns;
                        int a = ps.IndexOf(PartComponent.GetNearestPart(p, ps, out ns));
                        int b = -1; float bl = float.MaxValue;
                        for (int j = 0; j < ps.Count; j++)
                        {
                            Route pr = s.CreateRoute();
                            pr.PlanToSlot(ps[j].RouteTarget, ps[j].RoutingSlot);
                            float l = RsfPathLen(pr);
                            if (l < bl) { bl = l; b = j; }
                        }
                        if (a >= 0 && b >= 0 && a != b) { start = p; air = a; walk = b; }
                        else s.SetPosition(back);
                    }
                    if (start != Vector3.Invalid) break;
                }
                if (start == Vector3.Invalid) { sRsfFacts = who + ": no start 3-8 m away where the side nearest by air differs from the side nearest by walk"; sRsfDone = true; return false; }
                bool ok = s.RouteToUnusedPart(ps, ps[air], out routed, out part);
                int got = part != null ? ps.IndexOf(part) : RsfPartAt(ps, s.Position);
                sRsfFacts = who + ", by-air side " + air + " preferred, side reached first by walk " + walk + ": result " + ok + ", walked to side " + got;
                sRsfVerdictHint = got == air ? "BROKEN" : got == walk ? "FIXED" : "";
                sRsfDone = true;
                return false;
            }
            if (ii.Role == "claim")
            {
                // EA plans again at the end of a walk segment (a door), with the Sim itself in the object's routing reference list.
                // The same second plan is made here 4 m before the end, on the Sim's own thread, as EA's callback does.
                if (!RsfFarStart(s, t, false)) { sRsfFacts = who + ": no reachable start 6-12 m away"; sRsfDone = true; return false; }
                int first = -1, got = -1;
                bool close, own = false;
                Route walk = s.CreateRoute();
                SimRoutingComponent.PlanToUnusedPart(walk, ps, null, false, out close);
                walk.RegisterCallback(delegate(Route r0, RouteEvent re)
                {
                    bool c2;
                    Route again = s.CreateRoute();
                    first = RsfPartAt(ps, r0.PlanResult.mDestination);
                    own = Simulator.CurrentTask == s.ObjectId;
                    SimRoutingComponent.PlanToUnusedPart(again, ps, null, true, out c2);
                    again.Plan();
                    if (again.PlanResult.Succeeded()) got = RsfPartAt(ps, again.PlanResult.mDestination);
                }, RouteCallbackType.TriggerOnce, RouteCallbackConditions.LessThan(4f));
                walk.Plan();
                bool ok = s.DoRoute(walk);
                sRsfFacts = who + ": first plan side " + first + ", planned again on the way (in the Sim's own task " + own + "): side " + got + ", walk " + ok;
                sRsfVerdictHint = first >= 0 && got >= 0 && got != first ? "BROKEN" : first >= 0 && got == first ? "FIXED" : "";
                sRsfDone = true;
                return false;
            }
            if (ii.Role == "list")
            {
                // stand next to the walker's slot, wait until the walker walks to it, then EA's slot-list walk without a preferred slot
                Slot claimed = ps[0].RoutingSlot[0];
                List<Slot> all = new List<Slot>();
                foreach (PartData p in ps) foreach (Slot sl in p.RoutingSlot) if (!all.Contains(sl)) all.Add(sl);
                Vector3 cp = t.GetPositionOfSlot(claimed);
                Vector3 outw = cp - t.Position; outw.y = 0f;
                if (outw.LengthSqr() < 0.0001f) outw = t.ForwardVector;
                outw.Normalize();
                s.SetPosition(cp + outw * 0.8f);
                bool walking = false;
                for (int n = 0; n < 150 && !walking; n++)
                {
                    Simulator.Sleep(10);
                    Sim w = sRsfWalker;
                    walking = w != null && t.RoutingReferenceList != null && t.RoutingReferenceList.Contains(w)
                        && w.RoutingComponent != null && w.RoutingComponent.GetCurrentRouteAction() is FollowSubPathRouteAction;
                }
                if (!walking) { sRsfFacts = who + ": the walker never walked to slot " + claimed; sRsfDone = true; return false; }
                int idx;
                bool ok = s.RouteToSlot(t, all.ToArray(), out idx);
                Slot got = idx >= 0 && idx < all.Count ? all[idx] : Slot.None;
                sRsfFacts = who + ", " + all.Count + " slots, walker on " + claimed + ": result " + ok + ", took " + got;
                sRsfVerdictHint = got == claimed ? "BROKEN" : got != Slot.None ? "FIXED" : "";
                sRsfDone = true;
                return false;
            }
            if (ii.Role == "dust")
            {
                // stand in front of the seat farthest from the first seat (RoutingSlot_0), then EA's dusting walk
                int firstSeat = 0;
                for (int j = 0; j < ps.Count; j++) if (Array.IndexOf(ps[j].RoutingSlot, Slot.RoutingSlot_0) >= 0) { firstSeat = j; break; }
                Vector3 fp = ps[firstSeat].RouteTarget.GetPositionOfSlot(ps[firstSeat].RoutingSlot[0]);
                int far = firstSeat; float fd = -1f;
                for (int j = 0; j < ps.Count; j++)
                {
                    float d = (ps[j].RouteTarget.GetPositionOfSlot(ps[j].RoutingSlot[0]) - fp).LengthSqr();
                    if (d > fd) { fd = d; far = j; }
                }
                if (far == firstSeat) { sRsfFacts = who + ": one seat only"; sRsfDone = true; return false; }
                Vector3 sp = ps[far].RouteTarget.GetPositionOfSlot(ps[far].RoutingSlot[0]);
                Vector3 fw = t.ForwardVector; fw.y = 0f; fw.Normalize();
                s.SetPosition(sp + fw * 0.9f);
                int near = RsfPartAt(ps, s.Position);
                bool ok = t is PicnicTable ? ((PicnicTable)t).RouteToObjectForDusting(ii) : ((MultiSeatObject)t).RouteToObjectForDusting(ii);
                int got = RsfPartAt(ps, s.Position);
                sRsfFacts = who + ", first seat " + firstSeat + ", Sim in front of seat " + near + ": result " + ok + ", walked to seat " + got;
                sRsfVerdictHint = got == firstSeat && near != firstSeat ? "BROKEN" : got != firstSeat ? "FIXED" : "";
                sRsfDone = true;
                return false;
            }
            sRsfDone = true;
            return false;
        }

        // the forced walk: an autonomous action (the Sim's own pick) whose Run is RsfRun
        public sealed class RsfWalk : Interaction<Sim, GameObject>
        {
            public sealed class Definition : InteractionDefinition<Sim, GameObject, RsfWalk>
            {
                protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { return "rslot force walk"; }
                protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }

            public static readonly InteractionDefinition Singleton = new Definition();
            public string Role = "";

            protected override bool Run()
            {
                try { return RsfRun(this); }
                catch (ResetException) { throw; }
                catch (Exception e) { if (Role != "walker") { sRsfFacts = "force step threw " + e.GetType().Name + ": " + e.Message; sRsfDone = true; } return false; }
            }
        }
    }
}
