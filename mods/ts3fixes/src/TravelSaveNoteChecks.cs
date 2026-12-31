using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness check of TravelSaveNote.cs (docs/12658). Real: EA's LoadSaveManager.SaveTravel with our hook, the world-load handler, the function of its alarm
    // and the notice in the game's list. Forced: for each call a stand-in save manager answers the code and the game id, so nothing is written; the next
    // world is played by calling the handler. Not covered: a real trip.
    public static partial class Fixes
    {
        static readonly FieldInfo sTsnManager = typeof(LoadSaveManager).GetField("gLoadSaveManager", BindingFlags.Static | BindingFlags.NonPublic),
            sTsnLists = typeof(NotificationManager).GetField("mNotifications", kInstAll);

        // Our notice in the game's list, or null.
        static StyledNotification TsnFind()
        {
            foreach (IList l in ((IDictionary)sTsnLists.GetValue(NotificationManager.Instance)).Values)
                foreach (object n in l)
                {
                    StyledNotification s = n as StyledNotification;
                    string text = BtnShown(s);
                    if (text != null && text.EndsWith(kTsnText, StringComparison.Ordinal)) return s;
                }
            return null;
        }

        static void TsnClear()
        {
            StyledNotification n;
            for (int i = 0; i < 8 && (n = TsnFind()) != null; i++) NotificationManager.Instance.Remove(n);
        }

        // The game's save manager with a travel save that only answers a code. Everything else goes to the real one.
        sealed class TsnManager : ILoadSaveManager
        {
            internal ILoadSaveManager Real;
            internal uint Code;
            internal ulong Game;
            public uint SaveTravel() { return Code; }
            public ulong GetCurrentGameGuid() { return Game; }
            public event ObjectGroupCreatedHandler ObjectGroupCreated { add { Real.ObjectGroupCreated += value; } remove { Real.ObjectGroupCreated -= value; } }
            public event ObjectGroupDestroyedHandler ObjectGroupDestroyed { add { Real.ObjectGroupDestroyed += value; } remove { Real.ObjectGroupDestroyed -= value; } }
            public event ObjectGroupLoadedHandler ObjectGroupLoaded { add { Real.ObjectGroupLoaded += value; } remove { Real.ObjectGroupLoaded -= value; } }
            public event ObjectGroupSavingHandler ObjectGroupSaving { add { Real.ObjectGroupSaving += value; } remove { Real.ObjectGroupSaving -= value; } }
            public event ObjectGroupsPreLoadHandler ObjectGroupsPreLoad { add { Real.ObjectGroupsPreLoad += value; } remove { Real.ObjectGroupsPreLoad -= value; } }
            public event ObjectGroupsPostLoadHandler ObjectGroupsPostLoad { add { Real.ObjectGroupsPostLoad += value; } remove { Real.ObjectGroupsPostLoad -= value; } }
            public event ObjectStackLoadFailedHandler ObjectStackLoadFailed { add { Real.ObjectStackLoadFailed += value; } remove { Real.ObjectStackLoadFailed -= value; } }
            public LoadSaveFileInfo CreateLoadSaveFileInfo(string strid) { return Real.CreateLoadSaveFileInfo(strid); }
            public uint SaveGame(LoadSaveFileInfo info, bool bIsOnVacation) { return Real.SaveGame(info, bIsOnVacation); }
            public bool SaveWorld() { return Real.SaveWorld(); }
            public void ResetSaveLocation() { Real.ResetSaveLocation(); }
            public LoadSaveFileInfo GetCurrentSaveGameInfo() { return Real.GetCurrentSaveGameInfo(); }
            public string GetLoadSaveFileInfoID(uint h) { return Real.GetLoadSaveFileInfoID(h); }
            public bool ReleaseLoadSaveFileInfoHandle(uint h) { return Real.ReleaseLoadSaveFileInfoHandle(h); }
            public IScriptObjectGroup GetGlobalObjectGroup() { return Real.GetGlobalObjectGroup(); }
            public IScriptObjectGroup GetObjectGroup(ObjectGuid id) { return Real.GetObjectGroup(id); }
            public IPersistClassDB CreatePersistClassDB() { return Real.CreatePersistClassDB(); }
            public bool ChecksumMethodTest(RuntimeMethodHandle handle, out uint checksum) { return Real.ChecksumMethodTest(handle, out checksum); }
            public uint NativeRead(int saveIndex) { return Real.NativeRead(saveIndex); }
            public int NativeWrite(uint handle) { return Real.NativeWrite(handle); }
            public string TestTaskSave(ObjectGuid id) { return Real.TestTaskSave(id); }
            public uint SaveChallengeData(string compiledXMLData, string profileName) { return Real.SaveChallengeData(compiledXMLData, profileName); }
            public string LoadChallengeData(string profileName) { return Real.LoadChallengeData(profileName); }
            public uint SavePassportData(string compiledXMLData, string profileName) { return Real.SavePassportData(compiledXMLData, profileName); }
            public string LoadPassportData(string profileName) { return Real.LoadPassportData(profileName); }
        }

        // EA's LoadSaveManager.SaveTravel in the game with this id; the manager under it answers the code and writes nothing.
        static uint TsnSave(ILoadSaveManager real, uint code, ulong game)
        {
            sTsnManager.SetValue(null, new TsnManager { Real = real, Code = code, Game = game });
            try { return LoadSaveManager.SaveTravel(); }
            finally { sTsnManager.SetValue(null, real); }
        }

        // The step of the next world and, when it set the alarm, the alarm's function at once. Answers the minutes of the alarm, -1 = none.
        static float TsnNextWorld()
        {
            TsnWorldLoaded(null, null);
            if (sTsnAlarm == AlarmHandle.kInvalidHandle) return -1f;
            float wait = AlarmManager.Global.GetTimeLeft(sTsnAlarm, TimeUnit.Minutes);
            AlarmManager.Global.RemoveAlarm(sTsnAlarm);
            sTsnAlarm = AlarmHandle.kInvalidHandle;
            TsnShow();
            return wait;
        }

        static string TsnForce()
        {
            if (sTsnManager == null || sTsnLists == null || sBtnFormat == null || NotificationManager.Instance == null || AlarmManager.Global == null) return "a field or the notice list is missing; verdict: SETUP";
            if (sTsnPending.Count > 0) return "a real notice is waiting; verdict: SETUP";
            if (sCbChecks.Count > 0) return "lots are still loading in; verdict: SETUP";  // the save hook would wait for them
            ILoadSaveManager real = sTsnManager.GetValue(null) as ILoadSaveManager;
            if (real == null) return "no save manager; verdict: SETUP";
            ulong game = LoadSaveManager.GetCurrentGameGuid();
            if (game == 0) return "the game has no id; verdict: SETUP";
            const uint kCode = (uint)LoadSaveManager.eLoadSaveErrorCode.kWorldFileSaveFailure;
            TsnClear();
            try
            {
                // a save that works
                uint good = TsnSave(real, 0, game);
                bool quiet = sTsnPending.Count == 0 && TsnNextWorld() < 0f && TsnFind() == null;
                // one that fails, then the next world of the same game
                uint code = TsnSave(real, kCode, game);
                bool early = TsnFind() != null;
                float wait = TsnNextWorld();
                StyledNotification n = TsnFind();
                string told = n == null ? null : BtnShown(n);
                int left = sTsnPending.Count;
                TsnClear();
                // one that fails in another game, then a world of this one
                uint code2 = TsnSave(real, kCode, game + 1);
                bool other = TsnNextWorld() >= 0f || TsnFind() != null || sTsnPending.Count > 0;
                TsnClear();
                // one that fails on the way to Edit Town, where no minute passes; then a save of the same game is loaded from the menu
                uint code3 = TsnSave(real, kCode, game);
                TsnWorldLoaded(null, null);
                if (sTsnAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sTsnAlarm);
                bool again = TsnNextWorld() >= 0f || TsnFind() != null || sTsnPending.Count > 0;
                bool right = told != null && told.StartsWith(TsnTown() + ": ", StringComparison.Ordinal) && told.IndexOf(code.ToString(), StringComparison.Ordinal) > 0;
                string verdict = good != 0 || code != kCode || code2 != kCode || code3 != kCode ? "SETUP"
                    : !quiet || early || other || again || left != 0 ? "WRONG"
                    : told == null && wait < 0f ? "BROKEN" : right && wait >= 0f && wait <= 1.01f ? "FIXED" : "WRONG";
                return "failed save answers " + code + "; notice after a save that worked: " + !quiet + "; alarm in the next world: " + (wait >= 0f) + "; player told: " + (told != null)
                    + ", with town and code: " + right + ", still waiting: " + left + "; told in another game: " + other + ", after loading a save: " + again
                    + "; verdict: " + verdict + (told == null ? "" : "; text: " + told.Replace("\n", " "));
            }
            finally
            {
                TsnClear();
                sTsnPending.Clear();
                sTsnTrip = false;
            }
        }

        public static object TravelSaveNoteCheck(string what)
        {
            string line = "travelsavenote " + what + " (switch " + (ShortcutOn("travelsavenote") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kTsn + "=" + c[kTsn] + ", done " + (kTsn + 1) + "=" + c[kTsn + 1] + ", errors " + (kTsn + 2) + "=" + c[kTsn + 2] + ", shown " + (kTsn + 3) + "=" + c[kTsn + 3] + ", dropped " + (kTsn + 4) + "=" + c[kTsn + 4];
                else
                {
                    for (int i = 0; i < 5; i++) c[kTsn + i] = 0;
                    line += TsnForce();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
