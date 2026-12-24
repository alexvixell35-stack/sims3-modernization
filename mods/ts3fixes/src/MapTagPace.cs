using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/610 §5.
    // tagpace (tuning kTagPace): the map tags are looked at when it matters. EA's task tests five tags a pass, whatever the view; it
    // ends at the first tag that is added or removed, and maptagtaskalive starts it again, so since then it goes on all the time: 408 passes
    // a second at normal speed, 2000 tags, 18.4 of the 169 ms a second of all script tasks, 2.1 with the switch [measured: Icopolis, on/off in one run, task totals],
    // and each change tests all tags in one pass.
    // Outside the map view EA's rule (FilterCull) shows only the tags of the selected Sim, its work and home, Sims of interest and
    // opportunity Sims, and those with AlwaysShow. So in live mode these and the shown ones are tested ten times a second, and of the
    // others a hundred a second, only for AlwaysShow and a new type. A change makes the list again, it does not test it at once.
    // In the map view and outside live mode: EA's pace and tests (a change: all at once). Needs maptagtaskalive.
    // queuepace (tuning kQueuePace): the row of interactions compares itself with the Sim's queue on every tick; now ten times a
    // second. New and removed interactions (mFullUpdate), dragging and moving icons are drawn at once as before.
    public static partial class Fixes
    {
        delegate bool TpFilter(IMapTag tag);
        delegate bool TpCamera(IMapTag tag, ref bool stick);
        delegate void TpShow(IMapTag tag, bool stick);
        delegate void TpHide(IMapTag tag);
        delegate void TpBounds(float value);

        static readonly int kSwTagPace = SwSlot("tagpace"), kSwQueuePace = SwSlot("queuepace");
        static MethodInfo sTpFilterM, sTpCameraM, sTpShowM, sTpHideM;
        static FieldInfo sTpVisibleF, sTpCollideF, sTpWatchF, sIqMovingF;
        static TpBounds sTpBounds;
        static MapTagController sTpOf;
        static TpFilter sTpFilter;
        static TpCamera sTpCamera;
        static TpShow sTpShow;
        static TpHide sTpHide;
        static Dictionary<IMapTag, MapTagWin> sTpVisible;
        static int sTpMost = 30;
        static uint sIqAt;
        static readonly float[] sTpOutside = new float[256];   // MapTagData.AllowedBoundsOutside by type
        static bool sTpReady, sTpEa;   // sTpEa = EA's walk is running
        static uint sTpLooks;

        static void ApplyTagPace()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type ctl = typeof(MapTagController);
            sTpFilterM = ctl.GetMethod("FilterCull", any); sTpCameraM = ctl.GetMethod("CameraCull", any);
            sTpShowM = ctl.GetMethod("ShowTag", any); sTpHideM = ctl.GetMethod("HideTag", any);
            sTpVisibleF = ctl.GetField("mVisibleMapTags", any); sTpCollideF = ctl.GetField("mbRunCollisions", any);
            sTpWatchF = typeof(MapTagWin).GetField("mHideStopwatch", any);
            PropertyInfo bounds = ctl.GetProperty("AllowedBoundsOutsideScreen", any);
            MethodInfo set = bounds != null ? bounds.GetSetMethod(true) : null;
            if (set != null) sTpBounds = (TpBounds)Delegate.CreateDelegate(typeof(TpBounds), set);
            FieldInfo most = ctl.GetField("kMaxNumMaptagsToDisplay", any);
            if (most != null) sTpMost = (int)most.GetValue(null);
            sTpReady = sTpFilterM != null && sTpCameraM != null && sTpShowM != null && sTpHideM != null && sTpVisibleF != null && sTpCollideF != null &&
                       sTpWatchF != null && sTpBounds != null && sMtkCtl != null && sMtkForce != null;
            if (!sTpReady) AppliedLog().Add("tagpace: a member of MapTagController is missing, EA's walk stays");
            Type queue = typeof(SimInfo).Assembly.GetType("Sims3.UI.Hud.InteractionQueue");
            sIqMovingF = queue != null ? queue.GetField("mMoving", any) : null;
            if (sIqMovingF != null) Patch(queue, "UpdateQueue", new Type[0], typeof(QueuePaceHook), "QueueHook", "QueueOrig");
            else AppliedLog().Add("queuepace: Sims3.UI.Hud.InteractionQueue.mMoving is missing");
        }

        // EA's walk ends only at a change: one is made up when the switch goes on.
        static void TpTakeOver()
        {
            MapTagController ctl = MapTagController.Instance;
            if (ctl != null && TpOn()) { sTpEa = false; sMtkForce.SetValue(ctl, true); }
        }

        static bool TpOn() { return sTpReady && SwOn(kSwTagPace) && ShortcutOn("maptagtaskalive"); }

        static void TpBind(MapTagController ctl)
        {
            if (!ReferenceEquals(sTpOf, ctl))
            {
                sTpFilter = (TpFilter)Bind(typeof(TpFilter), ctl, sTpFilterM);
                sTpCamera = (TpCamera)Bind(typeof(TpCamera), ctl, sTpCameraM);
                sTpShow = (TpShow)Bind(typeof(TpShow), ctl, sTpShowM);
                sTpHide = (TpHide)Bind(typeof(TpHide), ctl, sTpHideM);
                sTpOf = ctl;
            }
            sTpVisible = (Dictionary<IMapTag, MapTagWin>)sTpVisibleF.GetValue(ctl);
            foreach (KeyValuePair<MapTagType, MapTagController.MapTagData> d in MapTagController.sSpreadsheetData)
                if ((uint)(int)d.Key < 256u) sTpOutside[(int)d.Key] = d.Value.AllowedBoundsOutside;
        }

        // Pure: the types that FilterCull lets through outside the map view.
        internal static bool TpNear(MapTagType type)
        {
            return type == MapTagType.SelectedSim || type == MapTagType.Work || type == MapTagType.HomeLot || type == MapTagType.SimOfInterest;
        }

        // The body of EA's walk for one tag. shown = tags shown so far in this round. Returns true when the tag is shown.
        static bool TpTest(IMapTag tag, bool map, int shown)
        {
            MapTagType type = tag.TagType;
            float outside = (uint)(int)type < 256u ? sTpOutside[(int)type] : 0f;
            bool always = tag.AlwaysShow, stick = always || outside > 1f, selected = type == MapTagType.SelectedSim;
            sTpBounds(outside);
            MapTagWin win;
            sTpVisible.TryGetValue(tag, out win);
            bool show = shown < sTpMost && tag.IsActive && (always || ((!tag.IsSimInContainer || (selected && !map)) && sTpFilter(tag) && sTpCamera(tag, ref stick)));
            if (show)
            {
                if (selected && win != null && !map) ((StopWatch)sTpWatchF.GetValue(win)).Stop();
                sTpShow(tag, stick);
                if (win == null) sTpVisible.TryGetValue(tag, out win);
            }
            else if (selected && win != null && !map)
            {
                StopWatch watch = (StopWatch)sTpWatchF.GetValue(win);
                if (!watch.IsRunning()) watch.Restart();
                else if (watch.GetElapsedTimeFloat() > 2f) { watch.Stop(); sTpHide(tag); }
            }
            else if (win != null) sTpHide(tag);
            if (win != null) UIManager.SetMapTagStickToScreenBounds(win, stick);
            return show;
        }

        static void TpCollide(MapTagController ctl)
        {
            if (!(bool)sTpCollideF.GetValue(ctl)) return;
            for (int i = 0; i < 10; i++) UIManager.UpdateMapTags();
            sTpCollideF.SetValue(ctl, false);
        }

        // Returns on EA's exits (the caller waits a pass and comes back) and when the switch goes off.
        static void TpRounds(object task)
        {
            MapTagController ctl = sMtkCtl.GetValue(task) as MapTagController;
            if (ctl == null) return;
            TpBind(ctl);
            IMapTag[] tags = null;
            bool[] near = null;
            int at = 0, shown = 0;
            uint pass = 0;
            bool wasMap = false;
            uint due = 0;
            while (true)
            {
                if (tags != null && !wasMap && unchecked((int)(SrcNowUs() - due)) < 0) { Simulator.Sleep(0u); continue; }   // live mode: a look every 25 ms
                due = SrcNowUs() + 25000u;
                if (!TpOn() || !(bool)sMtkActive.GetValue(ctl) || MtkModelNull()) return;
                List<IMapTag> list = sMtkList.GetValue(ctl) as List<IMapTag>;
                if (list == null) return;
                bool force = (bool)sMtkForce.GetValue(ctl), map = CameraController.IsMapViewModeEnabled() || !GameStates.IsLiveState;
                if (tags == null || force || map != wasMap || at >= tags.Length)
                {
                    if (tags == null || force || map != wasMap || map)
                    {
                        tags = list.ToArray();
                        near = new bool[tags.Length];
                        for (int i = 0; !map && i < tags.Length; i++) near[i] = TpNear(tags[i].TagType) || tags[i] is IOpportunityMapTag || sTpVisible.ContainsKey(tags[i]);
                    }
                    at = shown = 0;
                    wasMap = map;
                }
                if (map)
                {
                    for (int n = force ? tags.Length : 5; n > 0 && at < tags.Length; n--, at++) if (TpTest(tags[at], CameraController.IsMapViewModeEnabled(), shown)) shown++;
                    if (at >= tags.Length) TpCollide(ctl);
                }
                else
                {
                    if ((pass & 3) == 0 || force)
                    {
                        for (int i = 0; i < tags.Length; i++) if (near[i]) near[i] = TpTest(tags[i], false, 0) || TpNear(tags[i].TagType) || tags[i] is IOpportunityMapTag;
                        TpCollide(ctl);
                    }
                    if ((pass & 1) == 1)
                        for (int n = 5; n > 0 && at < tags.Length; at++)
                        {
                            if (near[at]) continue;
                            n--;
                            if (tags[at].AlwaysShow || TpNear(tags[at].TagType)) near[at] = true;   // tested with the next group
                            else if ((++sTpLooks & 15) == 0 && sTpFilter(tags[at])) near[at] = true;   // EA's own rule, in case a mod widens it
                        }
                }
                if (force) sMtkForce.SetValue(ctl, false);
                pass++;
                Simulator.Sleep(0u);
            }
        }

        public class QueuePaceHook
        {
            public void QueueHook()
            {
                if (sTpEa) TpTakeOver();
                if (SwOn(kSwQueuePace) && !(bool)sIqMovingF.GetValue(this))
                {
                    uint now = SrcNowUs();
                    if (unchecked(now - sIqAt) < 100000u) return;
                    sIqAt = now;
                }
                QueueOrig();
            }
            public void QueueOrig() { } // receives InteractionQueue.UpdateQueue's original body
        }
    }
}
