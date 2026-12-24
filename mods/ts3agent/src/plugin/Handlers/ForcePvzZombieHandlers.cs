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
using Sims3.Gameplay.Interactions;
using Sims3.Store.Objects;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6704 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   pvzrepair_force:         SIMULATED: a broken Sunflower outside the world (EA's class on the scrap model; there EA's OnRepaired leaves the
    //                            store animation out); trigger repairs it with EA's ForceRepaired, as the Restoration Ritual does.
    //                            BROKEN = no happiness broadcaster. The Peashooter's half needs its store animation and is not shown.
    //   peashooterperma_force:   an NPC with the permanent zombie moodlet; trigger asks whether it may play catch with a Peashooter, which
    //                            EA forbids zombies. BROKEN = yes.
    //   voodoopermazombie_force: the same NPC bound to a voodoo doll; trigger runs the Curse's effect. BROKEN = no longer a permanent zombie.
    // undo resets the plant, unbinds the doll and takes the moodlets away.
    public static partial class Handlers
    {
        static void RegisterForcePvzZombie()
        {
            Dispatcher.Register("pvzrepair_force", delegate (Args a) { return PzfRun(a, 0); });
            Dispatcher.Register("peashooterperma_force", delegate (Args a) { return PzfRun(a, 1); });
            Dispatcher.Register("voodoopermazombie_force", delegate (Args a) { return PzfRun(a, 2); });
        }

        static readonly string[] kPzfSwitch = { "pvzrepair", "peashooterperma", "voodoopermazombie" };
        static readonly int[] kPzfWould = { 56080, 56083, 56086 };
        const BindingFlags kPzfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sPzfBase1662;
        static bool sPzfSet;
        delegate void PzfVoid();
        static PeaShooter sPzfPea;
        static PvZSunFlower sPzfSun;
        static VoodooDoll sPzfDoll;
        static Sim sPzfSim;
        static bool sPzfPassed;
        static GameObject sPzfMade;
        static InteractionInstance sPzfAct;

        static object PzfField(object o, string name)
        {
            FieldInfo f = o.GetType().GetField(name, kPzfAll);
            if (f == null) throw new McpException("force: " + o.GetType().Name + "." + name + " not found");
            return f.GetValue(o);
        }

        static InteractionInstance PzfMake(Type owner, string name, GameObject target, Sim actor)
        {
            Type t = owner.GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic);
            if (t == null) throw new McpException("force: " + owner.Name + "." + name + " not found");
            return ((InteractionDefinition)t.GetField("Singleton", kPzfAll).GetValue(null)).CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object PzfRun(Args a, int part)
        {
            RequireLive();
            string sw = kPzfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { PzfUndo(); sPzfSet = true; PzfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sPzfSet; PzfUndo(); return r; }
            if (!sPzfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 56088) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sPzfBase1662 = (int[])c.Clone(); PzfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sPzfBase1662 == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kPzfWould[part];
            int would = c[ws] - sPzfBase1662[ws], fixd = c[ws + 1] - sPzfBase1662[ws + 1], err = c[ws + 2] - sPzfBase1662[ws + 2];
            bool bug;
            string detail = PzfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Without the store packages no product makes these, but EA's script class is in the game: put it on the scrap model. Good for what the class decides, not for its animation.
        static GameObject PzfStore(string sw, Type t)
        {
            GameObject g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("scrapPile", ProductVersion.EP2, t.FullName, null) as GameObject;
            if (g != null && t.IsInstanceOfType(g)) { sPzfMade = g; return g; }
            string got = g == null ? "nothing" : g.GetType().Name;
            if (g != null) g.Destroy();
            throw new McpException(sw + "_force: no " + t.Name + " here and the game made " + got + " for its class");
        }

        static void PzfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kPzfSwitch[part];
            if (part == 0)
            {
                sPzfSun = (PvZSunFlower)PzfStore(sw, typeof(PvZSunFlower));
                if (sPzfSun.Repairable == null) sPzfSun.AddComponent<PvZSunFlower.PvZSunFlowerRepairable>(new object[] { Sims3.Gameplay.ObjectComponents.RepairableComponent.RepairableType.None, sPzfSun.RepairableTuning });
                // on a lot EA starts the store animation, which this game does not have
                if (sPzfSun.LotCurrent != null) typeof(GameObject).GetField("mLotCurrent", kPzfAll).SetValue(sPzfSun, null);
                sPzfSun.Repairable.BreakObject(null, false);
                if (!sPzfSun.Repairable.Broken || PzfField(sPzfSun, "mHappinessBroadcaster") != null) throw new McpException(sw + "_force: the Sunflower did not break");
                return;
            }
            if (part == 1)
            {
                foreach (PeaShooter p in Sims3.Gameplay.Queries.GetObjects<PeaShooter>()) if (p != null && p.InWorld && !p.InUse && p.Repairable != null) { sPzfPea = p; break; }
                if (sPzfPea == null)
                {
                    sPzfPea = (PeaShooter)PzfStore(sw, typeof(PeaShooter));
                    if (sPzfPea.Repairable == null) sPzfPea.AddComponent<PeaShooter.PeaShooterRepairable>(new object[] { Sims3.Gameplay.ObjectComponents.RepairableComponent.RepairableType.None, sPzfPea.RepairableTuning });
                }
            }
            if (part == 2)
            {
                foreach (VoodooDoll d in Sims3.Gameplay.Queries.GetObjects<VoodooDoll>()) if (d != null && !d.HasBeenDestroyed && d.BoundSimId == 0) { sPzfDoll = d; break; }
                if (sPzfDoll == null) sPzfDoll = (VoodooDoll)PzfStore(sw, typeof(VoodooDoll));
            }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.DoesSimHaveTransformationBuff() && !s.IsOutfitPending() && ForceHelp.Unfog(s)) { sPzfSim = s; break; }
            if (sPzfSim == null) throw new McpException(sw + "_force: no adult NPC without an occult on a lot");
            r["sim"] = sPzfSim.FullName;
            if (!sPzfSim.BuffManager.AddElement(BuffNames.PermaZombie, Origin.FromSpell)) throw new McpException(sw + "_force: the permanent zombie moodlet was refused");
            if (part == 2) sPzfDoll.BoundSimId = sPzfSim.SimDescription.SimDescriptionId;
        }

        static void PzfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0) { sPzfSun.Repairable.ForceRepaired(null); return; }
            if (!sPzfSim.BuffManager.HasElement(BuffNames.PermaZombie)) throw new McpException(kPzfSwitch[part] + "_force: the NPC is no permanent zombie any more");
            if (part == 1)
            {
                string no = ForceHelp.Refused(PzfMake(typeof(PeaShooter), "PlayCatch", sPzfPea, sPzfSim));
                r["refused"] = no;
                sPzfPassed = no == null;
                return;
            }
            sPzfAct = PzfMake(typeof(VoodooDoll), "Curse", sPzfDoll, sPzfSim);
            ((PzfVoid)Delegate.CreateDelegate(typeof(PzfVoid), sPzfAct, sPzfAct.GetType().GetMethod("ApplyVoodooEffect", kPzfAll)))();  // bind-ok: EA's concrete, non-generic method on an instance of its own class
        }

        static string PzfRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = PzfField(sPzfSun, "mHappinessBroadcaster") == null;
                return "SIMULATED repaired Sunflower without its happiness broadcaster " + bug;
            }
            if (part == 1) { bug = sPzfPassed; return "permanent zombie may play catch with the plant " + bug; }
            bug = !sPzfSim.BuffManager.HasElement(BuffNames.PermaZombie);
            return "curse ended the permanent zombie " + bug;
        }

        static void PzfUndo()
        {
            if (sPzfPea != null && sPzfPea.Repairable != null && sPzfPea.Repairable.Broken) sPzfPea.Repairable.ForceRepaired(null);
            if (sPzfPea != null && sPzfPea != sPzfMade) sPzfPea.SetObjectToReset();  // EA's DoReset gives the plant everything back
            if (sPzfDoll != null) sPzfDoll.BoundSimId = 0;
            if (sPzfSim != null && !sPzfSim.HasBeenDestroyed)
            {
                foreach (ulong b in new ulong[] { (ulong)BuffNames.PermaZombie, (ulong)BuffNames.Zombie, 11132721365296055996uL }) sPzfSim.BuffManager.RemoveElement(b);
                sPzfSim.InteractionQueue.CancelAllInteractions();
            }
            if (sPzfMade != null && !sPzfMade.HasBeenDestroyed) sPzfMade.Destroy();
            sPzfMade = null; sPzfPea = null; sPzfSun = null; sPzfDoll = null; sPzfSim = null; sPzfAct = null; sPzfPassed = false;
            sPzfSet = false; sPzfBase1662 = null;
        }
    }
}
