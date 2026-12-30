using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/1001 [Clouded] CarrySave (kCloudedCarrySave, shortcut cloudedcarrysave): at a game save a save-load deferred lot whose
    // record native can carry stays out (no page-in); its next defer row keeps its T0. Rules in CloudedCarryCore.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, long> sCarry = new Dictionary<ulong, long>();   // carried in this save: lot -> its T0
        static readonly Dictionary<ulong, int> sCarryTries = new Dictionary<ulong, int>();   // fallback page-ins tried in this save

        static bool sCarryRedo { get { return SaveRun.Cur.sCarryRedo; } set { SaveRun.Cur.sCarryRedo = value; } }   // the second write of a failed save runs: nothing is carried

        // docs/1001 §10: did OUR carry write break in this save? native op 18 (g_clCarryBroken): 1 yes, 0 no. An older native answers
        // -1 (unknown op), so does a throw or a native without carry: the save barrier never redoes then (fail safe).
        static int CarryBroke() { try { return CslNative() && CloudedIc.Version() >= CloudedCarryCore.kIcVersion ? CloudedIc.Carry(CloudedCarryCore.kBrokeOp, 0, 0) : -1; } catch (Exception) { return -1; } }

        // a failed save with carried lots that native does not report as our break: not written again (EA's error, the old save
        // and .backup stay). Counted (name carryRedoRefused, no slot yet: CloudedCarryCore.kSlotRedoRefused) and one line per save.
        static int sCarryRedoRefused;   // this session, printed on the line until the counter has a slot
        static void CarryRedoRefuse(uint r, int carried, int broke)
        {
            sCarryRedoRefused++;
            int slot = CloudedCarryCore.kSlotRedoRefused;   // a variable: no constant -1 index in the build
            if (CloudedCarryCore.SlotReal(slot)) PatchCounters()[slot]++;
            string l = CloudedCarryCore.RedoRefusedLine(r, carried, broke, sCarryRedoRefused);
            ShortcutLog(l); DiagLine(l);
        }
        static bool CarryOn() { return !sCarryRedo && !SaveGate.Shared() && Instantiator.kCloudedCarrySave && ShortcutOn("cloudedcarrysave") && CslNative() && CloudedCarryCore.IcOk(CloudedIc.Version()); }

        // household home or property (bought while the lot was out), a household / selected Sim or a household-owned object on the lot,
        // or unknown scope (no active household): never carried. A save change: HouseholdToo never lifts it, so not HouseholdExempt.
        static bool CarryExempt(Lot lot)
        {
            try
            {
                Household hh = Household.ActiveHousehold;
                if (lot == null || hh == null || lot.Household == hh || hh.LotHome == lot) return true;
                foreach (Sim s in lot.GetObjects<Sim>()) if (IsPlayerSim(s)) return true;
                if (HhDeedHolds(hh, lot.LotId)) return true;
                return CldHeld(lot, hh) != CloudedCore.kNo;
            }
            catch (Exception) { return true; }
        }

        // a live object on a deferred lot: something reached it while held, its carried bytes would drop it
        static bool CarryTouched(Lot lot)
        {
            try { return lot.GetObjects<GameObject>().Length > 0; } catch (Exception) { return true; }
        }

        // ---- docs/1001 §7 item 2: re-emit of a carried lot's held objects inside EA's script save session ----
        static FieldInfo sCarryWriterF, sCarryGroupEvF, sCarryInstF, sCarryEntriesF;
        static MethodInfo sCarryPreSave;
        static bool sCarryBound;

        // the writer field, the group pre-save and the emitter handle for native (op 6: MonoMethod*, its name is checked natively)
        static bool CarryBind()
        {
            if (sCarryBound) return true;
            Type lsm = typeof(ScriptCore.PersistWriter).Assembly.GetType("ScriptCore.LoadSaveManager");
            Type grp = typeof(ScriptCore.PersistWriter).Assembly.GetType("ScriptCore.ScriptObjectGroup");
            if (lsm == null || grp == null) return false;
            sCarryWriterF = lsm.GetField("mObjectGroupWriter", BindingFlags.NonPublic | BindingFlags.Static);
            sCarryInstF = lsm.GetField("sInstance", BindingFlags.NonPublic | BindingFlags.Static);
            sCarryGroupEvF = lsm.GetField("ObjectGroupSaving", BindingFlags.NonPublic | BindingFlags.Instance);
            sCarryPreSave = grp.GetMethod("PreSave", BindingFlags.Public | BindingFlags.Instance);
            sCarryEntriesF = typeof(ScriptCore.TaskStateCollection).GetField("mSavedTaskContexts", BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo emit = typeof(Fixes).GetMethod("CarryEmit15", BindingFlags.NonPublic | BindingFlags.Static);
            if (sCarryWriterF == null || sCarryInstF == null || sCarryPreSave == null || emit == null || sCslTasksF == null || sCarryEntriesF == null) return false;
            long h = emit.MethodHandle.Value.ToInt64();
            sCarryBound = CloudedIc.Carry(6, (uint)h, (uint)(h >> 32)) > 0;
            return sCarryBound;
        }

        // before the pick: why the current lot's record (native op 0 set it) cannot be carried, 0 = it can
        static Array CarryEntries() { return sCslTasks is ScriptCore.TaskStateCollection ? sCarryEntriesF.GetValue(sCslTasks) as Array : null; }
        static int CarryAt(int what, int i) { return what == CloudedCarryCore.kAtGroup ? CloudedIc.Carry(7, 0, 1) : CloudedIc.Carry(what, (uint)i, 0); }
        static int CarryHeldAs(int old, out string cls)
        {
            object o = sCslHeld.ContainsKey(old) ? CslAt(old) : null;
            cls = o == null ? null : o.GetType().FullName;
            return o == null ? CloudedCarryCore.kNotHeld : o is Sim ? CloudedCarryCore.kHeldSim : CloudedCarryCore.kHeld;
        }
        static int CarryRecord()
        {
            return CloudedCarryCore.Record(delegate(int k) { return CslAt(k) is IScriptObjectGroup; }, CarryAt, CarryHeldAs, CarryEntries());
        }

        // a live object that is not asleep: the save's task entry of its id reads "not sleeping", which every carried object points at.
        // Never a held object's id: it has no task, EA saves that as failed and resets the object on load (docs/51 V-827-12).
        static ulong sCarryAwake;         // of this save (checked again before use), 0 = none
        static object sCarryStackOf;      // the save's task collection that holds sCarryStack
        static int sCarryStack;

        static bool CarryAwake(ulong id)
        {
            GameObject o = GameObject.GetObject(new ObjectGuid(id));
            ScriptCore.TaskContext c = new ScriptCore.TaskContext();
            bool dead = o == null || o.HasBeenDestroyed || o.Proxy == null;
            bool read = !dead && !(o is Sim) && ScriptCore.TaskControl.GetTaskContext(id, false, out c);
            if (read && c.mNativeYieldCall != 0) using (new ScriptCore.NativeYieldingCall(c.mNativeYieldCall)) { }   // as EA's WriteTask
            return CloudedCarryCore.AwakeOk(dead, o is Sim, read, c.mFrames != null);
        }

        static ulong CarryFindAwake()
        {
            if (sCarryAwake != 0 && CarryAwake(sCarryAwake)) return sCarryAwake;
            sCarryAwake = 0;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                if (o != null && CarryAwake(o.ObjectId.Value)) return sCarryAwake = o.ObjectId.Value;
            return 0;
        }

        // the shared entry's index in this save's collection (one per save), -1 = none
        static int CarryStackEntry()
        {
            ScriptCore.TaskStateCollection tc = sCslTasksF.GetValue(null) as ScriptCore.TaskStateCollection;
            if (tc == null) return -1;
            if (ReferenceEquals(tc, sCarryStackOf)) return sCarryStack;
            ulong id = CarryFindAwake();
            if (id == 0) return -1;
            sCarryStack = tc.AddTaskState(id);
            sCarryStackOf = tc;
            return sCarryStack;
        }

        // its name is the handshake: native ic 15 takes only a method of this name (op 6), so an older ts3fixes never carries
        // native, from the 0xAB4A06 thunk (sim thread, between BeginSaveObjects and EndSaveObjects): group then objects through
        // EA's writer (as SaveObjectGroup / SaveObject do), new indexes back by op 8. 1 = all mapped, else 0 (native logs, counts).
        static int CarryEmit15(int lo, int hi)
        {
            try
            {
                ScriptCore.PersistWriter w = sCarryWriterF.GetValue(null) as ScriptCore.PersistWriter;
                if (w == null) return 0;
                int stack = CarryStackEntry();
                if (stack < 0 || CloudedIc.Carry(8, 0x7FFFFFFE, (uint)stack) <= 0) return 0;   // i = 0x7FFFFFFE: the shared entry
                int og = CloudedIc.Carry(7, 0, 1);
                object g = og >= 0 ? CslAt(og) : null;
                if (g == null) return 0;
                w.AddGroup(g);
                object inst = sCarryInstF.GetValue(null);
                Delegate ev = inst != null && sCarryGroupEvF != null ? sCarryGroupEvF.GetValue(inst) as Delegate : null;
                if (ev != null) try { ev.DynamicInvoke(new object[] { g }); } catch (Exception) { }   // EA: ObjectGroupSaving(value) before PreSave
                sCarryPreSave.Invoke(g, null);
                if (CloudedIc.Carry(8, 0x7FFFFFFF, (uint)w.AddObject(g)) <= 0) return 0;   // i = 0x7FFFFFFF: the group
                for (int i = 0; ; i++)
                {
                    int old = CloudedIc.Carry(7, (uint)i, 0);
                    if (old == int.MinValue) break;
                    object o = old >= 0 ? CslAt(old) : null;
                    if (o == null || CloudedIc.Carry(8, (uint)i, (uint)w.AddObject(o)) <= 0) return 0;
                }
                return 1;
            }
            catch (Exception) { return 0; }
        }

        // the barrier's settle (CslPageInDeferred): true = carry this lot (it stays deferred into the save)
        static readonly Dictionary<ulong, string> sCarryWhy = new Dictionary<ulong, string>();   // docs/1001 §9: the reason of the last not-carried pick
        static string CarryWhyOf(ulong id) { string w; return sCarryWhy.TryGetValue(id, out w) ? "/" + w : ""; }

        static bool CarryPick(ulong id, bool travel)
        {
            bool on = CarryOn();
            int why;
            try { why = CarryWhy(id, on, travel); }
            catch (Exception x) { why = CloudedCarryCore.kWhyError; ShortcutLog("clouded carry: pick lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            if (why == 0 && CloudedIc.Carry(2, Lo(id), Hi(id)) <= 0) why = CloudedCarryCore.kWhyMark;
            if (CloudedCarryCore.Plan(why) == CloudedCarryCore.kCarry)
            {
                if (!sCarry.ContainsKey(id)) { sCarry[id] = CslLotT0(id); PatchCounters()[6285]++; PatchCounters()[6288] += Math.Max(0, CloudedIc.Carry(9, Lo(id), Hi(id))); }
                return true;
            }
            sCarry.Remove(id);
            sCarryWhy[id] = CloudedCarryCore.Name(why);
            if (on)
            {
                int t; sCarryTries.TryGetValue(id, out t); sCarryTries[id] = t + 1; PatchCounters()[6286]++;
                if (t == 0) { int n; sCarryRefused.TryGetValue(why, out n); sCarryRefused[why] = n + 1; }
                CbDiag("clouded carry: page in lot=0x" + id.ToString("X16") + " why=" + CloudedCarryCore.Name(why) + " try=" + (t + 1));
            }
            return false;
        }

        static int CarryWhy(ulong id, bool on, bool travel)
        {
            Lot lot = on ? LotManager.GetLot(id) : null;
            bool exempt = on && CarryExempt(lot);
            bool go = on && !exempt && !travel;
            if (go && CbWarpPageIn(id)) return CloudedCarryCore.kWhyWarpLinks;   // docs/370 §234
            bool cache = go && CarryBind() && CloudedIc.Carry(0, Lo(id), Hi(id)) > 0;   // native: record + patch table ready
            int record = cache ? CarryRecord() : 0;
            if (cache && record == 0 && CarryFindAwake() == 0) record = CloudedCarryCore.kWhyNoAwake;
            return CloudedCarryCore.Why(on, exempt, cache, cache && CarryTouched(lot), record, travel);
        }

        // one line per save: lots carried, lots refused by reason (then CarryReset)
        static readonly Dictionary<int, int> sCarryRefused = new Dictionary<int, int>();
        static void CarryTotals()
        {
            if (sCarry.Count == 0 && sCarryRefused.Count == 0) return;
            string l = "clouded carry: save total carried=" + sCarry.Count + " refused=" + sCarryTries.Count;
            foreach (KeyValuePair<int, int> e in sCarryRefused) l += " " + CloudedCarryCore.Name(e.Key) + "=" + e.Value;
            ShortcutLog(l); DiagLine(l);
        }

        // carry-held (queues, docs/1001 §5): pages in every lot that a save carried (a defer row with a t0) and reads back each object of
        // its record: lost = not bound to a live object after the page-in, reset = its saved task entry would make EA reset it. Test only.
        static string CarryHeldOp()
        {
            if (!CarryOn() || !CarryBind()) return "clouded-carry: held unavailable";
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedIc.Count(); i++) { ulong id = CloudedIc.Id(i); if (CslDeferred(id) && CslRowT0(id) > 0) ids.Add(id); }
            int lots = 0, objects = 0, lost = 0, reset = 0, bad = 0;
            foreach (ulong id in ids)
            {
                Lot lot = LotManager.GetLot(id);
                if (CarryExempt(lot)) continue;
                List<object> objs = new List<object>();
                if (CloudedIc.Carry(0, Lo(id), Hi(id)) <= 0) { bad++; continue; }
                for (int i = 0; ; i++)
                {
                    int old = CarryAt(CloudedCarryCore.kAtOld, i);
                    if (old == int.MinValue) break;
                    objs.Add(old >= 0 ? CslAt(old) : null);
                    if (CloudedCarryCore.Sleep(CarryEntries(), CarryAt(CloudedCarryCore.kAtStack, i)) != CloudedCarryCore.kAwake) reset++;
                }
                CloudedIc.Carry(3, 0, 0);
                if (!CbPageIn(id, "harness carry-held")) { bad++; continue; }
                lots++; objects += objs.Count;
                foreach (object o in objs) if (o == null || CslBound(o) != CloudedCore.kYes) lost++;
            }
            string r = "clouded-carry: held lots=" + lots + " objects=" + objects + " lost=" + lost + " reset=" + reset + " bad=" + bad;
            DiagLine(r);
            return r;
        }

        // SbNotSettled: lots still out after the retries (memory save-retry-then-refuse); the refusal is CloudedCore.SaveRefuse of
        // feature/far-sim-takeover-1211 once merged, here the line and counter 6287
        static int CarryRefuseCheck()
        {
            int n = 0;
            foreach (KeyValuePair<ulong, int> e in sCarryTries)
                if (CloudedCarryCore.Refuse(e.Value, CslDeferred(e.Key)))
                {
                    n++; PatchCounters()[6287]++;
                    string l = "clouded carry: refuse lot=0x" + e.Key.ToString("X16") + " tries=" + e.Value + " (still out, never written empty)";
                    ShortcutLog(l); DiagLine(l);
                }
            return n;
        }

        // CslStage: a carried lot's next defer row (its load row + T0); true = staged
        static bool CarryStage(ulong id)
        {
            long t0;
            if (!sCarry.TryGetValue(id, out t0)) return false;
            ulong v = (ulong)CloudedCarryCore.RowT0(true, t0);
            return CloudedIc.DeferStage(5, Lo(id), Hi(id), (uint)v, (uint)(v >> 32), 0) > 0;
        }

        // ---- harness (queue d, docs/1001 §5 touched lot): carry-touch places a stereo on one deferred, not exempt lot (the change);
        // the next save must page that lot in (why=touched) and write it with the stereo; carry-touchcheck after the reload pages the
        // lot in when it is out again and finds the stereo where it was placed. Statics live across the reload (as catchuppick). Test only.
        static ulong sCarryTouchLot;
        static Vector3 sCarryTouchPos;

        static string CarryTouchOp(string op)
        {
            if (!CslNative()) return "clouded-carry: " + op + " unavailable";
            if (op == "carry-touch")
            {
                Lot pick = null;
                for (int i = 0; i < CloudedIc.Count() && pick == null; i++)
                {
                    ulong id = CloudedIc.Id(i);
                    Lot l = null;
                    try { l = CslDeferred(id) ? LotManager.GetLot(id) : null; } catch (Exception) { }
                    if (l != null && !l.IsWorldLot && !CarryExempt(l) && !CarryTouched(l)) pick = l;   // household / unknown scope refused
                }
                if (pick == null) return "clouded-carry: touch lot=none (no deferred, not exempt, untouched lot)";
                Stereo st = null;
                try
                {
                    st = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x49BuL, 0x319E4F1Du, 0u)) as Stereo;
                    Vector3 pos = pick.GetCenterPosition(), fwd = Vector3.UnitZ;
                    if (st != null && GlobalFunctions.FindGoodLocationNearby(st, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == pick)
                    { st.SetPosition(pos); st.SetForward(fwd); st.AddToWorld(); }
                    else if (st != null) { st.Destroy(); st = null; }
                }
                catch (Exception x) { DiagLine("clouded-carry: touch threw " + x.GetType().Name); st = null; }
                if (st == null || st.LotCurrent != pick) return "clouded-carry: touch lot=0x" + pick.LotId.ToString("X16") + " placed=0";
                sCarryTouchLot = pick.LotId; sCarryTouchPos = st.Position;
                string r = "clouded-carry: touch lot=0x" + pick.LotId.ToString("X16") + " placed=1 touched=" + (CarryTouched(pick) ? 1 : 0);
                DiagLine(r);
                return r;
            }
            // carry-touchcheck
            ulong lid = sCarryTouchLot;
            if (lid == 0) return "clouded-carry: touchcheck lot=none (no carry-touch before)";
            bool wasOut = CslDeferred(lid);
            if (wasOut && !CbPageIn(lid, "harness carry-touchcheck")) return "clouded-carry: touchcheck lot=0x" + lid.ToString("X16") + " in no";
            Lot lot = LotManager.GetLot(lid);
            int found = 0;
            if (lot != null)
                foreach (Stereo s in lot.GetObjects<Stereo>())
                    if (s != null && CloudedCarryCore.Near(s.Position.x - sCarryTouchPos.x, s.Position.y - sCarryTouchPos.y, s.Position.z - sCarryTouchPos.z, 0.25f)) found++;
            string c = "clouded-carry: touchcheck lot=0x" + lid.ToString("X16") + " wasout=" + (wasOut ? 1 : 0) + " found=" + found;
            DiagLine(c);
            return c;
        }

        // carry-t0 (queue c, docs/1001 §5): every deferred lot's defer-row t0 against this load's save clock; rows = lots with a
        // carried row, bad = row t0 after the load clock, mindays = fewest whole catch-up days owed by a carried lot (-1 = none). Test only.
        static string CarryT0Op()
        {
            if (!CslNative()) return "clouded-carry: t0 unavailable";
            long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours), now = SimClock.CurrentTicks;
            int deferred = 0, rows = 0, bad = 0, minDays = -1;
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                ulong id = CloudedIc.Id(i);
                if (!CslDeferred(id)) continue;
                deferred++;
                long row = CslRowT0(id);
                if (row <= 0) continue;
                rows++;
                if (CloudedCarryCore.RowT0Bad(row, sCslT0)) bad++;
                int d = CloudedCarryCore.Days(CslLotT0(id), now, tph);
                if (minDays < 0 || d < minDays) minDays = d;
            }
            string r = "clouded-carry: t0 deferred=" + deferred + " rows=" + rows + " bad=" + bad + " load=" + sCslT0 + " now=" + now + " mindays=" + minDays;
            DiagLine(r);
            return r;
        }

        static void CarryReset()
        {
            CarryTotals();
            sCarry.Clear(); sCarryTries.Clear(); sCarryRefused.Clear(); sCarryAwake = 0; sCarryStackOf = null;
            try { if (CslNative() && CloudedIc.Version() >= 14) CloudedIc.Carry(3, 0, 0); } catch (Exception) { }
        }
    }
}
