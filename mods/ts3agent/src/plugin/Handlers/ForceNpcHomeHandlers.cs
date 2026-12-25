using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros of docs/12408. SIMULATED: "trigger" prepares everything, calls EA's own method and takes everything back in one
    // call; nobody walks. "read" gives the verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceNpcHome()
        {
            Dispatcher.Register("arcadewatch_force", ForceArcadeWatch);
            Dispatcher.Register("familydinner_force", ForceFamilyDinner);
        }

        static object ForceArcadeWatch(Args a) { RequireLive(); return NphRun(a, "arcadewatch", 119801, 119802, 119804, NphArcade); }
        static object ForceFamilyDinner(Args a) { RequireLive(); return NphRun(a, "familydinner", 119811, 119812, 119814, NphDinner); }

        const BindingFlags kNphAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Dictionary<string, string> sNphLines = new Dictionary<string, string>();

        // What was measured, whether the control held, whether the fault shows and whether it is gone.
        delegate string NphBody(out bool control, out bool good, out bool bad);

        static object NphRun(Args a, string name, int wouldAt, int fixedAt, int errorsAt, NphBody body)
        {
            string line;
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sNphLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119840) throw new McpException("setup: ts3fixes counters missing or too short");
            int w0 = c[wouldAt], f0 = c[fixedAt], e0 = c[errorsAt];
            bool control, good, bad;
            string text = body(out control, out good, out bad);
            int errors = c[errorsAt] - e0;
            line = name + " force (switch " + (ModOn(name) == true ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed")
                + "; would " + (c[wouldAt] - w0) + ", fixed " + (c[fixedAt] - f0) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            sNphLines[name] = line;
            res["line"] = line;
            return res;
        }

        static string NphF(float f) { return f.ToString("0.00", CultureInfo.InvariantCulture); }

        // ---- arcadewatch ----
        // EA's Watch order on a machine that exists only in memory: never in the world, no script object, dropped after the call.
        static InteractionObjectPair NphWatch(GameObject machine, Type owner, string order, float passed, Sim player)
        {
            Type t = owner.GetNestedType(order, kNphAll);
            Type def = t == null ? null : t.GetNestedType("Definition", kNphAll);
            FieldInfo total = owner.GetField("mTotalGameTime", kNphAll), now = owner.GetField("mGameTimePassed", kNphAll);
            if (def == null || total == null || now == null) throw new McpException("setup: " + owner.Name + " has no " + order + " or no game time");
            total.SetValue(machine, 100f);
            now.SetValue(machine, passed);
            if (player != null) machine.ActorsUsingMe.Add(player);
            return new InteractionObjectPair((InteractionDefinition)Activator.CreateInstance(def, true), machine);
        }

        static string NphArcade(out bool control, out bool good, out bool bad)
        {
            Sim npc = null, played = Sim.ActiveActor;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s != played && s.Household != null && !s.Household.IsActive) { npc = s; break; }
            if (npc == null || played == null) throw new McpException("setup: no townsperson or no active Sim");
            ScoringFunctionDelegate f = Autonomy.GetScoringFunction("WatchGameScoringFunction");
            if (f == null) throw new McpException("setup: EA's list has no WatchGameScoringFunction");
            string winner = f.Method.DeclaringType.Name;
            Type up = typeof(ArcadeMachineBase), table = typeof(CocktailTableArcadeMachine);
            InteractionObjectPair start = NphWatch(new ArcadeMachineCowboy(), up, "WatchArcadeMachine", 0f, npc), end = NphWatch(new ArcadeMachineCowboy(), up, "WatchArcadeMachine", 100f, npc);
            float us = f(npc, start), ue = f(npc, end), free = f(npc, NphWatch(new ArcadeMachineCowboy(), up, "WatchArcadeMachine", 100f, null));
            float ts = f(npc, NphWatch(new ArcadeTableVintage(), table, "Watch", 0f, npc)), te = f(npc, NphWatch(new ArcadeTableVintage(), table, "Watch", 100f, npc));
            float mine = f(played, end), own = ArcadeMachineBase.WatchGameScoringFunction(npc, end);
            bool raise = ModOn("arcadewatch") == true && ModOn("arcadewatchhh") == true;
            control = own > 0f && free == 0f && ts > 0f && te >= ts && mine == (raise ? own : 0f);
            good = us > 0f && ue == own; bad = us == 0f && ue == 0f;
            return "EA's list holds the function of " + winner + "; a townsperson's wish to watch, start / end of the game: upright machine " + NphF(us) + " / " + NphF(ue)
                + " (that machine's own function " + NphF(own) + "), arcade table " + NphF(ts) + " / " + NphF(te) + ", upright machine without a player " + NphF(free)
                + "; the played Sim, upright, end " + NphF(mine) + " (hh " + (raise ? "on" : "off") + ")";
        }

        // ---- familydinner ----
        static Sim NphMember(Household h, Lot lot, List<SimDescription> made, bool hungry)
        {
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Adult; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = "Made" + made.Count; spec.FamilyName = "Nph";
            SimDescription d = spec.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            made.Add(d);
            h.Add(d);
            Sim s = d.Instantiate(Vector3.OutOfWorld);
            if (s == null || s.SocialComponent == null || s.BuffManager == null) throw new McpException("setup: the test Sim has no body");
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            foreach (BuffNames b in new BuffNames[] { BuffNames.Hungry, BuffNames.VeryHungry, BuffNames.Starving }) s.BuffManager.RemoveElement(b);
            if (hungry) s.BuffManager.AddElement(BuffNames.Hungry, Origin.None);
            if (s.BuffManager.HasElement(BuffNames.Hungry) != hungry) throw new McpException("setup: the moodlet Hungry did not take");
            typeof(GameObject).GetField("mLotCurrent", kNphAll).SetValue(s, lot);
            if (s.LotCurrent != lot) throw new McpException("setup: the test Sim's lot did not take");
            return s;
        }

        static ServingContainerGroup NphDish()
        {
            foreach (Recipe r in Recipe.Recipes)
            {
                if (r == null || string.IsNullOrEmpty(r.GroupServingContainer) || r.SingleServingContainer == "PlateChild" || Recipe.Snacks.Contains(r)) continue;
                ServingContainerGroup g = r.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainerGroup;
                if (g == null) continue;
                g.BeingUsedAsServingContainer = true;
                g.CookingProcess.Destination = Recipe.MealDestination.SurfaceOrEat;  // what a meal cooked by free will has
                return g;
            }
            throw new McpException("setup: no family meal could be made");
        }

        // EA's end of cooking for this cook; the Sims whom the queued call names (null = no call), and the cook's own plates.
        static List<Sim> NphCookDone(ServingContainerGroup dish, Sim cook, out int plates)
        {
            cook.InteractionQueue.CancelAllInteractions();
            dish.PushFollowUpEatOrPutDownAfterFinishedPreparation(cook);
            List<Sim> called = null;
            plates = 0;
            foreach (InteractionInstance i in cook.InteractionQueue.InteractionList)
            {
                ServingContainerGroup.CallToMeal.Definition d = i.InteractionDefinition as ServingContainerGroup.CallToMeal.Definition;
                if (d != null) called = d.SelectedSims;
                if (i is ServingContainerGroup.ServingContainerGroup_GrabAServing) plates++;
            }
            cook.InteractionQueue.CancelAllInteractions();
            return called;
        }

        static string NphDinner(out bool control, out bool good, out bool bad)
        {
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsResidentialLot && (Household.ActiveHousehold == null || l != Household.ActiveHousehold.LotHome)) { lot = l; break; }
            if (lot == null) throw new McpException("setup: this world has no other home lot");
            FieldInfo home = typeof(Household).GetField("mLotHome", kNphAll), asleep = typeof(Sim).GetField("mIsSleeping", kNphAll), sims = typeof(Lot).GetField("mSims", kNphAll);
            if (home == null || asleep == null || sims == null) throw new McpException("setup: a field of the game is missing");
            List<Sim> here = (List<Sim>)sims.GetValue(lot);  // EA's call asks whether more than one Sim is on the lot
            List<SimDescription> made = new List<SimDescription>();
            Household h = Household.Create();
            ServingContainerGroup dish = null;
            Sim talker = null;
            try
            {
                h.Name = "Nph";
                Sim cook = NphMember(h, lot, made, true), hungry = NphMember(h, lot, made, true), sleeper = NphMember(h, lot, made, true), full = NphMember(h, lot, made, false);
                talker = NphMember(h, lot, made, true);
                home.SetValue(h, lot);
                asleep.SetValue(sleeper, true);
                talker.SocialComponent.Conversation = (Conversation)Activator.CreateInstance(typeof(Conversation), true);
                foreach (SimDescription d in made) here.Add(d.CreatedSim);
                dish = NphDish();
                int plates, away;
                List<Sim> called = NphCookDone(dish, cook, out plates);
                home.SetValue(h, null);
                List<Sim> elsewhere = NphCookDone(dish, cook, out away);
                bool takes = ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton.CreateInstance(dish, hungry, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test();
                bool one = called != null && called.Contains(hungry), wrong = called != null && (called.Contains(sleeper) || called.Contains(full) || called.Contains(talker) || called.Contains(cook));
                control = takes && !wrong && elsewhere == null && away == 1;
                good = one && called.Count == 1 && plates == 0; bad = called == null && plates == 1;
                return "a townsperson has cooked for the family: " + (called == null ? "no call" : "call for " + called.Count + ", the hungry member " + (one ? "yes" : "no")) + "; asleep, full or in a talk and called: " + (wrong ? "yes" : "no")
                    + "; plates queued for the cook besides the call " + plates + "; cook not at home: " + (elsewhere == null ? "no call" : "call") + "; EA lets the hungry member take a plate: " + (takes ? "yes" : "no");
            }
            finally
            {
                home.SetValue(h, null);
                try { if (talker != null) talker.SocialComponent.Conversation = null; } catch (Exception) { }
                foreach (SimDescription d in made)
                {
                    Sim s = d.CreatedSim;
                    here.Remove(s);
                    try { if (s != null) { asleep.SetValue(s, false); s.Destroy(); } } catch (Exception) { }
                    try { h.Remove(d); } catch (Exception) { }
                    try { d.Dispose(); } catch (Exception) { }
                }
                try { if (dish != null) dish.Destroy(); } catch (Exception) { }
            }
        }
    }
}
