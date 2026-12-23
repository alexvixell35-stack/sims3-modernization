using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12255 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceMoodlets6()
        {
            Dispatcher.Register("moodlets6_trip", FmxTrip);
            Dispatcher.Register("betrayaltrip_force", delegate (Args a) { return FmxRun(a, 0); });
            Dispatcher.Register("heartbrokentrip_force", delegate (Args a) { return FmxRun(a, 1); });
            Dispatcher.Register("royalthumb_force", delegate (Args a) { return FmxRun(a, 2); });
            Dispatcher.Register("caravanpartner_force", delegate (Args a) { return FmxRun(a, 3); });
        }

        static readonly string[] kFmxSwitch = { "betrayaltrip", "heartbrokentrip", "royalthumb", "caravanpartner" };
        static readonly int[] kFmxWould = { 115340, 115343, 115346, 115349 };
        const BindingFlags kFmxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmxBase;
        static bool sFmxSet;
        static Sim sFmxA, sFmxB;
        static Sim sFmxMini;  // the Sim whose travel record this test made
        static string sFmxWhat;
        static bool sFmxBug;
        delegate void FmxSimFn(Sim s);
        delegate void FmxRest(Sim s, BuffInstance b);
        static readonly LongTermRelationship.InteractionBits[] kFmxBits = { LongTermRelationship.InteractionBits.Romantic, LongTermRelationship.InteractionBits.MakeCommitment, LongTermRelationship.InteractionBits.Propose, LongTermRelationship.InteractionBits.Marry };

        // An adult townsperson on a lot in everyday clothes, without a moodlet that this test gives or that forbids a change of clothes.
        static Sim FmxPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy
                    && !s.SimDescription.IsImaginaryFriend && !s.SimDescription.IsBonehilda && s.OccultManager.CurrentOccultTypes == Sims3.UI.Hud.OccultTypes.None && s.Service == null && s.Household != null && s.LotCurrent != null && s.CurrentOutfitCategory == OutfitCategories.Everyday
                    && !s.TraitManager.HasElement(TraitNames.StoneHearted) && !s.DoesSimHaveTransformationBuff() && !s.OccultManager.DisallowClothesChange() && !s.BuffManager.DisallowClothesChange(OutfitCategories.Singed)
                    && !s.BuffManager.HasAnyElement(BuffNames.Betrayed, BuffNames.HeartBroken, BuffNames.Singed, BuffNames.SingedElectricity) && (not == null || !FmxCouple(not, s))) return s;
            throw new McpException("no adult townsperson in everyday clothes on a lot");
        }

        static bool FmxCouple(Sim a, Sim b)
        {
            Relationship r = Relationship.Get(a, b, false);
            if (r == null) return false;
            foreach (LongTermRelationship.InteractionBits x in kFmxBits) if (r.LTR.HasInteractionBit(x)) return true;
            return false;
        }

        static void FmxGive(Sim s, BuffNames b, Origin o)
        {
            s.BuffManager.AddElement(b, o);
            if (!s.BuffManager.HasElement(b)) throw new McpException("setup: the Sim did not take " + b);
        }

        // The travel record EA makes of each traveller at departure.
        static MiniSimDescription FmxRecord(Sim s)
        {
            MiniSimDescription m = MiniSimDescription.Find(s.SimDescription.SimDescriptionId);
            if (m == null) { MiniSimDescription.AddMiniSim(s.SimDescription); m = MiniSimDescription.Find(s.SimDescription.SimDescriptionId); if (m != null) sFmxMini = s; }
            if (m == null) throw new McpException("setup: no travel record");
            return m;
        }

        // The step of ts3fixes that runs once after each load and arrival.
        static void FmxAfterTrip(Sim s)
        {
            Type t = FmxFixes();
            MethodInfo m = t == null ? null : t.GetMethod("M6dRepair", kFmxAll);
            if (m == null) throw new McpException("ts3fixes: M6dRepair not found");
            ((FmxSimFn)Delegate.CreateDelegate(typeof(FmxSimFn), m))(s);  // bind-ok: our own static method
        }

        static Type FmxFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            return null;
        }

        // A betrayal between two who are only dating runs out. True: EA's break-up is ordered, or done at once.
        // madeUp: before that their liking rises by more than EA asks for to save the relationship.
        static bool FmxBetrayal(Sim v, Sim n, bool trip, bool madeUp)
        {
            Relationship r = Relationship.Get(v, n, true);
            float liking = r.LTR.Liking;
            if (madeUp) r.LTR.SetLiking(0f);
            r.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic);
            BuffBetrayed.AddBuff(v, n.SimDescription, LongTermRelationshipTypes.RomanticInterest, Origin.FromRomanticBetrayal);
            BuffBetrayed.BuffInstanceBetrayed b = v.BuffManager.GetElement(BuffNames.Betrayed) as BuffBetrayed.BuffInstanceBetrayed;
            if (b == null || !b.IsBeingBetrayedBy(n.SimDescription)) throw new McpException("setup: the Sim does not feel betrayed");
            if (trip) { b.VictimDescription = FmxRecord(v); FmxAfterTrip(v); }
            if (madeUp) r.LTR.SetLiking(1f + (float)typeof(RomanceVisibilityState).GetField("kLtrLikingDeltaToFixBetrayedRelationship", kFmxAll).GetValue(null));
            bool ended = FmxTimeUp(v, n, b, r);
            r.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.Romantic);
            v.BuffManager.RemoveElement(BuffNames.Betrayed);
            if (madeUp) r.LTR.SetLiking(liking);
            return ended;
        }

        // The time of a betrayal is up. True: EA's break-up is ordered (the order is taken back), or done at once.
        static bool FmxTimeUp(Sim v, Sim n, BuffBetrayed.BuffInstanceBetrayed b, Relationship r)
        {
            b.mTimeoutCount = -1f;
            b.OnTimeOutUpdated();
            if (b.IsBeingBetrayedBy(n.SimDescription)) throw new McpException("control: the betrayer is still on the list");
            InteractionInstance i = null;
            bool ended = v.InteractionQueue.HasInteractionOfSocialActionKey("Lets Just Be Friends", ref i);
            if (ended) v.InteractionQueue.RemoveInteractionByRef(i);
            else ended = !r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Romantic);
            return ended;
        }

        // ---- a real trip and the save test (repros moodlets6-trip, moodlets6-save) ----------------------------------------
        // Two test Sims of our own in the active household: the first is betrayed by the second, the second is heartbroken over the first.
        // They are found by name, because their bodies are new after a load and after each arrival.

        const string kFmxLast = "Moodlettrip";

        static SimDescription FmxTest(string first)
        {
            Household h = Household.ActiveHousehold;
            if (h != null) foreach (SimDescription d in h.AllSimDescriptions) if (d.FirstName == first && d.LastName == kFmxLast) return d;
            return null;
        }

        static Sim FmxBody(string first)
        {
            SimDescription d = FmxTest(first);
            if (d == null || d.CreatedSim == null || d.CreatedSim.BuffManager == null) throw new McpException("the test Sim " + first + " is not here");
            return d.CreatedSim;
        }

        static Sim FmxMake(string first)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: no test Sim");
            d.FirstName = first;
            d.LastName = kFmxLast;
            Household.ActiveHousehold.Add(d);
            Vector3 pos = Sim.ActiveActor.Position, fwd = Vector3.UnitZ;
            Sim s = d.Instantiate(pos);
            if (s == null) throw new McpException("setup: the test Sim got no body");
            if (GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) s.SetPosition(pos);
            s.TraitManager.RemoveElement(TraitNames.StoneHearted);  // such a Sim takes neither moodlet
            return s;
        }

        static void FmxStart()
        {
            Household h = Household.ActiveHousehold;
            if (GameUtils.IsAnyTravelBasedWorld()) throw new McpException("setup: not at home");
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("setup: no active household with a home");
            int humans = 0;
            foreach (SimDescription d in h.AllSimDescriptions) if (d.IsHuman) humans++;
            if (humans > 6) throw new McpException("setup: the household has no room for two test Sims");
            Sim v = FmxMake("Victim"), n = FmxMake("Other");
            Relationship.Get(v, n, true).LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic);
            BuffBetrayed.AddBuff(v, n.SimDescription, LongTermRelationshipTypes.Spouse, Origin.FromRomanticBetrayal);  // Spouse only for the longest time EA gives
            FmxGive(n, BuffNames.HeartBroken, Origin.FromBreakingUp);
            BuffHeartBroken.BuffInstanceHeartBroken b = (BuffHeartBroken.BuffInstanceHeartBroken)n.BuffManager.GetElement(BuffNames.HeartBroken);
            b.MissedSim = v.SimDescription;
            b.HeartBrokenBroadcaster = new ReactionBroadcaster(v, BuffHeartBroken.HeartBrokenParams, BuffHeartBroken.HeartBrokenReaction);
        }

        static void FmxRemoveTest()
        {
            foreach (string first in new string[] { "Victim", "Other" })
            {
                SimDescription d = FmxTest(first);
                if (d == null) continue;
                d.Household.Remove(d);
                d.Dispose();
            }
        }

        static object FmxTrip(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "count"), end = "";
            if (op == "undo") { FmxRemoveTest(); r["undone"] = true; return r; }
            if (op == "start") { FmxRemoveTest(); FmxStart(); }
            Sim v = FmxBody("Victim"), n = FmxBody("Other");
            BuffBetrayed.BuffInstanceBetrayed b = v.BuffManager.GetElement(BuffNames.Betrayed) as BuffBetrayed.BuffInstanceBetrayed;
            BuffHeartBroken.BuffInstanceHeartBroken h = n.BuffManager.GetElement(BuffNames.HeartBroken) as BuffHeartBroken.BuffInstanceHeartBroken;
            if (op == "broken")
            {
                // what an arrival leaves without the fix, for a save made then
                if (b == null || h == null) throw new McpException("setup: a moodlet is missing");
                b.VictimDescription = FmxRecord(v);
                sFmxMini = null;  // the record stays: the save has to hold it
                if (h.HeartBrokenBroadcaster != null) h.HeartBrokenBroadcaster.Dispose();
                h.HeartBrokenBroadcaster = null;
            }
            else if (op == "end")
            {
                if (b == null) throw new McpException("the betrayal is gone already");
                end = ", EA's break-up when its time is up " + FmxTimeUp(v, n, b, Relationship.Get(v, n, true));
            }
            else if (op != "count" && op != "start") throw new McpException("moodlets6_trip: op start|broken|end|count|undo");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string k = "";
            for (int i = 0; c != null && c.Length > 115345 && i < 6; i++) k += (i == 0 ? "" : i % 3 == 0 ? " | " : "/") + c[115340 + i];
            r["line"] = "moodlets6 " + op + ": away " + GameUtils.IsAnyTravelBasedWorld() + ", betrayed " + (b != null) + " with the Sim's own description " + (b != null && b.VictimDescription == v.SimDescription) + end
                + ", heartbroken " + (h != null) + " with the reaction on the ex " + (h != null && h.HeartBrokenBroadcaster != null && h.HeartBrokenBroadcaster.BroadcastingObject == v) + "; counters betrayal | heart: " + k;
            return r;
        }

        // EA's change of clothes while the Sim's order is the one in the caravan. The order is put into the queue for this one call only.
        static OutfitCategories FmxDress(Sim s, string order, BuffNames b)
        {
            if (b != BuffNames.Undefined) FmxGive(s, b, Origin.None);
            if (b != BuffNames.Undefined && s.CurrentOutfitCategory != OutfitCategories.Singed) throw new McpException("setup: the Sim does not wear the singed outfit");
            Type t = typeof(GypsyCaravan).GetNestedType(order, kFmxAll);
            InteractionInstance i = (InteractionInstance)Activator.CreateInstance(t, true);
            t.GetField("Actor", kFmxAll).SetValue(i, s);
            t.GetField("mIsInCaravan", kFmxAll).SetValue(i, true);
            FieldInfo lf = typeof(InteractionQueue).GetField("mInteractionList", kFmxAll), hf = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kFmxAll);
            List<InteractionInstance> list = (List<InteractionInstance>)lf.GetValue(s.InteractionQueue);
            object head = hf.GetValue(s.InteractionQueue);
            list.Insert(0, i);
            hf.SetValue(s.InteractionQueue, true);
            try { s.SwitchToOutfitWithoutSpin(OutfitCategories.Sleepwear); }
            finally { list.Remove(i); hf.SetValue(s.InteractionQueue, head); }
            OutfitCategories now = s.CurrentOutfitCategory;
            if (b != BuffNames.Undefined) s.BuffManager.RemoveElement(b);
            if (s.CurrentOutfitCategory != OutfitCategories.Everyday) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            return now;
        }

        static object FmxRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmxSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmxUndo(); sFmxSet = true; FmxSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmxSet; FmxUndo(); return r; }
            if (!sFmxSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115351) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmxBase = (int[])c.Clone(); FmxTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmxBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmxWould[part];
            int would = c[ws] - sFmxBase[ws], fixd = c[ws + 1] - sFmxBase[ws + 1], err = c[ws + 2] - sFmxBase[ws + 2];
            bool bug;
            string detail = FmxRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmxSetup(int part, Dictionary<string, object> r)
        {
            sFmxWhat = null; sFmxBug = false;
            r["setup"] = kFmxSwitch[part];
        }

        static void FmxTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmxSwitch[part];
            sFmxA = FmxPick(null);
            switch (sw)
            {
                case "betrayaltrip":
                {
                    sFmxB = FmxPick(sFmxA);
                    if (!FmxBetrayal(sFmxA, sFmxB, false, false)) throw new McpException("control: at home the betrayal ended without a break-up");
                    bool trip = FmxBetrayal(sFmxA, sFmxB, true, false);
                    if (FmxBetrayal(sFmxA, sFmxB, true, true)) throw new McpException("control: a couple that made up on the visit was broken up");
                    sFmxBug = !trip;
                    sFmxWhat = "EA's break-up when the betrayal runs out: at home True, on a first visit " + trip + ", after making up there False";
                    break;
                }
                case "heartbrokentrip":
                {
                    Sim v = sFmxA;
                    sFmxB = FmxPick(v);
                    FmxGive(v, BuffNames.HeartBroken, Origin.FromBreakingUp);
                    BuffHeartBroken.BuffInstanceHeartBroken h = (BuffHeartBroken.BuffInstanceHeartBroken)v.BuffManager.GetElement(BuffNames.HeartBroken);
                    h.MissedSim = sFmxB.SimDescription;
                    h.HeartBrokenBroadcaster = new ReactionBroadcaster(sFmxB, BuffHeartBroken.HeartBrokenParams, BuffHeartBroken.HeartBrokenReaction);
                    FmxAfterTrip(v);
                    if (h.HeartBrokenBroadcaster == null || h.HeartBrokenBroadcaster.BroadcastingObject != sFmxB) throw new McpException("control: the reaction was gone before the trip");
                    v.BuffManager.StoreBuffsForTravel(v.SimDescription);
                    h.MissedSim = FmxRecord(sFmxB);
                    v.BuffManager.LoadBuffsFromTravel(v.SimDescription);
                    if (v.BuffManager.GetElement(BuffNames.HeartBroken) != h) throw new McpException("control: the moodlet itself did not travel");
                    FmxAfterTrip(v);
                    bool there = h.HeartBrokenBroadcaster != null && h.HeartBrokenBroadcaster.BroadcastingObject == sFmxB;
                    sFmxBug = !there;
                    sFmxWhat = "the reaction hangs on the ex: before the trip True, after it " + there;
                    break;
                }
                case "royalthumb":
                {
                    BuffInstance b = BuffManager.BuffDictionary[(ulong)BuffNames.WellRested].Clone();
                    ResourceKey plain = b.ThumbKey, royal = ResourceKey.CreatePNGKey(sFmxA.IsFemale ? "moodlet_sleptlikeaqueen" : "moodlet_sleptlikeaking", ResourceUtils.ProductVersionToGroupId(ProductVersion.EP1));
                    TentSultansTabernacle tent = new TentSultansTabernacle();
                    ((FmxRest)Delegate.CreateDelegate(typeof(FmxRest), tent, typeof(TentSultansTabernacle).GetMethod("UpdateWellRestedBuff", kFmxAll)))(sFmxA, b);  // bind-ok: EA's concrete method
                    if (b.mBuffOrigin != Origin.FromSultansTabernacle) throw new McpException("control: EA's step for the tent did not run");
                    bool shown = b.ThumbKey == royal;
                    sFmxBug = !shown;
                    sFmxWhat = "the royal picture is shown " + shown + ", the plain one " + (b.ThumbKey == plain) + "; the royal one is in the game's files " + World.ResourceExists(royal);
                    break;
                }
                case "caravanpartner":
                {
                    OutfitCategories free = FmxDress(sFmxA, "WooHooCaravanA", BuffNames.Undefined);
                    if (free != OutfitCategories.Sleepwear) throw new McpException("control: a partner without a moodlet was not changed to sleepwear, but wears " + free);
                    OutfitCategories fire = FmxDress(sFmxA, "WooHooCaravanA", BuffNames.Singed), shock = FmxDress(sFmxA, "WooHooCaravanA", BuffNames.SingedElectricity), starter = FmxDress(sFmxA, "WooHooCaravanB", BuffNames.SingedElectricity);
                    sFmxBug = fire != OutfitCategories.Singed || shock != OutfitCategories.Singed || starter != OutfitCategories.Singed;
                    sFmxWhat = "clothes after the caravan: partner " + free + ", singed partner " + fire + ", partner singed by electricity " + shock + ", starter singed by electricity " + starter;
                    break;
                }
            }
        }

        static string FmxRead(int part, out bool bug)
        {
            if (sFmxWhat == null) throw new McpException("the trigger did not end");
            bug = sFmxBug;
            return sFmxWhat;
        }

        static void FmxUndo()
        {
            if (sFmxA != null && !sFmxA.HasBeenDestroyed)
            {
                foreach (BuffNames b in new BuffNames[] { BuffNames.Betrayed, BuffNames.HeartBroken, BuffNames.Singed, BuffNames.SingedElectricity }) sFmxA.BuffManager.RemoveElement(b);
                if (sFmxA.CurrentOutfitCategory == OutfitCategories.Singed || sFmxA.CurrentOutfitCategory == OutfitCategories.Sleepwear) sFmxA.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                Relationship r = sFmxB == null || sFmxB.HasBeenDestroyed ? null : Relationship.Get(sFmxA, sFmxB, false);
                if (r != null) r.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.Romantic);
            }
            if (sFmxMini != null && sFmxMini.SimDescription != null)
            {
                System.Collections.IDictionary minis = typeof(MiniSimDescription).GetField("sMiniSims", kFmxAll).GetValue(null) as System.Collections.IDictionary;
                if (minis != null) minis.Remove(sFmxMini.SimDescription.SimDescriptionId);
            }
            sFmxA = null; sFmxB = null; sFmxMini = null;
            sFmxSet = false; sFmxBase = null;
        }
    }
}
