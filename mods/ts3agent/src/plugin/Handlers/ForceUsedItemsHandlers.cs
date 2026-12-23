using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6500 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   fairydustdestroy_force: a household Sim gets a fairy dust jar; trigger queues EA's Use on Self. BROKEN = the used jar still
    //                           exists outside every inventory; FIXED = it is gone.
    //   fairydustcheck_force:   an NPC given a Pregnancy object for the test (Flight of Felicity refuses pregnant Sims); trigger
    //                           calls EA's Use on Self test. BROKEN = it passes.
    //   useditemleak_force:     a household Sim gets the scrap a metal sculpture costs and a Sculpting Station (the repro buys it);
    //                           trigger queues EA's CreateSculpture, op end cancels it once the scrap was used.
    //                           BROKEN = the used scrap still exists outside every inventory.
    // undo destroys the test's objects and takes back every field and moodlet it set.
    public static partial class Handlers
    {
        static readonly string[] kUifSwitch = { "fairydustdestroy", "fairydustcheck", "useditemleak" };
        const int kUifFirst = 54000;  // would / fixed / errors, three slots a switch
        const BindingFlags kUifAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool UifTestFn(Sim a, FairyDust target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static void RegisterForceUsedItems()
        {
            Dispatcher.Register("fairydustdestroy_force", delegate (Args a) { return ForceUif(a, 0); });
            Dispatcher.Register("fairydustcheck_force", delegate (Args a) { return ForceUif(a, 1); });
            Dispatcher.Register("useditemleak_force", delegate (Args a) { return ForceUif(a, 2); });
        }

        static Sim sUifSim;
        static bool sUifPreg, sUifFelicity, sUifPass;
        static readonly List<GameObject> sUifItems = new List<GameObject>();
        static SculptingStation sUifStation;
        static int[] sUifBase;

        static Sim UifPick(bool household)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable == household
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null && s.Inventory != null
                    && s.OccultManager != null && !s.OccultManager.DisallowClothesChange() && !s.IsEP11Bot && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff()
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) return s;
            return null;
        }

        static object UifStatic(Type t, string field)
        {
            FieldInfo f = t != null ? t.GetField(field, kUifAll) : null;
            if (f == null) throw new McpException("force: not found: " + (t != null ? t.Name : "type") + "." + field);
            return f.GetValue(null);
        }

        static object ForceUif(Args a, int part)
        {
            RequireLive();
            string sw = kUifSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sUifSim != null; UifUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 54008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                UifUndo();
                Sim s = UifPick(part != 1);
                if (s == null) throw new McpException(sw + "_force: no " + (part != 1 ? "household" : "NPC") + " adult that can change clothes on a lot");
                sUifSim = s;
                if (part == 1) { s.SimDescription.Pregnancy = new Pregnancy(); sUifPreg = true; }  // never started: no alarms, no outfits
                else
                {
                    s.InteractionQueue.CancelAllInteractions();
                    int n = 1;
                    if (part == 2)
                    {
                        foreach (SculptingStation st in Sims3.Gameplay.Queries.GetObjects<SculptingStation>())
                            if (st != null && st.InWorld && !st.InUse && st.LotCurrent == s.LotCurrent) { sUifStation = st; break; }
                        if (sUifStation == null) { UifUndo(); throw new McpException("useditemleak_force: no free Sculpting Station on the Sim's lot (the repro's buy_object step buys one)"); }
                        if (!ForceHelp.Unfog(sUifStation) || !ForceHelp.Unfog(s)) { UifUndo(); throw new McpException("useditemleak_force: the Sim or the station is in an unexplored room and there is no free spot outside it"); }
                        n = (int)SculptingSkill.sMaterialData[SculptureComponent.SculptureMaterial.Metal].Cost;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        // a jar on the scrap model: only the script class matters here
                        GameObject g = (part == 0 ? GlobalFunctions.CreateObjectOutOfWorld("scrapPile", ProductVersion.EP2, typeof(FairyDust).FullName, null)
                            : GlobalFunctions.CreateObjectOutOfWorld("scrapPile", ProductVersion.EP2, null, new ScrapInitParameters(1))) as GameObject;
                        bool right = part == 0 ? g is FairyDust : g is Scrap;
                        if (g != null) sUifItems.Add(g);
                        if (!right || !s.Inventory.TryToAdd(g)) { UifUndo(); throw new McpException(sw + "_force: could not create the test item in the Sim's inventory"); }
                    }
                    if (part == 0) { sUifFelicity = true; s.BuffManager.RemoveElement(BuffNames.FlightOfFelicity); }
                }
                r["sim"] = s.FullName; r["items"] = sUifItems.Count;
                return r;
            }
            if (sUifSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sUifBase = (int[])c.Clone();
                InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                if (part == 0)
                {
                    InteractionDefinition d = UifStatic(typeof(FairyDust).GetNestedType("FairyDustUseOnSelf", kUifAll), "Singleton") as InteractionDefinition;
                    r["queued"] = sUifSim.InteractionQueue.AddNext(d.CreateInstance(sUifItems[0], sUifSim, p, false, true));
                }
                else if (part == 1)
                {
                    object d = UifStatic(typeof(FairyDust).GetNestedType("FairyDustUseOnSelf", kUifAll), "Singleton");
                    MethodInfo m = d.GetType().GetMethod("Test", kUifAll, null, new Type[] { typeof(Sim), typeof(FairyDust), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                    if (m == null) throw new McpException("fairydustcheck_force: Definition.Test not found");
                    UifTestFn f = (UifTestFn)Delegate.CreateDelegate(typeof(UifTestFn), d, m);  // bind-ok: EA's concrete Test override (hooked: Invoke throws TargetException)
                    GreyedOutTooltipCallback tip = null;
                    sUifPass = f(sUifSim, null, false, ref tip);
                }
                else
                {
                    SculptingSkill.SkillSculptureData data = null;
                    foreach (SculptingSkill.SkillSculptureData x in SculptingSkill.AllSculptureData)
                        if (((int)x.MaterialsAllowed & (int)SculptureComponent.SculptureMaterial.Metal) != 0) { data = x; break; }
                    object single = UifStatic(typeof(SculptingStation).GetNestedType("CreateSculpture", kUifAll), "Singleton");
                    MethodInfo create = single.GetType().GetMethod("Create", kUifAll);
                    if (data == null || create == null) throw new McpException("useditemleak_force: no metal sculpture data or Definition.Create not found");
                    InteractionDefinition d = create.Invoke(single, new object[] { "", data, SculptureComponent.SculptureMaterial.Metal, new string[0] }) as InteractionDefinition;
                    ForceHelp.Push(sw, sUifSim, d.CreateInstance(sUifStation, sUifSim, p, false, true));
                    r["queued"] = true;
                }
                return r;
            }
            if (sUifBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "end")
            {
                if (part != 2) throw new McpException(sw + "_force: op end is for useditemleak_force");
                int left = 0;
                foreach (GameObject g in sUifItems) if (!g.HasBeenDestroyed && g.InInventory) left++;
                r["ready"] = left == 0;  // EA took the scrap: the sculpture has begun
                r["left"] = left;
                sUifSim.InteractionQueue.CancelAllInteractions();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|end|read|undo");
            int lost = 0, gone = 0;
            foreach (GameObject g in sUifItems)
                if (g.HasBeenDestroyed) gone++;
                else if (!g.InInventory && !g.InWorld) lost++;
            bool broken = part == 1 ? sUifPass : lost > 0, ok = part == 1 ? !sUifPass : lost == 0 && gone == sUifItems.Count;
            int ws = kUifFirst + part * 3;
            int would = c[ws] - sUifBase[ws], fixd = c[ws + 1] - sUifBase[ws + 1], err = c[ws + 2] - sUifBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + (part == 1 ? "Use on Self passes for a Sim the moodlet refuses " + sUifPass
                : "items used " + sUifItems.Count + ", left outside every inventory " + lost + ", destroyed " + gone) + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void UifUndo()
        {
            if (sUifSim != null && !sUifSim.HasBeenDestroyed)
            {
                if (sUifPreg) sUifSim.SimDescription.Pregnancy = null;
                else sUifSim.InteractionQueue.CancelAllInteractions();
                if (sUifFelicity) sUifSim.BuffManager.RemoveElement(BuffNames.FlightOfFelicity);
            }
            foreach (GameObject g in sUifItems) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            if (sUifStation != null && !sUifStation.HasBeenDestroyed)
            {
                // the half-made sculpture: the next arm needs an empty station (EA's test looks at slot 0, run r22-rt3a)
                foreach (Slot slot in new Slot[] { Slot.ContainmentSlot_0, Slot.ContainmentSlot_1 })
                {
                    GameObject sc = sUifStation.GetContainedObject(slot) as GameObject;
                    if (sc != null) { sc.UnParent(); sc.Destroy(); }
                }
            }
            sUifItems.Clear();
            sUifSim = null; sUifPreg = false; sUifFelicity = false; sUifPass = false; sUifStation = null; sUifBase = null;
        }
    }
}
