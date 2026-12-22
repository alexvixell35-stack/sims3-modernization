using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11801 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The agent is made for the test, never put into the world, and disposed again. swdaycareempty has no step: it needs a whole visit.
    public static partial class Handlers
    {
        static void RegisterForceCareerNews()
        {
            Dispatcher.Register("raidnotice_force", delegate (Args a) { return FnwRun(a, 0); });
            Dispatcher.Register("strangernotes_force", delegate (Args a) { return FnwRun(a, 1); });
        }

        static readonly string[] kFnwSwitch = { "raidnotice", "strangernotes" };
        static readonly int[] kFnwWould = { 105030, 105033 };
        const BindingFlags kFnwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFnwBase;
        static bool sFnwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FnwPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        static Sim sFnwSim;
        static SimDescription sFnwAway;
        static Household sFnwHome;
        static bool sFnwBug;
        static string sFnwWhat;

        // The messages on the screen right now.
        static int FnwNotes()
        {
            System.Collections.IDictionary d = (System.Collections.IDictionary)typeof(Sims3.UI.NotificationManager).GetField("mNotifications", kFnwAll).GetValue(Sims3.UI.NotificationManager.Instance);
            int n = 0;
            foreach (System.Collections.ICollection c in d.Values) n += c.Count;
            return n;
        }

        static object FnwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFnwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FnwUndo(); sFnwSet = true; FnwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFnwSet; FnwUndo(); return r; }
            if (!sFnwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 105035) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFnwBase = (int[])c.Clone(); FnwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFnwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFnwWould[part];
            int would = c[ws] - sFnwBase[ws], fixd = c[ws + 1] - sFnwBase[ws + 1], err = c[ws + 2] - sFnwBase[ws + 2];
            bool bug;
            string detail = FnwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FnwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFnwSwitch[part];
            switch (sw)
            {
                case "raidnotice":
                {
                    Sim near = FnwPick();
                    CareerLocation loc = Career.FindClosestCareerLocation(near, OccupationNames.LawEnforcement);
                    if (loc == null) throw new McpException("no police station in this world");
                    sFnwHome = Household.Create();
                    sFnwHome.SetName("Fnwtest");
                    SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                    d.FirstName = "Agent"; d.LastName = "Fnwtest";
                    sFnwHome.Add(d);
                    sFnwAway = d;
                    AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, false);
                    p.CharacterImportRequest = false;
                    if (!d.AcquireOccupation(p) || !(d.Occupation is LawEnforcement)) throw new McpException("EA refused the job");
                    LawEnforcement job = (LawEnforcement)d.Occupation;
                    CareerLevel before = null;
                    foreach (Dictionary<int, CareerLevel> branch in job.CareerLevels.Values)
                        foreach (CareerLevel l in branch.Values) if (l.NextLevels.Count == 1 && l.NextLevels[0].PromotionRewardData == "RaidCriminals") before = l;
                    if (before == null) throw new McpException("no level that leads to the raids");
                    job.CurLevel = before;
                    r["level"] = job.CurLevel.Level;
                    break;
                }
                case "strangernotes":
                {
                    sFnwSim = FnwPick();
                    break;
                }
            }
        }

        static void FnwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFnwSwitch[part];
            switch (sw)
            {
                case "raidnotice":
                {
                    Career job = (Career)sFnwAway.Occupation;
                    int before = job.CurLevel.Level;
                    string error = "none";
                    try { job.PromoteSim(); } catch (NullReferenceException e) { error = e.GetType().Name; }
                    sFnwBug = job.CurLevel.Level == before;
                    sFnwWhat = "an agent out of the world is promoted: level " + before + " then " + job.CurLevel.Level + ", script error " + error;
                    break;
                }
                case "strangernotes":
                {
                    Telescope t = new Telescope();  // only its method is used
                    int before = FnwNotes();
                    t.ShowTNSForFallingMeteor(sFnwSim, FallenRock.MakeFallenRock(RockGemMetal.SpaceRockMedium) as FallenRock);
                    sFnwBug = FnwNotes() > before;
                    sFnwWhat = "a stranger finds a falling meteor and the player is told " + sFnwBug;
                    break;
                }
            }
        }

        static string FnwRead(int part, out bool bug)
        {
            bug = sFnwBug;
            return sFnwWhat;
        }

        static void FnwUndo()
        {
            if (sFnwAway != null && sFnwAway.IsValidDescription)
            {
                if (sFnwAway.Occupation != null) sFnwAway.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                sFnwAway.Dispose();
            }
            if (sFnwHome != null && !sFnwHome.HasBeenDestroyed) sFnwHome.Destroy();
            sFnwAway = null; sFnwHome = null; sFnwSim = null; sFnwWhat = null; sFnwBug = false;
            sFnwSet = false; sFnwBase = null;
        }
    }
}
