using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Insect;

namespace Ts3Fixes
{
    // docs/2071: nanitetrashrare (+ nanitetrashrarehh), default on (EA bug: household Sims too). Rules in NaniteFix1215Core.cs.
    //  FutureTrashPile.CleanWithNanites.Run starts the result as LiteNanite; when RandomChance(kChanceOfBetterNanite) hits, only a
    //  Common or Uncommon terrarium upgrades, a Rare or ExtraordinarilyUnusual one keeps LiteNanite (a downgrade on the "better" roll),
    //  while a miss picks InsectData.GetRandomInsect(rarity, NaniteData) (the same rarity). Run routes (yields), then reads the rarity,
    //  calls Inventory.TryToRemove and rolls, with no yield between TryToRemove and the roll or the pick.
    //  Pre-hook on Run: register the Sim (released in a finally, which also puts the tunable back). Hook on Inventory.TryToRemove(obj):
    //  when the registered Sim's own inventory removes a NaniteTerrarium above Uncommon, kChanceOfBetterNanite is set to 0, so
    //  EA's roll cannot hit and EA takes its own same-rarity branch. Hook on InsectData.GetRandomInsect (that branch's next call)
    //  puts the tunable back. Other Sims' rolls are untouched: nothing yields between the arm and the restore.
    //  Cost when nobody cleans: one list-count check per Inventory.TryToRemove.
    public static partial class Fixes
    {
        static readonly List<Sim> sNn15Claims = new List<Sim>();
        static bool sNn15Armed;
        static float sNn15Orig;
        static int sNn15LogFrom = -1, sNn15LogTo = -1;
        // Counters (PatchCounters, block 24120-24159): [24120] Runs registered, [24121] would (a Rare+ terrarium went to EA's roll:
        // switch off, or hh twin off for a household Sim), [24122] fixed (EA's chance zeroed), [24123] errors.
        const int kNn15Claimed = 24120, kNn15Would = 24121, kNn15Fixed = 24122, kNn15Errors = 24123;

        static bool Nn15On(Sim a)
        {
            if (!ShortcutOn("nanitetrashrare")) return false;
            return ShortcutOn("nanitetrashrarehh") || a == null || !IsPlayerDesc(a.SimDescription);
        }

        static void ApplyNaniteFix1215()
        {
            sNn15LogFrom = AppliedLog().Count;
            Nn15Reset();
            Type run = typeof(FutureTrashPile).GetNestedType("CleanWithNanites", BindingFlags.NonPublic | BindingFlags.Public);
            if (run == null) AppliedLog().Add("nanitetrashrare: FutureTrashPile.CleanWithNanites not found, not patched");
            else
            {
                Patch(run, "Run", Type.EmptyTypes, typeof(Nn15RunHook), "RunHook", "RunOrig");
                Patch(typeof(Inventory), "TryToRemove", new Type[] { typeof(IGameObject) }, typeof(Nn15RemoveHook), "RemoveHook", "RemoveOrig");
                Patch(typeof(InsectData), "GetRandomInsect", new Type[] { typeof(InsectRarity), typeof(Type) }, typeof(Nn15InsectHook), "InsectHook", "InsectOrig");
            }
            sNn15LogTo = AppliedLog().Count;
        }

        // world load: no Run of the old world is still registered, EA's number is back
        static void Nn15Reset()
        {
            sNn15Claims.Clear();
            Nn15Restore();
        }

        static void Nn15Restore()
        {
            if (!sNn15Armed) return;
            sNn15Armed = false;
            FutureTrashPile.kChanceOfBetterNanite = sNn15Orig;
        }

        // CleanWithNanites.Run starts for this Sim: register it (true); Nn15Release ends it. Registered also with the switch off
        // (runtime flip after load), so Nn15Removed can count the would case; the switch is read at the roll.
        static bool Nn15Claim(Sim who)
        {
            if (who == null) return false;
            sNn15Claims.Add(who);
            PatchCounters()[kNn15Claimed]++;
            return true;
        }

        static void Nn15Release(Sim who)
        {
            sNn15Claims.Remove(who);
            Nn15Restore();
        }

        // Inventory.TryToRemove(obj) has run: when it was a registered Sim's inventory and a NaniteTerrarium above Uncommon, zero EA's chance
        static void Nn15Removed(Inventory inv, IGameObject obj)
        {
            try
            {
                NaniteTerrarium t = obj as NaniteTerrarium;
                Sim who = inv.Owner as Sim;
                if (t == null || who == null || t.Data == null || !sNn15Claims.Contains(who)) return;
                InsectRarity r = t.Data.Rarity;
                int rank = r == InsectRarity.Common ? 0 : r == InsectRarity.Uncommon ? 1 : r == InsectRarity.Rare ? 2 : 3;
                if (!NaniteFix1215Core.ZeroChance(rank)) return;
                if (!Nn15On(who)) { PatchCounters()[kNn15Would]++; return; } // EA's roll kept: a hit gives LiteNanite
                if (!sNn15Armed) { sNn15Orig = FutureTrashPile.kChanceOfBetterNanite; sNn15Armed = true; }
                FutureTrashPile.kChanceOfBetterNanite = 0f;
                PatchCounters()[kNn15Fixed]++;
            }
            catch (Exception) { PatchCounters()[kNn15Errors]++; }
        }

        public class Nn15RunHook
        {
            public bool RunHook()
            {
                Sim who = null;
                bool claimed = false;
                try
                {
                    who = ((InteractionInstance)(object)this).InstanceActor as Sim;
                    claimed = Nn15Claim(who);
                }
                catch (Exception) { PatchCounters()[kNn15Errors]++; claimed = false; }
                try { return RunOrig(); }
                finally { if (claimed) Nn15Release(who); }
            }
            public bool RunOrig() { return false; } // receives CleanWithNanites.Run's original body
        }

        public class Nn15RemoveHook
        {
            public bool RemoveHook(IGameObject obj)
            {
                bool r = RemoveOrig(obj);
                if (sNn15Claims.Count != 0) Nn15Removed((Inventory)(object)this, obj);
                return r;
            }
            public bool RemoveOrig(IGameObject obj) { return false; } // receives Inventory.TryToRemove(IGameObject)'s original body
        }

        public static class Nn15InsectHook
        {
            public static InsectType InsectHook(InsectRarity rarity, Type type)
            {
                if (sNn15Armed) Nn15Restore();
                return InsectOrig(rarity, type);
            }
            public static InsectType InsectOrig(InsectRarity rarity, Type type) { return default(InsectType); } // receives InsectData.GetRandomInsect's original body
        }

        static string Nn15Missed()
        {
            if (sNn15LogFrom < 0 || sNn15LogTo < sNn15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sNn15LogFrom; i < sNn15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (3 on a full install), refused ones, how often the fix zeroed EA's chance this session
        // 'result': one line "nanitetrashrare result (switch on|off): would 24121=, fixed 24122=, errors 24123=, claimed 24120="
        //           (also to ts3native.log for the queue's logRequire)
        public static string NaniteFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "nanitetrashrare result (switch " + (ShortcutOn("nanitetrashrare") ? "on" : "off") + "): would 24121=" + c[kNn15Would]
                    + ", fixed 24122=" + c[kNn15Fixed] + ", errors 24123=" + c[kNn15Errors] + ", claimed 24120=" + c[kNn15Claimed];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "nanitefix1215 <status|result>";
            return "nanitefix1215: status hooks=" + (EpSwapCount(typeof(Nn15RunHook)) + EpSwapCount(typeof(Nn15RemoveHook)) + EpSwapCount(typeof(Nn15InsectHook))) + "/3 missed=" + Nn15Missed()
                + " claimed=" + c[kNn15Claimed] + " armings=" + c[kNn15Fixed] + " would=" + c[kNn15Would] + " armed=" + (sNn15Armed ? 1 : 0) + " chance=" + FutureTrashPile.kChanceOfBetterNanite + " claims-open=" + sNn15Claims.Count + " errors=" + c[kNn15Errors]
                + " switches=" + (ShortcutOn("nanitetrashrare") ? "1" : "0") + (ShortcutOn("nanitetrashrarehh") ? "1" : "0");
        }
    }
}
