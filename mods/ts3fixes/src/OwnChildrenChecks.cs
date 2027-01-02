using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Harness check of OwnChildren.cs (docs/12765). make: a time machine on the home lot (the game finds it only a moment later). force: EA's three makers, each
    // with a new test parent in the played family (only there the lifetime points count) and the other parent in a family of its own; the four events are heard by
    // listeners of our own and counted for that child and its parents only. All children and parents are taken away again in the same step.
    // Stand-ins: no walk, no birth scene. No window opens: EA then answers "do not keep" for the alien baby and hands it to the alien household. For the kept one that
    // household is the played family's for the length of the call. The child of the time machine gets no old clothes, for which EA would wait.
    public static partial class Fixes
    {
        delegate void OcnVoid();
        delegate Sim OcnBorn();

        static readonly List<SimDescription> sOcnMade = new List<SimDescription>();
        static readonly List<string> sOcnHeard = new List<string>();
        static TimeMachine sOcnMachine;
        const string kOcnName = "Ocnparent";  // the babies get it too
        static ForbiddenFruitTree sOcnTree;
        static string sOcnSaid = "", sOcnAsked = "";
        static bool sOcnBusy;
        static int sOcnUnprinted;

        static ListenerAction OcnHear(Event e)
        {
            SimDescriptionEvent b = e as SimDescriptionEvent;
            Sim a = e.Actor as Sim, t = e.TargetObject as Sim;
            sOcnHeard.Add(e.Id == EventTypeId.kNewBaby ? e.Id + " " + (b == null || b.SimDescription == null ? 0uL : b.SimDescription.SimDescriptionId)
                : e.Id + " " + OcnId(a) + " " + OcnId(t));
            return ListenerAction.Keep;
        }

        static ulong OcnId(Sim s) { return s == null || s.SimDescription == null ? 0uL : s.SimDescription.SimDescriptionId; }

        static int OcnTimes(string what)
        {
            int n = 0;
            foreach (string s in sOcnHeard) if (s == what) n++;
            return n;
        }

        // The game's own kChildBornOrAdopted without a child (Genealogy.AddChild) is not counted: it reads "0 0" here.
        // new baby, new offspring (played parent, other parent), parent added (the same two), child born
        static string OcnCount(Sim child, Sim one, Sim two)
        {
            ulong c = OcnId(child);
            string r = OcnTimes(EventTypeId.kNewBaby + " " + c).ToString(), o = "", p = "";
            foreach (Sim s in new Sim[] { one, two })
            {
                if (s == null) continue;
                o += " " + OcnTimes(EventTypeId.kNewOffspring + " " + OcnId(s) + " " + c);
                p += " " + OcnTimes(EventTypeId.kParentAdded + " " + c + " " + OcnId(s));
            }
            return r + "," + o + "," + p + ", " + OcnTimes(EventTypeId.kChildBornOrAdopted + " 0 " + c);
        }

        static Sim OcnSim(Household h, CASAgeGenderFlags sex, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, sex, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Ocn";
            d.LastName = kOcnName;
            h.Add(d);
            sOcnMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static void OcnAway(SimDescription d)
        {
            sOcnMade.Remove(d);
            if (d.Genealogy != null)
            {
                List<IGenealogy> kin = new List<IGenealogy>(d.Genealogy.IParents);
                kin.AddRange(d.Genealogy.ISiblings);
                foreach (IGenealogy g in kin) d.Genealogy.RemoveDirectRelation(g);
            }
            OcnForget(d);
            OcnUnprint();
            Household h = d.Household;
            Sim s = d.CreatedSim;
            if (h != null && (h == Household.ActiveHousehold || h == Household.AlienHousehold)) h.RemoveSimKeepHousehold(d);
            else if (h != null) h.Remove(d);  // the last one takes the test family along
            if (s != null && !s.HasBeenDestroyed) s.Destroy();
            d.Dispose();
        }

        // The town would go on gossiping about the birth of a baby who is gone.
        static void OcnForget(SimDescription d)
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

        // Nor should tomorrow's paper report it: an article that names one of the test family.
        static void OcnUnprint()
        {
            FieldInfo paper = typeof(News).GetField("sNews", kStaticAll), list = typeof(News).GetField("mCurrentEvents", kInstAll);
            object news = paper == null ? null : paper.GetValue(null);
            IList articles = news == null || list == null ? null : list.GetValue(news) as IList;
            if (articles == null) return;
            for (int i = articles.Count - 1; i >= 0; i--)
            {
                FieldInfo who = articles[i] == null ? null : articles[i].GetType().GetField("mSimDescription", kInstAll);
                SimDescription.NameProxy name = who == null ? null : who.GetValue(articles[i]) as SimDescription.NameProxy;
                if (name != null && name.LastName == kOcnName) { articles.RemoveAt(i); sOcnUnprinted++; }
            }
        }

        static string OcnClean()
        {
            int bad = 0, n = sOcnMade.Count;
            for (int i = sOcnMade.Count - 1; i >= 0; i--)
                try { OcnAway(sOcnMade[i]); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("ownchildren clean: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
            foreach (GameObject o in new GameObject[] { sOcnMachine, sOcnTree })
                try { if (o != null && !o.HasBeenDestroyed) { o.Destroy(); n++; } }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sOcnMade.Clear();
            sOcnMachine = null;
            sOcnTree = null;
            sOcnHeard.Clear();
            sOcnSaid = sOcnAsked = "";
            return "test Sims and things taken away " + n + ", failed " + bad;
        }

        static string OcnMake()
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) return "no played family with a home, ready False";
            IGameObject made = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("timeMachine", ProductVersion.EP2);
            sOcnMachine = made as TimeMachine;
            if (sOcnMachine == null) { if (made != null) made.Destroy(); return "time machine (Ambitions) False, ready False"; }
            sOcnMachine.RemoveAllInteractions();  // nobody of the family uses it
            Vector3 near = home.EntryPoint(), pos, fwd;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(sOcnMachine, new World.FindGoodLocationParams(near), out pos, out fwd)) { pos = near; fwd = Vector3.UnitZ; }
            sOcnMachine.SetPosition(pos);
            sOcnMachine.SetForward(fwd);
            sOcnMachine.AddToWorld();
            return "time machine True, ready True";
        }

        // EA's two steps of the birth, in EA's order; the second one twice, which must not tell the child twice.
        static Sim OcnAlienBorn(Sim dad, Sim alien, bool keep)
        {
            AlienUtils.MaleHaveBabyHome b = (AlienUtils.MaleHaveBabyHome)AlienUtils.MaleHaveBabyHome.MaleHaveBabyHomeSingleton.CreateInstance(dad.LotCurrent, dad, new InteractionPriority(InteractionPriorityLevel.Pregnancy), false, false);
            b.AlienParentID = OcnId(alien);
            FieldInfo f = typeof(Household).GetField("sAlienHousehold", kStaticAll);
            object was = f.GetValue(null);
            bool windows = ModalDialog.EnableModalDialogs;
            try
            {
                ModalDialog.EnableModalDialogs = false;
                if (keep) f.SetValue(null, dad.Household);
                try { ((OcnVoid)Bind(typeof(OcnVoid), b, typeof(AlienUtils.MaleHaveBabyHome).GetMethod("GetNewBorns", kInstAll)))(); }
                finally
                {
                    f.SetValue(null, was);
                    if (b.mNewborns != null) foreach (Sim s in b.mNewborns) sOcnMade.Add(s.SimDescription);
                }
                for (int i = 0; i < 2; i++)
                {
                    ((OcnVoid)Bind(typeof(OcnVoid), b, typeof(AlienUtils.MaleHaveBabyHome).GetMethod("AcquirePregnancyStateMachine", kInstAll)))();
                    if (b.mCurrentStateMachine != null) { b.mCurrentStateMachine.Dispose(); b.mCurrentStateMachine = null; }
                }
            }
            finally
            {
                ModalDialog.EnableModalDialogs = windows;
                Sims3.Gameplay.Gameflow.Singleton.EnableSave(b);
            }
            return b.mNewborns.Count == 1 ? b.mNewborns[0] : null;
        }

        static Sim OcnPlantBorn(Sim a)
        {
            if (sOcnTree == null)
            {
                IGameObject made = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("plantForbiddenFruit", ProductVersion.EP9, null,
                    new PlantInitParameters(null, 1f, PlantDefinition.GetPlantDefinition("ForbiddenFruitTree"), null));
                sOcnTree = made as ForbiddenFruitTree;
                if (sOcnTree == null) { if (made != null) made.Destroy(); return null; }
            }
            ForbiddenFruitTree.HarvestPlantSim h = (ForbiddenFruitTree.HarvestPlantSim)ForbiddenFruitTree.HarvestPlantSim.Singleton.CreateInstance(sOcnTree, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
            bool windows = ModalDialog.EnableModalDialogs;
            try
            {
                ModalDialog.EnableModalDialogs = false;
                Sim s = ((OcnBorn)Bind(typeof(OcnBorn), h, typeof(ForbiddenFruitTree.HarvestPlantSim).GetMethod("GetNewBorn", kInstAll)))();
                if (s != null) sOcnMade.Add(s.SimDescription);
                return s;
            }
            finally
            {
                ModalDialog.EnableModalDialogs = windows;
                Sims3.Gameplay.Gameflow.Singleton.EnableSave(h);
            }
        }

        static Sim OcnMachineBorn(Sim dad, Sim mom)
        {
            FieldInfo list = typeof(TimeMachine).GetField("sTryForBabyAlarms", kStaticAll), skins = typeof(TimeMachine).GetField("kPostTravelSkinsPast", kStaticAll);
            Type period = typeof(TimeMachine).GetNestedType("TravelTimePeriod", kInstAll);
            object skinsWas = skins.GetValue(null), alarm = null;
            List<SimDescription> before = new List<SimDescription>(mom.Household.SimDescriptions);
            Sim born = null;
            try
            {
                skins.SetValue(null, new string[] { "Ts3FixesNoSuchSkin" });
                alarm = sOcnAlarm.GetConstructor(kInstAll, null, new Type[] { typeof(ulong), typeof(ulong), period }, null).Invoke(new object[] { OcnId(dad), OcnId(mom), Enum.Parse(period, "Past") });
                IList alarms = (IList)list.GetValue(null);
                if (alarms == null) list.SetValue(null, alarms = (IList)Activator.CreateInstance(list.FieldType));
                alarms.Add(alarm);
                ((OcnVoid)Bind(typeof(OcnVoid), alarm, sOcnAlarm.GetMethod("AlarmCallback", kInstAll)))();
            }
            finally
            {
                skins.SetValue(null, skinsWas);
                IList left = (IList)list.GetValue(null);
                if (alarm != null && left != null && left.Contains(alarm))
                {
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)sOcnAlarm.GetField("AlarmHandle", kInstAll).GetValue(alarm));
                    left.Remove(alarm);
                    if (left.Count == 0) list.SetValue(null, null);  // as the game leaves it
                }
                foreach (SimDescription d in new List<SimDescription>(mom.Household.SimDescriptions))
                    if (!before.Contains(d) && mom.Genealogy.Children.Contains(d.Genealogy)) { sOcnMade.Add(d); born = d.CreatedSim; }
            }
            return born;
        }

        static string OcnForce()
        {
            Household h = Household.ActiveHousehold;
            if (sOcnMachine == null || h == null || h.LotHome == null) return "no time machine, \"make\" comes first; verdict: SETUP";
            int people, pets, ours = 0, used = 0;
            h.GetNumberOfSimsAndPets(true, out people, out pets);
            foreach (TimeMachine t in h.LotHome.GetObjects<TimeMachine>()) { if (t == sOcnMachine) ours++; if (t.InUse) used++; }
            int s1 = EpSwapCount(typeof(OcnAlienHook)), s2 = EpSwapCount(typeof(OcnPlantHook)), s3 = EpSwapCount(typeof(OcnMachineHook));
            if (people > 6 || people + pets > 8 || Household.AlienHousehold == null || ours != 1 || used != 0 || s1 != 1 || s2 != 1 || s3 != 1)
                return "people " + people + " (6 at most), pets " + pets + ", alien household (Seasons) " + (Household.AlienHousehold != null) + ", our time machine found " + ours + ", machines in use " + used
                    + ", swaps " + s1 + " " + s2 + " " + s3 + "; verdict: SETUP";
            FieldInfo gnome = typeof(MagicGnomeSpring).GetField("kChanceForGnomeFromNewBaby", kStaticAll);
            object gnomeWas = gnome == null ? null : gnome.GetValue(null);
            float reward = Convert.ToSingle(typeof(Sim).Assembly.GetType("Sims3.Gameplay.Rewards.LifeEventRewards").GetField("kLifetimeHappinessRewardForBaby", kStaticAll).GetValue(null));
            List<EventListener> ears = new List<EventListener>();
            Vector3 at = h.LotHome.EntryPoint();
            string line;
            try
            {
                if (gnome != null) gnome.SetValue(null, 0f);  // in spring a new child may bring a gnome
                foreach (EventTypeId id in new EventTypeId[] { EventTypeId.kNewBaby, EventTypeId.kNewOffspring, EventTypeId.kParentAdded, EventTypeId.kChildBornOrAdopted }) ears.Add(EventTracker.AddListener(id, OcnHear));
                sOcnHeard.Clear();
                sOcnUnprinted = 0;
                Household far = Household.Create();
                far.Name = kOcnName;
                Sim other = OcnSim(far, CASAgeGenderFlags.Female, at), otherMan = OcnSim(far, CASAgeGenderFlags.Male, at), man = OcnSim(h, CASAgeGenderFlags.Male, at);
                if (other == null || otherMan == null || man == null || !man.IsSelectable || reward < 1f) return "parents made " + (other != null) + " " + (otherMan != null) + " " + (man != null) + ", one of the played family " + (man != null && man.IsSelectable) + ", points for a baby " + reward + "; verdict: SETUP";

                ulong had = man.SimDescription.LifetimeHappiness;
                Sim kid = OcnAlienBorn(man, other, false);
                bool away = kid != null && kid.Household == Household.AlienHousehold;
                string given = OcnCount(kid, man, other);
                if (kid != null) OcnAway(kid.SimDescription);

                kid = OcnAlienBorn(man, other, true);
                bool kept = kid != null && kid.Household == h && kid.SimDescription.Genealogy.Parents.Count == 2;
                string alien = OcnCount(kid, man, other);
                int paid1 = OcnPaid(man, had, reward);
                if (kid != null) OcnAway(kid.SimDescription);

                had = man.SimDescription.LifetimeHappiness;
                kid = OcnPlantBorn(man);
                bool grown = kid != null && kid.Household == h && kid.SimDescription.Genealogy.Parents.Count == 1;
                string plant = OcnCount(kid, man, null);
                int paid2 = OcnPaid(man, had, reward);
                if (kid != null) OcnAway(kid.SimDescription);
                OcnAway(man.SimDescription);

                Sim woman = OcnSim(h, CASAgeGenderFlags.Female, at);
                had = woman.SimDescription.LifetimeHappiness;
                kid = OcnMachineBorn(otherMan, woman);
                bool out1 = kid != null && kid.Household == h && kid.SimDescription.TeenOrAbove && kid.SimDescription.Genealogy.Parents.Count == 2;
                string machine = OcnCount(kid, woman, otherMan);
                int paid3 = OcnPaid(woman, had, reward);

                line = "events (new baby, new offspring, parent added, child born): alien baby given away " + away + ": " + given + "; kept " + kept + ": " + alien + ", points " + paid1
                    + "; PlantSim baby at home " + grown + ": " + plant + ", points " + paid2 + "; child of the time machine at home " + out1 + ": " + machine + ", points " + paid3;
                if (!away || !kept || !grown || !out1) return line + "; verdict: SETUP";
                const string none = "0, 0 0, 0 0, 0";
                bool nothing = alien == none && plant == "0, 0, 0, 0" && machine == none && paid1 + paid2 == 0,
                    all = alien == "1, 1 1, 1 1, 1" && plant == "1, 1, 1, 1" && machine == "0, 1 1, 1 1, 1" && paid1 == 1 && paid2 == 1;
                return line + "; verdict: " + (given != none || paid3 != 0 ? "WRONG" : nothing ? "BROKEN" : !all ? "WRONG" : ShortcutOn("ownchildren") ? "FIXED" : "NOBUG");
            }
            finally
            {
                foreach (EventListener l in ears) EventTracker.RemoveListener(l);
                if (gnome != null) gnome.SetValue(null, gnomeWas);
                for (int i = sOcnMade.Count - 1; i >= 0; i--)
                    try { OcnAway(sOcnMade[i]); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { DiagLine("ownchildren: could not take a test Sim away: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
                DiagLine("ownchildren: articles about the test family taken out of the newspaper: " + sOcnUnprinted);
            }
        }

        // How many times the points for a baby came. Mood adds a little of its own.
        static int OcnPaid(Sim s, ulong had, float reward) { return (int)(((float)(s.SimDescription.LifetimeHappiness - had) + 50f) / reward); }

        // "make" and "force" run in a task of their own; ask again until the answer is there.
        public static object OwnChildrenCheck(string what)
        {
            bool on = ShortcutOn("ownchildren");
            string head = "ownchildren " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sOcnBusy) return head + "running";
            if ((what == "make" || what == "force") && sOcnSaid.Length > 0 && sOcnAsked == key) return head + sOcnSaid;
            if (what != "make" && what != "force") return OcnRun(head, key, what);
            sOcnBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { OcnRun(head, key, what); }
                finally { sOcnBusy = false; }
            }));
            return head + "running";
        }

        static string OcnRun(string head, string key, string what)
        {
            string r;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") r = "would " + kOcn + "=" + c[kOcn] + ", done " + (kOcn + 1) + "=" + c[kOcn + 1] + ", errors " + (kOcn + 2) + "=" + c[kOcn + 2];
                else if (what == "clean") r = OcnClean();
                else if (what == "make") { OcnClean(); r = OcnMake(); }
                else if (what != "force") r = "unknown word";
                else
                {
                    c[kOcn] = c[kOcn + 1] = c[kOcn + 2] = 0;
                    r = OcnForce();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            if (what == "make" || what == "force") { sOcnSaid = r; sOcnAsked = key; }
            DiagLine(head + r);
            return head + r;
        }
    }
}
