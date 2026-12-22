using System;
using System.Collections.Generic;
using System.Globalization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // braindead_force (docs/2950 section 7 forced repro): a Sim gets the Brain Dead buff through EA's BuffManager.AddElement;
    // EA's Skill.ComputeSkillGainMod for Nerd influence is read before, with and after the buff, and EA's
    // SocialCallback.AddNerdInfluence runs once with the buff held (the Sim as actor and target). Test only.
    //   {op: "setup"}    a human Sim (an NPC first, teen or older) without Brain Dead / Genius IQ; InfluenceNerd added if missing.
    //   {op: "trigger"}  gain before, AddElement(BrainDead), gain with, AddNerdInfluence, RemoveElement, gain after.
    //   {op: "read"}     line "braindeadinfluence force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "undo"}     removes the buff if left and the skill if setup added it.
    // BROKEN = the gain rose by the whole drop multiplier (EA); FIXED = it fell to before - (1 - 1/k).
    public static partial class Handlers
    {
        static void RegisterForceBrainDead() { Dispatcher.Register("braindead_force", ForceBrainDead); }

        static readonly int[] kFbdSlots = { 45422, 45420, 45421, 45424, 45423 };
        static readonly string[] kFbdNames = { "would", "gains", "callbacks", "guard", "errors" };
        static int[] sFbdBase;
        static Sim sFbdSim;
        static bool sFbdAdded;
        static string sFbdDetail, sFbdVerdict;

        static int[] FbdCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFbdSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFbdSlots[i] ? c[kFbdSlots[i]] : 0;
            return r;
        }

        static void FbdUndo()
        {
            Sim s = sFbdSim;
            sFbdSim = null; sFbdDetail = null; sFbdVerdict = null;
            if (s == null || s.HasBeenDestroyed) return;
            if (s.BuffManager != null && s.BuffManager.HasElement(BuffNames.BrainDead)) s.BuffManager.RemoveElement(BuffNames.BrainDead);
            if (sFbdAdded && s.SkillManager != null) s.SkillManager.RemoveElement(SkillNames.InfluenceNerd);
            sFbdAdded = false;
        }

        static string Fbd(float f) { return f.ToString("0.000", CultureInfo.InvariantCulture); }

        static object ForceBrainDead(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sFbdSim != null; FbdUndo(); r["undone"] = had; return r; }
            if (op == "setup")
            {
                FbdUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.BuffManager == null
                        || s.SkillManager == null || s.BuffManager.HasElement(BuffNames.BrainDead) || s.BuffManager.HasElement(BuffNames.GeniusIQ)
                        || s.BuffManager.HasElement(BuffNames.HiveMind)) continue;
                    if (pick == null || (!s.IsSelectable && pick.IsSelectable)) pick = s;
                    if (!pick.IsSelectable) break;
                }
                if (pick == null) throw new McpException("braindead_force: needs an instantiated human Sim (teen or older) without Brain Dead / Genius IQ / Hive Mind");
                sFbdAdded = pick.SkillManager.GetElement(SkillNames.InfluenceNerd) == null;
                if (pick.SkillManager.AddElement(SkillNames.InfluenceNerd) == null) throw new McpException("braindead_force: EA's AddElement gave no InfluenceNerd (University Life missing?)");
                sFbdSim = pick;
                sFbdBase = FbdCounters();
                r["sim"] = pick.FullName;
                return r;
            }
            if (sFbdSim == null || sFbdBase == null) throw new McpException("braindead_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sFbdSim;
                Skill nerd = s.SkillManager == null ? null : s.SkillManager.GetElement(SkillNames.InfluenceNerd);
                if (nerd == null || s.BuffManager == null) throw new McpException("braindead_force: the Sim or its InfluenceNerd skill is gone");
                float k = BuffBrainDead.InfluenceSkillDropMultiplier;
                float g0 = nerd.ComputeSkillGainMod(), raw0 = s.SkillManager.GetSkillGainModifier(SkillNames.InfluenceNerd);
                if (!s.BuffManager.AddElement(BuffNames.BrainDead, Origin.None)) { sFbdDetail = "Brain Dead not added (pack missing or refused)"; sFbdVerdict = "NOBUG"; r["detail"] = sFbdDetail; return r; }
                float g1 = nerd.ComputeSkillGainMod(), added = s.SkillManager.GetSkillGainModifier(SkillNames.InfluenceNerd) - raw0;
                SocialCallback.AddNerdInfluence(s, s, null, null, null);
                s.BuffManager.RemoveElement(BuffNames.BrainDead);
                float g2 = nerd.ComputeSkillGainMod();
                bool back = Math.Abs(g2 - g0) < 0.01f, sane = k > 1f && Math.Abs(added - k) < 0.01f;
                sFbdVerdict = !back || !sane ? "NOBUG" : Math.Abs(g1 - g0 - k) < 0.01f ? "BROKEN" : Math.Abs(g1 - (g0 - (1f - 1f / k))) < 0.01f ? "FIXED" : "NOBUG";
                sFbdDetail = "k " + Fbd(k) + ", EA added " + Fbd(added) + ", Nerd influence gain " + Fbd(g0) + " -> " + Fbd(g1) + " -> " + Fbd(g2) + " (" + sFbdVerdict + ")";
                r["detail"] = sFbdDetail;
                return r;
            }
            if (op != "read") throw new McpException("braindead_force: op setup|trigger|read|undo");
            bool? on = ModOn("braindeadinfluence");
            int[] now = FbdCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFbdBase[i];
                r[kFbdNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFbdNames[i] + " " + kFbdSlots[i] + " +" + dv;
            }
            r["line"] = "braindeadinfluence force (switch " + (on == true ? "on" : "off") + "): " + sFbdSim.FullName + "; " + (sFbdDetail ?? "not triggered") + "; " + deltas
                + "; verdict: " + (sFbdVerdict ?? "NOBUG");
            return r;
        }
    }
}
