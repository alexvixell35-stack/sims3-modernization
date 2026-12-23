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
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/7501 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // All steps work on an NPC's photography skill or on objects made for the test; no camera is opened.
    //   photocollections_force: every visible subject of Everyday Moments captured, then the five misspelt names read; BROKEN = not complete and names wrong, FIXED = neither.
    //   phototripcount_force:   a skill that comes home with one more finished collection; BROKEN = the count stays.
    //   photoworldname_force:   a photo from China looked at in the home world; BROKEN = it names the home world.
    //   photosubjectgone_force: a photo of a Sim who does not exist; BROKEN = an empty entry.
    //   photoscorestuck_force:  a scoring run that fails; BROKEN = its marker stays, so the next photo would wait forever.
    //   photorawscore_force:    a subject rated and multiplied by the camera, then asked for again; BROKEN = the multiplied score.
    //   phototellnow_force:     the photo that finishes the first challenge; BROKEN = it is not announced.
    //   photoand_force:         "my dead spouse" style: A and B with one more B in the picture; BROKEN = refused.
    //   photofastscore_force:   every subject rated twice, by EA's way and by ours, on up to 60 objects around the Sim. The line has both
    //                           times. Off = BROKEN by definition (EA's way ran); FIXED = every score and every object is the same.
    public static partial class Handlers
    {
        static void RegisterForcePhoto()
        {
            Dispatcher.Register("photocollections_force", delegate (Args a) { return WpfqRun(a, 0); });
            Dispatcher.Register("phototripcount_force", delegate (Args a) { return WpfqRun(a, 1); });
            Dispatcher.Register("photoworldname_force", delegate (Args a) { return WpfqRun(a, 2); });
            Dispatcher.Register("photosubjectgone_force", delegate (Args a) { return WpfqRun(a, 3); });
            Dispatcher.Register("photoscorestuck_force", delegate (Args a) { return WpfqRun(a, 4); });
            Dispatcher.Register("photorawscore_force", delegate (Args a) { return WpfqRun(a, 5); });
            Dispatcher.Register("phototellnow_force", delegate (Args a) { return WpfqRun(a, 6); });
            Dispatcher.Register("photoand_force", delegate (Args a) { return WpfqRun(a, 7); });
            Dispatcher.Register("photofastscore_force", delegate (Args a) { return WpfqRun(a, 8); });
        }

        static readonly string[] kWpfqSwitch = { "photocollections", "phototripcount", "photoworldname", "photosubjectgone", "photoscorestuck", "photorawscore", "phototellnow", "photoand", "photofastscore" };
        static readonly int[] kWpfqWould = { 64040, 64043, 64046, 64049, 64052, 64055, 64058, 64061, 64064 };
        const BindingFlags kWpfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWpfqBase;
        static bool sWpfqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WpfqPick(params Sim[] not)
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
        static T WpfqObj<T>(ProductVersion pack, params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n, pack) as GameObject;
                T t = g as T;
                if (t != null) { sWpfqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWpfqMade = new List<GameObject>();
        delegate void WpfqVoidFn();
        static object WpfqGet(object o, Type t, string f) { return t.GetField(f, kWpfqAll).GetValue(o); }
        static void WpfqSet(object o, Type t, string f, object v) { t.GetField(f, kWpfqAll).SetValue(o, v); }
        static Delegate WpfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWpfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WpfqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWpfqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Type sWpfqSk = typeof(Photography), sWpfqSubj = typeof(PhotographySubjects), sWpfqRun = typeof(PhotographySubjects).GetNestedType("ScoreScreenGrabHelper", kWpfqAll);
        static Sim sWpfqSim, sWpfqB;
        // subject, argument, the key or class that exists (PhotoFixes.cs sWpTypos)
        static readonly string[][] kWpfqNames = { new string[] { "DropaStones1", "2", "DropaStoneC" }, new string[] { "Decorations", "0", "DecorationsCollectorCount" },
            new string[] { "MysticArchitecture", "0", "PotionShop" }, new string[] { "MagicObjects02", "1", "JellyBeanBush" }, new string[] { "MagicObjects04", "1", "PhilosopherStone" } };
        static bool sWpfqBug;
        static string sWpfqWhat;

        // A photography skill with these subjects captured once; its own object, not the NPC's.
        static Photography WpfqSkill(Sim s)
        {
            Photography p = s.SkillManager.AddElement(SkillNames.Photography) as Photography;
            if (p == null) throw new McpException("no photography skill (World Adventures is not installed)");
            return p;
        }

        static void WpfqCapture(Photography p, CollectionDefinition c)
        {
            System.Collections.IDictionary rec = (System.Collections.IDictionary)WpfqGet(p, sWpfqSk, "mSubjectRecords");
            Type t = rec.GetType().GetGenericArguments()[1];
            foreach (SubjectDefinition d in c.Subjects)
            {
                if (d.Hidden || rec.Contains(d.Key)) continue;
                object o = Activator.CreateInstance(t, true);
                WpfqSet(o, t, "mCaptureCount", 1u);
                rec[d.Key] = o;
            }
        }

        static List<ScreenGrabEntity> WpfqView(Sim s, int max)
        {
            List<ScreenGrabEntity> l = new List<ScreenGrabEntity>();
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(s.LotCurrent))
            {
                if (g == null || g.HasBeenDestroyed || !g.InWorld) continue;
                l.Add(new ScreenGrabEntity(g.ObjectId, 0.01f + 0.003f * l.Count, new Vector2(0f, 0f), ScreenGrabEntityType.GameObject));
                if (l.Count >= max) break;
            }
            return l;
        }

        static SubjectDefinition WpfqSubject(string key, string method, string a0, string a1)
        {
            SubjectDefinition d = new SubjectDefinition();
            d.Key = key; d.Scale = 1f; d.Arg0 = a0; d.Arg1 = a1; d.Arg2 = ""; d.Arg3 = "";
            d.Collection = new CollectionDefinition();
            d.Collection.Key = key; d.Collection.Score = 1f;
            d.Scorer = typeof(SubjectScoringFunctions).GetMethod(method, kWpfqAll, null, new Type[] { typeof(SubjectDefinition), typeof(SubjectScoringHelper) }, null);
            return d;
        }

        static object WpfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kWpfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WpfqUndo(); sWpfqSet = true; WpfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWpfqSet; WpfqUndo(); return r; }
            if (!sWpfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 64066) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWpfqBase = (int[])c.Clone(); WpfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWpfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWpfqWould[part];
            int would = c[ws] - sWpfqBase[ws], fixd = c[ws + 1] - sWpfqBase[ws + 1], err = c[ws + 2] - sWpfqBase[ws + 2];
            bool bug;
            string detail = WpfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WpfqSetup(int part, Dictionary<string, object> r)
        {
            sWpfqSim = WpfqPick();
            r["sim"] = sWpfqSim.FullName;
            if (kWpfqSwitch[part] == "photoand") sWpfqB = WpfqPick(sWpfqSim);
        }

        static void WpfqTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWpfqSim;
            switch (kWpfqSwitch[part])
            {
                case "photocollections":
                {
                    Photography p = WpfqSkill(s);
                    CollectionDefinition c = PhotographySubjects.GetCollection("EverydayMoments");
                    if (c == null) throw new McpException("photocollections_force: no collection EverydayMoments");
                    WpfqCapture(p, c);
                    bool open = !p.HasCompletedCollection("EverydayMoments");
                    PhotographySubjects.GetDefinition("Nothing");  // every rating starts with it; the names are put right here
                    int known = 0, wrong = 0;
                    string first = null;
                    foreach (string[] t in kWpfqNames)
                    {
                        SubjectDefinition d = PhotographySubjects.GetDefinition(t[0]);
                        if (d == null) continue;  // its pack is not installed
                        known++;
                        string asks = t[1] == "0" ? d.Arg0 : t[1] == "1" ? d.Arg1 : d.Arg2;
                        if (asks != t[2]) wrong++;
                        if (first == null || asks != t[2]) first = t[0] + " asks for " + asks;
                    }
                    if (known == 0) throw new McpException("setup: none of the five subjects with a misspelt name is installed");
                    // Two separate faults: off must show both, on must show neither.
                    sWpfqBug = ModOn("photocollections") == true ? open || wrong > 0 : open && wrong > 0;
                    sWpfqWhat = "every visible everyday moment photographed, collection open " + open + ", wrong names " + wrong + " of " + known + ", " + first;
                    break;
                }
                case "phototripcount":
                {
                    Photography p = WpfqSkill(s);
                    CollectionDefinition whole = null;
                    foreach (CollectionDefinition c in PhotographySubjects.sCollectionDefinitions.Values)
                    {
                        bool hidden = c.Subjects.Count == 0;
                        foreach (SubjectDefinition d in c.Subjects) hidden |= d.Hidden;
                        if (!hidden) { whole = c; break; }  // EA counts this one with any switch
                    }
                    if (whole == null) throw new McpException("phototripcount_force: no collection without hidden subjects");
                    WpfqCapture(p, whole);
                    WpfqSet(p, sWpfqSk, "mCollectionsCompleted", 0u);  // the count of before the trip
                    p.MergeTravelData(p);
                    uint n = (uint)WpfqGet(p, sWpfqSk, "mCollectionsCompleted");
                    sWpfqBug = n == 0;
                    sWpfqWhat = "collections counted after the trip: " + n;
                    break;
                }
                case "photoworldname":
                {
                    if (GameUtils.GetCurrentWorld() == WorldName.China) throw new McpException("photoworldname_force: run it in the home world");
                    Photograph p = WpfqObj<Photograph>(ProductVersion.BaseGame, "PhotographFrameSmall", "PhotographFrame");
                    if (!sWpfqMade.Contains(p)) throw new McpException("photoworldname_force: no photo object could be made");
                    WpfqSet(p, typeof(Photograph), "mWorldOfOrigin", WorldName.China);
                    WpfqSet(p, typeof(Photograph), "mWorldOfOriginString", null);
                    string name = p.GetLocalizedWorldOfOrigin(), here = Localization.LocalizeString(World.GetWorldNameKey());
                    sWpfqBug = name == here;
                    sWpfqWhat = "a photo from China says it is from " + name.Replace('"', ' ');
                    break;
                }
                case "photosubjectgone":
                {
                    Photograph p = WpfqObj<Photograph>(ProductVersion.BaseGame, "PhotographFrameSmall", "PhotographFrame");
                    if (!sWpfqMade.Contains(p)) throw new McpException("photosubjectgone_force: no photo object could be made");
                    WpfqSet(p, typeof(Photograph), "mKeySims", new ulong[] { 1uL, s.SimDescription.SimDescriptionId });
                    List<Sims3.Gameplay.CAS.SimDescription> l = p.GetSubjectSims();
                    sWpfqBug = l.Contains(null);
                    sWpfqWhat = "sims of a photo of one Sim and one who is gone: " + l.Count + " entries, an empty one " + sWpfqBug;
                    break;
                }
                case "photoscorestuck":
                {
                    FieldInfo now = sWpfqSubj.GetField("sScoreHelper", kWpfqAll);
                    if (now.GetValue(null) != null) throw new McpException("photoscorestuck_force: a photo is being rated");
                    object run = Activator.CreateInstance(sWpfqRun, true);
                    WpfqSet(run, sWpfqRun, "nextGrab", new ScreenGrab(ResourceKey.kInvalidResourceKey, 1u, 1u, 1u, PaintingStyle.PhotoPlain));
                    now.SetValue(null, run);
                    try { ((WpfqVoidFn)WpfqFn(typeof(WpfqVoidFn), run, sWpfqRun, "Run"))(); }
                    catch (NullReferenceException) { }  // no photographer: the run fails at once
                    sWpfqBug = now.GetValue(null) != null;
                    now.SetValue(null, null);
                    sWpfqWhat = "marker left after a failed rating " + sWpfqBug;
                    break;
                }
                case "photorawscore":
                {
                    SubjectDefinition d = WpfqSubject("Ts3AgentRaw", "AnyOfTheseObjects", "Sims3", "");
                    SubjectScoringHelper h = new SubjectScoringHelper(s, WpfqView(s, 5));
                    PhotographySubjects.sSubjectDefinitions[d.Key] = d;
                    try
                    {
                        float first = h.Score(d.Key).Score;
                        SubjectScoringFunctionResult r1 = h.Score(d);
                        r1.Score *= 20f;  // what the camera does for a new subject
                        float then = h.Score(d.Key).Score;
                        if (first == 0f) throw new McpException("photorawscore_force: nothing around the Sim");
                        sWpfqBug = then != first;
                        sWpfqWhat = "score of a part before " + first.ToString("0.000") + ", after the camera's bonus " + then.ToString("0.000");
                    }
                    finally { PhotographySubjects.sSubjectDefinitions.Remove(d.Key); }
                    break;
                }
                case "phototellnow":
                {
                    Photography p = WpfqSkill(s);
                    int need = Convert.ToInt32(WpfqGet(null, sWpfqSk, "kOppPhotogSubjectsCapturedForAward"));
                    System.Collections.IDictionary rec = (System.Collections.IDictionary)WpfqGet(p, sWpfqSk, "mSubjectRecords");
                    Type t = rec.GetType().GetGenericArguments()[1];
                    rec.Clear();
                    for (int i = 0; i < need - 1; i++) rec["Ts3Agent" + i] = Activator.CreateInstance(t, true);
                    WpfqSet(p, sWpfqSk, "mOppPhotogCompleted", false);
                    SubjectDefinition d = null;
                    foreach (SubjectDefinition x in PhotographySubjects.sSubjectDefinitions.Values) if (!x.Hidden && !x.Bonus && x.Key != "Nothing" && x.Collection != null) { d = x; break; }
                    Sims3.Gameplay.Objects.HobbiesSkills.Camera cam = WpfqObj<Sims3.Gameplay.Objects.HobbiesSkills.Camera>(ProductVersion.EP1, "cameraMedium");
                    int value; bool isNew, today;
                    p.OnPhotoTakenPreInstantiate(s, cam, new ScreenGrab(ResourceKey.kInvalidResourceKey, 100u, 100u, 1u, PaintingStyle.PhotoPlain), d, new SubjectScoringFunctionResult(1f), false, out value, out isNew, out today);
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    if (!(bool)WpfqGet(p, sWpfqSk, "mOppPhotogCompleted")) throw new McpException("phototellnow_force: the photo did not finish the challenge");
                    sWpfqBug = c[kWpfqWould[part]] > sWpfqBase[kWpfqWould[part]];
                    rec.Clear();
                    sWpfqWhat = "challenge finished by this photo and not announced " + sWpfqBug;
                    break;
                }
                case "photoand":
                {
                    // A = this Sim's class by a name only he has is not possible, so: A = one Sim in the picture (a list), B = both
                    List<ScreenGrabEntity> l = new List<ScreenGrabEntity>();
                    l.Add(new ScreenGrabEntity(s.ObjectId, 0.2f, new Vector2(0f, 0f), ScreenGrabEntityType.GameObject));
                    l.Add(new ScreenGrabEntity(sWpfqB.ObjectId, 0.2f, new Vector2(0f, 0f), ScreenGrabEntityType.GameObject));
                    SubjectDefinition a = WpfqSubject("Ts3AgentA", "AnyOfTheseObjects", "NoSuchClass", ""), b = WpfqSubject("Ts3AgentB", "AnyOfTheseObjects", "Sim", "");
                    SubjectScoringHelper h = new SubjectScoringHelper(s, l);
                    Dictionary<string, SubjectScoringFunctionResult> cache = new Dictionary<string, SubjectScoringFunctionResult>();
                    cache["Ts3AgentA"] = new SubjectScoringFunctionResult(0.2f, new List<ScreenGrabEntity>(new ScreenGrabEntity[] { l[0] }));
                    cache["Ts3AgentB"] = new SubjectScoringFunctionResult(0.4f, new List<ScreenGrabEntity>(l));
                    WpfqSet(h, typeof(SubjectScoringHelper), "mScoreCache", cache);
                    SubjectDefinition ab = WpfqSubject("Ts3AgentAB", "Op_And", a.Key, b.Key), ba = WpfqSubject("Ts3AgentBA", "Op_And", b.Key, a.Key);
                    SubjectScoringFunctionResult one = SubjectScoringFunctions.Op_And(ab, h), two = SubjectScoringFunctions.Op_And(ba, h);
                    sWpfqBug = one.Score == 0f || two.Score == 0f || one.GetKeyObjectCount() != 1 || two.GetKeyObjectCount() != 1;
                    sWpfqWhat = "A and B with a second B: score " + one.Score.ToString("0.00") + ", B and A: " + two.Score.ToString("0.00");
                    break;
                }
                case "photofastscore":
                {
                    List<ScreenGrabEntity> l = WpfqView(s, 60);
                    Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
                    bool on = ModOn("photofastscore") == true;
                    List<SubjectDefinition> all = new List<SubjectDefinition>(PhotographySubjects.sSubjectDefinitions.Values);
                    int differ = 0, hits = 0;
                    long[] ms = new long[2];
                    SubjectScoringFunctionResult[][] got = new SubjectScoringFunctionResult[2][];
                    for (int way = 0; way < 2; way++)
                    {
                        if (way == 1 && !on) break;
                        sw["photofastscore"] = way == 1; Util.SwitchesChanged();
                        got[way] = new SubjectScoringFunctionResult[all.Count];
                        long t0 = DateTime.Now.Ticks;
                        for (int n = 0; n < 5; n++)
                        {
                            SubjectScoringHelper h = new SubjectScoringHelper(s, l);
                            for (int i = 0; i < all.Count; i++) got[way][i] = h.Score(all[i].Key);
                        }
                        ms[way] = (DateTime.Now.Ticks - t0) / 10000L;
                        if (way == 0 && on) sWpfqBase = (int[])(AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]).Clone();  // EA's pass is only the comparison
                    }
                    sw["photofastscore"] = on; Util.SwitchesChanged();
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (got[0][i].Score > 0f) hits++;
                        if (!on) continue;
                        List<ScreenGrabEntity> x = new List<ScreenGrabEntity>(got[0][i].KeyObjects), y = new List<ScreenGrabEntity>(got[1][i].KeyObjects);
                        bool same = got[0][i].Score == got[1][i].Score && x.Count == y.Count;
                        for (int k = 0; same && k < x.Count; k++) same = x[k] == y[k];
                        if (!same) differ++;
                    }
                    sWpfqBug = !on || differ > 0;
                    sWpfqWhat = all.Count + " subjects, " + l.Count + " objects, " + hits + " found, five passes: EA " + ms[0] + " ms" + (on ? ", fast " + ms[1] + " ms, " + differ + " different" : "");
                    break;
                }
            }
        }

        static string WpfqRead(int part, out bool bug)
        {
            bug = sWpfqBug;
            return sWpfqWhat;
        }

        static void WpfqUndo()
        {
            foreach (GameObject g in sWpfqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWpfqMade.Clear();
            sWpfqSim = null; sWpfqB = null; sWpfqBug = false; sWpfqWhat = null;
            sWpfqSet = false; sWpfqBase = null;
        }
    }
}
