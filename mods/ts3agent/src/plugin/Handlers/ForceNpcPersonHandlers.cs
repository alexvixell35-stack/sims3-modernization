using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12383 (ops run | undo; run prints "<switch> force (switch off|on): ...; control ...; would N, fixed N,
    // errors N; verdict: BROKEN|FIXED|NOBUG"). They ask the installed code, EA's or a core mod's. Only Sims made here are changed; the
    // relationship used by oldenemies is put back in the same call.
    public static partial class Handlers
    {
        const BindingFlags kFnpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<SimDescription> sFnpSims = new List<SimDescription>();
        static bool sFnpBug, sFnpCtl;
        static string sFnpWhat;
        delegate void FnpBody();

        static void RegisterForceNpcPerson()
        {
            Dispatcher.Register("oldenemies_force", delegate (Args a) { return FnpRun(a, "oldenemies", 119031, FnpEnemies); });
            Dispatcher.Register("npcskills_force", delegate (Args a) { return FnpRun(a, "npcskills", 119034, FnpMade); });
            Dispatcher.Register("npcbirthskill_force", delegate (Args a) { return FnpRun(a, "npcbirthskill", 119037, FnpBirthday); });
        }

        static object FnpRun(Args a, string sw, int w, FnpBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { FnpUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFnpBug = sFnpCtl = false; sFnpWhat = null;
            try { body(); would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err; }
            finally { FnpUndo(); }
            string v = err > 0 || !sFnpCtl ? "NOBUG" : would > 0 && fix == 0 && sFnpBug ? "BROKEN" : fix > 0 && would == 0 && !sFnpBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFnpWhat + "; control " + (sFnpCtl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static void FnpUndo()
        {
            foreach (SimDescription d in sFnpSims)
            {
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sFnpSims.Clear();
        }

        // ---- oldenemies: may this neighbour tip over that household's trash can? ----

        delegate bool FnpTipRule(Sim a, TrashcanOutside can, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        // EA's rule of this order alone. The general tests before it (who is where, needs, tuning) have nothing to do with who is an enemy,
        // and a neighbour picked anywhere in town fails them.
        static bool FnpMayTip(TrashcanOutside can, Sim a)
        {
            object rule = TrashcanOutside.KnockOver.Singleton;
            MethodInfo m = rule.GetType().GetMethod("Test", kFnpAll, null, new Type[] { typeof(Sim), typeof(TrashcanOutside), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            if (m == null) throw new McpException("setup: the test of TrashcanOutside.KnockOver not found");
            GreyedOutTooltipCallback tip = null;
            return ((FnpTipRule)Delegate.CreateDelegate(typeof(FnpTipRule), rule, m))(a, can, true, ref tip);  // bind-ok: the definition class is concrete
        }

        // The general tests' answer for the pair that was asked, for the log.
        static string FnpGeneral(TrashcanOutside can, Sim a)
        {
            InteractionInstance i = TrashcanOutside.KnockOver.Singleton.CreateInstance(can, a, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return i.InteractionDefinition.Test(ref p, ref tip).ToString();
        }

        static void FnpEnemies()
        {
            FieldInfo state = typeof(LongTermRelationship).GetField("mCurrentLtr", kFnpAll);
            if (state == null) throw new McpException("setup: LongTermRelationship.mCurrentLtr not found");
            int refused = 0;
            foreach (TrashcanOutside can in Sims3.Gameplay.Queries.GetObjects<TrashcanOutside>())
            {
                if (can.IsTippedOver || can.InUse || can.LotCurrent == null || can.LotCurrent.Household == null) continue;
                foreach (Sim home in can.LotCurrent.Household.AllActors)
                    foreach (Sim a in LotManager.Actors)
                    {
                        if (!a.IsHuman || !home.IsHuman || a.IsSelectable || a.Household == can.LotCurrent.Household || !a.SimDescription.YoungAdultOrAbove) continue;
                        Relationship r = Relationship.Get(a, home, false);
                        if (r == null || FnpMayTip(can, a)) continue;  // his traits or his job let him do it anyway
                        object was = state.GetValue(r.LTR);
                        bool enemy, old, friend;
                        try
                        {
                            state.SetValue(r.LTR, LongTermRelationshipTypes.Enemy); enemy = FnpMayTip(can, a);
                            state.SetValue(r.LTR, LongTermRelationshipTypes.Friend); friend = FnpMayTip(can, a);
                            state.SetValue(r.LTR, LongTermRelationshipTypes.OldEnemies); old = FnpMayTip(can, a);
                        }
                        finally { state.SetValue(r.LTR, was); }
                        if (!enemy) { refused++; continue; }  // EA lets this Sim tip nothing over, whoever lives there: says nothing about old enemies
                        sFnpBug = !old;
                        sFnpCtl = enemy && !friend;
                        sFnpWhat = "may tip over the trash can: old enemy " + old + ", enemy " + enemy + ", friend " + friend + " (EA's general tests for him now: " + FnpGeneral(can, a) + ")";
                        return;
                    }
            }
            throw new McpException("setup: no neighbour in town who knows the owner of an outdoor trash can and may not tip it over already (EA refused " + refused + " pairs even as enemies)");
        }

        // ---- npcskills, npcbirthskill ----

        static int FnpLevels(SimDescription d)
        {
            int n = 0;
            foreach (SkillNames s in AgingManager.kNPCGrantedSkills) n += Math.Max(0, d.SkillManager.GetSkillLevel(s));
            return n;
        }

        static int FnpFamily()
        {
            int n = 0;
            if (Household.ActiveHousehold != null) foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions) if (d.IsHuman && d.SkillManager != null) n += FnpLevels(d);
            return n;
        }

        static SimDescription FnpSpec(CASAgeGenderFlags age)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = CASAgeGenderFlags.Female; s.GivenName = "Made"; s.FamilyName = "Npr";
            return FnpKeep(s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday));
        }

        static SimDescription FnpKeep(SimDescription d)
        {
            if (d == null) throw new McpException("setup: the game made no Sim");
            sFnpSims.Add(d);
            return d;
        }

        static void FnpMade()
        {
            int family = FnpFamily(), none = 0;
            string levels = "";
            for (int i = 0; i < 6; i++)
            {
                int n = FnpLevels(FnpSpec(i < 3 ? CASAgeGenderFlags.YoungAdult : CASAgeGenderFlags.Adult));
                if (n == 0) none++;
                levels += (i == 0 ? "" : "/") + n;
            }
            int child = FnpLevels(FnpSpec(CASAgeGenderFlags.Child));
            int plain = FnpLevels(FnpKeep(Genetics.MakeSim(CASAgeGenderFlags.Adult)));  // not made for the town
            bool same = family == FnpFamily();
            sFnpBug = none == 6;
            sFnpCtl = child == 0 && plain == 0 && same && (none == 6 || none == 0);
            sFnpWhat = "skill levels of six new neighbours " + levels + ", new child " + child + ", grown-up made another way " + plain + ", played family unchanged " + same;
        }

        // EA's own birthday step on a young adult. True when he got the skill of his trait; got = how many skills he has afterwards.
        static bool FnpStep(TraitNames trait, SkillNames skill, out int got)
        {
            SimDescription d = FnpKeep(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult));
            d.TraitManager.RemoveAllElements();
            bool given = d.TraitManager.AddElement(trait);
            if (!d.TraitManager.HasElement(trait)) throw new McpException("setup: the game did not give the trait " + trait + " (answer " + given + ")");
            AgingState st = d.AgingState;
            if (st == null)
            {
                ConstructorInfo make = typeof(AgingState).GetConstructor(kFnpAll, null, new Type[] { typeof(SimDescription) }, null);
                if (make == null) throw new McpException("setup: AgingState(SimDescription) not found");
                st = (AgingState)make.Invoke(new object[] { d });
            }
            MethodInfo m = typeof(AgingState).GetMethod("AssignRandomSkills", kFnpAll);
            if (m == null) throw new McpException("setup: AgingState.AssignRandomSkills not found");
            FnpBody step = (FnpBody)Delegate.CreateDelegate(typeof(FnpBody), st, m); // bind-ok
            step();
            got = 0;
            foreach (SkillNames s in AgingManager.kNPCGrantedSkills) if (d.SkillManager.GetSkillLevel(s) > 0) got++;
            return d.SkillManager.GetSkillLevel(skill) > 0;
        }

        static void FnpBirthday()
        {
            const int kTimes = 8;  // blind, each has a chance of 1 in 14
            int own = 0, n = 0, other = 0, got;
            for (int i = 0; i < kTimes; i++) { if (FnpStep(TraitNames.Handy, SkillNames.Handiness, out got)) own++; n += got; }
            for (int i = 0; i < kTimes; i++) { FnpStep(TraitNames.Loner, SkillNames.Handiness, out got); other += got; }
            sFnpBug = own < kTimes;
            sFnpCtl = n == kTimes && other == kTimes;
            sFnpWhat = "handy young adults who got Handiness " + own + " of " + kTimes + ", skills given " + n + ", to those without a fitting trait " + other;
        }
    }
}
