using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of GallopTurn.cs and MoodletClick.cs (docs/12766). Each makes its own horse on an ordinary community lot ("make") and takes everything away ("clean").
    // gallopturn: EA's own CreateRoamingPath, the call GallopAround makes, with shorter legs, so that one ring of furniture can shut exactly one leg. Plans are counted where
    // every plan of a Sim ends (RouteFailLog). moodletclick: EA's AutoSolveCommodity, the call a clicked moodlet makes. Stand-ins: the legs' length, the ring, the horse's
    // need, and the marks "failed twice", which are written by hand. No clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sGtnMade = new List<SimDescription>();
        static readonly List<GameObject> sGtnRing = new List<GameObject>();
        static Household sGtnFamily;
        static Vector3 sGtnAt, sGtnWay;  // where the horse stands, and the side that gets shut
        static string sGtnSaid = "", sGtnAsked = "";
        static bool sGtnBusy;

        const float kGtnMin = 4.1f, kGtnMax = 4.9f, kGtnMid = 4.5f, kGtnCone = 10f;

        public static object GallopTurnCheck(string what) { return GtnCheck("gallopturn", what, kGtn); }
        public static object MoodletClickCheck(string what) { return GtnCheck("moodletclick", what, kMcl); }

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there.
        static object GtnCheck(string sw, string what, int slot)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sGtnBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sGtnSaid.Length > 0 && sGtnAsked == key) return head + sGtnSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word; verdict: SETUP";
            sGtnBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { GtnRun(head, key, sw, what, slot, on); }
                finally { sGtnBusy = false; }
            }));
            return head + "running";
        }

        static void GtnRun(string head, string key, string sw, string what, int slot, bool on)
        {
            string r;
            try
            {
                if (what == "clean") r = GtnClean();
                else if (what == "make") r = GtnMake(sw != "moodletclick");
                else
                {
                    for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                    r = sw == "gallopturn" ? GtnForce(on) : sw == "legpause" ? LpzForce(on) : MclForce(on);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sGtnWatch = null; }
            sGtnSaid = r;
            sGtnAsked = key;
            DiagLine(head + r);
        }

        static Sim GtnHorse() { return sGtnMade.Count > 0 ? sGtnMade[0].CreatedSim : null; }

        static string GtnClean()
        {
            string bad = "";
            int n = sGtnMade.Count + sGtnRing.Count;
            GtnUnring();
            foreach (SimDescription d in new List<SimDescription>(sGtnMade))
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null) { s.InteractionQueue.CancelAllInteractions(); sAfcRows.Remove(s.ObjectId.Value); }
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sGtnMade.Clear();
            sGtnFamily = null;
            return "cleaned " + n + " test animals and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static void GtnUnring()
        {
            foreach (GameObject o in sGtnRing) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sGtnRing.Clear();
        }

        // Ordinary community lots, parks and beaches first: they have room.
        static List<Lot> GtnLots()
        {
            List<Lot> lots = new List<Lot>();
            int roomy = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l == LotManager.ActiveLot || l.IsHouseboatLot()) continue;
                string kind = l.CommercialLotSubType.ToString();
                if (kind == "kEP10_Resort" || kind == "kEP10_Diving" || kind == "kEP10_Port" || kind == "kEP6_BigShow" || kind == "kEP1_HiddenTomb") continue;
                if (kind == "kSmallPark" || kind == "kBigPark" || kind == "kBeach") lots.Insert(roomy++, l);
                else lots.Add(l);
            }
            return lots;
        }

        static bool GtnSpot(Lot l, Sim s, Vector3 near, out Vector3 at)
        {
            Vector3 facing;
            return GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) && LotManager.GetLotAtPoint(at) == l && World.IsPositionOutside(at);
        }

        static string GtnMake(bool room)
        {
            string old = GtnClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; verdict: SETUP";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            if (d == null) return "no horse made; verdict: SETUP";
            sGtnFamily = Household.Create();
            sGtnFamily.Name = "Gtnturn";
            d.FirstName = "Gala";
            d.LastName = "Gtnturn";
            sGtnFamily.Add(d);
            sGtnMade.Add(d);
            Sim s = null;
            int tried = 0;
            foreach (Lot l in GtnLots())
                for (int i = 0; i < 5 && tried < 60; i++)
                {
                    Vector3 mid = l.GetCenterPosition(), at;
                    if (i > 0) mid = new Vector3((mid.x + l.Corners[i - 1].x) * 0.5f, 0f, (mid.z + l.Corners[i - 1].z) * 0.5f);
                    mid.y = World.GetTerrainHeight(mid.x, mid.z);
                    if (s == null)
                    {
                        s = d.Instantiate(mid);
                        if (s == null) return "no horse placed; verdict: SETUP";
                        s.Autonomy.IncrementAutonomyDisabled();
                        s.Motives.MaxEverything();
                    }
                    if (!GtnSpot(l, s, mid, out at)) continue;
                    s.SetPosition(at);
                    tried++;
                    Simulator.Sleep(2);  // the lot she stands on is noted a moment later
                    if (s.LotCurrent != l) continue;
                    if (!room || GtnFree(s, at)) { sGtnAt = at; return "ready True, on " + l.CommercialLotSubType + ", places tried " + tried; }
                }
            return "no free ground among " + tried + " places; verdict: SETUP";
        }

        // A side whose leg is free, with free legs to its right and back as well.
        static bool GtnFree(Sim s, Vector3 at)
        {
            Vector3 way = s.ForwardVector;
            for (int i = 0; i < 4; i++, way = MathHelpers.RotateVectorNinetyDegrees(way, true))
            {
                Vector3 right = MathHelpers.RotateVectorNinetyDegrees(way, true);
                if (!GtnOne(s, at, way) || !GtnOne(s, at, right) || !GtnOne(s, at, MathHelpers.RotateVectorNinetyDegrees(right, true))) continue;
                sGtnWay = way;
                return true;
            }
            return false;
        }

        // One leg this way at the first try, and not mirrored.
        static bool GtnOne(Sim s, Vector3 at, Vector3 way)
        {
            Route r = GtnAsk(s, at, way, 3f);
            Simulator.Sleep(0u);
            return sGtnWatched == 1 && GtnFound(r) && GtnSide(r, at, way) > 0.8f;
        }

        static GameObject.RunAroundPathLengthTuning GtnTuning(float total, float max)
        {
            GameObject.RunAroundPathLengthTuning t = new GameObject.RunAroundPathLengthTuning();
            t.fTotalLengthTarget = total;
            t.fSubPathLengthMin = kGtnMin;
            t.fSubPathLengthMax = max;
            t.fSubPathDirectionChangeConeAngleDegrees = kGtnCone;
            return t;
        }

        // EA's call as in GallopAround.Run
        static Route GtnAsk(Sim s, Vector3 from, Vector3 way, float total) { return GtnAsk(s, from, way, total, kGtnMax); }

        static Route GtnAsk(Sim s, Vector3 from, Vector3 way, float total, float max)
        {
            sGtnWatched = 0;
            sGtnFirstOk = false;
            sGtnWatch = s;
            try { return s.CreateRoamingPath(GtnTuning(total, max), null, 0uL, 0uL, from, Vector3.Invalid, way, Vector3.Invalid); }
            finally { sGtnWatch = null; }
        }

        static bool GtnFound(Route r) { return r != null && r.PlanResult.Succeeded() && r.GetNumPaths() > 0; }

        static float GtnSide(Route r, Vector3 from, Vector3 way)
        {
            Vector3 end = from;
            r.GetPathEndPoint(r.GetNumPaths() - 1, ref end);
            Vector3 d = end - from;
            d.y = 0f;
            way.y = 0f;
            d.Normalize();
            way.Normalize();
            return d.x * way.x + d.z * way.z;
        }

        static int GtnRingUp(Vector3 mid)
        {
            for (int i = 0; i < 24; i++)
            {
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
                if (o == null) break;
                if (o is FailureObject) { o.Destroy(); break; }
                double a = i * Math.PI / 12.0;
                Vector3 outward = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a)), at = mid + 2.2f * outward;
                at.y = World.GetTerrainHeight(at.x, at.z);
                o.SetPosition(at);
                o.SetForward(outward);
                o.AddToWorld();
                sGtnRing.Add(o);
            }
            Simulator.Sleep(60);  // the ground is taken a moment later
            return sGtnRing.Count;
        }

        // How many of the four turns mean different directions with legs this long, and is the way ahead mirrored to the way back?
        static int GtnSides(Sim s, Vector3 straight, float max, out bool back)
        {
            Vector3[] sides = new Vector3[4];
            Vector3 turned = straight;
            turned.Normalize();
            Vector3 ahead = turned;
            int n = 0;
            back = false;
            for (int i = 0; i < 4; i++, turned = MathHelpers.RotateVectorNinetyDegrees(turned, true))
            {
                Vector3 way = turned;
                bool ok = GtnGround(s, sGtnAt, max, ref way, false);
                if (i == 0)
                {
                    back = ok && way.x * ahead.x + way.z * ahead.z < -0.99f;
                    if (!back) return 0;
                }
                if (ok && !GtnAgain(sides, n, way)) sides[n++] = way;
            }
            return n;
        }

        // Inside the ring, with legs so long that the way ahead ends where EA mirrors it: no direction may be planned twice.
        static string GtnEdge(Sim s, bool on, out bool twice)
        {
            twice = false;
            // straight to the nearest edge: only there does EA turn the way ahead into exactly the way back
            Lot lot = LotManager.GetLotAtPoint(sGtnAt);
            Vector3 edge = sGtnAt, normal = sGtnWay;
            if (lot != null) lot.GetClosestPointOnLotBoundary(sGtnAt, out edge, out normal);
            Vector3 straight = new Vector3(edge.x - sGtnAt.x, 0f, edge.z - sGtnAt.z);
            if (straight.LengthSqr() < 0.01f) return "; lot edge: no way to it, not judged";
            straight.Normalize();
            for (float max = 6f; max <= 80f; max += 2f)
            {
                bool back;
                int sides = GtnSides(s, straight, max, out back);
                if (!back) continue;
                Route r = GtnAsk(s, sGtnAt, straight, 3f, max);
                if (GtnFound(r) || sGtnFirstOk) return "; lot edge: legs of " + (int)max + " m got out of the ring, not judged";
                twice = on && sGtnWatched > sides;
                return "; lot edge: legs of " + (int)max + " m, way ahead mirrored True, directions " + sides + ", plans " + sGtnWatched;
            }
            return "; lot edge: no mirrored way within 80 m, not judged";
        }

        static string GtnForce(bool on)
        {
            Sim s = GtnHorse();
            if (s == null) return "make first; verdict: SETUP";
            s.SetPosition(sGtnAt);
            s.SetForward(sGtnWay);
            Simulator.Sleep(2);
            int[] c = PatchCounters();

            Route r = GtnAsk(s, sGtnAt, sGtnWay, 3f);
            bool free = sGtnWatched == 1 && GtnFound(r);
            string say = "free way: plans " + sGtnWatched + ", found " + GtnFound(r);
            if (!free) return say + "; verdict: SETUP";

            // the end of the leg ahead lies inside a closed ring
            int ring = GtnRingUp(sGtnAt + kGtnMid * sGtnWay);
            for (int i = 0; i < 5; i++) c[kGtn + i] = 0;
            r = GtnAsk(s, sGtnAt, sGtnWay, 3f);
            bool shut = !sGtnFirstOk, found = GtnFound(r);
            int plans = sGtnWatched, stop = c[kGtn + 4];
            say += "; shut ahead: first plan failed " + shut + ", plans " + plans + ", found " + found;
            string more = "; chairs " + ring + ", longest stop " + (stop / 1000) + " ms";

            // the same ring on the second leg: what comes back is the first leg alone, or a whole gallop
            c[kGtn + 4] = 0;
            r = GtnAsk(s, sGtnAt - kGtnMid * sGtnWay, sGtnWay, 7f);
            more += "; second leg shut: first plan worked " + sGtnFirstOk + ", plans " + sGtnWatched + ", metres " + (GtnFound(r) ? (int)r.GetDistanceRemaining() : 0);
            GtnUnring();
            Simulator.Sleep(30);

            // shut in on all sides
            ring = GtnRingUp(sGtnAt);
            c[kGtn + 4] = 0;
            long tick = Simulator.TicksElapsed();
            r = GtnAsk(s, sGtnAt, sGtnWay, 3f);
            long ticks = Simulator.TicksElapsed() - tick;
            bool closed = !GtnFound(r) && !sGtnFirstOk;
            int all = sGtnWatched;
            say += "; shut in: plans " + all + ", found " + GtnFound(r);
            more += "; shut in: chairs " + ring + ", longest stop " + (c[kGtn + 4] / 1000) + " ms, ticks " + ticks;
            bool twice;
            more += GtnEdge(s, on, out twice);
            GtnUnring();

            string v = !shut || !closed ? "SETUP" : twice ? "WRONG" : found && plans <= kGtnTries && all <= kGtnTries ? (on ? "FIXED" : "NOBUG") : !on && !found ? "BROKEN" : "WRONG";
            return say + more + "; verdict: " + v;
        }

        // ---- moodletclick ----

        static void MclCool(ulong sim, Type def, ulong target)
        {
            List<AfcRow> rows;
            if (!sAfcRows.TryGetValue(sim, out rows)) { rows = new List<AfcRow>(); sAfcRows[sim] = rows; }
            AfcRow r = AfcFind(rows, def, target);
            if (r == null) { r = new AfcRow(); r.Target = target; r.Def = def; rows.Add(r); }
            long now = SimClock.CurrentTicks;
            r.Ok();
            r.Fail(now, AfcWin(), AfcLen());
            r.Fail(now, AfcWin(), AfcLen());  // the second failure starts the cooldown
            if (r.Until > sAfcUntilMax) sAfcUntilMax = r.Until;
        }

        static InteractionInstance MclLast(Sim s)
        {
            InteractionInstance last = null;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) last = i;
            return last;
        }

        static bool MclEmpty(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 300 && s.InteractionQueue.Count > 0; i++) Simulator.Sleep(1);
            return s.InteractionQueue.Count == 0;
        }

        static bool sMclSecond;  // the order came from EA's second search, the one in question

        // The call a clicked moodlet makes for an animal (Buff.SolveMe). null = nothing was added.
        static InteractionObjectPair MclAsk(Sim s, CommodityKind need)
        {
            sMclSecond = false;
            s.Motives.SetValue(need, -50f);
            if (!s.Autonomy.AutoSolveCommodity(need, true)) return null;
            InteractionInstance i = MclLast(s);
            if (i == null) return null;
            sMclSecond = i.Autonomous;
            return i.InteractionObjectPair;
        }

        static float MclFreeWill(Sim s, InteractionObjectPair p) { return p.TestAndCalculateScore(s.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous); }

        static string MclForce(bool on)
        {
            Sim s = GtnHorse();
            if (s == null) return "make first; verdict: SETUP";
            if (!ShortcutOn("autonomyfailcooldown")) return "autonomyfailcooldown is off; verdict: SETUP";
            ulong id = s.ObjectId.Value;
            sAfcRows.Remove(id);
            if (!MclEmpty(s)) return "her orders do not end; verdict: SETUP";
            CommodityKind[] needs = { CommodityKind.HorseExercise, CommodityKind.Hunger };
            CommodityKind need = needs[0];
            InteractionObjectPair first = null;
            for (int i = 0; i < needs.Length && first == null; i++)
            {
                need = needs[i];
                first = MclAsk(s, need);
                if (first == null || sMclSecond) continue;
                first = null;
                if (!MclEmpty(s)) return "her orders do not end; verdict: SETUP";
            }
            if (first == null) return "the moodlets for exercise and hunger give no order from the second search here; verdict: SETUP";
            string firstName = first.InteractionDefinition.GetType().FullName;
            if (!MclEmpty(s)) return "her orders do not end; verdict: SETUP";
            s.Motives.SetValue(need, -50f);
            float before = MclFreeWill(s, first);
            MclCool(id, first.InteractionDefinition.GetType(), first.Target.ObjectId.Value);

            // Ask until something that failed twice is offered again, or nothing more is offered. Whatever else the game finds is marked as failed too.
            int[] c = PatchCounters();
            int refused = c[1360] + c[5470], asked = 0;
            bool through = false, nothing = false;
            while (!through && !nothing && asked < 20)
            {
                asked++;
                InteractionObjectPair p = MclAsk(s, need);
                if (p == null) { nothing = true; break; }
                if (!sMclSecond) return "a thing on the lot answers the first search; verdict: SETUP";
                Type def = p.InteractionDefinition.GetType();
                ulong target = p.Target.ObjectId.Value;
                through = AfcFind(sAfcRows[id], def, target) != null;
                if (!MclEmpty(s)) return "her orders do not end; verdict: SETUP";
                if (!through) MclCool(id, def, target);
            }
            bool byUs = c[1360] + c[5470] > refused;

            // Control: her own free will is refused in both arms.
            s.Motives.SetValue(need, -50f);
            refused = c[1360] + c[5470];
            float after = MclFreeWill(s, first);
            bool kept = before > 0f && after == 0f && c[1360] + c[5470] == refused + 1;
            int rows = sAfcRows[id].Count;
            sAfcRows.Remove(id);
            string say = "the click gave an order True; after two failed walks: order given " + through + "; her own free will refused " + kept
                + "; need " + need + ", first order " + firstName + ", asked " + asked + ", kinds marked " + rows + ", free-will score " + before + " then " + after;
            return say + "; verdict: " + (!kept ? "SETUP" : on ? (through ? "FIXED" : "WRONG") : nothing && byUs ? "BROKEN" : "WRONG");
        }
    }
}
