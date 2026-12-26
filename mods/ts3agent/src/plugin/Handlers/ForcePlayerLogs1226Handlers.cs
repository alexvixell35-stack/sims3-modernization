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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros fightslotlost-force and toddlercareempty-force (docs/12520). SIMULATED: EA's own method is called on prepared values,
    // with its controls, in one command. No fight is played, no order is given, nobody walks. "read" gives the last line again.
    public static partial class Handlers
    {
        static void RegisterForcePlayerLogs1226() { Dispatcher.Register("playerlogs1226_force", ForcePlayerLogErrors); }

        const BindingFlags kPl26All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        delegate void Pl26Insert(InteractionInstance ii);
        static string sPl26Line = "playerlogs1226 force: setup: no trigger ran";

        static object ForcePlayerLogErrors(Args a)
        {
            RequireLive();
            string what = a.Str("what", "");
            if (a.Str("op", "read") != "read")
            {
                sPl26Line = "playerlogs1226 force: setup: the last trigger did not finish";
                if (what == "fight") sPl26Line = Pl26Fight();
                else if (what == "toddler") sPl26Line = Pl26Toddler();
                else throw new McpException("setup: what is fight or toddler");
            }
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sPl26Line;
            return res;
        }

        static int[] Pl26Counters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120427) throw new McpException("setup: ts3fixes counters missing or too short");
            return c;
        }

        static bool Pl26On(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", kPl26All);
                if (m != null) return (bool)m.Invoke(null, new object[] { name });
            }
            throw new McpException("setup: Ts3Fixes.Fixes.ShortcutOn not found");
        }

        static object Pl26Get(Type t, object o, string field)
        {
            FieldInfo f = t.GetField(field, kPl26All);
            object v = f == null ? null : f.GetValue(o);
            if (v == null) throw new McpException("setup: " + t.Name + "." + field + " not found or empty");
            return v;
        }

        // A queue of its own for a Sim of the town: his real one is never touched.
        static string Pl26Toddler()
        {
            int[] c = Pl26Counters();
            bool on = Pl26On("toddlercareempty");
            int w0 = c[120425], f0 = c[120426], e0 = c[120427];
            Sim sim = null;
            foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.IsNPC && s.SimDescription.TeenOrAbove) { sim = s; break; }
            if (sim == null) throw new McpException("setup: no grown-up townie in the world");
            MethodInfo m = typeof(InteractionQueue).GetMethod("InsertBabyOrToddlerTransition", kPl26All);
            if (m == null) throw new McpException("setup: InsertBabyOrToddlerTransition not found");

            bool emptyThrew = false, controlOk = false;
            int left = -1;
            for (int step = 0; step < 2; step++)
            {
                InteractionQueue q = new InteractionQueue(sim);
                List<InteractionInstance> list = (List<InteractionInstance>)Pl26Get(typeof(InteractionQueue), q, "mInteractionList");
                InteractionPriority prio = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                InteractionInstance order = Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, sim, prio, false, true);
                InteractionInstance ii = Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, sim, prio, false, true);
                if (step == 1) list.Add(order);
                Pl26Insert insert = (Pl26Insert)Delegate.CreateDelegate(typeof(Pl26Insert), q, m);  // bind-ok: concrete method of a concrete class
                try
                {
                    insert(ii);
                    if (step == 0) left = list.Count;
                    else controlOk = list.Count == 2 && list[0] == ii && list[1] == order && Pl26Get(typeof(InteractionQueue), q, "mBabyOrToddlerTransitionTargetInteraction") == order;
                }
                catch (ArgumentOutOfRangeException) { if (step == 1) throw; emptyThrew = true; }
                finally { list.Clear(); }
            }
            int errors = c[120427] - e0;
            return "toddlercareempty force (switch " + (on ? "on" : "off") + "), simulated: empty list: EA's error " + emptyThrew + ", orders after it " + left
                + "; control, one order waiting: step put in front " + controlOk + "; would " + (c[120425] - w0) + ", fixed " + (c[120426] - f0) + ", errors " + errors
                + "; verdict: " + (!controlOk || errors > 0 ? "BAD" : emptyThrew ? "BROKEN" : left == 0 ? "FIXED" : "UNCLEAR");
        }

        static string Pl26Fight()
        {
            int[] c = Pl26Counters();
            bool on = Pl26On("fightslotlost");
            int w0 = c[120421], n0 = c[120422], t0 = c[120423], e0 = c[120424];
            Sim other = null;
            foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && s.IsHuman) { other = s; break; }
            Lot lot = null;
            foreach (Lot l in LotManager.Lots) if (l != null && !l.IsWorldLot && l.Household == null && !l.HasVirtualResidentialSlots && l.GetAllActorsCount() == 0) { lot = l; break; }
            if (other == null || lot == null) throw new McpException("setup: no Sim or no empty lot in this town");
            SnowWaterFight fight = null;
            SimDescription d = null;
            Household home = null;
            try
            {
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Age = CASAgeGenderFlags.Adult; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = "Made"; spec.FamilyName = "Pl";
                d = spec.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
                if (d == null) throw new McpException("setup: the game made no Sim");
                home = Household.Create(); home.Name = "Pl"; home.Add(d);
                Sim sim = d.Instantiate(lot.GetRandomPosition(false, true));
                if (sim == null || sim.InteractionQueue == null) throw new McpException("setup: the test Sim has no body");
                sim.Autonomy.IncrementAutonomyDisabled();
                sim.InteractionQueue.CancelAllInteractions();
                fight = GlobalFunctions.CreateObjectOutOfWorld(((string[])Pl26Get(typeof(SnowWaterFight), null, "kSmallJigMedatorName"))[0], ProductVersion.EP8) as SnowWaterFight;
                if (fight == null) throw new McpException("setup: no snowball fight object (Seasons)");

                string control = Pl26Move(fight, sim, 0, null);       // 0 -> 1, free: EA's move
                string lost = Pl26Move(fight, sim, -1, null);         // no place any more
                string taken = Pl26Move(fight, sim, 0, other);        // 0 -> 1, somebody stands there
                int errors = c[120424] - e0;
                bool good = control == "moved" && errors == 0;
                return "fightslotlost force (switch " + (on ? "on" : "off") + "), simulated: control, a free place: " + control + "; a player without a place: " + lost
                    + "; a place somebody took: " + taken + "; would " + (c[120421] - w0) + ", fixed " + (c[120422] - n0) + ", taken " + (c[120423] - t0) + ", errors " + errors
                    + "; verdict: " + (!good ? "BAD" : lost == "EA's error" && taken == "the other lost it" ? "BROKEN" : lost == "nothing" && taken == "both kept theirs" ? "FIXED" : "UNCLEAR");
            }
            finally
            {
                try { if (fight != null) fight.Destroy(); } catch (Exception) { }
                try { if (d != null && d.CreatedSim != null) { d.CreatedSim.InteractionQueue.CancelAllInteractions(); d.CreatedSim.Destroy(); } } catch (Exception) { }
                try { if (d != null) { Relationship.RemoveSimDescriptionRelationships(d); if (home != null) home.Remove(d); d.Dispose(); } } catch (Exception) { }
            }
        }

        // One call of EA's IdleLoop: the player stands on `from` (-1: nowhere) and is to go to place 1, where `there` stands. The animation of the
        // step is asked for, not waited for: the test Sim stands in no fight, so the wait ended in an error before EA wrote the places.
        static string Pl26Move(SnowWaterFight fight, Sim sim, int from, Sim there)
        {
            Sim[] slots = (Sim[])Pl26Get(typeof(SnowWaterFight), fight, "PlayerSlots");
            PairedListDictionary<Sim, int> moves = (PairedListDictionary<Sim, int>)Pl26Get(typeof(SnowWaterFight), fight, "PlayersWhoShouldMove");
            Array.Clear(slots, 0, slots.Length);
            if (from >= 0) slots[from] = sim;
            slots[1] = there;
            moves[sim] = 1;
            InteractionInstance wait = new SnowWaterFight.SnowWaterFightWait.Definition().CreateInstance(fight, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            MethodInfo m = typeof(SnowWaterFight.SnowWaterFightWait).GetMethod("IdleLoop", kPl26All);
            FieldInfo machine = typeof(InteractionInstance).GetField("mCurrentStateMachine", kPl26All);
            string[] names = (string[])Pl26Get(typeof(SnowWaterFight), null, "kStateMachine");
            if (m == null || machine == null) throw new McpException("setup: IdleLoop or the state machine field not found");
            StateMachineClient smc = StateMachineClient.Acquire(sim, names[0]);
            try
            {
                smc.SetActor("x", sim);
                smc.SetProductVersion(ProductVersion.EP8);
                smc.EnterState("x", "Enter");
                machine.SetValue(wait, smc);
                InteractionInstance.InsideLoopFunction idle = (InteractionInstance.InsideLoopFunction)Delegate.CreateDelegate(typeof(InteractionInstance.InsideLoopFunction), wait, m);  // bind-ok: concrete method of a concrete class
                // Nothing yields between the two writes, so no other Sim's animation sees the changed value.
                FieldInfo yields = typeof(StateMachineClient).GetField("DefaultYield", kPl26All);
                if (yields == null) throw new McpException("setup: StateMachineClient.DefaultYield not found");
                object was = yields.GetValue(null);
                bool threw = false;
                try
                {
                    yields.SetValue(null, false);
                    if ((bool)yields.GetValue(null)) throw new McpException("setup: StateMachineClient.DefaultYield can't be changed");
                    idle(smc, default(InteractionInstance.LoopData));
                }
                catch (IndexOutOfRangeException) { threw = true; }
                finally { yields.SetValue(null, was); }
                if (threw) return "EA's error";
                if (moves.ContainsKey(sim)) return "still to move";
                if (from < 0) return Array.IndexOf(slots, sim) < 0 && slots[1] == there ? "nothing" : "changed";
                if (there != null) return slots[1] == there && slots[from] == sim ? "both kept theirs" : slots[1] == sim ? "the other lost it" : "changed";
                return slots[1] == sim && slots[from] == null ? "moved" : "not moved";
            }
            finally
            {
                moves.Remove(sim);
                Array.Clear(slots, 0, slots.Length);
                machine.SetValue(wait, null);
                smc.Dispose();
            }
        }
    }
}
