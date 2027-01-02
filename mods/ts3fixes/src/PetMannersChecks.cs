using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace.Enums;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using GF = Sims3.Gameplay.GlobalFunctions;

namespace Ts3Fixes
{
    // Harness check of PetManners.cs (docs/12776). "make": the animals and the woman a check needs, as members of the played family for the time of the test, in the yard of
    // its home. "force": real orders in their queues, read while they run (mountspot: the game's own two calls for the ways to the mount place). "clean" takes all away.
    // "make" and "force" run in a task of their own: ask again until the answer is there. No clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        delegate string PmnStep();

        const string kPmnName = "Pmntester";
        static readonly List<SimDescription> sPmnMade = new List<SimDescription>();
        static string sPmnSaid = "", sPmnAsked = "", sPmnCleanKey;
        static bool sPmnBusy;
        static SocialJigTwoPersonMountHorse sPmnJig;
        // what was seen while an order ran
        static bool sPmnSawFail, sPmnSawOther, sPmnSawPlay;

        static Sim PmnSim(int i) { return i < sPmnMade.Count ? sPmnMade[i].CreatedSim : null; }

        static object PmnCheck(string sw, string what, int slot, PmnStep make, PmnStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                return head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            }
            if (sPmnBusy)
            {
                if (what == "clean") sPmnCleanKey = key;
                return head + "running";
            }
            if (sPmnAsked == key) return head + sPmnSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, clean or result";
            sPmnBusy = true;
            PmnStep step = what == "make" ? make : what == "force" ? force : PmnClean;
            Simulator.AddObject(new LoopTask(delegate { PmnRun(head, key, what, slot, step); }));
            return head + "running";
        }

        static void PmnRun(string head, string key, string what, int slot, PmnStep step)
        {
            string r = "stopped";
            try
            {
                if (what == "make") PmnClean();
                if (what == "force") for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                r = step();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally
            {
                sPmnSaid = r;
                sPmnAsked = key;
                if (sPmnCleanKey != null)
                {
                    sPmnAsked = sPmnCleanKey;
                    sPmnCleanKey = null;
                    sPmnSaid = PmnClean();
                }
                sPmnBusy = false;
            }
            DiagLine(head + r);
        }

        static string PmnClean()
        {
            int bad = 0, n = sPmnMade.Count;
            string who = "";
            for (int i = 0; i < n; i++)
                try
                {
                    SimDescription d = sPmnMade[i];
                    Sim s = d.CreatedSim;
                    if (s != null && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    ulong id = d.SimDescriptionId;
                    if (d.IsValidDescription) d.Dispose(true, false, false);  // the acquaintances with the family go with it
                    MiniSimDescription.RemoveMSD(id);                         // and the short record Household.Add made
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; who += " " + e.GetType().Name + " " + e.Message; }
            sPmnMade.Clear();
            sPmnWatch = 0;
            if (sPmnJig != null) { sPmnJig.Destroy(); sPmnJig = null; }
            return "taken away " + n + ", failed " + bad + who;
        }

        static SimDescription PmnBeing(char kind)
        {
            if (kind == 'W') return Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            CASAgeGenderFlags species = kind == 'H' ? CASAgeGenderFlags.Horse : kind == 'C' ? CASAgeGenderFlags.Cat : kind == 'L' ? CASAgeGenderFlags.LittleDog : CASAgeGenderFlags.Dog;
            return GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
        }

        // The open place of the home lot that is farthest from its middle.
        static Vector3 PmnYard(Lot home)
        {
            Vector3 mid = home.Position, best = Vector3.Invalid;
            float far = 0f;
            for (int r = 6; r <= 30; r += 3)
                for (int i = 0; i < 16; i++)
                {
                    float x = mid.x + r * (float)Math.Cos(i * Math.PI / 8.0), z = mid.z + r * (float)Math.Sin(i * Math.PI / 8.0);
                    Vector3 at = new Vector3(x, World.GetLevelHeight(x, z, 0), z);
                    if (r <= far || LotManager.GetLotAtPoint(at) != home || !World.IsPositionOutside(at) || SeasonsManager.IsShelteredFromPrecipitation(at)) continue;
                    World.FindGoodLocationParams p = new World.FindGoodLocationParams(at);
                    Vector3 pos, fwd;
                    if (sPmnMade.Count > 0 && sPmnMade[0].CreatedSim != null && (!GF.FindGoodLocation(sPmnMade[0].CreatedSim, p, out pos, out fwd) || PmnFlat(pos, at) > 2f)) continue;
                    far = r;
                    best = at;
                }
            return best;
        }

        // W woman, H horse, C cat, L small dog, D large dog.
        static string PmnMake(string kinds)
        {
            Household family = Household.ActiveHousehold;
            Lot home = family == null ? null : family.LotHome;
            if (home == null) return "the played family has no home; verdict: SETUP";
            string line = "";
            bool all = true;
            for (int i = 0; i < kinds.Length; i++)
            {
                SimDescription d = PmnBeing(kinds[i]);
                d.FirstName = "Pmn" + kinds[i] + i;
                d.LastName = kPmnName;
                family.Add(d);
                sPmnMade.Add(d);
                Sim s = d.Instantiate(home.EntryPoint());
                if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            }
            Vector3 yard = PmnYard(home);
            if (yard == Vector3.Invalid) return "no open place on the home lot; verdict: SETUP";
            for (int i = 0; i < kinds.Length; i++)
            {
                Sim s = PmnSim(i);
                bool put = s != null && GF.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(yard), false);
                all &= put && s.LotCurrent == home;
                line += kinds[i] + " placed " + put + " at home " + (s != null && s.LotCurrent == home) + ", ";
            }
            return line + PmnFlat(yard, home.Position).ToString("0") + " m from the middle, ready " + all;
        }

        static string PmnGone(int want)
        {
            for (int i = 0; i < want; i++) if (PmnSim(i) == null || PmnSim(i).HasBeenDestroyed || PmnSim(i).InteractionQueue == null) return "test animal " + i + " is not there, \"make\" comes first; verdict: SETUP";
            return null;
        }

        // A short wait on the game's clock, at most so many turns of this task.
        static void PmnPause(float minutes)
        {
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 20000 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < minutes; i++) Simulator.Sleep(0u);
        }

        // Runs an order through the Sim's own queue and waits for its end. Seen on the way: a failed walk of this Sim, another order in its queue.
        static bool PmnThrough(Sim s, InteractionInstance order, InteractionInstance other, float minutes)
        {
            sPmnSawFail = sPmnSawOther = false;
            s.InteractionQueue.CancelAllInteractions();
            PmnPause(1f);
            if (!s.InteractionQueue.AddNext(order)) return false;
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 100000 && s.InteractionQueue != null && SimClock.ElapsedTime(TimeUnit.Minutes, t) < minutes; i++)
            {
                if (s.HasExitReason(ExitReason.RouteFailed)) sPmnSawFail = true;
                if (other != null && s.InteractionQueue.HasInteraction(other)) { sPmnSawOther = true; return true; }
                if (!s.InteractionQueue.HasInteraction(order)) return true;
                Simulator.Sleep(0u);
            }
            return false;
        }

        // ---- petstorm ----
        static string sPmnLine;
        static Vector3 sPmnWas;

        static bool PmnScare(Sim s, IGameObject by, PetStartleReactionType type, bool run)
        {
            InteractionInstance order = new Sim.PetStartle.Definition(type, run, false).CreateInstance(by, s, new InteractionPriority(InteractionPriorityLevel.High), true, false);
            sPmnWas = s.Position;
            return PmnThrough(s, order, null, 60f);
        }

        static string PmnStormForce()
        {
            string miss = PmnGone(3);
            if (miss != null) return miss;
            Lot home = Household.ActiveHousehold.LotHome;
            // a curious cat
            bool ran = PmnScare(PmnSim(0), home, PetStartleReactionType.CatDogCurious, false);
            bool failed = sPmnSawFail;
            sPmnLine = "cat looks up, order ended " + ran + ", a walk failed " + failed;
            // an aggressive small dog with its back to the middle
            Sim dog = PmnSim(1);
            Vector3 mid = home.Position - dog.Position;
            mid.y = 0f;
            mid = mid.Normalize();
            dog.SetForward(-mid);
            bool barked = PmnScare(dog, home, PetStartleReactionType.CatDogAggressive, false);
            bool turned = dog.ForwardVector * mid > 0.5f;
            sPmnLine += "; small dog barks, order ended " + barked + ", turned to the middle of the lot " + turned;
            // a frightened dog that runs
            bool fled = PmnScare(PmnSim(2), home, PetStartleReactionType.CatDogCoward, true);
            float way = PmnFlat(PmnSim(2).Position, sPmnWas);
            bool away = !sPmnSawFail && way > 3.5f;
            sPmnLine += "; dog runs, order ended " + fled + ", from its place " + way.ToString("0.0") + " m, from the middle " + PmnFlat(sPmnWas, home.Position).ToString("0.0") + " to " + PmnFlat(PmnSim(2).Position, home.Position).ToString("0.0") + " m, under a roof " + SeasonsManager.IsShelteredFromPrecipitation(PmnSim(2));
            // control: a real thing, here the woman of the test
            sPmnWatch = PmnSim(0).ObjectId.Value;
            sPmnWatched = 0;
            bool real = PmnScare(PmnSim(0), PmnSim(3), PetStartleReactionType.CatDogCurious, false) && sPmnWatched == 0;
            sPmnLine += "; a person as the cause left to the game " + real;
            if (!ran || !barked || !fled || !real) return sPmnLine + "; verdict: SETUP";
            bool on = ShortcutOn("petstorm");
            return sPmnLine + "; verdict: " + (failed && turned && !on ? "BROKEN" : failed || turned || !away ? "WRONG" : on ? "FIXED" : "NOBUG");
        }

        // ---- mountspot ----

        // Lays the jig where the horse cannot walk to, as the game's search does behind a hedge: in the air, under the ground or in the corner of the map.
        static bool PmnBadPlace(Sim horse)
        {
            Vector3 h = horse.Position;
            for (int i = 0; i < 3; i++)
            {
                sPmnJig.SetPosition(i == 0 ? new Vector3(h.x + 3f, h.y + 4f, h.z) : i == 1 ? new Vector3(h.x + 3f, h.y - 8f, h.z) : new Vector3(3f, World.GetTerrainHeight(3f, 3f), 3f));
                sPmnJig.SetForward(horse.ForwardVector);
                sPmnJig.AddToWorld();
                Simulator.Sleep(0u);
                if (!PmnHorseGoes(sPmnJig, horse)) return true;
            }
            return false;
        }

        static string PmnSpotForce()
        {
            string miss = PmnGone(2);
            if (miss != null) return miss;
            Sim horse = PmnSim(0), rider = PmnSim(1);
            int[] c = PatchCounters();
            if (sPmnJig != null) sPmnJig.Destroy();
            sPmnJig = GF.CreateObjectOutOfWorld("horseMountDismountJig", ProductVersion.EP5) as SocialJigTwoPersonMountHorse;
            if (sPmnJig == null) return "no mount jig, Pets is not installed; verdict: SETUP";
            sPmnJig.RegisterParticipants(rider, horse);
            // a good place first: the game's own, left alone
            sPmnWatch = sPmnJig.ObjectId.Value;
            sPmnWatched = 0;
            bool laid = sPmnJig.EnsurePlacement(rider, horse);
            Vector3 was = sPmnJig.Position;
            Route a = sPmnJig.RouteToJigA(rider, horse.ObjectId, Vector3.Invalid), b = sPmnJig.RouteToJigB(horse, rider.ObjectId);
            bool good = laid && a.PlanResult.Succeeded() && b.PlanResult.Succeeded() && PmnFlat(was, sPmnJig.Position) < 0.01f && sPmnWatched == 0;
            bool bad = PmnBadPlace(horse);
            was = sPmnJig.Position;
            a = sPmnJig.RouteToJigA(rider, horse.ObjectId, Vector3.Invalid);
            b = sPmnJig.RouteToJigB(horse, rider.ObjectId);
            bool both = a.PlanResult.Succeeded() && b.PlanResult.Succeeded(), moved = PmnFlat(was, sPmnJig.Position) > 0.5f || Math.Abs(was.y - sPmnJig.Position.y) > 0.5f;
            bool inYard = World.IsPositionOutside(sPmnJig.Position);
            string line = "good place left alone " + good + "; horse cannot walk to the second place " + bad + "; both can mount " + both + ", place moved " + moved + ", now " + PmnFlat(sPmnJig.Position, horse.Position).ToString("0.0") + " m from the horse, outdoors " + inYard + ", none found " + c[kPmnSpot + 3];
            sPmnJig.Destroy();
            sPmnJig = null;
            if (!good || !bad) return line + "; verdict: SETUP";
            bool on = ShortcutOn("mountspot");
            return line + "; verdict: " + (!on ? both ? "NOBUG" : "BROKEN" : both && moved && inYard ? "FIXED" : "WRONG");
        }

        // ---- followanswer ----

        // The dog follows the woman and has asked; the woman's order to answer runs through her queue. Was the answer put there?
        static string PmnAsk(Sim dog, Sim her, bool gaveUp)
        {
            InteractionInstance follow = new Sim.PetFollow.Definition(1f, 3f, 60f, null).CreateInstance(her, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            dog.InteractionQueue.CancelAllInteractions();
            PmnPause(1f);
            if (!dog.InteractionQueue.AddNext(follow)) return "follow refused";
            PmnPause(2f);
            if (!dog.InteractionQueue.HasInteraction(follow)) return "follow ended early";
            InteractionInstance answer = new SocialInteractionA.Definition("PraisePet", new string[0], null, false).CreateInstance(dog, her, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionDefinition ask = (InteractionDefinition)sPmnReactDef.GetConstructor(new Type[] { typeof(InteractionInstance), typeof(InteractionInstance) }).Invoke(new object[] { answer, follow });
            InteractionInstance request = ask.CreateInstance(dog, her, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (gaveUp)
            {
                dog.InteractionQueue.CancelInteraction(follow, false);
                for (int i = 0; i < 20000 && dog.InteractionQueue.HasInteraction(follow); i++) Simulator.Sleep(0u);
                if (dog.InteractionQueue.HasInteraction(follow)) return "follow does not end";
            }
            bool ended = PmnThrough(her, request, answer, 30f);
            bool pushed = sPmnSawOther;
            her.InteractionQueue.CancelAllInteractions();
            dog.InteractionQueue.CancelAllInteractions();
            PmnPause(2f);
            return !ended ? "request did not run" : pushed ? "answered" : "left out";
        }

        static string PmnAnswerForce()
        {
            string miss = PmnGone(2);
            if (miss != null) return miss;
            string stays = PmnAsk(PmnSim(0), PmnSim(1), false), gone = PmnAsk(PmnSim(0), PmnSim(1), true);
            string line = "dog still follows: " + stays + "; dog gave up: " + gone;
            if (stays != "answered" || (gone != "answered" && gone != "left out")) return line + "; verdict: SETUP";
            bool on = ShortcutOn("followanswer");
            return line + "; verdict: " + (gone == "left out" ? on ? "FIXED" : "NOBUG" : on ? "WRONG" : "BROKEN");
        }

        // ---- horseplayno ----

        static string PmnRomp(Sim a, Sim b, float liking, out bool refused, out bool ended)
        {
            Relationship.Get(a, b, true).LTR.SetLiking(liking);
            b.InteractionQueue.CancelAllInteractions();
            a.BuffManager.RemoveElement(BuffNames.AmusedWithTimeout);
            b.BuffManager.RemoveElement(BuffNames.AmusedWithTimeout);
            a.InteractionQueue.CancelAllInteractions();
            PmnPause(1f);
            sPmnSawPlay = false;
            InteractionInstance order = Sim.Horseplay.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            refused = ended = false;
            if (!a.InteractionQueue.AddNext(order)) return "order refused by its test";
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 100000 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < 90f; i++)
            {
                InteractionInstance half = b.CurrentInteraction;
                if (half != null && half.GetType() == sPmnPlayB && half.mCurrentStateMachine != null) sPmnSawPlay = true;
                if (order.IsRejected) refused = true;
                if (!a.InteractionQueue.HasInteraction(order) && (half == null || half.GetType() != sPmnPlayB)) { ended = true; break; }
                Simulator.Sleep(0u);
            }
            return "refused " + refused + ", the asked horse plays " + sPmnSawPlay + ", amused " + b.BuffManager.HasElement(BuffNames.AmusedWithTimeout);
        }

        static string PmnPlayForce()
        {
            string miss = PmnGone(2);
            if (miss != null) return miss;
            Sim a = PmnSim(0), b = PmnSim(1);
            bool no, no2, end, end2;
            string bad = PmnRomp(a, b, -10f, out no, out end);
            bool played = sPmnSawPlay, amused = b.BuffManager.HasElement(BuffNames.AmusedWithTimeout);
            string good = PmnRomp(a, b, 30f, out no2, out end2);
            bool control = end2 && !no2 && sPmnSawPlay && b.BuffManager.HasElement(BuffNames.AmusedWithTimeout);
            string line = "liking -10: " + bad + ", ended " + end + "; liking 30: " + good + ", ended " + end2;
            if (!no || !end || !control) return line + "; verdict: SETUP";
            bool on = ShortcutOn("horseplayno");
            return line + "; verdict: " + (!played && !amused ? on ? "FIXED" : "NOBUG" : on ? "WRONG" : "BROKEN");
        }

        public static object PetStormCheck(string what) { return PmnCheck("petstorm", what, kPmnStorm, delegate { return PmnMake("CLDW"); }, PmnStormForce); }
        public static object MountSpotCheck(string what) { return PmnCheck("mountspot", what, kPmnSpot, delegate { return PmnMake("HW"); }, PmnSpotForce); }
        public static object FollowAnswerCheck(string what) { return PmnCheck("followanswer", what, kPmnAnswer, delegate { return PmnMake("DW"); }, PmnAnswerForce); }
        public static object HorseplayNoCheck(string what) { return PmnCheck("horseplayno", what, kPmnPlay, delegate { return PmnMake("HH"); }, PmnPlayForce); }
    }
}
