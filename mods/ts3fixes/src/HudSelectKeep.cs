using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // hudselectkeep (tuning kHudSelectKeep, default off; UI only, no game state). EA's HUD follows the selected Sim through one
    // EventTracker listener, HudModel.OnSelectedSimChanged on kEventSimSelected. EventTracker.ProcessEvent runs each listener in
    // try { } catch (Exception) { RemoveListener }: a listener that throws once is dropped for the rest of the session, with no
    // script error. OnSelectedSimChanged adds its handlers to the new Sim's SkillManager, SocialComponent, CareerManager and
    // OccultManager with no null check, while its own removal side checks exactly those members (and the InteractionQueue)
    // first. Sim.Dispose sets mSocialComponent and mInteractionQueue to null and SimDescription.Dispose sets CareerManager to
    // null; SimDescription.Fixup / ImportContent create SkillManager, CareerManager and OccultManager when they are missing. A
    // selection event for a Sim in that state (a Sim destroyed and created again while selected: a mod's reset) throws before the
    // household re-bind, the Sim list and SimChanged. From then on no selection reaches the HUD: the funds stay hidden
    // (PuckController shows them only from a SimChanged with a valid Sim) until the world is loaded again (player log 1210c).
    // Fix (hook installed only when the switch is on at load): when EA's handler throws, finish what it did not do, each step
    // guarded on its own: the selected Sim's handlers (each only when its source is there, -= before +=, so nothing is added
    // twice), EA's two refresh calls, the household handlers, the Sim list, SimChanged / HouseholdChanged /
    // CurrentSimInventoryOwnerChanged and the phone icon; then return Keep so EventTracker keeps the listener. The job music
    // hand-over (Occupation.UpdateJobAudio with the old Sim's job) is not repeated. Log once a session:
    // "hudselectkeep: selection listener threw <type> for <Sim>, null <members>, at <frame>; listener kept, HUD re-bound".
    // Counters [8820] listener kept after a throw, [8821] re-bind steps that failed again, [8822] throws passed on (switch off
    // at run time). Check: HudSelectKeepCheck (repro hudselectkeep-check).
    public static partial class Fixes
    {
        const BindingFlags kHskFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static bool sHskReady, sHskLogged;
        static FieldInfo sHskSaved, sHskHousehold, sHskList, sHskSimChanged, sHskHhChanged, sHskInvChanged, sHskListener;
        static MethodInfo sHskClear, sHskInfo;

        static void ApplyHudSelectKeep()
        {
            if (!ShortcutOn("hudselectkeep")) return;  // the hook is installed only when the switch is on at load
            ApplySelectListenKeep();  // SelectListenKeep.cs: the six sibling UI selection listeners, same switch
            Type t = typeof(HudModel);
            sHskSaved = t.GetField("mSavedCurrentSim", kHskFlags);
            sHskHousehold = t.GetField("mCurrentHousehold", kHskFlags);
            sHskList = t.GetField("mSimList", kHskFlags);
            sHskSimChanged = t.GetField("SimChanged", kHskFlags);
            sHskHhChanged = t.GetField("HouseholdChanged", kHskFlags);
            sHskInvChanged = t.GetField("CurrentSimInventoryOwnerChanged", kHskFlags);
            sHskListener = t.GetField("mOnSelectedSimChangedEvent", kHskFlags);
            sHskClear = t.GetMethod("ClearSimList", kHskFlags, null, Type.EmptyTypes, null);
            sHskInfo = t.GetMethod("CreateSimInfo", kHskFlags, null, new Type[] { typeof(SimDescription) }, null);
            bool members = sHskSaved != null && sHskSaved.FieldType == typeof(Sim) && sHskHousehold != null && sHskHousehold.FieldType == typeof(Household)
                && sHskList != null && sHskList.FieldType == typeof(List<SimInfo>) && sHskSimChanged != null && sHskSimChanged.FieldType == typeof(SimChangedCallback)
                && sHskHhChanged != null && sHskHhChanged.FieldType == typeof(HouseholdChangedCallback)
                && sHskInvChanged != null && sHskInvChanged.FieldType == typeof(InventoryOwnerChangedCallback)
                && sHskListener != null && sHskClear != null && sHskInfo != null;
            sHskReady = members && Patch(typeof(HudModel), "OnSelectedSimChanged", new Type[] { typeof(Event) }, typeof(HskHook), "SelHook", "SelOrig");
            if (!sHskReady) AppliedLog().Add("hudselectkeep: off (HudModel members " + members + ")");
        }

        // The hook runs with the HudModel as `this` (the swap puts it in place of OnSelectedSimChanged).
        public class HskHook
        {
            public ListenerAction SelHook(Event e)
            {
                try { return SelOrig(e); }
                catch (Exception ex)
                {
                    if (!sHskReady || !ShortcutOn("hudselectkeep")) { PatchCounters()[8822]++; throw; }
                    HskKeep((HudModel)(object)this, e, ex);
                    return ListenerAction.Keep;
                }
            }
            public ListenerAction SelOrig(Event e) { return ListenerAction.Keep; } // receives HudModel.OnSelectedSimChanged's original body
        }

        static void HskKeep(HudModel m, Event e, Exception ex)
        {
            int[] c = PatchCounters();
            c[8820]++;
            Sim sim = e != null ? e.Actor as Sim : null;
            SimDescription d = sim != null ? sim.SimDescription : null;
            string failed = null;
            if (sim != null)
            {
                HskStep(delegate { sHskSaved.SetValue(m, sim); }, "mSavedCurrentSim", ref failed);
                HskSub(m, d != null ? d.SkillManager : null, "SkillsChanged", "OnSkillChanged", ref failed);
                HskSub(m, sim.SocialComponent, "SocializingUICallback", "OnRelationshipChanged", ref failed);
                CareerManager cm = d != null ? d.CareerManager : null;
                HskSub(m, cm, "CareerUpdated", "OnCareerUpdated", ref failed);
                HskSub(m, cm, "UpdateJobTracker", "OnJobTrackingUpdate", ref failed);
                HskSub(m, cm, "CareerPerformanceChanged", "OnCareerPerformanceChanged", ref failed);
                HskSub(m, d != null ? d.OccultManager : null, "OccultUpdated", "OnOccultUpdated", ref failed);
                HskSub(m, d != null ? d.TraitManager : null, "OnRewardTraitsChanged", "OnRewardTraitsChanged", ref failed);
                HskSub(m, d, "OnLifetimeHappinessChanged", "OnLifetimePointsChanged", ref failed);
                HskSub(m, d, "OnTraitToDisplayUpdated", "OnTraitUseUpdated", ref failed);
                HskSub(m, sim.InteractionQueue, "QueueChanged", "OnInteractionQueueDirtied", ref failed);
                HskSub(m, sim, "PostureChanged", "OnPostureChanged", ref failed);
            }
            HskStep(delegate { HskCall(m, "OnRewardTraitsChanged"); }, "OnRewardTraitsChanged", ref failed);
            HskStep(delegate { HskCall(m, "OnLifetimePointsChanged"); }, "OnLifetimePointsChanged", ref failed);

            // the household: EA's handlers move from the old one to the Sim's (none for a deselect), then the Sim list
            Household hh = sim != null ? sim.Household : null;
            Household old = sHskHousehold.GetValue(m) as Household;
            if (old != null && old != hh)
            {
                HskSub(m, old, "HouseholdSimsChanged", null, ref failed);
                HskSub(m, old, "FamilyFundsChanged", null, ref failed);
                HskSub(m, old, "AncientCoinCountChanged", null, ref failed);
            }
            HskStep(delegate { sHskHousehold.SetValue(m, hh); }, "mCurrentHousehold", ref failed);
            HskSub(m, hh, "HouseholdSimsChanged", "OnHouseholdSimChanged", ref failed);
            HskSub(m, hh, "FamilyFundsChanged", "OnFamilyFundsChanged", ref failed);
            HskSub(m, hh, "AncientCoinCountChanged", "OnFamilyAncientCoinCountChanged", ref failed);
            HskStep(delegate { HskSimList(m, hh); }, "mSimList", ref failed);

            ObjectGuid id = sim != null ? sim.ObjectId : ObjectGuid.InvalidObjectGuid;
            HskStep(delegate { SimChangedCallback cb = sHskSimChanged.GetValue(m) as SimChangedCallback; if (cb != null) cb(id); }, "SimChanged", ref failed);
            HskStep(delegate { HouseholdChangedCallback cb = sHskHhChanged.GetValue(m) as HouseholdChangedCallback; if (cb != null) cb(Sims3.UI.Hud.HouseholdEvent.NewHousehold, ObjectGuid.InvalidObjectGuid); }, "HouseholdChanged", ref failed);
            HskStep(delegate { InventoryOwnerChangedCallback cb = sHskInvChanged.GetValue(m) as InventoryOwnerChangedCallback; if (cb != null) cb(sim != null ? m.CurrentSimInventory : null); }, "CurrentSimInventoryOwnerChanged", ref failed);
            if (sim != null && sim.Inventory != null) HskStep(delegate { HskPhone(m, sim); }, "UpdateCellPhoneIcon", ref failed);

            if (sHskLogged) return;
            sHskLogged = true;
            string who = sim != null ? sim.FullName : e != null && e.Actor != null ? e.Actor.GetType().Name : "no Sim";
            DiagLine("hudselectkeep: selection listener threw " + ex.GetType().Name + " for " + who + ", null " + HskNulls(sim, d)
                + ", at " + HskFrame(ex) + "; listener kept, HUD re-bound" + (failed != null ? " (step failed again: " + failed + ")" : ""));
        }

        delegate void HskAction();

        static void HskStep(HskAction a, string what, ref string failed)
        {
            try { a(); }
            catch (Exception x) { PatchCounters()[8821]++; if (failed == null) failed = what + " " + x.GetType().Name; }
        }

        // -= then += of EA's handler on src's event (handler null: -= of the handler with the event's name prefix "On" + name)
        static void HskSub(HudModel m, object src, string ev, string handler, ref string failed)
        {
            if (src == null) return;
            try
            {
                EventInfo ei = src.GetType().GetEvent(ev);
                Type dt = ei.EventHandlerType;
                ParameterInfo[] ps = dt.GetMethod("Invoke").GetParameters();
                Type[] sig = new Type[ps.Length];
                for (int i = 0; i < ps.Length; i++) sig[i] = ps[i].ParameterType;
                string name = handler != null ? handler : HskHouseholdHandler(ev);
                MethodInfo h = typeof(HudModel).GetMethod(name, kHskFlags, null, sig, null);
                Delegate dl = Bind(dt, m, h);
                ei.RemoveEventHandler(src, dl);
                if (handler != null) ei.AddEventHandler(src, dl);
            }
            catch (Exception x) { PatchCounters()[8821]++; if (failed == null) failed = ev + " " + x.GetType().Name; }
        }

        static string HskHouseholdHandler(string ev)
        {
            switch (ev)
            {
                case "HouseholdSimsChanged": return "OnHouseholdSimChanged";
                case "FamilyFundsChanged": return "OnFamilyFundsChanged";
                default: return "OnFamilyAncientCoinCountChanged";
            }
        }

        static void HskCall(HudModel m, string name)
        {
            typeof(HudModel).GetMethod(name, kHskFlags, null, Type.EmptyTypes, null).Invoke(m, null);
        }

        // EA's list: every current member but NPC roommates, sorted
        static void HskSimList(HudModel m, Household hh)
        {
            sHskClear.Invoke(m, null);
            List<SimInfo> list = (List<SimInfo>)sHskList.GetValue(m);
            if (hh == null || hh.CurrentMembers == null || list == null) return;
            int n = hh.CurrentMembers.Count;
            for (int i = 0; i < n; i++)
            {
                SimDescription sd = hh.CurrentMembers[i].mSimDescription;
                if (Household.RoommateManager.IsNPCRoommate(sd)) continue;
                SimInfo info = sHskInfo.Invoke(m, new object[] { sd }) as SimInfo;
                if (info != null) list.Add(info);
            }
            list.Sort();
        }

        static void HskPhone(HudModel m, Sim sim)
        {
            IPhoneFuture future = sim.Inventory.Find<IPhoneFuture>();
            IPhoneSmart smart = sim.Inventory.Find<IPhoneSmart>();
            if (future != null && smart != null) m.UpdateCellPhoneIcon(PhoneType.FuturePhone, (int)smart.GetPhoneSkin(), smart.IsBroken);
            else if (smart != null) m.UpdateCellPhoneIcon(PhoneType.SmartPhone, (int)smart.GetPhoneSkin(), smart.IsBroken);
            else m.UpdateCellPhoneIcon(PhoneType.CellPhone, 0, false);
        }

        static string HskNulls(Sim sim, SimDescription d)
        {
            if (sim == null) return "-";
            string s = "";
            if (d == null) s += " SimDescription";
            else
            {
                if (d.SkillManager == null) s += " SkillManager";
                if (d.CareerManager == null) s += " CareerManager";
                if (d.OccultManager == null) s += " OccultManager";
                if (d.TraitManager == null) s += " TraitManager";
            }
            if (sim.SocialComponent == null) s += " SocialComponent";
            if (sim.InteractionQueue == null) s += " InteractionQueue";
            if (sim.Inventory == null) s += " Inventory";
            return s.Length == 0 ? "none" : s.Substring(1);
        }

        static string HskFrame(Exception ex)
        {
            string st = null;
            try { st = ex.StackTrace; } catch (Exception) { }
            if (string.IsNullOrEmpty(st)) return "?";
            st = st.TrimStart();
            int nl = st.IndexOf('\n');
            return (nl > 0 ? st.Substring(0, nl) : st).Trim();
        }

        // Repro (hudselectkeep-check): "arm <expect fixed|expect broken>" sends EA's deselect event, then the selected Sim's
        // selection event with its SocialComponent hidden for that one synchronous call (restored in a finally), the state a Sim
        // destroyed while selected is in. "expect fixed": the HUD's listener is still registered and bound to the Sim's household
        // (FamilyFundsChanged), and a plain re-select still reaches it. "expect broken": the listener is gone and the HUD stays
        // unbound. Run the fixed arm first: the broken arm leaves the HUD dead until the world is loaded again.
        public static object HudSelectKeepCheck(string what)
        {
            if (what == "siblings arm expect fixed" || what == "siblings arm expect broken") return SlkCheck(what == "siblings arm expect fixed");
            if (what != "arm expect fixed" && what != "arm expect broken") return "hudselectkeep <[siblings ]arm expect fixed|[siblings ]arm expect broken>";
            bool want = what == "arm expect fixed";
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null || sim.Household == null) throw new InvalidOperationException("hudselectkeep check: no selected Sim with a household");
            HudModel m = Responder.Instance != null ? Responder.Instance.HudModel as HudModel : null;
            if (m == null) throw new InvalidOperationException("hudselectkeep check: no HudModel");
            FieldInfo sc = typeof(Sim).GetField("mSocialComponent", kHskFlags);
            FieldInfo lf = typeof(HudModel).GetField("mOnSelectedSimChangedEvent", kHskFlags);
            FieldInfo hf = typeof(HudModel).GetField("mCurrentHousehold", kHskFlags);
            if (sc == null || lf == null || hf == null) throw new InvalidOperationException("hudselectkeep check: EA members missing");
            EventListener listener = lf.GetValue(m) as EventListener;
            if (listener == null || !HskRegistered(listener)) throw new InvalidOperationException("hudselectkeep check: the HUD's selection listener is already gone (run the fixed arm first, in a fresh load)");
            int kept = PatchCounters()[8820];
            EventTracker.SendEvent(EventTypeId.kEventSimSelected, null, sim);  // EA's deselect (PlumbBob.DoSelectActor(null))
            object social = sc.GetValue(sim);
            sc.SetValue(sim, null);
            try { EventTracker.SendEvent(EventTypeId.kEventSimSelected, sim, null); }
            finally { sc.SetValue(sim, social); }
            bool alive = HskRegistered(listener);
            bool bound = hf.GetValue(m) == sim.Household && HskFundsBound(sim.Household, m);
            if (alive) PlumbBob.ForceSelectActor(sim);  // a plain re-select reaches the HUD again
            string line = "listener " + (alive ? "kept" : "gone") + ", household " + (bound ? "bound" : "unbound") + ", kept " + (PatchCounters()[8820] - kept)
                + " (switch " + ShortcutOn("hudselectkeep") + ", hook " + sHskReady + ")";
            bool ok = want ? alive && bound && PatchCounters()[8820] > kept : !alive && !bound;
            if (!ok) throw new InvalidOperationException("hudselectkeep " + what + ": wrong outcome; " + line);
            return "as expected; " + line;
        }

        static bool HskRegistered(EventListener l)
        {
            FieldInfo f = typeof(EventTracker).GetField("mListeners", kHskFlags);
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all = f != null && EventTracker.Instance != null
                ? f.GetValue(EventTracker.Instance) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>> : null;
            if (all == null) throw new InvalidOperationException("hudselectkeep check: EventTracker.mListeners missing");
            foreach (Dictionary<ulong, List<EventListener>> byKey in all.Values)
                foreach (List<EventListener> list in byKey.Values)
                    if (list.Contains(l)) return true;
            return false;
        }

        static bool HskFundsBound(Household hh, HudModel m)
        {
            FieldInfo f = typeof(Household).GetField("FamilyFundsChanged", kHskFlags);
            Delegate d = f != null ? f.GetValue(hh) as Delegate : null;
            if (d == null) return false;
            foreach (Delegate x in d.GetInvocationList()) if (x.Target == (object)m) return true;
            return false;
        }
    }
}
