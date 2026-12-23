using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // punisherbot_force (docs/2145 forced repro): asks EA's Punishment.GetValidPunisher (our hook when installed) who should
    // scold, with a household Plumbot that has no RoboNanny chip as the nearest candidate. Test only.
    // GetValidPunisher reads only its owner's lot, room and position, so the Punishment is a bare object (FormatterServices,
    // no constructor, no alarms) whose owner is the bot itself: the bot stands where the misbehaving child would stand, at
    // distance 0, so EA's order (same room, then nearest) always puts it first.
    //   {op: "setup"}    uses a selectable Plumbot without the chip that EA's IsSimValidPunisher accepts; if the household
    //                    has none, makes one with EA's OccultRobot.MakeRobot, adds it to the active household and places it
    //                    next to the selected Sim (needs Into the Future). Snapshots the counters.
    //   {op: "trigger"}  calls GetValidPunisher once and records the answer.
    //   {op: "read"}     line "punisherbot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "undo"}     removes the bot if setup made it.
    // BROKEN = EA picks the bot (its scold is refused by the social's test); FIXED = another Sim or nobody (EA retries).
    public static partial class Handlers
    {
        static void RegisterForcePunisherBot() { Dispatcher.Register("punisherbot_force", ForcePunisherBot); }

        static readonly int[] kFpbwSlots = { 28412, 28410, 28411, 28413 };
        static readonly string[] kFpbwNames = { "would", "fixed", "none_left", "errors" };
        static int[] sFpbwBase;
        static Sim sFpbwBot, sFpbwPicked;
        static bool sFpbwMade, sFpbwTriggered;

        static int[] FpbwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFpbwSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFpbwSlots[i] ? c[kFpbwSlots[i]] : 0;
            return r;
        }

        static bool FpbwCase(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsEP11Bot && s.TraitManager != null
                && !s.TraitManager.HasElement(TraitNames.RoboNannyChip) && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && Punishment.IsSimValidPunisher(s);
        }

        static void FpbwUndo()
        {
            Sim b = sFpbwBot;
            bool made = sFpbwMade;
            sFpbwBot = null; sFpbwPicked = null; sFpbwMade = false; sFpbwTriggered = false;
            if (!made || b == null) return;
            SimDescription d = b.SimDescription;
            if (!b.HasBeenDestroyed) b.Destroy();
            if (d != null)
            {
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose();
            }
        }

        delegate Sim FpbwPunisherFn();
        static object ForcePunisherBot(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sFpbwMade; FpbwUndo(); r["removed_bot"] = had; return r; }
            if (op == "setup")
            {
                if (sFpbwBot != null && !FpbwCase(sFpbwBot)) FpbwUndo();
                if (sFpbwBot == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (FpbwCase(s)) { sFpbwBot = s; break; }
                if (sFpbwBot == null)
                {
                    Household home = Household.ActiveHousehold;
                    Sim sel = Sim.ActiveActor;
                    if (home == null || sel == null) throw new McpException("punisherbot_force: no active household or selected Sim");
                    if (!GameUtils.IsInstalled(ProductVersion.EP11)) throw new McpException("punisherbot_force: needs Into the Future (EP11) for a Plumbot");
                    if (sel.LotCurrent == null || sel.LotCurrent.IsWorldLot) throw new McpException("punisherbot_force: the selected Sim is not on a lot");
                    SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.None, RobotForms.Humanoid);
                    if (d == null) throw new McpException("punisherbot_force: EA's OccultRobot.MakeRobot made no bot");
                    home.Add(d);
                    d.IsNeverSelectable = false;
                    Sim b = d.Instantiate(sel.Position);
                    if (b == null) { home.Remove(d); d.Dispose(); throw new McpException("punisherbot_force: the bot did not instantiate"); }
                    sFpbwBot = b; sFpbwMade = true;
                    if (!FpbwCase(b)) { FpbwUndo(); throw new McpException("punisherbot_force: the new bot is not a punisher EA accepts (asleep, not selectable or off the lot)"); }
                }
                sFpbwTriggered = false; sFpbwPicked = null;
                sFpbwBase = FpbwCounters();
                r["bot"] = sFpbwBot.FullName; r["made"] = sFpbwMade;
                return r;
            }
            if (sFpbwBot == null || sFpbwBase == null) throw new McpException("punisherbot_force: run op setup first");
            if (op == "trigger")
            {
                if (!FpbwCase(sFpbwBot)) throw new McpException("punisherbot_force: the bot is no longer a punisher EA accepts (asleep, chipped or gone)");
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                FieldInfo fo = typeof(Punishment).GetField("mOwner", all);
                MethodInfo m = typeof(Punishment).GetMethod("GetValidPunisher", all);
                if (fo == null || m == null) throw new McpException("punisherbot_force: Punishment.mOwner / GetValidPunisher not found");
                object p = FormatterServices.GetUninitializedObject(typeof(Punishment));
                fo.SetValue(p, sFpbwBot);
                sFpbwPicked = ((FpbwPunisherFn)Delegate.CreateDelegate(typeof(FpbwPunisherFn), p, m))();  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                sFpbwTriggered = true;
                r["picked"] = sFpbwPicked == null ? null : sFpbwPicked.FullName;
                return r;
            }
            if (op != "read") throw new McpException("punisherbot_force: op setup|trigger|read|undo");
            bool? on = ModOn("punisherbot");
            int[] now = FpbwCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFpbwBase[i];
                r[kFpbwNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFpbwNames[i] + " " + kFpbwSlots[i] + " +" + dv;
            }
            string verdict = !sFpbwTriggered ? "NOBUG" : sFpbwPicked == sFpbwBot ? "BROKEN" : "FIXED";
            r["line"] = "punisherbot force (switch " + (on == true ? "on" : "off") + "): " + sFpbwBot.FullName + " (Plumbot, no RoboNanny chip"
                + (sFpbwMade ? ", made for the test" : "") + ") nearest; GetValidPunisher picked "
                + (sFpbwPicked == null ? "nobody" : sFpbwPicked == sFpbwBot ? "the bot" : sFpbwPicked.FullName) + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
