using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12378. cinemafilm [118869-118871, would / fixed / errors], ON: the leader of a group writes his film into the ONE definition all guests of all
    // groups share (AttendShowWithSingleton). A second group that goes in changes the film of guests of the first who are still outside: wrong moodlet.
    // Each guest's order gets a definition of its own with the leader's film, as EA does for the guests of a restaurant. [verified, decompiled]
    public static partial class Fixes
    {
        const int kCfm = 118869;
        const BindingFlags kCfmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sCfmGuest = typeof(ShowVenue).GetNestedType("AttendShowWith", kCfmAll);
        static readonly Type sCfmDef = sCfmGuest == null ? null : sCfmGuest.GetNestedType("AttendShowWithDefinition", kCfmAll);
        static readonly FieldInfo sCfmFilm = sCfmDef == null ? null : sCfmDef.GetField("MovieGenre", kCfmAll), sCfmShared = sCfmGuest == null ? null : sCfmGuest.GetField("AttendShowWithSingleton", kCfmAll);

        static void ApplyCinemaFilm()
        {
            if (sCfmFilm == null || sCfmShared == null) { AppliedLog().Add("cinemafilm: not found: ShowVenue.AttendShowWith"); return; }
            Patch(typeof(ShowVenue.AttendShowWithGroup), "BeforeEnteringRabbitHole", Type.EmptyTypes, typeof(CfmGroupHook), "EnterHook", "EnterOrig");
        }

        static void CfmOwnFilm(ShowVenue.AttendShowWithGroup lead)
        {
            try
            {
                ShowVenue.AttendShowWithGroup.AttendShowWithGroupDefinition d = lead.InteractionDefinition as ShowVenue.AttendShowWithGroup.AttendShowWithGroupDefinition;
                if (d == null || lead.SimFollowers == null) return;
                object shared = sCfmShared.GetValue(null);
                foreach (Sim s in lead.SimFollowers)
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    {
                        if (i == null || !sCfmGuest.IsInstanceOfType(i) || i.StandardEntryCalled || i.InteractionDefinition != shared || i.Target != ((InteractionInstance)lead).Target) continue;
                        if (!ShortcutOn("cinemafilm")) { PatchCounters()[kCfm]++; continue; }
                        InteractionDefinition own = (InteractionDefinition)Activator.CreateInstance(sCfmDef);
                        sCfmFilm.SetValue(own, d.MovieGenre);
                        i.InteractionObjectPair = new InteractionObjectPair(own, i.Target);
                        PatchCounters()[kCfm + 1]++;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { if (PatchCounters()[kCfm + 2]++ < 5) DiagLine("cinemafilm: error " + e.GetType().Name + ": " + e.Message); }
        }

        public class CfmGroupHook
        {
            public bool EnterHook() { bool r = EnterOrig(); CfmOwnFilm((ShowVenue.AttendShowWithGroup)(object)this); return r; }
            public bool EnterOrig() { return false; }
        }

        // CinemaFilmCheck run: the hook is in. result: the counters (also to ts3native.log).
        public static object CinemaFilmCheck(string what)
        {
            if (what == "result") return MgcLine("cinemafilm", kCfm);
            int n = EpSwapCount(typeof(CfmGroupHook));
            return "cinemafilm check: hooks " + n + " of 1; verdict: " + (n == 1 ? "OK" : "UNEXPECTED");
        }
    }
}
