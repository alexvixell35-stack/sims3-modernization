using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12224 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Both writers and the grave are made for the test and removed by undo; the money goes back.
    public static partial class Handlers
    {
        static void RegisterForceHeirRoyalties()
        {
            Dispatcher.Register("heirroyalties_force", delegate (Args a) { return FhrwRun(a, 0); });
        }

        static readonly string[] kFhrwSwitch = { "heirroyalties" };
        static readonly int[] kFhrwWould = { 114209 };
        const BindingFlags kFhrwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhrwBase;
        static bool sFhrwSet;
        static Household sFhrwHouse;
        static SimDescription sFhrwDead, sFhrwAway;
        static Writing.RoyaltyAlarm sFhrwAlarm, sFhrwAwayAlarm;
        static Urnstone sFhrwGrave;
        static int sFhrwLength, sFhrwPaid;
        static bool sFhrwBug;
        static string sFhrwWhat;

        // A test Sim without a Sim object and with one book that has two weekly payments of 100 left.
        static SimDescription FhrwWriter(string name, out Writing.RoyaltyAlarm alarm)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Test"; d.LastName = name;
            Writing w = d.SkillManager.AddElement(SkillNames.Writing) as Writing;
            if (w == null) throw new McpException("the test Sim gets no writing skill");
            w.AddBookToRoyaltyAlarm("Test Book", 100);
            w.WeeklyRoyaltyTotal += 100;
            alarm = (Writing.RoyaltyAlarm)typeof(Writing).GetField("mRoyaltyAlarm", kFhrwAll).GetValue(w);
            alarm.RoyaltyList[0].TimesPaid = sFhrwLength - 2;
            return d;
        }

        static void FhrwDrop(SimDescription d, Writing.RoyaltyAlarm a)
        {
            if (a != null && a.RoyaltyList.Count > 0) a.RemoveRoyaltyAlarm();
            if (d != null) d.Dispose();
        }

        static object FhrwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhrwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhrwUndo(); sFhrwSet = true; FhrwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhrwSet; FhrwUndo(); return r; }
            if (!sFhrwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114211) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhrwBase = (int[])c.Clone(); FhrwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhrwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhrwWould[part];
            int would = c[ws] - sFhrwBase[ws], fixd = c[ws + 1] - sFhrwBase[ws + 1], err = c[ws + 2] - sFhrwBase[ws + 2];
            bool bug;
            string detail = FhrwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhrwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhrwSwitch[part];
            switch (sw)
            {
                case "heirroyalties":
                {
                    if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null) throw new McpException("no active household");
                    if (!GameUtils.IsCurrentWorldLivable()) throw new McpException("EA pays no royalties in this world");
                    sFhrwHouse = Sim.ActiveActor.Household;
                    sFhrwLength = (int)typeof(Writing).GetField("kRoyaltyLength", kFhrwAll).GetValue(null);
                    sFhrwDead = FhrwWriter("Dead", out sFhrwAlarm);
                    sFhrwAway = FhrwWriter("Away", out sFhrwAwayAlarm);
                    sFhrwDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    // The grave is made while he is in the household, as at a real death; he is in it for this one call only.
                    FieldInfo f = typeof(SimDescriptionCore).GetField("mHousehold", kFhrwAll);
                    f.SetValue(sFhrwDead, sFhrwHouse);
                    try { sFhrwGrave = Urnstone.CreateGrave(sFhrwDead, false, false); }
                    finally { f.SetValue(sFhrwDead, null); }
                    if (sFhrwGrave == null || sFhrwGrave.OriginalHousehold != sFhrwHouse) throw new McpException("no grave with the household on it");
                    break;
                }
            }
        }

        static void FhrwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhrwSwitch[part];
            switch (sw)
            {
                case "heirroyalties":
                {
                    int start = sFhrwHouse.FamilyFunds;
                    // Two payments are left: the third week must pay nothing.
                    for (int i = 0; i < 3; i++) sFhrwAlarm.AlarmCallBack();
                    int paid = sFhrwHouse.FamilyFunds - start;
                    sFhrwAwayAlarm.AlarmCallBack();
                    int away = sFhrwHouse.FamilyFunds - start - paid;
                    sFhrwPaid = paid + away;
                    bool waits = away == 0 && sFhrwAwayAlarm.RoyaltyList.Count == 1 && sFhrwAwayAlarm.RoyaltyList[0].TimesPaid == sFhrwLength - 2;
                    sFhrwWhat = "3 weeks after a writer's death with 2 payments of 100 left: the household got " + paid + ", books left " + sFhrwAlarm.RoyaltyList.Count + "; a living writer who is away keeps his payments " + waits;
                    sFhrwBug = paid != 200 || sFhrwAlarm.RoyaltyList.Count != 0 || !waits;
                    break;
                }
            }
        }

        static string FhrwRead(int part, out bool bug)
        {
            bug = sFhrwBug;
            return sFhrwWhat;
        }

        static void FhrwUndo()
        {
            if (sFhrwHouse != null && sFhrwPaid != 0) sFhrwHouse.ModifyFamilyFunds(-sFhrwPaid);
            if (sFhrwGrave != null && !sFhrwGrave.HasBeenDestroyed) { sFhrwGrave.SetDeadSimDescription(null); sFhrwGrave.Destroy(); }
            FhrwDrop(sFhrwDead, sFhrwAlarm); FhrwDrop(sFhrwAway, sFhrwAwayAlarm);
            sFhrwHouse = null; sFhrwDead = sFhrwAway = null; sFhrwAlarm = sFhrwAwayAlarm = null; sFhrwGrave = null; sFhrwPaid = 0; sFhrwWhat = null; sFhrwBug = false;
            sFhrwSet = false; sFhrwBase = null;
        }
    }
}
