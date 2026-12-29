using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Academic;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // An object that stays "taken" after its action was broken off (docs/12609). One switch, ON by default (EA bug fix). No tuning change.
    //   markerleft [120936-120938] eight objects have a mark of their own ("being upgraded", "door locked", "being cleaned", "who plays")
    //     that an action sets in Run and takes off at the end of Run. When the Sim is reset in between, Run never gets there, and no
    //     Cleanup does it. The mark is saved, so the object is out of order for good. After the queue has cleaned up an action of
    //     these kinds, the mark is taken off, unless another Sim is at such an action on the same object. Once at every world load the
    //     marks nobody holds are taken off too, for saves that have one already.
    // Checks: MarkerLeftChecks.cs.
    public static partial class Fixes
    {
        const int kMlWould = 120936;
        static readonly FieldInfo sMlSnack = typeof(SnackBowl).GetField("mIsRemoving", kIuAll);
        static readonly FieldInfo sMlSprinkler = typeof(Sprinkler).GetField("IsBeingUpgraded", kIuAll);
        static readonly FieldInfo sMlPlayer = typeof(SkeeBall).GetField("mSimPlayingSkeeBall", kIuAll);
        static readonly FieldInfo sMlJig = typeof(SkeeBall).GetField("mPlayerSpotJig", kIuAll);

        static void ApplyMarkerLeft()
        {
            if (!ShortcutOn("markerleft")) return;
            if (sMlSnack == null || sMlSprinkler == null || sMlPlayer == null || sMlJig == null) { AppliedLog().Add("markerleft: a field was not found, not installed"); return; }
            Patch(typeof(InteractionQueue), "CleanupInteraction", new Type[] { typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(MarkerLeftHook), "CleanHook", "CleanOrig");
            World.OnWorldLoadFinishedEventHandler -= MlWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += MlWorldLoaded;
        }

        // Does an action of this type put the mark on its object?
        internal static bool MlMarks(Type t)
        {
            Type d = t == null ? null : t.DeclaringType;
            if (d == null) return false;
            if (d == typeof(Door)) return t.Name == "ChangeDoorbellSound";
            if (d == typeof(PhotoBooth)) return t.Name == "TakePhoto" || t.Name == "TakePhotoWith" || t.Name == "WooHoo";
            if (d == typeof(SkeeBall)) return t.Name == "PlaySkeeBall";
            if (d == typeof(PicnicBasket)) return t.Name == "CleanUp";
            if (d == typeof(FirePit)) return t.Name == "PutAway";
            if (d == typeof(SnackBowl)) return t.Name == "CleanUp";
            if (d == typeof(Sprinkler)) return t.Name == "UpgradeMakeAutoWater" || t.Name == "Tinker";
            if (d == typeof(Whiteboard)) return t.Name == "GivePresentation";
            return false;
        }

        internal static bool MlMarked(object o)
        {
            if (o is Door) return ((Door)o).IsUpgrading;
            if (o is PhotoBooth) return ((PhotoBooth)o).LockDoor;
            if (o is SkeeBall) return sMlPlayer.GetValue(o) != null;
            if (o is PicnicBasket) return ((PicnicBasket)o).BeingCleaned;
            if (o is FirePit) return ((FirePit)o).BeingCleaned;
            if (o is SnackBowl) return (bool)sMlSnack.GetValue(o);
            if (o is Sprinkler) return (bool)sMlSprinkler.GetValue(o);
            if (o is Whiteboard) return ((Whiteboard)o).PresentationInProgress;
            return false;
        }

        static void MlUnmark(object o)
        {
            if (o is Door) ((Door)o).IsUpgrading = false;
            else if (o is PhotoBooth) ((PhotoBooth)o).LockDoor = false;
            else if (o is SkeeBall)
            {
                if (sMlJig.GetValue(o) != null) ((SkeeBall)o).SimPlayingSkeeBall = null;  // EA's setter also destroys the jig, and throws without one
                else sMlPlayer.SetValue(o, null);
            }
            else if (o is PicnicBasket) ((PicnicBasket)o).BeingCleaned = false;
            else if (o is FirePit) ((FirePit)o).BeingCleaned = false;
            else if (o is SnackBowl) sMlSnack.SetValue(o, false);
            else if (o is Sprinkler) sMlSprinkler.SetValue(o, false);
            else if (o is Whiteboard) ((Whiteboard)o).PresentationInProgress = false;
        }

        // Is a Sim at such an action on this object now?
        static bool MlHeld(IGameObject o, InteractionInstance ended)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    if (i != null && i != ended && i.Target == o && MlMarks(i.GetType())) return true;
                    break;  // only the first one runs
                }
            }
            return false;
        }

        // counts the leftover mark, and takes it off when the switch is on
        static void MlFree(IGameObject o, InteractionInstance ended)
        {
            if (o == null || !MlMarked(o) || MlHeld(o, ended)) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("markerleft")) { c[kMlWould]++; return; }
            MlUnmark(o);
            if (!MlMarked(o)) c[kMlWould + 1]++;
        }

        public class MarkerLeftHook
        {
            public void CleanHook(InteractionInstance i, bool stopImmediately, bool succeeded)
            {
                IGameObject o = null;
                try { if (i != null && i.InteractionObjectPair != null && MlMarks(i.GetType())) o = i.Target; }  // read first: the cleanup may let go of the object
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMlWould + 2]++; }
                CleanOrig(i, stopImmediately, succeeded);
                if (o == null) return;
                try { MlFree(o, i); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMlWould + 2]++; }
            }
            public void CleanOrig(InteractionInstance i, bool stopImmediately, bool succeeded) { }
        }

        // A whiteboard is left out: a lecture puts the same mark on it without an action of a Sim.
        static void MlWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                foreach (Door o in Sims3.Gameplay.Queries.GetObjects<Door>()) MlFree(o, null);
                foreach (PhotoBooth o in Sims3.Gameplay.Queries.GetObjects<PhotoBooth>()) MlFree(o, null);
                foreach (SkeeBall o in Sims3.Gameplay.Queries.GetObjects<SkeeBall>()) MlFree(o, null);
                foreach (PicnicBasket o in Sims3.Gameplay.Queries.GetObjects<PicnicBasket>()) MlFree(o, null);
                foreach (FirePit o in Sims3.Gameplay.Queries.GetObjects<FirePit>()) MlFree(o, null);
                foreach (SnackBowl o in Sims3.Gameplay.Queries.GetObjects<SnackBowl>()) MlFree(o, null);
                foreach (Sprinkler o in Sims3.Gameplay.Queries.GetObjects<Sprinkler>()) MlFree(o, null);
            }
            catch (Exception) { PatchCounters()[kMlWould + 2]++; }
        }
    }
}
