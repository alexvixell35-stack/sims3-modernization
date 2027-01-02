using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two bugs of the game (docs/12771). [verified, decompiled; not yet run in game]
    // roomiestays: the order "accept roommates" is refused in the World Adventures towns only, so a family on a trip to Oasis Landing can take roommates. A roommate is a
    // member of the family who can never be selected. GameStates.ReturnFromVacationWorld lets the roommates go for the university only. From anywhere else they come home
    // with the family, where the roommate list (saved with each town) does not know them: nobody can select them and nobody can dismiss them as
    // roommates, and they take a place in the household. The Move order of another member may still get them out: EA's moving dialog treats them as ordinary members.
    // showname: Journalism.GetLocalizedEventName knows neither the horse race nor the planetarium show nor the bot competition nor the two conventions at the theatre (fortune teller,
    // game developer) and answers "***". Computer.WriteRabbitHoleReview
    // puts that into the menu, once under good and once under bad reviews. The texts the game has for the first three all begin with a verb ("Watch ...", "Attend ...") in a
    // menu that lists "Concert", "Movie", "Restaurant", so the name of the venue stands there, as in the game's own notice about the finished review.
    public static partial class Fixes
    {
        const int kHnmRoomie = 125460, kHnmName = 125470;  // would (off) / done (on) / errors
        const string kHnmStars = "***";  // EA's answer for a show it does not know
        const BindingFlags kHnmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sHnmDef = typeof(Computer.WriteRabbitHoleReview).GetNestedType("Definition", kHnmAll);
        static readonly FieldInfo sHnmText = sHnmDef == null ? null : sHnmDef.GetField("MenuText", kHnmAll);
        static readonly FieldInfo sHnmReview = sHnmDef == null ? null : sHnmDef.GetField("Review", kHnmAll);
        static bool sHnmHold;  // forced check only: the step before the way home runs, the way home itself does not

        static void ApplyHomeAndName()
        {
            // Hooks of several pull requests stack on this method. This one only looks at the roommates, so the order does not matter.
            Patch(typeof(GameStates), "ReturnFromVacationWorld", Type.EmptyTypes, typeof(HnmHomeHook), "ReturnHook", "ReturnOrig");
            if (sHnmText == null || sHnmReview == null) { AppliedLog().Add("showname: the fields of Computer.WriteRabbitHoleReview.Definition not found, not patched"); return; }
            Patch(sHnmDef, "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Computer), typeof(List<InteractionObjectPair>) }, typeof(HnmMenuHook), "MenuHook", "MenuOrig");
        }

        // ---- roomiestays ----

        // The roommates of h by the game's own list. Empty when nobody else is in the family: as in EA then, the family that goes home must not be left without members.
        static List<SimDescription> HnmRoomies(Household h, RoommateManager rm)
        {
            List<SimDescription> found = new List<SimDescription>();
            bool other = false;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                if (d == null) continue;
                if (rm.IsNPCRoommate(d)) found.Add(d); else other = true;
            }
            if (!other) found.Clear();
            return found;
        }

        static void HnmStay()
        {
            try
            {
                if (GameStates.IsGameShuttingDown || GameUtils.GetCurrentWorldType() == WorldType.University) return;  // the university: EA does it itself, later in the same method
                Household h = Household.ActiveHousehold ?? GameStates.sOldActiveHousehold;
                RoommateManager rm = Household.RoommateManager;
                if (h == null || rm == null) return;
                List<SimDescription> roomies = HnmRoomies(h, rm);
                if (roomies.Count == 0) return;
                if (!ShortcutOn("roomiestays")) { PatchCounters()[kHnmRoomie] += roomies.Count; return; }
                // StopAcceptingRoommates(true) would do both, but its loop never ends when the list holds a Sim who is gone.
                rm.StopAcceptingRoommates(false);
                foreach (SimDescription d in roomies) HnmStay(rm, d);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHnmRoomie + 2]++; }  // the way home goes on as in EA
        }

        // EA's two steps for each roommate (RoommateManager.KickExistingRoommates): off the list, out of the family into a household of the town, and on the way.
        static void HnmStay(RoommateManager rm, SimDescription d)
        {
            try
            {
                if (!rm.KickRoommate(d)) { PatchCounters()[kHnmRoomie + 2]++; return; }
                PatchCounters()[kHnmRoomie + 1]++;
                if (d.CreatedSim != null) Sim.MakeSimGoHome(d.CreatedSim, false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHnmRoomie + 2]++; }
        }

        public static class HnmHomeHook
        {
            public static void ReturnHook()
            {
                HnmStay();
                if (!sHnmHold) ReturnOrig();
            }
            public static void ReturnOrig() { } // receives GameStates.ReturnFromVacationWorld
        }

        // ---- showname ----

        // The entries EA has just added, from "first" on. Only an entry with the three stars is touched.
        static void HnmNames(List<InteractionObjectPair> results, int first)
        {
            try
            {
                if (results == null) return;
                for (int i = first; i < results.Count; i++)
                {
                    object def = results[i] == null ? null : results[i].InteractionDefinition;
                    if (def == null || def.GetType() != sHnmDef || (string)sHnmText.GetValue(def) != kHnmStars) continue;
                    if (!ShortcutOn("showname")) { PatchCounters()[kHnmName]++; continue; }
                    Journalism.ReviewedRabbitHole review = (Journalism.ReviewedRabbitHole)sHnmReview.GetValue(def);
                    string name = review == null || review.EventLocation == null ? null : review.EventLocation.CatalogName;
                    if (string.IsNullOrEmpty(name)) continue;  // no venue any more: as in EA
                    sHnmText.SetValue(def, name);
                    PatchCounters()[kHnmName + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHnmName + 2]++; }
        }

        public class HnmMenuHook
        {
            protected void MenuHook(InteractionObjectPair iop, Sim actor, Computer target, List<InteractionObjectPair> results)
            {
                int first = results == null ? 0 : results.Count;
                MenuOrig(iop, actor, target, results);
                HnmNames(results, first);
            }
            protected void MenuOrig(InteractionObjectPair iop, Sim actor, Computer target, List<InteractionObjectPair> results) { } // receives Computer.WriteRabbitHoleReview.Definition.AddInteractions
        }
    }
}
