using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Born cemeteries (docs/370 §71.4, switch kCloudedBornUrns, default off, needs kCloudedStableIds + cloudedborn).
    // EA builds every world-file urn's script half (its dead Sim's description, relationships, family tree) at each world load,
    // whether or not the urn's native object is created, and registers it by guid (Gameflow.ObjectGroupLoaded). On a born lot the
    // native urn is skipped, so EA registers the logic script-only under the guid (0xD77920 [verified], I-660-60a closed): that
    // registration would refuse the proxy of the urn the lot's page-in creates. So:
    //  - mark: an urn stops pinning its lot when the §65.9 rules would release it (no inventory, no claim, no ghost out, no haunt,
    //    no travel) and its description is dead with no household and no live Sim (BornDescPlayer); anything else keeps the pin;
    //  - born world load (CbWorldLoaded): every urn logic of a script object group whose guid has no native object (Objects.IsValid,
    //    native map only [verified 0x7449C0]) or is a born lot's mark id is parked: ghost alarm removed (field kept), description
    //    held and served by the §65.9 lookups (one per dead Sim id), logic detached from its group and its script-only proxy
    //    destroyed (removed at the next script tick [verified 0xD745A0 / 0xD80BC0]);
    //  - page-in (CiUrnsReattach): the urn the page-in made under that guid gets the parked logic's persisted value fields and
    //    description, EA's OnLoad step, the ghost alarm when the world file had one, its material;
    //  - save (DisposeSaveHook): parked logics are attached again for the write with their guid and description, so the save holds
    //    what vanilla holds (no mod data); detached again once the save is done. The reload parks them again.
    // Household, selected and unknown-scope Sims: a description of any other shape keeps its urn's lot pinned at the mark.
    public static partial class Fixes
    {
        static bool BuOn() { return CiOn() && Instantiator.kCloudedBornUrns && !CbKeepUrnOn(); }   // docs/990 §3.5: the urn keep kind replaces this path

        sealed class BuPark
        {
            public ulong Guid; public Urnstone Logic; public IScriptObjectGroup Group; public SimDescription Desc; public bool Served, HadAlarm;
        }

        // by urn guid until its page-in; bounded by the world file's urns
        static readonly Dictionary<ulong, BuPark> sBuParked = new Dictionary<ulong, BuPark>();
        static int sBuStranded, sBuPark, sBuDup, sBuIn, sBuFail, sBuOther, sBuMarkLift, sBuMarkPin;
        static bool sBuSaveAttached;
        static Sim[] sBuMarkSims;

        static readonly FieldInfo sBuGroups = Type.GetType("ScriptCore.LoadSaveManager, ScriptCore") == null ? null
            : Type.GetType("ScriptCore.LoadSaveManager, ScriptCore").GetField("mObjectGroups", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBuLsm = Type.GetType("ScriptCore.LoadSaveManager, ScriptCore") == null ? null
            : Type.GetType("ScriptCore.LoadSaveManager, ScriptCore").GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sBuProxyId = Type.GetType("ScriptCore.ScriptProxy, ScriptCore") == null ? null
            : Type.GetType("ScriptCore.ScriptProxy, ScriptCore").GetField("mObjectId", BindingFlags.Instance | BindingFlags.NonPublic);

        // ---- mark (CldObjectPins, per object): null = the urn no longer pins its lot ----
        static void BuMarkStart() { sBuMarkSims = BuOn() ? Sims3.Gameplay.Queries.GetObjects<Sim>() : null; sBuMarkLift = sBuMarkPin = 0; }

        static string BuMarkHold(GameObject g)
        {
            Urnstone u = g as Urnstone;
            string why = u == null ? "urnstone: not an Urnstone" : BuMarkWhy(u);
            if (why == null) { sBuMarkLift++; return null; }
            sBuMarkPin++;
            if (sBuMarkPin <= 8) CbDiag("bornurn: mark pin obj=0x" + g.ObjectId.Value.ToString("X16") + " " + why);
            return "urnstone";
        }

        static string BuMarkWhy(Urnstone u)
        {
            if (sCiGhostAlarm == null || sCiUrnMaterial == null || sBuGroups == null || sBuLsm == null || sBuProxyId == null) return "urnstone: fields not found";
            SimDescription d = u.DeadSimsDescription;
            bool claimed = false, haunts = false;
            foreach (Sim s in sBuMarkSims ?? new Sim[0])
            {
                if (s == null || s.HasBeenDestroyed) continue;
                WorldBuilderDeathComponent wb = s.WorldBuilderDeath;
                if (wb != null && wb.ClaimedGrave == u.ObjectId) claimed = true;
                if (sBuWbClaimed.ContainsKey(u.ObjectId.Value)) claimed = true;   // EA removed the component before the mark (BuWbClaims)
                BuffHaunted.BuffInstanceHaunted h = s.BuffManager == null ? null : s.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
                if (h != null && h.mUrnStone == u) haunts = true;   // a haunt has a live Sim on the other end: kept loaded
            }
            bool player = true;
            try { player = d != null && CloudedIdentityCore.BornDescPlayer(Household.ActiveHousehold != null, d.IsDead, d.Household != null, d.CreatedSim != null, IsPlayerDesc(d)); }
            catch (Exception) { player = true; }
            string why = CloudedIdentityCore.UrnDecide(u.InInventory, d != null, u.MyGhost != null, claimed, player, Sims3.Gameplay.GameStates.IsTravelling, haunts, d != null && d.IsPlayableGhost, UdOn(), CiRelPlayer(d));
            if (why == CloudedIdentityCore.kUrnSkip) return "urnstone: in an inventory (its holder is born with it)";
            return why;
        }

        // ---- world-builder deaths (cost1208 mf-clouded-bornurn: game 2 "descs 9" against game 1's 11) ----
        // EA's world-start Urnstone.HandleWorldBuilderDeaths gives each world-builder corpse its claimed grave and removes the
        // WorldBuilderDeath component; a grave that is not loaded (ObjectFromId null: a born lot) makes EA remove the Sim from its
        // household and destroy it, its description lost [verified, decompiled WorldBuilderDeathProcessSim]. The mark runs after
        // that step, so its claimed check never saw a claim: the claims are read here, before EA's body, and pin their lots at
        // the mark (UrnDecide "claimed"), so the next new game loads those graves as vanilla does.
        static readonly Dictionary<ulong, bool> sBuWbClaimed = new Dictionary<ulong, bool>();

        static void BuWbClaims()
        {
            sBuWbClaimed.Clear();
            if (!BuOn()) return;
            int missing = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                WorldBuilderDeathComponent wb = s == null ? null : s.WorldBuilderDeath;
                if (wb == null) continue;
                sBuWbClaimed[wb.ClaimedGrave.Value] = true;
                if (GameObject.GetObject<Urnstone>(wb.ClaimedGrave) != null) continue;
                missing++;   // a mark list from before this fix (or a stale one) left the grave's lot born: EA destroys this Sim now
                DiagLine("bornurn: world-builder grave missing urn=0x" + wb.ClaimedGrave.Value.ToString("X16") + " sim=0x" + s.ObjectId.Value.ToString("X16"));
            }
            DiagLine("bornurn: world-builder graves " + sBuWbClaimed.Count + " missing " + missing);
        }

        public class BuWbHook
        {
            public static void Hook()
            {
                try { BuWbClaims(); } catch (Exception x) { DiagLine("bornurn: world-builder claims threw " + x.GetType().Name); }
                Orig();
            }
            public static void Orig() { } // receives the original body
        }

        // ---- born world load ----
        static void BuReset()
        {
            foreach (BuPark p in sBuParked.Values) if (p.Served && p.Desc != null) sCiHeld.Remove(p.Desc.SimDescriptionId);
            sBuParked.Clear(); sBuSaveAttached = false;
            sBuStranded = sBuPark = sBuDup = sBuIn = sBuFail = sBuOther = 0;
        }

        static void BuWorldLoaded(int bornLots)
        {
            BuReset();
            if (!BuOn() || bornLots <= 0 || BsOn()) return;   // §64.5: with kCloudedBornScriptState urns ride the generic hold and bind (CloudedBornScript.cs)
            if (sBuGroups == null || sBuLsm == null || sBuProxyId == null || sCiGhostAlarm == null) { DiagLine("bornurn: REFUSED script group fields not found"); return; }
            IDictionary groups = sBuGroups.GetValue(sBuLsm.GetValue(null)) as IDictionary;
            if (groups == null) { DiagLine("bornurn: REFUSED no script groups"); return; }
            Dictionary<ulong, bool> mark = new Dictionary<ulong, bool>();
            for (int i = 0; i < bornLots; i++) { List<ulong> ids; if (sCiMark.TryGetValue(CloudedIc.Id(i), out ids)) foreach (ulong v in ids) mark[v] = true; }
            List<BuPark> stranded = new List<BuPark>();
            Dictionary<string, int> other = new Dictionary<string, int>();
            foreach (object gv in groups.Values)
            {
                IScriptObjectGroup grp = gv as IScriptObjectGroup;
                if (grp == null || grp.AttachedObjects == null) continue;
                foreach (DictionaryEntry e in grp.AttachedObjects)
                {
                    if (!(e.Key is IScriptLogic) || !(e.Value is ulong)) continue;
                    ulong g = (ulong)e.Value;
                    if (!CloudedIdentityCore.BornStranded(g, Sims3.SimIFace.Objects.IsValid(new ObjectGuid(g)), mark.ContainsKey(g))) continue;
                    Urnstone u = e.Key as Urnstone;
                    if (u == null) { string n = e.Key.GetType().Name; int k; other.TryGetValue(n, out k); other[n] = k + 1; sBuOther++; continue; }
                    BuPark p = new BuPark(); p.Guid = g; p.Logic = u; p.Group = grp; p.Desc = u.DeadSimsDescription;
                    stranded.Add(p);
                }
            }
            sBuStranded = stranded.Count;
            // descriptions held by urns that stay bound (the duplicate guard's live side)
            Dictionary<ulong, bool> live = new Dictionary<ulong, bool>();
            Dictionary<Urnstone, bool> parkedSet = new Dictionary<Urnstone, bool>();   // docs/389 S3: one set, not a stranded scan per urn
            foreach (BuPark p in stranded) parkedSet[p.Logic] = true;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                if (u == null || u.DeadSimsDescription == null) continue;
                if (!parkedSet.ContainsKey(u)) live[u.DeadSimsDescription.SimDescriptionId] = true;
            }
            // docs/389 S3: the claimed graves once (O(S + U), U x S before). Exact: WorldBuilderDeathComponent.mUrnstoneID is set only
            // in its constructor and parking creates no Sim [verified, decompiled]. A throw while reading = null: each park reads as before.
            Dictionary<ulong, bool> claimed = null;
            try
            {
                claimed = new Dictionary<ulong, bool>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    WorldBuilderDeathComponent wb = s == null ? null : s.WorldBuilderDeath;
                    if (wb != null) claimed[wb.ClaimedGrave.Value] = true;
                }
            }
            catch (Exception) { claimed = null; }
            foreach (BuPark p in stranded) BuParkOne(p, live, claimed);
            string l = "bornurn: world load stranded " + sBuStranded + " parked " + sBuPark + " dup " + sBuDup + " failed " + sBuFail + " held " + sCiHeld.Count + " other " + sBuOther;
            foreach (KeyValuePair<string, int> kv in other) l += " " + kv.Key + "=" + kv.Value;   // world-file script halves of other classes on born lots (I-660-60c)
            ShortcutLog(l);
            DiagLine(l);
        }

        static void BuParkOne(BuPark p, Dictionary<ulong, bool> live, Dictionary<ulong, bool> claimed)
        {
            Urnstone u = p.Logic;
            try
            {
                if (p.Desc != null)
                {
                    ulong id = p.Desc.SimDescriptionId;
                    string dup = CloudedIdentityCore.BornHold(sCiHeld.ContainsKey(id), live.ContainsKey(id));
                    p.Served = dup == null;
                    if (dup != null) { sBuDup++; CbDiag("bornurn: " + dup + " desc=0x" + id.ToString("X16") + " urn=0x" + p.Guid.ToString("X16")); }
                }
                bool isClaimed = false;
                if (claimed != null) isClaimed = claimed.ContainsKey(p.Guid);
                else
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        WorldBuilderDeathComponent wb = s == null ? null : s.WorldBuilderDeath;
                        if (wb != null && wb.ClaimedGrave.Value == p.Guid) { isClaimed = true; break; }
                    }
                if (isClaimed) { sBuFail++; DiagLine("bornurn: keep urn=0x" + p.Guid.ToString("X16") + " (claimed: Dispose would destroy the Sim)"); return; }
                AlarmHandle a = (AlarmHandle)sCiGhostAlarm.GetValue(u);
                p.HadAlarm = a != AlarmHandle.kInvalidHandle;
                if (p.HadAlarm) AlarmManager.Global.RemoveAlarm(a);   // the field keeps its value: a save writes what the world file had
                u.DeadSimsDescription = null;                         // the script tick's Dispose then skips SimDescription.Dispose
                p.Group.DetachObject(u);
                Simulator.DestroyObject(new ObjectGuid(p.Guid));      // script-only: no native destroy; ids leave the host maps at the next tick
                if (p.Served) sCiHeld[p.Desc.SimDescriptionId] = p.Desc;
                sBuParked[p.Guid] = p;
                sBuPark++;
                CbDiag("bornurn: parked urn=0x" + p.Guid.ToString("X16") + " desc=0x" + (p.Desc == null ? 0 : p.Desc.SimDescriptionId).ToString("X16") + " alarm=" + (p.HadAlarm ? 1 : 0));
            }
            catch (Exception x)
            {
                sBuFail++;
                if (u.DeadSimsDescription == null) u.DeadSimsDescription = p.Desc;
                DiagLine("bornurn: park threw " + x.GetType().Name + " urn=0x" + p.Guid.ToString("X16"));
            }
        }

        // ---- page-in (CiUrnsReattach): the urn its lot's page-in made under the parked guid ----
        static void BuReattach()
        {
            if (sBuParked.Count == 0) return;
            foreach (BuPark p in new List<BuPark>(sBuParked.Values))
            {
                Urnstone f = GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid));
                if (f == null || f == p.Logic) continue;   // not back yet: stays parked, the lookups keep serving it
                sBuParked.Remove(p.Guid);
                if (p.Served) sCiHeld.Remove(p.Desc.SimDescriptionId);
                if (sBuSaveAttached) { p.Logic.DeadSimsDescription = null; try { p.Group.DetachObject(p.Logic); } catch (Exception) { } }
                try
                {
                    foreach (FieldInfo fi in typeof(Urnstone).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        if (CloudedIdentityCore.BornFieldCopies(false, fi.DeclaringType == typeof(Urnstone), fi.FieldType.IsValueType, fi.FieldType == typeof(string), fi.FieldType.Name))
                            fi.SetValue(f, fi.GetValue(p.Logic));
                    if (f.DeadSimsDescription != null && f.DeadSimsDescription != p.Desc) { sBuFail++; CbDiag("bornurn: dangling urn=0x" + p.Guid.ToString("X16") + " holds another description"); continue; }
                    f.DeadSimsDescription = p.Desc;
                    if (p.Desc != null && p.Desc.CreatedSim == null) p.Desc.Fixup();   // Urnstone.OnLoad
                    AlarmHandle a = (AlarmHandle)sCiGhostAlarm.GetValue(f);
                    if (p.HadAlarm && p.Desc != null) f.CreateAlarmSpawnGhost();      // removes a creation alarm first
                    else if (a != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(a); sCiGhostAlarm.SetValue(f, AlarmHandle.kInvalidHandle); }
                    sCiUrnMaterial.Invoke(f, null);
                    sBuIn++;
                    CbDiag("bornurn: in urn=0x" + p.Guid.ToString("X16") + " desc=0x" + (p.Desc == null ? 0 : p.Desc.SimDescriptionId).ToString("X16") + " alarm=" + (p.HadAlarm ? 1 : 0));
                }
                catch (Exception x) { sBuFail++; DiagLine("bornurn: attach threw " + x.GetType().Name + " urn=0x" + p.Guid.ToString("X16")); }
            }
        }

        // ---- save: the parked logics ride in the write as vanilla's would, then leave again ----
        static void BuSaveAttach()
        {
            if (sBuParked.Count == 0 || sBuSaveAttached) return;
            foreach (BuPark p in sBuParked.Values)
            {
                IScriptProxy px = p.Logic.Proxy;
                if (px == null) continue;
                sBuProxyId.SetValue(px, new ObjectGuid(p.Guid));   // the dead proxy reports the guid only for ScriptObjectGroup.Save
                p.Logic.DeadSimsDescription = p.Desc;
                p.Group.AttachObject(p.Logic);
            }
            sBuSaveAttached = true;
            DiagLine("bornurn: save attach " + sBuParked.Count);
        }

        static void BuSaveDetach()
        {
            if (!sBuSaveAttached) return;
            try { if (Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGameInProgress) return; } catch (Exception) { }
            foreach (BuPark p in sBuParked.Values)
            {
                p.Logic.DeadSimsDescription = null;
                p.Group.DetachObject(p.Logic);
                if (p.Logic.Proxy != null) sBuProxyId.SetValue(p.Logic.Proxy, new ObjectGuid(0));
            }
            sBuSaveAttached = false;
            DiagLine("bornurn: save detach " + sBuParked.Count);
        }

        // ---- harness op "urns": every dead Sim an urn holds (live urns + held), relationship and family-tree hash ----
        // the vanilla reference (op "urnsref", the mark game: every lot in); kept for the process session like sCiMark
        static uint sBuRefHash, sBuRefIds; static int sBuRefAlarms = -1;

        static string BuUrnsOp(bool setRef)
        {
            Dictionary<ulong, SimDescription> all = new Dictionary<ulong, SimDescription>();
            Dictionary<ulong, int> lots = new Dictionary<ulong, int>();
            int urns = 0, dupDesc = 0, alarms = 0, ghosts = 0;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                if (u == null || u.HasBeenDestroyed || u.DeadSimsDescription == null) continue;
                urns++;
                if ((AlarmHandle)sCiGhostAlarm.GetValue(u) != AlarmHandle.kInvalidHandle) alarms++;
                if (u.MyGhost != null) ghosts++;
                Lot l = u.LotCurrent; ulong lid = l == null ? 0 : l.LotId; int k; lots.TryGetValue(lid, out k); lots[lid] = k + 1;
                SimDescription prev;
                if (all.TryGetValue(u.DeadSimsDescription.SimDescriptionId, out prev) && prev != u.DeadSimsDescription) dupDesc++;
                all[u.DeadSimsDescription.SimDescriptionId] = u.DeadSimsDescription;
            }
            int heldUrns; alarms += CiHeldUrnAlarms(out heldUrns);   // parked (§71.4), script-held (§64.5) and re-cloud-held (§65.7) urns: restored at page-in
            foreach (SimDescription d in sCiHeld.Values) if (d != null && !all.ContainsKey(d.SimDescriptionId)) all[d.SimDescriptionId] = d;
            List<ulong> keys = new List<ulong>(all.Keys); keys.Sort();
            List<ulong> h = new List<ulong>();
            foreach (ulong k in keys) h.Add(BuDescHash(all[k]));
            uint hash = CloudedIdentityCore.IdHash(h), ids = CloudedIdentityCore.IdHash(keys);
            if (setRef) { sBuRefHash = hash; sBuRefIds = ids; sBuRefAlarms = alarms; }
            string re = sBuRefAlarms < 0 ? "none" : hash == sBuRefHash && ids == sBuRefIds && alarms == sBuRefAlarms ? "equal" : "differs";
            string r = "bornurn: urns ref " + re + " live " + urns + " descs " + all.Count + " dupdesc " + dupDesc + " alarms " + alarms + " ghosts " + ghosts
                + " held " + sCiHeld.Count + " parked " + sBuParked.Count + " in " + sBuIn + " failed " + sBuFail + " hash 0x" + hash.ToString("X8") + " ids 0x" + ids.ToString("X8")
                + " mark lift " + sBuMarkLift + " pin " + sBuMarkPin + " lots";
            foreach (KeyValuePair<ulong, int> kv in lots) r += " 0x" + kv.Key.ToString("X16") + ":" + kv.Value;   // per-lot urn map (game 1 census)
            DiagLine(r);
            return r;
        }

        static ulong BuDescHash(SimDescription d)
        {
            List<ulong> v = new List<ulong>();
            v.Add(d.SimDescriptionId);
            try
            {
                foreach (Relationship r in Relationship.GetRelationships(d))
                {
                    if (r == null) continue;
                    SimDescription o = r.GetOtherSimDescription(d);
                    v.Add(o == null ? 1UL : o.SimDescriptionId);
                    if (r.LTR != null) { v.Add((ulong)(long)Math.Round(r.LTR.Liking * 100f)); v.Add((ulong)(int)r.LTR.CurrentLTR); }
                }
                Genealogy g = d.Genealogy;
                if (g != null)
                {
                    foreach (Genealogy p in g.Parents) v.Add(0x100000000UL ^ BuGenId(p));
                    foreach (Genealogy c in g.Children) v.Add(0x200000000UL ^ BuGenId(c));
                    if (g.Spouse != null) v.Add(0x300000000UL ^ BuGenId(g.Spouse));
                    foreach (Sims3.UI.CAS.IGenealogy s in g.ISiblings) v.Add(0x400000000UL ^ BuGenId(s as Genealogy));
                }
            }
            catch (Exception) { v.Add(0xDEAD); }
            v.Sort();   // order-free: relationship and list order may differ after a reload
            return CloudedIdentityCore.IdHash(v);
        }

        static ulong BuGenId(Genealogy g)
        {
            Sims3.UI.CAS.IMiniSimDescription m = g == null ? null : g.IMiniSimDescription;
            return m == null ? 0 : m.SimDescriptionId;
        }
    }
}
