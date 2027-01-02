using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of NoRoomRest.cs (docs/12763). "make" adds two test Sims to the played family, "force" gives them the game's own order MakeSnowman and asks the game's own scoring for the offer,
    // "clean" takes them away. Every step runs in a task of its own: ask the same step again until the answer is there. Stand-ins: the search answers "no spot" for the Sim under test, and the order and the
    // offer carry a copy of their tuning without the snow. No tuning value of the game, no snow, no clock is touched.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sNrrMade = new List<SimDescription>();
        static string sNrrSaid = "", sNrrAsked = "";
        static bool sNrrBusy;

        public static object NoRoomRestCheck(string what)
        {
            bool on = ShortcutOn("noroomrest");
            string head = "noroomrest " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = head + "would 125210=" + c[kNrr] + ", done 125211=" + c[kNrr + 1] + ", errors 125212=" + c[kNrr + 2] + ", offers refused 125213=" + c[kNrr + 3] + ", for the lot 125214=" + c[kNrr + 4];
                DiagLine(line);
                return line;
            }
            if (sNrrBusy) return head + "running";
            if (sNrrAsked == key) return head + sNrrSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, result or clean";
            sNrrBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { NrrRun(head, key, what); }
                finally { sNrrBusy = false; }
            }));
            return head + "running";
        }

        static void NrrRun(string head, string key, string what)
        {
            string r;
            try { r = what == "clean" ? NrrClean() : what == "make" ? NrrMake() : NrrForce(); }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sNrrTestSim = ObjectGuid.InvalidObjectGuid; }
            sNrrSaid = r;
            sNrrAsked = key;
            DiagLine(head + r);
        }

        static string NrrClean()
        {
            string bad = "";
            int n = sNrrMade.Count;
            for (int i = n - 1; i >= 0; i--)
                try
                {
                    SimDescription d = sNrrMade[i];
                    Sim s = d.CreatedSim;
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " Sim " + i + " " + e.GetType().Name; }
            sNrrMade.Clear();
            NrrClear();
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static string NrrMake()
        {
            NrrClean();
            Simulator.Sleep(1u);
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            bool pack = GameUtils.IsInstalled(ProductVersion.EP8);
            string line = "Seasons installed " + pack + ", a played family with a home " + (home != null);
            if (!pack || home == null) return line + "; ready False";
            bool a = NrrBorn("Nora", home), b = a && NrrBorn("Nell", home);
            return line + ", test Sims in the garden " + (a && b) + "; ready " + (a && b);
        }

        // One of the played family, so that the tuning does not refuse her as a stranger on the lot.
        static bool NrrBorn(string first, Lot home)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Nrrest";
            Household.ActiveHousehold.Add(d);
            sNrrMade.Add(d);
            Sim s = d.Instantiate(home.GetCenterPosition());
            if (s == null) return false;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.SetValue(CommodityKind.Fun, -40f);
            return NrrGarden(s, home);
        }

        static bool NrrGarden(Sim s, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int k = 0; k < 8; k++)
            {
                float f = k < 4 ? 0.5f : 0.75f, x = mid.x + (lot.Corners[k % 4].x - mid.x) * f, z = mid.z + (lot.Corners[k % 4].z - mid.z) * f;
                Vector3 pos = new Vector3(x, World.GetTerrainHeight(x, z), z), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos)) continue;
                s.SetPosition(pos);
                s.SetForward(fwd);
                return true;
            }
            return false;
        }

        static object NrrCopy(object o) { return typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(o, null); }

        // This pair alone gets a copy of its tuning that asks for no snow. False: the pair has no tuning.
        static bool NrrNoSnow(InteractionObjectPair p)
        {
            if (p.Tuning == null) return false;
            InteractionTuning t = (InteractionTuning)NrrCopy(p.Tuning);
            t.Availability = (Availability)NrrCopy(t.Availability);
            t.Availability.SnowLevelValue = 0;
            typeof(InteractionObjectPair).GetField("mTuning", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(p, t);
            return true;
        }

        // What free will gives for this offer to this Sim now. -1: no tuning.
        static float NrrScore(Sim s, InteractionDefinition offer) { return NrrScore(s, offer, AutonomySearchType.Autonomy); }

        static float NrrScore(Sim s, InteractionDefinition offer, AutonomySearchType search)
        {
            InteractionObjectPair p = new InteractionObjectPair(offer, s);
            return NrrNoSnow(p) ? p.TestAndCalculateScore(s.Autonomy, search, InteractionFlags.Autonomous) : -1f;
        }

        static bool NrrHas(Sim s, InteractionInstance order)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i == order) return true;
            return false;
        }

        static bool NrrWait(Sim s, InteractionInstance order, float minutes)
        {
            DateAndTime start = SimClock.CurrentTime();
            while (SimClock.ElapsedTime(TimeUnit.Minutes, start) < minutes)
            {
                if (order != null && !NrrHas(s, order)) return true;
                Simulator.Sleep(1u);
            }
            return order == null;
        }

        // The game's own order through the Sim's own queue, with no spot for it. True: it was taken, searched once and ended.
        static bool NrrOrder(Sim s, bool freeWill, ref string line)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (int k = 0; k < 600 && s.InteractionQueue.Count > 0; k++) Simulator.Sleep(1u);
            bool idle = s.InteractionQueue.Count == 0;
            Snowman.MakeSnowman o = Snowman.MakeSnowman.Singleton.CreateInstance(Terrain.Singleton, s, new InteractionPriority(freeWill ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected),
                freeWill, true) as Snowman.MakeSnowman;
            o.Hit = new GameObjectHit(GameObjectHitType.LotTerrain);
            o.Hit.mPoint = s.Position;
            bool tuned = NrrNoSnow(o.InteractionObjectPair);
            sNrrTestMisses = 0;
            sNrrTestSim = s.ObjectId;
            bool taken, over;
            try
            {
                taken = s.InteractionQueue.Add(o);
                over = NrrWait(s, o, 30f);
                if (!over) s.InteractionQueue.CancelInteraction(o.Id);
            }
            finally { sNrrTestSim = ObjectGuid.InvalidObjectGuid; }
            line += "idle before " + idle + ", tuned " + tuned + ", taken " + taken + ", over " + over + ", searches without a spot " + sNrrTestMisses + "; ";
            return idle && tuned && taken && over && sNrrTestMisses == 1;
        }

        static string NrrForce()
        {
            bool on = ShortcutOn("noroomrest");
            Sim a = sNrrMade.Count == 2 ? sNrrMade[0].CreatedSim : null, b = sNrrMade.Count == 2 ? sNrrMade[1].CreatedSim : null;
            if (a == null || b == null) return "the test Sims are missing; verdict: SETUP";
            for (int i = 0; i < 10; i++) PatchCounters()[kNrr + i] = 0;
            NrrClear();
            InteractionDefinition man = (InteractionDefinition)(object)Snowman.AutonomousMakeSnowman.Singleton, angel = (InteractionDefinition)(object)SnowAngel.AutonomousMakeSnowAngel.Singleton;
            ulong lot = a.LotCurrent.LotId;
            bool a0 = NrrScore(a, man) > 0f, b0 = NrrScore(b, man) > 0f, g0 = NrrScore(a, angel) > 0f;
            string line = "offered before: first Sim " + a0 + ", second Sim " + b0 + ", snow angel " + g0 + "; order of free will: ";
            bool ran = NrrOrder(a, true, ref line);
            bool a1 = NrrScore(a, man) > 0f, b1 = NrrScore(b, man) > 0f, g1 = NrrScore(a, angel) > 0f;
            bool click = NrrScore(a, man, AutonomySearchType.BuffAutoSolve) > 0f;  // the second search after a click on a pet's moodlet: an order of the player
            line += "offered again at once: first Sim " + a1 + ", second Sim " + b1 + ", snow angel " + g1 + ", by a click on a moodlet " + click + "; ";
            NrrWait(a, null, 8f);
            bool stay = a.LotCurrent != null && b.LotCurrent != null && a.LotCurrent.LotId == lot && b.LotCurrent.LotId == lot;
            bool a2 = NrrScore(a, man) > 0f, b2 = NrrScore(b, man) > 0f;
            line += "8 minutes later: first Sim " + a2 + ", second Sim " + b2 + "; order of the player to the second: ";
            bool ordered = NrrOrder(b, false, ref line);
            bool b3 = NrrScore(b, man) > 0f;
            NrrClear();
            bool a3 = NrrScore(a, man) > 0f;
            line += "offered to her after it " + b3 + "; notes cleared as after build mode: first Sim " + a3;
            bool premise = a0 && b0 && g0 && ran && ordered && stay && g1 && b2 && b3 && a3;
            string v = !premise ? "SETUP" : !click ? (on ? "WRONG" : "SETUP") : a1 && b1 && a2 ? (on ? "WRONG" : "BROKEN") : !a1 && !b1 && !a2 ? (on ? "FIXED" : "NOBUG") : "WRONG";
            return line + (stay ? "" : "; a test Sim left the lot") + "; verdict: " + v;
        }
    }
}
