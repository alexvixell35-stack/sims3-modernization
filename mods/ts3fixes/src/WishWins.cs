using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12580, all on. Wishes and memories that wait for an event the game never sends, and a window about a townsperson [verified, decompiled]:
    //   wishsweetmove    a sweet move that worked at a gig sends kPerformSweetMove (the wish "Do Sweet Move at Gig").
    //   memoryfairygift  the giver of a fairy gift gets kGaveAFairyGift, next to the receiver's kGotAFairyGift EA sends (the memory "Gave a Fairy Gift").
    //   memorywarnplayed the "too many memories" window opens only for a played Sim; EA opens it for a townsperson with 400 memories too.
    // The arena wins of the same kind are PR 1462 (wisharenawin).
    // Counters [120665-120673]: would (off) / fixed (on) / errors for each, in that order; 120674-120680 spare.
    public static partial class Fixes
    {
        const int kWwSlot = 120665;
        static readonly FieldInfo sWwJammers = typeof(JamController).GetField("mJammers", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sWwOwner = typeof(LifeEventManager).GetField("mOwnerDescription", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyWishWins()
        {
            Patch(typeof(JamController), "UpdateStateForJammers", Type.EmptyTypes, typeof(WwJamHook), "UpdateHook", "UpdateOrig");
            Type[] cb = { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            Patch(typeof(SocialCallback), "OnBestowFlightOfFelictyAccept", cb, typeof(WwGiftHook), "FlightHook", "FlightOrig");
            Patch(typeof(SocialCallback), "OnBestowGoldenToadAccept", cb, typeof(WwGiftHook), "ToadHook", "ToadOrig");
            Patch(typeof(SocialCallback), "OnBestowInnerBeauty", cb, typeof(WwGiftHook), "BeautyHook", "BeautyOrig");
            Patch(typeof(LifeEventManager), "ShowWarningDialog", Type.EmptyTypes, typeof(WwWarnHook), "WarnHook", "WarnOrig");
        }

        // counts, and says whether to act
        static bool WwGo(int at, string sw)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[kWwSlot + at * 3 + (on ? 1 : 0)]++;
            return on;
        }

        static void WwSend(EventTypeId id, Sim a, Sim t)
        {
            if (t == null) EventTracker.SendEvent(id, a); else EventTracker.SendEvent(id, a, t);
        }

        // the players whose sweet move is just over and worked, at a gig; null: none
        static List<Sim> WwSweet(List<JamInfo> jam)
        {
            List<Sim> r = null;
            if (jam == null) return null;
            foreach (JamInfo j in jam)
                if (j != null && j.CurrentPlayState == JamInfo.PlayState.PlayingSweetMove && j.SweetMoveSuccess && j.Actor != null && WwGig(j.Actor.CurrentInteraction))
                {
                    if (r == null) r = new List<Sim>();
                    r.Add(j.Actor);
                }
            return r;
        }

        // EA's gig interactions are the private PerformGig classes of the band instruments
        static bool WwGig(InteractionInstance i) { return i != null && i.GetType().Name == "PerformGig"; }

        static void WwSweetDone(List<Sim> l)
        {
            if (l == null) return;
            try { if (WwGo(0, "wishsweetmove")) foreach (Sim s in l) WwSend(EventTypeId.kPerformSweetMove, s, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWwSlot + 2]++; }
        }

        static void WwGave(Sim a, Sim t)
        {
            try { if (a != null && t != null && a.SimDescription.IsFairy && WwGo(1, "memoryfairygift")) WwSend(EventTypeId.kGaveAFairyGift, a, t); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWwSlot + 5]++; }
        }

        // leave the window out? (nothing is marked as shown: it still comes when the Sim is played one day)
        static bool WwQuiet(object manager)
        {
            try
            {
                SimDescription d = sWwOwner.GetValue(manager) as SimDescription;
                Sim s = d == null ? null : d.CreatedSim;
                return (s == null || !s.IsSelectable) && WwGo(2, "memorywarnplayed");
            }
            catch (Exception) { PatchCounters()[kWwSlot + 8]++; return false; }
        }

        public class WwJamHook : JamController
        {
            public bool UpdateHook()
            {
                List<Sim> l = null;
                try { l = WwSweet(sWwJammers.GetValue(this) as List<JamInfo>); } catch (Exception) { PatchCounters()[kWwSlot + 2]++; }
                bool r = UpdateOrig();
                WwSweetDone(l);
                return r;
            }
            public bool UpdateOrig() { return false; } // receives JamController.UpdateStateForJammers
        }

        public static class WwGiftHook
        {
            public static void FlightHook(Sim a, Sim t, string s, ActiveTopic p, InteractionInstance i) { FlightOrig(a, t, s, p, i); WwGave(a, t); }
            public static void FlightOrig(Sim a, Sim t, string s, ActiveTopic p, InteractionInstance i) { } // receives SocialCallback.OnBestowFlightOfFelictyAccept
            public static void ToadHook(Sim a, Sim t, string s, ActiveTopic p, InteractionInstance i) { ToadOrig(a, t, s, p, i); WwGave(a, t); }
            public static void ToadOrig(Sim a, Sim t, string s, ActiveTopic p, InteractionInstance i) { } // receives SocialCallback.OnBestowGoldenToadAccept
            public static void BeautyHook(Sim a, Sim t, string s, ActiveTopic p, InteractionInstance i) 
            {
                if (t != null && t.BuffManager != null && t.BuffManager.HasElement(BuffNames.InnerBeauty)) WwGave(a, t); // EA's own condition; its body waits for the outfit
                BeautyOrig(a, t, s, p, i);
            }
            public static void BeautyOrig(Sim a, Sim t, string s, ActiveTopic p, InteractionInstance i) { } // receives SocialCallback.OnBestowInnerBeauty
        }

        public class WwWarnHook : LifeEventManager
        {
            public WwWarnHook() : base((SimDescription)null) { }
            public void WarnHook() { if (!WwQuiet(this)) WarnOrig(); }
            public void WarnOrig() { } // receives LifeEventManager.ShowWarningDialog
        }
    }
}
