using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The relationship panel of the HUD (docs/10502). Four switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   relclearhidden  [92060-92062] the closed panel is not built again 10 seconds after every talk
    //   relfilterreset  [92063-92065] the coworker filter does not stay on for a child or pet, who has no such button
    //   relportraitcam  [92066-92068] a right click on any portrait moves the camera to that Sim
    //   familytitleskip [92069-92071] Sims who are no kin at all are not asked the eighteen family questions
    public static partial class Fixes
    {
        const int kRlpHidden = 92060, kRlpFilter = 92063, kRlpCamera = 92066, kRlpTitle = 92069;

        const BindingFlags kRlpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). RlpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool RlpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void RlpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool RlpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sRlpPanel = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.RelationshipsPanel");
        static readonly FieldInfo sRlpForce = RlpField("mbForceUpdate"), sRlpDirty = RlpField("mDirtyFlag"), sRlpTask = RlpField("mLastInteractedWithTask"), sRlpLast = RlpField("sLastInteractedWith"), sRlpFilter = RlpField("mCurrentFilter"),
            sRlpModel = RlpField("mHudModel"), sRlpWork = RlpField("mCoworkerFilter"), sRlpSiblings = typeof(Genealogy).GetField("mSiblings", kRlpAll);
        static readonly MethodInfo sRlpFill = sRlpPanel != null ? sRlpPanel.GetMethod("OnCareerUpdated", kRlpAll) : null;
        delegate void RlpVoidFn();

        static FieldInfo RlpField(string name) { return sRlpPanel != null ? sRlpPanel.GetField(name, kRlpAll) : null; }

        static void ApplyRelationPanel()
        {
            if (ShortcutOn("relclearhidden") && RlpHave("relclearhidden", sRlpForce, "RelationshipsPanel.mbForceUpdate") && RlpHave("relclearhidden", sRlpDirty, "RelationshipsPanel.mDirtyFlag") && RlpHave("relclearhidden", sRlpTask, "RelationshipsPanel.mLastInteractedWithTask")
                && RlpHave("relclearhidden", sRlpLast, "RelationshipsPanel.sLastInteractedWith"))
                Patch(sRlpPanel, "ClearTask", Type.EmptyTypes, typeof(RlpClearHook), "ClearHook", "ClearOrig");
            if (ShortcutOn("relfilterreset") && RlpHave("relfilterreset", sRlpFilter, "RelationshipsPanel.mCurrentFilter") && RlpHave("relfilterreset", sRlpModel, "RelationshipsPanel.mHudModel") && RlpHave("relfilterreset", sRlpWork, "RelationshipsPanel.mCoworkerFilter")
                && RlpHave("relfilterreset", sRlpFill, "RelationshipsPanel.OnCareerUpdated"))
            {
                Patch(sRlpPanel, "OnSimChanged", new Type[] { typeof(ObjectGuid) }, typeof(RlpSimHook), "SimHook", "SimOrig");
                Patch(sRlpPanel, "OnSimAgeChanged", new Type[] { typeof(ObjectGuid) }, typeof(RlpAgeHook), "AgeHook", "AgeOrig");
            }
            if (ShortcutOn("relportraitcam") && RlpHave("relportraitcam", sRlpModel, "RelationshipsPanel.mHudModel"))
                Patch(sRlpPanel, "OnSimNotOnLotMouseUp", new Type[] { typeof(WindowBase), typeof(UIMouseEventArgs) }, typeof(RlpCameraHook), "UpHook", "UpOrig");
            if (ShortcutOn("familytitleskip") && RlpHave("familytitleskip", sRlpSiblings, "Genealogy.mSiblings"))
                Patch(typeof(SimDescription), "GetMyFamilialDescriptionFor", new Type[] { typeof(SimDescription) }, typeof(RlpTitleHook), "TitleHook", "TitleOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the filter one that the Sim in view has no button for? 33 = coworkers and boss.
        internal static bool RlpWrongFilter(uint filter, bool hasWorkButton) { return filter == 33u && !hasWorkButton; }

        // ---- relclearhidden ---------------------------------------------------------------------------------------------

        public class RlpClearHook
        {
            public void ClearHook()
            {
                try
                {
                    if (!((WindowBase)(object)this).Visible && RlpTry("relclearhidden", kRlpHidden))
                    {
                        // as every other handler of the panel does: built when it is opened
                        sRlpLast.SetValue(null, 0uL);
                        sRlpTask.SetValue(this, null);
                        if (!(bool)sRlpDirty.GetValue(this)) sRlpForce.SetValue(this, true);
                        RlpDone(true, kRlpHidden);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRlpHidden + 2]++; }
                ClearOrig();
            }
            public void ClearOrig() { }
        }

        // ---- relfilterreset ---------------------------------------------------------------------------------------------

        // Sets the filter back to "all" when the Sim in view cannot have coworkers. True when it did.
        static bool RlpReset(object panel)
        {
            try
            {
                ISimDescription d = ((IHudModel)sRlpModel.GetValue(panel)).GetSimDescription();
                if (d == null || !RlpWrongFilter(Convert.ToUInt32(sRlpFilter.GetValue(panel)), !d.ChildOrBelow && !d.IsPet) || !RlpTry("relfilterreset", kRlpFilter)) return false;
                sRlpFilter.SetValue(panel, RelationshipCategory.kAll);
                Button work = (Button)sRlpWork.GetValue(panel), all = ((WindowBase)panel).GetChildByID(2525709573u, true) as Button;
                work.Selected = false;
                if (all != null) all.Selected = true;
                RlpDone(all != null && all.Selected, kRlpFilter);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRlpFilter + 2]++; }
            return false;
        }

        public class RlpSimHook
        {
            public void SimHook(ObjectGuid objectGuid)
            {
                RlpReset(this);  // before EA fills the list for the new Sim
                SimOrig(objectGuid);
            }
            public void SimOrig(ObjectGuid objectGuid) { }
        }

        public class RlpAgeHook
        {
            public void AgeHook(ObjectGuid objGuid)
            {
                AgeOrig(objGuid);
                if (RlpReset(this)) ((RlpVoidFn)Bind(typeof(RlpVoidFn), this, sRlpFill))();  // fills the open panel, marks the closed one
            }
            public void AgeOrig(ObjectGuid objGuid) { }
        }

        // ---- relportraitcam ---------------------------------------------------------------------------------------------

        public class RlpCameraHook
        {
            public void UpHook(WindowBase sender, UIMouseEventArgs eventArgs)
            {
                UpOrig(sender, eventArgs);
                try
                {
                    if (sender == null || eventArgs.MouseKey != MouseKeys.kMouseRight || !(sender.Tag is ObjectGuid)) return;
                    ObjectGuid id = (ObjectGuid)sender.Tag;
                    if (id == ObjectGuid.InvalidObjectGuid || !RlpTry("relportraitcam", kRlpCamera)) return;  // not in town
                    ((IHudModel)sRlpModel.GetValue(this)).MoveCameraToSim(id);
                    RlpDone(true, kRlpCamera);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRlpCamera + 2]++; }
            }
            public void UpOrig(WindowBase sender, UIMouseEventArgs eventArgs) { }
        }

        // ---- familytitleskip --------------------------------------------------------------------------------------------

        // Everybody within three steps (parent, child, sibling, partner) of one Sim. Each of EA's eighteen questions is a path of
        // at most three such steps. Good for one frame only, so nothing can have changed in between.
        static Genealogy sRlpKinOf;
        static uint sRlpKinFrame;
        static readonly List<Genealogy> sRlpWave = new List<Genealogy>();
        static readonly Dictionary<Genealogy, bool> sRlpKin = new Dictionary<Genealogy, bool>();

        static void RlpKin(Genealogy of)
        {
            uint f = GameUtils.GetFrameNumber();
            if (sRlpKinOf == of && sRlpKinFrame == f) return;
            sRlpKinOf = null;
            sRlpKin.Clear();
            sRlpWave.Clear();
            sRlpKin[of] = true;
            sRlpWave.Add(of);
            for (int step = 0, from = 0; step < 3; step++)
            {
                int to = sRlpWave.Count;
                for (; from < to; from++) RlpNext(sRlpWave[from], null);
            }
            sRlpWave.Clear();
            sRlpKinOf = of;
            sRlpKinFrame = f;
        }

        // Adds the next of kin of g, or (with ask) says whether one of them is known.
        static bool RlpNext(Genealogy g, Dictionary<Genealogy, bool> ask)
        {
            bool hit = RlpOne(g.Spouse, ask);
            foreach (Genealogy p in g.Parents)
            {
                hit |= RlpOne(p, ask);
                if (p != null) foreach (Genealogy s in p.Children) hit |= RlpOne(s, ask);  // brothers and sisters by birth
            }
            foreach (Genealogy c in g.Children) hit |= RlpOne(c, ask);
            List<Genealogy> more = sRlpSiblings.GetValue(g) as List<Genealogy>;
            if (more != null) foreach (Genealogy s in more) hit |= RlpOne(s, ask);
            return hit;
        }

        static bool RlpOne(Genealogy g, Dictionary<Genealogy, bool> ask)
        {
            if (g == null) return false;
            if (ask != null) return ask.ContainsKey(g);
            if (sRlpKin.ContainsKey(g)) return true;
            sRlpKin[g] = true;
            sRlpWave.Add(g);
            return false;
        }

        // No title for sure? The three rules at the end of EA's method are asked as EA does.
        static bool RlpStranger(SimDescription me, SimDescription other)
        {
            if (other == null || me.Genealogy == null || other.Genealogy == null) return false;
            if (GameUtils.IsAnyTravelBasedWorld() && GameStates.TravelerIds != null && GameStates.TravelerIds.Contains(me.SimDescriptionId)) return false;
            RlpKin(me.Genealogy);
            if (sRlpKin.ContainsKey(other.Genealogy) || RlpNext(other.Genealogy, sRlpKin)) return false;  // the second: links that only one side knows
            if (FutureDescendantService.IsAncestorOf(other, me) || FutureDescendantService.IsDescendantOf(other, me)) return false;
            Relationship r = Relationship.Get(me, other, false);
            return r == null || (!r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.AreLitterMates) && !r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HumanParentPetRel));
        }

        public class RlpTitleHook
        {
            public string TitleHook(SimDescription other)
            {
                try
                {
                    if (RlpStranger((SimDescription)(object)this, other) && RlpTry("familytitleskip", kRlpTitle))
                    {
                        RlpDone(true, kRlpTitle);
                        return string.Empty;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRlpTitle + 2]++; }
                return TitleOrig(other);
            }
            public string TitleOrig(SimDescription other) { return string.Empty; }
        }
    }
}
