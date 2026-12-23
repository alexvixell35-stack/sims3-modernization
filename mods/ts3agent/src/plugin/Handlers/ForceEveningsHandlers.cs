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
    // Forced repros for docs/12272 (one agent step per switch; ops setup|trigger|read|undo, bathwaiting also order; read prints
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
        static InteractionInstance sFevnBath, sFevnOrder;

        static Sim FevnPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.OccultManager.HasAnyOccultType()
                    && s.Service == null && s.SimDescription.AssignedRole == null && s.CareerManager != null && s.CareerManager.Occupation == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !s.BuffManager.DisallowClothesChange() && s.CurrentOutfitCategory != OutfitCategories.Career && s.CurrentOutfitCategory != OutfitCategories.Singed)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("setup: no idle adult NPC without a job on a lot");
        }

        // A real tub from the catalogue (it needs its routing slots) near the player's Sim, and the NPC beside it.
        static void FevnTub()
        {
            Sim near = Util.ActiveSim();
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("bathtub") < 0) continue;
                Bathtub o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as Bathtub; } catch (Exception) { }
                if (o == null) continue;
                sFevnTub = o;
                if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(near.Position), false)) throw new McpException("setup: no room for a bathtub near the player's Sim");
                if (!GlobalFunctions.PlaceAtGoodLocation(sFevnSim, new World.FindGoodLocationParams(o.Position), false)) throw new McpException("setup: no room for the test Sim near the bathtub");
                return;
            }
            throw new McpException("setup: no bathtub in the catalogue");
        }

        static bool FevnBathing() { return sFevnBath != null && sFevnSim.CurrentInteraction == sFevnBath; }
        static bool FevnClean() { return sFevnSim.Motives.IsMax(CommodityKind.Hygiene); }
        static string FevnDoes() { return sFevnSim.CurrentInteraction == null ? "nothing" : sFevnSim.CurrentInteraction.GetType().Name; }

        static object FevnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFevnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FevnUndo(); sFevnSet = true; sFevnSim = FevnPick(); if (part == 1) FevnTub(); return r; }
            if (op == "undo") { r["undone"] = sFevnSet; FevnUndo(); return r; }
            if (!sFevnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115798) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFevnBase = (int[])c.Clone(); sFevnLine = null; sFevnBad = false; if (part == 0) FevnWash(); else FevnBath(); return r; }
            if (op == "order" && part == 1) { FevnGive(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|order|read|undo");
            if (sFevnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 1) FevnLook();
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

        static void FevnBath()
        {
            sFevnSim.Motives.SetValue(CommodityKind.Fun, -95f);
            sFevnSim.Motives.SetValue(CommodityKind.Hygiene, 90f);
            sFevnSim.Motives.SetMax(CommodityKind.Energy); sFevnSim.Motives.SetMax(CommodityKind.Bladder); sFevnSim.Motives.SetMax(CommodityKind.Hunger);
            sFevnBath = Bathtub.TakeBath.Singleton.CreateInstance(sFevnTub, sFevnSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (!sFevnSim.InteractionQueue.Add(sFevnBath)) throw new McpException("setup: the bath was not queued");
        }

        // The order: a second bath, this one ordered. Given before EA raises the rank it would simply replace the first.
        static void FevnGive()
        {
            if (!FevnBathing() || sFevnBath.GetPriority().Level != InteractionPriorityLevel.UserDirected) throw new McpException("setup: the Sim is not in the tub yet, he does " + FevnDoes());
            if (!FevnClean()) throw new McpException("setup: not clean yet, hygiene " + sFevnSim.Motives.GetValue(CommodityKind.Hygiene).ToString("0"));
            if (sFevnSim.Motives.GetValue(CommodityKind.Fun) > -20f) throw new McpException("setup: fun is up already, the bath would end by itself");
            sFevnOrder = Bathtub.TakeBath.Singleton.CreateInstance(sFevnTub, sFevnSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!sFevnSim.InteractionQueue.Add(sFevnOrder)) throw new McpException("setup: the order was not queued");
        }

        static void FevnLook()
        {
            if (sFevnOrder == null) throw new McpException("setup: no order was given");
            sFevnBad = FevnBathing();
            sFevnLine = "a clean Sim in a bath of his own choice gets an order; still in that bath " + sFevnBad + ", the order runs " + (sFevnSim.CurrentInteraction == sFevnOrder);
        }

        static void FevnUndo()
        {
            if (sFevnSim != null && !sFevnSim.HasBeenDestroyed && (sFevnBath != null || sFevnOrder != null)) sFevnSim.SetObjectToReset();
            if (sFevnTub != null && !sFevnTub.HasBeenDestroyed) sFevnTub.Destroy();
            sFevnTub = null; sFevnBath = null; sFevnOrder = null; sFevnSim = null; sFevnBase = null; sFevnSet = false;
        }
    }
}
