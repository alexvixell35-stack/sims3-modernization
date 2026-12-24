using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Faults players have reported for years (docs/12210). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   huntedsource     [109200-109202] the "Hunted" moodlet goes when the last vampire is gone, also in saves that have it for good
    //   gemcutempty      [109203-109205] an uncut gem stays uncut after a trip or from the library
    //   consoleonline    [109206-109208] "Play online" on the console plays online
    public static partial class Fixes
    {
        const int kRptHunt = 109200, kRptGem = 109203, kRptGame = 109206;
        const BindingFlags kRptAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). RptDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool RptTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void RptDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool RptHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sRptSeen = typeof(ReactionBroadcaster).GetField("SimsAlreadyConsidered", kRptAll), sRptCast = typeof(OccultVampire).GetField("ReactionBroadcaster", kRptAll),
            sRptCut = typeof(Gem).GetField("mCutName", kRptAll), sRptCutText = typeof(Gem).GetField("mLocalizedCutName", kRptAll),
            sRptWanted = typeof(TV.PlayVideoGameSystemOnTV.Definition).GetField("mDesiredMultiplayerType", kRptAll);
        static readonly MethodInfo sRptLook = typeof(Gem).GetMethod("UpdateGemVisual", kRptAll, null, Type.EmptyTypes, null);
        delegate void RptVoidFn();

        static void ApplyReported()
        {
            bool load = false;
            if (ShortcutOn("huntedsource") && RptHave("huntedsource", sRptSeen, "ReactionBroadcaster.SimsAlreadyConsidered") && RptHave("huntedsource", sRptCast, "OccultVampire.ReactionBroadcaster"))
            {
                Patch(typeof(OccultVampire), "VampireOnExitCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(RptHuntHook), "ExitHook", "ExitOrig");
                load = true;
            }
            if (ShortcutOn("gemcutempty") && RptHave("gemcutempty", sRptCut, "Gem.mCutName") && RptHave("gemcutempty", sRptCutText, "Gem.mLocalizedCutName") && RptHave("gemcutempty", sRptLook, "Gem.UpdateGemVisual"))
            {
                Patch(typeof(Gem), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(RptGemHook), "ImportHook", "ImportOrig");
                load = true;
            }
            if (ShortcutOn("consoleonline") && RptHave("consoleonline", sRptWanted, "PlayVideoGameSystemOnTV.Definition.mDesiredMultiplayerType"))
            {
                Patch(typeof(VideoGameSystemBase.PlayVideoGameSystemOnline), "Run", Type.EmptyTypes, typeof(RptGameHook), "OnlineHook", "OnlineOrig");
                load = true;
            }
            if (!load) return;
            World.OnWorldLoadFinishedEventHandler -= RptWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += RptWorldLoaded;
        }

        static void RptWorldLoaded(object sender, EventArgs e) { RptPass(); }

        // What a load runs (also called by the repro).
        public static object ReportedPass(string what) { return RptPass(); }

        static int RptPass()
        {
            int n = 0;
            if (sRptSeen != null && sRptCast != null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) n += RptHuntRepair(s);
            if (sRptCut != null && sRptLook != null)
                foreach (Gem g in Sims3.Gameplay.Queries.GetObjects<Gem>()) if (RptUncut(g)) n++;
            foreach (TV t in Sims3.Gameplay.Queries.GetObjects<TV>()) if (RptFreeTv(t)) n++;
            return n;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does nothing end this source any more? The vampire's noticing (his broadcaster) has not counted the Sim, and he is not near enough to do so.
        internal static bool RptStale(bool vampireThere, bool counted, bool near) { return !vampireThere || !counted && !near; }

        internal static bool RptEmpty(string cut) { return cut != null && cut.Length == 0; }

        // A TV set to online play that nobody plays on and nobody is on the way to.
        internal static bool RptLeftOnline(bool online, int playing, bool queued) { return online && playing == 0 && !queued; }

        // ---- huntedsource ------------------------------------------------------------------------------------------------

        static bool RptCounts(Sim s, ulong id)
        {
            List<BuffManager.BuffSourceInfo> l = s.BuffManager.GetBuffSourceList(BuffNames.Hunted);
            if (l != null) foreach (BuffManager.BuffSourceInfo i in l) if (i.Id == id) return true;
            return false;
        }

        // Stacks with vampiredangeronenter, which only moves the reaction (Reactions.cs) and removes under the same condition as EA.
        public class RptHuntHook
        {
            public void ExitHook(Sim s, ReactionBroadcaster rb)
            {
                ExitOrig(s, rb);
                try
                {
                    Sim v = rb.BroadcastingObject as Sim;
                    if (v == null || v.SimDescription == null || s == null || s.BuffManager == null) return;
                    ulong id = v.SimDescription.SimDescriptionId;
                    if (!RptCounts(s, id) || !RptTry("huntedsource", kRptHunt)) return;
                    s.BuffManager.RemoveElement(BuffNames.Hunted, id);  // EA leaves it when the Sim had no moodlet
                    RptDone(!RptCounts(s, id), kRptHunt);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRptHunt + 2]++; }
            }
            public void ExitOrig(Sim s, ReactionBroadcaster rb) { }
        }

        static bool RptStaleSource(Sim s, ulong id)
        {
            SimDescription d = SimDescription.Find(id);
            Sim v = d == null ? null : d.CreatedSim;
            OccultVampire o = v == null || v.HasBeenDestroyed || v.OccultManager == null ? null : v.OccultManager.GetOccultType(OccultTypes.Vampire) as OccultVampire;
            ReactionBroadcaster rb = o == null ? null : sRptCast.GetValue(o) as ReactionBroadcaster;
            if (rb == null) return RptStale(false, false, false);
            System.Collections.IDictionary seen = sRptSeen.GetValue(rb) as System.Collections.IDictionary;
            return RptStale(true, seen != null && seen.Contains(s.ObjectId), v.LotCurrent == s.LotCurrent && v.GetDistanceToObject(s) <= rb.GetPulseRadius() + 1f);
        }

        static int RptHuntRepair(Sim s)
        {
            int n = 0;
            try
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) return 0;
                List<BuffManager.BuffSourceInfo> l = s.BuffManager.GetBuffSourceList(BuffNames.Hunted);
                if (l != null)
                    foreach (BuffManager.BuffSourceInfo i in new List<BuffManager.BuffSourceInfo>(l))
                    {
                        if (!RptStaleSource(s, i.Id)) continue;
                        n++;
                        if (!RptTry("huntedsource", kRptHunt)) continue;
                        s.BuffManager.RemoveElement(BuffNames.Hunted, i.Id);
                        RptDone(!RptCounts(s, i.Id), kRptHunt);
                    }
                // EA gives the moodlet only together with a source, and it has no end of its own
                if (n == 0 && (l == null || l.Count == 0) && s.BuffManager.HasElement(BuffNames.Hunted))
                {
                    n++;
                    if (RptTry("huntedsource", kRptHunt)) { s.BuffManager.RemoveElement(BuffNames.Hunted); RptDone(!s.BuffManager.HasElement(BuffNames.Hunted), kRptHunt); }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRptHunt + 2]++; }
            return n;
        }

        // ---- gemcutempty -------------------------------------------------------------------------------------------------

        // "" is how the stream gives back an empty cut; EA itself reads it as uncut everywhere but in IsCut, StacksWith and the material.
        // Gem.IsCut is not hooked: it is small enough for the JIT to put it into its callers.
        static bool RptUncut(Gem g)
        {
            try
            {
                if (g == null || g.HasBeenDestroyed || !RptEmpty((string)sRptCut.GetValue(g))) return false;
                if (!RptTry("gemcutempty", kRptGem)) return true;
                sRptCut.SetValue(g, null);
                if (RptEmpty((string)sRptCutText.GetValue(g))) sRptCutText.SetValue(g, null);
                ((RptVoidFn)Bind(typeof(RptVoidFn), g, sRptLook))();
                RptDone(!g.IsCut(), kRptGem);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRptGem + 2]++; }
            return false;
        }

        public class RptGemHook
        {
            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                RptUncut((Gem)(object)this);
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- consoleonline -----------------------------------------------------------------------------------------------

        public class RptGameHook
        {
            public bool OnlineHook()
            {
                bool r = OnlineOrig();
                if (r) { InteractionInstance me = (InteractionInstance)(object)this; RptOrder(me, RptTv(me)); }
                return r;
            }
            public bool OnlineOrig() { return false; }
        }

        // The TV that EA's Run has just used: the closest one in the room, asked for as there.
        static TV RptTv(InteractionInstance me)
        {
            try
            {
                VideoGameSystemBase box = me.Target as VideoGameSystemBase;
                return box == null ? null : Sims3.Gameplay.GlobalFunctions.GetClosestObject<TV>(box, false, false, box.RoomId, null, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRptGame + 2]++; return null; }
        }

        // After EA's Run: the queue has refused EA's order (for offline play, on a TV set to online play), so the right one is queued,
        // as the TV's own "Play online" does. Also called by the repro.
        public static void RptOrder(InteractionInstance me, TV tv)
        {
            try
            {
                VideoGameSystemBase.PlayVideoGameSystemOnline.Definition d = me.InteractionDefinition as VideoGameSystemBase.PlayVideoGameSystemOnline.Definition;
                Sim s = me.InstanceActor;
                if (d == null || s == null || tv == null || tv.MultiplayerGame != d.mGameType) return;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    TV.PlayVideoGameSystemOnTV.Definition had = i is TV.PlayVideoGameSystemOnTV && (object)i.Target == (object)tv ? i.InteractionDefinition as TV.PlayVideoGameSystemOnTV.Definition : null;
                    if (had != null && (TV.MultiplayerGameType)sRptWanted.GetValue(had) == d.mGameType) return;  // simler90's core queues the right order itself
                }
                Sim other = null;
                if (d.mGameType == TV.MultiplayerGameType.OnlineWith && (other = me.GetSelectedObject() as Sim) == null) return;
                if (!RptTry("consoleonline", kRptGame)) return;
                TV.PlayVideoGameSystemOnTV play = (TV.PlayVideoGameSystemOnTV)new TV.PlayVideoGameSystemOnTV.Definition(TV.ConsoleGames.None, d.mGameType).CreateInstance(tv, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                play.VideoGameSystemBeingPlayed = me.Target as VideoGameSystemBase;
                if (other != null) play.mSimPartnerActorID = other.SimDescription.SimDescriptionId;
                if (s.InteractionQueue.Add(play)) RptDone(true, kRptGame);
                else if (tv.CountOfSimsPlayingVideoGames == 0) tv.MultiplayerGame = TV.MultiplayerGameType.None;  // refused for another reason: do not leave the TV on online play
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRptGame + 2]++; }
        }

        // The dropped order leaves the TV on "online", and offline play is then refused without a word.
        static bool RptFreeTv(TV t)
        {
            try
            {
                if (t == null || t.HasBeenDestroyed || t.MultiplayerGame != TV.MultiplayerGameType.Online && t.MultiplayerGame != TV.MultiplayerGameType.OnlineWith) return false;
                bool queued = false;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.InteractionQueue != null)
                        foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is TV.PlayVideoGameSystemOnTV && (object)i.Target == (object)t) queued = true;
                if (!RptLeftOnline(true, t.CountOfSimsPlayingVideoGames, queued)) return false;
                if (!RptTry("consoleonline", kRptGame)) return true;
                t.MultiplayerGame = TV.MultiplayerGameType.None;
                RptDone(t.MultiplayerGame == TV.MultiplayerGameType.None, kRptGame);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRptGame + 2]++; }
            return false;
        }
    }
}
