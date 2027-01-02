using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // "There is no room for that" (docs/11704). One switch, ON by default. [verified, decompiled]. Counters: would / fixed / errors.
    //
    //   nospotword  [104240-104242] when a player's order ends because no place was found, the Sim shows EA's "cannot get there" balloon, once
    //
    // 20 actions that a player orders look for a place for a helper object and end without a word when there is none. The two
    // searches of the game note a failure (whose task, when, for which object). At the end of the action, after its own
    // clean-up, one place looks at the note. Nothing here waits.
    public static partial class Fixes
    {
        const int kNspWord = 104240;
        const BindingFlags kNspAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). NspDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool NspTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void NspDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool NspHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // checked by hand (docs/11704): each of them creates a helper object, looks for a place and returns false without a word
        static readonly string[] kNspOrders = { "Sim+WatchTheStars", "Sim+HorseGraze", "Sim+HorseDig", "Sim+HorseScratchBack", "Sim+DogDig", "Sim+MoonBounce", "Sim+SaluteFlag", "Sim+RobotDance", "Sim+TellGhostStory",
            "Sim+TakeSelfPhotoWithA", "Sim+UseLaptopHere", "SparklerBase+UseSparkler", "PetSurfacePosture+LayDownHere", "OccultPlantSim+PhotosynthesizeInteraction", "OccultWerewolf+PracticeFight", "SketchBook+PracticeSketching",
            "HackySack+PlayHacky", "HackySack+PlayHackyWith", "AcademicBusinessPlanner+UseBusinessPlanner", "Megaphone+RantAbout" };

        static ObjectGuid sNspTask, sNspThing;   // who looked for a place last and found none, and for what
        static long sNspTicks;
        public static Sim sNspTest;              // set by the forced repro only: this Sim finds no place
        public static string sNspSeen;           // for the forced repro: the last of the 20 actions of that Sim that ended after a failed search

        static void ApplyNoSpotWord()
        {
            if (!ShortcutOn("nospotword")) return;
            Patch(typeof(GlobalFunctions), "FindGoodLocationNearby", sFibNearbyArgs, typeof(NspNearHook), "NearHook", "NearOrig");
            Patch(typeof(World), "FindGoodLocation", new Type[] { typeof(ObjectGuid), typeof(World.FindGoodLocationParams), typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType() }, typeof(NspFarHook), "FarHook", "FarOrig");
            Patch(typeof(InteractionQueue), "CleanupInteraction", new Type[] { typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(NspEndHook), "EndHook", "EndOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this one of the 20? The two ball games have a subclass each (soccer), so the bases count too.
        internal static bool NspListed(Type t)
        {
            for (; t != null && t != typeof(InteractionInstance); t = t.BaseType)
                if (t.DeclaringType != null && Array.IndexOf(kNspOrders, t.DeclaringType.Name + "+" + t.Name) >= 0) return true;
            return false;
        }

        // Did the player order it? "Use laptop" that a Sim picks by himself comes without the mark of free will, but with its rank.
        internal static bool NspOrder(bool autonomous, InteractionPriorityLevel level) { return !autonomous && level > InteractionPriorityLevel.Autonomous; }

        // Does the Sim show it? order: the player's order. noted: the last search of this Sim failed just now.
        internal static bool NspSay(bool order, bool succeeded, bool cancelled, bool noted) { return order && !succeeded && !cancelled && noted; }

        // ---- the note ----------------------------------------------------------------------------------------------------

        static void NspNote(bool found, ObjectGuid thing)
        {
            ObjectGuid task = Simulator.CurrentTask;
            if (!found) { sNspTask = task; sNspThing = thing; sNspTicks = SimClock.CurrentTicks; }
            else if (task == sNspTask) sNspTask = ObjectGuid.InvalidObjectGuid;
        }

        static bool NspForced() { return sNspTest != null && Simulator.CurrentTask == sNspTest.ObjectId; }

        public class NspNearHook
        {
            public static bool NearHook(IGameObject obj, ObjectGuid[] objIdsToIgnore, ref Vector3 position, ref Vector3 forward, float offset, GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans fglBools)
            {
                bool r = !NspForced() && NearOrig(obj, objIdsToIgnore, ref position, ref forward, offset, searches, fglBools);
                NspNote(r, obj == null ? ObjectGuid.InvalidObjectGuid : obj.ObjectId);
                return r;
            }
            public static bool NearOrig(IGameObject obj, ObjectGuid[] objIdsToIgnore, ref Vector3 position, ref Vector3 forward, float offset, GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans fglBools) { return false; }
        }

        public class NspFarHook
        {
            public static bool FarHook(ObjectGuid objGuid, World.FindGoodLocationParams fglParams, out Vector3 outPos, out Vector3 outFwd)
            {
                bool r = FarOrig(objGuid, fglParams, out outPos, out outFwd) && !NspForced();
                NspNote(r, objGuid);
                return r;
            }
            public static bool FarOrig(ObjectGuid objGuid, World.FindGoodLocationParams fglParams, out Vector3 outPos, out Vector3 outFwd) { outPos = Vector3.Invalid; outFwd = Vector3.Invalid; return false; }
        }

        // ---- the word ----------------------------------------------------------------------------------------------------

        static void NspEnd(InteractionInstance i, bool succeeded)
        {
            try
            {
                Sim a = i.InstanceActor;
                if (a == null || a.HasBeenDestroyed || !a.IsSelectable) return;
                long age = SimClock.CurrentTicks - sNspTicks;  // below 0: a note from before an earlier save was loaded
                bool noted = a.ObjectId == sNspTask && age >= 0 && SimClock.ConvertFromTicks(age, TimeUnit.Minutes) <= 1f;
                if (noted && a == sNspTest && NspListed(i.GetType())) sNspSeen = i.GetType().Name + ", free will mark " + i.Autonomous + ", rank " + i.GetPriority().Level;
                if (!NspSay(NspOrder(i.Autonomous, i.GetPriority().Level), succeeded, i.Cancelled || a.HasExitReason(ExitReason.CancelExternal), noted) || !NspListed(i.GetType())) return;
                sNspTask = ObjectGuid.InvalidObjectGuid;
                if (!NspTry("nospotword", kNspWord)) return;
                SocialJig jig = GameObject.GetObject(sNspThing) as SocialJig;
                if (jig != null && !jig.HasBeenDestroyed && !jig.InWorld) jig.Destroy();  // "Dig" of a horse forgets its helper; all others have cleaned up by now
                if (a.CheckAndUpdatePlayRouteFailFrequency()) a.PlayRouteFailThoughtBalloon(ThumbnailKey.kInvalidThumbnailKey);  // EA's balloon for "cannot get there"
                PatchCounters()[kNspWord + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNspWord + 2]++; }
        }

        public class NspEndHook
        {
            public void EndHook(InteractionInstance i, bool stopImmediately, bool succeeded)
            {
                EndOrig(i, stopImmediately, succeeded);
                if (sNspTask.IsValid && !stopImmediately) NspEnd(i, succeeded);
            }
            public void EndOrig(InteractionInstance i, bool stopImmediately, bool succeeded) { }
        }
    }
}
