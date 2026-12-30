using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // tuningtypos_force: does the game act on the tuning slips of docs/2285? Each question is put to EA's own code.
    // Before it, the repro buys a wedding cake.
    //   {op: "make"}   makes a Plumbot with the chips for repairs and empties the cake (kept for both arms)
    //   {op: "ask"}    brings the tuning in line with the switch and asks; the answer ends with a verdict
    public static partial class Handlers
    {
        static Sim sTtfBot;

        static void RegisterForceTuningTypos() { Dispatcher.Register("tuningtypos_force", TtfRun); }

        static object TtfRun(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "ask");
            Sim sim = Util.ActiveSim();
            if (op == "make")
            {
                SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
                if (d == null) throw new McpException("tuningtypos_force: no Plumbot (Into the Future missing?)");
                Household h = Household.Create();
                h.SetName("ts3agent robot repro");
                h.Add(d);
                sTtfBot = Genetics.InstantiateRobotAndGrantPhone(d, sim.Position);
                sTtfBot.TraitManager.AddHiddenElement(TraitNames.HandiBotChip);
                sTtfBot.TraitManager.AddHiddenElement(TraitNames.AbilityToLearnChip);
                typeof(WeddingCake).GetField("mNumSlicesLeft", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(TtfCake(), 0);
                r["made"] = sTtfBot.FullName;
                return r;
            }
            if (sTtfBot == null) throw new McpException("tuningtypos_force: run op make first");
            FxTtf("TuningTyposPass");

            const string objects = "Sims3.Gameplay.Objects.";
            int wrong = 0, asked = 0;
            wrong += TtfSay(r, "handy Plumbot repairs a holo computer", ref asked, TtfRow(objects + "Electronics.Computer+RepairComputer+Definition", objects + "Electronics.HoloComputer"));
            wrong += TtfSay(r, "handy Plumbot repairs a tattoo chair", ref asked, TtfRow(objects + "HobbiesSkills.TattooChairReal+Repair+Definition", objects + "HobbiesSkills.TattooChairReal"));

            // EA's own score of the offer for free will, for every human in town: 0 = never picked
            WeddingCake cake = TtfCake();
            int neat = 0, pick = 0, pass = 0;
            float best = 0f;
            foreach (InteractionObjectPair p in cake.Interactions)
            {
                if (!p.InteractionDefinition.GetType().FullName.Contains("CleanUpWeddingCake")) continue;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!s.InWorld || !s.IsHuman || !s.SimDescription.TeenOrAbove || !s.HasTrait(TraitNames.Neat)) continue;
                    neat++;
                    InteractionInstanceParameters q = new InteractionInstanceParameters(p, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback tip = null;
                    if (p.InteractionDefinition.Test(ref q, ref tip) == InteractionTestResult.Pass) pass++;
                    float score = s.Autonomy.CalculateScore(p);
                    if (score > 0f) pick++;
                    best = Math.Max(best, score);
                }
            }
            r["neat Sims"] = neat + ", the cake's own test passes for " + pass + ", best score " + best;
            wrong += TtfSay(r, "eaten wedding cake: neat Sims who may clean it up unasked", ref asked, pick > 0 ? "yes" : "none");

            Curve value = (Curve)typeof(BotShopRegister).GetField("sValueVsSaleChanceCurve", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            float low = value.Fx(400f), mid = value.Fx(1250f), high = value.Fx(4000f);
            wrong += TtfSay(r, "Plumbot shop: price part of the sale chance at 400, 1250 and 4000: " + low + ", " + mid + ", " + high, ref asked, low < mid && mid < high ? "yes" : "falls");

            r["line"] = "tuning slips (switch " + (ModOn("tuningtypos") == true ? "on" : "off") + "): " + wrong + " of " + asked + " wrong; verdict: " + (wrong == asked ? "BROKEN" : wrong == 0 ? "FIXED" : "MIXED");
            return r;
        }

        static WeddingCake TtfCake()
        {
            foreach (WeddingCake o in Sims3.Gameplay.Queries.GetObjects<WeddingCake>()) if (o.InWorld) return o;
            throw new McpException("tuningtypos_force: no wedding cake in the world");
        }

        static int TtfSay(Dictionary<string, object> r, string what, ref int asked, string answer)
        {
            asked++;
            r[what] = answer;
            return answer == "yes" || answer == "Pass" ? 0 : 1;
        }

        // EA's own test of a tuning row, for an order to the Plumbot
        static string TtfRow(string action, string target)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(action, target);
            if (t == null) throw new McpException("tuningtypos_force: no row " + action + " for " + target);
            return sTtfBot.Autonomy.CheckAvailability(false, t.Availability, new InteractionObjectPair(Computer.RepairComputer.Singleton, sTtfBot)).ToString();
        }

        static void FxTtf(string method)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(method);
                if (m == null) continue;
                m.Invoke(null, null);  // bind-ok: our own method, it does not sleep
                return;
            }
            throw new McpException("Fixes." + method + " not found (older ts3fixes package)");
        }
    }
}
