using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // docs/370 §47 B2: tomb lots (TombRoomMarker). EA's TombRoomManager.PostWorldStartup runs in the world-builder window: with
    // data, every marker loads its data and every lot gets or LOSES its manager by marker count (a born lot counts 0), then the
    // opacity cleanup (drops entries whose object is not loaded) and the fog, per manager. KeystonePanel.PostWorldLoadAdventureFixup
    // reads the travel household's used panels; TreasureSpawnPoint.PostWorldInit (new game) destroys stray treasure at a spawn point.
    // - Guards (I-660-52): while a lot is born, EA's create-or-remove, opacity cleanup and fog skip it, so a saved manager and its
    //   saved opacities stay as saved; the page-in replay runs them on the real objects.
    // - Replay at page-in, EA's order: [WB window, row flag 8] markers' LoadWorldBuilderData, create-or-remove, retrieve room info;
    //   then opacity cleanup, fog, keystone panels against the used list EA read at world start, treasure dedupe (new game).
    // The data readers (TombObjectData, TreasureComponent, DonatableComponent) are the §27 replay's. No Sim is touched.
    // The tomb pins (kTombOrShell, TombRoomMarker / KeystonePanel / TreasureSpawnPoint classes) stay until a travel repro proves
    // this replay (I-660-56); with the pins on no tomb lot is born and the guards never fire.
    public static partial class Fixes
    {
        static bool sCbTombReplay;
        static int sCbTombDeferred;
        static bool sCbKeyTravel;                                   // a travel household at this world start
        static readonly List<string> sCbKeyUsed = new List<string>();   // its used keystone panels for this world, as EA read them

        static void ApplyCloudedTomb()
        {
            Patch(typeof(TombRoomManager), "CreateOrRemoveTombRoomManagerFromLotAsNecessary", typeof(CbTombHooks), "CreateHook", "CreateOrig");
            Patch(typeof(TombRoomManager), "DeleteExtraneousDesiredOpacityEntries", typeof(CbTombMgrHook), "OpacityHook", "OpacityOrig");
            Patch(typeof(TombRoomManager), "FogAppropriateRooms", typeof(CbTombMgrHook), "FogHook", "FogOrig");
        }

        static bool CbBornLot(Lot lot)
        {
            try { return !sCbTombReplay && lot != null && CbLive() && CloudedIc.Expect(Lo(lot.LotId), Hi(lot.LotId), 0) != 0; }
            catch (Exception) { return false; }
        }

        // I-660-53: is there an active lot at a new game's world start (HorseJump.PostWorldLoadStartup reads it)
        static void CbActiveLotLine(string when)
        {
            Lot a = null;
            try { a = LotManager.ActiveLot; } catch (Exception) { }
            DiagLine("cloudedborn: active-lot at " + when + " new-game " + GameStates.IsNewGame + " travelling " + GameStates.IsTravelling
                + " active " + (a == null ? "null" : "0x" + a.LotId.ToString("X16")));
        }

        // end of the world-start initializers: EA's keystone fixup has read the travel household's list; keep a copy for page-ins
        static void CbTombWorldStart()
        {
            sCbKeyUsed.Clear(); sCbKeyTravel = false;
            Household h = GameStates.TravelHousehold;
            if (h != null)
            {
                sCbKeyTravel = true;
                Dictionary<WorldName, List<string>> used = typeof(Household).GetField("mKeystonePanelsUsed", kCbAny).GetValue(h) as Dictionary<WorldName, List<string>>;
                List<string> v;
                if (used != null && used.TryGetValue(GameUtils.GetCurrentWorld(), out v) && v != null) sCbKeyUsed.AddRange(v);
            }
            DiagLine("cloudedborn: tomb world-start deferred " + sCbTombDeferred + " (create/opacity/fog on born lots), travel " + sCbKeyTravel + " used panels " + sCbKeyUsed.Count);
            sCbTombDeferred = 0;
        }

        // inside the §27 world-builder window (row flag 8): TombRoomManager.LoadWorldBuilderData for this lot
        static void CbTombWb(Lot lot)
        {
            TombRoomMarker[] marks = lot.GetObjects<TombRoomMarker>();
            if (!CloudedTombCore.WbRuns(marks.Length, lot.TombRoomManager != null)) return;
            foreach (TombRoomMarker m in marks) if (m != null) m.LoadWorldBuilderData();
            sCbTombReplay = true;
            try
            {
                if (TombRoomManager.CreateOrRemoveTombRoomManagerFromLotAsNecessary(lot))
                    CbInvoke0(lot.TombRoomManager, typeof(TombRoomManager).GetMethod("RetrieveTombRoomInfoFromTombRoomMarkers", kCbAny));   // §165 C
            }
            finally { sCbTombReplay = false; }
        }

        // after the window: PostWorldLoadFixup + fog for this lot's manager, keystone panels, treasure dedupe
        static void CbTombAfter(Lot lot)
        {
            TombRoomManager mgr = lot.TombRoomManager;
            if (mgr != null)
            {
                sCbTombReplay = true;
                try
                {
                    // bound delegates, not Invoke: both are swapped (CbTombMgrHook), and Invoke on a swapped method throws TargetException
                    // (c1205c8 0x6C11001AFEEEF710); the hook sees sCbTombReplay and runs EA's body on mgr, as EA's own callers do
                    ((CbVoidFn)Bind(typeof(CbVoidFn), mgr, typeof(TombRoomManager).GetMethod("DeleteExtraneousDesiredOpacityEntries", kCbAny)))();
                    ((CbVoidFn)Bind(typeof(CbVoidFn), mgr, typeof(TombRoomManager).GetMethod("FogAppropriateRooms", kCbAny)))();
                }
                finally { sCbTombReplay = false; }
            }
            if (sCbKeyTravel)
                foreach (KeystonePanel k in lot.GetObjects<KeystonePanel>())
                    if (k != null && CloudedTombCore.KeyReset(sCbKeyTravel, k.KeystoneInfo.Shape == KeystoneMaker.Shape.Named, !string.IsNullOrEmpty(k.AdventureKey)))
                        k.OnAdventureReset(sCbKeyUsed.Contains(k.KeystoneInfo.Name));
            if (GameStates.IsNewGame)
            {
                FieldInfo spawned = typeof(TreasureSpawnPoint).GetField("mSpawnedTreasure", kCbAny);
                foreach (TreasureSpawnPoint p in lot.GetObjects<TreasureSpawnPoint>())
                {
                    if (p == null) continue;
                    object mine = spawned.GetValue(p);
                    foreach (ITreasureSpawnableObject t in Queries.GetObjects<ITreasureSpawnableObject>(p.Position, 0.3f))
                        if (t != null && CloudedTombCore.Duplicate(t.Position == p.Position, ReferenceEquals(mine, t))) t.Destroy();
                }
            }
        }

        public class CbTombHooks
        {
            public static bool CreateHook(Lot lot)
            {
                if (CbBornLot(lot)) { sCbTombDeferred++; return false; }   // born: the saved manager stays; the page-in decides
                return CreateOrig(lot);
            }
            public static bool CreateOrig(Lot lot) { return false; } // receives the original body
        }

        public class CbTombMgrHook
        {
            static Lot MgrLot(object m)
            {
                FieldInfo f = typeof(TombRoomManager).GetField("mLotId", kCbAny);
                return f == null ? null : LotManager.GetLot((ulong)f.GetValue(m));
            }
            public void OpacityHook()
            {
                if (CbBornLot(MgrLot(this))) { sCbTombDeferred++; return; }   // its objects are not loaded: entries would be dropped
                OpacityOrig();
            }
            public void OpacityOrig() { } // receives TombRoomManager.DeleteExtraneousDesiredOpacityEntries
            public void FogHook()
            {
                if (CbBornLot(MgrLot(this))) { sCbTombDeferred++; return; }
                FogOrig();
            }
            public void FogOrig() { } // receives TombRoomManager.FogAppropriateRooms
        }
    }
}
