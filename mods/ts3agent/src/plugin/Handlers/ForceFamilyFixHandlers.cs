using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros of the family fixes (FamilyFix.cs, docs/2030). Counters 22760-22770 (would / fixed per fix, 22770 errors).
    // Every step: {op: "setup"} picks or builds the case and remembers the counters; {op: "trigger"} runs EA's own method once
    // (synchronous; the counters are taken right around it); {op: "read"} returns "line" =
    // "<sw> force (switch off|on): <facts>; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG" and the counter deltas.
    //   marrymovefunds_force   EA's marriage model GameplayMovingModel(player Sim, NPC) asked GetHouseholdFunds(true / false)
    //                          as MoveDialogBase asks it; the NPC family has more than EA's cap. BROKEN = what the family loses
    //                          differs from what the player's household gains; FIXED = the two are equal. The model is
    //                          cancelled after (OnDialogCancelled + OnCanceled, as the probe FamilyFixCheck "funds" does).
    //   movesharegiver_force   EA's ask-to-move-in model GameplayMovingModel(NPC, player household), the same reads; the NPC
    //                          household's per-person share differs from the player household's (one of them has 4+ members).
    //   inlawmarriedonly_force five stand-alone Genealogy nodes (EA's private Genealogy(string) constructor, no Sim, nothing in
    //                          the world): P parent of M and S, M married to A (EA's Marry), S engaged to B (EA's Engage); EA's
    //                          Genealogy.IsSiblingInLaw(A, B). BROKEN = true (an engaged partner counted as a spouse), FIXED = false.
    //   newbornparentltr_force EA's Pregnancy.CreateNewborns(0, false, false) (a hospital birth) on a fresh Pregnancy of an NPC
    //                          mother and an NPC father; then each parent's long-term relationship with the baby. BROKEN = the
    //                          mother below Friend; FIXED = the mother at Friend or above (the father is logged, not judged:
    //                          EA sets no father relationship at a human birth, so the fix leaves him alone). {op: "undo"} removes the babies.
    public static partial class Handlers
    {
        static void RegisterForceFamilyFix()
        {
            Dispatcher.Register("marrymovefunds_force", ForceMarryMoveFunds);
            Dispatcher.Register("movesharegiver_force", ForceMoveShareGiver);
            Dispatcher.Register("inlawmarriedonly_force", ForceInLawMarriedOnly);
            Dispatcher.Register("newbornparentltr_force", ForceNewbornParentLtr);
        }

        const int kFfxErrors = 22770;
        const BindingFlags kFfxInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FfxCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFfxErrors) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // would slot of a switch (fixed = would + 1), FamilyFix.cs order
        static int FfxWould(string sw)
        {
            switch (sw)
            {
                case "marrymovefunds": return 22760;
                case "movesharegiver": return 22762;
                case "inlawmarriedonly": return 22764;
                case "newbornparentltr": return 22766;
            }
            throw new McpException("familyfix force: unknown switch " + sw);
        }

        // "would n, fixed n, errors n; verdict: X" from the counters around the trigger call; bug / fixed are the observed facts.
        static Dictionary<string, object> FfxRead(string sw, int[] before, int[] after, string facts, bool bugShown, bool fixedShown)
        {
            if (before == null || after == null) throw new McpException(sw + "_force: run op setup and op trigger before read");
            int w = FfxWould(sw);
            int would = after[w] - before[w], fix = after[w + 1] - before[w + 1], err = after[kFfxErrors] - before[kFfxErrors];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && bugShown ? "BROKEN" : fix > 0 && would == 0 && fixedShown ? "FIXED" : "NOBUG";
            bool? on = ModOn(sw);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + facts + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r["would_" + w] = would; r["fixed_" + (w + 1)] = fix; r["errors_" + kFfxErrors] = err;
            return r;
        }

        // ---- moving money (marrymovefunds, movesharegiver) ----------------------------------------------------------
        static Sim sFfxActor, sFfxNpc;
        static int sFfxSrcFunds, sFfxTgtFunds, sFfxNewSrc, sFfxNewTgt, sFfxSrcN, sFfxTgtN;
        static int[] sFfxBase, sFfxAfter;
        static string sFfxSw;

        static bool FfxAdult(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove;
        }

        static float FfxShare(int members) { return Math.Min(GameEntryMovingModel.kMovePerPersonPrecentage, 1f / (float)members); }

        static object FfxMoney(Args a, string sw, bool marriage)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Household act = Household.ActiveHousehold;
                if (act == null || act.LotHome == null) throw new McpException(sw + "_force: no active household with a home lot");
                // only what EA's constructor reads: a travel target household (BuildTravelHousehold) and a travel world (the
                // GameUtils world checks); GameStates.IsOnVacation / IsTravelling are left out: p1221h's on arm was refused 3 s
                // after a good off arm and the next setup passed again, a passing game state the model never reads
                if (act.IsTravelHousehold || GameUtils.IsAnyTravelBasedWorld())
                    throw new McpException(sw + "_force: travel world (EA's model constructor would unpack the travel household): travel household "
                        + act.IsTravelHousehold + ", travel-based world " + GameUtils.IsAnyTravelBasedWorld());
                Sim actor = null;
                foreach (Sim s in act.Sims) if (FfxAdult(s) && s.IsSelectable) { actor = s; break; }
                if (actor == null) throw new McpException(sw + "_force: no selectable young adult or older in the active household");
                int actN = act.NumActorMembersCountingPregnancy;
                Sim pick = null;
                int pickScore = int.MinValue;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == act || h.IsSpecialHousehold || h.IsTouristHousehold || h.LotHome == null || h.NumMembers < 2) continue;
                    Sim npc = null;
                    foreach (Sim s in h.Sims) if (FfxAdult(s) && !s.IsSelectable) { npc = s; break; }
                    if (npc == null) continue;
                    int n = h.NumActorMembersCountingPregnancy;
                    int score;
                    if (marriage)
                    {
                        // EA keeps Math.Min(funds, cap) as the family's base: the bug needs funds above the cap
                        int cap = npc.IsRich ? GameplayMovingModel.kMaxMoneyTransferredRich : GameplayMovingModel.kMaxMoneyTransferredNormal;
                        if (h.FamilyFunds <= cap) continue;
                        score = h.FamilyFunds;
                    }
                    else
                    {
                        // EA's target side caps the share by the receiving household: the bug needs the two shares to differ
                        if (h.FamilyFunds <= 0 || FfxShare(n) == FfxShare(actN)) continue;
                        score = -h.FamilyFunds;  // the poorest such family: EA's transfer stays under the cap on both shares
                    }
                    if (score > pickScore) { pick = npc; pickScore = score; }
                }
                if (pick == null) throw new McpException(sw + "_force: no NPC household with a home lot, 2+ members, a young adult or older and "
                    + (marriage ? "funds above EA's marriage cap" : "a per-person share that differs from the active household's (" + actN + " members)"));
                sFfxActor = actor; sFfxNpc = pick; sFfxSw = sw;
                sFfxSrcFunds = pick.Household.FamilyFunds; sFfxTgtFunds = act.FamilyFunds;
                sFfxSrcN = pick.Household.NumActorMembersCountingPregnancy; sFfxTgtN = actN;
                sFfxBase = (int[])FfxCounters().Clone(); sFfxAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["npc_members"] = sFfxSrcN; r["npc_funds"] = sFfxSrcFunds; r["player_members"] = sFfxTgtN; r["player_funds"] = sFfxTgtFunds;
                return r;
            }
            if (sFfxNpc == null || sFfxBase == null || sFfxSw != sw) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo fs = typeof(GameplayMovingModel).GetField("mNewSourceFunds", kFfxInst), ft = typeof(GameplayMovingModel).GetField("mNewTargetFunds", kFfxInst);
                if (fs == null || ft == null) throw new McpException(sw + "_force: GameplayMovingModel.mNewSourceFunds / mNewTargetFunds not found");
                GameplayMovingModel m = null;
                try
                {
                    m = marriage ? new GameplayMovingModel(sFfxActor, sFfxNpc) : new GameplayMovingModel(sFfxNpc, sFfxActor.Household);
                    sFfxBase = (int[])FfxCounters().Clone();
                    m.GetHouseholdFunds(true);
                    sFfxNewSrc = (int)fs.GetValue(m);
                    m.GetHouseholdFunds(false);
                    sFfxNewTgt = (int)ft.GetValue(m);
                    sFfxAfter = (int[])FfxCounters().Clone();
                }
                finally
                {
                    if (m != null) { m.OnDialogCancelled(); m.OnCanceled(); }
                }
                Dictionary<string, object> t = Util.Obj();
                t["new_source_funds"] = sFfxNewSrc; t["new_target_funds"] = sFfxNewTgt;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read");
            int loses = sFfxSrcFunds - sFfxNewSrc, gains = sFfxNewTgt - sFfxTgtFunds;
            string facts = (marriage ? "marriage" : "ask to move in") + ": NPC family " + sFfxSrcN + " members, funds " + sFfxSrcFunds + " -> " + sFfxNewSrc
                + "; player's household " + sFfxTgtN + " members, funds " + sFfxTgtFunds + " -> " + sFfxNewTgt + "; family loses " + loses + ", household gains " + gains;
            return FfxRead(sw, sFfxBase, sFfxAfter, facts, loses != gains, loses == gains);
        }

        static object ForceMarryMoveFunds(Args a) { return FfxMoney(a, "marrymovefunds", true); }
        static object ForceMoveShareGiver(Args a) { return FfxMoney(a, "movesharegiver", false); }

        // ---- inlawmarriedonly ------------------------------------------------------------------------------------------
        static Genealogy sFfxA, sFfxB;
        static bool sFfxInLaw;
        static int[] sFfxIlBase, sFfxIlAfter;

        static Genealogy FfxNode(ConstructorInfo ctor, string name) { return (Genealogy)ctor.Invoke(new object[] { name }); }

        static object ForceInLawMarriedOnly(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                ConstructorInfo ctor = typeof(Genealogy).GetConstructor(kFfxInst, null, new Type[] { typeof(string) }, null);
                if (ctor == null) throw new McpException("inlawmarriedonly_force: EA's Genealogy(string) constructor not found");
                Genealogy p = FfxNode(ctor, "P"), m = FfxNode(ctor, "M"), s = FfxNode(ctor, "S"), ga = FfxNode(ctor, "A"), gb = FfxNode(ctor, "B");
                p.AddChild(m);
                p.AddChild(s);
                m.Marry(ga);
                s.Engage(gb);
                if (ga.Spouse != m || ga.PartnerType != PartnerType.Marriage || gb.Spouse != s || gb.PartnerType != PartnerType.Fiance || !m.GetSiblings().Contains(s))
                    throw new McpException("inlawmarriedonly_force: the stand-alone family tree did not build (married A-M, siblings M-S, engaged S-B)");
                sFfxA = ga; sFfxB = gb; sFfxIlAfter = null;
                sFfxIlBase = (int[])FfxCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["tree"] = "P parent of M and S; A married to M; S engaged to B";
                return r;
            }
            if (sFfxA == null || sFfxIlBase == null) throw new McpException("inlawmarriedonly_force: run op setup first");
            if (op == "trigger")
            {
                sFfxIlBase = (int[])FfxCounters().Clone();
                sFfxInLaw = Genealogy.IsSiblingInLaw(sFfxA, sFfxB);
                sFfxIlAfter = (int[])FfxCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["is_sibling_in_law"] = sFfxInLaw;
                return t;
            }
            if (op != "read") throw new McpException("inlawmarriedonly_force: op setup|trigger|read");
            string facts = "A married to M, M's sibling S engaged (not married) to B; EA's Genealogy.IsSiblingInLaw(A, B) = " + (sFfxInLaw ? "true" : "false");
            return FfxRead("inlawmarriedonly", sFfxIlBase, sFfxIlAfter, facts, sFfxInLaw, !sFfxInLaw);
        }

        // ---- newbornparentltr ------------------------------------------------------------------------------------------
        static Sim sFfxMom, sFfxDad;
        static List<Sim> sFfxBabies = new List<Sim>();
        static int[] sFfxNbBase, sFfxNbAfter;
        static string sFfxNbFacts;
        static bool sFfxNbLow, sFfxNbFriend;

        static bool FfxParent(Sim s, bool female)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) return false;
            SimDescription d = s.SimDescription;
            if (d.IsFemale != female || (d.Age != CASAgeGenderFlags.YoungAdult && d.Age != CASAgeGenderFlags.Adult) || d.IsPregnant) return false;
            if (s.Household == null || s.Household == Household.ActiveHousehold || s.Household.IsSpecialHousehold || s.Household.IsTouristHousehold) return false;
            return s.TraitManager != null && !s.TraitManager.HasElement(TraitNames.WishedForLargeFamily);  // EA's GetNumForBirth removes that trait
        }

        static string FfxLtr(Sim parent, Sim baby, bool judged)
        {
            Relationship r = Relationship.Get(parent.SimDescription, baby.SimDescription, false);
            LongTermRelationshipTypes t = r == null ? LongTermRelationshipTypes.Undefined : r.CurrentLTR;
            if (!judged) return t.ToString();
            if ((int)t < (int)LongTermRelationshipTypes.Friend) sFfxNbLow = true; else sFfxNbFriend = true;
            return t.ToString();
        }

        static int FfxNbUndo()
        {
            int n = 0;
            foreach (Sim b in sFfxBabies)
            {
                try
                {
                    SimDescription d = b == null ? null : b.SimDescription;
                    if (d == null) continue;
                    foreach (Sim p in new Sim[] { sFfxMom, sFfxDad })
                        if (p != null && p.SimDescription != null && p.SimDescription.Genealogy != null && d.Genealogy != null) p.SimDescription.Genealogy.RemoveDirectRelation(d.Genealogy);
                    if (!b.HasBeenDestroyed) b.Destroy();
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose();
                    n++;
                }
                catch (Exception) { }
            }
            sFfxBabies.Clear();
            return n;
        }

        static bool sFfxNbHome;

        static bool FfxNbStill(Sim s, bool female) { return FfxParent(s, female) && s.Household != null; }

        static bool FfxAtHome(Sim s) { return s.LotHome != null && s.LotCurrent == s.LotHome; }

        // an NPC mother (household of 5 or fewer) and father; Sims on their own home lot first (they stay in the world,
        // a walker on a community lot or the street can be gone seconds later)
        static void FfxNbPick()
        {
            Sim mom = null, dad = null, momAway = null, dadAway = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                bool home = FfxAtHome(s);
                if (FfxParent(s, true) && s.Household.NumMembers <= 5) { if (home && mom == null) mom = s; else if (momAway == null) momAway = s; }
                else if (FfxParent(s, false)) { if (home && dad == null) dad = s; else if (dadAway == null) dadAway = s; }
                if (mom != null && dad != null) break;
            }
            sFfxNbHome = mom != null && dad != null;
            if (mom == null) mom = momAway;
            if (dad == null) dad = dadAway;
            if (mom == null || dad == null) throw new McpException("newbornparentltr_force: no NPC young adult or adult mother (household of 5 or fewer) and father in the world");
            sFfxMom = mom; sFfxDad = dad;
        }

        delegate List<Sim> FfxNewbornsFn(float bonusMoodPoints, bool interactive, bool homeBirth);  // EA's protected CreateNewborns called like the game calls it, so the swapped hook runs

        static object ForceNewbornParentLtr(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["babies_removed"] = FfxNbUndo(); return u; }
            if (op == "setup")
            {
                FfxNbUndo();
                FfxNbPick();
                sFfxNbAfter = null; sFfxNbFacts = null;
                sFfxNbBase = (int[])FfxCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["mother_household_members"] = sFfxMom.Household.NumMembers;
                r["parents_at_home"] = sFfxNbHome;
                return r;
            }
            if (sFfxMom == null || sFfxNbBase == null) throw new McpException("newbornparentltr_force: run op setup first");
            if (op == "trigger")
            {
                // q1221a on / q1221f off: a walker picked at setup left the world before the trigger; pick again then
                // (the counters are taken right around EA's call below, so a new pair changes nothing in the read)
                if (!FfxNbStill(sFfxMom, true) || !FfxNbStill(sFfxDad, false)) FfxNbPick();
                MethodInfo create = typeof(Pregnancy).GetMethod("CreateNewborns", kFfxInst, null, new Type[] { typeof(float), typeof(bool), typeof(bool) }, null);
                FieldInfo fMom = typeof(Pregnancy).GetField("mMom", kFfxInst), fDad = typeof(Pregnancy).GetField("mDad", kFfxInst);
                if (create == null || fMom == null || fDad == null) throw new McpException("newbornparentltr_force: Pregnancy.CreateNewborns / mMom / mDad not found");
                // EA's empty constructor: no mood handler or topic added to the mother (the full one does, for a live pregnancy)
                Pregnancy p = new Pregnancy();
                fMom.SetValue(p, sFfxMom);
                fDad.SetValue(p, sFfxDad);
                p.DadDescriptionId = sFfxDad.SimDescription.SimDescriptionId;
                sFfxNbBase = (int[])FfxCounters().Clone();
                List<Sim> born = ((FfxNewbornsFn)Delegate.CreateDelegate(typeof(FfxNewbornsFn), p, create))(0f, false, false);  // a hospital birth; bind-ok: protected virtual declared on Pregnancy, the target's own class; MethodInfo.Invoke on the swapped body throws TargetException
                sFfxNbAfter = (int[])FfxCounters().Clone();
                if (born == null || born.Count == 0) throw new McpException("newbornparentltr_force: EA's CreateNewborns returned no baby");
                sFfxBabies.AddRange(born);
                sFfxNbLow = false; sFfxNbFriend = false;
                string facts = "hospital birth, " + born.Count + " baby;";
                foreach (Sim b in born) facts +=  " mother-baby " + FfxLtr(sFfxMom, b, true) + ", father-baby " + FfxLtr(sFfxDad, b, false) + " (not judged);";
                sFfxNbFacts = facts.TrimEnd(';');
                Dictionary<string, object> t = Util.Obj();
                t["babies"] = born.Count;
                return t;
            }
            if (op != "read") throw new McpException("newbornparentltr_force: op setup|trigger|read|undo");
            if (sFfxNbFacts == null) throw new McpException("newbornparentltr_force: run op trigger before read");
            return FfxRead("newbornparentltr", sFfxNbBase, sFfxNbAfter, sFfxNbFacts + " (Friend is EA's state for the mother)", sFfxNbLow, !sFfxNbLow && sFfxNbFriend);
        }
    }
}
