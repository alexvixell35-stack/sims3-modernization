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
            Dispatcher.Register("mermaidagedowntail_force", delegate (Args a) { return SofRun(a, 0); });
            Dispatcher.Register("mermaidtailfresh_force", delegate (Args a) { return SofRun(a, 1); });
            Dispatcher.Register("diveoutfitfresh_force", delegate (Args a) { return SofRun(a, 2); });
            Dispatcher.Register("mermaidcolorcap_force", delegate (Args a) { return SofRun(a, 3); });
        }

        static readonly string[] kSofSwitch = { "mermaidagedowntail", "mermaidtailfresh", "diveoutfitfresh", "mermaidcolorcap" };
        static readonly int[] kSofWould = { 59020, 59023, 59026, 59029 };
        const BindingFlags kSofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSofBase;
        static bool sSofSet;
        // An adult NPC on a lot without an occult; made a mermaid for the test (as a reward, so EA rolls no Evil trait; no outfits are made).
        static Sim SofPick(bool mermaid, Dictionary<string, object> r)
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

        static void SofDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.Mermaid)) s.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
        }

        delegate void SofAfterCas(SimDescription d);
        static Sim sSofSim;
        static bool sSofBug;
        static string sSofWhat;

        static void SofCas(SimDescription d)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                System.Reflection.MethodInfo m = t != null ? t.GetMethod("SoAfterCas", kSofAll) : null;
                if (m != null) { ((SofAfterCas)Delegate.CreateDelegate(typeof(SofAfterCas), m))(d); return; }  // bind-ok: ts3fixes' public static method
            }
            throw new McpException("Ts3Fixes.Fixes.SoAfterCas not found (an older ts3fixes package)");
        }

        static object SofRun(Args a, int part)
        {
            RequireLive();
            string sw = kSofSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { SofUndo(); sSofSet = true; SofSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sSofSet; SofUndo(); return r; }
            if (!sSofSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 59031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sSofBase = (int[])c.Clone(); SofTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSofBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kSofWould[part];
            int would = c[ws] - sSofBase[ws], fixd = c[ws + 1] - sSofBase[ws + 1], err = c[ws + 2] - sSofBase[ws + 2];
            bool bug;
            string detail = SofRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void SofSetup(int part, Dictionary<string, object> r)
        {
            sSofSim = SofPick(part != 2, r);
            SimDescription d = sSofSim.SimDescription;
            if (sSofSim.CurrentOutfitCategory == OutfitCategories.Special) throw new McpException("the NPC wears a special outfit now");
            if (part == 1) d.AddSpecialOutfit(d.GetOutfit(OutfitCategories.Everyday, 0), "MermaidTail");
            if (part == 2) { d.RemoveSpecialOutfit("SnorkelOutfit"); d.AddSpecialOutfit(d.GetOutfit(OutfitCategories.Everyday, 0), "SnorkelOutfit"); }
        }

        static void SofTrigger(int part, Dictionary<string, object> r)
        {
            SimDescription d = sSofSim.SimDescription;
            if (part == 0)
            {
                OccultMermaid.PutOnTailWithoutSpin(sSofSim);
                sSofBug = !d.HasSpecialOutfit("MermaidTail");
                sSofWhat = "mermaid without a tail outfit after EA's put-on " + sSofBug;
            }
            else if (part == 1)
            {
                SofCas(d);
                sSofBug = d.GetSpecialOutfit("MermaidTail").Key == d.GetOutfit(OutfitCategories.Everyday, 0).Key;
                sSofWhat = "old tail outfit kept after a makeover " + sSofBug;
            }
            else if (part == 2)
            {
                SofCas(d);
                sSofBug = d.HasSpecialOutfit("SnorkelOutfit");
                sSofWhat = "old snorkel outfit kept after a makeover " + sSofBug;
            }
            else
            {
                SimOutfit legs = OccultMermaid.CreateColoredScalesOutfit(d, d.Age, d.Gender);
                if (legs == null || !legs.IsValid) throw new McpException("mermaidcolorcap_force: no scales outfit");
                Color[] six = new Color[6];
                for (int i = 0; i < six.Length; i++) six[i] = new Color(40 * i, 120, 200, 255);
                sSofBug = false;
                try { OccultMermaid.UpdateOutfitColors(d, legs, BodyTypes.Socks, six); }
                catch (IndexOutOfRangeException) { sSofBug = true; }
                sSofWhat = "colouring with six colours stopped with an error " + sSofBug;
            }
        }

        static string SofRead(int part, out bool bug)
        {
            bug = sSofBug;
            return sSofWhat;
        }

        static void SofUndo()
        {
            if (sSofSim != null && !sSofSim.HasBeenDestroyed)
            {
                OccultMermaid.TakeOffTailWithoutSpin(sSofSim);
                sSofSim.SimDescription.RemoveSpecialOutfit("SnorkelOutfit");
                SofDrop(sSofSim);
                sSofSim.SimDescription.RemoveSpecialOutfit("MermaidTail");
            }
            sSofSim = null; sSofBug = false; sSofWhat = null;
            sSofSet = false; sSofBase = null;
        }
    }
}
