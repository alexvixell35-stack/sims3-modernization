using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12303 (one agent step per switch; ops setup|trigger|act|read|undo; act is polled until "done"; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). All on the home lot of one
    // household, with new beds made for the test:
    //   bedtakenover_force:     A owns single bed 1, C gets the order Sleep on it as from the pie menu. When C owns it, C is called out of the
    //                           bed, and only then A is looked at: EA's score hides nothing but a bed that A could still share. Read: A's
    //                           entry, EA's own test and score of the free bed 2 for A, and EA's own search for a place to sleep. A isn't
    //                           sent to bed: score and test are measured, not a walk to bed. op afterload: the same entry in a loaded save.
    //   woohoosleepowner_force: a couple owns double bed 1, a third Sim (if there is one at home) both halves of bed 2; EA's own
    //                           MakeSimsWooHooOnMe on bed 2 with an idle leading Sim, which makes the WooHoo autonomous. Read when the partner sleeps.
    //                           SIMULATED when EA's own choice to sleep after the WooHoo says no (both must be sleepy in that moment): the partner
    //                           then gets the same Sleep EA would append for him (WooHoo.Run: not autonomous, same bed, the WooHoo's group).
    //                           Then the claim of "Set ownership" for the sleeping partner, from this task and not from the Sim's: it must take.
    //   partnerbed_force:       one of a couple gets the order Sleep on a free double bed; read whether the partner has it as his bed. By hand only, in a game
    //                           without simler90's core mod: that mod's ClaimOwnership sets the entry itself (NOBUG there).
    // undo puts back the owners of all beds on the lot, the Sims' entries, the households' handlers, energy and place, and destroys the beds.
    public static partial class Handlers
    {
        static void RegisterForceBedTakeover()
        {
            Dispatcher.Register("bedtakenover_force", delegate (Args a) { return BktRun(a, 0); });
            Dispatcher.Register("woohoosleepowner_force", delegate (Args a) { return BktRun(a, 1); });
            Dispatcher.Register("partnerbed_force", delegate (Args a) { return BktRun(a, 2); });
            World.OnWorldLoadFinishedEventHandler += delegate { BktDrop(); };  // the objects of the old world are gone; the ids stay
        }

        static readonly string[] kBktSwitch = { "bedtakenover", "woohoosleepowner", "partnerbed" };
        static readonly int[] kBktWould = { 116493, 116497, 116500 };
        const int kBktLoad = 116496;
        const float kBktTired = -60f;  // our own number: tired enough for EA's test of an autonomous Sleep, not passing out
        const int kBktPatience = 30;   // our own number: polls until a Sim who stays in bed after the cancel is reset
        static readonly FieldInfo sBktEvent = typeof(Household).GetField("HouseholdSimsChanged", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        sealed class BktSim { public Sim S; public IGameObject Bed; public Vector3 Pos, Fwd; public float Energy; }
        sealed class BktBed { public Bed B; public List<BedData> Parts = new List<BedData>(); public List<Sim> Owners = new List<Sim>(); public int Handlers; }

        static readonly List<BktSim> sBktSims = new List<BktSim>();
        static readonly List<BktBed> sBktBeds = new List<BktBed>();
        static readonly List<Bed> sBktMade = new List<Bed>();
        static readonly List<SimDescription> sBktOwn = new List<SimDescription>();  // the couple made for the test
        static readonly List<ulong> sBktIds = new List<ulong>();  // SimDescription ids of the last test: the same Sims in the other arm and after a load
        static ulong sBktHhId;
        static Household sBktHh;
        static Sim sBktA, sBktB, sBktC;  // B: the other of the pair (the new owner, the partner); C: the third Sim of the WooHoo test, or null
        static Bed sBktOne, sBktTwo;
        static int[] sBktBase;
        static bool sBktSet, sBktBug, sBktGood;
        static int sBktStage, sBktPolls;
        static ulong sBktGroup;    // group of the partner's WooHoo: the Sleep that EA appends for him has the same
        static bool sBktPushed;    // the Sleep came from the test, not from EA's choice
        static string sBktWhat;

        static object BktRun(Args a, int part)
        {
            RequireLive();
            string sw = kBktSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sBktSet; BktUndo(); return r; }
            if (op == "setup")
            {
                BktUndo();
                try { BktSetup(part, r); }
                catch (Exception) { BktUndo(); throw; }
                return r;
            }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116502) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "afterload" && part == 0) { r["line"] = BktAfterLoad(ModOn(sw) == true, c); return r; }
            if (!sBktSet) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sBktBase = (int[])c.Clone(); sBktStage = 0; sBktPolls = 0; sBktWhat = null; sBktBug = sBktGood = false; sBktGroup = 0; sBktPushed = false;
                BktLead(part).InteractionQueue.CancelAllInteractions();
                if (part == 1) sBktB.InteractionQueue.CancelAllInteractions();
                r["triggered"] = true;
                return r;
            }
            if (sBktBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "act")
            {
                if (sBktWhat == null) { sBktPolls++; if (part == 1) BktWooHoo(); else BktOrder(part); }
                r["stage"] = sBktStage; r["done"] = sBktWhat != null;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|act|read|undo" + (part == 0 ? "|afterload" : ""));
            if (sBktWhat == null) throw new McpException(sw + "_force: nothing to read yet");
            int ws = kBktWould[part];
            int would = c[ws] - sBktBase[ws], fixd = c[ws + 1] - sBktBase[ws + 1], err = c[ws + 2] - sBktBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sBktBug ? "BROKEN" : fixd > 0 && would == 0 && sBktGood ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sBktWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- setup --------------------------------------------------------------------------------------------------------

        // Who gets the order: the new owner, or the leading one of the couple.
        static Sim BktLead(int part) { return part == 0 ? sBktB : sBktA; }

        static bool BktFit(Sim s, Lot home)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.LotCurrent == home && s.IsHuman && s.Service == null && s.InteractionQueue != null
                && s.Motives != null && s.Motives.HasMotive(CommodityKind.Energy) && s.SimDescription.TeenOrAbove && !s.SimDescription.IsPregnant
                && !s.SimDescription.IsGhost && !s.SimDescription.IsMummy && !s.SimDescription.IsEP11Bot;
        }

        static bool BktPick(Household h, bool couple)
        {
            if (h == null || h.IsSpecialHousehold || h.LotHome == null || h.LotHome.IsApartmentLot) return false;
            List<Sim> l = new List<Sim>();
            foreach (Sim s in h.Sims) if (BktFit(s, h.LotHome)) l.Add(s);
            for (int i = sBktIds.Count - 1; i >= 0; i--)
            {
                Sim last = l.Find(delegate (Sim s) { return s.SimDescription.SimDescriptionId == sBktIds[i]; });
                if (last != null) { l.Remove(last); l.Insert(0, last); }
            }
            foreach (Sim x in l)
                foreach (Sim y in l)
                {
                    if (x == y || (x.Partner == y.SimDescription) != couple) continue;
                    if (couple && (!x.SimDescription.YoungAdultOrAbove || !y.SimDescription.YoungAdultOrAbove || !x.CanGetRomantic(y, true))) continue;
                    sBktHh = h; sBktA = x; sBktB = y;
                    foreach (Sim z in l) if (z != x && z != y) { sBktC = z; break; }
                    return true;
                }
            return false;
        }

        // No couple at home in the whole town: two test Sims of our own move in with the first household that has a house and room.
        static void BktCouple(List<Household> all)
        {
            foreach (Household h in all)
            {
                if (h.IsSpecialHousehold || h.LotHome == null || h.LotHome.IsApartmentLot || !h.LotHome.IsResidentialLot || !h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human, 2, true)) continue;
                Sim[] two = new Sim[2];
                for (int i = 0; i < 2; i++)
                {
                    SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, i == 0 ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (d == null) throw new McpException("setup: the game made no Sim");
                    d.FirstName = i == 0 ? "One" : "Other"; d.LastName = "Bedtest";
                    h.Add(d);
                    SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets them even when undo is not reached
                    sBktOwn.Add(d);
                    two[i] = d.Instantiate(h.LotHome.EntryPoint());
                    if (two[i] == null) throw new McpException("setup: a test Sim got no body");
                    TstgPlace(two[i], h.LotHome);
                }
                TstgCouple(two[0], two[1]);
                sBktHh = h; sBktA = two[0]; sBktB = two[1];
                foreach (Sim z in h.Sims) if (z != two[0] && z != two[1] && BktFit(z, h.LotHome)) { sBktC = z; break; }
                return;
            }
            throw new McpException("setup: no couple at home, and no household in a house with room for one");
        }

        static void BktCoupleGone()
        {
            foreach (SimDescription d in sBktOwn)
            {
                SpawnedSims().Remove(d.SimDescriptionId);
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, true);
            }
            sBktOwn.Clear();
        }

        static void BktSetup(int part, Dictionary<string, object> r)
        {
            if (sBktEvent == null) throw new McpException(kBktSwitch[part] + "_force: Household.HouseholdSimsChanged not found");
            List<Household> all = new List<Household>();
            foreach (Household h in Household.sHouseholdList) if (h != null) { if (h.IsActive || h.HouseholdId == sBktHhId) all.Insert(0, h); else all.Add(h); }
            bool found = false;
            foreach (Household h in all) if (BktPick(h, part != 0)) { found = true; break; }
            if (!found && part != 0) { BktCouple(all); found = true; }
            if (!found) throw new McpException(kBktSwitch[part] + "_force: no household with two Sims who are no couple at home");
            sBktSet = true;
            r["same_sims"] = sBktIds.Count > 1 && sBktIds[0] == sBktA.SimDescription.SimDescriptionId && sBktIds[1] == sBktB.SimDescription.SimDescriptionId;
            r["active_household"] = sBktHh.IsActive;
            sBktIds.Clear(); sBktHhId = sBktHh.HouseholdId;
            sBktIds.Add(sBktA.SimDescription.SimDescriptionId); sBktIds.Add(sBktB.SimDescription.SimDescriptionId);
            if (sBktC != null) sBktIds.Add(sBktC.SimDescription.SimDescriptionId);

            foreach (Sim s in sBktHh.Sims)
                if (s != null && !s.HasBeenDestroyed)
                    sBktSims.Add(new BktSim { S = s, Bed = s.Bed, Pos = s.Position, Fwd = s.ForwardVector, Energy = s.Motives == null ? 0f : s.Motives.GetValue(CommodityKind.Energy) });
            foreach (Bed b in sBktHh.LotHome.GetObjects<Bed>())
            {
                if (b == null || b.HasBeenDestroyed || b.PartComp == null) continue;
                BktBed k = new BktBed { B = b, Handlers = BktHandlers(b) };
                foreach (BedData p in BktParts(b)) { k.Parts.Add(p); k.Owners.Add(p.Owner); }
                sBktBeds.Add(k);
            }

            sBktOne = BktMake(part != 0);
            if (part != 2) sBktTwo = BktMake(part != 0);
            if (part != 2)
            {
                sBktOne.ClaimOwnership(sBktA, BktParts(sBktOne)[0]);  // EA's own claim, as after a night
                if (sBktOne.GetPartOwnedBy(sBktA) == null || sBktA.Bed != sBktOne) throw new McpException(kBktSwitch[part] + "_force: ClaimOwnership did not take");
            }
            if (part == 1)
            {
                if (sBktOne.GetPartOwnedBy(sBktB) == null) throw new McpException("woohoosleepowner_force: the partner did not get the other half");
                sBktB.Bed = sBktOne;  // as after "Set ownership" for both (partnerbed is another test)
                if (sBktC != null)
                {
                    foreach (BedData p in BktParts(sBktTwo)) p.Owner = sBktC;
                    foreach (BktBed k in sBktBeds) foreach (BedData p in k.Parts) if (p.Owner == sBktC) p.Owner = null;
                    sBktC.Bed = sBktTwo;
                }
            }
            r["bed"] = sBktOne.GetType().Name; r["third_sim"] = sBktC != null;
        }

        static List<BedData> BktParts(Bed b)
        {
            List<BedData> l = new List<BedData>();
            foreach (BedData p in b.PartComp.PartDataList.Values) if (p != null) l.Add(p);
            return l;
        }

        // How often does this bed listen to the household?
        static int BktHandlers(Bed b)
        {
            Delegate d = sBktHh == null ? null : sBktEvent.GetValue(sBktHh) as Delegate;
            int n = 0;
            if (d != null) foreach (Delegate x in d.GetInvocationList()) if (x.Target == (object)b) n++;
            return n;
        }

        static void BktSetHandlers(Bed b, int want)
        {
            for (int n = BktHandlers(b); n > want; n--) sBktHh.HouseholdSimsChanged -= b.HouseholdSimsChanged;
            for (int n = BktHandlers(b); n < want; n++) sBktHh.HouseholdSimsChanged += b.HouseholdSimsChanged;
        }

        // A new bed of a model that stands in town, beside the Sim who gets the order.
        static Bed BktMake(bool isDouble)
        {
            foreach (Bed m in Sims3.Gameplay.Queries.GetObjects<Bed>())
            {
                if (m == null || m.HasBeenDestroyed || m.IsTent || m.PartComp == null || sBktMade.Contains(m)) continue;
                if (isDouble ? !(m is BedDouble) || m is MurphyBed || m is BedDreamPod || BktParts(m).Count != 2 : !(m is BedSingle) || m is BunkBedBunk) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(m.GetResourceKey()) as GameObject;
                Bed b = g as Bed;
                if (b == null || b.PartComp == null || (isDouble ? !(b is BedDouble) : !(b is BedSingle))) { if (g != null) g.Destroy(); continue; }
                sBktMade.Add(b);
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(b, new World.FindGoodLocationParams(sBktB.Position), out pos, out fwd)) throw new McpException("no room for a bed at home");
                b.SetPosition(pos); b.SetForward(fwd); b.AddToWorld();
                if (b.LotCurrent != sBktHh.LotHome) throw new McpException("the bed does not stand on the home lot");
                foreach (BedData p in BktParts(b)) p.Owner = null;
                return b;
            }
            throw new McpException("no " + (isDouble ? "double" : "single") + " bed in town to copy the model of");
        }

        // ---- the order: bedtakenover, partnerbed -------------------------------------------------------------------------

        static bool BktIdle(Sim s) { return s.CurrentInteraction == null; }

        static bool BktLiesIn(Bed b, Sim s) { return s.IsSleeping || s.Posture != null && s.Posture.Container == b || b.GetPartContaining(s) != null; }

        static void BktOrder(int part)
        {
            Sim s = BktLead(part);
            if (sBktStage == 0)
            {
                if (!BktIdle(s) && !s.CurrentInteraction.Autonomous) return;
                s.Motives.SetValue(CommodityKind.Energy, kBktTired);
                // as the pie menu makes an order of the player
                GameObjectHit hit = new GameObjectHit(GameObjectHitType.Object);
                hit.mPoint = sBktOne.Position;
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(BedSleep.Singleton, sBktOne), s,
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, hit, null, false);
                InteractionInstance i = BedSleep.Singleton.CreateInstanceFromParameters(ref p);
                if (i == null || !s.InteractionQueue.Add(i)) { sBktWhat = "the order Sleep was refused"; return; }
                sBktStage = 1;
                return;
            }
            if (sBktStage == 1)
            {
                if (sBktOne.GetPartOwnedBy(s) != null && s.IsSleeping) { s.InteractionQueue.CancelAllInteractions(); sBktStage = 2; sBktPolls = 0; }
                else if (!s.InteractionQueue.HasInteractionOfType(BedSleep.Singleton)) sBktWhat = "the order Sleep ended without a claim";
                return;
            }
            if (BktLiesIn(sBktOne, s))
            {
                if (sBktPolls == kBktPatience) s.SetObjectToReset();
                return;
            }
            if (part == 0) BktLookTakenOver(); else BktLookPartner();
        }

        static void BktLookTakenOver()
        {
            float energy = sBktA.Motives.GetValue(CommodityKind.Energy);
            sBktA.Motives.SetValue(CommodityKind.Energy, kBktTired);
            bool test;
            float score;
            string found;
            try
            {
                InteractionObjectPair iop = new InteractionObjectPair(BedSleep.Singleton, sBktTwo);
                InteractionInstanceParameters p = new InteractionInstanceParameters(iop, sBktA, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                GreyedOutTooltipCallback why = null;
                test = InteractionDefinitionUtilities.IsPass(BedSleep.Singleton.Test(ref p, ref why));
                score = BedSleep.BedSleepScoringFunction(sBktA, iop);
                try
                {
                    // the search EA runs for a Sim who is asked to go to bed
                    InteractionInstance best = sBktA.Autonomy.FindBestActionForCommodityOnLot(CommodityKind.Energy, sBktHh.LotHome, AutonomySearchType.Generic);
                    found = best == null ? "nothing" : best.GetType().Name + (best.Target == sBktTwo ? " in the free bed" : best.Target == sBktOne ? " in the old bed" : " elsewhere");
                }
                catch (ResetException) { throw; }
                catch (Exception e) { found = "not run (" + e.GetType().Name + ")"; }
            }
            finally { sBktA.Motives.SetValue(CommodityKind.Energy, energy); }
            bool owns = sBktOne.GetPartOwnedBy(sBktA) != null, entry = sBktA.Bed == sBktOne;
            sBktBug = !owns && entry && test && score == 0f;
            sBktGood = !owns && sBktA.Bed == null && test && score > 0f;
            sBktWhat = "score and test only: the new owner is out of the bed, the old owner owns a half " + owns + ", his entry still names it " + entry
                + "; free bed: test passes " + test + ", score " + Util.Round(score) + ", EA's search finds " + found;
        }

        static void BktLookPartner()
        {
            bool half = sBktOne.GetPartOwnedBy(sBktB) != null, entry = sBktB.Bed == sBktOne;
            sBktBug = half && !entry;
            sBktGood = half && entry;
            sBktWhat = "one of the couple slept in a free double bed: the partner owns the other half " + half + ", it is his bed " + entry;
        }

        // ---- the WooHoo --------------------------------------------------------------------------------------------------

        static void BktWooHoo()
        {
            if (sBktStage == 0)
            {
                // EA makes the WooHoo autonomous only when the leading Sim does nothing, or something autonomous
                if (!BktIdle(sBktA) && !sBktA.CurrentInteraction.Autonomous || !BktIdle(sBktB) && !sBktB.CurrentInteraction.Autonomous) return;
                sBktA.Motives.SetValue(CommodityKind.Energy, kBktTired);
                sBktB.Motives.SetValue(CommodityKind.Energy, kBktTired);
                ((BedDouble)sBktTwo).MakeSimsWooHooOnMe(sBktA, sBktB);
                sBktStage = 1;
                return;
            }
            WooHoo w = sBktA.CurrentInteraction as WooHoo;
            if (sBktStage == 1)
            {
                if (w != null)
                {
                    if (!w.Autonomous) { sBktWhat = "the WooHoo was not autonomous"; return; }
                    sBktStage = 2; sBktPolls = 0;
                }
                else if (sBktPolls > 1 && !sBktA.InteractionQueue.HasInteractionOfType(WooHoo.Singleton)) sBktWhat = "the WooHoo never began";
                return;
            }
            WooHoo his = sBktB.CurrentInteraction as WooHoo;
            if (his != null) sBktGroup = his.GroupId;
            if (w != null || his != null) { sBktPolls = 0; return; }
            // Only the partner's Sleep claims: EA makes his half of the WooHoo, and so his Sleep, as not autonomous.
            if (!sBktB.IsSleeping)
            {
                if (sBktPolls > kBktPatience) sBktWhat = "the partner did not fall asleep after the WooHoo (he does " + (sBktB.CurrentInteraction == null ? "nothing" : sBktB.CurrentInteraction.GetType().Name) + ", Sleep given by the test " + sBktPushed + ")";
                else if (sBktPolls == 2 && !sBktB.InteractionQueue.HasInteractionOfType(BedSleep.Singleton))
                {
                    if (sBktGroup == 0) { sBktWhat = "the partner's half of the WooHoo was never seen"; return; }
                    sBktB.InteractionQueue.CancelAllInteractions();
                    InteractionInstance sleep = BedSleep.Singleton.CreateInstance(sBktTwo, sBktB, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    sleep.GroupId = sBktGroup;
                    sleep.MustRun = true;
                    sBktPushed = sBktB.InteractionQueue.Add(sleep);
                    if (!sBktPushed) sBktWhat = "the Sleep after the WooHoo was refused";
                }
                return;
            }
            bool keepA = sBktOne.GetPartOwnedBy(sBktA) != null, keepB = sBktOne.GetPartOwnedBy(sBktB) != null, took = sBktTwo.GetPartOwnedBy(sBktA) != null || sBktTwo.GetPartOwnedBy(sBktB) != null;
            int third = 0;
            foreach (BedData p in BktParts(sBktTwo)) if (sBktC != null && p.Owner == sBktC) third++;
            // "Set ownership" for the partner, who is still asleep: the two calls it makes, from a task that is not the Sim's
            BedData lies = sBktTwo.GetPartContaining(sBktB);
            bool byHand = false;
            if (lies != null)
            {
                if (lies.Owner != null && lies.Owner != sBktB) sBktTwo.RelinquishOwnership(lies.Owner);
                Bed now = sBktB.Bed as Bed;
                if (now != null) now.RelinquishOwnership(sBktB);
                sBktTwo.ClaimOwnership(sBktB, lies);
                byHand = lies.Owner == sBktB && sBktB.Bed == sBktTwo;
            }
            sBktBug = took && (!keepA || !keepB);
            sBktGood = !took && keepA && keepB && (sBktC == null || third == 2) && byHand;
            sBktWhat = (sBktPushed ? "SIMULATED: Sleep after the WooHoo given by the test: " : "") + "the partner sleeps after an autonomous WooHoo in another bed: they still own their own bed " + keepA + "/" + keepB + ", they took the other " + took
                + ", halves of the third Sim there " + (sBktC == null ? "none before" : third + " of 2") + "; Set ownership for the sleeping partner takes " + byHand;
        }

        // ---- a loaded save ------------------------------------------------------------------------------------------------

        static Sim BktById(int n)
        {
            if (n < sBktIds.Count) foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId == sBktIds[n]) return s;
            return null;
        }

        static string BktAfterLoad(bool on, int[] c)
        {
            string head = "bedtakenover afterload (switch " + (on ? "on" : "off") + "): ";
            Sim a = BktById(0), b = BktById(1);
            Bed bed = b == null ? null : b.Bed as Bed;
            if (a == null || bed == null || bed.PartComp == null) return head + "old owner there " + (a != null) + ", new owner there " + (b != null) + ", his bed there " + (bed != null) + "; verdict: NOBUG";
            bool now = bed.GetPartOwnedBy(b) != null, owns = bed.GetPartOwnedBy(a) != null, entry = a.Bed == bed;
            string verdict = !now || owns || c[kBktWould[0] + 2] > 0 ? "NOBUG" : !on && entry ? "BROKEN" : on && a.Bed == null && c[kBktLoad] > 0 ? "FIXED" : "NOBUG";
            return head + "the new owner owns the bed " + now + ", the old owner owns a half " + owns + ", his entry still names it " + entry + ", cleared at load " + kBktLoad + "=" + c[kBktLoad] + "; verdict: " + verdict;
        }

        // ---- undo ----------------------------------------------------------------------------------------------------------

        static void BktDrop()
        {
            sBktSims.Clear(); sBktBeds.Clear(); sBktMade.Clear(); sBktOwn.Clear();
            sBktHh = null; sBktA = null; sBktB = null; sBktC = null; sBktOne = null; sBktTwo = null;
            sBktBase = null; sBktSet = false; sBktWhat = null; sBktStage = 0; sBktBug = sBktGood = false;
        }

        static void BktUndo()
        {
            if (sBktHh != null)
            {
                foreach (Sim s in new Sim[] { sBktA, sBktB })
                {
                    if (s == null || s.HasBeenDestroyed || sBktBase == null) continue;
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.Posture != null && s.Posture.Container is Bed && sBktMade.Contains((Bed)s.Posture.Container)) s.SetObjectToReset();
                }
                foreach (Bed b in sBktMade)
                {
                    if (b == null || b.HasBeenDestroyed) continue;
                    BktSetHandlers(b, 0);
                    foreach (BedData p in BktParts(b)) p.Owner = null;  // else EA's Dispose clears the entries that are put back below
                    b.Destroy();
                }
                foreach (BktBed k in sBktBeds)
                {
                    if (k.B.HasBeenDestroyed) continue;
                    for (int i = 0; i < k.Parts.Count; i++) k.Parts[i].Owner = k.Owners[i];
                    BktSetHandlers(k.B, k.Handlers);
                }
                foreach (BktSim k in sBktSims)
                {
                    if (k.S.HasBeenDestroyed) continue;
                    k.S.Bed = k.Bed;
                    if (k.S != sBktA && k.S != sBktB || sBktBase == null) continue;
                    if (k.S.Motives != null) k.S.Motives.SetValue(CommodityKind.Energy, k.Energy);
                    k.S.SetPosition(k.Pos); k.S.SetForward(k.Fwd);
                }
            }
            BktCoupleGone();
            BktDrop();
        }
    }
}
