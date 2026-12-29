using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // saveunlock (docs/12611), ON by default (crash guard). No tuning change.
    // [verified, decompiled] Births, birthdays, the time portal and others block saving with Gameflow.DisableSave(this). Gameflow.IsSaveDisabled
    // drops a lock whose action has ended, but asks instanceActor.InteractionQueue for that. Sim.Dispose sets the queue of a deleted Sim to
    // null while the lock still names the Sim: IsSaveDisabled throws on every call from then on, and the player cannot save.
    // Fix: locks of such a Sim are dropped before EA's method runs. A lock of a Sim who is in the world is not touched.
    // Counters: [120948] would, [120949] locks dropped, [120950] errors. Checks: SaveUnlockChecks.cs.
    public static partial class Fixes
    {
        const int kSuWould = 120948;

        static readonly FieldInfo sSuLocks = typeof(Sims3.Gameplay.Gameflow).GetField("mSaveGameLocks", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplySaveUnlock()
        {
            if (sSuLocks == null) { AppliedLog().Add("saveunlock: a field was not found, not installed"); return; }
            Patch(typeof(Sims3.Gameplay.Gameflow), "IsSaveDisabled", new Type[] { typeof(string).MakeByRefType() }, typeof(SaveUnlockHook), "DisabledHook", "DisabledOrig");
            AppliedLog().Add("saveunlock: Gameflow.IsSaveDisabled hooked (docs/12611)");
        }

        static void SuDrop(Sims3.Gameplay.Gameflow g)
        {
            List<InteractionInstance> locks = g == null ? null : sSuLocks.GetValue(g) as List<InteractionInstance>;
            if (locks == null) return;
            bool on = ShortcutOn("saveunlock");
            for (int i = locks.Count - 1; i >= 0; i--)
            {
                InteractionInstance l = locks[i];
                if (l == null || l.InstanceActor == null || l.InstanceActor.InteractionQueue != null) continue;
                PatchCounters()[kSuWould]++;
                if (!on) continue;
                g.EnableSave(l);
                PatchCounters()[kSuWould + 1]++;
            }
        }

        public class SaveUnlockHook
        {
            public bool DisabledHook(out string tnsKey)
            {
                try { SuDrop(Sims3.Gameplay.Gameflow.Singleton); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSuWould + 2]++; }
                return DisabledOrig(out tnsKey);
            }
            public bool DisabledOrig(out string tnsKey) { tnsKey = null; return false; }
        }
    }
}
