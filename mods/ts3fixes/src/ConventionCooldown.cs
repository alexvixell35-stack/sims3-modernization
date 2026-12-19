using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/2155: conventioncooldown (+ conventioncooldownhh), default off. Rule in ConventionCooldownCore.cs.
    //  [verified, ilspycmd FortuneTellerCareer / GameDeveloperCareer / AlarmManager / GameObject] OnConventionCompleted sets the
    //  saved career flag mPsychicConventionOnCooldown (mGameConventionOnCooldown) and adds a 2-day AlwaysPersisted alarm through
    //  OwnerSim.AddAlarm, so the Sim object owns it (AlarmManager.Global). Its callback Complete*ConventionCooldown is the only
    //  code that clears the flag. AlarmManager.OnDispose drops every alarm of a disposed Sim object, and the career outlives the
    //  Sim object: GameStates.ImportTravellingHousehold destroys and rebuilds the household's Sims on the return from a trip, so
    //  a trip (or any Sim re-creation) inside the 2 days leaves the flag true with no alarm. ShowVenue+HoldPsychicConvention /
    //  HoldGameConvention then stay greyed "on cooldown" for good (Definition.Test and BeforeEnteringRabbitHole read the getter).
    //  Fix: the two getters run EA's body; when it returns true and the owner Sim object holds no pending alarm whose callback is
    //  this career's Complete*ConventionCooldown, EA's own callback runs (flag false) and false is returned. Everything unknown
    //  (no owner Sim, a field not found) keeps EA's value. The flag is saved career data: household Sims need the hh switch.
    //  Counters: [10950] stale cooldowns cleared, [10951] stale cooldowns left (switch off or Sim out of scope), [10952] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sCcIndex = typeof(AlarmManager).GetField("mGameObjectIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sCcTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sCcFtDone = typeof(FortuneTellerCareer).GetMethod("CompletePsychicConventionCooldown", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sCcGdDone = typeof(GameDeveloperCareer).GetMethod("CompleteGameConventionCooldown", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyConventionCooldown()
        {
            if (sCcIndex == null || sCcTimers == null || sCcFtDone == null || sCcGdDone == null)
            {
                AppliedLog().Add("conventioncooldown: not found: AlarmManager index or a cooldown callback (not patched)");
                return;
            }
            Patch(typeof(FortuneTellerCareer), "get_PsychicConventionOnCooldown", Type.EmptyTypes, typeof(CcFtHook), "GetHook", "GetOrig");
            Patch(typeof(GameDeveloperCareer), "get_GameConventionOnCooldown", Type.EmptyTypes, typeof(CcGdHook), "GetHook", "GetOrig");
        }

        // EA's flag, or false after clearing it with EA's callback when no alarm of the owner Sim object would ever clear it.
        static bool CcRead(Career career, bool eaFlag, MethodInfo done)
        {
            if (!eaFlag) return false;
            try
            {
                Sim owner = career.OwnerDescription != null ? career.OwnerDescription.CreatedSim : null;
                List<string> cbs = new List<string>();
                List<bool> mine = new List<bool>();
                bool known = owner != null && CcOwnerAlarms(owner, career, cbs, mine);
                if (!ConventionCooldownCore.Stale(true, known, cbs.ToArray(), mine.ToArray(), done.Name)) return true;
                SimDescription d = career.OwnerDescription;
                if (!ShortcutOn("conventioncooldown") || (!ShortcutOn("conventioncooldownhh") && (d == null || IsPlayerDesc(d))))
                {
                    PatchCounters()[10951]++;
                    return true;
                }
                done.Invoke(career, null);
                PatchCounters()[10950]++;
                return false;
            }
            catch (Exception) { PatchCounters()[10952]++; return eaFlag; }
        }

        // The callbacks of the owner's pending Global alarms (Sim.AddAlarm always uses AlarmManager.Global). False: not readable.
        static bool CcOwnerAlarms(Sim owner, object career, List<string> cbs, List<bool> mine)
        {
            AlarmManager m = AlarmManager.Global;
            IDictionary index = m == null ? null : sCcIndex.GetValue(m) as IDictionary;
            IDictionary timers = m == null ? null : sCcTimers.GetValue(m) as IDictionary;
            if (index == null || timers == null) return false;
            IList handles = index.Contains(owner) ? index[owner] as IList : null;
            if (handles == null) return true;
            foreach (object h in handles)
            {
                IList list = timers.Contains(h) ? timers[h] as IList : null;
                if (list == null) continue;
                foreach (object t in list)
                {
                    FieldInfo cbf = t == null ? null : t.GetType().GetField("CallBack", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Delegate cb = cbf == null ? null : cbf.GetValue(t) as Delegate;
                    if (cb == null) continue;
                    cbs.Add(cb.Method.Name);
                    mine.Add(object.ReferenceEquals(cb.Target, career));
                }
            }
            return true;
        }

        public class CcFtHook
        {
            public bool GetHook() { return CcRead((Career)(object)this, GetOrig(), sCcFtDone); }
            public bool GetOrig() { return false; } // receives FortuneTellerCareer.get_PsychicConventionOnCooldown's original body
        }

        public class CcGdHook
        {
            public bool GetHook() { return CcRead((Career)(object)this, GetOrig(), sCcGdDone); }
            public bool GetOrig() { return false; } // receives GameDeveloperCareer.get_GameConventionOnCooldown's original body
        }
    }
}
