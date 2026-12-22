using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6504 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Each uses one NPC.
    //   aurafreewill_force:  made a fairy; trigger starts her Creative aura. BROKEN = its broadcaster asks for a level the player's
    //                        Sims do not have with Free Will off.
    //   soothelevel_force:   made a fairy with Fairy Magic 1; trigger starts her Soothe aura, maxes the skill and runs EA's UpdateColor,
    //                        as her next Aura Power update does. BROKEN = the moodlet keeps the old mood value.
    //   wingcolorseed_force: trigger rolls 40 wing colours, each with a Random of the same seed, as Sims made in one clock tick do.
    //                        BROKEN = all the same.
    //   fairymenutest_force: no fairy; trigger asks EA's SetWingColor menu for its entries. BROKEN = it builds them.
    public static partial class Handlers
    {
        static readonly string[] kFafSwitch = { "aurafreewill", "soothelevel", "wingcolorseed", "fairymenutest" };
        const int kFafFirst = 54070;  // would / fixed / errors, three slots a switch
        const BindingFlags kFafAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FafAddFn(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results);

        static void RegisterForceFairyAura()
        {
            Dispatcher.Register("aurafreewill_force", delegate (Args a) { return ForceFaf(a, 0); });
            Dispatcher.Register("soothelevel_force", delegate (Args a) { return ForceFaf(a, 1); });
            Dispatcher.Register("wingcolorseed_force", delegate (Args a) { return ForceFaf(a, 2); });
            Dispatcher.Register("fairymenutest_force", delegate (Args a) { return ForceFaf(a, 3); });
        }

        static Sim sFafSim;
        static bool sFafFairy, sFafSkill, sFafBroken, sFafOk;
        static string sFafDetail;
        static int[] sFafBase;

        static object ForceFaf(Args a, int part)
        {
            RequireLive();
            string sw = kFafSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFafSim != null; FafUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 54081) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FafUndo();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable && s.Service == null
                        && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager != null
                        && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.SkillManager.GetElement(SkillNames.FairyMagic) == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot)
                    { sFafSim = s; break; }
                if (sFafSim == null) throw new McpException(sw + "_force: no NPC adult without an occult on a lot");
                if (part <= 1)
                {
                    if (!sFafSim.OccultManager.AddOccultType(OccultTypes.Fairy, false, false, false)) { sFafSim = null; throw new McpException(sw + "_force: could not make the NPC a fairy for the test"); }
                    sFafFairy = true;
                }
                r["sim"] = sFafSim.FullName;
                return r;
            }
            if (sFafSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFafBase = (int[])c.Clone();
                if (part == 0)
                {
                    BuffInstance b = FafAura(BuffNames.FairyAuraProjectingCreative);
                    FieldInfo f = typeof(BuffFairyAuraProjecting.BuffAuraInstanceBase).GetField("mAuraBroadcaster", kFafAll);
                    ReactionBroadcaster rb = f != null ? f.GetValue(b) as ReactionBroadcaster : null;
                    if (rb == null) throw new McpException("aurafreewill_force: BuffAuraInstanceBase.mAuraBroadcaster not found or empty");
                    AutonomyLevel l = rb.BroadcasterParams.AutonomyLevelToReact;
                    sFafOk = AutonomyLevel.OffForSelectableSims >= l; sFafBroken = !sFafOk;  // Sim.CanReact's test with Free Will off
                    sFafDetail = "aura asks for autonomy " + l + ", reaches the household with Free Will off " + sFafOk;
                }
                else if (part == 1)
                {
                    if (sFafSim.SkillManager.GetElement(SkillNames.FairyMagic) == null) sFafSim.SkillManager.AddElement(SkillNames.FairyMagic);
                    sFafSkill = true;
                    Skill k = sFafSim.SkillManager.GetElement(SkillNames.FairyMagic);
                    if (k == null) throw new McpException("soothelevel_force: could not add the Fairy Magic skill for the test");
                    BuffFairyAuraProjecting.BuffAuraInstanceBase b = (BuffFairyAuraProjecting.BuffAuraInstanceBase)FafAura(BuffNames.FairyAuraProjectingSoothe);
                    int before = b.mEffectValue;
                    k.ForceSkillLevelUp(k.MaxSkillLevel);
                    b.UpdateColor();
                    int want = BuffFairyAuraEffect.BuffInstanceSootheAuraEffect.MoodGain(sFafSim);
                    sFafBroken = want > before && b.mEffectValue == before; sFafOk = want > before && b.mEffectValue == want;
                    sFafDetail = "Soothe mood " + before + " at the start, " + b.mEffectValue + " after the level-up, her level gives " + want;
                }
                else if (part == 2)
                {
                    List<string> seen = new List<string>();
                    for (int i = 0; i < 40; i++)
                    {
                        Vector3 v = Genetics.GenerateRandomWingColor(new Random(1222));
                        string s = v.x + "/" + v.y + "/" + v.z;
                        if (!seen.Contains(s)) seen.Add(s);
                    }
                    sFafBroken = seen.Count == 1; sFafOk = seen.Count > 1;
                    sFafDetail = "40 rolls in one clock tick, different colours " + seen.Count;
                }
                else
                {
                    object d = OccultFairy.SetWingColor.Singleton;
                    MethodInfo m = d.GetType().GetMethod("AddInteractions", kFafAll, null, new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sim), typeof(List<InteractionObjectPair>) }, null);
                    if (m == null) throw new McpException("fairymenutest_force: SetWingColor.Definition.AddInteractions not found");
                    FafAddFn f = (FafAddFn)Delegate.CreateDelegate(typeof(FafAddFn), d, m);  // bind-ok: EA's concrete override (hooked: Invoke throws TargetException)
                    List<InteractionObjectPair> l = new List<InteractionObjectPair>();
                    f(new InteractionObjectPair(OccultFairy.SetWingColor.Singleton, sFafSim), sFafSim, sFafSim, l);
                    sFafBroken = l.Count > 0; sFafOk = l.Count == 0;
                    sFafDetail = "wing colour entries built for a Sim that is no fairy " + l.Count;
                }
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFafBase == null || sFafDetail == null) throw new McpException(sw + "_force: run op trigger first");
            int ws = kFafFirst + part * 3;
            int would = c[ws] - sFafBase[ws], fixd = c[ws + 1] - sFafBase[ws + 1], err = c[ws + 2] - sFafBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFafBroken ? "BROKEN" : fixd > 0 && would == 0 && sFafOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFafDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static BuffInstance FafAura(BuffNames aura)
        {
            sFafSim.BuffManager.AddElement(aura, Origin.None);
            BuffInstance b = sFafSim.BuffManager.GetElement(aura);
            if (b == null) throw new McpException("force: the aura was refused");
            return b;
        }

        static void FafUndo()
        {
            if (sFafSim != null && !sFafSim.HasBeenDestroyed)
            {
                if (sFafFairy) sFafSim.OccultManager.RemoveOccultType(OccultTypes.Fairy);  // ends the aura too
                if (sFafSkill) sFafSim.SkillManager.RemoveElement(SkillNames.FairyMagic);
            }
            sFafSim = null; sFafFairy = false; sFafSkill = false; sFafBroken = false; sFafOk = false; sFafDetail = null; sFafBase = null;
        }
    }
}
