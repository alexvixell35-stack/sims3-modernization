using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // influenceunlock_force (docs/5301 forced repro): a townie reaches social group unlock levels while it is an NPC, then
    // moves into the active household through EA's Household.AddSim (which runs EA's Sim.OnBecameSelectable). Test only.
    //   {op: "setup"}    picks a human NPC (teen or older, not used before, its household keeps another member),
    //                    adds InfluenceRebel and InfluenceNerd (EA's SkillManager.AddElement) and raises them with EA's
    //                    ForceSkillLevelUp to level 6 / 2 (unlock levels 3 / 1). EA gives an instantiated NPC its Rebel
    //                    level-1 objects; they are destroyed here, the state of a townie that levelled up off-world.
    //   {op: "trigger"}  EA's ActiveHousehold.AddSim(npc), then reads the tag bag, megaphone and family console.
    //   {op: "read"}     line "influenceunlock force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "undo"}     EA's AddSim back into its old household, and the console the trigger packed into the family
    //                    inventory is destroyed: the next step must not find it (the run is not saved).
    // BROKEN = after the move-in the Sim has neither the tag bag nor the megaphone; FIXED = it has both.
    public static partial class Handlers
    {
        static void RegisterForceInfluenceUnlock() { Dispatcher.Register("influenceunlock_force", ForceInfluenceUnlock); }

        static readonly int[] kFiuSlots = { 45413, 45410, 45411, 45412, 45414 };
        static readonly string[] kFiuNames = { "would", "items", "skins", "pickers", "errors" };
        static readonly List<ulong> sFiuUsed = new List<ulong>();
        static int[] sFiuBase;
        static Sim sFiuSim;
        static Household sFiuOld;
        static string sFiuDetail;
        static int sFiuHave = -1;
        static Household sFiuFamily;                 // the family of the trigger
        static List<IVideoGameSystem> sFiuPacked;    // its packed consoles before the trigger

        static List<IVideoGameSystem> FiuConsoles(Household h)
        {
            return h == null || h.SharedFamilyInventory == null ? new List<IVideoGameSystem>() : h.SharedFamilyInventory.Inventory.FindAll<IVideoGameSystem>(false);
        }

        // Takes away the consoles that came into the family inventory since the trigger; the family's own stay.
        static int FiuTakeConsoles()
        {
            int n = 0;
            if (sFiuFamily != null && sFiuPacked != null)
                foreach (IVideoGameSystem o in FiuConsoles(sFiuFamily))
                    if (!sFiuPacked.Contains(o) && sFiuFamily.SharedFamilyInventory.Inventory.TryToRemove(o)) { o.Destroy(); n++; }
            sFiuFamily = null; sFiuPacked = null;
            return n;
        }

        static int[] FiuCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFiuSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFiuSlots[i] ? c[kFiuSlots[i]] : 0;
            return r;
        }

        static bool FiuUsable(Sim s, Household active)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.IsHuman || !s.SimDescription.TeenOrAbove
                || s.SimDescription.IsEP11Bot || s.SimDescription.IsNeverSelectable || s.Inventory == null || s.SimDescription.SkillManager == null) return false;
            Household h = s.Household;
            if (h == null || h == active || h.NumMembers < 2 || sFiuUsed.Contains(s.SimDescription.SimDescriptionId)) return false;
            if (s.SimDescription.MidlifeCrisisManager != null || s.SimDescription.LifetimeHappiness > 0) return false;  // played before: gets nothing
            if (s.TraitManager.HasElement(Sims3.Gameplay.ActorSystems.TraitNames.AvantGarde)) return false;  // the game itself gives these a bag when they become playable
            SkillManager sm = s.SimDescription.SkillManager;
            return sm.GetElement(SkillNames.InfluenceRebel) == null && sm.GetElement(SkillNames.InfluenceNerd) == null;
        }

        static int FiuUndo()
        {
            int consoles = FiuTakeConsoles();
            Sim s = sFiuSim;
            Household old = sFiuOld;
            sFiuSim = null; sFiuOld = null; sFiuDetail = null; sFiuHave = -1;
            if (s == null || s.HasBeenDestroyed || old == null || s.Household == old) return consoles;
            old.AddSim(s);
            return consoles;
        }

        static object ForceInfluenceUnlock(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sFiuSim != null; r["consolesRemoved"] = FiuUndo(); r["undone"] = had; return r; }
            Household active = Household.ActiveHousehold;
            if (op == "setup")
            {
                FiuUndo();
                if (active == null) throw new McpException("influenceunlock_force: no active household");
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (FiuUsable(s, active)) { pick = s; break; }
                if (pick == null) throw new McpException("influenceunlock_force: needs an instantiated human NPC (teen or older) whose household keeps another member, with no influence skill");
                SkillManager sm = pick.SimDescription.SkillManager;
                Skill rebel = sm.AddElement(SkillNames.InfluenceRebel), nerd = sm.AddElement(SkillNames.InfluenceNerd);
                if (rebel == null || nerd == null) throw new McpException("influenceunlock_force: EA's AddElement gave no influence skill (University Life missing?)");
                rebel.ForceSkillLevelUp(6);
                nerd.ForceSkillLevelUp(2);
                int destroyed = 0;
                for (int i = 0; i < 4; i++)
                {
                    IGameObject o = (IGameObject)pick.Inventory.Find<ITagBag>() ?? pick.Inventory.Find<IMegaphone>();
                    if (o == null) break;
                    pick.Inventory.TryToRemove(o);
                    o.Destroy();
                    destroyed++;
                }
                sFiuUsed.Add(pick.SimDescription.SimDescriptionId);
                sFiuSim = pick; sFiuOld = pick.Household;
                sFiuBase = FiuCounters();
                r["sim"] = pick.FullName; r["rebelUnlock"] = ((InfluenceSkill)rebel).CurrentUnlockLevel; r["nerdUnlock"] = ((InfluenceSkill)nerd).CurrentUnlockLevel;
                r["objectsRemoved"] = destroyed;
                return r;
            }
            if (sFiuSim == null || sFiuBase == null) throw new McpException("influenceunlock_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sFiuSim;
                if (s.HasBeenDestroyed || active == null) throw new McpException("influenceunlock_force: the Sim or the active household is gone");
                sFiuFamily = active; sFiuPacked = FiuConsoles(active);
                active.AddSim(s);
                bool bag = s.Inventory.Find<ITagBag>() != null, mega = s.Inventory.Find<IMegaphone>() != null;
                bool console = active.SharedFamilyInventory != null && active.SharedFamilyInventory.Inventory.Find<IVideoGameSystem>() != null;
                sFiuHave = (bag ? 1 : 0) + (mega ? 1 : 0);
                sFiuDetail = "selectable after AddSim: " + s.IsSelectable + "; tag bag: " + bag + ", megaphone: " + mega + ", family console: " + console;
                r["detail"] = sFiuDetail;
                return r;
            }
            if (op != "read") throw new McpException("influenceunlock_force: op setup|trigger|read|undo");
            bool? on = ModOn("influenceunlock");
            int[] now = FiuCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFiuBase[i];
                r[kFiuNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFiuNames[i] + " " + kFiuSlots[i] + " +" + dv;
            }
            bool sel = sFiuSim != null && sFiuSim.IsSelectable;
            string verdict = sFiuDetail == null || !sel ? "NOBUG" : sFiuHave == 0 ? "BROKEN" : sFiuHave == 2 ? "FIXED" : "NOBUG";
            r["line"] = "influenceunlock force (switch " + (on == true ? "on" : "off") + "): " + sFiuSim.FullName + "; " + (sFiuDetail ?? "not triggered") + "; " + deltas
                + "; verdict: " + verdict;
            return r;
        }
    }
}
