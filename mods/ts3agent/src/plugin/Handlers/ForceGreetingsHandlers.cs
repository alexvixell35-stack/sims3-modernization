using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros animalloverwave-force, couplewave-force, greetnext-force, clothingkin-force (docs/12407). SIMULATED: "trigger"
    // makes test Sims off the map, gives them place, traits, relationship and clothes data by hand, calls EA's own private method on
    // them and removes them, all in one call; nobody walks or plays an animation. "read" gives the verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceGreetings()
        {
            Dispatcher.Register("animalloverwave_force", ForceAnimalLoverWave);
            Dispatcher.Register("couplewave_force", ForceCoupleWave);
            Dispatcher.Register("greetnext_force", ForceGreetNext);
            Dispatcher.Register("clothingkin_force", ForceClothingKin);
        }

        static object ForceAnimalLoverWave(Args a) { RequireLive(); return GrtRun(a, "animalloverwave", 119781, GrtPets); }
        static object ForceCoupleWave(Args a) { RequireLive(); return GrtRun(a, "couplewave", 119786, GrtCouples); }
        static object ForceGreetNext(Args a) { RequireLive(); return GrtRun(a, "greetnext", 119791, GrtRound); }
        static object ForceClothingKin(Args a) { RequireLive(); return GrtRun(a, "clothingkin", 119796, GrtClothing); }

        const BindingFlags kGrtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sGrtSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sGrtLines = new Dictionary<string, string>();

        // What was measured, whether the control held, whether the fault shows and whether it is gone.
        delegate string GrtBody(out bool control, out bool good, out bool bad);

        // Counters: 'at' would, then fixed, then errors.
        static object GrtRun(Args a, string name, int at, GrtBody body)
        {
            string line;
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sGrtLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119800) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = GrtOn(name);
            int w0 = c[at], f0 = c[at + 1], e0 = c[at + 2];
            bool control, good, bad;
            string text;
            try { text = body(out control, out good, out bad); }
            finally { GrtUndo(); }
            int errors = c[at + 2] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed")
                + "; would " + (c[at] - w0) + ", fixed " + (c[at + 1] - f0) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            sGrtLines[name] = line;
            res["line"] = line;
            return res;
        }

        static bool GrtOn(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", kGrtAll);
                if (m != null) return (bool)m.Invoke(null, new object[] { name });
            }
            throw new McpException("setup: Ts3Fixes.Fixes.ShortcutOn not found");
        }

        static void GrtUndo()
        {
            foreach (SimDescription d in sGrtSims)
            {
                try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sGrtSims.Clear();
        }

        // A test Sim off the map, in a home of its own without a lot, without traits, whose lot field says 'lot'.
        static Sim GrtMake(CASAgeGenderFlags age, CASAgeGenderFlags gender, Lot lot)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = gender; s.GivenName = "Made" + sGrtSims.Count; s.FamilyName = "Grt";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sGrtSims.Add(d);
            Household h = Household.Create();
            h.Name = "Grt";
            h.Add(d);
            d.TraitManager.RemoveAllElements();
            Sim m = d.Instantiate(Vector3.OutOfWorld);
            if (m == null || m.LookAtManager == null || m.InteractionQueue == null) throw new McpException("setup: the test Sim has no body");
            m.Autonomy.IncrementAutonomyDisabled();
            m.InteractionQueue.CancelAllInteractions();
            typeof(GameObject).GetField("mLotCurrent", kGrtAll).SetValue(m, lot);
            if (m.LotCurrent != lot) throw new McpException("setup: the test Sim's lot did not take");
            return m;
        }

        static Lot GrtLot()
        {
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot) return l;
            throw new McpException("setup: this world has no community lot");
        }

        static Sim GrtAdult() { return GrtMake(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GrtLot()); }

        // Another Sim two metres in front of 'me', who is in this relationship with her.
        static Sim GrtMeet(Sim me, float side, LongTermRelationshipTypes t, float liking)
        {
            Sim o = GrtAdult();
            Vector3 f = me.ForwardVector;
            o.SetPosition(me.Position + f * 2f + new Vector3(-f.z, 0f, f.x) * side);
            if (me.GetDotProductToObject(o) < 0.5f) throw new McpException("setup: the other Sim does not stand in front");
            if (t == LongTermRelationshipTypes.Stranger) return o;
            Relationship r = Relationship.Get(me, o, true);
            r.LTR.ForceChangeState(t);
            typeof(LongTermRelationship).GetField("mLiking", kGrtAll).SetValue(r.LTR, liking);
            if (r.LTR.CurrentLTR != t || r.LTR.Liking != liking) throw new McpException("setup: the relationship did not become " + t);
            return o;
        }

        static Dictionary<SimDescription, DateAndTime> GrtSeen(Sim s)
        {
            return (Dictionary<SimDescription, DateAndTime>)typeof(LookAtManager).GetField("mLastReactTime", kGrtAll).GetValue(s.LookAtManager);
        }

        // Delegates, because Mono refuses MethodInfo.Invoke with a target on a method ts3fixes has swapped (tools/selftest/swapinvoke).
        delegate void GrtCheckFn(Sim seen, ref bool played);
        delegate void GrtWaveFn(Sim seen, Relationship r, ref bool played);
        delegate void GrtClothesFn(Sim seer, ReactionBroadcaster b);
        delegate void GrtRoundFn(Sim s, bool isPreggo, bool isWildHorse, bool isDeer, ref bool foundEnemy, ref bool foundLover, ref bool played, ref bool areAttracted);

        static Delegate GrtBind(Type d, object target, string method)
        {
            MethodInfo m = target.GetType().GetMethod(method, kGrtAll);
            if (m == null) throw new McpException("setup: " + method + " not found");
            return Delegate.CreateDelegate(d, target, m);  // bind-ok: private, not virtual, on its own class
        }

        // One of EA's private checks for one Sim who sees another; gives back EA's flag "something was played this round".
        static bool GrtPet(Sim me, Sim seen)
        {
            bool played = false;
            ((GrtCheckFn)GrtBind(typeof(GrtCheckFn), new SimUpdate(me), "CheckForPetReaction"))(seen, ref played);
            return played;
        }

        static bool GrtWave(Sim me, Sim seen)
        {
            bool played = false;
            ((GrtWaveFn)GrtBind(typeof(GrtWaveFn), new SimUpdate(me), "CheckForWave"))(seen, Relationship.Get(me, seen, false), ref played);
            return played;
        }

        static string GrtB(bool b) { return b ? "yes" : "no"; }

        static string GrtPets(out bool control, out bool good, out bool bad)
        {
            Sim me = GrtAdult(), plain = GrtAdult();
            if (!me.TraitManager.AddElement(TraitNames.AnimalLover)) throw new McpException("setup: no Animal Lover trait (Pets not installed)");
            Sim person = GrtMeet(me, 0f, LongTermRelationshipTypes.Stranger, 0f), pet = GrtMeet(me, 0.5f, LongTermRelationshipTypes.Stranger, 0f);
            bool thrilled = GrtPet(me, person), noted = GrtSeen(me).ContainsKey(person.SimDescription);
            bool dog, other;
            CASAgeGenderFlags was = pet.SimDescription.Species;
            pet.SimDescription.Species = CASAgeGenderFlags.Dog;  // for these two calls only
            try { dog = GrtPet(me, pet); other = GrtPet(plain, pet); }
            finally { pet.SimDescription.Species = was; }
            control = dog && !other;
            good = !thrilled && !noted; bad = thrilled;
            return "an Animal Lover who sees a strange person is thrilled: " + GrtB(thrilled) + " (reaction noted " + GrtB(noted) + "); who sees a dog: " + GrtB(dog) + "; a Sim without the trait who sees a dog: " + GrtB(other);
        }

        static string GrtCouples(out bool control, out bool good, out bool bad)
        {
            Sim me = GrtAdult();
            Sim partner = GrtMeet(me, 0f, LongTermRelationshipTypes.Partner, 80f);
            bool pair = GrtWave(me, partner), noted = GrtSeen(me).ContainsKey(partner.SimDescription);
            // each control has a Sim of her own: one look at a time is EA's rule
            Sim me2 = GrtAdult(), me3 = GrtAdult(), me4 = GrtAdult();
            bool friend = GrtWave(me2, GrtMeet(me2, 0f, LongTermRelationshipTypes.Friend, 50f));
            bool ex = GrtWave(me3, GrtMeet(me3, 0f, LongTermRelationshipTypes.Ex, 50f));
            bool cold = GrtWave(me4, GrtMeet(me4, 0f, LongTermRelationshipTypes.Partner, -50f));
            control = friend && !ex && !cold;
            good = pair && noted; bad = !pair && !noted;
            return "a wave to the partner: " + GrtB(pair) + " (reaction noted " + GrtB(noted) + "); to a friend " + GrtB(friend) + ", to an ex " + GrtB(ex) + ", to a partner she dislikes " + GrtB(cold);
        }

        // One round of 'me' over two friends who stand in front of her, with EA's one flag. Which of the two got a new greeting?
        static void GrtTwo(bool firstGreeted, out bool first, out bool second)
        {
            Sim me = GrtAdult(), a = GrtMeet(me, 0f, LongTermRelationshipTypes.Friend, 50f), b = GrtMeet(me, 0.5f, LongTermRelationshipTypes.Friend, 50f);
            Dictionary<SimDescription, DateAndTime> seen = GrtSeen(me);
            DateAndTime before = SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, 1f), t;
            seen.Clear();
            if (firstGreeted) seen[a.SimDescription] = before;
            GrtRoundFn see = (GrtRoundFn)GrtBind(typeof(GrtRoundFn), new SimUpdate(me), "DoSimEnvironmentUpdateInternal");
            bool enemy = false, lover = false, played = false, attracted = false;
            see(a, false, false, false, ref enemy, ref lover, ref played, ref attracted);
            see(b, false, false, false, ref enemy, ref lover, ref played, ref attracted);
            first = seen.TryGetValue(a.SimDescription, out t) && t.Ticks != before.Ticks;
            second = seen.ContainsKey(b.SimDescription);
        }

        static string GrtRound(out bool control, out bool good, out bool bad)
        {
            bool a, b, c, d;
            GrtTwo(true, out a, out b);
            GrtTwo(false, out c, out d);
            control = !a && c && !d;
            good = b; bad = !b;
            return "two friends in one round, the first one greeted an hour ago: first " + GrtB(a) + ", second " + GrtB(b) + "; nobody greeted yet: first " + GrtB(c) + ", second " + GrtB(d);
        }

        // What 'seer' does about 'dressed' in swimwear at the wrong place: the reaction EA put into the queue.
        static string GrtSees(Sim seer, Sim dressed)
        {
            ReactionBroadcaster b = (ReactionBroadcaster)Activator.CreateInstance(typeof(ReactionBroadcaster), true);
            FieldInfo who = typeof(ReactionBroadcaster).GetField("mBroadcastingObject", kGrtAll);
            who.SetValue(b, dressed);
            try { ((GrtClothesFn)GrtBind(typeof(GrtClothesFn), dressed, "ConsiderReactingToClothing"))(seer, b); }
            finally { who.SetValue(b, null); }
            foreach (InteractionInstance i in seer.InteractionQueue.InteractionList)
            {
                ReactionInteraction r = i as ReactionInteraction;
                if (r != null) return r.ReactionType.ToString();
            }
            return "nothing";
        }

        static Sim GrtSwimmer(CASAgeGenderFlags age)
        {
            Sim s = GrtMake(age, CASAgeGenderFlags.Female, GrtLot());
            FieldInfo f = typeof(Sim).GetField("mVisibleOutfitInfo", kGrtAll);
            Sim.OutfitInfo o = (Sim.OutfitInfo)f.GetValue(s);
            o.RevealingScore = 1;
            f.SetValue(s, o);
            typeof(Sim).GetField("mIsDressedInappropriately", kGrtAll).SetValue(s, true);
            return s;
        }

        // A grown man whose taste includes women.
        static Sim GrtSeer()
        {
            Sim s = GrtMake(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GrtLot());
            typeof(SimDescription).GetField("mGenderPreferenceFemale", kGrtAll).SetValue(s.SimDescription, 100);
            if (!s.SimDescription.CanAutonomouslyBeRomanticWithGender(CASAgeGenderFlags.Female)) throw new McpException("setup: the taste did not take");
            return s;
        }

        static string GrtClothing(out bool control, out bool good, out bool bad)
        {
            Sim brother = GrtSeer(), sister = GrtSwimmer(CASAgeGenderFlags.Adult);
            brother.SimDescription.Genealogy.AddSibling(sister.SimDescription.Genealogy);
            if (!brother.SimDescription.Genealogy.IsBloodRelated(sister.SimDescription.Genealogy)) throw new McpException("setup: the two did not become siblings");
            string kin = GrtSees(brother, sister), teen = GrtSees(GrtSeer(), GrtSwimmer(CASAgeGenderFlags.Teen)), woman = GrtSees(GrtSeer(), GrtSwimmer(CASAgeGenderFlags.Adult));
            string smitten = ReactionTypes.Excited.ToString();  // EA's reaction to somebody attractive
            control = woman == smitten;
            good = kin != smitten && teen != smitten && kin != "nothing" && teen != "nothing"; bad = kin == smitten && teen == smitten;
            return "an adult's reaction to swimwear in the wrong place: on his sister " + kin + ", on a teenager " + teen + ", on a woman who is not related " + woman;
        }
    }
}
