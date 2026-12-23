using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.MarineLife;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Diving, caves, sharks and the Kraken (docs/8301). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   surfacefallback     [70030-70032] a diver always finds a way up; a dive that cannot begin says so
    //   cavetunnelblocked   [70033-70035] "the tunnel is blocked" is not followed by a trip that never happened
    //   krakencooldownlate  [70036-70038] "Release the Kraken" has its cooldown also when the boat had to be moved first
    //   sharkcallbackleak   [70039-70041] a shark whose attack route failed no longer listens to every route plan of the game
    public static partial class Fixes
    {
        const int kDvfUp = 70030, kDvfCave = 70033, kDvfKraken = 70036, kDvfShark = 70039;
        const BindingFlags kDvfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). DvfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool DvfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void DvfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool DvfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sDvfExplore = typeof(UnderwaterCave).GetNestedType("Explore", kDvfAll);
        static readonly FieldInfo sDvfTo = sDvfExplore != null ? sDvfExplore.GetField("mDestinationToWarpTo", kDvfAll) : null, sDvfSlot = sDvfExplore != null ? sDvfExplore.GetField("mTargetDestinationSlot", kDvfAll) : null,
            sDvfWaiting = typeof(UnderwaterCave).GetField("mActorsReferencingMe", kDvfAll);
        static readonly Type sDvfRelease = typeof(Boat).GetNestedType("RewardReleaseTheKraken", kDvfAll), sDvfHelper = typeof(KrakenManager).GetNestedType("KrakenHelper", kDvfAll);
        static readonly MethodInfo sDvfCool = sDvfRelease != null ? sDvfRelease.GetMethod("PlaceInteractionOnCooldown", kDvfAll) : null;
        static readonly FieldInfo sDvfParams = sDvfHelper != null ? sDvfHelper.GetField("mParameters", kDvfAll) : null, sDvfKrakenObj = sDvfHelper != null ? sDvfHelper.GetField("mKraken", kDvfAll) : null;

        static void ApplyDiveFixes()
        {
            if (ShortcutOn("surfacefallback"))
                Patch(typeof(GlobalFunctions), "FindGoodLocationNearbyOnLevel", new Type[] { typeof(IGameObject), typeof(int), typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType(), typeof(FindGoodLocationBooleans) }, typeof(DvfUpHook), "FindHook", "FindOrig");
            if (ShortcutOn("cavetunnelblocked") && DvfHave("cavetunnelblocked", sDvfTo, "UnderwaterCave+Explore.mDestinationToWarpTo") && DvfHave("cavetunnelblocked", sDvfSlot, "UnderwaterCave+Explore.mTargetDestinationSlot") && DvfHave("cavetunnelblocked", sDvfWaiting, "UnderwaterCave.mActorsReferencingMe"))
                Patch(sDvfExplore, "AttemptToWarpDestinations", Type.EmptyTypes, typeof(DvfCaveHook), "WarpHook", "WarpOrig");
            if (ShortcutOn("krakencooldownlate") && DvfHave("krakencooldownlate", sDvfCool, "Boat+RewardReleaseTheKraken.PlaceInteractionOnCooldown") && DvfHave("krakencooldownlate", sDvfParams, "KrakenManager+KrakenHelper.mParameters") && DvfHave("krakencooldownlate", sDvfKrakenObj, "KrakenManager+KrakenHelper.mKraken"))
            {
                Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sDvfReleased.Clear(); };  // releases of the game played before
                Patch(sDvfRelease, "Run", Type.EmptyTypes, typeof(DvfReleaseHook), "RunHook", "RunOrig");
                Patch(sDvfHelper, "DoKrakenAttack", new Type[] { typeof(Sim), typeof(float) }, typeof(DvfHelperHook), "DoHook", "DoOrig");
                Patch(sDvfHelper, "AttackFailed", new Type[] { typeof(Sim), typeof(float) }, typeof(DvfHelperHook), "FailHook", "FailOrig");
            }
            if (ShortcutOn("sharkcallbackleak"))
                Patch(typeof(Shark.SharkStateAttack), "Run", Type.EmptyTypes, typeof(DvfSharkHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Which level is the surface: a dive lot has the sea floor as level 0, open sea has only the surface.
        internal static int DvfSurface(bool diveLot) { return diveLot ? 1 : 0; }

        // What to do when no spot was found: 1 = the diver goes up where he is, 2 = the player's Sim shows that the dive failed, 0 = nothing.
        internal static int DvfNoSpot(bool diving, int level, int surface, bool wantsDown, bool selectable) { return diving && level == surface ? 1 : wantsDown && selectable ? 2 : 0; }

        // Is the tunnel's far end to be forgotten? EA answered "no trip" and kept it.
        internal static bool DvfForget(bool went, bool kept) { return !went && kept; }

        // ---- surfacefallback ------------------------------------------------------------------------------------------------

        static bool sDvfNoSpot;
        static void DvfNextSearchFails() { sDvfNoSpot = true; }  // forced repro only: the next search of a Sim counts as a failed one of a diver on his way up

        public class DvfUpHook
        {
            public static bool FindHook(IGameObject obj, int level, ref Vector3 position, ref Vector3 forward, FindGoodLocationBooleans fglBools)
            {
                Sim s = obj as Sim;
                bool forced = s != null && sDvfNoSpot;
                if (forced) sDvfNoSpot = false;
                if (!forced && FindOrig(obj, level, ref position, ref forward, fglBools)) return true;
                try
                {
                    if (s == null || s.HasBeenDestroyed || s.LotCurrent == null) return false;
                    int act = DvfNoSpot(forced || s.Posture is ScubaDiving, level, DvfSurface(s.LotCurrent.IsDivingLot), s.CurrentInteraction is ScubaDive, s.IsSelectable);
                    if (act == 0 || !DvfTry("surfacefallback", kDvfUp)) return false;
                    if (act == 2)
                    {
                        s.PlayRouteFailThoughtBalloon(ThumbnailKey.kInvalidThumbnailKey);  // the order still ends, but not without a sign
                        DvfDone(true, kDvfUp);
                        return false;
                    }
                    Vector3 at = s.Position;
                    at.y = World.GetLevelHeight(at.x, at.z, level);
                    position = at;
                    forward = s.ForwardVector;
                    DvfDone(true, kDvfUp);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvfUp + 2]++; }
                return false;
            }
            public static bool FindOrig(IGameObject obj, int level, ref Vector3 position, ref Vector3 forward, FindGoodLocationBooleans fglBools) { return false; }
        }

        // ---- cavetunnelblocked ------------------------------------------------------------------------------------------------

        public class DvfCaveHook
        {
            public bool WarpHook()
            {
                bool r = WarpOrig();
                try
                {
                    object to = sDvfTo.GetValue(this);
                    if (!DvfForget(r, to != null) || !DvfTry("cavetunnelblocked", kDvfCave)) return r;
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    UnderwaterCave cave = to as UnderwaterCave;
                    if (cave != null)
                    {
                        List<Sim> waiting = (List<Sim>)sDvfWaiting.GetValue(cave);  // EA's Cleanup would do this, but only while the far end is known
                        while (waiting.Remove(a)) { }
                    }
                    sDvfSlot.SetValue(this, Slot.None);
                    sDvfTo.SetValue(this, null);
                    DvfDone(sDvfTo.GetValue(this) == null, kDvfCave);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvfCave + 2]++; }
                return r;
            }
            public bool WarpOrig() { return false; }
        }

        // ---- krakencooldownlate -----------------------------------------------------------------------------------------------

        delegate void DvfVoidFn();
        static readonly Dictionary<ulong, InteractionInstance> sDvfReleased = new Dictionary<ulong, InteractionInstance>();  // boat -> the release whose attack is still to come

        public class DvfReleaseHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Boat b = i.Target as Boat;
                    if (r || b == null || b.Driver == null) return r;
                    foreach (InteractionInstance q in b.Driver.InteractionQueue.InteractionList)
                        if (q is PositionBoatForAttack && q.Target == b) { sDvfReleased[b.ObjectId.Value] = i; break; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvfKraken + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        static InteractionInstance DvfTake(object helper, out bool hit)
        {
            KrakenAttackParams p = (KrakenAttackParams)sDvfParams.GetValue(helper);
            InteractionInstance i = null;
            hit = p != null && p.AttackSucceeded;
            if (p == null || p.TargetBoat == null) return null;
            ulong id = p.TargetBoat.ObjectId.Value;
            if (sDvfReleased.TryGetValue(id, out i)) sDvfReleased.Remove(id);
            return i;
        }

        public class DvfHelperHook
        {
            public void DoHook(Sim s, float x)
            {
                DoOrig(s, x);
                try
                {
                    bool hit;
                    InteractionInstance i = DvfTake(this, out hit);
                    Sim a = i != null ? i.InstanceActor : null;
                    if (!hit || a == null || a.HasBeenDestroyed || a.TraitManager.HasElement(TraitNames.KrakenCooldownHiddenTrait) || !DvfTry("krakencooldownlate", kDvfKraken)) return;
                    ((DvfVoidFn)Bind(typeof(DvfVoidFn), i, sDvfCool))();  // EA's own cooldown
                    DvfDone(a.TraitManager.HasElement(TraitNames.KrakenCooldownHiddenTrait), kDvfKraken);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvfKraken + 2]++; }
            }
            public void DoOrig(Sim s, float x) { }

            public void FailHook(Sim s, float x)
            {
                FailOrig(s, x);
                try
                {
                    bool hit;
                    DvfTake(this, out hit);
                    GameObject k = sDvfKrakenObj.GetValue(this) as GameObject;
                    if (hit || k == null || k.HasBeenDestroyed || k.InWorld || !DvfTry("krakencooldownlate", kDvfKraken)) return;
                    k.Destroy();  // it was never shown and nothing else holds it
                    sDvfKrakenObj.SetValue(this, null);
                    DvfDone(k.HasBeenDestroyed, kDvfKraken);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvfKraken + 2]++; }
            }
            public void FailOrig(Sim s, float x) { }
        }

        // ---- sharkcallbackleak ------------------------------------------------------------------------------------------------

        public class DvfSharkHook
        {
            public void RunHook()
            {
                try { RunOrig(); }
                finally { DvfDeaf(this); }
            }
            public void RunOrig() { }
        }

        static void DvfDeaf(object state)
        {
            try
            {
                if (Route.PostPlanCallback == null) return;
                foreach (Delegate d in Route.PostPlanCallback.GetInvocationList())
                {
                    if (d.Target != state) continue;
                    if (!DvfTry("sharkcallbackleak", kDvfShark)) return;
                    Route.PostPlanCallback = (Route.PostPlanDelegate)Delegate.Remove(Route.PostPlanCallback, d);
                    DvfDone(true, kDvfShark);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDvfShark + 2]++; }
        }
    }
}
