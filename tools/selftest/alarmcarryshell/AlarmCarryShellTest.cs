// Runs the real CloudedAlarmCarry.cs on the model world of AlarmModel.cs: page-out (AcCapture), drop, page-in with new object
// instances, AcApply; AcArmed; AcRunning. run.ts compiles it and applies the source mutants.
using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public class Plant : GameObject
    {
        public int Hits; public static int Ticks;
        public void Grow() { Hits++; } public void Rot() { } public void Nap() { } public void Idle() { }
        public static void Tick() { Ticks++; }
    }
    public class LampPart : ObjectComponent { public void Hatch() { } }
    public class EggPart : ObjectComponent { public void Hatch() { } }
    public class Coop : GameObject
    {
        public readonly EggPart Egg;
        // an empty slot and another component come first: the search is by type
        public Coop() { Egg = new EggPart { Owner = this }; mObjComponents.Add(null); mObjComponents.Add(new LampPart { Owner = this }); mObjComponents.Add(Egg); }
    }
    public class Helper { public int N; public string S; public GameObject None, Obj, Obj2; public void Run() { } }
    public class RefHelper { public GameObject Obj; public List<int> Other = new List<int>(); public void Run() { } }
    public class HelperBase { GameObject mObj; public HelperBase(GameObject g) { mObj = g; } public GameObject Seen { get { return mObj; } } public void Run() { } }
    public class HelperKid : HelperBase { public HelperKid(GameObject g) : base(g) { } }
    public class Visit : InteractionInstance { public GameObject Obj; public void Done() { } }
    public struct Functor { public int N; public void Run() { } }
    public static class Ext { public static void Hit(this string s) { } }

    public static partial class Fixes
    {
        const ulong kLot = 0x10;
        const string kOutLine = "clouded-alarmcarry: out lot=0x0000000000000010 ", kInLine = "clouded-alarmcarry: in lot=0x0000000000000010 ";
        const int kRep = 0x80, kYield = 0x40, kGone = 0x20, kReset = 0x08, kNever = 0x10, kDays = 2;

        static void Reset(bool all) { ModelReset(); Instantiator.kCloudedAlarmCarryAll = all; }
        static List<ulong> V(params ulong[] ids) { return new List<ulong>(ids); }
        static void Capture(params ulong[] ids) { AcCapture(L, kLot, V(ids)); }
        static void Drop(params ulong[] ids) { foreach (ulong id in ids) { GameObject g = W[id]; g.HasBeenDestroyed = true; L.AlarmManager.OnDispose(g); } }
        // the page-in: a new instance under the same id
        static void Back(params ulong[] ids)
        {
            SimClock.CurrentTicks = kIn;
            foreach (ulong id in ids) { GameObject n = (GameObject)Activator.CreateInstance(W[id].GetType()); n.ObjectId = new ObjectGuid(id); n.LotCurrent = L; W[id] = n; }
        }
        static void Apply() { AcApply(L, kLot, kOut); }
        static void OutIn(params ulong[] ids) { Capture(ids); Drop(ids); Back(ids); }
        static void Trip(params ulong[] ids) { OutIn(ids); Apply(); }
        static AlarmManager.Timer Only(AlarmManager m) { List<AlarmManager.Timer> l = Live(m); return l.Count == 1 ? l[0] : new AlarmManager.Timer(); }
        static AlarmManager.Timer Of(AlarmManager m, string method) { return Live(m).Find(t => t.CallBack.Method.Name == method) ?? new AlarmManager.Timer(); }
        static AlarmTimerCallback Lambda(Plant p, int n) { return delegate { p.Hits += n; }; }
        static bool Unequal() { return Logged("alarms unequal"); }

        static void RoundTrip()
        {
            Reset(false); Plant p = Put<Plant>(5);
            AlarmManager.Timer t = Add(L.AlarmManager, p, p.Grow, kOut + 7000, kRep | kDays, 1f); AlarmHandle h = t.Handle;
            Capture(5);
            Ok(Log.Count == 1 && Log[0] == kOutLine + "timers=1 captured=1", "page-out line: " + Log[0]);
            Ok(sCounters[kAcCaptured] == 1, "captured counter");
            Ok(Live(L.AlarmManager).Count == 1, "a lot timer is left to the drop");
            Drop(5); Ok(Live(L.AlarmManager).Count == 0, "model: the drop clears it");
            Back(5); Plant n = (Plant)W[5]; Log.Clear(); Apply();
            AlarmManager.Timer b = Only(L.AlarmManager);
            Ok(b.Handle.Id == h.Id && b != t, "the alarm is back under its own handle, as a new timer");
            Ok(b.ObjectRef == (object)n && b.CallBack != null && b.CallBack.Target == (object)n && n != p, "owner and target are the new object");
            Ok(b.AlarmDateAndTime.Ticks == kOut + 7000 && b.RepeatLength == 1f && b.mData == (kRep | kDays), "time, period and data bits kept");
            if (b.CallBack != null) b.CallBack();
            Ok(n.Hits == 1 && p.Hits == 0, "it fires on the new object");
            Ok(Log.Count == 1 && Log[0] == kInLine + "captured=1 restored=1 startup=0 owner-gone=0 target-skip=0 replayed=0 mechanisms=Plant.Grow:1" && sAcLast == Log[0], "page-in line: " + string.Join("|", Log.ToArray()));
            Ok(sCounters[kAcRestored] == 1 && sCounters[kAcStartup] == 0 && sCounters[kAcOwnerGone] == 0 && sCounters[kAcTargetSkip] == 0, "counters");
            Apply(); Ok(Live(L.AlarmManager).Count == 1 && Log.Count == 1, "a second page-in gives nothing back");

            Reset(false); p = Put<Plant>(5); Plant q = Put<Plant>(6), far = Put<Plant>(7);
            Add(L.AlarmManager, p, q.Rot, kOut + 1); Add(L.AlarmManager, p, far.Grow, kOut + 2); Add(L.AlarmManager, p, Plant.Tick, kOut + 3); Add(L.AlarmManager, p, p.Idle, kOut + 4);
            Trip(5, 6);
            Ok(Of(L.AlarmManager, "Rot").CallBack.Target == (object)W[6] && Of(L.AlarmManager, "Rot").ObjectRef == (object)W[5], "a callback on another paged object goes to its new instance");
            Ok(Of(L.AlarmManager, "Grow").CallBack.Target == (object)far, "a callback on an object that stayed keeps it");
            Ok(Of(L.AlarmManager, "Tick").CallBack.Target == null && Of(L.AlarmManager, "Tick").ObjectRef == (object)W[5], "a static callback is back");
            Ok(Log[1] == kInLine + "captured=4 restored=4 startup=0 owner-gone=0 target-skip=0 replayed=0 mechanisms=Plant.Grow:1,Plant.Idle:1,Plant.Rot:1,Plant.Tick:1", "mechanisms: " + Log[1]);
        }

        static void Times()
        {
            foreach (bool on in new bool[] { true, false })
            {
                Reset(false); CatchUp = on; Allowed.Add("Grow"); Allowed.Add("Rot"); Once.Add("Nap"); Plant p = Put<Plant>(5);
                Add(L.AlarmManager, p, p.Rot, kOut + 3000); Add(L.AlarmManager, p, p.Grow, kOut + 4000, kYield, 0f);
                Add(L.AlarmManager, p, p.Nap, kOut + 5000); Add(L.AlarmManager, p, p.Idle, kOut + 6000);
                Trip(5); long s = on ? kShift : 0;
                Ok(Of(L.AlarmManager, "Grow").AlarmDateAndTime.Ticks == kOut + 4000 && Of(L.AlarmManager, "Grow").mData == kYield, "a yielding alarm keeps its own time and its bit");
                Ok(Of(L.AlarmManager, "Rot").AlarmDateAndTime.Ticks == kOut + 3000 + s, "an allowed alarm counts from the page-out, catch-up " + on);
                Ok(Of(L.AlarmManager, "Nap").AlarmDateAndTime.Ticks == kOut + 5000 + s, "a once-fire alarm too, catch-up " + on);
                Ok(Of(L.AlarmManager, "Idle").AlarmDateAndTime.Ticks == kOut + 6000, "any other alarm keeps its own time");
                Ok(Log[1] == kInLine + "captured=4 restored=4 startup=0 owner-gone=0 target-skip=0 replayed=" + (on ? 2 : 0) + " yielding=1 mechanisms=Plant.Grow:1,Plant.Idle:1,Plant.Nap:1,Plant.Rot:1", "line: " + Log[1]);
            }
            Reset(true); CatchUp = true; Allowed.Add("Grow"); Plant g = Put<Plant>(5);
            Add(AlarmManager.Global, g, g.Grow, kOut + 3000); Add(L.AlarmManager, null, g.Grow, kOut + 4000);
            Trip(5);
            Ok(Only(AlarmManager.Global).AlarmDateAndTime.Ticks == kOut + 3000, "a Global alarm is never replayed");
            Ok(Only(L.AlarmManager).AlarmDateAndTime.Ticks == kOut + 4000, "an owner-less alarm is never replayed");
        }

        static void Scope()
        {
            Reset(false); Plant p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 1);
            L.Household = Player; Capture(5);
            Ok(Log.Count == 1 && Log[0] == kOutLine + "captured=0 scope=household", "active household's lot: " + Log[0]);
            Household.ActiveHousehold = null; L.Household = null; Capture(5);
            Ok(Log.Count == 2 && Log[1] == kOutLine + "captured=0 scope=unknown", "no active household: " + Log[1]);
            Household.ActiveHousehold = Player; AcCapture(null, kLot, V(5));
            Ok(Log.Count == 3 && Log[2] == kOutLine + "captured=0 scope=household", "no lot");
            Ok(sAcCarry.Count == 0 && sCounters[kAcCaptured] == 0, "nothing captured");
            L.Household = null; Capture(5); Ok(sAcCarry.Count == 1, "a community lot is in scope");

            // captured once, then asked again out of scope: the old capture must not come back
            L.Household = Player; Capture(5); L.Household = Npc; Log.Clear(); Drop(5); Back(5); Apply();
            Ok(Live(L.AlarmManager).Count == 0 && Log.Count == 0, "a page-out forgets the capture before it");

            foreach (bool main in new bool[] { true, false })
            {
                Reset(true); p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 1); Add(AlarmManager.Global, p, p.Grow, kOut + 1);
                if (main) Instantiator.kCloudedAlarmCarry = false; else Born = false;
                Capture(5); Ok(sAcCarry.Count == 0 && Log.Count == 0 && Live(AlarmManager.Global).Count == 1, "switch off captures nothing");
            }

            Reset(false); p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 1); AlarmManager am = L.AlarmManager; L.AlarmManager = null; Capture(5);
            Ok(Log.Count == 1 && Log[0] == kOutLine + "captured=0 reflect-failed", "a lot without a manager"); L.AlarmManager = am;
            System.Reflection.FieldInfo f = sCxData; sCxData = null; Capture(5); sCxData = f;
            Ok(Log.Count == 2 && Log[1] == Log[0], "catch-up reflection missing");
            f = sAcHandle; sAcHandle = null; Capture(5); sAcHandle = f; Ok(Log.Count == 3 && Log[2] == Log[0], "handle field missing");
            f = sAcIndex; sAcIndex = null; Capture(5); sAcIndex = f; Ok(Log.Count == 4 && Log[3] == Log[0], "index field missing");
            Reset(true); p = Put<Plant>(5); Add(AlarmManager.Global, p, p.Grow, kOut + 1);
            f = sAcComps; sAcComps = null; Capture(5); sAcComps = f;
            Ok(Log[0] == kOutLine + "timers=0 captured=0", "component field missing: the base carry only: " + Log[0]);
            System.Reflection.MethodInfo c = sAcClone; sAcClone = null; Capture(5); sAcClone = c;
            Ok(Log[1] == Log[0], "clone missing: the base carry only");

            for (int i = 0; i < 5; i++)
            {
                Reset(false); p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 1); OutIn(5); Log.Clear(); am = L.AlarmManager; f = sAcHandle;
                if (i == 0) Instantiator.kCloudedAlarmCarry = false; else if (i == 1) Born = false; else if (i == 2) L.Household = Player; else if (i == 3) L.AlarmManager = null; else sAcHandle = null;
                Apply(); sAcHandle = f; L.AlarmManager = am;
                Ok(Live(am).Count == 0 && Log.Count == 1 && Log[0] == kInLine + "captured=1 restored=0 off-or-scope", "page-in refused, way " + i);
                Ok(sAcCarry.Count == 0, "and the capture is dropped");
            }

            Reset(false); p = Put<Plant>(5); Capture(5); Ok(Log[0] == kOutLine + "timers=0 captured=0", "nothing to carry"); Log.Clear(); Apply(); Ok(Log.Count == 0, "no page-in line without a capture");
            Add(L.AlarmManager, p, p.Grow, kOut + 1); Trip(5); Ok(sAcLast != "clouded-alarmcarry: none", "last line kept");
            Capture(5); AcWorldReset(); Log.Clear(); Ok(sAcLast == "clouded-alarmcarry: none", "a world load forgets the last line"); Apply();
            Ok(Log.Count == 0, "and the captures");
        }

        static void WhatIsCaptured()
        {
            foreach (bool all in new bool[] { false, true })
            {
                Reset(all); Plant p = Put<Plant>(5), other = Put<Plant>(6); Sim s = Put<Sim>(7);
                Add(L.AlarmManager, s, p.Grow, kOut + 1); Add(L.AlarmManager, other, p.Grow, kOut + 2); Add(L.AlarmManager, p, p.Grow, kOut + 3, kGone, 0f);
                Add(L.AlarmManager, p, p.Grow, kOut + 4, kNever, 0f); Add(L.AlarmManager, p, null, kOut + 5); Add(L.AlarmManager, "not an object", p.Grow, kOut + 6); Add(L.AlarmManager, null, null, kOut + 7);
                Add(L.AlarmManager, null, Plant.Tick, kOut + 8); if (all) Add(L.AlarmManager, null, s.Wave, kOut + 9);
                L.AlarmManager.mTimers[AlarmManager.NewHandle()] = null;
                Capture(5, 7);
                Ok(sAcCarry.Count == 0 && Log[0] == kOutLine + "timers=" + (all ? "9" : "8") + " captured=0" + (all ? " global=0 stale-removed=0 left=0" : ""), "Sim owner, object outside, cleared, never-persisted, no callback, no object: " + Log[0]);
            }
            Reset(false); Plant a = Put<Plant>(5); Add(L.AlarmManager, a, a.Grow, kOut + 1, kReset, 0f); Add(L.AlarmManager, null, a.Grow, kOut + 1); Add(AlarmManager.Global, a, a.Grow, kOut + 1);
            Capture(5); Ok(sAcCarry.Count == 0 && Live(AlarmManager.Global).Count == 1 && Live(L.AlarmManager).Count == 2, "base mode leaves delete-on-reset, owner-less and Global alarms");

            // targets no page-in can find are counted, never restored, and not reported as lost
            foreach (bool all in new bool[] { false, true })
            {
                Reset(all); Plant p = Put<Plant>(5); Sim s = Put<Sim>(7); LampPart ls = new LampPart { Owner = s }, lone = new LampPart();
                Functor fu = new Functor(); AlarmTimerCallback inner = p.Grow;
                AlarmTimerCallback[] bad = { s.Wave, new Visit().Done, ls.Hatch, lone.Hatch, new Helper { Obj = s }.Run, new RefHelper { Obj = p }.Run, fu.Run, "text".Hit, new AlarmTimerCallback(inner) };
                foreach (AlarmTimerCallback cb in bad) Add(L.AlarmManager, p, cb, kOut + 1);
                if (all) Add(L.AlarmManager, null, new Visit { Obj = p }.Done, kOut + 1);
                Trip(5);
                Ok(Live(L.AlarmManager).Count == (all ? 1 : 0), "Sim, interaction, Sim's component, struct, string, delegate target: none back, " + all);
                Ok(Log[0] == kOutLine + "timers=" + (all ? "10 captured=9 global=0 stale-removed=0 left=0" : "9 captured=9"), "line: " + Log[0]);
                Ok(Log.Count == 2 && Log[1] == kInLine + "captured=9 restored=0 startup=0 owner-gone=0 target-skip=9 replayed=0 mechanisms=none", "never targets, " + all + ": " + Log[1]);
                Ok(sCounters[kAcTargetSkip] == 9, "target-skip counter");
            }
            // the wide kinds need the wide switch
            Reset(false); Coop coop = Put<Coop>(5); Plant q = Put<Plant>(6); Add(L.AlarmManager, coop, coop.Egg.Hatch, kOut + 1); Add(L.AlarmManager, q, Lambda(q, 2), kOut + 1); Trip(5, 6);
            Ok(Live(L.AlarmManager).Count == 0 && Logged(" target-skip=2 ") && !Unequal(), "base mode: component and closure are target-skip");
        }

        static void Wide()
        {
            // Global timer of a paged object: off Global at the page-out, back into Global
            Reset(true); Plant p = Put<Plant>(5); Sim s = Put<Sim>(7); Plant far = Put<Plant>(8);
            AlarmHandle h = Add(AlarmManager.Global, p, p.Grow, kOut + 1).Handle;
            Add(AlarmManager.Global, p, s.Wave, kOut + 2); Add(AlarmManager.Global, far, p.Rot, kOut + 3);
            Add(L.AlarmManager, p, p.Idle, kOut + 4);
            Capture(5);
            Ok(Log[0] == kOutLine + "timers=4 captured=2 global=1 stale-removed=1 left=1", "wide page-out line: " + Log[0]);
            Ok(Live(AlarmManager.Global).Count == 2 && Of(AlarmManager.Global, "Grow").CallBack == null && Of(AlarmManager.Global, "Wave").ObjectRef == (object)p, "the carried one is off Global, the one on a live Sim is left to EA");
            Drop(5); Back(5); Apply();
            AlarmManager.Timer b = Of(AlarmManager.Global, "Grow");
            Ok(Live(AlarmManager.Global).Count == 3 && b.Handle.Id == h.Id && b.ObjectRef == (object)W[5] && b.CallBack.Target == (object)W[5], "back in Global, same handle, new object");
            Ok(Only(L.AlarmManager).CallBack.Method.Name == "Idle", "the lot one is back in the lot's manager");
            Ok(Log[1] == kInLine + "left-reowned=1" && Of(AlarmManager.Global, "Wave").ObjectRef == (object)W[5], "the timer left on a Sim is handed to the new object: " + Log[1]);
            Ok(Log[2] == kInLine + "captured=2 restored=2 startup=0 owner-gone=0 target-skip=0 replayed=0 global=1 wide=0 mechanisms=Plant.Grow:1,Plant.Idle:1", "line: " + Log[2]);

            // a Global timer of a paged object whose callback is on a live object outside the page set (no Sim): EA fires by the target, so it
            // stays in Global and fires on time; a lot manager's one goes with its owner at the drop and is carried
            Reset(true); p = Put<Plant>(5); far = Put<Plant>(8); Add(AlarmManager.Global, p, far.Grow, kOut + 1); Capture(5);
            Ok(Live(AlarmManager.Global).Count == 1 && Logged(" captured=0 global=0 stale-removed=0 left=1"), "a Global timer on a live object is left to EA: " + Log[0]);
            Drop(5); Back(5); Apply();
            AlarmManager.Timer kept = Only(AlarmManager.Global);
            Ok(Live(AlarmManager.Global).Count == 1 && kept.CallBack.Target == (object)far && kept.AlarmDateAndTime.Ticks == kOut + 1, "it is in Global once, never doubled, at its own time");
            Ok(kept.ObjectRef == (object)W[5] && W[5] != p && Logged(" left-reowned=1") && !AlarmManager.Global.mGameObjectIndex.ContainsKey(p) && AlarmManager.Global.mGameObjectIndex[W[5]].Count == 1 && AlarmManager.Global.mGameObjectIndex[W[5]][0].Id == kept.Handle.Id, "the new object owns it, in the index too");
            // its owner did not come back, it fired meanwhile, the world changed: nothing is touched
            Reset(true); p = Put<Plant>(5); far = Put<Plant>(8); kept = Add(AlarmManager.Global, p, far.Grow, kOut + 1); Capture(5); Drop(5); Apply();
            Ok(kept.ObjectRef == (object)p && Live(AlarmManager.Global).Count == 1 && !Logged("left-reowned"), "owner gone: the timer stays as it is");
            Reset(true); p = Put<Plant>(5); far = Put<Plant>(8); kept = Add(AlarmManager.Global, p, far.Grow, kOut + 1); Capture(5); Drop(5); Back(5); AlarmManager.Global.RemoveAlarm(kept.Handle); Apply();
            Ok(kept.ObjectRef == (object)p && !AlarmManager.Global.mGameObjectIndex.ContainsKey(W[5]) && !Logged("left-reowned"), "a removed timer is not brought back into the index");
            Reset(true); p = Put<Plant>(5); far = Put<Plant>(8); kept = Add(AlarmManager.Global, p, far.Grow, kOut + 1); Capture(5); Drop(5); Back(5); AcWorldReset(); Apply();
            Ok(kept.ObjectRef == (object)p && !Logged("left-reowned"), "nothing is handed over after a world change");
            Reset(true); p = Put<Plant>(5); Coop live = Put<Coop>(8); Add(AlarmManager.Global, p, live.Egg.Hatch, kOut + 1); Capture(5);
            Ok(Live(AlarmManager.Global).Count == 1 && Logged(" left=1"), "the same for a component of a live object");
            Reset(true); p = Put<Plant>(5); Plant pq = Put<Plant>(6); Add(AlarmManager.Global, p, pq.Grow, kOut + 1); Capture(5, 6);
            Ok(Live(AlarmManager.Global).Count == 0 && Logged(" captured=1 global=1 stale-removed=1 left=0"), "a Global timer on another paged object is carried");
            Reset(true); p = Put<Plant>(5); far = Put<Plant>(8); Add(L.AlarmManager, p, far.Grow, kOut + 1); Trip(5);
            Ok(Only(L.AlarmManager).CallBack.Target == (object)far && Only(L.AlarmManager).ObjectRef == (object)W[5] && Logged(" restored=1 "), "a lot timer on a live outside object is carried");

            // a static Global callback would still fire while the lot is out: taken off Global too
            Reset(true); p = Put<Plant>(5); Add(AlarmManager.Global, p, Plant.Tick, kOut + 1); Capture(5);
            Ok(Live(AlarmManager.Global).Count == 0 && Logged(" captured=1 "), "a static Global callback is carried, not left"); Drop(5); Back(5); Apply();
            Ok(Only(AlarmManager.Global).ObjectRef == (object)W[5], "and is back in Global");

            // owner-less timers: the anchor is a target object, a component's owner or a closure's object
            Reset(true); p = Put<Plant>(5); Coop coop = Put<Coop>(6); AlarmTimerCallback lam = Lambda(p, 3);
            Add(L.AlarmManager, null, p.Grow, kOut + 1); Add(L.AlarmManager, null, coop.Egg.Hatch, kOut + 2); Add(L.AlarmManager, null, lam, kOut + 3, kYield, 0f);
            Add(L.AlarmManager, null, new Helper { Obj = p }.Run, kOut + 4);   // its first object field is empty
            Capture(5, 6);
            Ok(Log[0] == kOutLine + "timers=4 captured=4 global=0 stale-removed=4 left=0" && Live(L.AlarmManager).Count == 0, "owner-less timers go at the page-out: " + Log[0]);
            Drop(5, 6); Back(5, 6); Apply(); Plant n = (Plant)W[5]; Coop nc = (Coop)W[6];
            List<AlarmManager.Timer> l = Live(L.AlarmManager);
            Ok(l.Count == 4 && l.TrueForAll(t => t.ObjectRef == null), "the owner-less timers are back");
            Ok(Of(L.AlarmManager, "Grow").CallBack.Target == (object)n, "target object");
            Ok(Of(L.AlarmManager, "Hatch").CallBack.Target == (object)nc.Egg, "component found again by its type");
            AlarmManager.Timer c = l.Find(t => t.CallBack.Method == lam.Method);
            Ok(c != null && c.CallBack.Target != lam.Target, "the closure is a copy");
            if (c != null) c.CallBack();
            Ok(n.Hits == 3 && p.Hits == 0, "its object is the new one, its number is kept");
            lam(); Ok(p.Hits == 3 && n.Hits == 3, "the old closure still names the old object");
            Ok(Log.Count == 2 && Log[1].StartsWith(kInLine + "captured=4 restored=4 startup=0 owner-gone=0 target-skip=0 replayed=0 global=0 wide=4 yielding=1 mechanisms="), "line: " + Log[1]);

            // a helper class with a number, a text, an empty field and two objects; owned, so wide only by its target kind
            Reset(true); p = Put<Plant>(5); Plant q = Put<Plant>(6); Helper hp = new Helper { N = 2, S = "x", Obj = p, Obj2 = q }; Coop co = Put<Coop>(9);
            Add(L.AlarmManager, p, hp.Run, kOut + 1); Add(L.AlarmManager, co, co.Egg.Hatch, kOut + 1); Add(L.AlarmManager, p, p.Rot, kOut + 1, kReset, 0f); Add(L.AlarmManager, p, p.Idle, kOut + 1); Add(L.AlarmManager, p, Plant.Tick, kOut + 1);
            Trip(5, 6, 9);
            Helper nh = Of(L.AlarmManager, "Run").CallBack.Target as Helper;
            Ok(nh != null && nh != hp && nh.N == 2 && nh.S == "x" && nh.None == null && nh.Obj == W[5] && nh.Obj2 == W[6] && hp.Obj == p, "helper: copied and remapped field by field");
            Ok(Of(L.AlarmManager, "Rot").mData == kReset, "a delete-on-reset alarm is carried in the wide mode");
            Ok(Logged(" restored=5 ") && Logged(" wide=3 ") && !Unequal(), "wide counts the helper, the component and the delete-on-reset alarm: " + Log[1]);

            // Type.GetFields does not list a base class's private fields: they are remapped and checked like the own ones
            Reset(true); p = Put<Plant>(5); Add(L.AlarmManager, p, new HelperKid(p).Run, kOut + 1); Trip(5);
            Ok(Live(L.AlarmManager).Count == 1 && ((HelperKid)Only(L.AlarmManager).CallBack.Target).Seen == W[5] && W[5] != p, "a helper's inherited private object field is remapped");
            Reset(true); p = Put<Plant>(5); Add(L.AlarmManager, p, new HelperKid(Put<Sim>(7)).Run, kOut + 1); Trip(5);
            Ok(Live(L.AlarmManager).Count == 0 && Logged(" restored=0 ") && Logged(" target-skip=1 "), "a helper with a Sim in an inherited private field is refused: " + Log[1]);
            Reset(true); p = Put<Plant>(5); Add(L.AlarmManager, null, new HelperKid(p).Run, kOut + 1); Capture(5);
            Ok(Logged(" captured=1 ") && Live(L.AlarmManager).Count == 0, "an owner-less helper is found by its inherited private object field: " + Log[0]);
        }

        static void Startup()
        {
            Reset(false); Plant p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 100, kRep | kDays, 1f); Add(L.AlarmManager, p, p.Rot, kOut + 200); Add(L.AlarmManager, p, Plant.Tick, kOut + 300);
            OutIn(5); Plant n = (Plant)W[5];
            L.AlarmManager.Add(n, null, kOut, 0, 0f, AlarmManager.NewHandle());   // a timer without a callback
            AlarmManager.Timer a = Add(L.AlarmManager, n, n.Grow, kOut + 100 + SimClock.kDay, kRep | kDays, 1f), b = Add(L.AlarmManager, n, n.Rot, kOut + 200 + SimClock.kMinute), s = Add(L.AlarmManager, n, Plant.Tick, kOut + 300);
            L.AlarmManager.mGameObjectIndex[n].Insert(0, AlarmManager.NewHandle()); L.AlarmManager.mTimers[L.AlarmManager.mGameObjectIndex[n][0]] = null;   // a handle without timers
            Apply();
            List<AlarmManager.Timer> live = Live(L.AlarmManager);
            Ok(live.Count == 4 && live.Contains(a) && live.Contains(b) && live.Contains(s), "the startup's own alarms stay, none is doubled");
            Ok(Log[1] == kInLine + "captured=3 restored=0 startup=3 owner-gone=0 target-skip=0 replayed=0 mechanisms=none" && !Unequal() && sCounters[kAcStartup] == 3, "startup counted: " + Log[1]);

            // each difference alone keeps the carried one
            for (int i = 0; i < 8; i++)
            {
                Reset(false); p = Put<Plant>(5); Put<Plant>(6); Add(L.AlarmManager, p, p.Grow, kOut + 100, kRep | kDays, 1f); OutIn(5); n = (Plant)W[5]; Plant o = (Plant)W[6];
                AlarmTimerCallback cb = i == 0 ? n.Rot : i == 1 ? o.Grow : new AlarmTimerCallback(n.Grow);
                Add(L.AlarmManager, i == 2 ? o : n, cb, kOut + 100 + (i == 3 ? 2 * SimClock.kMinute : 0), i == 4 ? kDays : i == 5 ? kRep | kDays | kYield : i == 6 ? kRep | kDays | kGone : kRep | kDays, i == 7 ? 2f : 1f);
                Apply();
                Ok(Live(L.AlarmManager).Count == (i == 6 ? 1 : 2) && Logged(" restored=1 startup=0 "), "other method / target / owner / time / kind / yielding / cleared / period is not the same alarm: " + i);
            }

            // two carried alarms with one callback are never each other's startup twin
            Reset(false); p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 100); Add(L.AlarmManager, p, p.Grow, kOut + 900000); Add(L.AlarmManager, p, p.Rot, kOut + 5); Add(L.AlarmManager, p, p.Rot, kOut + 5);
            Trip(5); Ok(Live(L.AlarmManager).Count == 4 && Logged(" restored=4 startup=0 ") && Logged("mechanisms=Plant.Grow:2,Plant.Rot:2"), "two due times, and two equal ones: all back: " + Log[1]);
            Reset(false); p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 100); Add(L.AlarmManager, p, p.Grow, kOut + 100); OutIn(5); n = (Plant)W[5];
            Add(L.AlarmManager, n, n.Grow, kOut + 100); Apply();
            Ok(Live(L.AlarmManager).Count == 2 && Logged(" restored=1 startup=1 "), "one startup alarm answers for one of two equal ones: " + Log[1]);

            Reset(false); p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 100, kDays, 1f); OutIn(5); n = (Plant)W[5]; Add(L.AlarmManager, n, n.Grow, kOut + 100, kDays, 0f); Apply();
            Ok(Logged(" restored=0 startup=1 "), "a repeat length on a one-time alarm is no period: " + Log[1]);

            // a timer per weekday under one handle: taken is per timer, not per handle
            foreach (bool made in new bool[] { false, true })
            {
                Reset(false); p = Put<Plant>(5); AlarmHandle h = AlarmManager.NewHandle(), h2 = AlarmManager.NewHandle();
                for (int d = 0; d < 4; d += 2) L.AlarmManager.Add(p, p.Grow, kOut + 100 + d * SimClock.kDay, kRep | kDays, 7f, h);
                OutIn(5); n = (Plant)W[5];
                if (made) for (int d = 0; d < 4; d += 2) L.AlarmManager.Add(n, n.Grow, kOut + 100 + d * SimClock.kDay, kRep | kDays, 7f, h2);
                Apply();
                Ok(Live(L.AlarmManager).Count == 2 && Live(L.AlarmManager).TrueForAll(t => t.Handle.Id == (made ? h2 : h).Id), "both weekdays are there once, made by the startup " + made + ": " + Log[1]);
            }

            // closure: the copy is another object, the method is enough; owner-less: only owner-less timers are looked at
            Reset(true); p = Put<Plant>(5); Add(L.AlarmManager, p, Lambda(p, 1), kOut + 100); Add(L.AlarmManager, null, p.Rot, kOut + 100); OutIn(5); n = (Plant)W[5];
            Add(L.AlarmManager, n, Lambda(n, 1), kOut + 100); Add(L.AlarmManager, n, n.Rot, kOut + 100); Apply();
            Ok(Logged(" restored=1 startup=1 ") && Live(L.AlarmManager).Count == 3, "closure twin found, an owned timer is no twin of an owner-less one: " + Log[1]);
            Reset(true); p = Put<Plant>(5); Add(AlarmManager.Global, p, p.Grow, kOut + 100); Add(L.AlarmManager, null, p.Rot, kOut + 100); OutIn(5); n = (Plant)W[5];
            Add(AlarmManager.Global, n, n.Grow, kOut + 100); Add(L.AlarmManager, null, n.Rot, kOut + 100); Apply();
            Ok(Logged(" restored=0 startup=2 ") && Live(AlarmManager.Global).Count == 1 && Live(L.AlarmManager).Count == 1, "the twin is looked for in the alarm's own manager: " + Log[1]);
        }

        static void Lost()
        {
            Reset(false); Plant p = Put<Plant>(5), q = Put<Plant>(6); Add(L.AlarmManager, p, p.Grow, kOut + 1); Add(L.AlarmManager, q, q.Rot, kOut + 1);
            Capture(5, 6); Drop(5, 6); Back(5); Apply();
            Ok(Log[1] == kInLine + "captured=2 restored=1 startup=0 owner-gone=1 target-skip=0 replayed=0 mechanisms=Plant.Grow:1", "owner gone: " + Log[1]);
            Ok(Log.Count == 3 && Log[2] == "clouded-alarmcarry: alarms unequal lot=0x0000000000000010 carried=2 back=1 [Plant.Rot]" && sCounters[kAcOwnerGone] == 1, "the lost alarm is named: " + Log[Log.Count - 1]);

            Reset(false); p = Put<Plant>(5); q = Put<Plant>(6); Add(L.AlarmManager, p, q.Nap, kOut + 1); Capture(5, 6); Drop(5, 6); Back(5); Apply();
            Ok(Log.Count == 3 && Logged("restored=0 startup=0 owner-gone=0 target-skip=1 ") && Log[2].EndsWith("carried=1 back=0 [Plant.Nap]") && Live(L.AlarmManager).Count == 0 && sCounters[kAcTargetSkip] == 1, "target gone: " + Log[1]);

            // destroyed by the game during the drop: expected
            foreach (bool owner in new bool[] { true, false })
            {
                Reset(false); p = Put<Plant>(5); q = Put<Plant>(6); Add(L.AlarmManager, owner ? q : p, q.Nap, kOut + 1); Add(L.AlarmManager, p, p.Grow, kOut + 1); Capture(5, 6); Drop(5, 6); Back(5); sFpoKilled.Add(6); Apply();
                Ok(Log.Count == 2 && Logged(owner ? " owner-gone=1 target-skip=0 " : " owner-gone=0 target-skip=1 "), "a killed object is counted, not reported: " + owner);
            }
            // a killed, a never and a lost one: only the lost one is reported
            Reset(false); p = Put<Plant>(5); q = Put<Plant>(6); Sim sim = Put<Sim>(7); Plant r = Put<Plant>(8);
            Add(L.AlarmManager, q, q.Nap, kOut + 1); Add(L.AlarmManager, r, r.Rot, kOut + 1); Add(L.AlarmManager, p, sim.Wave, kOut + 1); Add(L.AlarmManager, p, p.Grow, kOut + 1); Capture(5, 6, 8); Drop(5, 6, 8); Back(5); sFpoKilled.Add(6); Apply();
            Ok(Log.Count == 3 && Log[2].EndsWith(" carried=2 back=1 [Plant.Rot]"), "carried leaves out the killed and the never ones: " + Log[Log.Count - 1]);

            // wide targets that did not come back
            Reset(true); p = Put<Plant>(5); Coop c = Put<Coop>(6); Add(L.AlarmManager, p, c.Egg.Hatch, kOut + 1); Add(L.AlarmManager, p, new Helper { Obj = p, Obj2 = c }.Run, kOut + 1); Capture(5, 6); Drop(5, 6); Back(5); Apply();
            Ok(Live(L.AlarmManager).Count == 0 && Logged(" target-skip=2 ") && Log[2].EndsWith("carried=2 back=0 [EggPart.Hatch,Helper.Run]"), "component and closure of a gone object: " + Log[Log.Count - 1]);

            // the add throws for one: the others still come back
            Reset(false); p = Put<Plant>(5); Add(L.AlarmManager, p, p.Grow, kOut + 1); Add(L.AlarmManager, p, p.Rot, kOut + 1); OutIn(5); AlarmManager.Refuse = t => t.CallBack.Method.Name == "Grow"; Apply();
            Ok(Log[1] == kInLine + "captured=2 restored=1 startup=0 owner-gone=0 target-skip=0 replayed=0 threw=1 mechanisms=Plant.Rot:1" && Log[2].EndsWith("carried=2 back=1 [Plant.Grow]") && sCounters[kAcTargetSkip] == 1, "a throw is counted and named: " + Log[1]);

            // no Global manager
            Reset(true); p = Put<Plant>(5); Add(AlarmManager.Global, p, p.Grow, kOut + 1); Add(L.AlarmManager, p, p.Rot, kOut + 1); OutIn(5); AlarmManager.Global = null; Apply();
            Ok(Logged(" restored=1 ") && Logged(" target-skip=1 ") && Logged("[Plant.Grow]"), "without a Global manager at the page-in only the lot's alarms come back");
            Reset(true); p = Put<Plant>(5); AlarmManager.Global = null; Add(L.AlarmManager, p, p.Grow, kOut + 1); Capture(5);
            Ok(Log[0] == kOutLine + "timers=1 captured=1 global=0 stale-removed=0 left=0", "a page-out without one");
            // the same page-in with a static callback: counted and named, the lot's other alarms still come back
            Reset(true); p = Put<Plant>(5); Add(AlarmManager.Global, p, Plant.Tick, kOut + 1); Add(L.AlarmManager, p, p.Rot, kOut + 1); OutIn(5); AlarmManager.Global = null;
            Apply(); Ok(Logged(" restored=1 ") && Logged(" target-skip=1 ") && Logged("[Plant.Tick]") && Only(L.AlarmManager).CallBack.Method.Name == "Rot", "a static Global callback without a Global manager is counted");
        }

        static void Armed()
        {
            Reset(false); Plant p = Put<Plant>(5), q = Put<Plant>(6); System.Reflection.MethodInfo grow = typeof(Plant).GetMethod("Grow");
            Ok(AcReflect() && !AcArmed(L.AlarmManager, p, grow), "no timer");
            L.AlarmManager.Add(p, null, kOut, 0, 0f, AlarmManager.NewHandle()); Add(L.AlarmManager, p, p.Rot, kOut + 1); Add(L.AlarmManager, q, q.Grow, kOut + 1); Add(AlarmManager.Global, p, p.Grow, kOut + 1);
            Ok(!AcArmed(L.AlarmManager, p, grow), "another method, another owner, another manager, no callback");
            AlarmManager.Timer t = Add(L.AlarmManager, p, p.Grow, kOut + 1, kGone, 0f); Ok(!AcArmed(L.AlarmManager, p, grow), "a cleared one is not armed");
            t.mData = kYield; Ok(AcArmed(L.AlarmManager, p, grow), "a live one is, yielding too");
        }

        static void Shot(AlarmManager m, object owner, Function f) { m.mAlarmOneShotList.Add(new AlarmManager.AlarmOneShot(new AlarmManager.Timer { ObjectRef = owner }, f)); }
        static Function Wrap(AlarmTimerCallback cb) { return new Function(cb); }   // a delegate on a delegate
        static string Run(params ulong[] ids) { return AcRunning(L, V(ids)); }

        static void Running()
        {
            Reset(false); Plant p = Put<Plant>(5), q = Put<Plant>(6); Sim s = Put<Sim>(7); AlarmManager lm = L.AlarmManager;
            Ok(Run(5) == null, "nothing runs");
            Shot(lm, p, Wrap(Plant.Tick)); Us = 5000000;
            Ok(Run(5) == "a yielding alarm is running Plant.Tick on Plant for 0 s (retry)", "by the timer's owner: " + Run(5));
            Us += 50000000; Ok(Run(5) == "a yielding alarm is running Plant.Tick on Plant for 50 s (retry)", "the wait counts from the first refusal: " + Run(5));
            Us += 70000000; Ok(Run(5) == "a yielding alarm is running Plant.Tick on Plant for 120 s", "after 120 s no retry word");
            Ok(Run(6) == null && sAcWait.Count == 0, "an object outside the page-out does not hold it; the wait is cleared");
            Ok(Run(5).EndsWith(" for 0 s (retry)"), "a new wait starts at 0");
            Us += 9000000; AcWorldReset(); Ok(Run(5).EndsWith(" for 0 s (retry)"), "a world load clears the wait");
            Lot l2 = new Lot { LotId = 0x20, AlarmManager = lm }; Us += 9000000; Ok(AcRunning(l2, V(5)).EndsWith(" for 0 s (retry)") && Run(5).EndsWith(" for 9 s (retry)"), "the wait is per lot");

            Instantiator.kCloudedAlarmCarry = false; Ok(Run(5) == null, "switch off"); Instantiator.kCloudedAlarmCarry = true;
            System.Reflection.FieldInfo f = sAcHandle; sAcHandle = null; Ok(Run(5) == null, "reflection missing"); sAcHandle = f;
            f = sAcShotTimer; sAcShotTimer = null; Ok(Run(5) == null, "shot timer field missing"); sAcShotTimer = f;
            f = sAcShotFn; sAcShotFn = null; Ok(Run(5) == null, "shot function field missing"); sAcShotFn = f;

            Reset(false); p = Put<Plant>(5); q = Put<Plant>(6); s = Put<Sim>(7); lm = L.AlarmManager; lm.mAlarmOneShotList.Add(null);
            Shot(lm, s, Wrap(s.Wave)); Shot(lm, null, Wrap(s.Wave)); Shot(lm, null, Wrap(q.Grow)); Shot(lm, q, null);
            Ok(Run(5, 7) == null, "a Sim or an object outside the page-out does not refuse");
            Shot(lm, s, Wrap(p.Grow)); GameObject on;
            Ok(Run(5, 7) == "a yielding alarm is running Plant.Grow on Plant for 0 s (retry)" && AcRunningCb(L, V(5, 7), out on) == "Plant.Grow" && on == p, "by the callback's object");
            Reset(false); p = Put<Plant>(5); Shot(L.AlarmManager, null, p.Rot); Ok(Run(5) != null && Run(5).Contains(" Plant.Rot on "), "a function that is not a wrapped callback");
            Reset(false); p = Put<Plant>(5); Shot(L.AlarmManager, p, null); Ok(Run(5) != null && Run(5).Contains(" running ? on Plant "), "an owner without a function");
            Reset(false); p = Put<Plant>(5); L.AlarmManager.mAlarmOneShotList.Add(new AlarmManager.AlarmOneShot(null, Wrap(p.Grow))); Ok(Run(5) != null, "a shot without a timer, by its callback");
            Reset(false); p = Put<Plant>(5); Shot(AlarmManager.Global, p, Wrap(p.Grow)); Ok(Run(5) != null, "a one-shot of the Global manager");
            L.AlarmManager.mAlarmOneShotList = null; Ok(Run(5) != null, "a manager without a one-shot list");
            L.AlarmManager = null; Ok(Run(5) != null, "a lot without a manager"); AlarmManager.Global = null; Ok(Run(5) == null, "no managers");
        }

        public static int Main()
        {
            // caught here: an unhandled throw of a mutant would start the Windows error report
            try { RoundTrip(); Times(); Scope(); WhatIsCaptured(); Wide(); Startup(); Lost(); Armed(); Running(); }
            catch (Exception x) { Console.WriteLine("FAIL threw " + x); return 1; }
            return Finish("alarmcarryshell");
        }
    }
}
