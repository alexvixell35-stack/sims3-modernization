using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Mourning at a grave while its ghost is out (docs/12220). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   mournghosthome  [112400-112402] ON:  the ghost keeps its household, so it can go back to its grave
    //   ghosthomeback   [112403-112405] OFF: after a load, a ghost that lost its household this way gets it back
    //
    // Urnstone.Mourn.Cleanup takes the dead Sim out of the NPC household, to undo what the hologram of a future stone added. A ghost
    // that haunts is in the same household. Without one, ReturnToGrave.Run ends in an error in its first line.
    public static partial class Fixes
    {
        const int kMghMourn = 112400, kMghBack = 112403;
        const BindingFlags kMghAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MghDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MghTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MghDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MghHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sMghHologram = typeof(Urnstone).GetField("mSimDescId", kMghAll);

        static void ApplyMournGhost()
        {
            // Not behind its switch: MghMend asks for it at each load.
            World.OnWorldLoadFinishedEventHandler -= MghLoaded;
            World.OnWorldLoadFinishedEventHandler += MghLoaded;
            if (!ShortcutOn("mournghosthome")) return;
            Type mourn = typeof(Urnstone).GetNestedType("Mourn", kMghAll);
            if (MghHave("mournghosthome", mourn, "Urnstone.Mourn") && MghHave("mournghosthome", sMghHologram, "Urnstone.mSimDescId"))
                Patch(mourn, "Cleanup", Type.EmptyTypes, typeof(MghMournHook), "CleanupHook", "CleanupOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the dead Sim out as an ordinary ghost? The hologram of a future stone is the one case EA's removal is meant for.
        internal static bool MghKeep(bool hologram, bool ghostOut, bool npcHousehold) { return !hologram && ghostOut && npcHousehold; }

        // A ghost out of his grave has a household in every state but one: a mourner took it away. The playable ghost belongs to a
        // family; the Sim whom the reaper is fetching right now has just been taken out of his.
        internal static bool MghStranded(bool ghostOut, bool playable, bool hasHousehold, bool reaperBusy) { return ghostOut && !playable && !hasHousehold && !reaperBusy; }

        // ---- mournghosthome ----------------------------------------------------------------------------------------------

        static bool MghOut(SimDescription d)
        {
            return d != null && d.IsGhost && d.DeathStyle != SimDescription.DeathType.None && d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed;
        }

        public class MghMournHook
        {
            public void CleanupHook()
            {
                Urnstone stone = null;
                SimDescription dead = null;
                try
                {
                    stone = ((InteractionInstance)(object)this).Target as Urnstone;
                    SimDescription d = stone == null ? null : stone.DeadSimsDescription;
                    if (d != null && MghKeep((ulong)sMghHologram.GetValue(stone) != 0, MghOut(d), d.Household == Household.NpcHousehold) && MghTry("mournghosthome", kMghMourn))
                        dead = d;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMghMourn + 2]++; }
                if (dead == null) { CleanupOrig(); return; }
                // EA's method reads the dead Sim only for the removal; the rest of it runs as usual.
                stone.DeadSimsDescription = null;
                try { CleanupOrig(); }
                finally
                {
                    stone.DeadSimsDescription = dead;
                    MghDone(dead.Household == Household.NpcHousehold, kMghMourn);
                }
            }
            public void CleanupOrig() { }
        }

        // ---- ghosthomeback -----------------------------------------------------------------------------------------------

        static void MghLoaded(object sender, EventArgs e)
        {
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, MghMend, "Ts3Fixes.GhostHomeBack", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMghBack + 2]++; }
        }

        public static void MghMend()
        {
            if (GameStates.IsTravelling) return;
            foreach (Urnstone stone in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                try
                {
                    SimDescription d = stone.DeadSimsDescription;
                    if (d == null || !MghStranded(MghOut(d), d.IsPlayableGhost, d.Household != null, d.CreatedSim != null && ServiceSituation.FindServiceSituationInvolving(d.CreatedSim) != null)) continue;
                    if (Urnstone.FindGhostsGrave(d) != stone || !MghTry("ghosthomeback", kMghBack)) continue;
                    Household.NpcHousehold.Add(d);
                    stone.CreateAlarmReturnToGrave(false);  // the first alarm has rung and rings only once
                    MghDone(d.Household == Household.NpcHousehold, kMghBack);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMghBack + 2]++; }
            }
        }
    }
}
