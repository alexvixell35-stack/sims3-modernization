using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resortmgrnull harness check (docs/2804). Read-only: nothing in the world changes ("doors" may add one to [105] when it fails).
    public static partial class Fixes
    {
        // ResortMgrNullCheck run: the rule rows (EA's throw goes on unless the null-manager state holds and the switch is on)
        //   and, live, how many resort-type lots have no ResortManager yet.
        //   result  one line "resortmgrnull result (switch on|off): would 30140=, fixed 30141=, errors 30142=, door 30143=,
        //           tests 30144=, vipmenu 30145=, kill 30146=" (also to ts3native.log for the queue's logRequire)
        //   doors   an ordinary door of the town counts as the game's own with our guard on CommonDoor.IsAllowedThrough: not a mod's
        //           door, not overridden, common rule, and its lot's doors can be read for the door table. Controls: a single-gender
        //           door keeps its own rule and a door type of another assembly stays a mod's.
        public static object ResortMgrNullCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortmgrnull");
            string counters = "would 30140=" + c[kRmnWould] + ", fixed 30141=" + c[kRmnFixed] + ", errors 30142=" + c[kRmnErrors]
                + ", door 30143=" + c[kRmnSite] + ", tests 30144=" + c[kRmnSite + 1] + ", vipmenu 30145=" + c[kRmnSite + 2] + ", kill 30146=" + c[kRmnSite + 3];
            if (what == "result")
            {
                string line = "resortmgrnull result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what == "doors")
            {
                string line = RmnDoorsLine(on);
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortmgrnull <run|result|doors>";
            bool rows = RmnAnswer(true, true) && !RmnAnswer(true, false) && !RmnAnswer(false, true) && !RmnAnswer(false, false);
            int resorts = 0, nullMgr = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                resorts++;
                if (RmnNullResort(l)) nullMgr++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "resortmgrnull check (switch " + (on ? "on" : "off") + "): rows=" + rows + (sRmnMissing.Length > 0 ? ", missing " + sRmnMissing : "")
                + "; live: " + resorts + " resort lots, " + nullMgr + " without a manager; verdict: " + verdict + "; " + counters;
        }

        // never made: a mod's door type with a rule of its own, for the control
        abstract class RmnModDoor : Door
        {
            public override PortalRestriction IsAllowedThrough(int srcRoomId, int destRoomId, Sim actor) { return PortalRestriction.DoorRestriction; }
        }

        static string RmnDoorsLine(bool on)
        {
            string head = "resortmgrnull doors (switch " + (on ? "on" : "off") + "): ";
            MethodInfo ea = typeof(CommonDoor).GetMethod("IsAllowedThrough", new Type[] { typeof(int), typeof(int), typeof(Sim) });
            if (ea == null) return head + "SKIPPED: CommonDoor.IsAllowedThrough not found";
            if (ea.DeclaringType != typeof(RmnDoorHook)) return head + "SKIPPED: the guard is not on the door rule, it reads as " + ea.DeclaringType.Name + "'s";
            // the home lot first, then any lot: one with an ordinary door and no door of a mod
            Door door = null;
            Lot lot = null;
            int withMod = 0;
            Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
            if (home != null) door = RmnPlainDoor(home, ea, ref withMod);
            if (door != null) lot = home;
            else
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l == home) continue;
                    door = RmnPlainDoor(l, ea, ref withMod);
                    if (door != null) { lot = l; break; }
                }
            if (door == null) return head + "SKIPPED: no lot with an ordinary door (" + withMod + " lots with a mod's door)";
            Type t = door.GetType();
            bool mod = DoorMirror.CheckMod(t), over = DoorMirror.CheckOverridden(t), common = DshCommonRule(t);
            int read = DoorMirror.CheckRead(lot.LotId);
            Type g = typeof(DoorSingleGender), x = typeof(RmnModDoor);
            bool gender = !DoorMirror.CheckMod(g) && DoorMirror.CheckOverridden(g) && !DshCommonRule(g);
            bool foreign = DoorMirror.CheckMod(x) && DoorMirror.CheckOverridden(x) && !DshCommonRule(x);
            bool good = !mod && !over && common && read > 0;
            return head + t.Name + " reads as the guard's: mod " + mod + ", own rule " + over + ", common " + common + ", lot doors read " + read
                + "; controls: gender " + gender + ", mod " + foreign + "; verdict: " + (!gender || !foreign ? "UNEXPECTED" : good ? "FIXED" : "BROKEN");
        }

        // a Door that answers with CommonDoor's rule (ea, by handle), on a lot where no door has a rule from outside the game
        static Door RmnPlainDoor(Lot lot, MethodInfo ea, ref int withMod)
        {
            Door plain = null;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                if (d == null || d.HasBeenDestroyed || (d.LockType == CommonDoor.tLock.SelectedHousehold && d.LockOwner == null)) return null;  // the door table refuses such a lot anyway
                MethodInfo m = d.GetType().GetMethod("IsAllowedThrough", new Type[] { typeof(int), typeof(int), typeof(Sim) });
                if (m == null) return null;
                if (m.MethodHandle.Value == ea.MethodHandle.Value) { if (plain == null) plain = d as Door; }
                else if (!UfPreCore.GameAssembly(m.DeclaringType.Assembly.GetName().Name)) { withMod++; return null; }
            }
            return plain;
        }
    }
}
