using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // lazyracing_force (repro lazyracing-force, docs/2038). Makes one NPC horse (GeneticsPet.MakeRandomPet, a SimDescription in a fresh
    // household of its own, not instantiated: Racing.OnSkillAddition and the hook only read the description), Lazy, not Fast, no Racing
    // skill yet, and its Racing gain modifier at exactly minus the Lazy share (what EA's trait path leaves).
    //   {op: "setup"}    makes that horse and remembers the counters.
    //   {op: "trigger"}  EA's SkillManager.AddElement(Racing) on it (calls Racing.OnSkillAddition, which takes the Lazy share again).
    //   {op: "read"}     line "lazyracing force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the modifier ends at minus
    //                    two shares (gain factor 0) and would 22946 counted; FIXED = it ends at minus one share and fixed 22947 counted.
    //   {op: "undo"}     disposes the horse and its household.
    public static partial class Handlers
    {
        static void RegisterForcePet()
        {
            Dispatcher.Register("lazyracing_force", ForceLazyRacing);
        }

        static SimDescription sFpHorse;
        static Household sFpHome;
        static int[] sFpBase, sFpAfter;
        const int kFpLazyWould = 22946, kFpLazyFixed = 22947, kFpLazyErr = 22948;

        static int[] FpCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFpLazyErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void FpUndo()
        {
            try
            {
                if (sFpHome != null)
                {
                    foreach (SimDescription d in new List<SimDescription>(sFpHome.AllSimDescriptions)) { sFpHome.Remove(d); d.Dispose(); }
                    sFpHome.Dispose();
                }
                else if (sFpHorse != null) sFpHorse.Dispose();
            }
            finally { sFpHorse = null; sFpHome = null; sFpBase = null; sFpAfter = null; }
        }

        static float FpLazyShare() { return 1f - TraitTuning.LazyPetRacingSkillMultiplier; }

        static object ForceLazyRacing(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFpHorse != null; FpUndo(); return r; }
            if (op == "setup")
            {
                FpUndo();
                float share = FpLazyShare();
                if (share <= 0.001f) throw new McpException("lazyracing_force: Lazy Racing multiplier is 1 or more in this tuning, no share to double");
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Horse);
                if (d == null || !d.IsHorse || d.TraitManager == null || d.SkillManager == null) throw new McpException("lazyracing_force: GeneticsPet.MakeRandomPet made no horse (Pets not loaded?)");
                Household h = Household.Create();
                h.SetName("Force Lazy Horse");
                h.Add(d);
                sFpHome = h; sFpHorse = d;
                if (d.TraitManager.HasElement(TraitNames.FastPet)) d.TraitManager.RemoveElement(TraitNames.FastPet);
                if (!d.TraitManager.HasElement(TraitNames.LazyHorse)) d.TraitManager.AddElement(TraitNames.LazyHorse);
                if (d.SkillManager.GetElement(SkillNames.Racing) != null) d.SkillManager.RemoveElement(SkillNames.Racing);
                d.SkillManager.AddToSkillGainModifier(SkillNames.Racing, -share - d.SkillManager.GetSkillGainModifier(SkillNames.Racing));
                if (!d.TraitManager.HasElement(TraitNames.LazyHorse) || d.TraitManager.HasElement(TraitNames.FastPet) || d.SkillManager.GetElement(SkillNames.Racing) != null
                    || Math.Abs(d.SkillManager.GetSkillGainModifier(SkillNames.Racing) + share) > 0.001f)
                { FpUndo(); throw new McpException("lazyracing_force: could not make a Lazy, not Fast horse without Racing at modifier -share"); }
                sFpBase = (int[])FpCounters().Clone();
                sFpAfter = null;
                r["horse"] = d.FullName; r["share"] = share; r["modifier"] = d.SkillManager.GetSkillGainModifier(SkillNames.Racing);
                return r;
            }
            if (sFpHorse == null || sFpBase == null) throw new McpException("lazyracing_force: run op setup first");
            if (op == "trigger")
            {
                sFpBase = (int[])FpCounters().Clone();
                sFpHorse.SkillManager.AddElement(SkillNames.Racing);
                sFpAfter = (int[])FpCounters().Clone();
                r["racing"] = sFpHorse.SkillManager.GetElement(SkillNames.Racing) != null;
                return r;
            }
            if (op != "read") throw new McpException("lazyracing_force: op setup|trigger|read|undo");
            if (sFpAfter == null) throw new McpException("lazyracing_force: run op trigger before read");
            float s = FpLazyShare(), m = sFpHorse.SkillManager.GetSkillGainModifier(SkillNames.Racing);
            int would = sFpAfter[kFpLazyWould] - sFpBase[kFpLazyWould], fixd = sFpAfter[kFpLazyFixed] - sFpBase[kFpLazyFixed], err = sFpAfter[kFpLazyErr] - sFpBase[kFpLazyErr];
            bool on = ModOn("lazyracing") == true;
            bool doubled = Math.Abs(m + 2f * s) < 0.001f, once = Math.Abs(m + s) < 0.001f;
            string verdict = !on && doubled && would > 0 ? "BROKEN" : on && once && fixd > 0 && err == 0 ? "FIXED" : "NOBUG";
            r["line"] = "lazyracing force (switch " + (on ? "on" : "off") + "): Lazy horse after EA's Racing.OnSkillAddition: Racing gain modifier "
                + m.ToString("0.00") + " (share " + s.ToString("0.00") + "); would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would_22946"] = would; r["fixed_22947"] = fixd; r["errors_22948"] = err;
            return r;
        }
    }
}
