using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Far-object FO-9 exposure dump (build notes docs/358 §14). Diagnostics only: nothing in the game reads the table yet.
    // FO-10 (docs/358 §15): door privacy wakes a far lot, an own-thread object keeps a lot from parking, plus forced checks.
    //
    // Counters [5420-5430] (`fixes-5420`): [5420] parked records read into an exposure table, [5421] rows built, [5422] lots
    // with at least one row (last dump), [5423] rows outside their park span (must be 0); 5424-5430 spare.
    // Counters [5440-5449] (`fixes-5440`): [5440] parks refused by an own-thread object, [5441] own-thread objects found at
    // park attempts (summed), [5442] far lots woken by queued door privacy work, [5443] parked lots found holding an
    // own-thread object by the "thread" check (must be 0), [5444] forced checks set up, [5445] forced checks that failed
    // (must be 0); 5446-5449 spare.
    public static partial class Fixes
    {
        const int kFoExp = 5420;
        static int sFxLots;
        static readonly List<FarObjExposure.ExposureRow> sFxRows = new List<FarObjExposure.ExposureRow>();

        // "exposure": every lot the machine holds parked, its table from the park to now + one sim day (docs/350 L15: one
        // evaluation, no side effect), as counts by kind and one hash over the lots in id order.
        static string FxDump()
        {
            sFhTmp.Clear();
            FarHoldCore.CopyLots(sFhTmp);
            List<ulong> ids = new List<ulong>();
            foreach (ulong l in sFhTmp) if (FarHoldCore.IsModel(l)) ids.Add(l);
            sFhTmp.Clear();
            ids.Sort();
            long to = SimClock.CurrentTicks + FarObjClasses.TicksPerDay;
            int[] byKind = new int[FarObjExposure.kKinds];
            int rows = 0;
            ulong h = 0;
            sFxLots = 0;
            foreach (ulong id in ids)
            {
                sFxRows.Clear();
                if (FarObjExposure.Build(id, FarObjModel.Get(id), to, sFxRows) == 0) continue;
                sFxLots++;
                rows += sFxRows.Count;
                foreach (FarObjExposure.ExposureRow x in sFxRows) byKind[x.Kind]++;
                h = FarObjModel.TraceMix(h, 0, id, 0, FarObjExposure.Hash(id, sFxRows));
            }
            sFxRows.Clear();
            string r = "parked " + ids.Count + ", lots " + sFxLots + ", rows " + rows;
            for (int k = 1; k < FarObjExposure.kKinds; k++) r += ", " + FarObjExposure.Kinds[k] + " " + byKind[k];
            return r + ", hash " + h.ToString("x16") + ", bad " + FarObjExposure.Bad;
        }

        static void FxCounters(int[] c)
        {
            c[kFoExp] = FarObjExposure.Reads; c[kFoExp + 1] = FarObjExposure.RowsOut; c[kFoExp + 2] = sFxLots; c[kFoExp + 3] = FarObjExposure.Bad;
            c[kFoGuard] = FarObjModel.BlockThread; c[kFoGuard + 1] = sFtObjects; c[kFoGuard + 2] = FarObjModel.DoorWake; c[kFoGuard + 3] = sFtParked; c[kFoGuard + 4] = sFtForced; c[kFoGuard + 5] = sFtBad;
        }

        // ---- FO-10 -------------------------------------------------------------------------------------------------------
        const int kFoGuard = 5440;
        static FieldInfo sFdNeed;  // Lot.mbNeedPrivacyUpdate (private): FarObj.cs reads it at setup, FarLight is not patched without it
        static readonly Dictionary<Type, int> sFtOf = new Dictionary<Type, int>();
        static int sFtObjects, sFtParked, sFtForced, sFtBad;
        static ulong sFtDoorLot, sFtZombieLot;
        static int sFtArrive0, sFtPromote0;
        static Sim sFtZombie;
        static float sFtZombieAt;  // FO-10 check: sim minutes at the force, for the minutes the zombied answer reports

        // Door privacy. Lot.UpdateDoorPrivacy works only while mbNeedPrivacyUpdate is set; EA sets it when a privacy situation
        // starts or ends (Lot.PortalPathPlan add / remove), when a door is created or loaded (Door.RecalculatePortalCost ->
        // RequestPrivacyUpdate) and on the lot's build / load path [verified decompiled]. Each of those needs a Sim on the lot
        // or a write to it, so it is rare on a far lot; when it happens the lot wakes (FarObjModel.Wake: record gone, a parked
        // lot promoted) and EA's body runs now, so doors open or close at EA's time. Locks change only through a Sim or a
        // situation (CommonDoor.SetLockType*) and are read per routing Sim: nothing to do while far. True = run the body.
        static bool FoDoorWake(Lot lot)
        {
            if (FarObjModel.LightLots == 0) return false;
            try
            {
                ulong id = lot.LotId;
                int st = FarObjModel.State(id);
                if (st != FarObjModel.FarLight && st != FarObjModel.FarParked) return false;
                if (!(bool)sFdNeed.GetValue(lot)) return false;
                if (FarObjModel.Wake(id, SimClock.CurrentTicks, FarObjModel.WhyDoor)) FoDrainLeft();
                return true;
            }
            catch (Exception) { sFoErrors++; return false; }
        }

        // Own-thread objects on the lot (FarObjModel.OwnThread, base classes included), read at a park attempt only.
        // Not readable = one: the park is refused.
        static int FoOwnThreads(Lot lot)
        {
            int n = FtCount(lot);
            sFtObjects += n;
            return n;
        }
        static int FtCount(Lot lot)
        {
            int n = 0;
            try
            {
                foreach (GameObject o in lot.GetObjects<GameObject>())
                {
                    if (o == null) continue;
                    Type t = o.GetType();
                    int c;
                    if (!sFtOf.TryGetValue(t, out c))
                    {
                        for (Type b = t; b != null && c == 0; b = b.BaseType) c = FarObjModel.OwnThreadOf(b.Name);
                        sFtOf[t] = c;
                    }
                    if (c > 0) n++;
                }
            }
            catch (Exception x) { FoErr("own threads", x); return 1; }
            return n;
        }

        // The lowest-id parked lot that is not exempt and has no actor (repro target); with doors when asked.
        static Lot FtParkedLot(bool doors)
        {
            Lot pick = null;
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && !l.HasBeenDestroyed && FarObjModel.State(l.LotId) == FarObjModel.FarParked && l.GetAllActorsCount() == 0
                    && !FarLotExempt(l) && (pick == null || l.LotId < pick.LotId) && (!doors || l.GetObjects<Door>().Length > 0)) pick = l;
            return pick;
        }

        // Harness forced checks (FarParkCheck): "thread": far lots holding an own-thread object, by state (a parked one counts
        // 5443); "door": EA's own RequestPrivacyUpdate on a parked lot with doors (as a new door does), "doored": that lot woke
        // and EA's body ran (flag clear); "zombie": a non-household NPC made a zombie as EA's full moon does
        // (BuffNames.Zombie, Origin.FromFullMoon, LunarCycleManager.TriggerLunarEvents) and sent onto a parked lot with EA's
        // Teleport Me Here, "zombied": that lot is not far while the zombie stands on it. Test setup only.
        // FO-10 check: minutes left on the Zombie buff (EA's TimeoutCount), "gone" once removed (1205n2: IsZombie was false 25 sim minutes after the force)
        static string FtBuffLeft(Sim s)
        {
            BuffInstance b = s == null || s.BuffManager == null ? null : s.BuffManager.GetElement(BuffNames.Zombie);
            return b == null ? "gone" : ((int)b.TimeoutCount).ToString();
        }

        static string FtCheck(string what)
        {
            if (!sFarWorld) return "no world";
            if (what == "thread")
            {
                int lots = 0, parked = 0, objects = 0;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.HasBeenDestroyed) continue;
                    int st = FarObjModel.State(l.LotId);
                    if (st != FarObjModel.FarLight && st != FarObjModel.FarParked) continue;
                    int n = FtCount(l);
                    if (n == 0) continue;
                    lots++; objects += n;
                    if (st == FarObjModel.FarParked) parked++;
                }
                sFtParked += parked;
                return "far lots with an own-thread object " + lots + " (parked " + parked + "), objects " + objects + ", blocks " + FarObjModel.BlockThread + ", found at parks " + sFtObjects;
            }
            if (what == "door")
            {
                Lot l = FtParkedLot(true);
                if (l == null) return "no parked lot with doors";
                l.RequestPrivacyUpdate();
                sFtDoorLot = l.LotId; sFtForced++;
                return "lot 0x" + l.LotId.ToString("X") + ", doors " + l.GetObjects<Door>().Length + ", door wakes " + FarObjModel.DoorWake;
            }
            if (what == "doored")
            {
                Lot l = sFtDoorLot == 0 ? null : LotManager.GetLot(sFtDoorLot);
                if (l == null) return "not forced";
                bool pending = (bool)sFdNeed.GetValue(l), ok = !pending && FarObjModel.DoorWake >= 1;
                if (!ok) sFtBad++;
                return "lot 0x" + l.LotId.ToString("X") + ", pending " + pending + ", state " + FarObjModel.State(l.LotId) + ", door wakes " + FarObjModel.DoorWake + ", ok " + ok;
            }
            if (what == "zombie")
            {
                Lot l = FtParkedLot(false);
                if (l == null) return "no parked lot";
                Household hh = Household.ActiveHousehold;
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.Household != hh && !s.IsSelectable && s.SimDescription.TeenOrAbove
                        && s.SimDescription.IsHuman && !s.SimDescription.IsZombie && s.BuffManager != null && s.InteractionQueue != null
                        && (pick == null || s.SimDescription.SimDescriptionId < pick.SimDescription.SimDescriptionId)) pick = s;
                if (pick == null) return "no NPC Sim";
                if (!pick.BuffManager.AddElement(BuffNames.Zombie, Origin.FromFullMoon)) return "zombie buff refused for " + pick.SimDescription.SimDescriptionId;
                Vector3 c; float rad;
                UfLotShape(l, SimClock.CurrentTicks, out c, out rad);
                pick.InteractionQueue.CancelAllInteractions();
                // EA's own teleport (testingcheats Teleport Me Here), as the agent's setup_sims: a bare SetPosition leaves LotCurrent behind
                TerrainInteraction tp = new Terrain.TeleportMeHere.Definition(false).CreateInstance(Terrain.Singleton, pick, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as TerrainInteraction;
                FieldInfo dest = typeof(TerrainInteraction).GetField("Destination", kInstAll);
                if (tp == null || dest == null) return "Teleport Me Here not available";
                dest.SetValue(tp, c);
                if (!pick.InteractionQueue.Add(tp)) return "Teleport Me Here refused";
                sFtZombieLot = l.LotId; sFtZombie = pick; sFtZombieAt = SimClock.ElapsedTime(TimeUnit.Minutes); sFtForced++; sFtArrive0 = FarObjModel.SimArrive; sFtPromote0 = FarObjModel.Promotes;
                return "lot 0x" + l.LotId.ToString("X") + ", zombie " + pick.SimDescription.SimDescriptionId + ", sim arrive " + FarObjModel.SimArrive + ", buff " + FtBuffLeft(pick);
            }
            if (what == "zombied")
            {
                Lot l = sFtZombieLot == 0 ? null : LotManager.GetLot(sFtZombieLot);
                if (l == null || sFtZombie == null || sFtZombie.HasBeenDestroyed) return "not forced";
                int st = FarObjModel.State(l.LotId);
                // on the lot: it must not be far; walked off already: the lot must have woken by a Sim since the force
                bool on = sFtZombie.LotCurrent == l, woke = FarObjModel.SimArrive > sFtArrive0 && FarObjModel.Promotes > sFtPromote0;
                bool ok = sFtZombie.SimDescription.IsZombie && (on ? st != FarObjModel.FarParked && st != FarObjModel.FarLight : woke);
                if (!ok) sFtBad++;
                string r = "lot 0x" + l.LotId.ToString("X") + ", zombie on lot " + on + ", zombies " + l.NumZombiesOnLot() + ", state " + st + ", sim arrive " + FarObjModel.SimArrive
                    + ", buff " + FtBuffLeft(sFtZombie) + ", minutes " + (int)(SimClock.ElapsedTime(TimeUnit.Minutes) - sFtZombieAt) + ", ok " + ok;
                sFtZombie = null;  // no Sim reference kept past the check
                return r;
            }
            return "";
        }

        // ---- far stack result lines (PR #977, 2026-12-21) -----------------------------------------------------------
        // reflect_call Ts3Fixes.Fixes.FarStackCheck "result" writes one DiagLine per far-stack switch and returns them all;
        // "<switch>" writes and returns that switch's line only. Form: "<sw> result (switch on|off): [would <slot>=<n>, ]
        // applied <slot>=<n>, <other> <slot>=<n>..., errors <slot>=<n>" (errors n/a: the switch's code has no catch). These
        // are speed features with no bug state: "would" exists only where the off path still counts the case (farsimnraas
        // touches with the switch off, farsimoneinst second builds beside another, farobjlotshadow would-parks). Counter
        // gauges are refreshed first (they are otherwise written at the machine's own passes).
        static readonly string[][] sFarRes = {
            new string[] { "farobjlot", "applied:5182", "promotes:5183", "parkedhousehold:5187", "errors:1882" },
            new string[] { "farobjlotshadow", "would:5197", "diff:5198", "errors:1882" },
            new string[] { "farobjapply", "applied:4871", "replayed:4872", "rearmed:4873", "diff:4876", "refused:4879", "errors:1882" },
            new string[] { "farobjfire", "applied:5340", "kept:5341", "nearhousehold:5343", "errors:5349" },
            new string[] { "farsimt3", "applied:5171", "holdrefused:5172", "golives:5175", "must0:5177", "errors:1822" },
            new string[] { "farsimt4", "applied:26901", "rebuilds:26902", "refused:26914", "conflicts:26910", "errors:26912" },
            new string[] { "farsimring", "applied:5301", "scans:5300", "lateonscreen:5303", "budgetover:5304", "flap:5309", "errors:-" },
            new string[] { "farsimplace", "applied:5307", "refused:5308", "errors:26772" },
            new string[] { "farsimprebuild", "applied:5450", "outfits:5451", "hit:5452", "miss:5453", "errors:26770" },
            new string[] { "farsimvisitlive", "applied:5459", "golives:5457", "held:5458", "refused:5460", "player:5461", "errors:26771" },
            new string[] { "farsimloadbatch", "applied:5455", "windows:5454", "parkedinwindow:5456", "errors:-" },
            new string[] { "farsimnraas", "would:4916", "hhadd:4911", "hhremove:4912", "jobjoin:4913", "jobleave:4914", "age:4915", "conflict:4917", "standdown:4919", "errors:4918" },
            new string[] { "farsimoneinst", "would:5151", "applied:5150", "queue:5152", "refused:5153", "nowait:5156", "errors:5155" },
            new string[] { "farsimrecord", "applied:4804", "files:4805", "stops:4806", "errors:-" },
            new string[] { "farsimreplay", "applied:4807", "calls:4810", "answers:4811", "none:4808", "missing:4812", "errors:4815" },
            new string[] { "farsimtrace", "diagnostic:-" },
        };

        public static string FarStackCheck(string what)
        {
            try { FoCounters(); } catch (ResetException) { throw; } catch (Exception) { }
            try { if (sFs != null) FsCounters(); FpkCounters(); Ft4Counters(); } catch (ResetException) { throw; } catch (Exception) { }
            int[] c = PatchCounters();
            System.Text.StringBuilder all = new System.Text.StringBuilder();
            foreach (string[] row in sFarRes)
            {
                if (what != "result" && what != row[0]) continue;
                System.Text.StringBuilder b = new System.Text.StringBuilder(row[0]).Append(" result (switch ").Append(ShortcutOn(row[0]) ? "on" : "off").Append("): ");
                for (int i = 1; i < row.Length; i++)
                {
                    int at = row[i].IndexOf(':');
                    string name = row[i].Substring(0, at), slot = row[i].Substring(at + 1);
                    if (i > 1) b.Append(", ");
                    if (slot == "-") { b.Append(name == "diagnostic" ? "diagnostic (DT-2 hour lines in the log), no counters" : name + " n/a"); continue; }
                    int n = int.Parse(slot);
                    b.Append(name).Append(' ').Append(slot).Append('=').Append(n < c.Length ? c[n] : 0);
                }
                string line = b.ToString();
                DiagLine(line);
                if (all.Length > 0) all.Append(" | ");
                all.Append(line);
            }
            return all.Length > 0 ? all.ToString() : "unknown far switch " + what;
        }
    }
}
