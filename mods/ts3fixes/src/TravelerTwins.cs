using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // docs/2315 travelertwins: NRaas Traveler leaves for a new town, goes home from a trip and settles the travellers with its own copies of three game methods. Every fix that sits on the game's method is skipped there.
    // Here the copy runs inside the game's method: Traveler's call goes to the game's method with all our hooks on it, and the innermost hook runs Traveler's body instead of EA's.
    //   So a fix on one of these three methods works with Traveler without knowing about it. The innermost hook must be put on before every other one: ApplyTravelerTwins is among the first calls of Fixes.Apply.
    public static partial class Fixes
    {
        static bool sTwnTried, sTwnMove, sTwnReturn, sTwnSettle;   // the last three: this call is Traveler's

        static void ApplyTravelerTwins()
        {
            Patch(typeof(GameStates), "MoveToNewWorld", new Type[] { typeof(string), typeof(List<ulong>), typeof(bool), typeof(bool) }, typeof(TwinMoveInner), "MoveHook", "MoveOrig");
            Patch(typeof(GameStates), "ReturnFromVacationWorld", Type.EmptyTypes, typeof(TwinReturnInner), "ReturnHook", "ReturnOrig");
            Patch(typeof(GameStates), "PostTravelingFixUp", Type.EmptyTypes, typeof(TwinSettleInner), "SettleHook", "SettleOrig");
        }

        static void TravelerTwinsPatch()   // with the other mod methods, once Traveler is there
        {
            if (sTwnTried) return;
            Assembly traveler = GameAssembly("NRaasTraveler");
            Type copies = traveler == null ? null : traveler.GetType("NRaas.TravelerSpace.Helpers.GameStatesEx");
            if (copies == null) return;
            sTwnTried = true;
            Patch(copies, "MoveToNewWorld", new Type[] { typeof(string), typeof(List<ulong>), typeof(bool), typeof(bool) }, typeof(TwinMoveHook), "MoveHook", "MoveOrig");
            Patch(copies, "ReturnFromVacationWorld", Type.EmptyTypes, typeof(TwinReturnHook), "ReturnHook", "ReturnOrig");
            Patch(copies, "PostTravelingFixUp", Type.EmptyTypes, typeof(TwinSettleHook), "SettleHook", "SettleOrig");
        }

        public class TwinMoveInner
        {
            public static void MoveHook(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture)
            {
                if (!sTwnMove) { MoveOrig(newWorldName, travelerIds, wasGameSaved, packFurniture); return; }
                sTwnMove = false;
                TwinMoveHook.MoveOrig(newWorldName, travelerIds, wasGameSaved, packFurniture);
            }

            public static void MoveOrig(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture) { }   // receives EA's body
        }

        public class TwinMoveHook
        {
            public static void MoveHook(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture)
            {
                if (!ShortcutOn("travelertwins")) { MoveOrig(newWorldName, travelerIds, wasGameSaved, packFurniture); return; }
                sTwnMove = true;
                try { GameStates.MoveToNewWorld(newWorldName, travelerIds, wasGameSaved, packFurniture); }
                finally { sTwnMove = false; }
            }

            public static void MoveOrig(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture) { }   // receives Traveler's body
        }

        public class TwinReturnInner
        {
            public static void ReturnHook()
            {
                if (!sTwnReturn) { ReturnOrig(); return; }
                sTwnReturn = false;
                TwinReturnHook.ReturnOrig();
            }

            public static void ReturnOrig() { }   // receives EA's body
        }

        public class TwinReturnHook
        {
            public static void ReturnHook()
            {
                // Traveler calls this every day of a trip that should end, and does nothing while another family is played
                if (!ShortcutOn("travelertwins") || Household.ActiveHousehold == null || GameStates.TravelHousehold != Household.ActiveHousehold) { ReturnOrig(); return; }
                sTwnReturn = true;
                try { GameStates.ReturnFromVacationWorld(); }
                finally { sTwnReturn = false; }
            }

            public static void ReturnOrig() { }   // receives Traveler's body
        }

        public class TwinSettleInner
        {
            public static List<SimDescription> SettleHook()
            {
                if (!sTwnSettle) return SettleOrig();
                sTwnSettle = false;
                return TwinSettleHook.SettleOrig();
            }

            public static List<SimDescription> SettleOrig() { return null; }   // receives EA's body
        }

        public class TwinSettleHook
        {
            public static List<SimDescription> SettleHook()
            {
                if (!ShortcutOn("travelertwins")) return SettleOrig();
                sTwnSettle = true;
                try { return GameStates.PostTravelingFixUp(); }
                finally { sTwnSettle = false; }
            }

            public static List<SimDescription> SettleOrig() { return null; }   // receives Traveler's body
        }
    }
}
