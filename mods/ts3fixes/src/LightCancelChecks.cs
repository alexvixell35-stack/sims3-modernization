using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Lighting;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of LightCancel.cs, GoboRoom.cs and GalleryGo.cs (docs/12670). Real: EA's commands, made and run as the menu makes them, on lamps of the home
    // lot. Forced: the answer of the box (the empty text is what EA's box gives for Cancel; a check may not wait for a window), the traits and the kind of
    // the lot for one call. Each lamp, trait and lot kind is put back at the end of the step. The club lamps and the globe lamp are bought in steps before and stay.
    public static partial class Fixes
    {
        delegate bool LcaBool();
        delegate string LcaForceOf(Sim me);

        static object LcaCheck(string sw, string what, int slot, LcaForceOf force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // Runs EA's command with this definition on the lamp.
        static bool LcaOrder(Sim me, GameObject lamp, InteractionDefinition d)
        {
            InteractionInstance i = d.CreateInstance(lamp, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return ((LcaBool)Bind(typeof(LcaBool), i, i.GetType().GetMethod("Run", kInstAll, null, Type.EmptyTypes, null)))();
        }

        static bool LcaAnswered(Sim me, GameObject lamp, InteractionDefinition d, string answer)
        {
            sLcaAnswer = answer;
            try { return LcaOrder(me, lamp, d); }
            finally { sLcaAnswer = null; }
        }

        static InteractionDefinition LcaDef(Type lamp, string command, params object[] args)
        {
            return (InteractionDefinition)Activator.CreateInstance(lamp.GetNestedType(command, BindingFlags.Public | BindingFlags.NonPublic).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic), args);
        }

        static InteractionDefinition LcaLevel(LightGameObject.LightsToChange which) { return LcaDef(typeof(LightGameObject), "SetIntensity", "", "", "", which, LightGameObject.LightIntensity.CustomIntensity); }

        static string LcaForce(Sim me)
        {
            FieldInfo own = typeof(LightGameObject).GetField("mCustomIntensity", kInstAll);
            List<LightGameObject> lamps = new List<LightGameObject>();
            LightGlobule globe = null;
            GoboLight club = null;
            foreach (LightGameObject l in me.LotHome.GetObjects<LightGameObject>())
            {
                if (l.RoomId >= 0) lamps.Add(l);
                if (l is LightGlobule) globe = (LightGlobule)l;
            }
            foreach (GoboLight g in me.LotHome.GetObjects<GoboLight>()) club = g;
            if (lamps.Count == 0) return "no lamp on the home lot; verdict: SETUP";
            if (globe == null || club == null) return "no globe lamp or no club light on the home lot; verdict: SETUP";
            LightGameObject lamp = lamps[0];
            int broken = 0, ok = 0;
            string line;
            List<float> level = new List<float>(), custom = new List<float>();
            foreach (LightGameObject l in lamps) { level.Add(l.Intensity); custom.Add((float)own.GetValue(l)); }
            try
            {
                foreach (LightGameObject l in lamps) { l.Intensity = 2f; own.SetValue(l, 3f); }
                LcaAnswered(me, lamp, LcaLevel(LightGameObject.LightsToChange.ThisLight), "");
                float one = lamp.Intensity, oneOwn = (float)own.GetValue(lamp);
                lamp.Intensity = 2f;
                own.SetValue(lamp, 3f);
                LcaAnswered(me, lamp, LcaLevel(LightGameObject.LightsToChange.ThisHouse), "");
                float house = lamp.Intensity, houseOwn = (float)own.GetValue(lamp);
                LcaAnswered(me, lamp, LcaLevel(LightGameObject.LightsToChange.ThisLight), "4");
                line = "level 2, own level 3; Cancel for this light: " + one + ", own " + oneOwn + "; for the house: " + house + ", own " + houseOwn + "; answer 4: " + lamp.Intensity;
                if (lamp.Intensity != 4f) return line + "; verdict: WRONG";
                foreach (float f in new float[] { one, house }) if (f == 1f) broken++; else if (f == 2f) ok++; else return line + "; verdict: WRONG";
                foreach (float f in new float[] { oneOwn, houseOwn }) if (f == 1f) broken++; else if (f == 3f) ok++; else return line + "; verdict: WRONG";
            }
            finally
            {
                for (int i = 0; i < lamps.Count; i++)
                {
                    own.SetValue(lamps[i], level[i]);
                    lamps[i].SetLightIntensity(LightGameObject.LightIntensity.CustomIntensity);  // puts the lamp itself back too
                    own.SetValue(lamps[i], custom[i]);
                }
            }

            LightGameObject.LightColor was = lamp.Color, after;
            try
            {
                LightGameObject.SetColorLight(lamp, LightGameObject.LightColor.Red);
                LcaAnswered(me, lamp, LcaDef(typeof(LightGameObject), "SetColor", "", "", "", LightGameObject.LightsToChange.ThisLight, LightGameObject.LightColor.CustomColor), "");
                after = lamp.Color;
            }
            finally { LightGameObject.SetColorLight(lamp, was); }
            line += "; lamp Red, Cancel: " + after;
            if (after == LightGameObject.LightColor.Red) ok++; else broken++;

            LightGameObject.GlobuleColor globeWas = globe.CurrentGlobuleColor;
            bool globeLit = globe.IsLightOn();
            try
            {
                if (globe.GlobuleEffect == null) globe.SwitchLight(true, false);  // a globe that is off takes no colour
                globe.UpdateGlobuleColor(LightGameObject.GlobuleColor.Red);
                if (globe.CurrentGlobuleColor != LightGameObject.GlobuleColor.Red) return line + "; the globe takes no colour; verdict: SETUP";
                LcaAnswered(me, globe, LcaDef(typeof(LightGameObject), "SetGobuleColor", "", new string[0], LightGameObject.GlobuleColor.CustomColor), "");
                line += "; globe Red, Cancel: " + globe.CurrentGlobuleColor;
                if (globe.CurrentGlobuleColor == LightGameObject.GlobuleColor.Red) ok++; else broken++;
            }
            finally
            {
                globe.UpdateGlobuleColor(globeWas);
                if (!globeLit) globe.SwitchLight(false, false);
            }

            LightGameObject.LightColor clubWas = club.Color;
            try
            {
                club.SetColorLight(LightGameObject.LightColor.Red);
                if (club.Color != LightGameObject.LightColor.Red) return line + "; the club light takes no colour; verdict: SETUP";
                LcaAnswered(me, club, LcaDef(typeof(ClubLight), "SetColor", "", "", "", LightGameObject.LightsToChange.ThisLight, LightGameObject.LightColor.CustomColor, false), "");
                line += "; club light Red, Cancel: " + club.Color;
                if (club.Color == LightGameObject.LightColor.Red) ok++; else broken++;
            }
            finally
            {
                club.SetColorLight(LightGameObject.LightColor.White);  // Default alone leaves the last tint on the beam
                club.SetColorLight(clubWas);
            }
            return line + "; verdict: " + (broken == 0 ? "FIXED" : ok == 0 ? "BROKEN" : "WRONG");
        }

        public static object LightCancelCheck(string what) { return LcaCheck("lightcancel", what, kLca, LcaForce); }

        static InteractionDefinition GbrOrder(LightGameObject.LightsToChange which, float delay) { return LcaDef(typeof(GoboLight), "SetDelay", "", "", "", which, delay, false); }

        static string GbrForce(Sim me)
        {
            FieldInfo delay = sGbrOwn, motion = typeof(GoboLight).GetField("mMotionType", kInstAll), alarm = typeof(GoboLight).GetField("mRunMotionHandler", kInstAll), moving = typeof(GoboLight).GetField("mIsMoving", kInstAll);
            List<GoboLight> all = new List<GoboLight>(me.LotHome.GetObjects<GoboLight>());
            if (all.Count < 2) return "club spot lights on the home lot: " + all.Count + ", two are needed; verdict: SETUP";
            GoboLight a = all[0], b = all[1];
            GoboLight[] two = { a, b };
            Vector3 place = b.Position;
            bool moved = false;
            bool[] lit = { a.IsLightOn(), b.IsLightOn() };
            float[] delays = { (float)delay.GetValue(a), (float)delay.GetValue(b) };
            Sims3.SimIFace.Enums.MotionType[] motions = { (Sims3.SimIFace.Enums.MotionType)motion.GetValue(a), (Sims3.SimIFace.Enums.MotionType)motion.GetValue(b) };
            try
            {
                if (b.RoomId != a.RoomId) { moved = true; b.SetPosition(a.Position); }
                if (b.RoomId != a.RoomId) return "the two lamps are in rooms " + a.RoomId + " and " + b.RoomId + "; verdict: SETUP";
                foreach (GoboLight g in two)
                {
                    if (!g.IsLightOn()) g.SwitchLight(true, false);
                    g.SetLightMotion(Sims3.SimIFace.Enums.MotionType.randomize);
                    g.SetLightDelay(0f);
                }
                GreyedOutTooltipCallback tip = null;
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(GbrOrder(LightGameObject.LightsToChange.ThisRoom, 5f), a), me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                InteractionTestResult offered = p.InteractionObjectPair.InteractionDefinition.Test(ref p, ref tip);
                if (offered != InteractionTestResult.Pass) return "the game does not offer the order: " + offered + "; verdict: SETUP";
                LcaOrder(me, a, GbrOrder(LightGameObject.LightsToChange.ThisLight, 3f));
                float a1 = (float)delay.GetValue(a), b1 = (float)delay.GetValue(b);
                LcaOrder(me, a, GbrOrder(LightGameObject.LightsToChange.ThisRoom, 5f));
                float a2 = (float)delay.GetValue(a), b2 = (float)delay.GetValue(b);
                b.SwitchLight(false, false);
                LcaOrder(me, a, GbrOrder(LightGameObject.LightsToChange.ThisRoom, 10f));
                float a3 = (float)delay.GetValue(a), b3 = (float)delay.GetValue(b);
                bool still = !b.IsLightOn() && !(bool)moving.GetValue(b) && (AlarmHandle)alarm.GetValue(b) == AlarmHandle.kInvalidHandle;
                return "two lamps in one room, delays 0 and 0; this light 3: " + a1 + " and " + b1 + "; this room 5: " + a2 + " and " + b2 + "; second lamp off, this room 10: " + a3 + " and " + b3 + ", its motor " + (still ? "at rest" : "started")
                    + "; verdict: " + (a1 != 3f || b1 != 0f || a2 != 5f || a3 != 10f || !still ? "WRONG" : b2 == 0f && b3 == 0f ? "BROKEN" : b2 == 5f && b3 == 10f ? "FIXED" : "WRONG");
            }
            finally
            {
                for (int i = 0; i < 2; i++)
                {
                    two[i].SetLightDelay(delays[i]);
                    two[i].SetLightMotion(motions[i]);
                    two[i].SwitchLight(true, false);
                    if (!lit[i]) two[i].SwitchLight(false, false);  // on first: only a lamp that is on stops its motor when it is turned off
                }
                if (moved) b.SetPosition(place);
            }
        }

        public static object GoboRoomCheck(string what) { return LcaCheck("goboroom", what, kGbr, GbrForce); }

        static bool GgoOffered(Sim me, Type command)
        {
            InteractionDefinition d = (InteractionDefinition)command.GetField("Singleton", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, me), me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback tip = null;
            return d.Test(ref p, ref tip) == InteractionTestResult.Pass;
        }

        static string GgoForce(Sim me)
        {
            FieldInfo kind = typeof(Lot).GetField("mMetaAutonomyType", kInstAll), values = typeof(TraitManager).GetField("mValues", kInstAll);
            Dictionary<ulong, Trait> traits = (Dictionary<ulong, Trait>)values.GetValue(me.TraitManager);
            Lot lot = me.LotCurrent;
            if (lot == null || lot.GetMetaAutonomyType == Lot.MetaAutonomyType.ArtGallery) return "the Sim is on no lot or at a gallery; verdict: SETUP";
            object was = kind.GetValue(lot);
            Trait book = TraitManager.GetTraitFromDictionary(TraitNames.BookWorm), sport = TraitManager.GetTraitFromDictionary(TraitNames.Athletic);
            bool addBook = !traits.ContainsKey((ulong)TraitNames.BookWorm), addSport = !traits.ContainsKey((ulong)TraitNames.Athletic);
            bool noTrait, noTraitGym, home, homeGym, there, thereGym;
            try
            {
                kind.SetValue(lot, Lot.MetaAutonomyType.ArtGallery);
                noTrait = addBook && GgoOffered(me, sGgoLibrary);
                noTraitGym = addSport && GgoOffered(me, sGgoGym);
                kind.SetValue(lot, was);
                if (addBook) traits.Add((ulong)TraitNames.BookWorm, book);
                if (addSport) traits.Add((ulong)TraitNames.Athletic, sport);
                home = GgoOffered(me, sGgoLibrary);
                homeGym = GgoOffered(me, sGgoGym);
                kind.SetValue(lot, Lot.MetaAutonomyType.ArtGallery);
                there = GgoOffered(me, sGgoLibrary);
                thereGym = GgoOffered(me, sGgoGym);
            }
            finally
            {
                kind.SetValue(lot, was);
                if (addBook) traits.Remove((ulong)TraitNames.BookWorm);
                if (addSport) traits.Remove((ulong)TraitNames.Athletic);
            }
            return "Library and Gym offered elsewhere: " + home + ", " + homeGym + "; at a gallery: " + there + ", " + thereGym + "; at a gallery without the traits: " + noTrait + ", " + noTraitGym + "; verdict: "
                + (!home || !homeGym ? "SETUP" : noTrait || noTraitGym || there != thereGym ? "WRONG" : there ? "FIXED" : "BROKEN");
        }

        public static object GalleryGoCheck(string what) { return LcaCheck("gallerygo", what, kGgo, GgoForce); }
    }
}
