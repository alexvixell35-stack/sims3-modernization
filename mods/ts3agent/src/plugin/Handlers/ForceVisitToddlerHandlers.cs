using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro visittoddlerkeep-force (docs/12414). SIMULATED: "trigger" lends an empty lot to a test family as its home, makes the
    // family's toddler, a toddler who is there alone and a visiting toddler with his mother, runs EA's own step for "the last grown-up
    // has left" in a task of its own as EA does, looks who was put away, and removes everything. Nobody visits, walks or leaves.
    // "read" gives the verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceVisitToddler() { Dispatcher.Register("visittoddler_force", ForceVisitToddler); }

        const BindingFlags kVtkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        // Our numbers, in ticks: how long the test waits for bodies on the lot, for EA's task, and then for a late one.
        const int kVtkBodies = 200, kVtkTask = 1500, kVtkLate = 300, kVtkStep = 10;
        static readonly List<SimDescription> sVtkSims = new List<SimDescription>();
        static readonly List<Household> sVtkHomes = new List<Household>();
        static string sVtkLine = "visittoddlerkeep force: setup: no trigger ran";

        static object ForceVisitToddler(Args a)
        {
            RequireLive();
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") != "read")
            {
                sVtkLine = "visittoddlerkeep force: setup: the last trigger did not finish";
                try { sVtkLine = a.Str("op", "read") == "bot" ? VtkBotRun() : VtkRun(); }
                finally { VtkUndo(); }
            }
            res["line"] = sVtkLine;
            return res;
        }

        static string VtkRun()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120004) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = VtkOn();
            int w0 = c[120001], f0 = c[120002], e0 = c[120003];

            Lot lot = VtkLot();
            SimDescription own = VtkMake(null, CASAgeGenderFlags.Toddler, lot);
            Household host = own.Household;
            VtkHome(host, lot);
            SimDescription alone = VtkMake(null, CASAgeGenderFlags.Toddler, lot);
            SimDescription mother = VtkMake(null, CASAgeGenderFlags.Adult, lot);
            SimDescription guest = VtkMake(mother.Household, CASAgeGenderFlags.Toddler, lot);  // last: EA takes them in this order
            for (int t = 0; !VtkAllThere(lot); t += kVtkStep)
            {
                if (t >= kVtkBodies) throw new McpException("setup: the lot does not list the test Sims");
                Simulator.Sleep((uint)kVtkStep);
            }

            // A delegate, because Mono refuses MethodInfo.Invoke with a target on a method ts3fixes has swapped (tools/selftest/swapinvoke).
            CaregiverRoutingMonitor monitor = new CaregiverRoutingMonitor(host, lot);
            MethodInfo away = typeof(CaregiverRoutingMonitor).GetMethod("DematerializeChildren", kVtkAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (away == null) throw new McpException("setup: DematerializeChildren not found");
            Function step = (Function)Delegate.CreateDelegate(typeof(Function), monitor, away);  // bind-ok: concrete method of a concrete class
            Simulator.AddObject(new OneShotFunction(step));

            bool ownAway = false, aloneAway = false, guestAway = false;
            int late = 0;
            for (int t = 0; t < kVtkTask && late < kVtkLate; t += kVtkStep)
            {
                Simulator.Sleep((uint)kVtkStep);
                ownAway |= VtkGone(own, lot); aloneAway |= VtkGone(alone, lot); guestAway |= VtkGone(guest, lot);
                if (ownAway && aloneAway) { if (guestAway) break; late += kVtkStep; }
            }
            bool guestThere = guest.CreatedSim != null && !guest.CreatedSim.HasBeenDestroyed && guest.CreatedSim.LotCurrent == lot;
            bool motherThere = mother.CreatedSim != null && mother.CreatedSim.LotCurrent == lot;
            bool control = ownAway && aloneAway && motherThere;
            int errors = c[120003] - e0;
            return "visittoddlerkeep force (switch " + (on ? "on" : "off") + "), simulated: the family's own toddler put away " + ownAway
                + ", a toddler without family there put away " + aloneAway + ", a toddler beside his mother put away " + guestAway + " (on the lot " + guestThere
                + "); control " + (control ? "ok" : "failed") + "; would " + (c[120001] - w0) + ", fixed " + (c[120002] - f0) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : guestAway ? "BROKEN" : guestThere ? "FIXED" : "UNCLEAR");
        }

        // The way back with only a Plumbot without the Nanny chip at home: op "bot". On the lent lot the family's toddler is put away by EA's own
        // stand-in, which is then asked as its alarm asks it: first with the Plumbot alone (the child stays away), then with the mother there
        // too (control: the child comes back).
        static string VtkBotRun()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120005) throw new McpException("setup: ts3fixes counters missing or too short");
            if (!GameUtils.IsInstalled(ProductVersion.EP11)) throw new McpException("setup: Into the Future is not installed, no case");
            bool on = VtkOn();
            int b0 = c[120005], e0 = c[120003];
            Lot lot = VtkLot();
            SimDescription child = VtkMake(null, CASAgeGenderFlags.Toddler, lot);
            Household family = child.Household;
            VtkHome(family, lot);
            SimDescription bot = VtkPlace(OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid), family, lot);
            for (int t = 0; !VtkAllThere(lot); t += kVtkStep)
            {
                if (t >= kVtkBodies) throw new McpException("setup: the lot does not list the test Sims");
                Simulator.Sleep((uint)kVtkStep);
            }
            if (!bot.IsEP11Bot || !bot.TeenOrAbove || bot.TraitChipManager == null || bot.TraitChipManager.HasElement((ulong)TraitChipName.RoboNanny))
                throw new McpException("setup: Plumbot " + bot.IsEP11Bot + ", teen or older " + bot.TeenOrAbove + ", chips " + (bot.TraitChipManager != null) + "; it must be a grown one without the Nanny chip");
            CaregiverRoutingMonitor.ChildPlaceholder p = Sim.Placeholder.CreatePlaceholder(child.CreatedSim, "CaregiverRoutingMonitorChildPlaceholder") as CaregiverRoutingMonitor.ChildPlaceholder;
            if (p == null || p.RunDematerialize(child.CreatedSim) == null) throw new McpException("setup: EA made no stand-in");
            for (int t = 0; !VtkGone(child, lot); t += kVtkStep)
            {
                if (t >= kVtkTask) throw new McpException("setup: the child was not put away");
                Simulator.Sleep((uint)kVtkStep);
            }
            MethodInfo ask = typeof(CaregiverRoutingMonitor.ChildPlaceholder).GetMethod("CheckForCaregiver", kVtkAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            if (ask == null) throw new McpException("setup: CheckForCaregiver not found");
            Function step = (Function)Delegate.CreateDelegate(typeof(Function), p, ask);  // bind-ok: concrete method of a concrete class
            bool backBot = VtkBack(step, child, kVtkLate);
            bool backMother = false;
            if (!backBot)
            {
                SimDescription mother = VtkMake(family, CASAgeGenderFlags.Adult, lot);
                for (int t = 0; t < kVtkBodies; t += kVtkStep)
                {
                    if (new List<Sim>(lot.GetSims()).Contains(mother.CreatedSim)) break;
                    Simulator.Sleep((uint)kVtkStep);
                }
                backMother = VtkBack(step, child, kVtkTask);
            }
            int errors = c[120003] - e0;
            return "visittoddlerkeep Plumbot case (switch " + (on ? "on" : "off") + "), simulated: child put away True; asked with only a Plumbot without the Nanny chip at home, back " + backBot
                + (backBot ? "" : "; asked with the mother there too, back " + backMother) + "; stayed away " + (c[120005] - b0) + " times, errors " + errors
                + "; verdict: " + (errors > 0 ? "BAD" : backBot ? "BROKEN" : backMother ? "FIXED" : "BAD");
        }

        static bool VtkBack(Function step, SimDescription child, int ticks)
        {
            Simulator.AddObject(new OneShotFunction(step));
            for (int t = 0; t < ticks; t += kVtkStep)
            {
                Simulator.Sleep((uint)kVtkStep);
                if (child.CreatedSim != null) return true;
            }
            return false;
        }

        static bool VtkOn()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", kVtkAll);
                if (m != null) return (bool)m.Invoke(null, new object[] { "visittoddlerkeep" });
            }
            throw new McpException("setup: Ts3Fixes.Fixes.ShortcutOn not found");
        }

        // A lot nobody lives on and nobody is on, a residential one if there is one.
        static Lot VtkLot()
        {
            Lot other = null;
            foreach (Lot l in LotManager.Lots)
            {
                if (l == null || l.IsWorldLot || l.Household != null || l.HasVirtualResidentialSlots || l.GetAllActorsCount() > 0 || l.CountObjects<Sim.Placeholder>() > 0) continue;
                if (l.IsResidentialLot) return l;
                if (other == null) other = l;
            }
            if (other == null) throw new McpException("setup: no lot without a family and without Sims in this town");
            return other;
        }

        // The field, not MoveIn: nothing is bought, no lot changes hands and nobody is told.
        static void VtkHome(Household h, Lot lot)
        {
            FieldInfo f = typeof(Household).GetField("mLotHome", kVtkAll);
            if (f == null) throw new McpException("setup: Household.mLotHome not found");
            f.SetValue(h, lot);
        }

        // Without a family she gets one of her own.
        static SimDescription VtkMake(Household h, CASAgeGenderFlags age, Lot lot)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = CASAgeGenderFlags.Female; s.GivenName = "Made" + sVtkSims.Count; s.FamilyName = "Vtk";
            return VtkPlace(s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday), h, lot);
        }

        static SimDescription VtkPlace(SimDescription d, Household h, Lot lot)
        {
            if (d == null) throw new McpException("setup: the game made no Sim");
            sVtkSims.Add(d);
            if (h == null) { h = Household.Create(); h.Name = "Vtk"; sVtkHomes.Add(h); }
            h.Add(d);
            Vector3 at = Vector3.Invalid;
            for (int i = 0; i < 40 && at == Vector3.Invalid; i++)  // our number: places tried
            {
                Vector3 p = lot.GetRandomPosition(false, true);
                if (LotManager.GetLotAtPoint(p) == lot) at = p;
            }
            if (at == Vector3.Invalid) throw new McpException("setup: no place on the test lot");
            Sim m = d.Instantiate(at);
            if (m == null || m.InteractionQueue == null) throw new McpException("setup: the test Sim has no body");
            m.Autonomy.IncrementAutonomyDisabled();
            m.InteractionQueue.CancelAllInteractions();
            return d;
        }

        static bool VtkAllThere(Lot lot)
        {
            foreach (SimDescription d in sVtkSims)
            {
                bool there = false;
                foreach (Sim s in lot.GetSims()) if (s == d.CreatedSim) { there = true; break; }
                if (!there) return false;
            }
            return true;
        }

        // Put away: no body, and EA's stand-in for this child on the lot.
        static bool VtkGone(SimDescription d, Lot lot)
        {
            if (d.CreatedSim != null) return false;
            foreach (CaregiverRoutingMonitor.ChildPlaceholder p in lot.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>()) if (p.SimDescription == d) return true;
            return false;
        }

        static void VtkUndo()
        {
            foreach (Sim.Placeholder p in Sims3.Gameplay.Queries.GetObjects<Sim.Placeholder>())
            {
                try { if (p.SimDescription != null && sVtkSims.Contains(p.SimDescription)) p.Destroy(); } catch (Exception) { }
            }
            foreach (SimDescription d in sVtkSims)
            {
                try { if (d.CreatedSim != null) { d.CreatedSim.InteractionQueue.CancelAllInteractions(); d.CreatedSim.Destroy(); } } catch (Exception) { }
            }
            foreach (Household h in sVtkHomes) { try { VtkHome(h, null); } catch (Exception) { } }  // before the family goes: EA must not move it out of a lot it never had
            foreach (SimDescription d in sVtkSims)
            {
                try { Relationship.RemoveSimDescriptionRelationships(d); } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sVtkSims.Clear();
            sVtkHomes.Clear();
        }
    }
}
