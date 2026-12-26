using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // springdancemail_force (repro springdancemail-force, docs/2064): SpringDanceFloor.CheckForDanceWinners mails the queen's sculpture,
    // then FestivalTicket.GrantFestivalTickets fails on a full inventory; EA's else-branch TryToAdd's the mailed sculpture to the same
    // full inventory, fails and Destroy()s it (no sculpture, no kWinSpringFestival).
    //   {op: "setup"}   picks a selectable female Sim of the active household whose home lot has a mailbox; takes a SpringDanceFloor in
    //                   the world (else a script-only instance) and gives it a dancer list with only that Sim at 10000 hours danced
    //                   (EA's pick chance kBaseChanceToBePicked + hours * kBonusPerHourDancing is then far above 100); the floor's own
    //                   list is kept aside. Makes the Sim's inventory full (mMaxInventoryCapacity = items stored; an empty one first gets one
    //                   FestivalTicket; both put back by "undo").
    //                   Remembers the Dancing skill state and the mailbox's sculpture count.
    //   {op: "trigger"} EA's own CheckForDanceWinners (the queen branch runs for that Sim: AddMail, then the grant fails).
    //   {op: "read"}    line "springdancemail force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the trigger's counter deltas.
    //                   BROKEN = no new sculpture in the mailbox and the would counter rose; FIXED = one new sculpture in the mailbox
    //                   and the fixed counter rose. Then undoes the setup (inventory size, dancer list, skill flag, sculpture).
    //   {op: "undo"}    the same undo.
    public static partial class Handlers
    {
        static void RegisterForceSpringDanceMail() { Dispatcher.Register("springdancemail_force", ForceSpringDanceMail); }

        static Sim sSdmSim;
        static SpringDanceFloor sSdmFloor;
        static object sSdmOldDancers;
        static Sims3.Gameplay.Core.Mailbox sSdmBox;
        static int sSdmOldCap = -1, sSdmMail0, sSdmMail1 = -1;
        static bool sSdmHadSkill, sSdmOldKq;
        static GameObject sSdmFiller;
        static int[] sSdmBase, sSdmAfter;
        const int kSdmWould = 24000, kSdmNpc = 24001, kSdmHh = 24002, kSdmErr = 24003;
        // EA's private hooked CheckForDanceWinners called like the game calls it, so the swapped hook runs
        delegate void SdmVoidFn();
        static readonly FieldInfo sSdmDancers = typeof(SpringDanceFloor).GetField("SimDancers", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static int[] SdmCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSdmErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int SdmMailCount() { return sSdmBox == null || sSdmBox.Inventory == null ? -1 : sSdmBox.Inventory.AmountIn<Sculpture>(); }

        static object ForceSpringDanceMail(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SdmUndo();
                if (sSdmDancers == null) throw new McpException("springdancemail_force: SpringDanceFloor.SimDancers not found");
                Sim pick = null; Sims3.Gameplay.Core.Mailbox box = null;
                if (Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.AllActors)
                    {
                        if (s == null || s.HasBeenDestroyed || !s.IsSelectable || !s.IsFemale || !s.SimDescription.IsHuman || s.Inventory == null || s.SkillManager == null) continue;
                        Sims3.Gameplay.Core.Mailbox m = s.LotHome == null ? null : Sims3.Gameplay.Core.Mailbox.GetMailboxOnLot(s.LotHome);
                        if (m == null) continue;
                        pick = s; box = m; break;
                    }
                if (pick == null) throw new McpException("springdancemail_force: no selectable female human Sim of the active household with a mailbox on her home lot");
                SpringDanceFloor[] floors = Sims3.Gameplay.Queries.GetObjects<SpringDanceFloor>();
                SpringDanceFloor floor = floors.Length > 0 ? floors[0] : (SpringDanceFloor)Activator.CreateInstance(typeof(SpringDanceFloor), true);
                object list = Activator.CreateInstance(sSdmDancers.FieldType);
                MethodInfo add = sSdmDancers.FieldType.GetMethod("Add", new Type[] { typeof(Sim), typeof(float) });
                if (add == null) throw new McpException("springdancemail_force: SimDancers.Add(Sim, float) not found");
                add.Invoke(list, new object[] { pick, 600000f });
                sSdmFloor = floor; sSdmOldDancers = sSdmDancers.GetValue(floor); sSdmDancers.SetValue(floor, list);
                sSdmSim = pick; sSdmBox = box;
                DancingSkill ds = pick.SkillManager.GetElement(SkillNames.Dancing) as DancingSkill;
                sSdmHadSkill = ds != null; sSdmOldKq = ds != null && ds.IsSpringDanceKingQueen;
                if (pick.Inventory.NumItemsStored == 0)
                {   // capacity 0 means unlimited: carry one festival ticket (removed by undo) so the inventory can be made full
                    sSdmFiller = GlobalFunctions.CreateObjectOutOfWorld("FestivalTicket", ProductVersion.EP8) as GameObject;
                    if (sSdmFiller == null || !pick.Inventory.TryToAdd(sSdmFiller)) throw new McpException("springdancemail_force: the Sim's inventory is empty and a filler ticket could not be added");
                }
                sSdmOldCap = pick.Inventory.mMaxInventoryCapacity;
                pick.Inventory.mMaxInventoryCapacity = pick.Inventory.NumItemsStored;
                sSdmMail0 = SdmMailCount(); sSdmMail1 = -1;
                sSdmBase = (int[])SdmCounters().Clone();
                sSdmAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["floor_in_world"] = floors.Length > 0; r["mail_sculptures"] = sSdmMail0; r["items"] = pick.Inventory.NumItemsStored;
                return r;
            }
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["undone"] = SdmUndo(); return u; }
            if (sSdmSim == null || sSdmBase == null) throw new McpException("springdancemail_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo check = typeof(SpringDanceFloor).GetMethod("CheckForDanceWinners", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (check == null) throw new McpException("springdancemail_force: CheckForDanceWinners not found");
                sSdmBase = (int[])SdmCounters().Clone(); // deltas of this one synchronous call only
                SdmVoidFn checkFn = (SdmVoidFn)Delegate.CreateDelegate(typeof(SdmVoidFn), sSdmFloor, check);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                try { checkFn(); }
                catch (Exception e) { throw new McpException("springdancemail_force: CheckForDanceWinners threw " + e.GetType().Name + ": " + e.Message); }  // a delegate call throws the inner exception unwrapped
                sSdmAfter = (int[])SdmCounters().Clone();
                sSdmMail1 = SdmMailCount();
                Dictionary<string, object> t = Util.Obj();
                t["mail_sculptures"] = sSdmMail1;
                return t;
            }
            if (op != "read") throw new McpException("springdancemail_force: op setup|trigger|read|undo");
            if (sSdmAfter == null) throw new McpException("springdancemail_force: run op trigger before read");
            int[] c = sSdmAfter;
            int would = c[kSdmWould] - sSdmBase[kSdmWould], npc = c[kSdmNpc] - sSdmBase[kSdmNpc], hh = c[kSdmHh] - sSdmBase[kSdmHh], err = c[kSdmErr] - sSdmBase[kSdmErr];
            int added = sSdmMail1 - sSdmMail0;
            bool? on = ModOn("springdancemail");
            string verdict = err > 0 ? "NOBUG" : added == 0 && would > 0 && npc + hh == 0 ? "BROKEN" : added == 1 && npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "springdancemail force (switch " + (on == true ? "on" : "off") + "): " + sSdmSim.FullName + " queen with a full inventory, mailbox sculptures "
                + sSdmMail0 + " -> " + sSdmMail1 + "; would " + would + ", fixed " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_24000"] = would; res["fixed_npc_24001"] = npc; res["fixed_hh_24002"] = hh; res["errors_24003"] = err;
            SdmUndo();
            return res;
        }

        static bool SdmUndo()
        {
            bool any = false;
            if (sSdmFloor != null && sSdmDancers != null) { sSdmDancers.SetValue(sSdmFloor, sSdmOldDancers); any = true; }
            sSdmFloor = null; sSdmOldDancers = null;
            if (sSdmSim != null && !sSdmSim.HasBeenDestroyed)
            {
                if (sSdmOldCap >= 0 && sSdmSim.Inventory != null) sSdmSim.Inventory.mMaxInventoryCapacity = sSdmOldCap;
                if (sSdmFiller != null && sSdmSim.Inventory != null) sSdmSim.Inventory.TryToRemove(sSdmFiller);
                if (sSdmSim.SkillManager != null)
                {
                    DancingSkill ds = sSdmSim.SkillManager.GetElement(SkillNames.Dancing) as DancingSkill;
                    if (ds != null && !sSdmHadSkill) sSdmSim.SkillManager.RemoveElement(SkillNames.Dancing);
                    else if (ds != null) ds.IsSpringDanceKingQueen = sSdmOldKq;
                }
                any = true;
            }
            if (sSdmBox != null && sSdmBox.Inventory != null && sSdmMail1 > sSdmMail0)
            {
                List<Sculpture> l = sSdmBox.Inventory.FindAll<Sculpture>(false);
                for (int i = l.Count - 1, n = sSdmMail1 - sSdmMail0; i >= 0 && n > 0; i--, n--)
                {
                    sSdmBox.Inventory.TryToRemove(l[i]);
                    l[i].Destroy();
                }
            }
            if (sSdmFiller != null && !sSdmFiller.HasBeenDestroyed) sSdmFiller.Destroy();
            sSdmSim = null; sSdmBox = null; sSdmFiller = null; sSdmOldCap = -1; sSdmMail1 = -1;
            return any;
        }
    }
}
