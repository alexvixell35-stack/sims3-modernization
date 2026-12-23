using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Places in line that nobody gives back, and two festival leftovers (docs/12312). No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors. All hooks go in from Apply(); the switch is read per call.
    //
    //   minifridgeline  [116683-116685] ON   a snack at the mini fridge that ends early gives the place in line back
    //   deskline        [116686-116688] ON   so does a customer of the kissing booth or the resort front desk whose attendant left
    //   ticketdouble    [116689-116691] OFF  Festival Frequenter doubles won tickets only, not every stack that enters the pocket
    //   facepainttrip   [116692-116694] ON   face paint keeps EA's timer, with the time that was left, over a trip
    public static partial class Fixes
    {
        const int kFsqFridge = 116683, kFsqDesk = 116686, kFsqTicket = 116689, kFsqPaint = 116692;
        const BindingFlags kFsqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sFsqKiss = typeof(KissingBooth).GetNestedType("AskToBeKissed", kFsqAll);
        static readonly Type sFsqCheckIn = typeof(ResortFrontDesk).GetNestedType("AskToCheckIn", kFsqAll);
        static readonly Type sFsqTalk = typeof(ResortFrontDesk.BaseFrontDeskSocialA);
        static readonly FieldInfo sFsqPaintTimers = typeof(FacePaintingBooth).GetField("sAlarmDictionary", kFsqAll);

        static readonly Type sFsqTicket = typeof(KissingBooth).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.FestivalTicket");  // not public

        static void ApplyFestLines()
        {
            Patch(typeof(MiniFridge.HaveSnack), "Cleanup", Type.EmptyTypes, typeof(FsqFridgeHook), "CleanupHook", "CleanupOrig");
            if (FsqHave("deskline", sFsqKiss, "KissingBooth+AskToBeKissed")) Patch(sFsqKiss, "Cleanup", Type.EmptyTypes, typeof(FsqKissHook), "CleanupHook", "CleanupOrig");
            if (FsqHave("deskline", sFsqCheckIn, "ResortFrontDesk+AskToCheckIn")) Patch(sFsqCheckIn, "Cleanup", Type.EmptyTypes, typeof(FsqCheckInHook), "CleanupHook", "CleanupOrig");
            Patch(sFsqTalk, "Cleanup", Type.EmptyTypes, typeof(FsqTalkHook), "CleanupHook", "CleanupOrig");
            if (FsqHave("ticketdouble", sFsqTicket, "FestivalTicket"))
            {
                Patch(sFsqTicket, "GrantFestivalTickets", new Type[] { typeof(Sim), typeof(int) }, typeof(FsqGrantHook), "GrantHook", "GrantOrig");
                Patch(sFsqTicket, "ItemComp_OnAddToInventoryEvent", new Type[] { typeof(IGameObject), typeof(Inventory) }, typeof(FsqTicketHook), "AddHook", "AddOrig");
            }
            if (FsqHave("facepainttrip", sFsqPaintTimers, "FacePaintingBooth.sAlarmDictionary"))
            {
                Patch(typeof(Bin), "ExportHouseholdForTravel", new Type[] { typeof(Household) }, typeof(FsqLeaveHook), "LeaveHook", "LeaveOrig");
                Patch(typeof(GameStates), "ImportTravellingHousehold", Type.EmptyTypes, typeof(FsqArriveHook), "ArriveHook", "ArriveOrig");
            }
        }

        static bool FsqHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Give the place back? He still has one, and no other order of his at the same place is running.
        internal static bool FsqLeftover(bool inLine, bool otherOrderThere) { return inLine && !otherOrderThere; }

        // Tickets too many after EA's add: the bonus of a stack that was not won just now.
        internal static int FsqTooMany(bool won, bool bonus, int before, float times) { return won || !bonus ? 0 : (int)((float)before * times) - before; }

        // ---- the lines -------------------------------------------------------------------------------------------------------

        static bool FsqInLine(SimQueue line, Sim s) { return line != null && line.SimsInQueue != null && line.SimsInQueue.Contains(s); }

        static void FsqGiveBack(string sw, int would, SimQueue line, Sim s)
        {
            if (!ShortcutOn(sw)) { PatchCounters()[would]++; return; }
            line.RemoveFromQueue(s);
            PatchCounters()[FsqInLine(line, s) ? would + 2 : would + 1]++;
        }

        public class FsqFridgeHook
        {
            public void CleanupHook()
            {
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    MiniFridge fridge = me.Target as MiniFridge;
                    Sim s = me.InstanceActor;
                    if (fridge != null && s != null)
                    {
                        // a second snack that is taken out of the queue must not cost the first one its place
                        MiniFridge.HaveSnack other = s.InteractionQueue == null ? null : s.CurrentInteraction as MiniFridge.HaveSnack;
                        bool busy = other != null && (object)other != (object)me && (object)other.Target == (object)fridge;
                        if (FsqLeftover(FsqInLine(fridge.Line, s), busy)) FsqGiveBack("minifridgeline", kFsqFridge, fridge.Line, s);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFsqFridge + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // The order's own mark "has waited in line": false for an order that never ran.
        static Sim FsqWaited(object o, Type t)
        {
            try
            {
                FieldInfo f = t.GetField("mHasWaitedInLine", kFsqAll);
                return f != null && (bool)f.GetValue(o) ? ((InteractionInstance)o).InstanceActor : null;
            }
            catch (Exception) { PatchCounters()[kFsqDesk + 2]++; return null; }
        }

        // After EA's Cleanup: EA looks for the line through the attendant, who may be gone or stand at another desk by now.
        // A Sim runs one order at a time, so any place he still has at one of these is a leftover.
        static void FsqDesks(Sim s, bool booth)
        {
            if (s == null) return;
            try
            {
                if (booth)
                {
                    foreach (KissingBooth k in Sims3.Gameplay.Queries.GetObjects<KissingBooth>())
                        if (FsqLeftover(FsqInLine(k.Line, s), false)) FsqGiveBack("deskline", kFsqDesk, k.Line, s);
                }
                else
                {
                    foreach (ResortFrontDesk d in Sims3.Gameplay.Queries.GetObjects<ResortFrontDesk>())
                        if (FsqLeftover(FsqInLine(d.Line, s), false)) FsqGiveBack("deskline", kFsqDesk, d.Line, s);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFsqDesk + 2]++; }
        }

        public class FsqKissHook
        {
            public void CleanupHook() { Sim s = FsqWaited(this, sFsqKiss); CleanupOrig(); FsqDesks(s, true); }
            public void CleanupOrig() { }
        }

        public class FsqCheckInHook
        {
            public void CleanupHook() { Sim s = FsqWaited(this, sFsqCheckIn); CleanupOrig(); FsqDesks(s, false); }
            public void CleanupOrig() { }
        }

        public class FsqTalkHook
        {
            public void CleanupHook() { Sim s = FsqWaited(this, sFsqTalk); CleanupOrig(); FsqDesks(s, false); }
            public void CleanupOrig() { }
        }

        // ---- tickets ---------------------------------------------------------------------------------------------------------

        static int sFsqGranting;  // above 0 only inside GrantFestivalTickets, which does not yield

        public class FsqGrantHook
        {
            public static bool GrantHook(Sim sim, int numberOfTickets)
            {
                sFsqGranting++;
                try { return GrantOrig(sim, numberOfTickets); }
                finally { sFsqGranting--; }
            }
            public static bool GrantOrig(Sim sim, int numberOfTickets) { return false; }
        }

        public class FsqTicketHook
        {
            public void AddHook(IGameObject objAdded, Inventory inv)
            {
                int extra = 0;
                IFestivalTicket t = objAdded as IFestivalTicket;
                try
                {
                    Sim s = inv == null ? null : inv.Owner as Sim;
                    if (t != null) extra = FsqTooMany(sFsqGranting > 0, s != null && s.HasTrait(TraitNames.FestivalFrequenter), t.NumTickets, TraitTuning.FestivalFrequenterTicketMultiplier);
                }
                catch (Exception) { PatchCounters()[kFsqTicket + 2]++; }
                AddOrig(objAdded, inv);
                if (extra <= 0) return;
                if (!ShortcutOn("ticketdouble")) { PatchCounters()[kFsqTicket]++; return; }
                int want = t.NumTickets - extra;
                if (want > 0) t.NumTickets = want;
                PatchCounters()[t.NumTickets == want ? kFsqTicket + 1 : kFsqTicket + 2]++;
            }
            public void AddOrig(IGameObject objAdded, Inventory inv) { }
        }

        // ---- face paint --------------------------------------------------------------------------------------------------------

        // Sim id -> hours left on EA's timer at departure. Written new at every departure, used up at the arrival after it.
        static readonly Dictionary<ulong, float> sFsqPaint = new Dictionary<ulong, float>();

        static void FsqPaintNote(Household h)
        {
            sFsqPaint.Clear();
            try
            {
                Dictionary<ulong, AlarmHandle> timers = (Dictionary<ulong, AlarmHandle>)sFsqPaintTimers.GetValue(null);
                if (h == null || timers == null) return;
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    AlarmHandle a;
                    if (!timers.TryGetValue(d.SimDescriptionId, out a)) continue;
                    float left = AlarmManager.Global.GetTimeLeft(a, TimeUnit.Hours);
                    if (left > 0f) sFsqPaint[d.SimDescriptionId] = left;
                }
            }
            catch (Exception) { PatchCounters()[kFsqPaint + 2]++; }
        }

        static void FsqPaintResume()
        {
            Dictionary<ulong, float> noted = new Dictionary<ulong, float>(sFsqPaint);
            sFsqPaint.Clear();
            foreach (KeyValuePair<ulong, float> p in noted)
            {
                try
                {
                    SimDescription d = SimDescription.Find(p.Key);
                    if (d == null || d.CreatedSim == null) continue;  // stayed at home
                    if (!ShortcutOn("facepainttrip")) { PatchCounters()[kFsqPaint]++; continue; }
                    Dictionary<ulong, AlarmHandle> timers = (Dictionary<ulong, AlarmHandle>)sFsqPaintTimers.GetValue(null);
                    // The Sim was built anew, so an entry that is still there belongs to the world he left: its number may be
                    // another alarm's here. It is dropped without touching that alarm.
                    AlarmHandle a = d.CreatedSim.AddAlarm(p.Value, TimeUnit.Hours, d.RemoveFacePaint, "Remove Facepaint Alarm", AlarmType.AlwaysPersisted);
                    timers[p.Key] = a;
                    PatchCounters()[AlarmManager.Global.GetTimeLeft(a, TimeUnit.Hours) > 0f ? kFsqPaint + 1 : kFsqPaint + 2]++;
                }
                catch (Exception) { PatchCounters()[kFsqPaint + 2]++; }
            }
        }

        public class FsqLeaveHook
        {
            public static void LeaveHook(Household household) { FsqPaintNote(household); LeaveOrig(household); }
            public static void LeaveOrig(Household household) { }
        }

        public class FsqArriveHook
        {
            public static void ArriveHook() { ArriveOrig(); FsqPaintResume(); }
            public static void ArriveOrig() { }
        }
    }
}
