using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness check of NewHorse.cs (docs/12769). "make": a test family of its own without a home at the entry of the played home (two women, a man, a child, a
    // toddler, a dog). "force": the game's own step of the order, called once, with listeners of our own that count only for that animal or pair. "clean" takes all away.
    // Stand-ins: no walk and no building; the horse picker is answered by the check; the break-up text is put at the head of the sender's queue
    // for the length of the call, as it is when the sender sends it. No clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        delegate bool NwhInside();
        delegate void NwhSent();
        delegate string NwhStep();

        const string kNwhName = "Nwhtester";
        static readonly List<SimDescription> sNwhMade = new List<SimDescription>();
        static readonly List<string> sNwhHeard = new List<string>();
        static Household sNwhFamily;
        static string sNwhSaid = "", sNwhAsked = "";
        static bool sNwhBusy;
        static string sNwhCleanKey;  // "clean" was asked for while another step was still running: done at the end of that task
        static float sNwhLiked;  // how the buyer likes the horse at its first announcement: the game raises it after the 20 minutes
        static bool sNwhEarly;   // the bought horse was announced inside the game's step

        static ulong NwhId(Sim s) { return s == null || s.SimDescription == null ? 0uL : s.SimDescription.SimDescriptionId; }

        static ListenerAction NwhHear(Event e)
        {
            sNwhHeard.Add(e.Id + " " + NwhId(e.Actor as Sim) + " " + NwhId(e.TargetObject as Sim));
            if (e.Id == EventTypeId.kNewPet && !sNwhEarly && sNwhPick != null && e.TargetObject != null && object.ReferenceEquals(e.TargetObject, sNwhPick.CreatedSim))
            {
                sNwhEarly = true;
                sNwhLiked = NwhLiking();
            }
            return ListenerAction.Keep;
        }

        static int NwhTimes(EventTypeId id, Sim a, Sim t)
        {
            string what = id + " " + NwhId(a) + " " + NwhId(t);
            int n = 0;
            foreach (string s in sNwhHeard) if (s == what) n++;
            return n;
        }

        static List<EventListener> NwhListen(EventTypeId[] ids)
        {
            sNwhHeard.Clear();
            List<EventListener> ears = new List<EventListener>();
            foreach (EventTypeId id in ids) ears.Add(EventTracker.AddListener(id, NwhHear));
            return ears;
        }

        static SimDescription NwhPerson(string first, CASAgeGenderFlags age, CASAgeGenderFlags sex)
        {
            SimDescription d = Genetics.MakeSim(age, sex, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = kNwhName;
            sNwhFamily.Add(d);
            sNwhMade.Add(d);
            return d;
        }

        static SimDescription NwhAnimal(string first, CASAgeGenderFlags species)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            d.FirstName = first;
            d.LastName = kNwhName;
            sNwhMade.Add(d);
            return d;
        }

        static void NwhBorn(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
        }

        static Sim NwhSim(int i) { return i < sNwhMade.Count ? sNwhMade[i].CreatedSim : null; }

        static string NwhMake()
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) return "the played family has no home; verdict: SETUP";
            Vector3 at = home.EntryPoint();
            sNwhFamily = Household.Create();
            sNwhFamily.Name = kNwhName;
            NwhPerson("Ina", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            NwhPerson("Olaf", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male);
            NwhPerson("Uta", CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            NwhPerson("Kim", CASAgeGenderFlags.Child, CASAgeGenderFlags.Female);
            NwhPerson("Tim", CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Male);
            sNwhFamily.Add(NwhAnimal("Rex", CASAgeGenderFlags.Dog));
            string line = "";
            bool all = true;
            for (int i = 0; i < 6; i++)
            {
                NwhBorn(sNwhMade[i], at);
                bool there = NwhSim(i) != null && NwhSim(i).Household == sNwhFamily;
                all &= there;
                line += sNwhMade[i].FirstName + " " + there + ", ";
            }
            return line + "ready " + all;
        }

        // Times the pet was announced, for the two women, the man, the child and the toddler.
        static string NwhTold(EventTypeId id, Sim pet)
        {
            string r = "";
            for (int i = 0; i < 5; i++) r += (i == 0 ? "" : " ") + NwhTimes(id, NwhSim(i), pet);
            return r;
        }

        static string NwhMissing()
        {
            for (int i = 0; i < 6; i++) if (NwhSim(i) == null || NwhSim(i).HasBeenDestroyed || NwhSim(i).Household != sNwhFamily) return "test Sim " + i + " is not there, \"make\" comes first; verdict: SETUP";
            return null;
        }

        static string NwhVerdict(string sw, bool sound, bool nothing, bool good)
        {
            return "; verdict: " + (!sound ? "WRONG" : nothing ? "BROKEN" : !good ? "WRONG" : ShortcutOn(sw) ? "FIXED" : "NOBUG");
        }

        static void NwhDeaf(List<EventListener> ears) { foreach (EventListener l in ears) EventTracker.RemoveListener(l); }

        // ---- newhorse ------------------------------------------------------------------------------------------------------
        static List<EventListener> sNwhEars;

        static float NwhLiking()
        {
            Relationship r = Relationship.Get(NwhSim(0), NwhSim(6), false);
            return r == null ? 0f : r.LTR.Liking;
        }

        static void NwhBuy(Sim me, SimDescription horse)
        {
            EquestrianCenter there = null;
            foreach (EquestrianCenter c in Sims3.Gameplay.Queries.GetObjects<EquestrianCenter>()) { there = c; break; }
            if (there == null) there = new EquestrianCenter();  // a town without one: the step reads nothing of it
            EquestrianCenter.BuyHorse order = EquestrianCenter.BuyHorse.Singleton.CreateInstance(there, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as EquestrianCenter.BuyHorse;
            order.Horse = me;  // not empty: the horse is not noted as a user of the building, which it would stay
            sNwhPickFor = me;
            sNwhPick = horse;
            me.AddExitReason(ExitReason.Finished);  // the 20 minutes of the purchase end at once
            try { ((NwhInside)Bind(typeof(NwhInside), order, typeof(EquestrianCenter.BuyHorse).GetMethod("InRabbitHole", kInstAll)))(); }
            finally { sNwhPick = null; sNwhPickFor = null; me.ClearExitReasons(); }
        }

        static void NwhAdopt(Sim me, SimDescription horse)
        {
            sNwhFamily.Add(horse);
            NwhBorn(horse, me.Position);
            PetAdoption.PetAdoptionEnd(horse.CreatedSim, me, false);
        }

        static string NwhHorseForce()
        {
            string miss = NwhMissing();
            if (miss != null) return miss;
            NwhAnimal("Bought", CASAgeGenderFlags.Horse);
            NwhAnimal("Adopted", CASAgeGenderFlags.Horse);
            sNwhEarly = false;
            float liked = 0f;
            sNwhEars = NwhListen(new EventTypeId[] { EventTypeId.kNewPet, EventTypeId.kPetAdoption, EventTypeId.kBuyHorse });
            try { NwhBuy(NwhSim(0), sNwhMade[6]); liked = NwhLiking(); NwhAdopt(NwhSim(0), sNwhMade[7]); }
            finally { NwhDeaf(sNwhEars); }
            Sim horse = NwhSim(6), other = NwhSim(7);
            bool home = horse != null && horse.Household == sNwhFamily;
            string bought = NwhTold(EventTypeId.kNewPet, horse), adopted = NwhTold(EventTypeId.kNewPet, other), wrong = NwhTold(EventTypeId.kPetAdoption, horse);
            int sale = NwhTimes(EventTypeId.kBuyHorse, NwhSim(0), horse);
            bool before = sNwhEarly && sNwhLiked < liked;
            return "bought horse at home " + home + ", purchase told " + sale + "; told of a new pet (three grown, child, toddler): adopted horse " + adopted + ", bought horse " + bought
                + "; told before the 20 minutes " + before + "; bought horse told as adopted " + wrong
                + NwhVerdict("newhorse", home && sale == 1 && adopted == "1 1 1 1 0" && wrong == "0 0 0 0 0", bought == "0 0 0 0 0", bought == "1 1 1 1 0" && before);
        }

        // ---- clonedpet -----------------------------------------------------------------------------------------------------
        static void NwhCloneRun(Sim dog, ScienceLab lab)
        {
            InteractionInstance order = ScienceLab.CreateCloneOfPet.Singleton.CreateInstance(lab, dog, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ((NwhInside)Bind(typeof(NwhInside), order, typeof(ScienceLab.CreateCloneOfPet).GetMethod("InRabbitHole", kInstAll)))();
        }

        static string NwhCloneForce()
        {
            string miss = NwhMissing();
            if (miss != null) return miss;
            if (!Household.ActiveHousehold.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) return "the played family has no room for a dog, the game then refuses; verdict: SETUP";
            ScienceLab lab = null;
            foreach (ScienceLab l in Sims3.Gameplay.Queries.GetObjects<ScienceLab>()) { lab = l; break; }
            if (lab == null) return "no science lab in this town; verdict: SETUP";
            sNwhEars = NwhListen(new EventTypeId[] { EventTypeId.kNewPet, EventTypeId.kNewOffspringPet, EventTypeId.kPetHadOffspring });
            try { NwhCloneRun(NwhSim(5), lab); }  // the game asks for a name only when a horse is cloned
            finally
            {
                NwhDeaf(sNwhEars);
                foreach (SimDescription d in sNwhFamily.CurrentMembers.PetSimDescriptionList) if (!sNwhMade.Contains(d)) { d.LastName = kNwhName; sNwhMade.Add(d); }
            }
            Sim clone = NwhSim(6), dog = NwhSim(5);
            if (clone == null) return "the game made no clone; verdict: SETUP";
            string told = NwhTold(EventTypeId.kNewPet, clone);
            int had = NwhTimes(EventTypeId.kPetHadOffspring, dog, clone), young = NwhTimes(EventTypeId.kNewOffspringPet, dog, clone);
            return "clone at home True, child of the dog " + dog.Genealogy.Children.Contains(clone.Genealogy) + ", the game's own event for the dog " + had + "; told of a new pet (three grown, child, toddler) " + told
                + "; the dog told of its young " + young + NwhVerdict("clonedpet", had == 1, told == "0 0 0 0 0" && young == 0, told == "1 1 1 1 0" && young == 1);
        }

        // ---- textdivorce ---------------------------------------------------------------------------------------------------
        static void NwhSend(Sim me, Sim other)
        {
            Phone phone = me.Inventory.Find<Phone>();
            if (phone == null) phone = new PhoneSmart();  // the step reads nothing of it
            Phone.SendBreakUpText text = Phone.SendBreakUpText.Singleton.CreateInstance(phone, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Phone.SendBreakUpText;
            text.mOtherSimDesc = other.SimDescription;
            FieldInfo head = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kInstAll);
            IList queue = (IList)typeof(InteractionQueue).GetField("mInteractionList", kInstAll).GetValue(me.InteractionQueue);
            object was = head.GetValue(me.InteractionQueue);
            queue.Insert(0, text);
            head.SetValue(me.InteractionQueue, true);
            try
            {
                if (!object.ReferenceEquals(me.CurrentInteraction, text)) throw new InvalidOperationException("the text is not the current order");
                ((NwhSent)Bind(typeof(NwhSent), text, typeof(Phone.SendBreakUpText).GetMethod("OnCallFinished", kInstAll)))();
            }
            finally { queue.Remove(text); head.SetValue(me.InteractionQueue, was); }
        }

        // One pair from that state to the break-up. end: its name afterwards, mark: WooHoo is remembered, told: times the break-up was told.
        static string NwhPart(Sim me, Sim other, LongTermRelationshipTypes state, out LongTermRelationshipTypes end, out bool mark, out int told, out bool well)
        {
            LongTermRelationship ltr = Relationship.Get(me.SimDescription, other.SimDescription, true).LTR;
            ltr.ForceChangeState(state);
            ltr.AddInteractionBit(LongTermRelationship.InteractionBits.HaveBeenFriends);
            ltr.AddInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
            bool set = ltr.CurrentLTR == state && ltr.HasInteractionBit(LongTermRelationship.InteractionBits.WooHoo) && me.Partner == other.SimDescription;
            int friends = me.SimDescription.CharismaStats.FriendSims;
            sNwhEars = NwhListen(new EventTypeId[] { EventTypeId.kBreakUp });
            try { NwhSend(me, other); }
            finally { NwhDeaf(sNwhEars); }
            end = ltr.CurrentLTR;
            mark = ltr.HasInteractionBit(LongTermRelationship.InteractionBits.WooHoo);
            told = NwhTimes(EventTypeId.kBreakUp, me, other);
            int more = me.SimDescription.CharismaStats.FriendSims - friends;
            well = set && me.Partner == null && other.Partner == null && more == 0;
            return state + " " + set + " ends as " + end + ", partners no more " + (me.Partner == null && other.Partner == null) + ", WooHoo remembered " + mark
                + ", friendship remembered " + ltr.HasInteractionBit(LongTermRelationship.InteractionBits.HaveBeenFriends) + ", counted as new friend " + more + ", break-up told " + told;
        }

        static string NwhTextForce()
        {
            string miss = NwhMissing();
            if (miss != null) return miss;
            LongTermRelationshipTypes e1, e2;
            bool m1, m2, w1, w2;
            int t1, t2;
            string line = NwhPart(NwhSim(0), NwhSim(1), LongTermRelationshipTypes.Spouse, out e1, out m1, out t1, out w1);
            line += "; " + NwhPart(NwhSim(2), NwhSim(1), LongTermRelationshipTypes.Partner, out e2, out m2, out t2, out w2);
            return line + NwhVerdict("textdivorce", w1 && w2 && e2 == LongTermRelationshipTypes.Ex, e1 == LongTermRelationshipTypes.Ex && !m1 && !m2 && t1 + t2 == 0,
                e1 == LongTermRelationshipTypes.ExSpouse && m1 && m2 && t1 == 1 && t2 == 1);
        }

        // ---- clean and the calls -------------------------------------------------------------------------------------------
        static void NwhAway(SimDescription d)
        {
            if (d.Genealogy != null)
            {
                List<IGenealogy> kin = new List<IGenealogy>(d.Genealogy.IParents);
                kin.AddRange(d.Genealogy.IChildren);
                kin.AddRange(d.Genealogy.ISiblings);
                foreach (IGenealogy g in kin) d.Genealogy.RemoveDirectRelation(g);
            }
            NwhHush(d);
            Sim s = d.CreatedSim;
            if (d.Household != null) d.Household.Remove(d);  // the last one takes the test family along
            if (s != null && !s.HasBeenDestroyed) s.Destroy();
            d.Dispose();
        }

        // The town would go on gossiping about a wedding of people who are gone.
        static void NwhHush(SimDescription d)
        {
            FieldInfo f = typeof(Gossip).GetField("sRecentGossip", kStaticAll);
            ForgetfulList<GossipElement> said = f == null ? null : f.GetValue(null) as ForgetfulList<GossipElement>;
            if (said == null) return;
            for (int i = said.Count - 1; i >= 0; i--)
            {
                GossipElement g = said.GetElement(i);
                if (g != null && (g.Arg1 == d || g.Arg2 == d)) said.Remove(g);
            }
        }

        // Nor should tomorrow's paper report it.
        static int NwhUnprint()
        {
            FieldInfo paper = typeof(News).GetField("sNews", kStaticAll), list = typeof(News).GetField("mCurrentEvents", kInstAll);
            object news = paper == null ? null : paper.GetValue(null);
            IList articles = news == null || list == null ? null : list.GetValue(news) as IList;
            int n = 0;
            if (articles == null) return n;
            for (int i = articles.Count - 1; i >= 0; i--)
            {
                FieldInfo who = articles[i] == null ? null : articles[i].GetType().GetField("mSimDescription", kInstAll);
                SimDescription.NameProxy name = who == null ? null : who.GetValue(articles[i]) as SimDescription.NameProxy;
                if (name != null && name.LastName == kNwhName) { articles.RemoveAt(i); n++; }
            }
            return n;
        }

        static string NwhClean()
        {
            int bad = 0, n = sNwhMade.Count, papers = NwhUnprint();
            for (int i = sNwhMade.Count - 1; i >= 0; i--)
                try { NwhAway(sNwhMade[i]); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("newhorse clean: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
            sNwhMade.Clear();
            sNwhHeard.Clear();
            sNwhFamily = null;
            sNwhEars = null;
            sNwhSaid = "";
            sNwhAsked = "";
            return "cleaned " + n + " test Sims, newspaper articles taken back " + papers + ", failed " + bad;
        }

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there. A "clean" asked for while "make" or "force" still runs is
        // done by that task at its end, since the cleanup of a test that ran out of time asks only once.
        static object NwhCheck(string sw, string what, int slot, NwhStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sNwhBusy)
            {
                if (what == "clean" && sNwhAsked != key) sNwhCleanKey = key;
                return head + "running";
            }
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word";
            if (sNwhSaid.Length > 0 && sNwhAsked == key) return head + sNwhSaid;
            sNwhBusy = true;
            sNwhCleanKey = null;
            sNwhAsked = key;
            sNwhSaid = "";
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    NwhRun(head, key, what, slot, force);
                    if (sNwhCleanKey != null) NwhRun("newhorse clean at the end of the step: ", sNwhCleanKey, "clean", slot, null);
                }
                finally { sNwhBusy = false; }
            }));
            return head + "running";
        }

        static void NwhRun(string head, string key, string what, int slot, NwhStep force)
        {
            string r;
            try
            {
                if (what == "clean") r = NwhClean();
                else if (what == "make") { NwhClean(); r = NwhMake(); }
                else
                {
                    int[] c = PatchCounters();
                    c[slot] = c[slot + 1] = c[slot + 2] = 0;
                    r = force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sNwhSaid = r;
            sNwhAsked = key;
            DiagLine(head + r);
        }

        public static object NewHorseCheck(string what) { return NwhCheck("newhorse", what, kNwhHorse, NwhHorseForce); }
        public static object ClonedPetCheck(string what) { return NwhCheck("clonedpet", what, kNwhClone, NwhCloneForce); }
        public static object TextDivorceCheck(string what) { return NwhCheck("textdivorce", what, kNwhText, NwhTextForce); }
    }
}
