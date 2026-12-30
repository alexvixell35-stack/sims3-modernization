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
            public ulong Guid; public Urnstone Logic; public IScriptObjectGroup Group; public SimDescription Desc; public bool Served, HadAlarm, In; public bool Stuck, Logged, Back, Failed, NoProxy, Doomed, Gone;   // In: attached to its group for the running save; Back: its page-in made the urn, not restored yet; Failed, NoProxy: logged once
        }

        // by urn guid until its page-in; bounded by the world file's urns
        static readonly Dictionary<ulong, BuPark> sBuParked = new Dictionary<ulong, BuPark>();
        static int sBuStranded, sBuPark, sBuDup, sBuIn, sBuFail, sBuOther, sBuMarkLift, sBuMarkPin;
        static bool sBuSaveAttached;
        // urns that stayed out of a save, cleared once attached again: the write that leaves one out follows the urn rule in SgKeepWrite (copy, rename or a new name)
        static readonly List<ulong> sSgKeepUrn = new List<ulong>();   // this write: urns written without for the first time
        static Sim[] sBuMarkSims;
        static readonly FieldInfo sBuGenealogy = typeof(SimDescription).GetField("mGenealogy", BindingFlags.Instance | BindingFlags.NonPublic);   // null after SimDescription.Dispose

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
            sSgKeepUrn.Clear(); sBuMarkSims = null;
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
                u.DeadSimsDescription = null;                         // the script tick's Dispose then skips SimDescription.Dispose
                p.Group.DetachObject(u);
                // recorded as soon as it is detached: a throw after this must not lose the urn
                if (p.Served) sCiHeld[p.Desc.SimDescriptionId] = p.Desc;
                sBuParked[p.Guid] = p;
                sBuPark++;
                if (p.HadAlarm) AlarmManager.Global.RemoveAlarm(a);   // after the detach, which can throw; the field keeps its value: a save writes what the world file had
                Simulator.DestroyObject(new ObjectGuid(p.Guid));      // script-only: no native destroy; ids leave the host maps at the next tick
                CbDiag("bornurn: parked urn=0x" + p.Guid.ToString("X16") + " desc=0x" + (p.Desc == null ? 0 : p.Desc.SimDescriptionId).ToString("X16") + " alarm=" + (p.HadAlarm ? 1 : 0));
            }
            catch (Exception x)
            {
                // a ResetException is not rethrown: CbWorldLoaded's own catch would swallow it and the other urns would stay unparked
                sBuFail++;
                if (!sBuParked.ContainsKey(p.Guid) && u.DeadSimsDescription == null) u.DeadSimsDescription = p.Desc;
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
                if (f == null || f == p.Logic) { p.Back = false; continue; }   // not back yet: stays parked, the lookups keep serving it
                p.Back = true;   // BuSaveAttach leaves it out until restored: the park and the urn share the guid
                if (p.Guid == sBuTestBreak) continue;   // harness "urnbreak": stays parked and unattached
                // a detach that throws keeps the park: forgetting it would let a later save carry the urn twice. BuSaveDetach tries again
                if (p.In || p.Stuck) { BuUnattach(p); if (p.Stuck) continue; }
                try   // the park goes only once the restore worked: tried again every frame until then, logged once
                {
                    // linked before the copy: a later throw leaves the urn holding its Sim
                    if (f.DeadSimsDescription != null && f.DeadSimsDescription != p.Desc) { BuRestoreFailed(p, "the urn holds another description"); continue; }
                    f.DeadSimsDescription = p.Desc;
                    foreach (FieldInfo fi in typeof(Urnstone).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        if (CloudedIdentityCore.BornFieldCopies(false, fi.DeclaringType == typeof(Urnstone), fi.FieldType.IsValueType, fi.FieldType == typeof(string), fi.FieldType.Name))
                            fi.SetValue(f, fi.GetValue(p.Logic));
                    if (p.Desc != null && p.Desc.CreatedSim == null && !BuDisposed(p.Desc)) p.Desc.Fixup();   // Urnstone.OnLoad
                    AlarmHandle a = (AlarmHandle)sCiGhostAlarm.GetValue(f);
                    if (p.HadAlarm && p.Desc != null) f.CreateAlarmSpawnGhost();      // removes a creation alarm first
                    else if (a != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(a); sCiGhostAlarm.SetValue(f, AlarmHandle.kInvalidHandle); }
                    sCiUrnMaterial.Invoke(f, null);
                    sBuParked.Remove(p.Guid);
                    if (p.Served) sCiHeld.Remove(p.Desc.SimDescriptionId);
                    sBuIn++;
                    CbDiag("bornurn: in urn=0x" + p.Guid.ToString("X16") + " desc=0x" + (p.Desc == null ? 0 : p.Desc.SimDescriptionId).ToString("X16") + " alarm=" + (p.HadAlarm ? 1 : 0));
                }
                catch (Exception x) { BuRestoreFailed(p, "attach threw " + x.GetType().Name); }
            }
        }

        static void BuRestoreFailed(BuPark p, string why)
        {
            if (p.Failed) return;
            p.Failed = true; sBuFail++; PatchCounters()[9690]++;
            string l = "bornurn: not restored, stays parked (" + why + ") urn=0x" + p.Guid.ToString("X16");
            ShortcutLog(l); DiagLine(l);
        }

        // ---- save: the parked logics ride in the write as vanilla's would, then leave again ----
        // Urns hold dead Sims: one that cannot attach is undone and logged, the others still ride, and BuSaveRefuse keeps the old save
        static void BuSaveAttach()
        {
            int n = 0;
            foreach (BuPark p in sBuParked.Values)
            {
                IScriptProxy px = p.Logic.Proxy;
                if (p.In || p.Back) continue;
                if (px == null)
                {
                    if (!p.NoProxy) { p.NoProxy = true; PatchCounters()[9689]++; string l = "bornurn: parked urn without a proxy, not attached urn=0x" + p.Guid.ToString("X16"); ShortcutLog(l); DiagLine(l); }
                    continue;
                }
                if (p.Stuck) BuUnattach(p);
                for (int i = 0; i < 2 && !p.In && !p.Stuck; i++)   // stuck: it may still be attached, a second attach could double it
                    try
                    {
                        sBuProxyId.SetValue(px, new ObjectGuid(p.Guid));   // the dead proxy reports the guid only for ScriptObjectGroup.Save
                        p.Logic.DeadSimsDescription = p.Desc;
                        p.Group.AttachObject(p.Logic);
                        p.In = true; sBuSaveAttached = true; n++;
                    }
                    catch (Exception x)
                    {
                        string l = "bornurn: save attach threw " + x.GetType().Name + " urn=0x" + p.Guid.ToString("X16") + " try=" + (i + 1);
                        ShortcutLog(l); DiagLine(l);
                        BuUnattach(p);
                    }
            }
            if (n > 0) DiagLine("bornurn: save attach " + n);
        }

        static void BuUnattach(BuPark p)
        {
            try { p.Group.DetachObject(p.Logic); }
            catch (Exception x)
            {   // still attached as far as we know: keeps its description and guid, BuSaveDetach tries again
                p.Stuck = true; sBuSaveAttached = true;
                if (!p.Logged) { p.Logged = true; DiagLine("bornurn: detach threw " + x.GetType().Name + " urn=0x" + p.Guid.ToString("X16")); }   // retried every frame
                return;
            }
            p.In = p.Stuck = false;
            try { p.Logic.DeadSimsDescription = null; }
            catch (Exception x) { DiagLine("bornurn: description reset threw " + x.GetType().Name + " urn=0x" + p.Guid.ToString("X16")); }
            try { if (p.Logic.Proxy != null) sBuProxyId.SetValue(p.Logic.Proxy, new ObjectGuid(0)); }
            catch (Exception x) { DiagLine("bornurn: id reset threw " + x.GetType().Name + " urn=0x" + p.Guid.ToString("X16")); }
        }

        static void BuSaveDetach()
        {
            if (!sBuSaveAttached) return;
            try { if (Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGameInProgress) return; } catch (Exception) { }
            int n = 0;
            bool left = false, freed = false;
            foreach (BuPark p in sBuParked.Values)
                if (p.In || p.Stuck) { bool stuck = p.Stuck; BuUnattach(p); if (p.In || p.Stuck) left = true; else { n++; freed |= stuck; } }
            sBuSaveAttached = left;
            if (n > 0) DiagLine("bornurn: save detach " + n);   // nothing while every detach still throws
            if (freed) BuReattach();   // its page-in may have passed it over
        }

        // the write's refusal while a parked urn is not attached, as for a lot without its scripts: once, with the reason; later saves
        // follow the urn rule in SgKeepWrite: the old file is copied, a town move's renamed, else the save takes a new name
        static bool BuSaveRefuse(bool travel, string kind) { if (kind == CloudedSaveGuardCore.kHold) { sSgKeepUrn.Clear(); return !sSgOff && BuTripRefuse(); } return SgChecked(kSgUrnThrew, "urn check", travel, kind, delegate { return BuSaveRefuseRun(travel, kind); }); }
        static bool BuSaveRefuseRun(bool travel, string kind)
        {
            sSgKeepUrn.Clear();   // this write
            if (kind != CloudedSaveGuardCore.kHold) BuUnmark();   // a trip that never saved leaves no mark behind
            if (kind == CloudedSaveGuardCore.kHold || sSgOff) return false;   // a hold goes to BuTripRefuse in BuSaveRefuse
            // a written save: broken NPC urns are marked, SgKeepWrite destroys them (Rodney 2026-12-24); they neither refuse nor need a copy
            if (BuDestroyArmed()) try { BuLastTry(); }
                catch (Exception x) { DiagLine("bornurn: last try threw " + x.GetType().Name); }
            int left = 0;
            foreach (BuPark p in sBuParked.Values)
            {
                if (p.In) { SgUrnBack(p.Guid); continue; }
                if (p.Doomed || !p.Failed && BuUrnHolds(p, GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid)))) { if (!p.Doomed) SgUrnBack(p.Guid); continue; }   // a linked urn saves by itself
                left++;
                sSgKeepUrn.Add(p.Guid);   // never refused: SgKeepWrite copies the old save first and warns
            }
            if (left == 0) return false;
            string l = "bornurn: " + kind + " save written without " + left + " parked urns";
            ShortcutLog(l); DiagLine(l);
            foreach (BuPark p in sBuParked.Values) if (sSgKeepUrn.Contains(p.Guid))
            {   // the ids a later repair of a kept urn starts from (docs/370 §241); the copy's folder is in the native log
                l = "bornurn: left out urn=0x" + p.Guid.ToString("X16") + " sim=0x" + (p.Desc == null ? 0 : p.Desc.SimDescriptionId).ToString("X16")
                    + " home=0x" + (p.Logic == null ? 0 : p.Logic.mOriginalHouseholdId).ToString("X16");
                ShortcutLog(l); DiagLine(l);
            }
            return false;
        }

        // the trip holds (sThOut): would every parked urn go into a save now? Attach, count, detach. Not Edit Town. It never holds the trip
        // (Rodney 2026-12-27): the travel save leaves an unattached urn out and warns; the loaded save gets a hold note, so the next write over it copies first (SgKeepWrite)
        static bool BuTripRefuse()
        {
            if (!sThOut || sBuParked.Count == 0) return false;
            foreach (BuPark p in sBuParked.Values) p.Doomed = false;
            BuSaveAttach();
            try { BuLastTry(); }   // the trip goes after this round
                catch (Exception x) { DiagLine("bornurn: last try threw " + x.GetType().Name); }   // the trip home goes whatever happens to an urn
            int left = 0, all = sBuParked.Count;
            int doomed = 0, own = 0;
            foreach (BuPark p in sBuParked.Values)
            {
                Urnstone f = GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid));
                if (p.In || BuUrnHolds(p, f)) continue;
                left++;
                if (p.Doomed) doomed++;
                else if (BuStaysBroken(p, f)) own++;
            }
            BuSaveDetach();
            string l = "bornurn: trip check, parked " + all + " not attached " + left + " to destroy " + doomed + " kept " + own;
            ShortcutLog(l); DiagLine(l);
            if (left > 0 && sThBack && !sThCounted.ContainsKey(0)) { sThCounted[0] = 9692; PatchCounters()[9692]++; ShortcutLog("bornurn: trip home goes without " + left + " parked urns"); }
            return false;
        }

        static bool BuDisposed(SimDescription d) { return d.Household == null && !d.IsValidDescription && sBuGenealogy.GetValue(d) == null; }

        // the repair. An urn still out that may be destroyed is marked; one that may not keeps the old rule (blocks out, left broken home)
        static void BuLastTry()
        {
            List<BuPark> bad = new List<BuPark>();
            foreach (BuPark p in sBuParked.Values) if (!p.In) bad.Add(p);
            if (bad.Count == 0) return;
            foreach (BuPark p in bad)
            {
                p.Gone = false;
                try
                {
                    p.Gone = p.Desc != null && BuDisposed(p.Desc);
                    if (p.Gone) DiagLine("bornurn: trip record disposed, not repaired urn=0x" + p.Guid.ToString("X16"));
                    else if (p.Desc != null && p.Desc.CreatedSim == null) p.Desc.Fixup();
                }
                catch (Exception x) { DiagLine("bornurn: repair threw " + x.GetType().Name + " urn=0x" + p.Guid.ToString("X16")); }
            }
            BuReattach();
            BuSaveAttach();
            foreach (BuPark p in bad)
            {
                if (!p.Gone && (p.In || !sBuParked.ContainsKey(p.Guid))) { if (sThBack) BuOutcome(p, 9694, "repaired"); continue; }
                if (BuUrnHolds(p, GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid)))) continue;
                p.Doomed = !p.In && !p.Stuck && BuDestroyArmed() && BuMayDestroy(p, GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid)));
                if (!p.Doomed && sThBack) BuOutcome(p, 9695, "left broken");
            }
        }

        // the loaded urn already holds its record (a restore step after the link threw): it saves by itself
        static bool BuUrnHolds(BuPark p, Urnstone f) { return p.Desc != null && f != null && f != p.Logic && f.DeadSimsDescription == p.Desc; }

        // destroy off: nothing is marked, the old rule holds
        static bool BuDestroyArmed()
        {
            return Instantiator.kCloudedUrnTripDestroy;
        }

        // Rodney 2026-12-24 ("Leave the urn broken"): the urn of someone who died in the player's household stays broken and the
        // trip goes. A ghost that is out or playable is a living member and keeps the old rule. Unreadable = household
        static bool BuStaysBroken(BuPark p, Urnstone f)
        {
            try
            {
                SimDescription d = p.Desc;
                if (d != null && (d.CreatedSim != null || d.IsPlayableGhost)) return false;
                return BuOwnUrn(p, f);
            }
            catch (Exception) { return true; }
        }

        // EA saves on the urn the household the Sim died in (mOriginalHouseholdId) and lets the player move urns of the active
        // one (PlayerMoveable). Own = the active or travel household or any ever played (PlayedHouseholds.cs). Unclear counts as
        // own: no id, the NPC household, no active household, played list not read or not complete
        static bool BuOwnUrn(BuPark p, Urnstone f)
        {
            Urnstone u = p.Logic;   // the parked logic holds the saved fields; the loaded urn may not have them yet
            if (u == null || u.PlayerMoveable || BuOwnId(u.mOriginalHouseholdId)) return true;
            return f != null && (f.PlayerMoveable || (f.mOriginalHouseholdId != 0 && BuOwnId(f.mOriginalHouseholdId)));
        }

        static bool BuOwnId(ulong id)
        {
            Household act = Household.ActiveHousehold, away = Sims3.Gameplay.GameStates.TravelHousehold, npc = Household.NpcHousehold;
            // sPlayed is filled from the households that still exist: the store itself is asked about a family that died out. A set not
            // recorded since the town was new misses families played without the mod. A question that did not go out counts as own
            return id == 0 || act == null || !sPlayedKnown || !sPlayedComplete || sPlayed.ContainsKey(id) || id == act.HouseholdId
                || !DiagLine("played: ask " + id) || DiagSend(6, 0)
                || (away != null && id == away.HouseholdId) || (npc != null && id == npc.HouseholdId);
        }

        // the urn object may go: it is loaded, and nothing living or playable hangs on it. Unreadable = keep.
        // Never the urn of someone who died in the player's household (Rodney 2026-12-24); NPC urns: repair, else destroy (2026-12-23)
        static bool BuMayDestroy(BuPark p, Urnstone f)
        {
            try
            {
                SimDescription d = p.Desc;
                if (d == null || f == null || f == p.Logic || BuUrnHolds(p, f) || BuOwnUrn(p, f)) return false;
                if (f.DeadSimsDescription != null && f.DeadSimsDescription != d) return false;   // the urn holds another Sim
                // an NPC's urn on a home the player plays or played, or on no known lot, stays too
                if (f.LotCurrent == null || f.LotCurrent.Household == Household.ActiveHousehold || HouseholdPlayed(f.LotCurrent.Household)) return false;
                if (d.CreatedSim != null || d.Household != null || d.IsPlayableGhost || f.MyGhost != null) return false;
                if (Household.ActiveHousehold != null)
                    foreach (SimDescription m in Household.ActiveHousehold.AllSimDescriptions)
                        if (m != null && m.SimDescriptionId == d.SimDescriptionId) return false;
                if (sBuWbClaimed.ContainsKey(p.Guid)) return false;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {   // Urnstone.Dispose without a description destroys a claiming Sim
                    WorldBuilderDeathComponent wb = s == null ? null : s.WorldBuilderDeath;
                    if (wb != null && wb.ClaimedGrave.Value == p.Guid) return false;
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        static void BuUnmark() { foreach (BuPark p in sBuParked.Values) p.Doomed = false; }

        // the save is being written, every refusal passed: the marked urns go, without a safety copy (Rodney 2026-12-24). The urn
        // object only, never the dead Sim's record: the description is taken off first, so Urnstone.Dispose leaves it and its genealogy
        static bool BuDestroyDoomed()
        {
            List<BuPark> doomed = new List<BuPark>();
            foreach (BuPark p in sBuParked.Values) if (p.Doomed) doomed.Add(p);
            if (doomed.Count == 0) return false;
            int gone = 0, kept = 0;
            foreach (BuPark p in doomed)
            {
                p.Doomed = false;
                try
                {
                    Urnstone f = GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid));
                    if (!BuDestroyArmed() || p.In || p.Stuck || !BuMayDestroy(p, f)) { kept++; PatchCounters()[9695]++; continue; }
                    f.DeadSimsDescription = null;
                    var inv = f.ItemComp == null ? null : f.ItemComp.InventoryParent;
                    if (inv != null) inv.TryToRemove(f);
                    f.Destroy();
                    sBuParked.Remove(p.Guid);
                    if (p.Served) sCiHeld.Remove(p.Desc.SimDescriptionId);
                    gone++; PatchCounters()[9696]++;
                }
                catch (Exception x) { DiagLine("bornurn: destroy threw " + x.GetType().Name); kept++; PatchCounters()[9695]++; }
            }
            if (gone > 0) SgNotice(CloudedSaveGuardCore.UrnGoneNotice(gone));
            string l = "bornurn: broken urns destroyed " + gone + " kept " + kept;
            ShortcutLog(l); DiagLine(l);
            return gone > 0;
        }

        static readonly Dictionary<ulong, int> sThCounted = new Dictionary<ulong, int>();   // once per trip home, not per round; key 0 = gone without

        static void BuOutcome(BuPark p, int slot, string what)
        {
            int was;
            if (sThCounted.TryGetValue(p.Guid, out was) && was == slot) return;
            sThCounted[p.Guid] = slot;
            PatchCounters()[slot]++;
            string l = "bornurn: trip home urn " + what + " sim=0x" + (p.Desc == null ? 0 : p.Desc.SimDescriptionId).ToString("X16") + " urn=0x" + p.Guid.ToString("X16");
            ShortcutLog(l); DiagLine(l);
        }

        // ---- harness ops "urnbreak" / "urnmend" (test only): one parked urn is not restored; skips household, selected and unknown ----
        static ulong sBuTestBreak;   // 0 = none; only these ops set it

        static string BuTestOp(bool set)
        {
            if (!Instantiator.kCloudedUrnTestOps) return "bornurn: test ops off";
            sBuTestBreak = 0;
            if (set)
                foreach (BuPark p in sBuParked.Values)
                    if (!p.In && p.Desc != null && p.Desc.CreatedSim == null && p.Desc.Household == null && !p.Desc.IsPlayableGhost && !BuStaysBroken(p, GameObject.GetObject<Urnstone>(new ObjectGuid(p.Guid)))) { sBuTestBreak = p.Guid; break; }
            if (!set) BuReattach();
            string r = set ? (sBuTestBreak == 0 ? "bornurn: testbreak none parked" : "bornurn: testbreak urn=0x" + sBuTestBreak.ToString("X16")) : "bornurn: testmend parked " + sBuParked.Count;
            DiagLine(r);
            return r;
        }

        // ---- harness ops "hhurnmark" / "hhurnref" / "hhurn" (test only, read-only): the urn of a household member who died after
        // the mark has the same id before and after a trip. Kept for the process session like sBuRefHash
        static readonly List<ulong> sBuHhMembers = new List<ulong>();
        static string sBuHhRef = "";

        static string BuHhUrnOp(string op)
        {
            if (!Instantiator.kCloudedUrnTestOps) return "bornurn: test ops off";
            if (op == "hhurnmark")
            {
                sBuHhMembers.Clear(); sBuHhRef = "";
                if (Household.ActiveHousehold != null)
                    foreach (SimDescription d in Household.ActiveHousehold.AllSimDescriptions) sBuHhMembers.Add(d.SimDescriptionId);
                return "bornurn: hhurn mark members " + sBuHhMembers.Count;
            }
            List<ulong> ids = new List<ulong>();
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (u != null && !u.HasBeenDestroyed && u.DeadSimsDescription != null && sBuHhMembers.Contains(u.DeadSimsDescription.SimDescriptionId)) ids.Add(u.DeadSimsDescription.SimDescriptionId);
            foreach (SimDescription d in sCiHeld.Values)
                if (d != null && sBuHhMembers.Contains(d.SimDescriptionId) && !ids.Contains(d.SimDescriptionId)) ids.Add(d.SimDescriptionId);
            ids.Sort();
            string now = "";
            foreach (ulong id in ids) now += " 0x" + id.ToString("X16");
            string r;
            if (op == "hhurnref") { sBuHhRef = now; r = now.Length == 0 ? "bornurn: N/A hhurn not staged" : "bornurn: hhurn ref id" + now; }
            else r = sBuHhRef.Length == 0 ? "bornurn: N/A hhurn not staged" : "bornurn: hhurn " + (now == sBuHhRef ? "same id" + now : "CHANGED ref" + sBuHhRef + " now" + now);
            DiagLine(r);
            return r;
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
