using System;
using System.Collections.Generic;
using System.Globalization;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Repro driver for "the game freezes after moving into an apartment" (repro move-apartment-bp): moves the whole active
    // household with the calls EA's Move dialog makes, without the dialog. The dialog's order (UI.dll MoveDialogBase / MoveDialog,
    // Sims3.Gameplay.UI.MovingDialog, Computer "Move"):
    //   new GameplayMovingModel(actor) -> SetTargetLot(lot) (MoveDialogBase.Restart) -> every transferable Sim from GetSims(true)
    //   to GetSims(false) (OnArrowClick) -> source side empty: SetTargetActiveHousehold(false) (PopulateGrids), SetSellHome(true),
    //   SetFurnitureHandling(pack) (Validate) -> GetHouseholdFunds(true/false) (UpdateFunds: fills the funds Apply writes) ->
    //   Accept: ProgressDialog.Show (OnOKClick), TargetHouseholdFunds + ActiveHouseholdThumb (MoveConfirmDialog; the thumb getter
    //   makes the temp household Apply destroys) -> Apply().
    // (move_household in StoryHandlers.cs is another command: a random townie household, lot calls only.)
    // Not the same as the dialog: no MoveDialog / MoveConfirmDialog is open, so the simulator is not paused during Apply.
    public static partial class Handlers
    {
        static void RegisterMoveHousehold()
        {
            Dispatcher.Register("move_active_household", MoveActiveHousehold);
            Dispatcher.Register("move_active_household_status", MoveActiveHouseholdStatus);
        }

        static Dictionary<string, object> sMoveHh;  // the last move_active_household: state, timestamps, target lot, error
        static long sMoveHhT0;

        static void MoveHhState(string state)
        {
            sMoveHh["state"] = state;
            sMoveHh[state + "_at"] = DateTime.UtcNow.ToString("HH:mm:ss.fff") + " / " + SimClock.CurrentTime().ToString();
            sMoveHh[state + "_s"] = Math.Round((DateTime.UtcNow.Ticks - sMoveHhT0) / 1e7, 2);
        }

        // the furnished free houses of MovingDialog.Show (Result.HouseSelect: not empty of objects, no household), lowest lot id first
        static Lot MoveHhHouse(Household hh)
        {
            Lot best = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsResidentialLot || lot.ResidentialLotSubType == ResidentialLotSubType.kEP10_PrivateLot
                    || UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(lot) || lot.IsApartmentLot || lot.Household != null || lot == hh.LotHome) continue;
                if (World.LotIsEmpty(lot.LotId) && lot.IsLotEmptyFromObjects()) continue;
                if (best == null || lot.LotId < best.LotId) best = lot;
            }
            return best;
        }

        // the apartment list of MovingDialog.Show (Result.HouseSelect), lowest lot id first so every run picks the same lot
        static Lot MoveHhApartment(Household hh)
        {
            Lot best = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsResidentialLot || lot.ResidentialLotSubType == ResidentialLotSubType.kEP10_PrivateLot
                    || UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(lot) || !lot.IsApartmentLot) continue;
                if (lot.Household != null && lot.Household.HouseholdId == hh.HouseholdId) continue;  // !model.HouseholdIsSource
                if (best == null || lot.LotId < best.LotId) best = lot;
            }
            return best;
        }

        // move_active_household {lot: "0x..." | decimal | name: "part of the lot name or address" | kind: "apartment", furniture?: false}: queues the move and returns at once;
        // poll move_active_household_status (done / error). The whole active household moves; NPC roommates stay as in the dialog.
        static object MoveActiveHousehold(Args a)
        {
            RequireLive();
            Household hh = Household.ActiveHousehold;
            if (hh == null || hh.LotHome == null) throw new McpException("no active household with a home lot");
            if (sMoveHh != null && ((string)sMoveHh["state"] == "queued" || (string)sMoveHh["state"] == "applying"))
                throw new McpException("move_active_household already " + sMoveHh["state"]);
            Lot target;
            if (a.Has("lot"))
            {
                string q = a.Str("lot");
                ulong id = q.StartsWith("0x") || q.StartsWith("0X") ? ulong.Parse(q.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : a.ULong("lot");
                target = LotManager.GetLot(id);
                if (target == null) throw new McpException("no lot " + q);
            }
            else if (a.Has("name"))
            {
                // Late Night apartments are plain furnished lots (IsApartmentLot is the University Life roommate type): match the lot's
                // name or address the way the player sees it, with the house list filter of MovingDialog.Show
                string q = a.Str("name").ToLowerInvariant();
                target = null;
                string seen = "";
                int n = 0;
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot.IsWorldLot || !lot.IsResidentialLot || lot.ResidentialLotSubType == ResidentialLotSubType.kEP10_PrivateLot
                        || (!lot.IsApartmentLot && lot.Household != null) || lot == hh.LotHome) continue;
                    string nm = (lot.Name ?? "") + " | " + (lot.Address ?? "");
                    if (n++ < 16) seen += (seen.Length > 0 ? "; " : "") + nm;
                    if (target == null && nm.ToLowerInvariant().Contains(q)) target = lot;
                }
                if (target == null) throw new McpException("no free residential lot named like '" + a.Str("name") + "' (" + n + " free: " + seen + ")");
            }
            else
            {
                string kind = a.Str("kind", "");
                if (kind != "apartment" && kind != "house") throw new McpException("give lot, name, or kind: \"apartment\" | \"house\"");
                target = kind == "house" ? MoveHhHouse(hh) : MoveHhApartment(hh);
                if (target == null) throw new McpException("no " + kind + " lot the household could move into");
            }
            if (target == hh.LotHome) throw new McpException("that lot is the household's home already");
            bool furniture = a.Bool("furniture", false);
            Sim actor = Sim.ActiveActor != null && Sim.ActiveActor.Household == hh ? Sim.ActiveActor : hh.Sims[0];

            Dictionary<string, object> st = Util.Obj();
            sMoveHh = st;
            sMoveHhT0 = DateTime.UtcNow.Ticks;
            st["error"] = null;
            st["done"] = false;
            st["target"] = Util.LotName(target);
            st["target_id"] = Util.Id(target.LotId);
            st["target_occupied"] = target.Household != null;
            st["from"] = Util.LotName(hh.LotHome);
            st["actor"] = actor.FullName;
            MoveHhState("queued");
            ulong targetId = target.LotId;
            RunAsync("move_active_household", delegate
            {
                try
                {
                    // Computer "Move" (Computer.cs:4773-4796): its gate, and the roommates a house household dismisses first
                    string why = null;
                    if (Sims3.Gameplay.Moving.MovingSituation.MovingInProgress || !InWorldSubState.IsEditTownValid(actor.LotHome, ref why))
                        throw new McpException("the game would not offer Move now: " + (why ?? "MoveInProgress"));
                    if (!hh.LotHome.IsApartmentLot && hh.GetNumberOfRoommates() > 0) Household.RoommateManager.StopAcceptingRoommates(true);

                    GameplayMovingModel model = new GameplayMovingModel(actor);
                    model.SetTargetLot(targetId);
                    Dictionary<ISimDescription, bool> source = model.GetSims(true), dest = model.GetSims(false);
                    foreach (KeyValuePair<ISimDescription, bool> kv in new List<KeyValuePair<ISimDescription, bool>>(source))
                        if (kv.Value) { source.Remove(kv.Key); dest.Add(kv.Key, true); }  // value false: an NPC roommate, greyed out in the dialog
                    model.SetTargetActiveHousehold(false);
                    bool sell = source.Count == 0;  // the sell panel shows only for an empty side; hidden, Accept sets both false
                    model.SetSellHome(sell);
                    model.SetFurnitureHandling(sell && furniture);
                    model.SetMoveAway(false);
                    st["sell_home"] = sell;
                    st["pack_furniture"] = sell && furniture;
                    st["stay_behind"] = source.Count;
                    st["funds_source"] = model.GetHouseholdFunds(true);
                    st["funds_target"] = model.GetHouseholdFunds(false);
                    string r1 = null, r2 = null;
                    MoveValidity v1 = model.IsLotValid(true, ref r1), v2 = model.IsLotValid(false, ref r2);
                    st["valid"] = v1.ToString() + "/" + v2.ToString();
                    if (v1 != MoveValidity.All || v2 != MoveValidity.All)  // the dialog greys out Accept
                    {
                        model.OnDialogCancelled();
                        throw new McpException("the dialog would not allow this move: " + r1 + " " + r2);
                    }
                    ProgressDialog.Show(Localization.LocalizeString("Ui/Caption/Global:Processing"));
                    st["confirm_funds"] = model.TargetHouseholdFunds;
                    ThumbnailKey thumb = model.ActiveHouseholdThumb;
                    MoveHhState("applying");
                    string guardLast;
                    int guardBefore = MoveGuardCaught(out guardLast);
                    model.Apply();
                    // moveapplyguard (docs/2022) swallows an exception of Apply: it must still read as threw here
                    if (MoveGuardCaught(out guardLast) > guardBefore) { st["error"] = "moveapplyguard caught: " + guardLast; MoveHhState("threw"); }
                    else MoveHhState("applied");
                }
                catch (Exception e)
                {
                    st["error"] = DescribeError(e);
                    MoveHhState(e is McpException ? "refused" : "threw");
                }
                st["done"] = true;
            });
            return MoveActiveHouseholdStatus(a);
        }

        // ts3fixes' moveapplyguard (docs/2022): exceptions of GameplayMovingModel.Apply it caught this session and the last
        // one's line; -1 when ts3fixes is not loaded.
        static int MoveGuardCaught(out string last)
        {
            last = null;
            const System.Reflection.BindingFlags kS = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                System.Reflection.FieldInfo l = t != null ? t.GetField("sMagLast", kS) : null;
                if (l == null) continue;
                last = l.GetValue(null) as string;
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                return c != null && c.Length > 22001 ? c[22001] : -1;  // moveapplyguard caught (PatchCounters 22001)
            }
            return -1;
        }

        // move_active_household_status: the last move_active_household (state queued / applying / applied / threw / refused, done, error) plus
        // what the game shows now: active household, its home, home_is_target, the modal window, and every household Sim's lot,
        // interaction and moving flag (in a MovingSituation). moving counts those Sims; moving_in_progress is EA's own flag.
        static object MoveActiveHouseholdStatus(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            if (sMoveHh == null) { r["state"] = "none"; r["done"] = false; r["error"] = null; }
            else foreach (KeyValuePair<string, object> kv in sMoveHh) r[kv.Key] = kv.Value;
            Household hh = Household.ActiveHousehold;
            Lot home = hh != null ? hh.LotHome : null;
            r["household"] = hh != null ? hh.Name : null;
            r["home"] = Util.LotName(home);
            r["home_id"] = home != null ? Util.Id(home.LotId) : null;
            r["home_is_target"] = home != null && sMoveHh != null && Util.Id(home.LotId) == (string)sMoveHh["target_id"];
            WindowBase modal = UIManager.GetModalWindow();
            r["modal"] = modal != null;
            if (modal != null)
            {
                List<string> texts = new List<string>();
                CollectTexts(modal, texts, 0);
                r["modal_title"] = texts.Count > 0 ? texts[0] : null;
            }
            r["moving_in_progress"] = Sims3.Gameplay.Moving.MovingSituation.MovingInProgress;
            r["model_moving"] = GameplayMovingModel.MovingCurrentlyInProgress;
            string guardLast;
            r["apply_guard_caught"] = MoveGuardCaught(out guardLast);
            r["apply_guard_last"] = guardLast;
            int moving = 0;
            List<object> sims = new List<object>();
            if (hh != null)
                foreach (Sim s in hh.AllActors)
                {
                    Dictionary<string, object> d = Util.Obj();
                    bool m = Sims3.Gameplay.Moving.MovingSituation.MovingInProgressForSim(s);
                    if (m) moving++;
                    d["name"] = s.FullName;
                    d["lot"] = Util.LotName(s.LotCurrent);
                    d["at_home"] = s.LotCurrent == home;
                    d["interaction"] = s.CurrentInteraction != null ? s.CurrentInteraction.GetType().FullName : null;
                    d["moving"] = m;
                    sims.Add(d);
                }
            r["moving"] = moving;
            r["sims"] = sims;
            return r;
        }
    }
}
