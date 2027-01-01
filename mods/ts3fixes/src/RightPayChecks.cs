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
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of RightPay.cs (docs/12696). Real: EA's states, orders, tests and its own refusals. Forced: the moment (the officer is there, the pet has a
    // deed to praise, the machine is taken). Test game only, never saved.
    public static partial class Fixes
    {
        delegate string RgpStep(string what, Sim me);
        delegate void RgpScore(ref float score, SkillNames skill);
        delegate void RgpPush(Sim pet, Sim savedSim);

        static readonly List<Sim> sRgpMade = new List<Sim>();
        static Sim sRgpWho, sRgpCat;
        static bool sRgpStill;
        static string sRgpText = "";

        // A grown Sim of the family at home, the same one until "clean".
        static Sim RgpWho()
        {
            if (sRgpWho != null && !sRgpWho.HasBeenDestroyed) return sRgpWho;
            sRgpWho = null;
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return null;
            if (RgpGrown(a)) sRgpWho = a;
            else foreach (Sim s in a.Household.Sims) if (RgpGrown(s)) { sRgpWho = s; break; }
            return sRgpWho;
        }

        static bool RgpGrown(Sim s) { return s != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotHome != null && s.LotCurrent == s.LotHome; }

        // The teen of the family, as in a real arrest for street art; without one a child, whom the game refuses for the same reason (the age).
        static Sim RgpMinor(Sim me)
        {
            Sim kid = null;
            foreach (Sim s in me.Household.Sims)
            {
                if (s == null || !s.IsHuman || !s.InWorld) continue;
                if (s.SimDescription.Teen) return s;
                if (s.SimDescription.Child) kid = s;
            }
            return kid;
        }

        static Sim RgpNpc(Sim near)
        {
            if (PizzaDelivery.Instance == null) return null;
            Sim s = PizzaDelivery.Instance.CreateNpcSim(Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), near.Position);
            if (s != null) { s.Autonomy.IncrementAutonomyDisabled(); sRgpMade.Add(s); }
            return s;
        }

        static object RgpCheck(string sw, string what, int slot, RgpStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = RgpWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += RgpClean(me);
                else if (me == null) line += "no grown Sim of the family at home; verdict: SETUP";
                else
                {
                    if (what == "make" || what == "force") for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string RgpClean(Sim me)
        {
            int n = sRgpMade.Count;
            foreach (Sim s in sRgpMade) if (s != null && !s.HasBeenDestroyed) s.Destroy();
            sRgpMade.Clear();
            if (sRgpCat != null)
            {
                SimDescription d = sRgpCat.SimDescription;
                if (!sRgpCat.HasBeenDestroyed) sRgpCat.Destroy();
                if (d != null && d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                sRgpCat = null;
                n++;
            }
            if (sRgpStill && me != null && !me.HasBeenDestroyed) { me.InteractionQueue.CancelAllInteractions(); me.Autonomy.DecrementAutonomyDisabled(); }
            sRgpStill = false;
            sRgpWho = null;
            return "test Sims taken away " + n;
        }

        // ---- fineistaken. A teen or child of the family is the one caught: the game's own test refuses the arrest and the lecture for everyone below young adult.

        static string RgpFineOne(Sim caught, Sim cop, string state, int fine)
        {
            CaughtSituation c = (CaughtSituation)Activator.CreateInstance(typeof(CaughtSituation), true);
            typeof(RootSituation).GetField("mLot", kInstAll).SetValue(c, caught.LotCurrent);
            c.SimToArrest = caught;
            c.Cop = cop;
            c.FineAmount = fine;
            c.TNSName = TNSNames.BustedStreaking;
            Household h = caught.Household;
            int before = h.FamilyFunds;
            try { c.SetState((Situation)Activator.CreateInstance(typeof(CaughtSituation).GetNestedType(state, kRgpNest), new object[] { c })); }
            finally
            {
                string child = c.GetLeaf().GetType().Name;
                sRgpText = child;
                c.Exit();
            }
            return (before - h.FamilyFunds).ToString();
        }

        static string RgpFineForce(string what, Sim me)
        {
            Sim kid = RgpMinor(me), cop = RgpNpc(me);
            if (kid == null || cop == null) return "teen or child of the family " + (kid != null) + ", officer " + (cop != null) + "; verdict: SETUP";
            Household h = me.Household;
            int had = h.FamilyFunds;
            string away, home, poor, s1, s2;
            try
            {
                h.SetFamilyFunds(5000);
                away = RgpFineOne(kid, cop, "MakeArrest", 500); s1 = sRgpText;
                home = RgpFineOne(kid, cop, "PresentFine", 500); s2 = sRgpText;
                h.SetFamilyFunds(200);
                poor = RgpFineOne(kid, cop, "MakeArrest", 500);
            }
            finally { h.SetFamilyFunds(had); cop.InteractionQueue.CancelAllInteractions(); }
            string line = "arrest refused, notice shown " + (s1 == "RideOffIntoTheSunset") + ": taken " + away + "; lecture refused at home, notice shown " + (s2 == "RideOffIntoTheSunset") + ": taken " + home + "; family with 200: taken " + poor + "; caught a " + (kid.SimDescription.Teen ? "teen" : "child");
            if (s1 != "RideOffIntoTheSunset" || s2 != s1 || home != "500") return line + "; verdict: SETUP";
            return line + "; verdict: " + (away == "0" && poor == "0" ? "BROKEN" : away == "500" && poor == "200" ? "FIXED" : "WRONG");
        }

        public static object FineIsTakenCheck(string what) { return RgpCheck("fineistaken", what, kRgpFine, RgpFineForce); }

        // ---- raidskill: EA's own score of both skills for a test Sim, and what it is worth by EA's thresholds at the middle mood of 0.

        static float RgpRaidScore(Sim s, out float athletic)
        {
            Hideout.RaidCriminals raid = new Hideout.RaidCriminals();
            raid.InstanceActor = s;
            raid.Actor = s;  // an action keeps its Sim in two places, and EA's score asks this one
            RgpScore score = (RgpScore)Bind(typeof(RgpScore), raid, typeof(Hideout.RaidCriminals).GetMethod("UpdateSuccessScore", kInstAll));
            float f = 0f;
            score(ref f, SkillNames.Athletic);
            athletic = f;
            score(ref f, SkillNames.Logic);
            return f;
        }

        static void RgpLevel(Sim s, SkillNames name, int level)
        {
            Skill k = s.SkillManager.GetElement(name) as Skill ?? s.SkillManager.AddElement(name) as Skill;
            while (k.SkillLevel < level && k.SkillLevel < k.MaxSkillLevel) k.ForceSkillLevelUp(k.SkillLevel + 1);
        }

        static float RgpHideout(string name) { return (float)typeof(Hideout).GetField(name, BindingFlags.Static | kRgpNest).GetValue(null); }

        static string RgpReward(float score)
        {
            score += (float)-MoodManager.kMoodMinValue / (Math.Abs(MoodManager.kMoodMinValue) + MoodManager.kMoodSuperBarEnd);
            return score < RgpHideout("kThresholdBetweenFailureAndMildSuccess") ? "failure" : score < RgpHideout("kThresholdBetweenMildSuccessAndSuccess") ? "small" : "big";
        }

        static string RgpRaidForce(string what, Sim me)
        {
            Sim s = RgpNpc(me);
            if (s == null) return "no test Sim; verdict: SETUP";
            if (s.SkillManager.GetElement(SkillNames.Athletic) != null) s.SkillManager.RemoveElement(SkillNames.Athletic);
            if (s.SkillManager.GetElement(SkillNames.Logic) != null) s.SkillManager.RemoveElement(SkillNames.Logic);
            float a, none = RgpRaidScore(s, out a), nine, full;
            RgpLevel(s, SkillNames.Athletic, 9);
            RgpLevel(s, SkillNames.Logic, 9);
            int l1 = s.SkillManager.GetSkillLevel(SkillNames.Athletic), l2 = s.SkillManager.GetSkillLevel(SkillNames.Logic);
            nine = RgpRaidScore(s, out a);
            float athletic = a;
            RgpLevel(s, SkillNames.Athletic, 10);
            RgpLevel(s, SkillNames.Logic, 10);
            int l3 = s.SkillManager.GetSkillLevel(SkillNames.Athletic), l4 = s.SkillManager.GetSkillLevel(SkillNames.Logic);
            full = RgpRaidScore(s, out a);
            string line = "no skills: " + none.ToString("0.0") + "; levels " + l1 + " and " + l2 + ": " + nine.ToString("0.0") + ", at mood 0 " + RgpReward(nine) + "; levels " + l3 + " and " + l4 + ": " + full.ToString("0.0") + ", at mood 0 " + RgpReward(full);
            if (l1 != 9 || l2 != 9 || l3 != 10 || l4 != 10) return line + "; verdict: SETUP";
            bool rest = none == 0f && Math.Abs(full - 2f) < 0.01f;
            return line + "; verdict: " + (!rest ? "WRONG" : nine == 0f ? "BROKEN" : Math.Abs(nine - 1.8f) < 0.01f && Math.Abs(athletic - 0.9f) < 0.01f ? "FIXED" : "WRONG");
        }

        public static object RaidSkillCheck(string what) { return RgpCheck("raidskill", what, kRgpRaid, RgpRaidForce); }

        // ---- petcalled. A kitten with a deed to praise: the game refuses both talks of the coin, so the outcome does not hang on it.

        static bool RgpAllows(Sim me, Sim pet, string key)
        {
            return RgpTalk(key).CreateInstance(pet, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test();
        }

        // How near the pet may be for the game to refuse the call (the shipped tuning says 7 m, the code 5 m).
        static float RgpCallMin()
        {
            return (float)Math.Sqrt((float)typeof(Sim.CallPet).GetField("kMinCallPetDistanceSqr", BindingFlags.Static | kRgpNest).GetValue(null));
        }

        static string RgpPetStep(string what, Sim me)
        {
            if (what == "make")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
                if (!sRgpStill) { me.Autonomy.IncrementAutonomyDisabled(); sRgpStill = true; }
                me.InteractionQueue.CancelAllInteractions();
                sRgpCallEnd = 0;
                sRgpText = "";
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                if (d == null) return "no kitten; verdict: SETUP";
                me.Household.Add(d);
                Vector3 at = Vector3.Invalid;
                float min = RgpCallMin() + 1f;
                for (int i = 0; i < 16 && at == Vector3.Invalid; i++)
                {
                    Vector3 dir = new Vector3((float)Math.Cos(i * Math.PI / 4), 0f, (float)Math.Sin(i * Math.PI / 4)), pos, fwd;
                    if (GlobalFunctions.FindGoodLocation(me, new World.FindGoodLocationParams(me.Position + dir * (i < 8 ? min + 2f : min + 5f)), out pos, out fwd) && (pos - me.Position).LengthSqr() > min * min) at = pos;
                }
                if (at == Vector3.Invalid) { me.Household.RemoveSimKeepHousehold(d); return "no free place more than " + min.ToString("0.0") + " m away; verdict: SETUP"; }
                sRgpCat = d.Instantiate(at);
                if (sRgpCat == null) return "the kitten did not come; verdict: SETUP";
                sRgpCat.Autonomy.IncrementAutonomyDisabled();
                Relationship.Get(me, sRgpCat, true).LTR.SetLiking(80f);
                return "ready True";
            }
            if (sRgpCat == null || sRgpCat.HasBeenDestroyed) return "no kitten; verdict: SETUP";
            if (what == "start")
            {
                me.InteractionQueue.CancelAllInteractions();
                sRgpCat.InteractionQueue.CancelAllInteractions();
                float far = (sRgpCat.Position - me.Position).Length();
                if (far <= RgpCallMin()) return "the kitten is only " + far.ToString("0.0") + " m away, the game wants " + RgpCallMin().ToString("0.0") + "; verdict: SETUP";
                sRgpCat.SimDescription.PetManager.GetPetReinforcementManager().AddEvent(TraitNames.DestructivePet, "Ts3Fixes check", 1f, false, false);
                bool praise = RgpAllows(me, sRgpCat, "PraisePet"), pet = RgpAllows(me, sRgpCat, "Pet On Floor Auto Accept"), plain = RgpAllows(me, sRgpCat, "Pet On Floor");
                // a cat that saved a Sim from death: EA's order
                object saved = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(GrimReaperSituation.PostPetSave));
                ((RgpPush)Bind(typeof(RgpPush), saved, typeof(GrimReaperSituation.PostPetSave).GetMethod("PushPetSocial", kInstAll)))(sRgpCat, me);
                bool thanks = RgpHasTalk(me, sRgpCat);
                foreach (InteractionInstance i in new List<InteractionInstance>(me.InteractionQueue.InteractionList)) if (RgpIsTalk(i, sRgpCat)) me.InteractionQueue.CancelInteraction(i, false);
                bool called = me.InteractionQueue.Add(Sim.CallPet.Singleton.CreateInstance(sRgpCat, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                sRgpText = "allowed: praise " + praise + ", auto accept " + pet + ", plain " + plain + "; after a rescue ordered " + thanks;
                return sRgpText + "; call taken " + called;
            }
            string line = sRgpText + "; the pet came " + (sRgpCallEnd != 0) + ", then ordered " + (sRgpCallEnd == 2);
            if (sRgpCallEnd == 0) return line + "; on the way";
            if (sRgpText.IndexOf("praise False, auto accept False, plain True") < 0) return line + "; verdict: SETUP";
            bool rescue = sRgpText.IndexOf("rescue ordered True") >= 0;
            return line + "; verdict: " + (!rescue && sRgpCallEnd == 1 ? "BROKEN" : rescue && sRgpCallEnd == 2 ? "FIXED" : "WRONG");
        }

        public static object PetCalledCheck(string what) { return RgpCheck("petcalled", what, kRgpPet, RgpPetStep); }

        // ---- sculptwatch: EA's own state after the talk, with a third Sim at the machine, with a free one, and with the other Sim failing a moment later.

        static Situation RgpShapeStart(BodySculptor m, Sim me, Sim other)
        {
            Situation s = (Situation)Activator.CreateInstance(sRgpShaping, true);
            sRgpMachine.SetValue(s, m);
            sRgpAsker.SetValue(s, me);
            sRgpShaped.SetValue(s, other);
            s.SetState((Situation)Activator.CreateInstance(sRgpDoIt, new object[] { s }));
            return s;
        }

        static InteractionInstance RgpShapeOrder(Sim s, BodySculptor m)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.Target == m) return i;
            return null;
        }

        static void RgpShapeOver(Situation s, BodySculptor m, Sim me, Sim other)
        {
            InteractionInstance i;
            s.Exit();
            if ((i = RgpShapeOrder(other, m)) != null) other.InteractionQueue.CancelInteraction(i, false);
            if ((i = RgpShapeOrder(me, m)) != null) me.InteractionQueue.CancelInteraction(i, false);
        }

        static string RgpShapeForce(string what, Sim me)
        {
            BodySculptor m = GlobalFunctions.CreateObjectOutOfWorld("BodySculptor") as BodySculptor;
            if (m == null) return "the body sculptor was not made; verdict: SETUP";
            Sim other = RgpNpc(me), third = RgpNpc(me);
            if (other == null || third == null) { m.Destroy(); return "no test Sims; verdict: SETUP"; }
            bool charged, order1, watch1, order2, watch2, watch3;
            try
            {
                m.SetPosition(me.Position);
                m.AddToWorld();
                charged = m.Charged && !m.InUse;
                m.AddToUseList(third);
                Situation s = RgpShapeStart(m, me, other);
                order1 = RgpShapeOrder(other, m) != null;
                watch1 = RgpShapeOrder(me, m) != null;
                RgpShapeOver(s, m, me, other);
                m.RemoveFromUseList(third);
                s = RgpShapeStart(m, me, other);
                InteractionInstance o = RgpShapeOrder(other, m);
                order2 = o != null;
                watch2 = RgpShapeOrder(me, m) != null;
                if (o != null) other.InteractionQueue.CancelInteraction(o, false);
                watch3 = RgpShapeOrder(me, m) != null;
                RgpShapeOver(s, m, me, other);
            }
            finally { m.Destroy(); }
            string line = "machine ready " + charged + "; taken by a third Sim: other Sim goes " + order1 + ", asker watches " + watch1 + "; free: goes " + order2 + ", watches " + watch2 + "; the other gives up: watches " + watch3;
            if (!charged || order1 || !order2) return line + "; verdict: SETUP";
            return line + "; verdict: " + (!watch2 ? "WRONG" : watch1 && watch3 ? "BROKEN" : !watch1 && !watch3 ? "FIXED" : "WRONG");
        }

        public static object SculptWatchCheck(string what) { return RgpCheck("sculptwatch", what, kRgpShape, RgpShapeForce); }
    }
}
