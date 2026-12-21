using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros of docs/2041 (ts3fixes BuffFix.cs; repros <sw>-force, queue force-pr1116-1221). One agent step per
    // switch, all on one NPC (the base switches act on non-household Sims; the repros flip the hh twin with them):
    //   fulfilledaxis_force           AddElement(FeelingImportant, FromBeingTraitAvantGarde) (TraitFunctions' call): the
    //                                 instance's axis (EA: Fulfilled, which MoodManager never sums) and the bar share.
    //   zeromoodbuffs_force           AddElement(EnjoyingMusic, FromJukeBox) (the jukebox's call): the moodlet's value (EA: 0).
    //   meditatementalcat_force       Scared on the NPC, then MartialArts' 15-minute step: GetRandomBuffOfGivenCategoryAndPolarity
    //                                 (Mental, Negative) and RemoveElement of the pick (EA: no buff has a category, nothing picked).
    //   cozyfirerestore_force         the fireplace's AddElement(CozyFire, 10, FromWarmFire, source id), then Warm Self's
    //                                 AddElement(Warmed), then Warmed ends (RemoveElement): Cozy Fire back or gone.
    //   singedreact_force             a second NPC (no service Sim) placed next to the first, then Singed on the first: did the
    //                                 witness get EA's Shocked reaction (EA: service Sims only).
    //   travelbuffsideeffects_force   Power Nap on the NPC and Energy at -50, then BuffManager.StoreBuffsForTravel (the travel
    //                                 store): Energy after (EA: Power Nap's OnRemoval maxes six motives).
    // ops: {op: "setup"} picks the Sim(s) and builds the state (McpException when none fits), remembers the counters;
    //      {op: "trigger"} EA's call; {op: "read"} "line" = "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG"
    //      plus the counter deltas since setup (BROKEN = EA's outcome and would up, FIXED = the fixed outcome and fixed up);
    //      {op: "undo"} takes the test moodlets off (travel: LoadBuffsFromTravel gives the stored buffs back).
    // A moodlet whose data has a delay timer is put in with EA's AddElementIgnoreDelay after the delayed entry is dropped, so
    // the read sees the instance (the delay only postpones the same AddBuff).
    public static partial class Handlers
    {
        static void RegisterForceBuff()
        {
            Dispatcher.Register("fulfilledaxis_force", delegate (Args a) { return ForceBuff("fulfilledaxis", a); });
            Dispatcher.Register("zeromoodbuffs_force", delegate (Args a) { return ForceBuff("zeromoodbuffs", a); });
            Dispatcher.Register("meditatementalcat_force", delegate (Args a) { return ForceBuff("meditatementalcat", a); });
            Dispatcher.Register("cozyfirerestore_force", delegate (Args a) { return ForceBuff("cozyfirerestore", a); });
            Dispatcher.Register("singedreact_force", delegate (Args a) { return ForceBuff("singedreact", a); });
            Dispatcher.Register("travelbuffsideeffects_force", delegate (Args a) { return ForceBuff("travelbuffsideeffects", a); });
        }

        class BfState
        {
            public Sim Sim, Witness;
            public int[] Base;
            public int Bar0, WitnessQueue0;
            public float Energy0;
            public string Facts = "";
            public bool Triggered;
            public BuffNames Picked = BuffNames.Undefined;
        }

        static readonly Dictionary<string, BfState> sBfStates = new Dictionary<string, BfState>();

        // would / fixed / errors slots per switch (ts3fixes BuffFix.cs, block 23040-23079)
        static int[] BfSlots(string sw)
        {
            switch (sw)
            {
                case "fulfilledaxis": return new int[] { 23040, 23041, 23043 };
                case "zeromoodbuffs": return new int[] { 23044, 23045, 23046 };
                case "meditatementalcat": return new int[] { 23047, 23048, 23049 };
                case "cozyfirerestore": return new int[] { 23050, 23052, 23054 };
                case "singedreact": return new int[] { 23055, 23056, 23057 };
                default: return new int[] { 23058, 23059, 23060 };
            }
        }

        static int[] BfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23060) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without BuffFix's counters)");
            return c;
        }

        static bool BfNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.IsHuman
                && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsMummy && !s.SimDescription.IsMatureMermaid && !s.IsEP11Bot
                && s.BuffManager != null && s.MoodManager != null && s.Motives != null && s.Service == null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        // EA's add; when the data has a delay timer the delayed entry is dropped and the same add made with EA's AddElementIgnoreDelay
        static bool BfEnsure(BuffManager bm, BuffNames guid, Origin origin)
        {
            if (bm.GetElement(guid) != null) return true;
            bm.RemoveElement((ulong)guid, false);  // only the delayed entry: no instance, ref counts kept
            bm.AddElementIgnoreDelay(guid, int.MaxValue, origin);
            return bm.GetElement(guid) != null;
        }

        static string BfBuff(BuffManager bm, BuffNames guid)
        {
            BuffInstance bi = bm.GetElement(guid);
            return bi == null ? guid + " none" : guid + " axis " + bi.mAxisEffected + " value " + bi.mEffectValue;
        }

        static object ForceBuff(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            BfState st;
            sBfStates.TryGetValue(sw, out st);
            if (op == "undo")
            {
                bool had = st != null;
                if (st != null) BfUndo(sw, st);
                sBfStates.Remove(sw);
                Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u;
            }
            if (op == "setup")
            {
                if (st != null) BfUndo(sw, st);
                st = new BfState();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!BfNpc(s)) continue;
                    if (st.Sim == null) st.Sim = s;
                    else if (sw == "singedreact" && st.Witness == null && s.SimDescription.ChildOrAbove) st.Witness = s;
                    if (st.Sim != null && (sw != "singedreact" || st.Witness != null)) break;
                }
                if (st.Sim == null) throw new McpException(sw + "_force: no instantiated adult human NPC outside the active household");
                if (sw == "singedreact" && st.Witness == null) throw new McpException("singedreact_force: no second NPC (no service Sim) to witness");
                BfSetup(sw, st);
                st.Base = (int[])BfCounters().Clone();
                sBfStates[sw] = st;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = st.Sim.FullName; r["setup"] = st.Facts;
                if (st.Witness != null) r["witness"] = st.Witness.FullName;
                return r;
            }
            if (st == null || st.Base == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                BfTrigger(sw, st);
                st.Triggered = true;
                Dictionary<string, object> t = Util.Obj(); t["triggered"] = st.Facts; return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (!st.Triggered) throw new McpException(sw + "_force: run op trigger first");
            int[] c = BfCounters();
            int[] sl = BfSlots(sw);
            int would = c[sl[0]] - st.Base[sl[0]], fixd = c[sl[1]] - st.Base[sl[1]], err = c[sl[2]] - st.Base[sl[2]];
            int bug = BfOutcome(sw, st);  // 1 EA's outcome, 2 the fixed one, 0 neither
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : bug == 1 && would > 0 && fixd == 0 ? "BROKEN" : bug == 2 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + st.Sim.FullName + " (npc): " + st.Facts
                + "; counters would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + sl[0]] = would; res["fixed_" + sl[1]] = fixd; res["errors_" + sl[2]] = err;
            return res;
        }

        static void BfSetup(string sw, BfState st)
        {
            Sim s = st.Sim;
            BuffManager bm = s.BuffManager;
            switch (sw)
            {
                case "fulfilledaxis":
                    bm.RemoveElement(BuffNames.FeelingImportant);
                    st.Bar0 = BmpBar(s);
                    st.Facts = "FeelingImportant off, bar " + st.Bar0;
                    break;
                case "zeromoodbuffs":
                    bm.RemoveElement(BuffNames.EnjoyingMusic);
                    st.Bar0 = BmpBar(s);
                    st.Facts = "EnjoyingMusic off, bar " + st.Bar0;
                    break;
                case "meditatementalcat":
                    bm.AddElement(BuffNames.Scared, Origin.FromFire);
                    if (!BfEnsure(bm, BuffNames.Scared, Origin.FromFire)) throw new McpException("meditatementalcat_force: Scared could not be added to " + s.FullName);
                    if (bm.GetRandomBuffOfGivenCategoryAndPolarity(BuffCategory.Mental, BuffPolarity.Negative) != null && !ModOn("meditatementalcat").GetValueOrDefault())
                        throw new McpException("meditatementalcat_force: EA's Mental pick found a moodlet with the switch off (a buff category exists: no bug to show)");
                    st.Facts = "Scared on";
                    break;
                case "cozyfirerestore":
                    bm.RemoveElement(BuffNames.Warmed);
                    bm.RemoveElement(BuffNames.CozyFire);  // clears an old ref-count entry and a delayed add
                    if (!bm.AddElement(BuffNames.CozyFire, 10, Origin.FromWarmFire, s.ObjectId.Value) && bm.BuffActiveCount(BuffNames.CozyFire) == 0)
                        throw new McpException("cozyfirerestore_force: the fireplace's AddElement(CozyFire, id) was refused for " + s.FullName);
                    if (bm.GetElement(BuffNames.CozyFire) == null)  // delay timer: the source is counted, the instance comes later
                    {
                        bm.RemoveElement((ulong)BuffNames.CozyFire, false);
                        bm.AddElementIgnoreDelay(BuffNames.CozyFire, 10, Origin.FromWarmFire);
                    }
                    if (bm.GetElement(BuffNames.CozyFire) == null || bm.BuffActiveCount(BuffNames.CozyFire) == 0)
                        throw new McpException("cozyfirerestore_force: Cozy Fire not on " + s.FullName + " with a counted source (" + BfBuff(bm, BuffNames.CozyFire) + ", sources " + bm.BuffActiveCount(BuffNames.CozyFire) + ")");
                    st.Facts = BfBuff(bm, BuffNames.CozyFire) + ", sources " + bm.BuffActiveCount(BuffNames.CozyFire);
                    break;
                case "singedreact":
                    Sim w = st.Witness;
                    w.InteractionQueue.CancelAllInteractions();
                    w.SetPosition(s.Position + s.ForwardVector * 1.5f);
                    float dist = (w.Position - s.Position).Length();
                    if (w.RoomId != s.RoomId || dist > 4f)
                        throw new McpException("singedreact_force: witness " + w.FullName + " not next to " + s.FullName + " in the same room (room " + w.RoomId + " vs " + s.RoomId + ", " + dist + " m)");
                    bm.RemoveElement(BuffNames.Singed);
                    bm.RemoveElement(BuffNames.SingedElectricity);
                    st.WitnessQueue0 = w.InteractionQueue.Count;
                    st.Facts = "witness " + w.FullName + " (no service Sim) " + dist.ToString("0.0") + " m away, same room";
                    break;
                default:  // travelbuffsideeffects
                    bm.RemoveElement(BuffNames.PowerNap);
                    bm.AddElement(BuffNames.PowerNap, Origin.None);
                    if (!BfEnsure(bm, BuffNames.PowerNap, Origin.None)) throw new McpException("travelbuffsideeffects_force: Power Nap could not be added to " + s.FullName);
                    s.Motives.SetValue(CommodityKind.Energy, -50f);
                    st.Energy0 = s.Motives.GetValue(CommodityKind.Energy);
                    st.Facts = "Power Nap on, Energy " + st.Energy0.ToString("0");
                    break;
            }
        }

        static void BfTrigger(string sw, BfState st)
        {
            Sim s = st.Sim;
            BuffManager bm = s.BuffManager;
            switch (sw)
            {
                case "fulfilledaxis":
                    bm.AddElement(BuffNames.FeelingImportant, Origin.FromBeingTraitAvantGarde);
                    if (!BfEnsure(bm, BuffNames.FeelingImportant, Origin.FromBeingTraitAvantGarde)) throw new McpException("fulfilledaxis_force: FeelingImportant not added to " + s.FullName);
                    st.Facts = BfBuff(bm, BuffNames.FeelingImportant) + " bar share " + (BmpBar(s) - st.Bar0);
                    break;
                case "zeromoodbuffs":
                    bm.AddElement(BuffNames.EnjoyingMusic, Origin.FromJukeBox);
                    if (!BfEnsure(bm, BuffNames.EnjoyingMusic, Origin.FromJukeBox)) throw new McpException("zeromoodbuffs_force: EnjoyingMusic not added to " + s.FullName);
                    st.Facts = "jukebox " + BfBuff(bm, BuffNames.EnjoyingMusic) + " (EA's IncreasedMoodScore " + BuffEnjoyingMusic.IncreasedMoodScore + ") bar share " + (BmpBar(s) - st.Bar0);
                    break;
                case "meditatementalcat":
                    BuffInstance pick = bm.GetRandomBuffOfGivenCategoryAndPolarity(BuffCategory.Mental, BuffPolarity.Negative);  // MartialArts' meditation step
                    if (pick != null) { st.Picked = (BuffNames)pick.BuffGuid; bm.RemoveElement(pick.BuffGuid); }
                    st.Facts = "meditation pick " + (pick == null ? "none" : st.Picked.ToString()) + ", Scared after " + (bm.HasElement(BuffNames.Scared) ? "on" : "off");
                    break;
                case "cozyfirerestore":
                    bm.AddElement(BuffNames.Warmed, Origin.FromWarmFire);  // Warm Self's call
                    if (!BfEnsure(bm, BuffNames.Warmed, Origin.FromWarmFire)) throw new McpException("cozyfirerestore_force: Warmed not added to " + s.FullName);
                    string during = bm.HasElement(BuffNames.CozyFire) ? "on" : "off";
                    int srcDuring = bm.BuffActiveCount(BuffNames.CozyFire);
                    bm.RemoveElement(BuffNames.Warmed);  // Warmed ends: BuffWarmed.OnRemoval
                    st.Facts = "Warmed added (Cozy Fire " + during + ", sources " + srcDuring + ") and ended; after: " + BfBuff(bm, BuffNames.CozyFire) + ", sources " + bm.BuffActiveCount(BuffNames.CozyFire);
                    break;
                case "singedreact":
                    bm.AddElement(BuffNames.Singed, Origin.FromFire);
                    if (!BfEnsure(bm, BuffNames.Singed, Origin.FromFire)) throw new McpException("singedreact_force: Singed not added to " + s.FullName);
                    st.Facts = "Singed on; witness " + st.Witness.FullName + " queue " + st.WitnessQueue0 + " -> " + st.Witness.InteractionQueue.Count;
                    break;
                default:
                    bm.StoreBuffsForTravel(s.SimDescription);  // the travel store: RemoveAllElements runs each OnRemoval
                    st.Facts = "stored for travel; Power Nap " + (bm.HasElement(BuffNames.PowerNap) ? "on" : "off") + ", Energy " + st.Energy0.ToString("0") + " -> " + s.Motives.GetValue(CommodityKind.Energy).ToString("0");
                    break;
            }
        }

        // 1 = EA's outcome (the bug), 2 = the fixed outcome, 0 = neither
        static int BfOutcome(string sw, BfState st)
        {
            BuffManager bm = st.Sim.BuffManager;
            switch (sw)
            {
                case "fulfilledaxis":
                {
                    BuffInstance bi = bm.GetElement(BuffNames.FeelingImportant);
                    return bi == null ? 0 : bi.mAxisEffected == MoodAxis.Fulfilled ? 1 : bi.mAxisEffected == MoodAxis.Happy ? 2 : 0;
                }
                case "zeromoodbuffs":
                {
                    BuffInstance bi = bm.GetElement(BuffNames.EnjoyingMusic);
                    return bi == null ? 0 : bi.mEffectValue == 0 ? 1 : bi.mEffectValue > 0 ? 2 : 0;
                }
                case "meditatementalcat":
                    return st.Picked == BuffNames.Undefined && bm.HasElement(BuffNames.Scared) ? 1 : st.Picked != BuffNames.Undefined ? 2 : 0;
                case "cozyfirerestore":
                {
                    BuffInstance bi = bm.GetElement(BuffNames.CozyFire);
                    return bi == null || bi.mEffectValue == 0 ? 1 : 2;
                }
                case "singedreact":
                    return st.Witness.InteractionQueue.Count > st.WitnessQueue0 ? 2 : 1;
                default:
                {
                    float e = st.Sim.Motives.GetValue(CommodityKind.Energy);
                    return e >= 99f ? 1 : e < st.Energy0 + 20f ? 2 : 0;
                }
            }
        }

        static void BfUndo(string sw, BfState st)
        {
            Sim s = st.Sim;
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null) return;
            BuffManager bm = s.BuffManager;
            try
            {
                switch (sw)
                {
                    case "fulfilledaxis": bm.RemoveElement(BuffNames.FeelingImportant); break;
                    case "zeromoodbuffs": bm.RemoveElement(BuffNames.EnjoyingMusic); break;
                    case "meditatementalcat": bm.RemoveElement(BuffNames.Scared); break;
                    case "cozyfirerestore": bm.RemoveElement(BuffNames.Warmed); bm.RemoveElement(BuffNames.CozyFire); break;
                    case "singedreact": bm.RemoveElement(BuffNames.Singed); break;
                    default:
                        if (s.SimDescription != null && s.SimDescription.TravelBuffs != null) bm.LoadBuffsFromTravel(s.SimDescription);
                        bm.RemoveElement(BuffNames.PowerNap);
                        break;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
        }
    }
}
