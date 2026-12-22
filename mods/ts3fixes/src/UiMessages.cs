using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Messages of the HUD's notification window (docs/10500). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   tnsqueue    [92000-92002] a message that arrived while another one was open gets its own turn
    //   tnsclickinv [92003-92005] a click on the picture in a message finds an item in a chest or in another Sim's pocket
    public static partial class Fixes
    {
        const int kUmgQueue = 92000, kUmgClick = 92003;

        const BindingFlags kUmgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). UmgDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool UmgTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void UmgDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool UmgHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sUmgLists = typeof(NotificationManager).GetField("mNotifications", kUmgAll), sUmgCat = typeof(NotificationManager).GetField("mCurrentCategory", kUmgAll),
            sUmgAt = typeof(NotificationManager).GetField("mCurrentNotification", kUmgAll), sUmgOpen = typeof(NotificationManager).GetField("mOpen", kUmgAll), sUmgDelay = typeof(NotificationManager).GetField("mShowDelayTask", kUmgAll),
            sUmgTabs = typeof(NotificationManager).GetField("mTabs", kUmgAll), sUmgGlows = typeof(NotificationManager).GetField("mTabGlows", kUmgAll);
        static readonly MethodInfo sUmgGlow = typeof(NotificationManager).GetMethod("SetGlow", kUmgAll), sUmgPage = typeof(NotificationManager).GetMethod("UpdatePageInfo", kUmgAll), sUmgTimer = typeof(NotificationManager).GetMethod("StartTimeoutTask", kUmgAll);
        static readonly List<Notification> sUmgUnread = new List<Notification>();  // in order of arrival; only what is waiting, so nothing is kept alive
        delegate void UmgVoidFn();
        delegate void UmgBoolFn(bool b);
        delegate void UmgGlowFn(WindowBase win, bool visible);

        static void ApplyUiMessages()
        {
            if (ShortcutOn("tnsqueue") && UmgHave("tnsqueue", sUmgLists, "mNotifications") && UmgHave("tnsqueue", sUmgCat, "mCurrentCategory") && UmgHave("tnsqueue", sUmgAt, "mCurrentNotification") && UmgHave("tnsqueue", sUmgOpen, "mOpen")
                && UmgHave("tnsqueue", sUmgDelay, "mShowDelayTask") && UmgHave("tnsqueue", sUmgTabs, "mTabs") && UmgHave("tnsqueue", sUmgGlows, "mTabGlows") && UmgHave("tnsqueue", sUmgGlow, "SetGlow") && UmgHave("tnsqueue", sUmgPage, "UpdatePageInfo") && UmgHave("tnsqueue", sUmgTimer, "StartTimeoutTask"))
            {
                // not Add: the game has compiled it before the mod loads (docs/869)
                Patch(typeof(NotificationManager), "ShouldAddNotification", new Type[] { typeof(Notification), typeof(NotificationManager.TNSCategory) }, typeof(UmgAddHook), "ShouldHook", "ShouldOrig");
                Patch(typeof(Notification), "Show", Type.EmptyTypes, typeof(UmgShowHook), "ShowHook", "ShowOrig");
                Patch(typeof(NotificationManager), "Close", Type.EmptyTypes, typeof(UmgCloseHook), "CloseHook", "CloseOrig");
            }
            if (ShortcutOn("tnsclickinv"))
                Patch(typeof(HudModel), "OpenInventoryContainingObject", new Type[] { typeof(ObjectGuid) }, typeof(UmgClickHook), "OpenHook", "OpenOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Has the player closed the window with messages waiting? The timer only closes it when none is left.
        internal static bool UmgPlayerClosed(bool open, bool aboutToOpen) { return !open && !aboutToOpen; }

        // Which tab comes next: the one in view, then EA's order in NotificationManager.Show. -1 = nothing waits.
        internal static int UmgNextTab(int current, int[] waiting)
        {
            if (current >= 0 && current < waiting.Length && waiting[current] > 0) return current;
            for (int i = 0; i < waiting.Length; i++) if (waiting[i] > 0) return i;
            return -1;
        }

        // ---- tnsqueue ---------------------------------------------------------------------------------------------------

        public class UmgAddHook
        {
            public bool ShouldHook(Notification notification, NotificationManager.TNSCategory category)
            {
                bool r = ShouldOrig(notification, category);
                if (!r || notification == null) return r;
                try
                {
                    if (UmgPlayerClosed((bool)sUmgOpen.GetValue(this), sUmgDelay.GetValue(this) != null)) sUmgUnread.Clear();
                    sUmgUnread.Add(notification);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUmgQueue + 2]++; }
                return r;
            }
            public bool ShouldOrig(Notification notification, NotificationManager.TNSCategory category) { return true; }
        }

        // Every kind of message ends its own Show with this one.
        public class UmgShowHook
        {
            public void ShowHook()
            {
                ShowOrig();
                sUmgUnread.Remove((Notification)(object)this);
            }
            public void ShowOrig() { }
        }

        // Only the timer of the open message calls Close; the player's clicks go through OnToggleClick and HideMesssages.
        public class UmgCloseHook
        {
            public void CloseHook()
            {
                bool turned = false;
                try { turned = sUmgUnread.Count > 0 && UmgTurn((NotificationManager)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUmgQueue + 2]++; }
                if (!turned) CloseOrig();
            }
            public void CloseOrig() { }
        }

        static bool UmgTurn(NotificationManager m)
        {
            Dictionary<NotificationManager.TNSCategory, List<Notification>> lists = (Dictionary<NotificationManager.TNSCategory, List<Notification>>)sUmgLists.GetValue(m);
            NotificationManager.TNSCategory tab = (NotificationManager.TNSCategory)sUmgCat.GetValue(m);
            int at = (int)sUmgAt.GetValue(m);
            Notification now = at >= 0 && at < lists[tab].Count ? lists[tab][at] : null;
            sUmgUnread.Remove(now);
            int[] waiting = new int[(int)NotificationManager.TNSCategory.Unknown];
            for (int i = sUmgUnread.Count - 1; i >= 0; i--)
            {
                bool there = false;
                foreach (KeyValuePair<NotificationManager.TNSCategory, List<Notification>> l in lists) if (l.Value.Contains(sUmgUnread[i])) { waiting[(int)l.Key]++; there = true; break; }
                if (!there) sUmgUnread.RemoveAt(i);  // closed by its own time limit, or by the player
            }
            int to = UmgNextTab((int)tab, waiting);
            if (to < 0 || !UmgTry("tnsqueue", kUmgQueue)) return false;
            NotificationManager.TNSCategory next = (NotificationManager.TNSCategory)to;
            int page = lists[next].FindIndex(sUmgUnread.Contains);
            Notification n = lists[next][page];
            // EA's OnCategorySelect / OnRightClick
            if (now != null) now.Hide();
            sUmgCat.SetValue(m, next);
            sUmgAt.SetValue(m, page);
            foreach (KeyValuePair<NotificationManager.TNSCategory, Button> t in (Dictionary<NotificationManager.TNSCategory, Button>)sUmgTabs.GetValue(m)) t.Value.Selected = t.Key == next;
            n.Show();
            sUmgUnread.Remove(n);
            if (waiting[to] == 1) ((UmgGlowFn)Bind(typeof(UmgGlowFn), m, sUmgGlow))(((Dictionary<NotificationManager.TNSCategory, WindowBase>)sUmgGlows.GetValue(m))[next], false);
            ((UmgVoidFn)Bind(typeof(UmgVoidFn), m, sUmgPage))();
            ((UmgBoolFn)Bind(typeof(UmgBoolFn), m, sUmgTimer))(true);  // its own time
            UmgDone(n.Visible, kUmgQueue);
            return true;
        }

        // ---- tnsclickinv ------------------------------------------------------------------------------------------------

        public class UmgClickHook
        {
            public bool OpenHook(ObjectGuid objGuid)
            {
                HudModel h = (HudModel)(object)this;
                try
                {
                    IGameObject o = GameObject.GetObject<IGameObject>(objGuid);
                    Inventory inv = o != null ? Inventory.ParentInventory(o) : null;
                    IGameObject owner = inv != null ? inv.Owner : null;
                    Sim s = owner as Sim;
                    if (s != null ? s.IsSelectable && s != Sim.ActiveActor : owner != null && h.FamilyInventory == null)
                    {
                        if (!UmgTry("tnsclickinv", kUmgClick)) return OpenOrig(objGuid);
                        if (s != null) h.MoveCameraToSim(s.ObjectId);  // the item itself is in a pocket that is not on screen
                        else if (!(owner is SharedFamilyInventory)) HudModel.OpenObjectInventoryForOwner(owner);  // the family inventory opens in buy mode only
                        UmgDone(true, kUmgClick);
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUmgClick + 2]++; }
                return OpenOrig(objGuid);
            }
            public bool OpenOrig(ObjectGuid objGuid) { return false; }
        }
    }
}
