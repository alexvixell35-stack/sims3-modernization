using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12272 (one agent step per switch; ops setup|trigger|read|undo, bathwaiting without setup; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    public static partial class Handlers
    {
        static void RegisterForceEvenings()
        {
            Dispatcher.Register("selfemployedwash_force", delegate (Args a) { return FevnRun(a, 0); });
            Dispatcher.Register("bathwaiting_force", delegate (Args a) { return FevnRun(a, 1); });
        }

        static readonly string[] kFevnSwitch = { "selfemployedwash", "bathwaiting" };
        static readonly int[] kFevnWould = { 115793, 115796 };
        static int[] sFevnBase;
        static bool sFevnSet, sFevnBad;
        static string sFevnLine;
        static Sim sFevnSim;
        static Bathtub sFevnTub;

        static Sim FevnPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.OccultManager.HasAnyOccultType()
                    && s.Service == null && s.SimDescription.AssignedRole == null && s.CareerManager != null && s.CareerManager.Occupation == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !s.SimDescription.IsRobot && s.LotHome != null && s.LotHome.IsResidentialLot && !s.LotHome.IsWorldLot && !s.BuffManager.DisallowClothesChange() && s.CurrentOutfitCategory != OutfitCategories.Career && s.CurrentOutfitCategory != OutfitCategories.Singed)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("setup: no idle adult NPC without a job on a lot");
        }

        // SIMULATED: EA's own step during a bath, called for a Sim who is not in a tub. The bath is one he chose himself, with the rank EA gives
        // such a bath once he sits in it; he is clean, and an order lies behind it in his queue. Everything is taken back in the same command.
        static void FevnBath()
        {
            Sim s = null;
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (o == null || o.HasBeenDestroyed || !o.InWorld || !o.IsHuman || o.IsSelectable || o.SimDescription == null || !o.SimDescription.YoungAdultOrAbove || o.Motives == null || o.InteractionQueue == null || o.OccultManager.HasAnyOccultType()) continue;
                if (o.SimDescription.Singing.KnownCompositions.Count > 0) continue;  // a singer would start a song in EA's step
                bool talks = o.ShouldDoGroupTalk();  // and one in a group would talk
                o.UnregisterGroupTalk();
                if (!talks) { s = o; break; }
            }
            if (s == null) throw new McpException("setup: no ordinary adult NPC in the world who neither sings nor talks in a group");
            FieldInfo list = typeof(InteractionQueue).GetField("mInteractionList", BindingFlags.Instance | BindingFlags.NonPublic), rank = typeof(InteractionInstance).GetField("mPriority", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo step = typeof(Bathtub.TakeBath).GetMethod("DuringBath", BindingFlags.Instance | BindingFlags.NonPublic);
            if (list == null || rank == null || step == null) throw new McpException("setup: EA's queue list, rank or bath step not found");
            Bathtub tub = FevnTub();
            List<InteractionInstance> queue = (List<InteractionInstance>)list.GetValue(s.InteractionQueue);
            float dirt = s.Motives.GetValue(CommodityKind.Hygiene);
            bool had = s.HasExitReason(ExitReason.Finished);
            InteractionInstance order = null;
            try
            {
                InteractionInstance bath = Bathtub.TakeBath.Singleton.CreateInstance(tub, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                order = Bathtub.TakeBath.Singleton.CreateInstance(tub, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                rank.SetValue(bath, new InteractionPriority(InteractionPriorityLevel.UserDirected));  // as TakeBath.Run does
                s.Motives.SetMax(CommodityKind.Hygiene);
                s.RemoveExitReason(ExitReason.Finished);
                queue.Add(order);
                ((FevnStep)Delegate.CreateDelegate(typeof(FevnStep), bath, step))(null, new InteractionInstance.LoopData());  // bind-ok: concrete; hooked, so Invoke would throw
                sFevnBad = !s.HasExitReason(ExitReason.Finished);
                sFevnLine = "a clean Sim in a bath of his own choice has an order waiting; the bath goes on " + sFevnBad;
            }
            finally
            {
                queue.Remove(order);
                if (had) s.AddExitReason(ExitReason.Finished); else s.RemoveExitReason(ExitReason.Finished);
                s.Motives.SetValue(CommodityKind.Hygiene, dirt);
                s.UnregisterGroupTalk();
                tub.Destroy();
            }
        }
        delegate void FevnStep(StateMachineClient smc, InteractionInstance.LoopData loopData);

        // A tub from the catalogue; it is never placed.
        static Bathtub FevnTub()
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("bathtub") < 0) continue;
                Sims3.Gameplay.Abstracts.GameObject made = null;
                try { made = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as Sims3.Gameplay.Abstracts.GameObject; } catch (Exception) { }
                if (made is Bathtub) return (Bathtub)made;
                if (made != null) made.Destroy();
            }
            throw new McpException("setup: no bathtub in the catalogue");
        }

        static object FevnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFevnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FevnUndo(); sFevnSet = true; if (part == 0) sFevnSim = FevnPick(); return r; }
            if (op == "undo") { r["undone"] = sFevnSet; FevnUndo(); return r; }
            if (part == 0 && !sFevnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115798) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFevnBase = (int[])c.Clone(); sFevnLine = null; sFevnBad = false; if (part == 0) FevnWash(); else FevnBath(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFevnBase == null || sFevnLine == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFevnWould[part];
            int would = c[ws] - sFevnBase[ws], fixd = c[ws + 1] - sFevnBase[ws + 1], err = c[ws + 2] - sFevnBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFevnBad ? "BROKEN" : fixd > 0 && would == 0 && !sFevnBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFevnLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // For the length of one question the NPC has a copy of EA's own self-employed job; nothing of it stays.
        static void FevnWash()
        {
            float hour = SimClock.HoursPassedOfDay;
            if (hour <= 20f || hour >= 23f) throw new McpException("setup: it is " + hour.ToString("0.0") + " o'clock, the fault needs 20 to 23");
            SkillBasedCareer job = null;
            foreach (Occupation o in CareerManager.OccupationList) if (o is SkillBasedCareer) { job = (SkillBasedCareer)o.Clone(); break; }
            if (job == null) throw new McpException("setup: no self-employed job in this game (Ambitions missing?)");
            FieldInfo at = typeof(CareerManager).GetField("mJob", BindingFlags.Instance | BindingFlags.NonPublic);
            if (at == null) throw new McpException("setup: CareerManager.mJob not found");
            job.OwnerDescription = sFevnSim.SimDescription;
            sFevnSim.Motives.SetMax(CommodityKind.Energy);  // a tired Sim would get pyjamas
            OutfitCategories got;
            object old = at.GetValue(sFevnSim.CareerManager);
            at.SetValue(sFevnSim.CareerManager, job);
            try { sFevnSim.GetOutfitForClothingChange(Sim.ClothesChangeReason.GettingOutOfBath, out got); }
            finally { at.SetValue(sFevnSim.CareerManager, old); }
            if (got == OutfitCategories.Sleepwear) throw new McpException("setup: the Sim wants to sleep next, so he gets pyjamas");
            sFevnBad = got == OutfitCategories.Career;
            sFevnLine = "a self-employed Sim gets out of the bath in the evening and puts on: " + got;
        }

        static void FevnUndo()
        {
            sFevnSim = null; sFevnBase = null; sFevnLine = null; sFevnSet = false;
        }
    }
}
