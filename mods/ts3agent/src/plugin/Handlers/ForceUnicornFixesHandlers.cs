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
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/7401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Every step makes a unicorn with EA's own creator and puts it into the household of an NPC without pets (Pets needed).
    //   unicornhomelot_force:   trigger asks EA whether the NPC dislikes a pet of the household; they have no relationship, as an NPC roommate who moved in. BROKEN = yes.
    //   unicornadoptstay_force: trigger gives the unicorn, now a household member, EA's 5 AM leave interaction. BROKEN = the unicorn is destroyed.
    //   unicornwildgone_force:  trigger is EA's return to the wild. BROKEN = the description is still valid.
    // undo takes the unicorn away again.
    public static partial class Handlers
    {
        static void RegisterForceUnicornFixes()
        {
            Dispatcher.Register("unicornhomelot_force", delegate (Args a) { return UfxRun(a, 0); });
            Dispatcher.Register("unicornadoptstay_force", delegate (Args a) { return UfxRun(a, 1); });
            Dispatcher.Register("unicornwildgone_force", delegate (Args a) { return UfxRun(a, 2); });
        }

        static readonly string[] kUfxSwitch = { "unicornhomelot", "unicornadoptstay", "unicornwildgone" };
        static readonly int[] kUfxWould = { 63040, 63043, 63046 };
        const BindingFlags kUfxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sUfxBase;
        static bool sUfxSet;
        // An adult human NPC on a lot, without an occult and without pets.
        static Sim UfxPick(Dictionary<string, object> r)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsAlien && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutfitPending() && !s.IsSleeping
                    && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.LotHome != null && s.Household.Pets.Count == 0)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    r["sim"] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC with a home and without pets on a lot");
        }


        delegate bool UfxAsk(Sim s);
        static Sim sUfxSim, sUfxUni;
        static SimDescription sUfxDesc;
        static bool sUfxBug;

        static object UfxRun(Args a, int part)
        {
            RequireLive();
            string sw = kUfxSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { UfxUndo(); sUfxSet = true; UfxSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sUfxSet; UfxUndo(); return r; }
            if (!sUfxSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 63048) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sUfxBase = (int[])c.Clone(); UfxTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sUfxBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kUfxWould[part];
            int would = c[ws] - sUfxBase[ws], fixd = c[ws + 1] - sUfxBase[ws + 1], err = c[ws + 2] - sUfxBase[ws + 2];
            bool bug;
            string detail = UfxRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void UfxSetup(int part, Dictionary<string, object> r)
        {
            sUfxSim = UfxPick(r);
            SimDescription d = new UnicornCreator().CreatePet();
            if (d == null || !d.IsUnicorn) throw new McpException("EA made no unicorn (Pets not installed?)");
            sUfxDesc = d;
            if (d.Household != null) d.Household.Remove(d);
            sUfxSim.Household.Add(d);
            sUfxUni = d.Instantiate(sUfxSim.Position);
            if (sUfxUni == null) throw new McpException("the unicorn was not placed");
            Vector3 pos = sUfxUni.Position, fwd = sUfxUni.ForwardVector;
            GlobalFunctions.FindGoodLocationNearby(sUfxUni, ref pos, ref fwd);
            sUfxUni.SetPosition(pos);
            sUfxUni.SetForward(fwd);
            sUfxUni.Autonomy.IncrementAutonomyDisabled();
        }

        static void UfxTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                // Household.Add makes every member an acquaintance of the newcomer (12-22 load: "the two have met already"), except an NPC
                // roommate who moves in: EA leaves his pets-of-the-house relationships out. That state is made here.
                Relationship met = Relationship.Get(sUfxSim, sUfxUni, false);
                if (met != null) Relationship.RemoveRelationship(met);
                if (Relationship.Get(sUfxSim, sUfxUni, false) != null) throw new McpException("unicornhomelot_force: EA kept the relationship");
                sUfxBug = ((UfxAsk)Delegate.CreateDelegate(typeof(UfxAsk), typeof(UnicornPool).GetMethod("HasNegativeLTRWithOnePet", kUfxAll)))(sUfxSim);  // bind-ok: EA's concrete static method
            }
            else if (part == 1)
            {
                sUfxUni.InteractionQueue.CancelAllInteractions();
                sUfxUni.InteractionQueue.AddNext(OccultUnicorn.UnicornDespawn.Singleton.CreateInstance(sUfxUni, sUfxUni, new InteractionPriority(InteractionPriorityLevel.High), false, false));
            }
            else
            {
                OccultUnicorn.UnicornReturnToWild.ExecuteReturnToWild(sUfxUni, true, null, null);
                sUfxBug = sUfxDesc.IsValidDescription;
            }
        }

        static string UfxRead(int part, out bool bug)
        {
            if (part == 0) { bug = sUfxBug; return "a pet the Sim has never met counts as disliked " + bug; }
            if (part == 1) { bug = sUfxUni == null || sUfxUni.HasBeenDestroyed || sUfxDesc.CreatedSim == null; return "household unicorn gone after the leave interaction " + bug; }
            bug = sUfxBug;
            return "description of the returned unicorn still valid " + bug;
        }

        static void UfxUndo()
        {
            if (sUfxDesc != null && sUfxDesc.IsValidDescription) sUfxDesc.Dispose();  // also takes it out of the household and the world
            sUfxSim = null; sUfxUni = null; sUfxDesc = null; sUfxBug = false;
            sUfxSet = false; sUfxBase = null;
        }
    }
}
