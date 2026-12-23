using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.UI.Hud;
using Sims3.SimIFace.CAS;
using Sims3.Metadata;

namespace Ts3Agent
{
    // Forced repros for docs/7001 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   mermaidagedowntail_force: an NPC mermaid without a tail outfit, as after growing younger; trigger is EA's PutOnTailWithoutSpin.
    //                             BROKEN = still no tail.
    //   mermaidtailfresh_force:   an NPC mermaid whose stored tail outfit is an old copy (her everyday outfit stands in for it); trigger is
    //                             the step that follows EA's CASLogic.SaveSimToWorld. BROKEN = the old copy is still there.
    //   diveoutfitfresh_force:    the same with a stored snorkel outfit on an NPC. BROKEN = still stored.
    //   mermaidcolorcap_force:    trigger is EA's UpdateOutfitColors with six colours. BROKEN = it throws.
    // undo takes the outfits off and turns the NPC human again. CAS itself cannot be opened by a test step; its hook has its own live check.
    public static partial class Handlers
    {
        static void RegisterForceSpecialOutfits()
        {
            Dispatcher.Register("mermaidagedowntail_force", delegate (Args a) { return SofqRun(a, 0); });
            Dispatcher.Register("mermaidtailfresh_force", delegate (Args a) { return SofqRun(a, 1); });
            Dispatcher.Register("diveoutfitfresh_force", delegate (Args a) { return SofqRun(a, 2); });
            Dispatcher.Register("mermaidcolorcap_force", delegate (Args a) { return SofqRun(a, 3); });
        }

        static readonly string[] kSofqSwitch = { "mermaidagedowntail", "mermaidtailfresh", "diveoutfitfresh", "mermaidcolorcap" };
        static readonly int[] kSofqWould = { 59020, 59023, 59026, 59029 };
        const BindingFlags kSofqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSofqBase;
        static bool sSofqSet;
        // An adult NPC on a lot without an occult; made a mermaid for the test (as a reward, so EA rolls no Evil trait; no outfits are made).
        static Sim SofqPick(bool mermaid, Dictionary<string, object> r)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && !s.SimDescription.TraitManager.HasElement(TraitNames.BotFan) && !s.SimDescription.IsAlien && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutfitPending() && !s.IsSleeping
                    && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (mermaid && !s.OccultManager.AddOccultType(OccultTypes.Mermaid, false, true, false)) continue;
                    r["sim"] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC without an occult on a lot (or Island Paradise is not installed)");
        }

        static void SofqDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.Mermaid)) s.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
        }

        delegate void SofqAfterCas(SimDescription d);
        static Sim sSofqSim;
        static bool sSofqBug;
        static string sSofqWhat;

        static void SofqCas(SimDescription d)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                System.Reflection.MethodInfo m = t != null ? t.GetMethod("SoAfterCas", kSofqAll) : null;
                if (m != null) { ((SofqAfterCas)Delegate.CreateDelegate(typeof(SofqAfterCas), m))(d); return; }  // bind-ok: ts3fixes' public static method
            }
            throw new McpException("Ts3Fixes.Fixes.SoAfterCas not found (an older ts3fixes package)");
        }

        static object SofqRun(Args a, int part)
        {
            RequireLive();
            string sw = kSofqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { SofqUndo(); sSofqSet = true; SofqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sSofqSet; SofqUndo(); return r; }
            if (!sSofqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 59031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sSofqBase = (int[])c.Clone(); SofqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSofqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kSofqWould[part];
            int would = c[ws] - sSofqBase[ws], fixd = c[ws + 1] - sSofqBase[ws + 1], err = c[ws + 2] - sSofqBase[ws + 2];
            bool bug;
            string detail = SofqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SofqSetup(int part, Dictionary<string, object> r)
        {
            sSofqSim = SofqPick(part != 2, r);
            SimDescription d = sSofqSim.SimDescription;
            if (sSofqSim.CurrentOutfitCategory == OutfitCategories.Special) throw new McpException("the NPC wears a special outfit now");
            if (part == 1) d.AddSpecialOutfit(d.GetOutfit(OutfitCategories.Everyday, 0), "MermaidTail");
            if (part == 2) { d.RemoveSpecialOutfit("SnorkelOutfit"); d.AddSpecialOutfit(d.GetOutfit(OutfitCategories.Everyday, 0), "SnorkelOutfit"); }
        }

        static void SofqTrigger(int part, Dictionary<string, object> r)
        {
            SimDescription d = sSofqSim.SimDescription;
            if (part == 0)
            {
                OccultMermaid.PutOnTailWithoutSpin(sSofqSim);
                sSofqBug = !d.HasSpecialOutfit("MermaidTail");
                sSofqWhat = "mermaid without a tail outfit after EA's put-on " + sSofqBug;
            }
            else if (part == 1)
            {
                SofqCas(d);
                sSofqBug = d.GetSpecialOutfit("MermaidTail").Key == d.GetOutfit(OutfitCategories.Everyday, 0).Key;
                sSofqWhat = "old tail outfit kept after a makeover " + sSofqBug;
            }
            else if (part == 2)
            {
                SofqCas(d);
                sSofqBug = d.HasSpecialOutfit("SnorkelOutfit");
                sSofqWhat = "old snorkel outfit kept after a makeover " + sSofqBug;
            }
            else
            {
                SimOutfit legs = OccultMermaid.CreateColoredScalesOutfit(d, d.Age, d.Gender);
                if (legs == null || !legs.IsValid) throw new McpException("mermaidcolorcap_force: no scales outfit");
                Color[] six = new Color[6];
                for (int i = 0; i < six.Length; i++) six[i] = new Color(40 * i, 120, 200, 255);
                sSofqBug = false;
                try { OccultMermaid.UpdateOutfitColors(d, legs, BodyTypes.Socks, six); }
                catch (IndexOutOfRangeException) { sSofqBug = true; }
                sSofqWhat = "colouring with six colours stopped with an error " + sSofqBug;
            }
        }

        static string SofqRead(int part, out bool bug)
        {
            bug = sSofqBug;
            return sSofqWhat;
        }

        static void SofqUndo()
        {
            if (sSofqSim != null && !sSofqSim.HasBeenDestroyed)
            {
                OccultMermaid.TakeOffTailWithoutSpin(sSofqSim);
                sSofqSim.SimDescription.RemoveSpecialOutfit("SnorkelOutfit");
                SofqDrop(sSofqSim);
                sSofqSim.SimDescription.RemoveSpecialOutfit("MermaidTail");
            }
            sSofqSim = null; sSofqBug = false; sSofqWhat = null;
            sSofqSet = false; sSofqBase = null;
        }
    }
}
