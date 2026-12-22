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

        static readonly int[] kFpbSlots = { 28412, 28410, 28411, 28413 };
        static readonly string[] kFpbNames = { "would", "fixed", "none_left", "errors" };
        static int[] sFpbBase;
        static Sim sFpbBot, sFpbPicked;
        static bool sFpbMade, sFpbTriggered;

        static int[] FpbCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFpbSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFpbSlots[i] ? c[kFpbSlots[i]] : 0;
            return r;
        }

        static bool FpbCase(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsEP11Bot && s.TraitManager != null
                && !s.TraitManager.HasElement(TraitNames.RoboNannyChip) && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && Punishment.IsSimValidPunisher(s);
        }

        static void FpbUndo()
        {
            Sim b = sFpbBot;
            bool made = sFpbMade;
            sFpbBot = null; sFpbPicked = null; sFpbMade = false; sFpbTriggered = false;
            if (!made || b == null) return;
            SimDescription d = b.SimDescription;
            if (!b.HasBeenDestroyed) b.Destroy();
            if (d != null)
            {
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose();
            }
        }

        delegate Sim FpbPunisherFn();
        static object ForcePunisherBot(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sFpbMade; FpbUndo(); r["removed_bot"] = had; return r; }
            if (op == "setup")
            {
                if (sFpbBot != null && !FpbCase(sFpbBot)) FpbUndo();
                if (sFpbBot == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (FpbCase(s)) { sFpbBot = s; break; }
                if (sFpbBot == null)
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
                    sFpbBot = b; sFpbMade = true;
                    if (!FpbCase(b)) { FpbUndo(); throw new McpException("punisherbot_force: the new bot is not a punisher EA accepts (asleep, not selectable or off the lot)"); }
                }
                sFpbTriggered = false; sFpbPicked = null;
                sFpbBase = FpbCounters();
                r["bot"] = sFpbBot.FullName; r["made"] = sFpbMade;
                return r;
            }
            if (sFpbBot == null || sFpbBase == null) throw new McpException("punisherbot_force: run op setup first");
            if (op == "trigger")
            {
                if (!FpbCase(sFpbBot)) throw new McpException("punisherbot_force: the bot is no longer a punisher EA accepts (asleep, chipped or gone)");
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                FieldInfo fo = typeof(Punishment).GetField("mOwner", all);
                MethodInfo m = typeof(Punishment).GetMethod("GetValidPunisher", all);
                if (fo == null || m == null) throw new McpException("punisherbot_force: Punishment.mOwner / GetValidPunisher not found");
                object p = FormatterServices.GetUninitializedObject(typeof(Punishment));
                fo.SetValue(p, sFpbBot);
                sFpbPicked = ((FpbPunisherFn)Delegate.CreateDelegate(typeof(FpbPunisherFn), p, m))();  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                sFpbTriggered = true;
                r["picked"] = sFpbPicked == null ? null : sFpbPicked.FullName;
                return r;
            }
            if (op != "read") throw new McpException("punisherbot_force: op setup|trigger|read|undo");
            bool? on = ModOn("punisherbot");
            int[] now = FpbCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFpbBase[i];
                r[kFpbNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFpbNames[i] + " " + kFpbSlots[i] + " +" + dv;
            }
            string verdict = !sFpbTriggered ? "NOBUG" : sFpbPicked == sFpbBot ? "BROKEN" : "FIXED";
            r["line"] = "punisherbot force (switch " + (on == true ? "on" : "off") + "): " + sFpbBot.FullName + " (Plumbot, no RoboNanny chip"
                + (sFpbMade ? ", made for the test" : "") + ") nearest; GetValidPunisher picked "
                + (sFpbPicked == null ? "nobody" : sFpbPicked == sFpbBot ? "the bot" : sFpbPicked.FullName) + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
