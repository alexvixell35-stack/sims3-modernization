using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using GameObject = Sims3.Gameplay.Abstracts.GameObject;
using Quality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Agent
{
    // Forced repros for docs/12371, one line "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" errors say nothing about
    // the fix, "control failed" ends the run. draftblock_force op start, wait, op read; the others op run. op undo clears up.
    // smallkeep_save op plant puts packed copies into the family inventory, op check reads them after a load.
    public static partial class Handlers
    {
        static void RegisterForceSmallBits()
        {
            Dispatcher.Register("draftblock_force", SbfDraft);
            Dispatcher.Register("fertilizerkeep_force", SbfFertilizer);
            Dispatcher.Register("potionkeep_force", SbfPotion);
            Dispatcher.Register("motorcyclekeep_force", SbfMotorcycle);
            Dispatcher.Register("ensorcelroommate_force", SbfGenie);
            Dispatcher.Register("smallkeep_save", SbfSave);
        }

        const BindingFlags kSbfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<IGameObject> sSbfMade = new List<IGameObject>();
        delegate bool SbfTest(Sim a, DraftingTable t, bool auto, ref GreyedOutTooltipCallback cb);
        delegate void SbfDead(Sim s);

        static int SbfCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static FieldInfo SbfField(Type t, string n) { FieldInfo f = t.GetField(n, kSbfAll); if (f == null) throw new McpException("setup: no field " + n); return f; }
        static string SbfHead(string sw) { return sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): "; }
        static object SbfLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }

        static object SbfUndo()
        {
            Dictionary<string, object> r = Util.Obj(); r["undone"] = sSbfMade.Count;
            foreach (IGameObject o in sSbfMade) try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); } catch (Exception e) { sAsyncLog.Add("smallbits undo: " + e.Message); }
            sSbfMade.Clear(); sSbfOlder.Clear();
            TstgBack();
            if (sSbfPainter != null && !sSbfPainter.HasBeenDestroyed) { if (sSbfMarked) sSbfPainter.SimDescription.MidlifeCrisisManager = null; if (sSbfPainter.Household != null) sSbfPainter.Household.SetFamilyFunds(sSbfFunds); }
            sSbfMarked = false; sSbfTable = null; sSbfSheet = null; sSbfPainter = null;
            return r;
        }

        static GameObject SbfCatalog(Type t, params string[] words)
        {
            foreach (string w in words)
                foreach (BuildBuyProduct p in Catalog())
                {
                    if ((p.CatalogName ?? "").ToLowerInvariant().IndexOf(w) < 0) continue;
                    IGameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey);
                    if (o != null && t.IsInstanceOfType(o)) { sSbfMade.Add(o); return (GameObject)o; }
                    if (o != null) o.Destroy();
                }
            return null;
        }

        // ---- draftblock

        static DraftingTable sSbfTable; static DraftingTable.Canvas sSbfSheet; static Sim sSbfPainter;
        static int sSbfW, sSbfF, sSbfE; static string sSbfAsk; static bool sSbfOldSheet;
        static readonly List<DraftingTable.Canvas> sSbfOlder = new List<DraftingTable.Canvas>(); static int sSbfFunds; static bool sSbfMarked; static int sSbfPrice;

        static DraftingTable.Canvas SbfSheet(DraftingTable t, Sim painter, float progress)
        {
            SbfOffTable(t);
            MethodInfo m = typeof(DraftingTable).GetMethod("EnsureDraft", kSbfAll);
            m.Invoke(t, new object[] { painter, SkillNames.Painting, Sims3.Gameplay.Careers.OccupationNames.Undefined });
            DraftingTable.Canvas c = t.Draft;
            if (c == null) throw new McpException("setup: EA made no sheet");
            c.RemoveFromUseList(painter);
            c.Progress = progress;
            c.PaintingStage = (uint)MathUtils.Clamp((int)(progress * 5f), 1, 5);  // as EA does while he draws
            sSbfMade.Add(c);
            return c;
        }

        // The table finds its sheet by the slot: once it is off the slot, Draft is null.
        static void SbfOffTable(DraftingTable t)
        {
            DraftingTable.Canvas c = t.Draft;
            if (c == null) return;
            c.UnParent();
            c.Destroy();
        }

        // Three older sheets of his own in his inventory: with the new one he has four.
        static void SbfOlder(DraftingTable t, Sim s)
        {
            for (int i = 0; i < 3; i++)
            {
                DraftingTable.Canvas c = SbfSheet(t, s, 1f);
                c.UnParent();
                if (!s.Inventory.TryToAddTemporary(c) || !s.Inventory.Contains(c)) throw new McpException("setup: an older sheet did not get into the inventory");
                sSbfOlder.Add(c);
            }
        }

        static object SbfDraft(Args a)
        {
            RequireLive();
            string op = a.Str("op", "start");
            if (op == "undo") return SbfUndo();
            bool on = ModOn("draftblock") == true, played = a.Str("who", "npc") == "played";
            if (op == "read")
            {
                if (sSbfTable == null || sSbfSheet == null) throw new McpException("setup: not started");
                bool gone = sSbfSheet.HasBeenDestroyed, lies = !gone && sSbfTable.Draft == sSbfSheet, has = !gone && sSbfPainter.Inventory.Contains(sSbfSheet);
                if (lies && !sSbfSheet.IsComplete) throw new McpException("setup: the painter has not finished, order now: " + (sSbfPainter.CurrentInteraction == null ? "none" : sSbfPainter.CurrentInteraction.ToString()));
                if (gone) throw new McpException("control failed: the sheet was destroyed");
                int w = SbfCount(118651) - sSbfW, f = SbfCount(118652) - sSbfF, e = SbfCount(118653) - sSbfE;
                int left = 0; foreach (DraftingTable.Canvas o in sSbfOlder) if (!o.HasBeenDestroyed && sSbfPainter.Inventory.Contains(o)) left++;
                bool first = !sSbfOlder[0].HasBeenDestroyed; int paid = sSbfPainter.Household.FamilyFunds - sSbfFunds, want = on && !sSbfMarked ? 2 : 3;
                if (left != want || first != (want == 3) || (want == 2 && paid < sSbfPrice)) throw new McpException("control failed: older sheets left " + left + " of 3 (expected " + want + "), the oldest is there " + first + ", household money " + paid + ", worth " + sSbfPrice);
                string v = lies && !sSbfOldSheet && w > 0 && f == 0 && e == 0 ? "BROKEN" : has && sSbfTable.Draft == null && sSbfOldSheet && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
                return SbfLine(SbfHead("draftblock") + sSbfAsk + "; he drew his own sheet to the end: on the table " + lies + ", in his inventory " + has + "; " + (sSbfMarked ? "played before" : "never played") + ", older sheets left " + left + " of 3, household money " + paid + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + v);
            }
            SbfUndo();
            sSbfW = SbfCount(118651); sSbfF = SbfCount(118652); sSbfE = SbfCount(118653);
            Sim n1 = null, n2 = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || !s.IsNPC || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.Household == null || s.Household.IsActive || s.Household.IsSpecialHousehold || s.LotCurrent == null || s.LotCurrent.IsWorldLot || !s.LotCurrent.IsCommunityLot || s.Posture == null || s.Posture.Container != s) continue;
                if (n1 == null && (s.SimDescription.MidlifeCrisisManager != null || s.SimDescription.LifetimeHappiness != 0 || s.SimDescription.HomeWorld != GameUtils.GetCurrentWorld() || s.Inventory.Find<DraftingTable.Canvas>() != null)) continue;  // the painter: never played
                if (n1 == null) n1 = s; else { n2 = s; break; }
            }
            if (n2 == null) throw new McpException("setup: fewer than two free Sims on community lots");
            DraftingTable t = SbfCatalog(typeof(DraftingTable), "draft") as DraftingTable;
            if (t == null) throw new McpException("setup: no drafting table in this game");
            if (t.Stool == null)
            {
                GameObject st = SbfCatalog(typeof(ChairBarStool), "stool");
                if (st == null) throw new McpException("setup: no stool");
                st.ParentToSlot(t, Slot.ContainmentSlot_0);
                if (t.Stool == null) throw new McpException("setup: the stool did not stay at the table");
            }
            object def = SbfField(typeof(DraftingTable).GetNestedType("Research", kSbfAll), "SingletonPainting").GetValue(null);
            MethodInfo tm = null;
            for (Type y = def.GetType(); y != null && tm == null; y = y.BaseType) tm = y.GetMethod("Test", kSbfAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Sim), typeof(DraftingTable), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            SbfTest test = (SbfTest)Delegate.CreateDelegate(typeof(SbfTest), def, tm); // bind-ok: a delegate on EA's test
            GreyedOutTooltipCallback cb = null;
            // the table at the played household's home: nobody takes anything there
            Lot home = Household.ActiveHousehold.LotHome;
            if (home == null) throw new McpException("setup: the family has no home");
            Vector3 pos = home.EntryPoint(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(t, ref pos, ref fwd)) throw new McpException("setup: no place at home");
            t.SetPosition(pos); t.SetForward(fwd); t.AddToWorld();
            if (t.LotCurrent != home) throw new McpException("setup: the table is not at home");
            SbfSheet(t, n1, 1f);
            if (test(n1, t, true, ref cb)) throw new McpException("control failed: a sheet at the family's home is taken");
            // the same home as a dorm, for this one call
            FieldInfo sub = SbfField(typeof(Lot), "mCommercialSubType"); object was = sub.GetValue(home); bool dormOwn, dormOther, dorm;
            try
            {
                sub.SetValue(home, CommercialLotSubType.kEP9_Dormitory); dorm = home.IsDormitoryLot;
                dormOwn = test(n1, t, true, ref cb); dormOther = test(n2, t, true, ref cb);
                t.Draft.PainterSimId = 1uL; dormOther |= test(n2, t, true, ref cb);
            }
            finally { sub.SetValue(home, was); t.Draft.PainterSimId = n1.SimDescription.SimDescriptionId; }
            if (!dorm) throw new McpException("setup: the home did not become a dorm");
            if (dormOther) throw new McpException("control failed: in the dorm somebody takes a sheet that is not his");
            pos = n1.Position;
            if (!GlobalFunctions.FindGoodLocationNearby(t, ref pos, ref fwd)) throw new McpException("setup: no place near the painter");
            t.SetPosition(pos); t.SetForward(fwd);
            if (t.LotCurrent == home || t.LotCurrent == null || t.LotCurrent.Household != null) throw new McpException("setup: the table is not on a community lot");
            if (test(n2, t, true, ref cb)) throw new McpException("control failed: the sheet of a Sim who is alive is taken by another");
            if (test(n1, t, false, ref cb)) throw new McpException("control failed: the player's menu changed");
            bool own = test(n1, t, true, ref cb);
            t.Draft.PainterSimId = Sim.ActiveActor.SimDescription.SimDescriptionId;
            if (test(n2, t, true, ref cb)) throw new McpException("control failed: the sheet of the played Sim is taken");
            t.Draft.PainterSimId = 1uL;  // nobody has this id
            bool lost = test(n2, t, true, ref cb);
            SbfSheet(t, n1, 0f);
            SbfOffTable(t);
            if (!test(n2, t, true, ref cb)) throw new McpException("control failed: he may not draw at an empty table");
            if (own != on || lost != on || dormOwn != on) sSbfAsk = "UNEXPECTED: "; else sSbfAsk = "";
            sSbfAsk += "controls ok; with a finished sheet on the table its painter may draw " + own + ", with one of a Sim who is gone another may " + lost + ", in the family's dorm its painter may " + dormOwn;
            sSbfOldSheet = own && lost && dormOwn;
            sSbfFunds = n1.Household.FamilyFunds; sSbfPainter = n1;
            SbfOlder(t, n1);
            sSbfPrice = sSbfOlder[0].Value;
            if (played) { n1.SimDescription.MidlifeCrisisManager = new MidlifeCrisisManager(n1.SimDescription, true); sSbfMarked = true; }  // as EA leaves it on a Sim who was playable
            sSbfTable = t; sSbfSheet = SbfSheet(t, n1, 0.95f);
            InteractionInstance i = ((InteractionDefinition)def).CreateInstance(t, n1, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), true, true);
            TstgHold(n1, false);  // he stays: calling off his visit makes EA send him home at the next free moment
            if (!n1.InteractionQueue.AddNext(i)) throw new McpException("setup: the order was refused");
            return SbfLine("started: " + sSbfAsk);
        }

        // ---- the three things that are copied

        static object SbfFertilizer(Args a) { RequireLive(); return a.Str("op", "run") == "undo" ? SbfUndo() : SbfKeep("fertilizerkeep", 118654, "horse", "unicorn"); }
        static object SbfPotion(Args a) { RequireLive(); return a.Str("op", "run") == "undo" ? SbfUndo() : SbfKeep("potionkeep", 118657, "lab"); }
        static object SbfMotorcycle(Args a) { RequireLive(); return a.Str("op", "run") == "undo" ? SbfUndo() : SbfKeep("motorcyclekeep", 118660, "cycle"); }

        static GameObject SbfNew(string kind)
        {
            if (kind == "lab") return SbfCatalog(typeof(ChemistryLab), "chemi", "lab");
            if (kind == "cycle") return SbfCatalog(typeof(Motorcycle), "motorcycle", "chopper", "motorbike", "cycle", "bike");
            IngredientData d;
            if (!IngredientData.NameToDataMap.TryGetValue(kind + "Fertilizer", out d)) return null;
            HorseFertilizer f = Ingredient.Create(d) as HorseFertilizer;
            if (f != null) sSbfMade.Add(f);
            return f;
        }

        static void SbfReady(string kind, GameObject o)
        {
            if (kind == "lab") { SbfField(typeof(ChemistryLab), "mPotionProgress").SetValue(o, 0.4f); SbfField(typeof(ChemistryLab), "mCurrentPotionType").SetValue(o, LogicSkill.PotionType.LiquidHorror); }
            else if (kind == "cycle") ((Motorcycle)o).HasBeenTuned = true;
            else { ((HorseFertilizer)o).Quality = Quality.Excellent; ((HorseFertilizer)o).Rarity = PlantRarity.Rare; }
        }

        static string SbfState(string kind, GameObject o)
        {
            if (kind == "lab") return SbfField(typeof(ChemistryLab), "mCurrentPotionType").GetValue(o) + " " + ((ChemistryLab)o).GetRoundedPercentComplete() + "%";
            if (kind == "cycle") return "tuned " + ((Motorcycle)o).HasBeenTuned;
            return ((HorseFertilizer)o).Quality + " " + ((HorseFertilizer)o).Rarity;
        }

        // PackFurniture's own call. A motorcycle is not copied there: EA moves the thing itself
        static GameObject SbfPack(GameObject o)
        {
            List<IGameObject> l = new List<IGameObject>(); l.Add(o);
            List<IGameObject> c = GameObject.CloneObjects(l, null);
            if (c == null || c.Count != 1 || c[0] == o) throw new McpException("setup: EA's packing gave no copy");
            sSbfMade.Add(c[0]);
            return (GameObject)c[0];
        }

        // what Inventory.ExportContent and ImportContent do for one thing (trip, library household). known false: such an export holds none of our keys
        static GameObject SbfTrip(string kind, GameObject o, bool known)
        {
            ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable(); MemoryStream s = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
            if (known) ids.AddId(o.ObjectId);
            w.Open(new BinaryWriter(s)); o.ExportContent(keys, ids, w); w.Close();
            GameObject n = SbfNew(kind);
            PropertyStreamReader r = new PropertyStreamReader();
            s.Position = 0L; r.Open(new BinaryReader(s));
            try { ids.RemapId(o.ObjectId, n.ObjectId); if (!n.ImportContent(keys, ids, r)) throw new McpException("setup: the new " + kind + " did not take the export"); }
            finally { r.Close(); }
            return n;
        }

        static object SbfKeep(string sw, int slot, params string[] kinds)
        {
            SbfUndo();
            int w = SbfCount(slot), f = SbfCount(slot + 1), e = SbfCount(slot + 2), n = 0, kept = 0, lost = 0;
            string got = "", missing = "";
            foreach (string kind in kinds)
            {
                GameObject o = SbfNew(kind);
                if (o == null) { missing += " " + kind; continue; }
                string blank = SbfState(kind, o);
                if (SbfState(kind, SbfTrip(kind, o, true)) != blank) throw new McpException("control failed: the copy of a new " + kind + " is not new");
                SbfReady(kind, o);
                string want = SbfState(kind, o);
                if (want == blank) throw new McpException("setup: the state of the " + kind + " was not set");
                if (SbfState(kind, SbfTrip(kind, o, false)) != blank) throw new McpException("control failed: an export without our keys changed the new " + kind);
                if (SbfCount(slot) != w && n == 0 || SbfCount(slot + 1) != f && n == 0) throw new McpException("control failed: a counter moved");
                for (int i = kind == "cycle" ? 1 : 0; i < 2; i++)
                {
                    string s = SbfState(kind, i == 0 ? SbfPack(o) : SbfTrip(kind, o, true));
                    n++;
                    got += " " + kind + (i == 0 ? " packed " : " trip ") + (s == want ? "kept" : s == blank ? "lost" : "DIFFERENT " + s) + ",";
                    if (s == want) kept++; else if (s == blank) lost++;
                }
            }
            if (n == 0) throw new McpException("setup: this game has none of:" + missing);
            w = SbfCount(slot) - w; f = SbfCount(slot + 1) - f; e = SbfCount(slot + 2) - e;
            string v = lost == n && w > 0 && f == 0 && e == 0 ? "BROKEN" : kept == n && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            return SbfLine(SbfHead(sw).TrimEnd() + got + (missing == "" ? "" : " not in this game:" + missing + ",") + " controls ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + v);
        }

        static object SbfSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check"), line = "smallkeep save (" + op + "):"; int ok = 0, all = 0;
            if (op == "undo") return SbfUndo();
            if (Household.ActiveHousehold == null || Household.ActiveHousehold.SharedFamilyInventory == null) throw new McpException("setup: no family inventory");
            Inventory inv = Household.ActiveHousehold.SharedFamilyInventory.Inventory;
            SbfUndo();
            foreach (string kind in new string[] { "horse", "unicorn", "lab", "cycle" })
            {
                GameObject o = SbfNew(kind);
                if (o == null) { line += " " + kind + " not in this game,"; continue; }
                SbfReady(kind, o);
                string want = SbfState(kind, o); bool hit = false;
                all++;
                if (op == "plant")
                {
                    GameObject c = SbfTrip(kind, o, true);
                    hit = SbfState(kind, c) == want && inv.TryToAdd(c);
                    if (hit) sSbfMade.Remove(c);
                }
                else
                    foreach (GameObject x in inv.FindAll<GameObject>(false)) if (x.GetType() == o.GetType() && SbfState(kind, x) == want) { hit = true; sSbfMade.Add(x); break; }
                if (hit) ok++;
                line += " " + kind + (hit ? " kept," : " LOST,");
            }
            return SbfLine(line + " " + ok + " of " + all + "; verdict: " + (all > 0 && ok == all ? "OK" : "BAD"));
        }

        // ---- ensorcelroommate: the played Sim is the genie, the rest of the family stands in the list of roommates for this one call

        static object SbfGenie(Args a)
        {
            RequireLive();
            if (a.Str("op", "run") == "undo") return SbfUndo();
            Sim genie = Sim.ActiveActor, held = null; Household h = genie.Household;
            RoommateManager rm = Household.RoommateManager;
            List<ulong> list = SbfField(typeof(RoommateManager), "mRoommates").GetValue(rm) as List<ulong>;
            if (list == null) throw new McpException("setup: the list of roommates is of another kind");
            if (h.AllActors.Count < 2 || h.AllActors.Count > 7 || h.Pets.Count > 0) throw new McpException("setup: needs a family of 2 to 7 without pets, this one has " + h.AllActors.Count + ", pets " + h.Pets.Count);
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.IsNPC && s.IsHuman && s.Household != null && !s.Household.IsActive && !s.Household.IsSpecialHousehold && s.Household.AllSimDescriptions.Count > 1 && s.SimDescription.Marryable && !s.BuffManager.HasElement(BuffNames.Ensorcelled)) { held = s; break; }
            if (held == null) throw new McpException("setup: nobody to ensorcel");
            Household from = held.Household;
            FieldInfo style = SbfField(typeof(SimDescription), "mDeathStyle"); object alive = style.GetValue(genie.SimDescription);
            List<ulong> before = new List<ulong>(list);
            int w = SbfCount(118663), f = SbfCount(118664), e = SbfCount(118665);
            object grim = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(GrimReaperSituation));
            SbfDead dead = (SbfDead)Delegate.CreateDelegate(typeof(SbfDead), grim, typeof(GrimReaperSituation).GetMethod("DeathCheckForAbandonedChildren", kSbfAll)); // bind-ok: a delegate on EA's step
            bool still, back, last;
            try
            {
                held.BuffManager.AddElement(BuffNames.Ensorcelled, Origin.None);
                if (!held.BuffManager.HasElement(BuffNames.Ensorcelled) || held.Household != h) throw new McpException("setup: the spell was refused");
                Sim free = null;
                foreach (Sim s in h.AllActors) if (s != genie && s != held) { if (free == null) free = s; else if (!list.Contains(s.SimDescription.SimDescriptionId)) list.Add(s.SimDescription.SimDescriptionId); }
                style.SetValue(genie.SimDescription, SimDescription.DeathType.OldAge);
                dead(genie);
                if (!held.BuffManager.HasElement(BuffNames.Ensorcelled)) throw new McpException("control failed: released although one more playable Sim is there");
                list.Add(free.SimDescription.SimDescriptionId);
                style.SetValue(genie.SimDescription, alive);
                dead(genie);
                if (!held.BuffManager.HasElement(BuffNames.Ensorcelled)) throw new McpException("control failed: released although the genie lives");
                if (SbfCount(118663) != w || SbfCount(118664) != f) throw new McpException("control failed: a counter moved");
                style.SetValue(genie.SimDescription, SimDescription.DeathType.OldAge);
                dead(genie);
                still = held.BuffManager.HasElement(BuffNames.Ensorcelled); back = held.Household == from;
                last = h.AllActors.Count - h.GetNumberOfRoommates() == 1;  // EA's own next test
            }
            finally
            {
                style.SetValue(genie.SimDescription, alive);
                list.Clear(); list.AddRange(before);
                if (held.BuffManager.HasElement(BuffNames.Ensorcelled)) held.BuffManager.RemoveElement(BuffNames.Ensorcelled);
            }
            w = SbfCount(118663) - w; f = SbfCount(118664) - f; e = SbfCount(118665) - e;
            string v = still && !back && !last && w > 0 && f == 0 && e == 0 ? "BROKEN" : !still && back && last && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            return SbfLine(SbfHead("ensorcelroommate") + "controls ok; after the genie's death the stranger is still controlled " + still + ", back in his family " + back + ", EA sees the last Sim " + last + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + v);
        }
    }
}
