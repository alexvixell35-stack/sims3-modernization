using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The aliens' UFO (docs/7300). Three switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   ufoabductlot     [62000-62002] the UFO looks for a landing spot at the mailbox of the lot its target stands on. Only homes have one, so
    //     abducting a Sim at a park, bar or gym throws. Without a mailbox the lot's entry point is used, as EA does elsewhere.
    //   ufocrowdonce     [62003-62005] before an invasion every Sim near the UFO loses all actions and is sent to look at it, again every five
    //     minutes, also when already on the way or standing there; the limit of 15 counts only those who have arrived. Each Sim is now sent
    //     once at a time, those on the way count, and a Sim with a player's order is left alone, also in the attack phase.
    //   ufoupgradeflags  [62006-62008] an upgrade hides the Sim with every hidden flag and takes back only the model's. The footprint flag
    //     stays. All flags are taken back. That other Sims then walk through this Sim is [inferred], not seen in game.
    // 62009-62019 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kUfoLot = 62000, kUfoCrowd = 62003, kUfoFlags = 62006;
        const BindingFlags kUfoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sUfoJig = typeof(CarUFO.AbductSimA).GetField("mJig", kUfoAll);
        static readonly Type sUfoPre = typeof(UFOInvasionSituation).GetNestedType("PreInvasionBehavior", kUfoAll), sUfoWar = typeof(UFOInvasionSituation).GetNestedType("Invade", kUfoAll),
            sUfoLook = typeof(UFOInvasionSituation).GetNestedType("CheckOutUFO", kUfoAll);
        static readonly FieldInfo sUfoCrowd = typeof(UFOInvasionSituation).GetField("mParticipants", kUfoAll), sUfoInvader = typeof(UFOInvasionSituation).GetField("mInvader", kUfoAll);

        static bool UfoAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: leave this Sim alone? ordered = a player's order is running or queued; sentBefore counts for household Sims only: the player
        // has cancelled the look. standing + coming = who is there and who is on the way.
        internal static bool UfoLeaveAlone(bool ordered, bool there, bool onTheWay, bool household, bool sentBefore, int standing, int coming, int max)
        {
            return ordered || there || onTheWay || (household && sentBefore) || standing + coming >= max;
        }

        static void ApplyUfoFixes()
        {
            if (ShortcutOn("ufoabductlot"))
            {
                if (sUfoJig == null) AppliedLog().Add("ufoabductlot: not found: CarUFO.AbductSimA.mJig");
                else
                {
                    Patch(typeof(CarUFO.AbductSimA), "TryPlaceJigOnLot", Type.EmptyTypes, typeof(UfoLotHook), "LotHook", "LotOrig");
                    Patch(typeof(CarUFO.AbductSimA), "TryPlaceJigOnRoad", Type.EmptyTypes, typeof(UfoRoadHook), "RoadHook", "RoadOrig");
                }
            }
            if (ShortcutOn("ufocrowdonce"))
            {
                Type[] enter = { typeof(Sim), typeof(ReactionBroadcaster) };
                if (sUfoPre == null || sUfoWar == null || sUfoLook == null || sUfoCrowd == null || sUfoInvader == null) AppliedLog().Add("ufocrowdonce: UFOInvasionSituation members not found");
                else
                {
                    Patch(sUfoPre, "EnterBroadcastRegion", enter, typeof(UfoPreHook), "EnterHook", "EnterOrig");
                    Patch(sUfoWar, "EnterBroadcastRegion", enter, typeof(UfoWarHook), "EnterHook", "EnterOrig");
                }
            }
            if (ShortcutOn("ufoupgradeflags"))
                Patch(typeof(CarUFO), "UpgradePostExitAnimFadeIn", new Type[] { typeof(Sim) }, typeof(UfoUpgradeHook), "FadeHook", "FadeOrig");
        }

        // ---- ufoabductlot ----
        static bool UfoNoMailbox(CarUFO.AbductSimA i)
        {
            return i.SimToAbduct != null && i.SimToAbduct.LotCurrent != null && i.SimToAbduct.LotCurrent.FindMailbox() == null;
        }

        // Outside the front door, else the lot's own position (Lot.EntryPoint); on the street where the Sim stands.
        static Vector3 UfoSpot(Sim s) { return s.LotCurrent.IsWorldLot ? s.Position : s.LotCurrent.EntryPoint(); }

        static void UfoPut(SocialJigTwoPerson jig, Vector3 pos, Vector3 fwd)
        {
            jig.SetPosition(pos);
            jig.SetForward(fwd);
            jig.SetOpacity(0f, 0f);
            jig.AddToWorld();
        }

        public class UfoLotHook
        {
            public bool LotHook()
            {
                CarUFO.AbductSimA i = (CarUFO.AbductSimA)(object)this;
                if (!UfoNoMailbox(i) || !UfoAct("ufoabductlot", kUfoLot)) return LotOrig();
                SocialJigTwoPerson jig = (SocialJigTwoPerson)sUfoJig.GetValue(i);
                Vector3 pos = UfoSpot(i.SimToAbduct), fwd = RandomUtil.GetRandomDirXZ();
                if (!GlobalFunctions.FindGoodLocationNearby(jig, ref pos, ref fwd, 0f, GlobalFunctions.FindGoodLocationStrategies.All, FindGoodLocationBooleans.Routable
                    | FindGoodLocationBooleans.AllowOnStreets | FindGoodLocationBooleans.AllowOnSideWalks | FindGoodLocationBooleans.AllowOffLot)) return false;
                UfoPut(jig, pos, fwd);
                return true;
            }
            public bool LotOrig() { return false; }
        }

        public class UfoRoadHook
        {
            public bool RoadHook()
            {
                CarUFO.AbductSimA i = (CarUFO.AbductSimA)(object)this;
                if (!UfoNoMailbox(i) || !ShortcutOn("ufoabductlot")) return RoadOrig();
                SocialJigTwoPerson jig = (SocialJigTwoPerson)sUfoJig.GetValue(i);
                Vector3 pos = Vector3.Zero;
                Quaternion turn = Quaternion.Identity;
                if (!World.FindPlaceOnRoad(jig.Proxy, UfoSpot(i.SimToAbduct), 0u, ref pos, ref turn)) return false;
                UfoPut(jig, pos, turn.ToMatrix().at.V3);
                return true;
            }
            public bool RoadOrig() { return false; }
        }

        // ---- ufocrowdonce ----
        static UFOInvasionSituation sUfoFor;           // the invasion the list belongs to (saving is off during one)
        static readonly List<Sim> sUfoSent = new List<Sim>();

        static bool UfoOrdered(Sim s)
        {
            if (!IsPlayerSim(s)) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous) return true;
            return false;
        }

        static bool UfoLooks(Sim s) { return s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteractionOfType(sUfoLook); }

        // Would EA send this Sim, and should it not?
        static bool UfoSkip(UFOInvasionSituation inv, Sim s)
        {
            try
            {
                List<Sim> there = (List<Sim>)sUfoCrowd.GetValue(inv);
                if (there.Count >= CarUFO.kInvadeLotMaxNumSims || s == sUfoInvader.GetValue(inv) || s.IsPerformingAService || s.SimDescription.ToddlerOrBelow || s.SimDescription.IsImaginaryFriend) return false;
                if (sUfoFor != inv) { sUfoFor = inv; sUfoSent.Clear(); }
                int coming = 0;
                foreach (Sim o in sUfoSent) if (!there.Contains(o) && UfoLooks(o)) coming++;
                return UfoLeaveAlone(UfoOrdered(s), there.Contains(s), UfoLooks(s), IsPlayerSim(s), sUfoSent.Contains(s), there.Count, coming, CarUFO.kInvadeLotMaxNumSims);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUfoCrowd + 2]++; return false; }
        }

        public class UfoPreHook
        {
            public void EnterHook(Sim s, ReactionBroadcaster rb)
            {
                UFOInvasionSituation inv = ((ChildSituation<UFOInvasionSituation>)(object)this).Parent;
                if (UfoSkip(inv, s) && UfoAct("ufocrowdonce", kUfoCrowd)) return;
                EnterOrig(s, rb);
                if (sUfoFor == inv && UfoLooks(s) && !sUfoSent.Contains(s)) sUfoSent.Add(s);
            }
            public void EnterOrig(Sim s, ReactionBroadcaster rb) { }
        }

        public class UfoWarHook
        {
            public void EnterHook(Sim s, ReactionBroadcaster rb)
            {
                if (UfoOrdered(s) && s.LotCurrent == rb.BroadcastingObject.LotCurrent && UfoAct("ufocrowdonce", kUfoCrowd)) return;
                EnterOrig(s, rb);
            }
            public void EnterOrig(Sim s, ReactionBroadcaster rb) { }
        }

        // ---- ufoupgradeflags ----
        public class UfoUpgradeHook
        {
            public void FadeHook(Sim actor)
            {
                FadeOrig(actor);
                if (actor != null && !actor.HasBeenDestroyed && actor.GetHiddenFlags() != HiddenFlags.Nothing && UfoAct("ufoupgradeflags", kUfoFlags)) actor.SetHiddenFlags(HiddenFlags.Nothing);
            }
            public void FadeOrig(Sim actor) { }
        }
    }
}
