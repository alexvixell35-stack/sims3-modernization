using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // outfitwaitsaved (issue #40; runs in errortrapsims' hourly alarm, own switch; not save data): the outfit-wait hook (and
    // its stale-wait checks, outfitwaitpoll [933]) only sees waits that began through the hook. A MagicMirror MagicalMakeover.ChangeOutfitCB alarm
    // (AlarmOneShot, ShouldSaveStack) that was saved inside EA's Wait loop resumes at load in EA's original Wait, so the hook
    // never runs for it, and its frames keep the makeover's actor alive for the session and in every later save. al358
    // window 3 (3 trips, the save's own stacks): 5 to 8 of 30 sampled dead Sims were held by yielded frames
    // AlarmOneShot.Simulate > Function.Invoke > AlarmTimerCallback.Invoke > ChangeOutfitCB > SwitchOutfitHelper.ChangeOutfit >
    // Wait, with MagicalMakeover.mInstanceActor = the dead Sim. The pass destroys such a task when the interaction's actor is
    // gone (destroyed, or its description names another Sim object), as NRaas ErrorTrap does at load for a OneShotFunction
    // whose target object is destroyed. The Sim it would dress is gone, so no outfit change is lost. Household rule: tasks
    // of household, selected or unknown-scope owners stay (GoneOwnerHh, DeadSimHolders.cs); no active household, nothing
    // runs. [2083] tasks ended, [936] kept by the rule.
    //
    // outfitwaitsavedcache (docs/358 §17, default off): the pass walked the whole script-object table every sim hour
    // (12 ms of the hourly sweep's 26 ms, docs/617 §9). [verified, decompiled] An AlarmOneShot is only made by
    // AlarmManager.InvokeYieldingAlarm, which adds it to that manager's mAlarmOneShotList, and it leaves the list only
    // when it ends or is destroyed; the list is not saved, so a task resumed from a save is in no list. A manager is
    // only made by a Lot. With the switch on the table is walked once per world load (the saved tasks: their ids are
    // kept, and dropped when the task ends), and a later pass looks only at those ids and at the lists of
    // AlarmManager.Global and of every lot. Each id is looked up in the table again and judged by the old rule, so the
    // same tasks end. outfitwaitsavedcacheverify (off, docs/358 §17.8): the cached pass also walks the table. The
    // AlarmOneShot tasks its set does not hold are counted as information only: a destroy is deferred to the next script
    // tick (HourlyCore.MissedIds), so a task that ended in this tick is still in the table and already off its list.
    // The full rule then judges those tasks too, so with verify on the pass ends what the walk would end. Two counts
    // must stay 0 and make the next pass walk: tasks the full rule ends that the cached pass did not, and tasks outside
    // the set on two passes in a row (live, not ended). Counters: [6200] cached passes, [6201] walks with the cache
    // on, [6202] tasks seen by verify walks, [6203] of those not in the cached set (information), [6210] ended by the
    // full rule only (must stay 0), [6211] outside the set two passes in a row (must stay 0).
    public static partial class Fixes
    {
        const int kOwcCached = 6200, kOwcWalks = 6201, kOwcVerifySeen = 6202, kOwcVerifyMissed = 6203, kOwcVerifyEndMissed = 6210, kOwcVerifyStale = 6211;
        static FieldInfo sOwObjHash, sOwOsfFunction, sOwcList;  // sOwcList: AlarmManager.mAlarmOneShotList
        static bool sOwSavedTried, sOwSavedThrew;
        static int sOwSavedLines, sOwcVerifyLines, sOwcFaultLines;
        static List<ulong> sOwcMissedPrev = new List<ulong>();  // verify: the ids outside the set on the pass before
        static readonly List<ulong> sOwcSaved = new List<ulong>();  // AlarmOneShot ids of this load's walk
        static bool sOwcWalked;  // false again at each world load (StartErrorTrapSims)
        const string kMakeoverType = "Sims3.Gameplay.Objects.Decorations.MagicMirror+MagicalMakeover";

        static void OutfitWaitSavedPass()
        {
            try
            {
                if (!ShortcutOn("outfitwaitsaved")) return;
                if (!sOwSavedTried)
                {
                    sOwSavedTried = true;
                    Type sim = Type.GetType("ScriptCore.Simulator, ScriptCore");
                    sOwObjHash = sim != null ? sim.GetField("mObjHash", BindingFlags.NonPublic | BindingFlags.Static) : null;
                    sOwOsfFunction = typeof(OneShotFunction).GetField("mFunction", kInstAll);
                    if (sOwOsfFunction == null || sAlarmOneShot == null) sOwObjHash = null;
                    FieldInfo l = typeof(Sims3.Gameplay.Utilities.AlarmManager).GetField("mAlarmOneShotList", kInstAll);
                    sOwcList = l != null && typeof(IList).IsAssignableFrom(l.FieldType) ? l : null;  // not found: the cached pass walks as before
                    AppliedLog().Add("outfitwaitsaved: " + (sOwObjHash != null ? "ok" : "ScriptCore.Simulator or OneShotFunction differs from the known build, off"));
                }
                if (sOwObjHash == null) return;
                IDictionary tasks = sOwObjHash.GetValue(null) as IDictionary;
                if (tasks == null) return;
                // household rule (CLAUDE.md): no active household = unknown scope for every Sim, so the pass waits
                Sims3.Gameplay.CAS.Household hh = Sims3.Gameplay.CAS.Household.ActiveHousehold;
                if (hh == null) return;
                Sims3.Gameplay.Interfaces.IActor sel = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
                List<ulong> end = new List<ulong>();
                List<string> who = new List<string>();
                bool cache = ShortcutOn("outfitwaitsavedcache");
                if (HourlyCore.Walk(cache, sOwcWalked, sOwcList != null))
                {
                    if (cache) { sOwcSaved.Clear(); sOwcMissedPrev.Clear(); }
                    foreach (DictionaryEntry kv in tasks)
                    {
                        object t = OwTask(kv.Value);
                        if (t == null) continue;
                        if (cache) sOwcSaved.Add((ulong)kv.Key);
                        OwSavedOne((ulong)kv.Key, t, hh, sel, end, who);
                    }
                    if (cache) { sOwcWalked = true; PatchCounters()[kOwcWalks]++; }
                }
                else
                {
                    List<ulong> ids = OwcCandidates(tasks);
                    foreach (ulong id in ids) OwSavedOne(id, OwTask(OwEntry(tasks, id)), hh, sel, end, who);
                    if (ShortcutOn("outfitwaitsavedcacheverify")) OwcVerify(tasks, ids, hh, sel, end, who);
                    PatchCounters()[kOwcCached]++;
                }
                for (int i = 0; i < end.Count; i++)
                {
                    Simulator.DestroyObject(new ObjectGuid(end[i]));
                    PatchCounters()[2083]++;
                    if (sOwSavedLines++ < 10) ShortcutLog("outfitwaitsaved: saved makeover wait for gone Sim " + who[i] + " ended (task 0x" + end[i].ToString("X") + ")");
                }
            }
            catch (Exception e)
            {
                PassThrewOnce(ref sOwSavedThrew, "outfitwaitsaved", e);
            }
        }

        static object OwEntry(IDictionary tasks, ulong id) { return tasks.Contains(id) ? tasks[id] : null; }

        // The AlarmOneShot behind an entry of the script-object table, else null.
        static object OwTask(object t)
        {
            IScriptProxy p = t as IScriptProxy;  // the hash holds the task or its proxy
            if (p != null) t = p.Target;
            return t != null && sAlarmOneShot.IsInstanceOfType(t) ? t : null;
        }

        // The pass's rule for one AlarmOneShot of the table: a makeover's alarm whose actor is gone ends (household rule first).
        static void OwSavedOne(ulong id, object t, Sims3.Gameplay.CAS.Household hh, Sims3.Gameplay.Interfaces.IActor sel, List<ulong> end, List<string> who)
        {
            if (t == null) return;
            Delegate f = sOwOsfFunction.GetValue(t) as Delegate;   // Function: AlarmTimerCallback.Invoke
            Delegate cb = f != null ? f.Target as Delegate : null; // AlarmTimerCallback: ChangeOutfitCB
            InteractionInstance mm = cb != null ? cb.Target as InteractionInstance : null;
            if (mm == null || mm.GetType().FullName != kMakeoverType) return;
            Sim actor = mm.InstanceActor as Sim;
            if (actor == null || !EtSimGone(actor)) return;
            if (GoneOwnerHh(actor, hh, sel)) { PatchCounters()[936]++; return; }
            end.Add(id);
            who.Add(actor.SimDescription != null ? actor.SimDescription.FullName : "?");
        }

        // outfitwaitsavedcache: the ids of the table's AlarmOneShot tasks without a walk: this load's walked ids that are
        // still one, and the tasks in the managers' lists (an ended or destroyed one is no longer in the table).
        static List<ulong> OwcCandidates(IDictionary tasks)
        {
            List<ulong> ids = new List<ulong>();
            Dictionary<ulong, bool> have = new Dictionary<ulong, bool>();
            for (int i = sOwcSaved.Count - 1; i >= 0; i--)
            {
                ulong id = sOwcSaved[i];
                if (OwTask(OwEntry(tasks, id)) == null) sOwcSaved.RemoveAt(i);
                else if (!have.ContainsKey(id)) { have[id] = true; ids.Add(id); }
            }
            OwcAddList(Sims3.Gameplay.Utilities.AlarmManager.Global, tasks, have, ids);
            foreach (Sims3.Gameplay.Core.Lot lot in Sims3.Gameplay.Core.LotManager.AllLots)
                if (lot != null) OwcAddList(lot.AlarmManager, tasks, have, ids);
            return ids;
        }

        static void OwcAddList(Sims3.Gameplay.Utilities.AlarmManager am, IDictionary tasks, Dictionary<ulong, bool> have, List<ulong> ids)
        {
            IList l = am == null ? null : sOwcList.GetValue(am) as IList;
            if (l == null) return;
            for (int i = 0; i < l.Count; i++)
            {
                Sims3.Gameplay.Abstracts.ScriptObject so = l[i] as Sims3.Gameplay.Abstracts.ScriptObject;
                if (so == null || so.Proxy == null) continue;  // destroyed from outside: EA leaves it in the list
                ulong id = so.Proxy.ObjectId.Value;
                if (have.ContainsKey(id) || !ReferenceEquals(OwTask(OwEntry(tasks, id)), so)) continue;
                have[id] = true;
                ids.Add(id);
            }
        }

        // outfitwaitsavedcacheverify (HourlyCore.MissedIds has the proof): the rule also judges the tasks outside the
        // cached set, so `end` is what the full walk would end.
        static void OwcVerify(IDictionary tasks, List<ulong> ids, Sims3.Gameplay.CAS.Household hh, Sims3.Gameplay.Interfaces.IActor sel, List<ulong> end, List<string> who)
        {
            List<ulong> walk = new List<ulong>();
            foreach (DictionaryEntry kv in tasks) if (OwTask(kv.Value) != null) walk.Add((ulong)kv.Key);
            List<ulong> missed = HourlyCore.MissedIds(walk, ids);
            int stale = HourlyCore.Stale(sOwcMissedPrev, missed);
            int before = end.Count;
            foreach (ulong id in missed) OwSavedOne(id, OwTask(OwEntry(tasks, id)), hh, sel, end, who);
            int endMissed = end.Count - before;
            sOwcMissedPrev = missed;
            int[] c = PatchCounters();
            c[kOwcVerifySeen] += walk.Count;
            c[kOwcVerifyMissed] += missed.Count;
            c[kOwcVerifyEndMissed] += endMissed;
            c[kOwcVerifyStale] += stale;
            bool fault = HourlyCore.VerifyFault(endMissed, stale);
            if (fault) sOwcWalked = false;  // the next pass walks again
            if (missed.Count == 0 || (fault ? sOwcFaultLines++ : sOwcVerifyLines++) >= 5) return;
            string l = "outfitwaitsavedcache: verify" + (fault ? " FAULT" : "") + ": " + missed.Count + " of " + walk.Count + " AlarmOneShot tasks not in the cached set of " + ids.Count
                + ", full rule ends " + endMissed + " of them, " + stale + " missed on the pass before too;";
            for (int i = 0; i < missed.Count && i < 4; i++) l += " " + OwCallback(OwTask(OwEntry(tasks, missed[i])));
            ShortcutLog(l);
            HcLine(l);  // ShortcutLog is a 40-line ring in memory: the first version's lines never reached ts3native.log
        }

        // The alarm callback of a task as Type.Method (code names only), for the verify line.
        static string OwCallback(object t)
        {
            Delegate f = t != null ? sOwOsfFunction.GetValue(t) as Delegate : null;
            Delegate cb = f != null ? f.Target as Delegate : null;
            return cb != null && cb.Method != null && cb.Method.DeclaringType != null ? cb.Method.DeclaringType.Name + "." + cb.Method.Name : "?";
        }

        // world load (StartErrorTrapSims): the next cached pass walks the table for the tasks the save brought
        static void OwcWorldLoad() { sOwcWalked = false; sOwcSaved.Clear(); sOwcMissedPrev.Clear(); }
    }
}
