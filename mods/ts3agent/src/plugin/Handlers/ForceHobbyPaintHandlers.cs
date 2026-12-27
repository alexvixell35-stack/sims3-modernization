using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros for docs/8202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test canvases by an NPC, destroyed at the end; a skill added for the test is removed.
    public static partial class Handlers
    {
        static void RegisterForceHobbyPaint()
        {
            Dispatcher.Register("paintlevel10_force", delegate (Args a) { return FhpRun(a, 0); });
            Dispatcher.Register("paintingartist_force", delegate (Args a) { return FhpRun(a, 1); });
            Dispatcher.Register("galleryswap_force", delegate (Args a) { return FhpRun(a, 2); });
            Dispatcher.Register("stilllifelater_force", delegate (Args a) { return FhpRun(a, 3); });
            Dispatcher.Register("takepaintingkeep_force", delegate (Args a) { return FhpRun(a, 4); });
        }

        static readonly string[] kFhpSwitch = { "paintlevel10", "paintingartist", "galleryswap", "stilllifelater", "takepaintingkeep" };
        static readonly int[] kFhpWould = { 69050, 69053, 69056, 69059, 69062 };
        const BindingFlags kFhpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhpBase;
        static bool sFhpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhpPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FhpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhpMade = new List<GameObject>();
        delegate void FhpVoidFn();
        static object FhpGet(object o, Type t, string f) { return t.GetField(f, kFhpAll).GetValue(o); }
        static void FhpSet(object o, Type t, string f, object v) { t.GetField(f, kFhpAll).SetValue(o, v); }
        static Delegate FhpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFhpSim;
        static Easel sFhpEasel;
        static Lot sFhpGallery;
        static int sFhpRoom;
        static bool sFhpBug, sFhpAdded;
        static string sFhpWhat;
        static EaselCanvas sFhpTaken;  // gone only after the step that destroys it

        // An NPC who does not paint yet gets the skill for the test.
        static void FhpSkill()
        {
            for (int i = 0; i < 40 && sFhpSim.SkillManager.HasElement(SkillNames.Painting); i++) { sFhpNot.Add(sFhpSim); sFhpSim = FhpPick(sFhpNot.ToArray()); }
            sFhpSim.SkillManager.AddElement(SkillNames.Painting);
            sFhpAdded = true;
        }
        static readonly List<Sim> sFhpNot = new List<Sim>();

        static void FhpEasel()
        {
            sFhpEasel = GlobalFunctions.CreateObjectOutOfWorld("easel") as Easel;
            if (sFhpEasel != null) { sFhpMade.Add(sFhpEasel); return; }
            foreach (Easel e in Sims3.Gameplay.Queries.GetObjects<Easel>()) if (e.InWorld && !e.InUse && e.CurrentCanvas == null) { sFhpEasel = e; return; }
            throw new McpException("no free easel in the world (the repro's buy_object step buys one)");
        }

        // A finished small painting by the test Sim; on the easel when one is given.
        static EaselCanvas FhpCanvas(Easel on)
        {
            ResourceKey key;
            PaintingSkill.PaintingQuality q;
            PaintingSkill.PickPainting(sFhpSim, SkillNames.Painting, OccupationNames.Undefined, PaintingSkill.CanvasSize.Small, out key, out q, 1);
            EaselCanvas c = GlobalFunctions.CreateObjectOutOfWorld("EaselCanvasSmall", ProductVersion.BaseGame, null, new CanvasInitParameters(sFhpSim, key, on, 1, PaintingSkill.PaintingQuality.normal, null, PaintingStyle.Normal)) as EaselCanvas;
            if (c == null) throw new McpException("no canvas");
            sFhpMade.Add(c);
            c.PaintingStage = 5u;
            if (on != null) { c.ParentToSlot(on, Slot.ContainmentSlot_0); on.CurrentCanvas = c; }
            return c;
        }

        static object FhpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhpUndo(); sFhpSet = true; FhpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhpSet; FhpUndo(); return r; }
            if (!sFhpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 69064) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhpBase = (int[])c.Clone(); FhpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhpWould[part];
            int would = c[ws] - sFhpBase[ws], fixd = c[ws + 1] - sFhpBase[ws + 1], err = c[ws + 2] - sFhpBase[ws + 2];
            bool bug;
            string detail = FhpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhpSwitch[part];
            sFhpSim = FhpPick();
            switch (sw)
            {
                case "paintlevel10":
                {
                    FhpSkill();
                    break;
                }
                case "galleryswap":
                {
                    foreach (Lot l in LotManager.AllLots) if (l.GetMetaAutonomyType == Lot.MetaAutonomyType.ArtGallery && l.GetObjects<EaselCanvas>().Length + l.GetObjects<Sims3.Gameplay.Objects.Decorations.Painting>().Length > 0) sFhpGallery = l;
                    if (sFhpGallery == null) throw new McpException("galleryswap_force: no art gallery lot with a painting in this world");
                    break;
                }
                case "stilllifelater":
                {
                    FhpSkill();
                    FhpEasel();
                    break;
                }
                case "takepaintingkeep":
                {
                    FhpEasel();
                    break;
                }
            }
        }

        static void FhpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhpSwitch[part];
            switch (sw)
            {
                case "paintlevel10":
                {
                    PaintingSkill k = (PaintingSkill)sFhpSim.SkillManager.GetElement(SkillNames.Painting);
                    k.ForceSkillLevelUp(10);
                    int normal = 0, brilliant = 0, master = 0;
                    for (int i = 0; i < 200; i++)
                    {
                        ResourceKey key;
                        PaintingSkill.PaintingQuality q;
                        PaintingSkill.PickPainting(sFhpSim, SkillNames.Painting, OccupationNames.Undefined, PaintingSkill.CanvasSize.Medium, out key, out q);
                        if (q == PaintingSkill.PaintingQuality.normal) normal++;
                        else if (q == PaintingSkill.PaintingQuality.Brilliant) brilliant++;
                        else master++;
                    }
                    sFhpBug = normal == 0;
                    sFhpWhat = "200 paintings of a level " + k.SkillLevel + " painter: normal " + normal + ", brilliant " + brilliant + ", masterpiece " + master;
                    break;
                }
                case "paintingartist":
                {
                    EaselCanvas c = FhpCanvas(null);
                    FhpSet(c, typeof(ImageObject), "mPainterSimDescription", null);  // as after an import that ran before the Sims were known
                    sFhpBug = !c.CanName(sFhpSim);
                    sFhpWhat = "painter may name the imported painting " + !sFhpBug;
                    break;
                }
                case "galleryswap":
                {
                    Type t = typeof(Easel).GetNestedType("SellPaintingInteraction", kFhpAll);
                    // two canvases of the test hang there, so that there is something to replace
                    for (int i = 0; i < 2; i++) { EaselCanvas h = FhpCanvas(null); h.SetPosition(sFhpGallery.GetCenterPosition()); h.AddToWorld(); }
                    int hung = 0, seen = 0;
                    for (int i = 0; i < 12 && hung == 0; i++)  // EA's chance is one half each time
                    {
                        EaselCanvas c = FhpCanvas(null);
                        object sell = Activator.CreateInstance(t, true);
                        FhpSet(sell, t, "CurrentCanvas", c);
                        ((FhpVoidFn)FhpFn(typeof(FhpVoidFn), sell, t, "DestroyCanvasOrPutPaintingInArtGallery"))();
                        if (c.HasBeenDestroyed) continue;
                        hung++;
                        if (c.IsViewable(sFhpSim)) seen++;
                    }
                    if (hung == 0) throw new McpException("galleryswap_force: no painting was hung in 12 tries");
                    sFhpBug = seen == 0;
                    sFhpWhat = "sold painting hung in the gallery, can be looked at " + (seen > 0);
                    break;
                }
                case "stilllifelater":
                {
                    EaselCanvas c = FhpCanvas(sFhpEasel);
                    MethodInfo begun = Type.GetType("Ts3Fixes.Fixes, ts3fixes") != null ? Type.GetType("Ts3Fixes.Fixes, ts3fixes").GetMethod("StillLifeBegun") : null;
                    if (begun == null) foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null && t.GetMethod("StillLifeBegun") != null) begun = t.GetMethod("StillLifeBegun"); }
                    if (begun == null) throw new McpException("stilllifelater_force: Fixes.StillLifeBegun not found");
                    c.PaintingStage = 3u;
                    begun.Invoke(null, new object[] { c });  // what the hook does when a still life ends unfinished
                    c.PaintingStage = 5u;
                    int events = 0;
                    EventListener l = EventTracker.AddListener(EventTypeId.kPaintedStillLife, delegate (Event e) { events++; return ListenerAction.Keep; }, sFhpSim);
                    try { sFhpEasel.StopPainting(sFhpSim); }  // EA's end of Continue
                    finally { EventTracker.RemoveListener(l); }
                    sFhpBug = events == 0;
                    sFhpWhat = "still life finished with Continue, event sent " + (events > 0);
                    break;
                }
                case "takepaintingkeep":
                {
                    EaselCanvas c = FhpCanvas(sFhpEasel);
                    Inventory inv = sFhpSim.Inventory;
                    if (inv.AmountIn<GameObject>() == 0) inv.TryToAddTemporary(FhpCanvas(null));
                    sFhpRoom = inv.mMaxInventoryCapacity;
                    inv.mMaxInventoryCapacity = 1;  // a full inventory
                    try
                    {
                        Type t = typeof(Easel).GetNestedType("TakePaintingInteraction", kFhpAll);
                        InteractionInstance take = FhpMake(t, sFhpEasel, sFhpSim);
                        FhpSet(take, t, "mCanvas", c);
                        ((FhpVoidFn)FhpFn(typeof(FhpVoidFn), take, t, "FadeOutComplete"))();
                    }
                    finally { inv.mMaxInventoryCapacity = sFhpRoom; }
                    sFhpTaken = c;
                    break;
                }
            }
        }

        static string FhpRead(int part, out bool bug)
        {
            if (sFhpTaken != null) { sFhpBug = sFhpTaken.HasBeenDestroyed; sFhpWhat = "painting taken with a full inventory is destroyed " + sFhpBug; }
            bug = sFhpBug;
            return sFhpWhat;
        }

        static void FhpUndo()
        {
            if (sFhpEasel != null && !sFhpEasel.HasBeenDestroyed) sFhpEasel.CurrentCanvas = null;
            foreach (GameObject g in sFhpMade) if (g != null && !g.HasBeenDestroyed) { if (g.InInventory && sFhpSim != null) sFhpSim.Inventory.RemoveByForce(g); g.Destroy(); }
            sFhpMade.Clear(); sFhpNot.Clear();
            if (sFhpAdded && sFhpSim != null && sFhpSim.SkillManager != null) sFhpSim.SkillManager.RemoveElement(SkillNames.Painting);
            sFhpSim = null; sFhpEasel = null; sFhpGallery = null; sFhpWhat = null; sFhpBug = false; sFhpAdded = false; sFhpTaken = null;
            sFhpSet = false; sFhpBase = null;
        }
    }
}
