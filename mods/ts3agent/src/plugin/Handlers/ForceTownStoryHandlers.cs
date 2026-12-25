using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros townstory-weight, -pets, -children, -wedding, -roommate (docs/12455). SIMULATED: one command builds EA's own
    // story action for stand-in Sims, runs what is asked and removes everything again in the same call. Nothing is saved.
    public static partial class Handlers
    {
        static void RegisterForceTownStory() { Dispatcher.Register("townstory_force", ForceTownStory); Dispatcher.Register("townstory_save", TownStorySave); }

        const BindingFlags kTsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kTsfBuilds = 60;
        static readonly List<SimDescription> sTsfSims = new List<SimDescription>();
        delegate string TsfBody(out bool control, out bool good, out bool bad);
        delegate bool TsfMayLeave(SimDescription sim);

        static object ForceTownStory(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            string sw = op == "weight" ? "storyweight" : op == "pets" ? "petsmovealong" : op == "children" ? "childrenmovealong" : op == "wedding" ? "noteenwedding" : op == "roommate" ? "roommatepick" : null;
            int slot = op == "weight" ? 120107 : op == "pets" ? 120101 : op == "children" ? 120104 : op == "wedding" ? 120110 : 120113;
            if (sw == null) throw new McpException("townstory_force op weight|pets|children|wedding|roommate");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120120) throw new McpException("setup: ts3fixes counters missing or too short");
            TsfBody body = op == "weight" ? TsfWeight : op == "pets" ? TsfPets : op == "children" ? TsfChildren : op == "wedding" ? TsfWedding : (TsfBody)TsfRoommate;
            int w = c[slot], f = c[slot + 1], e = c[slot + 2];
            bool control, good, bad, on = TsfOn(sw);
            string text;
            try { text = body(out control, out good, out bad); }
            finally { TsfUndo(); }
            w = c[slot] - w; f = c[slot + 1] - f; e = c[slot + 2] - e;
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + text + "; control " + (control ? "ok" : "failed") + "; would " + w + ", fixed " + f + ", errors " + e
                + "; verdict: " + (!control || e > 0 ? "BAD" : bad && f == 0 ? "BROKEN" : good && f > 0 ? "FIXED" : "NOBUG");
            return res;
        }

        static bool TsfOn(string sw)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", kTsfAll);
                if (m != null) return (bool)m.Invoke(null, new object[] { sw });
            }
            throw new McpException("setup: ts3fixes not found");
        }

        static void TsfUndo()
        {
            foreach (SimDescription d in sTsfSims)
            {
                try
                {
                    foreach (Relationship r in Relationship.GetRelationships(d))
                        if (r.WeddingAnniversary != null) { AlarmManager.Global.RemoveAlarm(r.WeddingAnniversary.AnniversaryAlarm); r.WeddingAnniversary = null; }
                }
                catch (Exception) { }
                d.Pregnancy = null;
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sTsfSims.Clear();
        }

        static Household TsfHouse() { Household h = Household.Create(); h.Name = "Tsf"; return h; }

        static SimDescription TsfAdd(Household h, SimDescription d)
        {
            if (d == null) throw new McpException("setup: the game made no Sim");
            sTsfSims.Add(d);
            h.Add(d);
            return d;
        }

        static SimDescription TsfMake(Household h, CASAgeGenderFlags age, bool male, SimDescription dad, SimDescription mom)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = male ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female;
            s.GivenName = "Made" + sTsfSims.Count; s.FamilyName = "Tsf";
            return TsfAdd(h, dad != null ? s.Instantiate(dad, mom) : s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday));
        }

        static SimDescription TsfPet(Household h, CASAgeGenderFlags species)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("setup: needs the Pets expansion");
            return TsfAdd(h, GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species));
        }

        static StoryAction TsfAction(string key)
        {
            StoryAction a = StoryProgressionService.CreateAction(new StoryProgressionService.StoryActionCreationParams(key));
            if (a == null) throw new McpException("setup: this world has no story action " + key);
            return a;
        }

        static object TsfGet(object o, string field) { return o.GetType().GetField(field, kTsfAll).GetValue(o); }
        static void TsfSet(object o, string field, object v) { o.GetType().GetField(field, kTsfAll).SetValue(o, v); }

        static void TsfTie(SimDescription a, SimDescription b, LongTermRelationshipTypes state)
        {
            foreach (SimDescription d in new SimDescription[] { a, b }) if (d.TraitManager.HasElement(TraitNames.CommitmentIssues)) d.TraitManager.RemoveElement(TraitNames.CommitmentIssues);
            Relationship.Get(a, b, true).LTR.ForceChangeState(state);
            if (a.Partner != b) a.SetPartner(b);
        }

        // ---- weight: nothing is run, the built actions are read ----

        static string TsfWeight(out bool control, out bool good, out bool bad)
        {
            int n = 0, full = 0, outside = 0, fit = 0;
            foreach (string key in new string[] { "Pig Out", "Diet", "Exercise" })
                for (int i = 0; i < kTsfBuilds; i++)
                {
                    StoryAction a = TsfAction(key);
                    float max = (float)TsfGet(a, "kMaxBodyShapeChange");
                    SimDescription d = SimDescription.Find((ulong)TsfGet(a, "mSimDescriptionId"));
                    SimUtils.SimCreationSpec s = TsfGet(a, "mNewSim") as SimUtils.SimCreationSpec;
                    if (d == null || s == null) continue;
                    if (key == "Exercise") { if (s.Weight == Math.Max(-1f, Math.Min(1f, d.Weight))) fit++; continue; }
                    float step = (s.Weight - d.Weight) * (key == "Diet" ? -1f : 1f);
                    if (key == "Diet" ? d.Weight < max - 1f : d.Weight > 1f - max) continue;  // the end of the scale cuts the step
                    n++;
                    if (step > max - 0.001f) full++;
                    if (step < -0.001f || step > max + 0.001f) outside++;
                }
            if (n < 20) throw new McpException("setup: only " + n + " usable actions");
            control = fit > 0 && outside == 0;
            bad = full == n;
            good = full * 4 < n;
            return "Pig Out and Diet built " + n + ", with the whole step " + full + ", outside the range " + outside + "; Exercise leaves the weight alone " + fit;
        }

        // ---- pets, children ----

        // Moves this couple the way EA's constructor and service do: who may leave goes, then IsValid, then Execute.
        static bool TsfMove(SimDescription sim)
        {
            StoryAction a = TsfAction("Move in with Partner");
            TsfMayLeave may = (TsfMayLeave)Delegate.CreateDelegate(typeof(TsfMayLeave), a, a.GetType().GetMethod("CanRemoveSimFromHousehold", kTsfAll));  // bind-ok
            SimDescription mover = may(sim) ? sim : may(sim.Partner) ? sim.Partner : null;
            TsfSet(a, "mSim", mover == null ? 0UL : mover.SimDescriptionId);
            if (!a.IsValid()) return false;
            a.Execute();
            return true;
        }

        static string TsfPets(out bool control, out bool good, out bool bad)
        {
            Household h = TsfHouse(), h2 = TsfHouse(), h3 = TsfHouse(), h4 = TsfHouse(), h5 = TsfHouse(), h6 = TsfHouse();
            SimDescription sim = TsfMake(h, CASAgeGenderFlags.Adult, false, null, null), partner = TsfMake(h2, CASAgeGenderFlags.Adult, true, null, null);
            SimDescription dog = TsfPet(h, CASAgeGenderFlags.Dog), cat = TsfPet(h, CASAgeGenderFlags.Cat);
            TsfTie(sim, partner, LongTermRelationshipTypes.Partner);
            bool ran = TsfMove(sim), alone = dog.Household == h && cat.Household == h && sim.Household != h;
            bool together = sim.Household == h2 && dog.Household == h2 && cat.Household == h2;
            // control: somebody stays at home, so do the pets
            SimDescription a = TsfMake(h3, CASAgeGenderFlags.Adult, false, null, null), stays = TsfMake(h3, CASAgeGenderFlags.Adult, true, null, null), b = TsfMake(h4, CASAgeGenderFlags.Adult, true, null, null), dog2 = TsfPet(h3, CASAgeGenderFlags.Dog);
            TsfTie(a, b, LongTermRelationshipTypes.Partner);
            control = TsfMove(a) && a.Household == h4 && stays.Household == h3 && dog2.Household == h3;
            // no room for the dog either way: six pets over there
            SimDescription x = TsfMake(h5, CASAgeGenderFlags.Adult, false, null, null), y = TsfMake(h6, CASAgeGenderFlags.Adult, true, null, null), dog3 = TsfPet(h5, CASAgeGenderFlags.Dog);
            for (int i = 0; i < 6; i++) TsfPet(h6, CASAgeGenderFlags.Cat);
            TsfTie(x, y, LongTermRelationshipTypes.Partner);
            bool full = TsfMove(x), left = dog3.Household == h5 && x.Household != h5;
            good = ran && together && !full && x.Household == h5 && dog3.Household == h5;
            bad = ran && alone && full && left;
            return "moved " + ran + ", pets came along " + together + ", pets alone in the old house " + alone + "; no room for the dog: moved " + full + ", dog alone " + left + "; with somebody at home the dog stays " + control;
        }

        static string TsfChildren(out bool control, out bool good, out bool bad)
        {
            Household h = TsfHouse(), h2 = TsfHouse(), h3 = TsfHouse(), h4 = TsfHouse(), h5 = TsfHouse(), h6 = TsfHouse();
            SimDescription mom = TsfMake(h, CASAgeGenderFlags.Adult, false, null, null), dad = TsfMake(h2, CASAgeGenderFlags.Adult, true, null, null);
            SimDescription teen = TsfMake(h, CASAgeGenderFlags.Teen, false, dad, mom), kid = TsfMake(h, CASAgeGenderFlags.Child, true, dad, mom);
            TsfTie(mom, dad, LongTermRelationshipTypes.Partner);
            // EA would move him to her when she may not leave, so his house has a small child with nobody else: he may not
            SimDescription his = TsfMake(h2, CASAgeGenderFlags.Child, false, null, null);
            bool ran = TsfMove(mom), left = mom.Household != h && kid.Household == h && teen.Household == h;
            bool together = mom.Household == h2 && kid.Household == h2 && teen.Household == h2 && his.Household == h2;
            // controls: a grown-up son stays with the child; a teen alone may stay
            SimDescription mom2 = TsfMake(h3, CASAgeGenderFlags.Elder, false, null, null), dad2 = TsfMake(h4, CASAgeGenderFlags.Elder, true, null, null);
            SimDescription son = TsfMake(h3, CASAgeGenderFlags.YoungAdult, true, dad2, mom2), kid2 = TsfMake(h3, CASAgeGenderFlags.Child, true, dad2, mom2);
            TsfTie(mom2, dad2, LongTermRelationshipTypes.Partner);
            control = TsfMove(mom2) && mom2.Household == h4 && son.Household == h3 && kid2.Household == h3;
            SimDescription mom3 = TsfMake(h5, CASAgeGenderFlags.Adult, false, null, null), dad3 = TsfMake(h6, CASAgeGenderFlags.Adult, true, null, null), teen3 = TsfMake(h5, CASAgeGenderFlags.Teen, true, dad3, mom3);
            TsfTie(mom3, dad3, LongTermRelationshipTypes.Partner);
            control &= TsfMove(mom3) && mom3.Household == h6 && teen3.Household == h5;
            good = ran && together;
            bad = ran && left;
            return "moved " + ran + ", teen and child came along " + together + ", left with the teen " + left + "; a child with a grown-up brother and a teen alone stay " + control;
        }

        // ---- wedding ----

        static LongTermRelationshipTypes TsfRomance(SimDescription a, SimDescription b, LongTermRelationshipTypes state)
        {
            TsfTie(a, b, state);
            StoryAction act = TsfAction("Romance");
            SimUtils.RelationshipSpec s = SimUtils.RelationshipSpec.MakeFrom(Relationship.Get(a, b, true));
            s.Liking = 90f;
            TsfSet(act, "mSimIdA", a.SimDescriptionId);
            TsfSet(act, "mSimIdB", b.SimDescriptionId);
            TsfSet(act, "mNewLTR", s);
            act.Execute();
            return Relationship.Get(a, b, true).LTR.CurrentLTR;
        }

        static string TsfWedding(out bool control, out bool good, out bool bad)
        {
            Household h = TsfHouse();
            SimDescription[] t = new SimDescription[6];
            for (int i = 0; i < 6; i++) t[i] = TsfMake(h, i < 4 ? CASAgeGenderFlags.Teen : CASAgeGenderFlags.YoungAdult, i % 2 == 0, null, null);
            LongTermRelationshipTypes steady = TsfRomance(t[0], t[1], LongTermRelationshipTypes.Partner), engaged = TsfRomance(t[2], t[3], LongTermRelationshipTypes.Fiancee), grown = TsfRomance(t[4], t[5], LongTermRelationshipTypes.Partner);
            control = grown == LongTermRelationshipTypes.Fiancee || grown == LongTermRelationshipTypes.Spouse;
            bad = steady != LongTermRelationshipTypes.Partner && engaged == LongTermRelationshipTypes.Spouse;
            good = steady == LongTermRelationshipTypes.Partner && engaged == LongTermRelationshipTypes.Fiancee;
            return "teens at Partner became " + steady + ", teens at Fiancee became " + engaged + ", young adults at Partner became " + grown;
        }

        // ---- roommate: nobody is moved or killed, the built actions are read ----

        static string TsfRoommate(out bool control, out bool good, out bool bad)
        {
            Household home = null;
            foreach (Household x in Household.sHouseholdList)
                if (x != null && !x.IsSpecialHousehold && !x.IsActive && x.LotHome != null && x.LotHome.LotType == LotType.Residential && x.AllSimDescriptions.Count <= 4 && (home == null || x.AllSimDescriptions.Count < home.AllSimDescriptions.Count)) home = x;
            if (home == null) throw new McpException("setup: no small household with a house");
            FieldInfo kind = typeof(Lot).GetField("mResidentialSubType", kTsfAll);
            Lot lot = home.LotHome;
            object was = kind.GetValue(lot);
            int[] small = new int[2], pregnant = new int[2], grown = new int[2], none = new int[2];
            SimDescription adult = TsfMake(home, CASAgeGenderFlags.Adult, true, null, null), mom = TsfMake(home, CASAgeGenderFlags.Adult, false, null, null);
            TsfMake(home, CASAgeGenderFlags.Toddler, false, null, null);
            TsfMake(home, CASAgeGenderFlags.Child, true, null, null);
            try
            {
                kind.SetValue(lot, ResidentialLotSubType.kEP9_Apartment);  // the game's own list of apartments, for this call only
                mom.Pregnancy = new Pregnancy();
                string[] keys = { "RemoveRoommate", "KillRoommate" };
                for (int k = 0; k < 2; k++)
                    for (int i = 0; i < kTsfBuilds; i++)
                    {
                        SimDescription d = SimDescription.Find((ulong)TsfGet(TsfAction(keys[k]), "mSimDescriptionId"));
                        if (d == null) none[k]++; else if (d.ChildOrBelow) small[k]++; else if (d.IsPregnant) pregnant[k]++; else grown[k]++;
                    }
            }
            finally { mom.Pregnancy = null; kind.SetValue(lot, was); }
            control = grown[0] > 0 && adult.Household == home;
            bad = small[0] > 0 && pregnant[0] > 0;
            good = small[0] + small[1] + pregnant[0] + pregnant[1] == 0;
            return "of " + kTsfBuilds + " each, remove picked small ones " + small[0] + ", pregnant " + pregnant[0] + ", others " + grown[0] + ", nobody " + none[0]
                + "; kill picked small ones " + small[1] + ", pregnant " + pregnant[1] + ", others " + grown[1] + ", nobody " + none[1];
        }
    }
}
