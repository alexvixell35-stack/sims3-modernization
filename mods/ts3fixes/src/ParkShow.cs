using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Free shows in the park (docs/9402). One switch, ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   parkshow          [81060-81062] a magician, singer or performance artist who is in town gives his free show where he is
    public static partial class Fixes
    {
        const int kSvvShow = 81060;
        const BindingFlags kSvvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SvvDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SvvTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SvvDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SvvHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSvvSeen = typeof(ServiceSituation).GetField("mAlarmShowSim", kSvvAll);

        static void ApplyParkShow()
        {
            if (ShortcutOn("parkshow") && SvvHave("parkshow", sSvvSeen, "ServiceSituation.mAlarmShowSim"))
            {
                Patch(typeof(ServiceSituation), "DoRouteToLot", new Type[] { typeof(Callback), typeof(Callback), typeof(Callback), typeof(float) }, typeof(SvvShowHook), "RouteHook", "RouteOrig");
                Patch(typeof(PerformerSituation.AutonomouslyDecideToStartShow), "Run", Type.EmptyTypes, typeof(SvvDecideHook), "RunHook", "RunOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Nobody sent this performer: he is in town for the day and stands where he wants to perform.
        internal static bool SvvHere(bool community, bool onLot, bool sent) { return community && onLot && !sent; }

        // ---- parkshow --------------------------------------------------------------------------------------------------------

        public class SvvShowHook
        {
            // EA's way to the show is made for one who was hired: a car from out of town, and at the end the next step for every
            // worker the service has sent to this lot. He was not sent, so there is no next step and the show never begins.
            public void RouteHook(Callback callbackOnStart, Callback callbackOnCompletion, Callback callbackOnFailure, float routeTime)
            {
                PerformerSituation p = (object)this as PerformerSituation;
                try
                {
                    if (p != null && p.Lot != null && p.Worker != null && SvvHere(p.Lot.IsCommunityLot, p.Worker.LotCurrent == p.Lot, p.Service.GetSimsAssignedToLot(p.Lot).Contains(p.Worker)) && SvvTry("parkshow", kSvvShow))
                    {
                        AlarmHandle h = (AlarmHandle)sSvvSeen.GetValue(p);
                        if (h != AlarmHandle.kInvalidHandle) { p.Lot.AlarmManager.RemoveAlarm(h); sSvvSeen.SetValue(p, AlarmHandle.kInvalidHandle); }  // "show the worker after the drive": he is not hidden
                        p.SetState(new PerformerSituation.ShowSituation(p));
                        SvvDone(!(p.Child is ServiceSituation.RouteToLot<PerformerSituation, PerformerSituation.ShowSituation>), kSvvShow);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSvvShow + 2]++; }
                RouteOrig(callbackOnStart, callbackOnCompletion, callbackOnFailure, routeTime);
            }
            public void RouteOrig(Callback callbackOnStart, Callback callbackOnCompletion, Callback callbackOnFailure, float routeTime) { }
        }

        public class SvvDecideHook
        {
            // A DJ in town needs a turntable; without one EA's show code asks a service he is not in.
            public bool RunHook()
            {
                try
                {
                    Sim a = ((PerformerSituation.AutonomouslyDecideToStartShow)(object)this).Actor;
                    if (a != null && a.SimDescription.CreatedByService is DJ && a.LotCurrent.GetObjects<IDjTurntable>().Length == 0) return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSvvShow + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }
    }
}
