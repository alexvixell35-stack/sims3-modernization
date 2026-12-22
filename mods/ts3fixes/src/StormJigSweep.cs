using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // stormjigsweep (docs/8403), ON by default. DELETES SAVED OBJECTS: the invisible objects that the lightning of older meteor
    // storms left in a save (the leak itself is fixed by stormjigleak, docs/8402). No tuning value changes. [verified, decompiled].
    // Counters: [71090] would / [71091] removed / [71092] errors.
    //
    // MeteorShower.MeteorShowerLightningCallback makes a SocialJigOnePerson at Vector3.Empty, in the world, and forgets it. Only
    // three places in EA's code make this object there: this one, and the impacts of MeteorShower and Meteor, which destroy theirs
    // in the same call. Every other jig is made outside the world or at a real place.
    public static partial class Fixes
    {
        const int kSjsJig = 71090;
        const BindingFlags kSjsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SjsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SjsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SjsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SjsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSjsA = typeof(SocialJig).GetField("SimA", kSjsAll), sSjsB = typeof(SocialJig).GetField("SimB", kSjsAll);

        static void ApplyStormJigSweep()
        {
            if (!ShortcutOn("stormjigsweep") || !SjsHave("stormjigsweep", sSjsA, "SocialJig.SimA") || !SjsHave("stormjigsweep", sSjsB, "SocialJig.SimB")) return;
            World.OnWorldLoadFinishedEventHandler -= SjsWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += SjsWorldLoaded;
        }

        static void SjsWorldLoaded(object sender, EventArgs e)
        {
            if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, SjsSweep, "Ts3Fixes.stormjigsweep", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
        }

        // Pure (also used by the check): is this jig certainly a leftover of a bolt?
        internal static bool SjsOrphan(bool sameObject, bool inWorld, bool atOrigin, bool used, bool parented, bool claimed) { return sameObject && inWorld && atOrigin && !used && !parented && !claimed; }

        // Once per load (also from the forced repro). Nothing is touched while a storm or a meteor is on its way.
        public static void SjsSweep()
        {
            try
            {
                if (Sims3.Gameplay.Queries.GetObjects<MeteorShower>().Length > 0 || Sims3.Gameplay.Queries.GetObjects<Meteor>().Length > 0) return;
                ulong name = ResourceUtils.HashString64("SocialJigOnePerson");  // the class serves other jigs too
                List<SocialJigOnePerson> left = new List<SocialJigOnePerson>();
                foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>())
                    if (j != null && !j.HasBeenDestroyed && SjsOrphan(j.GetResourceKey().InstanceId == name, j.InWorld, j.Position == Vector3.Empty, j.InUse, j.Parent != null, j.RouteComplete || sSjsA.GetValue(j) != null || sSjsB.GetValue(j) != null)) left.Add(j);
                if (left.Count == 0 || !SjsTry("stormjigsweep", kSjsJig)) return;
                int n = 0;
                foreach (SocialJigOnePerson j in left) { j.Destroy(); n++; PatchCounters()[kSjsJig + 1]++; }
                DiagLine("stormjigsweep: " + n + " invisible object(s) of old meteor storms removed");
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSjsJig + 2]++; }
        }
    }
}
