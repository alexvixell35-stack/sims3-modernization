// docs/handoff/clouded-death-1228.md: ends every death on a far, unseen lot with EA's own code, then lets the reaper go.
// OsDeathCore.Plan decides and orders the steps; this file only reads the game and runs them.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        sealed class OsGrave { public Urnstone G; public SimDescription D; public Lot L; public int Passes; }
        const int kOsFadePasses = 6;   // EA's fade takes 5 s; past this its alarm is lost and the grave rule runs here
        static readonly Dictionary<ulong, int> sOsDeathActs = new Dictionary<ulong, int>();   // dying Sim: passes since the action
        static readonly Dictionary<ulong, bool> sOsDeathLots = new Dictionary<ulong, bool>(); // acted here, the reaper is still ours to end
        static readonly List<OsGrave> sOsGraves = new List<OsGrave>();
        static readonly Type kOsReap = typeof(GrimReaperSituation.ReapSoul);
        static readonly FieldInfo sOsProgress = kOsReap.GetField("mDeathProgress", kInstAll), sOsReapSmc = kOsReap.GetField("mSMCDeath", kInstAll), sOsReapGrave = kOsReap.GetField("mGrave", kInstAll);
        static readonly MethodInfo sOsCreateGrave = kOsReap.GetMethod("CreateGraveStone", kInstAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sOsPetRoll = typeof(GrimReaperSituation).GetMethod("CheckAndSetPetSavior", kInstAll, null, new Type[] { typeof(Sim) }, null);
        static readonly MethodInfo sOsKnown = OsKnownFind();   // EA's class is internal
        static MethodInfo OsKnownFind()
        {
            Type t = typeof(Sims3.Gameplay.StoryProgression.StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            if (t == null) return null;
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (m.Name == "HasSignificantRelationship" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(Household)) return m;
            return null;
        }
        static bool sOsDeathMissingSaid;

        // world load and unload
        static void OsDeathReset() { sOsDeathActs.Clear(); sOsDeathLots.Clear(); sOsGraves.Clear(); }

        // true = the lot holds this round. The caller has tested that the lot is far and unseen
        internal static bool OsDeathPass(Lot lot)
        {
            if (!Instantiator.kCloudedOtherSims || !Instantiator.kCloudedOtherSimsDeath) return false;
            if (sOsProgress == null || sOsReapSmc == null || sOsReapGrave == null || sOsCreateGrave == null || sOsPetRoll == null || sOsKnown == null)
            {
                if (!sOsDeathMissingSaid) { sOsDeathMissingSaid = true; DiagLine("other-sims: death act=hold why=handle missing"); }
                return false;   // the dying Sim itself still holds the lot in OsMayClear
            }
            List<Sim> here = new List<Sim>();
            Sim reaper = null; GrimReaperSituation gs = null;
            string why;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.LotCurrent != lot) continue;
                if (CqHousehold(s, out why)) return false;   // a household Sim keeps the lot, EA plays the death
                here.Add(s);
                GrimReaperSituation g = ServiceSituation.FindServiceSituationInvolving(s) as GrimReaperSituation;
                if (g != null && g.Worker == s) { reaper = s; gs = g; }
            }
            GrimReaperSituation.ReapSoul scene = reaper == null ? null : reaper.CurrentInteraction as GrimReaperSituation.ReapSoul;
            bool acted = false, reaping = scene != null; int dying = 0;
            foreach (Sim s in here)
            {
                Urnstone.KillSim kill = s.CurrentInteraction as Urnstone.KillSim;
                if (kill == null) { sOsDeathActs.Remove(s.SimDescription.SimDescriptionId); continue; }
                dying++;
                if (acted) continue;   // one death a pass: the reaper's reset or the grave of the first comes before the next
                acted = OsDeathOne(s, lot, kill, reaper, gs, scene);
            }
            bool fading = OsGravesFading(lot), ours = sOsDeathLots.ContainsKey(lot.LotId);
            if (gs != null && OsDeathCore.ReaperMayLeave(ours, dying > 0, reaping, fading))
            {
                sOsDeathLots.Remove(lot.LotId);
                try { gs.PetSavior = null; gs.EndService(); OsDeathSay(reaper, lot, "service", "ended"); }
                catch (Exception x) { OsDeathSay(reaper, lot, "hold", "reaper: threw " + x.GetType().Name); }
                return true;
            }
            return acted || OsDeathCore.LotHolds(dying, reaping, fading);
        }

        // true = steps were run (or failed half way)
        static bool OsDeathOne(Sim s, Lot lot, Urnstone.KillSim kill, Sim reaper, GrimReaperSituation gs, GrimReaperSituation.ReapSoul scene)
        {
            SimDescription d = s.SimDescription;
            ulong id = d.SimDescriptionId;
            string why; int passes;
            if (sOsDeathActs.TryGetValue(id, out passes)) sOsDeathActs[id] = ++passes;
            OsDeathCore.Out o;
            bool rolled = false;
            Sim savior = null;
            try
            {
                OsDeathCore.In i = new OsDeathCore.In();
                i.Exempt = CqHousehold(s, out why);
                i.Dying = true;
                i.Ended = d.Household == null;
                i.Pet = d.IsPet;
                i.Special = lot.IsDivingLot || d.IsMermaid || s.Parent != null || scene is GrimReaperSituation.ReapSoulDiving || (gs != null && gs.ChessOpponent != null) || OsDeathHorses(d);
                i.Reaper = gs != null; i.Smc = gs != null && gs.SMCDeath != null;
                i.Reaping = scene != null && scene.Target == s; i.ReaperBusy = scene != null && scene.Target != s;
                i.Home = Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome == lot;
                i.Unlucky = s.TraitManager != null && s.TraitManager.HasElement((Sims3.Gameplay.ActorSystems.TraitNames)0x4c800171bd46b00UL);
                i.OldAge = (int)d.DeathStyle == 1;
                i.Style19 = (int)d.DeathStyle == 19 && s.TraitManager != null;
                i.Style19Trait = i.Style19 && s.TraitManager.HasElement((Sims3.Gameplay.ActorSystems.TraitNames)0xbfd4014f0551ca30UL);
                i.Flower = s.Inventory != null && s.Inventory.Find<DeathFlower>() != null;
                i.PassesSinceAct = passes;
                if (i.Reaping) { i.Progress = Convert.ToInt32(sOsProgress.GetValue(scene)); i.Grave = sOsReapGrave.GetValue(scene) != null; }
                if (OsDeathCore.AskPet(i))
                {
                    rolled = true;
                    i.PetSaved = (bool)sOsPetRoll.Invoke(gs, new object[] { s });
                    savior = gs.PetSavior;
                }
                o = OsDeathCore.Plan(i);
            }
            catch (Exception x) { OsDeathSay(s, lot, "hold", "read threw " + x.GetType().Name); return false; }
            finally { if (rolled) gs.PetSavior = null; }   // or the next death counts as saved by the pet
            if (o.Steps.Length == 0) { OsDeathSay(s, lot, OsDeathCore.ActName(o.Act), o.Why); return false; }
            if (CqHousehold(s, out why)) { OsDeathSay(s, lot, "hold", "household:" + why); return false; }   // again right before the first step
            sOsDeathActs[id] = 1;
            sOsDeathLots[lot.LotId] = true;
            bool ok = OsDeathRun(o, s, d, lot, kill, reaper, gs, scene, savior, out why);
            OsDeathSay(s, lot, ok ? OsDeathCore.ActName(o.Act) : "hold", ok ? o.Why : why);
            return true;
        }

        static bool OsDeathRun(OsDeathCore.Out o, Sim s, SimDescription d, Lot lot, Urnstone.KillSim kill, Sim reaper, GrimReaperSituation gs, GrimReaperSituation.ReapSoul scene, Sim savior, out string why)
        {
            GrimReaperSituation.ReapSoul ri = null;
            Urnstone grave = null;
            Household hh = d.Household;
            bool was = kill.CancelDeath, final = false; string at = "";
            why = null;
            try
            {
                foreach (string step in o.Steps)
                {
                    at = step;
                    switch (step)
                    {
                        case OsDeathCore.kNoCancel: kill.CancelDeath = false; break;
                        case OsDeathCore.kStyleLives:   // EA's Run does both before its rescue; Cleanup then resurrects at 5
                            if (Convert.ToInt32(sOsProgress.GetValue(scene)) <= 2) ((Urnstone)sOsReapGrave.GetValue(scene)).GhostSetup(s, false);
                            OsSetProgress(scene, 5);
                            break;
                        case OsDeathCore.kResetReaper:
                            final = true;
                            OsGraveWatch(sOsReapGrave.GetValue(scene) as Urnstone, d, lot);
                            reaper.SetObjectToReset();
                            break;
                        case OsDeathCore.kPrepare:
                            ri = (d.IsPet ? GrimReaperSituation.ReapPetSoul.PetSingleton : GrimReaperSituation.ReapSoul.Singleton)
                                .CreateInstance(s, reaper, new InteractionPriority(InteractionPriorityLevel.High), false, false) as GrimReaperSituation.ReapSoul;
                            if (ri == null || !(bool)sOsCreateGrave.Invoke(ri, null)) throw new InvalidOperationException("no grave");
                            grave = sOsReapGrave.GetValue(ri) as Urnstone;
                            sOsReapSmc.SetValue(ri, gs.SMCDeath);
                            break;
                        case OsDeathCore.kEaCleanup:
                            final = true;
                            OsGraveWatch(grave, d, lot);
                            ri.Cleanup();
                            break;
                        case OsDeathCore.kDone: OsSetProgress(ri, 8); break;
                        case OsDeathCore.kGrave:
                            grave = Urnstone.CreateGrave(d, true, false);
                            if (grave == null) throw new InvalidOperationException("no grave");
                            break;
                        case OsDeathCore.kPlace:
                            if (!Sims3.Gameplay.GlobalFunctions.PlaceAtGoodLocation(grave, new World.FindGoodLocationParams(s.Position), false)) grave.SetPosition(s.Position);
                            grave.OnHandToolMovement();
                            break;
                        case OsDeathCore.kSchool: if (d.IsEnrolledInBoardingSchool()) d.BoardingSchool.OnRemovedFromSchool(); break;
                        case OsDeathCore.kFinalize: final = true; Urnstone.FinalizeSimDeath(d, hh, false); break;
                        case OsDeathCore.kCounters:
                            grave.MinuteOfDeath = (int)Math.Floor(SimClock.ConvertFromTicks(SimClock.CurrentTime().Ticks, TimeUnit.Minutes)) % 60;
                            if (s.DeathReactionBroadcast != null) { s.DeathReactionBroadcast.Dispose(); s.DeathReactionBroadcast = null; }
                            lot.LastDiedSim = d;
                            lot.NumDeathsOnLot++;
                            if (Sims3.Gameplay.ChildAndTeenUpdates.BoardingSchool.ShouldSimsBeRemovedFromBoardingSchool(hh)) Sims3.Gameplay.ChildAndTeenUpdates.BoardingSchool.RemoveAllSimsFromBoardingSchool(hh);
                            break;
                        case OsDeathCore.kPetPool: break;   // pets without a reaper hold, so nobody here is in a pool
                        case OsDeathCore.kGhost:
                            s.ClearReferenceList();
                            grave.GhostCleanup(s, true);
                            if (s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
                            d.ShowSocialsOnSim = true;
                            break;
                        case OsDeathCore.kDestroy: s.Destroy(); break;
                        case OsDeathCore.kMausoleum: OsGraveRule(grave, d); break;
                        case OsDeathCore.kUseFlower:
                            DeathFlower f = s.Inventory.Find<DeathFlower>();
                            s.Inventory.RemoveByForce(f); f.Destroy();
                            break;
                        case OsDeathCore.kPetFlag:
                            Relationship r = Relationship.Get(savior, s, false);
                            if (r != null) r.HasSavedFromDeath = true;
                            break;
                        case OsDeathCore.kResetSim: kill.CancelDeath = true; s.SetObjectToReset(); break;   // KillSim.Cleanup gives the life back
                        default: throw new InvalidOperationException("unknown step");
                    }
                }
                return true;
            }
            catch (Exception x)
            {
                why = at + " threw " + (x.InnerException ?? x).GetType().Name;
                try
                {
                    if (ri != null && final) OsSetProgress(ri, 8);   // never a second end
                    if (!final) { kill.CancelDeath = was; if (grave != null) grave.Destroy(); }
                }
                catch (Exception) { why += ", undo failed"; }
                return false;
            }
        }

        static void OsSetProgress(GrimReaperSituation.ReapSoul r, int p) { sOsProgress.SetValue(r, Enum.ToObject(sOsProgress.FieldType, p)); }

        // EA sends the horses of the dead Sim home from inside ReapSoul; without a body to do it from, such a lot holds
        static bool OsDeathHorses(SimDescription d)
        {
            if (d.Household == null) return false;
            foreach (Sim p in d.Household.Pets) if (p.IsHorse) return true;
            return false;
        }

        static void OsGraveWatch(Urnstone g, SimDescription d, Lot lot)
        {
            // on the player's home lot the grave stays, nothing fades
            if (g == null || (Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome == lot)) return;
            OsGrave w = new OsGrave(); w.G = g; w.D = d; w.L = lot;
            sOsGraves.Add(w);
        }

        static bool OsGravesFading(Lot lot)
        {
            bool any = false;
            for (int i = sOsGraves.Count - 1; i >= 0; i--)
            {
                OsGrave w = sOsGraves[i];
                if (w.L != lot) continue;
                if (w.G.HasBeenDestroyed || w.G.InInventory) { sOsGraves.RemoveAt(i); continue; }
                any = true;
                if (++w.Passes < kOsFadePasses) continue;
                sOsGraves.RemoveAt(i);
                // only the grave of a Sim that did die: a saved Sim's body is still here
                string why;   // a household Sim's urn is left as it is
                try { if (w.D.CreatedSim == null && !CqHouseholdDesc(w.D, out why)) OsGraveRule(w.G, w.D); } catch (Exception x) { DiagLine("other-sims: death grave threw " + x.GetType().Name); }
            }
            return any;
        }

        // EA's HandleNPCGrave: a mausoleum for a protected Sim or one the household knows, else gone
        static void OsGraveRule(Urnstone g, SimDescription d)
        {
            Household a = Household.ActiveHousehold;
            MiniSimDescription m = a == null ? null : d.GetMiniSimForProtection();
            if (a != null && ((m != null && ((int)m.ProtectionFlags & 1) == 1) || (bool)sOsKnown.Invoke(null, new object[] { a, d }))) GrimReaperSituation.AddGraveToRandomMausoleum(g);
            if (!g.InInventory) g.Destroy();
        }

        static void OsDeathSay(Sim s, Lot lot, string act, string why)
        {
            string key = "death|" + act + "|" + why + "|" + lot.LotId, last;
            ulong id = s.SimDescription == null ? 0 : s.SimDescription.SimDescriptionId;
            if (act == "hold" && sOsSaid.TryGetValue(id, out last) && last == key) return;
            sOsSaid[id] = key;
            DiagLine("other-sims: death act=" + act + " why=" + OtherSimsCore.OneLine(why) + " sim=" + id.ToString("X") + " lot=" + lot.LotId.ToString("X"));
        }

        // agent: reflect_call Ts3Fixes.Fixes.OtherSimsDeath "<lot hex>": one pass on an unseen lot, before the join calls it
        public static string OtherSimsDeath(string hex)
        {
            ulong id;
            if (!ulong.TryParse((hex ?? "").Replace("0x", ""), System.Globalization.NumberStyles.HexNumber, null, out id)) return "other-sims-death: bad lot id";
            Lot lot = LotManager.GetLot(id);
            if (lot == null || lot.IsWorldLot || RtSeen(lot)) return "other-sims-death: no lot or seen";
            return "other-sims-death: holds=" + (OsDeathPass(lot) ? 1 : 0);
        }
    }
}
