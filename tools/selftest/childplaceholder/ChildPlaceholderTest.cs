// Runs the real ChildPlaceholderAlarm.cs (with the real CloudedAlarmCarry.cs) on the model world of alarmcarryshell/AlarmModel.cs:
// the repair of a placeholder without its alarm, and the check of a home's babies and toddlers between page-out and page-in.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Sims3.Gameplay.ActorSystems.Children
{
    public class CaregiverRoutingMonitor
    {
        public class ChildPlaceholder : GameObject
        {
            public SimDescription SimDescription; AlarmHandle mAlarm; public int Asked;
            public AlarmHandle Handle { get { return mAlarm; } set { mAlarm = value; } }
            // arms only when the handle is empty; on the lot's manager, or on Global without one
            void StartAlarm()
            {
                if (mAlarm.Id != AlarmHandle.kInvalidHandle.Id) return;
                mAlarm = AlarmManager.NewHandle();
                (LotCurrent == null || LotCurrent.AlarmManager == null ? AlarmManager.Global : LotCurrent.AlarmManager).Add(this, CheckForCaregiver, SimClock.CurrentTicks + 5 * SimClock.kMinute, 0xC0, 5f, mAlarm);
            }
            void CheckForCaregiver() { Asked++; }
            public AlarmTimerCallback Check { get { return CheckForCaregiver; } }
            public void Other() { }
        }
    }
}

namespace Ts3Fixes
{
    using Ph = Sims3.Gameplay.ActorSystems.Children.CaregiverRoutingMonitor.ChildPlaceholder;

    public static partial class Fixes
    {
        // ---- what the file takes from the rest of ts3fixes ----
        sealed class DsRec { public SimDescription D; }
        sealed class FarRecords { public readonly List<ulong> Ids = new List<ulong>(); public bool Has(ulong id) { return Ids.Contains(id); } }
        static readonly Dictionary<ulong, DsRec> sDs = new Dictionary<ulong, DsRec>();
        static readonly List<KeyValuePair<SimDescription, Lot>> sUdRsLater = new List<KeyValuePair<SimDescription, Lot>>(), sUdRsRetry = new List<KeyValuePair<SimDescription, Lot>>();
        static readonly FarRecords sFt4 = new FarRecords();
        static readonly List<SimDescription> Away = new List<SimDescription>(), Players = new List<SimDescription>();
        static bool KoLivesAt(SimDescription d, Lot lot) { return d.LotHome == lot || d.VirtualLotHome == lot; }
        static bool IsPlayerDesc(SimDescription d) { return d == null || Players.Contains(d); }
        static bool UdAway(SimDescription d, Lot home) { return Away.Contains(d); }

        const ulong kLot = 0x10;
        static Lot L2;
        static void Reset()
        {
            ModelReset(); sDs.Clear(); sUdRsLater.Clear(); sUdRsRetry.Clear(); sFt4.Ids.Clear(); Away.Clear(); Players.Clear(); sCphKids.Clear();
            L2 = new Lot { LotId = 0x20, Household = Npc };
        }
        static SimDescription Kid(ulong id, string name) { return new SimDescription { SimDescriptionId = id, FullName = name, LotHome = L }; }
        static Ph Holder(ulong id, SimDescription d, Lot lot) { Ph p = Put<Ph>(id); p.SimDescription = d; p.LotCurrent = lot; return p; }
        // a saved handle whose alarm is gone
        static Ph Broken(ulong id, SimDescription d, Lot lot) { Ph p = Holder(id, d, lot); p.Handle = new AlarmHandle(900000 + (uint)id); return p; }
        static void RearmOf(string why, params Ph[] l) { CphRearm(l, why); }
        static string Back(string sim, string lot, string why) { return "childplaceholder: alarm back sim=" + sim + " lot=0x" + lot + " why=" + why; }
        static string Seen(string why, int seen, int back) { return "childplaceholder: " + why + " seen=" + seen + " rearmed=" + back; }
        static string All() { return string.Join("|", Log.ToArray()); }
        static bool Lines(params string[] want) { return All() == string.Join("|", want); }

        static void Rearm()
        {
            Reset(); Ph p = Broken(5, Kid(1, "Ann"), L); uint old = p.Handle.Id;
            RearmOf("test", p);
            List<AlarmManager.Timer> l = Live(L.AlarmManager);
            Ok(l.Count == 1 && l[0].ObjectRef == (object)p && l[0].CallBack.Target == (object)p && l[0].CallBack.Method.Name == "CheckForCaregiver", "a placeholder without its alarm gets it from StartAlarm");
            Ok(l.Count == 1 && p.Handle.Id != old && p.Handle.Id == l[0].Handle.Id, "its handle names the new alarm");
            Ok(Lines(Back("Ann", "0000000000000010", "test"), Seen("test", 1, 1)), "lines: " + All());
            Log.Clear(); RearmOf("again", p);
            Ok(Live(L.AlarmManager).Count == 1 && Lines(Seen("again", 1, 0)), "with the alarm live nothing is done: " + All());

            Reset(); p = Broken(5, Kid(1, "Ann"), L); Add(AlarmManager.Global, p, p.Check, kOut + 1); RearmOf("test", p);
            Ok(Live(L.AlarmManager).Count == 0 && Lines(Seen("test", 1, 0)), "a live alarm on Global counts: " + All());
            Reset(); p = Broken(5, Kid(1, "Ann"), L); Add(L.AlarmManager, p, p.Other, kOut + 1); Add(L.AlarmManager, p, p.Check, kOut + 1, 0x20, 0f); RearmOf("test", p);
            Ok(Live(L.AlarmManager).Count == 2 && Logged(" rearmed=1"), "another callback or a cleared alarm does not count: " + All());

            // no lot, a lot without a manager, no Global manager
            Reset(); p = Broken(5, Kid(1, "Ann"), null); RearmOf("test", p);
            Ok(Live(AlarmManager.Global).Count == 1 && Lines(Back("Ann", "0000000000000000", "test"), Seen("test", 1, 1)), "a placeholder on no lot: " + All());
            Reset(); p = Broken(5, Kid(1, "Ann"), L); L.AlarmManager = null; RearmOf("test", p);
            Ok(Live(AlarmManager.Global).Count == 1 && Logged(" rearmed=1"), "a lot without a manager: " + All());
            Reset(); p = Broken(5, Kid(1, "Ann"), L); AlarmManager.Global = null; RearmOf("test", p);
            Ok(Live(L.AlarmManager).Count == 1 && Logged(" rearmed=1"), "no Global manager: " + All());

            // entries left alone
            Reset(); Ph gone = Broken(5, Kid(1, "Ann"), L), none = Broken(6, null, L), body = Broken(7, Kid(2, "Bea"), L); gone.HasBeenDestroyed = true; body.SimDescription.CreatedSim = new Sim();
            RearmOf("test", null, gone); Ok(Log.Count == 0, "empty and destroyed entries are not seen: " + All());
            RearmOf("test", null, gone, none, body);
            Ok(Live(L.AlarmManager).Count == 0 && body.Handle.Id == 900007 && Lines(Seen("test", 2, 0)), "no description, or a child with a body: left alone: " + All());

            foreach (bool main in new bool[] { true, false })
            {
                Reset(); p = Broken(5, Kid(1, "Ann"), L); if (main) Instantiator.kCloudedAlarmCarry = false; else Born = false;
                RearmOf("test", p); Ok(Live(L.AlarmManager).Count == 0 && Log.Count == 0, "switch off");
            }
            for (int i = 0; i < 3; i++)
            {
                Reset(); p = Broken(5, Kid(1, "Ann"), L); MethodInfo start = sCphStart, check = sCphCheck; FieldInfo data = sCxData;
                if (i == 0) sCphStart = null; else if (i == 1) sCphCheck = null; else sCxData = null;
                RearmOf("test", p); sCphStart = start; sCphCheck = check; sCxData = data;
                Ok(Live(L.AlarmManager).Count == 0 && p.Handle.Id == 900005 && Lines("childplaceholder: test reflect-failed"), "a member is missing, " + i + ": " + All());
            }
        }

        static void Entries()
        {
            Reset(); Broken(5, Kid(1, "Ann"), L); Broken(6, Kid(2, "Bea"), L2); sCphKids[kLot] = new List<SimDescription> { Kid(3, "Cid") };
            CphWorldStart();
            Ok(sCphKids.Count == 0, "a world start forgets the notes");
            Ok(Lines(Back("Ann", "0000000000000010", "world-start"), Back("Bea", "0000000000000020", "world-start"), Seen("world-start", 2, 2)), "and walks every placeholder: " + All());

            Reset(); Broken(5, Kid(1, "Ann"), L); Broken(6, Kid(2, "Bea"), L2); CphPageIn(L, "recloud");
            Ok(Lines(Back("Ann", "0000000000000010", "recloud"), Seen("recloud", 1, 1)) && Live(L2.AlarmManager).Count == 0, "a page-in walks its own lot: " + All());
            Log.Clear(); CphPageIn(null, "recloud"); Ok(Log.Count == 0, "no lot");
            Reset(); CphPageIn(L, "recloud"); Ok(Log.Count == 0, "no placeholder, no line");
        }

        static string Noted()
        {
            List<SimDescription> l; if (!sCphKids.TryGetValue(kLot, out l)) return "none";
            return string.Join(",", l.ConvertAll(d => d.FullName).ToArray());
        }
        static void Note(params ulong[] ids) { CphNote(L, kLot, new List<ulong>(ids)); }

        static void Notes()
        {
            Reset(); SimDescription a = Kid(1, "Ann"); Put<GameObject>(4); Holder(5, a, L); Holder(6, null, L); Holder(7, Kid(2, "Bea"), L); Holder(8, a, L);
            Note(4, 5, 6, 8, 99); Ok(Noted() == "Ann", "the placeholders of the paged vector, each child once: " + Noted());

            Reset(); a = Kid(1, "Ann"); SimDescription moved = Kid(2, "Bea"), older = Kid(3, "Cid"), virt = Kid(4, "Dee"); moved.LotHome = L2; older.ToddlerOrBelow = false; virt.LotHome = null; virt.VirtualLotHome = L;
            foreach (SimDescription d in new SimDescription[] { a, moved, older, virt }) sDs[d.SimDescriptionId] = new DsRec { D = d };
            sDs[9] = new DsRec(); Holder(5, a, L);
            Note(5); Ok(Noted() == "Ann,Dee", "our claims: the babies and toddlers who live there, each child once: " + Noted());

            Reset(); a = Kid(1, "Ann"); SimDescription b = Kid(2, "Bea"), c = Kid(3, "Cid"); Holder(5, a, L); Holder(6, b, L); sDs[3] = new DsRec { D = c }; Players.Add(a); Players.Add(c);
            Note(5, 6); Ok(Noted() == "Bea", "never a player's child: " + Noted());
            Players.Add(b); Note(5, 6); Ok(!sCphKids.ContainsKey(kLot), "an older note goes, an empty one is not kept");

            for (int i = 0; i < 4; i++)
            {
                Reset(); Holder(5, Kid(1, "Ann"), L); Note(5); Ok(Noted() == "Ann", "noted");
                if (i == 0) Instantiator.kCloudedAlarmCarry = false; else if (i == 1) Born = false; else if (i == 2) L.Household = Player; else Household.ActiveHousehold = null;
                Note(5); Ok(!sCphKids.ContainsKey(kLot), "switch off or out of scope: nothing noted, the older note is gone, way " + i);
            }
        }

        static void CheckKids()
        {
            const string lost = "childplaceholder: resident child without body and without placeholder sim=Ann home=0x0000000000000010";
            // 0 = nothing holds the child; 1..10 = one reason alone keeps it quiet; 11 = the reasons are another child's; 12 = its placeholder is on another lot
            for (int i = 0; i <= 12; i++)
            {
                Reset(); SimDescription d = Kid(1, "Ann"), o = Kid(2, "Bea"); Holder(5, d, L); Note(5); W.Remove(5);
                switch (i)
                {
                    case 1: d.CreatedSim = new Sim(); break;
                    case 2: Holder(6, d, L); Holder(7, o, L); break;
                    case 3: sDs[1] = new DsRec { D = d }; break;
                    case 4: sUdRsLater.Add(new KeyValuePair<SimDescription, Lot>(d, L)); break;
                    case 5: sUdRsRetry.Add(new KeyValuePair<SimDescription, Lot>(d, L)); break;
                    case 6: sFt4.Ids.Add(1); break;
                    case 7: Away.Add(d); break;
                    case 8: d.IsValidDescription = false; break;
                    case 9: d.IsDead = true; break;
                    case 10: d.LotHome = L2; break;
                    case 11: Holder(6, o, L); sDs[2] = new DsRec { D = o }; sUdRsLater.Add(new KeyValuePair<SimDescription, Lot>(o, L)); sUdRsRetry.Add(new KeyValuePair<SimDescription, Lot>(o, L)); sFt4.Ids.Add(2); Away.Add(o); break;
                    case 12: Holder(6, d, L2); break;
                }
                CphCheckKids(L, kLot);
                bool want = i == 0 || i >= 11;
                Ok(want ? Lines(lost) : Log.Count == 0, "way " + i + (want ? ", the lost child is logged: " : ", nothing is logged: ") + All());
                // now nothing holds it: a second check would log it if the note were still there
                Log.Clear(); W.Clear(); sDs.Clear(); sUdRsLater.Clear(); sUdRsRetry.Clear(); sFt4.Ids.Clear(); Away.Clear(); d.CreatedSim = null; d.IsValidDescription = true; d.IsDead = false; d.LotHome = L;
                CphCheckKids(L, kLot); Ok(Log.Count == 0 && sCphKids.Count == 0, "the note is used once, way " + i);
            }
            Reset(); Holder(5, Kid(1, "Ann"), L); Holder(6, Kid(2, "Bea"), L); Note(5, 6); W.Clear(); sDs[2] = new DsRec(); CphCheckKids(L, kLot);
            Ok(Lines(lost), "of two children only the lost one: " + All());
        }

        public static int Main()
        {
            // caught here: an unhandled throw of a mutant would start the Windows error report
            try { Rearm(); Entries(); Notes(); CheckKids(); }
            catch (Exception x) { Console.WriteLine("FAIL threw " + x); return 1; }
            return Finish("childplaceholder");
        }
    }
}
