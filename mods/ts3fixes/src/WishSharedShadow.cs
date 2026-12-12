using System;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/924 M7.2 shadow (log only): reflect_call Ts3Fixes.Fixes.WishSharedShadow "on" | "off" | "top". While on, the shared
    // wish feedback hook (Wishes86.cs W86FeedbackHook) hands every EA feedback call to WishSharedShadowCore: the key, the
    // answer, its time and whether the node's own progress changed. Off: one static read per call. Changes no game state.
    // shortcut: MiscData is compared by reference, so a check that edits the object in place is not seen as stateful; upgrade
    // if a shareable primitive turns out to keep its progress there.
    public static partial class Fixes
    {
        internal static bool sWssOn;
        static readonly WishSharedShadowCore sWss = new WishSharedShadowCore();
        static long sWssErrors;

        public static string WishSharedShadow(string mode)
        {
            if (mode == "on") { sWss.Reset(); sWssErrors = 0; sWssOn = true; return "wishsharedshadow: on"; }
            if (mode == "off") { sWssOn = false; return "wishsharedshadow: off"; }
            return sWss.Format(12) + (sWssErrors > 0 ? " | errors " + sWssErrors : "");
        }

        internal struct WssSnap { public float Count; public int Data; public object Misc; public uint T0; }

        internal static WssSnap WssBefore(ActiveDreamNode n)
        {
            WssSnap s = new WssSnap();
            s.Count = n.InternalCount; s.Data = n.DataListCount; s.Misc = n.MiscData; s.T0 = SrcNowUs();
            return s;
        }

        internal static void WssAfter(ActiveDreamNode n, Event e, bool done, WssSnap s)
        {
            try
            {
                long us = unchecked(SrcNowUs() - s.T0);
                bool changed = n.InternalCount != s.Count || n.DataListCount != s.Data || !ReferenceEquals(n.MiscData, s.Misc);
                ActiveNodeBase.NodeSubject sj = n.Subject;
                string subj = sj == null ? "" : sj.mType + ":" + sj.mSimDescriptionId + ":" + sj.mObjectId.Value + ":" + sj.EnumValue + ":" + sj.KeyValue;
                ulong sim = n.Owner != null && n.Owner.SimDescription != null ? n.Owner.SimDescription.SimDescriptionId : 0;
                string key = sim + "|" + n.PrimitiveId + "|" + subj + "|" + n.InputNumber;
                string name = null;
                try { name = n.PrimitiveName + (n.IsVisible ? "" : " (hidden)"); } catch { }
                sWss.Record(e, key, n.PrimitiveId, name, done, changed, us);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sWssErrors++; }
        }
    }
}
