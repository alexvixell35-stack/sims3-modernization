using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.UI.Hud;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   simbotfullhome_force:   a Sim with a household of eight makes a SimBot; EA's AdoptFrankenSim. BROKEN = it stays in the service household.
    //   bestfriendarrive_force: a SimBot in the active household that is hidden and has no introduction queued; the fix's own last step. BROKEN = hidden.
    //   simbotcurefire_force:   a SimBot is cured. BROKEN = still immune to fire.
    //   simbothum_force:        EA's SetupInstantiatedSim for a SimBot whose hum is kept from before. BROKEN = the old sound is kept.
    //   simbotwalkwater_force:  EA's PostProcessWalkStyle for a SimBot that dives. BROKEN = FrankenSimWalk.
    //   simbotguards_force:     EA's Repair on a SimBot that is not shut down. BROKEN = it throws.
    // undo destroys everybody who was made.
    public static partial class Handlers
    {
        static void RegisterForceSimBots()
        {
            Dispatcher.Register("simbotfullhome_force", delegate (Args a) { return SbfqRun(a, 0); });
            Dispatcher.Register("bestfriendarrive_force", delegate (Args a) { return SbfqRun(a, 1); });
            Dispatcher.Register("simbotcurefire_force", delegate (Args a) { return SbfqRun(a, 2); });
            Dispatcher.Register("simbothum_force", delegate (Args a) { return SbfqRun(a, 3); });
            Dispatcher.Register("simbotwalkwater_force", delegate (Args a) { return SbfqRun(a, 4); });
            Dispatcher.Register("simbotguards_force", delegate (Args a) { return SbfqRun(a, 5); });
        }

        static readonly string[] kSbfqSwitch = { "simbotfullhome", "bestfriendarrive", "simbotcurefire", "simbothum", "simbotwalkwater", "simbotguards" };
        static readonly int[] kSbfqWould = { 61060, 61063, 61066, 61069, 61072, 61075 };
        const BindingFlags kSbfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSbfqBase;
        static bool sSbfqSet;

        delegate Sim.WalkStyle SbfqStyle(Sim.WalkStyle style, float fDistance);
        delegate bool SbfqBool();
        static Household sSbfqHome;
        static Sim sSbfqMaker, sSbfqBot;
        static SimDescription sSbfqDesc;
        static bool sSbfqBug;
        static string sSbfqWhat;

        static MethodInfo SbfqFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t != null ? t.GetMethod(name, kSbfqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static object SbfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kSbfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { SbfqUndo(); sSbfqSet = true; SbfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sSbfqSet; SbfqUndo(); return r; }
            if (!sSbfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 61080) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (sw == "simbotcurefire" && op == "career") { r["line"] = SbfqCareer(c); return r; }
            if (op == "trigger") { sSbfqBase = (int[])c.Clone(); SbfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSbfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kSbfqWould[part];
            int would = c[ws] - sSbfqBase[ws], fixd = c[ws + 1] - sSbfqBase[ws + 1], err = c[ws + 2] - sSbfqBase[ws + 2];
            bool bug;
            string detail = SbfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SbfqSetup(int part, Dictionary<string, object> r)
        {
            sSbfqMaker = Sim.ActiveActor;
            if (sSbfqMaker == null || !sSbfqMaker.IsHuman) { sSbfqMaker = null; throw new McpException("the active Sim must be human"); }
            if (part == 0)
            {
                sSbfqHome = Household.Create();
                for (int i = 0; i < 8; i++) sSbfqHome.Add(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult));
                sSbfqMaker = sSbfqHome.AllSimDescriptions[0].Instantiate(Vector3.OutOfWorld);
            }
            sSbfqBot = OccultFrankenstein.CreateFrankenStein(sSbfqMaker, CASAgeGenderFlags.None, true);
            if (sSbfqBot == null || !sSbfqBot.SimDescription.IsFrankenstein) throw new McpException("no SimBot (Ambitions is not installed)");
            sSbfqDesc = sSbfqBot.SimDescription;
            if (part == 1)
            {
                if (!sSbfqMaker.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("bestfriendarrive_force: the active household is full");
                Household.NpcHousehold.RemoveSimKeepHousehold(sSbfqDesc);
                sSbfqMaker.Household.Add(sSbfqDesc);
                sSbfqDesc.IsNeverSelectable = true;
            }
            if (part == 3 && sSbfqBot.OccultManager.LoopingSound == null) throw new McpException("simbothum_force: EA kept no sound");
            r["sim"] = sSbfqDesc.FullName;
        }

        static void SbfqTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (sSbfqHome.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("simbotfullhome_force: the household is not full");
                OccultFrankenstein.AdoptFrankenSim(sSbfqMaker, sSbfqBot);
                sSbfqBug = sSbfqDesc.Household == Household.NpcHousehold;
                sSbfqWhat = "SimBot still in the service household " + sSbfqBug;
            }
            else if (part == 1)
            {
                SbfqFix("SbReveal").Invoke(null, new object[] { sSbfqBot });
                sSbfqBug = sSbfqDesc.IsNeverSelectable;
                sSbfqWhat = "SimBot of the household cannot be selected " + sSbfqBug;
            }
            else if (part == 2)
            {
                sSbfqDesc.OccultManager.RemoveOccultType(OccultTypes.Frankenstein);
                sSbfqBug = sSbfqDesc.TraitManager.HasElement(TraitNames.ImmuneToFire);
                sSbfqWhat = "cured SimBot still immune to fire " + sSbfqBug;
            }
            else if (part == 3)
            {
                object was = sSbfqBot.OccultManager.LoopingSound;
                ((OccultFrankenstein)sSbfqBot.OccultManager.GetOccultType(OccultTypes.Frankenstein)).SetupInstantiatedSim(sSbfqBot);
                sSbfqBug = sSbfqBot.OccultManager.LoopingSound == was;
                sSbfqWhat = "the hum of the old Sim object is kept " + sSbfqBug;
            }
            else if (part == 4)
            {
                SimWalkStyleRules rules = new SimWalkStyleRules(sSbfqBot);
                Sim.WalkStyle style = ((SbfqStyle)Delegate.CreateDelegate(typeof(SbfqStyle), rules, typeof(SimWalkStyleRules).GetMethod("PostProcessWalkStyle", kSbfqAll)))(Sim.WalkStyle.ScubaDive, 10f);  // bind-ok: EA's concrete private method
                sSbfqBug = style == Sim.WalkStyle.FrankenSimWalk;
                sSbfqWhat = "walk style of a diving SimBot " + style;
            }
            else
            {
                InteractionInstance i = OccultFrankenstein.RepairFrankenstein.Singleton.CreateInstance(sSbfqBot, sSbfqMaker, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sSbfqBug = false;
                try { ((SbfqBool)Delegate.CreateDelegate(typeof(SbfqBool), i, typeof(OccultFrankenstein.RepairFrankenstein).GetMethod("Run", kSbfqAll | BindingFlags.DeclaredOnly)))(); }  // bind-ok: EA's concrete method
                catch (NullReferenceException) { sSbfqBug = true; }
                sSbfqWhat = "Repair on a SimBot that is awake throws " + sSbfqBug;
            }
        }

        // simbotcurefire for a firefighter: the SimBot gets EA's firefighter career at the level whose reward is the same hidden trait, and is
        // cured. He has earned the trait, so it stays. A cured SimBot without a career (op trigger) is the control: he loses it.
        static string SbfqCareer(int[] c)
        {
            Occupation fire = CareerManager.GetStaticOccupation(OccupationNames.Firefighter);
            FieldInfo value = typeof(XpBasedCareerReward).GetField("Value", kSbfqAll), level = typeof(XpBasedCareer).GetField("mLevel", kSbfqAll), job = typeof(CareerManager).GetField("mJob", kSbfqAll);
            if (fire == null || value == null || level == null || job == null) throw new McpException("setup: no firefighter career (Ambitions), or a field of EA's was not found");
            int gives = 0;
            for (int l = 1; l <= fire.HighestLevel && gives == 0; l++)
            {
                XpBasedCareerLevelStaticData d = fire.GetLevelStaticDataForXpBasedCareer(l);
                if (d != null && d.Rewards != null) foreach (XpBasedCareerReward w in d.Rewards) if ((string)value.GetValue(w) == TraitNames.ImmuneToFire.ToString()) gives = l;
            }
            if (gives == 0) throw new McpException("setup: no firefighter level gives the immunity to fire");
            CareerManager m = sSbfqDesc.CareerManager;
            if (m == null || m.Occupation != null) throw new McpException("setup: the SimBot has no career manager, or a job already");
            bool had = sSbfqDesc.TraitManager.HasElement(TraitNames.ImmuneToFire);
            Occupation o = fire.Clone();
            o.OwnerDescription = sSbfqDesc;
            level.SetValue(o, gives);
            bool keeps, bot;
            int would = c[61066], fixd = c[61067], err = c[61068];
            try
            {
                job.SetValue(m, o);
                sSbfqDesc.OccultManager.RemoveOccultType(OccultTypes.Frankenstein);
                keeps = sSbfqDesc.TraitManager.HasElement(TraitNames.ImmuneToFire);
                bot = sSbfqDesc.IsFrankenstein;
            }
            finally { job.SetValue(m, null); }
            would = c[61066] - would; fixd = c[61067] - fixd; err = c[61068] - err;  // an error inside the fix keeps the trait as well
            bool? on = ModOn("simbotcurefire");
            return "simbotcurefire career case (switch " + (on == false ? "off" : "on") + "): firefighter of level " + gives + " (its reward is the immunity), immune before " + had + ", still a SimBot " + bot + ", immune after the cure " + keeps
                + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + (!had || bot || on == false || err != 0 || keeps && (would != 0 || fixd != 0) ? "NOBUG" : keeps ? "FIXED" : "BROKEN");
        }

        static string SbfqRead(int part, out bool bug)
        {
            bug = sSbfqBug;
            return sSbfqWhat;
        }

        static void SbfqUndo()
        {
            if (sSbfqDesc != null)
            {
                Household h = sSbfqDesc.Household;
                if (sSbfqDesc.CreatedSim != null) sSbfqDesc.CreatedSim.Destroy();
                if (h != null)
                {
                    h.RemoveSimKeepHousehold(sSbfqDesc);
                    if (!h.IsSpecialHousehold && !h.IsActive && h.AllSimDescriptions.Count == 0) h.Destroy();
                }
                sSbfqDesc.Dispose();
            }
            if (sSbfqHome != null)
            {
                foreach (SimDescription d in new List<SimDescription>(sSbfqHome.AllSimDescriptions)) { if (d.CreatedSim != null) d.CreatedSim.Destroy(); sSbfqHome.RemoveSimKeepHousehold(d); d.Dispose(); }
                sSbfqHome.Destroy();
            }
            sSbfqHome = null; sSbfqMaker = sSbfqBot = null; sSbfqDesc = null; sSbfqBug = false; sSbfqWhat = null;
            sSbfqSet = false; sSbfqBase = null;
        }
    }
}
