using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rolekillrelisten (tuning kRoleKillRelisten, ON by default, restores EA intent; docs/2750).
    //
    // [verified, decompiled RoleTourist, RoleExplorer, FutureHobo, TimeTravelerRole, Role, GameStates] Each of the four
    // travel-world roles subscribes its private KillSim to the static event GameStates.PreReturnHome in StartRole (the
    // role's creation and its daily start alarm) and unsubscribes in EndRole. KillSim is what takes the Sim out of the
    // role and packs a tourist-household Sim back to its MiniSimDescription (PackUpToMiniSimDescription clears the mini's
    // Instantiated flag) when the player's household leaves the world. The role and its active flag are saved; the event
    // is a plain static and is not. Role.OnLoadFixUp / RestoreRoleOnLoad only re-add the role-giver interaction. So after
    // loading a save made abroad no active role listens until its next daily start: travel home before that and the foreign
    // Sims stay full Sims in that world's save with Instantiated left true, and at home EA's readers of that flag
    // (tourist fill in RoleManagerTask, "invite over" on the phone) skip them.
    // Fix: when a world has loaded, every active role of the four types is subscribed again exactly as its StartRole does
    // (RoleTourist only in a Vacation world, EA's own condition; the others always), removing first so nothing is doubled.
    // Nothing is swapped. Only NPC role Sims are involved; nothing is teleported, faked or saved differently.
    //
    // Counters: [28744] would (switch off: an active role found unsubscribed), [28745] fixed (subscribed again),
    // [28746] errors. Check: RoleKillRelistenCheck (below).
    public static partial class Fixes
    {
        const int kRkrWould = 28744, kRkrFixed = 28745, kRkrErrors = 28746;
        const BindingFlags kRkrPriv = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static readonly FieldInfo sRkrEvent = typeof(GameStates).GetField("PreReturnHome", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sRkrActive = typeof(Role).GetField("mIsActive", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly MethodInfo sRkrTourist = typeof(RoleTourist).GetMethod("KillSim", kRkrPriv, null, Type.EmptyTypes, null);
        static readonly MethodInfo sRkrExplorer = typeof(RoleExplorer).GetMethod("KillSim", kRkrPriv, null, Type.EmptyTypes, null);
        static readonly MethodInfo sRkrHobo = typeof(FutureHobo).GetMethod("KillSim", kRkrPriv, null, Type.EmptyTypes, null);
        static readonly MethodInfo sRkrTraveler = typeof(TimeTravelerRole).GetMethod("KillSim", kRkrPriv, null, Type.EmptyTypes, null);
        static bool sRkrHooked;

        static void ApplyRoleKillRelisten()
        {
            if (!ShortcutOn("rolekillrelisten")) return;
            if (sRkrEvent == null) AppliedLog().Add("rolekillrelisten: not found: GameStates.PreReturnHome");
            if (sRkrActive == null) AppliedLog().Add("rolekillrelisten: not found: Role.mIsActive");
            if (sRkrTourist == null || sRkrExplorer == null || sRkrHobo == null || sRkrTraveler == null) AppliedLog().Add("rolekillrelisten: not found: a role's KillSim");
            if (sRkrHooked) return;
            sRkrHooked = true;
            World.OnWorldLoadFinishedEventHandler += delegate { RkrScan(); };
            RkrScan();  // ApplyTuned at the first world load runs inside that event: this load's handlers are already taken
        }

        // Pure (also used by the check): does EA's StartRole subscribe KillSim for this role type in this world?
        // kind: 1 RoleTourist, 2 RoleExplorer, 3 FutureHobo, 4 TimeTravelerRole, 0 any other role.
        internal static bool RkrEaSubscribes(int kind, WorldType w)
        {
            return kind == 1 ? w == WorldType.Vacation : kind >= 2 && kind <= 4;
        }

        // Pure: 0 = leave alone, 1 = count would (switch off), 2 = subscribe.
        internal static int RkrPlan(bool active, bool eaSubscribes, bool listed, bool on)
        {
            return !active || !eaSubscribes || listed ? 0 : on ? 2 : 1;
        }

        static int RkrKind(Role r, out MethodInfo kill)
        {
            kill = null;
            if (r is RoleTourist) { kill = sRkrTourist; return 1; }
            if (r is RoleExplorer) { kill = sRkrExplorer; return 2; }
            if (r is FutureHobo) { kill = sRkrHobo; return 3; }
            if (r is TimeTravelerRole) { kill = sRkrTraveler; return 4; }
            return 0;
        }

        // Is this role's KillSim on the event? null when the event field cannot be read.
        static bool? RkrListed(Role r)
        {
            if (sRkrEvent == null) return null;
            Delegate d = sRkrEvent.GetValue(null) as Delegate;
            if (d == null) return false;
            foreach (Delegate one in d.GetInvocationList())
                if (ReferenceEquals(one.Target, r) && one.Method.Name == "KillSim") return true;
            return false;
        }

        // One role, as its StartRole subscribes. True when it was subscribed here.
        static bool RkrRelisten(Role r, WorldType w)
        {
            MethodInfo kill;
            int kind = RkrKind(r, out kill);
            if (kind == 0 || kill == null || sRkrActive == null) return false;
            bool? listed = RkrListed(r);
            if (listed == null) return false;
            int plan = RkrPlan((bool)sRkrActive.GetValue(r), RkrEaSubscribes(kind, w), listed == true, ShortcutOn("rolekillrelisten"));
            if (plan == 0) return false;
            int[] c = PatchCounters();
            if (plan == 1) { c[kRkrWould]++; return false; }
            GameStates.TravelCallback cb = (GameStates.TravelCallback)Bind(typeof(GameStates.TravelCallback), r, kill);
            GameStates.PreReturnHome -= cb;
            GameStates.PreReturnHome += cb;
            c[kRkrFixed]++;
            return true;
        }

        // Every role of the loaded world. Never throws (it runs from the world-load event).
        static void RkrScan()
        {
            try
            {
                RoleManager rm = RoleManager.sRoleManager;
                if (rm == null || rm.mRoles == null) return;
                WorldType w = GameUtils.GetCurrentWorldType();
                foreach (List<Role> roles in rm.mRoles.Values)
                {
                    if (roles == null) continue;
                    foreach (Role r in roles)
                    {
                        if (r == null) continue;
                        try { RkrRelisten(r, w); } catch (Exception) { PatchCounters()[kRkrErrors]++; }
                    }
                }
            }
            catch (Exception) { PatchCounters()[kRkrErrors]++; }
        }

        // RoleKillRelistenCheck (harness, docs/2750).
        //   force   forced repro, any world: a throw-away RoleExplorer (EA's own parameterless constructor, never added to the
        //           RoleManager, no Sim) is marked active and left off GameStates.PreReturnHome, the state of an active role
        //           after a load; then the per-role load step runs on it. One line "rolekillrelisten force (switch off|on):
        //           ...; verdict: BROKEN|FIXED|NOBUG". The role is unsubscribed again before the step returns.
        //   result  one line "rolekillrelisten result (switch on|off): would 28744=, fixed 28745=, errors 28746=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object RoleKillRelistenCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rolekillrelisten");
            string head = "rolekillrelisten force (switch " + (on ? "on" : "off") + "): ";
            if (what == "result")
            {
                string line = "rolekillrelisten result (switch " + (on ? "on" : "off") + "): would " + kRkrWould + "=" + c[kRkrWould] + ", fixed " + kRkrFixed + "="
                    + c[kRkrFixed] + ", errors " + kRkrErrors + "=" + c[kRkrErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "rolekillrelisten <force|result>";
            bool rows = RkrEaSubscribes(1, WorldType.Vacation) && !RkrEaSubscribes(1, WorldType.Base) && !RkrEaSubscribes(1, WorldType.Future)
                && RkrEaSubscribes(2, WorldType.Vacation) && RkrEaSubscribes(3, WorldType.Future) && RkrEaSubscribes(4, WorldType.Future) && !RkrEaSubscribes(0, WorldType.Vacation)
                && RkrPlan(true, true, false, true) == 2 && RkrPlan(true, true, false, false) == 1 && RkrPlan(true, true, true, true) == 0
                && RkrPlan(false, true, false, true) == 0 && RkrPlan(true, false, false, true) == 0;
            if (sRkrEvent == null || sRkrActive == null || sRkrExplorer == null) return head + "a reflected member is missing; verdict: NOBUG";
            RoleExplorer r = (RoleExplorer)Activator.CreateInstance(typeof(RoleExplorer), true);
            sRkrActive.SetValue(r, true);
            GameStates.TravelCallback cb = (GameStates.TravelCallback)Bind(typeof(GameStates.TravelCallback), r, sRkrExplorer);
            int w0 = c[kRkrWould], f0 = c[kRkrFixed], e0 = c[kRkrErrors];
            bool before, after, twice;
            try
            {
                before = RkrListed(r) == true;
                RkrRelisten(r, GameUtils.GetCurrentWorldType());
                after = RkrListed(r) == true;
                twice = RkrRelisten(r, GameUtils.GetCurrentWorldType());  // a second pass must not subscribe (or count) again
            }
            finally { GameStates.PreReturnHome -= cb; GameStates.PreReturnHome -= cb; }
            int would = c[kRkrWould] - w0, fixd = c[kRkrFixed] - f0, err = c[kRkrErrors] - e0;
            bool gone = RkrListed(r) == false;
            string verdict = !rows || err > 0 || before || twice || !gone ? "NOBUG" : would > 0 && fixd == 0 && !after ? "BROKEN" : fixd == 1 && would == 0 && after ? "FIXED" : "NOBUG";
            return head + "rows=" + rows + ", active explorer role off the event then the load step: subscribed after=" + after + ", cleaned up=" + gone
                + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }
    }
}
