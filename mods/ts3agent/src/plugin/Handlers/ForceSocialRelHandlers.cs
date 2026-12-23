using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros of the seven social and relationship fixes (SocialRel.cs, docs/2026). One step per switch, all built
    // the same way; each calls EA's own method once, synchronously, so the counter deltas belong to that call only.
    //   <switch>_force {op: "setup"}   picks the Sims (NPCs: never the active household, except petbffactor, whose pet the
    //                                  repro adopts into the active household), adds a trait the case needs (undone by "undo").
    //                  {op: "trigger"} takes the counters, calls EA's method, takes the counters again.
    //                  {op: "read"}    line "<switch> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                                  BROKEN = the case was seen and EA's code ran (would up, fixed 0); FIXED = the fix acted
    //                                  (fixed up, would 0); NOBUG otherwise or on an error.
    //                  {op: "undo"}    removes the traits setup added and ends a visit it made.
    //   ltrgainloss            UpdateLiking(-10) between an NPC adult with Nurturing and an NPC teen or child.
    //   kissmakeupliking       SocialCallback.OnKissMakeup on two NPC adults whose liking was set inside Romantic Interest's range.
    //   petbffactor            LongTermRelationship.FindAndRemoveBFF(human, pet, isPetBFF: true), the call ShouldChangeStateToBFF makes.
    //   stcdecayoffender       DecayCurrentCommodityValue on an asymmetric context whose perceived Sim is Sim B.
    //   contextswitchfun       Conversation.UpdateSimBeforeInteraction (Chat rule) on an Insulting context, the context
    //                          moved to Friendly, then UpdateSimAfterInteraction: an intentionally positive context switch.
    //   petbonushuman          Conversation.GetAdjustedRelationshipValues for an Animal Lover actor and a human target.
    //   dislikeschildrenvisit  SocialComponent.SocializeWithMultiplier of a visiting Dislikes Children NPC and an NPC child
    //                          of another home (EA's VisitSituation made for the adult on the active household's lot).
    public static partial class Handlers
    {
        sealed class SrfwState
        {
            public Sim A, B;
            public SimDescription AddedTo;
            public TraitNames Added;
            public VisitSituation Visit;
            public int[] Base, After;
            public string Facts = "";
        }

        static readonly string[] sSrfwNames = { "ltrgainloss", "kissmakeupliking", "petbffactor", "stcdecayoffender", "contextswitchfun", "petbonushuman", "dislikeschildrenvisit" };
        static readonly int[] sSrfwBases = { 22440, 22443, 22446, 22449, 22452, 22456, 22459 };
        static readonly Dictionary<string, SrfwState> sSrfw = new Dictionary<string, SrfwState>();
        const BindingFlags kSrfwAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        // EA's private hooked Conversation.UpdateSimBeforeInteraction called like the game calls it, so the swapped hook runs
        delegate void SrfwBeforeFn(Sim sim, Sim targetSim, SocialRule bestEffect);

        static void RegisterForceSocialRel()
        {
            Dispatcher.Register("ltrgainloss_force", delegate(Args a) { return ForceSocialRel("ltrgainloss", a); });
            Dispatcher.Register("kissmakeupliking_force", delegate(Args a) { return ForceSocialRel("kissmakeupliking", a); });
            Dispatcher.Register("petbffactor_force", delegate(Args a) { return ForceSocialRel("petbffactor", a); });
            Dispatcher.Register("stcdecayoffender_force", delegate(Args a) { return ForceSocialRel("stcdecayoffender", a); });
            Dispatcher.Register("contextswitchfun_force", delegate(Args a) { return ForceSocialRel("contextswitchfun", a); });
            Dispatcher.Register("petbonushuman_force", delegate(Args a) { return ForceSocialRel("petbonushuman", a); });
            Dispatcher.Register("dislikeschildrenvisit_force", delegate(Args a) { return ForceSocialRel("dislikeschildrenvisit", a); });
        }

        static int[] SrfwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22461) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without SocialRel.cs counters)");
            return c;
        }

        static bool SrfwUsable(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.TraitManager != null && !s.SimDescription.IsGhost;
        }

        static bool SrfwNpc(Sim s)
        {
            return SrfwUsable(s) && !s.IsSelectable && s.SimDescription.IsHuman && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static bool SrfwAdult(Sim s) { return s.SimDescription.YoungAdultOrAbove; }

        // A Sim of `pool` that has the trait, else one that takes it with EA's TraitManager.AddElement (noted for undo).
        static Sim SrfwWithTrait(List<Sim> pool, TraitNames trait, SrfwState st)
        {
            foreach (Sim s in pool) if (s.TraitManager.HasElement(trait)) return s;
            foreach (Sim s in pool)
            {
                if (s.TraitManager.TraitsMaxed()) continue;
                if (s.TraitManager.AddElement(trait) && s.TraitManager.HasElement(trait)) { st.AddedTo = s.SimDescription; st.Added = trait; return s; }
            }
            return null;
        }

        static void SrfwUndo(SrfwState st)
        {
            if (st == null) return;
            if (st.AddedTo != null && st.AddedTo.TraitManager != null) st.AddedTo.TraitManager.RemoveElement(st.Added);
            st.AddedTo = null;
            if (st.Visit != null) { try { st.Visit.Exit(); } catch (Exception) { } st.Visit = null; }
        }

        static object ForceSocialRel(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            SrfwState st;
            sSrfw.TryGetValue(sw, out st);
            if (op == "undo") { bool had = st != null && (st.AddedTo != null || st.Visit != null); SrfwUndo(st); sSrfw.Remove(sw); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                SrfwUndo(st);
                st = new SrfwState();
                SrfwSetup(sw, st);
                sSrfw[sw] = st;
                Dictionary<string, object> r = Util.Obj();
                r["a"] = st.A == null ? null : st.A.FullName; r["b"] = st.B == null ? null : st.B.FullName;
                r["trait_added"] = st.AddedTo != null; r["setup"] = st.Facts;
                return r;
            }
            if (st == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                // only the trigger needs the pair live: read uses the counters taken around it (the 12-21b loads lost an
                // NPC to its car between trigger and read)
                if (!SrfwUsable(st.A) || !SrfwUsable(st.B)) throw new McpException(sw + "_force: a Sim of the setup is gone; run setup again");
                st.Base = (int[])SrfwCounters().Clone();
                string facts = SrfwTrigger(sw, st);
                st.After = (int[])SrfwCounters().Clone();
                st.Facts = facts;
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = facts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (st.After == null) throw new McpException(sw + "_force: run op trigger before read");
            int b = sSrfwBases[Array.IndexOf(sSrfwNames, sw)];
            int would = st.After[b] - st.Base[b], fixd = st.After[b + 1] - st.Base[b + 1], err = st.After[b + 2] - st.Base[b + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + st.A.FullName + " / " + st.B.FullName + ", " + st.Facts
                + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + b] = would; res["fixed_" + (b + 1)] = fixd; res["errors_" + (b + 2)] = err;
            return res;
        }

        static void SrfwSetup(string sw, SrfwState st)
        {
            List<Sim> npcs = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (SrfwNpc(s)) npcs.Add(s);
            List<Sim> adults = new List<Sim>(), young = new List<Sim>();
            foreach (Sim s in npcs) { if (SrfwAdult(s)) adults.Add(s); else if (s.SimDescription.TeenOrBelow) young.Add(s); }
            if (sw == "ltrgainloss")
            {
                if (young.Count == 0) throw new McpException("ltrgainloss_force: no NPC teen or child in the world");
                st.A = SrfwWithTrait(adults, TraitNames.Nurturing, st);
                if (st.A == null) throw new McpException("ltrgainloss_force: no NPC adult has or can take the Nurturing trait");
                st.B = young[0];
                Relationship rel = Relationship.Get(st.A, st.B, true);
                rel.LTR.SetLiking(0f);  // away from EA's -100 clamp
                st.Facts = "liking set to 0";
                return;
            }
            if (sw == "kissmakeupliking")
            {
                LTRData d = LTRData.Get(LongTermRelationshipTypes.RomanticInterest);
                if (d == null) throw new McpException("kissmakeupliking_force: no LTRData for RomanticInterest");
                const LongTermRelationship.InteractionBits partners = LongTermRelationship.InteractionBits.Propose | LongTermRelationship.InteractionBits.Marry | LongTermRelationship.InteractionBits.MakeCommitment;
                for (int i = 0; i < adults.Count && st.A == null; i++)
                    for (int j = i + 1; j < adults.Count; j++)
                    {
                        Sim x = adults[i], y = adults[j];
                        if (x.Household != null && x.Household == y.Household) continue;  // family: EA's state change refuses
                        Relationship r0 = Relationship.Get(x, y, false);
                        if (r0 != null && (r0.LTR.LTRInteractionBits & partners) != 0) continue;
                        st.A = x; st.B = y;
                        break;
                    }
                if (st.A == null) throw new McpException("kissmakeupliking_force: no pair of NPC adults from two homes without a commitment");
                Relationship rel = Relationship.Get(st.A, st.B, true);
                float want = d.MinDefaultLikingFromCAS + (d.MaxDefaultLikingFromCAS - d.MinDefaultLikingFromCAS) * 0.37f;
                rel.LTR.SetLiking(want);
                st.Facts = "liking set to " + rel.LTR.Liking + " (Romantic Interest range " + d.MinDefaultLikingFromCAS + ".." + d.MaxDefaultLikingFromCAS + ")";
                return;
            }
            if (sw == "petbffactor")
            {
                Sim pet = null, human = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (SrfwUsable(s) && s.SimDescription.IsPet && (pet == null || (s.Household != null && s.Household == Household.ActiveHousehold))) pet = s;
                if (pet == null) throw new McpException("petbffactor_force: no pet in the world (the repro adopts one first)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (SrfwUsable(s) && s.SimDescription.IsHuman && SrfwAdult(s) && (human == null || (pet.Household != null && s.Household == pet.Household))) human = s;
                if (human == null) throw new McpException("petbffactor_force: no adult human in the world");
                st.A = human; st.B = pet;
                Relationship.Get(human, pet, true);
                st.Facts = "pet " + pet.SimDescription.Species;
                return;
            }
            if (sw == "stcdecayoffender")
            {
                if (adults.Count < 2) throw new McpException("stcdecayoffender_force: fewer than two NPC adults in the world");
                CommodityTypes asym = CommodityTypes.Undefined;
                CommodityTypes[] tries = { CommodityTypes.Insulting, CommodityTypes.Creepy, CommodityTypes.Amorous, CommodityTypes.Awkward, CommodityTypes.Funny, CommodityTypes.Friendly };
                foreach (CommodityTypes ct in tries) if (!CommodityData.IsSymmetric(ct)) { asym = ct; break; }
                if (asym == CommodityTypes.Undefined) throw new McpException("stcdecayoffender_force: no asymmetric context commodity found");
                st.A = adults[0]; st.B = adults[1];
                Relationship rel = Relationship.Get(st.A, st.B, true);
                ShortTermContext stc = rel.STC;  // built with (SimDescriptionA, SimDescriptionB): its Sim A / B are the relationship's
                stc.Set(rel.SimDescriptionB, rel.SimDescriptionA, asym, 600f);  // perceived = Sim B: EA's decay writes it back under Sim A
                if (stc.CurrentCommodity != asym || stc.PerceivedSim != rel.SimDescriptionB)
                    throw new McpException("stcdecayoffender_force: the context did not take " + asym + " with Sim B perceived (now " + stc.CurrentCommodity + ")");
                st.Facts = asym + " 600, perceived Sim B";
                return;
            }
            if (sw == "contextswitchfun")
            {
                if (adults.Count < 2) throw new McpException("contextswitchfun_force: fewer than two NPC adults in the world");
                st.A = adults[0]; st.B = adults[1];
                Relationship rel = Relationship.Get(st.A, st.B, true);
                rel.STC.Set(rel.SimDescriptionB, rel.SimDescriptionA, CommodityTypes.Insulting, 300f);
                if (CommodityData.IsPositive(rel.STC.CurrentCommodity)) throw new McpException("contextswitchfun_force: the context stayed positive (" + rel.STC.CurrentCommodity + ")");
                st.Facts = "context " + rel.STC.CurrentCommodity;
                return;
            }
            if (sw == "petbonushuman")
            {
                if (adults.Count < 2) throw new McpException("petbonushuman_force: fewer than two NPC adults in the world");
                st.A = SrfwWithTrait(adults, TraitNames.AnimalLover, st);
                if (st.A == null) throw new McpException("petbonushuman_force: no NPC adult has or can take the Animal Lover trait (Pets)");
                foreach (Sim s in adults) if (s != st.A) { st.B = s; break; }
                Relationship r0 = Relationship.Get(st.A, st.B, false);
                if (r0 != null) r0.LTR.SetLiking(0f);  // away from EA's +100 clamp
                st.Facts = "liking 0";
                return;
            }
            if (sw == "dislikeschildrenvisit")
            {
                Household home = Household.ActiveHousehold;
                Lot lot = home == null ? null : home.LotHome;
                if (lot == null || home.Sims.Count == 0) throw new McpException("dislikeschildrenvisit_force: no active household with a home lot to visit");
                List<Sim> kids = new List<Sim>();
                foreach (Sim s in npcs) if (s.SimDescription.ChildOrBelow) kids.Add(s);
                if (kids.Count == 0) throw new McpException("dislikeschildrenvisit_force: no NPC child in the world");
                List<Sim> pool = new List<Sim>();
                foreach (Sim s in adults) if (s.LotHome != lot && !s.TraitManager.HasElement(TraitNames.SocialButterfly) && (s.BuffManager == null || !s.BuffManager.HasElement(BuffNames.InnerBeauty))) pool.Add(s);
                st.A = SrfwWithTrait(pool, TraitNames.DislikesChildren, st);
                if (st.A == null) throw new McpException("dislikeschildrenvisit_force: no NPC adult has or can take the Dislikes Children trait");
                foreach (Sim k in kids)
                {
                    if (k.Household == st.A.Household) continue;
                    Relationship r0 = Relationship.Get(st.A, k, false);
                    if (r0 == null || r0.LTR.Liking < 20f) { st.B = k; break; }
                }
                if (st.B == null) throw new McpException("dislikeschildrenvisit_force: no NPC child of another home with liking under 20");
                if (typeof(VisitSituation).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null, new Type[] { typeof(Sim), typeof(Lot), typeof(Sim) }, null) == null)
                    throw new McpException("dislikeschildrenvisit_force: VisitSituation(Sim, Lot, Sim) not found");
                // the visit itself is made in the trigger, right before EA's method: an adult who is not on the lot leaves
                // it at once (VisitSituation.GuestLeftLot exits on the next kEventSimMovedToLot), which made the 12-21b
                // off arm read 0 with no visit (NOBUG)
                st.Facts = "visit to " + lot.Name + " made at trigger";
                return;
            }
            throw new McpException("unknown switch " + sw);
        }

        static string SrfwTrigger(string sw, SrfwState st)
        {
            if (sw == "ltrgainloss")
            {
                Relationship rel = Relationship.Get(st.A, st.B, true);
                float before = rel.LTR.Liking;
                rel.LTR.UpdateLiking(-10f);
                return "UpdateLiking(-10) moved liking " + before + " -> " + rel.LTR.Liking + " (Nurturing gain multiplier " + Sims3.Gameplay.TuningValues.TraitTuning.kNurturingTraitLtrGainMultiplier + ")";
            }
            if (sw == "kissmakeupliking")
            {
                Relationship rel = Relationship.Get(st.A, st.B, true);
                float before = rel.LTR.Liking;
                SocialCallback.OnKissMakeup(st.A, st.B, "Kiss And Make Up", null, null);
                return "OnKissMakeup: liking " + before + " -> " + rel.LTR.Liking + ", state " + rel.LTR.CurrentLTR;
            }
            if (sw == "petbffactor")
            {
                LongTermRelationship.FindAndRemoveBFF(st.A, st.B, true);
                return "FindAndRemoveBFF(human, pet, isPetBFF: true) called";
            }
            if (sw == "stcdecayoffender")
            {
                Relationship rel = Relationship.Get(st.A, st.B, true);
                ShortTermContext stc = rel.STC;
                bool wasB = stc.PerceivedSim == rel.SimDescriptionB;
                stc.DecayCurrentCommodityValue(SocialComponent.kSTCDecayRateMultiplier);
                return "decay: perceived Sim " + (wasB ? "B" : "A") + " -> " + (stc.PerceivedSim == rel.SimDescriptionB ? "B" : "A") + ", " + stc.CurrentCommodity + " " + stc.CurrentCommodityValue;
            }
            if (sw == "contextswitchfun")
            {
                SocialRuleLHS lhs = SocialRuleLHS.Get("Chat", CommodityTypes.Friendly);
                SocialRule rule = lhs == null ? null : new SocialRule("Chat", lhs);
                if (rule == null || rule.RHS == null || !lhs.IsActionIntentionallyPositive()) throw new McpException("contextswitchfun_force: no intentionally positive Chat rule");
                MethodInfo before = typeof(Conversation).GetMethod("UpdateSimBeforeInteraction", kSrfwAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(SocialRule) }, null);
                if (before == null) throw new McpException("contextswitchfun_force: Conversation.UpdateSimBeforeInteraction not found");
                object conv = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Conversation));
                Relationship rel = Relationship.Get(st.A, st.B, true);
                float fun = st.A.Motives.GetValue(CommodityKind.Fun);
                CommodityTypes was = rel.STC.CurrentCommodity;
                ((SrfwBeforeFn)Delegate.CreateDelegate(typeof(SrfwBeforeFn), conv, before))(st.A, st.B, rule);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                rel.STC.Set(rel.SimDescriptionA, rel.SimDescriptionB, CommodityTypes.Friendly, 500f);  // the social moved the context to a positive one
                Conversation.UpdateSimAfterInteraction(st.A, st.B, rule);
                return "Chat: context " + was + " -> " + rel.STC.CurrentCommodity + ", actor Fun " + fun + " -> " + st.A.Motives.GetValue(CommodityKind.Fun);
            }
            if (sw == "petbonushuman")
            {
                MethodInfo adj = typeof(Conversation).GetMethod("GetAdjustedRelationshipValues", kSrfwAll);
                if (adj == null) throw new McpException("petbonushuman_force: Conversation.GetAdjustedRelationshipValues not found");
                object[] args = new object[] { st.A, st.B, "Chat", 0f, LongTermRelationshipTypes.Stranger, ShortTermContextTypes.Ok, 0f };
                adj.Invoke(null, args);
                return "GetAdjustedRelationshipValues(Chat): liking " + args[3] + ", target mood " + args[6];
            }
            if (sw == "dislikeschildrenvisit")
            {
                Household home = Household.ActiveHousehold;
                Lot lot = home == null ? null : home.LotHome;
                if (lot == null || home.Sims.Count == 0) throw new McpException("dislikeschildrenvisit_force: no active household with a home lot to visit");
                if (st.Visit != null) { try { st.Visit.Exit(); } catch (Exception) { } st.Visit = null; }
                ConstructorInfo ci = typeof(VisitSituation).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, null, new Type[] { typeof(Sim), typeof(Lot), typeof(Sim) }, null);
                st.Visit = (VisitSituation)ci.Invoke(new object[] { st.A, lot, home.Sims[0] });  // EA's visit: the adult is a guest on the active lot
                float m;
                try
                {
                    if (!VisitSituation.IsVisiting(st.A)) throw new McpException("dislikeschildrenvisit_force: the adult is not visiting after EA's VisitSituation");
                    m = st.A.SocialComponent.SocializeWithMultiplier(st.B, Relationship.Get(st.A, st.B, false));
                }
                finally { try { st.Visit.Exit(); } catch (Exception) { } st.Visit = null; }  // same call: the visit never runs
                return "visiting, SocializeWithMultiplier(child of another home) = " + m;
            }
            throw new McpException("unknown switch " + sw);
        }
    }
}
