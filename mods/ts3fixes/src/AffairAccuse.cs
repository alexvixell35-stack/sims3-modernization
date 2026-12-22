using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // affairaccuse (tuning kAffairAccuse, default off; docs/2084). EA bugs [verified, decompiled RomanceVisibilityState]:
    // the "accuse of cheating" listener (CheckIfCoupleNeedsToAccuseEachOther, on kEventSimMovedToLotOfType for both Sims of
    // a couple) reads two marks EA never clears: the Cheating state of each direction (set when a Sim starts a second
    // romance; it stays after the affair ends) and the AutoPushAccuseOfCheating flags (set by "Tell About Betrayer's Other
    // Relationship"; the auto path also skips the 24 h cooldown of the chance path). So after a told-on affair the victim
    // pushes an uncancellable "Accuse of Cheating" at every lot move the couple shares, and with Betrayed up the next one
    // is EA's breakup or divorce, even long after the affair ended. EA's own menu test for the same social
    // (SocialTest.CommonCheatingTest) needs the cheater to still have more than one active romance.
    // Also: the listener's ListenerAction.Remove returns leave mSimAChangedLotListener / mSimBChangedLotListener set, so
    // RegisterToAccuseCheatingSim never adds it again while both Sims stay instantiated (a later affair is never noticed).
    // Fix (switch on, every couple; EA's body otherwise unchanged):
    //  - a direction counts only while its affair exists: EA's CommonCheatingTest, or the victim already feels betrayed and
    //    the cheater still has more than one active romance (EA's breakup path stays); a romance with a dead Sim is none;
    //  - no affair left in either direction: EA's body is not run and the listener is removed (parked); EA's own
    //    RegisterToAccuseCheatingSim adds it again at the next SetRomanceToCheating (a new affair) or Sim instantiation;
    //  - a stale direction or auto flag is hidden from EA's body for that call (restored after);
    //  - the auto flag EA used for a push is cleared after the push (one auto accusation per telling);
    //  - when EA's body returns Remove, the field of the listener that fired is cleared, so EA can add it again.
    // Yields entirely when simler90's Gameplay Core Mod is loaded (Sims3GameplaySystems references simler90Extras): it
    // replaces this method and its neighbours (docs/data/mod-method-diff.csv); nothing is patched and one line says so.
    // Counters 9950-9959 (fixes-9950): [9950] firings seen, [9951] parked (no affair), [9952] calls with a stale mark hidden,
    // [9953] auto flags cleared after a push, [9954] listener fields cleared after Remove, [9955] yielded to simler90,
    // [9956] errors, [9957] would change (switch off), 9958-9959 spare.
    public static partial class Fixes
    {
        const int kAaSeen = 9950, kAaParked = 9951, kAaMasked = 9952, kAaCleared = 9953, kAaRearm = 9954, kAaYield = 9955,
            kAaErrors = 9956, kAaWould = 9957;
        const int kAaCheating = 2;            // RomanceVisibilityStateType.Cheating
        const int kAaFlagAtoB = 2, kAaFlagBtoA = 4;  // RomanceVisibilityFlags.AutoPushAccuseOfCheatingAtoB / BtoA
        static FieldInfo sAaAB, sAaBA, sAaFlags, sAaParent, sAaLast, sAaLisA, sAaLisB;
        static MethodInfo sAaCommon, sAaCount;
        static string sAaWhy = "";

        // simler90's Gameplay Core Mod ships its own Sims3GameplaySystems that references simler90Extras
        internal static bool Simler90CoreLoaded()
        {
            try
            {
                foreach (AssemblyName an in typeof(RomanceVisibilityState).Assembly.GetReferencedAssemblies())
                    if (an.Name == "simler90Extras") return true;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "simler90Extras") return true;
            }
            catch (Exception) { }
            return false;
        }

        static void ApplyAffairAccuse()
        {
            if (Simler90CoreLoaded())
            {
                PatchCounters()[kAaYield]++;
                sAaWhy = "yielded to simler90 Core";
                AppliedLog().Add("affairaccuse: simler90 Gameplay Core Mod loaded (simler90Extras), yields: not patched");
                ShortcutLog("affairaccuse: simler90 Gameplay Core Mod loaded, yields (its own accusation code runs)");
                return;
            }
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            const BindingFlags stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = typeof(RomanceVisibilityState);
            sAaAB = t.GetField("mSimAToSimB", inst); sAaBA = t.GetField("mSimBToSimA", inst); sAaFlags = t.GetField("mFlagField", inst);
            sAaParent = t.GetField("mParent", inst); sAaLast = t.GetField("mWhenLastAccusedOfBetrayal", inst);
            sAaLisA = t.GetField("mSimAChangedLotListener", inst); sAaLisB = t.GetField("mSimBChangedLotListener", inst);
            sAaCommon = typeof(SocialTest).GetMethod("CommonCheatingTest", stat, null, new Type[] { typeof(Sim), typeof(Sim) }, null);
            sAaCount = t.GetMethod("GetActiveRomanceCount", stat, null, new Type[] { typeof(SimDescription) }, null);
            if (sAaAB == null || sAaBA == null || sAaFlags == null || sAaParent == null || sAaLast == null || sAaLisA == null || sAaLisB == null || sAaCommon == null || sAaCount == null)
            {
                sAaWhy = "members not found";
                AppliedLog().Add("affairaccuse: RomanceVisibilityState / SocialTest members not found, not patched");
                return;
            }
            Patch(typeof(RomanceVisibilityState), "CheckIfCoupleNeedsToAccuseEachOther", new Type[] { typeof(Event) }, typeof(AaHook), "CheckHook", "CheckOrig");
        }

        public static string AffairAccuseCheck(string what)
        {
            int[] c = PatchCounters();
            return "affairaccuse " + what + ": hooks=" + EpSwapCount(typeof(AaHook)) + "/1 switch=" + (ShortcutOn("affairaccuse") ? 1 : 0)
                + " simler90=" + (Simler90CoreLoaded() ? 1 : 0) + " seen=" + c[kAaSeen] + " parked=" + c[kAaParked] + " masked=" + c[kAaMasked]
                + " cleared=" + c[kAaCleared] + " rearm=" + c[kAaRearm] + " yield=" + c[kAaYield] + " would=" + c[kAaWould] + " errors=" + c[kAaErrors]
                + (sAaWhy.Length > 0 ? " note=" + sAaWhy : "");
        }

        // Romances EA counts as active although the other Sim is dead (and no playable ghost): EA's GetActiveRomanceCount does not ask,
        // and its death step can leave a widow engaged to the dead spouse (docs/2545). Nobody cheats with the dead.
        static int AaDeadRomances(SimDescription d)
        {
            int n = 0;
            foreach (Relationship r in Relationship.Get(d))
            {
                SimDescription o = r == null ? null : r.GetOtherSimDescription(d);
                if (o != null && o.IsDead && !o.IsPlayableGhost && r.AreRomantic()) n++;
            }
            return n;
        }

        // the betrayer's affair still exists, as EA's menu test asks it (or EA's betrayed breakup path applies)
        static bool AaOngoing(Sim betrayer, Sim victim)
        {
            int dead = AaDeadRomances(betrayer.SimDescription);
            if (dead > 0 && (int)sAaCount.Invoke(null, new object[] { betrayer.SimDescription }) - dead <= 1) return false;
            if ((bool)sAaCommon.Invoke(null, new object[] { betrayer, victim })) return true;
            BuffBetrayed.BuffInstanceBetrayed inst;
            return BuffBetrayed.DoesSimFeelBetrayed(victim, betrayer.SimDescription, out inst)
                && (int)sAaCount.Invoke(null, new object[] { betrayer.SimDescription }) - dead > 1;
        }

        static void AaSet(FieldInfo f, object self, int v) { f.SetValue(self, Enum.ToObject(f.FieldType, v)); }
        static int AaGet(FieldInfo f, object self) { return Convert.ToInt32(f.GetValue(self)); }

        public class AaHook
        {
            public ListenerAction CheckHook(Event e)
            {
                object self = this;
                int[] c = PatchCounters();
                int decision = AffairAccuseCore.kEa, ab = 0, ba = 0, flags = 0;
                long lastBefore = 0;
                bool on = false, applied = false;
                try
                {
                    on = ShortcutOn("affairaccuse");
                    if (GameStates.IsLiveState)
                    {
                        Relationship r = sAaParent.GetValue(self) as Relationship;
                        Sim sa = r != null && r.SimDescriptionA != null ? r.SimDescriptionA.CreatedSim : null;
                        Sim sb = r != null && r.SimDescriptionB != null ? r.SimDescriptionB.CreatedSim : null;
                        LTRData d = r != null ? LTRData.Get(r.LTR.CurrentLTR) : null;
                        if (sa != null && sb != null && d != null && d.IsRomantic)  // else EA's own checks return Remove
                        {
                            c[kAaSeen]++;
                            ab = AaGet(sAaAB, self); ba = AaGet(sAaBA, self); flags = AaGet(sAaFlags, self);
                            bool aCheats = ab == kAaCheating, bCheats = ba == kAaCheating;
                            bool autoAtoB = (flags & kAaFlagAtoB) != 0, autoBtoA = (flags & kAaFlagBtoA) != 0;
                            if (aCheats || bCheats)
                                decision = AffairAccuseCore.Decide(aCheats, bCheats, aCheats || autoBtoA ? AaOngoing(sa, sb) : false,
                                    bCheats || autoAtoB ? AaOngoing(sb, sa) : false, autoAtoB, autoBtoA);
                            if (decision != AffairAccuseCore.kEa && !on) { c[kAaWould]++; decision = AffairAccuseCore.kEa; }
                        }
                    }
                }
                catch (Exception) { c[kAaErrors]++; decision = AffairAccuseCore.kEa; }

                if (on && decision == AffairAccuseCore.kPark)
                {
                    c[kAaParked]++;
                    AaClearFired(self, e);
                    return ListenerAction.Remove;
                }
                try
                {
                    if (on && decision != AffairAccuseCore.kEa)
                    {
                        if ((decision & AffairAccuseCore.kMaskA) != 0) AaSet(sAaAB, self, 1);  // Virtuous for this call
                        if ((decision & AffairAccuseCore.kMaskB) != 0) AaSet(sAaBA, self, 1);
                        int hidden = flags;
                        if ((decision & AffairAccuseCore.kMaskAutoAtoB) != 0) hidden &= ~kAaFlagAtoB;
                        if ((decision & AffairAccuseCore.kMaskAutoBtoA) != 0) hidden &= ~kAaFlagBtoA;
                        AaSet(sAaFlags, self, hidden);
                        applied = true;
                        c[kAaMasked]++;
                    }
                    if (on) lastBefore = ((Sims3.Gameplay.Utilities.DateAndTime)sAaLast.GetValue(self)).Ticks;
                }
                catch (Exception) { c[kAaErrors]++; }

                ListenerAction res = ListenerAction.Keep;
                try { res = CheckOrig(e); }
                finally
                {
                    try
                    {
                        if (applied)
                        {
                            if ((decision & AffairAccuseCore.kMaskA) != 0 && AaGet(sAaAB, self) == 1) AaSet(sAaAB, self, ab);
                            if ((decision & AffairAccuseCore.kMaskB) != 0 && AaGet(sAaBA, self) == 1) AaSet(sAaBA, self, ba);
                            AaSet(sAaFlags, self, (AaGet(sAaFlags, self) & ~(kAaFlagAtoB | kAaFlagBtoA)) | (flags & (kAaFlagAtoB | kAaFlagBtoA)));
                        }
                        if (on)
                        {
                            int now = AaGet(sAaFlags, self);
                            bool visAtoB = (now & kAaFlagAtoB) != 0 && (decision & AffairAccuseCore.kMaskAutoAtoB) == 0;
                            bool visBtoA = (now & kAaFlagBtoA) != 0 && (decision & AffairAccuseCore.kMaskAutoBtoA) == 0;
                            bool pushed = ((Sims3.Gameplay.Utilities.DateAndTime)sAaLast.GetValue(self)).Ticks != lastBefore;
                            int used = AffairAccuseCore.UsedAutoFlag(pushed, visAtoB, visBtoA);
                            if (used == AffairAccuseCore.kMaskAutoAtoB) { AaSet(sAaFlags, self, now & ~kAaFlagAtoB); c[kAaCleared]++; }
                            else if (used == AffairAccuseCore.kMaskAutoBtoA) { AaSet(sAaFlags, self, now & ~kAaFlagBtoA); c[kAaCleared]++; }
                            if (res == ListenerAction.Remove) AaClearFired(self, e);
                        }
                    }
                    catch (Exception) { c[kAaErrors]++; }
                }
                return res;
            }
            public ListenerAction CheckOrig(Event e) { return ListenerAction.Keep; } // receives RomanceVisibilityState.CheckIfCoupleNeedsToAccuseEachOther
        }

        // the listener that fired is the one whose target is the event's actor; clearing its field lets EA's
        // RegisterToAccuseCheatingSim add it again (the tracker drops it on our Remove; we never call RemoveListener here)
        static void AaClearFired(object self, Event e)
        {
            try
            {
                object actor = e != null ? (object)e.Actor : null;
                if (actor == null) return;
                EventListener la = sAaLisA.GetValue(self) as EventListener, lb = sAaLisB.GetValue(self) as EventListener;
                if (la != null && object.ReferenceEquals(la.TargetObject, actor)) { sAaLisA.SetValue(self, null); PatchCounters()[kAaRearm]++; }
                else if (lb != null && object.ReferenceEquals(lb.TargetObject, actor)) { sAaLisB.SetValue(self, null); PatchCounters()[kAaRearm]++; }
            }
            catch (Exception) { PatchCounters()[kAaErrors]++; }
        }
    }
}
