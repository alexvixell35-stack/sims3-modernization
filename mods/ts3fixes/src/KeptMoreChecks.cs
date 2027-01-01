using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of KeptMore.cs (docs/12721). Real: one bought music box, keg and jukebox, EA's packing and unpacking of a pocket, its restoring of a Sim's
    // kind, its upgrade setter, break and repair. Forced: no trip, move, spell or load happens; Plumbots and friends are made without a body and thrown away.
    public static partial class Fixes
    {
        delegate string KmStep(string what, Sim me);
        delegate void KmOut(IPropertyStreamWriter w);
        delegate void KmIn(IPropertyStreamReader r);
        delegate bool KmCopyData(IGameObject clone);
        delegate void KmRestore(bool yield);

        static object KmCheck(string sw, string what, int slot, KmStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else
                {
                    if (what == "force") for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string KmVerdict(bool controls, bool good, bool bad) { return "; verdict: " + (!controls ? "WRONG" : good ? "FIXED" : bad ? "BROKEN" : "WRONG"); }

        // As GameObject.CloneScriptData does it.
        static void KmTrip(KmOut pack, KmIn unpack)
        {
            BinaryWriter to = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(to); pack(w); w.Close();
            BinaryReader from = new BinaryReader(to.BaseStream);
            from.BaseStream.Position = 0L;
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(from); unpack(r); r.Close();
        }

        static T KmFirst<T>() where T : class
        {
            // From the home lot, where the step before bought it: one in a venue of the town is switched off by the game itself.
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) return null;
            T[] all = me.LotHome.GetObjects<T>();
            return all == null || all.Length == 0 ? null : all[0];
        }

        // ---- musicboxkept: two pockets of their own. Their owner is the selected Sim, and unpacking or emptying them also clears the list that his
        // inventory panel shows (not his things). That list is put back at the end.

        static string KmBoxStep(string what, Sim me)
        {
            MusicBox real = KmFirst<MusicBox>(), made = null;
            // Build mode has none: they come from the consignment shop (Ambitions).
            if (real == null) real = made = GlobalFunctions.CreateObjectOutOfWorld("musicBoxGirlyBallerina", ProductVersion.EP2) as MusicBox;
            if (real == null) return "no music box could be made; verdict: SETUP";
            FieldInfo shown = typeof(InventoryModel).GetField("mInventoryItemStacks", kInstAll);
            System.Collections.IList panel = shown == null || me.InventoryComp == null ? null : shown.GetValue(me.InventoryComp.InventoryUIModel) as System.Collections.IList;
            if (panel == null) return "the list of the inventory panel was not found; verdict: SETUP";
            object[] own = new object[panel.Count];
            panel.CopyTo(own, 0);
            try { return KmBoxTrip(real, me); }
            finally
            {
                panel.Clear();
                foreach (object stack in own) panel.Add(stack);
                if (made != null && !made.HasBeenDestroyed) made.Destroy();
            }
        }

        static string KmBoxTrip(MusicBox real, Sim me)
        {
            Inventory packed = new Inventory(me), unpacked = new Inventory(me);
            GameObject copy = null;
            try
            {
                MusicBox a = GlobalFunctions.CreateObjectOutOfWorld(real.GetResourceKey()) as MusicBox, b = GlobalFunctions.CreateObjectOutOfWorld(real.GetResourceKey()) as MusicBox;
                if (a == null || b == null) return "the game made no second music box; verdict: SETUP";
                bool first = KmHasFigurine(a), second = KmHasFigurine(b), inPocket = packed.TryToAddTemporary(a);
                int before = packed.AmountIn<MusicBox>();
                ResKeyTable keys = new ResKeyTable();
                ObjectIdTable ids = new ObjectIdTable();
                bool mapped = false, read = false;
                KmTrip(delegate(IPropertyStreamWriter w) { packed.ExportContent(keys, ids, w); }, delegate(IPropertyStreamReader r)
                {
                    mapped = ids.RemapId(a.ObjectId, b.ObjectId);  // the engine gives the new box the packed one's number
                    read = unpacked.ImportContent(keys, ids, r);
                });
                if (!first || !second || !inPocket || before != 1 || !mapped || !read)
                    return "figurine from the start " + first + "/" + second + ", put into the pocket " + inPocket + ", boxes packed " + before + ", number given on " + mapped + ", unpacked " + read + "; verdict: SETUP";
                int after = unpacked.AmountIn<MusicBox>();
                bool whole = after == 1 && KmHasFigurine(b);
                copy = real.Copy() as GameObject;
                bool copied = copy is MusicBox && ((KmCopyData)Bind(typeof(KmCopyData), real, typeof(GameObject).GetMethod("CloneScriptData", kInstAll)))(copy);
                if (after == 0) b.Destroy();
                return "music boxes packed 1, unpacked " + after + ", with its figurine " + whole + "; a copy works " + copied + KmVerdict(true, after == 1 && whole && copied, after == 0 && !copied);
            }
            finally
            {
                if (copy != null) copy.Destroy();
                packed.Dispose();
                unpacked.Dispose();
            }
        }

        public static object MusicBoxKeptCheck(string what) { return KmCheck("musicboxkept", what, kKmBox, KmBoxStep); }

        // ---- botvoice, friendpattern

        // What a move does with the kind of a Sim: it is packed as one number, and live mode restores the rest. False: the packed Sim still had his kind.
        static bool KmMoveKind(SimDescription d, OccultTypes kind)
        {
            OccultManager old = d.OccultManager, now = new OccultManager(d);
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            KmTrip(delegate(IPropertyStreamWriter w) { old.ExportContent(keys, ids, w); }, delegate(IPropertyStreamReader r) { now.ImportContent(keys, ids, r); });
            d.OccultManager = now;
            bool lost = now.HasOccultType(kind) && typeof(OccultManager).GetField("mOccultList", kInstAll).GetValue(now) == null;
            ((KmRestore)Bind(typeof(KmRestore), now, typeof(OccultManager).GetMethod("RestoreOccultsOneShot", kInstAll, null, new Type[] { typeof(bool) }, null)))(false);
            return lost && now.GetOccultType(kind) != null;
        }

        static bool KmRolled(SimDescription d) { return d.VoicePitchModifier >= 1.2f && d.VoicePitchModifier <= 1.6f; }

        static string KmVoiceStep(string what, Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP11)) return "Into the Future is not installed; verdict: SETUP";
            List<SimDescription> made = new List<SimDescription>();
            try
            {
                for (int i = 0; i < 5; i++) made.Add(OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid));
                bool fresh = true, same = true;
                foreach (SimDescription d in made)
                {
                    fresh &= KmRolled(d);
                    same &= d.VoicePitchModifier == made[0].VoicePitchModifier;
                }
                SimDescription bot = made[0], town = made[1];
                bot.VoicePitchModifier = 0.7f; bot.VoiceVariation = VoiceVariationType.C;  // the roll gives 1.2 to 1.6, so 0.70 cannot come from it; the letter C can
                town.VoicePitchModifier = 0.5f; town.VoiceVariation = VoiceVariationType.A;
                bool moved = KmMoveKind(bot, OccultTypes.Robot), came = KmMoveKind(town, OccultTypes.Robot);
                if (!moved || !came) return "the kind was lost and restored " + moved + "/" + came + "; verdict: SETUP";
                bool kept = bot.VoicePitchModifier == 0.7f && bot.VoiceVariation == VoiceVariationType.C;
                return "voice kept " + kept + "; new ones get a voice by chance " + (fresh && !same) + ", one of the town without a voice gets one " + KmRolled(town)
                    + "; pitch 0.70 C is now " + bot.VoicePitchModifier.ToString("0.00") + " " + bot.VoiceVariation + KmVerdict(fresh && !same && KmRolled(town), kept, KmRolled(bot));
            }
            finally { foreach (SimDescription d in made) if (d != null) d.Dispose(); }
        }

        public static object BotVoiceCheck(string what) { return KmCheck("botvoice", what, kKmVoice, KmVoiceStep); }

        static string KmFriendStep(string what, Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP4)) return "Generations is not installed; verdict: SETUP";
            ImaginaryFriendPattern[] want = { ImaginaryFriendPattern.Stars1, ImaginaryFriendPattern.Dots2, ImaginaryFriendPattern.Stripes3 };
            List<SimDescription> made = new List<SimDescription>();
            try
            {
                int kept = 0;
                string now = "";
                bool sameLater = true;
                foreach (ImaginaryFriendPattern p in want)
                {
                    SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (d == null) return "the game made no Sim; verdict: SETUP";
                    made.Add(d);
                    bool added = d.OccultManager.AddOccultType(OccultTypes.ImaginaryFriend, true, false, false, new OccultImaginaryFriend(p));
                    KmTrip(delegate(IPropertyStreamWriter w) { d.ExportSpecialOutfitIndicies(w); }, delegate(IPropertyStreamReader r) { d.ImportSpecialOutfitIndicies(r); });
                    bool costume = KmWears(d, "a", p), moved = KmMoveKind(d, OccultTypes.ImaginaryFriend);
                    if (!added || !costume || !moved) return p + ": made a friend " + added + ", the costume travelled " + costume + ", the kind was lost and restored " + moved + "; verdict: SETUP";
                    OccultImaginaryFriend f = (OccultImaginaryFriend)d.OccultManager.GetOccultType(OccultTypes.ImaginaryFriend);
                    if (f.Pattern == p) kept++;
                    now += (now == "" ? "" : "/") + p + " " + f.Pattern;
                    string name;
                    SimOutfit next = OccultImaginaryFriend.CreateImaginaryFriendUniform(CASAgeGenderFlags.Elder, f.Pattern, out name);  // EA's step of the next birthday
                    sameLater &= next != null && name == "euBodyEP4ImFriend_" + p;
                }
                // a friend moved before the fix: another pattern, the old costume still there
                SimDescription o = made[0];
                OccultImaginaryFriend before = (OccultImaginaryFriend)o.OccultManager.GetOccultType(OccultTypes.ImaginaryFriend);
                sKmPattern.SetValue(before, ImaginaryFriendPattern.Dots4);
                KmFriend(before, o);
                bool healed = before.Pattern == want[0];
                KmFriend(before, o);
                return "all patterns kept " + (kept == 3) + ", next birthday the same costume " + sameLater + ", put right in an old save " + healed + "; was and is: " + now
                    + KmVerdict(true, kept == 3 && sameLater && healed, kept < 3 && !sameLater && !healed);
            }
            finally { foreach (SimDescription d in made) d.Dispose(); }
        }

        public static object FriendPatternCheck(string what) { return KmCheck("friendpattern", what, kKmFriend, KmFriendStep); }

        // ---- kegrefill

        static string KmKegStep(string what, Sim me)
        {
            JuiceKeg k = KmFirst<JuiceKeg>();
            FieldInfo left = typeof(JuiceKeg).GetField("mRemainingServings", kInstAll);
            if (k == null || k.Upgradable == null || left == null) return "no juice keg in the world; verdict: SETUP";
            Upgrade had = k.Upgradable.CurrentUpgrade;
            int servings = k.RemainingServings;
            try
            {
                k.Upgradable.CurrentUpgrade = Upgrade.None;
                left.SetValue(k, 0);
                k.Upgradable.CurrentUpgrade = Upgrade.None;
                bool stays = k.IsEmpty();
                k.Upgradable.CurrentUpgrade = Upgrade.AutoFillKeg;  // as the Upgrade spell and the experiment do it
                bool upgraded = k.Upgradable.AutoFillKeg;
                int magic = k.RemainingServings;
                left.SetValue(k, 0);
                KmLoaded(null, null);
                int old = k.RemainingServings;
                k.Upgradable.CurrentUpgrade = Upgrade.None;
                left.SetValue(k, 1);
                k.Upgradable.CurrentUpgrade = Upgrade.AutoFillKeg;
                bool one = k.RemainingServings == 1;
                if (!upgraded) return "the keg did not take the upgrade; verdict: SETUP";
                int full = JuiceKeg.TotalServings;
                return "an empty keg is full after the upgrade by magic " + (magic == full) + ", a stuck one after a load " + (old == full) + "; empty without it stays empty " + stays + ", one serving left stays one " + one
                    + KmVerdict(stays && one, magic == full && old == full, magic == 0 && old == 0);
            }
            finally
            {
                k.Upgradable.CurrentUpgrade = had;
                left.SetValue(k, servings);
            }
        }

        public static object KegRefillCheck(string what) { return KmCheck("kegrefill", what, kKmKeg, KmKegStep); }

        // ---- jukeboxquiet

        static string sKmFirstPart, sKmAnswer;
        static bool sKmQuiet, sKmBroke, sKmDone;
        static Jukebox sKmBox;

        // In a task of its own: a playing jukebox that breaks waits for its song to stop.
        static void KmPlayingBreaks()
        {
            sKmBox.Repairable.BreakObject(null, true);
            sKmBroke = sKmBox.Repairable.Broken && !sKmBox.IsTurnedOn();
            sKmBox.Repairable.ForceRepaired(null);
            sKmDone = true;
        }

        static string KmJukeStep(string what, Sim me)
        {
            if (what == "look")
            {
                // Asked again and again until there is an answer, and once more after that: the answer is kept until the next "force".
                if (sKmAnswer != null) return sKmAnswer;
                if (sKmFirstPart == null || sKmBox == null || sKmBox.HasBeenDestroyed) return "nothing was set up; verdict: SETUP";
                if (!sKmDone) return "the jukebox that played is not repaired yet; verdict: SETUP";
                if (!sKmBroke) return "the playing jukebox did not break; verdict: SETUP";
                bool again = sKmBox.IsTurnedOn();
                sKmBox.TurnOff(false);
                sKmAnswer = sKmFirstPart + ", one that played goes on " + again + KmVerdict(again, sKmQuiet, !sKmQuiet);
                return sKmAnswer;
            }
            sKmFirstPart = sKmAnswer = null;
            sKmBroke = sKmDone = false;
            sKmBox = KmFirst<Jukebox>();
            if (sKmBox == null || sKmBox.Repairable == null) return "no jukebox in the world; verdict: SETUP";
            if (sKmBox.Repairable.Broken) return "the jukebox is broken already; verdict: SETUP";
            sKmBox.TurnOff(false);
            bool off = !sKmBox.IsTurnedOn();
            sKmBox.Repairable.BreakObject(null, true);
            bool broken = sKmBox.Repairable.Broken;
            sKmBox.Repairable.ForceRepaired(null);
            if (!off || !broken || sKmBox.Repairable.Broken) return "off " + off + ", broke " + broken + ", repaired " + !sKmBox.Repairable.Broken + "; verdict: SETUP";
            sKmQuiet = !sKmBox.IsTurnedOn();
            sKmBox.Repairable.ForceRepaired(null);  // a Plumbot reports the repair twice
            sKmQuiet &= !sKmBox.IsTurnedOn();
            sKmFirstPart = "off when it broke, silent after the repair " + sKmQuiet;
            sKmBox.TurnOn(false);
            if (!sKmBox.IsTurnedOn()) { sKmFirstPart = null; return "the jukebox cannot be switched on; verdict: SETUP"; }
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(KmPlayingBreaks));
            return "ready True";
        }

        public static object JukeboxQuietCheck(string what) { return KmCheck("jukeboxquiet", what, kKmJuke, KmJukeStep); }
    }
}
