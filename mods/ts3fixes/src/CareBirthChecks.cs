using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Harness checks of CareBirth.cs (docs/12666). Test game only, never saved. Every Sim is made for the test; "clean" takes them away some seconds later.
    // sitterchat: a sitter, a lonely toddler and a lonely child; EA's method for one after the other, as EA's own loop does.
    //   With a core mod that passes toddlers over already (simler90's), EA's rule is worked out here and only our part answers: a SIMULATED proof, and the line says so.
    // litterbroken: a mother dog, EA's pregnancy and EA's litter; the clean-up of a birth whose litter is there and whose loop has not run.
    // alienbabyback: a man, alien babies of the alien household and EA's clean-up of the birth: once without the baby in his arms (the put-down can't be ordered), once with
    //   it (the put-down is ordered and then cancelled), and once with a baby of his own household. "later" reads who is still there.
    public static partial class Fixes
    {
        delegate string CbhStep(Sim me);
        delegate void CbhVoid();
        delegate List<Sim> CbhLitter(float mood, bool interactive, bool home);
        static readonly List<Sim> sCbhSims = new List<Sim>();
        static readonly List<Household> sCbhHomes = new List<Household>();
        const CASAgeGenderFlags kCbhMale = CASAgeGenderFlags.Male, kCbhFemale = CASAgeGenderFlags.Female;

        static object CbhCheck(string sw, string what, int slot, Type hook, string step, CbhStep run)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += CbhClean();
                else if (EpSwapCount(hook) == 0) line += "the hook is not installed; verdict: SETUP";
                else if (me == null || me.LotHome == null || me.Household == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (run == null) line += "unknown word; verdict: SETUP";
                else
                {
                    if (what == step) for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += run(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string CbhClean()
        {
            int n = 0, bad = 0;
            foreach (Sim s in sCbhSims)
                try
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    SimDescription d = s.SimDescription;
                    s.Destroy();
                    if (d != null) { if (d.Household != null) d.Household.RemoveSimKeepHousehold(d); d.Dispose(); }
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sCbhSims.Clear();
            foreach (Household h in sCbhHomes)
                try { h.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sCbhHomes.Clear();
            return "Sims taken away " + n + ", failed " + bad;
        }

        static Sim CbhNpc(Service service, Sim near, CASAgeGenderFlags gender)
        {
            Sim s = service.CreateNpcSim(Service.CreateSimDescription(service, CASAgeGenderFlags.YoungAdult, gender), near.Position);
            if (s == null) return null;
            sCbhSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim CbhIn(Household h, SimDescription d, Sim near)
        {
            h.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s == null) return null;
            sCbhSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Household CbhHome()
        {
            Household h = Household.Create();
            h.Name = "Test";
            sCbhHomes.Add(h);
            return h;
        }

        static int CbhOrders(Sim s, InteractionDefinition d)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.InteractionDefinition != null && i.InteractionDefinition.GetType() == d.GetType()) n++;
            return n;
        }

        // ---- sitterchat

        static bool CbhLonely(Sim s)
        {
            for (float v = -99f; v < 0f; v += 5f)
            {
                s.Motives.SetValue(CommodityKind.Social, v);
                if (s.Motives.IsLonely()) return true;
            }
            return false;
        }

        // EA's rule for a lonely toddler, for a game whose core mod has replaced it; only our part answers.
        static bool CbhEaTurn(Sim sitter, Sim toddler, SocialInteractionA.Definition talk)
        {
            bool chat;
            if (CbhPassOver(sitter, toddler, false, false, out chat) || !chat) return false;
            sitter.AddExitReason(ExitReason.Finished);
            sitter.InteractionQueue.AddNext(talk.CreateInstance(toddler, sitter, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior, 1f), true, true));
            PatchCounters()[kCbhSitter]++;
            return true;
        }

        static string CbhSitterForce(Sim me)
        {
            if (Babysitter.Instance == null) return "no babysitters in this town; verdict: SETUP";
            Sim sitter = CbhNpc(Babysitter.Instance, me, kCbhFemale);
            Household h = CbhHome();
            Sim toddler = CbhIn(h, Genetics.MakeSim(CASAgeGenderFlags.Toddler), me), child = CbhIn(h, Genetics.MakeSim(CASAgeGenderFlags.Child), me);
            if (sitter == null || toddler == null || child == null) return "the Sims could not be made; verdict: SETUP";
            child.Motives.SetValue(CommodityKind.Hunger, 90f);  // else the sitter cooks for the child first
            bool lonely = CbhLonely(toddler) && CbhLonely(child);
            if (!lonely || child.Motives.IsHungry() || !CbhWantsChat(sitter, toddler, false, false)) return "nobody is lonely, or the child is hungry; verdict: SETUP";
            SocialInteractionA.Definition chat = new SocialInteractionA.Definition("Chat", new string[0], null, false);
            bool core = !CbhSitterHook.AttendOrig(sitter, toddler, false, false);  // the game's own method, without our hook
            sitter.RemoveExitReason(ExitReason.Finished);
            // beside such a mod the real method, hook and all, must leave her alone in both arms
            bool twice = core && (Babysitter.AttendToNeedsOfSim(sitter, toddler, false, false) || sitter.HasExitReason(ExitReason.Finished));
            sitter.RemoveExitReason(ExitReason.Finished);
            bool busyKept = !Babysitter.AttendToNeedsOfSim(sitter, toddler, true, false) && !Babysitter.AttendToNeedsOfSim(sitter, toddler, false, true) && !sitter.HasExitReason(ExitReason.Finished);
            // EA's loop over the children of the house: the first one who is "attended to" ends it
            bool little = core ? CbhEaTurn(sitter, toddler, chat) : Babysitter.AttendToNeedsOfSim(sitter, toddler, false, false);
            bool broken = sitter.HasExitReason(ExitReason.Finished);
            int talks = CbhOrders(sitter, chat);
            bool turn = false;
            if (!little) turn = Babysitter.AttendToNeedsOfSim(sitter, child, false, false);
            sitter.RemoveExitReason(ExitReason.Finished);
            bool older = turn || Babysitter.AttendToNeedsOfSim(sitter, child, false, false);  // the child alone, as before
            sitter.RemoveExitReason(ExitReason.Finished);
            string v = twice || !busyKept || !older || talks != 0 ? "WRONG" : little && broken && !turn ? "BROKEN" : !little && !broken && turn ? "FIXED" : "WRONG";
            return "a core mod has the rule already " + core + (core ? " (the game's rule is worked out here, simulated; she is called away by the real method " + twice + ")" : "") + "; lonely toddler: work broken off " + broken + ", chats ordered " + talks + "; the older child gets a turn " + turn + ", is talked to when alone " + older + "; verdict: " + v;
        }

        public static object SitterChatCheck(string what) { return CbhCheck("sitterchat", what, kCbhSitter, typeof(CbhSitterHook), "force", what == "force" ? new CbhStep(CbhSitterForce) : null); }

        // ---- litterbroken

        static string CbhLitterForce(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
            Household h = CbhHome();
            Sim mom = CbhIn(h, GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, kCbhFemale, CASAgeGenderFlags.Dog), me), dad = CbhIn(h, GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, kCbhMale, CASAgeGenderFlags.Dog), me);
            if (mom == null || dad == null) return "the dogs could not be made; verdict: SETUP";
            SimDescription d = mom.SimDescription;
            PetPregnancy p = new PetPregnancy(mom, dad.SimDescription);
            d.Pregnancy = p;
            d.SetPetPregnant(true);
            bool before = d.IsPregnant && d.IsVisuallyPregnant;
            CbhLoaded(null, null);
            bool keeps = d.IsVisuallyPregnant;  // a real pregnancy is not touched by the repair after a load
            List<Sim> pups;
            bool yield = Simulator.YieldingDisabled;
            try
            {
                Simulator.YieldingDisabled = true;  // as EA does for a pet that is not played
                pups = ((CbhLitter)Bind(typeof(CbhLitter), p, typeof(PetPregnancy).GetMethod("CreateNewborns", kInstAll)))(0f, false, true);
            }
            finally { Simulator.YieldingDisabled = yield; }
            if (pups == null || pups.Count == 0) return "no puppies; verdict: SETUP";
            sCbhSims.AddRange(pups);
            InteractionInstance birth = Pregnancy.HaveLitter.Singleton.CreateInstance(me.LotHome, mom, new InteractionPriority(InteractionPriorityLevel.Pregnancy), false, false);
            sCbhLitter.SetValue(birth, pups);
            birth.Cleanup();
            bool after = d.IsVisuallyPregnant, over = !d.IsPregnant;
            d.SetPetPregnant(true);  // an existing save with the mark left behind
            CbhLoaded(null, null);
            bool loaded = d.IsVisuallyPregnant;
            d.SetPetPregnant(false);
            return "before the birth pregnant " + before + ", kept by the repair " + keeps + "; puppies there True, birth broken off: pregnant " + !over + ", still looks pregnant " + after + "; after a load " + loaded
                + "; verdict: " + (!before || !keeps || !over ? "WRONG" : after && loaded ? "BROKEN" : !after && !loaded ? "FIXED" : "WRONG");
        }

        public static object LitterBrokenCheck(string what) { return CbhCheck("litterbroken", what, kCbhLitter, typeof(CbhLitterHook), "force", what == "force" ? new CbhStep(CbhLitterForce) : null); }

        // ---- alienbabyback

        static Sim sCbhMan;
        static readonly Sim[] sCbhBabies = new Sim[2];

        static Sim CbhBaby(Household h, Sim father)
        {
            SimDescription d = Genetics.MakeAlien(CASAgeGenderFlags.Baby, kCbhFemale, GameUtils.GetCurrentWorld(), 1f, false);
            d.LastName = father.LastName;
            father.Genealogy.AddChild(d.Genealogy);
            return CbhIn(h, d, father);
        }

        static void CbhBirthEnd(Sim man, Sim baby)
        {
            ((InteractionDefinition)sCbhBirth.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null))
                .CreateInstance(baby, man, new InteractionPriority(InteractionPriorityLevel.Pregnancy), false, false).Cleanup();
        }

        static bool CbhSentBack(Sim baby) { return CbhOrders(baby, AlienUtils.ReturnAlienBaby.Singleton) == 1; }

        static string CbhAlienForce(Sim me)
        {
            Household aliens = Household.AlienHousehold;
            if (aliens == null) return "no alien household (Seasons); verdict: SETUP";
            if (PizzaDelivery.Instance == null) return "no pizza service to take a man from; verdict: SETUP";
            Sim man = sCbhMan = CbhNpc(PizzaDelivery.Instance, me, kCbhMale);
            if (man == null) return "no man could be made; verdict: SETUP";
            Sim a = sCbhBabies[0] = CbhBaby(aliens, man), b = sCbhBabies[1] = CbhBaby(aliens, man), own = CbhBaby(man.Household, man);
            CbhBirthEnd(man, own);
            CbhBirthEnd(man, a);
            bool backA = CbhSentBack(a);
            // the second one is in his arms, so EA orders the put-down
            FieldInfo pf = typeof(Sim).GetField("mPosture", kInstAll);
            object was = pf.GetValue(man);
            bool ordered = false, waits = false;
            StateMachineClient smc = StateMachineClient.Acquire(man, "CarryToddler");
            try
            {
                pf.SetValue(man, new CarryingChildPosture(man, b, smc));
                CbhBirthEnd(man, b);
                InteractionInstance put = null;
                foreach (InteractionInstance i in man.InteractionQueue.InteractionList) if (i.InteractionDefinition == PutDownChild.Singleton && i.Target == b) put = i;
                ordered = put != null;
                waits = !CbhSentBack(b);
                if (put != null) man.InteractionQueue.CancelInteraction(put, false);
            }
            finally { pf.SetValue(man, was); if (smc != null) smc.Dispose(); }
            bool backB = CbhSentBack(b), backOwn = CbhOrders(own, AlienUtils.ReturnAlienBaby.Singleton) > 0;
            return "not in his arms: sent back " + backA + "; put-down ordered " + ordered + ", waits for it " + waits + ", cancelled: sent back " + backB + "; own baby sent back " + backOwn
                + "; verdict: " + (backOwn || !ordered || !waits ? "WRONG" : backA && backB ? "FIXED" : !backA && !backB ? "BROKEN" : "WRONG");
        }

        static string CbhAlienLater(Sim me)
        {
            if (sCbhMan == null || sCbhMan.HasBeenDestroyed || sCbhBabies[0] == null) return "\"force\" did not run; verdict: SETUP";
            int there = 0;
            foreach (Sim s in sCbhBabies) if (s != null && !s.HasBeenDestroyed) there++;
            int tied = new List<IGenealogy>(sCbhMan.Genealogy.IChildren).Count;
            return "refused babies still there " + there + " of 2, children in his family tree " + tied + " (one is his own); verdict: " + (there == 2 && tied == 3 ? "BROKEN" : there == 0 && tied == 1 ? "FIXED" : "WRONG");
        }

        public static object AlienBabyBackCheck(string what) { return CbhCheck("alienbabyback", what, kCbhAlien, typeof(CbhAlienHook), "force", what == "force" ? new CbhStep(CbhAlienForce) : what == "later" ? new CbhStep(CbhAlienLater) : null); }
    }
}
