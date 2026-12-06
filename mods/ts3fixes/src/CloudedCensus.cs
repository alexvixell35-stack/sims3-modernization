using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.WorldBuilderUtil;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cloudedcensus (docs/370 package P1, measurement only, off by default): at world load finished, one line per lot with
    // its must-load reason (CloudedCore.Decide), object count and the estimated instantiation time a born-paged load
    // would skip, then one summary line. It reads lots, Sims and objects only and changes nothing (household untouched
    // by construction). This is the RUN FIRST census that sizes the clouded load gain per world before packages P2+.
    // Counters [1974] lots, [1975] cloudable, [1976] objects on all lots, [1977] objects on cloudable lots,
    // [1978] lots refused for an unknown fact, [1979] lots whose check threw.
    // API 2: role / situation / service scan (rule ScriptRefers), lot-rectangle distance, vacant-homes-later count.
    public static partial class Fixes
    {
        const float kCldFarM = 250f;  // Atlas [PagedLots] FarM default: household Sims and the camera keep lots this near loaded
        static readonly string[] kCldGameplay = { "Sims3GameplaySystems", "Sims3GameplayObjects", "Sims3StoreObjects" };

        static void ApplyCloudedCensus()
        {
            World.OnWorldLoadFinishedEventHandler -= CldWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += CldWorldLoaded;
        }

        // ShortcutLog keeps only the last 40 lines in memory; DiagLine also writes the line to ts3native.log ([UserDiag] on),
        // where the queue reads it (logRequire) and where every lot line survives
        static void CldLog(string s) { ShortcutLog(s); DiagLine(s); }

        static void CldWorldLoaded(object sender, EventArgs e)
        {
            if (!ShortcutOn("cloudedcensus")) return;
            try { CldRun(); }
            catch (Exception x) { CldLog("cloudedcensus: census threw " + x.GetType().Name + ": " + x.Message); }
        }

        // distance to the lot rectangle (CloudedCore.RectDist, moved from Atlas); no corners = centre distance minus a 64 m
        // half-lot margin (the P1 rule, never less strict)
        static bool CldNear(Vector3 p, Lot lot) { return CldDist(p, lot) < kCldFarM; }

        static float CldDist(Vector3 p, Lot lot)
        {
            float[] xs = new float[4], zs = new float[4]; bool ok = false;
            try { Corners k = lot.Corners; if (k != null) { for (int i = 0; i < 4; i++) { Vector3 q = k[i]; xs[i] = q.x; zs[i] = q.z; } ok = true; } }
            catch (Exception) { ok = false; }
            if (ok) return CloudedCore.RectDist(xs, zs, p.x, p.z);
            return (p - lot.GetCenterPosition()).Length() - 64f;
        }

        // Lots a role giver, situation or service request points at (docs/370 §2 gap, P2): Situation.sAllSituations
        // (abstract Lot), RoleManager roles (RoleGivingObject's lot; tourists are RoleTourist), and per lot
        // Service.IsServiceRequested in CldFacts. known=false when a walk threw: the fact is then unknown = must load.
        static Dictionary<ulong, bool> CldScriptRefs(out bool known)
        {
            Dictionary<ulong, bool> d = new Dictionary<ulong, bool>();
            known = true;
            try
            {
                foreach (Situation s in new List<Situation>(Situation.sAllSituations))
                {
                    Lot l = s == null ? null : s.Lot;
                    if (l != null) d[l.LotId] = true;
                }
                RoleManager rm = RoleManager.sRoleManager;
                if (rm != null && rm.mRoles != null)
                    foreach (List<Role> list in rm.mRoles.Values)
                        if (list != null)
                            foreach (Role r in list)
                            {
                                GameObject g = r == null ? null : r.RoleGivingObject as GameObject;
                                if (g != null && g.LotCurrent != null) d[g.LotCurrent.LotId] = true;
                            }
            }
            catch (Exception) { known = false; }
            return d;
        }

        // explicit per-lot request of a service (not its DefaultIsRequested answer); a missing or unexpected field = none
        static bool CldExplicitRequest(Service s, Lot lot)
        {
            System.Reflection.FieldInfo fi = typeof(Service).GetField("mLotsRequested",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            System.Collections.IDictionary d = fi == null ? null : fi.GetValue(s) as System.Collections.IDictionary;
            if (d == null) return false;
            foreach (System.Collections.DictionaryEntry e in d)
            {
                bool match = e.Key is ulong ? (ulong)e.Key == lot.LotId : ReferenceEquals(e.Key, lot);
                if (match && !(e.Value is bool && !(bool)e.Value)) return true;
            }
            return false;
        }

        // docs/370 12.1: MailCarrier and NewspaperDelivery answer yes by default for every lot, but serve only household lots
        // (already kept loaded); their default is skipped, every other answer (default of other services, explicit requests) counts
        static int CldServiceRefers(Lot lot)
        {
            try
            {
                foreach (Service s in Services.AllServices)
                {
                    if (s == null) continue;
                    List<string> chain = new List<string>();
                    for (Type t = s.GetType(); t != null && t != typeof(object); t = t.BaseType) chain.Add(t.Name);
                    if (CloudedCore.ServiceCounts(chain.ToArray(), CldExplicitRequest(s, lot), s.IsServiceRequested(lot))) return CloudedCore.kYes;
                }
                return CloudedCore.kNo;
            }
            catch (Exception) { return CloudedCore.kUnknown; }
        }

        static void CldRun()
        {
            int[] c = PatchCounters();
            Household hh = Household.ActiveHousehold;
            Lot active = LotManager.ActiveLot;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown);
            bool future = GameUtils.IsFutureWorld();
            bool scriptKnown;
            Dictionary<ulong, bool> scriptRefs = CldScriptRefs(out scriptKnown);
            int lots = 0, cloudable = 0, objs = 0, cloudObjs = 0, vacant = 0, vacantObjs = 0;
            int[] byReason = new int[CloudedCore.kReasonCount];
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null) continue;
                lots++; c[1974]++;
                CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                try
                {
                    sCldAllPins = true;
                    CldFacts(f, lot, hh, active, cam, sims, refs, refsKnown, future);
                    if (f.HouseholdKnown == CloudedCore.kYes) CldScriptFact(f, lot, scriptRefs, scriptKnown);
                }
                catch (Exception x) { c[1979]++; f.PinnedObject = "check threw " + x.GetType().Name; }
                finally { sCldAllPins = false; }
                int r = CloudedCore.Decide(f);
                // vacant homes later (Rodney 2026-12-04): what P2 with vacant-later would add, logged beside the P1 answer
                if (r == CloudedCore.kResidential && CloudedCore.Decide(f, true) == CloudedCore.kCloudable) { vacant++; vacantObjs += f.Objects; }
                byReason[r]++;
                if (r == CloudedCore.kUnknownFact) c[1978]++;
                if (f.Objects > 0) { objs += f.Objects; c[1976] += f.Objects; }
                if (r == CloudedCore.kCloudable) { cloudable++; cloudObjs += f.Objects; c[1975]++; c[1977] += f.Objects; }
                CldLog("cloudedcensus lot=0x" + lot.LotId.ToString("X16") + " \"" + lot.Name + "\" community=" + lot.IsCommunityLot
                    + " objects=" + f.Objects + " -> " + CloudedCore.Name(r) + (r == CloudedCore.kPinned ? " (" + f.PinnedObject + ")" : ""));
            }
            string mix = "";
            for (int i = 0; i < byReason.Length; i++) if (byReason[i] > 0) mix += (mix.Length > 0 ? ", " : "") + CloudedCore.Name(i) + " " + byReason[i];
            string sum = ("cloudedcensus summary: world " + GameUtils.GetCurrentWorld() + ", lots " + lots + ", cloudable " + cloudable
                + ", objects " + objs + ", cloudable objects " + cloudObjs + ", est skipped " + (int)CloudedCore.EstimateMs(cloudObjs)
                + " ms of " + (int)CloudedCore.EstimateMs(objs) + " ms object instantiation (inferred 0.85 ms/object); vacant homes later +"
                + vacant + " lots +" + vacantObjs + " objects; api " + CloudedCore.kApiVersion + "; " + mix);
            ShortcutLog(sum);
            DiagLine(sum);  // ts3native.log: the ring keeps 40 lines, queue log rules read the file (clouded-census-1204: 0 lines)
        }

        static int CldB(bool b) { return b ? CloudedCore.kYes : CloudedCore.kNo; }

        // lots a Sim refers to: home, current or queued target; known=false when a walk threw
        static Dictionary<ulong, bool> CldSimRefs(Sim[] sims, out bool known)
        {
            Dictionary<ulong, bool> refs = new Dictionary<ulong, bool>();
            known = true;
            foreach (Sim s in sims)
            {
                try
                {
                    if (s.LotHome != null) refs[s.LotHome.LotId] = true;
                    if (s.InteractionQueue != null)
                        foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                        {
                            GameObject t = ii == null ? null : ii.Target as GameObject;
                            if (t != null && t.LotCurrent != null) refs[t.LotCurrent.LotId] = true;
                        }
                }
                catch (Exception) { known = false; }
            }
            return refs;
        }

        static void CldScriptFact(CloudedCore.LotFacts f, Lot lot, Dictionary<ulong, bool> scriptRefs, bool scriptKnown)
        {
            if (f.ScriptRefers != CloudedCore.kUnknown || f.WorldLot != CloudedCore.kNo) return;
            int svc = CldServiceRefers(lot);
            f.ScriptRefers = !scriptKnown || svc == CloudedCore.kUnknown ? CloudedCore.kUnknown
                : CldB(scriptRefs.ContainsKey(lot.LotId) || svc == CloudedCore.kYes);
        }

        // true while the mark or the census runs: CldFacts then names every pin of a lot, not only the first (diagnostics;
        // the live scan keeps the early exit)
        static bool sCldAllPins;

        // set only by cloudedborn's mark (docs/370 §27): pins its page-in replays exactly are not pins for the mark; every other
        // caller (live scan, census, Atlas) keeps every pin. -1 = not marking.
        static int sCldLiftWb = -1, sCldLiftSpawner = -1;
        static bool CldLifted(string key) { return sCldLiftWb >= 0 && CloudedCore.PinLifted(key, sCldLiftWb == 1, sCldLiftSpawner == 1); }

        // docs/370 §50: every Sim's preferred vehicle (SimDescription, all households) and every live Sim's reserved vehicle, filled by
        // the mark when kCloudedOwnables is on; bounded by the world's Sims, cleared at each mark
        static readonly Dictionary<ObjectGuid, bool> sCldVehPicks = new Dictionary<ObjectGuid, bool>();
        static void CldVehPicksFill(Sim[] sims)
        {
            sCldVehPicks.Clear();
            foreach (Household h in Household.sHouseholdList)
                if (h != null) foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        IGameObject v = d == null || !HpCarPins(d) ? null : d.GetPreferredVehicle();   // docs/376 GC-12: NPC cars do not pin
                        if (v != null) sCldVehPicks[v.ObjectId] = true;
                    }
            foreach (Sim s in sims)
            {
                GameObject r = s == null ? null : s.GetReservedVehicle();
                if (r != null) sCldVehPicks[r.ObjectId] = true;
            }
        }

        // docs/370 §41 CloudedHooks: per-type hook classification (reflection once per type; bounded by the loaded types)
        static readonly Dictionary<Type, CloudedCore.HookResult> sCldHooks = new Dictionary<Type, CloudedCore.HookResult>();
        static readonly Dictionary<Type, bool> sCldHookLogged = new Dictionary<Type, bool>();
        static readonly string[] kCldHookInst = { "OnStartup", "OnLoad", "OnCreation", "OnLoadFixup" };
        const System.Reflection.BindingFlags kCldDecl = System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;

        static bool CldWorldStartName(string n)
        {
            return n.StartsWith("PostWorld") || n.StartsWith("PostLoad") || n.StartsWith("OnPostWorld") || n.StartsWith("OnWorldLoad")
                || n.StartsWith("WorldLoad") || n.StartsWith("OnPreLoad") || n == "Startup" || n == "StartUp" || n == "GameplayInit";
        }

        internal static CloudedCore.HookResult CldHooksOf(Type type) { return CldHooksOf(type, false, true); }

        // aptUnit (docs/370 §48 B2): the object sits on an apartment lot the mark may cloud as a unit; community: the object's lot is
        // a community lot (§48: role givers pin community lots only). One cache per combination.
        static readonly Dictionary<Type, CloudedCore.HookResult> sCldHooksApt = new Dictionary<Type, CloudedCore.HookResult>();
        static readonly Dictionary<Type, CloudedCore.HookResult> sCldHooksOff = new Dictionary<Type, CloudedCore.HookResult>();   // off community lots
        static readonly Dictionary<Type, CloudedCore.HookResult> sCldHooksAptOff = new Dictionary<Type, CloudedCore.HookResult>();
        internal static CloudedCore.HookResult CldHooksOf(Type type, bool aptUnit, bool community)
        {
            CloudedCore.HookResult r;
            Dictionary<Type, CloudedCore.HookResult> cache = aptUnit ? (community ? sCldHooksApt : sCldHooksAptOff) : (community ? sCldHooks : sCldHooksOff);
            if (cache.TryGetValue(type, out r)) return r;
            List<CloudedCore.HookLevel> chain = new List<CloudedCore.HookLevel>();
            for (Type t = type; t != null && t != typeof(GameObject) && t != typeof(object); t = t.BaseType)
            {
                bool known = Array.IndexOf(kCldGameplay, t.Assembly.GetName().Name) >= 0;
                int st = 0, inst = 0;
                foreach (System.Reflection.MethodInfo mi in t.GetMethods(kCldDecl))
                {
                    if (mi.IsStatic) { if (CldWorldStartName(mi.Name)) st++; }
                    else if (Array.IndexOf(kCldHookInst, mi.Name) >= 0) inst++;
                }
                chain.Add(new CloudedCore.HookLevel(t.Name, known, st, inst, !known && t.TypeInitializer != null));
            }
            List<string> ifs = new List<string>();
            foreach (Type i in type.GetInterfaces()) ifs.Add(i.Name);
            r = CloudedCore.ClassifyHooks(chain.ToArray(), ifs.ToArray(), sCldLiftWb >= 0, sCldLiftWb == 1, sCldLiftSpawner == 1, aptUnit, community);
            cache[type] = r;
            return r;
        }

        // the lift context is part of the cached result: a new mark with another context classifies again
        static int sCldHooksCtx = -1;
        static void CldHooksReset(bool wb, bool spawner)
        {
            int ctx = (wb ? 1 : 0) | (spawner ? 2 : 0) | (CloudedCore.OwnablesLift ? 4 : 0) | CloudedCore.SpecialLift << 3 | (CloudedCore.UrnLift ? 1 << 9 : 0) | (CloudedCore.FutureReplaysLift ? 1 << 10 : 0) | (CloudedCore.GenericLift ? 1 << 11 : 0);   // SpecialLift takes bits 3-8
            if (ctx != sCldHooksCtx) { sCldHooks.Clear(); sCldHooksApt.Clear(); sCldHooksOff.Clear(); sCldHooksAptOff.Clear(); sCldHooksCtx = ctx; }
        }

        // the mark's pin: the hook classifier decides; the class-name lists (CldPinOf) are the cross-check (docs/370 §41.2)
        static string CldHookPin(GameObject g, bool aptUnit, out string key)
        {
            string cwt = CwtPin(g);   // lever 3: future-world pins first (CloudedWorldTypesCore.Pin)
            if (cwt != null) { key = cwt; return "world type " + cwt; }
            string oldKey;
            string old = CldPinOf(g, out oldKey);
            CloudedCore.HookResult h = CldHooksOf(g.GetType(), aptUnit, g.LotCurrent == null || g.LotCurrent.IsCommunityLot);   // §48: role givers pin community lots only
            key = h.Pins ? h.Key : null;
            Type t = g.GetType();
            // docs/376 GC-2: under the lift a class outside the catalogue is judged by its behaviour (class list not compared)
            bool generic = CloudedCore.GenericLift && GnForeign(t);
            if (!aptUnit && !sCldHookLogged.ContainsKey(t))
            {
                sCldHookLogged[t] = true;
                DiagLine(CloudedCore.HookLine(t.FullName, h));
                if ((old != null) != h.Pins && !(generic && oldKey != null && oldKey.StartsWith("unknown scope"))) DiagLine("cloudedhooks: disagree type=" + t.FullName + " classlist=" + (oldKey ?? "none") + " hooks=" + (h.Pins ? h.Key : "none"));
            }
            if (h.Pins || !generic) return h.Pins ? "hook " + h.Hook + " " + h.Key : null;
            CloudedCore.Behaviour b = GnJudge(g, g.LotCurrent, false);
            if (!b.Pins) return null;
            key = "generic " + CloudedCore.BucketName(b.Bucket);
            return "generic " + b.Why;
        }

        // the pin an object puts on its lot (null = none); key = short name for counts (class name, or the pin kind)
        static string CldPinOf(GameObject g, out string key)
        {
            key = null;
            if (g is RabbitHole) { key = "rabbit hole"; return key; }
            if (g is IUrnstone && !(sCldLiftWb >= 0 && CloudedCore.SpecialLifted("urnstone"))) { key = "urnstone"; return key; }
            if (g is IHasWorldBuilderData && !CldLifted(CloudedCore.kPinWorldBuilder)) { key = CloudedCore.kPinWorldBuilder; return key; }
            // RoleManagerTask fills roles from Queries.GetObjects<IRoleGiver>() every tick (docs/370 12.2, docs/901 §5): any role
            // giver keeps its lot loaded, by interface, so classes not on the pin list are covered too
            if (g is IRoleGiver) { key = "role giver"; return key; }
            if (Array.IndexOf(kCldGameplay, g.GetType().Assembly.GetName().Name) < 0) { key = "unknown scope " + g.GetType().Name; return "class of unknown scope " + g.GetType().FullName; }
            for (Type t = g.GetType(); t != null && t != typeof(object); t = t.BaseType)
                if (CloudedCore.PinClass(t.Name))
                {
                    if (CldLifted(t.Name)) return null;   // replayed at page-in; a pinned subclass name was met first in the walk
                    key = t.Name; return "world-start fixup class " + t.Name;
                }
            return null;
        }

        static void CldFacts(CloudedCore.LotFacts f, Lot lot, Household hh, Lot active, Vector3 cam, Sim[] sims,
            Dictionary<ulong, bool> refs, bool refsKnown, bool future)
        {
            f.WorldLot = CldB(lot.IsWorldLot);
            if (f.WorldLot == CloudedCore.kYes) return;
            f.HouseholdKnown = CldB(hh != null);
            // no household (a new game before Play): the household facts stay unknown (Decide stops at rule 2 first); the
            // lot facts below are still filled for cloudedborn's mark, which re-decides the household facts live
            f.ActiveLot = CldB(lot == active || lot == LotManager.ActiveLotPending);
            if (hh != null)
            {
                f.HouseholdHome = CldB(lot.Household == hh || hh.LotHome == lot);
                bool owned = false;
                foreach (Sims3.UI.IPropertyData p in hh.RealEstateManager.AllProperties) if (p.LotId == lot.LotId) owned = true;
                f.HouseholdProperty = CldB(owned);
                bool near = false;
                foreach (Sim s in hh.AllActors) if (s != null && CldNear(s.Position, lot)) near = true;
                f.HouseholdNear = CldB(near);
            }
            f.Houseboat = CldB(lot.IsHouseboatLot());
            f.SimsOn = CldB(lot.GetSimsCount() != 0);
            f.CameraNear = CldB(CldNear(cam, lot));
            f.SimRefers = refsKnown ? CldB(refs.ContainsKey(lot.LotId)) : CloudedCore.kUnknown;
            f.FutureWorld = CldB(future);
            f.Residential = CldB(lot.IsResidentialLot);
            f.Occupied = CldB(lot.Household != null);
            f.PurchasableVenue = CldB(lot.IsCommunityLot && RealEstateData.IsPurchasableType(lot.CommercialLotSubType));
            // docs/370 §43.4: Lot.PostWorldLoad gives an untagged non-residential lot its venue type from an object count; born it
            // counts 0 objects (wrong type, never recounted), so it stays must-load
            f.Resort = CldB(lot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort);
            f.UntaggedVenue = CldB(lot.LotType != LotType.Residential && lot.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined);
            // tomb rooms = TombRoomMarker objects (EA's own test, TombRoomManager.CreateOrRemoveTombRoomManagerFromLotAsNecessary).
            // Not TombRoomManager != null: a save load gives every lot with saved data an empty manager (Lot ObjectGroupsPostLoad)
            // and only the world-builder first visit prunes them, so after a save every born lot read "tomb room" (rerun8 game 2).
            // A born lot has no objects yet; the mark found no marker on it (TombRoomMarker is a pin class).
            bool aptSlots = lot.HasVirtualResidentialSlots || lot.IsApartmentLot;
            if (!aptSlots && lot.IsResidentialLot && lot.GetObjects<Sims3.Gameplay.Objects.PublicRoomMarker>().Length != 0)
            {
                bool npcDoor = false;
                foreach (Sims3.Gameplay.Abstracts.Door d in lot.GetObjects<Sims3.Gameplay.Abstracts.Door>()) if (d != null && d.IsNPCDoor) { npcDoor = true; break; }
                aptSlots = CloudedCore.AptSlots(true, true, npcDoor, lot.GetObjects<Sims3.Gameplay.Interfaces.IElevatorObject>().Length != 0);
            }
            f.TombOrShell = CldB(lot.GetObjects<Sims3.Gameplay.Objects.TombRoomMarker>().Length != 0 || aptSlots);
            f.ApartmentUnit = CldB(aptSlots);
            // §48 B2: the mark with the de-sim stub on lifts the shared shell pins of an apartment lot (the lot then clouds whole)
            bool aptUnit = sCldLiftWb >= 0 && f.ApartmentUnit == CloudedCore.kYes && UdOn();
            int n = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim) continue;
                n++;
                if (sHbObj.Count > 0 && sHbObj.ContainsKey(g.ObjectId)) continue;   // docs/370 §44: a unit's hull / gangway (mark only)
                if (f.PinnedObject != null && !sCldAllPins) continue;
                string key;
                // the mark (cloudedborn) decides by hooks (docs/370 §41); live scan, census and Atlas keep the class lists
                string pin = sCldLiftWb >= 0 ? CldHookPin(g, aptUnit, out key) : CldPinOf(g, out key);
                // docs/370 §50: a lifted vehicle still holds its lot when it is read from another lot while the lot is out
                if (pin == null && sCldLiftWb >= 0 && CloudedCore.OwnablesLift && g is Sims3.Gameplay.Objects.Vehicles.Vehicle)
                {
                    Lot owner = g.GetOwnerLot();
                    key = CloudedCore.OwnableHold(lot.Household != null, owner != null && owner != lot, sCldVehPicks.ContainsKey(g.ObjectId));
                    pin = key;
                }
                if (pin == null && sCldLiftWb >= 0) { pin = CbSpecialHold(g, f); if (pin != null) key = pin; }   // docs/370 sec. 70
                // docs/370 §71.4: a lifted urn still pins unless its dead Sim can be parked and served while born
                if (pin == null && sCldLiftWb >= 0 && CloudedCore.UrnLift && g is IUrnstone) pin = key = BuMarkHold(g);
                if (pin == null) continue;
                if (f.PinnedObject == null) f.PinnedObject = pin;
                if (sCldAllPins)
                {
                    if (f.Pins == null) f.Pins = new List<string>();
                    if (f.Pins.IndexOf(key) < 0) f.Pins.Add(key);
                }
            }
            f.Objects = n;
            f.ObjectsScanned = CloudedCore.kYes;
        }
    }
}
