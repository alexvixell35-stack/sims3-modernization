using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Sailing a houseboat (docs/11102). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   autopilotport  [98050-98052] ON: with the autopilot upgrade the helm offers "Return Houseboat To Port (Autopilot)"
    //   autopilothome  [98053-98055] ON (the user's decision, not tested in game): the Home button at sea sends the boat home on the autopilot
    //   autopilotreach [98056-98058] ON: a place the houseboat cannot reach is greyed out in the cruise orders
    //   hbleavenotice  [98059-98061] ON: a notice when the houseboat sails while somebody of the family swims beside it
    public static partial class Fixes
    {
        const int kHbpPort = 98050, kHbpHome = 98053, kHbpReach = 98056, kHbpNotice = 98059;
        const BindingFlags kHbpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HbpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HbpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HbpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HbpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate bool HbpMayFn(Sim sim);
        static readonly MethodInfo sHbpMay = typeof(Helm).GetMethod("SimAllowedToUse", kHbpAll, null, new Type[] { typeof(Sim) }, null);
        static readonly FieldInfo sHbpRoutes = typeof(Houseboat).GetField("mAutopilotRoutes", kHbpAll), sHbpHudSim = typeof(HudModel).GetField("mSavedCurrentSim", kHbpAll);

        static void ApplyHouseboatPilot()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sHbpOurs.Clear(); sHbpRest.Clear(); };  // orders and times of the game played before
            if (ShortcutOn("autopilotport") && HbpHave("autopilotport", sHbpMay, "Helm.SimAllowedToUse") && HbpHave("autopilotport", sHbpRoutes, "Houseboat.mAutopilotRoutes"))
                Patch(typeof(Helm), "OnStartup", Type.EmptyTypes, typeof(HbpHelmHook), "StartHook", "StartOrig");
            if (ShortcutOn("autopilothome") && HbpHave("autopilothome", sHbpHudSim, "HudModel.mSavedCurrentSim") && HbpHave("autopilothome", sHbpMay, "Helm.SimAllowedToUse") && HbpHave("autopilothome", sHbpRoutes, "Houseboat.mAutopilotRoutes"))
                Patch(typeof(HudModel), "PushGoHome", Type.EmptyTypes, typeof(HbpButtonHook), "HomeHook", "HomeOrig");
            if (ShortcutOn("autopilotport") || ShortcutOn("autopilothome"))
                Patch(typeof(Houseboat), "CancelAutopilot", Type.EmptyTypes, typeof(HbpStopHook), "StopHook", "StopOrig");
            if (ShortcutOn("autopilotreach"))
                Patch(typeof(Helm), "SharedCruiseHereTerrainTests", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType(), typeof(Vector3) }, typeof(HbpReachHook), "TestHook", "TestOrig");
            if (ShortcutOn("hbleavenotice"))
                Patch(typeof(Houseboat), "SetStatus", new Type[] { typeof(Houseboat.Status) }, typeof(HbpStatusHook), "StatusHook", "StatusOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May the boat be sent to its port on the autopilot now? free = upgrade there, nobody at the helm, no stop pending (EA's AutopilotAllowed).
        internal static bool HbpMaySend(bool hasPort, bool docked, bool broken, bool mayUse, bool grown, bool free, bool alreadyOnItsWay) { return hasPort && !docked && !broken && mayUse && grown && free && !alreadyOnItsWay; }

        // A departure: the boat begins to sail and did not sail a moment ago (one trip has several legs).
        internal static bool HbpDeparts(bool sailsNow, bool sailedBefore, float minutesAtRest) { return sailsNow && !sailedBefore && minutesAtRest >= kHbpLegGap; }
        const float kHbpLegGap = 10f;  // legs of one trip follow each other at once; EA's own waits between them are seconds, its longest hold is 15 minutes

        // ---- shared ------------------------------------------------------------------------------------------------------

        static Houseboat HbpBoat(Helm helm) { return helm.LotCurrent != null ? helm.LotCurrent.GetHouseboat() : null; }  // Helm.GetHouseboat is not public

        static bool HbpOnItsWay(Houseboat h)
        {
            IEnumerable routes = sHbpRoutes.GetValue(h) as IEnumerable;
            if (routes != null) foreach (object r in routes) if (r != null && r.GetType().Name == "AutopilotReturnToPort") return true;
            return false;
        }

        static bool HbpCanSend(Sim s, Helm helm)
        {
            Houseboat h = helm != null ? HbpBoat(helm) : null;
            return h != null && s != null && HbpMaySend(h.GetPortGangway() != null, h.CurrentStatus == Houseboat.Status.Docked, helm.Repairable.Broken, ((HbpMayFn)Bind(typeof(HbpMayFn), helm, sHbpMay))(s),
                s.IsHuman && s.SimDescription.TeenOrAbove, h.AutopilotAllowed && !helm.InUse, HbpOnItsWay(h));
        }

        // EA lets nobody stop a boat that sails home after a rental. When the player gave the order he may take it back.
        static readonly List<object> sHbpOurs = new List<object>();  // the orders home the two switches gave (the autopilot routes themselves)

        static void HbpSend(Houseboat h)
        {
            h.RequestAutopilotReturnToPort();
            IEnumerable routes = sHbpRoutes.GetValue(h) as IEnumerable;
            object last = null;
            if (routes != null) foreach (object r in routes) last = r;  // EA has just put it at the end
            if (sHbpOurs.Count >= 16) sHbpOurs.RemoveAt(0);
            if (last != null) sHbpOurs.Add(last);
        }

        // A stop: EA empties its list of everything but orders home, so ours that wait are taken out here. The one that runs stays noted, so a
        // second stop still works when the first one came between two legs.
        internal static bool HbpDropOurs(IList routes)
        {
            if (routes == null || routes.Count == 0) return false;
            for (int i = routes.Count - 1; i > 0; i--) if (sHbpOurs.Remove(routes[i])) routes.RemoveAt(i);
            return sHbpOurs.Contains(routes[0]);
        }

        // The Home button takes the boat over at once, as EA's does (a Sim at the helm ends the autopilot's trip): the trips ordered before go.
        static void HbpHomeNow(Houseboat h)
        {
            IList routes = sHbpRoutes.GetValue(h) as IList;
            if (routes == null || routes.Count < 2) return;
            for (int i = routes.Count - 2; i > 0; i--) routes.RemoveAt(i);  // 0 runs, the last one is the order home
            if (h.CurrentRoute != null) h.CurrentRoute.Stop(StopMode.kStop_Soft);
        }

        public class HbpStopHook
        {
            public void StopHook()
            {
                Houseboat h = (Houseboat)(object)this;
                bool ours = false;
                try
                {
                    ours = HbpDropOurs(sHbpRoutes.GetValue(h) as IList);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbpPort + 2]++; }
                StopOrig();  // marks the stop; EA's waits between the legs end on it
                try { if (ours && h.CurrentRoute != null) h.CurrentRoute.Stop(StopMode.kStop_Soft); }  // what EA does for every other autopilot goal
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbpPort + 2]++; }
            }
            public void StopOrig() { }
        }

        // ---- autopilotport -----------------------------------------------------------------------------------------------

        // A menu entry of the helm; the boat's own worker sails (Houseboat.RequestAutopilotReturnToPort, which EA calls only when a rental ends).
        public class HbpPortOnAutopilot : ImmediateInteraction<Sim, Helm>
        {
            [DoesntRequireTuning]
            sealed class Definition : ImmediateInteractionDefinition<Sim, Helm, HbpPortOnAutopilot>
            {
                protected override bool Test(Sim actor, Helm target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
                {
                    try
                    {
                        if (isAutonomous || !HbpCanSend(actor, target) || !HbpTry("autopilotport", kHbpPort)) return false;
                        if (HbpBoat(target).AutopilotQueueCount < Houseboat.kAutopilotQueueMax) return true;
                        greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString("Gameplay/Objects/Helm/Autopilot:QueueLimit"));  // as Cruise Here On Autopilot
                        return false;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kHbpPort + 2]++; }
                    return false;
                }

                protected override string GetInteractionName(Sim actor, Helm target, InteractionObjectPair iop)
                {
                    return Localization.LocalizeString(actor.IsFemale, "Gameplay/Objects/Island/Helm/ReturnToPort:InteractionName") + " (" + Localization.LocalizeString("Gameplay/ObjectComponents/Upgrade:HouseboatAutoPilot") + ")";
                }
            }

            public static readonly InteractionDefinition Singleton = new Definition();

            protected override bool Run()
            {
                Houseboat h = HbpBoat(Target);
                if (h == null) return false;
                HbpSend(h);
                HbpDone(h.IsAutopiloting, kHbpPort);
                return true;
            }
        }

        public class HbpHelmHook
        {
            public void StartHook()
            {
                StartOrig();
                try { ((Helm)(object)this).AddInteraction(HbpPortOnAutopilot.Singleton); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbpPort + 2]++; }
            }
            public void StartOrig() { }
        }

        // ---- autopilothome -----------------------------------------------------------------------------------------------

        public class HbpButtonHook
        {
            public PushInteractionErrorCode HomeHook()
            {
                try
                {
                    Sim s = sHbpHudSim.GetValue(this) as Sim;
                    Lot home = s != null ? s.LotHome : null;
                    if (home != null && s.LotCurrent == home && Houseboat.IsHouseboatLotAndCanReturnToPort(home))
                    {
                        Helm helm = Helm.GetPreferredHelm(s, home);
                        Houseboat h = helm != null ? HbpBoat(helm) : null;
                        if (h != null && HbpOnItsWay(h) && ShortcutOn("autopilothome"))
                        {
                            EventTracker.SendEvent(EventTypeId.kGoHomeButtonClicked);
                            return PushInteractionErrorCode.AlreadyInQueue;
                        }
                        if (h != null && HbpCanSend(s, helm) && h.AutopilotQueueCount < Houseboat.kAutopilotQueueMax && HbpTry("autopilothome", kHbpHome))
                        {
                            EventTracker.SendEvent(EventTypeId.kGoHomeButtonClicked);
                            HbpSend(h);
                            HbpHomeNow(h);
                            HbpDone(HbpOnItsWay(h), kHbpHome);
                            return PushInteractionErrorCode.NoError;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbpHome + 2]++; }
                return HomeOrig();
            }
            public PushInteractionErrorCode HomeOrig() { return PushInteractionErrorCode.NoError; }
        }

        // ---- autopilotreach ----------------------------------------------------------------------------------------------

        // The boat stops within 10 m of the point (RouteToRadialRange): only when neither the point nor any point around it is open to it.
        static bool HbpReachable(Houseboat h, Vector3 at)
        {
            Route r = h.CreateRoute();
            if (r.IsPointRoutable(at)) return true;
            for (int i = 0; i < 16; i++)
            {
                double a = i * Math.PI / 4;
                float d = i < 8 ? 5f : 10f;
                if (r.IsPointRoutable(at + new Vector3((float)Math.Cos(a) * d, 0f, (float)Math.Sin(a) * d))) return true;
            }
            return false;
        }

        public class HbpReachHook
        {
            public static InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback, Vector3 destination)
            {
                InteractionTestResult r = TestOrig(ref parameters, ref greyedOutTooltipCallback, destination);
                if (r != InteractionTestResult.Pass) return r;
                try
                {
                    Sim s = parameters.Actor as Sim;
                    Houseboat h = s != null && s.LotCurrent != null ? s.LotCurrent.GetHouseboat() : null;
                    if (h == null || HbpReachable(h, destination == Vector3.Invalid ? parameters.Hit.mPoint : destination) || !HbpTry("autopilotreach", kHbpReach)) return r;
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(11178958825099959051uL));  // EA: "Cannot reach"
                    HbpDone(true, kHbpReach);
                    return InteractionTestResult.Def_TestFailed;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbpReach + 2]++; }
                return r;
            }
            public static InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback, Vector3 destination) { return InteractionTestResult.Def_TestFailed; }
        }

        // ---- hbleavenotice -------------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, DateAndTime> sHbpRest = new Dictionary<ulong, DateAndTime>();  // houseboat -> since when it lies still (this session)

        static Household sHbpAs;  // forced repro only: this household counts as the player's
        static void HbpAsPlayer(Household h) { sHbpAs = h; }

        // Sims of the player who live on this boat and swim or dive beside it (EA's "by the houseboat": Boat.ShouldGetInFromHouseboat).
        static List<Sim> HbpSwimmers(Houseboat h)
        {
            List<Sim> l = new List<Sim>();
            Lot lot = h.GetHouseboatLot();
            Household hh = sHbpAs ?? Household.ActiveHousehold;
            if (lot == null || hh == null || hh.LotHome != lot) return l;
            HouseboatInfo info = HouseboatUtils.GetInfo(h.Size);
            float d = (float)Math.Sqrt(info.Height * info.Height + info.Width * info.Width) + Houseboat.kBoatToHouseboatMaxRadius;
            foreach (Sim s in hh.Sims)
            {
                if (s == null || s.HasBeenDestroyed || sHbpAs == null && !s.IsSelectable || s.LotCurrent == lot) continue;
                SwimmingInPool sw = s.Posture as SwimmingInPool;
                if ((sw != null && sw.ContainerIsOcean || s.Posture is ScubaDiving) && s.GetDistanceToObjectSquared(h) < d * d) l.Add(s);
            }
            return l;
        }

        public class HbpStatusHook
        {
            public void StatusHook(Houseboat.Status status)
            {
                Houseboat h = (Houseboat)(object)this;
                bool sailed = h.CurrentStatus == Houseboat.Status.Routing;
                StatusOrig(status);
                try
                {
                    ulong id = h.ObjectId.Value;
                    if (status != Houseboat.Status.Routing) { if (sailed) sHbpRest[id] = SimClock.CurrentTime(); return; }
                    DateAndTime since;
                    if (!HbpDeparts(true, sailed, sHbpRest.TryGetValue(id, out since) ? SimClock.ElapsedTime(TimeUnit.Minutes, since) : float.MaxValue)) return;
                    List<Sim> l = HbpSwimmers(h);
                    if (l.Count == 0 || !HbpTry("hbleavenotice", kHbpNotice)) return;
                    string text = h.GetHouseboatLot().Name;
                    foreach (Sim s in l) text += (string.IsNullOrEmpty(text) ? "" : "\n") + s.FirstName + ": " + s.Posture.Name;  // EA's "Swimming" / "Scuba Diving"
                    StyledNotification.Show(new StyledNotification.Format(text, l[0].ObjectId, h.ObjectId, StyledNotification.NotificationStyle.kSystemMessage));
                    HbpDone(true, kHbpNotice);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHbpNotice + 2]++; }
            }
            public void StatusOrig(Houseboat.Status status) { }
        }
    }
}
