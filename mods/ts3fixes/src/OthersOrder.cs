using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // One Sim's order does not break off what another Sim is doing at the same object (docs/12401). All ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   telescopequeued  [111010-111012] another Sim's cancelled order no longer stops the search or the star gazing of the Sim at the telescope
    //   photoboothstay   [111013-111015] a cancelled WooHoo order no longer sends the Sims in the photo booth away
    //   dominoqueued     [111016-111018] the order of a Sim who is not in the domino game no longer ends the game
    //   portaluselist    [111019-111021] a traveller takes only himself off the use list of the portal he arrives at
    //   pethouseline     [111022-111024] pet WooHoo takes only its own two pets out of the line at the pet house
    //   queuedwork       [111025-111027] the rule of telescopequeued for the bowling lane upgrade, putting out a fire pit and the miner
    //
    // EA runs Cleanup for every order that leaves the queue, also for one that never ran, and these Cleanups reset what belongs to
    // the whole object. Same rule as docs/8303, for other classes.
    public static partial class Fixes
    {
        const int kBkoScope = 111010, kBkoBooth = 111013, kBkoDomino = 111016, kBkoPortal = 111019, kBkoLine = 111022, kBkoWork = 111025;
        const BindingFlags kBkoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BkoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BkoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BkoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BkoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type[] sBkoScope = { typeof(Telescope).GetNestedType("LookThroughOrStargaze", kBkoAll), typeof(Telescope).GetNestedType("SearchGalaxyInteraction", kBkoAll) };
        static readonly Type sBkoWoo = typeof(PhotoBooth).GetNestedType("WooHoo", kBkoAll);
        static readonly FieldInfo sBkoHooer = sBkoWoo != null ? sBkoWoo.GetField("WooHooer", kBkoAll) : null;
        static readonly Type[] sBkoDomino = { typeof(DominoTable.PlayDominoes) };
        static readonly Type sBkoBeam = typeof(AncientPortal).GetNestedType("CatchABeam", kBkoAll);
        static readonly FieldInfo sBkoGoal = sBkoBeam != null ? sBkoBeam.GetField("mTargetPortal", kBkoAll) : null;
        static readonly Type sBkoPets = typeof(PetHouse).GetNestedType("WoohooPetHouse", kBkoAll), sBkoRecord = typeof(SimQueue).GetNestedType("QueueRecord", kBkoAll);
        static readonly FieldInfo sBkoHouse = sBkoPets != null ? sBkoPets.GetField("WoohooHouse", kBkoAll) : null, sBkoLine = typeof(SimQueue).GetField("mQueue", kBkoAll),
            sBkoWaits = sBkoRecord != null ? sBkoRecord.GetField("Sim", kBkoAll) : null;
        static readonly Type sBkoLane = typeof(Telescope).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");  // internal
        static readonly Type[] sBkoCosmic = { sBkoLane != null ? sBkoLane.GetNestedType("UpgradeCosmicBowling", kBkoAll) : null };
        static readonly Type[] sBkoPutOut = { typeof(FirePit).GetNestedType("PutOutFire", kBkoAll) };
        static readonly Type[] sBkoDrill = { typeof(Miner).GetNestedType("Drill", kBkoAll) };

        static void ApplyOthersOrder()
        {
            if (ShortcutOn("telescopequeued"))
            {
                if (BkoHave("telescopequeued", sBkoScope[0], "Telescope+LookThroughOrStargaze")) Patch(sBkoScope[0], "Cleanup", Type.EmptyTypes, typeof(BkoGazeHook), "CleanupHook", "CleanupOrig");
                if (BkoHave("telescopequeued", sBkoScope[1], "Telescope+SearchGalaxyInteraction")) Patch(sBkoScope[1], "Cleanup", Type.EmptyTypes, typeof(BkoSearchHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("photoboothstay"))
            {
                if (BkoHave("photoboothstay", sBkoHooer, "PhotoBooth+WooHoo.WooHooer")) Patch(sBkoWoo, "Cleanup", Type.EmptyTypes, typeof(BkoBoothHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("dominoqueued"))
            {
                Patch(typeof(DominoTable.PlayDominoes), "Cleanup", Type.EmptyTypes, typeof(BkoDominoHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("portaluselist"))
            {
                if (BkoHave("portaluselist", sBkoGoal, "AncientPortal+CatchABeam.mTargetPortal")) Patch(sBkoBeam, "Cleanup", Type.EmptyTypes, typeof(BkoBeamHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("pethouseline"))
            {
                if (BkoHave("pethouseline", sBkoHouse, "PetHouse+WoohooPetHouse.WoohooHouse") && BkoHave("pethouseline", sBkoLine, "SimQueue.mQueue") && BkoHave("pethouseline", sBkoWaits, "SimQueue+QueueRecord.Sim"))
                    Patch(sBkoPets, "Cleanup", Type.EmptyTypes, typeof(BkoPetsHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("queuedwork"))
            {
                if (BkoHave("queuedwork", sBkoCosmic[0], "BowlingLane+UpgradeCosmicBowling")) Patch(sBkoCosmic[0], "Cleanup", Type.EmptyTypes, typeof(BkoCosmicHook), "CleanupHook", "CleanupOrig");
                if (BkoHave("queuedwork", sBkoPutOut[0], "FirePit+PutOutFire")) Patch(sBkoPutOut[0], "Cleanup", Type.EmptyTypes, typeof(BkoPutOutHook), "CleanupHook", "CleanupOrig");
                if (BkoHave("queuedwork", sBkoDrill[0], "Miner+Drill")) Patch(sBkoDrill[0], "Cleanup", Type.EmptyTypes, typeof(BkoDrillHook), "CleanupHook", "CleanupOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Leave the object alone? This order never got to work and another one of its kind is at work there.
        internal static bool BkoLeave(bool worked, bool otherAtWork) { return !worked && otherAtWork; }

        // Dominoes: is this Sim neither expected nor seated in a game that is on?
        internal static bool BkoNotInGame(bool listed, bool gameOn) { return !listed && gameOn; }

        // Portal: is there anything EA's ending gets wrong? Others on the list, or a trip that was broken off.
        internal static bool BkoOwnEnd(int others, bool broken) { return others > 0 || broken; }

        // Pet house: does this place in the line stay?
        internal static bool BkoKeepsPlace(bool ran, bool ownPet) { return !ran || !ownPet; }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        delegate void BkoVoidFn();

        // Is another order of this family at work on this object? onTheWay: a Sim who still walks there counts too.
        static bool BkoOther(InteractionInstance me, Type[] family, bool onTheWay)
        {
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                InteractionInstance i = s != null && !s.HasBeenDestroyed ? s.CurrentInteraction : null;
                if (i == null || i == me || i.Target != me.Target || i.StandardExitCalled || !(onTheWay || i.StandardEntryCalled)) continue;
                foreach (Type t in family) if (t != null && t.IsInstanceOfType(i)) return true;
            }
            return false;
        }

        // Returns true when the base class has done the cleaning and EA's own body is to be left out.
        static bool BkoSkip(object me, string sw, int would, Type[] family, bool onTheWay)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                if (i.StandardEntryCalled || i.Target == null || !BkoLeave(false, BkoOther(i, family, onTheWay)) || !BkoTry(sw, would)) return false;
                Type hooked = null;
                foreach (Type t in family) if (t != null && t.IsInstanceOfType(me)) hooked = t;
                ((BkoVoidFn)Bind(typeof(BkoVoidFn), me, hooked.BaseType.GetMethod("Cleanup", kBkoAll, null, Type.EmptyTypes, null)))();
                BkoDone(true, would);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[would + 2]++; }
            return false;
        }

        // ---- telescopequeued: EA's Cleanup removes all three alarms of the telescope and its footprint ------------------------

        public class BkoGazeHook
        {
            public void CleanupHook()
            {
                if (!BkoSkip(this, "telescopequeued", kBkoScope, sBkoScope, false)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class BkoSearchHook
        {
            public void CleanupHook()
            {
                if (!BkoSkip(this, "telescopequeued", kBkoScope, sBkoScope, false)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- photoboothstay: Run sets WooHooer in its first lines, so "nobody" there only means that the order never ran -------
        // EA's own body runs, with the name filled in, so that it leaves out RemoveSims alone and gives up the place in the line.

        static bool BkoLend(object me)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                PhotoBooth b = i.Target as PhotoBooth;
                if (b == null || i.InstanceActor == null || sBkoHooer.GetValue(me) != null || b.ActorsUsingMe.Count == 0 || !BkoTry("photoboothstay", kBkoBooth)) return false;
                sBkoHooer.SetValue(me, i.InstanceActor);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBkoBooth + 2]++; }
            return false;
        }

        public class BkoBoothHook
        {
            public void CleanupHook()
            {
                bool lent = BkoLend(this);
                CleanupOrig();
                if (!lent) return;
                BkoDone(sBkoHooer.GetValue(this) != null, kBkoBooth);
                sBkoHooer.SetValue(this, null);
            }
            public void CleanupOrig() { }
        }

        // ---- dominoqueued: who came too late is off the list of players, and his order fails; the others play on ---------------

        static bool BkoOutsider(object me)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                DominoTable t = i.Target as DominoTable;
                if (t == null) return false;
                DominoTable.DominoGameState s = t.GameState;
                return BkoNotInGame(t.FutureDominoPlayersList.Contains(i.InstanceActor) || Array.IndexOf(t.GetCurrentPlayers(), i.InstanceActor) >= 0, s != DominoTable.DominoGameState.None && s != DominoTable.DominoGameState.UserExited);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBkoDomino + 2]++; }
            return false;
        }

        public class BkoDominoHook
        {
            public void CleanupHook()
            {
                if (!BkoOutsider(this) || !BkoSkip(this, "dominoqueued", kBkoDomino, sBkoDomino, false)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- portaluselist: EA empties the use list of the arrival portal at the end of every trip -----------------------------

        static void BkoArrive(object me)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                AncientPortal p = sBkoGoal.GetValue(me) as AncientPortal;
                Sim a = i.InstanceActor;
                if (p == null || a == null) return;
                int others = 0;
                foreach (Sim s in p.ActorsUsingMe) if (s != a) others++;
                bool broken = i.StandardEntryCalled && !i.StandardExitCalled;
                if (!BkoOwnEnd(others, broken) || !BkoTry("portaluselist", kBkoPortal)) return;
                while (p.ActorsUsingMe.Contains(a)) p.RemoveFromUseList(a);
                // Broken off on the way: EA leaves the footprint of the arrival portal on. Not while somebody else is on his way there.
                bool expected = false;
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    InteractionInstance o = s != null && !s.HasBeenDestroyed ? s.CurrentInteraction : null;
                    if (o != null && o != i && sBkoBeam.IsInstanceOfType(o) && sBkoGoal.GetValue(o) == p) expected = true;
                }
                if (broken && !expected) p.DisableFootprint(ResourceUtils.HashString32("ancientPortal_ftp_discouragementShape"));
                sBkoGoal.SetValue(me, null);  // EA's body then leaves the portal alone
                BkoDone(p.ActorsUsingMe.Count == others, kBkoPortal);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBkoPortal + 2]++; }
        }

        public class BkoBeamHook
        {
            public void CleanupHook()
            {
                BkoArrive(this);
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- pethouseline: EA empties the whole line at every end ----------------------------------------------------------------
        // The places of the others are put back in their order. An order that never ran holds no place, so then all of them stay.

        static System.Collections.IList BkoLineOf(object me)
        {
            PetHouse h = sBkoHouse.GetValue(me) as PetHouse;
            return h != null && h.SimLine != null ? sBkoLine.GetValue(h.SimLine) as System.Collections.IList : null;
        }

        static List<object> BkoOthersInLine(object me)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                System.Collections.IList line = BkoLineOf(me);
                if (line == null || line.Count == 0) return null;
                List<object> keep = new List<object>();
                foreach (object r in line)
                {
                    object s = sBkoWaits.GetValue(r);
                    if (s != null && BkoKeepsPlace(i.InteractionStartedAt.Ticks != 0, s == i.InstanceActor || s == i.Target)) keep.Add(r);
                }
                return keep.Count > 0 && BkoTry("pethouseline", kBkoLine) ? keep : null;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBkoLine + 2]++; }
            return null;
        }

        static void BkoLineBack(object me, List<object> keep)
        {
            if (keep == null) return;
            try
            {
                System.Collections.IList line = BkoLineOf(me);
                for (int n = 0; n < keep.Count; n++) if (!line.Contains(keep[n])) line.Insert(Math.Min(n, line.Count), keep[n]);
                BkoDone(line.Count >= keep.Count, kBkoLine);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBkoLine + 2]++; }
        }

        public class BkoPetsHook
        {
            public void CleanupHook()
            {
                List<object> keep = BkoOthersInLine(this);
                CleanupOrig();
                BkoLineBack(this, keep);
            }
            public void CleanupOrig() { }
        }

        // ---- queuedwork: the lane and the fire pit are marked before the walk, so there a Sim who still walks counts as at work ---

        public class BkoCosmicHook
        {
            public void CleanupHook()
            {
                if (!BkoSkip(this, "queuedwork", kBkoWork, sBkoCosmic, true)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class BkoPutOutHook
        {
            public void CleanupHook()
            {
                if (!BkoSkip(this, "queuedwork", kBkoWork, sBkoPutOut, true)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
        public class BkoDrillHook
        {
            public void CleanupHook()
            {
                if (!BkoSkip(this, "queuedwork", kBkoWork, sBkoDrill, false)) CleanupOrig();
            }
            public void CleanupOrig() { }
        }
    }
}
