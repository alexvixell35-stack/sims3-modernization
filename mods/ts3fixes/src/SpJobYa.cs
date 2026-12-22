using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // spjobya (tuning kSpJobYa, ON by default, EA bug; docs/4001).
    //
    // [verified, decompiled GetJob / LeaveJob / Demographics] The story actions "Get Job (Adult)", "Quit Job (Adult)" and
    // "Get Fired (Adult)" are built with the age CASAgeGenderFlags.Adult only, and their SimSearchContext.IsValid tests
    // (sim.Age & age) != 0. The demographic that drives them, AdultEmploymentRate ("Adult_Employment"), counts
    // YoungAdult | Adult. So story progression never gives an unemployed NPC young adult a job, and never makes an
    // employed one quit or get fired: young adults enter the job market only when they age up to adult, and the
    // employment error the demographic reports can only be worked off through adults.
    // Fix: the two factories (GetJob+Factory, LeaveJob+Factory, the same IL in EA and in simler90's core mod) build those
    // three keys with YoungAdult | Adult, the age set EA's own demographic uses, through EA's own constructors. Every
    // other key goes to EA's factory unchanged. Nothing else changes: the search, the career pick and Execute are EA's
    // (or the core mod's). No EA tuning value changes. The active and travel households stay excluded by EA's selector.
    //
    // Counters: [37610] would (an Adult key built with EA's Adult-only age, runtime switch off), [37611] fixed (built with
    // YoungAdult | Adult), [37612] errors (EA's factory used), [37613] of the fixed, actions that picked a young adult.
    // Check: SpJobYaChecks.cs.
    public static partial class Fixes
    {
        const int kSjWould = 37610, kSjFixed = 37611, kSjErrors = 37612, kSjYa = 37613;
        const BindingFlags kSjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sSjGet = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.GetJob");
        static readonly Type sSjLeave = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.LeaveJob");
        static readonly Type sSjGetFactory = sSjGet == null ? null : sSjGet.GetNestedType("Factory", kSjAll);
        static readonly Type sSjLeaveFactory = sSjLeave == null ? null : sSjLeave.GetNestedType("Factory", kSjAll);
        static readonly Type sSjLeaveType = sSjLeave == null ? null : sSjLeave.GetNestedType("LeaveType", kSjAll);
        static readonly ConstructorInfo sSjGetCtor = sSjGet == null ? null : sSjGet.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new Type[] { typeof(ActionTuning), typeof(CASAgeGenderFlags), typeof(StoryProgressionService.StoryActionCreationParams) }, null);
        static readonly ConstructorInfo sSjLeaveCtor = sSjLeave == null || sSjLeaveType == null ? null : sSjLeave.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new Type[] { typeof(ActionTuning), typeof(CASAgeGenderFlags), sSjLeaveType, typeof(StoryProgressionService.StoryActionCreationParams) }, null);
        static readonly FieldInfo sSjGetId = sSjGet == null ? null : sSjGet.GetField("mSimDescriptionId", kSjAll);
        static readonly FieldInfo sSjLeaveId = sSjLeave == null ? null : sSjLeave.GetField("mSimDescriptionId", kSjAll);
        static string sSjMissing = "";

        static void ApplySpJobYa()
        {
            if (!ShortcutOn("spjobya")) return;
            sSjMissing = SjMissing();
            if (sSjMissing.Length > 0) { AppliedLog().Add("spjobya: not found: " + sSjMissing); return; }
            Patch(sSjGetFactory, "CreateAction", null, typeof(SjGetHook), "CreateHook", "CreateOrig");
            Patch(sSjLeaveFactory, "CreateAction", null, typeof(SjLeaveHook), "CreateHook", "CreateOrig");
        }

        internal static string SjMissing()
        {
            string m = "";
            if (sSjGetFactory == null) m += "GetJob+Factory ";
            if (sSjLeaveFactory == null) m += "LeaveJob+Factory ";
            if (sSjGetCtor == null) m += "GetJob..ctor ";
            if (sSjLeaveCtor == null) m += "LeaveJob..ctor ";
            if (sSjGetId == null) m += "GetJob.mSimDescriptionId ";
            if (sSjLeaveId == null) m += "LeaveJob.mSimDescriptionId ";
            return m.Trim();
        }

        // Pure: which action a key is. -1 = not one of the Adult keys (EA's factory as is), 0 get, 1 quit, 2 fired.
        internal static int SjKind(string key)
        {
            if (key == "Get Job (Adult)") return 0;
            if (key == "Quit Job (Adult)") return 1;
            if (key == "Get Fired (Adult)") return 2;
            return -1;
        }

        // Pure: the age set the Adult keys search. EA's Adult_Employment demographic counts both stages.
        internal static CASAgeGenderFlags SjAge(bool on)
        {
            return on ? CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult : CASAgeGenderFlags.Adult;
        }

        // The fixed action, or null when EA's factory should build it (not an Adult key, switch off, or an error).
        static StoryAction SjMake(int kind, StoryProgressionService.StoryActionCreationParams p, ActionTuning t)
        {
            if (kind < 0) return null;
            int[] c = PatchCounters();
            if (!ShortcutOn("spjobya")) { c[kSjWould]++; return null; } // switch flipped off after load: EA's age
            try
            {
                StoryAction a;
                FieldInfo id;
                if (kind == 0) { a = (StoryAction)sSjGetCtor.Invoke(new object[] { t, SjAge(true), p }); id = sSjGetId; }
                else { a = (StoryAction)sSjLeaveCtor.Invoke(new object[] { t, SjAge(true), Enum.ToObject(sSjLeaveType, kind == 1 ? 0 : 1), p }); id = sSjLeaveId; }
                if (a == null) { c[kSjErrors]++; return null; }
                c[kSjFixed]++;
                ulong sid = (ulong)id.GetValue(a);
                SimDescription sd = sid == 0 ? null : SimDescription.Find(sid);
                if (sd != null && sd.YoungAdult) c[kSjYa]++;
                return a;
            }
            catch (TargetInvocationException e) { if (e.InnerException is ResetException) throw e.InnerException; c[kSjErrors]++; }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSjErrors]++; }
            return null;
        }

        public class SjGetHook
        {
            public StoryAction CreateHook(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning)
            {
                StoryAction a = SjMake(actionParams.ActionKey == "Get Job (Adult)" ? 0 : -1, actionParams, tuning);
                return a ?? CreateOrig(actionParams, tuning);
            }
            public StoryAction CreateOrig(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning) { return null; } // the original
        }

        public class SjLeaveHook
        {
            public StoryAction CreateHook(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning)
            {
                int k = SjKind(actionParams.ActionKey);
                StoryAction a = SjMake(k > 0 ? k : -1, actionParams, tuning);
                return a ?? CreateOrig(actionParams, tuning);
            }
            public StoryAction CreateOrig(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning) { return null; } // the original
        }
    }
}
