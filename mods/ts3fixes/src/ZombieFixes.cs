using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // zombieflagsync / zombieflagsynchh / zombiestereoleak (tunings kZombieFlagSync, kZombieFlagSyncHh, kZombieStereoLeak,
    // default off; docs/2097). Rules in ZombieFixesCore.cs. [verified, decompiled]
    //  - zombieflagsync: SimDescription.IsZombie is written only by BuffZombie / BuffPermaZombie OnAddition (true) and
    //    OnRemoval (false). The buffs live on the Sim's BuffManager; a destroyed Sim (townie sent home, culled) drops them with
    //    no OnRemoval, so the persisted flag stays true with no buff, no zombie look and no timeout: the Sim is refused
    //    romance, woohoo, Mermadic Kelp and every later full moon for good. Nothing on instantiate checks the flag.
    //    Fix: after OccultManager.SetupForInstantiatedSim (SimDescription.Instantiate only, never the load path), a Sim with
    //    IsZombie and neither buff gets the flag cleared, as the buffs' OnRemoval does. Household, selected and unknown-scope
    //    Sims only with zombieflagsynchh (a save-data change; CLAUDE.md household rule).
    //  - zombiestereoleak: Lot.AddZombieDanceStereo (every 3 sim-minutes on a lot with zombies and no dance stereo) creates
    //    a StereoCheapContemporary out of world; when GlobalFunctions.PlaceObjectOnLot fails EA only calls RemoveFromWorld and
    //    never Destroy, and nothing records it, so one stereo is leaked (and saved) per try. Fix: the stereos that exist after
    //    the call but not before, and are not in the world, an inventory or on a parent, are destroyed.
    // Hooks always install (the off path only counts); the runtime switches decide per call.
    // Counters [10025-10030] (reservation fixes-10025): flags cleared / would (off, or household without the hh switch) /
    //   errors / stereos destroyed / would (off) / errors.
    public static partial class Fixes
    {
        static FieldInfo sZfOwner;

        static void ApplyZombieFixes()
        {
            // Installed whatever the switches say at load (repro-1221): with a switch off the hooks only count the would-fix
            // case (read-only), so the counters show the bug in default play and a runtime switch flip takes effect.
            sZfOwner = typeof(OccultManager).GetField("mOwnerDescription", kInstAll);
            if (sZfOwner == null) AppliedLog().Add("zombieflagsync: OccultManager.mOwnerDescription not found, not patched");
            else Patch(typeof(OccultManager), "SetupForInstantiatedSim", typeof(ZfFlagHook), "SetupHook", "SetupOrig");
            Patch(typeof(Lot), "AddZombieDanceStereo", typeof(ZfStereoHook), "AddHook", "AddOrig");
        }

        public class ZfFlagHook
        {
            public void SetupHook()
            {
                SetupOrig();
                try
                {
                    SimDescription d = sZfOwner.GetValue((object)this) as SimDescription;
                    if (d == null || !d.IsZombie) return;
                    Sim s = d.CreatedSim;
                    if (s == null || s.BuffManager == null) return;
                    int r = ZfCore.Flag(ShortcutOn("zombieflagsync"), ShortcutOn("zombieflagsynchh"), true,
                        s.BuffManager.HasAnyElement(BuffNames.Zombie, BuffNames.PermaZombie), ZfBuffWaits(d), IsPlayerSim(s));
                    if (r == ZfCore.Act) { d.IsZombie = false; PatchCounters()[10025]++; }
                    else if (r == ZfCore.Would) PatchCounters()[10026]++;
                }
                catch (Exception) { PatchCounters()[10027]++; }
            }
            public void SetupOrig() { }  // receives OccultManager.SetupForInstantiatedSim
        }

        static bool ZfBuffWaits(SimDescription d)
        {
            if (d.TravelBuffs == null) return false;
            foreach (BuffInstance b in d.TravelBuffs)
                if (b != null && (b.Guid == BuffNames.Zombie || b.Guid == BuffNames.PermaZombie)) return true;
            return false;
        }

        public class ZfStereoHook
        {
            public void AddHook()
            {
                Dictionary<ObjectGuid, bool> before = null;
                try
                {
                    before = new Dictionary<ObjectGuid, bool>();
                    foreach (Stereo st in Sims3.Gameplay.Queries.GetObjects<Stereo>()) if (st != null) before[st.ObjectId] = true;
                }
                catch (Exception) { before = null; PatchCounters()[10030]++; }
                AddOrig();
                if (before == null) return;
                try
                {
                    bool on = ShortcutOn("zombiestereoleak");
                    foreach (Stereo st in Sims3.Gameplay.Queries.GetObjects<Stereo>())
                    {
                        if (st == null) continue;
                        int r = ZfCore.Stereo(on, !before.ContainsKey(st.ObjectId), st.InWorld, st.InInventory, st.Parent != null, st.HasBeenDestroyed);
                        if (r == ZfCore.Act) { st.Destroy(); PatchCounters()[10028]++; }
                        else if (r == ZfCore.Would) PatchCounters()[10029]++;
                    }
                }
                catch (Exception) { PatchCounters()[10030]++; }
            }
            public void AddOrig() { }  // receives Lot.AddZombieDanceStereo
        }
    }
}
