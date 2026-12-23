using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Photography (docs/7501). Nine switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   photocollections [64040-64042] hidden subjects that nobody can photograph and misspelt names in EA's list keep three photo collections
    //     from ever being complete. Hidden subjects no longer count and the names are put right in memory.
    //   phototripcount   [64043-64045] a collection finished on a trip does not count toward Shutternut at home: the count is stored once and
    //     not carried over. It is counted again after a trip and once per game session (old saves).
    //   photoworldname   [64046-64048] a photo taken abroad says that it was taken at home. It gets the name of its own world.
    //   photosubjectgone [64049-64051] a photo of a Sim who no longer exists hands out an empty entry. It is left out.
    //   photoscorestuck  [64052-64054] a scoring task or a screen grab that dies blocks all later photos. The leftovers are cleared.
    //   photorawscore    [64055-64057] a subject made of other subjects adds scores that were already multiplied. It gets the plain ones.
    //   phototellnow     [64058-64060] a finished photography challenge is announced one photo late. It is announced at once.
    //   photoand         [64061-64063] "A and B" subjects fail when one more B is in the picture. What is both A and B counts.
    //   photofastscore   [64064-64066] the viewfinder rates every subject by reflection and text search all the time. Same result, less work.
    // 64067-64079 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kWpColl = 64040, kWpTrip = 64043, kWpName = 64046, kWpGone = 64049, kWpStuck = 64052, kWpRaw = 64055, kWpTell = 64058, kWpAnd = 64061, kWpFast = 64064;
        const BindingFlags kWpAll1694 = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sWpCount = typeof(Photography).GetField("mCollectionsCompleted", kWpAll1694), sWpWorld = typeof(Photograph).GetField("mWorldOfOriginString", kWpAll1694),
            sWpHelper = typeof(PhotographySubjects).GetField("sScoreHelper", kWpAll1694), sWpData = typeof(ScreenGrabHelper).GetField("sData", kWpAll1694);
        static readonly FieldInfo[] sWpDone = { typeof(Photography).GetField("mOppPhotogCompleted", kWpAll1694), typeof(Photography).GetField("mOppArchitectureEyeCompleted", kWpAll1694),
            typeof(Photography).GetField("mOppHumanFormExpertCompleted", kWpAll1694), typeof(Photography).GetField("mOppPaparazziCompleted", kWpAll1694), typeof(Photography).GetField("mOppShutternutCompleted", kWpAll1694) };
        static readonly Type sWpRunner = typeof(PhotographySubjects).GetNestedType("ScoreScreenGrabHelper", kWpAll1694);

        static bool WpAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool WpHave(string sw, params object[] parts)
        {
            foreach (object p in parts) if (p == null) { AppliedLog().Add(sw + ": EA member not found"); return false; }
            return true;
        }

        static bool sWpNamesArmed;  // photocollections was on at load

        // From Apply, before EA's start-up reads the opportunities and wishes, which ask for subjects (OpportunityManager, ActiveNodeBase); from
        // ApplyTuned the hook is refused as "already compiled". The tuning is not read yet: EA's names until ApplyPhotoFixes arms it.
        static void ApplyPhotoNames()
        {
            Patch(typeof(PhotographySubjects), "GetDefinition", new Type[] { typeof(string) }, typeof(WpDefHook), "DefHook", "DefOrig");
        }

        static void ApplyPhotoFixes()
        {
            bool coll = ShortcutOn("photocollections"), trip = ShortcutOn("phototripcount") && WpHave("phototripcount", sWpCount), stuck = false;
            if (ShortcutOn("photocollections"))
            {
                Patch(typeof(Photography), "HasCompletedCollection", new Type[] { typeof(string) }, typeof(WpHasHook), "HasHook", "HasOrig");
                Patch(typeof(Photography), "OnNewCollectionDiscovered", new Type[] { typeof(Sim), typeof(CollectionDefinition), typeof(SubjectDefinition), typeof(ICamera) }, typeof(WpNewHook), "NewHook", "NewOrig");
                sWpNamesArmed = true;
            }
            if (trip) Patch(typeof(Photography), "MergeTravelData", new Type[] { typeof(Skill) }, typeof(WpMergeHook), "MergeHook", "MergeOrig");
            if ((coll || trip) && sWpCount != null) Patch(typeof(Photography), "CheckForCompletedOpportunities", Type.EmptyTypes, typeof(WpCheckHook), "CheckHook", "CheckOrig");
            if (ShortcutOn("photoworldname") && WpHave("photoworldname", sWpWorld))
            {
                Patch(typeof(Photograph), "OnCreation", Type.EmptyTypes, typeof(WpBornHook), "BornHook", "BornOrig");
                Patch(typeof(Photograph), "GetLocalizedWorldOfOrigin", Type.EmptyTypes, typeof(WpWorldHook), "WorldHook", "WorldOrig");
            }
            if (ShortcutOn("photosubjectgone")) Patch(typeof(Photograph), "GetSubjectSims", Type.EmptyTypes, typeof(WpGoneHook), "GoneHook", "GoneOrig");
            if (ShortcutOn("photoscorestuck") && WpHave("photoscorestuck", sWpRunner, sWpHelper, sWpData))
            {
                stuck = true;
                Patch(sWpRunner, "Run", Type.EmptyTypes, typeof(WpRunHook), "RunHook", "RunOrig");
                Patch(typeof(ScreenGrabHelper), "GrabScreen", new Type[] { typeof(ScreenGrab).MakeByRefType(), typeof(Sim), typeof(PaintingStyle), typeof(uint), typeof(uint), typeof(uint), typeof(uint), typeof(ScreenGrabType), typeof(bool), typeof(bool), typeof(PaintingStyle), typeof(bool) },
                    typeof(WpGrabHook), "GrabHook", "GrabOrig");
            }
            if (ShortcutOn("photorawscore")) Patch(typeof(SubjectScoringHelper), "Score", new Type[] { typeof(SubjectDefinition) }, typeof(WpRawHook), "ScoreHook", "ScoreOrig");
            if (ShortcutOn("phototellnow") && WpHave("phototellnow", sWpDone))
                Patch(typeof(Photography), "OnPhotoTakenPreInstantiate", typeof(WpTellHook), "PhotoHook", "PhotoOrig");
            if (ShortcutOn("photoand")) Patch(typeof(SubjectScoringFunctions), "Op_And", new Type[] { typeof(SubjectDefinition), typeof(SubjectScoringHelper) }, typeof(WpAndHook), "AndHook", "AndOrig");
            if (ShortcutOn("photofastscore")) Patch(typeof(SubjectDefinition), "Score", new Type[] { typeof(SubjectDefinition), typeof(SubjectScoringHelper) }, typeof(WpFastHook), "ScoreHook", "ScoreOrig");
            if (coll || trip || stuck || ShortcutOn("photofastscore"))
                World.OnWorldQuitEventHandler += delegate { sWpCounted.Clear(); sWpLast = null; sWpLastTypes = null; sWpLastNames = null; if (ShortcutOn("photoscorestuck") && sWpHelper != null && sWpData != null) WpClear(); };
        }

        // ---- photocollections ----
        // EA's name, argument (0-3), what it says, what it should say (the key or class that exists)
        static readonly object[][] sWpTypos = {
            new object[] { "DropaStones1", 2, "DropaaStoneC", "DropaStoneC" },
            new object[] { "Decorations", 0, "DecorationCollectorCount", "DecorationsCollectorCount" },
            new object[] { "MysticArchitecture", 0, "PotionShopConsignmentStore", "PotionShop" },
            new object[] { "MagicObjects02", 1, "MagicJellyBeanBush", "JellyBeanBush" },
            new object[] { "MagicObjects04", 1, "PhilosophersStone", "PhilosopherStone" } };
        static bool sWpTyposOn;
        static object sWpTyposIn;  // the list they were put right in (EA fills it again on a reload)

        static void WpTypos()
        {
            bool on = ShortcutOn("photocollections");
            Dictionary<string, SubjectDefinition> all = PhotographySubjects.sSubjectDefinitions;
            SubjectDefinition first;
            if (all == null || !all.TryGetValue("Nothing", out first)) return;
            if (first != sWpTyposIn) { sWpTyposIn = first; sWpTyposOn = false; }
            if (on == sWpTyposOn) return;
            sWpTyposOn = on;
            foreach (object[] t in sWpTypos)
            {
                SubjectDefinition d;
                if (!all.TryGetValue((string)t[0], out d)) continue;  // its pack is not installed
                string from = (string)t[on ? 2 : 3], to = (string)t[on ? 3 : 2];
                switch ((int)t[1])
                {
                    case 0: if (d.Arg0 == from) d.Arg0 = to; break;
                    case 1: if (d.Arg1 == from) d.Arg1 = to; break;
                    case 2: if (d.Arg2 == from) d.Arg2 = to; break;
                }
            }
            sWpRows.Clear();
        }

        // Every rating starts with GetDefinition("Nothing"), so the names are right before the first subject is rated.
        public class WpDefHook
        {
            public static SubjectDefinition DefHook(string subject)
            {
                if (sWpNamesArmed && (!sWpTyposOn || subject == "Nothing")) WpTypos();
                return DefOrig(subject);
            }
            public static SubjectDefinition DefOrig(string subject) { return null; }
        }

        static bool WpVisibleDone(Photography p, CollectionDefinition c)
        {
            int visible = 0;
            foreach (SubjectDefinition s in c.Subjects)
            {
                if (s.Hidden) continue;
                visible++;
                if (!p.HasCapturedSubject(s.Key)) return false;
            }
            return visible > 0;
        }

        public class WpHasHook
        {
            public bool HasHook(string collectionKey)
            {
                if (HasOrig(collectionKey)) return true;
                CollectionDefinition c = PhotographySubjects.GetCollection(collectionKey);
                return c != null && WpVisibleDone((Photography)(object)this, c) && WpAct("photocollections", kWpColl);
            }
            public bool HasOrig(string collectionKey) { return false; }
        }

        public class WpNewHook
        {
            public void NewHook(Sim actor, CollectionDefinition collection, SubjectDefinition subject, ICamera camera)
            {
                int visible = 0;
                foreach (SubjectDefinition s in collection.Subjects) if (!s.Hidden) visible++;
                if (subject == null || visible == collection.Subjects.Count || visible == 0 || !WpAct("photocollections", kWpColl)) { NewOrig(actor, collection, subject, camera); return; }
                EventTracker.SendEvent(new StringEvent(EventTypeId.kDiscoveredNewPhotoCollection, actor, null, collection.Key));  // EA's steps with the visible count
                actor.ShowTNSIfSelectable(Photography.LocalizeExcelString("Strings", "NewCollectionDiscoveredByTakingPhotoTNS", collection.Name, subject.Name, visible, visible - 1),
                    StyledNotification.NotificationStyle.kGameMessagePositive, camera.ObjectId);
            }
            public void NewOrig(Sim actor, CollectionDefinition collection, SubjectDefinition subject, ICamera camera) { }
        }

        // ---- phototripcount ----
        static readonly List<Photography> sWpCounted = new List<Photography>();  // counted again since the world was loaded

        static void WpRecount(Photography p, string sw, int would)
        {
            uint was = (uint)sWpCount.GetValue(p), n = 0;
            if (was == uint.MaxValue) return;  // EA counts it itself
            foreach (CollectionDefinition c in PhotographySubjects.sCollectionDefinitions.Values) if (p.HasCompletedCollection(c.Key)) n++;
            if (n > was && WpAct(sw, would)) sWpCount.SetValue(p, n);
        }

        public class WpMergeHook
        {
            public void MergeHook(Skill skill)
            {
                MergeOrig(skill);
                try
                {
                    Photography p = (Photography)(object)this;
                    WpRecount(p, "phototripcount", kWpTrip);
                    if (ShortcutOn("phototripcount") && p.OppShutternutCompleted) { }  // the getter updates the challenges from the new count
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWpTrip + 2]++; }  // an error here must not stop the rest of this Sim's way home (#1419)
            }
            public void MergeOrig(Skill skill) { }
        }

        public class WpCheckHook
        {
            public void CheckHook()
            {
                Photography p = (Photography)(object)this;
                bool trip = ShortcutOn("phototripcount");
                if ((trip || ShortcutOn("photocollections")) && !sWpCounted.Contains(p))
                {
                    sWpCounted.Add(p);
                    WpRecount(p, trip ? "phototripcount" : "photocollections", trip ? kWpTrip : kWpColl);
                }
                CheckOrig();
            }
            public void CheckOrig() { }
        }

        // ---- photoworldname ----
        // Pure: is the stored name wrong? abroad = the photo's world is a travel world and not the loaded one.
        internal static bool WpWrongWorld(bool abroad, string stored, string loadedWorld)
        {
            return abroad && (stored == null || (!string.IsNullOrEmpty(loadedWorld) && stored == loadedWorld));
        }

        public class WpBornHook
        {
            public void BornHook()
            {
                BornOrig();
                if (!ShortcutOn("photoworldname")) return;
                Photograph p = (Photograph)(object)this;
                if (p.WorldOfOrigin == GameUtils.GetCurrentWorld()) p.GetLocalizedWorldOfOrigin();  // stores the name while its world is loaded
            }
            public void BornOrig() { }
        }

        public class WpWorldHook
        {
            public string WorldHook()
            {
                Photograph p = (Photograph)(object)this;
                WorldName w = p.WorldOfOrigin;
                if (w != GameUtils.GetCurrentWorld() && (w == WorldName.China || w == WorldName.Egypt || w == WorldName.France || w == WorldName.University || w == WorldName.FutureWorld))
                {
                    string key = World.GetWorldNameKey();
                    string here = string.IsNullOrEmpty(key) ? null : Sims3.Gameplay.Utilities.Localization.LocalizeString(key), stored = (string)sWpWorld.GetValue(p);
                    if (WpWrongWorld(true, stored, here))
                    {
                        string name = Responder.Instance.HudModel.LocationName(w, true);  // EA's own name for it, as in the travel dialog
                        if (!string.IsNullOrEmpty(name) && WpAct("photoworldname", kWpName)) { sWpWorld.SetValue(p, name); return name; }
                    }
                }
                return WorldOrig();
            }
            public string WorldOrig() { return null; }
        }

        // ---- photosubjectgone ----
        public class WpGoneHook
        {
            public List<SimDescription> GoneHook()
            {
                List<SimDescription> l = GoneOrig();
                if (l != null && l.Contains(null) && WpAct("photosubjectgone", kWpGone)) l.RemoveAll(delegate(SimDescription d) { return d == null; });
                return l;
            }
            public List<SimDescription> GoneOrig() { return null; }
        }

        // ---- photoscorestuck ----
        static void WpClear()
        {
            if (sWpHelper.GetValue(null) == null && sWpData.GetValue(null) == null) return;
            if (!WpAct("photoscorestuck", kWpStuck)) return;
            sWpHelper.SetValue(null, null);
            sWpData.SetValue(null, null);
        }

        public class WpRunHook
        {
            public void RunHook()
            {
                try { RunOrig(); }
                finally
                {
                    // EA clears it only at the end of a run without an exception; whoever waits for it would wait forever
                    if (sWpHelper.GetValue(null) == (object)this && WpAct("photoscorestuck", kWpStuck)) sWpHelper.SetValue(null, null);
                }
            }
            public void RunOrig() { }
        }

        public class WpGrabHook
        {
            public static bool GrabHook(out ScreenGrab grab, Sim capturer, PaintingStyle style, uint skillLevel, uint initialSize, uint minSize, uint maxSize, ScreenGrabType type, bool tetherCamera, bool lockCamera, PaintingStyle forceStyle, bool bForMemory)
            {
                object before = sWpData.GetValue(null);
                bool r = GrabOrig(out grab, capturer, style, skillLevel, initialSize, minSize, maxSize, type, tetherCamera, lockCamera, forceStyle, bForMemory);
                // refused after EA had noted the grab (no camera, or an exception that EA caught): only this call's own note is cleared
                if (!r && before == null && sWpData.GetValue(null) != null && WpAct("photoscorestuck", kWpStuck)) sWpData.SetValue(null, null);
                return r;
            }
            public static bool GrabOrig(out ScreenGrab grab, Sim capturer, PaintingStyle style, uint skillLevel, uint initialSize, uint minSize, uint maxSize, ScreenGrabType type, bool tetherCamera, bool lockCamera, PaintingStyle forceStyle, bool bForMemory) { grab = null; return false; }
        }

        // ---- photorawscore ----
        // The callers that take a definition (the camera's rating, KeyObjectCount) multiply the result they get. They get a copy.
        public class WpRawHook
        {
            public SubjectScoringFunctionResult ScoreHook(SubjectDefinition definition)
            {
                SubjectScoringFunctionResult r = ScoreOrig(definition);
                if (r == null || r.Score == 0f || !WpAct("photorawscore", kWpRaw)) return r;
                return new SubjectScoringFunctionResult(r.Score, r.KeyObjects as List<ScreenGrabEntity>);
            }
            public SubjectScoringFunctionResult ScoreOrig(SubjectDefinition definition) { return null; }
        }

        // ---- phototellnow ----
        static int WpDone(Photography p)
        {
            int n = 0;
            foreach (FieldInfo f in sWpDone) if ((bool)f.GetValue(p)) n++;
            return n;
        }

        public class WpTellHook
        {
            public void PhotoHook(Sim actor, ICamera camera, ScreenGrab grab, SubjectDefinition definition, SubjectScoringFunctionResult result, bool badPhoto, out int value, out bool newSubject, out bool firstShotTodayOfSubject)
            {
                Photography p = (Photography)(object)this;
                if (p.OppShutternutCompleted) { }  // the getter counts the collections, which EA's ++ below needs (from "not counted" it would go to 0)
                int before = WpDone(p);
                PhotoOrig(actor, camera, grab, definition, result, badPhoto, out value, out newSubject, out firstShotTodayOfSubject);
                if (WpDone(p) > before && WpAct("phototellnow", kWpTell)) p.TestForNewLifetimeOpp();
            }
            public void PhotoOrig(Sim actor, ICamera camera, ScreenGrab grab, SubjectDefinition definition, SubjectScoringFunctionResult result, bool badPhoto, out int value, out bool newSubject, out bool firstShotTodayOfSubject) { value = 0; newSubject = false; firstShotTodayOfSubject = false; }
        }

        // ---- photoand ----
        // Pure: keeps in kept what is also in more; null = no list yet. Order of the arguments does not matter for what is left.
        internal static List<T> WpBoth<T>(List<T> kept, List<T> more)
        {
            if (kept == null) return new List<T>(more);
            List<T> r = new List<T>();
            foreach (T x in more) if (kept.Contains(x)) r.Add(x);
            return r;
        }

        static SubjectScoringFunctionResult WpAnd(SubjectDefinition d, SubjectScoringHelper h)
        {
            float score = 1f;
            List<ScreenGrabEntity> both = null;
            foreach (string arg in new string[] { d.Arg0, d.Arg1, d.Arg2, d.Arg3 })
            {
                if (string.IsNullOrEmpty(arg)) continue;
                SubjectScoringFunctionResult r = h.Score(arg);
                if (r.Score == 0f) return null;
                score += r.Score;
                List<ScreenGrabEntity> l = new List<ScreenGrabEntity>(r.KeyObjects);
                if (l.Count > 0) both = WpBoth(both, l);  // a part without objects ("in France") is only a condition
            }
            return both == null || both.Count == 0 ? null : new SubjectScoringFunctionResult(score, both);
        }

        public class WpAndHook
        {
            public static SubjectScoringFunctionResult AndHook(SubjectDefinition definition, SubjectScoringHelper helper)
            {
                SubjectScoringFunctionResult r = AndOrig(definition, helper);
                if (r.Score > 0f) return r;  // what EA accepts stays exactly as it is
                SubjectScoringFunctionResult both = WpAnd(definition, helper);
                return both != null && WpAct("photoand", kWpAnd) ? both : r;
            }
            public static SubjectScoringFunctionResult AndOrig(SubjectDefinition definition, SubjectScoringHelper helper) { return null; }
        }

        // ---- photofastscore ----
        delegate SubjectScoringFunctionResult WpScorer(SubjectDefinition d, SubjectScoringHelper h);

        // One subject row: its method as a delegate and, for the two methods that only search a text in a name, the answer per name.
        sealed class WpRow
        {
            public WpScorer Call;
            public int Kind;                // 0 EA's method, 1 AnyOfTheseObjects (class name), 2 ObjectInstanceName
            public byte[] Hit = new byte[0];  // per name number: 0 not asked yet, 1 yes, 2 no
        }

        sealed class WpSame : IEqualityComparer<SubjectDefinition>
        {
            public bool Equals(SubjectDefinition a, SubjectDefinition b) { return (object)a == (object)b; }
            public int GetHashCode(SubjectDefinition d) { return RuntimeHelpers.GetHashCode(d); }
        }

        static readonly Dictionary<SubjectDefinition, WpRow> sWpRows = new Dictionary<SubjectDefinition, WpRow>(new WpSame());
        static readonly Dictionary<string, int> sWpNames = new Dictionary<string, int>();  // every class and object name seen, numbered
        static SubjectScoringHelper sWpLast;  // the picture being rated, with the numbers of its objects' names
        static int[] sWpLastTypes, sWpLastNames;

        static WpRow WpRowOf(SubjectDefinition d)
        {
            WpRow row;
            if (sWpRows.TryGetValue(d, out row)) return row;
            row = new WpRow();
            row.Call = (WpScorer)Delegate.CreateDelegate(typeof(WpScorer), d.Scorer);
            if (d.Scorer.DeclaringType == typeof(SubjectScoringFunctions)) row.Kind = d.Scorer.Name == "AnyOfTheseObjects" ? 1 : d.Scorer.Name == "ObjectInstanceName" ? 2 : 0;
            sWpRows[d] = row;
            return row;
        }

        static int[] WpNumbers(SubjectScoringHelper h, bool types)
        {
            if (sWpLast != h) { sWpLast = h; sWpLastTypes = null; sWpLastNames = null; }
            int[] n = types ? sWpLastTypes : sWpLastNames;
            List<ScreenGrabEntity> l = h.Entities;
            if (n != null && n.Length == l.Count) return n;
            n = new int[l.Count];
            for (int i = 0; i < n.Length; i++)
            {
                string s = types ? l[i].GetTypeName() : l[i].GetInstanceName();
                int id = -1;
                if (!string.IsNullOrEmpty(s) && !sWpNames.TryGetValue(s, out id)) { id = sWpNames.Count; sWpNames[s] = id; }
                n[i] = id;
            }
            if (types) sWpLastTypes = n; else sWpLastNames = n;
            return n;
        }

        // Same objects in the same order with the same scores as EA's two methods.
        static SubjectScoringFunctionResult WpByName(WpRow row, SubjectDefinition d, SubjectScoringHelper h)
        {
            SubjectScoringFunctionResult r = new SubjectScoringFunctionResult();
            bool types = row.Kind == 1;
            if (!types && string.IsNullOrEmpty(d.Arg0)) return r;
            List<ScreenGrabEntity> l = h.Entities;
            int[] ids = WpNumbers(h, types);
            for (int i = 0; i < ids.Length; i++)
            {
                int id = ids[i];
                if (id < 0) continue;  // EA: no name, no match
                if (id >= row.Hit.Length) { byte[] more = new byte[sWpNames.Count + 32]; Array.Copy(row.Hit, more, row.Hit.Length); row.Hit = more; }
                byte hit = row.Hit[id];
                if (hit == 0) row.Hit[id] = hit = StringUtil.ContainsAny(types ? l[i].GetTypeName() : l[i].GetInstanceName(), d.Arg0, d.Arg1, d.Arg2, d.Arg3) ? (byte)1 : (byte)2;
                if (hit != 1) continue;
                ScreenGrabEntity e = l[i];
                if (!types) { r.AddKeyObject(e); continue; }
                float f = 1f;
                RabbitHole hole = e.GetObject() as RabbitHole;
                if (hole != null) f = (hole.GetDotProductToObject(h.Photographer) + 1.01f) / 4f;
                r.AddKeyObject(e, e.mCoverage * f);
            }
            return r;
        }

        public class WpFastHook
        {
            public SubjectScoringFunctionResult ScoreHook(SubjectDefinition definition, SubjectScoringHelper helper)
            {
                SubjectDefinition me = (SubjectDefinition)(object)this;
                if (me.Scorer == null || !WpAct("photofastscore", kWpFast)) return ScoreOrig(definition, helper);
                try
                {
                    WpRow row = WpRowOf(me);
                    SubjectScoringFunctionResult r = row.Kind != 0 && me == (object)definition ? WpByName(row, definition, helper) : row.Call(definition, helper);
                    r.Score *= me.Collection.Score;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { return new SubjectScoringFunctionResult(); }  // as EA does
            }
            public SubjectScoringFunctionResult ScoreOrig(SubjectDefinition definition, SubjectScoringHelper helper) { return null; }
        }
    }
}
