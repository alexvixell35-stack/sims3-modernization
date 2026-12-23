using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Pair actions and conventions (docs/6902). Three switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    // Counters are would / fixed / errors.
    //
    //   pairjigspot      [58060-58062] Golden Touch and four more pair actions look for a place that fits both Sims
    //   bonechatend      [58063-58065] the chat with Bonehilda ends when she does not come
    //   conventionflag   [58066-58068] a convention cut off by a reset no longer excuses missed work for good
    public static partial class Fixes
    {
        const int kSprSpot = 58060, kSprChat = 58063, kSprConvention = 58066;
        const BindingFlags kSprAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] kSprNames = { "MidasTouchSim", "Tutoring", "AdjustTraitChips", "GiveAwaySimoleons", "RobotScan" };  // nested in Sim; the last one takes side A
        static readonly Type[] sSprTypes = SprTypes();
        static readonly FieldInfo sSprBone = typeof(BonehildaCoffin.ChatWithBonehilda).GetField("mBonehildaInstance", kSprAll);
        static readonly FieldInfo sSprDef = typeof(BonehildaCoffin.ChatWithBonehilda).GetField("Singleton", kSprAll);

        static Type[] SprTypes()
        {
            Type[] t = new Type[kSprNames.Length];
            for (int i = 0; i < t.Length; i++) t[i] = typeof(Sim).GetNestedType(kSprNames[i], kSprAll);
            return t;
        }

        static string SprMissing()
        {
            for (int i = 0; i < sSprTypes.Length; i++) if (sSprTypes[i] == null) return "Sim+" + kSprNames[i];
            return null;
        }

        static bool SprOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplySnPairs()
        {
            if (ShortcutOn("pairjigspot"))
            {
                string missing = SprMissing();
                if (missing != null) AppliedLog().Add("pairjigspot: not found: " + missing);
                else
                {
                    Patch(typeof(SocialJigTwoPerson), "RouteToJigB", new Type[] { typeof(Sim), typeof(ObjectGuid), typeof(Vector3) }, typeof(SprJigHook), "JigBHook", "JigBOrig");
                    Patch(typeof(SocialJigTwoPerson), "PlanRouteToJigA", new Type[] { typeof(Route), typeof(Sim), typeof(ObjectGuid), typeof(Vector3) }, typeof(SprJigHook), "JigAHook", "JigAOrig");
                }
            }
            if (ShortcutOn("bonechatend"))
            {
                if (sSprBone == null || sSprDef == null) AppliedLog().Add("bonechatend: not found: ChatWithBonehilda members");
                else Patch(typeof(BonehildaCoffin.ChatWithBonehilda), "Run", Type.EmptyTypes, typeof(SprChatHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("conventionflag"))
            {
                Patch(typeof(FortuneTellerCareer), "IsMissingWork", Type.EmptyTypes, typeof(SprPsychicHook), "MissingHook", "MissingOrig");
                Patch(typeof(GameDeveloperCareer), "IsMissingWork", Type.EmptyTypes, typeof(SprGameHook), "MissingHook", "MissingOrig");
            }
        }

        // ---- pure rules (also used by the check) ---------------------------------------------------------------------

        // Is the better place far enough from EA's to matter? Under 5 cm it is EA's place.
        internal static bool SprMoved(float distanceSquared) { return distanceSquared > 0.0025f; }

        // EA's search tries other headings at the same place first: then the pair fits there only turned. The dot product of both headings.
        internal static bool SprTurned(float dot) { return dot < 0.99f; }

        // Is the "hosting a convention" flag left over from a convention that is no longer running?
        internal static bool SprStale(bool flag, bool hosting) { return flag && !hosting; }

        // Must the player's Sim leave the chat? When Bonehilda's half is gone and she never arrived.
        internal static bool SprNoChat(bool arrived, bool queued) { return !arrived && !queued; }

        // ---- pairjigspot -----------------------------------------------------------------------------------------------

        // EA searched a place for one Sim and put the two-Sim jig there. Called once per action, right before the first Sim walks.
        static void SprPlace(SocialJigTwoPerson jig, Sim s, bool sideA)
        {
            try
            {
                InteractionInstance i = s != null ? s.CurrentInteraction : null;
                if (i == null || !jig.InWorld) return;
                Type t = i.GetType();
                int last = sSprTypes.Length - 1, k = Array.IndexOf(sSprTypes, t);
                if (k < 0 || (k == last) != sideA) return;
                Vector3 pos = jig.Position, fwd = jig.ForwardVector;
                bool found = Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(jig, ref pos, ref fwd);
                if (!found || !(SprMoved((pos - jig.Position).LengthSqr()) || SprTurned(fwd * jig.ForwardVector)) || !SprOn("pairjigspot", kSprSpot)) return;  // nothing better: EA's place stays
                jig.SetPosition(pos);
                jig.SetForward(fwd);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSprSpot + 2]++; }
        }

        public class SprJigHook
        {
            public Route JigBHook(Sim actorB, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint)
            {
                SprPlace((SocialJigTwoPerson)(object)this, actorB, false);
                return JigBOrig(actorB, simObjIdToIgnore, routeFromPoint);
            }
            public Route JigBOrig(Sim actorB, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint) { return null; }
            public Route JigAHook(Route r, Sim actorA, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint)
            {
                SprPlace((SocialJigTwoPerson)(object)this, actorA, true);
                return JigAOrig(r, actorA, simObjIdToIgnore, routeFromPoint);
            }
            public Route JigAOrig(Route r, Sim actorA, ObjectGuid simObjIdToIgnore, Vector3 routeFromPoint) { return null; }
        }

        // ---- bonechatend -----------------------------------------------------------------------------------------------

        public class SprChatHook
        {
            public bool RunHook()
            {
                BonehildaCoffin.ChatWithBonehilda i = (BonehildaCoffin.ChatWithBonehilda)(object)this;
                Sim a = i.Actor, bone = i.Target;
                if (a.SimDescription.IsBonehilda) return RunOrig();  // her half
                if (!ShortcutOn("bonechatend"))
                {
                    bool r = RunOrig();
                    BonehildaCoffin.ChatWithBonehilda her = sSprBone.GetValue(i) as BonehildaCoffin.ChatWithBonehilda;
                    if (r && her != null && !her.RouteComplete) PatchCounters()[kSprChat]++;
                    return r;
                }
                // EA's half of the player's Sim; only the test after the wait differs
                SocialJigTwoPerson jig = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
                i.Jig = jig;
                Vector3 pos = bone.Position, fwd = bone.ForwardVector;
                Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(jig, ref pos, ref fwd);
                jig.SetPosition(pos);
                jig.SetForward(fwd);
                jig.SetOpacity(0f, 0f);
                jig.AddToWorld();
                jig.RegisterParticipants(bone, a);
                BonehildaCoffin.ChatWithBonehilda half = ((InteractionDefinition)sSprDef.GetValue(null)).CreateInstance(a, bone, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as BonehildaCoffin.ChatWithBonehilda;
                sSprBone.SetValue(i, half);
                half.LinkedInteractionInstance = i;
                half.Jig = jig;
                bone.InteractionQueue.AddNext(half);
                if (!a.DoRoute(jig.RouteToJigB(a)))
                {
                    a.AddExitReason(ExitReason.RouteFailed);
                    return false;
                }
                i.RouteComplete = true;
                while (!half.RouteComplete && !bone.HasExitReason(ExitReason.RouteFailed) && bone.InteractionQueue.HasInteraction(half) && !a.HasExitReason(ExitReason.UserCanceled)) Simulator.Sleep(0u);
                bool queued = bone.InteractionQueue.HasInteraction(half);
                if (bone.HasExitReason(ExitReason.RouteFailed) || (!queued && a.HasExitReason(ExitReason.UserCanceled))) return false;
                if (SprNoChat(half.RouteComplete, queued))
                {
                    PatchCounters()[kSprChat + 1]++;
                    return false;
                }
                i.StandardEntry();
                i.BeginCommodityUpdates();
                i.EnterStateMachine("BonehildaChat", "Enter", "x");
                i.SetActor("y", bone);
                i.SetParameter("x:Age", a.SimDescription.Age);
                i.AnimateSim("Chat");
                i.AnimateSim("Exit");
                a.AddExitReason(ExitReason.Finished);
                bone.AddExitReason(ExitReason.Finished);
                i.EndCommodityUpdates(true);
                i.StandardExit();
                return true;
            }
            public bool RunOrig() { return false; }
        }

        // ---- conventionflag --------------------------------------------------------------------------------------------

        static bool SprHosting(Sim s, Type convention)
        {
            return s != null && !s.HasBeenDestroyed && ((s.CurrentInteraction != null && s.CurrentInteraction.GetType() == convention) || s.InteractionQueue.HasInteractionOfType(convention));
        }

        public class SprPsychicHook
        {
            public bool MissingHook()
            {
                try
                {
                    FortuneTellerCareer c = (FortuneTellerCareer)(object)this;
                    if (c.IsHostingConvention && SprStale(true, SprHosting(c.OwnerSim, typeof(ShowVenue.HoldPsychicConvention))) && SprOn("conventionflag", kSprConvention)) c.IsHostingConvention = false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSprConvention + 2]++; }
                return MissingOrig();
            }
            public bool MissingOrig() { return false; }
        }

        public class SprGameHook
        {
            public bool MissingHook()
            {
                try
                {
                    GameDeveloperCareer c = (GameDeveloperCareer)(object)this;
                    if (c.IsHostingConvention && SprStale(true, SprHosting(c.OwnerSim, typeof(ShowVenue.HoldGameConvention))) && SprOn("conventionflag", kSprConvention)) c.IsHostingConvention = false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSprConvention + 2]++; }
                return MissingOrig();
            }
            public bool MissingOrig() { return false; }
        }
    }
}
