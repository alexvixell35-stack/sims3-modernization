using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness checks of HorseLoanEnd.cs (docs/12642). Real: EA's situations and EA's calls (Household.SetLot, Household.Add, RunExitBehavior,
    // CanStillProtest). Forced: the moment. Everything is put back in the same step.
    public static partial class Fixes
    {
        static SimDescription sHleHorse;  // the test horse, in a townie household

        static void HleUndo()
        {
            SimDescription d = sHleHorse;
            sHleHorse = null;
            if (d == null) return;
            BorrowHorseSituation loan = d.CreatedSim == null ? null : BorrowHorseSituation.GetBorrowHorseSituation(d.CreatedSim);
            if (loan != null) loan.Exit();
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose(true, false, true);
        }

        static string HleMake(Sim me)
        {
            HleUndo();
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            Household home = null;
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Horse)) { home = h; break; }
            if (home == null) return "no townie household with room for a horse; verdict: SETUP";
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            if (d == null) return "the game made no horse; verdict: SETUP";
            GeneticsPet.AssignRandomTraits(d);
            home.Add(d);
            sHleHorse = d;
            return "horse in a townie household: " + (d.Instantiate(Service.GetPositionInRandomLot(home.LotHome)) != null);
        }

        static Lot HleOtherLot(Lot a, Lot b)
        {
            Lot any = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || ReferenceEquals(l, a) || ReferenceEquals(l, b)) continue;
                if (l.IsResidentialLot && l.Household == null) return l;
                any = l;
            }
            return any;
        }

        static string HleForce(Sim me)
        {
            Sim horse = sHleHorse == null ? null : sHleHorse.CreatedSim;
            Household own = horse == null ? null : horse.Household;
            Lot home = own == null ? null : own.LotHome;
            Lot other = home == null ? null : HleOtherLot(home, me.LotHome);
            try
            {
                if (other == null) return "no horse, or no other lot; verdict: SETUP";
                BorrowHorseSituation loan = BorrowHorseSituation.Create(me, horse);
                if (loan.SituationExited || !ReferenceEquals(loan.Lot, home)) return "no loan; verdict: SETUP";
                me.OnHomeLotChanged(other, me.LotHome);  // healthy: only the rider moves
                bool rider = !loan.SituationExited, homeless, moved, loaded, family;
                try
                {
                    own.SetLot(null);  // healthy: the home is not known yet when the world has loaded
                    HleLoaded(null, null);
                    homeless = !loan.SituationExited;
                    own.SetLot(home);
                    own.SetLot(other);  // the owners move
                    moved = loan.SituationExited;
                }
                finally { own.SetLot(home); }
                loan = BorrowHorseSituation.Create(me, horse);
                FieldInfo lot = typeof(RootSituation).GetField("mLot", kInstAll);
                lot.SetValue(loan, other);  // a loan from an old save: it knows a lot that is not the horse's home
                HleLoaded(null, null);
                loaded = loan.SituationExited;
                loan = BorrowHorseSituation.Create(me, horse);
                own.Remove(sHleHorse);
                me.Household.Add(sHleHorse);  // rider and horse become one family
                family = loan.SituationExited;
                return "kept when only the rider moves: " + rider + ", kept without a home: " + homeless + ", ended after the owners moved: " + moved
                    + ", ended at load: " + loaded + ", ended as one family: " + family
                    + "; verdict: " + (!rider || !homeless ? "WRONG" : moved && loaded && family ? "FIXED" : !moved && !loaded && !family ? "BROKEN" : "WRONG");
            }
            finally { HleUndo(); }
        }

        static BarBrawlSituation BboBrawl(Sim a, Sim b, string state)  // a brawl of two in one of EA's end states
        {
            BarBrawlSituation s = new BarBrawlSituation(a, null);
            List<Sim> all = (List<Sim>)typeof(BarBrawlSituation).GetField("mParticipants", kInstAll).GetValue(s);
            all.Add(a);
            all.Add(b);
            Type t = typeof(BarBrawlSituation).GetNestedType(state, BindingFlags.NonPublic);
            s.SetState((Situation)t.GetConstructor(new Type[] { typeof(BarBrawlSituation) }).Invoke(new object[] { s }));
            return s;
        }

        static void BboClear(Sim s)
        {
            s.BuffManager.RemoveElement(BuffNames.GreatBrawl);
            s.BuffManager.RemoveElement(BuffNames.LostTheBrawl);
        }

        static string BboForce(Sim a)
        {
            Sim b = null;
            foreach (Sim s in a.Household.Sims) if (!ReferenceEquals(s, a) && s.SimDescription.YoungAdultOrAbove) { b = s; break; }
            if (b == null) return "no second adult in the household; verdict: SETUP";
            BarBrawlSituation brawl = null;
            Relationship r = Relationship.Get(a, b, true);
            float before = r.LTR.Liking;
            try
            {
                BboClear(a); BboClear(b);
                brawl = BboBrawl(a, b, "BarBrawlStateWinnersAndLosers");  // healthy: a brawl with a loser
                brawl.RunExitBehavior(b, false);
                bool loser = b.BuffManager.HasElement(BuffNames.LostTheBrawl) && !b.BuffManager.HasElement(BuffNames.GreatBrawl);
                brawl.Exit();
                BboClear(b);
                brawl = BboBrawl(a, b, "BarBrawlStateCamaraderie");  // EA's two calls at the end of StartBrawl
                float l0 = r.LTR.Liking;
                bool good = brawl.RunExitBehavior(a);
                float l1 = r.LTR.Liking;
                brawl.RunExitBehavior(b, !good);
                float l2 = r.LTR.Liking;
                bool ga = a.BuffManager.HasElement(BuffNames.GreatBrawl), gb = b.BuffManager.HasElement(BuffNames.GreatBrawl);
                if (!good || !ga) return "the attacker got no Great Brawl; verdict: SETUP";
                return "loser unchanged: " + loser + ", attacker has it: " + ga + ", attacked Sim has it: " + gb + ", liking " + (l1 - l0) + " then " + (l2 - l1)
                    + "; verdict: " + (!loser || l2 != l1 ? "WRONG" : gb ? "FIXED" : "BROKEN");
            }
            finally
            {
                if (brawl != null && !brawl.SituationExited) brawl.Exit();
                BboClear(a); BboClear(b);
                r.LTR.SetLiking(before);
            }
        }

        static string PsaForce(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) return "needs University Life; verdict: SETUP";
            Sim t = null;
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.IsHuman && !s.IsSelectable && s.Service == null && !s.IsSimInSituationWhichRulesOutMetaAutonomy) { t = s; break; }
            if (t == null) return "no free townie; verdict: SETUP";
            ConstructorInfo make = typeof(ImprovedProtestSituation).GetConstructor(kInstAll, null, new Type[] { typeof(Sim), typeof(Lot), typeof(DateAndTime), typeof(int),
                typeof(ImprovedProtestSituationType), typeof(ImprovedProtestCauses) }, null);
            FieldInfo max = typeof(ImprovedProtestSituation).GetField("mProtestAttendanceMax", kInstAll);
            ImprovedProtestSituation p = (ImprovedProtestSituation)make.Invoke(new object[] { me, me.LotHome, SimClock.CurrentTime(), 0,
                ImprovedProtestSituationType.StandardProtest, ImprovedProtestCauses.AgainstAtoms });
            try
            {
                p.Protesters.Clear();
                p.Protesters.Add(me.SimDescription.SimDescriptionId);
                max.SetValue(p, 1);
                bool outsider = p.CanStillProtest(t, false);  // healthy: full, and he is not one of them
                p.Protesters.Add(t.SimDescription.SimDescriptionId);
                max.SetValue(p, 3);
                bool room = p.CanStillProtest(t, false);  // healthy: there is room
                max.SetValue(p, 1);
                bool over = p.CanStillProtest(t, false);  // healthy: above the limit EA trims
                max.SetValue(p, 2);
                bool stays = p.CanStillProtest(t, false);
                return "room: " + room + ", outsider at the limit: " + outsider + ", above the limit: " + over + ", protester at the limit stays: " + stays
                    + "; verdict: " + (!room || outsider || over ? "WRONG" : stays ? "FIXED" : "BROKEN");
            }
            finally
            {
                p.Protesters.Clear();  // else EA's clean-up sends them home
                p.Exit();
            }
        }

        delegate string HleStepFn(Sim me);
        static object HleRun(string sw, string what, int slot, HleStepFn make, HleStepFn force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (live != "") line += "hook missing: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make" && make != null) line += make(me);
                else
                {
                    for (int i = 0; i < 4; i++) if (slot + i < c.Length) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        public static object HorseLoanEndCheck(string what) { return HleRun("horseloanend", what, kHleWould, HleMake, HleForce); }
        public static object BrawlBothCheck(string what) { return HleRun("brawlboth", what, kBboWould, null, BboForce); }
        public static object ProtestSignAgainCheck(string what) { return HleRun("protestsignagain", what, kPsaWould, null, PsaForce); }
    }
}
