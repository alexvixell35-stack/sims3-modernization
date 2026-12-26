using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros of the six trait fixes (TraitScan.cs, docs/2027, PR 1102). One step per switch, `<sw>_force`, args
    // {op: "setup"|"trigger"|"read"|"undo"}. Each drives EA's own method on a Sim made for the case and "read" returns
    // "line" = "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" plus the counter deltas of the trigger.
    //   traitinheritweight   a throwaway young adult (Genetics.MakeSim); EA's Genetics.SelectGeneticTrait 200 times on the
    //                        grandparent branch with one positive trait (highest weight) and one negative (lowest weight).
    //                        BROKEN = the negative share is near EA's misread (positive weight share), FIXED = near its own.
    //   traitrandomweight    the same throwaway Sim; EA's Genetics.AssignTraits 30 times (traits cleared between rolls).
    //                        BROKEN = none of the 11 RandomWeight-0 traits rolled, FIXED = some rolled with the median weight.
    //   lovestoswimscuba     the same throwaway Sim; EA's TraitManager.AddElement then RemoveElement of Loves to Swim.
    //                        BROKEN = the scuba gain modifier stays raised, FIXED = back where it was.
    //   traitrollconflicts   the same throwaway Sim with Good; EA's TraitManager.AddRandomTrait(1) until Mean Spirited is
    //                        asked (max 600 rolls, the other trait removed each time). BROKEN = Mean Spirited added next to Good.
    //   couchpotatojog       an NPC (not selectable, not the active household) with Couch Potato (added when missing); EA's
    //                        WorkOut gate tunable kCouchPotatoMoodForWorkOut is raised above the Sim's mood for the step
    //                        (restored by undo); EA's Terrain.JogHere Definition.Test as a player's click (it wants a routable
    //                        point 20 m away). Both want Athletic kAthleticSkillLevelToJog: an NPC that has it is taken
    //                        first, else the tunable is 0 for the step. BROKEN = passes, FIXED = refused.
    //   hydrophobicpetpuddle a cat or dog NPC with Hydrophobic (added when missing; a new dog in a townie home when the world
    //                        has no pet), a puddle on its home lot (EA's PuddleManager.AddPuddle; undo removes it);
    //                        EA's Terrain.PlayInPuddle Definition.Test on that puddle, autonomous. BROKEN = passes, FIXED = refused.
    // A throwaway Sim belongs to no household: the fixes count it as unknown scope, so the on arm needs the hh switch too.
    public static partial class Handlers
    {
        static void RegisterForceTraitScan()
        {
            Dispatcher.Register("traitinheritweight_force", delegate(Args a) { return ForceTraitScan("traitinheritweight", a); });
            Dispatcher.Register("traitrandomweight_force", delegate(Args a) { return ForceTraitScan("traitrandomweight", a); });
            Dispatcher.Register("lovestoswimscuba_force", delegate(Args a) { return ForceTraitScan("lovestoswimscuba", a); });
            Dispatcher.Register("traitrollconflicts_force", delegate(Args a) { return ForceTraitScan("traitrollconflicts", a); });
            Dispatcher.Register("couchpotatojog_force", delegate(Args a) { return ForceTraitScan("couchpotatojog", a); });
            Dispatcher.Register("hydrophobicpetpuddle_force", delegate(Args a) { return ForceTraitScan("hydrophobicpetpuddle", a); });
        }

        static readonly string[] kTsfNames = { "traitinheritweight", "traitrandomweight", "lovestoswimscuba", "traitrollconflicts", "couchpotatojog", "hydrophobicpetpuddle" };
        const int kTsfErr = 22480;
        // the fixed counter per switch in kTsfNames order, would = the next one (TraitScan.cs; 22485 = failed weight writes)
        static readonly int[] kTsfFixed = { 22481, 22483, 22486, 22488, 22490, 22492 };
        static readonly TraitNames[] kTsfZero = { TraitNames.EnvironmentallyConscious, TraitNames.Perceptive, TraitNames.BornSalesman,
            TraitNames.Eccentric, TraitNames.Dramatic, TraitNames.Shy, TraitNames.XFactor, TraitNames.Rebellious, TraitNames.ShyPet,
            TraitNames.LovesTheCold, TraitNames.LovesTheHeat };
        const BindingFlags kTsfAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        static string sTsfSw;
        static SimDescription sTsfDesc;      // throwaway Sim
        static Sim sTsfSim;                  // live Sim (jog, puddle)
        static TraitNames sTsfAddedTrait;    // a trait setup gave a live Sim
        static bool sTsfAdded, sTsfTunSet;
        static int sTsfTunOld;
        static FieldInfo sTsfSkillField;     // JogHere.kAthleticSkillLevelToJog while it is lowered, else null
        static int sTsfSkillOld;
        static Vector3 sTsfPuddle;           // the puddle the pet test asks about
        static ulong sTsfPuddleLot;
        static readonly List<LotLocation> sTsfPuddles = new List<LotLocation>();  // tiles setup made wet
        static int[] sTsfBase, sTsfAfter;
        static string sTsfFacts;
        static string sTsfVerdict;

        static int[] TsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22493) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without TraitScan.cs's counters)");
            return c;
        }

        static void TsfClearTraits(SimDescription d) { d.TraitManager.RemoveAllElements(); }

        static FieldInfo TsfTunField() { return typeof(TraitTuning).GetField("kCouchPotatoMoodForWorkOut", kTsfAll); }

        static void TsfUndo()
        {
            try
            {
                if (sTsfAdded && sTsfSim != null && !sTsfSim.HasBeenDestroyed && sTsfSim.TraitManager != null) sTsfSim.TraitManager.RemoveElement(sTsfAddedTrait);
                if (sTsfTunSet) { FieldInfo f = TsfTunField(); if (f != null) f.SetValue(null, sTsfTunOld); }
                if (sTsfSkillField != null) sTsfSkillField.SetValue(null, sTsfSkillOld);
                foreach (LotLocation l in sTsfPuddles) PuddleManager.RemovePuddle(sTsfPuddleLot, l);
                if (sTsfDesc != null) { try { TsfClearTraits(sTsfDesc); } catch (Exception) { } sTsfDesc.Dispose(); }
            }
            finally { sTsfAdded = false; sTsfTunSet = false; sTsfDesc = null; sTsfSim = null; sTsfSkillField = null; sTsfPuddles.Clear(); }
        }

        static SimDescription TsfThrowaway()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
            if (d == null || d.TraitManager == null) throw new McpException("trait force: Genetics.MakeSim made no Sim description");
            TsfClearTraits(d);
            return d;
        }

        static bool TsfFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.TraitManager != null && s.SimDescription != null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static object ForceTraitScan(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int idx = Array.IndexOf(kTsfNames, sw), slotFixed = kTsfFixed[idx], slotWould = slotFixed + 1;
            Dictionary<string, object> r = Util.Obj();
            if (op == "run")  // set-up, EA's call, reading and undo in one simulated command: nothing else runs in between
            {
                try { TsfOp("setup", sw, slotFixed, slotWould, r); TsfOp("trigger", sw, slotFixed, slotWould, r); TsfOp("read", sw, slotFixed, slotWould, r); }
                finally { TsfUndo(); sTsfSw = null; }
                return r;
            }
            return TsfOp(op, sw, slotFixed, slotWould, r);
        }

        static object TsfOp(string op, string sw, int slotFixed, int slotWould, Dictionary<string, object> r)
        {
            if (op == "undo") { r["undone"] = sTsfSw; TsfUndo(); sTsfSw = null; return r; }
            if (op == "setup")
            {
                TsfUndo();
                sTsfSw = sw; sTsfAfter = null; sTsfFacts = null; sTsfVerdict = null;
                // a hook the fix could not swap (Patch refuses a method already compiled when ApplyTuned runs) leaves the
                // counters at 0 on both arms; say so instead of a NOBUG (12-21b: three hook repros read NOBUG)
                if (sw == "traitrollconflicts") TsfNeedHooks(sw, "TrsGiftHook", 2, "TrsConfHook", 1);
                else if (sw == "couchpotatojog") TsfNeedHooks(sw, "TrsJogHook", 2);
                else if (sw == "hydrophobicpetpuddle") TsfNeedHooks(sw, "TrsPuddleHook", 2);
                else if (sw == "lovestoswimscuba") TsfNeedHooks(sw, "TrsSwimHook", 1);
                if (sw == "couchpotatojog") TsfSetupJog(r);
                else if (sw == "hydrophobicpetpuddle") TsfSetupPet(r);
                else
                {
                    sTsfDesc = TsfThrowaway();
                    if (sw == "traitrollconflicts" && !sTsfDesc.TraitManager.AddElement(TraitNames.Good)) throw new McpException("traitrollconflicts_force: the throwaway Sim did not take Good");
                    if (sw == "lovestoswimscuba")
                    {
                        Trait t = TraitManager.GetTraitFromDictionary(TraitNames.LovesToSwim);
                        if (t == null || !GameUtils.IsInstalled(t.ProductVersion)) throw new McpException("lovestoswimscuba_force: Loves to Swim is not installed (Island Paradise)");
                        if (sTsfDesc.SkillManager == null) throw new McpException("lovestoswimscuba_force: the throwaway Sim has no SkillManager");
                    }
                }
                sTsfBase = (int[])TsfCounters().Clone();
                return r;
            }
            if (sTsfSw != sw || sTsfBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sTsfBase = (int[])TsfCounters().Clone();  // deltas of this trigger only
                if (sw == "traitinheritweight") TsfInherit();
                else if (sw == "traitrandomweight") TsfRandomWeight();
                else if (sw == "lovestoswimscuba") TsfSwim();
                else if (sw == "traitrollconflicts") TsfRoll(slotFixed, slotWould);
                else TsfTest(sw == "couchpotatojog");
                sTsfAfter = (int[])TsfCounters().Clone();
                r["facts"] = sTsfFacts;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op run|setup|trigger|read|undo");
            if (sTsfAfter == null) throw new McpException(sw + "_force: run op trigger before read");
            int would = sTsfAfter[slotWould] - sTsfBase[slotWould], fix = sTsfAfter[slotFixed] - sTsfBase[slotFixed], err = sTsfAfter[kTsfErr] - sTsfBase[kTsfErr];
            string verdict = err > 0 ? "NOBUG" : sTsfVerdict == "BROKEN" && would > 0 && fix == 0 ? "BROKEN" : sTsfVerdict == "FIXED" && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            bool? on = ModOn(sw);
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sTsfFacts + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r[sw + "_would_" + slotWould] = would; r[sw + "_fixed_" + slotFixed] = fix; r["traitscan_errors_" + kTsfErr] = err;
            return r;
        }

        // the swaps in place per hook class (Fixes.sSwapsByHook, as TraitScanCheck("status") counts them)
        static void TsfNeedHooks(string sw, params object[] hookAndCount)
        {
            Type fx = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes", false); if (fx != null) break; }
            FieldInfo f = fx == null ? null : fx.GetField("sSwapsByHook", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            System.Collections.IDictionary d = f == null ? null : f.GetValue(null) as System.Collections.IDictionary;
            if (d == null) throw new McpException(sw + "_force: Fixes.sSwapsByHook not readable (ts3fixes not loaded?)");
            string missing = "";
            for (int i = 0; i + 1 < hookAndCount.Length; i += 2)
            {
                Type h = fx.GetNestedType((string)hookAndCount[i], BindingFlags.Public | BindingFlags.NonPublic);
                int want = (int)hookAndCount[i + 1], have = h != null && d.Contains(h) ? (int)d[h] : 0;
                if (have < want) missing += " " + hookAndCount[i] + " " + have + "/" + want;
            }
            if (missing.Length != 0) throw new McpException(sw + "_force: HOOK MISSING:" + missing + " (swap refused at load; see the ts3fixes applied log)");
        }

        // ---- traitinheritweight ----
        static void TsfInherit()
        {
            SimDescription d = sTsfDesc;
            CASAGSAvailabilityFlags flags = CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(d.Age | d.Species);
            Trait pos = null, neg = null;
            foreach (Trait t in TraitManager.GetDictionaryTraits)
            {
                if (t == null || !t.CanBeLearnedRandomly || !t.TraitValidForAgeSpecies(flags) || !GameUtils.IsInstalled(t.ProductVersion) || t.RandomWeight <= 0f) continue;
                if ((float)t.Score <= TraitManager.HorribleScore) continue;
                if (t.Score < 0) { if (neg == null || t.RandomWeight < neg.RandomWeight) neg = t; }
                else if (pos == null || t.RandomWeight > pos.RandomWeight) pos = t;
            }
            if (pos == null || neg == null || TraitManager.DoTraitsConflict(pos.Guid, neg.Guid)) throw new McpException("traitinheritweight_force: no positive / negative trait pair to inherit");
            float wp = pos.RandomWeight, wn = neg.RandomWeight, eaNeg = wp / (wp + wn), fixNeg = wn / (wp + wn);
            if (Math.Abs(eaNeg - fixNeg) < 0.2f) throw new McpException("traitinheritweight_force: weights too close to tell the orders apart (" + wp + " / " + wn + ")");
            MethodInfo m = typeof(Genetics).GetMethod("SelectGeneticTrait", kTsfAll);
            FieldInfo gpf = typeof(Genetics).GetField("kInheritGrandparentTrait", kTsfAll), parf = typeof(Genetics).GetField("kInheritParentTrait", kTsfAll);
            if (m == null || gpf == null || parf == null) throw new McpException("traitinheritweight_force: Genetics.SelectGeneticTrait or its tunables not found");
            float gp = (float)gpf.GetValue(null), par = (float)parf.GetValue(null);
            bool gpBranch = gp > 0f;
            if (!gpBranch && par <= gp) throw new McpException("traitinheritweight_force: grandparent and parent chances are both 0");
            float source = gpBranch ? 0f : gp;
            Random rnd = new Random();
            int n = 200, negHits = 0, added = 0;
            for (int i = 0; i < n; i++)
            {
                TsfClearTraits(d);
                List<Trait> p = new List<Trait>(), q = new List<Trait>(), empty1 = new List<Trait>(), empty2 = new List<Trait>(), rem = new List<Trait>(), negs = new List<Trait>();
                p.Add(pos); q.Add(neg);
                List<TraitNames> names = new List<TraitNames>();
                List<Genetics.InheritedTraitSource> src = new List<Genetics.InheritedTraitSource>();
                object[] args = gpBranch
                    ? new object[] { rnd, source, src, false, d, p, q, empty1, empty2, rem, negs, names }
                    : new object[] { rnd, source, src, false, d, empty1, empty2, p, q, rem, negs, names };
                m.Invoke(null, args);
                if (names.Count > 0) added++;
                if (names.Contains((TraitNames)neg.TraitGuid)) negHits++;
            }
            TsfClearTraits(d);
            float share = added == 0 ? -1f : (float)negHits / added;
            sTsfVerdict = added == 0 ? "NOBUG" : Math.Abs(share - eaNeg) < Math.Abs(share - fixNeg) ? "BROKEN" : "FIXED";
            sTsfFacts = (gpBranch ? "grandparent" : "parent") + " branch x" + n + ", + " + pos.Guid + " (weight " + wp + ") / - " + neg.Guid + " (weight " + wn
                + "): negative drawn " + negHits + "/" + added + " = " + share.ToString("0.00") + " (EA's misread " + eaNeg.ToString("0.00") + ", own weight " + fixNeg.ToString("0.00") + ")";
        }

        // ---- traitrandomweight ----
        static void TsfRandomWeight()
        {
            SimDescription d = sTsfDesc;
            int rolls = 30, listed = 0, total = 0;
            string seen = "";
            for (int i = 0; i < rolls; i++)
            {
                TsfClearTraits(d);
                Genetics.AssignTraits(d, null, null, false, 0f, new Random());
                foreach (Trait t in d.TraitManager.List)
                {
                    if (t == null) continue;
                    total++;
                    if (Array.IndexOf(kTsfZero, t.Guid) >= 0) { listed++; if (seen.IndexOf(t.Guid.ToString()) < 0) seen += (seen.Length == 0 ? "" : ",") + t.Guid; }
                }
            }
            TsfClearTraits(d);
            sTsfVerdict = total == 0 ? "NOBUG" : listed == 0 ? "BROKEN" : "FIXED";
            sTsfFacts = "Genetics.AssignTraits x" + rolls + ": " + total + " traits rolled, " + listed + " of them from the 11 RandomWeight-0 traits (" + (seen.Length == 0 ? "none" : seen) + ")";
        }

        // ---- lovestoswimscuba ----
        static void TsfSwim()
        {
            SimDescription d = sTsfDesc;
            float g0 = d.SkillManager.GetSkillGainModifier(SkillNames.ScubaDiving);
            // EA's SimDescription.AddTrait / RemoveTrait: they run Add/RemoveTraitEffects (the skill gain modifiers);
            // TraitManager.AddElement alone does not (12-21b: modifier 0 / 0 / 0, NOBUG)
            Trait swim = TraitManager.GetTraitFromDictionary(TraitNames.LovesToSwim);
            if (swim == null || !d.AddTrait(swim, false, false)) throw new McpException("lovestoswimscuba_force: the throwaway Sim did not take Loves to Swim");
            float g1 = d.SkillManager.GetSkillGainModifier(SkillNames.ScubaDiving);
            d.RemoveTrait(swim);
            float g2 = d.SkillManager.GetSkillGainModifier(SkillNames.ScubaDiving);
            bool raised = g1 > g0 + 0.0001f;
            sTsfVerdict = !raised ? "NOBUG" : Math.Abs(g2 - g0) < 0.0001f ? "FIXED" : Math.Abs(g2 - g1) < 0.0001f ? "BROKEN" : "NOBUG";
            sTsfFacts = "scuba gain modifier " + g0 + " before, " + g1 + " with Loves to Swim, " + g2 + " after it was removed";
        }

        // ---- traitrollconflicts ----
        static void TsfRoll(int slotFixed, int slotWould)
        {
            SimDescription d = sTsfDesc;
            int tries = 0;
            bool asked = false, meanAdded = false;
            for (; tries < 600 && !asked; tries++)
            {
                d.TraitManager.AddRandomTrait(1, false);
                foreach (Trait t in new List<Trait>(d.TraitManager.List))
                {
                    if (t == null || t.Guid == TraitNames.Good) continue;
                    if (t.Guid == TraitNames.MeanSpirited) meanAdded = true;
                    d.TraitManager.RemoveElement(t.Guid);
                }
                int[] c = TsfCounters();
                asked = c[slotFixed] > sTsfBase[slotFixed] || c[slotWould] > sTsfBase[slotWould];
            }
            if (!d.TraitManager.HasElement(TraitNames.Good)) throw new McpException("traitrollconflicts_force: the throwaway Sim lost Good");
            sTsfVerdict = !asked ? "NOBUG" : meanAdded ? "BROKEN" : "FIXED";
            sTsfFacts = "Sim with Good, AddRandomTrait(1) x" + tries + ": Mean Spirited " + (asked ? "asked" : "never asked") + ", " + (meanAdded ? "added next to Good" : "not added");
        }

        // ---- couchpotatojog / hydrophobicpetpuddle ----
        static void TsfSetupJog(Dictionary<string, object> r)
        {
            FieldInfo skill = typeof(Terrain.JogHere).GetField("kAthleticSkillLevelToJog", kTsfAll);
            if (skill == null) throw new McpException("couchpotatojog_force: JogHere.kAthleticSkillLevelToJog not found");
            Sim pick = null;
            bool skilled = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!TsfFree(s) || s.SkillManager == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.SimDescription.Elder || s.MoodManager == null || s.BuffManager == null) continue;
                if (s.BuffManager.HasElement(BuffNames.Fatigued) || !OccultVampire.IsNotVampireOrAllowedToFastRun(s)) continue;
                if (!s.TraitManager.HasElement(TraitNames.CouchPotato) && !s.TraitManager.CanAddTrait((ulong)TraitNames.CouchPotato)) continue;
                skilled = s.SkillManager.GetSkillLevel(SkillNames.Athletic) >= Terrain.JogHere.AthleticSkillLevelToJog;
                if (pick == null || skilled) pick = s;
                if (skilled) break;
            }
            if (pick == null) throw new McpException("couchpotatojog_force: no NPC teen or older (not fatigued) in the world");
            sTsfSim = pick;
            if (!pick.TraitManager.HasElement(TraitNames.CouchPotato))
            {
                if (!pick.TraitManager.AddElement(TraitNames.CouchPotato)) throw new McpException("couchpotatojog_force: " + "the NPC did not take Couch Potato");
                sTsfAdded = true; sTsfAddedTrait = TraitNames.CouchPotato;
            }
            if (!skilled) { sTsfSkillOld = (int)skill.GetValue(null); skill.SetValue(null, 0); sTsfSkillField = skill; }
            int mood = pick.MoodManager.MoodValue;
            if (mood >= TraitTuning.CouchPotatoMoodForWorkOut)
            {
                FieldInfo f = TsfTunField();
                if (f == null) throw new McpException("couchpotatojog_force: TraitTuning.kCouchPotatoMoodForWorkOut not found");
                sTsfTunOld = (int)f.GetValue(null); f.SetValue(null, mood + 1); sTsfTunSet = true;
            }
            r["couchpotato_added"] = sTsfAdded; r["athletic_ok"] = skilled; r["mood"] = mood; r["gate"] = TraitTuning.CouchPotatoMoodForWorkOut;
        }

        static void TsfSetupPet(Dictionary<string, object> r)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("hydrophobicpetpuddle_force: needs Pets (EP5)");
            Sim pick = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!TsfFree(s) || !(s.IsCat || s.IsADogSpecies) || s.TraitManager.HasElement(TraitNames.NeatPet)) continue;
                if (s.TraitManager.HasElement(TraitNames.HydrophobicPet)) { pick = s; break; }
                if (pick == null && !s.TraitManager.TraitsMaxed()) pick = s;
            }
            bool made = false;
            if (pick == null)
            {
                List<Household> room = TownieHomes().FindAll(delegate(Household h) { return h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog); });
                if (room.Count == 0) throw new McpException("hydrophobicpetpuddle_force: no cat or dog in the world and no townie home with room for a dog");
                SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                if (dog == null) throw new McpException("hydrophobicpetpuddle_force: the game made no dog");
                Household home = room[0];
                home.Add(dog);
                pick = dog.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(home.LotHome));
                if (pick == null) throw new McpException("hydrophobicpetpuddle_force: the new dog did not instantiate");
                made = true;
            }
            sTsfSim = pick;
            if (!pick.TraitManager.HasElement(TraitNames.HydrophobicPet))
            {
                if (!pick.TraitManager.AddElement(TraitNames.HydrophobicPet)) throw new McpException("hydrophobicpetpuddle_force: " + "the pet did not take Hydrophobic");
                sTsfAdded = true; sTsfAddedTrait = TraitNames.HydrophobicPet;
            }
            TsfAddPuddle(pick);
            r["hydrophobic_added"] = sTsfAdded; r["new_dog"] = made; r["puddle"] = Pos(sTsfPuddle);
        }

        // A puddle that EA's PlayInPuddle offers (SplashInPuddle.IsPuddleValid: wet, no object on the tile), on the pet's home
        // lot, else the lot it is on. Every tile made wet on the way goes into sTsfPuddles for undo.
        static void TsfAddPuddle(Sim pet)
        {
            Lot lot = pet.LotHome != null ? pet.LotHome : pet.LotCurrent;
            if (lot == null || lot.IsWorldLot) lot = TownieHomes().Count != 0 ? TownieHomes()[0].LotHome : null;
            if (lot == null) throw new McpException("hydrophobicpetpuddle_force: no lot for a puddle");
            sTsfPuddleLot = lot.LotId;
            List<LotLocation> before = Terrain.SplashInPuddle.GetNonRainPuddlesOnLot(lot.LotId);
            bool ok = false;
            for (int i = 0; i < 160 && !ok; i++)  // 16 directions, 1 to 10 m around the lot's entry point
            {
                double turn = (i % 16) * Math.PI / 8.0, dist = 1 + i / 16;
                Vector3 p = lot.EntryPoint();
                p.x += (float)(dist * Math.Cos(turn)); p.z += (float)(dist * Math.Sin(turn));
                p.y = World.GetTerrainHeight(p.x, p.z);
                LotLocation at = LotLocation.Invalid;
                if (World.GetLotLocation(p, ref at) != lot.LotId || !Terrain.SplashInPuddle.IsPuddleValid(p, false, false)) continue;
                PuddleManager.AddPuddle(p);
                sTsfPuddle = p;
                ok = Terrain.SplashInPuddle.IsPuddleValid(p, true, false);
            }
            foreach (LotLocation l in Terrain.SplashInPuddle.GetNonRainPuddlesOnLot(lot.LotId)) if (!before.Contains(l)) sTsfPuddles.Add(l);
            if (!ok) throw new McpException("hydrophobicpetpuddle_force: no free tile on the lot took a puddle");
        }

        // EA's typed Definition.Test (the method the fix hooks), reached through EA's own dispatch: the public
        // InteractionDefinition.Test(ref parameters) calls it. 12-21b: a delegate bound to the MethodInfo threw
        // TargetException once the swap had moved the method's class, and where it ran it went past the swap (hook counters 0).
        static void TsfTest(bool jog)
        {
            Sim s = sTsfSim;
            if (s == null || s.HasBeenDestroyed) throw new McpException("trait force: the Sim of setup is gone");
            Type outer = typeof(Terrain).GetNestedType(jog ? "JogHere" : "PlayInPuddle", BindingFlags.Public | BindingFlags.NonPublic);
            Type def = outer == null ? null : outer.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo single = outer == null ? null : outer.GetField("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            InteractionDefinition inst = single == null ? null : single.GetValue(null) as InteractionDefinition;
            if (def == null || inst == null || Terrain.Singleton == null) throw new McpException("trait force: Terrain." + (jog ? "JogHere" : "PlayInPuddle") + ".Definition not found");
            bool autonomous = !jog;  // the puddle gate is autonomous only; Jog Here is the player's own click (EA's tuning disallows GoJogging both ways)
            if (autonomous && s.Motives != null) s.Motives.SetValue(CommodityKind.Fun, 0f);  // EA's FunExit pre-test refuses a Sim whose fun is maxed
            GameObjectHit hit = new GameObjectHit(jog ? GameObjectHitType.Terrain : GameObjectHitType.LotTerrain);  // the puddle test wants a terrain hit on the puddle
            hit.mPoint = jog ? s.Position : sTsfPuddle;
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult res = InteractionTestResult.GenericFail;
            // Jog Here wants a routable point at least 20 m away: 16 directions, 22 to 62 m, until EA's typed Test (the hooked one) has run
            for (int i = 0; i < (jog ? 80 : 1); i++)
            {
                if (jog)
                {
                    double turn = (i % 16) * Math.PI / 8.0, dist = 22 + 10 * (i / 16);
                    Vector3 to = s.Position;
                    to.x += (float)(dist * Math.Cos(turn)); to.z += (float)(dist * Math.Sin(turn));
                    to.y = World.GetTerrainHeight(to.x, to.z);
                    hit.mPoint = to;
                }
                tip = null;
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(inst, Terrain.Singleton), s,
                    new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected),
                    autonomous ? AutonomySearchType.Autonomy : AutonomySearchType.None, autonomous ? InteractionFlags.Autonomous : InteractionFlags.UserDirected, hit, null, false);
                res = inst.Test(ref p, ref tip);
                int[] c = TsfCounters();
                if (IUtil.IsPass(res) || (jog && (c[22490] > sTsfBase[22490] || c[22491] > sTsfBase[22491]))) break;
            }
            bool pass = IUtil.IsPass(res);
            // the counters say whether the typed Test (and the hook) ran: an earlier generic test that fails leaves them at 0 (NOBUG)
            sTsfVerdict = pass ? "BROKEN" : "FIXED";
            sTsfFacts = (jog ? "NPC (Couch Potato, mood " + s.MoodManager.MoodValue + " below the WorkOut gate " + TraitTuning.CouchPotatoMoodForWorkOut + ")" : "Hydrophobic pet at a puddle")
                + ": EA's " + (jog ? "JogHere" : "PlayInPuddle") + " test, autonomous " + autonomous + " = " + res + (tip != null ? ", tooltip set" : "");
        }
    }
}
