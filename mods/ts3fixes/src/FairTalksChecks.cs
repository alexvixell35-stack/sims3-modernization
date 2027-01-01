using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of FairTalks.cs (docs/12725), in an ordinary town, no time of day. "make" makes Sims of our own, "force" does the rest in one step, "clean" takes all away.
    // A step asked again before the next "make" gives the same answer. Test game only, never saved.
    //   shareworries    EA's test of the talk (the one behind the menu), before and after the step of a world load. Forced: trait and moodlet. First: had the real world load changed the talk?
    //   snowtalk        EA's step at the end of a talk, for all three results; no snow needed. The talk about rain stands beside it. First: as above.
    //   tripanniversary EA's CopyRelationship, both ways round, from a relationship whose state is set to married (forced), as one from abroad; a spouse met on the trip by EA's own UpdateFromMiniRelationship. The people stay descriptions: a second relationship of two Sims in the world would stay with them.
    //   revivedschool   EA's AssignSchool, FinalizeSimDeath and GhostToSim for a child; "look" reads the school some seconds later. Forced: cause of death, and no funeral.
    public static partial class Fixes
    {
        delegate string FtsForceFn();
        delegate void FtsCopyFn(Relationship from);
        delegate void FtsMiniFn(MiniRelationship a, MiniRelationship b);

        static readonly List<SimDescription> sFtsPeople = new List<SimDescription>();
        static readonly Dictionary<string, string> sFtsSaid = new Dictionary<string, string>();
        static readonly Dictionary<string, string> sFtsReal = new Dictionary<string, string>();  // what the last world load had done, read before the first "force" puts the talk back
        static Urnstone sFtsGrave;
        static string sFtsProof;  // what "force" of revivedschool proved

        static object FtsCheck(string sw, string what, int slot, CASAgeGenderFlags[] ages, bool bodies, FtsForceFn force)
        {
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", said;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += "taken away, failed " + FtsClean();
                else if (what == "look") line += FtsLook();
                else if (what == "make")
                {
                    FtsClean();
                    bool all = Sim.ActiveActor != null;
                    foreach (CASAgeGenderFlags a in ages) all = all && FtsPerson(a, bodies);
                    line += "test Sims ready " + all;
                }
                else if (sFtsSaid.TryGetValue(sw + on, out said)) line = said;
                else if (sFtsPeople.Count != ages.Length) line += "no test Sims; verdict: SETUP";
                else
                {
                    string real = slot == kFtsWorry || slot == kFtsSnow ? FtsRealLoad(sw, slot) : "";  // reads the counters of the load
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    try { line += real + (real.Contains("verdict") ? "" : force()); }
                    catch (ResetException) { throw; }
                    catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
                    sFtsSaid[sw + on] = line;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // The force step calls the step of a load itself, so this says first whether the real load did it, in this session.
        static string FtsRealLoad(string sw, int slot)
        {
            string said;
            if (sFtsReal.TryGetValue(sw, out said)) return said;
            bool on, ran = sFtsLoad.TryGetValue(sw, out on), changed;
            if (slot == kFtsWorry)
            {
                ActionData d = ActionData.Get(kFtsWorryTalk);
                changed = d != null && sFtsWorry == d && FtsAges(d, kFtsFair);
            }
            else
            {
                List<SocialRuleRHS> all = SocialRuleRHS.Get(kFtsSnowTalk);
                changed = all != null && all.Count > 0;
                if (changed) foreach (SocialRuleRHS r in all) changed = changed && sFtsSnow.Contains(r) && r.TargetBuff == BuffNames.Smalltalked && r.TargetBuffRemove == BuffNames.Undefined;
            }
            int[] c = PatchCounters();
            said = "the real world load: step ran " + ran + ", switch on " + on + ", talk changed " + changed + ", errors " + c[slot + 2] + "; ";
            if (!ran || on && (!changed || c[slot + 2] != 0)) said += "verdict: WRONG";
            else if (!on) said += "verdict: SETUP";
            sFtsReal[sw] = said;
            return said;
        }

        static bool FtsPerson(CASAgeGenderFlags age, bool body)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return false;
            d.FirstName = "Test";
            d.LastName = "Talker";
            Household.NpcHousehold.Add(d);
            sFtsPeople.Add(d);
            if (!body) return true;
            Vector3 near = Sim.ActiveActor.Position, pos, fwd;
            Sim s = d.Instantiate(near);
            if (s == null) return false;
            s.Autonomy.IncrementAutonomyDisabled();
            if (GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out pos, out fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return true;
        }

        static int FtsClean()
        {
            int bad = 0;
            sFtsSaid.Clear();
            sFtsProof = null;
            try { if (sFtsGrave != null && !sFtsGrave.HasBeenDestroyed) { sFtsGrave.SetDeadSimDescription(null); sFtsGrave.Destroy(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sFtsGrave = null;  // without its Sim: the grave goes later, and would put a mini Sim of the child back
            foreach (SimDescription d in sFtsPeople)
                try
                {
                    foreach (Relationship r in new List<Relationship>(Relationship.Get(d)))
                        if (r != null && r.WeddingAnniversary != null) { AlarmManager.Global.RemoveAlarm(r.WeddingAnniversary.AnniversaryAlarm); r.WeddingAnniversary = null; }
                    if (d.CareerManager != null && d.CareerManager.School != null) d.CareerManager.School.LeaveJob(false, Career.LeaveJobReason.kDebug);
                    if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
                    ulong id = d.SimDescriptionId;
                    d.Dispose();
                    MiniSimDescription.RemoveMSD(id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sFtsPeople.Clear();
            return bad;
        }

        // ---- shareworries ------------------------------------------------------------------------------------------------

        static bool FtsMay(int a, int b)
        {
            GreyedOutTooltipCallback why = null;
            return ActionData.Get(kFtsWorryTalk).Test(sFtsPeople[a].CreatedSim, sFtsPeople[b].CreatedSim, false, null, ref why) == InteractionTestResult.Pass;
        }

        static string FtsWorryForce()
        {
            ActionData d = ActionData.Get(kFtsWorryTalk);
            if (d == null || sFtsActor == null || sFtsTarget == null) return "the talk exists " + (d != null) + ", its ages found " + (sFtsActor != null && sFtsTarget != null) + "; verdict: SETUP";
            for (int i = 0; i < 4; i += 2)  // a young adult (0) and an adult (2) with worries
            {
                Sim s = sFtsPeople[i].CreatedSim;
                s.TraitManager.RemoveAllElements();
                s.TraitManager.AddElement(TraitNames.Neurotic);
                s.BuffManager.AddElement(BuffNames.Strained, Origin.None);
                if (!s.TraitManager.HasElement(TraitNames.Neurotic) || !s.BuffManager.HasDebuffOfAxis(MoodAxis.Stressed)) return "Neurotic " + s.TraitManager.HasElement(TraitNames.Neurotic) + ", stressed " + s.BuffManager.HasDebuffOfAxis(MoodAxis.Stressed) + "; verdict: SETUP";
            }
            if (sFtsWorry == d && FtsAges(d, kFtsFair)) { FtsSetAges(d, kFtsShipped); sFtsWorry = null; }  // as the game ships it
            bool shipped = FtsAges(d, kFtsShipped), before = FtsMay(0, 1) || FtsMay(2, 1) || FtsMay(0, 3), grown = FtsMay(2, 3);
            if (!shipped || before || !grown) return "ages as shipped " + shipped + ", young adults left out " + !before + ", two adults may " + grown + "; verdict: SETUP";
            FtsWorries(ShortcutOn("shareworries"));
            bool yy = FtsMay(0, 1), ya = FtsMay(0, 3), ay = FtsMay(2, 1), aa = FtsMay(2, 3), child = FtsMay(0, 4);
            return "shipped: young adults left out True; after the step of a load: young adult to young adult " + yy + ", to an adult " + ya + ", adult to young adult " + ay + "; two adults " + aa + ", to a child " + child
                + "; verdict: " + (!aa || child ? "WRONG" : yy && ya && ay ? "FIXED" : !yy && !ya && !ay ? "BROKEN" : "WRONG");
        }

        public static object ShareWorriesCheck(string what)
        {
            return FtsCheck("shareworries", what, kFtsWorry, new CASAgeGenderFlags[] { CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Child }, true, FtsWorryForce);
        }

        // ---- snowtalk ----------------------------------------------------------------------------------------------------

        // The three results of a talk: how often the listener has the moodlet afterwards, and how often the speaker.
        static void FtsTalk(string talk, bool had, out int listener, out int speaker)
        {
            Sim a = sFtsPeople[0].CreatedSim, b = sFtsPeople[1].CreatedSim;
            Conversation talkers = (Conversation)Activator.CreateInstance(typeof(Conversation), true);
            listener = speaker = 0;
            foreach (SocialRuleRHS r in SocialRuleRHS.Get(talk))
            {
                a.BuffManager.RemoveElement(BuffNames.Smalltalked);
                b.BuffManager.RemoveElement(BuffNames.Smalltalked);
                if (had) b.BuffManager.AddElement(BuffNames.Smalltalked, Origin.FromSocialization);
                talkers.UpdateConversationAfterInteraction(a, b, talk, null, new SocialRule(null, r), talk, false);
                if (b.BuffManager.HasElement(BuffNames.Smalltalked)) listener++;
                if (a.BuffManager.HasElement(BuffNames.Smalltalked)) speaker++;
            }
        }

        static string FtsSnowForce()
        {
            const string rain = "Talk About Rain";
            if (SocialRuleRHS.Get(kFtsSnowTalk) == null || SocialRuleRHS.Get(rain) == null || sFtsGive == null || sFtsTake == null) return "Seasons and its talks False; verdict: SETUP";
            int all = SocialRuleRHS.Get(kFtsSnowTalk).Count, rains = SocialRuleRHS.Get(rain).Count, fresh, kept, said, said2, rainy, rainSaid;
            FtsTalk(rain, false, out rainy, out rainSaid);
            if (all != 3 || rainy != rains || rainSaid != rains) return "results of snow " + all + ", rain gives it to the listener " + rainy + " and the speaker " + rainSaid + " of " + rains + "; verdict: SETUP";
            FtsSnowUndo();
            FtsTalk(kFtsSnowTalk, true, out kept, out said);
            if (kept != 0 || said != all) return "as shipped the listener keeps it " + kept + ", speaker " + said + " of " + all + "; verdict: SETUP";
            FtsSnow(ShortcutOn("snowtalk"));
            FtsTalk(kFtsSnowTalk, false, out fresh, out said);
            FtsTalk(kFtsSnowTalk, true, out kept, out said2);
            return "after the step of a load, 3 talks about snow: the listener gets the moodlet " + fresh + ", keeps the one he had " + kept + ", the speaker gets it " + said + "; rain gives it to both True; verdict: "
                + (said != all || said2 != all ? "WRONG" : fresh == all && kept == all ? "FIXED" : fresh == 0 && kept == 0 ? "BROKEN" : "WRONG");
        }

        // As the game ships them, without counting.
        static void FtsSnowUndo()
        {
            int[] c = PatchCounters();
            int n = c[kFtsSnow];
            FtsSnow(false);
            c[kFtsSnow] = n;
        }

        public static object SnowTalkCheck(string what)
        {
            return FtsCheck("snowtalk", what, kFtsSnow, new CASAgeGenderFlags[] { CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Adult }, true, FtsSnowForce);
        }

        // ---- tripanniversary ---------------------------------------------------------------------------------------------

        static void FtsCopy(Relationship home, Relationship abroad)
        {
            ((FtsCopyFn)Bind(typeof(FtsCopyFn), home, typeof(Relationship).GetMethod("CopyRelationship", kInstAll)))(abroad);  // bind-ok
        }

        static Relationship FtsWed(Relationship r, bool inGame)
        {
            // the values of a marriage, written directly: ForceChangeState sends events that want Sims in the world
            Type ltr = typeof(LongTermRelationship);
            ltr.GetField("mLiking", kInstAll).SetValue(r.LTR, 80f);
            ltr.GetField("mInteraction", kInstAll).SetValue(r.LTR, LongTermRelationship.InteractionBits.HasMet | LongTermRelationship.InteractionBits.Marry | LongTermRelationship.InteractionBits.HaveBeenPartners);
            ltr.GetField("mCurrentLtr", kInstAll).SetValue(r.LTR, LongTermRelationshipTypes.Spouse);
            if (inGame) r.SetMarriedInGame();
            return r;
        }

        // The relationship at home with a spouse met on the trip, as EA makes it before the copy.
        static Relationship FtsFromMini(Relationship r)
        {
            MiniRelationship[] m = new MiniRelationship[2];
            for (int i = 0; i < 2; i++)
            {
                m[i] = new MiniRelationship();
                m[i].SimDescriptionId = (i == 0 ? r.SimDescriptionB : r.SimDescriptionA).SimDescriptionId;
                m[i].Value = 80f;
                m[i].CurrentLtr = LongTermRelationshipTypes.Spouse;
                m[i].InteractionBits = LongTermRelationship.InteractionBits.HasMet | LongTermRelationship.InteractionBits.Marry | LongTermRelationship.InteractionBits.HaveBeenPartners;
            }
            ((FtsMiniFn)Bind(typeof(FtsMiniFn), r, typeof(Relationship).GetMethod("UpdateFromMiniRelationship", kInstAll)))(m[0], m[1]);  // bind-ok
            return r;
        }

        // An anniversary for today, with its alarm.
        static bool FtsToday(Relationship r)
        {
            WeddingAnniversary a = r.WeddingAnniversary;
            return a != null && a.SimA == r.SimDescriptionA && a.SimB == r.SimDescriptionB && a.AnniversarySeason == SeasonsManager.CurrentSeason && a.DaysElapsed == (int)SeasonsManager.DaysElapsed
                && AlarmManager.Global.GetTimeLeft(a.AnniversaryAlarm, TimeUnit.Hours) > 0f;
        }

        static string FtsTripForce()
        {
            bool seasons = GameUtils.IsInstalled(ProductVersion.EP8) && !GameUtils.IsAnyTravelBasedWorld() && SeasonsManager.Enabled;
            if (!seasons) return "a town at home with seasons False; verdict: SETUP";
            SimDescription a = sFtsPeople[0], b = sFtsPeople[1], x = sFtsPeople[2], y = sFtsPeople[3], p = sFtsPeople[4], q = sFtsPeople[5];
            Relationship home = Relationship.Get(a, b, true), abroad = FtsWed(new Relationship(a, b), true), old = FtsWed(Relationship.Get(x, y, true), true), oldAbroad = FtsWed(new Relationship(x, y), true),
                local = FtsFromMini(Relationship.Get(p, q, true));
            bool single = home.CurrentLTR != LongTermRelationshipTypes.Spouse && home.WeddingAnniversary == null, wed = abroad.CurrentLTR == LongTermRelationshipTypes.Spouse && abroad.WeddingAnniversary == null,
                before = old.CurrentLTR == LongTermRelationshipTypes.Spouse && old.WeddingAnniversary == null,
                met = local.CurrentLTR == LongTermRelationshipTypes.Spouse && !local.MarriedInGame && local.WeddingAnniversary == null;
            if (!single || !wed || !before || !met) return "not married at home " + single + ", married abroad without an anniversary " + wed + ", the other pair married before " + before + ", a spouse from the trip is one at home before the copy " + met + "; verdict: SETUP";
            FtsCopy(home, abroad);
            WeddingAnniversary got = home.WeddingAnniversary;
            FtsCopy(home, FtsWed(new Relationship(b, a), true));  // EA's second copy, the other way round
            bool married = home.CurrentLTR == LongTermRelationshipTypes.Spouse && home.MarriedInGame, once = ReferenceEquals(got, home.WeddingAnniversary), good = FtsToday(home);
            FtsCopy(local, FtsWed(new Relationship(p, q), false));
            bool created = local.WeddingAnniversary == null;  // a couple married in Create-a-Sim
            FtsCopy(local, FtsWed(new Relationship(p, q), true));
            WeddingAnniversary met1 = local.WeddingAnniversary;
            FtsCopy(local, FtsWed(new Relationship(q, p), true));
            once = once && ReferenceEquals(met1, local.WeddingAnniversary);
            bool goodLocal = FtsToday(local);
            FtsCopy(old, oldAbroad);
            bool left = old.WeddingAnniversary == null;  // a couple from before the trip
            WeddingAnniversary own = new WeddingAnniversary(SeasonsManager.CurrentSeason, 0);
            own.SimA = old.SimDescriptionA;
            own.SimB = old.SimDescriptionB;
            old.WeddingAnniversary = own;
            FtsCopy(old, oldAbroad);
            bool same = ReferenceEquals(old.WeddingAnniversary, own);
            return "home from a trip: married " + married + ", wedding anniversary " + (got != null) + ", for today and with its alarm " + good + ", with a spouse met on the trip " + (met1 != null) + " and " + goodLocal + ", the same after the second copy " + once + "; married before the trip: left alone " + (left && same) + ", in Create-a-Sim: " + created
                + "; verdict: " + (!married || !once || !left || !same || !created ? "WRONG" : got == null && met1 == null ? "BROKEN" : good && goodLocal ? "FIXED" : "WRONG");
        }

        public static object TripAnniversaryCheck(string what)
        {
            return FtsCheck("tripanniversary", what, kFtsTrip, new CASAgeGenderFlags[] { CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Adult, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Adult }, false, FtsTripForce);
        }

        // ---- revivedschool -----------------------------------------------------------------------------------------------

        static string FtsSchoolForce()
        {
            SimDescription d = sFtsPeople[0];
            Sim s = d.CreatedSim;
            if (d.CareerManager.School == null) d.AssignSchool();
            bool pupil = d.CareerManager.School != null;
            if (!pupil || GameUtils.IsAnyTravelBasedWorld()) return "a town at home " + !GameUtils.IsAnyTravelBasedWorld() + ", the child has a school " + pupil + "; verdict: SETUP";
            d.SetDeathStyle(SimDescription.DeathType.Drown, false);
            sFtsGrave = Urnstone.CreateGrave(d, false, false);
            if (sFtsGrave == null) return "a grave False; verdict: SETUP";
            sFtsGrave.GhostSetup(s, false);
            Urnstone.FinalizeSimDeath(d, null, false);
            bool lost = d.CareerManager.School == null, ghost = d.IsGhost && d.IsDead;
            sFtsGrave.GhostToSim(s, false, false);  // as the Reanimate spell does
            sFtsProof = "school lost by death " + lost + ", ghost " + ghost;
            return sFtsProof + ", alive again " + (!d.IsGhost && !d.IsDead) + (lost && ghost && !d.IsGhost && !d.IsDead ? "; asked True" : "; verdict: SETUP");
        }

        static string FtsLook()
        {
            if (sFtsProof == null || sFtsPeople.Count != 1) return "nothing was forced; verdict: SETUP";
            SimDescription d = sFtsPeople[0];
            School at = d.CareerManager.School;
            return "the child is alive " + !d.IsDead + ", has a school again " + (at != null) + ", with a place to go to " + (at != null && at.CareerLoc != null) + "; verdict: "
                + (d.IsDead ? "WRONG" : at == null ? "BROKEN" : at is SchoolElementary && at.CareerLoc != null ? "FIXED" : "WRONG");
        }

        public static object RevivedSchoolCheck(string what)
        {
            return FtsCheck("revivedschool", what, kFtsSchool, new CASAgeGenderFlags[] { CASAgeGenderFlags.Child }, true, FtsSchoolForce);
        }
    }
}
