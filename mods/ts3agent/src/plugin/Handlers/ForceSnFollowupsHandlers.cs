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
        static readonly string[] kFsfSwitch = { "motivefillswap", "unbreakablemore", "graffitiqueue" };
        const int kFsfFirst = 58080;  // would / fixed / errors, three slots a switch
        const BindingFlags kFsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate GameObject FsfFindFn(Lot lot);

        static void RegisterForceSnFollowups()
        {
            Dispatcher.Register("motivefillswap_force", delegate (Args a) { return ForceFsf(a, 0); });
            Dispatcher.Register("unbreakablemore_force", delegate (Args a) { return ForceFsf(a, 1); });
            Dispatcher.Register("graffitiqueue_force", delegate (Args a) { return ForceFsf(a, 2); });
        }

        static Sim sFsfA, sFsfB;
        static bool sFsfMermaid, sFsfSkillA, sFsfSkillB, sFsfDone, sFsfKept;
        static GameObject sFsfObj;
        static Upgrade sFsfHad;
        static int sFsfPicks;
        static GraffitiSurface sFsfWall;
        static int[] sFsfBase;

        static Sim FsfPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable && s.Service == null && s.SimDescription.AssignedRole == null
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff() && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.SimInRabbitHolePosture && !s.IsSleeping) return s;
            return null;
        }

        static object ForceFsf(Args a, int part)
        {
            RequireLive();
            string sw = kFsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsfBase != null; FsfUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFsfFirst + 3 * kFsfSwitch.Length) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FsfUndo();
                sFsfA = FsfPick(null);
                if (part == 2) sFsfB = FsfPick(sFsfA);
                if (sFsfA == null || (part == 2 && sFsfB == null)) { sFsfA = null; throw new McpException(sw + "_force: not enough free adults on a lot"); }
                sFsfBase = (int[])c.Clone();
                try { FsfSetup(part); }
                catch (Exception) { FsfUndo(); throw; }
                r["sim"] = sFsfA.FullName; r["sim2"] = sFsfB != null ? sFsfB.FullName : null; r["object"] = sFsfObj != null ? sFsfObj.GetType().Name : null;
                return r;
            }
            if (sFsfA == null || sFsfBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFsfBase = (int[])c.Clone();
                if (part == 0)
                {
                    sFsfA.Motives.SetValue(CommodityKind.MermaidDermalHydration, -20f);
                    BuffInstance nap;
                    if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.PowerNap, out nap)) throw new McpException("motivefillswap_force: no Power Nap moodlet in this install");
                    nap.mBuff.OnRemoval(sFsfA.BuffManager, nap.Clone());
                }
                else if (part == 1)
                {
                    FsfFindFn f = (FsfFindFn)Delegate.CreateDelegate(typeof(FsfFindFn), typeof(MagicGnomeEvil).GetMethod("FindBreakableObject", kFsfAll));  // static
                    for (int i = 0; i < 400; i++) if (f(sFsfObj.LotCurrent) == sFsfObj) sFsfPicks++;
                }
                else
                {
                    InteractionInstance paint = GraffitiSurface.Start.Singleton.CreateInstance(sFsfWall, sFsfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    // AddNext answers no without a word: ask EA's test first and tell its reason
                    InteractionInstanceParameters ip = paint.GetInteractionParameters();
                    GreyedOutTooltipCallback tip = null;
                    InteractionTestResult why = paint.InteractionDefinition.Test(ref ip, ref tip);
                    if (!InteractionDefinitionUtilities.IsPass(why) || !sFsfA.InteractionQueue.AddNext(paint)) throw new McpException("graffitiqueue_force: EA refuses the painting for " + sFsfA.FullName + ": " + why + (tip != null ? " (" + tip() + ")" : ""));
                    r["queued"] = true;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FsfCancelSecond));
                }
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int ws = kFsfFirst + part * 3;
            int would = c[ws] - sFsfBase[ws], fixd = c[ws + 1] - sFsfBase[ws + 1], err = c[ws + 2] - sFsfBase[ws + 2];
            bool broken, ok;
            string detail;
            if (part == 0) { ok = sFsfA.Motives.GetValue(CommodityKind.MermaidDermalHydration) > 50f; broken = !ok; detail = "hydration full after a Power Nap " + ok; }
            else if (part == 1) { broken = sFsfPicks > 0; ok = !broken; detail = "Unbreakable object picked by the evil gnome " + broken; }
            else { broken = sFsfDone && !sFsfKept; ok = sFsfDone && sFsfKept; detail = "second artist cancelled " + sFsfDone + ", painter kept " + sFsfKept + (sFsfDone ? "" : " (the step never saw " + sFsfA.FullName + " paint: does " + (sFsfA.CurrentInteraction != null ? sFsfA.CurrentInteraction.GetType().Name : "nothing") + ")"); }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsfSetup(int part)
        {
            if (part == 0)
            {
                if (!sFsfA.OccultManager.AddOccultType(OccultTypes.Mermaid, false, false, false)) throw new McpException("motivefillswap_force: could not make the NPC a mermaid (Island Paradise not installed?)");
                sFsfMermaid = true;
                if (!sFsfA.Motives.HasMotive(CommodityKind.MermaidDermalHydration)) throw new McpException("motivefillswap_force: the mermaid has no hydration motive");
                return;
            }
            Lot home = Household.ActiveHousehold.LotHome;
            if (part == 1)
            {
                foreach (GameObject o in home.GetObjects<GameObject>())
                    if (o.IsRepairable && !o.Repairable.Broken && !o.InUse && o.Upgradable != null && !o.Upgradable.Unbreakable) { sFsfObj = o; break; }
                if (sFsfObj == null) throw new McpException("unbreakablemore_force: no upgradable object on the home lot");
                sFsfHad = sFsfObj.Upgradable.CurrentUpgrade; sFsfObj.Upgradable.CurrentUpgrade = Upgrade.Unbreakable;
                return;
            }
            foreach (Sim s in new Sim[] { sFsfA, sFsfB })
                if (!s.SkillManager.HasElement(SkillNames.StreetArt)) { s.SkillManager.AddElement(SkillNames.StreetArt); if (s == sFsfA) sFsfSkillA = true; else sFsfSkillB = true; }
            // as EA's Prep Ground Mural makes it, but on a free spot of the home lot instead of the player's hand tool
            // the game ships ground murals of 2x2 and 3x3 only (OBJD "graffitiArtFloor2x2")
            IGameObject g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("graffitiArtFloor2x2", ProductVersion.EP9);
            sFsfWall = g as GraffitiSurface;
            if (sFsfWall == null) throw new McpException("graffitiqueue_force: the ground mural's product made " + (g == null ? "nothing (University Life not installed? " + Simulator.sCreateObjectError + ")" : g.GetType().Name));
            sFsfWall.mSize = 1;
            sFsfWall.MaterialAdditionalName = "Mural";
            sFsfWall.MuralType = StreetArtSkill.Type.GroundMural;
            FsfField("mIsPublicStreetArt").SetValue(sFsfWall, true);  // needs no tag bag and brings no police
            Sims3.Gameplay.RandomObjectPlacementParams where = new Sims3.Gameplay.RandomObjectPlacementParams(false, true);
            where.FglParams.BooleanConstraints = FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable;
            if (!Sims3.Gameplay.GlobalFunctions.PlaceObjectOnLot(sFsfWall, home, where)) throw new McpException("graffitiqueue_force: no free ground on the home lot");
            sFsfA.InteractionQueue.CancelAllInteractions();
            if (sFsfA.LotCurrent == home) return;
            // from another lot the walk alone outlasts the step
            if (sFsfA.Posture != sFsfA.Standing) throw new McpException("graffitiqueue_force: " + sFsfA.FullName + " is on another lot and not standing (posture " + sFsfA.Posture + ")");
            Vector3 at = sFsfWall.Position, face = Vector3.UnitZ;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(sFsfA, ref at, ref face)) throw new McpException("graffitiqueue_force: no free spot beside the mural for " + sFsfA.FullName);
            sFsfA.SetPosition(at); sFsfA.SetForward(face);
        }

        static FieldInfo FsfField(string name)
        {
            FieldInfo f = typeof(GraffitiSurface).GetField(name, kFsfAll);
            if (f == null) throw new McpException("graffitiqueue_force: GraffitiSurface." + name + " not found");
            return f;
        }

        // Once the first Sim paints: the second one's Start gets EA's Configure and Cleanup, as a queued and cancelled one does (at most about 100 real seconds).
        static void FsfCancelSecond()
        {
            for (int i = 0; i < 3000; i++)
            {
                Simulator.Sleep(0u);
                if (sFsfA == null || sFsfA.HasBeenDestroyed || sFsfB == null || sFsfWall == null) return;
                if (!sFsfWall.IsActorUsingMe(sFsfA) || !(sFsfA.CurrentInteraction is GraffitiSurface.Start)) continue;
                InteractionInstance second = GraffitiSurface.Start.Singleton.CreateInstance(sFsfWall, sFsfB, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                second.ConfigureInteraction();
                second.Cleanup();
                sFsfKept = FsfField("mPainter").GetValue(sFsfWall) == sFsfA;
                sFsfDone = true;
                return;
            }
        }

        static void FsfUndo()
        {
            if (sFsfA != null && !sFsfA.HasBeenDestroyed)
            {
                if (sFsfWall != null) sFsfA.InteractionQueue.CancelAllInteractions();
                if (sFsfMermaid) sFsfA.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
                if (sFsfSkillA) sFsfA.SkillManager.RemoveElement(SkillNames.StreetArt);
            }
            if (sFsfB != null && !sFsfB.HasBeenDestroyed && sFsfSkillB) sFsfB.SkillManager.RemoveElement(SkillNames.StreetArt);
            if (sFsfObj != null && !sFsfObj.HasBeenDestroyed) sFsfObj.Upgradable.CurrentUpgrade = sFsfHad;
            if (sFsfWall != null && !sFsfWall.HasBeenDestroyed) sFsfWall.Destroy();
            sFsfA = null; sFsfB = null; sFsfObj = null; sFsfWall = null; sFsfBase = null;
            sFsfMermaid = false; sFsfSkillA = false; sFsfSkillB = false; sFsfDone = false; sFsfKept = false; sFsfPicks = 0;
        }
    }
}
