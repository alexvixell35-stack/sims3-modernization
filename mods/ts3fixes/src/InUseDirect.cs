using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Direct in-use fixes (docs/961 §7), all default off. Each releases a hold at the moment its interaction ends instead of
    // waiting for inusesweep's two passes. Scope as inusesweep (HhSharedCore.Scope): the base switch covers Sims the player
    // does not control, the hh switch household and selected Sims; a Sim of unknown scope counts as household.
    //
    // siteatchair / siteatchairhh [verified]: SitHereForEating.Run (Sims3GameplayObjects, internal) puts the chair (a second
    //   object: the table is the Target) on the use list before CarrySystem.PutDownInSlot walks to the table, and releases it
    //   only on its plain failure / cancel returns, with no try/finally (the edible below it has one). A reset or an exception
    //   during that walk leaves the chair "in use" by a Sim who is elsewhere; Sim.DoReset does not reset it (the Sim is not
    //   on the table's use list yet). Fix: Run is wrapped; when it ends by any path, a sittable within 5 m of the table that
    //   still lists the Sim is released through EA's RemoveFromUseList unless the Sim still refers to it (seated in it, or
    //   another interaction on it: InUseSweep's IusBusy with this interaction left out). The normal path already released it.
    // napseat / napseathh [verified]: Nap.Run (sofa nap) names the Sim in the second seat (SetContainedSim) before the walk to
    //   the first and clears it on every path but three: the `one.ContainedSim != Actor` return, the posture-check reset
    //   return, and an exception or reset during the walk or the nap loop. Nap.Cleanup only clears the sleeping flag. The seat
    //   then refuses every other Sim (PartData.CanBeUsedBy). Fix: Run is wrapped; when it ends, every seat of the Target's
    //   seating group that names the Sim and is not the seat the Sim sits in (SittingPosture.Part) is cleared with EA's
    //   SetContainedSim(null, Sittable).
    // tileguard / tileguardhh [verified]: invisible ReservedTile jigs (a footprint object) made around a walk with no
    //   try/finally: MedicalEmergencySituation+StartPanic+MedicalEmergencyPanic.Run and BuffWretchingRainbows+VomitRainbow.Run
    //   (DoRoute, then Destroy), BuffNauseous+ThrowUpOutside.Run (the indoor branch's local tile; mJig is destroyed by its
    //   Cleanup), and VisitSituation+GuestLeftAlone.AddInteractionToTeleportOutside (the tile goes to a TeleportMeHere that
    //   AddAfterCheckingForDuplicates may refuse; only that interaction's Cleanup destroys it). A reset or exception in the
    //   walk, or a refused teleport, leaves the jig on the lot for the session (not saved: ReservedTile.ExportContent is
    //   false), blocking that spot. Fix: while a guarded method runs, GlobalFunctions.CreateAtGoodLocation("ReservedTile")
    //   results made on the same script task are captured; when the method ends, a captured tile that is still alive and is
    //   held by no queued TeleportMeHere of its Sim (and is not the interaction's own mJig) is destroyed.
    // resetcleanuplog (probe only, no behaviour change) [verified shape, frequency unknown]: InteractionQueue.OnReset runs the
    //   Cleanup of the transition / baby-toddler / running interactions only inside `while (mInteractionList.Count > 0 ...)`,
    //   so with an empty queue they get none from OnReset. Not fixed at the root: an interaction on the running stack was
    //   started by RunInteraction, whose own finally runs Cleanup when its task unwinds, so a Cleanup here could run twice.
    //   The probe counts and logs the stranded cases so a game run can tell whether a fix is needed.
    //
    // Counters 6356-6374: see Fixes.cs. Check: InUseDirectCheck (run | result).
    public static partial class Fixes
    {
        const int kSeFreed = 6356, kSeWould = 6357, kSeExempt = 6358, kSeErrors = 6359,
                  kNsCleared = 6360, kNsWould = 6361, kNsExempt = 6362, kNsErrors = 6363,
                  kTgDestroyed = 6364, kTgWould = 6365, kTgExempt = 6366, kTgKept = 6367, kTgCaptured = 6368, kTgErrors = 6369,
                  kRcResets = 6370, kRcStranded = 6371, kRcLines = 6372, kRcErrors = 6373, kIudCheckErrors = 6374;

        const BindingFlags kIudAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sSeType = typeof(Sims3.Gameplay.Objects.CookingObjects.BakingDish).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.SitHereForEating");
        static readonly Type sTgMedType = NestedType(NestedType(typeof(MedicalEmergencySituation), "StartPanic"), "MedicalEmergencyPanic");
        static readonly Type sTgVisitType = NestedType(typeof(VisitSituation), "GuestLeftAlone");
        static readonly FieldInfo sTgTeleTile = typeof(Terrain.TeleportMeHere).GetField("ReservedTile", kInstAll);
        static readonly FieldInfo sTgNauseaJig = typeof(BuffNauseous.ThrowUpOutside).GetField("mJig", kInstAll);
        static readonly FieldInfo sTgGuest = typeof(VisitSituation).GetField("mGuest", kInstAll);
        static readonly FieldInfo sRcTransition = typeof(InteractionQueue).GetField("mCurrentTransitionInteraction", kInstAll);
        static readonly FieldInfo sRcBaby = typeof(InteractionQueue).GetField("mBabyOrToddlerTransitionTargetInteraction", kInstAll);
        static readonly FieldInfo sRcActor = typeof(InteractionQueue).GetField("mActor", kInstAll);

        // ReservedTiles made on each script task while a guarded method runs (task id -> list; nested calls share it)
        static readonly Dictionary<ulong, List<IGameObject>> sTgCap = new Dictionary<ulong, List<IGameObject>>();

        static Type NestedType(Type t, string name) { return t == null ? null : t.GetNestedType(name, kIudAll); }

        static void ApplyInUseDirect()
        {
            if (sSeType != null) Patch(sSeType, "Run", typeof(SeChairHook), "RunHook", "RunOrig");
            else AppliedLog().Add("siteatchair: SitHereForEating not found, not patched");
            Patch(typeof(Nap), "Run", typeof(NapSeatHook), "RunHook", "RunOrig");
            if (sTgTeleTile != null)
            {
                Patch(typeof(GlobalFunctions), "CreateAtGoodLocation", new Type[] { typeof(string), typeof(Simulator.ObjectInitParameters), typeof(World.FindGoodLocationParams) }, typeof(TgCreateHook), "CagHook", "CagOrig");
                if (sTgMedType != null) Patch(sTgMedType, "Run", typeof(TgMedHook), "RunHook", "RunOrig");
                Patch(typeof(BuffWretchingRainbows.VomitRainbow), "Run", typeof(TgRainbowHook), "RunHook", "RunOrig");
                Patch(typeof(BuffNauseous.ThrowUpOutside), "Run", typeof(TgNauseaHook), "RunHook", "RunOrig");
                if (sTgVisitType != null && sTgGuest != null) Patch(sTgVisitType, "AddInteractionToTeleportOutside", typeof(TgVisitHook), "AddHook", "AddOrig");
            }
            else AppliedLog().Add("tileguard: TeleportMeHere.ReservedTile not found, not patched");
            // resetcleanuplog rides on resetinusefree's InteractionQueue.OnReset hook (InUseLogic.cs ResetInUseHook): RcProbe
        }

        static int IudScope(Sim s, string on, string hh)
        {
            return HhSharedCore.Scope(true, true, s == null || IsPlayerSim(s), ShortcutOn(on), ShortcutOn(hh));
        }

        static void IudCount(int v, int[] c, int freed, int would, int exempt)
        {
            if (v == InUseSweepCore.kRelease) c[freed]++;
            else if (v == InUseSweepCore.kWould) c[would]++;
            else if (v == InUseSweepCore.kExempt) c[exempt]++;
        }

        // ---- siteatchair ----

        static void SeChairAfter(InteractionInstance ii)
        {
            int[] c = PatchCounters();
            try
            {
                Sim a = ii.InstanceActor;
                GameObject table = ii.Target as GameObject;
                if (a == null || a.HasBeenDestroyed || table == null || table.HasBeenDestroyed) return;
                foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(table.Position, 5f))
                {
                    if (g == null || g == table || g is Sim || !(g is ISittable) || g.HasBeenDestroyed || !g.IsActorUsingMe(a)) continue;
                    int v = InUseDirectCore.Chair(true, IusBusy(a, g, ii), IudScope(a, "siteatchair", "siteatchairhh"));
                    if (v == InUseSweepCore.kRelease) g.RemoveFromUseList(a);
                    IudCount(v, c, kSeFreed, kSeWould, kSeExempt);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSeErrors]++; }
        }

        public class SeChairHook
        {
            public bool RunHook()
            {
                if (!ShortcutOn("siteatchair") && !ShortcutOn("siteatchairhh")) return RunOrig();
                InteractionInstance ii = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { SeChairAfter(ii); }
            }
            public bool RunOrig() { return false; } // receives SitHereForEating.Run's original body
        }

        // ---- napseat ----

        static void NapSeatAfter(InteractionInstance ii)
        {
            int[] c = PatchCounters();
            try
            {
                Sim a = ii.InstanceActor;
                IHasSeatingGroup t = ii.Target as IHasSeatingGroup;
                GameObject tg = ii.Target as GameObject;
                if (a == null || t == null || tg == null || tg.HasBeenDestroyed || t.SeatingGroup == null) return;
                SittingPosture sp = a.HasBeenDestroyed ? null : a.Posture as SittingPosture;
                SitData mine = sp == null ? null : sp.Part.Target;
                List<Seat> named = new List<Seat>();
                foreach (Seat seat in (IEnumerable<Seat>)t.SeatingGroup) if (seat != null && seat.ContainedSim == a) named.Add(seat);
                foreach (Seat seat in named)
                {
                    int v = InUseDirectCore.Seat(true, object.ReferenceEquals(seat, mine), IudScope(a, "napseat", "napseathh"));
                    if (v == InUseSweepCore.kRelease) seat.SetContainedSim(null, tg.Sittable);
                    IudCount(v, c, kNsCleared, kNsWould, kNsExempt);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kNsErrors]++; }
        }

        public class NapSeatHook
        {
            public bool RunHook()
            {
                if (!ShortcutOn("napseat") && !ShortcutOn("napseathh")) return RunOrig();
                InteractionInstance ii = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { NapSeatAfter(ii); }
            }
            public bool RunOrig() { return false; } // receives Nap.Run's original body
        }

        // ---- tileguard ----

        static bool TgOn() { return ShortcutOn("tileguard") || ShortcutOn("tileguardhh"); }

        // Starts capturing on this task; null when the switches are off. owned = this call opened the list.
        static List<IGameObject> TgBegin(out bool owned)
        {
            owned = false;
            if (!TgOn()) return null;
            ulong task = Simulator.CurrentTask.Value;
            List<IGameObject> l;
            if (!sTgCap.TryGetValue(task, out l)) { l = new List<IGameObject>(); sTgCap[task] = l; owned = true; }
            return l;
        }

        // #918 review: a tile any interaction of the owner holds is not an orphan, whatever field holds it (not only TeleportMeHere.ReservedTile).
        static readonly Dictionary<Type, FieldInfo[]> sTgFields = new Dictionary<Type, FieldInfo[]>();  // by interaction type: bounded by the number of EA types, no world references

        static FieldInfo[] TgFieldsOf(Type t)
        {
            FieldInfo[] r;
            if (sTgFields.TryGetValue(t, out r)) return r;
            List<FieldInfo> l = new List<FieldInfo>();
            for (Type b = t; b != null && b != typeof(object); b = b.BaseType)
                foreach (FieldInfo f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.FieldType.IsValueType && (typeof(IGameObject).IsAssignableFrom(f.FieldType) || f.FieldType.IsAssignableFrom(typeof(IGameObject)))) l.Add(f);
            return sTgFields[t] = l.ToArray();
        }

        static bool TgHeld(IGameObject tile, Sim owner)
        {
            if (owner == null || owner.HasBeenDestroyed || owner.InteractionQueue == null) return false;
            bool tele = false, other = false;
            foreach (InteractionInstance ii in owner.InteractionQueue.InteractionList)
            {
                if (ii is Terrain.TeleportMeHere && object.ReferenceEquals(sTgTeleTile.GetValue(ii), tile)) tele = true;
                else
                    foreach (FieldInfo f in TgFieldsOf(ii.GetType()))
                        if (object.ReferenceEquals(f.GetValue(ii), tile)) { other = true; break; }
            }
            return InUseDirectCore.TileHeld(false, tele, other);
        }

        // The guarded method ended (any path): orphaned captured tiles are destroyed. keep: a tile the interaction still owns.
        static void TgEnd(List<IGameObject> l, bool owned, Sim owner, IGameObject keep)
        {
            if (l == null) return;
            int[] c = PatchCounters();
            try
            {
                if (!owned) return;  // an outer guarded call on this task settles the list
                sTgCap.Remove(Simulator.CurrentTask.Value);
                foreach (IGameObject tile in l)
                {
                    bool alive = tile != null && !tile.HasBeenDestroyed;
                    bool held = alive && (object.ReferenceEquals(tile, keep) || TgHeld(tile, owner));
                    if (held) c[kTgKept]++;
                    int v = InUseDirectCore.Tile(alive, held, IudScope(owner, "tileguard", "tileguardhh"));
                    if (v == InUseSweepCore.kRelease) tile.Destroy();
                    IudCount(v, c, kTgDestroyed, kTgWould, kTgExempt);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTgErrors]++; }
        }

        public class TgCreateHook
        {
            public static IGameObject CagHook(string instanceName, Simulator.ObjectInitParameters initParams, World.FindGoodLocationParams fglParams)
            {
                IGameObject made = CagOrig(instanceName, initParams, fglParams);
                if (made != null && sTgCap.Count > 0 && instanceName == "ReservedTile")
                {
                    List<IGameObject> l;
                    if (sTgCap.TryGetValue(Simulator.CurrentTask.Value, out l)) { l.Add(made); PatchCounters()[kTgCaptured]++; }
                }
                return made;
            }
            public static IGameObject CagOrig(string instanceName, Simulator.ObjectInitParameters initParams, World.FindGoodLocationParams fglParams) { return null; } // receives GlobalFunctions.CreateAtGoodLocation's original body
        }

        public class TgMedHook
        {
            public bool RunHook()
            {
                bool owned;
                List<IGameObject> l = TgBegin(out owned);
                if (l == null) return RunOrig();
                InteractionInstance ii = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { TgEnd(l, owned, ii.InstanceActor, null); }
            }
            public bool RunOrig() { return false; } // receives MedicalEmergencySituation+StartPanic+MedicalEmergencyPanic.Run's original body
        }

        public class TgRainbowHook
        {
            public bool RunHook()
            {
                bool owned;
                List<IGameObject> l = TgBegin(out owned);
                if (l == null) return RunOrig();
                InteractionInstance ii = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { TgEnd(l, owned, ii.InstanceActor, null); }
            }
            public bool RunOrig() { return false; } // receives BuffWretchingRainbows+VomitRainbow.Run's original body
        }

        public class TgNauseaHook
        {
            public bool RunHook()
            {
                bool owned;
                List<IGameObject> l = TgBegin(out owned);
                if (l == null) return RunOrig();
                InteractionInstance ii = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { TgEnd(l, owned, ii.InstanceActor, sTgNauseaJig == null ? null : sTgNauseaJig.GetValue(ii) as IGameObject); } // mJig: its Cleanup destroys it
            }
            public bool RunOrig() { return false; } // receives BuffNauseous+ThrowUpOutside.Run's original body
        }

        public class TgVisitHook
        {
            public void AddHook()
            {
                bool owned;
                List<IGameObject> l = TgBegin(out owned);
                if (l == null) { AddOrig(); return; }
                Sim guest = null;
                try
                {
                    object me = this;
                    PropertyInfo pp = me.GetType().GetProperty("Parent", kIudAll);
                    object parent = pp != null ? pp.GetValue(me, null) : null;
                    if (parent == null) { FieldInfo pf = me.GetType().GetField("Parent", kIudAll); parent = pf != null ? pf.GetValue(me) : null; }
                    guest = parent == null ? null : sTgGuest.GetValue(parent) as Sim;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgErrors]++; }
                try { AddOrig(); }
                finally { TgEnd(l, owned, guest, null); }
            }
            public void AddOrig() { } // receives VisitSituation+GuestLeftAlone.AddInteractionToTeleportOutside's original body
        }

        // ---- resetcleanuplog (probe) ----

        // Called by InUseLogic.cs ResetInUseHook before EA's OnReset body.
        static void RcProbe(object queue)
        {
            if (!ShortcutOn("resetcleanuplog") || sRcTransition == null || sRcBaby == null || sIusRunning == null) return;
            try
            {
                InteractionQueue q = (InteractionQueue)queue;
                int pending = 0;
                string names = "";
                InteractionInstance t = sRcTransition.GetValue(q) as InteractionInstance, b = sRcBaby.GetValue(q) as InteractionInstance;
                if (t != null) { pending++; names += " transition " + t.GetType().Name; }
                if (b != null) { pending++; names += " baby/toddler " + b.GetType().Name; }
                IEnumerable running = sIusRunning.GetValue(q) as IEnumerable;
                if (running != null) foreach (object x in running) if (x != null) { pending++; names += " running " + x.GetType().Name; }
                if (!InUseDirectCore.Stranded(q.Count, pending)) return;
                int[] c = PatchCounters();
                c[kRcResets]++;
                c[kRcStranded] += pending;
                Sim s = sRcActor == null ? null : sRcActor.GetValue(q) as Sim;
                if (c[kRcLines] < 100 && DiagLine("resetcleanuplog: reset with an empty queue strands " + pending + " interaction(s) of " + (s == null ? "?" : s.FullName) + ":" + names)) c[kRcLines]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRcErrors]++; }
        }

        // InUseDirectCheck run: the decisions of the four fixes with controls (read-only). off BROKEN, on (+hh) FIXED.
        public static object InUseDirectCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "inusedirect: siteatchair freed " + c[kSeFreed] + " would " + c[kSeWould] + " exempt " + c[kSeExempt] + " errors " + c[kSeErrors]
                + "; napseat cleared " + c[kNsCleared] + " would " + c[kNsWould] + " exempt " + c[kNsExempt] + " errors " + c[kNsErrors]
                + "; tileguard destroyed " + c[kTgDestroyed] + " would " + c[kTgWould] + " exempt " + c[kTgExempt] + " kept " + c[kTgKept] + " captured " + c[kTgCaptured] + " errors " + c[kTgErrors]
                + "; resetcleanuplog resets " + c[kRcResets] + " stranded " + c[kRcStranded] + " lines " + c[kRcLines] + " errors " + c[kRcErrors] + "; check errors " + c[kIudCheckErrors] + " (6356-6374)"
                + "; hooks: sitherefor " + (sSeType != null) + ", medpanic " + (sTgMedType != null) + ", guestleftalone " + (sTgVisitType != null) + ", teletile " + (sTgTeleTile != null);
            if (what == "result") return counters;
            if (what != "run") return "InUseDirectCheck <run|result>";
            try
            {
                string[] sw = { "siteatchair", "napseat", "tileguard" };
                string line = "";
                bool unexpected = false, anyOff = false;
                foreach (string n in sw)
                {
                    bool on = ShortcutOn(n);
                    int npc = HhSharedCore.Scope(true, true, false, on, ShortcutOn(n + "hh"));
                    int bug = n == "siteatchair" ? InUseDirectCore.Chair(true, false, npc) : n == "napseat" ? InUseDirectCore.Seat(true, false, npc) : InUseDirectCore.Tile(true, false, npc);
                    bool control = InUseDirectCore.Chair(true, true, HhSharedCore.kGo) != InUseSweepCore.kKeep || InUseDirectCore.Seat(true, true, HhSharedCore.kGo) != InUseSweepCore.kKeep
                        || InUseDirectCore.Tile(true, true, HhSharedCore.kGo) != InUseSweepCore.kKeep || InUseDirectCore.Tile(false, false, HhSharedCore.kGo) != InUseSweepCore.kKeep;
                    bool fixd = bug == InUseSweepCore.kRelease;
                    if (control || on != fixd) unexpected = true;
                    if (!on) anyOff = true;
                    line += n + " " + (on ? "on" : "off") + ": orphaned " + InUseSweepCore.kNames[bug] + (control ? " (controls FAILED)" : "") + "; ";
                }
                bool probe = InUseDirectCore.Stranded(0, 2) && !InUseDirectCore.Stranded(1, 2) && !InUseDirectCore.Stranded(0, 0);
                if (!probe) unexpected = true;
                string verdict = unexpected ? "UNEXPECTED" : anyOff ? "BROKEN" : "FIXED";
                return "inusedirect check: " + line + "resetcleanuplog stranded rule " + (probe ? "ok" : "FAILED") + "; verdict: " + verdict + "; " + counters;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kIudCheckErrors]++; return "error: " + e.Message + "; " + counters; }
        }
    }
}
