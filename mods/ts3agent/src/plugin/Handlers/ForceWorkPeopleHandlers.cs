using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.RabbitHoles.PrivateEyePoliceWorkTones;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12535, one command per switch: it picks the NPCs, gives some of them a job, plays the controls and
    // the case, reads and takes the jobs away again. It prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // "setup:" errors say nothing about the fix, "control failed" ends the run. FtmqGet / FtmqMake: ForceTalkMemoryHandlers.cs.
    // Never save afterwards.
    public static partial class Handlers
    {
        delegate string FwpdfdFn(int slot, out bool bug, out bool good);

        static void RegisterForceWorkPeople()
        {
            Dispatcher.Register("exbosstown_force", Gate(kLiveOnly, delegate (Args a) { return FwpdfdRun("exbosstown", 120470, FwpdfdBoss); }));
            Dispatcher.Register("hangswitch_force", Gate(kLiveOnly, delegate (Args a) { return FwpdfdRun("hangswitch", 120473, FwpdfdHang); }));
        }

        static readonly List<Career> sFwpdfdJobs = new List<Career>();  // jobs the command gave out, ended ones too

        static int FwpdfdCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }

        static object FwpdfdRun(string sw, int slot, FwpdfdFn play)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120475) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            FwpdfdUndo();
            int errors = FwpdfdCount(slot + 2);
            try
            {
                bool bug, good;
                string what = play(slot, out bug, out good);
                errors = FwpdfdCount(slot + 2) - errors;
                Dictionary<string, object> r = Util.Obj();
                r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; control ok; errors " + errors
                    + "; verdict: " + (errors != 0 ? "NOBUG" : bug ? "BROKEN" : good ? "FIXED" : "NOBUG");
                return r;
            }
            finally { FwpdfdUndo(); }
        }

        static void FwpdfdUndo()
        {
            foreach (Career job in sFwpdfdJobs)
            {
                SimDescription owner = job.OwnerDescription;
                if (owner == null || owner.CareerManager == null) continue;
                job.SetBoss(null);
                foreach (SimDescription s in new List<SimDescription>(job.Coworkers)) job.RemoveCoworker(s);
                if (owner.Occupation == job) job.LeaveJob(false, Career.LeaveJobReason.kDebug);
                owner.CareerManager.QuitCareers.Remove(job.Guid);  // he never had this career before (FwpdfdHire)
            }
            sFwpdfdJobs.Clear();
        }

        // ---- people --------------------------------------------------------------------------------------------------------

        static bool FwpdfdAdult(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.IsValidDescription && s.SimDescription.YoungAdultOrAdult && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                && s.Service == null && s.SimDescription.AssignedRole == null && s.Household != null && !s.Household.IsSpecialHousehold && s.CareerManager != null;
        }

        // An NPC with a workplace whom nobody has as boss or colleague yet. A boss is level 5 or higher: EA promotes a lower one.
        // If the town has none, an NPC without a job gets one; as boss he is then promoted by EA (Career.SetBoss).
        static Sim FwpdfdWorker(int level, Sim not)
        {
            int workers = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == not || !FwpdfdAdult(s)) continue;
                Career job = s.CareerManager.OccupationAsCareer;
                if (job == null || job is School || job.CareerLoc == null || job.CareerLoc.Owner == null || job.CurLevel == null) continue;
                workers++;
                if (job.CurLevel.Level >= level && !s.CareerManager.IsBoss && !s.CareerManager.IsCoworker) return s;
            }
            string why = "no NPC at level " + level + " or higher who is nobody's boss or colleague (NPCs with a workplace: " + workers + ")";
            foreach (OccupationNames name in new OccupationNames[] { OccupationNames.Business, OccupationNames.Medical, OccupationNames.Culinary, OccupationNames.LawEnforcement })
            {
                Career known = CareerManager.GetStaticCareer(name);
                if (known == null) continue;
                foreach (CareerLocation place in known.Locations)
                    if (place.Owner != null) return FwpdfdHire(place, name, true, why).OwnerDescription.CreatedSim;
            }
            throw new McpException("setup: " + why + ", and the town has no office, hospital, restaurant or police station to give one a job");
        }

        // An NPC without a job and never in this career gets one at the place. free: nobody has him as boss or colleague.
        static Career FwpdfdHire(CareerLocation place, OccupationNames career, bool free, string why)
        {
            int adults = 0, seen = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FwpdfdAdult(s)) continue;
                adults++;
                if (s.Occupation != null || s.CareerManager.QuitCareers.ContainsKey(career) || (free && (s.CareerManager.IsBoss || s.CareerManager.IsCoworker))) continue;
                seen++;
                AcquireOccupationParameters p = new AcquireOccupationParameters(place, false, false);
                p.CharacterImportRequest = false;
                bool got = s.AcquireOccupation(p);
                Career job = s.OccupationAsCareer;
                if (job != null) sFwpdfdJobs.Add(job);
                if (got && job != null && job.Guid == career) return job;
            }
            throw new McpException("setup: " + (why == null ? "" : why + "; ") + "no NPC took a job as " + career + " (adult NPCs in the world: " + adults + ", without a job and asked: " + seen + ", jobs given before: " + sFwpdfdJobs.Count + ")");
        }

        // ---- exbosstown ----------------------------------------------------------------------------------------------------

        static string FwpdfdTies(Sim boss, Sim mate) { return "boss " + (boss.CareerManager.IsBoss ? "yes" : "no") + ", colleague " + (mate.CareerManager.IsCoworker ? "yes" : "no"); }

        static void FwpdfdWant(string when, string want, string ties, int would)
        {
            if (ties != want || would != 0) throw new McpException("control failed: " + when + ": " + ties + " (wanted " + want + "), would " + would);
        }

        static string FwpdfdBoss(int slot, out bool bug, out bool good)
        {
            Sim boss = FwpdfdWorker(5, null), mate = FwpdfdWorker(1, boss);
            Career place = boss.CareerManager.OccupationAsCareer;
            int would = FwpdfdCount(slot);
            // classmates: a school is not the owner's Occupation, its colleagues count all the same
            School school = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (school == null && s != null && s.IsHuman && !s.IsSelectable && s.CareerManager != null && s.SimDescription.IsValidDescription) school = s.CareerManager.School;
            if (school == null) throw new McpException("setup: no NPC goes to school");
            school.AddCoworker(mate.SimDescription);
            string ties = FwpdfdTies(boss, mate);
            school.RemoveCoworker(mate.SimDescription);
            FwpdfdWant("a classmate", "boss no, colleague yes", ties, FwpdfdCount(slot) - would);

            Career job = FwpdfdHire(place.CareerLoc, place.Guid, false, null);
            Sim worker = job.OwnerDescription.CreatedSim;
            job.SetBoss(boss.SimDescription);
            job.AddCoworker(mate.SimDescription);
            if (job.Boss != boss.SimDescription || !job.Coworkers.Contains(mate.SimDescription)) throw new McpException("setup: the new job did not take the boss or the colleague");
            FwpdfdWant("he works with them", "boss yes, colleague yes", FwpdfdTies(boss, mate), FwpdfdCount(slot) - would);

            job.LeaveJob(false, Career.LeaveJobReason.kQuit);
            if (job.OwnerDescription.Occupation != null) throw new McpException("setup: he still has the job");
            would = FwpdfdCount(slot); int done = FwpdfdCount(slot + 1);
            string after = FwpdfdTies(boss, mate);
            would = FwpdfdCount(slot) - would; done = FwpdfdCount(slot + 1) - done;

            GreyedOutTooltipCallback tip = null;
            if (!SocialTest.TestBegForJobBack(worker, boss, null, false, ref tip))
                throw new McpException("control failed: he cannot beg for the job back: old boss kept " + (job.Boss == boss.SimDescription) + ", careers he left " + worker.CareerManager.QuitCareers.Count);
            Career other = FwpdfdHire(place.CareerLoc, place.Guid, false, null);  // somebody else, who stays
            if (other.OwnerDescription == job.OwnerDescription) throw new McpException("setup: the same Sim got the second job");
            other.SetBoss(boss.SimDescription);
            other.AddCoworker(mate.SimDescription);
            int before = FwpdfdCount(slot);
            FwpdfdWant("a second one works with them", "boss yes, colleague yes", FwpdfdTies(boss, mate), FwpdfdCount(slot) - before);

            bug = after == "boss yes, colleague yes" && would == 2 && done == 0;
            good = after == "boss no, colleague no" && would == 2 && done == 2;
            return "after he quit, still protected: " + after + ", would " + would + ", fixed " + done;
        }

        // ---- hangswitch ----------------------------------------------------------------------------------------------------

        // Four of EA's intervals in 32 steps; a change of partners sets the tone's time back to 0. No time passes for the liking.
        static string FwpdfdChanges(TimedTone tone, InteractionInstance work)
        {
            float every = (float)FtmqGet(null, tone.GetType(), "kNumMinutesBetweenSocializeSwitch");
            string at = "";
            for (int i = 1; i <= 32; i++)
            {
                float total = (float)FtmqGet(tone, typeof(TimedTone), "mTotalTime") + every / 8f;
                FtmqSet(tone, typeof(TimedTone), "mTotalTime", total);
                tone.OnTimePassed(work, total, 0f);
                if ((float)FtmqGet(tone, typeof(TimedTone), "mTotalTime") == 0f) at += (at == "" ? "" : " ") + i / 8f;
            }
            if (!at.StartsWith("1 ")) throw new McpException("control failed: the first change is not after one interval (" + every + " min), changes at intervals: " + (at == "" ? "none" : at));
            return at;
        }

        static string FwpdfdHang(int slot, out bool bug, out bool good)
        {
            Sim mate = FwpdfdWorker(1, null);
            Career place = mate.CareerManager.OccupationAsCareer;
            Career job = FwpdfdHire(place.CareerLoc, place.Guid, false, null);
            job.AddCoworker(mate.SimDescription);
            Relationship.Get(job.OwnerDescription, mate.SimDescription, true).MakeAcquaintances();
            int would = FwpdfdCount(slot), done = FwpdfdCount(slot + 1);
            HangWithCoworkersTone chat = new HangWithCoworkersTone();
            chat.Career = job;
            string mates = FwpdfdChanges(chat, null);

            // the Private Eye with the police officers he knows
            Sim eye = job.OwnerDescription.CreatedSim;
            PoliceStation station = null;
            SimDescription officer = null;
            foreach (PoliceStation p in Sims3.Gameplay.Queries.GetObjects<PoliceStation>())
                foreach (CareerLocation l in p.CareerLocations.Values)
                    foreach (SimDescription s in l.Workers)
                        if (officer == null && s != null && s.IsValidDescription && s != eye.SimDescription) { officer = s; station = p; }
            if (officer == null)  // a police station nobody works at: an NPC without a job joins
            {
                Career police = CareerManager.GetStaticCareer(OccupationNames.LawEnforcement);
                CareerLocation post = null;
                if (police != null) foreach (CareerLocation l in police.Locations) if (post == null && l.Owner is PoliceStation) post = l;
                if (post == null) throw new McpException("setup: no police station in this town (police workplaces: " + (police == null ? 0 : police.Locations.Count) + ")");
                station = (PoliceStation)post.Owner;
                officer = FwpdfdHire(post, OccupationNames.LawEnforcement, false, "no officer at the police station").OwnerDescription;
            }
            Relationship.Get(eye.SimDescription, officer, true).MakeAcquaintances();
            string cops = FwpdfdChanges(new PrivateEyeHangWithCopsTone(), FtmqMake(typeof(PoliceStation.LowLevelPoliceWork), station, eye));
            would = FwpdfdCount(slot) - would; done = FwpdfdCount(slot + 1) - done;
            bug = mates == "1 3" && cops == "1 3" && would > 0 && done == 0;
            good = mates == "1 2 3 4" && cops == "1 2 3 4" && would == 6 && done == 6;
            return "partners change at intervals " + mates + " (colleagues), " + cops + " (police), would " + would + ", fixed " + done;
        }
    }
}
