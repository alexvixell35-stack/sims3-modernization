using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;

namespace Ts3Agent
{
    // Forced repros of docs/2056 (RewardFix1215.cs): officeheroboth-force, rewardrefund-force, longdistancelearn-force.
    // Each step: {op: "setup"} builds the bug state with EA's own methods and remembers the ts3fixes counters;
    // {op: "trigger"} runs EA's path once; {op: "read"} returns "line" = "<sw> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" plus the counter deltas since the trigger; {op: "undo"} puts back what setup changed.
    //  officeheroboth_force    two NPCs in one Relationship where Sim B (not A) has Office Hero and holds A in its Occupation's
    //                          Coworkers (trait / coworker entry added if missing); liking set to 0, then EA's
    //                          LongTermRelationship.UpdateLiking(+2). BROKEN = EA's plain change (would 23800 up), FIXED = the
    //                          hero multiplier applied (fixed 23801 up, liking moved more than +2).
    //  rewardrefund_force      a household Sim (EA refunds only for a selectable Sim) gets a lifetime reward trait and the
    //                          Happily Ever After buff, then EA's TraitManager.RemoveElement on that trait. BROKEN = lifetime
    //                          total grew (would 23803 up), FIXED = lifetime unchanged and spendable + Score once (fixed 23804).
    //  longdistancelearn_force an NPC household pair; the lower-id Sim gets Long Distance Friend, and what the pair knows about
    //                          each other (sign, alma mater) is cleared. Trigger = RewardFix1215Check "learnpass", the walk the
    //                          daily post-hook on SocialComponent.RelationshipDecay runs (EA's DecayAll skipped the pair).
    //                          BROKEN = still unknown (would 23806 up), FIXED = learned (fixed 23807 up).
    public static partial class Handlers
    {
        static void RegisterForceRewards1215()
        {
            Dispatcher.Register("officeheroboth_force", ForceOfficeHero);
            Dispatcher.Register("rewardrefund_force", ForceRewardRefund);
            Dispatcher.Register("longdistancelearn_force", ForceLongDistance);
        }

        const int kR15fHeroWould = 23800, kR15fHeroFixed = 23801, kR15fHeroErr = 23802, kR15fRefWould = 23803, kR15fRefFixed = 23804,
            kR15fRefErr = 23805, kR15fLdWould = 23806, kR15fLdFixed = 23807, kR15fLdErr = 23808;
        const BindingFlags kR15fInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static int[] R15fCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kR15fLdErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static string R15fOnOff(string sw) { bool? on = ModOn(sw); return on == true ? "on" : "off"; }

        static bool R15fNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.TeenOrAbove && s.TraitManager != null && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static bool R15fAddTrait(SimDescription sd, TraitNames name)
        {
            if (sd.TraitManager.HasElement(name)) return false;
            Trait t = TraitManager.GetTraitFromDictionary(name);
            if (t == null) throw new McpException("trait " + name + " is not available (missing expansion?)");
            if (!sd.AddTrait(t) || !sd.TraitManager.HasElement(name)) throw new McpException("the game refused to add " + name + " to " + sd.FullName);
            return true;
        }

        static void R15fRemoveTrait(SimDescription sd, TraitNames name)
        {
            if (sd == null || sd.TraitManager == null || !sd.TraitManager.HasElement(name)) return;
            Trait t = TraitManager.GetTraitFromDictionary(name);
            if (t != null) sd.RemoveTrait(t);
        }

        // ---------------------------------------------------------------- officeheroboth
        static Relationship sOhRel;
        static SimDescription sOhHero, sOhOther;
        static bool sOhTraitAdded, sOhCoworkerAdded;
        static float sOhLikingSaved = float.NaN, sOhDelta = float.NaN;
        static int[] sOhBase, sOhAfter;
        static readonly FieldInfo sOhLiking = typeof(LongTermRelationship).GetField("mLiking", kR15fInst);

        static object ForceOfficeHero(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                OhUndo();
                if (sOhLiking == null) throw new McpException("officeheroboth_force: LongTermRelationship.mLiking not found");
                List<Sim> npcs = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (R15fNpc(s)) npcs.Add(s);
                foreach (Sim h in npcs)
                {
                    SimDescription hd = h.SimDescription;
                    if (hd.Occupation == null || hd.Occupation.Coworkers == null) continue;
                    foreach (Sim o in npcs)
                    {
                        SimDescription od = o.SimDescription;
                        if (o == h || od.TraitManager.HasElement(TraitNames.OfficeHero)) continue;
                        // EA's Relationship(x, y) makes x Sim A: ask with the other Sim first so a new pair puts the hero on side B
                        Relationship r = Relationship.Get(od, hd, true);
                        if (r == null || r.LTR == null || r.SimDescriptionB != hd) continue;
                        sOhRel = r; sOhHero = hd; sOhOther = od;
                        break;
                    }
                    if (sOhRel != null) break;
                }
                if (sOhRel == null) throw new McpException("officeheroboth_force: no NPC pair with a working NPC on side B of a relationship (Sim A without Office Hero)");
                sOhTraitAdded = R15fAddTrait(sOhHero, TraitNames.OfficeHero);
                if (!sOhHero.Occupation.Coworkers.Contains(sOhOther)) { sOhHero.Occupation.Coworkers.Add(sOhOther); sOhCoworkerAdded = true; }
                sOhLikingSaved = sOhRel.LTR.Liking;
                sOhDelta = float.NaN; sOhAfter = null; sOhBase = R15fCounters();
                Dictionary<string, object> r0 = Util.Obj();
                r0["hero_b"] = sOhHero.FullName; r0["sim_a"] = sOhOther.FullName; r0["trait_added"] = sOhTraitAdded; r0["coworker_added"] = sOhCoworkerAdded;
                return r0;
            }
            if (op == "undo") { bool had = sOhRel != null; OhUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sOhRel == null || sOhBase == null) throw new McpException("officeheroboth_force: run op setup first");
            if (op == "trigger")
            {
                sOhLiking.SetValue(sOhRel.LTR, 0f); // room both ways; put back by undo
                sOhBase = R15fCounters();
                sOhRel.LTR.UpdateLiking(2f);
                sOhAfter = R15fCounters();
                sOhDelta = sOhRel.LTR.Liking;
                Dictionary<string, object> t = Util.Obj();
                t["liking_delta"] = sOhDelta;
                return t;
            }
            if (op != "read") throw new McpException("officeheroboth_force: op setup|trigger|read|undo");
            if (sOhAfter == null) throw new McpException("officeheroboth_force: run op trigger before read");
            int would = sOhAfter[kR15fHeroWould] - sOhBase[kR15fHeroWould], fixd = sOhAfter[kR15fHeroFixed] - sOhBase[kR15fHeroFixed], err = sOhAfter[kR15fHeroErr] - sOhBase[kR15fHeroErr];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && sOhDelta > 2f ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "officeheroboth force (switch " + R15fOnOff("officeheroboth") + "): hero on side B " + sOhHero.FullName + ", A " + sOhOther.FullName
                + " in B's coworkers; UpdateLiking(+2) from 0 moved liking by " + sOhDelta + " (OfficeHeroRelationshipMultiplier "
                + TraitTuning.OfficeHeroRelationshipMultiplier + "); EA's change kept " + would + ", multiplier applied " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_23800"] = would; res["fixed_23801"] = fixd; res["errors_23802"] = err;
            return res;
        }

        static void OhUndo()
        {
            if (sOhRel != null && sOhRel.LTR != null && sOhLiking != null && !float.IsNaN(sOhLikingSaved)) sOhLiking.SetValue(sOhRel.LTR, sOhLikingSaved);
            if (sOhCoworkerAdded && sOhHero != null && sOhHero.Occupation != null && sOhHero.Occupation.Coworkers != null) sOhHero.Occupation.Coworkers.Remove(sOhOther);
            if (sOhTraitAdded) R15fRemoveTrait(sOhHero, TraitNames.OfficeHero);
            sOhRel = null; sOhHero = null; sOhOther = null; sOhTraitAdded = false; sOhCoworkerAdded = false; sOhLikingSaved = float.NaN;
        }

        // ---------------------------------------------------------------- rewardrefund
        static SimDescription sRrSim;
        static Trait sRrTrait;
        static bool sRrBuffAdded;
        static float sRrLife0, sRrSpend0, sRrLifeD = float.NaN, sRrSpendD = float.NaN;
        static int[] sRrBase, sRrAfter;
        static readonly FieldInfo sRrLife = typeof(SimDescription).GetField("mLifetimeHappiness", kR15fInst);
        static readonly FieldInfo sRrSpend = typeof(SimDescription).GetField("mSpendableHappiness", kR15fInst);

        static object ForceRewardRefund(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                RrUndo();
                if (sRrLife == null || sRrSpend == null) throw new McpException("rewardrefund_force: SimDescription happiness fields not found");
                Household hh = Household.ActiveHousehold;
                if (hh == null) throw new McpException("rewardrefund_force: no active household");
                Sim pick = null;
                foreach (Sim s in hh.Sims)
                    if (s != null && !s.HasBeenDestroyed && s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove && s.BuffManager != null) { pick = s; break; }
                if (pick == null) throw new McpException("rewardrefund_force: no selectable teen-or-older human in the active household");
                SimDescription sd = pick.SimDescription;
                foreach (Trait t in TraitManager.GetDictionaryTraits)
                {
                    Trait conflict;
                    if (t == null || !t.IsReward || t.Score <= 0 || sd.TraitManager.HasElement(t.Guid) || sd.TraitManager.IsConflictingTrait(t.Guid, out conflict)) continue;
                    if (sd.AddTrait(t) && sd.TraitManager.HasElement(t.Guid)) { sRrTrait = t; break; }
                }
                if (sRrTrait == null) throw new McpException("rewardrefund_force: the game refused every lifetime reward trait for " + sd.FullName);
                sRrSim = sd;
                sRrLife0 = (float)sRrLife.GetValue(sd); sRrSpend0 = (float)sRrSpend.GetValue(sd);
                if (!pick.BuffManager.HasElement(BuffNames.HappilyEverAfter)) sRrBuffAdded = pick.BuffManager.AddElement(BuffNames.HappilyEverAfter, Origin.None);
                sRrLifeD = float.NaN; sRrAfter = null; sRrBase = R15fCounters();
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sd.FullName; r0["reward"] = sRrTrait.Guid.ToString(); r0["score"] = sRrTrait.Score;
                r0["happily_ever_after"] = pick.BuffManager.HasElement(BuffNames.HappilyEverAfter);
                return r0;
            }
            if (op == "undo") { bool had = sRrSim != null; RrUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sRrSim == null || sRrBase == null) throw new McpException("rewardrefund_force: run op setup first");
            if (op == "trigger")
            {
                float life = (float)sRrLife.GetValue(sRrSim), spend = (float)sRrSpend.GetValue(sRrSim);
                sRrBase = R15fCounters();
                sRrSim.TraitManager.RemoveElement((ulong)sRrTrait.Guid);
                sRrAfter = R15fCounters();
                sRrLifeD = (float)sRrLife.GetValue(sRrSim) - life; sRrSpendD = (float)sRrSpend.GetValue(sRrSim) - spend;
                Dictionary<string, object> t = Util.Obj();
                t["lifetime_delta"] = sRrLifeD; t["spendable_delta"] = sRrSpendD;
                return t;
            }
            if (op != "read") throw new McpException("rewardrefund_force: op setup|trigger|read|undo");
            if (sRrAfter == null) throw new McpException("rewardrefund_force: run op trigger before read");
            int would = sRrAfter[kR15fRefWould] - sRrBase[kR15fRefWould], fixd = sRrAfter[kR15fRefFixed] - sRrBase[kR15fRefFixed], err = sRrAfter[kR15fRefErr] - sRrBase[kR15fRefErr];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sRrLifeD > 0f ? "BROKEN"
                : fixd > 0 && would == 0 && sRrLifeD == 0f && sRrSpendD == sRrTrait.Score ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "rewardrefund force (switch " + R15fOnOff("rewardrefund") + "): " + sRrSim.FullName + " removed reward " + sRrTrait.Guid + " (Score "
                + sRrTrait.Score + ", Happily Ever After " + (sRrSim.CreatedSim != null && sRrSim.CreatedSim.BuffManager.HasElement(BuffNames.HappilyEverAfter)) + "): lifetime "
                + sRrLifeD + ", spendable " + sRrSpendD + "; EA's refund kept " + would + ", refund put right " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_23803"] = would; res["fixed_23804"] = fixd; res["errors_23805"] = err;
            return res;
        }

        static void RrUndo()
        {
            if (sRrSim != null)
            {
                if (sRrTrait != null && sRrSim.TraitManager != null && sRrSim.TraitManager.HasElement(sRrTrait.Guid)) R15fRemoveTrait(sRrSim, sRrTrait.Guid);
                if (sRrBuffAdded && sRrSim.CreatedSim != null && sRrSim.CreatedSim.BuffManager != null) sRrSim.CreatedSim.BuffManager.RemoveElement(BuffNames.HappilyEverAfter);
                if (sRrLife != null && sRrSpend != null) { sRrLife.SetValue(sRrSim, sRrLife0); sRrSpend.SetValue(sRrSim, sRrSpend0); } // points as before setup
            }
            sRrSim = null; sRrTrait = null; sRrBuffAdded = false;
        }

        // ---------------------------------------------------------------- longdistancelearn
        static Relationship sLdRel;
        static SimDescription sLdOwner;
        static bool sLdTraitAdded;
        static int[] sLdBase, sLdAfter;
        static string sLdPass;
        static readonly FieldInfo sLdSign = typeof(InformationLearnedAboutSim).GetField("mSignKnown", kR15fInst);
        static readonly FieldInfo sLdAlma = typeof(InformationLearnedAboutSim).GetField("mAlmaMaterKnown", kR15fInst);

        static bool LdKnown(Relationship r)
        {
            InformationLearnedAboutSim x = r.InformationAbout(r.SimDescriptionA), y = r.InformationAbout(r.SimDescriptionB);
            return x != null && y != null && x.SignKnown && y.SignKnown && x.AlmaMaterKnown && y.AlmaMaterKnown;
        }

        static void LdForget(Relationship r)
        {
            foreach (InformationLearnedAboutSim i in new InformationLearnedAboutSim[] { r.InformationAbout(r.SimDescriptionA), r.InformationAbout(r.SimDescriptionB) })
            {
                if (i == null) throw new McpException("longdistancelearn_force: relationship has no learned-info record");
                sLdSign.SetValue(i, false); sLdAlma.SetValue(i, false);
            }
        }

        static object ForceLongDistance(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                LdUndo();
                if (sLdSign == null || sLdAlma == null) throw new McpException("longdistancelearn_force: InformationLearnedAboutSim fields not found");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!R15fNpc(s) || s.Household == null) continue;
                    SimDescription sd = s.SimDescription;
                    foreach (SimDescription other in s.Household.AllSimDescriptions)
                    {
                        // the pair EA's DecayAll skips: owned (lower id) by the Long Distance Friend, same household
                        if (other == null || other == sd || !other.IsHuman || sd.SimDescriptionId >= other.SimDescriptionId) continue;
                        Relationship r = Relationship.Get(sd, other, true);
                        if (r == null) continue;
                        sLdRel = r; sLdOwner = sd;
                        break;
                    }
                    if (sLdRel != null) break;
                }
                if (sLdRel == null) throw new McpException("longdistancelearn_force: no NPC household with two humans");
                sLdTraitAdded = R15fAddTrait(sLdOwner, TraitNames.LongDistanceFriend);
                LdForget(sLdRel);
                sLdPass = null; sLdAfter = null; sLdBase = R15fCounters();
                Dictionary<string, object> r0 = Util.Obj();
                r0["owner"] = sLdOwner.FullName; r0["other"] = sLdRel.GetOtherSimDescription(sLdOwner).FullName; r0["trait_added"] = sLdTraitAdded;
                return r0;
            }
            if (op == "undo") { bool had = sLdRel != null; LdUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sLdRel == null || sLdBase == null) throw new McpException("longdistancelearn_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type ty = asm.GetType("Ts3Fixes.Fixes", false);
                    if (ty != null) { m = ty.GetMethod("RewardFix1215Check", BindingFlags.Static | BindingFlags.Public); break; }
                }
                if (m == null) throw new McpException("longdistancelearn_force: Ts3Fixes.Fixes.RewardFix1215Check not found (ts3fixes not loaded, or an older package)");
                sLdBase = R15fCounters();
                sLdPass = m.Invoke(null, new object[] { "learnpass" }) as string;
                sLdAfter = R15fCounters();
                Dictionary<string, object> t = Util.Obj();
                t["pass"] = sLdPass; t["known"] = LdKnown(sLdRel);
                return t;
            }
            if (op != "read") throw new McpException("longdistancelearn_force: op setup|trigger|read|undo");
            if (sLdAfter == null) throw new McpException("longdistancelearn_force: run op trigger before read");
            int would = sLdAfter[kR15fLdWould] - sLdBase[kR15fLdWould], fixd = sLdAfter[kR15fLdFixed] - sLdBase[kR15fLdFixed], err = sLdAfter[kR15fLdErr] - sLdBase[kR15fLdErr];
            bool known = LdKnown(sLdRel);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && !known ? "BROKEN" : fixd > 0 && would == 0 && known ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "longdistancelearn force (switch " + R15fOnOff("longdistancelearn") + "): Long Distance Friend " + sLdOwner.FullName + " owns the household pair with "
                + sLdRel.GetOtherSimDescription(sLdOwner).FullName + "; after the learn walk (" + sLdPass + ") sign and alma mater known " + known
                + "; pairs skipped " + would + ", learned " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_23806"] = would; res["fixed_23807"] = fixd; res["errors_23808"] = err;
            return res;
        }

        static void LdUndo()
        {
            if (sLdTraitAdded) R15fRemoveTrait(sLdOwner, TraitNames.LongDistanceFriend);
            sLdRel = null; sLdOwner = null; sLdTraitAdded = false;
        }
    }
}
