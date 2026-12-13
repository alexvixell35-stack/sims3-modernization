using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/clouded-mutations-objtime.md §4: re-cloud alarm carry. GameObject.Dispose clears every timer a lot object holds on its
    // lot's AlarmManager (AlarmManager.OnDispose), and a re-cloud page-in runs only EA's PostLoad (OnLoad, OnStartup), never
    // OnCreation [verified]. So every AlwaysPersisted alarm set outside the startup was lost for good on a re-cloud: plants stop
    // growing (Plant.OnCreation's daily EvaluatePlantGrowth), honey, coop eggs, fruit timeouts, food spoil set at cooking, venue
    // show schedules, junk pile refills (static census v2: 371 sites in 162 classes, 266 under this switch, tools/clouded-mutation-census.ts). A save keeps
    // those alarms; a re-cloud must too.
    //   Page-out (RcOut, before the drop): AcCapture copies each such timer of a paged non-Sim owner (fields only, memory only:
    //   nothing in the save or a sidecar). Page-in (RcFinish, before the catch-up): AcApply puts each back under its own handle
    //   (the object's saved handle field stays valid) with the owner and callback target remapped by object id. A startup that
    //   armed the same callback on the same owner wins. Alarms the catch-up replays get their page-out time left so CxRecloud
    //   replays them from the page-out moment; the rest keep their own time (a past one fires once at the next simulate, EA's own
    //   late fire).
    //   Switch kCloudedAlarmCarry (default off; needs cloudedborn; only reached through the re-cloud path).
    //   Sibling switch kCloudedAlarmCarryAll (default off; needs kCloudedAlarmCarry; §4.2): also AlarmManager.Global (Dispose clears
    //   only the owner's lot manager, so a lot object's Global timer stayed with a dead owner and EA dropped it at its fire), owner-less
    //   timers whose callback anchor is a paged object, DeleteOnReset alarms (a save keeps them: Timer.Persisted), and callbacks on
    //   a component (found again by type) or a closure / helper class (object fields remapped by id). Global and owner-less stale timers are removed
    //   at capture so they never fire beside the restored one. Helpers holding a Sim or an interaction stay target-skip (Sim target).
    // Household / selected / unknown: the active household's lot and an unknown scope capture nothing (re-cloud already refuses
    // them); Sim owners and Sim targets are never captured. Counters 6085-6089 (docs/registry.md fixes-6085).
    public static partial class Fixes
    {
        const int kAcCaptured = 6085, kAcRestored = 6086, kAcStartup = 6087, kAcOwnerGone = 6088, kAcTargetSkip = 6089;

        sealed class AcRec
        {
            public ulong Owner, Target; public int TargetKind; public MethodInfo Method; public Delegate Static;
            public long Ticks; public float RepeatLength; public byte Data; public object Handle; public string Key;
            public bool Global, NoOwner; public Type Component; public object Closure; public List<FieldInfo> RemapF; public List<ulong> RemapId;
        }

        static readonly Dictionary<ulong, List<AcRec>> sAcCarry = new Dictionary<ulong, List<AcRec>>();
        static MethodInfo sAcAdd, sAcClone; static FieldInfo sAcIndex, sAcHandle, sAcComps;

        static bool AcOn() { return Instantiator.kCloudedAlarmCarry && ShortcutOn("cloudedborn"); }
        static bool AcAll() { return AcOn() && Instantiator.kCloudedAlarmCarryAll; }

        static string sAcLast = "clouded-alarmcarry: none";   // harness op catchupcarry: the last page-in line
        static void AcWorldReset() { sAcCarry.Clear(); sAcLast = "clouded-alarmcarry: none"; }

        static bool AcReflect()
        {
            if (!CxReflect()) return false;
            if (sAcAdd != null) return sAcIndex != null && sAcHandle != null;
            Type tt = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
            sAcAdd = typeof(AlarmManager).GetMethod("InternalAddAlarm", kInstAll);
            sAcIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kInstAll);
            sAcHandle = tt == null ? null : tt.GetField("Handle");
            sAcClone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
            sAcComps = typeof(GameObject).GetField("mObjComponents", kInstAll);
            return sAcAdd != null && sAcIndex != null && sAcHandle != null;
        }

        static bool AcAllReflect() { return sAcClone != null && sAcComps != null; }

        // a helper target: a closure (compiler-generated display class) or a functor / helper class (e.g. CarNpcManager's car helpers);
        // never an object, a component, an interaction or a delegate (their fields are checked one by one in AcClosure)
        static bool AcClosureType(Type t)
        {
            return t != null && t.IsClass && t != typeof(string) && !typeof(GameObject).IsAssignableFrom(t) && !typeof(ObjectComponent).IsAssignableFrom(t)
                && !typeof(InteractionInstance).IsAssignableFrom(t) && !typeof(Delegate).IsAssignableFrom(t);
        }

        // the object a callback acts on: its target object, a component's owner, or a closure's first object field
        static GameObject AcAnchor(object target)
        {
            GameObject g = target as GameObject;
            if (g != null) return g;
            ObjectComponent oc = target as ObjectComponent;
            if (oc != null) return oc.Owner;
            if (target == null || !AcClosureType(target.GetType())) return null;
            foreach (FieldInfo f in target.GetType().GetFields(kInstAll)) { g = f.GetValue(target) as GameObject; if (g != null) return g; }
            return null;
        }

        // a closure's fields: all copy or remap, else null (the alarm stays target-skip)
        static bool AcClosure(object c, AcRec r)
        {
            r.RemapF = new List<FieldInfo>(); r.RemapId = new List<ulong>();
            foreach (FieldInfo f in c.GetType().GetFields(kInstAll))
            {
                object v = f.GetValue(c);
                GameObject g = v as GameObject;
                int k = CloudedAlarmCarryCore.ClosureField(v == null, v != null && (v is string || v.GetType().IsValueType), g != null, g is Sim);
                if (k == CloudedAlarmCarryCore.kFieldReject) return false;
                if (k == CloudedAlarmCarryCore.kFieldRemap) { r.RemapF.Add(f); r.RemapId.Add(g.ObjectId.Value); }
            }
            r.Closure = c;
            return true;
        }

        static object AcComponent(GameObject g, Type t)
        {
            IList l = g == null ? null : sAcComps.GetValue(g) as IList;
            if (l != null) foreach (object o in l) if (o != null && o.GetType() == t) return o;
            return null;
        }

        static bool AcPaged(GameObject g, Dictionary<ulong, bool> paged) { return g != null && paged.ContainsKey(g.ObjectId.Value); }

        // one manager's timers that belong to the paged set; Global / owner-less ones are removed from mgr after the walk
        static int AcScan(AlarmManager mgr, bool global, bool all, Dictionary<ulong, bool> paged, List<AcRec> l, ref int removed, ref int left)
        {
            List<object> stale = new List<object>();
            IDictionary timers = mgr == null ? null : sCxTimers.GetValue(mgr) as IDictionary;
            int seen = 0;
            if (timers == null) return 0;
            foreach (DictionaryEntry e in timers)
            {
                IList ts = e.Value as IList;
                if (ts == null) continue;
                foreach (object t in ts)
                {
                    seen++;
                    object ownerRaw = sCxOwner.GetValue(t);
                    GameObject owner = ownerRaw as GameObject;
                    byte data = (byte)sCxData.GetValue(t);
                    bool cleared = (data & 0x20) != 0, yield = (data & 0x40) != 0;
                    int type = (data & 0x18) >> 3;
                    Delegate cb = sCxCb.GetValue(t) as Delegate;
                    if (all)
                    {
                        GameObject anchor = ownerRaw == null && cb != null ? AcAnchor(cb.Target) : null;
                        bool mine = CloudedAlarmCarryCore.Mine(ownerRaw == null, AcPaged(owner, paged), (ownerRaw != null && !(ownerRaw is GameObject)) || owner is Sim, AcPaged(anchor, paged), anchor is Sim);
                        if (!CloudedAlarmCarryCore.CaptureAll(true, cleared, mine, type, yield)) continue;
                    }
                    else if (global || !CloudedAlarmCarryCore.Capture(true, cleared, AcPaged(owner, paged), owner is Sim, type, yield)) continue;
                    if (cb == null || cb.Method == null) continue;
                    GameObject tg = cb.Target as GameObject;
                    ObjectComponent oc = cb.Target as ObjectComponent;
                    AcRec r = new AcRec();
                    bool closureOk = all && tg == null && oc == null && cb.Target != null && AcClosureType(cb.Target.GetType()) && AcClosure(cb.Target, r);
                    int kind = all
                        ? CloudedAlarmCarryCore.TargetAll(cb.Target == null, owner != null && cb.Target == (object)owner, tg != null, tg is Sim, oc != null && oc.Owner != null && !(oc.Owner is Sim), closureOk)
                        : CloudedAlarmCarryCore.Target(cb.Target == null, cb.Target == (object)owner, tg != null, tg is Sim);
                    // a Global / owner-less timer EA would still fire (its target is not the dead object): leave it to EA
                    if (kind == CloudedAlarmCarryCore.kTargetOther && CloudedAlarmCarryCore.RemoveStale(global, ownerRaw == null)) { left++; continue; }
                    r.Global = global; r.NoOwner = ownerRaw == null;
                    r.Owner = owner != null ? owner.ObjectId.Value : 0; r.TargetKind = kind;
                    r.Target = tg != null ? tg.ObjectId.Value : kind == CloudedAlarmCarryCore.kTargetComponent ? oc.Owner.ObjectId.Value : 0;
                    if (kind == CloudedAlarmCarryCore.kTargetComponent) r.Component = oc.GetType();
                    r.Method = cb.Method as MethodInfo; r.Static = cb.Target == null ? cb : null;
                    r.Ticks = ((DateAndTime)sCxTicks.GetValue(t)).Ticks; r.RepeatLength = (float)sCxRepLen.GetValue(t);
                    r.Data = (byte)(data & ~0x20); r.Handle = sAcHandle.GetValue(t);
                    r.Key = (cb.Method.DeclaringType != null ? cb.Method.DeclaringType.Name : "?") + "." + cb.Method.Name;
                    l.Add(r);
                    if (CloudedAlarmCarryCore.RemoveStale(global, ownerRaw == null)) stale.Add(t);
                }
            }
            // EA's RemoveAlarm, compiled (InternalRemoveAlarm is swapped by AlarmKillLog: a reflected Invoke would throw); a Global
            // handle names one timer, and the cleared timer is skipped by Simulate
            foreach (object t in stale) mgr.RemoveAlarm((AlarmHandle)sAcHandle.GetValue(t));
            removed += stale.Count;
            return seen;
        }

        static bool AcScopeOk(Lot lot)
        {
            return lot != null && Household.ActiveHousehold != null && (lot.Household == null || lot.Household != Household.ActiveHousehold);
        }

        // RcOut, after the page set is fixed and before the first Destroy (the timers are cleared by the drop)
        static void AcCapture(Lot lot, ulong id, List<ulong> vector)
        {
            sAcCarry.Remove(id);
            if (!AcOn()) return;
            if (!AcScopeOk(lot)) { DiagLine("clouded-alarmcarry: out lot=0x" + id.ToString("X16") + " captured=0 scope=" + (Household.ActiveHousehold == null ? "unknown" : "household")); return; }
            if (lot.AlarmManager == null || !AcReflect()) { DiagLine("clouded-alarmcarry: out lot=0x" + id.ToString("X16") + " captured=0 reflect-failed"); return; }
            Dictionary<ulong, bool> paged = new Dictionary<ulong, bool>();
            foreach (ulong o in vector) paged[o] = true;
            bool all = AcAll() && AcAllReflect();
            List<AcRec> l = new List<AcRec>();
            int removed = 0, left = 0;
            int seen = AcScan(lot.AlarmManager, false, all, paged, l, ref removed, ref left);
            int lotN = l.Count;
            if (all && AlarmManager.Global != null) seen += AcScan(AlarmManager.Global, true, true, paged, l, ref removed, ref left);
            if (l.Count > 0) sAcCarry[id] = l;
            PatchCounters()[kAcCaptured] += l.Count;
            DiagLine("clouded-alarmcarry: out lot=0x" + id.ToString("X16") + " timers=" + seen + " captured=" + l.Count + (all ? " global=" + (l.Count - lotN) + " stale-removed=" + removed + " left=" + left : ""));
        }

        static bool AcArmed(AlarmManager mgr, GameObject owner, MethodBase m)
        {
            IDictionary idx = sAcIndex.GetValue(mgr) as IDictionary, timers = sCxTimers.GetValue(mgr) as IDictionary;
            IList hs = idx != null && idx.Contains(owner) ? idx[owner] as IList : null;
            if (hs == null || timers == null) return false;
            foreach (object h in hs)
            {
                IList ts = timers.Contains(h) ? timers[h] as IList : null;
                if (ts == null) continue;
                foreach (object t in ts)
                {
                    Delegate cb = sCxCb.GetValue(t) as Delegate;
                    if (cb != null && cb.Method == m && ((byte)sCxData.GetValue(t) & 0x20) == 0) return true;
                }
            }
            return false;
        }

        // owner-less: the same callback on the same target already armed (a startup re-arm)
        static bool AcArmedTarget(AlarmManager mgr, object target, MethodBase m)
        {
            IDictionary timers = sCxTimers.GetValue(mgr) as IDictionary;
            if (timers == null) return false;
            foreach (DictionaryEntry e in timers)
            {
                IList ts = e.Value as IList;
                if (ts != null) foreach (object t in ts)
                {
                    Delegate cb = sCxCb.GetValue(t) as Delegate;
                    if (cb != null && cb.Method == m && cb.Target == target && ((byte)sCxData.GetValue(t) & 0x20) == 0) return true;
                }
            }
            return false;
        }

        // the callback target at page-in, or null when it did not come back
        static object AcTarget(AcRec r, GameObject owner)
        {
            if (r.TargetKind == CloudedAlarmCarryCore.kTargetOwner) return r.Static != null ? null : (object)owner;
            if (r.TargetKind == CloudedAlarmCarryCore.kTargetObject) return RcObj(r.Target);
            if (r.TargetKind == CloudedAlarmCarryCore.kTargetComponent) return AcComponent(RcObj(r.Target), r.Component);
            if (r.TargetKind != CloudedAlarmCarryCore.kTargetClosure) return null;
            object c = sAcClone.Invoke(r.Closure, null);
            for (int i = 0; i < r.RemapF.Count; i++)
            {
                GameObject g = RcObj(r.RemapId[i]);
                if (g == null) return null;
                r.RemapF[i].SetValue(c, g);
            }
            return c;
        }

        // RcFinish, after the reattach and the census, before CxRecloud
        static void AcApply(Lot lot, ulong id, long outT)
        {
            List<AcRec> l;
            if (!sAcCarry.TryGetValue(id, out l)) return;
            sAcCarry.Remove(id);
            if (!AcOn() || !AcScopeOk(lot) || lot.AlarmManager == null || !AcReflect()) { DiagLine("clouded-alarmcarry: in lot=0x" + id.ToString("X16") + " captured=" + l.Count + " restored=0 off-or-scope"); return; }
            AlarmManager mgr = lot.AlarmManager;
            Type tt = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
            int[] c = PatchCounters();
            int restored = 0, startup = 0, gone = 0, tskip = 0, replayed = 0, threw = 0, glob = 0, wide = 0;
            long now = SimClock.CurrentTicks;
            Dictionary<string, int> mech = new Dictionary<string, int>();
            foreach (AcRec r in l)
            {
                GameObject owner = r.NoOwner ? null : RcObj(r.Owner);
                bool ownerBack = r.NoOwner || owner != null;
                AlarmManager m = r.Global ? AlarmManager.Global : mgr;
                object target = null;
                if (ownerBack && r.Method != null && m != null) { try { target = AcTarget(r, owner); } catch (Exception) { target = null; } }
                bool targetBack = r.Static != null || target != null;
                bool armed = ownerBack && targetBack && (owner != null ? AcArmed(m, owner, r.Method) : AcArmedTarget(m, target, r.Method));
                int d = CloudedAlarmCarryCore.Decide(ownerBack, targetBack, armed);
                if (d == CloudedAlarmCarryCore.kSkipOwnerGone) { gone++; continue; }
                if (d == CloudedAlarmCarryCore.kSkipTarget) { tskip++; continue; }
                if (d == CloudedAlarmCarryCore.kSkipStartup) { startup++; continue; }
                try
                {
                    Delegate cb = r.Static ?? Bind(typeof(AlarmTimerCallback), target, r.Method);
                    bool rep = !r.Global && owner != null && CxOn() && (CxAllowed(cb) != null || ApOnce(cb, owner, lot));   // CxRun reads the lot manager only
                    if (rep) replayed++;
                    object t = Activator.CreateInstance(tt, true);
                    sCxTicks.SetValue(t, new DateAndTime(CloudedAlarmCarryCore.At(r.Ticks, now, outT, rep)));
                    sCxCb.SetValue(t, cb); sCxRepLen.SetValue(t, r.RepeatLength); sCxOwner.SetValue(t, owner);
                    sCxData.SetValue(t, r.Data); sAcHandle.SetValue(t, r.Handle);
                    sAcAdd.Invoke(m, new object[] { t });
                    restored++;
                    if (r.Global) glob++;
                    if (r.NoOwner || r.TargetKind >= CloudedAlarmCarryCore.kTargetClosure || ((r.Data & 0x18) >> 3) == CloudedAlarmCarryCore.kDeleteOnReset) wide++;
                    int n; mech.TryGetValue(r.Key, out n); mech[r.Key] = n + 1;
                }
                catch (Exception) { threw++; }
            }
            c[kAcRestored] += restored; c[kAcStartup] += startup; c[kAcOwnerGone] += gone; c[kAcTargetSkip] += tskip + threw;
            List<string> ms = new List<string>();
            foreach (KeyValuePair<string, int> kv in mech) ms.Add(kv.Key + ":" + kv.Value);
            ms.Sort(StringComparer.Ordinal);
            sAcLast = "clouded-alarmcarry: in lot=0x" + id.ToString("X16") + " captured=" + l.Count + " restored=" + restored + " startup=" + startup
                + " owner-gone=" + gone + " target-skip=" + tskip + " replayed=" + replayed + (threw > 0 ? " threw=" + threw : "") + (glob + wide > 0 ? " global=" + glob + " wide=" + wide : "")
                + " mechanisms=" + (ms.Count > 0 ? string.Join(",", ms.ToArray()) : "none");
            DiagLine(sAcLast);
        }
    }
}
