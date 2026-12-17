using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // TEST-ONLY forced repro bufffix-force-{off,on} (docs/2041 §1, §2, §4; ts3fixes fulfilledaxis, zeromoodbuffs,
    // cozyfirerestore). buff_mood_probe {sim?}: on the selected Sim (or `sim`), each case adds one moodlet with the exact
    // EA call of its source, reads the instance (axis, value) and the mood bar's share: the change of the sum of
    // MoodManager.mTargetMoodAxis[0..4] (the slots UpdateMoodLerp sums) across the add, measured in the same call, then
    // removes the moodlet again. Cases:
    //   important: AddElement(FeelingImportant, FromBeingTraitAvantGarde) (TraitFunctions, a Fulfilled-axis row);
    //   idea: AddElement(SharedGreatIdea, None) (SocialCallback, Fulfilled axis);
    //   jukebox: AddElement(EnjoyingMusic, FromJukeBox); mp3: AddElement(EnjoyingMusic, FromPortableMP3Player);
    //   petbed: AddElement(Comfy, FromSleepingInPetBed) (PetBed's call);
    //   cozy: the fireplace's AddElement(CozyFire, 10, FromWarmFire, id), then Warm Self's AddElement(Warmed, FromWarmFire),
    //   then RemoveElement(Warmed): Cozy Fire's state and bar share after Warmed ends.
    // A case whose moodlet is not there right after the add (a data delay timer or a refusal) reads "not added".
    // The answer's "line" is the verdict line. Changes only the probed Sim's moodlets, and takes them off again.
    public static partial class Handlers
    {
        static void RegisterBuffMoodProbe()
        {
            Dispatcher.Register("buff_mood_probe", BuffMoodProbe);
        }

        delegate bool BmpAdd();  // the game's mscorlib 2.0 has no Func
        static FieldInfo sBmpTarget;

        static int BmpBar(Sim s)
        {
            if (sBmpTarget == null) sBmpTarget = typeof(MoodManager).GetField("mTargetMoodAxis", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            int[] t = sBmpTarget == null ? null : sBmpTarget.GetValue(s.MoodManager) as int[];
            if (t == null) throw new McpException("MoodManager.mTargetMoodAxis not readable");
            int sum = 0;
            for (int i = 0; i < 5 && i < t.Length; i++) sum += t[i];
            return sum;
        }

        static string BmpCase(Sim s, string name, BuffNames guid, BmpAdd add)
        {
            BuffManager bm = s.BuffManager;
            bm.ForceRemoveBuff(guid);
            int before = BmpBar(s);
            bool ok = add();
            BuffInstance bi = bm.GetElement(guid);
            string r = bi == null
                ? name + " " + guid + " not added (returned " + ok + ")"
                : name + " " + guid + " axis " + bi.mAxisEffected + " value " + bi.mEffectValue + " bar " + (BmpBar(s) - before);
            bm.ForceRemoveBuff(guid);
            return r;
        }

        static string BmpCozy(Sim s)
        {
            BuffManager bm = s.BuffManager;
            ulong id = s.ObjectId.Value;  // a source id for the ref-count list, as the fireplace passes its own
            bm.ForceRemoveBuff(BuffNames.Warmed);
            bm.ForceRemoveBuff(BuffNames.CozyFire);
            bm.RemoveElement(BuffNames.CozyFire);  // clears a ref-count entry left from before
            if (!bm.AddElement(BuffNames.CozyFire, 10, Origin.FromWarmFire, id) || bm.GetElement(BuffNames.CozyFire) == null)
                return "cozy CozyFire not added";
            int before = BmpBar(s);  // Cozy Fire's share is in here
            bm.AddElement(BuffNames.Warmed, Origin.FromWarmFire);
            bool warmed = bm.GetElement(BuffNames.Warmed) != null;
            bool cozyWhileWarm = bm.GetElement(BuffNames.CozyFire) != null;
            bm.RemoveElement(BuffNames.Warmed);
            BuffInstance after = bm.GetElement(BuffNames.CozyFire);
            string r = "cozy warmed " + (warmed ? "yes" : "no") + " cozy-while-warm " + (cozyWhileWarm ? "yes" : "no")
                + " after-warm " + (after == null ? "gone value 0" : "back value " + after.mEffectValue)
                + " bar-vs-before " + (BmpBar(s) - before);
            bm.ForceRemoveBuff(BuffNames.Warmed);
            bm.ForceRemoveBuff(BuffNames.CozyFire);
            bm.RemoveElement(BuffNames.CozyFire);
            return r;
        }

        static object BuffMoodProbe(Args a)
        {
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : PlumbBob.SelectedActor;
            if (s == null || s.BuffManager == null || s.MoodManager == null) throw new McpException("no Sim to probe (no selected Sim)");
            bool hh = s.Household != null && s.Household == Household.ActiveHousehold;
            List<string> parts = new List<string>();
            parts.Add(BmpCase(s, "important", BuffNames.FeelingImportant, delegate { return s.BuffManager.AddElement(BuffNames.FeelingImportant, Origin.FromBeingTraitAvantGarde); }));
            parts.Add(BmpCase(s, "idea", BuffNames.SharedGreatIdea, delegate { return s.BuffManager.AddElement(BuffNames.SharedGreatIdea, Origin.None); }));
            parts.Add(BmpCase(s, "jukebox", BuffNames.EnjoyingMusic, delegate { return s.BuffManager.AddElement(BuffNames.EnjoyingMusic, Origin.FromJukeBox); }));
            parts.Add(BmpCase(s, "mp3", BuffNames.EnjoyingMusic, delegate { return s.BuffManager.AddElement(BuffNames.EnjoyingMusic, Origin.FromPortableMP3Player); }));
            parts.Add(BmpCase(s, "petbed", BuffNames.Comfy, delegate { return s.BuffManager.AddElement(BuffNames.Comfy, Origin.FromSleepingInPetBed); }));
            parts.Add(BmpCozy(s));
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = s.FullName;
            r["household"] = hh;
            r["line"] = "buff_mood_probe: " + s.FullName + " (" + (hh ? "household" : "npc") + "): " + string.Join("; ", parts.ToArray());
            return r;
        }
    }
}
