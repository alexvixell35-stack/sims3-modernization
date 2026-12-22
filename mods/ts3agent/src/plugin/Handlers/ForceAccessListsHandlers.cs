using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // Forced repros for docs/6003 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   doorlocknoopen_force: an unlocked door at the home of an NPC household of two or more, set to "Lock for this Sim" for
    //                         one member; trigger takes that member out of the household (EA's Household.Remove) and adds it
    //                         back. BROKEN = the door is open to everyone (would up); FIXED = the lock is as it was set.
    //   vipropedup_force:     a velvet rope in the world; trigger calls AddVIPToRope twice with the same id. BROKEN = the id is
    //                         listed twice (would up); FIXED = once.
    // undo unlocks the test door again (one-way room kept) and gives the rope its own list back.
    public static partial class Handlers
    {
        static void RegisterForceAccessLists()
        {
            Dispatcher.Register("doorlocknoopen_force", delegate (Args a) { return AlfRun(a, 0); });
            Dispatcher.Register("vipropedup_force", delegate (Args a) { return AlfRun(a, 1); });
        }

        static readonly string[] kAlfSwitch = { "doorlocknoopen", "vipropedup" };
        static readonly int[] kAlfWould = { 49660, 49663 };
        const BindingFlags kAlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sAlfBase;
        static bool sAlfSet;
        const ulong kAlfVip = 0x7fffffff00000001uL;  // no Sim has it
        static readonly FieldInfo sAlfIds = typeof(VelvetRopes).GetField("mAllowedSimDescriptionIDs", kAlfAll);
        static CommonDoor sAlfDoor;
        static int sAlfOneWay;
        static Household sAlfHh;
        static SimDescription sAlfOwner;
        static VelvetRopes sAlfRope;
        static List<ulong> sAlfOld;

        static object AlfRun(Args a, int part)
        {
            RequireLive();
            string sw = kAlfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { AlfUndo(); sAlfSet = true; AlfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sAlfSet; AlfUndo(); return r; }
            if (!sAlfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49665) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sAlfBase = (int[])c.Clone(); AlfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sAlfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kAlfWould[part];
            int would = c[ws] - sAlfBase[ws], fixd = c[ws + 1] - sAlfBase[ws + 1], err = c[ws + 2] - sAlfBase[ws + 2];
            bool bug;
            string detail = AlfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void AlfSetup(int part, Dictionary<string, object> r)
        {
            if (part == 1)
            {
                if (sAlfIds == null) throw new McpException("vipropedup_force: VelvetRopes.mAllowedSimDescriptionIDs not found");
                foreach (VelvetRopes v in Sims3.Gameplay.Queries.GetObjects<VelvetRopes>()) if (v != null && !v.HasBeenDestroyed && v.InWorld) { sAlfRope = v; break; }
                if (sAlfRope == null) throw new McpException("vipropedup_force: no velvet rope in the world");
                sAlfOld = sAlfIds.GetValue(sAlfRope) as List<ulong>;
                sAlfIds.SetValue(sAlfRope, sAlfOld == null ? null : new List<ulong>(sAlfOld));
                r["rope"] = sAlfRope.LotCurrent != null ? sAlfRope.LotCurrent.Name : "?";
                return;
            }
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null || h.AllSimDescriptions.Count < 2) continue;
                CommonDoor door = null;
                foreach (CommonDoor d in h.LotHome.GetObjects<CommonDoor>()) if (d != null && d.LockType == CommonDoor.tLock.Anybody) { door = d; break; }
                if (door == null) continue;
                foreach (SimDescription d in h.SimDescriptions) if (d.TeenOrAbove && (d.CreatedSim == null || !d.CreatedSim.IsSelectable)) { sAlfOwner = d; break; }
                if (sAlfOwner != null) { sAlfHh = h; sAlfDoor = door; break; }
            }
            if (sAlfDoor == null) throw new McpException("doorlocknoopen_force: no NPC household of two or more with an unlocked door");
            sAlfOneWay = sAlfDoor.OneWayRoomDestinationId;
            sAlfDoor.SetLockTypeAndOwner(CommonDoor.tLock.SelectedActor, sAlfOwner, sAlfOneWay);
            r["owner"] = sAlfOwner.FullName; r["lot"] = sAlfHh.LotHome.Name;
        }

        static void AlfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 1) { sAlfRope.AddVIPToRope(kAlfVip); sAlfRope.AddVIPToRope(kAlfVip); return; }
            if (ModOn("doorlockowner") != true) throw new McpException("doorlocknoopen_force: doorlockowner is off, nothing opens the door");
            sAlfHh.RemoveSimKeepHousehold(sAlfOwner);
            sAlfHh.Add(sAlfOwner);
            r["lock"] = sAlfDoor.LockType.ToString();
        }

        static string AlfRead(int part, out bool bug)
        {
            if (part == 1)
            {
                int n = 0;
                List<ulong> ids = sAlfIds.GetValue(sAlfRope) as List<ulong>;
                if (ids != null) foreach (ulong id in ids) if (id == kAlfVip) n++;
                bug = n > 1;
                return "rope lists the Sim " + n + " time(s) after two grants";
            }
            bug = sAlfDoor.LockType == CommonDoor.tLock.Anybody;
            return "door locked for " + sAlfOwner.FullName + ", who left: " + (bug ? "open to everyone" : "still " + sAlfDoor.LockType);
        }

        static void AlfUndo()
        {
            if (sAlfHh != null && sAlfOwner != null && sAlfOwner.Household == null) sAlfHh.Add(sAlfOwner);
            if (sAlfDoor != null && !sAlfDoor.HasBeenDestroyed) sAlfDoor.SetLockTypeAndOwner(CommonDoor.tLock.Anybody, null, sAlfOneWay);
            if (sAlfRope != null && !sAlfRope.HasBeenDestroyed) sAlfIds.SetValue(sAlfRope, sAlfOld);
            sAlfDoor = null; sAlfHh = null; sAlfOwner = null; sAlfRope = null; sAlfOld = null;
            sAlfSet = false; sAlfBase = null;
        }
    }
}
