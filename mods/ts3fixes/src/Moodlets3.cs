using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Moodlets, part 3 (docs/12247). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   mosquitocount     [115110-115112] ON  mosquito bites are counted per Sim, not for the whole town
    //   kelpplague        [115113-115115] ON  Good Mermadic Kelp cures Sick and Tired in place of turning it into the plague
    //   plaguehoneychili  [115116-115118] ON  honey and spice cure the plague in either order
    //   plagueonecure     [115119-115121] OFF honey or spice alone cures the plague, as the moodlet's text says
    public static partial class Fixes
    {
        const int kMl3Bite = 115110, kMl3Kelp = 115113, kMl3Both = 115116, kMl3One = 115119;
        const BindingFlags kMl3All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // The bites of one moodlet. The moodlet is held weakly: a new one (also after a load) starts at 1, as EA's counter does.
        sealed class Ml3Bites { public WeakReference Moodlet; public int Count; }
        static readonly Dictionary<ulong, Ml3Bites> sMl3Bites = new Dictionary<ulong, Ml3Bites>();  // by Sim; never saved
        static FieldInfo sMl3Times, sMl3Limit;

        static void ApplyMoodlets3()
        {
            Type[] add = new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) };
            if (ShortcutOn("mosquitocount"))
            {
                sMl3Times = typeof(BuffMosquitoBite).GetField("mTimesBitten", kMl3All);
                sMl3Limit = typeof(BuffMosquitoBite).GetField("kBiteGravityThreshold", kMl3All);
                if (sMl3Times == null || sMl3Limit == null) AppliedLog().Add("mosquitocount: not found: mTimesBitten or kBiteGravityThreshold");
                else if (Patch(typeof(BuffMosquitoBite), "OnReAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(BuffInstance), typeof(BuffNames), typeof(Origin), typeof(bool) }, typeof(Ml3BiteHook), "BiteHook", "BiteOrig"))
                    World.OnWorldQuitEventHandler += delegate { sMl3Bites.Clear(); };
            }
            if (ShortcutOn("kelpplague"))
                Patch(typeof(BuffManager), "RemoveNegativeBuffs", new Type[] { typeof(bool) }, typeof(Ml3NegativeHook), "RemoveHook", "RemoveOrig");
            // simler90's core changes both OnAddition methods of the spicy moodlets (which animation plays for a seated Sim);
            // the hooks run whichever body is there and only add the test after it.
            if (ShortcutOn("plaguehoneychili") || ShortcutOn("plagueonecure"))
            {
                Patch(typeof(BuffSpicy), "OnAddition", add, typeof(Ml3SpicyHook), "AddHook", "AddOrig");
                Patch(typeof(BuffTooSpicy), "OnAddition", add, typeof(Ml3TooSpicyHook), "AddHook", "AddOrig");
            }
            if (ShortcutOn("plagueonecure"))
                Patch(typeof(BuffLifeIsSweet), "OnAddition", add, typeof(Ml3HoneyHook), "AddHook", "AddOrig");
        }

        // EA's rule: does the next bite make the moodlet worse? (also used by the check)
        internal static bool Ml3Worse(int timesBitten, int limit) { return timesBitten + 1 > limit; }

        static bool Ml3Try(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void Ml3Done(bool good, int would) { PatchCounters()[good ? would + 1 : would + 2]++; }

        // ---- mosquitocount -----------------------------------------------------------------------------------------------

        public class Ml3BiteHook
        {
            public bool BiteHook(BuffManager bm, BuffInstance existingBuff, BuffInstance newBuff, BuffNames guid, Origin origin, bool timeoutPaused)
            {
                // EA never raises the worst moodlet, so its bites need no count.
                if (guid == BuffNames.MosquitoBiteHigh || bm.Actor == null || bm.Actor.SimDescription == null)
                    return BiteOrig(bm, existingBuff, newBuff, guid, origin, timeoutPaused);
                ulong sim = bm.Actor.SimDescription.SimDescriptionId;
                int town = (int)sMl3Times.GetValue(this), limit = (int)sMl3Limit.GetValue(null), own = 1;
                Ml3Bites b;
                if (sMl3Bites.TryGetValue(sim, out b) && ReferenceEquals(b.Moodlet.Target, existingBuff)) own = b.Count;
                bool differs = Ml3Worse(own, limit) != Ml3Worse(town, limit), on = !differs || Ml3Try("mosquitocount", kMl3Bite), result;
                if (differs && on) sMl3Times.SetValue(this, own);  // EA's body counts on from the Sim's own number
                try { result = BiteOrig(bm, existingBuff, newBuff, guid, origin, timeoutPaused); }
                finally { if (differs && on) sMl3Times.SetValue(this, town + 1); }  // the town's number goes on as EA has it
                BuffInstance now = bm.GetElement(guid);
                bool worse = result && now == null;
                if (worse) sMl3Bites.Remove(sim);
                else sMl3Bites[sim] = new Ml3Bites { Moodlet = new WeakReference(result ? existingBuff : newBuff), Count = own + 1 };
                if (differs && on) Ml3Done(worse == Ml3Worse(own, limit), kMl3Bite);
                return result;
            }
            public bool BiteOrig(BuffManager bm, BuffInstance existingBuff, BuffInstance newBuff, BuffNames guid, Origin origin, bool timeoutPaused) { return false; }
        }

        // ---- kelpplague --------------------------------------------------------------------------------------------------

        public class Ml3NegativeHook
        {
            public void RemoveHook(bool forceRemove)
            {
                BuffManager bm = (BuffManager)(object)this;
                bool sick = bm.HasElement(BuffNames.SickAndTired) && !bm.HasElement(BuffNames.PestilencePlague);
                RemoveOrig(forceRemove);
                // Bathed in Sunlight calls this too; there EA gives Immunity and no plague is left.
                if (!sick || !bm.HasElement(BuffNames.PestilencePlague) || !Ml3Try("kelpplague", kMl3Kelp)) return;
                bm.RemoveElement(BuffNames.PestilencePlague);  // EA's plague leaves Immunity behind
                Ml3Done(!bm.HasElement(BuffNames.PestilencePlague), kMl3Kelp);
            }
            public void RemoveOrig(bool forceRemove) { }
        }

        // ---- plaguehoneychili, plagueonecure -----------------------------------------------------------------------------

        // A spicy moodlet is being added (EA puts it in the list right after this).
        static void Ml3Spice(BuffManager bm)
        {
            if (bm.HasElement(BuffNames.LifeIsSweet) && (bm.HasElement(BuffNames.SickAndTired) || bm.HasElement(BuffNames.PestilencePlague))
                && Ml3Try("plaguehoneychili", kMl3Both))
            {
                // EA's own order in BuffLifeIsSweet: Sick and Tired may leave the plague for a moment, the second step takes it
                bm.RemoveElement(BuffNames.SickAndTired);
                bm.RemoveElement(BuffNames.PestilencePlague);
                Ml3Done(!bm.HasElement(BuffNames.SickAndTired) && !bm.HasElement(BuffNames.PestilencePlague), kMl3Both);
                return;
            }
            Ml3OneCure(bm);
        }

        // The text names the plague only, so Sick and Tired is left alone.
        static void Ml3OneCure(BuffManager bm)
        {
            if (!bm.HasElement(BuffNames.PestilencePlague) || !Ml3Try("plagueonecure", kMl3One)) return;
            bm.RemoveElement(BuffNames.PestilencePlague);
            Ml3Done(!bm.HasElement(BuffNames.PestilencePlague), kMl3One);
        }

        public class Ml3SpicyHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition) { AddOrig(bm, bi, travelReaddition); Ml3Spice(bm); }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        public class Ml3TooSpicyHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition) { AddOrig(bm, bi, travelReaddition); Ml3Spice(bm); }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        public class Ml3HoneyHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition) { AddOrig(bm, bi, travelReaddition); Ml3OneCure(bm); }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }
    }
}
