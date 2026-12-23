using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Blog and smartphone apps (docs/8503). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   blogtravel       [72090-72092] a blog begun or sold on a trip is the same blog at home
    //   askcooldown      [72093-72095] "ask followers" waits per Sim, not for the whole town and not across saves
    //   selfphotostuck   [72096-72098] the Sim stops posing when the picture could not be taken
    //   groupsrefresh    [72099-72101] the social groups app shows the same members for a day, as tuned
    public static partial class Fixes
    {
        const int kPhnBlog = 72090, kPhnAsk = 72093, kPhnSelf = 72096, kPhnGroups = 72099;
        const BindingFlags kPhnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PhnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PhnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PhnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PhnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sPhnType = typeof(SocialNetworkingSkill).GetField("mCurrentBlogType", kPhnAll), sPhnMade = typeof(SocialNetworkingSkill).GetField("mBlogsCreated", kPhnAll);
        static readonly Type sPhnSchool = typeof(Phone.AskFollowersForHelpWithSchool).GetNestedType("Definition", kPhnAll), sPhnMoney = typeof(Phone.AskFollowersForMoreDonations).GetNestedType("Definition", kPhnAll);
        static readonly FieldInfo sPhnSchoolAt = sPhnSchool != null ? sPhnSchool.GetField("mTicksUntilReuse", kPhnAll) : null, sPhnMoneyAt = sPhnMoney != null ? sPhnMoney.GetField("mTicksUntilReuse", kPhnAll) : null;
        // the longest wait EA draws (tunable, per order)
        static readonly FieldInfo sPhnSchoolMax = typeof(Phone.AskFollowersForHelpWithSchool).GetField("kMaxMinsBeforeWeCanAskAgain", kPhnAll), sPhnMoneyMax = typeof(Phone.AskFollowersForMoreDonations).GetField("kMaxMinsBeforeWeCanAskAgain", kPhnAll);
        static readonly FieldInfo sPhnLast = typeof(SmartphoneModel).GetField("mLastTicks_MeetOtherMembers_GotNewSims", kPhnAll), sPhnNerds = typeof(SmartphoneModel).GetField("mNerdsToShowInSocialGroupUI", kPhnAll),
            sPhnRebels = typeof(SmartphoneModel).GetField("mRebelsToShowInSocialGroupUI", kPhnAll), sPhnSocial = typeof(SmartphoneModel).GetField("mSocialitesToShowInSocialGroupUI", kPhnAll);
        static readonly uint kPhnMadeKey = ResourceUtils.HashString32("ts3fixes.blogsCreated");
        static readonly Dictionary<ulong, long> sPhnSchoolUntil = new Dictionary<ulong, long>(), sPhnMoneyUntil = new Dictionary<ulong, long>();  // per Sim, this session (EA's value is not saved either)

        static void ApplyPhoneFixes()
        {
            if (ShortcutOn("blogtravel") && PhnHave("blogtravel", sPhnType, "SocialNetworkingSkill.mCurrentBlogType") && PhnHave("blogtravel", sPhnMade, "SocialNetworkingSkill.mBlogsCreated"))
            {
                Patch(typeof(SocialNetworkingSkill), "MergeTravelData", new Type[] { typeof(Skill) }, typeof(PhnBlogHook), "MergeHook", "MergeOrig");
                Patch(typeof(SocialNetworkingSkill), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(PhnBlogHook), "ExportHook", "ExportOrig");
                Patch(typeof(SocialNetworkingSkill), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(PhnBlogHook), "ImportHook", "ImportOrig");
            }
            if (ShortcutOn("askcooldown") && PhnHave("askcooldown", sPhnSchoolAt, "AskFollowersForHelpWithSchool+Definition.mTicksUntilReuse") && PhnHave("askcooldown", sPhnMoneyAt, "AskFollowersForMoreDonations+Definition.mTicksUntilReuse"))
            {
                Type[] test = new Type[] { typeof(Sim), typeof(PhoneSmart), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(sPhnSchool, "Test", test, typeof(PhnSchoolTest), "TestHook", "TestOrig");
                Patch(sPhnMoney, "Test", test, typeof(PhnMoneyTest), "TestHook", "TestOrig");
                Patch(typeof(Phone.AskFollowersForHelpWithSchool), "Run", Type.EmptyTypes, typeof(PhnSchoolRun), "RunHook", "RunOrig");
                Patch(typeof(Phone.AskFollowersForMoreDonations), "Run", Type.EmptyTypes, typeof(PhnMoneyRun), "RunHook", "RunOrig");
            }
            if (ShortcutOn("selfphotostuck"))
                Patch(typeof(PhoneSmart), "MakeSelfPhotoOneShot", new Type[] { typeof(object) }, typeof(PhnSelfHook), "ShotHook", "ShotOrig");
            if (ShortcutOn("groupsrefresh") && PhnHave("groupsrefresh", sPhnLast, "SmartphoneModel.mLastTicks_MeetOtherMembers_GotNewSims") && PhnHave("groupsrefresh", sPhnNerds, "SmartphoneModel.mNerdsToShowInSocialGroupUI")
                && PhnHave("groupsrefresh", sPhnRebels, "SmartphoneModel.mRebelsToShowInSocialGroupUI") && PhnHave("groupsrefresh", sPhnSocial, "SmartphoneModel.mSocialitesToShowInSocialGroupUI"))
            {
                Patch(typeof(SmartphoneModel), "UpdateSimsToShow", new Type[] { typeof(Sim) }, typeof(PhnGroupsHook), "UpdateHook", "UpdateOrig");
                Patch(typeof(SmartphoneModel), "HaveInvalidSimCached", Type.EmptyTypes, typeof(PhnGroupsHook), "InvalidHook", "InvalidOrig");
            }
            World.OnWorldLoadFinishedEventHandler -= PhnWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += PhnWorldLoaded;
        }

        // The clock of another save may be earlier: nothing counted in this session may outlive it.
        static void PhnWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                sPhnSchoolUntil.Clear();
                sPhnMoneyUntil.Clear();
                if (sPhnLast != null) sPhnLast.SetValue(null, 0L);
            }
            catch (Exception) { PatchCounters()[kPhnGroups + 2]++; }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does EA's one clock for all Sims give this Sim the wrong answer?
        // The end of a Sim's own wait. One further away than EA's longest wait was left over from another save: no wait.
        internal static long PhnWait(long own, long now, long longest) { return own - now > longest ? 0L : own; }
        internal static bool PhnWrong(long shared, long own, long now) { return now < shared != now < own; }

        // Do the shown members need a new choice? A name that no longer exists, or nothing chosen yet. An empty place is no reason.
        internal static bool PhnRenew(int gone, int filled) { return gone > 0 || filled == 0; }

        // ---- blogtravel --------------------------------------------------------------------------------------------------

        public class PhnBlogHook
        {
            public void MergeHook(Skill skill)
            {
                MergeOrig(skill);
                try
                {
                    SocialNetworkingSkill away = skill as SocialNetworkingSkill;
                    if (away == null) return;
                    object type = sPhnType.GetValue(away);
                    uint made = Convert.ToUInt32(sPhnMade.GetValue(away)), mine = Convert.ToUInt32(sPhnMade.GetValue(this));
                    if (type.Equals(sPhnType.GetValue(this)) && (made | mine) == mine || !PhnTry("blogtravel", kPhnBlog)) return;
                    sPhnType.SetValue(this, type);
                    sPhnMade.SetValue(this, Enum.ToObject(sPhnMade.FieldType, made | mine));
                    PhnDone(type.Equals(sPhnType.GetValue(this)), kPhnBlog);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPhnBlog + 2]++; }
            }
            public void MergeOrig(Skill skill) { }

            // "One five-star blog of each type": EA neither writes nor reads which types are done.
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(keys, ids, writer);
                try
                {
                    uint made = Convert.ToUInt32(sPhnMade.GetValue(this));
                    if (made != 0 && ShortcutOn("blogtravel")) writer.WriteUint32(kPhnMadeKey, made);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPhnBlog + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(keys, ids, reader);
                try
                {
                    uint made;
                    reader.ReadUint32(kPhnMadeKey, out made, 0u);
                    if (made != 0 && ShortcutOn("blogtravel")) sPhnMade.SetValue(this, Enum.ToObject(sPhnMade.FieldType, made | Convert.ToUInt32(sPhnMade.GetValue(this))));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPhnBlog + 2]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; }
        }

        // ---- askcooldown -------------------------------------------------------------------------------------------------

        // Puts this Sim's own waiting time where EA's test reads it.
        static void PhnOwn(object definition, FieldInfo at, FieldInfo max, Dictionary<ulong, long> until, Sim a)
        {
            try
            {
                if (a == null || a.SimDescription == null) return;
                long own, shared = (long)at.GetValue(definition);
                until.TryGetValue(a.SimDescription.SimDescriptionId, out own);
                if (max != null) own = PhnWait(own, SimClock.CurrentTicks, SimClock.ConvertToTicks(Convert.ToInt32(max.GetValue(null)), TimeUnit.Minutes));
                if (!PhnWrong(shared, own, SimClock.CurrentTicks) || !PhnTry("askcooldown", kPhnAsk)) return;
                at.SetValue(definition, own);
                PhnDone((long)at.GetValue(definition) == own, kPhnAsk);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPhnAsk + 2]++; }
        }

        // Remembers who has asked (with the switch off too, so that the off side can be counted).
        static void PhnAsked(object interaction, FieldInfo at, Dictionary<ulong, long> until)
        {
            try
            {
                Sims3.Gameplay.Interactions.InteractionInstance i = (Sims3.Gameplay.Interactions.InteractionInstance)interaction;
                if (at.DeclaringType.IsInstanceOfType(i.InteractionDefinition) && i.InstanceActor != null) until[i.InstanceActor.SimDescription.SimDescriptionId] = (long)at.GetValue(i.InteractionDefinition);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPhnAsk + 2]++; }
        }

        public class PhnSchoolTest
        {
            public bool TestHook(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { PhnOwn(this, sPhnSchoolAt, sPhnSchoolMax, sPhnSchoolUntil, a); return TestOrig(a, target, isAutonomous, ref tip); }
            public bool TestOrig(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class PhnMoneyTest
        {
            public bool TestHook(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { PhnOwn(this, sPhnMoneyAt, sPhnMoneyMax, sPhnMoneyUntil, a); return TestOrig(a, target, isAutonomous, ref tip); }
            public bool TestOrig(Sim a, PhoneSmart target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class PhnSchoolRun
        {
            public bool RunHook() { bool r = RunOrig(); PhnAsked(this, sPhnSchoolAt, sPhnSchoolUntil); return r; }
            public bool RunOrig() { return false; }
        }

        public class PhnMoneyRun
        {
            public bool RunHook() { bool r = RunOrig(); PhnAsked(this, sPhnMoneyAt, sPhnMoneyUntil); return r; }
            public bool RunOrig() { return false; }
        }

        // ---- selfphotostuck ----------------------------------------------------------------------------------------------

        public class PhnSelfHook
        {
            public void ShotHook(object param)
            {
                ShotOrig(param);
                try
                {
                    PhoneSmart p = (PhoneSmart)(object)this;
                    // the posing Sim waits until the pose is taken off the phone, which EA does for a picture that worked only
                    if (p.PhotoPoseIndex == -1 || !PhnTry("selfphotostuck", kPhnSelf)) return;
                    p.ResetPhotoData();
                    PhnDone(p.PhotoPoseIndex == -1, kPhnSelf);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPhnSelf + 2]++; }
            }
            public void ShotOrig(object param) { }
        }

        // ---- groupsrefresh -----------------------------------------------------------------------------------------------

        public class PhnGroupsHook
        {
            public void UpdateHook(Sim toExclude)
            {
                UpdateOrig(toExclude);
                try
                {
                    if (!PhnTry("groupsrefresh", kPhnGroups)) return;
                    sPhnLast.SetValue(null, SimClock.CurrentTicks);  // EA compares with it and never sets it
                    PhnDone((long)sPhnLast.GetValue(null) > 0L, kPhnGroups);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPhnGroups + 2]++; }
            }
            public void UpdateOrig(Sim toExclude) { }

            public bool InvalidHook()
            {
                bool r = InvalidOrig();
                if (!r || !ShortcutOn("groupsrefresh")) return r;
                try
                {
                    int gone = 0, filled = 0;
                    foreach (FieldInfo f in new FieldInfo[] { sPhnNerds, sPhnRebels, sPhnSocial })
                        foreach (ulong id in (ulong[])f.GetValue(this)) if (id != 0) { filled++; if (SimDescription.Find(id) == null) gone++; }
                    return PhnRenew(gone, filled);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPhnGroups + 2]++; }
                return r;
            }
            public bool InvalidOrig() { return false; }
        }
    }
}
