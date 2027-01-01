using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Four bugs of the game around a trip to Oasis Landing (docs/12720), each ON by default. No tuning change.
    //   futurejobs      a profession that gives no work there (Occupation.AvailableInFutureWorld) is not offered there, as EA does for ordinary careers; neither kind is wished for there;
    //                   a trip is not wished for in a world where none can be booked. Only offers and wishes are refused: no job anybody has is looked at.
    //   futureambition  no "Anxious to Advance" there for a visitor whose job at home could not come along. One whose job works there and who quit it there keeps EA's rule.
    //   babychoice      what was chosen for an unborn baby is packed with the pregnancy under keys of our own and handed over by the merge.
    //   paradoxdive     a time paradox that runs out under water takes effect when the Sim has surfaced.
    public static partial class Fixes
    {
        const int kFhj = 123660;  // offers and wishes let through (off) / refused (on) / errors
        const int kFha = 123670;  // moodlets given (off) / held back (on) / errors
        const int kFhb = 123680;  // choices left behind (off) / unpacked (on) / errors / handed over by a merge
        const int kFhp = 123690;  // paradoxes lost under water (off) / deaths given after surfacing (on) / errors / cured, left or dead meanwhile

        // ---- futurejobs --------------------------------------------------------------------------------------------------

        static Type[] FhTestArgs(Type target) { return new Type[] { typeof(Sim), target, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }; }

        static Type FhDefinition(Type order) { return order == null ? null : order.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic); }

        static void ApplyFhJobs()
        {
            Patch(typeof(XpBasedCareer), "CanAcceptCareer", new Type[] { typeof(ObjectGuid), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FhjAcceptHook), "AcceptHook", "AcceptOrig");
            Patch(typeof(ActiveCareer), "CanAddActiveCareer", new Type[] { typeof(SimDescription), typeof(OccupationNames) }, typeof(FhjAddHook), "AddHook", "AddOrig");
            Patch(typeof(CareerSelectionModel), "ShowActiveCareerSelection", new Type[] { typeof(Sim), typeof(ObjectGuid), typeof(List<IOccupationEntry>) }, typeof(FhjShowHook), "ShowHook", "ShowOrig");
            // These five orders do not ask CanAddActiveCareer before they are offered.
            Type salon = FhDefinition(typeof(JoinStylistActiveCareer));
            if (salon != null) Patch(salon, "Test", FhTestArgs(typeof(Lot)), typeof(FhjSalonHook), "TestHook", "TestOrig");
            else AppliedLog().Add("futurejobs: not found: JoinStylistActiveCareer");
            Type station = FhDefinition(typeof(JoinStylistActiveCareer).Assembly.GetType("Sims3.Gameplay.Core.JoinFirefighterActiveCareer"));
            if (station != null) Patch(station, "Test", FhTestArgs(typeof(Lot)), typeof(FhjStationHook), "TestHook", "TestOrig");
            else AppliedLog().Add("futurejobs: not found: JoinFirefighterActiveCareer");
            Type stylist = FhDefinition(typeof(Styling.StylistRole.JoinActiveCareerStylistSocial));
            if (stylist != null) Patch(stylist, "Test", FhTestArgs(typeof(Sim)), typeof(FhjStylistHook), "TestHook", "TestOrig");
            else AppliedLog().Add("futurejobs: not found: JoinActiveCareerStylistSocial");
            Type proprietor = FhDefinition(typeof(Proprietor.AskToJoinPerformanceCareer));
            if (proprietor != null) Patch(proprietor, "Test", FhTestArgs(typeof(Sim)), typeof(FhjProprietorHook), "TestHook", "TestOrig");
            else AppliedLog().Add("futurejobs: not found: AskToJoinPerformanceCareer");
            Type stage = FhDefinition(typeof(ShowStage).GetNestedType("StageJoinPerformanceCareer", BindingFlags.Public | BindingFlags.NonPublic));
            if (stage != null) Patch(stage, "Test", FhTestArgs(typeof(ShowStage)), typeof(FhjStageHook), "TestHook", "TestOrig");
            else AppliedLog().Add("futurejobs: not found: StageJoinPerformanceCareer");
            Type[] node = { typeof(ActiveDreamNode) };
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "JoinACareerCheckFunction", node, typeof(FhjWishHook), "JobHook", "JobOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "GoOnVacationCheckFunction", node, typeof(FhjWishHook), "TripHook", "TripOrig");
        }

        // Counts, and answers whether to refuse.
        static bool FhjRefuse(bool barred)
        {
            if (!barred) return false;
            bool on = ShortcutOn("futurejobs");
            PatchCounters()[on ? kFhj + 1 : kFhj]++;
            return on;
        }

        // Does this job give no work in Oasis Landing? Self-employment always does: EA sets its flag only on the copy a Sim gets (SkillBasedCareer.Clone), never on the
        // common object that is asked here.
        static bool FhNoWorkThere(Occupation job) { return job != null && !(job is SkillBasedCareer) && !job.AvailableInFutureWorld; }

        static bool FhjBarred(Occupation job) { return job is XpBasedCareer && GameUtils.IsFutureWorld() && FhNoWorkThere(job); }

        static bool FhjNo(OccupationNames job)
        {
            try { return FhjRefuse(FhjBarred(CareerManager.GetStaticOccupation(job))); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFhj + 2]++; return false; }
        }

        // A wish: ordinary careers as well. EA asks for them at every offer (Career.CanAcceptCareer), but not here.
        static bool FhjNoWish(OccupationNames job)
        {
            try { return FhjRefuse(GameUtils.IsFutureWorld() && FhNoWorkThere(CareerManager.GetStaticOccupation(job))); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFhj + 2]++; return false; }
        }

        // What is left of an offer, null when it is nothing. On its own, because the window waits: no enumerator may be on the stack then.
        static List<IOccupationEntry> FhjLeft(List<IOccupationEntry> careers)
        {
            if (careers == null || careers.Count == 0 || !GameUtils.IsFutureWorld()) return careers;
            List<IOccupationEntry> left = new List<IOccupationEntry>();
            for (int i = 0; i < careers.Count; i++)
            {
                Occupation job = careers[i] as Occupation;
                if (job == null || !FhjNo(job.Guid)) left.Add(careers[i]);
            }
            return left.Count == 0 ? null : left;
        }

        // The three careers of the stage are offered by one order.
        static bool FhjNoStage()
        {
            try
            {
                return FhjRefuse(FhjBarred(CareerManager.GetStaticOccupation(OccupationNames.SingerCareer)) && FhjBarred(CareerManager.GetStaticOccupation(OccupationNames.MagicianCareer))
                    && FhjBarred(CareerManager.GetStaticOccupation(OccupationNames.PerformanceArtistCareer)));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFhj + 2]++; return false; }
        }

        public class FhjAcceptHook
        {
            public bool AcceptHook(ObjectGuid simGuid, ref GreyedOutTooltipCallback tip)
            {
                return AcceptOrig(simGuid, ref tip) && !FhjNo(((Occupation)(object)this).Guid);
            }
            public bool AcceptOrig(ObjectGuid simGuid, ref GreyedOutTooltipCallback tip) { return false; }  // receives XpBasedCareer.CanAcceptCareer
        }

        // City hall, police station, science lab, lifeguard chair, self-employment (which stays), a stylist who joins the household.
        public class FhjAddHook
        {
            public static bool AddHook(SimDescription d, OccupationNames job) { return AddOrig(d, job) && !FhjNo(job); }
            public static bool AddOrig(SimDescription d, OccupationNames job) { return false; }  // receives ActiveCareer.CanAddActiveCareer
        }

        // The window itself: computer, laptop, newspaper, and every order above that was given before.
        public class FhjShowHook
        {
            public void ShowHook(Sim sim, ObjectGuid thing, List<IOccupationEntry> careers)
            {
                List<IOccupationEntry> left = FhjLeft(careers);
                if (left == null && careers != null) return;
                ShowOrig(sim, thing, left);
            }
            public void ShowOrig(Sim sim, ObjectGuid thing, List<IOccupationEntry> careers) { }  // receives CareerSelectionModel.ShowActiveCareerSelection
        }

        public class FhjSalonHook
        {
            public bool TestHook(Sim a, Lot t, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, t, auto, ref tip) && !FhjNo(OccupationNames.Stylist); }
            public bool TestOrig(Sim a, Lot t, bool auto, ref GreyedOutTooltipCallback tip) { return false; }  // receives JoinStylistActiveCareer.Definition.Test
        }

        public class FhjStationHook
        {
            public bool TestHook(Sim a, Lot t, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, t, auto, ref tip) && !FhjNo(OccupationNames.Firefighter); }
            public bool TestOrig(Sim a, Lot t, bool auto, ref GreyedOutTooltipCallback tip) { return false; }  // receives JoinFirefighterActiveCareer.Definition.Test
        }

        public class FhjStylistHook
        {
            public bool TestHook(Sim a, Sim t, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, t, auto, ref tip) && !FhjNo(OccupationNames.Stylist); }
            public bool TestOrig(Sim a, Sim t, bool auto, ref GreyedOutTooltipCallback tip) { return false; }  // receives Styling.StylistRole.JoinActiveCareerStylistSocial.Definition.Test
        }

        public class FhjProprietorHook
        {
            public bool TestHook(Sim a, Sim t, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, t, auto, ref tip) && !FhjNoStage(); }
            public bool TestOrig(Sim a, Sim t, bool auto, ref GreyedOutTooltipCallback tip) { return false; }  // receives Proprietor.AskToJoinPerformanceCareer.Definition.Test
        }

        public class FhjStageHook
        {
            public bool TestHook(Sim a, ShowStage t, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, t, auto, ref tip) && !FhjNoStage(); }
            public bool TestOrig(Sim a, ShowStage t, bool auto, ref GreyedOutTooltipCallback tip) { return false; }  // receives ShowStage.StageJoinPerformanceCareer.Definition.Test
        }

        // The answer EA gives in the holiday worlds: the wish waits out of sight until the Sim is somewhere it can come true.
        public class FhjWishHook
        {
            public static ActiveNodeBase.CheckResult JobHook(ActiveDreamNode node)
            {
                ActiveNodeBase.CheckResult r = JobOrig(node);
                if (r == ActiveNodeBase.CheckResult.kBecomeActive && node.Subject.mType == DreamNodePrimitive.InputSubjectType.Career && FhjNoWish((OccupationNames)node.Subject.EnumValue))
                    return ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible;
                return r;
            }
            public static ActiveNodeBase.CheckResult JobOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives JoinACareerCheckFunction

            public static ActiveNodeBase.CheckResult TripHook(ActiveDreamNode node)
            {
                ActiveNodeBase.CheckResult r = TripOrig(node);
                if (r == ActiveNodeBase.CheckResult.kBecomeActive && FhjRefuse(GameUtils.IsAnyTravelBasedWorld())) return ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible;
                return r;
            }
            public static ActiveNodeBase.CheckResult TripOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives GoOnVacationCheckFunction
        }

        // ---- futureambition ----------------------------------------------------------------------------------------------

        static void ApplyFhAmbition()
        {
            Patch(typeof(Sim), "AddAnxiousToAdvance", Type.EmptyTypes, typeof(FhaHook), "AnxiousHook", "AnxiousOrig");
        }

        // EA takes the job off the traveller on arrival and keeps no note of it. But every traveller's short description, which other worlds keep, is written at the
        // departure and names the job. It is saved with the world, so this also works after a load there.
        static bool FhaJobLeft(Sim s)
        {
            SimDescription d = s.SimDescription;
            if (d == null || !GameUtils.IsFutureWorld() || s.Occupation != null || d.HomeWorld == GameUtils.GetCurrentWorld() || !s.HasTrait(TraitNames.Ambitious)) return false;
            MiniSimDescription m = MiniSimDescription.Find(d.SimDescriptionId);
            return m != null && FhaCouldNotCome(m.JobOrServiceName, m.JobIcon);
        }

        // Which job was it? The description has its title and icon. Self-employment has no title. Careers that share an icon (full and part time) have the same answer;
        // if they ever did not, EA's rule stays.
        static bool FhaCouldNotCome(string title, string icon)
        {
            if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(icon)) return false;
            bool found = false;
            foreach (Occupation job in CareerManager.OccupationList)
            {
                if (job == null || job is SkillBasedCareer || job is Sims3.Gameplay.Academics.AcademicCareer || job.CareerIcon != icon) continue;
                if (!FhNoWorkThere(job)) return false;
                found = true;
            }
            return found;
        }

        public class FhaHook
        {
            public void AnxiousHook()
            {
                try
                {
                    if (FhaJobLeft((Sim)(object)this))
                    {
                        bool on = ShortcutOn("futureambition");
                        PatchCounters()[on ? kFha + 1 : kFha]++;
                        if (on) return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFha + 2]++; }
                AnxiousOrig();
            }
            public void AnxiousOrig() { }  // receives Sim.AddAnxiousToAdvance
        }

        // ---- babychoice --------------------------------------------------------------------------------------------------

        static void ApplyFhBaby()
        {
            // The reader first: a property nobody reads would be useless.
            if (Patch(typeof(Pregnancy), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(FhbHook), "InHook", "InOrig")
                && Patch(typeof(Pregnancy), "MergeData", new Type[] { typeof(Pregnancy) }, typeof(FhbHook), "MergeHook", "MergeOrig"))
                Patch(typeof(Pregnancy), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(FhbHook), "OutHook", "OutOrig");
        }

        // Properties of a packed pregnancy. EA never asks for them, and without them everything is as before.
        const uint kFhbSex = 0x54334821u, kFhbHair = 0x54334822u, kFhbTraits = 0x54334823u, kFhbEye = 0x54334824u, kFhbEyeType = 0x54334825u, kFhbEyeGroup = 0x54334826u,
            kFhbEyeText = 0x54334827u, kFhbEyeId = 0x54334828u, kFhbMark = 0x54334829u;

        // Is the choice whole? EA's birth uses eyes and hair without asking whether they are there.
        static bool FhbWhole(Pregnancy.BabyCustomizeData b) { return b.IsBabyCustomized && b.EyeColorPreset != null && b.HairColor != null && b.HairColor.Length == 4; }

        static void FhbWrite(Pregnancy p, IPropertyStreamWriter w)
        {
            Pregnancy.BabyCustomizeData b = p.GetCustimizeBabyData();
            if (!FhbWhole(b)) return;
            if (!ShortcutOn("babychoice")) { PatchCounters()[kFhb]++; return; }
            uint[] hair = new uint[4];
            for (int i = 0; i < 4; i++) hair[i] = b.HairColor[i].ARGB;
            List<ulong> traits = new List<ulong>();
            if (b.CurrentTraits != null)
                foreach (ITraitEntryInfo t in b.CurrentTraits)
                {
                    Trait trait = t as Trait;
                    if (trait != null) traits.Add((ulong)trait.Guid);
                }
            ResourceKey eye = b.EyeColorPreset.mPart.Key;
            w.WriteUint32(kFhbSex, (uint)b.Gender);
            w.WriteUint32(kFhbHair, hair);
            if (traits.Count > 0) w.WriteUint64(kFhbTraits, traits.ToArray());
            w.WriteUint64(kFhbEye, eye.InstanceId);
            w.WriteUint32(kFhbEyeType, eye.TypeId);
            w.WriteUint32(kFhbEyeGroup, eye.GroupId);
            w.WriteString(kFhbEyeText, b.EyeColorPreset.mPresetString ?? "");
            w.WriteUint32(kFhbEyeId, b.EyeColorPreset.mPresetId);
            w.WriteBool(kFhbMark, true);  // last: a packing that failed half-way has no mark
        }

        static void FhbRead(Pregnancy p, IPropertyStreamReader r)
        {
            bool there;
            r.ReadBool(kFhbMark, out there, false);
            if (!there || !ShortcutOn("babychoice")) return;
            uint sex, type, group, id;
            uint[] hair;
            ulong[] traits;
            ulong eye;
            string text;
            r.ReadUint32(kFhbSex, out sex, 0u);
            r.ReadUint32(kFhbHair, out hair);
            r.ReadUint64(kFhbTraits, out traits);
            r.ReadUint64(kFhbEye, out eye, 0uL);
            r.ReadUint32(kFhbEyeType, out type, 0u);
            r.ReadUint32(kFhbEyeGroup, out group, 0u);
            r.ReadString(kFhbEyeText, out text, "");
            r.ReadUint32(kFhbEyeId, out id, CASPartPreset.kBadPresetId);
            CASPart part = new CASPart(new ResourceKey(eye, type, group));
            if (hair == null || hair.Length != 4 || eye == 0 || part.Key.InstanceId != eye) { PatchCounters()[kFhb + 2]++; return; }  // eyes that are not installed any more
            Pregnancy.BabyCustomizeData b = new Pregnancy.BabyCustomizeData();
            b.IsBabyCustomized = true;
            b.Gender = (CASAgeGenderFlags)sex;
            b.HairColor = new Color[4];
            for (int i = 0; i < 4; i++) b.HairColor[i] = new Color(hair[i]);
            b.EyeColorPreset = new CASPartPreset(part, id, text);
            b.CurrentTraits = new List<ITraitEntryInfo>();
            if (traits != null)
                foreach (ulong g in traits)
                {
                    Trait t = TraitManager.GetTraitFromDictionary((TraitNames)g);
                    if (t != null) b.CurrentTraits.Add(t);
                }
            p.SetCustomizedBabydata(b);
            PatchCounters()[kFhb + 1]++;
        }

        // Every way home ends here or takes the whole pregnancy along: one that began on the trip (EA makes a new one and then merges), one from before the trip, and the one
        // tripgrowpreg (docs/12248) moves over as it is. tripregnancymerge (docs/2037) copies other fields, earlier.
        static void FhbHand(Pregnancy into, Pregnancy from)
        {
            if (from == null || ReferenceEquals(into, from) || !ShortcutOn("babychoice")) return;
            Pregnancy.BabyCustomizeData b = from.GetCustimizeBabyData();
            if (!FhbWhole(b)) return;
            b.HairColor = (Color[])b.HairColor.Clone();
            if (b.CurrentTraits != null) b.CurrentTraits = new List<ITraitEntryInfo>(b.CurrentTraits);
            into.SetCustomizedBabydata(b);
            PatchCounters()[kFhb + 3]++;
        }

        public class FhbHook
        {
            public bool OutHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w)
            {
                bool r = OutOrig(keys, ids, w);
                try { FhbWrite((Pregnancy)(object)this, w); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhb + 2]++; }
                return r;
            }
            public bool OutOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w) { return false; }  // receives Pregnancy.ExportContent

            public bool InHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r)
            {
                bool ok = InOrig(keys, ids, r);
                try { FhbRead((Pregnancy)(object)this, r); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhb + 2]++; }
                return ok;
            }
            public bool InOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r) { return false; }  // receives Pregnancy.ImportContent

            public void MergeHook(Pregnancy from)
            {
                MergeOrig(from);
                try { FhbHand((Pregnancy)(object)this, from); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhb + 2]++; }
            }
            public void MergeOrig(Pregnancy from) { }  // receives Pregnancy.MergeData
        }

        // ---- paradoxdive -------------------------------------------------------------------------------------------------

        static void ApplyFhDive()
        {
            Patch(typeof(BuffDoIEvenExist), "OnTimeout", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(Buff.OnTimeoutReasons) }, typeof(FhpHook), "TimeoutHook", "TimeoutOrig");
        }

        // EA's death order may not be given under water, nor on a stage during a show. This looks every 5 minutes until it can.
        internal class FhpWait
        {
            internal Sim Who;
            internal AlarmHandle Alarm;
            internal int Refused;

            internal void Look()
            {
                try { if (FhpOver(this)) { AlarmManager.Global.RemoveAlarm(Alarm); Alarm = AlarmHandle.kInvalidHandle; if (sFhpLast == this) sFhpLast = null; } }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    PatchCounters()[kFhp + 2]++;
                    AlarmManager.Global.RemoveAlarm(Alarm);
                }
            }
        }

        static bool FhpOrdered(Sim s) { return s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(typeof(BuffDoIEvenExist.DeathFromTravelSickness)); }

        static InteractionInstance FhpOrder(Sim s)
        {
            return BuffDoIEvenExist.DeathFromTravelSickness.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.MaxDeath), false, false);
        }

        static bool FhpOver(FhpWait w)
        {
            Sim s = w.Who;
            int[] c = PatchCounters();
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || s.SimDescription == null || s.SimDescription.CreatedSim != s || s.SimDescription.IsDead) { c[kFhp + 3]++; return true; }
            // A new sickness runs its own course. (This one cannot be cured any more at the hospital: the game asks for its moodlets there.)
            BuffManager b = s.BuffManager;
            if (b.HasElement(BuffNames.TimeParadoxSickness) || b.HasElement(BuffNames.BlinkingInAndOutOfExistence) || b.HasElement(BuffNames.DoIEvenExist)) { c[kFhp + 3]++; return true; }
            if (FhpOrdered(s)) return true;
            if (s.IsOnDivingFloor || s.Posture is Sims3.Gameplay.Scuba.ScubaDiving || GameStates.IsTravelling) return false;
            // In the water above a dive site, in a pool and off every lot the game refuses the death itself, after the order has run: wait for land, as EA's own curses do.
            if (s.Posture is Sims3.Gameplay.Pools.SwimmingInPool || !s.CanBeKilled()) return ++w.Refused > 288;  // a day
            // Then ask whether the order is allowed: on a stage, for one, it is not, and then his own orders stay.
            InteractionInstance order = FhpOrder(s);
            if (!order.Test()) return ++w.Refused > 288;  // a day
            s.InteractionQueue.CancelAllInteractions();  // as in EA's own step
            c[s.InteractionQueue.AddNext(order) ? kFhp + 1 : kFhp + 2]++;
            return true;  // never a second time: the queue is emptied once at most
        }

        static FhpWait FhpAfter(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || FhpOrdered(s)) return null;  // the queue took EA's order
            if (!ShortcutOn("paradoxdive")) { PatchCounters()[kFhp]++; return null; }
            FhpWait w = new FhpWait();
            w.Who = s;
            // Not saved: an alarm of ours must not get into a save.
            w.Alarm = AlarmManager.Global.AddAlarmRepeating(5f, TimeUnit.Minutes, w.Look, 5f, TimeUnit.Minutes, "Time paradox waits for the surface", AlarmType.NeverPersisted, s);
            sFhpLast = w;
            return w;
        }
        static FhpWait sFhpLast;  // for the check

        public class FhpHook
        {
            public void TimeoutHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                TimeoutOrig(bm, bi, reason);
                try { FhpAfter(bm.Actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhp + 2]++; }
            }
            public void TimeoutOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { }  // receives BuffDoIEvenExist.OnTimeout
        }
    }
}
