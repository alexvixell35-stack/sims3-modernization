using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros of the social availability fixes (docs/2032, ts3fixes SocialAvail.cs). Each step calls EA's hooked
    // method itself (NPC Sims first, household Sims only when the world has no NPC pair; the on arm sets the hh twin too)
    // and reads the fix's counters around that call. Ops of every step:
    //   {op: "setup"}   picks the Sims / social / table and builds the state (traits, buffs added with EA's managers, undone
    //                   by "undo"); remembers the counters.
    //   {op: "trigger"} EA's method, synchronous.
    //   {op: "read"}    line "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //   {op: "undo"}    removes what setup added.
    // saaallgroups_force: ActionAvailabilityData.GetInternal (private, the hooked method) for a group only "Gr All" rows made
    //   (ts3fixes' own table scan, Fixes.sSavAllOnly) whose EA list lacks names Default's lookup offers this pair. BROKEN: the
    //   group's answer lacks them; FIXED: they are appended.
    // akttfix_force: ActionData.Test of a social with one actor-knows-target-has-trait entry; the actor has the trait, the
    //   target not. Setup probes the pair with ChecksToSkip.ActorKnowTargetTrait (EA skips that loop and the fix stands
    //   down), so only that test decides. BROKEN: EA passes; FIXED: Social_AD_TargetMissingTrait.
    // juicedromance_force: SocialTest.TestJuicedKiss for a teen (or child) and an adult, not related, both A Bit Juiced.
    //   BROKEN: true; FIXED: false (EA's CanHaveRomanceWith).
    public static partial class Handlers
    {
        static void RegisterForceSocialAvail()
        {
            Dispatcher.Register("saaallgroups_force", delegate (Args a) { return SavfRun("saaallgroups", a); });
            Dispatcher.Register("akttfix_force", delegate (Args a) { return SavfRun("akttfix", a); });
            Dispatcher.Register("juicedromance_force", delegate (Args a) { return SavfRun("juicedromance", a); });
        }

        static readonly Dictionary<string, int> sSavfBase = SavfBases();
        static Dictionary<string, int> SavfBases()
        {
            Dictionary<string, int> d = new Dictionary<string, int>();
            d["saaallgroups"] = 22600; d["akttfix"] = 22603; d["juicedromance"] = 22606;
            return d;
        }

        static string sSavfSw;
        static Sim sSavfA, sSavfB;
        static int[] sSavfStart, sSavfEnd;
        static string sSavfFacts;
        static bool sSavfOk;  // the EA outcome the verdict needs (BROKEN off / FIXED on)
        static ActionData sSavfAd;
        static object sSavfCats;  // EA's group table (one STC) for saaallgroups
        static LongTermRelationshipTypes sSavfGroup;
        static string sSavfStc;
        static List<string> sSavfMissing;
        static readonly List<KeyValuePair<Sim, TraitNames>> sSavfTraits = new List<KeyValuePair<Sim, TraitNames>>();
        static readonly List<KeyValuePair<Sim, BuffNames>> sSavfBuffs = new List<KeyValuePair<Sim, BuffNames>>();
        static readonly MethodInfo sSavfGetInternal = typeof(ActionAvailabilityData).GetMethod("GetInternal", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static int[] SavfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22611) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package older than the social availability counters)");
            return c;
        }

        static bool SavfSim(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.ChildOrAbove
                && s.BuffManager != null && s.TraitManager != null && s.Genealogy != null;
        }

        // NPC Sims first, then household Sims (the on arm sets the hh twin, so both arms see the fix act)
        static List<Sim> SavfSims()
        {
            List<Sim> npc = new List<Sim>(), hh = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!SavfSim(s)) continue;
                if (s.IsSelectable || (s.Household != null && s.Household == Household.ActiveHousehold)) hh.Add(s); else npc.Add(s);
            }
            npc.AddRange(hh);
            return npc;
        }

        static bool SavfAddTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return true;
            if (s.TraitManager.TraitsMaxed() || !s.TraitManager.AddElement(t)) return false;
            sSavfTraits.Add(new KeyValuePair<Sim, TraitNames>(s, t));
            return true;
        }

        static void SavfAddBuff(Sim s, BuffNames b)
        {
            if (s.BuffManager.HasElement(b)) return;
            s.BuffManager.AddElement(b, Origin.None);
            sSavfBuffs.Add(new KeyValuePair<Sim, BuffNames>(s, b));
        }

        static void SavfUndo()
        {
            foreach (KeyValuePair<Sim, BuffNames> kv in sSavfBuffs)
                if (kv.Key != null && !kv.Key.HasBeenDestroyed && kv.Key.BuffManager != null) kv.Key.BuffManager.RemoveElement(kv.Value);
            foreach (KeyValuePair<Sim, TraitNames> kv in sSavfTraits)
                if (kv.Key != null && !kv.Key.HasBeenDestroyed && kv.Key.TraitManager != null) kv.Key.TraitManager.RemoveElement(kv.Value);
            sSavfBuffs.Clear();
            sSavfTraits.Clear();
        }

        static List<SocialInteractionCandidate> SavfGet(Sim a, Sim b, LongTermRelationshipTypes g, object cats)
        {
            if (sSavfGetInternal == null) throw new McpException("saaallgroups_force: ActionAvailabilityData.GetInternal not found");
            try { return sSavfGetInternal.Invoke(null, new object[] { a, b, g, true, null, false, cats }) as List<SocialInteractionCandidate>; }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }

        static object SavfRun(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { SavfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (op == "setup")
            {
                SavfUndo();
                sSavfSw = sw; sSavfA = null; sSavfB = null; sSavfEnd = null; sSavfFacts = null; sSavfOk = false;
                sSavfAd = null; sSavfCats = null; sSavfMissing = null;
                string who = SavfSetup(sw);
                sSavfStart = (int[])SavfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["setup"] = who;
                return r;
            }
            if (sSavfSw != sw || sSavfA == null || sSavfStart == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sSavfStart = (int[])SavfCounters().Clone();  // deltas of this trigger only
                SavfTrigger(sw);
                sSavfEnd = (int[])SavfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sSavfFacts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int[] c = sSavfEnd;
            if (c == null) throw new McpException(sw + "_force: run op trigger before read");
            bool? on = ModOn(sw);
            int b = sSavfBase[sw];
            int would = c[b] - sSavfStart[b], fixd = c[b + 1] - sSavfStart[b + 1], err = c[b + 2] - sSavfStart[b + 2];
            Dictionary<string, object> res = Util.Obj();
            res["would_" + b] = would; res["fixed_" + (b + 1)] = fixd; res["errors_" + (b + 2)] = err;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sSavfOk && on != true ? "BROKEN" : fixd > 0 && would == 0 && sSavfOk && on == true ? "FIXED" : "NOBUG";
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sSavfFacts + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return res;
        }

        static string SavfSetup(string sw)
        {
            List<Sim> sims = SavfSims();
            if (sw == "saaallgroups") return SavfSetupGroups(sims);
            if (sw == "akttfix") return SavfSetupAktt(sims);
            foreach (Sim y in sims)
            {
                if (!y.SimDescription.TeenOrBelow) continue;
                foreach (Sim o in sims)
                {
                    if (o == y || !o.SimDescription.YoungAdultOrAbove || o.Genealogy.IsSufficientlyRelatedToRuleOutRomance(y.Genealogy) || y.CanHaveRomanceWith(o)) continue;
                    sSavfA = y; sSavfB = o;
                    SavfAddBuff(y, BuffNames.ABitJuiced);
                    SavfAddBuff(o, BuffNames.ABitJuiced);
                    return y.FullName + " (" + y.SimDescription.Age + ") and " + o.FullName + " (" + o.SimDescription.Age + "), not related, A Bit Juiced";
                }
            }
            throw new McpException("juicedromance_force: no unrelated teen-or-child and young-adult-or-older human pair in the world");
        }

        static string SavfSetupGroups(List<Sim> sims)
        {
            Dictionary<object, ulong> map = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t != null ? t.GetField("sSavAllOnly", BindingFlags.NonPublic | BindingFlags.Static) : null;
                if (f != null) { map = f.GetValue(null) as Dictionary<object, ulong>; break; }
            }
            if (map == null || map.Count == 0) throw new McpException("saaallgroups_force: ts3fixes found no group that only \"Gr All\" rows made (Fixes.sSavAllOnly empty: table build not run or this game has no such rows)");
            FieldInfo stcF = typeof(ActionAvailabilityData).GetField("sStcInteractions", BindingFlags.Static | BindingFlags.NonPublic);
            Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> stcs = stcF == null ? null
                : stcF.GetValue(null) as Dictionary<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>>;
            if (stcs == null) throw new McpException("saaallgroups_force: ActionAvailabilityData.sStcInteractions not readable");
            int pairs = 0;
            for (int i = 0; i < sims.Count && pairs < 12; i++)
            {
                if (!sims[i].SimDescription.TeenOrAbove) continue;
                for (int j = 0; j < sims.Count && pairs < 12; j++)
                {
                    Sim x = sims[i], y = sims[j];
                    if (x == y || !y.SimDescription.TeenOrAbove) continue;
                    pairs++;
                    foreach (KeyValuePair<ShortTermContextTypes, Dictionary<LongTermRelationshipTypes, Dictionary<bool, List<string>>>> kv in stcs)
                    {
                        ulong only;
                        if (kv.Value == null || !map.TryGetValue(kv.Value, out only) || only == 0UL) continue;
                        List<SocialInteractionCandidate> def = null;  // Default is never All-only: the hook does not act on this call
                        for (int g = 0; g < 64; g++)
                        {
                            Dictionary<bool, List<string>> side;
                            List<string> own;
                            if ((only & (1UL << g)) == 0 || !kv.Value.TryGetValue((LongTermRelationshipTypes)g, out side) || side == null || !side.TryGetValue(true, out own) || own == null) continue;
                            if (def == null) def = SavfGet(x, y, LongTermRelationshipTypes.Default, kv.Value);
                            List<string> missing = new List<string>();
                            if (def != null) foreach (SocialInteractionCandidate c in def) if (c != null && c.Name != null && !own.Contains(c.Name) && !missing.Contains(c.Name)) missing.Add(c.Name);
                            if (missing.Count == 0) continue;
                            sSavfA = x; sSavfB = y; sSavfCats = kv.Value; sSavfGroup = (LongTermRelationshipTypes)g; sSavfStc = kv.Key.ToString(); sSavfMissing = missing;
                            return x.FullName + " -> " + y.FullName + ": STC " + sSavfStc + ", group " + sSavfGroup + " (only All rows), EA's table " + own.Count
                                + " socials, Default offers this pair " + missing.Count + " more (e.g. " + missing[0] + ")";
                        }
                    }
                }
            }
            throw new McpException("saaallgroups_force: no pair (of the first 12) for whom Default offers a social an All-only group's list lacks");
        }

        static string SavfSetupAktt(List<Sim> sims)
        {
            FieldInfo dataF = typeof(ActionData).GetField("sData", BindingFlags.Static | BindingFlags.NonPublic);
            Dictionary<string, ActionData> data = dataF == null ? null : dataF.GetValue(null) as Dictionary<string, ActionData>;
            if (data == null) throw new McpException("akttfix_force: ActionData.sData not readable");
            List<ActionData> ads = new List<ActionData>();
            foreach (ActionData ad in data.Values)
                if (ad != null && ad.ActorKnowsTargetHasTraitList != null && ad.ActorKnowsTargetHasTraitList.Count == 1 && ad.ActorKnowsTargetHasTraitList[0] != TraitNames.Unknown) ads.Add(ad);
            if (ads.Count == 0) throw new McpException("akttfix_force: no social with one actor-knows-target-has-trait entry");
            int probes = 0;
            // pass 0: an actor who already has the trait; pass 1: the trait added to an actor who has room
            for (int pass = 0; pass < 2; pass++)
                foreach (ActionData ad in ads)
                {
                    TraitNames tr = ad.ActorKnowsTargetHasTraitList[0];
                    foreach (Sim x in sims)
                    {
                        if (x.TraitManager.HasElement(tr) != (pass == 0)) continue;
                        if (pass == 1 && x.TraitManager.TraitsMaxed()) continue;
                        foreach (Sim y in sims)
                        {
                            if (y == x || y.TraitManager.HasElement(tr)) continue;
                            if (++probes > 4000) throw new McpException("akttfix_force: no actor/target pair passes any such social's other tests (4000 probes)");
                            bool added = pass == 1 && SavfAddTrait(x, tr);
                            if (pass == 1 && !added) break;
                            GreyedOutTooltipCallback cb = null;
                            InteractionTestResult r = ad.Test(x, y, false, null, ref cb, ActionData.ChecksToSkip.ActorKnowTargetTrait, true);
                            if (IUtil.IsPass(r))
                            {
                                sSavfA = x; sSavfB = y; sSavfAd = ad;
                                return ad.Key + " (target must have " + tr + "): actor " + x.FullName + " has it" + (added ? " (added)" : "") + ", target " + y.FullName + " not";
                            }
                            if (added) { x.TraitManager.RemoveElement(tr); sSavfTraits.RemoveAt(sSavfTraits.Count - 1); }
                        }
                    }
                }
            throw new McpException("akttfix_force: no actor/target pair passes the other tests of a social that needs the target to have a trait");
        }

        static void SavfTrigger(string sw)
        {
            Sim x = sSavfA, y = sSavfB;
            bool on = ModOn(sw) == true;
            if (sw == "saaallgroups")
            {
                List<SocialInteractionCandidate> got = SavfGet(x, y, sSavfGroup, sSavfCats);
                int have = 0;
                List<string> names = new List<string>();
                if (got != null) foreach (SocialInteractionCandidate c in got) if (c != null && c.Name != null) names.Add(c.Name);
                foreach (string m in sSavfMissing) if (names.Contains(m)) have++;
                sSavfOk = on ? have == sSavfMissing.Count : have == 0;
                sSavfFacts = x.FullName + " -> " + y.FullName + " STC " + sSavfStc + " group " + sSavfGroup + ": GetInternal gave " + names.Count + " candidates, "
                    + have + " of Default's " + sSavfMissing.Count + " missing ones";
                return;
            }
            if (sw == "akttfix")
            {
                GreyedOutTooltipCallback cb = null;
                InteractionTestResult r = sSavfAd.Test(x, y, false, null, ref cb);
                sSavfOk = on ? r == InteractionTestResult.Social_AD_TargetMissingTrait : IUtil.IsPass(r);
                sSavfFacts = sSavfAd.Key + " " + x.FullName + " (has " + sSavfAd.ActorKnowsTargetHasTraitList[0] + ") -> " + y.FullName + " (lacks it): ActionData.Test = " + r;
                return;
            }
            GreyedOutTooltipCallback cb2 = null;
            bool kiss = SocialTest.TestJuicedKiss(x, y, null, false, ref cb2);
            sSavfOk = on ? !kiss : kiss;
            sSavfFacts = x.FullName + " (" + x.SimDescription.Age + ") -> " + y.FullName + " (" + y.SimDescription.Age + "), CanHaveRomanceWith " + x.CanHaveRomanceWith(y)
                + ": TestJuicedKiss = " + kiss;
        }
    }
}
