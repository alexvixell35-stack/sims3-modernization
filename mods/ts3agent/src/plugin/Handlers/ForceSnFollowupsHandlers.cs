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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6903 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   motivefillswap_force:  an NPC made a mermaid, hydration -20, gets the end of a Power Nap. BROKEN = hydration stays low.
    //   unbreakablemore_force: one object of a home is made Unbreakable; EA's search of the evil gnome runs 400 times. BROKEN = it is picked.
    //   graffitiqueue_force:   an NPC paints a public ground mural, another one's queued Start is cleaned up. BROKEN = the painter is gone.
    public static partial class Handlers
    {
        static readonly string[] kFsfxSwitch = { "motivefillswap", "unbreakablemore", "graffitiqueue" };
        const int kFsfxFirst = 58080;  // would / fixed / errors, three slots a switch
        const BindingFlags kFsfxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate GameObject FsfxFindFn(Lot lot);

        static void RegisterForceSnFollowups()
        {
            Dispatcher.Register("motivefillswap_force", delegate (Args a) { return ForceFsf(a, 0); });
            Dispatcher.Register("unbreakablemore_force", delegate (Args a) { return ForceFsf(a, 1); });
            Dispatcher.Register("graffitiqueue_force", delegate (Args a) { return ForceFsf(a, 2); });
        }

        static Sim sFsfxA, sFsfxB;
        static InteractionInstance sFsfxUp;
        static bool sFsfxReady, sFsfxMermaid, sFsfxSkillA, sFsfxSkillB, sFsfxDone, sFsfxKept;
        static GameObject sFsfxObj;
        static Upgrade sFsfxHad;
        static int sFsfxPicks;
        static GraffitiSurface sFsfxWall;
        static int[] sFsfxBase;

        static Sim FsfxPick(Sim not, bool standing)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && (!standing || s.Posture == s.Standing) && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable && s.Service == null && s.SimDescription.AssignedRole == null
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff() && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.SimInRabbitHolePosture && !s.IsSleeping) return s;
            return null;
        }

        static object ForceFsf(Args a, int part)
        {
            RequireLive();
            string sw = kFsfxSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsfxBase != null; FsfxUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFsfxFirst + 3 * kFsfxSwitch.Length) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FsfxUndo();
                sFsfxA = part == 2 ? FsfxPick(null, true) ?? FsfxPick(null, false) : FsfxPick(null, false);  // the painter is brought to the mural: rather one who stands already
                if (part == 2) sFsfxB = FsfxPick(sFsfxA, false);
                if (sFsfxA == null || (part == 2 && sFsfxB == null)) { sFsfxA = null; throw new McpException(sw + "_force: not enough free adults on a lot"); }
                sFsfxBase = (int[])c.Clone();
                try { FsfxSetup(part); }
                catch (Exception) { FsfxUndo(); throw; }
                r["sim"] = sFsfxA.FullName; r["sim2"] = sFsfxB != null ? sFsfxB.FullName : null; r["object"] = sFsfxObj != null ? sFsfxObj.GetType().Name : null;
                return r;
            }
            if (sFsfxA == null || sFsfxBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "ready")
            {
                if (part != 2) throw new McpException(sw + "_force: op ready is for graffitiqueue only");
                if (!sFsfxReady && FsfxStand(sFsfxA)) { FsfxBring(); sFsfxReady = true; }
                r["ready"] = sFsfxReady; r["posture"] = sFsfxA.Posture != null ? sFsfxA.Posture.ToString() : "none";
                return r;
            }
            if (op == "trigger" && part == 2 && !sFsfxReady) throw new McpException("graffitiqueue_force: setup: " + sFsfxA.FullName + " does not stand yet (posture " + sFsfxA.Posture + "); poll op ready first");
            if (op == "trigger")
            {
                sFsfxBase = (int[])c.Clone();
                if (part == 0)
                {
                    sFsfxA.Motives.SetValue(CommodityKind.MermaidDermalHydration, -20f);
                    BuffInstance nap;
                    if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.PowerNap, out nap)) throw new McpException("motivefillswap_force: no Power Nap moodlet in this install");
                    nap.mBuff.OnRemoval(sFsfxA.BuffManager, nap.Clone());
                }
                else if (part == 1)
                {
                    FsfxFindFn f = (FsfxFindFn)Delegate.CreateDelegate(typeof(FsfxFindFn), typeof(MagicGnomeEvil).GetMethod("FindBreakableObject", kFsfxAll));  // static
                    for (int i = 0; i < 400; i++) if (f(sFsfxObj.LotCurrent) == sFsfxObj) sFsfxPicks++;
                }
                else
                {
                    sFsfxA.InteractionQueue.CancelAllInteractions();  // what he began on his own since op ready
                    InteractionInstance paint = GraffitiSurface.Start.Singleton.CreateInstance(sFsfxWall, sFsfxA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    // AddNext answers no without a word: ask EA's test first and tell its reason
                    InteractionInstanceParameters ip = paint.GetInteractionParameters();
                    GreyedOutTooltipCallback tip = null;
                    InteractionTestResult why = paint.InteractionDefinition.Test(ref ip, ref tip);
                    if (!InteractionDefinitionUtilities.IsPass(why) || !sFsfxA.InteractionQueue.AddNext(paint)) throw new McpException("graffitiqueue_force: EA refuses the painting for " + sFsfxA.FullName + ": " + why + (tip != null ? " (" + tip() + ")" : ""));
                    r["queued"] = true;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FsfxCancelSecond));
                }
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int ws = kFsfxFirst + part * 3;
            int would = c[ws] - sFsfxBase[ws], fixd = c[ws + 1] - sFsfxBase[ws + 1], err = c[ws + 2] - sFsfxBase[ws + 2];
            bool broken, ok;
            string detail;
            if (part == 0) { ok = sFsfxA.Motives.GetValue(CommodityKind.MermaidDermalHydration) > 50f; broken = !ok; detail = "hydration full after a Power Nap " + ok; }
            else if (part == 1) { broken = sFsfxPicks > 0; ok = !broken; detail = "Unbreakable object picked by the evil gnome " + broken; }
            else { broken = sFsfxDone && !sFsfxKept; ok = sFsfxDone && sFsfxKept; detail = "second artist cancelled " + sFsfxDone + ", painter kept " + sFsfxKept + (sFsfxDone ? "" : " (the step never saw " + sFsfxA.FullName + " paint: does " + (sFsfxA.CurrentInteraction != null ? sFsfxA.CurrentInteraction.GetType().Name : "nothing") + ")"); }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsfxSetup(int part)
        {
            if (part == 0)
            {
                if (!sFsfxA.OccultManager.AddOccultType(OccultTypes.Mermaid, false, false, false)) throw new McpException("motivefillswap_force: could not make the NPC a mermaid (Island Paradise not installed?)");
                sFsfxMermaid = true;
                if (!sFsfxA.Motives.HasMotive(CommodityKind.MermaidDermalHydration)) throw new McpException("motivefillswap_force: the mermaid has no hydration motive");
                return;
            }
            Lot home = Household.ActiveHousehold.LotHome;
            if (part == 1)
            {
                foreach (GameObject o in home.GetObjects<GameObject>())
                    if (o.IsRepairable && !o.Repairable.Broken && !o.InUse && o.Upgradable != null && !o.Upgradable.Unbreakable) { sFsfxObj = o; break; }
                if (sFsfxObj == null) throw new McpException("unbreakablemore_force: no upgradable object on the home lot");
                sFsfxHad = sFsfxObj.Upgradable.CurrentUpgrade; sFsfxObj.Upgradable.CurrentUpgrade = Upgrade.Unbreakable;
                return;
            }
            foreach (Sim s in new Sim[] { sFsfxA, sFsfxB })
                if (!s.SkillManager.HasElement(SkillNames.StreetArt)) { s.SkillManager.AddElement(SkillNames.StreetArt); if (s == sFsfxA) sFsfxSkillA = true; else sFsfxSkillB = true; }
            // as EA's Prep Ground Mural makes it, but on a free spot of the home lot instead of the player's hand tool
            // the game ships ground murals of 2x2 and 3x3 only (OBJD "graffitiArtFloor2x2")
            IGameObject g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("graffitiArtFloor2x2", ProductVersion.EP9);
            sFsfxWall = g as GraffitiSurface;
            if (sFsfxWall == null) throw new McpException("graffitiqueue_force: the ground mural's product made " + (g == null ? "nothing (University Life not installed? " + Simulator.sCreateObjectError + ")" : g.GetType().Name));
            sFsfxWall.mSize = 1;
            sFsfxWall.MaterialAdditionalName = "Mural";
            sFsfxWall.MuralType = StreetArtSkill.Type.GroundMural;
            FsfxField("mIsPublicStreetArt").SetValue(sFsfxWall, true);  // needs no tag bag and brings no police
            Sims3.Gameplay.RandomObjectPlacementParams where = new Sims3.Gameplay.RandomObjectPlacementParams(false, true);
            where.FglParams.BooleanConstraints = FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable;
            if (!Sims3.Gameplay.GlobalFunctions.PlaceObjectOnLot(sFsfxWall, home, where)) throw new McpException("graffitiqueue_force: no free ground on the home lot");
            FsfxStand(sFsfxA);  // op ready brings him to the mural once he stands
        }

        // Ends what the Sim does. EA's own order takes him out of a seat or a conversation; it runs after this call.
        static bool FsfxStand(Sim s)
        {
            if (sFsfxUp != null && s.InteractionQueue.HasInteraction(sFsfxUp)) return false;  // on his way: a second cancel would stop that too
            s.InteractionQueue.CancelAllInteractions();
            if (s.Posture == s.Standing) return true;
            sFsfxUp = s.Posture != null ? s.Posture.GetStandingTransition() : null;
            if (sFsfxUp != null) s.InteractionQueue.AddNext(sFsfxUp);
            return false;
        }

        // From another lot the walk alone outlasts the step: he is put beside the mural.
        static void FsfxBring()
        {
            Vector3 at = sFsfxWall.Position, face = Vector3.UnitZ;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sFsfxA, ref at, ref face)) throw new McpException("graffitiqueue_force: no free spot beside the mural for " + sFsfxA.FullName);
            sFsfxA.SetPosition(at); sFsfxA.SetForward(face);
        }

        static FieldInfo FsfxField(string name)
        {
            FieldInfo f = typeof(GraffitiSurface).GetField(name, kFsfxAll);
            if (f == null) throw new McpException("graffitiqueue_force: GraffitiSurface." + name + " not found");
            return f;
        }

        // Once the first Sim paints: the second one's Start gets EA's Configure and Cleanup, as a queued and cancelled one does (at most about 100 real seconds).
        static void FsfxCancelSecond()
        {
            for (int i = 0; i < 3000; i++)
            {
                Simulator.Sleep(0u);
                if (sFsfxA == null || sFsfxA.HasBeenDestroyed || sFsfxB == null || sFsfxWall == null) return;
                if (!sFsfxWall.IsActorUsingMe(sFsfxA) || !(sFsfxA.CurrentInteraction is GraffitiSurface.Start)) continue;
                GraffitiSurface.Start.Singleton.CreateInstance(sFsfxWall, sFsfxA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Cleanup();  // his own second order, cancelled while it waits
                bool own = FsfxField("mPainter").GetValue(sFsfxWall) == sFsfxA;
                InteractionInstance second = GraffitiSurface.Start.Singleton.CreateInstance(sFsfxWall, sFsfxB, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                second.ConfigureInteraction();
                second.Cleanup();
                sFsfxKept = own && FsfxField("mPainter").GetValue(sFsfxWall) == sFsfxA;
                sFsfxDone = true;
                return;
            }
        }

        static void FsfxUndo()
        {
            if (sFsfxA != null && !sFsfxA.HasBeenDestroyed)
            {
                if (sFsfxWall != null) sFsfxA.InteractionQueue.CancelAllInteractions();
                if (sFsfxMermaid) sFsfxA.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
                if (sFsfxSkillA) sFsfxA.SkillManager.RemoveElement(SkillNames.StreetArt);
            }
            if (sFsfxB != null && !sFsfxB.HasBeenDestroyed && sFsfxSkillB) sFsfxB.SkillManager.RemoveElement(SkillNames.StreetArt);
            if (sFsfxObj != null && !sFsfxObj.HasBeenDestroyed) sFsfxObj.Upgradable.CurrentUpgrade = sFsfxHad;
            if (sFsfxWall != null && !sFsfxWall.HasBeenDestroyed) sFsfxWall.Destroy();
            sFsfxA = null; sFsfxB = null; sFsfxObj = null; sFsfxWall = null; sFsfxBase = null;
            sFsfxUp = null; sFsfxReady = false; sFsfxMermaid = false; sFsfxSkillA = false; sFsfxSkillB = false; sFsfxDone = false; sFsfxKept = false; sFsfxPicks = 0;
        }
    }
}
