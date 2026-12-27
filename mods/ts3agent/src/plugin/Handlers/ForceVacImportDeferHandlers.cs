using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // vacimportfix_force (repro vacimportdefer-force, docs/2078): at travel, OpportunityManager.TravelFixup calls
    // AddOpportunityFromTravel for each exported opportunity; a Sim target of this world whose exported object id finds no
    // object (an NPC not instantiated yet) makes EA put the opportunity on mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget
    // ("one of the targets is no longer available") and drop it.
    //   {op: "setup"}   the active Sim, a Sim description made here (NPC household, alive, no Sim),
    //                   and the opportunities EA could import for the active Sim (target data set, no world requirement, a
    //                   category the Sim does not hold now, so EA's same-category cancel never runs).
    //   {op: "trigger"} builds the export info TravelFixup would see (target id = an object id that finds nothing in this world,
    //                   target description = that Sim; source = the active Sim's own id) and calls EA's AddOpportunityFromTravel
    //                   as TravelFixup does (target propagate info from MiniSimDescription.Find). Off: tries the candidates
    //                   until EA drops one on the removed list (then that entry is taken off again: no notice). On: one call.
    //   {op: "read"}    line "vacimportfix force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //   {op: "arrive"}  on arm: the made Sim is placed (kSimInstantiated), the held import runs; is the opportunity there? Then cancelled.
    //                   BROKEN = EA dropped it as a missing target (removed list +1, would 25120 up); FIXED = the import was
    //                   deferred (fixed 9905 up, one entry waiting, removed list unchanged) and the opportunity is there once the Sim is.
    //   {op: "undo"}    takes our deferred entry off ts3fixes' wait list and removes its alarm (no import later), and removes the made Sim.
    public static partial class Handlers
    {
        static void RegisterForceVacImportDefer() { Dispatcher.Register("vacimportfix_force", ForceVacImportDefer); }

        static Sim sVifSim;
        static SimDescription sVifDesc;
        static List<OpportunityNames> sVifCands;
        static OpportunityNames sVifGuid;
        static int[] sVifBase, sVifAfter;
        static int sVifTried, sVifDropped;
        static bool sVifRet;
        static SimDescription sVifMade;
        static int sVifHeld = -1, sVifWaiting;  // after op arrive: 1 the active Sim holds the opportunity, 0 not

        static void VifRemoveMade()
        {
            SimDescription d = sVifMade; sVifMade = null;
            if (d == null) return;
            ulong id = d.SimDescriptionId;
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose(true, false, true);
            if (MiniSimDescription.Find(id) != null) MiniSimDescription.RemoveMSD(id);
        }
        const int kVifFixed = 9905, kVifErr = 9909, kVifWould = 25120;
        const ulong kVifStaleId = 0x7FFFFFF0DEADBEEFUL;  // an object id that finds nothing in this world

        static int[] VifCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kVifWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static IList VifRemoved(OpportunityManager m)
        {
            FieldInfo f = typeof(OpportunityManager).GetField("mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget", BindingFlags.NonPublic | BindingFlags.Instance);
            IList l = f != null ? f.GetValue(m) as IList : null;
            if (l == null) throw new McpException("vacimportfix_force: OpportunityManager.mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget not found");
            return l;
        }

        static IList VifWaitList()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t != null ? t.GetField("sVacDefer", BindingFlags.NonPublic | BindingFlags.Static) : null;
                if (f != null) return f.GetValue(null) as IList;
            }
            return null;
        }

        static bool VifCall(OpportunityNames guid)
        {
            OpportunityHistory.OpportunityExportInfo info = new OpportunityHistory.OpportunityExportInfo(guid, 0UL, sVifDesc.SimDescriptionId,
                new List<OpportunityNames>(), new List<int>(), "", "", "");
            info.OriginalTarget.WorldId = GameUtils.GetCurrentWorld();
            info.OriginalTarget.ObjectId = new ObjectGuid(kVifStaleId);
            info.OriginalSource.WorldId = GameUtils.GetCurrentWorld();
            info.OriginalSource.ObjectId = sVifSim.ObjectId;
            info.WorldStartedIn = GameUtils.GetCurrentWorld();
            OpportunityManager.OpportunityPropagateInfo target = new OpportunityManager.OpportunityPropagateInfo(null, null, OpportunityTargetTypes.Sim,
                MiniSimDescription.Find(sVifDesc.SimDescriptionId), info.OriginalTarget);  // as TravelFixup builds it
            return sVifSim.OpportunityManager.AddOpportunityFromTravel(info, guid, null, target, info.Chain, false);
        }

        static object ForceVacImportDefer(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim s = Util.ActiveSim();
                if (s == null || s.HasBeenDestroyed || s.OpportunityManager == null) throw new McpException("vacimportfix_force: no active Sim with an opportunity manager");
                if (GlobalFunctions.ConvertGuidToObject<GameObject>(new ObjectGuid(kVifStaleId)) != null) throw new McpException("vacimportfix_force: the stale test id finds an object");
                VifRemoveMade();
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Age = CASAgeGenderFlags.Adult; spec.Normalize();
                SimDescription pick = spec.Instantiate();
                if (pick == null) throw new McpException("setup: no Sim description could be made");
                sVifMade = pick;
                Household.NpcHousehold.Add(pick);
                MiniSimDescription.AddMiniSim(pick);
                if (pick.CreatedSim != null || SimDescription.Find(pick.SimDescriptionId) != pick || MiniSimDescription.Find(pick.SimDescriptionId) == null)
                { VifRemoveMade(); throw new McpException("setup: the made Sim description is not findable, or has a Sim already"); }
                FieldInfo dictF = typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>).GetField("sDictionary", BindingFlags.NonPublic | BindingFlags.Static);
                IDictionary dict = dictF != null ? dictF.GetValue(null) as IDictionary : null;
                if (dict == null) throw new McpException("vacimportfix_force: EA's opportunity table not found");
                List<OpportunityNames> cands = new List<OpportunityNames>();
                int simTargets = 0, held = 0;
                s.OpportunityManager.CancelAllOpportunities();  // one of each category at a time; the save is not kept
                for (int pass = 0; pass < 2 && cands.Count == 0; pass++)  // second pass: also those with an object of their own or another world
                foreach (object v in dict.Values)
                {
                    Opportunity o = v as Opportunity;
                    if (o == null || o.TargetData == null || o.TargetData.Equals("TimeTraveler") || o.SharedData.mTargetType != OpportunityTargetTypes.Sim) continue;
                    simTargets++;
                    WorldName w0 = o.TargetWorldRequired;
                    if (w0 != WorldName.Undefined && w0 != GameUtils.GetCurrentWorld() && !(w0 == WorldName.SunsetValley && s.SimDescription.HomeWorld == GameUtils.GetCurrentWorld())) continue;  // EA refuses it before it asks for the target
                    if (pass == 0 && (w0 != WorldName.Undefined || o.SetupObjectType != OpportunityObjectTypes.Undefined)) continue;
                    if (s.OpportunityManager.HasOpportunity(o.OpportunityCategory) || s.OpportunityManager.HasOpportunity(o.Guid)) { held++; continue; }
                    if (o.Guid == sVifGuid) cands.Insert(0, o.Guid); else cands.Add(o.Guid);  // the one EA dropped in the off arm first
                    if (cands.Count >= 200) break;
                }
                if (cands.Count == 0) throw new McpException("vacimportfix_force: no opportunity with a Sim target in a category the active Sim does not hold (" + dict.Count + " in the table, " + simTargets + " with a Sim target, " + held + " held)");
                sVifSim = s; sVifDesc = pick; sVifCands = cands; sVifBase = null; sVifAfter = null; sVifHeld = -1; sVifWaiting = 0;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["target"] = pick.FullName; r["candidates"] = cands.Count;
                return r;
            }
            if (op == "undo")
            {
                int removed = 0;
                IList w = VifWaitList();
                if (w != null)
                    for (int i = w.Count - 1; i >= 0; i--)
                    {
                        object e = w[i];
                        FieldInfo g = e.GetType().GetField("Guid"), al = e.GetType().GetField("Alarm"), mg = e.GetType().GetField("Mgr");
                        if (g == null || al == null || mg == null || sVifSim == null || mg.GetValue(e) != sVifSim.OpportunityManager || (OpportunityNames)g.GetValue(e) != sVifGuid) continue;
                        AlarmManager.Global.RemoveAlarm((AlarmHandle)al.GetValue(e));
                        w.RemoveAt(i);
                        removed++;
                    }
                VifRemoveMade();
                Dictionary<string, object> u = Util.Obj();
                u["undone"] = removed;
                return u;
            }
            if (sVifSim == null || sVifCands == null) throw new McpException("vacimportfix_force: run op setup first");
            if (op == "trigger")
            {
                bool? on = ModOn("vacimportfix");
                IList removedList = VifRemoved(sVifSim.OpportunityManager);
                int before = removedList.Count;
                sVifBase = (int[])VifCounters().Clone();
                sVifTried = 0; sVifDropped = 0; sVifRet = false;
                foreach (OpportunityNames g in sVifCands)
                {
                    sVifGuid = g;
                    sVifTried++;
                    sVifRet = VifCall(g);
                    if (removedList.Count > before)
                    {
                        sVifDropped = removedList.Count - before;
                        while (removedList.Count > before) removedList.RemoveAt(removedList.Count - 1);  // no "target no longer available" notice later
                        break;
                    }
                    if (on == true || sVifRet) break;  // on: one call; an import EA accepted ends the tries
                }
                sVifAfter = (int[])VifCounters().Clone();
                IList held = VifWaitList();
                sVifWaiting = held != null ? held.Count : -1;
                Dictionary<string, object> t = Util.Obj();
                t["guid"] = sVifGuid.ToString(); t["tried"] = sVifTried; t["returned"] = sVifRet; t["dropped"] = sVifDropped;
                return t;
            }
            if (op == "arrive")
            {
                if (sVifAfter == null) throw new McpException("vacimportfix_force: run op trigger before arrive");
                Lot home = sVifSim.LotHome;
                if (home == null || sVifDesc.Instantiate(home) == null) throw new McpException("setup: the made Sim could not be placed");
                sVifHeld = sVifSim.OpportunityManager.HasOpportunity(sVifGuid) ? 1 : 0;
                if (sVifHeld == 1) sVifSim.OpportunityManager.CancelOpportunity(sVifGuid);
                sVifAfter = (int[])VifCounters().Clone();
                Dictionary<string, object> v = Util.Obj();
                v["held"] = sVifHeld;
                return v;
            }
            if (op != "read") throw new McpException("vacimportfix_force: op setup|trigger|arrive|read|undo");
            if (sVifAfter == null) throw new McpException("vacimportfix_force: run op trigger before read");
            int would = sVifAfter[kVifWould] - sVifBase[kVifWould], fixedN = sVifAfter[kVifFixed] - sVifBase[kVifFixed], err = sVifAfter[kVifErr] - sVifBase[kVifErr];
            int waiting = sVifWaiting;
            bool? sw = ModOn("vacimportfix");
            string verdict = err > 0 ? "NOBUG" : sVifDropped > 0 && would > 0 && fixedN == 0 ? "BROKEN" : fixedN > 0 && sVifDropped == 0 && waiting > 0 && sVifHeld == 1 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "vacimportfix force (switch " + (sw == true ? "on" : "off") + "): " + sVifSim.FullName + " imports " + sVifGuid + " with target "
                + sVifDesc.FullName + " (alive, not instantiated) after " + sVifTried + " tries; EA dropped as a missing target " + sVifDropped
                + ", would " + would + ", deferred " + fixedN + ", waiting " + waiting + (sVifHeld < 0 ? "" : sVifHeld == 1 ? ", the Sim came: opportunity there" : ", the Sim came: opportunity LOST") + ", errors " + err + "; verdict: " + verdict;
            res["would_25120"] = would; res["fixed_9905"] = fixedN; res["errors_9909"] = err; res["dropped"] = sVifDropped;
            return res;
        }
    }
}
