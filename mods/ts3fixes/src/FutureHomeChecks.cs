using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of FutureHome.cs (docs/12720), in an ordinary town. Forced in all: the game is told for the length of one step that this is Oasis Landing (EA's own debug value
    // GameUtils.CheatOverrideCurrentWorld). "make" puts two women of our own beside the selected Sim, "clean" takes them away. Test game only, never saved.
    //   futurejobs      EA's tests for the profession orders and EA's check of a wish, at home, in Oasis Landing and at University, for a grown Sim of the family.
    //   futureambition  a woman with a real job goes away (EA's short description is written), EA's fix-up takes the job off, EA's alarm step gives the moodlet or not. Forced: the description names other jobs, or none.
    //   babychoice      a pregnancy with a chosen baby through EA's packing, unpacking and merge, both ways a pregnancy comes home.
    //   paradoxdive     EA's last step of the time paradox. Forced: the lot counts as a diving lot and the woman as being on its floor, in that step. look: some minutes later.
    public static partial class Fixes
    {
        static readonly List<Sim> sFhSims = new List<Sim>();
        static DateAndTime sFhpSince;
        static bool sFhpReady;

        static object FhCheck(string sw, string what, int slot, WklForceFh force, WklForceFh look, bool women)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += FhClean();
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (what == "make") { FhClean(); line += "test Sims ready " + (FhWoman(me) && FhWoman(me)); }
                else if (women && (sFhSims.Count < 2 || sFhSims[0].HasBeenDestroyed || sFhSims[1].HasBeenDestroyed) && what == "force") line += "no test Sims; verdict: SETUP";
                else if (what == "look" && look != null) line += look(me);
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        delegate string WklForceFh(Sim me);

        static bool FhWoman(Sim near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return false;
            Household.NpcHousehold.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s == null) return false;
            sFhSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            Vector3 pos, fwd;
            if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near.Position), out pos, out fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return true;
        }

        static string FhClean()
        {
            int bad = 0;
            sFhpReady = false;
            sFhpLast = null;
            foreach (Sim s in sFhSims)
                try
                {
                    SimDescription d = s.SimDescription;
                    if (d == null) continue;
                    Urnstone grave = Urnstone.FindGhostsGrave(d);
                    if (grave != null) grave.Destroy();
                    if (!s.HasBeenDestroyed) s.Destroy();
                    ulong id = d.SimDescriptionId;
                    d.Dispose();
                    MiniSimDescription.RemoveMSD(id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sFhSims.Clear();
            return "test Sims taken away, failed " + bad;
        }

        // ---- futurejobs --------------------------------------------------------------------------------------------------

        static Sim FhjGrown(Sim me)
        {
            foreach (Sim s in me.Household.Sims)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsEP11Bot && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsDead
                    && (s.Occupation == null || (s.Occupation.Guid != OccupationNames.PrivateEye && s.Occupation.Guid != OccupationNames.Painter
                        && s.Occupation.Guid != OccupationNames.BotBuilder && s.Occupation.Guid != OccupationNames.Medical))) return s;
            return null;
        }

        static string FhjWish(Sim s, uint id, ActiveNodeBase.NodeSubject subject)
        {
            SocialNodeInstance i = DreamsAndPromisesManager.CreateOneOffDreamInstance(id, 1, 0f, SocialNodeInstance.SocialAction.kActor);
            if (i == null) return "no such wish";
            ActiveDreamNode n = new ActiveDreamNode(s, i, null, false, subject);
            n.IsOneOffNode = true;
            n.SetSubject(subject);
            ActiveNodeBase.CheckResult r = n.RunCheckFunction();
            return r == ActiveNodeBase.CheckResult.kBecomeActive ? "shown" : r == ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible ? "hidden" : r.ToString();
        }

        static string FhjJobWish(Sim s, OccupationNames job) { return FhjWish(s, 3772114438u, ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Career, (ulong)job)); }

        static string FhjIn(Sim s, WorldName world)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            GameUtils.CheatOverrideCurrentWorld = world;
            try
            {
                return "order on the computer " + Career.FindProfessionTest(s) + ", Private Eye " + ActiveCareer.CanAddActiveCareer(s.SimDescription, OccupationNames.PrivateEye)
                    + ", painter " + ActiveCareer.CanAddActiveCareer(s.SimDescription, OccupationNames.Painter)
                    + ", bot builder " + ActiveCareer.CanAddActiveCareer(s.SimDescription, OccupationNames.BotBuilder)
                    + ", wishes: Private Eye " + FhjJobWish(s, OccupationNames.PrivateEye) + ", Medical " + FhjJobWish(s, OccupationNames.Medical)
                    + ", painter " + FhjJobWish(s, OccupationNames.Painter) + ", bot builder " + FhjJobWish(s, OccupationNames.BotBuilder)
                    + ", trip " + FhjWish(s, 3814088030u, ActiveNodeBase.NodeSubject.Create());
            }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
        }

        static string FhjForce(Sim me)
        {
            Sim s = FhjGrown(me);
            if (s == null) return "no grown Sim of the family who is neither private eye, painter, bot builder nor in Medical; verdict: SETUP";
            object job = s.Occupation;
            const string open = "order on the computer True, Private Eye True, painter True, bot builder True, wishes: Private Eye shown, Medical shown, painter shown, bot builder shown, trip shown",
                shut = "order on the computer False, Private Eye False, painter True, bot builder True, wishes: Private Eye hidden, Medical hidden, painter shown, bot builder shown, trip hidden",
                study = "order on the computer True, Private Eye True, painter True, bot builder True, wishes: Private Eye shown, Medical shown, painter shown, bot builder shown, trip hidden";
            string home = FhjIn(s, WorldName.Undefined), future = FhjIn(s, WorldName.FutureWorld), school = FhjIn(s, WorldName.University);
            bool same = ReferenceEquals(job, s.Occupation);
            return "at home: " + home + "; in Oasis Landing: " + future + "; at University: " + school + "; own job untouched " + same
                + "; verdict: " + (home != open ? "SETUP" : !same ? "WRONG" : future == open && school == open ? "BROKEN" : future == shut && school == study ? "FIXED" : "WRONG");
        }

        public static object FutureJobsCheck(string what) { return FhCheck("futurejobs", what, kFhj, FhjForce, null, false); }

        // ---- futureambition ----------------------------------------------------------------------------------------------

        static bool FhaAsk(Sim s)
        {
            s.BuffManager.RemoveElement(BuffNames.AnxiousToAdvance);
            s.AddAnxiousToAdvance();
            bool there = s.BuffManager.HasElement(BuffNames.AnxiousToAdvance);
            s.BuffManager.RemoveElement(BuffNames.AnxiousToAdvance);
            return there;
        }

        static string FhaForce(Sim me)
        {
            Sim her = sFhSims[0];
            SimDescription d = her.SimDescription;
            her.TraitManager.RemoveAllElements();
            her.TraitManager.AddElement(TraitNames.Ambitious);
            if (!her.HasTrait(TraitNames.Ambitious) || d.CareerManager == null) return "ambitious " + her.HasTrait(TraitNames.Ambitious) + ", can have a job " + (d.CareerManager != null) + "; verdict: SETUP";
            bool idle = FhaAsk(her);  // at home without a job, as EA means it
            Career work = null;
            foreach (OccupationNames n in new OccupationNames[] { OccupationNames.Medical, OccupationNames.Business, OccupationNames.Political, OccupationNames.Culinary })
            {
                Career k = CareerManager.GetStaticCareer(n);
                if (k != null && !k.AvailableInFutureWorld && k.Locations.Count > 0) { work = k; break; }
            }
            if (work == null) return "no workplace in this town; verdict: SETUP";
            AcquireOccupationParameters p = new AcquireOccupationParameters(work.Locations[0], false, false);
            p.ForceAutomaticChange = true;
            bool hired = d.AcquireOccupation(p) && her.Occupation != null;
            if (!hired) return "job taken False; verdict: SETUP";
            MiniSimDescription.AddMiniSim(d);  // the departure
            bool gone, there, never, star, own;
            Occupation sky = CareerManager.GetStaticOccupation(OccupationNames.Astronomer), paint = CareerManager.GetStaticOccupation(OccupationNames.Painter);
            if (sky == null || paint == null || !sky.AvailableInFutureWorld || string.IsNullOrEmpty(sky.CareerIcon) || string.IsNullOrEmpty(paint.CareerIcon))
                return "Astronomer " + (sky != null) + " works there " + (sky != null && sky.AvailableInFutureWorld) + ", painter " + (paint != null) + ", or no icon; verdict: SETUP";
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            GameUtils.CheatOverrideCurrentWorld = WorldName.FutureWorld;
            try
            {
                d.CareerManager.OnLoadFixup();  // the arrival
                gone = her.Occupation == null;
                there = FhaAsk(her);
                MiniSimDescription m = MiniSimDescription.Find(d.SimDescriptionId);
                if (m == null) return "no short description; verdict: SETUP";
                // Two visitors whose job did come along and who quit it there.
                m.JobOrServiceName = sky.CareerEntryTitle;
                m.JobIcon = sky.CareerIcon;
                star = FhaAsk(her);
                m.JobOrServiceName = paint.CareerEntryTitle;
                m.JobIcon = paint.CareerIcon;
                own = FhaAsk(her);
                m.JobOrServiceName = null;
                m.JobIcon = null;
                never = FhaAsk(her);
            }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
            return "at home without a job: anxious " + idle + "; job at home " + hired + ", taken off in Oasis Landing " + gone + ": anxious there " + there + "; was Astronomer and quit there: anxious " + star + ", was painter and quit there: anxious " + own + "; had no job at home either: anxious there " + never
                + "; verdict: " + (!idle || !gone ? "SETUP" : !never || !star || !own ? "WRONG" : there ? "BROKEN" : "FIXED");
        }

        public static object FutureAmbitionCheck(string what) { return FhCheck("futureambition", what, kFha, FhaForce, null, true); }

        // ---- babychoice --------------------------------------------------------------------------------------------------

        static Pregnancy.BabyCustomizeData FhbChoice(Sim s, out bool ok)
        {
            Pregnancy.BabyCustomizeData b = new Pregnancy.BabyCustomizeData();
            SimOutfit o = s.SimDescription.GetOutfit(OutfitCategories.Everyday, 0);
            if (o != null)
                foreach (CASPart part in o.Parts)
                    if (part.BodyType == BodyTypes.EyeColor) b.EyeColorPreset = new CASPartPreset(part, o.GetPartPreset(part.Key));
            b.IsBabyCustomized = true;
            b.Gender = CASAgeGenderFlags.Female;
            b.HairColor = new Color[] { new Color(0xFF102030u), new Color(0xFF405060u), new Color(0xFF708090u), new Color(0xFFA0B0C0u) };
            b.CurrentTraits = new List<ITraitEntryInfo>();
            foreach (TraitNames n in new TraitNames[] { TraitNames.Brave, TraitNames.Genius })
            {
                Trait t = TraitManager.GetTraitFromDictionary(n);
                if (t != null) b.CurrentTraits.Add(t);
            }
            ok = b.EyeColorPreset != null && b.CurrentTraits.Count == 2;
            return b;
        }

        static Pregnancy FhbTravel(Pregnancy p)
        {
            MemoryStream m = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(m));
            p.ExportContent(null, null, w);
            w.Close();
            m.Position = 0;
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(new BinaryReader(m));
            Pregnancy q = new Pregnancy();
            q.ImportContent(null, null, r);
            r.Close();
            return q;
        }

        static string FhbKept(Pregnancy p, Pregnancy.BabyCustomizeData b)
        {
            if (p == null) return "no pregnancy";
            Pregnancy.BabyCustomizeData g = p.GetCustimizeBabyData();
            if (!g.IsBabyCustomized) return "nothing";
            int hair = 0, traits = 0;
            for (int i = 0; i < 4; i++) if (g.HairColor != null && g.HairColor[i].ARGB == b.HairColor[i].ARGB) hair++;
            if (g.CurrentTraits != null) foreach (ITraitEntryInfo t in g.CurrentTraits) if (b.CurrentTraits.Contains(t)) traits++;
            bool eyes = g.EyeColorPreset != null && g.EyeColorPreset.mPart.Key == b.EyeColorPreset.mPart.Key && g.EyeColorPreset.mPresetString == (b.EyeColorPreset.mPresetString ?? "");
            return g.Gender == b.Gender && hair == 4 && eyes && traits == 2 ? "all" : "sex " + (g.Gender == b.Gender) + " hair " + hair + " eyes " + eyes + " traits " + traits;
        }

        static string FhbForce(Sim me)
        {
            SimDescription home = sFhSims[0].SimDescription, trip = sFhSims[1].SimDescription;
            bool ok;
            Pregnancy.BabyCustomizeData b = FhbChoice(sFhSims[1], out ok);
            if (!ok || home.Pregnancy != null || trip.Pregnancy != null) return "eyes and traits to choose " + ok + ", pregnant before " + (home.Pregnancy != null || trip.Pregnancy != null) + "; verdict: SETUP";
            string chosen, packed, abroad, before, plain;
            int pack;
            try
            {
                Pregnancy p = new Pregnancy(sFhSims[1], null);
                p.SetCustomizedBabydata(b);
                chosen = FhbKept(p, b);
                trip.Pregnancy = FhbTravel(p);
                packed = FhbKept(trip.Pregnancy, b);
                home.MergePregnancyInformation(trip);  // it began on the trip
                abroad = FhbKept(home.Pregnancy, b);
                if (home.Pregnancy != null) home.Pregnancy.ClearPregnancyData();
                home.Pregnancy = new Pregnancy(sFhSims[0], null);  // it began at home
                trip.Pregnancy = FhbTravel(p);
                home.MergePregnancyInformation(trip);
                before = FhbKept(home.Pregnancy, b);
                if (home.Pregnancy != null) home.Pregnancy.ClearPregnancyData();
                home.Pregnancy = new Pregnancy(sFhSims[0], null);  // nothing was chosen
                trip.Pregnancy = FhbTravel(new Pregnancy(sFhSims[1], null));
                home.MergePregnancyInformation(trip);
                plain = FhbKept(home.Pregnancy, b);
                pack = PatchCounters()[kFhb] + PatchCounters()[kFhb + 1];
            }
            finally
            {
                trip.Pregnancy = null;
                if (home.Pregnancy != null) home.Pregnancy.ClearPregnancyData();
                home.Pregnancy = null;
            }
            return "chosen " + chosen + ", after packing " + packed + "; at home, pregnancy from the trip: " + abroad + ", from before it: " + before + ", nothing chosen: " + plain + "; packed with a choice " + pack
                + "; verdict: " + (chosen != "all" ? "SETUP" : plain != "nothing" ? "WRONG" : packed == "nothing" && abroad == "nothing" && before == "nothing" ? "BROKEN"
                    : packed == "all" && abroad == "all" && before == "all" ? "FIXED" : "WRONG");
        }

        public static object BabyChoiceCheck(string what) { return FhCheck("babychoice", what, kFhb, FhbForce, null, true); }

        // ---- paradoxdive -------------------------------------------------------------------------------------------------

        static string FhpForce(Sim me)
        {
            Sim her = sFhSims[0];
            Lot lot = her.LotCurrent;
            FieldInfo kind = typeof(Lot).GetField("mCommercialSubType", kInstAll), level = typeof(GameObject).GetField("mLevel", kInstAll), on = typeof(GameObject).GetField("mLotCurrent", kInstAll);
            if (!GameUtils.IsInstalled(ProductVersion.EP10) || !GameUtils.IsInstalled(ProductVersion.EP11) || lot == null || lot.IsWorldLot || kind == null || level == null || on == null)
                return "Island Paradise " + GameUtils.IsInstalled(ProductVersion.EP10) + ", Into the Future " + GameUtils.IsInstalled(ProductVersion.EP11) + ", on a lot " + (lot != null && !lot.IsWorldLot)
                    + ", fields " + (kind != null && level != null && on != null) + "; verdict: SETUP";
            her.BuffManager.AddElement(BuffNames.DoIEvenExist, Origin.FromTimePortal);
            BuffInstance last = her.BuffManager.GetElement(BuffNames.DoIEvenExist);
            if (last == null) return "last moodlet of the paradox False; verdict: SETUP";
            bool land = FhpOrder(her).Test(), deep, early, wet = false, waits = true;
            object wasKind = kind.GetValue(lot), wasLevel = level.GetValue(her);
            kind.SetValue(lot, CommercialLotSubType.kEP10_Diving);
            level.SetValue(her, 0);
            try
            {
                deep = her.IsOnDivingFloor && !FhpOrder(her).Test();
                last.mBuff.OnTimeout(her.BuffManager, last, Buff.OnTimeoutReasons.kBuffTimedOut);
                her.BuffManager.RemoveElement(BuffNames.DoIEvenExist);
                if (sFhpLast != null && sFhpLast.Who == her) sFhpLast.Look();  // still down there: nothing may happen
                early = FhpOrdered(her);
                on.SetValue(her, LotManager.GetWorldLot());  // up, but on no lot: the game would refuse the death itself
                if (sFhpLast != null && sFhpLast.Who == her) sFhpLast.Look();
                wet = FhpOrdered(her);
                waits = !ShortcutOn("paradoxdive") || sFhpLast != null && sFhpLast.Who == her;
            }
            finally
            {
                on.SetValue(her, lot);
                kind.SetValue(lot, wasKind);
                level.SetValue(her, wasLevel);
            }
            sFhpSince = SimClock.CurrentTime();
            sFhpReady = land && deep && !early && !wet && waits;
            return "death allowed on land " + land + ", refused under water " + deep + ", given under water " + early + ", off every lot " + wet + ", waits on " + waits + (sFhpReady ? "" : "; verdict: SETUP");
        }

        static string FhpLook(Sim me)
        {
            if (!sFhpReady) return "the paradox did not run out; verdict: SETUP";
            Sim her = sFhSims[0];
            if (her.HasBeenDestroyed || her.SimDescription == null || her.InteractionQueue == null) return "the test Sim is gone; verdict: WRONG";
            // The death itself, not only the order for it.
            bool came = PatchCounters()[kFhp + 1] > 0 && (her.InteractionQueue.HasInteractionOfType(typeof(Urnstone.KillSim)) || her.SimDescription.IsDead);
            if (came) return "the paradox took effect after surfacing True; verdict: FIXED";
            if (FhpOrdered(her)) return "the order is given, no death yet; verdict: SETUP";
            if (SimClock.ElapsedTime(TimeUnit.Minutes, sFhpSince) < 20f) return "waiting; verdict: SETUP";
            return "the paradox took effect after surfacing False; verdict: " + (ShortcutOn("paradoxdive") ? "WRONG" : "BROKEN");
        }

        public static object ParadoxDiveCheck(string what) { return FhCheck("paradoxdive", what, kFhp, FhpForce, FhpLook, true); }
    }
}
