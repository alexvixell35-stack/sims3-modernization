using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness check of WishWins.cs (docs/12580): the game's own methods on a real guitar, two real Sims and a townsperson; counts the events that arrive.
    public static partial class Fixes
    {
        static int sWwHeard;
        static readonly Dictionary<int, int> sWwGot = new Dictionary<int, int>();
        static ListenerAction WwHear(Event e)
        {
            int n;
            sWwGot.TryGetValue((int)e.Id, out n);
            sWwGot[(int)e.Id] = n + 1;
            sWwHeard++;
            return ListenerAction.Keep;
        }
        static int WwCount(EventTypeId id) { int n; sWwGot.TryGetValue((int)id, out n); return n; }

        static GameObject WwMake(string part, Type want)
        {
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                string n = p == null ? null : p.ObjectInstanceName;
                if (n == null || n.ToLowerInvariant().IndexOf(part, StringComparison.Ordinal) < 0) continue;
                GameObject g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (g != null && want.IsInstanceOfType(g)) return g;
                if (g != null) g.Destroy();
            }
            return null;
        }

        public static object WishwinsCheck(string what)
        {
            string line;
            try { line = what == "force" ? WwForce() : what == "result" ? WwResult() : "wishwins <force|result>"; }
            catch (Exception ex) { line = "wishwins " + what + " failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        static string WwResult()
        {
            int[] c = PatchCounters();
            string s = "wishwins result (switch " + (ShortcutOn("wishsweetmove") ? "on" : "off") + "):";
            string[] n = { "wishsweetmove", "memoryfairygift", "memorywarnplayed" };
            for (int i = 0; i < 3; i++) s += " " + n[i] + " would " + c[kWwSlot + i * 3] + " fixed " + c[kWwSlot + i * 3 + 1] + " errors " + c[kWwSlot + i * 3 + 2] + (i < 2 ? "," : "");
            return s;
        }

        static string WwForce()
        {
            Sim a = PlumbBob.SelectedActor, b = null, npc = null;
            if (a == null) return "wishwins force: no selected Sim";
            foreach (Sim s in a.Household.Sims) if (s != a) { b = s; break; }
            foreach (Sim s in LotManager.Actors) if (s != null && !s.IsSelectable && s.IsHuman && s.SimDescription.LifeEventManager is LifeEventManager) { npc = s; break; }
            if (b == null || npc == null) return "wishwins force: second Sim " + (b != null) + ", townsperson " + (npc != null);
            sWwGot.Clear();
            EventTypeId[] ids = { EventTypeId.kPerformSweetMove, EventTypeId.kGaveAFairyGift, EventTypeId.kGotAFairyGift };
            List<EventListener> ls = new List<EventListener>();
            foreach (EventTypeId id in ids) ls.Add(EventTracker.AddListener(id, WwHear));
            string jam, gift, warn;
            try
            {
                try { jam = WwForceJam(a); } catch (Exception ex) { jam = "failed " + ex.GetType().Name + " " + ex.Message; }
                try { gift = WwForceGift(a, b); } catch (Exception ex) { gift = "failed " + ex.GetType().Name + " " + ex.Message; }
                try { warn = WwForceWarn(a, npc); } catch (Exception ex) { warn = "failed " + ex.GetType().Name + " " + ex.Message; }
            }
            finally { foreach (EventListener l in ls) EventTracker.RemoveListener(l); }
            bool stage = jam.StartsWith("ok", StringComparison.Ordinal) && gift.StartsWith("ok", StringComparison.Ordinal) && warn.StartsWith("ok", StringComparison.Ordinal);
            int sweet = WwCount(EventTypeId.kPerformSweetMove), gave = WwCount(EventTypeId.kGaveAFairyGift);
            bool all = sweet == 1 && gave == 2 && warn.IndexOf("quiet True", StringComparison.Ordinal) >= 0;
            bool none = sweet == 0 && gave == 0 && warn.IndexOf("quiet False", StringComparison.Ordinal) >= 0;
            return "wishwins force (switch " + (ShortcutOn("wishsweetmove") ? "on" : "off") + "): sweet move " + jam + ", told " + sweet
                + "; gift " + gift + ", gave " + gave + "; window " + warn + "; verdict: " + (!stage ? "NO STAGE" : all ? "FIXED" : none ? "BROKEN" : "MIXED");
        }

        delegate bool WwUpdate();
        static string WwForceJam(Sim a)
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            BandInstrument g = WwMake("guitar", typeof(BandInstrument)) as BandInstrument;
            if (g == null) return "no guitar in the catalog";
            InteractionQueue q = a.InteractionQueue;
            FieldInfo lf = typeof(InteractionQueue).GetField("mInteractionList", f), hf = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", f);
            List<InteractionInstance> l = (List<InteractionInstance>)lf.GetValue(q);
            bool head = (bool)hf.GetValue(q);
            JamController jc = new JamController(RockBand.GenreTypes.Rock);
            InteractionInstance gig = null, plain = null;
            foreach (Type t in typeof(Sims3.Gameplay.Objects.HobbiesSkills.Guitar).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                if (t.Name == "PerformGig") gig = FormatterServices.GetUninitializedObject(t) as InteractionInstance;
            plain = FormatterServices.GetUninitializedObject(typeof(Sims3.Gameplay.Actors.Sim.FairyWerewolfPlayTag)) as InteractionInstance;
            if (gig == null || plain == null) return "no gig interaction";
            try
            {
                if (!a.SkillManager.HasElement(g.SkillName)) a.SkillManager.AddElement(g.SkillName);
                WwUpdate up = (WwUpdate)Bind(typeof(WwUpdate), jc, typeof(JamController).GetMethod("UpdateStateForJammers", f));
                List<JamInfo> jam = new List<JamInfo>();
                JamInfo j = new JamInfo(a, g, JamInfo.PlayState.PlayingSweetMove);
                jam.Add(j);
                sWwJammers.SetValue(jc, jam);
                hf.SetValue(q, true);
                // 1 at home, worked; 2 at a gig, failed; 3 at a gig, worked: only 3 counts
                for (int i = 0; i < 3; i++)
                {
                    InteractionInstance now = i == 0 ? plain : gig;
                    j.CurrentPlayState = JamInfo.PlayState.PlayingSweetMove;
                    j.SweetMoveSuccess = i != 1;
                    l.Insert(0, now);
                    try { up(); }
                    finally { l.Remove(now); }
                    if (i < 2 && WwCount(EventTypeId.kPerformSweetMove) != 0) return "told without a sweet move at a gig (" + i + ")";
                    if (j.CurrentPlayState != JamInfo.PlayState.Playing) return "EA's step did not run";
                }
                return "ok";
            }
            finally
            {
                hf.SetValue(q, head);
                SoundArray sound = typeof(JamController).GetField("mSoundArray", f).GetValue(jc) as SoundArray;
                if (sound != null) sound.Stop();
                g.Destroy();
            }
        }

        static string WwForceGift(Sim a, Sim b)
        {
            if (!a.SimDescription.IsFairy) a.OccultManager.AddOccultType(Sims3.UI.Hud.OccultTypes.Fairy, false, false, false);
            if (!a.SimDescription.IsFairy) return "no fairy";
            SocialCallback.OnBestowFlightOfFelictyAccept(a, b, null, null, null);
            SocialCallback.OnBestowGoldenToadAccept(a, b, null, null, null);
            SocialCallback.OnBestowGoldenToadAccept(b, a, null, null, null); // the giver is no fairy: nothing happens
            return WwCount(EventTypeId.kGotAFairyGift) == 2 ? "ok, got 2" : "got " + WwCount(EventTypeId.kGotAFairyGift);
        }

        delegate void WwWarn();
        static string WwForceWarn(Sim a, Sim npc)
        {
            object mn = npc.SimDescription.LifeEventManager, ma = a.SimDescription.LifeEventManager;
            bool played = WwQuiet(ma), quiet = WwQuiet(mn);
            string s = (played ? "played Sim kept quiet" : "ok") + ", townsperson quiet " + quiet;
            if (!quiet) return s; // the game's own window would open here and wait for a click
            FieldInfo shown = typeof(LifeEventManager).GetField("mHasShownWarningDialog", BindingFlags.Instance | BindingFlags.NonPublic);
            if ((bool)shown.GetValue(mn)) return "townsperson already warned";
            ((WwWarn)Bind(typeof(WwWarn), mn, typeof(LifeEventManager).GetMethod("ShowWarningDialog", BindingFlags.Instance | BindingFlags.NonPublic)))();
            return (bool)shown.GetValue(mn) ? "window opened" : s + ", still to come " + true;
        }
    }
}
