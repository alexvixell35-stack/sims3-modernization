using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // docs/370 §72 kCloudedTimeStatue (default off; needs kCloudedBorn + kCloudedWorldTypes). Rules in CloudedTimeStatueCore.cs.
    // Lifts the time-statue pin of the future-world mark:
    // - mark: the statue's type goes into the lot's row (ext bits 8-12); pin kept on a pick lot or when a household, selected or
    //   unknown-scope Sim uses the statue;
    // - arrival pass (CauseEffectService.BuildTimeStatues): EA's body for the live statues, then each born row's types get EA's
    //   buff on the record holder's live Sim (the only effect off the lot); the holders the pass used are kept;
    // - page-in (after the census check, beside the day replay): a statue with no sculpture and no create pending gets EA's build
    //   with the holder of the last pass (or of the load, when this session has no pass: a reload shows the save's statue);
    // - a held type changing holder pages its born lot in first (vanilla keeps the pass's holder until the next arrival); a save
    //   runs the same check first, so a reload may take the load's holders;
    // - Time Almanac "go to statue" (TimeStatueRecordData.GetStatueLotObjectGuid) gets the born lot.
    // Household: the buff goes to the Sim EA picks, with EA's call (equal to vanilla); no Sim is moved, skipped or cut.
    public static partial class Fixes
    {
        static bool sCtsHooked, sCtsGuidHooked;
        static readonly Dictionary<ulong, uint> sCtsMark = new Dictionary<ulong, uint>();     // mark session: lot -> type mask
        static Dictionary<ulong, uint> sCtsBorn;                                             // this world: born lot -> type mask (shrinks only)
        static readonly ulong[] sCtsHolder = new ulong[CloudedTimeStatueCore.kMaxType + 1];   // holder of the last pass (or of the load)
        static bool sCtsKnown;
        static int sCtsPasses;   // BuildTimeStatues calls this world (arrival pass, debug calls)
        static readonly Dictionary<ulong, bool> sCtsChangeLogged = new Dictionary<ulong, bool>();
        static int sCtsServed, sCtsReplayed, sCtsPaged, sCtsRefused;

        static bool CtsOn() { return CwtOn() && Instantiator.kCloudedTimeStatue; }

        static void ApplyCloudedTimeStatue()
        {
            sCtsHooked = Patch(typeof(CauseEffectService), "BuildTimeStatues", null, typeof(CtsHook), "BuildHook", "BuildOrig");
            sCtsGuidHooked = Patch(typeof(TimeStatueRecordData), "GetStatueLotObjectGuid", null, typeof(CtsHook), "GuidHook", "GuidOrig");
            World.OnWorldQuitEventHandler -= CtsWorldQuit;
            World.OnWorldQuitEventHandler += CtsWorldQuit;
        }

        static void CtsWorldQuit(object sender, EventArgs e)
        {
            sCtsBorn = null; sCtsKnown = false; sCtsPasses = 0; sCtsChangeLogged.Clear();
            sCtsServed = sCtsReplayed = sCtsPaged = sCtsRefused = 0;
            Array.Clear(sCtsHolder, 0, sCtsHolder.Length);
        }

        static ulong CtsHolderNow(int type)
        {
            TimeStatueRecordData r = CauseEffectService.GetTimeStatueData((TimeStatueType)type);
            return r == null ? 0 : r.GetCurrentRecordHolderId();
        }

        static void CtsKnow()
        {
            if (sCtsKnown) return;
            for (int t = 1; t <= CloudedTimeStatueCore.kMaxType; t++) sCtsHolder[t] = CtsHolderNow(t);
            sCtsKnown = true;
        }

        // ---- mark ----

        // CwtPin's statue pin: true = lifted, the type recorded for the lot's row
        static bool CtsLift(GameObject g)
        {
            ITimeStatue ts = g as ITimeStatue;
            if (ts == null || !CtsOn() || !sCtsHooked || g.LotCurrent == null) return false;
            ulong id = g.LotCurrent.LotId;
            bool used = false;
            try { foreach (Sim s in g.ActorsUsingMe) if (IsPlayerSim(s)) { used = true; break; } } catch (Exception) { used = true; }
            int type = (int)ts.GetTimeStatueType();
            string why = CloudedTimeStatueCore.Pin(sCwtPick.ContainsKey(id), type, used);
            if (why != null) { sCtsRefused++; DiagLine("cloudedtimestatue: refused lot=0x" + id.ToString("X16") + " type=" + type + " why=" + why); return false; }
            uint m; sCtsMark.TryGetValue(id, out m);
            sCtsMark[id] = m | CloudedTimeStatueCore.TypeBit(type);
            return true;
        }

        static uint CtsRow(ulong id) { uint m; return sCtsMark.TryGetValue(id, out m) ? CloudedTimeStatueCore.Row(m) : 0u; }

        // ---- born lots of this world ----

        static Dictionary<ulong, uint> CtsBornLots()
        {
            if (sCtsBorn != null) return sCtsBorn;
            sCtsBorn = new Dictionary<ulong, uint>();
            int n = CbCount();
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedNative.Id(i);
                uint m = CloudedTimeStatueCore.RowMask(CwtRowOf(id));
                if (m != 0) sCtsBorn[id] = m;
            }
            if (sCtsBorn.Count > 0) DiagLine("cloudedtimestatue: born statue lots=" + sCtsBorn.Count);
            return sCtsBorn;
        }

        // once a frame (CbStep) and before a save: a held type whose holder changed pages its born lot in
        static void CtsTick()
        {
            if (!CtsOn() || !GameUtils.IsFutureWorld()) return;
            Dictionary<ulong, uint> born = CtsBornLots();
            if (born.Count == 0) return;
            CtsKnow();
            List<ulong> ids = new List<ulong>(born.Keys);
            foreach (ulong id in ids)
            {
                if (CbIndex(id) < 0) { born.Remove(id); continue; }
                uint m = born[id];
                for (int t = 1; t <= CloudedTimeStatueCore.kMaxType; t++)
                {
                    if ((m & CloudedTimeStatueCore.TypeBit(t)) == 0) continue;
                    ulong now = CtsHolderNow(t);
                    if (!CloudedTimeStatueCore.PageInOnChange(sCtsKnown, sCtsHolder[t], now)) continue;
                    if (!sCtsChangeLogged.ContainsKey(id)) { sCtsChangeLogged[id] = true; DiagLine("cloudedtimestatue: holder changed type=" + t + " lot=0x" + id.ToString("X16") + ", page-in first"); }
                    if (!CbBackedOff(id) && CbPageIn(id, "time statue holder changed")) sCtsPaged++;
                    break;
                }
            }
        }

        // ---- statue object ----

        static FieldInfo CtsField(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }
        static ObjectGuid CtsGuid(object o, string name) { FieldInfo f = CtsField(o.GetType(), name); return f == null ? ObjectGuid.InvalidObjectGuid : (ObjectGuid)f.GetValue(o); }
        static GameObject CtsSculpture(ITimeStatue ts) { ObjectGuid g = CtsGuid(ts, "mStatue"); return g == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject<GameObject>(g); }
        static bool CtsIsProxy(InteractionObjectPair p) { return p != null && p.InteractionDefinition != null && p.InteractionDefinition.GetType().FullName.Contains("StatueInteractionProxy"); }
        static int CtsProxies(GameObject s)
        {
            int n = 0;
            if (s == null || s.Interactions == null) return 0;
            foreach (InteractionObjectPair p in s.Interactions) if (CtsIsProxy(p)) n++;
            return n;
        }

        // EA's holder lookup (BuildTimeStatues): full description, else the mini one unpacked (mini = true: dispose after use)
        static SimDescription CtsResolve(ulong holder, out bool mini)
        {
            mini = false;
            SimDescription sd = SimDescription.Find(holder);
            if (sd != null) return sd;
            MiniSimDescription m = MiniSimDescription.Find(holder);
            if (m == null) return null;
            mini = true;
            return m.UnpackSim(false);
        }

        static void CtsBuff(Sim s, int type)
        {
            if (s == null || s.BuffManager == null) return;
            switch ((TimeStatueType)type)
            {
                case TimeStatueType.TimeKeeper: s.BuffManager.AddElement(BuffNames.HonoredTimeKeeper, Origin.FromTimeStatue); break;
                case TimeStatueType.ParentOfRobotics: s.BuffManager.AddElement(BuffNames.HonoredRoboticist, Origin.FromTimeStatue); break;
                case TimeStatueType.Entertainer: s.BuffManager.AddElement(BuffNames.HonoredEntertainer, Origin.FromTimeStatue); break;
                case TimeStatueType.Philanthropist: s.BuffManager.AddElement(BuffNames.HonoredPhilanthropist, Origin.FromTimeStatue); break;
                case TimeStatueType.Trendsetter: s.BuffManager.AddElement(BuffNames.Trendsetter, Origin.FromTimeStatue); break;
            }
        }

        // page-in, after the census check: EA's build for the live statues of a lot that was born through the pass (or the load)
        static void CtsReplay(Lot lot, ulong id)
        {
            if (!CtsOn() || lot == null || !GameUtils.IsFutureWorld()) return;
            string step = "begin";
            try
            {
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    ITimeStatue ts = g as ITimeStatue;
                    if (ts == null) continue;
                    CtsKnow();
                    int type = (int)ts.GetTimeStatueType();
                    ulong holder = type >= 1 && type <= CloudedTimeStatueCore.kMaxType ? sCtsHolder[type] : 0;
                    bool pending = CtsGuid(ts, "mCreateTask") != ObjectGuid.InvalidObjectGuid;
                    if (!CloudedTimeStatueCore.Replay(true, true, sCtsKnown, holder, CtsSculpture(ts) != null, pending)) continue;
                    bool mini;
                    step = "resolve";
                    SimDescription sd = CtsResolve(holder, out mini);
                    if (sd == null) { DiagLine("cloudedtimestatue: replay lot=0x" + id.ToString("X16") + " type=" + type + " holder unresolved (EA skips it too)"); continue; }
                    step = "build";
                    // EA's create branch, run now instead of on the next simulator pass so a save right after the page-in holds it
                    if (CloudedTimeStatueCore.Create(pending, holder, ts.GetRepresentedSimId()))
                    {
                        SimOutfit outfit = sd.GetOutfit(OutfitCategories.Everyday, 0);
                        MethodInfo create = g.GetType().GetMethod("CreateStatue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                        if (outfit != null && create != null) create.Invoke(g, new object[] { new Sims3.UI.Tuple(sd, outfit.Key) });
                        else if (outfit != null) ts.BuildStatue(sd);   // shortcut: async EA path if CreateStatue is renamed; a save in between misses it
                    }
                    else ts.BuildStatue(sd);
                    // vanilla's sculpture has one proxy per BuildStatue of this world: CreateStatue added one, EA's re-add branch the rest
                    GameObject sc = CtsSculpture(ts);
                    if (sc != null && sc.Interactions != null && ts.GetRepresentedSimId() == holder)   // a failed sculpture leaves EA's retry to later passes
                    {
                        sc.Interactions.RemoveAll(CtsIsProxy);
                        for (int i = 0; i < CloudedTimeStatueCore.ProxiesAfterReplay(sCtsPasses); i++) ts.BuildStatue(sd);
                    }
                    sCtsReplayed++;
                    DiagLine("cloudedtimestatue: replay lot=0x" + id.ToString("X16") + " type=" + type + " built=" + (CtsSculpture(ts) != null ? 1 : 0) + " n=" + sCtsReplayed);
                    if (mini) sd.Dispose();
                }
            }
            catch (Exception x) { DiagLine("cloudedtimestatue: replay lot=0x" + id.ToString("X16") + " step " + step + " threw " + x.GetType().Name + ": " + x.Message); }
        }

        public class CtsHook
        {
            // CauseEffectService.BuildTimeStatues: EA's body for the live statues, then each born row's types get EA's buff on the record
            // holder's live Sim; the holders it used are kept for the page-in replay
            public void BuildHook()
            {
                if (!CtsOn() || !GameUtils.IsFutureWorld()) { BuildOrig(); return; }
                int served = 0;
                try { for (int t = 1; t <= CloudedTimeStatueCore.kMaxType; t++) sCtsHolder[t] = CtsHolderNow(t); sCtsKnown = true; }
                catch (Exception x) { DiagLine("cloudedtimestatue: pass holders threw " + x.GetType().Name); }
                BuildOrig();
                sCtsPasses++;
                try
                {
                    foreach (KeyValuePair<ulong, uint> kv in CtsBornLots())
                    {
                        if (CbIndex(kv.Key) < 0) continue;   // paged in since: its live statue was in EA's loop
                        for (int t = 1; t <= CloudedTimeStatueCore.kMaxType; t++)
                        {
                            if ((kv.Value & CloudedTimeStatueCore.TypeBit(t)) == 0) continue;
                            // a mini holder's unpacked description has no Sim: EA's buff reaches only a live Sim, so no unpack here
                            SimDescription sd = SimDescription.Find(sCtsHolder[t]);
                            if (sd != null) CtsBuff(sd.CreatedSim, t);
                            served++;
                        }
                    }
                }
                catch (Exception x) { DiagLine("cloudedtimestatue: pass threw " + x.GetType().Name + ": " + x.Message); }
                sCtsServed += served;
                DiagLine("cloudedtimestatue: pass served=" + served + " born-lots=" + CtsBornLots().Count);
            }
            public void BuildOrig() { } // receives CauseEffectService.BuildTimeStatues's original body

            // Time Almanac "go to statue": EA's answer, else the born lot whose row holds this type
            public ObjectGuid GuidHook()
            {
                ObjectGuid g = GuidOrig();
                if (g != ObjectGuid.InvalidObjectGuid || !CtsOn()) return g;
                try
                {
                    FieldInfo f = CtsField(GetType(), "mType");
                    int type = f == null ? 0 : (int)f.GetValue(this);
                    foreach (KeyValuePair<ulong, uint> kv in CtsBornLots())
                        if (CbIndex(kv.Key) >= 0 && (kv.Value & CloudedTimeStatueCore.TypeBit(type)) != 0)
                        { Lot lot = LotManager.GetLot(kv.Key); if (lot != null) return lot.ObjectId; }
                }
                catch (Exception) { }
                return g;
            }
            public ObjectGuid GuidOrig() { return ObjectGuid.InvalidObjectGuid; } // receives TimeStatueRecordData.GetStatueLotObjectGuid's original body
        }

        // harness (reflect_call Ts3Fixes.Fixes.CloudedTimeStatueCheck): state | verify | build | pagein | unresolve:<type>
        public static string CloudedTimeStatueCheck(string op)
        {
            string r;
            try { r = CtsCheck(op ?? ""); } catch (Exception x) { r = "cloudedtimestatue: " + op + " threw " + x.GetType().Name + ": " + x.Message; }
            DiagLine(r);
            return r;
        }

        static string CtsCheck(string op)
        {
            if (op == "build") { CauseEffectService.GetInstance().BuildTimeStatues(); op = "verify"; }
            if (op == "pagein")
            {
                int n = 0, ok = 0;
                foreach (ulong id in new List<ulong>(CtsBornLots().Keys)) if (CbIndex(id) >= 0) { n++; if (CbPageIn(id, "harness timestatue")) ok++; }
                return "cloudedtimestatue: pagein lots " + n + " in " + ok;
            }
            if (op.StartsWith("unresolve:"))
            {
                // harness: an inactive statue = a record holder EA cannot find (BuildTimeStatues skips it); run on the home world before the trip
                int t = int.Parse(op.Substring(10));
                TimeStatueRecordData rec = CauseEffectService.GetTimeStatueData((TimeStatueType)t);
                FieldInfo f = CtsField(rec.GetType(), "mRecordHolderId");
                f.SetValue(rec, 1UL);
                return "cloudedtimestatue: unresolve type=" + t + " holder=" + rec.GetCurrentRecordHolderId();
            }
            // state / verify: every live statue against what vanilla's last pass left (holder known: built with it, one proxy)
            if (GameUtils.IsFutureWorld()) CtsKnow();   // a reload: the load's holders (a held holder change paged its lot in before the save)
            int statues = 0, equal = 0, differs = 0, held = 0;
            string lines = "";
            foreach (KeyValuePair<ulong, uint> kv in CtsBornLots()) if (CbIndex(kv.Key) >= 0) held++;
            foreach (ITimeStatue ts in Queries.GetObjects<ITimeStatue>())
            {
                statues++;
                int type = (int)ts.GetTimeStatueType();
                GameObject s = CtsSculpture(ts);
                ulong want = sCtsKnown && type >= 1 && type <= CloudedTimeStatueCore.kMaxType ? sCtsHolder[type] : 0;
                bool mini = false;
                SimDescription sd = want == 0 ? null : CtsResolve(want, out mini);
                if (sd != null && mini) sd.Dispose();
                bool built = s != null && ts.GetRepresentedSimId() == want && CtsProxies(s) == CloudedTimeStatueCore.ProxiesAfterReplay(sCtsPasses);
                bool same = sd == null ? s == null || ts.GetRepresentedSimId() != want : built;
                if (!sCtsKnown) same = true;   // not a future world: nothing to compare
                if (same) equal++; else differs++;
                if (op == "state" || !same)
                    lines += " [type=" + type + " lot=0x" + (ts.LotCurrent == null ? 0UL : ts.LotCurrent.LotId).ToString("X16") + " shown=" + ts.GetRepresentedSimId()
                        + " want=" + want + " sculpture=" + (s != null ? 1 : 0) + " proxies=" + CtsProxies(s) + "]";
            }
            return (op == "state" ? "cloudedtimestatue: state statues " : "cloudedtimestatue: verify statues ") + statues + " equal " + equal + " differs " + differs + " held " + held
                + " served " + sCtsServed + " replayed " + sCtsReplayed + " passes " + sCtsPasses + " paged " + sCtsPaged + " refused " + sCtsRefused + lines;
        }
    }
}
