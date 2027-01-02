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
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness check of WalkInstead.cs (docs/12757). Real: a rider and her horse, EA's order VisitCommunityLot with EA's own question for the horse, the walk to the mount
    // place that fails, the trip that follows or does not. Stand-in: the horse is shut in by a ring of furniture (the first kind that really stops it).
    // "make" puts both on a community lot, "force" gives the order, "look" waits for the end, "clean" takes all away.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sWihMade = new List<SimDescription>();
        static readonly List<GameObject> sWihRing = new List<GameObject>();
        static Household sWihFamily;
        static Lot sWihStart;
        static InteractionInstance sWihOrder;
        static List<Sim> sWihWith;  // that order's list
        static int sWihFails;       // failed trips of that order with the horse, counted by WihLeaveHorse in both arms
        static string sWihSaid = "", sWihAsked = "";
        static bool sWihBusy;

        // "make" and "force" run in a task of their own; ask again until the answer is there.
        public static object OutWithoutHorseCheck(string what)
        {
            bool on = ShortcutOn("outwithouthorse");
            string head = "outwithouthorse " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sWihBusy) return head + "running";
            if (what != "result" && what != "clean" && sWihSaid.Length > 0 && sWihAsked == key) return head + sWihSaid;
            if (what == "make" || what == "force")
            {
                sWihBusy = true;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { WihRun(head, key, what, on); }
                    finally { sWihBusy = false; }
                }));
                return head + "running";
            }
            return WihRun(head, key, what, on);
        }

        static string WihRun(string head, string key, string what, bool on)
        {
            string line = head;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kWih + "=" + c[kWih] + ", done " + (kWih + 1) + "=" + c[kWih + 1] + ", errors " + (kWih + 2) + "=" + c[kWih + 2];
                else if (what == "clean") line += WihClean();
                else
                {
                    string r = what == "make" ? WihMake() : what == "force" ? WihForce() : what == "look" ? WihLook(on) : "unknown word; verdict: SETUP";
                    if (r.IndexOf("verdict: WAIT", StringComparison.Ordinal) < 0) { sWihSaid = r; sWihAsked = key; }
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string f = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ");
                if (what == "make" || what == "force") { sWihSaid = f; sWihAsked = key; }
                line += f;
            }
            DiagLine(line);
            return line;
        }

        static Sim WihSim(int i) { return i < sWihMade.Count ? sWihMade[i].CreatedSim : null; }

        static void WihJoin(SimDescription d, string name)
        {
            if (sWihFamily == null) { sWihFamily = Household.Create(); sWihFamily.Name = "Wihride"; }
            d.FirstName = name;
            d.LastName = "Wihride";
            sWihFamily.Add(d);
            sWihMade.Add(d);
        }

        // An ordinary community lot: no resort, no diving, no port. Parks and beaches first, they have room.
        static bool WihPlain(Lot l)
        {
            if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.IsHouseboatLot()) return false;
            string kind = l.CommercialLotSubType.ToString();
            return kind != "kEP10_Resort" && kind != "kEP10_Diving" && kind != "kEP10_Port" && kind != "kEP6_BigShow";
        }

        static List<Lot> WihLots()
        {
            List<Lot> all = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) all.Add(l);
            return all;
        }

        static bool WihSpot(Lot l, Sim s, Vector3 near, out Vector3 at)
        {
            Vector3 facing;
            return GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) && LotManager.GetLotAtPoint(at) == l && World.GetTerrainType(at) != TerrainType.WorldSea;
        }

        // A free place for the rider some six metres from the horse's.
        static bool WihBeside(Lot l, Sim s, Vector3 horse, out Vector3 at)
        {
            at = horse;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4.0;
                if (!WihSpot(l, s, horse + new Vector3(6f * (float)Math.Cos(a), 0f, 6f * (float)Math.Sin(a)), out at)) continue;
                float d = (at - horse).LengthSqr();
                if (d > 25f && d < 100f) return true;
            }
            return false;
        }

        // Can the horse walk to the rider?
        static bool WihWay(Sim horse, Sim rider)
        {
            Route way = horse.CreateRoute();
            way.PlanToPointRadialRange(rider.Position, 0f, 2f);
            return way.PlanResult.Succeeded();
        }

        static string WihMake()
        {
            string old = WihClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; verdict: SETUP";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            WihJoin(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), "Ria");
            SimDescription hd = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            if (hd == null) return "no horse made; verdict: SETUP";
            WihJoin(hd, "Hop");
            Sim rider = null, horse = null;
            for (int round = 0; round < 2 && horse == null; round++)
                foreach (Lot l in WihLots())
                {
                    if (!WihPlain(l)) continue;
                    CommercialLotSubType kind = l.CommercialLotSubType;
                    bool roomy = kind == CommercialLotSubType.kSmallPark || kind == CommercialLotSubType.kBigPark || kind == CommercialLotSubType.kBeach;
                    if (roomy != (round == 0)) continue;
                    Vector3 mid = l.GetCenterPosition(), at;
                    if (rider == null) rider = sWihMade[0].Instantiate(mid);
                    if (rider == null) return "no rider placed; verdict: SETUP";
                    Vector3 beside;
                    if (!WihSpot(l, rider, mid, out at) || !WihBeside(l, rider, at, out beside)) continue;
                    horse = hd.Instantiate(at);
                    if (horse == null) return "no horse placed; verdict: SETUP";
                    horse.Autonomy.IncrementAutonomyDisabled();
                    rider.Autonomy.IncrementAutonomyDisabled();
                    rider.SetPosition(beside);
                    sWihStart = l;
                    break;
                }
            if (horse == null) return "no room on a community lot; verdict: SETUP";
            rider.Motives.MaxEverything();
            horse.Motives.MaxEverything();
            horse.TraitManager.RemoveAllElements();  // an untrained horse is not ridden
            Skill riding = rider.SkillManager.AddElement(SkillNames.Riding);
            if (riding == null) return "no riding skill; verdict: SETUP";
            riding.ForceSkillLevelUp(6);
            Relationship.Get(rider, horse, true).LTR.UpdateLiking(90f);
            return "ready True, on " + sWihStart.CommercialLotSubType;
        }

        static VisitCommunityLot WihVisit(Sim rider, Lot l)
        {
            return VisitCommunityLot.Singleton.CreateInstance(l, rider, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true) as VisitCommunityLot;
        }

        // The nearest other lot EA lets her visit now.
        static VisitCommunityLot WihNearest(Sim rider)
        {
            VisitCommunityLot best = null;
            float least = float.MaxValue;
            foreach (Lot l in WihLots())
            {
                if (!WihPlain(l) || l == sWihStart) continue;
                float d = (l.Position - rider.Position).LengthSqr();
                if (d >= least) continue;
                VisitCommunityLot v = WihVisit(rider, l);
                if (v == null || !v.Test()) continue;
                best = v;
                least = d;
            }
            return best;
        }

        static string WihForce()
        {
            Sim rider = WihSim(0), horse = WihSim(1);
            if (rider == null || horse == null || sWihStart == null) return "make first; verdict: SETUP";
            if (rider.LotCurrent != sWihStart || horse.LotCurrent != sWihStart) return "rider on the lot " + (rider.LotCurrent == sWihStart) + ", horse " + (horse.LotCurrent == sWihStart) + "; verdict: SETUP";
            bool before = WihWay(horse, rider);  // the control: without the ring she can be reached
            string ring = before ? WihShut(horse, rider) : "not tried";
            bool shut = ring.StartsWith("True", StringComparison.Ordinal);
            Sim asked;
            bool rides = HorseManager.NpcShouldRideHorse(rider, out asked) && asked == horse;
            VisitCommunityLot v = WihNearest(rider);
            string premise = "way before " + before + ", horse shut in " + ring + ", EA takes the horse along " + rides + ", lot to visit " + (v != null);
            if (!before || !shut || !rides || v == null) return premise + "; verdict: SETUP";
            // EA's own list for a trip with a horse. Given beforehand, because townspeople without company may be helped along unseen by our other fixes.
            List<Sim> with = new List<Sim>();
            with.Add(horse);
            sWihTown.SetValue(v, with);
            int[] c = PatchCounters();
            for (int i = 0; i < 4; i++) c[kWih + i] = 0;
            sWihFails = 0;
            sWihWith = with;
            sWihOrder = v;
            return premise + ", order given " + rider.InteractionQueue.Add(v);
        }

        // A closed ring round the horse, side by side. Bookcases first, then chairs, then cars: which of them stop an animal is asked, not assumed.
        static string WihShut(Sim horse, Sim rider)
        {
            string[] names = { "BookshelfCheap", "ChairDiningPatioPlastic", "CarSedan" };
            float[] radius = { 2.4f, 2.2f, 3.6f };
            int[] count = { 16, 24, 7 };
            string tried = "";
            for (int k = 0; k < names.Length; k++)
            {
                int up = WihRingUp(horse, names[k], radius[k], count[k]);
                Simulator.Sleep(60);  // the ground is taken a moment later
                if (up == count[k] && !WihWay(horse, rider)) return "True (" + names[k] + tried + ")";
                tried += ", not " + names[k] + " " + up;
                foreach (GameObject o in sWihRing) if (!o.HasBeenDestroyed) o.Destroy();
                sWihRing.Clear();
                Simulator.Sleep(30);
            }
            return "False (" + tried.Substring(2) + ")";
        }

        static int WihRingUp(Sim horse, string name, float radius, int count)
        {
            Vector3 mid = horse.Position;
            for (int i = 0; i < count; i++)
            {
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(name) as GameObject;
                if (o == null) break;
                if (o is FailureObject) { o.Destroy(); break; }
                double a = i * 2.0 * Math.PI / count;
                Vector3 outward = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a)), at = mid + radius * outward;
                at.y = World.GetTerrainHeight(at.x, at.z);
                o.SetPosition(at);
                o.SetForward(name == "CarSedan" ? new Vector3(-outward.z, 0f, outward.x) : outward);
                o.AddToWorld();
                sWihRing.Add(o);
            }
            return sWihRing.Count;
        }

        static string WihLook(bool on)
        {
            Sim rider = WihSim(0), horse = WihSim(1);
            if (rider == null || horse == null || sWihOrder == null) return "make first; verdict: SETUP";
            // Her own order and its list, never the town's counters: other riders count there too.
            bool failed = sWihFails > 0, listed = sWihWith.Contains(horse), stayed = horse.LotCurrent == sWihStart;
            bool there = rider.LotCurrent != sWihStart, riding = rider.IsInRidingPosture, over = !rider.InteractionQueue.HasInteraction(sWihOrder) && rider.CurrentInteraction != sWihOrder;
            string r = "mount failed " + failed + ", rider left the lot " + there + ", on the horse " + riding + ", horse stayed " + stayed + ", horse in the order's list " + listed;
            if (riding) return r + ", she could mount; verdict: SETUP";
            if (there) return r + (!stayed ? "; verdict: SETUP" : !on ? "; verdict: NOBUG" : failed && !listed ? "; verdict: FIXED" : "; verdict: SETUP");
            if (!over) return r + "; verdict: WAIT";
            return r + (!failed ? ", exit " + rider.ExitReason + "; verdict: SETUP" : on ? "; verdict: WRONG" : listed ? "; verdict: BROKEN" : "; verdict: SETUP");
        }

        static string WihClean()
        {
            string bad = "";
            int n = sWihMade.Count + sWihRing.Count;
            foreach (GameObject o in sWihRing)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " ring " + e.GetType().Name; }
            foreach (SimDescription d in sWihMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s != null) s.InteractionQueue.CancelAllInteractions();
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sWihRing.Clear();
            sWihMade.Clear();
            sWihFamily = null; sWihStart = null; sWihOrder = null; sWihWith = null; sWihFails = 0; sWihSaid = ""; sWihAsked = "";
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }
    }
}
