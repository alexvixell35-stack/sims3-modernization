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
            Dispatcher.Register("heirroyalties_force", delegate (Args a) { return FhrRun(a, 0); });
        }

        static readonly string[] kFhrSwitch = { "heirroyalties" };
        static readonly int[] kFhrWould = { 114209 };
        const BindingFlags kFhrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhrBase;
        static bool sFhrSet;
        static Household sFhrHouse;
        static SimDescription sFhrDead, sFhrAway;
        static Writing.RoyaltyAlarm sFhrAlarm, sFhrAwayAlarm;
        static Urnstone sFhrGrave;
        static int sFhrLength, sFhrPaid;
        static bool sFhrBug;
        static string sFhrWhat;

        // A test Sim without a Sim object and with one book that has two weekly payments of 100 left.
        static SimDescription FhrWriter(string name, out Writing.RoyaltyAlarm alarm)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Test"; d.LastName = name;
            Writing w = d.SkillManager.AddElement(SkillNames.Writing) as Writing;
            if (w == null) throw new McpException("the test Sim gets no writing skill");
            w.AddBookToRoyaltyAlarm("Test Book", 100);
            w.WeeklyRoyaltyTotal += 100;
            alarm = (Writing.RoyaltyAlarm)typeof(Writing).GetField("mRoyaltyAlarm", kFhrAll).GetValue(w);
            alarm.RoyaltyList[0].TimesPaid = sFhrLength - 2;
            return d;
        }

        static void FhrDrop(SimDescription d, Writing.RoyaltyAlarm a)
        {
            if (a != null && a.RoyaltyList.Count > 0) a.RemoveRoyaltyAlarm();
            if (d != null) d.Dispose();
        }

        static object FhrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhrUndo(); sFhrSet = true; FhrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhrSet; FhrUndo(); return r; }
            if (!sFhrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114211) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhrBase = (int[])c.Clone(); FhrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhrWould[part];
            int would = c[ws] - sFhrBase[ws], fixd = c[ws + 1] - sFhrBase[ws + 1], err = c[ws + 2] - sFhrBase[ws + 2];
            bool bug;
            string detail = FhrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhrSwitch[part];
            switch (sw)
            {
                case "heirroyalties":
                {
                    if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null) throw new McpException("no active household");
                    if (!GameUtils.IsCurrentWorldLivable()) throw new McpException("EA pays no royalties in this world");
                    sFhrHouse = Sim.ActiveActor.Household;
                    sFhrLength = (int)typeof(Writing).GetField("kRoyaltyLength", kFhrAll).GetValue(null);
                    sFhrDead = FhrWriter("Dead", out sFhrAlarm);
                    sFhrAway = FhrWriter("Away", out sFhrAwayAlarm);
                    sFhrDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    // The grave is made while he is in the household, as at a real death; he is in it for this one call only.
                    FieldInfo f = typeof(SimDescriptionCore).GetField("mHousehold", kFhrAll);
                    f.SetValue(sFhrDead, sFhrHouse);
                    try { sFhrGrave = Urnstone.CreateGrave(sFhrDead, false, false); }
                    finally { f.SetValue(sFhrDead, null); }
                    if (sFhrGrave == null || sFhrGrave.OriginalHousehold != sFhrHouse) throw new McpException("no grave with the household on it");
                    break;
                }
            }
        }

        static void FhrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhrSwitch[part];
            switch (sw)
            {
                case "heirroyalties":
                {
                    int start = sFhrHouse.FamilyFunds;
                    // Two payments are left: the third week must pay nothing.
                    for (int i = 0; i < 3; i++) sFhrAlarm.AlarmCallBack();
                    int paid = sFhrHouse.FamilyFunds - start;
                    sFhrAwayAlarm.AlarmCallBack();
                    int away = sFhrHouse.FamilyFunds - start - paid;
                    sFhrPaid = paid + away;
                    bool waits = away == 0 && sFhrAwayAlarm.RoyaltyList.Count == 1 && sFhrAwayAlarm.RoyaltyList[0].TimesPaid == sFhrLength - 2;
                    sFhrWhat = "3 weeks after a writer's death with 2 payments of 100 left: the household got " + paid + ", books left " + sFhrAlarm.RoyaltyList.Count + "; a living writer who is away keeps his payments " + waits;
                    sFhrBug = paid != 200 || sFhrAlarm.RoyaltyList.Count != 0 || !waits;
                    break;
                }
            }
        }

        static string FhrRead(int part, out bool bug)
        {
            bug = sFhrBug;
            return sFhrWhat;
        }

        static void FhrUndo()
        {
            if (sFhrHouse != null && sFhrPaid != 0) sFhrHouse.ModifyFamilyFunds(-sFhrPaid);
            if (sFhrGrave != null && !sFhrGrave.HasBeenDestroyed) { sFhrGrave.SetDeadSimDescription(null); sFhrGrave.Destroy(); }
            FhrDrop(sFhrDead, sFhrAlarm); FhrDrop(sFhrAway, sFhrAwayAlarm);
            sFhrHouse = null; sFhrDead = sFhrAway = null; sFhrAlarm = sFhrAwayAlarm = null; sFhrGrave = null; sFhrPaid = 0; sFhrWhat = null; sFhrBug = false;
            sFhrSet = false; sFhrBase = null;
        }
    }
}
