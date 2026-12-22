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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace.CustomContent;

namespace Ts3Agent
{
    // Forced repros for docs/8201 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two test copies per case, exported and imported in memory; nothing of a Sim or lot is changed.
    public static partial class Handlers
    {
        static void RegisterForceHobbyTravel()
        {
            Dispatcher.Register("ridingjumpkeep_force", delegate (Args a) { return FhtRun(a, 0); });
            Dispatcher.Register("biographykeep_force", delegate (Args a) { return FhtRun(a, 1); });
            Dispatcher.Register("portraitkeep_force", delegate (Args a) { return FhtRun(a, 2); });
        }

        static readonly string[] kFhtSwitch = { "ridingjumpkeep", "biographykeep", "portraitkeep" };
        static readonly int[] kFhtWould = { 69030, 69033, 69036 };
        const BindingFlags kFhtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhtBase;
        static bool sFhtSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhtPick(params Sim[] not)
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
        static T FhtObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhtMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhtMade = new List<GameObject>();
        delegate void FhtVoidFn();
        static object FhtGet(object o, Type t, string f) { return t.GetField(f, kFhtAll).GetValue(o); }
        static void FhtSet(object o, Type t, string f, object v) { t.GetField(f, kFhtAll).SetValue(o, v); }
        static Delegate FhtFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhtAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhtMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhtAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFhtSim;
        static bool sFhtBug;
        static string sFhtWhat;
        delegate bool FhtOutFn(PropertyStreamWriter w);
        delegate bool FhtInFn(PropertyStreamReader r);

        // EA's export and import in memory, as a trip does.
        static void FhtTrip(FhtOutFn export, FhtInFn import)
        {
            System.IO.MemoryStream m = new System.IO.MemoryStream();
            PropertyStreamWriter pw = new PropertyStreamWriter();
            pw.Open(new System.IO.BinaryWriter(m));
            try { export(pw); }
            finally { pw.Close(); }
            PropertyStreamReader pr = new PropertyStreamReader();
            pr.Open(new System.IO.BinaryReader(new System.IO.MemoryStream(m.ToArray())));
            try { import(pr); }
            finally { pr.Close(); }
        }

        static EaselCanvas FhtCanvas(ResourceKey key, SimDescription subject)
        {
            EaselCanvas c = GlobalFunctions.CreateObjectOutOfWorld("EaselCanvasSmall", ProductVersion.BaseGame, null, new CanvasInitParameters(sFhtSim, key, null, 1, PaintingSkill.PaintingQuality.normal, subject, PaintingStyle.Normal)) as EaselCanvas;
            if (c == null) throw new McpException("portraitkeep_force: no canvas");
            sFhtMade.Add(c);
            return c;
        }

        static object FhtRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhtSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhtUndo(); sFhtSet = true; FhtSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhtSet; FhtUndo(); return r; }
            if (!sFhtSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 69038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhtBase = (int[])c.Clone(); FhtTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhtBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhtWould[part];
            int would = c[ws] - sFhtBase[ws], fixd = c[ws + 1] - sFhtBase[ws + 1], err = c[ws + 2] - sFhtBase[ws + 2];
            bool bug;
            string detail = FhtRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhtSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhtSwitch[part];
            sFhtSim = FhtPick();
            switch (sw)
            {
            }
        }

        static void FhtTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhtSwitch[part];
            switch (sw)
            {
                case "ridingjumpkeep":
                {
                    RidingSkill home = (RidingSkill)SkillManager.GetStaticSkill(SkillNames.Riding).Clone(sFhtSim.SimDescription), away = (RidingSkill)SkillManager.GetStaticSkill(SkillNames.Riding).Clone(sFhtSim.SimDescription);
                    FhtSet(home, typeof(RidingSkill), "mJumpCompetitionsWon", new uint[] { 1u, 2u, 3u });
                    FhtTrip(home.ExportContent, delegate (PropertyStreamReader r2) { return away.ImportContent(r2); });
                    uint[] won = (uint[])FhtGet(away, typeof(RidingSkill), "mJumpCompetitionsWon");
                    sFhtBug = won[0] != 1u || won[1] != 2u || won[2] != 3u;
                    sFhtWhat = "jumping wins 1, 2, 3 after export and import " + won[0] + ", " + won[1] + ", " + won[2];
                    break;
                }
                case "biographykeep":
                {
                    BookWrittenData home = new BookWrittenData(), away = new BookWrittenData();
                    home.Title = "ts3fixes biography test"; home.Author = "ts3fixes"; home.Length = 80; home.Value = 100; home.GeometryState = "default"; home.MaterialState = "default";
                    FhtSet(home, typeof(BookWrittenData), "mGenre", BookData.BookGenres.Biography);  // its subject is in another world, so there is no Sim
                    bool kept = false;
                    FhtTrip(delegate (PropertyStreamWriter w) { return home.ExportContent(null, null, w); }, delegate (PropertyStreamReader r2) { kept = away.ImportContent(null, null, r2); return kept; });
                    sFhtBug = !kept;
                    sFhtWhat = "biography of a Sim who stayed at home accepted " + kept;
                    break;
                }
                case "portraitkeep":
                {
                    ResourceKey key;
                    PaintingSkill.PaintingQuality q;
                    PaintingSkill.PickPainting(sFhtSim, SkillNames.Painting, OccupationNames.Undefined, PaintingSkill.CanvasSize.Small, out key, out q);
                    EaselCanvas home = FhtCanvas(key, sFhtSim.SimDescription), away = FhtCanvas(key, null);
                    ResKeyTable keys = new ResKeyTable();
                    ObjectIdTable ids = new ObjectIdTable();
                    FhtTrip(delegate (PropertyStreamWriter w) { return home.ExportContent(keys, ids, w); }, delegate (PropertyStreamReader r2) { return away.ImportContent(keys, ids, r2); });
                    sFhtBug = away.PortraitSubject != sFhtSim.SimDescription;
                    sFhtWhat = "portrait knows its subject after export and import " + !sFhtBug;
                    break;
                }
            }
        }

        static string FhtRead(int part, out bool bug)
        {
            bug = sFhtBug;
            return sFhtWhat;
        }

        static void FhtUndo()
        {
            BookData.BookWrittenDataList.Remove("ts3fixes biography testts3fixes");
            foreach (GameObject g in sFhtMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFhtMade.Clear();
            sFhtSim = null; sFhtWhat = null; sFhtBug = false;
            sFhtSet = false; sFhtBase = null;
        }
    }
}
