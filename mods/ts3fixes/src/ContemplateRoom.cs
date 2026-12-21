using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // contemplateroom / contemplateroomhh (tunings kContemplateRoom / kContemplateRoomHh, off by default; docs/2430). EA bug fix.
    //
    // [verified, decompiled ContemplateSomethingAutonomous / Terrain.Contemplate] A Genius Sim's autonomous "Contemplate" is
    // ContemplateSomethingAutonomous; its Run pushes Terrain.Contemplate with the Sim's own position as the destination.
    // Terrain.Contemplate.Run takes the objects within kGeniusTraitContemplateDistance that CanBeRepossessed and are not a Jig,
    // and for a random one plans a 0.3-1 m ring around that destination limited to the OBJECT's room; it tries objects until
    // a route works, else plays Bored and fails. An object in another room (the other side of a wall, indoors while the Sim
    // stands outside) can never give a goal there: each one is a plan that fails with NoDestinationSpecified. The autonomous
    // Test only counts GameObjects near the Sim (the Sim itself, other Sims and jigs included), so with no candidate in the
    // Sim's room it keeps passing and autonomy picks Contemplate again and again (harness logs: up to 28 failed plans in a row
    // for one Sim, 1,144 failed plans in 188 runs).
    // Fix: the autonomous Test also needs at least one of Run's own candidates in the Sim's room. A player order (Terrain
    // Contemplate from the pie menu) is not touched. NPCs with contemplateroom; household and selected Sims also need
    // contemplateroomhh.
    //
    // Counters: [12960] refused (NPC), [12961] refused (household or selected), [12962] would refuse with the switch off,
    // [12963] errors. Check: ContemplateRoomChecks.cs.
    public static partial class Fixes
    {
        const int kCtrNpc = 12960, kCtrHh = 12961, kCtrSeenOff = 12962, kCtrErrors = 12963;
        static readonly Type sCtrDef = CtrDef();

        static Type CtrDef()
        {
            Type t = typeof(Terrain).Assembly.GetType("Sims3.Gameplay.Core.ContemplateSomethingAutonomous");
            return t == null ? null : t.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        }

        static void ApplyContemplateRoom()
        {
            if (sCtrDef == null) { AppliedLog().Add("contemplateroom: not found: ContemplateSomethingAutonomous+Definition"); return; }
            Patch(sCtrDef, "Test", new Type[] { typeof(Sim), typeof(Lot), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(CtrHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): refuse EA's true? Only an autonomous true with no candidate in the Sim's room.
        internal static bool CtrRefuse(bool eaTrue, bool autonomous, int sameRoom, bool on)
        {
            return on && eaTrue && autonomous && sameRoom <= 0;
        }

        // Run's candidates (CanBeRepossessed, not a Jig) within EA's distance that are in the Sim's room; stops at the first.
        static int CtrSameRoom(Sim a)
        {
            int room = a.RoomId;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(a.Position, TraitTuning.GeniusTraitContemplateDistance))
                if (o != null && o.RoomId == room && !(o is Jig) && o.CanBeRepossessed(false)) return 1;
            return 0;
        }

        public class CtrHook
        {
            public bool TestHook(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!r || !isAutonomous || a == null) return r;
                int[] c = PatchCounters();
                try
                {
                    if (CtrSameRoom(a) > 0) return r;
                    bool player = IsPlayerSim(a);
                    bool on = ShortcutOn("contemplateroom") && (!player || ShortcutOn("contemplateroomhh"));
                    if (!CtrRefuse(r, true, 0, on)) { c[kCtrSeenOff]++; return r; }
                    c[player ? kCtrHh : kCtrNpc]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCtrErrors]++; }
                return r;
            }
            public bool TestOrig(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // the original
        }
    }
}
