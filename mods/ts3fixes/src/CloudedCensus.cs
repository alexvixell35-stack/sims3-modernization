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
        static bool CldNear(Vector3 p, Lot lot)
        {
            float[] xs = new float[4], zs = new float[4]; bool ok = false;
            try { Corners k = lot.Corners; if (k != null) { for (int i = 0; i < 4; i++) { Vector3 q = k[i]; xs[i] = q.x; zs[i] = q.z; } ok = true; } }
            catch (Exception) { ok = false; }
            if (ok) return CloudedCore.RectDist(xs, zs, p.x, p.z) < kCldFarM;
            return (p - lot.GetCenterPosition()).Length() < kCldFarM + 64f;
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

        static int CldServiceRefers(Lot lot)
        {
            try
            {
                foreach (Service s in Services.AllServices) if (s != null && s.IsServiceRequested(lot)) return CloudedCore.kYes;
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
            Dictionary<ulong, bool> refs = new Dictionary<ulong, bool>();   // lots a Sim refers to: home, current or queued target
            bool refsKnown = true;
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
                catch (Exception) { refsKnown = false; }
            }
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
                    CldFacts(f, lot, hh, active, cam, sims, refs, refsKnown, future);
                    if (f.ScriptRefers == CloudedCore.kUnknown && f.HouseholdKnown == CloudedCore.kYes && f.WorldLot == CloudedCore.kNo)
                    {
                        int svc = CldServiceRefers(lot);
                        f.ScriptRefers = !scriptKnown || svc == CloudedCore.kUnknown ? CloudedCore.kUnknown
                            : CldB(scriptRefs.ContainsKey(lot.LotId) || svc == CloudedCore.kYes);
                    }
                }
                catch (Exception x) { c[1979]++; f.PinnedObject = "check threw " + x.GetType().Name; }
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
            CldLog("cloudedcensus summary: world " + GameUtils.GetCurrentWorld() + ", lots " + lots + ", cloudable " + cloudable
                + ", objects " + objs + ", cloudable objects " + cloudObjs + ", est skipped " + (int)CloudedCore.EstimateMs(cloudObjs)
                + " ms of " + (int)CloudedCore.EstimateMs(objs) + " ms object instantiation (inferred 0.85 ms/object); vacant homes later +"
                + vacant + " lots +" + vacantObjs + " objects; api " + CloudedCore.kApiVersion + "; " + mix);
        }

        static int CldB(bool b) { return b ? CloudedCore.kYes : CloudedCore.kNo; }

        static void CldFacts(CloudedCore.LotFacts f, Lot lot, Household hh, Lot active, Vector3 cam, Sim[] sims,
            Dictionary<ulong, bool> refs, bool refsKnown, bool future)
        {
            f.WorldLot = CldB(lot.IsWorldLot);
            if (f.WorldLot == CloudedCore.kYes) return;
            f.HouseholdKnown = CldB(hh != null);
            if (hh == null) return;
            f.ActiveLot = CldB(lot == active || lot == LotManager.ActiveLotPending);
            f.HouseholdHome = CldB(lot.Household == hh || hh.LotHome == lot);
            bool owned = false;
            foreach (Sims3.UI.IPropertyData p in hh.RealEstateManager.AllProperties) if (p.LotId == lot.LotId) owned = true;
            f.HouseholdProperty = CldB(owned);
            f.Houseboat = CldB(lot.IsHouseboatLot());
            f.SimsOn = CldB(lot.GetSimsCount() != 0);
            bool near = false;
            foreach (Sim s in hh.AllActors) if (s != null && CldNear(s.Position, lot)) near = true;
            f.HouseholdNear = CldB(near);
            f.CameraNear = CldB(CldNear(cam, lot));
            f.SimRefers = refsKnown ? CldB(refs.ContainsKey(lot.LotId)) : CloudedCore.kUnknown;
            f.FutureWorld = CldB(future);
            f.Residential = CldB(lot.IsResidentialLot);
            f.Occupied = CldB(lot.Household != null);
            f.PurchasableVenue = CldB(lot.IsCommunityLot && RealEstateData.IsPurchasableType(lot.CommercialLotSubType));
            f.TombOrShell = CldB(lot.TombRoomManager != null || lot.HasVirtualResidentialSlots || lot.IsApartmentLot);
            int n = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim) continue;
                n++;
                if (f.PinnedObject != null) continue;
                if (g is RabbitHole) f.PinnedObject = "rabbit hole";
                else if (g is IUrnstone) f.PinnedObject = "urnstone";
                else if (g is IHasWorldBuilderData) f.PinnedObject = "world builder data";
                else if (Array.IndexOf(kCldGameplay, g.GetType().Assembly.GetName().Name) < 0) f.PinnedObject = "class of unknown scope " + g.GetType().FullName;
                else for (Type t = g.GetType(); t != null && t != typeof(object); t = t.BaseType)
                        if (CloudedCore.PinClass(t.Name)) { f.PinnedObject = "world-start fixup class " + t.Name; break; }
            }
            f.Objects = n;
            f.ObjectsScanned = CloudedCore.kYes;
        }
    }
}
