using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repro of the household-move fix marrymovehomevalue (MoveFix.cs, docs/2042). Counters 23080/23081 (would / fixed),
    // 23097 errors of all eight move fixes. {op: "setup"} picks the case and remembers the counters; {op: "trigger"} runs EA's
    // own method once (synchronous; the counters are taken right around it); {op: "read"} returns "line" =
    // "marrymovehomevalue force (switch off|on): <facts>; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG" and the deltas.
    //   marrymovehomevalue_force  EA's marriage model GameplayMovingModel(player Sim, NPC); every Sim of its target list is
    //                             moved to the source list, as the move dialog does when the player's whole household moves
    //                             into the spouse's home; then GetHouseholdFunds(true), as MoveDialogBase asks it. The
    //                             player's home is not an apartment, the furniture is not packed. BROKEN = the new funds are
    //                             the two households' funds only (the vacated home's value lost); FIXED = they include EA's
    //                             GetTargetLotCost(). The model is cancelled after (OnDialogCancelled + OnCanceled). The
    //                             repro runs it with marrymovefunds and movesharegiver off, so EA's sum is the only other term.
    public static partial class Handlers
    {
        static void RegisterForceMoveFix()
        {
            Dispatcher.Register("marrymovehomevalue_force", ForceMarryMoveHomeValue);
        }

        const int kMvxWould = 23080, kMvxErrors = 23097;
        const BindingFlags kMvxInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static Sim sMvxActor, sMvxNpc;
        static int sMvxSrcBase, sMvxTgtFunds, sMvxWorth, sMvxEaCost, sMvxNew, sMvxMoved;
        static int[] sMvxBase, sMvxAfter;

        static int[] MvxCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMvxErrors) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceMarryMoveHomeValue(Args a)
        {
            RequireLive();
            const string sw = "marrymovehomevalue";
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Household act = Household.ActiveHousehold;
                if (act == null || act.LotHome == null) throw new McpException(sw + "_force: no active household with a home lot");
                // what the model and the fix read (GameStates.IsOnVacation / IsTravelling are not: #1109's p1221h on arm was refused
                // by a passing game state 3 s after a good off arm)
                if (act.IsTravelHousehold || GameUtils.IsAnyTravelBasedWorld())
                    throw new McpException(sw + "_force: travel world (EA's marriage move credits nothing there): travel household "
                        + act.IsTravelHousehold + ", travel-based world " + GameUtils.IsAnyTravelBasedWorld());
                if (act.LotHome.IsApartmentLot) throw new McpException(sw + "_force: the active household lives in an apartment (EA credits that already)");
                if (act.LotHome.Cost <= 0) throw new McpException(sw + "_force: the active household's home lot has no value");
                Sim actor = null;
                foreach (Sim s in act.Sims) if (FfxAdult(s) && s.IsSelectable) { actor = s; break; }
                if (actor == null) throw new McpException(sw + "_force: no selectable young adult or older in the active household");
                Sim pick = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    // a real NPC family with a home (EA's base is its funds then), not the shared NPC / tourist household
                    if (h == null || h == act || h.IsSpecialHousehold || h.IsTouristHousehold || h == Household.NpcHousehold || h.LotHome == null) continue;
                    foreach (Sim s in h.Sims) if (FfxAdult(s) && !s.IsSelectable) { pick = s; break; }
                    if (pick != null) break;
                }
                if (pick == null) throw new McpException(sw + "_force: no NPC household with a home lot and a young adult or older");
                sMvxActor = actor; sMvxNpc = pick; sMvxAfter = null;
                sMvxBase = (int[])MvxCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["npc"] = pick.FullName; r["player_home_cost"] = act.LotHome.Cost; r["player_funds"] = act.FamilyFunds;
                return r;
            }
            if (sMvxNpc == null || sMvxBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo fSrc = typeof(GameEntryMovingModel).GetField("mSourceHouseholdFunds", kMvxInst), fTgt = typeof(GameEntryMovingModel).GetField("mTargetHouseholdFunds", kMvxInst);
                MethodInfo cost = typeof(GameEntryMovingModel).GetMethod("GetTargetLotCost", kMvxInst, null, Type.EmptyTypes, null);
                if (fSrc == null || fTgt == null || cost == null) throw new McpException(sw + "_force: GameEntryMovingModel.mSourceHouseholdFunds / mTargetHouseholdFunds / GetTargetLotCost not found");
                GameplayMovingModel m = null;
                try
                {
                    m = new GameplayMovingModel(sMvxActor, sMvxNpc);
                    Dictionary<ISimDescription, bool> src = m.GetSims(true), tgt = m.GetSims(false);
                    // the dialog's move of every Sim to the spouse's side: the player's household leaves its home
                    List<ISimDescription> keys = new List<ISimDescription>(tgt.Keys);
                    foreach (ISimDescription d in keys) { if (!src.ContainsKey(d)) src.Add(d, tgt[d]); tgt.Remove(d); }
                    sMvxMoved = keys.Count;
                    sMvxSrcBase = (int)fSrc.GetValue(m); sMvxTgtFunds = (int)fTgt.GetValue(m);
                    // the home's worth is the lot's Cost; EA's GetTargetLotCost prices the model's mHouseboatSize first, left at 0
                    // (Small, not None) by the marriage constructors: 12-21b read 0 there and the off arm said NOBUG
                    FieldInfo fLot = typeof(GameEntryMovingModel).GetField("mTargetLot", kMvxInst);
                    Lot home = fLot == null ? null : fLot.GetValue(m) as Lot;
                    if (home == null) throw new McpException(sw + "_force: the marriage model has no target lot (the player's home)");
                    sMvxWorth = home.Cost;
                    sMvxEaCost = (int)cost.Invoke(m, null);
                    sMvxBase = (int[])MvxCounters().Clone();
                    sMvxNew = m.GetHouseholdFunds(true);
                    sMvxAfter = (int[])MvxCounters().Clone();
                }
                finally
                {
                    if (m != null) { m.OnDialogCancelled(); m.OnCanceled(); }
                }
                Dictionary<string, object> t = Util.Obj();
                t["new_source_funds"] = sMvxNew; t["home_worth"] = sMvxWorth; t["ea_target_lot_cost"] = sMvxEaCost;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read");
            if (sMvxAfter == null) throw new McpException(sw + "_force: run op trigger before read");
            int eaSum = sMvxSrcBase + sMvxTgtFunds;
            int would = sMvxAfter[kMvxWould] - sMvxBase[kMvxWould], fix = sMvxAfter[kMvxWould + 1] - sMvxBase[kMvxWould + 1], err = sMvxAfter[kMvxErrors] - sMvxBase[kMvxErrors];
            bool bug = sMvxWorth > 0 && sMvxNew == eaSum, fixedShown = sMvxWorth > 0 && sMvxNew == eaSum + sMvxWorth;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && bug ? "BROKEN" : fix > 0 && would == 0 && fixedShown ? "FIXED" : "NOBUG";
            bool? on = ModOn(sw);
            Dictionary<string, object> r2 = Util.Obj();
            r2["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): marriage, the player's household (" + sMvxMoved + " Sims with the spouse) moves into the spouse's home;"
                + " family funds " + sMvxSrcBase + " + player's funds " + sMvxTgtFunds + " = " + eaSum + ", vacated home worth " + sMvxWorth + " (EA's GetTargetLotCost " + sMvxEaCost + "); new funds " + sMvxNew
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r2["would_" + kMvxWould] = would; r2["fixed_" + (kMvxWould + 1)] = fix; r2["errors_" + kMvxErrors] = err;
            return r2;
        }
    }
}
