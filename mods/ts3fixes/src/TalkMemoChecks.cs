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
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of TalkMemo.cs (docs/12760). Each makes its own Sims in the garden of the played home ("make"), runs the game's own code ("force") and takes everything
    // away ("clean"). The three words run in a task of their own; ask again until the answer is there. Stand-ins: the 30 minutes pass by moving the note, not the clock; the
    // child's "be read to" stands first in its queue for a few calls and never runs; the mare's sleep is given for a few calls. Nobody walks.
    public static partial class Fixes
    {
        delegate string TmoStep();

        static readonly List<SimDescription> sTmoMade = new List<SimDescription>();
        static Household sTmoFamily;
        static ObjectGuid sTmoUmbrella = ObjectGuid.InvalidObjectGuid;
        static string sTmoSaid = "", sTmoAsked = "";
        static bool sTmoBusy;
        static readonly FieldInfo sTmoSearch = typeof(Autonomy).GetField("mCurrentSearchType", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static object TmoCheck(string sw, string what, int slot, TmoStep make, TmoStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sTmoBusy) return head + "running";
            if (sTmoAsked == key) return head + sTmoSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, result or clean";
            sTmoBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { TmoRun(head, key, what, slot, make, force); }
                finally { sTmoBusy = false; }
            }));
            return head + "running";
        }

        static void TmoRun(string head, string key, string what, int slot, TmoStep make, TmoStep force)
        {
            string r;
            try
            {
                if (what == "clean") r = TmoClean();
                else if (what == "make") { TmoClean(); Simulator.Sleep(1u); r = make(); }
                else
                {
                    for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                    r = force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sTmoSaid = r;
            sTmoAsked = key;
            DiagLine(head + r);
        }

        static Lot TmoHome() { return Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome; }
        static Sim TmoSim(int i) { return i < sTmoMade.Count ? sTmoMade[i].CreatedSim : null; }

        // Free ground outside on the lot, near this place.
        static bool TmoPut(Sim s, Lot lot, Vector3 near)
        {
            for (int r = 0; r <= 40; r += 4)
                for (int k = 0; k < (r == 0 ? 1 : 8); k++)
                {
                    Vector3 p = near + new Vector3(r * (float)Math.Cos(k * Math.PI / 4), 0f, r * (float)Math.Sin(k * Math.PI / 4)), pos, fwd;
                    if (LotManager.GetLotAtPoint(p) != lot) continue;
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(p);
                    f.RequiredRoomID = 0;
                    f.MaximumSearchRadius = 4f;
                    if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos)) continue;
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    return true;
                }
            return false;
        }

        // played: into the played family for the time of the check. A stranger on its lot is not offered what the tuning keeps to those who live there (FoalNurse).
        static Sim TmoBorn(string first, CASAgeGenderFlags age, CASAgeGenderFlags species, bool played)
        {
            SimDescription d = species == CASAgeGenderFlags.Human ? Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                : GeneticsPet.MakeRandomPet(age, CASAgeGenderFlags.Female, species);
            if (d == null) return null;
            if (!played && sTmoFamily == null) { sTmoFamily = Household.Create(); sTmoFamily.Name = "Tmotalk"; }
            d.FirstName = first;
            d.LastName = "Tmotalk";
            (played ? Household.ActiveHousehold : sTmoFamily).Add(d);
            sTmoMade.Add(d);
            d.TraitManager.RemoveAllElements();  // no Loner, no proud pet: a trait of chance must not decide
            Lot home = TmoHome();
            Sim s = d.Instantiate(home.EntryPoint());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            Sim one = TmoSim(0);
            return TmoPut(s, home, one == null || one == s ? home.EntryPoint() : one.Position) ? s : null;
        }

        static void TmoFriends(Sim a, Sim b)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.MakeAcquaintances();
            r.LTR.SetLiking(70f);
        }

        static string TmoClean()
        {
            string bad = "";
            int n = sTmoMade.Count;
            TmoForget();
            for (int i = sTmoMade.Count - 1; i >= 0; i--)
                try
                {
                    SimDescription d = sTmoMade[i];
                    Sim s = d.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " Sim " + i + " " + e.GetType().Name; }
            sTmoMade.Clear();
            try
            {
                GameObject u = sTmoUmbrella == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject(sTmoUmbrella) as GameObject;
                if (u != null && !u.HasBeenDestroyed) { u.UnParent(); u.Destroy(); n++; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " umbrella " + e.GetType().Name; }
            sTmoUmbrella = ObjectGuid.InvalidObjectGuid;
            sTmoFamily = null;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // The Sims stand among the family and its guests. Is one of them in a talk or busy with something of somebody else? One who chooses may be busy, a partner not.
        static string TmoDisturbed(int firstPartner)
        {
            for (int i = 0; i < sTmoMade.Count; i++)
            {
                Sim s = TmoSim(i);
                if (s == null || s.HasBeenDestroyed) return "test Sim " + i + " is gone";
                if (s.Conversation != null) return s.FirstName + " is in a conversation";
                InteractionInstance head = i < firstPartner ? null : s.InteractionQueue.GetHeadInteraction();
                if (head != null) return s.FirstName + " is busy with " + head.GetType().FullName;
            }
            return null;
        }

        // Ends what others have begun with the test Sims and waits for it, ten tries.
        static string TmoCalm()
        {
            for (int k = 0; k < 10 && TmoDisturbed(0) != null; k++)
            {
                for (int i = 0; i < sTmoMade.Count; i++)
                {
                    Sim s = TmoSim(i);
                    if (s == null || s.HasBeenDestroyed) continue;
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.Conversation != null) s.SocialComponent.LeaveConversation();
                }
                Simulator.Sleep(30u);
            }
            return TmoDisturbed(0);
        }

        static string TmoNo(string why) { return why + "; verdict: SETUP"; }

        // ---- emptytalk -----------------------------------------------------------------------------------------------------

        static string TmoTalkMake()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5) || !GameUtils.IsInstalled(ProductVersion.EP8)) return "Pets and Seasons installed False, ready False";
            if (TmoHome() == null) return "a played family with a home False, ready False";
            Sim a = TmoBorn("Ada", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Human, false), dog = TmoBorn("Rex", CASAgeGenderFlags.Adult, CASAgeGenderFlags.Dog, false),
                bea = TmoBorn("Bea", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Human, false), kid = TmoBorn("Kit", CASAgeGenderFlags.Child, CASAgeGenderFlags.Human, false);
            bool all = a != null && dog != null && bea != null && kid != null;
            if (all) { TmoFriends(a, dog); TmoFriends(a, bea); TmoFriends(a, kid); TmoFriends(bea, dog); }
            return "woman " + (a != null) + ", dog " + (dog != null) + ", friend " + (bea != null) + ", child " + (kid != null) + ", ready " + all;
        }

        // Is this partner left in the choice? EA's own test, as Autonomy.CalculateScore asks it, with the mark of a running search.
        static bool TmoPicks(Sim a, Sim with, AutonomySearchType how)
        {
            object was = sTmoSearch.GetValue(a.Autonomy);
            try
            {
                sTmoSearch.SetValue(a.Autonomy, how);
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(Sim.SocializeWith.Singleton, with), a, new InteractionPriority(InteractionPriorityLevel.Autonomous), how, InteractionFlags.Autonomous);
                GreyedOutTooltipCallback tip = null;
                return Sim.SocializeWith.Singleton.Test(ref p, ref tip) == InteractionTestResult.Pass;
            }
            finally { sTmoSearch.SetValue(a.Autonomy, was); }
        }

        // Chance decides which talk, not whether there is one; asked three times to be safe.
        static bool TmoTalks(Sim a, Sim with)
        {
            for (int i = 0; i < 3; i++) if (a.Autonomy.FindBestSocial(with) != null) return true;
            return false;
        }

        // The Sim chooses the dog and EA's action runs, up to five times. Each answer that is no talk counts.
        static int TmoChoose(Sim a, Sim with, out int empty)
        {
            int n = 0;
            empty = 0;
            for (int i = 0; i < 5 && TmoPicks(a, with, AutonomySearchType.Autonomy); i++)
            {
                n++;
                if (!Sim.SocializeWith.Singleton.CreateInstance(with, a, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true).RunInteraction()) empty++;
            }
            return n;
        }

        static bool TmoAge(Sim a, Sim with)
        {
            int i = TmoFind(a.ObjectId.Value, with.ObjectId.Value);
            if (i < 0) return false;
            long by = SimClock.ConvertToTicks(kTmoMinutes + 1f, TimeUnit.Minutes);
            sTmoFrom[i] -= by;
            sTmoUntil[i] -= by;
            return true;
        }

        static string TmoTalkForce()
        {
            Sim a = TmoSim(0), dog = TmoSim(1), bea = TmoSim(2), kid = TmoSim(3);
            if (a == null || dog == null || bea == null || kid == null) return TmoNo("the test Sims are there False");
            if (sTmoSearch == null) return TmoNo("Autonomy.mCurrentSearchType found False");
            TmoForget();
            string busy = TmoCalm();
            if (busy != null) return TmoNo("before the test " + busy);
            bool pick = TmoPicks(a, dog, AutonomySearchType.Autonomy), talk = TmoTalks(a, dog);
            if (!pick || !talk) return TmoNo("without an umbrella: dog chosen " + pick + ", a talk found " + talk);
            Umbrella u = GlobalFunctions.CreateObjectOutOfWorld("Umbrella", ProductVersion.EP8) as Umbrella;
            if (u == null) return TmoNo("umbrella made False");
            sTmoUmbrella = u.ObjectId;
            bool holds = Umbrella.HoldingUmbrella.StartHoldingUmbrella(a, u);
            if (!holds) return TmoNo("umbrella held False");
            talk = TmoTalks(a, dog);
            if (talk) return TmoNo("with an umbrella a talk to the dog is found True");
            busy = TmoDisturbed(1);
            if (busy != null) return TmoNo("with the umbrella in her hand " + busy);
            int empty, n = TmoChoose(a, dog, out empty);
            busy = TmoDisturbed(1);  // from here to the verdict nothing sleeps
            if (busy != null) return TmoNo("after " + n + " choices " + busy);
            if (n == 0) return "with an umbrella the dog is not chosen at all" + (ShortcutOn("emptytalk") ? "; verdict: SETUP" : "; verdict: NOBUG");
            bool held = Umbrella.SearchForHoldingUmbrellaPosture(a) != null;
            bool friend = TmoPicks(a, bea, AutonomySearchType.Autonomy), other = TmoPicks(bea, dog, AutonomySearchType.Autonomy), script = TmoPicks(a, dog, AutonomySearchType.None);
            bool aged = TmoAge(a, dog), later = TmoPicks(a, dog, AutonomySearchType.Autonomy);
            if (!held || !aged) return TmoNo("umbrella still held " + held + ", empty look noted " + aged);
            string rest = TmoReadTo(a, kid);
            bool calm = rest == "a talk found False, chosen False", again = rest == "a talk found False, chosen True", rightly = friend && other && script && later && empty == n;
            return "without an umbrella a talk to the dog True, with one False; chosen " + n + " of 5 times, no talk " + empty + "; still chosen: her friend " + friend + ", the dog by the friend " + other
                + ", the dog by a script of the game " + script + ", the dog 31 minutes later " + later + "; a child that is read to: " + rest
                + "; verdict: " + (n == 5 && again && rightly ? "BROKEN" : n == 1 && calm && rightly ? "FIXED" : "WRONG");
        }

        // "Be read to" stands first in the child's queue for these calls only; nothing in here may sleep.
        static string TmoReadTo(Sim a, Sim kid)
        {
            List<InteractionInstance> queue = kid.InteractionQueue.InteractionList as List<InteractionInstance>;
            if (queue == null) return "queue found False";
            if (!TmoPicks(a, kid, AutonomySearchType.Autonomy) || !TmoTalks(a, kid)) return "before it a talk found or chosen False";
            InteractionInstance read = Bed.Bed_BeReadToSleep.Singleton.CreateInstance(a, kid, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            queue.Insert(0, read);
            try { return "a talk found " + TmoTalks(a, kid) + ", chosen " + TmoPicks(a, kid, AutonomySearchType.Autonomy); }
            finally { queue.Remove(read); }
        }

        public static object EmptyTalkCheck(string what) { return TmoCheck("emptytalk", what, kTmoTalk, TmoTalkMake, TmoTalkForce); }

        // ---- nursesleep ----------------------------------------------------------------------------------------------------

        static string TmoNurseMake()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets installed False, ready False";
            if (TmoHome() == null) return "a played family with a home False, ready False";
            Sim mare = TmoBorn("Mara", CASAgeGenderFlags.Adult, CASAgeGenderFlags.Horse, true), foal = TmoBorn("Finn", CASAgeGenderFlags.Child, CASAgeGenderFlags.Horse, true);
            bool all = mare != null && foal != null;
            if (all)
            {
                mare.Genealogy.AddChild(foal.Genealogy);
                all = Genealogy.IsParent(mare.Genealogy, foal.Genealogy) && foal.IsFoal;
            }
            return "mare " + (mare != null) + ", foal " + (foal != null) + ", hers " + all + ", ready " + all;
        }

        static InteractionInstance TmoNurse(Sim foal, Sim mare, bool own)
        {
            return Sim.FoalNurse.Singleton.CreateInstance(mare, foal, new InteractionPriority(own ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), own, true);
        }

        // Her half, as the foal's action gives it to her.
        static bool TmoHalf(Sim foal, Sim mare)
        {
            return new SocialInteractionB.SocialInteractionBDismountRider(null, "nurse", false).CreateInstance(foal, mare, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true).Test();
        }

        static string TmoNurseForce()
        {
            Sim mare = TmoSim(0), foal = TmoSim(1);
            if (mare == null || foal == null) return TmoNo("mare and foal are there False");
            string busy = TmoCalm();
            if (busy != null) return TmoNo("before the test " + busy);
            foal.Motives.SetValue(CommodityKind.Hunger, -60f);
            bool may = TmoNurse(foal, mare, true).Test(), half = TmoHalf(foal, mare);
            if (!may || !half || mare.IsSleeping) return TmoNo("awake: the foal may " + may + ", she takes her half " + half + ", asleep " + mare.IsSleeping);
            bool own, order, ran;
            float before = foal.Motives.GetValue(CommodityKind.Hunger), after;
            try
            {
                mare.SetIsSleeping(true, false);
                own = TmoNurse(foal, mare, true).Test();
                order = TmoNurse(foal, mare, false).Test();
                ran = TmoNurse(foal, mare, false).RunInteraction();
                after = foal.Motives.GetValue(CommodityKind.Hunger);
            }
            finally { mare.SetIsSleeping(false, false); }
            if (ran || after > before + 5f) return TmoNo("asleep she refuses False (ran " + ran + ", hunger " + before + " to " + after + ")");
            bool awake = TmoNurse(foal, mare, true).Test(), rightly = order && awake;
            return "asleep she refuses True, the foal still wants to by itself " + own + ", when told to " + order + "; awake again, by itself " + awake
                + "; verdict: " + (own && rightly ? "BROKEN" : !own && rightly ? "FIXED" : "WRONG");
        }

        public static object NurseSleepCheck(string what) { return TmoCheck("nursesleep", what, kTmoNurse, TmoNurseMake, TmoNurseForce); }
    }
}
