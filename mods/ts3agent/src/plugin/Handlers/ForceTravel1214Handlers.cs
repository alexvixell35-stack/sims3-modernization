using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros of the travel fixes (docs/2052, TravelFix1214.cs): earlydepcap-force, vachomerezone-force,
    // tripbillsmerge-force. Each step builds the bug state with EA's own types on throw-away objects (an NPC Sim, temporary
    // households that are never in the household list), runs EA's hooked method once, synchronously, and reads the result.
    //   {op: "setup"}   builds the state and remembers the counters.
    //   {op: "trigger"} runs EA's method (counters taken right around that call, so "read" shows only its deltas).
    //   {op: "read"}    line "<sw> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //   {op: "undo"}    removes the temporary households (vachomerezone, tripbillsmerge).
    // earlydepcap_force: EA's GameStates.NumHouseholdMembersNotInWorldCountingPregnant with a TravelData whose early-leaver
    //   list holds one NPC (EA's AddEarlyDepartureSim shape). The TravelData is set and put back inside the one trigger call.
    // vachomerezone_force: EA's TravelUtil.ProcessDeedsAndMoveInHousehold on a temporary household that owns a vacation-home
    //   deed for a residential lot of this world (not player-ownable, so EA's rezoned test refunds it). Refused when the
    //   world has a base camp (EA would move the household onto it).
    // tripbillsmerge_force: EA's Household.MergeTravelData(travel) on two temporary households, the travel copy with 300 unpaid.
    public static partial class Handlers
    {
        static void RegisterForceTravel1214()
        {
            Dispatcher.Register("earlydepcap_force", ForceEarlyDepCap);
            Dispatcher.Register("vachomerezone_force", ForceVacHomeRezone);
            Dispatcher.Register("tripbillsmerge_force", ForceTripBillsMerge);
        }

        const int kTrfWould = 23480, kTrfFixed = 23488, kTrfErr = 23496;
        const int kTrfBills = 300;
        delegate void TrfMergeFn(Household travelHouse);  // EA's internal Household.MergeTravelData, called so the swapped hook runs
        static int[] sTrfBase, sTrfAfter;
        static Sim sTrfSim;
        static int sTrfCount = -1, sTrfSplit = -1, sTrfDeeds = -1, sTrfBillsAfter = -1;
        static Household sTrfHome, sTrfTravel;

        static int[] TrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTrfErr + 7) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<string, object> TrfRead(string sw, int fix, string facts, bool broken, bool fixedOk)
        {
            if (sTrfBase == null || sTrfAfter == null) throw new McpException(sw + "_force: run op setup and trigger before read");
            int would = sTrfAfter[kTrfWould + fix] - sTrfBase[kTrfWould + fix], fixd = sTrfAfter[kTrfFixed + fix] - sTrfBase[kTrfFixed + fix];
            int err = sTrfAfter[kTrfErr + fix] - sTrfBase[kTrfErr + fix];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : broken && would > 0 && fixd == 0 ? "BROKEN" : fixedOk && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + facts + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would_" + (kTrfWould + fix)] = would; r["fixed_" + (kTrfFixed + fix)] = fixd; r["errors_" + (kTrfErr + fix)] = err;
            return r;
        }

        // ---- earlydepcap -------------------------------------------------------------------------------------------
        static object ForceEarlyDepCap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            FieldInfo td = typeof(GameStates).GetField("sTravelData", BindingFlags.Static | BindingFlags.NonPublic);
            Type tdType = typeof(GameStates).GetNestedType("TravelData", BindingFlags.NonPublic);
            FieldInfo early = tdType == null ? null : tdType.GetField("mEarlyDepartures", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (td == null || early == null) throw new McpException("earlydepcap_force: GameStates.sTravelData / TravelData.mEarlyDepartures not found");
            if (op == "setup")
            {
                if (td.GetValue(null) != null) throw new McpException("earlydepcap_force: a trip is in progress (GameStates has travel data); run it in the home world");
                sTrfSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                    if (s.Household == null || s.Household == Household.ActiveHousehold || s.IsSelectable) continue;
                    sTrfSim = s; break;
                }
                if (sTrfSim == null) throw new McpException("earlydepcap_force: no NPC Sim in the world");
                sTrfBase = (int[])TrfCounters().Clone(); sTrfAfter = null; sTrfCount = sTrfSplit = -1;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = sTrfSim.FullName; return r;
            }
            if (op == "trigger")
            {
                if (sTrfSim == null) throw new McpException("earlydepcap_force: run op setup first");
                if (td.GetValue(null) != null) throw new McpException("earlydepcap_force: a trip is in progress");
                object data = Activator.CreateInstance(tdType, true);
                List<Sim> list = new List<Sim>(); list.Add(sTrfSim);
                early.SetValue(data, list);
                sTrfBase = (int[])TrfCounters().Clone();
                td.SetValue(null, data);
                try
                {
                    sTrfCount = GameStates.NumHouseholdMembersNotInWorldCountingPregnant;
                    int sims, pets;
                    GameStates.GetNumHouseholdMembersSimsAndPetsNotInWorldCountingPregnant(out sims, out pets);
                    sTrfSplit = sims + pets;
                }
                finally { td.SetValue(null, null); }
                sTrfAfter = (int[])TrfCounters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["count"] = sTrfCount; t["split"] = sTrfSplit; return t;
            }
            if (op != "read") throw new McpException("earlydepcap_force: op setup|trigger|read");
            string facts = "one NPC early leaver (" + (sTrfSim == null ? "?" : sTrfSim.FullName) + "), EA's not-in-world count " + sTrfCount + ", sims+pets " + sTrfSplit;
            return TrfRead("earlydepcap", 0, facts, sTrfCount == 0 && sTrfSplit == 0, sTrfCount >= 1 && sTrfSplit >= 1);
        }

        // ---- temporary households (vachomerezone, tripbillsmerge) --------------------------------------------------
        static Household TrfHousehold()
        {
            Household h = Household.Create(false);  // not in Household's list: no Sims, no lot, never saved by the harness
            if (h.RealEstateManager == null) h.RealEstateManager = new RealEstateManager(h);
            return h;
        }

        static void TrfUndo()
        {
            foreach (Household h in new Household[] { sTrfHome, sTrfTravel })
            {
                if (h == null || h.HasBeenDestroyed) continue;
                RealEstateManager m = h.RealEstateManager;
                if (m != null) foreach (IPropertyData p in m.AllProperties) { PropertyData pd = p as PropertyData; if (pd != null) m.RemoveFromProperties(pd); }
                h.Destroy();
            }
            sTrfHome = sTrfTravel = null;
        }

        // ---- vachomerezone -----------------------------------------------------------------------------------------
        static object ForceVacHomeRezone(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { TrfUndo(); return Util.Obj(); }
            if (op == "setup")
            {
                TrfUndo();
                if (LotManager.GetBaseCampLot() != null) throw new McpException("vachomerezone_force: this world has a base camp (EA would move the household onto it); use a home world");
                Lot pick = null;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && l.IsResidentialLot && l.ResidentialLotSubType != ResidentialLotSubType.kEP1_PlayerOwnable) { pick = l; break; }
                if (pick == null) throw new McpException("vachomerezone_force: no residential lot in this world");
                sTrfHome = TrfHousehold();
                sTrfHome.RealEstateManager.AddToProperties(new PropertyData.VacationHome(pick, sTrfHome.RealEstateManager));
                if (sTrfHome.RealEstateManager.GetAllVacationHomesInWorld(GameUtils.GetCurrentWorld()).Count != 1)
                    throw new McpException("vachomerezone_force: the deed did not register as a vacation home of this world");
                sTrfBase = (int[])TrfCounters().Clone(); sTrfAfter = null; sTrfDeeds = -1;
                Dictionary<string, object> r = Util.Obj(); r["lot"] = pick.LotId; return r;
            }
            if (op == "trigger")
            {
                if (sTrfHome == null) throw new McpException("vachomerezone_force: run op setup first");
                MethodInfo m = typeof(TravelUtil).GetMethod("ProcessDeedsAndMoveInHousehold", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Household) }, null);
                if (m == null) throw new McpException("vachomerezone_force: TravelUtil.ProcessDeedsAndMoveInHousehold not found");
                sTrfBase = (int[])TrfCounters().Clone();
                m.Invoke(null, new object[] { sTrfHome });
                sTrfAfter = (int[])TrfCounters().Clone();
                sTrfDeeds = sTrfHome.RealEstateManager.GetAllVacationHomesInWorld(GameUtils.GetCurrentWorld()).Count;
                Dictionary<string, object> t = Util.Obj(); t["deeds_left"] = sTrfDeeds; t["funds"] = sTrfHome.FamilyFunds; return t;
            }
            if (op != "read") throw new McpException("vachomerezone_force: op setup|trigger|read|undo");
            string facts = "one rezoned vacation-home deed refunded by EA, deeds left after " + sTrfDeeds;
            return TrfRead("vachomerezone", 1, facts, sTrfDeeds == 1, sTrfDeeds == 0);
        }

        // ---- tripbillsmerge ----------------------------------------------------------------------------------------
        static object ForceTripBillsMerge(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { TrfUndo(); return Util.Obj(); }
            if (op == "setup")
            {
                TrfUndo();
                sTrfHome = TrfHousehold(); sTrfTravel = TrfHousehold();
                sTrfHome.UnpaidBills = 0; sTrfTravel.UnpaidBills = kTrfBills;
                sTrfBase = (int[])TrfCounters().Clone(); sTrfAfter = null; sTrfBillsAfter = -1;
                return Util.Obj();
            }
            if (op == "trigger")
            {
                if (sTrfHome == null || sTrfTravel == null) throw new McpException("tripbillsmerge_force: run op setup first");
                MethodInfo m = typeof(Household).GetMethod("MergeTravelData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Household) }, null);
                if (m == null) throw new McpException("tripbillsmerge_force: Household.MergeTravelData not found");
                sTrfBase = (int[])TrfCounters().Clone();
                ((TrfMergeFn)Delegate.CreateDelegate(typeof(TrfMergeFn), sTrfHome, m))(sTrfTravel);  // bind-ok: internal concrete (non-virtual) method; MethodInfo.Invoke on the swapped body throws TargetException
                sTrfAfter = (int[])TrfCounters().Clone();
                sTrfBillsAfter = sTrfHome.UnpaidBills;
                sTrfTravel.RealEstateManager = new RealEstateManager(sTrfTravel);  // EA's merge handed the travel manager to home
                Dictionary<string, object> t = Util.Obj(); t["home_bills"] = sTrfBillsAfter; return t;
            }
            if (op != "read") throw new McpException("tripbillsmerge_force: op setup|trigger|read|undo");
            string facts = "trip copy unpaid " + kTrfBills + ", home unpaid after EA's merge " + sTrfBillsAfter;
            return TrfRead("tripbillsmerge", 2, facts, sTrfBillsAfter == 0, sTrfBillsAfter == kTrfBills);
        }
    }
}
