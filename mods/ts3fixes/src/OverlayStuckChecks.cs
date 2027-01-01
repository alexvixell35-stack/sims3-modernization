using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Seating;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of OverlayStuck.cs and TalkHeadStuck.cs (docs/12672). Real: EA's OverlayComponent, EA's SittingPosture on a real chair, EA's reactions.
    // Forced: which parts the present animation leaves free, and (overlaystuck) the posture, for the length of one call. "force" gives the reaction, "later"
    // some seconds after it reads what is left (talk: and gives Cheer). "cut": the game's table has an empty row for the length of one call, so the reaction breaks
    // off with an error where a reset would break it off. "left" writes the state that a reset leaves after a stuck reaction, "leftover" reads it after the next
    // reaction. Each step that forces something first ends what an earlier one left behind.
    public static partial class Fixes
    {
        delegate string OvsStep(Sim me);
        static Sim sOvsSim;
        static OverlayInstance sOvsMine;  // the reaction "force", "cut" or "left" gave
        static string sThsSaid;  // the verdict of "later" since the last "force": asking again must not give Cheer again
        static readonly FieldInfo sOvsTable = typeof(OverlayComponent).GetField("sCustomOverlayData", BindingFlags.Static | BindingFlags.NonPublic);

        static List<OverlayInstance> OvsList(Sim s) { return (List<OverlayInstance>)sOvsActive.GetValue(s.OverlayComponent); }
        static int OvsUsed(Sim s) { return Convert.ToInt32(sRovPartsAw.GetValue(s.OverlayComponent)); }
        static bool OvsArms(Sim s) { return (OvsUsed(s) & kOvsArms) != 0; }
        static bool OvsHead(Sim s) { return (OvsUsed(s) & kOvsHead) != 0; }

        // A grown Sim of the family that is awake and at home; the selected one first.
        static Sim OvsPick()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.Household == null) return null;
            if (OvsFits(me)) return me;
            foreach (Sim s in me.Household.Sims) if (OvsFits(s)) return s;
            return null;
        }

        static bool OvsFits(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && !s.IsSleeping && s.LotCurrent == s.LotHome
                && s.OverlayComponent != null && s.Standing != null && s.Posture != null && s.Posture.AllowsOverlays();
        }

        // Nothing marked, nothing left over from an earlier arm.
        static void OvsFresh(Sim s)
        {
            if (sOvsMine != null && OvsList(s).Contains(sOvsMine)) s.OverlayComponent.OnOverlayCompleteCallback(sOvsMine);
            sOvsMine = null;
            s.OverlayComponent.FreeOverlayParts(AwarenessLevel.OverlayUpperbody);
            OvsLeftovers(s.OverlayComponent, null, true);
        }

        // Gives a reaction and returns its place in the list, or null when it has ended already.
        static OverlayInstance OvsGive(Sim s, ReactionTypes type, bool atOnce)
        {
            s.OverlayComponent.PlayReaction(type, null, atOnce);
            return OvsFind(s, type);
        }

        static OverlayInstance OvsFind(Sim s, ReactionTypes type)
        {
            List<OverlayInstance> all = OvsList(s);
            for (int i = all.Count - 1; i >= 0; i--) if (all[i].Overlay != null && all[i].Overlay.ReactionName == type) return all[i];
            return null;
        }

        // The level Cheer gets: OverlayUpperbody with a free body; ThoughtBubble or OverlayFace when parts are still marked.
        static string OvsCheer(Sim s)
        {
            s.OverlayComponent.UpdateInteractionFreeParts(AwarenessLevel.OverlayUpperbody);
            OverlayInstance oi = OvsGive(s, ReactionTypes.Cheer, false);
            return oi == null ? "none" : OvsLevel(oi).ToString();
        }

        static string OvsForce(Sim s)
        {
            ChairDining chair = null;
            foreach (ChairDining c in Sims3.Gameplay.Queries.GetObjects<ChairDining>()) if (c != null && !c.HasBeenDestroyed && c.InWorld) { chair = c; break; }
            if (chair == null) return "no dining chair in the town; verdict: SETUP";
            FieldInfo pf = typeof(Sim).GetField("mPosture", kInstAll);
            object was = pf.GetValue(s), parts = sRovPartsIa.GetValue(s.OverlayComponent);
            StateMachineClient smc = StateMachineClient.Acquire(s.Proxy.ObjectId, "sit_template");
            if (smc == null) return "no state machine for sitting; verdict: SETUP";
            try
            {
                OvsFresh(s);
                SittingPosture sit = new SittingPosture(chair, s, smc, null);
                pf.SetValue(s, sit);
                s.OverlayComponent.UpdateInteractionFreeParts(AwarenessLevel.OverlayUpperbody);
                bool missing = OvsNoVersion(ReactionTypes.Terrified, s), free = !OvsArms(s) && !OvsHead(s);
                sOvsMine = OvsGive(s, ReactionTypes.Terrified, true);
                bool listed = sOvsMine != null, arms = OvsArms(s), head = OvsHead(s);
                pf.SetValue(s, s.Standing);
                bool standing = !OvsNoVersion(ReactionTypes.Terrified, s);
                string cheer = OvsCheer(s);
                string line = "seated: Terrified has no version " + missing + " (standing it has one " + standing + "), body free before " + free + "; after it: still listed " + listed
                    + ", arms in use " + arms + ", head in use " + head + "; next reaction Cheer gets " + cheer + "; verdict: ";
                if (!missing || !standing || !free) return line + "SETUP";
                bool whole = cheer == "OverlayUpperbody";
                return line + (listed && arms && head && cheer == "ThoughtBubble" ? "BROKEN" : !listed && !arms && !head && whole ? "FIXED" : "WRONG");
            }
            finally
            {
                pf.SetValue(s, was);
                sRovPartsIa.SetValue(s.OverlayComponent, parts);
                smc.Dispose();
                if (!(was is SittingPosture)) s.SimRoutingComponent.EnableDynamicFootprint();
            }
        }

        static string OvsLater(Sim s)
        {
            bool listed = sOvsMine != null && OvsList(s).Contains(sOvsMine);
            int others = OvsList(s).Count - (listed ? 1 : 0);
            bool arms = OvsArms(s);
            string line = "some seconds later: Terrified still listed " + listed + ", arms in use " + arms + ", other reactions running " + others + "; verdict: ";
            return line + (listed && arms ? "BROKEN" : !listed && (!arms || others > 0) ? "FIXED" : "WRONG");
        }

        static string OvsCutForce(Sim s)
        {
            Dictionary<ReactionTypes, List<CustomOverlayData>> table = sOvsTable == null ? null : sOvsTable.GetValue(null) as Dictionary<ReactionTypes, List<CustomOverlayData>>;
            List<CustomOverlayData> rows;
            if (table == null || !table.TryGetValue(ReactionTypes.Terrified, out rows)) return "no table of reactions; verdict: SETUP";
            object parts = sRovPartsIa.GetValue(s.OverlayComponent);
            try
            {
                OvsFresh(s);
                s.OverlayComponent.UpdateInteractionFreeParts(AwarenessLevel.OverlayUpperbody);
                bool free = !OvsArms(s) && !OvsHead(s), broke = false;
                table[ReactionTypes.Terrified] = new List<CustomOverlayData>(new CustomOverlayData[] { null });
                try { s.OverlayComponent.PlayReaction(ReactionTypes.Terrified, null, true); }
                catch (NullReferenceException) { broke = true; }
                finally { table[ReactionTypes.Terrified] = rows; }
                sOvsMine = OvsFind(s, ReactionTypes.Terrified);
                bool listed = sOvsMine != null, arms = OvsArms(s), head = OvsHead(s);
                string cheer = OvsCheer(s);
                string line = "body free before " + free + ", Terrified broke off " + broke + "; after it: still listed " + listed + ", arms in use " + arms + ", head in use " + head
                    + "; next reaction Cheer gets " + cheer + "; verdict: ";
                if (!free || !broke) return line + "SETUP";
                return line + (listed && arms && head && cheer == "ThoughtBubble" ? "BROKEN" : !listed && !arms && !head && cheer == "OverlayUpperbody" ? "FIXED" : "WRONG");
            }
            finally { sRovPartsIa.SetValue(s.OverlayComponent, parts); }
        }

        static string OvsLeftForce(Sim s)
        {
            object parts = sRovPartsIa.GetValue(s.OverlayComponent);
            try
            {
                OvsFresh(s);
                sOvsMine = new OverlayInstance(new Overlay(ReactionTypes.Terrified, null, 50), s);
                sOvsLevel.SetValue(sOvsMine, AwarenessLevel.OverlayUpperbody);
                OvsList(s).Add(sOvsMine);
                s.OverlayComponent.StopAllOverlays();  // these two are what Sim.DoReset calls
                s.OverlayComponent.FreeOverlayParts(AwarenessLevel.OverlayUpperbody);
                bool listed = OvsList(s).Contains(sOvsMine), free = !OvsArms(s) && !OvsHead(s);
                return "after the calls of a reset: Terrified still listed " + listed + ", body free " + free + ", next reaction Cheer gets " + OvsCheer(s);
            }
            finally { sRovPartsIa.SetValue(s.OverlayComponent, parts); }
        }

        static string OvsLeftover(Sim s)
        {
            if (sOvsMine == null) return "nothing was left; verdict: SETUP";
            bool listed = OvsList(s).Contains(sOvsMine);
            return "after Cheer began: Terrified still listed " + listed + "; verdict: " + (listed ? "BROKEN" : "FIXED");
        }

        static string ThsForce(Sim s)
        {
            sThsSaid = null;
            object parts = sRovPartsIa.GetValue(s.OverlayComponent);
            try
            {
                OvsFresh(s);
                s.OverlayComponent.UpdateInteractionFreeParts(AwarenessLevel.OverlayHead);  // what an animation with both hands busy sets
                bool free = !OvsHead(s);
                sOvsMine = OvsGive(s, ReactionTypes.GroupTalk, false);
                return "arms busy, head free before " + free + ", talk plays on " + (sOvsMine == null ? "nothing" : OvsLevel(sOvsMine).ToString()) + ", head in use " + OvsHead(s);
            }
            finally { sRovPartsIa.SetValue(s.OverlayComponent, parts); }
        }

        static string ThsLater(Sim s)
        {
            if (sThsSaid != null) return sThsSaid;
            if (sOvsMine == null) return "the talk was not given; verdict: SETUP";
            if (OvsList(s).Contains(sOvsMine)) return "the talk is not over yet; verdict: SETUP";
            int running = OvsList(s).Count;
            if (running > 0) return "talk is over, other reactions running " + running + "; verdict: SETUP";
            object parts = sRovPartsIa.GetValue(s.OverlayComponent);
            try
            {
                bool orphan = ThsHeadOrphan(s.OverlayComponent);
                string cheer = OvsCheer(s);
                return sThsSaid = "talk is over, head in use by nobody " + orphan + ", other reactions running " + running + ", next reaction Cheer gets " + cheer + "; verdict: "
                    + (orphan && cheer == "OverlayFace" ? "BROKEN" : !orphan && cheer == "OverlayUpperbody" ? "FIXED" : "WRONG");
            }
            finally { sRovPartsIa.SetValue(s.OverlayComponent, parts); }
        }

        static object OvsCheck(string sw, string what, int slot, OvsStep force, OvsStep later)  // later: also cut, left, leftover
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what != "force") line += sOvsSim == null || sOvsSim.HasBeenDestroyed ? "no Sim from force; verdict: SETUP" : later(sOvsSim);
                else
                {
                    if (sOvsSim == null || !OvsFits(sOvsSim)) sOvsSim = OvsPick();
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += sOvsSim == null ? "no grown Sim of the family awake at home; verdict: SETUP" : force(sOvsSim);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        public static object OverlayStuckCheck(string what) { return OvsCheck("overlaystuck", what, kOvs, OvsForce, what == "cut" ? OvsCutForce : what == "left" ? OvsLeftForce : what == "leftover" ? (OvsStep)OvsLeftover : OvsLater); }
        public static object TalkHeadStuckCheck(string what) { return OvsCheck("talkheadstuck", what, kThs, ThsForce, ThsLater); }
    }
}
