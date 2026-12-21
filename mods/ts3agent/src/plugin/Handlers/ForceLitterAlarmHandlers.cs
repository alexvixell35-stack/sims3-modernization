using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // litteralarm_force (docs/2622 forced repro): {op: "setup"|"trigger"|"read"}.
    //   setup: a neighbour litter (EA's NeighborPetAddCallBack when there is none), its members' creation stamps put 2 sim days
    //          back (the stamp the fix reads: LastMakeoverReceivedUserDirected = made - 4 weeks), and the removal alarm removed
    //          with its handle reset, as a world load leaves it (the alarm is NeverPersisted).
    //   trigger: EA's PetAdoption.Startup (the world-load call).
    //   read: the removal alarm's time left; BROKEN = EA's full kNeighborLitterRemoveDays again, FIXED = about 2 days less with
    //         the switch on; counter deltas since setup.
    public static partial class Handlers
    {
        static void RegisterForceLitterAlarm() { Dispatcher.Register("litteralarm_force", ForceLitterAlarm); }

        static int[] sFlaC0;
        static bool sFlaTriggered;
        const BindingFlags kFlaStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static object ForceLitterAlarm(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool? on = ModOn("litteralarm");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14460) throw new McpException("ts3fixes counters missing or too short (need slot 14460)");
            Type t = typeof(PetAdoption);
            FieldInfo fNa = t.GetField("sNeighborAdoption", kFlaStatic), fAlarm = t.GetField("sPetFromNeighborRemovalAlarm", kFlaStatic),
                fDays = t.GetField("kNeighborLitterRemoveDays", kFlaStatic);
            FieldInfo fPets = typeof(PetAdoption.NeighborAdoption).GetField("mPetsToAdopt", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo add = t.GetMethod("NeighborPetAddCallBack", kFlaStatic, null, Type.EmptyTypes, null);
            if (fNa == null || fAlarm == null || fDays == null || fPets == null || add == null) throw new McpException("PetAdoption litter members not found");
            if (AlarmManager.Global == null) throw new McpException("no global alarm manager");
            string sw = "switch " + (on == true ? "on" : "off");
            Dictionary<string, object> r = new Dictionary<string, object>();
            float life = (int)fDays.GetValue(null);
            if (op == "setup")
            {
                if (GameUtils.GetCurrentWorldType() == WorldType.Vacation || GameUtils.IsUniversityWorld() || GameUtils.IsFutureWorld())
                    throw new McpException("needs a home world (Startup shuts the litter down elsewhere)");
                if (fNa.GetValue(null) == null) add.Invoke(null, null);
                object na = fNa.GetValue(null);
                if (na == null) throw new McpException("NeighborPetAddCallBack made no litter (no neighbour household or pet pool)");
                List<SimDescription> pets = fPets.GetValue(na) as List<SimDescription>;
                if (pets == null || pets.Count == 0) throw new McpException("the litter has no members");
                DateAndTime stamp = SimClock.Subtract(SimClock.CurrentTime() - new DateAndTime(4, DaysOfTheWeek.Sunday, 0, 0, 0), TimeUnit.Days, 2f);
                foreach (SimDescription sd in pets) if (sd != null) sd.LastMakeoverReceivedUserDirected = stamp;
                AlarmManager.Global.RemoveAlarm((AlarmHandle)fAlarm.GetValue(null));
                fAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
                sFlaC0 = (int[])c.Clone();
                sFlaTriggered = false;
                r["line"] = "litteralarm force setup (" + sw + "): litter of " + pets.Count + " made 2 days ago, removal alarm cleared as at load, life " + life + " days";
                return r;
            }
            if (sFlaC0 == null) throw new McpException("run op setup first");
            if (op == "trigger")
            {
                PetAdoption.Startup();
                sFlaTriggered = true;
                r["line"] = "litteralarm force trigger (" + sw + "): PetAdoption.Startup ran";
                return r;
            }
            if (!sFlaTriggered) throw new McpException("run op trigger first");
            AlarmHandle h = (AlarmHandle)fAlarm.GetValue(null);
            if (h == AlarmHandle.kInvalidHandle) throw new McpException("Startup started no removal alarm (litter gone?)");
            float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Days);
            int would = c[14460] - sFlaC0[14460], moved = c[13820] - sFlaC0[13820], kept = c[13821] - sFlaC0[13821], err = c[13822] - sFlaC0[13822];
            string verdict = left > life - 0.1f ? "BROKEN" : on == true && moved > 0 && left < life - 1.5f ? "FIXED" : "NOBUG";
            r["line"] = "litteralarm force (" + sw + "): removal in " + left.ToString("0.00") + " of " + life + " days for a litter made 2 days ago; deltas would 14460=" + would
                + ", fixed 13820=" + moved + ", kept 13821=" + kept + ", errors 13822=" + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = moved; r["errors"] = err; r["verdict"] = verdict;
            return r;
        }
    }
}
