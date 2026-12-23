using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12315: proclaimaway_force, proclaimwait_force and lecturelisten_force, ops setup|trigger|read|undo each.
    // Shared by the three: test Sims made for the run (they join families nobody plays, free will off) on a lot where nobody lives.
    // This file: proclaimaway_force, case = away (one suitable Sim here, one elsewhere) | nobody (only the one elsewhere) | here (both on
    // the lot, one of them inside the house). trigger asks EA's own menu test and lets EA fill its own list; nothing is clicked.
    // read prints "proclaimaway force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceProclaim()
        {
            Dispatcher.Register("proclaimaway_force", FplvAwayRun);
        }

        delegate bool FplvTest(Sim a, Megaphone target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void FplvMenu(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int rows);
        const BindingFlags kFplvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static string sFplvOwner, sFplvCase, sFplvError;  // sFplvOwner = the command whose setup stands
        static int sFplvRound;     // a watching task of an older setup ends when this changes
        static bool sFplvDone;     // the trigger's result is complete
        static int[] sFplvBase;
        static Lot sFplvLot;
        static Sim sFplvActor, sFplvOther, sFplvFar;
        static Megaphone sFplvHorn;
        static readonly List<GameObject> sFplvObjects = new List<GameObject>();

        // ---- shared ------------------------------------------------------------------------------------------------------

        static int[] FplvCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116765) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int FplvDiff(int slot) { return FplvCounters()[slot] - sFplvBase[slot]; }

        static void FplvNeed(string owner, bool triggered)
        {
            if (sFplvOwner != owner) throw new McpException(owner + ": run op setup first");
            if (triggered && sFplvBase == null) throw new McpException(owner + ": run op trigger before read");
            if (!triggered && sFplvBase != null) throw new McpException(owner + ": already triggered, run op setup again");
        }

        static float FplvSize(Lot l) { return (l.Corners[0] - l.Corners[2]).Length(); }

        // The largest lot where nobody lives; house: a furnished one, else an empty one
        static Lot FplvFindLot(bool house)
        {
            Lot best = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.Household != null || l.IsApartmentLot || l.IsDormitoryLot || l.IsHouseboatLot() || l.IsPlayerHomeLot || l.IsReservedForPlayer || l.IsHomeLotOfVacationingFamily || l.IsFireOnLot()) continue;
                if (house != (l.GetObjects<GameObject>().Length >= 20)) continue;
                if (best == null || FplvSize(l) > FplvSize(best)) best = l;
            }
            if (best == null) throw new McpException("setup: no " + (house ? "furnished house" : "empty lot") + " where nobody lives");
            return best;
        }

        static Sim FplvMake(CASAgeGenderFlags gender, string first)
        {
            List<Household> homes = new List<Household>();
            foreach (Household h in Household.sHouseholdList) if (!h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.LotHome != sFplvLot && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) homes.Add(h);
            if (homes.Count == 0) throw new McpException("setup: no family with room for a test Sim");
            Household home = RandomUtil.GetRandomObjectFromList(homes);
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.YoungAdult; spec.Gender = gender; spec.GivenName = first; spec.FamilyName = "Test";
            spec.Normalize();
            SimDescription d = spec.Instantiate();
            d.FirstName = first; d.LastName = "Test";
            home.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets them even when undo is not reached
            Sim s = d.CreatedSim ?? d.Instantiate(home.LotHome.EntryPoint());
            if (s == null) throw new McpException("setup: a test Sim got no body");
            s.Autonomy.IncrementAutonomyDisabled();  // they are removed in undo, so it isn't taken back
            s.InteractionQueue.CancelAllInteractions();
            return s;
        }

        // Free outdoor points of the lot where a Sim can walk; the game's own routing test decides
        static List<Vector3> FplvPoints(Sim s, int tries)
        {
            List<Vector3> l = new List<Vector3>();
            for (int i = 0; i < tries; i++)
            {
                Vector3 p = sFplvLot.GetRandomPosition(false, true, TerrainType.LotTerrain);
                if (p != Vector3.Invalid && s.IsPointInLotSafelyRoutable(sFplvLot, p)) l.Add(p);
            }
            if (l.Count < 2) throw new McpException("setup: no free ground on the lot");
            return l;
        }

        static Vector3 FplvPick(List<Vector3> l, Vector3 from, bool farthest)
        {
            Vector3 best = l[0];
            foreach (Vector3 p in l) if (farthest ? (p - from).Length() > (best - from).Length() : (p - from).Length() < (best - from).Length()) best = p;
            return best;
        }

        static void FplvLike(Sim a, Sim b, float liking) { Relationship.Get(a, b, true).LTR.SetLiking(liking); }

        static Megaphone FplvGiveHorn(Sim s)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("megaphone", ProductVersion.EP9) as GameObject;
            Megaphone m = g as Megaphone;
            if (m == null) { if (g != null) g.Destroy(); throw new McpException("setup: the game made no megaphone (University not installed?)"); }
            sFplvObjects.Add(m);
            if (!s.Inventory.TryToAddTemporary(m) || !s.Inventory.Contains(m)) throw new McpException("setup: the megaphone is not in the inventory");
            return m;
        }

        static InteractionDefinition FplvSingleton(Type owner, string name)
        {
            Type t = owner.GetNestedType(name, kFplvAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kFplvAll);
            if (f == null) throw new McpException("setup: EA's " + name + " not found");
            return (InteractionDefinition)f.GetValue(null);
        }

        static void FplvUndo()
        {
            sFplvRound++;
            bool any = sFplvOwner != null;
            foreach (Sim s in new Sim[] { sFplvActor, sFplvOther, sFplvFar }) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue.Count > 0) s.SetObjectToReset();
            if (any) RemoveSims(new Args(Util.Obj()));
            foreach (GameObject g in sFplvObjects) if (!g.HasBeenDestroyed) g.Destroy();
            sFplvObjects.Clear();
            if (any && Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null) Camera.FocusOnLot(Household.ActiveHousehold.LotHome.LotId, 0f);
            sFplvOwner = sFplvCase = sFplvError = null; sFplvBase = null; sFplvDone = false;
            sFplvLot = null; sFplvActor = sFplvOther = sFplvFar = null; sFplvHorn = null;
            sFplvOffered = false; sFplvListed = null;
        }

        // ---- proclaimaway ------------------------------------------------------------------------------------------------

        static bool sFplvOffered;         // EA's menu test said yes
        static List<Sim> sFplvListed;     // the test Sims in EA's list

        static object FplvAwayRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFplvOwner != null; FplvUndo(); return r; }
            FplvCounters();
            if (op == "setup")
            {
                FplvUndo();
                string kind = a.Str("case", "away");
                if (kind != "away" && kind != "nobody" && kind != "here") throw new McpException("proclaimaway_force: case away|nobody|here");
                sFplvOwner = "proclaimaway_force"; sFplvCase = kind;
                sFplvLot = FplvFindLot(true);
                sFplvActor = FplvMake(CASAgeGenderFlags.Male, "Caller");
                sFplvHorn = FplvGiveHorn(sFplvActor);
                List<Vector3> free = FplvPoints(sFplvActor, 60);
                sFplvActor.SetPosition(free[0]);
                if (kind != "nobody")
                {
                    sFplvOther = FplvMake(CASAgeGenderFlags.Female, "Here");
                    sFplvOther.SetPosition(FplvPick(free, free[0], true));
                    FplvLike(sFplvActor, sFplvOther, 50f);
                }
                sFplvFar = FplvMake(CASAgeGenderFlags.Female, kind == "here" ? "Inside" : "Away");
                if (kind == "here") sFplvFar.SetPosition(FplvInside());
                FplvLike(sFplvActor, sFplvFar, 50f);
                r["case"] = kind;
                return r;
            }
            if (op == "trigger") { FplvNeed("proclaimaway_force", false); FplvAwayTrigger(); r["done"] = true; return r; }
            if (op != "read") throw new McpException("proclaimaway_force: op setup|trigger|read|undo");
            FplvNeed("proclaimaway_force", true);

            bool on = ModOn("proclaimaway") == true;
            int would = FplvDiff(116759), fixd = FplvDiff(116760), err = FplvDiff(116761);
            bool here = sFplvOther != null && sFplvListed.Contains(sFplvOther), far = sFplvListed.Contains(sFplvFar);
            string verdict = err > 0 || !sFplvDone ? "NOBUG"
                : sFplvCase == "here" ? (sFplvOffered && here && far && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && sFplvOffered && far && here == (sFplvCase == "away") && would == 1 && fixd == 0 ? "BROKEN"
                : on && !far && would == 0 && fixd == 1 && (sFplvCase == "away" ? sFplvOffered && here : !sFplvOffered) ? "FIXED" : "NOBUG";
            r["line"] = "proclaimaway force " + sFplvCase + " (switch " + (on ? "on" : "off") + "): order offered " + (sFplvOffered ? "yes" : "no") + ", Sim on the lot listed " + (sFplvOther == null ? "none there" : here ? "yes" : "no")
                + ", " + (sFplvCase == "here" ? "Sim inside the house" : "Sim elsewhere") + " listed " + (far ? "yes" : "no") + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        // A point inside the house: where one of its things stands
        static Vector3 FplvInside()
        {
            foreach (GameObject g in sFplvLot.GetObjects<GameObject>())
                if (g.InWorld && g.Level == 0 && g.RoomId > 0 && !g.IsOutside && g.Parent == null) return g.Position;
            throw new McpException("setup: nothing stands inside the house");
        }

        static void FplvAwayTrigger()
        {
            if (sFplvActor.LotCurrent != sFplvLot || (sFplvOther != null && sFplvOther.LotCurrent != sFplvLot)) throw new McpException("setup: a test Sim is not on the lot");
            if ((sFplvFar.LotCurrent == sFplvLot) != (sFplvCase == "here")) throw new McpException("setup: the second Sim is on the wrong lot");
            if (sFplvCase == "here" && sFplvFar.IsOutside) throw new McpException("setup: the second Sim is not inside the house");
            InteractionDefinition def = FplvSingleton(typeof(Megaphone), "ProclaimLove");
            FplvTest test = (FplvTest)Delegate.CreateDelegate(typeof(FplvTest), def, def.GetType().GetMethod("Test", kFplvAll | BindingFlags.DeclaredOnly));  // bind-ok: the shipped Definition is sealed; Invoke throws on a hooked method
            FplvMenu menu = (FplvMenu)Delegate.CreateDelegate(typeof(FplvMenu), def, def.GetType().GetMethod("PopulatePieMenuPicker", kFplvAll | BindingFlags.DeclaredOnly));  // bind-ok: as above
            int[] was = (int[])FplvCounters().Clone();
            GreyedOutTooltipCallback tip = null;
            bool offered = test(sFplvActor, sFplvHorn, false, ref tip);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, sFplvHorn), sFplvActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<ObjectPicker.TabInfo> tabs; List<ObjectPicker.HeaderInfo> heads; int rows;
            menu(ref p, out tabs, out heads, out rows);
            List<Sim> listed = new List<Sim>();
            foreach (ObjectPicker.TabInfo t in tabs)
                foreach (ObjectPicker.RowInfo row in t.RowInfo)
                {
                    Sim s = row.Item as Sim;
                    if (s == null && row.Item is SimDescription) s = ((SimDescription)row.Item).CreatedSim;
                    if (s != null && !listed.Contains(s)) listed.Add(s);
                }
            sFplvOffered = offered; sFplvListed = listed; sFplvBase = was; sFplvDone = true;
        }
    }
}
