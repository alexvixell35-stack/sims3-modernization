using System;
using System.Collections.Generic;
using System.IO;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness checks of UpgradeStay.cs (docs/12699). Real: EA's objects, its packing and unpacking, its setter, its alarms. Forced: the state of the "old save"
    // objects, the minute the morning alarm rings. No real move, no real save and load. Test game only, never saved.
    // make: the objects. force (upgradestay): everything and the verdict. dawn, look (sprinklerdawn): the alarm is pulled forward, then who is on.
    public static partial class Fixes
    {
        delegate string UpsStep(string what, Lot home);

        static readonly List<GameObject> sUpsMade = new List<GameObject>();
        static TV sUpsTv;                            // a TV as the fault leaves it in a save
        static BrainEnhancingMachineCollege sUpsBem;  // a machine as the fault leaves it in a save
        static Sprinkler sUpdSim, sUpdCopy, sUpdSpell;  // upgraded as by a Sim / the copy of it / by the spell
        static string sUpdText = "";

        static object UpsCheck(string sw, string what, int slot, UpsStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += UpsClean();
                else if (home == null) line += "the selected family has no home lot; verdict: SETUP";
                else line += step(what, home);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string UpsClean()
        {
            int n = 0;
            foreach (GameObject o in sUpsMade) if (o != null && !o.HasBeenDestroyed) { o.Destroy(); n++; }
            sUpsMade.Clear();
            sUpsTv = null; sUpsBem = null; sUpdSim = null; sUpdCopy = null; sUpdSpell = null; sUpdText = "";
            return "objects taken away " + n;
        }

        // EA's own copy of an object as it makes it for a library or a move: new, still without the old one's content.
        static T UpsNew<T>(GameObject like) where T : GameObject
        {
            GameObject g = like.Copy(true) as GameObject;
            if (g != null) sUpsMade.Add(g);
            T t = g as T;
            if (t == null || t.Upgradable == null) throw new InvalidOperationException("the copy of a " + like.GetType().Name + " is " + (g == null ? "nothing" : g.GetType().Name) + " or has no upgrades");
            return t;
        }

        // Packs one object and unpacks it into the other, as GameObject.CloneScriptData does.
        static void UpsTrip(GameObject from, GameObject to)
        {
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            BinaryWriter b = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(b);
            bool packed = from.ExportContent(keys, ids, w);
            w.Close();
            if (!ids.RemapId(from.ObjectId, to.ObjectId)) ids.InvalidateId(from.ObjectId);
            BinaryReader back = new BinaryReader(b.BaseStream);
            back.BaseStream.Position = 0L;
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(back);
            bool unpacked = to.ImportContent(keys, ids, r);
            ids.InvokePostImportCallbacks();
            r.Close();
            if (!packed || !unpacked) throw new InvalidOperationException("packed " + packed + ", unpacked " + unpacked);
            if (from.Upgradable.CurrentUpgrade != to.Upgradable.CurrentUpgrade) throw new InvalidOperationException("the copy has the upgrade " + to.Upgradable.CurrentUpgrade + ", not " + from.Upgradable.CurrentUpgrade);
        }

        static void UpsPlace(GameObject o, Lot lot)
        {
            Vector3 p = lot.GetRandomPosition(false, true, TerrainType.LotTerrain);
            if (p == Vector3.Invalid) throw new InvalidOperationException("no free ground on the home lot");
            o.SetPosition(p);
            o.AddToWorld();
        }

        static int UpsSee(TV t) { return Convert.ToInt32(sUpsNow.GetValue(t)); }
        static int UpsSee(BrainEnhancingMachineCollege m) { return Convert.ToInt32(sUpsLevel.GetValue(m)) + 1; }
        static void UpsPut(BrainEnhancingMachineCollege m, int level) { sUpsLevel.SetValue(m, Enum.ToObject(sUpsLevel.FieldType, level - 1)); }

        static string UpsRun(string what, Lot home)
        {
            int[] c = PatchCounters();
            if (what == "make")
            {
                UpsClean();
                // only a TVCheap (the set-up step buys one near the selected Sim, wherever he is): other kinds have other channel levels, and the config expects 1 of 2
                TVCheap like = null;
                foreach (TVCheap t in Sims3.Gameplay.Queries.GetObjects<TVCheap>()) if (like == null && !t.HasAllChannels && t.Upgradable != null && !t.Upgradable.HasUpgrade) like = t;
                if (like == null) return "no TVCheap without an upgrade in the town; verdict: SETUP";
                if (!GameUtils.IsInstalled(ProductVersion.EP9)) return "University is not installed; verdict: SETUP";
                sUpsTv = UpsNew<TV>(like);
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BrainEnhancingMachineCollege", ProductVersion.EP9) as GameObject;
                if (g != null) sUpsMade.Add(g);
                sUpsBem = g as BrainEnhancingMachineCollege;
                if (sUpsBem == null || sUpsBem.Upgradable == null) return "the game made no college brain machine but " + (g == null ? "nothing" : g.GetType().Name) + "; verdict: SETUP";
                object first = sUpsNow.GetValue(sUpsTv);
                sUpsTv.Upgradable.CurrentUpgrade = Upgrade.BoostedChannelsOnTV;
                sUpsNow.SetValue(sUpsTv, first);
                sUpsBem.Upgradable.CurrentUpgrade = Upgrade.BrainEnhancementLevel3;
                UpsPut(sUpsBem, 1);
                UpsPlace(sUpsTv, home);
                UpsPlace(sUpsBem, home);
                return "ready True, " + sUpsTv.GetType().Name + " with channels " + UpsSee(sUpsTv) + ", machine with level " + UpsSee(sUpsBem);
            }
            if (sUpsTv == null || sUpsBem == null || sUpsTv.HasBeenDestroyed || sUpsBem.HasBeenDestroyed) return "nothing made; verdict: SETUP";
            for (int i = 0; i < 3; i++) c[kUps + i] = 0;
            // upgraded as by a Sim: EA's setter and what the action does after it
            TV tSim = UpsNew<TV>(sUpsTv), tCopy = UpsNew<TV>(sUpsTv), tSpell = UpsNew<TV>(sUpsTv), tPlain = UpsNew<TV>(sUpsTv);
            int low = UpsSee(tSim), top = Convert.ToInt32(sUpsTop.GetValue(tSim));
            tSim.Upgradable.CurrentUpgrade = Upgrade.BoostedChannelsOnTV;
            sUpsNow.SetValue(tSim, sUpsTop.GetValue(tSim));
            UpsTrip(tSim, tCopy);
            tSpell.Upgradable.CurrentUpgrade = Upgrade.BoostedChannelsOnTV;
            tPlain.Upgradable.CurrentUpgrade = Upgrade.Unbreakable;
            BrainEnhancingMachineCollege m2 = UpsNew<BrainEnhancingMachineCollege>(sUpsBem), m3 = UpsNew<BrainEnhancingMachineCollege>(sUpsBem), c2 = UpsNew<BrainEnhancingMachineCollege>(sUpsBem),
                c3 = UpsNew<BrainEnhancingMachineCollege>(sUpsBem), mSpell = UpsNew<BrainEnhancingMachineCollege>(sUpsBem);
            m2.Upgradable.CurrentUpgrade = Upgrade.BrainEnhancementLevel2; UpsPut(m2, 2);
            m3.Upgradable.CurrentUpgrade = Upgrade.BrainEnhancementLevel3; UpsPut(m3, 3);
            UpsTrip(m2, c2);
            UpsTrip(m3, c3);
            mSpell.Upgradable.CurrentUpgrade = Upgrade.BrainEnhancementLevel3;
            m3.Upgradable.CurrentUpgrade = Upgrade.BrainEnhancementLevel2;  // the spell for a lower level on a machine a Sim brought to 3
            int tvWas = UpsSee(sUpsTv), bemWas = UpsSee(sUpsBem);
            UpsLoaded(null, EventArgs.Empty);
            string said = "TV channels (" + low + ", all " + top + "): copy " + UpsSee(tCopy) + ", spell " + UpsSee(tSpell) + ", old save " + UpsSee(sUpsTv) + ", another upgrade " + UpsSee(tPlain)
                + "; brain machine: copy of 2 is " + UpsSee(c2) + ", copy of 3 is " + UpsSee(c3) + ", spell for 3 " + UpsSee(mSpell) + ", old save with 3 " + UpsSee(sUpsBem) + ", a 3 keeps " + UpsSee(m3);
            if (low >= top || tvWas != low || bemWas != 1) return said + "; the premise failed: old save TV was " + tvWas + ", machine was " + bemWas + "; verdict: SETUP";
            bool kept = UpsSee(tPlain) == low && UpsSee(m3) == 3;
            bool allLow = UpsSee(tCopy) == low && UpsSee(tSpell) == low && UpsSee(sUpsTv) == low && UpsSee(c2) == 1 && UpsSee(c3) == 1 && UpsSee(mSpell) == 1 && UpsSee(sUpsBem) == 1;
            bool right = tCopy.HasAllChannels && tSpell.HasAllChannels && sUpsTv.HasAllChannels && UpsSee(c2) == 2 && UpsSee(c3) == 3 && UpsSee(mSpell) == 3 && UpsSee(sUpsBem) == 3;
            return said + "; verdict: " + (kept && right ? "FIXED" : kept && allLow ? "BROKEN" : "WRONG");
        }

        static AlarmHandle UpdAlarm(Sprinkler s) { return (AlarmHandle)sUpdOn.GetValue(s); }

        // The hour of the day at which it turns on by itself, or "none".
        static string UpdHour(Sprinkler s)
        {
            if (UpdAlarm(s) == AlarmHandle.kInvalidHandle) return "none";
            return ((SimClock.HoursPassedOfDay + s.GetTimeLeft(UpdAlarm(s), TimeUnit.Hours)) % 24f).ToString("F1");
        }

        static string UpdRun(string what, Lot home)
        {
            int[] c = PatchCounters();
            if (what == "make")
            {
                UpsClean();
                for (int i = 0; i < 3; i++) c[kUpd + i] = 0;
                if (SeasonsManager.Enabled && SeasonsManager.CurrentSnowLevel != SnowLevel.None) return "snow lies, EA's sprinklers stay off; verdict: SETUP";
                Vector3 p = home.GetRandomPosition(false, true, TerrainType.LotTerrain);
                if (p == Vector3.Invalid) return "no free ground on the home lot; verdict: SETUP";
                sUpdSim = BswSprinkler(p, 0);
                if (sUpdSim == null || sUpdSim.Upgradable == null) return "no sprinkler in the catalogue; verdict: SETUP";
                sUpsMade.Add(sUpdSim);
                // as EA's action does it: the setter, then the alarms. The second call must leave the first alarm in place.
                sUpdSim.Upgradable.CurrentUpgrade = Upgrade.AutoWater;
                sUpdSim.SetUpAutoSprinklerAlarms();
                AlarmHandle h = UpdAlarm(sUpdSim);
                sUpdSim.SetUpAutoSprinklerAlarms();
                sUpdCopy = UpsNew<Sprinkler>(sUpdSim);
                UpsTrip(sUpdSim, sUpdCopy);
                UpsPlace(sUpdCopy, home);
                sUpdSpell = UpsNew<Sprinkler>(sUpdSim);
                UpsPlace(sUpdSpell, home);
                sUpdSpell.Upgradable.CurrentUpgrade = Upgrade.AutoWater;
                return "ready True, one alarm after two calls " + (h == UpdAlarm(sUpdSim));
            }
            if (sUpdSim == null || sUpdSim.HasBeenDestroyed || sUpdCopy.HasBeenDestroyed || sUpdSpell.HasBeenDestroyed) return "nothing made; verdict: SETUP";
            if (what == "dawn")
            {
                sUpdText = "turns on by itself at: upgraded by a Sim " + UpdHour(sUpdSim) + ", its copy " + UpdHour(sUpdCopy) + ", by the spell " + UpdHour(sUpdSpell);
                foreach (Sprinkler s in new Sprinkler[] { sUpdSim, sUpdCopy, sUpdSpell }) s.SetNewAlarmTime(UpdAlarm(s), 1f, TimeUnit.Minutes);
                return "asked True, " + sUpdText;
            }
            bool sim = (bool)sSssOn.GetValue(sUpdSim), copy = (bool)sSssOn.GetValue(sUpdCopy), spell = (bool)sSssOn.GetValue(sUpdSpell);
            return sUpdText + "; the alarm rang, is on: " + sim + ", " + copy + ", " + spell + (!sim ? "; the first one is not on (yet), snow " + (SeasonsManager.Enabled ? SeasonsManager.CurrentSnowLevel.ToString() : "never") + "; verdict: SETUP"
                : "; verdict: " + (copy && spell ? "FIXED" : !copy && !spell ? "BROKEN" : "WRONG"));
        }

        public static object UpgradeStayCheck(string what) { return UpsCheck("upgradestay", what, kUps, UpsRun); }
        public static object SprinklerDawnCheck(string what) { return UpsCheck("sprinklerdawn", what, kUpd, UpdRun); }
    }
}
