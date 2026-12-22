using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Errands in rabbit holes (docs/11602). Four switches, all ON by default. No tuning value changes and nothing of ours goes into the save.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   combouselist     [103060-103062] a part of a combined building knows which Sims are inside for it
    //   sellscienceguard [103063-103065] selling insects, samples, spirits or scripts skips what is no longer in the pocket
    //   divingworknone   [103066-103068] "Check for diving work" says so when there is none
    //   ghostrestorepay  [103069-103071] a pet's ghost can be restored when only the pets' places are free, instead of paid for and refused
    public static partial class Fixes
    {
        const int kRheUse = 103060, kRheSell = 103063, kRheDive = 103066, kRheGhost = 103069;

        const BindingFlags kRheAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). RheDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool RheTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void RheDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool RheHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sRheRestore = typeof(ScienceLab).GetNestedType("RestoreGhost", kRheAll), sRheArrest = typeof(SimArrestSituation).GetNestedType("MakeArrest", kRheAll), sRheDrinks = typeof(ScienceLab).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.GetDrinks");
        static readonly FieldInfo sRheUrn = sRheRestore != null ? sRheRestore.GetField("mUrn", kRheAll) : null;

        // simler90's core mod references a helper assembly of this name. Its Stadium reads the building's list itself, so EA's bug is not there.
        static bool RheCoreMod()
        {
            foreach (AssemblyName n in typeof(Stadium).Assembly.GetReferencedAssemblies()) if (n.Name == "simler90Extras") return true;
            return false;
        }

        static void ApplyRabbitErrands()
        {
            if (ShortcutOn("combouselist"))
            {
                if (RheCoreMod()) AppliedLog().Add("combouselist: simler90's core mod reads the building's list in Stadium.PlayerWinPercentage, that part is not installed");
                else Patch(typeof(Stadium), "PlayerWinPercentage", new Type[] { typeof(List<Sim>).MakeByRefType() }, typeof(RheWinHook), "WinHook", "WinOrig");
                Patch(typeof(Stadium), "EndPlayerConcert", Type.EmptyTypes, typeof(RheStadiumHook), "EndHook", "EndOrig");
                Patch(typeof(Theatre), "EndPlayerConcert", Type.EmptyTypes, typeof(RheTheatreHook), "EndHook", "EndOrig");
                Patch(typeof(RabbitHole.RaidRabbitHole), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(RheRaidHook), "LoopHook", "LoopOrig");
                Patch(typeof(RabbitHole.StealSpaceRocks), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(RheRocksHook), "LoopHook", "LoopOrig");
                if (RheHave("combouselist", sRheArrest, "SimArrestSituation.MakeArrest"))
                    Patch(sRheArrest, "Init", new Type[] { typeof(SimArrestSituation) }, typeof(RheArrestHook), "InitHook", "InitOrig");  // for combouselist
                Patch(typeof(RabbitHole.ArrestSimInRabbitHole), "InRabbitHole", Type.EmptyTypes, typeof(RheCopHook), "InHook", "InOrig");
                if (RheHave("combouselist", sRheDrinks, "GetDrinks"))
                    Patch(sRheDrinks, "PlaySocialGame", Type.EmptyTypes, typeof(RheDrinksHook), "PlayHook", "PlayOrig");  // for combouselist
            }
            if (ShortcutOn("sellscienceguard"))
            {
                Patch(typeof(ScienceLab).GetNestedType("SellInsect", kRheAll), "InRabbitHole", Type.EmptyTypes, typeof(RheInsectHook), "SellHook", "SellOrig");
                Patch(typeof(ScienceLab).GetNestedType("SellSamples", kRheAll), "InRabbitHole", Type.EmptyTypes, typeof(RheSampleHook), "SellHook", "SellOrig");
                Patch(typeof(ScienceLab).GetNestedType("SellSpirit", kRheAll), "InRabbitHole", Type.EmptyTypes, typeof(RheSpiritHook), "SellHook", "SellOrig");
                Patch(typeof(MovieSet).GetNestedType("SellScript", kRheAll), "InRabbitHole", Type.EmptyTypes, typeof(RheScriptHook), "SellHook", "SellOrig");
            }
            if (ShortcutOn("divingworknone"))
                Patch(typeof(RabbitHole.CheckForDivingWork), "InRabbitHole", Type.EmptyTypes, typeof(RheDiveHook), "LookHook", "LookOrig");
            if (ShortcutOn("ghostrestorepay") && RheHave("ghostrestorepay", sRheUrn, "ScienceLab.RestoreGhost.mUrn"))
                Patch(typeof(Household), "CanAddSpeciesToHousehold", new Type[] { typeof(CASAgeGenderFlags) }, typeof(RheRoomHook), "RoomHook", "RoomOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Belongs a Sim of the building's list to this part? When what he does there is for this part and the part does not know him yet.
        internal static bool RheLends(bool piece, bool forIt, bool known) { return piece && forIt && !known; }

        // Must a thing be left out of the sale? EA asks for the owner of the pocket without asking whether there is a pocket.
        internal static bool RheGone(bool there, bool inPocket) { return !there || !inPocket; }

        // ---- combouselist -----------------------------------------------------------------------------------------------

        // The Sims of the building who are inside for this part are put on the part's own list; the caller takes them off again. Null: nobody.
        static List<Sim> RheLend(RabbitHole part)
        {
            try
            {
                List<Sim> lent = null;
                if (part == null || !RhPiece(part)) return null;
                foreach (Sim s in part.RabbitHoleProxy.ActorsUsingMe)
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    InteractionInstance now = s.CurrentInteraction;
                    if (!RheLends(true, now != null && now.Target == part, part.ActorsUsingMe.Contains(s))) continue;
                    if (lent == null) lent = new List<Sim>();
                    lent.Add(s);
                }
                if (lent == null || !RheTry("combouselist", kRheUse)) return null;
                part.ActorsUsingMe.AddRange(lent);  // EA's list itself: no reservation, no event
                RheDone(part.ActorsUsingMe.Contains(lent[0]), kRheUse);
                return lent;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRheUse + 2]++; }
            return null;
        }

        static void RheBack(RabbitHole part, List<Sim> lent)
        {
            if (lent != null) foreach (Sim s in lent) part.ActorsUsingMe.Remove(s);
        }

        public class RheWinHook
        {
            public float WinHook(ref List<Sim> playerTeam)
            {
                RabbitHole r = (RabbitHole)(object)this;
                List<Sim> l = RheLend(r);
                try { return WinOrig(ref playerTeam); } finally { RheBack(r, l); }
            }
            public float WinOrig(ref List<Sim> playerTeam) { return 0f; }
        }

        public class RheStadiumHook
        {
            public void EndHook()
            {
                RabbitHole r = (RabbitHole)(object)this;
                List<Sim> l = RheLend(r);
                try { EndOrig(); } finally { RheBack(r, l); }
            }
            public void EndOrig() { }
        }

        public class RheTheatreHook
        {
            public void EndHook()
            {
                RabbitHole r = (RabbitHole)(object)this;
                List<Sim> l = RheLend(r);
                try { EndOrig(); } finally { RheBack(r, l); }
            }
            public void EndOrig() { }
        }

        public class RheRaidHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                RabbitHole r = ((InteractionInstance)(object)this).Target as RabbitHole;
                List<Sim> l = RheLend(r);
                try { LoopOrig(smc, loopData); } finally { RheBack(r, l); }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        public class RheRocksHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                RabbitHole r = ((InteractionInstance)(object)this).Target as RabbitHole;
                List<Sim> l = RheLend(r);
                try { LoopOrig(smc, loopData); } finally { RheBack(r, l); }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        public class RheArrestHook
        {
            public void InitHook(SimArrestSituation parent)
            {
                RabbitHole r = parent != null ? parent.SimsLocation : null;
                List<Sim> l = RheLend(r);
                try { InitOrig(parent); } finally { RheBack(r, l); }
            }
            public void InitOrig(SimArrestSituation parent) { }
        }

        // The policeman asks once, before he waits three minutes: the names leave the list again as soon as he waits.
        static void RheForNow(RabbitHole r)
        {
            List<Sim> l = RheLend(r);
            if (l != null) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { RheBack(r, l); }));
        }

        public class RheCopHook
        {
            public bool InHook()
            {
                RheForNow(((InteractionInstance)(object)this).Target as RabbitHole);
                return InOrig();
            }
            public bool InOrig() { return false; }
        }

        public class RheDrinksHook
        {
            public void PlayHook()
            {
                RheForNow(((InteractionInstance)(object)this).Target as RabbitHole);
                PlayOrig();
            }
            public void PlayOrig() { }
        }

        // ---- sellscienceguard -------------------------------------------------------------------------------------------

        // Takes the things out of the order that are not in a pocket any more. EA's loop and its count then see only what can be sold.
        static void RheClean(object order, string list)
        {
            try
            {
                FieldInfo f = order.GetType().GetField(list, kRheAll);
                IList l = f != null ? f.GetValue(order) as IList : null;
                if (l == null) { PatchCounters()[kRheSell + 2]++; return; }
                Sim me = ((InteractionInstance)order).InstanceActor as Sim;
                int gone = 0, crash = 0;
                for (int i = 0; i < l.Count; i++)
                {
                    GameObject g = l[i] as GameObject;
                    ItemComponent c = g != null ? g.ItemComp : null;
                    if (!RheGone(g != null && c != null && !g.HasBeenDestroyed, c != null && c.InventoryParent != null && c.InventoryParent.Owner == me)) continue;
                    gone++;
                    if (g == null || (c != null && c.InventoryParent == null)) crash++;
                }
                if (gone == 0) return;
                if (!ShortcutOn("sellscienceguard")) { if (crash > 0) PatchCounters()[kRheSell]++; return; }
                IList keep = (IList)Activator.CreateInstance(f.FieldType);  // the player's list is not touched
                foreach (object o in l)
                {
                    GameObject g = o as GameObject;
                    ItemComponent c = g != null ? g.ItemComp : null;
                    if (!RheGone(g != null && c != null && !g.HasBeenDestroyed, c != null && c.InventoryParent != null && c.InventoryParent.Owner == me)) keep.Add(o);
                }
                f.SetValue(order, keep);
                if (crash > 0) RheDone(keep.Count == l.Count - gone, kRheSell);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRheSell + 2]++; }
        }

        public class RheInsectHook
        {
            public bool SellHook() { RheClean(this, "TerrariumsToSell"); return SellOrig(); }
            public bool SellOrig() { return false; }
        }

        public class RheSampleHook
        {
            public bool SellHook() { RheClean(this, "SamplesToSell"); return SellOrig(); }
            public bool SellOrig() { return false; }
        }

        public class RheSpiritHook
        {
            public bool SellHook() { RheClean(this, "SpiritsToSell"); return SellOrig(); }
            public bool SellOrig() { return false; }
        }

        public class RheScriptHook
        {
            public bool SellHook() { RheClean(this, "ScriptsToSell"); return SellOrig(); }
            public bool SellOrig() { return false; }
        }

        // ---- divingworknone ---------------------------------------------------------------------------------------------

        // The Sim who will hear that there is nothing for him; null when there is a job.
        static Sim RheNoDive(InteractionInstance look)
        {
            try
            {
                Sim s = look.InstanceActor as Sim;
                RabbitHole.CheckForDivingWork.Definition d = look.InteractionDefinition as RabbitHole.CheckForDivingWork.Definition;
                if (s == null || s.OpportunityManager == null || d == null || d.DivingTuning == null) return null;
                foreach (OpportunityNames n in d.DivingTuning.AvailableOpportunities) if (s.OpportunityManager.IsOpportunityAvailable(n)) return null;
                return RheTry("divingworknone", kRheDive) ? s : null;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRheDive + 2]++; }
            return null;
        }

        public class RheDiveHook
        {
            public bool LookHook()
            {
                Sim s = RheNoDive((InteractionInstance)(object)this);
                bool ok = LookOrig();
                try
                {
                    if (s != null)
                    {
                        s.ShowTNSIfSelectable(Localization.LocalizeString("Ui/Tooltip/HUD/Career:NoJobsAvailable"), StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, s.ObjectId);
                        RheDone(true, kRheDive);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRheDive + 2]++; }
                return ok;
            }
            public bool LookOrig() { return false; }
        }

        // ---- ghostrestorepay --------------------------------------------------------------------------------------------

        public class RheRoomHook
        {
            public bool RoomHook(CASAgeGenderFlags species)
            {
                bool room = RoomOrig(species);
                if (room || species != CASAgeGenderFlags.Human) return room;
                try
                {
                    // EA asked for the ghost's own species before it took the money, and asks for a human in Urnstone.GhostToPlayableGhost
                    IScriptProxy p = Simulator.GetProxy(Simulator.CurrentTask);
                    Sim s = p != null ? p.Target as Sim : null;
                    InteractionInstance now = s != null ? s.CurrentInteraction : null;
                    if (now == null || now.GetType() != sRheRestore) return room;
                    Sims3.Gameplay.Objects.Urnstone u = sRheUrn.GetValue(now) as Sims3.Gameplay.Objects.Urnstone;
                    if (u == null || u.DeadSimsDescription == null || u.DeadSimsDescription.IsHuman || !RoomOrig(u.DeadSimsDescription.Species) || !RheTry("ghostrestorepay", kRheGhost)) return room;
                    RheDone(true, kRheGhost);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRheGhost + 2]++; }
                return room;
            }
            public bool RoomOrig(CASAgeGenderFlags species) { return false; }
        }
    }
}
