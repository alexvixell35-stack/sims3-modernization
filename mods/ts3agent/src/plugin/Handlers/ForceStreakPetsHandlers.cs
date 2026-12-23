using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // streakpets_force (repro streakpets-force, docs/2131): EA's Streak.Run ends at once (Inappropriate reaction, no streak)
    // when any Sim object within kRadiusToCheckForTeens (shipped 40 m) is teen or below, and a puppy, kitten or foal counts.
    //   {op: "setup"}   picks a grown human Sim on a normal lot with no human kid in that radius and none on the lot (an NPC at
    //                   home first), and a baby animal in it: one that is there, else a new puppy (EA's
    //                   GeneticsPet.MakeRandomPet, added to a townie household with room, never the active one; "undo"
    //                   removes it). Remembers the counters.
    //   {op: "trigger"} cancels the Sim's queue and queues EA's own Sim.Streak (not autonomous), so EA's Test and Run run
    //                   on the Sim's own task. The counters are taken right before.
    //   {op: "read"}    line "streakpets force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas since
    //                   the trigger. BROKEN = Run saw only animals in the radius and EA's refusal stood (would up);
    //                   FIXED = the same case and the streak went on (fixed up). The Streaker moodlet is reported too.
    //   {op: "undo"}    cancels the streak and removes a puppy setup made.
    public static partial class Handlers
    {
        static void RegisterForceStreakPets() { Dispatcher.Register("streakpets_force", ForceStreakPets); }

        static Sim sSkfSim, sSkfPet;
        static SimDescription sSkfMade;
        static int[] sSkfBase;
        const int kSkfWould = 28600, kSkfFixed = 28601, kSkfErr = 28602;
        static float sSkfRadius;  // EA's kRadiusToCheckForTeens, read at setup: a human kid anywhere in it voids the arm

        static void SkfReadRadius()
        {
            System.Reflection.FieldInfo f = typeof(Sim.Streak).GetField("kRadiusToCheckForTeens", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (f == null) throw new McpException("streakpets_force: Sim+Streak.kRadiusToCheckForTeens not found");
            float r = (float)f.GetValue(null);
            if (r > 1f) sSkfRadius = r;  // the fix shrinks it to 0.01 only while a streak runs
            if (sSkfRadius <= 0f) throw new McpException("streakpets_force: a streak is running, its radius is not EA's");
        }

        static int[] SkfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSkfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SkfKid(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.TeenOrBelow; }

        // a baby animal / a human kid among the Sims EA's query at Run would see
        static Sim SkfNear(Sim at, bool human)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(at.Position, sSkfRadius))
                if (SkfKid(s) && s.SimDescription.IsHuman == human) return s;
            return null;
        }

        static bool SkfCanStreak(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAbove) return false;
            if (s.SimDescription.AssignedRole != null || s.Service != null || s.SimDescription.IsDead || s.InteractionQueue == null || s.BuffManager == null) return false;
            if (s.OccultManager == null || s.OccultManager.HasOccultType(Sims3.UI.Hud.OccultTypes.Ghost) || s.OccultManager.DisallowClothesChange() || s.BuffManager.DisallowClothesChange()) return false;
            Lot lot = s.LotCurrent;
            if (lot == null || lot.IsWorldLot || lot.IsTeenOrYoungerOnLot() || lot.IsPoliceOnLot()) return false;
            return SkfNear(s, true) == null;
        }

        static object ForceStreakPets(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sSkfMade != null; SkfUndo1411(); Dictionary<string, object> u = Util.Obj(); u["puppy_removed"] = had; return u; }
            if (op == "setup")
            {
                SkfReadRadius();
                if (sSkfSim == null || !SkfCanStreak(sSkfSim))
                {
                    Sim pick = null, spare = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!SkfCanStreak(s)) continue;
                        bool npc = !s.IsSelectable && s.Household != Household.ActiveHousehold;
                        if (npc && s.LotCurrent == s.LotHome) { pick = s; break; }
                        if (spare == null || (npc && (spare.IsSelectable || spare.Household == Household.ActiveHousehold))) spare = s;
                    }
                    sSkfSim = pick ?? spare;
                }
                if (sSkfSim == null) throw new McpException("streakpets_force: no grown human Sim on a normal lot without a human kid on the lot or within " + sSkfRadius + " m");
                sSkfPet = SkfNear(sSkfSim, false);
                if (sSkfPet == null)
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("streakpets_force needs Pets (EP5) for a puppy");
                    Household home = null;
                    foreach (Household h in Household.sHouseholdList)
                        if (h != null && !h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) { home = h; break; }
                    if (home == null) throw new McpException("streakpets_force: no townie household with room for a puppy");
                    SimDescription pup = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Child, RandomUtil.CoinFlip() ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                    if (pup == null) throw new McpException("streakpets_force: the game made no puppy");
                    GeneticsPet.AssignRandomTraits(pup);
                    home.Add(pup);
                    sSkfMade = pup;
                    Vector3 p = sSkfSim.Position;
                    Sim ps = pup.Instantiate(new Vector3(p.x + 1.5f, p.y, p.z));
                    if (ps == null) { SkfUndo1411(); throw new McpException("streakpets_force: the puppy did not instantiate"); }
                    sSkfPet = SkfNear(sSkfSim, false);
                    if (sSkfPet == null) { SkfUndo1411(); throw new McpException("streakpets_force: the new puppy is not within " + sSkfRadius + " m of " + sSkfSim.FullName); }
                }
                sSkfBase = (int[])SkfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sSkfSim.FullName; r["lot"] = sSkfSim.LotCurrent.Name; r["animal"] = sSkfPet.FullName;
                r["animal_age"] = sSkfPet.SimDescription.Age.ToString(); r["animal_species"] = sSkfPet.SimDescription.Species.ToString();
                r["puppy_made"] = sSkfMade != null;
                return r;
            }
            if (sSkfSim == null || sSkfBase == null) throw new McpException("streakpets_force: run op setup first");
            if (op == "trigger")
            {
                if (!SkfCanStreak(sSkfSim) || SkfNear(sSkfSim, false) == null) throw new McpException("streakpets_force: the setup no longer holds (run op setup again)");
                sSkfSim.InteractionQueue.CancelAllInteractions();
                InteractionInstance ii = Sim.Streak.Singleton.CreateInstance(sSkfSim, sSkfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sSkfBase = (int[])SkfCounters().Clone();
                bool queued = sSkfSim.InteractionQueue.AddNext(ii);
                Dictionary<string, object> t = Util.Obj();
                t["queued"] = queued;
                if (!queued) throw new McpException("streakpets_force: EA's queue refused Sim.Streak for " + sSkfSim.FullName);
                return t;
            }
            if (op != "read") throw new McpException("streakpets_force: op setup|trigger|read|undo");
            int[] c = SkfCounters();
            int would = c[kSkfWould] - sSkfBase[kSkfWould], fix = c[kSkfFixed] - sSkfBase[kSkfFixed], err = c[kSkfErr] - sSkfBase[kSkfErr];
            bool? on = ModOn("streakpets");
            bool buff = !sSkfSim.HasBeenDestroyed && sSkfSim.BuffManager != null && sSkfSim.BuffManager.HasElement(BuffNames.Streaker);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "streakpets force (switch " + (on == true ? "on" : "off") + "): " + sSkfSim.FullName + " queued Streak with a baby animal ("
                + (sSkfPet != null && !sSkfPet.HasBeenDestroyed ? sSkfPet.FullName : "gone") + ") and no human kid within " + sSkfRadius + " m; refused for the animal " + would
                + ", streak let through " + fix + ", Streaker moodlet " + (buff ? "yes" : "no") + ", errors " + err + "; verdict: " + verdict;
            res["would_28600"] = would; res["fixed_28601"] = fix; res["errors_28602"] = err; res["streaker_moodlet"] = buff;
            return res;
        }

        static void SkfUndo1411()
        {
            try { if (sSkfSim != null && !sSkfSim.HasBeenDestroyed && sSkfSim.InteractionQueue != null) sSkfSim.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            if (sSkfMade != null)
            {
                try { if (sSkfMade.Household != null) sSkfMade.Household.Remove(sSkfMade); sSkfMade.Dispose(true, false, true); } catch (Exception) { }
                sSkfMade = null;
            }
            sSkfPet = null;
        }
    }
}
