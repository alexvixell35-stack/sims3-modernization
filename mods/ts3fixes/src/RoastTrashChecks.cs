using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of RoastTrash.cs (docs/12604). A destroyed object is gone only after the step, so the fish has two steps: "order", then "force".
    public static partial class Fixes
    {
        static Fish sRtRoasted, sRtBack;

        public static object RoastFishCheck(string what) { return RtCheck("roastfish", kRtFish, what); }
        public static object TrashTraumaCheck(string what) { return RtCheck("trashtrauma", kRtTrash, what); }

        static object RtCheck(string sw, int slot, string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                Sim a = PlumbBob.SelectedActor, b = null;
                if (a != null) foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman) { b = s; break; }
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (b == null) line += "two Sims needed; verdict: UNKNOWN";
                else if (what == "order") line += RtRoast(b);
                else line += sw == "roastfish" ? RtFishForce(on) : RtTrashForce(b, on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string RtVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        // as EA's Roast.RunInternal does it: out of the inventory, into the world, a filet on the skewer
        static string RtRoast(Sim b)
        {
            FirePit.Roast roast = (FirePit.Roast)Activator.CreateInstance(typeof(FirePit.Roast), true);
            roast.InstanceActor = b;
            roast.Actor = b;
            FirePit.Skewer skewer = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("FirePitSkewer") as FirePit.Skewer;
            if (skewer == null) return "no skewer";
            sRtSkewer.SetValue(roast, skewer);
            sRtRoasted = Fish.MakeFish(FishType.Goldfish, false);
            sRtBack = Fish.MakeFish(FishType.Goldfish, false);
            foreach (Fish f in new Fish[] { sRtRoasted, sRtBack })
            {
                b.Inventory.TryToAdd(f);
                b.Inventory.RemoveByForce(f);
                f.AddToWorld();
                skewer.AddItem(f);
            }
            b.Inventory.TryToAdd(sRtBack);  // a cancelled roast gives the food back
            int filets = skewer.Items.Count;
            try { roast.Cleanup(); } catch (NullReferenceException) { }  // no fire pit behind this one
            return filets + " fish on the skewer, one of them back in the bag " + sRtBack.InInventory;
        }

        static string RtFishForce(bool on)
        {
            if (sRtRoasted == null || sRtBack == null) return "no fish; verdict: UNKNOWN";
            bool eaten = sRtRoasted.HasBeenDestroyed || !Sims3.SimIFace.Objects.IsValid(sRtRoasted.ObjectId), kept = !sRtBack.HasBeenDestroyed && sRtBack.InInventory;
            string line = "the roasted fish is " + (eaten ? "gone" : "still in the world") + ", the one given back is " + (kept ? "in the bag" : "gone");
            if (!sRtBack.HasBeenDestroyed) sRtBack.Destroy();
            if (!eaten) sRtRoasted.Destroy();
            return line + RtVerdict(eaten && kept, !eaten && kept, on);
        }

        static bool RtTrash(Sim b, bool neat)
        {
            TraitManager tm = b.TraitManager;
            TraitNames[] five = { neat ? TraitNames.Neat : TraitNames.Friendly, TraitNames.Artistic, TraitNames.Athletic, TraitNames.BookWorm, TraitNames.Good };
            tm.RemoveAllElements();
            foreach (TraitNames t in five) tm.AddElement(t);
            b.BuffManager.AddElement(BuffNames.TraumatizedByTrash, Origin.None);
            if (!b.BuffManager.HasElement(BuffNames.TraumatizedByTrash) || !tm.HasElement(TraitNames.Neat)) throw new InvalidOperationException("no moodlet or not neat");
            b.BuffManager.RemoveElement(BuffNames.TraumatizedByTrash);
            foreach (TraitNames t in five) if (!tm.HasElement(t)) return false;
            return tm.CountVisibleTraits() == five.Length;
        }

        static string RtTrashForce(Sim b, bool on)
        {
            bool neat = true, other = true;
            for (int i = 0; i < 10; i++) { neat &= RtTrash(b, true); other &= RtTrash(b, false); }
            return "ten times each, a neat Sim " + (neat ? "keeps all five traits" : "loses a trait") + ", another Sim " + (other ? "keeps all five" : "loses a trait") + RtVerdict(neat && other, !neat && other, on);
        }
    }
}
