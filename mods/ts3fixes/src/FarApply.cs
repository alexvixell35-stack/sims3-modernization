using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FO-7, apply at promote (docs/350 §9.2-§9.3, D12; build notes docs/358 §12). Switch farobjapply, default off; needs
    // farobjlot (and so farobj, farobjlight, farhold) and is ignored under farobjlotshadow. A parked lot's one-shot timer
    // whose callback is one of the whitelisted EA methods of a class with an FO-6 model AND an apply step (FarObjApply.Applies:
    // PreparedFood spoilage, ServingContainer dirty, TrashPile age / LitterPile stink) and whose owner's model row reads
    // cleanly at park does not end the park. At promote (any reason but a gone lot, incl. the save flush before
    // OptionsModel.SaveGame) FarObjApply replays the model's fires through that callback in nominal order and re-times the
    // surviving timer to the model's next due. Every other timer still ends the park on its tick (#841).
    // Reads: the model inputs are public EA members (no reflection): PreparedFood.CookingProcess.Quality, IsInFridge,
    // GetFridgeSpoilageMultiplier, BaseTimeToNextSpoilageStage. TrashPile.kMinutesToAncient is not public (one static
    // FieldInfo), AlarmManager.Timer is a private nested type and mTimers / AlarmHandle.mId private fields: those stay on
    // the FO-4 reflection path.
    // Counters [4870-4879]: rows parked as skippable, lots applied, callbacks replayed, timers re-timed to the model's due,
    // bracket removals, fallbacks, model / EA disagreements (must be 0), overdue rows left to EA (no live manager), lots
    // applied by the save flush, rows a reader refused.
    public static partial class Fixes
    {
        const int kFa = 4870;
        static bool sFoApply, sFaRead;
        static MemberInfo sFaObjRef, sFaYield;
        static FieldInfo sFaHid, sFaAncient;
        static int[] sFaCls = new int[64], sFaTune = new int[64];
        static ulong[] sFaObj = new ulong[64], sFaH = new ulong[64];
        static object[] sFaRow = new object[64];

        static void FaSetup(Type tm)
        {
            sFmCallBack = tm == null ? null : tm.GetField("CallBack");
            sFaObjRef = tm == null ? null : FaMember(tm, "ObjectRef");
            sFaYield = tm == null ? null : FaMember(tm, "YieldRequired");
            sFaHid = typeof(AlarmHandle).GetField("mId", kInstAll);
            sFaAncient = typeof(TrashPile).GetField("kMinutesToAncient", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);  // null: a fresh pile is not skipped
            sFaRead = sFpRead && sFmCallBack != null && sFaObjRef != null && sFaYield != null && sFaHid != null;
            if (!sFaRead) AppliedLog().Add("farobj: AlarmManager.Timer CallBack / ObjectRef / YieldRequired or AlarmHandle.mId not found, no timer is skipped (farobjapply has no effect)");
            FarObjApply.Host = sFaHostFn;
        }
        static MemberInfo FaMember(Type t, string n) { MemberInfo m = t.GetField(n); return m ?? t.GetProperty(n); }
        static object FaGet(MemberInfo m, object o) { FieldInfo f = m as FieldInfo; return f != null ? f.GetValue(o) : ((PropertyInfo)m).GetValue(o, null); }
        static ulong FaHid(object key) { return (uint)sFaHid.GetValue(key); }
        static bool FaOn() { return sFoApply && !sFoLotShadow && sFaRead; }

        static void FaGrow(int n)
        {
            if (n < sFaCls.Length) return;
            Array.Resize(ref sFaCls, n * 2); Array.Resize(ref sFaTune, n * 2); Array.Resize(ref sFaObj, n * 2); Array.Resize(ref sFaH, n * 2); Array.Resize(ref sFaRow, n * 2);
        }

        // One timer of a handle: its machine id if it may be skipped (0 = it ends the park when due). rows: also read the
        // owner's model row (park only); a refused read is 0.
        static void FaRowOf(int i, ulong handle, object t, bool rows)
        {
            sFaCls[i] = 0; sFaH[i] = handle; sFaObj[i] = 0; sFaRow[i] = null; sFaTune[i] = 0;
            if ((bool)sFpRepeating.GetValue(t, null) || Convert.ToBoolean(FaGet(sFaYield, t))) return;  // a yielding callback runs later, not inline
            Delegate cb = sFmCallBack.GetValue(t) as Delegate;
            GameObject go = FaGet(sFaObjRef, t) as GameObject;
            if (cb == null || go == null || !ReferenceEquals(cb.Target, go) || go.HasBeenDestroyed) return;
            int c = FarObjClasses.ClassOf(cb.Method.DeclaringType.Name);
            string m = cb.Method.Name;
            bool ok = c == FarObjClasses.CFood ? m == "FoodSpoilageAlarmHandler"
                : c == FarObjClasses.CDish ? m == "AddDirtyCallback"
                : c == FarObjClasses.CTrash && (m == "AlarmCallbackFreshToOld" || m == "AlarmCallbackOldToAncient" || m == "StartStinkEffect");
            if (!ok) return;
            sFaObj[i] = go.ObjectId.Value;
            if (!rows) { sFaCls[i] = c; return; }
            int tune;
            object row = FaModelRow(c, m, go, ((DateAndTime)sFpDue.GetValue(t)).Ticks, out tune);
            if (row == null) { FarObjApply.Refused++; return; }
            sFaCls[i] = c; sFaRow[i] = row; sFaTune[i] = tune;
        }

        // J4 / J11 / J5 at park, public EA members only. Null = refused (the row ends the park as in FO-4).
        static object FaModelRow(int c, string m, GameObject go, long due, out int tune)
        {
            tune = 0;
            ulong id = go.ObjectId.Value;
            if (c == FarObjClasses.CFood)
            {
                PreparedFood p = go as PreparedFood;
                if (p == null || p.CookingProcess == null) return null;
                // minutes per stage with the fridge factor folded in (EA re-arms BaseTime x multiplier when in a fridge)
                float min = p.BaseTimeToNextSpoilageStage * 60f * (p.IsInFridge() ? p.GetFridgeSpoilageMultiplier() : 1f);
                tune = (int)Math.Round(min);
                if (tune <= 0 || Math.Abs(min - tune) > 0.01f) return null;  // the model counts whole sim minutes
                string q = p.CookingProcess.Quality.ToString();
                FarObjClasses.FoodRow f = new FarObjClasses.FoodRow();
                f.Obj = id; f.Due = due;
                f.Stage = q == "Bad" ? 1 : q == "Foul" ? 2 : q == "Putrid" ? 3 : q == "Horrifying" ? 4 : 0;
                return f.Stage == 4 ? null : f;  // EA arms nothing after Horrifying: not EA's chain
            }
            if (c == FarObjClasses.CDish) { FarObjClasses.DishRow d = new FarObjClasses.DishRow(); d.Obj = id; d.Due = due; return d; }
            FarObjClasses.TrashRow r = new FarObjClasses.TrashRow();
            r.Obj = id; r.Due = due; r.Litter = m == "StartStinkEffect"; r.Age = m == "AlarmCallbackOldToAncient" ? 1 : 0;
            if (r.Litter || r.Age == 1) return r;
            if (sFaAncient == null || sFaAncient.FieldType != typeof(float)) return null;
            float a = (float)sFaAncient.GetValue(null);
            tune = (int)Math.Round(a);
            return tune <= 0 || Math.Abs(a - tune) > 0.01f ? null : r;
        }

        // A parked lot's rows by handle: the class stored at park, 0 for a handle the snapshot does not have. Null = no skips.
        static int[] FaClsOf(ulong lot, int n)
        {
            FarObjModel.Rec r = FarObjModel.Get(lot);
            if (!FaOn() || r == null || r.Skips == 0 || n < 0) return null;
            for (int i = 0; i < n; i++) { int j = Array.IndexOf(r.H, sFaH[i]); sFaCls[i] = j < 0 ? 0 : r.Cls[j]; }
            return sFaCls;
        }

        // ---- the lot manager as FarObjApply sees it ---------------------------------------------------------------------
        static readonly FarObjApply.HostFn sFaHostFn = delegate(ulong id)
        {
            if (!sFarWorld || !sFaRead) return null;
            Lot lot = LotManager.GetLot(id);
            AlarmManager am = lot == null || lot.HasBeenDestroyed ? null : lot.AlarmManager;
            IDictionary t = am == null ? null : sFpTimers.GetValue(am) as IDictionary;
            return t == null ? null : new FaHost(am, t);
        };

        sealed class FaHost : FarObjApply.IAlarmHost
        {
            readonly AlarmManager mAm;
            readonly IDictionary mT;
            readonly Dictionary<int, AlarmTimerCallback> mCb = new Dictionary<int, AlarmTimerCallback>();
            public FaHost(AlarmManager am, IDictionary t) { mAm = am; mT = t; }
            IList Find(ulong h, out AlarmHandle key)
            {
                foreach (DictionaryEntry e in mT)
                    if (FaHid(e.Key) == h) { key = (AlarmHandle)e.Key; IList l = e.Value as IList; return l != null && l.Count > 0 ? l : null; }
                key = AlarmHandle.kInvalidHandle;
                return null;
            }
            public void Owned(ulong obj, List<ulong> into)
            {
                foreach (DictionaryEntry e in mT)
                {
                    IList l = e.Value as IList;
                    if (l != null) foreach (object t in l) { GameObject go = FaGet(sFaObjRef, t) as GameObject; if (go != null && go.ObjectId.Value == obj) { into.Add(FaHid(e.Key)); break; } }
                }
            }
            public bool Take(int row, ulong h)
            {
                AlarmHandle k;
                IList l = Find(h, out k);
                AlarmTimerCallback cb = l == null ? null : sFmCallBack.GetValue(l[0]) as AlarmTimerCallback;
                if (cb == null) return false;
                mCb[row] = cb;
                mAm.RemoveAlarm(k);  // EA's Simulate takes a due one-shot out before its callback
                return true;
            }
            public bool Call(int row)
            {
                AlarmTimerCallback cb;
                if (!mCb.TryGetValue(row, out cb)) return false;
                GameObject go = cb.Target as GameObject;
                if (go == null || go.HasBeenDestroyed) return false;  // EA skips a callback whose object has no proxy
                try { cb(); return true; }
                catch (Exception) { sFoErrors++; return false; }
            }
            public void Remove(ulong h) { AlarmHandle k; if (Find(h, out k) != null) mAm.RemoveAlarm(k); }
            public bool Retime(ulong h, long due)
            {
                AlarmHandle k;
                IList l = Find(h, out k);
                if (l == null || l.Count != 1) return false;
                long cur = ((DateAndTime)sFpDue.GetValue(l[0])).Ticks;
                mAm.UpdateAlarmTime(k, SimClock.ConvertFromTicks(due - cur, TimeUnit.Minutes), TimeUnit.Minutes);  // adds to the current due
                l = Find(h, out k);
                return l != null && Math.Abs(((DateAndTime)sFpDue.GetValue(l[0])).Ticks - due) <= 1;
            }
        }

        static void FaCounters(int[] c)
        {
            c[kFa] = FarObjApply.Rows; c[kFa + 1] = FarObjApply.Lots; c[kFa + 2] = FarObjApply.Replayed; c[kFa + 3] = FarObjApply.Rearmed; c[kFa + 4] = FarObjApply.Removed;
            c[kFa + 5] = FarObjApply.Fallback; c[kFa + 6] = FarObjApply.Diff; c[kFa + 7] = FarObjApply.Left; c[kFa + 8] = FarObjApply.AtFlush; c[kFa + 9] = FarObjApply.Refused;
        }

        // Harness entry (reflect_call), diagnostics only. "" / "counts": the read-back line; "d12": docs/350 D12 in the game's
        // interpreter (FarObjApply.FakeHost, no EA timer touched); "flush": the save flush now (FarSaveFlush), parked after.
        public static string FarApplyCheck(string what)
        {
            string r = "";
            try
            {
                if (sFoGen != FarSwGen()) FoRefresh();
                if (what == "d12") { string e = FarObjApply.D12(); r = e.Length == 0 ? "ok" : "FAILED " + e; }
                else if (what == "flush") { FarSaveFlush(); r = "parked after " + FarObjModel.ParkedLots; }
            }
            catch (Exception e) { sFoErrors++; r = "error " + e.GetType().Name; }
            FoCounters();
            r = "farapply: " + what + (r.Length > 0 ? ": " + r : "") + "; apply " + sFoApply + ", read " + sFaRead + ", rows " + FarObjApply.Rows + ", lots " + FarObjApply.Lots
                + ", replayed " + FarObjApply.Replayed + ", rearmed " + FarObjApply.Rearmed + ", removed " + FarObjApply.Removed + ", fallback " + FarObjApply.Fallback
                + ", diff " + FarObjApply.Diff + ", left " + FarObjApply.Left + ", at flush " + FarObjApply.AtFlush + ", refused " + FarObjApply.Refused + ", parked " + FarObjModel.ParkedLots;
            DiagLine(r);
            return r;
        }
    }
}
