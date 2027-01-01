using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of BookHabits.cs (docs/10103). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BooksputawayCheck(string what) { return BkhCheck("booksputaway", what, kBkhAway); }
        public static object BookreturnCheck(string what) { return BkhCheck("bookreturn", what, kBkhBack); }
        public static object ReadstartedCheck(string what) { return BkhCheck("readstarted", what, kBkhGoOn); }
        public static object ReadwrittenCheck(string what) { return BkhCheck("readwritten", what, kBkhNovel); }

        // would / fixed / errors are three slots in a row
        // A townie with a novel by a Sim in the hand puts it into the pocket with EA's own handler, as at the end of every reading.
        static string BkhKeepCheck()
        {
            Sim s = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (x.IsNPC && x.IsHuman && x.SimDescription.YoungAdultOrAbove && x.Inventory != null && !x.InInventory && x.InWorld && x.SimDescription.CreatedByService == null) { s = x; break; }
            if (s == null) return "no townie in the world; verdict: SETUP";
            WrittenBookData w = new WrittenBookData();
            w.Title = "ts3fixes keep"; w.Author = "ts3fixes"; w.NumPages = 80; w.Genre = BookData.BookGenres.Fiction; w.PercentComplete = 100f; w.Value = 100; w.GeoState = "BookMediumThin";
            w.MaterialState = BookData.WrittenBookMaterials[w.Genre][0];
            Book b = BookWritten.CreateOutOfWorld(new BookWrittenData(w, false));
            if (b == null) return "the game made no novel; verdict: SETUP";
            b.SetPosition(s.Position);
            b.AddToWorld();
            b.ParentToSlot(s, Sim.ContainmentSlots.RightHand);
            if (!object.ReferenceEquals(b.Parent, s)) { b.Destroy(); return "the novel is not in the hand; verdict: SETUP"; }
            b.PutBookInInventoryHandler(null, null);
            bool kept = s.Inventory.Contains(b);
            if (kept) s.Inventory.RemoveByForce(b);
            b.Destroy();
            return "a townie's novel is in the pocket after reading " + kept + "; verdict: " + (kept ? "FIXED" : "BROKEN");
        }

        static object BkhCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what == "keep" && sw == "readwritten")
            {
                string line = sw + " keep (switch " + (on ? "on" : "off") + "): " + BkhKeepCheck();
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = BkhLeaves(false, false, true, true) && !BkhLeaves(false, false, false, true) && BkhLeaves(false, false, false, false) && !BkhLeaves(true, false, true, false) && !BkhLeaves(false, true, true, false)
                && BkhGoesBack(true, false, true, false, true, true, false, false, false) && !BkhGoesBack(true, true, true, false, true, true, false, false, false) && !BkhGoesBack(true, false, false, true, true, true, false, false, false)
                && !BkhGoesBack(true, false, true, false, true, true, true, false, false) && !BkhGoesBack(true, false, true, false, true, true, false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
