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
    // cleanly at park does not end the park. Callback names [verified decompiled, FO-8]: PreparedFood arms ForceSpoil (in
    // AddSpoilageAlarm and ForceSpoil itself; FoodSpoilageAlarmHandler is never armed: FO-7's whitelist named it, so no food
    // row was ever skipped); ServingContainerSingle (45 min, after eating) and ServingContainerGroup (90 min, last serving
    // taken) both arm ServingContainer.AddDirtyCallback, which only sets CookingProcess.IsDirty. At promote (any reason but a gone lot, incl. the save flush before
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
        const int kFa = 4870, kFa8 = 4722;
        static bool sFoApply, sFaRead;
        static MemberInfo sFaObjRef;
        static FieldInfo sFaData;  // Timer.mData: YieldRequired => (mData & 0x40) != 0 [verified, decompiled game assembly]
        static FieldInfo sFaHid, sFaAncient;
        static int[] sFaCls = new int[64], sFaTune = new int[64];
        static ulong[] sFaObj = new ulong[64], sFaH = new ulong[64];
        static object[] sFaRow = new object[64];

        static void FaSetup(Type tm)
        {
            sFmCallBack = tm == null ? null : tm.GetField("CallBack");
            sFaObjRef = tm == null ? null : FaMember(tm, "ObjectRef");
            // not the YieldRequired property: GameSpeed78.cs swaps Timer.get_YieldRequired (AzTimerHook), and a swapped getter's
            // reflection call refuses the Timer (TargetException; farstack4b-1204c: every row refused at step 1). Its bit is read.
            // private in the game's assembly (the reference DLLs show every member public): a public-only lookup finds nothing
            // (farstack4b-1204d: read False, rows 0)
            sFaData = tm == null ? null : tm.GetField("mData", kInstAll);
            if (sFaData != null && sFaData.FieldType != typeof(byte)) sFaData = null;
            sFaHid = typeof(AlarmHandle).GetField("mId", kInstAll);
            sFaAncient = typeof(TrashPile).GetField("kMinutesToAncient", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);  // null: a fresh pile is not skipped
            sFaRead = sFpRead && sFmCallBack != null && sFaObjRef != null && sFaData != null && sFaHid != null;
            if (!sFaRead) AppliedLog().Add("farobj: AlarmManager.Timer CallBack / ObjectRef / mData (byte) or AlarmHandle.mId not found, no timer is skipped (farobjapply has no effect)");
            FarObjApply.Host = sFaHostFn;
        }
        static MemberInfo FaMember(Type t, string n) { MemberInfo m = t.GetField(n); return m ?? t.GetProperty(n); }
        static bool FaYield(object t) { return ((byte)sFaData.GetValue(t) & 0x40) != 0; }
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
        static int sFaAt, sFaNoMethod;  // the step FaRowOf is in (for FoErr); callbacks with no Method
        static void FaRowOf(int i, ulong handle, object t, bool rows)
        {
            sFaAt = 0;
            sFaCls[i] = 0; sFaH[i] = handle; sFaObj[i] = 0; sFaRow[i] = null; sFaTune[i] = 0;
            if (sFoFire && FfRowOf(i, t, rows)) return;  // FO-11 (FarFire.cs): a lit fireplace's repeating catch-fire check
            sFaAt = 1;
            if ((bool)sFpRepeating.GetValue(t, null) || FaYield(t)) return;  // a yielding callback runs later, not inline
            sFaAt = 2;
            Delegate cb = sFmCallBack.GetValue(t) as Delegate;
            GameObject go = FaGet(sFaObjRef, t) as GameObject;
            if (cb == null || go == null || !ReferenceEquals(cb.Target, go) || go.HasBeenDestroyed) return;
            sFaAt = 3;
            MethodInfo mi = cb.Method;  // the game's Delegate.Method is the bare method_info field [verified, decompiled mscorlib]
            if (mi == null) { sFaNoMethod++; return; }
            string m = mi.Name;  // a swap keeps the method's name
            int c = FarObjApply.RowClass(go.GetType(), m);  // by the owner's type: mi.DeclaringType is the hook class for a swapped method
            if (c == FarObjClasses.None) return;
            sFaAt = 4;
            sFaObj[i] = go.ObjectId.Value;
            if (!rows) { sFaCls[i] = c; return; }
            int tune;
            object row = FaModelRow(c, m, go, ((DateAndTime)sFpDue.GetValue(t)).Ticks, out tune);
            if (row == null) { FarObjApply.Refused++; return; }
            sFaCls[i] = c; sFaRow[i] = row; sFaTune[i] = tune;
        }

        // FaRowOf for FoReadTimers: a row that cannot be classified is not skipped (it ends the park when due, as with
        // farobjapply off) and is counted as an error, instead of making the whole lot unreadable so that it never parks.
        static void FaRow(int i, ulong handle, object t, bool rows)
        {
            try { FaRowOf(i, handle, t, rows); }
            catch (Exception e) { sFaCls[i] = 0; sFaObj[i] = 0; sFaRow[i] = null; sFaTune[i] = 0; FarObjApply.Refused++; FoErr("row class step " + sFaAt, e, t); }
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
            if (!sFoFire && Array.IndexOf(r.Cls, FarObjClasses.CFire) >= 0) return null;  // FO-11: farobjfire turned off promotes the lot (WhySwitch)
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

        // ---- FO-8 forced repro (farobj-apply-classes): one object per applied class on one far lot --------------------
        // seed: on the first FarLight / FarParked lot (lot id order) that is not exempt and has no actor, at its centre: a
        // single plate of food (EA's own AddSpoilageAlarm arms ForceSpoil), a second plate whose dirty timer is armed as
        // ServingContainerSingle arms it after eating (GameObject.AddAlarm, 45 min, AddDirtyCallback: test setup only, the
        // handle field is not written), a trash pile (EA's OnCreation arms AlarmCallbackFreshToOld). The lot parks again with
        // those rows skipped; seeded: EA's state of each now against its model evaluated from the seed tick (M8).
        static readonly List<GameObject> sFaSeed = new List<GameObject>();
        static long sFaSeedAt;
        static ulong sFaSeedLot;   // seedlot: the lot of the last seed
        static int sFaSeeded, sFaSeedBad;
        // force: seed this lot only (forced repro farobj-seed-3e20), with the reason when it is not a seed candidate now
        static string FaSeed(ulong force = 0)
        {
            if (!sFarWorld) return "no world";
            foreach (GameObject g in sFaSeed) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFaSeed.Clear();
            Lot pick = null;
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && !l.HasBeenDestroyed && FarObjModel.State(l.LotId) >= FarObjModel.FarLight && FarObjModel.State(l.LotId) <= FarObjModel.FarParked
                    && l.GetAllActorsCount() == 0 && !FarLotExempt(l) && (force == 0 || l.LotId == force) && (pick == null || l.LotId < pick.LotId)) pick = l;
            if (pick == null && force != 0)
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && l.LotId == force) return "lot 0x" + force.ToString("X") + " not a candidate: state " + FarObjModel.State(force) + ", actors " + l.GetAllActorsCount() + ", exempt " + FarLotExempt(l);
            if (pick == null) return force != 0 ? "lot 0x" + force.ToString("X") + " not found" : "no far lot";
            Vector3 c; float rad;
            UfLotShape(pick, SimClock.CurrentTicks, out c, out rad);
            Sims3.Gameplay.Objects.FoodObjects.Recipe recipe = null;
            foreach (Sims3.Gameplay.Objects.FoodObjects.Recipe x in Sims3.Gameplay.Objects.FoodObjects.Recipe.Recipes)
                if (x != null && x.CanSpoil && !string.IsNullOrEmpty(x.SingleServingContainer) && x.SingleServingContainer != "PlateChild") { recipe = x; break; }
            if (recipe == null) return "no recipe";
            // an outside write onto a parked lot: wake it first (FO-12), or the seeded rows stay out of its record until a promote
            FarObjModel.WatchLot = pick.LotId; FarObjModel.WatchLog = "";
            bool woke = FarObjModel.Wake(pick.LotId, SimClock.CurrentTicks);
            sFaSeedAt = SimClock.CurrentTicks;
            sFaSeedLot = pick.LotId;
            for (int k = 0; k < 2; k++)
            {
                ServingContainerSingle p = recipe.CreateFinishedFood(Sims3.Gameplay.Objects.FoodObjects.Recipe.MealQuantity.Single, Sims3.Gameplay.Objects.Quality.Nice) as ServingContainerSingle;
                if (p == null) return "no plate";
                p.SetPosition(c + new Vector3(k, 0f, 0f)); p.SetForward(Vector3.UnitZ); p.AddToWorld();
                sFaSeed.Add(p);
                if (k == 0) { p.AddSpoilageAlarm(); continue; }
                p.RemoveSpoilageAlarm();  // the second plate is the dish row only
                MethodInfo dirty = typeof(ServingContainer).GetMethod("AddDirtyCallback", kInstAll);
                if (dirty == null) return "AddDirtyCallback not found";
                p.AddAlarm(45f, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), p, dirty), "Serving Container: Make Dirty", AlarmType.DeleteOnReset);
            }
            GameObject t = Sims3.Gameplay.GlobalFunctions.CreateObject("TrashPileIndoor", c + new Vector3(0f, 0f, 1f), 0, Vector3.UnitZ) as GameObject;
            if (t == null) return "no trash";
            sFaSeed.Add(t);
            sFaSeeded++;
            return "lot 0x" + pick.LotId.ToString("X") + ", state " + FarObjModel.State(pick.LotId) + ", woke " + woke + ", objects " + sFaSeed.Count + ", tick " + sFaSeedAt
                + ", recipe " + recipe.Key;
        }
        // seedlot (diagnostic, farstack-pr-1206 objects: the seeded lot 0x...3E20 never parked again): why the seed's lot
        // is not parked now. Its record (state, last reason, refused-park bits, retry), its rows and who is on it.
        static string FaSeedLot()
        {
            if (sFaSeedLot == 0) return "not seeded";
            Lot l = null;
            foreach (Lot x in LotManager.AllLots) if (x != null && x.LotId == sFaSeedLot) { l = x; break; }
            long now = SimClock.CurrentTicks;
            string s = "lot 0x" + sFaSeedLot.ToString("X");
            if (l == null || l.HasBeenDestroyed) return s + ", gone";
            s += ", community " + l.IsCommunityLot + ", household " + (l.Household != null) + ", actors " + l.GetAllActorsCount() + ", exempt " + FarLotExempt(l);
            FarObjModel.Rec r = FarObjModel.Get(sFaSeedLot);
            if (r == null) return s + ", no record";
            return s + ", state " + r.State + ", why " + r.Why + ", block " + r.Block + ", retry in " + Math.Round(SimClock.ConvertFromTicks(r.RetryAt - now, TimeUnit.Minutes))
                + " min, since " + Math.Round(SimClock.ConvertFromTicks(now - r.Since, TimeUnit.Minutes)) + " min, rows " + r.Rows + ", skips " + r.Skips
                + ", trace since the seed " + FarObjModel.TraceOf(sFaSeedLot, sFaSeedAt, SimClock.ConvertToTicks(1f, TimeUnit.Minutes))
                + ", seed tick " + sFaSeedAt + ", parks/wakes " + (FarObjModel.WatchLog.Length == 0 ? "none" : FarObjModel.WatchLog);
        }
        static string FaSeeded()
        {
            if (sFaSeed.Count != 3) return "not seeded";
            long now = SimClock.CurrentTicks;
            string r = "", inp = "";   // inp: what both sides read, so a quiet class (no edge in the window) shows why
            int bad = 0;
            for (int k = 0; k < 3; k++)
            {
                GameObject g = sFaSeed[k];
                if (g == null || g.HasBeenDestroyed) { r += " gone"; bad++; continue; }
                int ea, model;
                if (k == 0)
                {
                    PreparedFood p = (PreparedFood)g;
                    string q = p.CookingProcess == null ? "" : p.CookingProcess.Quality.ToString();
                    ea = q == "Bad" ? 1 : q == "Foul" ? 2 : q == "Putrid" ? 3 : q == "Horrifying" ? 4 : 0;
                    FarObjClasses.FoodRow f = new FarObjClasses.FoodRow(); f.Due = sFaSeedAt + SimClock.ConvertToTicks(p.BaseTimeToNextSpoilageStage, TimeUnit.Hours);
                    FarObjClasses.EvalFood(f, (int)Math.Round(p.BaseTimeToNextSpoilageStage * 60f), 0, now); model = f.Stage;
                    inp += ", food stage " + p.BaseTimeToNextSpoilageStage.ToString("0.##") + " h, quality " + q;
                    r += " food " + ea + "/" + model;
                }
                else if (k == 1)
                {
                    ea = ((ServingContainer)g).CookingProcess != null && ((ServingContainer)g).CookingProcess.IsDirty ? 1 : 0;
                    FarObjClasses.DishRow d = new FarObjClasses.DishRow(); d.Due = sFaSeedAt + SimClock.ConvertToTicks(45f, TimeUnit.Minutes);
                    FarObjClasses.EvalDish(d, 0, now); model = d.Dirty ? 1 : 0;
                    r += ", dish " + ea + "/" + model;
                }
                else
                {
                    TrashPile tp = g as TrashPile;
                    ea = tp == null ? -1 : (int)tp.TrashPileAge;
                    model = -2;
                    FieldInfo old = typeof(TrashPile).GetField("kMinutesToOld", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (old != null && old.FieldType == typeof(float) && sFaAncient != null && sFaAncient.FieldType == typeof(float))
                    {
                        FarObjClasses.TrashRow tr = new FarObjClasses.TrashRow(); tr.Due = sFaSeedAt + SimClock.ConvertToTicks((float)old.GetValue(null), TimeUnit.Minutes);
                        FarObjClasses.EvalTrash(tr, (int)Math.Round((float)sFaAncient.GetValue(null)), 0, now); model = tr.Age;
                        inp += ", trash old " + (float)old.GetValue(null) + " + ancient " + (float)sFaAncient.GetValue(null) + " min, " + g.GetType().Name;
                    }
                    r += ", trash " + ea + "/" + model;
                }
                if (ea != model) bad++;
            }
            sFaSeedBad += bad;
            return "ea/model" + r + ", equal " + (bad == 0) + "; inputs: elapsed " + SimClock.ConvertFromTicks(now - sFaSeedAt, TimeUnit.Minutes).ToString("0")
                + " min" + inp;
        }

        static void FaCounters(int[] c)
        {
            c[kFa] = FarObjApply.Rows; c[kFa + 1] = FarObjApply.Lots; c[kFa + 2] = FarObjApply.Replayed; c[kFa + 3] = FarObjApply.Rearmed; c[kFa + 4] = FarObjApply.Removed;
            c[kFa + 5] = FarObjApply.Fallback; c[kFa + 6] = FarObjApply.Diff; c[kFa + 7] = FarObjApply.Left; c[kFa + 8] = FarObjApply.AtFlush; c[kFa + 9] = FarObjApply.Refused;
            for (int k = 0; k < 3; k++) c[kFa8 + k] = FarObjApply.ByClass[FarObjClasses.CFood + k];  // FO-8 [4722-4724]: food, dish, trash replays
            c[kFa8 + 3] = sFaSeeded; c[kFa8 + 4] = sFaSeedBad;
        }

        // Harness entry (reflect_call), diagnostics only. "" / "counts": the read-back line; "d12": docs/350 D12 in the game's
        // interpreter (FarObjApply.FakeHost, no EA timer touched); "flush": the save flush now (FarSaveFlush), parked after.
        public static string FarApplyCheck(string what)
        {
            // "parked:<hex lot>": "parked" while that lot is FarParked, else "" (a repro until-step polls the answer's length)
            if (what.StartsWith("parked:")) { try { return FarObjModel.State(ulong.Parse(what.Substring(7), System.Globalization.NumberStyles.HexNumber)) == FarObjModel.FarParked ? "parked" : ""; } catch (Exception) { return ""; } }
            string r = "";
            try
            {
                if (sFoGen != FarSwGen()) FoRefresh();
                if (what == "d12") { string e = FarObjApply.D12(); r = e.Length == 0 ? "ok" : "FAILED " + e; }
                else if (what == "flush") { FarSaveFlush(); r = "parked after " + FarObjModel.ParkedLots; }
                else if (what == "seed") r = FaSeed();
                else if (what.StartsWith("seed:")) r = FaSeed(ulong.Parse(what.Substring(5), System.Globalization.NumberStyles.HexNumber));
                else if (what == "seedlot") r = FaSeedLot();
                else if (what == "seeded") r = FaSeeded();
            }
            catch (Exception e) { sFoErrors++; r = "error " + e.GetType().Name; }
            FoCounters();
            r = "farapply: " + what + (r.Length > 0 ? ": " + r : "") + "; apply " + sFoApply + ", read " + sFaRead + ", rows " + FarObjApply.Rows + ", lots " + FarObjApply.Lots
                + ", replayed " + FarObjApply.Replayed + ", rearmed " + FarObjApply.Rearmed + ", removed " + FarObjApply.Removed + ", fallback " + FarObjApply.Fallback
                + ", diff " + FarObjApply.Diff + ", left " + FarObjApply.Left + ", at flush " + FarObjApply.AtFlush + ", refused " + FarObjApply.Refused + ", parked " + FarObjModel.ParkedLots
                + ", by class " + FarObjApply.ByClass[FarObjClasses.CFood] + "/" + FarObjApply.ByClass[FarObjClasses.CDish] + "/" + FarObjApply.ByClass[FarObjClasses.CTrash]
                + ", no method " + sFaNoMethod + (sFoErr1 == null ? "" : ", first error " + sFoErr1);
            DiagLine(r);
            return r;
        }
    }
}
