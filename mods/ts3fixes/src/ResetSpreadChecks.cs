using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static RabbitHole sRspcHole;
        static readonly List<Sim> sRspcSims = new List<Sim>();
        static Career sRspcCareer;
        static CareerLevel sRspcLevel;  // its work days have today added for the test
        static DaysOfTheWeek sRspcDays;
        static string sRspcSpots;
        static Sim sRspcTot;
        static Vector3 sRspcSpot;

        // Harness (reflect_call), docs/2089:
        //   hole    three NPCs are put into an empty building as EA's visits do, then one of them is reset;  holeread  who is still inside
        //   work    a Sim whose shift goes on is put into the workplace and reset;                           workread  is the way back ordered
        //   ladder  a spot that an adult leaves over a ladder: EA's safe-spot test for a toddler, and the toddler's own way out
        //   sit     a toddler is put on that spot;   rescue  the pass that runs after the load
        //   cast    four broadcasters far from everybody pulse in turn, 64 rounds: how many pulses did each get
        //   spots   the safe-spot search on up to 12 rabbit hole lots, twice each;                           spotsread  time and searches cut short
        //   clean   everybody out
        public static string ResetSpreadCheck(string what)
        {
            switch (what)
            {
                case "hole": return RspcHole();
                case "holeread":
                {
                    int inside = 0;
                    for (int i = 1; i < sRspcSims.Count; i++) if (sRspcHole.IsActorUsingMe(sRspcSims[i]) && sRspcSims[i].Posture is InRabbitHolePosture) inside++;
                    bool first = sRspcHole.IsActorUsingMe(sRspcSims[0]) || sRspcSims[0].Posture is InRabbitHolePosture;
                    return RspcHead(kSwHoleOne, "holeresetone") + "the reset Sim is out " + !first + ", others still inside " + inside + " of 2; verdict: "
                        + (first ? "NOBUG" : inside == 0 ? "BROKEN" : inside == 2 ? "FIXED" : "NOBUG");
                }
                case "work": return RspcWork();
                case "workread":
                {
                    bool back = sRspcCareer.IsAtWork || sRspcCareer.IsSimGoingToWork();
                    foreach (InteractionInstance i in sRspcSims[0].InteractionQueue.InteractionList) if (i.Target == sRspcCareer.CareerLoc.Owner) back = true;
                    return RspcHead(kSwWorkBack, "workafterreset") + "shift goes on for " + sRspcCareer.HoursUntilEndOfRegularWorkDay() + " h, on the way back " + back + "; verdict: " + (back ? "FIXED" : "BROKEN");
                }
                case "ladder": return RspcLadder();
                case "sit":
                    // a new one: a toddler of the town can be in a crib or in somebody's arms
                    sRspcTot = RspcToddler(sRspcSpot);
                    return "a toddler sits at a ladder";
                case "rescue":
                    if (sRspcTot.HasBeenDestroyed) throw new InvalidOperationException("the toddler is gone");
                    Vector3 was = sRspcTot.Position;
                    RspRescue();
                    return "laddertoddler at load: toddlers moved " + sRspRescued + " (it sat " + (was - sRspcSpot).Length().ToString("0.0") + " m from the ladder spot), this one by " + (sRspcTot.Position - was).Length().ToString("0.0") + " m, safe now "
                        + sRspcTot.IsPointInLotSafelyRoutable(LotManager.GetLotAtPoint(sRspcTot.Position), sRspcTot.Position);
                case "cast": return RspcCast();
                case "spots":
                    sRspcSpots = null;
                    Simulator.AddObject(new OneShotFunctionTask(delegate { try { RspcSpots(); } catch (ResetException) { throw; } catch (Exception x) { sRspcSpots = "error " + x; } }));
                    return "started";
                case "spotsread": return "safe spots (switch " + (ShortcutOn("safespotcap") ? "on" : "off") + "): " + (sRspcSpots ?? "not ready");
                case "clean":
                    if (sRspcHole != null) sRspcHole.SetObjectToReset();
                    foreach (Sim s in sRspcSims) if (!s.HasBeenDestroyed) s.SetObjectToReset();
                    RspcToddlerGone();
                    sRspcSims.Clear(); sRspcHole = null; sRspcCareer = null; sRspcTot = null; RspcDaysBack();
                    return "done; one Sim only " + sRspOnly + ", whole building " + sRspWhole + ", sent back " + sRspSent + ", ladder spots refused " + sRspLadder + ", errors " + sRspErrors;
            }
            return "hole|holeread|work|workread|ladder|sit|rescue|cast|spots|spotsread|clean";
        }

        static string RspcHead(int slot, string name) { return name + " (switch " + (SwOn(slot) ? "on" : "off") + "): "; }

        static bool RspcFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.ChildOrAbove && s.RabbitHoleCurrent == null && s.Parent == null && s.LotCurrent != null;
        }

        static void RspcEnter(Sim s, RabbitHole hole)
        {
            s.InteractionQueue.CancelAllInteractions();
            hole.AddToUseList(s);
            s.SetPosition(hole.Position);
            s.Posture = new InRabbitHolePosture(s, hole);
            sRspcSims.Add(s);
        }

        static string RspcHole()
        {
            sRspcSims.Clear();
            sRspcHole = null;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if ((h.RabbitHoleProxy ?? h) == h && h.ActorsUsingMe.Count == 0 && h.ReferenceList.Count == 0) { sRspcHole = h; break; }
            if (sRspcHole == null) return "ran: no empty rabbit hole";
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sRspcSims.Count < 3 && RspcFree(s)) RspcEnter(s, sRspcHole);
            if (sRspcSims.Count < 3) return "ran: fewer than three free NPCs";
            sRspcSims[0].SetObjectToReset();
            return "three Sims in " + sRspcHole.GetType().Name + ", one is reset";
        }

        static void RspcDaysBack()
        {
            if (sRspcLevel != null) typeof(CareerLevel).GetField("DaysToWork", kInstAll).SetValue(sRspcLevel, sRspcDays);
            sRspcLevel = null;
        }

        static string RspcWork()
        {
            sRspcSims.Clear();
            sRspcCareer = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!RspcFree(s)) continue;
                foreach (Career c in new Career[] { s.Occupation as Career, s.School })
                    if (sRspcCareer == null && c != null && c.CurLevel != null && c.CareerLoc != null && c.CareerLoc.Owner != null && !c.IsAtWork && !c.IsSimGoingToWork())
                    {
                        sRspcLevel = c.CurLevel;
                        sRspcDays = sRspcLevel.DaysToWork;
                        typeof(CareerLevel).GetField("DaysToWork", kInstAll).SetValue(sRspcLevel, sRspcDays | SimClock.CurrentDayOfWeek);  // a Sunday will do
                        if (RspOnShift(c)) sRspcCareer = c; else RspcDaysBack();
                    }
                if (sRspcCareer == null) continue;
                sRspcHole = sRspcCareer.CareerLoc.Owner.RabbitHoleProxy ?? sRspcCareer.CareerLoc.Owner;
                RspcEnter(s, sRspcHole);
                s.SetObjectToReset();
                return s.SimDescription.Age + " with " + sRspcCareer.GetType().Name + " is reset at the workplace";
            }
            return "ran: nobody has a shift now";
        }

        static SimDescription sRspcMade;
        static void RspcToddlerGone()
        {
            if (sRspcMade == null) return;
            if (sRspcMade.CreatedSim != null) sRspcMade.CreatedSim.Destroy();
            sRspcMade.Dispose(true, false, false);
            sRspcMade = null;
        }
        static Sim RspcToddler(Vector3 at)
        {
            RspcToddlerGone();
            sRspcMade = Genetics.MakeSim(CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            Sim.ActiveActor.Household.Add(sRspcMade);  // the game takes a homeless toddler away within seconds
            return sRspcMade.Instantiate(at);
        }

        static string RspcLadder()
        {
            Sim tot = sRspcTot;
            if (tot == null) foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsHuman && s.SimDescription.Toddler && s.SimRoutingComponent != null) tot = s;
            if (tot == null) tot = RspcToddler(Sim.ActiveActor.Position);
            sRspcTot = tot;
            int ladders = 0;
            foreach (Ladder l in Sims3.Gameplay.Queries.GetObjects<Ladder>())
            {
                ladders++;
                Lot lot = l.LotCurrent;
                if (lot == null || lot.IsWorldLot) continue;
                foreach (Slot slot in new Slot[] { Slot.RoutingSlot_1, Slot.RoutingSlot_2, Slot.RoutingSlot_4, Slot.RoutingSlot_5 })
                {
                    Vector3 pos = l.GetPositionOfSlot(slot);
                    if (!RspOverLadder(tot.SimRoutingComponent.CreateRouteAsAdult(), lot, pos)) continue;
                    sRspcSpot = pos;
                    CASAgeGenderFlags own = (CASAgeGenderFlags)((tot.SimDescription.SimFlags & 0xFFFFFF80u) | (uint)CASAgeGenderFlags.Toddler);
                    Route r = tot.SimRoutingComponent.CreateRoute(own);
                    RspOverLadder(r, lot, pos);
                    bool leaves = r.PlanResult.mType == RoutePlanResultType.Succeeded, safe = tot.IsPointInLotSafelyRoutable(lot, pos);
                    return RspcHead(kSwLadderTod, "laddertoddler") + "an adult leaves this spot over a ladder, a toddler can leave it " + leaves + ", safe for a toddler " + safe
                        + "; verdict: " + (leaves ? "NOBUG" : safe ? "BROKEN" : "FIXED");
                }
            }
            return "ran: " + ladders + " ladders, none that is the only way out";
        }

        delegate void RspcPulseFn(float radius, bool full);

        static string RspcCast()
        {
            List<ReactionBroadcaster> all = new List<ReactionBroadcaster>();
            MethodInfo pulse = typeof(ReactionBroadcaster).GetMethod("PulseSims", kInstAll);
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
            {
                if (all.Count == 4 || !FarFromViewers(h.Position)) continue;
                ReactionBroadcasterParams p = new ReactionBroadcasterParams();
                p.PulseRadius = 1f;
                all.Add(new ReactionBroadcaster(h, p, delegate(Sim s, ReactionBroadcaster b) { }));
            }
            int[] got = new int[4], c = PatchCounters();
            int least = int.MaxValue;
            string line = "";
            for (int round = 0; round < 64; round++)
                for (int i = 0; i < all.Count; i++)
                {
                    int skipped = c[23];
                    ((RspcPulseFn)Bind(typeof(RspcPulseFn), all[i], pulse))(1f, false);  // our own hook sits on it: Invoke throws
                    if (c[23] == skipped) got[i]++;
                }
            for (int i = 0; i < all.Count; i++) { all[i].Dispose(); least = Math.Min(least, got[i]); line += " " + got[i]; }
            if (all.Count < 4) return "ran: only " + all.Count + " far buildings";
            return "unseenbroadcast (switch " + (ShortcutOn("unseenbroadcast") ? "on" : "off") + "): pulses of 64 each:" + line + "; verdict: " + (least == 0 ? "BROKEN" : least >= 8 ? "FIXED" : "NOBUG");
        }

        static void RspcSpots()
        {
            Sim me = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (RspcFree(s)) { me = s; break; }
            List<Lot> lots = new List<Lot>();
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (lots.Count < 12 && h.LotCurrent != null && !lots.Contains(h.LotCurrent)) lots.Add(h.LotCurrent);
            int[] c = PatchCounters();
            int capped = c[137], cut = c[138], found = 0;
            double worst = 0, total = 0;
            string at = "";
            for (int round = 0; round < 2; round++)
                foreach (Lot lot in lots)
                {
                    long began = DateTime.UtcNow.Ticks;
                    IGameObject tile;
                    if (me.FindRoutablePointInsideNearFrontDoor(lot, out tile)) found++;
                    double ms = (DateTime.UtcNow.Ticks - began) / 10000.0;
                    if (tile != null) tile.Destroy();
                    total += ms;
                    if (ms > worst) { worst = ms; at = lot.Name; }
                }
            sRspcSpots = "ready: " + lots.Count + " lots twice, found " + found + ", " + (int)total + " ms, worst " + (int)worst + " ms at " + at + ", searches limited " + (c[137] - capped) + ", cut short " + (c[138] - cut);
        }
    }
}
