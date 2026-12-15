using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §165 EP census (EA laptop fix2 triage, 2026-12-09). Census only: nothing here changes what EA does to a Sim or an
    // object; the hooks record ids and run EA's body unchanged. Rules in CloudedEpCensusCore (pure, selftest epcensus).
    // A: a Spirit made this session by SpiritMaker.MakeSpiritFromSpawner (EA's random spawner roll, 10 % day / 25 % night) is a
    //    random object, out of count, census and worth at every end, and out of the native-only key list. A Spirit loaded from a
    //    save, or made by a career / Sim interaction, has no origin record and still counts.
    // D: a SocialJig whose startup ran after EA's world start (EA's social placement; Jig.ExportContent returns false, so a jig is
    //    never saved [verified, decompiled Jig.cs]) is Sim-bound transient content; one started during the world load counts.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, int> sCbTransient = new Dictionary<ulong, int>();   // object id -> origin, cleared at world quit
        static int sCbSpiritSpawner;   // > 0 inside EA's MakeSpiritFromSpawner

        static void ApplyCloudedEpCensus()
        {
            Patch(typeof(SpiritMaker), "MakeSpiritFromSpawner", new Type[] { typeof(Lot) }, typeof(CbSpiritHooks), "FromSpawnerHook", "FromSpawnerOrig");
            Patch(typeof(SpiritMaker), "MakeSpirit", new Type[] { typeof(Lot), typeof(bool), typeof(ISpirit).MakeByRefType(), typeof(bool) }, typeof(CbSpiritHooks), "MakeHook", "MakeOrig");
            Patch(typeof(SocialJig), "OnStartup", Type.EmptyTypes, typeof(CbJigHook), "StartHook", "StartOrig");
            Patch(typeof(FirefighterPole), "OnStartup", Type.EmptyTypes, typeof(CbPoleHook), "StartHook", "StartOrig");   // §198 (tag only)
        }

        static void CbTransientAdd(ulong id, int origin)
        {
            if (id != 0 && ShortcutOn("cloudedborn")) sCbTransient[id] = origin;
        }

        static bool CbTransientObj(GameObject g)
        {
            int o;
            if (g == null || !sCbTransient.TryGetValue(g.ObjectId.Value, out o)) return false;
            return CloudedEpCensusCore.TransientOut(o, g is Sims3.Gameplay.Objects.Spawners.Spirit, g is SocialJig);
        }

        // native-only entry (no script proxy): a recorded spawner Spirit stays out of the key list (the class is the origin's)
        static bool CbTransientNative(ulong id)
        {
            int o;
            return sCbTransient.TryGetValue(id, out o) && CloudedEpCensusCore.TransientOut(o, o == CloudedEpCensusCore.kOriginSpawnerSpirit, false);
        }

        public static class CbSpiritHooks
        {
            public static bool FromSpawnerHook(Lot lot)
            {
                sCbSpiritSpawner++;
                try { return FromSpawnerOrig(lot); }
                finally { sCbSpiritSpawner--; }
            }
            public static bool FromSpawnerOrig(Lot lot) { return lot == null; } // receives SpiritMaker.MakeSpiritFromSpawner
            public static bool MakeHook(Lot lot, bool setHidden, out ISpirit spirit, bool allowMovement)
            {
                bool r = MakeOrig(lot, setHidden, out spirit, allowMovement);
                try { if (r && spirit != null && sCbSpiritSpawner > 0) CbTransientAdd(spirit.ObjectId.Value, CloudedEpCensusCore.kOriginSpawnerSpirit); }
                catch (ResetException) { throw; }
                catch (Exception) { }
                return r;
            }
            public static bool MakeOrig(Lot lot, bool setHidden, out ISpirit spirit, bool allowMovement) { spirit = null; return setHidden && allowMovement && lot == null; } // receives SpiritMaker.MakeSpirit (4 args)
        }

        public abstract class CbJigHook : SocialJig
        {
            public void StartHook()
            {
                StartOrig();
                try { if (sCbWorldStarted) CbTransientAdd(ObjectId.Value, CloudedEpCensusCore.kOriginSocialJig); }
                catch (ResetException) { throw; }
                catch (Exception) { }
            }
            public void StartOrig() { } // receives SocialJig.OnStartup
        }

        // docs/370 §198: objects made inside a FirefighterPole's own OnStartup (its FirefighterPoleRim, EP2) are paired to that pole.
        // Vanilla load runs the same startup, so the born mark (before it) holds 3 poles and 0 rims and the page-in 3 rims more.
        internal static ulong sFpPole;   // pole id while its OnStartup runs (0 = none)
        internal static readonly Dictionary<ulong, ulong> sFpKids = new Dictionary<ulong, ulong>();   // made object id -> pole id; cleared at world load
        public abstract class CbPoleHook : FirefighterPole
        {
            public void StartHook()
            {
                ulong was = sFpPole; sFpPole = ObjectId.Value;
                try { StartOrig(); } finally { sFpPole = was; }
            }
            public void StartOrig() { } // receives FirefighterPole.OnStartup
        }
        static bool CbPoleKidOut(GameObject g)
        {
            ulong pole;
            if (!sFpKids.TryGetValue(g.ObjectId.Value, out pole)) return false;
            GameObject p = GameObject.GetObject<GameObject>(new ObjectGuid(pole));
            return CloudedEpCensusCore.StartupChildOut(true, p is FirefighterPole && !p.HasBeenDestroyed);
        }

        // C: every reflection call of an EA instance method in the clouded replays goes through here (docs/370 §165 C)
        static void CbInvoke0(object o, MethodInfo m)
        {
            if (CloudedEpCensusCore.BindCall(m.IsStatic, m.ReturnType == typeof(void), m.GetParameters().Length, o != null)) ((CbVoidFn)Bind(typeof(CbVoidFn), o, m))();
            else m.Invoke(o, null);
        }

        // §182 / §183 / §184: objects that are no lot content at any end (census only; no Sim is touched, household lots are never born)
        static readonly Dictionary<ulong, bool> sCbStationLate = new Dictionary<ulong, bool>();   // station ids marked assembly-pending with no piece
        static bool CbLateObj(GameObject g)
        {
            if (g == null) return false;
            if (g is Sims3.Gameplay.Objects.Spawners.Spirit) return CloudedEpCensusCore.LooseSpiritOut(true, g.Parent != null);
            if (g is Sims3.Gameplay.Core.Null)
            {
                bool key = false;
                try { key = World.ObjectGetProductKey(g.ObjectId).InstanceId == 0x37F; } catch (Exception) { }
                return CloudedEpCensusCore.FootprintOut(true, key, (g.GetHiddenFlags() & HiddenFlags.Model) != 0, g.Parent != null);
            }
            if (CbPoleKidOut(g)) return true;   // §198
            MultiGameObjectBase b = g.Parent as MultiGameObjectBase;
            return b != null && CloudedEpCensusCore.StationPieceOut(g is MultiGameObjectPiece, true, sCbStationLate.ContainsKey(b.ObjectId.Value));
        }

        // diag: which object CbLateObj takes out of the count (class, id, product key, what holds it); its creator is the clouded-create line
        static string CbLateName(GameObject g)
        {
            string key = "?";
            try { key = World.ObjectGetProductKey(g.ObjectId).InstanceId.ToString("X"); } catch (Exception) { }
            return g.GetType().FullName + " 0x" + g.ObjectId.Value.ToString("X16") + " key=" + key + " hidden=" + (int)g.GetHiddenFlags() + " parent=" + (g.Parent == null ? "none" : g.Parent.GetType().Name);
        }

        // B: ids of the lot's objects (before / after the treasure roll)
        static List<ulong> CbLotObjIds(Lot lot)
        {
            List<ulong> l = new List<ulong>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null) l.Add(g.ObjectId.Value);
            return l;
        }

        // E (docs/370 §165): MultiGameObjectBase stations per marked lot (SU GroupScienceStation): EA's 0-minute alarm assembles
        // the pieces after the mark, so the first ids check sees them as new. Read only; cleared with the mark (CiMarkClear).
        static readonly Dictionary<ulong, List<CloudedEpCensusCore.Station>> sCbStations = new Dictionary<ulong, List<CloudedEpCensusCore.Station>>();
        static readonly FieldInfo sCbMgPieces = typeof(MultiGameObjectBase).GetField("mAdditionalPieces", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sCbMgPending = typeof(MultiGameObjectBase).GetField("mAssemblyRequired", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void CbStationsMark(Lot lot)
        {
            try
            {
                List<CloudedEpCensusCore.Station> l = null;
                foreach (MultiGameObjectBase b in lot.GetObjects<MultiGameObjectBase>())
                {
                    if (b == null) continue;
                    CloudedEpCensusCore.Station s = CbStation(b);
                    s.MarkPending = (bool)sCbMgPending.GetValue(b);
                    s.MarkPieces.AddRange(s.Contained.FindAll(delegate (ulong v) { return v != 0; }));
                    s.Slots.Clear(); s.Contained.Clear();
                    if (s.MarkPending && s.MarkPieces.Count == 0) sCbStationLate[s.Id] = true; else sCbStationLate.Remove(s.Id);   // §182
                    if (l == null) l = new List<CloudedEpCensusCore.Station>();
                    l.Add(s);
                }
                if (l != null) sCbStations[lot.LotId] = l; else sCbStations.Remove(lot.LotId);
            }
            catch (ResetException) { throw; }
            catch (Exception x) { sCbStations.Remove(lot.LotId); DiagLine("cloudedborn: station mark threw " + x.GetType().Name); }
        }

        static CloudedEpCensusCore.Station CbStation(MultiGameObjectBase b)
        {
            CloudedEpCensusCore.Station s = new CloudedEpCensusCore.Station();
            s.Id = b.ObjectId.Value;
            System.Collections.IList pieces = sCbMgPieces.GetValue(b) as System.Collections.IList;
            if (pieces != null) foreach (object o in pieces)
            {
                ObjectPieceInfo p = (ObjectPieceInfo)o;
                GameObject c = b.GetContainedObject(p.Slot) as GameObject;
                s.Slots.Add(p.InstantiatedObjectId.Value);
                s.Contained.Add(c == null ? 0UL : c.ObjectId.Value);
            }
            return s;
        }

        // E: now-ids of the lot that are EA's station (re)assembly, or null (no station / rule refused: the lot stays exact)
        static List<ulong> CbStationsNow(ulong id, List<ulong> want, List<ulong> ids, List<ulong> markDrop)
        {
            List<CloudedEpCensusCore.Station> marked;
            if (want == null || ids == null || !sCbStations.TryGetValue(id, out marked)) return null;
            try
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null) return null;
                List<CloudedEpCensusCore.Station> now = new List<CloudedEpCensusCore.Station>();
                foreach (CloudedEpCensusCore.Station m in marked)
                {
                    MultiGameObjectBase b = GameObject.GetObject(new ObjectGuid(m.Id)) as MultiGameObjectBase;
                    if (b == null) return null;
                    CloudedEpCensusCore.Station s = CbStation(b);
                    s.MarkPending = m.MarkPending; s.MarkPieces = m.MarkPieces;
                    now.Add(s);
                }
                int pieces = 0;
                foreach (ulong v in ids) if (GameObject.GetObject(new ObjectGuid(v)) is MultiGameObjectPiece) pieces++;
                List<ulong> late = new List<ulong>();   // §197: slot pieces the census keeps out (station late at the mark)
                foreach (CloudedEpCensusCore.Station q in now) foreach (ulong v in q.Slots) { GameObject go = GameObject.GetObject(new ObjectGuid(v)); if (go != null && CbLateObj(go)) late.Add(v); }
                List<ulong> r = CloudedEpCensusCore.StationRemade(want, ids, now, pieces, markDrop, late);
                string why = r == null ? CloudedEpCensusCore.StationWhy(want, ids, now) : "";
                int mp = 0, mpend = 0; foreach (CloudedEpCensusCore.Station q in now) { mp += q.MarkPieces.Count; if (q.MarkPending) mpend++; }
                CbDiag("clouded-ids: station lot=0x" + id.ToString("X16") + " stations=" + now.Count + " pieces=" + pieces + " remade=" + (r != null ? r.Count.ToString() : why == "pending" && pieces == 0 ? "pending" : "refused") + (r == null ? " why=" + why + " markPieces=" + mp + " markPending=" + mpend : ""));
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception x) { DiagLine("clouded-ids: station check threw " + x.GetType().Name); return null; }
        }
    }
}
