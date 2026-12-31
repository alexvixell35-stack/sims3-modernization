using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of LoadMenus.cs and BonehildaSpawn.cs (docs/12652). Real: EA's situations and job, whose own code adds the entries. Forced: the
    // entries are taken out as a load does, then the step that runs after a load, twice. "clean" some seconds later ends what "force" made (EA changes the
    // clothes of a service Sim in a later task). Test game only, never saved.
    public static partial class Fixes
    {
        delegate void LmVoid();
        static readonly List<Situation> sLmMade = new List<Situation>();
        static readonly List<Sim> sLmSims = new List<Sim>();

        static Sim LmNpc(Service service, Sim near)
        {
            SimDescription d = Service.CreateSimDescription(service, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            Sim s = service.CreateNpcSim(d, near.Position);
            if (s != null) sLmSims.Add(s);
            return s;
        }

        static string LmCounts(GameObject o, InteractionDefinition[] defs, out int low, out int high)
        {
            string line = "";
            low = 99; high = 0;
            foreach (InteractionDefinition d in defs)
            {
                int n = LmCount(o, d);
                if (n < low) low = n;
                if (n > high) high = n;
                line += (line.Length == 0 ? "" : "/") + n;
            }
            return line;
        }

        // Entries after EA's step, after a load without the fix's step, after that step. dead: all missing; alive: each there once.
        static string LmOne(string name, GameObject o, ref int dead, ref int alive, ref int wrong, params InteractionDefinition[] defs)
        {
            int low, high, was, none;
            string fresh = LmCounts(o, defs, out was, out high);
            foreach (InteractionDefinition d in defs) while (LmCount(o, d) > 0) o.RemoveInteractionByType(d);
            string gone = LmCounts(o, defs, out low, out none);
            LmLoaded(null, null);
            LmLoaded(null, null);
            string after = LmCounts(o, defs, out low, out high);
            if (was < 1 || none != 0) wrong++;
            else if (high == 0) dead++;
            else if (low == 1 && high == 1) alive++;
            else wrong++;
            return name + ": EA " + fresh + ", loaded " + gone + ", after the step " + after + "; ";
        }

        static string LmVerdict(int dead, int alive, int wrong)
        {
            return "verdict: " + (wrong > 0 || dead + alive == 0 ? "WRONG" : alive == 0 ? "BROKEN" : dead == 0 ? "FIXED" : "WRONG");
        }

        static BonehildaSituation LmMaid(Sim me)
        {
            Sim maid = LmNpc(PizzaDelivery.Instance, me);
            if (maid == null) return null;
            maid.Autonomy.IncrementAutonomyDisabled();  // BonehildaCoffin.SpawnBonehilda does this just before
            BonehildaSituation s = BonehildaSituation.Create(me.LotHome, maid);
            sLmMade.Add(s);
            return s;
        }

        static Sim sLmArtist;  // made one step before "force": the fix finds performers by EA's search, which does not know a Sim made in the same step

        static string LmArtist(Sim me)
        {
            PerformerBase artists = (PerformerBase)Singer.Instance ?? Magician.Instance;
            if (artists == null) return "performer ready: no performers in this game";
            sLmArtist = LmNpc(artists, me);
            if (sLmArtist != null) sLmArtist.Autonomy.IncrementAutonomyDisabled();
            return "performer ready: " + (sLmArtist != null);
        }

        static string LmForce(Sim me)
        {
            if (PizzaDelivery.Instance == null) return "no pizza service; verdict: SETUP";
            int dead = 0, alive = 0, wrong = 0;
            Sim w = LmNpc(PizzaDelivery.Instance, me);
            if (w == null) return "no service Sim could be made; verdict: SETUP";
            PizzaDeliverySituation pizza = new PizzaDeliverySituation(PizzaDelivery.Instance, me.LotHome, w, 0);
            sLmMade.Add(pizza);
            pizza.SetState(new PizzaDeliverySituation.Waiting(pizza));
            string line = LmOne("pizza", w, ref dead, ref alive, ref wrong, PizzaDeliverySituation.ReceivePizza.Singleton);
            w.RemoveInteractionByType(PizzaDeliverySituation.ReceivePizza.Singleton);
            pizza.DeliveredPizza = true;
            LmLoaded(null, null);
            bool stays = LmCount(w, PizzaDeliverySituation.ReceivePizza.Singleton) == 0;
            if (!stays) wrong++;
            line += "handed over stays out " + stays + "; ";

            BonehildaSituation maid = LmMaid(me);
            if (maid == null) return line + "no Bonehilda; verdict: SETUP";
            maid.SetState(new BonehildaSituation.Working(maid));
            line += LmOne("bonehilda", maid.Bonehilda, ref dead, ref alive, ref wrong, BonehildaCoffin.ChatWithBonehilda.Singleton, BonehildaCoffin.DismissBonehildaSim.Singleton, BonehildaCoffin.ChillOut.Singleton);

            PerformerBase artists = (PerformerBase)Singer.Instance ?? Magician.Instance;
            if (artists == null) return line + "no performers in this game; " + LmVerdict(dead, alive, wrong);
            Sim a = sLmArtist;
            bool found = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (object.ReferenceEquals(s, a)) found = true;
            if (!found) return line + "the performer is not known to the world yet; verdict: SETUP";
            line += LmOne("street performer", a, ref dead, ref alive, ref wrong, PerformerSituation.AutonomouslyDecideToStartShow.Singleton);
            Service made = me.SimDescription.CreatedByService;
            int had = LmCount(me, PerformerSituation.AutonomouslyDecideToStartShow.Singleton);
            me.SimDescription.CreatedByService = artists;  // a performer who lives with a family
            try { LmLoaded(null, null); }
            finally { me.SimDescription.CreatedByService = made; }
            bool family = LmCount(me, PerformerSituation.AutonomouslyDecideToStartShow.Singleton) == had;
            if (!family) wrong++;
            line += "family Sim stays out " + family + "; ";
            PerformerSituation show = new PerformerSituation(artists, me.LotHome, a, 0, artists.JigName, artists.TargetRoutingSlot);
            sLmMade.Add(show);
            LmLoaded(null, null);
            bool early = LmCount(a, PerformerSituation.Watch.Singleton) == 0;
            if (!early) wrong++;
            ((LmVoid)Bind(typeof(LmVoid), show, typeof(PerformerSituation).GetMethod("PrepareShow", kInstAll)))();
            line += "no Watch before the show " + early + "; " + LmOne("show", a, ref dead, ref alive, ref wrong, PerformerSituation.Watch.Singleton);
            return line + LmVerdict(dead, alive, wrong);
        }

        static string sLmStage = "";  // how far "patient" got, for a failure line

        static string LmPatient(Sim me)
        {
            sLmStage = "job";
            Medical m = me.Occupation as Medical;
            if (m == null)
            {
                Career c = CareerManager.GetStaticCareer(OccupationNames.Medical);
                if (c == null || c.Locations == null || c.Locations.Count == 0) return "no hospital in this town; verdict: SETUP";
                AcquireOccupationParameters job = new AcquireOccupationParameters(OccupationNames.Medical, c.Locations[0], false, false);
                job.ForceAutomaticChange = true;  // no question to the player: this step may not wait
                me.AcquireOccupation(job);
                m = me.Occupation as Medical;
                if (m == null) return "the Sim did not get the job; verdict: SETUP";
            }
            sLmStage = "house call";
            // EA gives no second house call on the same day: the arm "off" leaves its call open and "on" goes on with it.
            bool made = false;
            MedicalJob call = LmCall(m);
            if (call == null)
            {
                for (int i = 0; i < 20 && !made; i++) made = m.InitiateHouseCall();  // EA picks a lot at random
                call = LmCall(m);
            }
            else if (call.HasBeenSetup && call.TargetSim != null)
                foreach (Sim s in new Sim[] { call.TargetSim, me }) if (LmCount(s, Medical.GiveFollowUpExamInteraction.Singleton) == 0) s.AddInteraction(Medical.GiveFollowUpExamInteraction.Singleton);  // as SetupTasks did
            if (call == null) return "no house call (made " + made + "); verdict: SETUP";
            sLmStage = "tasks";
            if (!call.HasBeenSetup) call.SetupTasks();
            if (call.TargetSim == null || call.PendingTasks == null) return "a house call without a patient; verdict: SETUP";
            Sim p = call.TargetSim;
            sLmStage = "menus";
            int dead = 0, alive = 0, wrong = 0;
            string line = LmOne("patient", p, ref dead, ref alive, ref wrong, Medical.GiveFollowUpExamInteraction.Singleton);
            line += LmOne("doctor", me, ref dead, ref alive, ref wrong, Medical.GiveFollowUpExamInteraction.Singleton);
            if (!ShortcutOn("loadmenus")) return line + "call left open; " + LmVerdict(dead, alive, wrong);
            m.PerformedFollowUp(false);  // EA's end of the examination: the task is done
            call.OnTaskComplete(TaskId.HouseCall, null);  // EA does this only for a doctor who stands on the lot; nothing happens the second time
            p.RemoveInteractionByType(Medical.GiveFollowUpExamInteraction.Singleton);
            me.RemoveInteractionByType(Medical.GiveFollowUpExamInteraction.Singleton);
            LmLoaded(null, null);
            bool stays = LmCount(p, Medical.GiveFollowUpExamInteraction.Singleton) == 0;
            if (!stays) wrong++;
            return line + "examined stays out " + stays + "; " + LmVerdict(dead, alive, wrong);
        }

        static MedicalJob LmCall(Medical m)
        {
            MedicalJob call = null;
            if (m.Jobs != null) foreach (Job j in m.Jobs) if (j.Id == JobId.HouseCall && (!j.HasBeenSetup || (j.PendingTasks != null && j.PendingTasks.Contains(TaskId.HouseCall)))) call = j as MedicalJob;
            return call;
        }

        static string LmClean()
        {
            int n = 0, bad = 0;
            foreach (Situation s in sLmMade)
                try { if (!s.SituationExited) s.Exit(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sLmMade.Clear();
            foreach (Sim s in sLmSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); if (d != null) d.Dispose(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sLmSims.Clear();
            return "Sims taken away " + n + ", failed " + bad;
        }

        static string LmResult(string name, int slot)
        {
            int[] c = PatchCounters();
            return name + " result (switch " + (ShortcutOn(name) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
        }

        public static object LoadMenusCheck(string what)
        {
            string line = "loadmenus " + what + " (switch " + (ShortcutOn("loadmenus") ? "on" : "off") + "): ";
            try
            {
                Sim me = Sim.ActiveActor;
                if (what == "result") line = LmResult("loadmenus", kLmWould);
                else if (what == "clean") line += LmClean();
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "force")
                {
                    for (int i = 0; i < 3; i++) PatchCounters()[kLmWould + i] = 0;
                    line += LmForce(me);
                }
                else if (what == "artist") line += LmArtist(me);
                else if (what == "patient") line += LmPatient(me);
                else line += "unknown word; verdict: SETUP";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + (what == "patient" ? " at " + sLmStage : "") + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string BspForce(Sim me)
        {
            if (PizzaDelivery.Instance == null) return "no service; verdict: SETUP";
            BonehildaSituation s = LmMaid(me);
            if (s == null) return "no service Sim could be made; verdict: SETUP";
            Situation step = s.GetLeaf();
            if (!(step is BonehildaSituation.Spawn)) return "the first step is not Spawn; verdict: SETUP";
            AlarmHandle h = (AlarmHandle)sBspAlarm.GetValue(step);
            bool ticking = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
            int[] c = PatchCounters();
            BspLoaded(null, null);
            bool early = s.GetLeaf() == step && c[kBspWould] + c[kBspWould + 1] == 0;  // a running alarm is EA's to finish
            AlarmManager.Global.RemoveAlarm(h);  // what AlarmManager.Write does to a NeverPersisted alarm
            s.Bonehilda.SetOpacity(0f, 0f);
            bool held = s.Bonehilda.Autonomy.AutonomyDisabled;
            BspLoaded(null, null);
            BspLoaded(null, null);
            bool works = s.GetLeaf() is BonehildaSituation.Working, free = !s.Bonehilda.Autonomy.AutonomyDisabled;
            int menu = LmCount(s.Bonehilda, BonehildaCoffin.DismissBonehildaSim.Singleton);
            string line = "alarm at first " + ticking + ", left alone while it runs " + early + ", autonomy off " + held + "; after the load works " + works + ", autonomy on " + free + ", Dismiss entries " + menu + "; ";
            bool still = s.GetLeaf() == step;
            return line + "verdict: " + (!ticking || !early || !held ? "SETUP" : still && !free ? "BROKEN" : works && free && menu == 1 ? "FIXED" : "WRONG");
        }

        public static object BonehildaSpawnCheck(string what)
        {
            string line = "bonehildaspawn " + what + " (switch " + (ShortcutOn("bonehildaspawn") ? "on" : "off") + "): ";
            try
            {
                Sim me = Sim.ActiveActor;
                if (what == "result") line = LmResult("bonehildaspawn", kBspWould);
                else if (what == "clean") line += LmClean();
                else if (sBspAlarm == null || me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) PatchCounters()[kBspWould + i] = 0;
                    line += BspForce(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }
    }
}
