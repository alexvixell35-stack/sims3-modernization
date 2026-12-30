using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using A = Ts3Fixes.FarSceneActCore;

namespace Ts3Fixes
{
    // farsceneact (F7 base activity table) and farscenepacks (F8 pack scenes) of the far-Sim liveness design (2026-12-18); default on,
    // both need farscene (F2), farscenepacks needs farsceneact. Rules and the table: FarSceneActCore.cs (selftest
    // tools/selftest/farsceneact). [not compiled] NOT RUN.
    // F2 builds a far Sim hidden at a footpath spot and asks FsaPlace (one hook line in ScnTry) before its own placement:
    //   1. rows in turn (a different first row each scene): on for the switches and the pack, not off for the session, an object
    //      target, types resolved, the Sim's age and the hour fit, a household for picnic (PR #3 Read 5 round 3: one-line insurance);
    //   2. an object of the row's class on the viewed lot; the Sim is moved, still at opacity 0, to an EA placement spot 2-6 m from it
    //      with F2's own rules (FarSceneCore.SpotOk: on the lot, not the household's home, 3 m clear of household-scope Sims; go-live
    //      rule 2 reason scene);
    //   3. the row's EA interaction is pushed on that object at autonomy priority (EA's own test may refuse it) only when FsaMayPush
    //      allows it (go-live rule 3); otherwise, or when EA refuses, EA chooses as in F2 and F2's fade test applies. Every row is
    //      pushed autonomous except the dance floor (EA's tuning refuses an autonomous Dance; PR #3 comment 7839353615): it asks
    //      first for a community lot open now (FsaLotOpen), the floor in the world and not charred, and music in the floor's room
    //      (FsaMusic), the checks a non-autonomous push may skip (FarSceneActCore.WhyObj);
    //   4. a pushed row Sim fades on the row's own test (FsaLooksRight, one hook line in ScnLooksRight): F2's outfit part, the row's
    //      interaction, posture (and its container), the interaction's target, object state, or the watched performer still
    //      performing and not household scope (PR #3 Read 5 round 4), not routing. No row fade in F2's 10 real s = F2 gives up, and the row counts a fail.
    // The snowman row asks for deep snow (Seasons on, snow level Deep; round 4) before anything else; it stays a terrain stub.
    // No row on the lot = F2's placement beside any object. A row that fails 3 times in a session (refused or no fade) is off until
    // the game restarts. Terrain-hit rows (ocean, snorkel, snow, sand, beach towel) and the busker (a Sim target) are in the table
    // but not built: they count stub and never push. Pack rows need farscenepacks and GameUtils.IsInstalled of their pack (the
    // player's game). Both test games have every EP and SP (Rodney 2026-12-18, PR #3 question 4), so no row waits for a pack list.
    // Household, selected, unknown scope: F2 never casts them; FsaPlace, the move and the push ask IsPlayerSim again (a push is a
    // forged interaction, so HouseholdToo is not read). Rows that write to the world (food tray, picnic basket, drinks, leaves,
    // sand jig) only ever run on such NPC scene Sims. Nothing here is saved: the row list lives in memory and is dropped with the
    // world; F2's save flush handles the Sims. Lines "farsceneact: ..." (capped); counter slots 9922-9940 (kFsaSlots,
    // docs/registry.md `fixes-9922`, PR #3 question 1): FarSceneActCore.K slot i.
    // Rodney's three conditions for the non-autonomous dance floor push (PR #3 comment 7861463747; FarSceneActCore.ShapeOk):
    //   1. only the instance's own autonomous flag is false (CreateInstance's autonomous argument, Row.Auto); nothing here writes
    //      the Sim's autonomy setting;
    //   2. EA's normal autonomous priority (InteractionPriorityLevel.Autonomous, the level of every row) and cancellable by the
    //      player (A.kPushCancellable); the made instance is read back before the queue add (autonomy priority, cancellable, not
    //      must-run), a wrong one is never pushed (farsimForgedPush). Nothing re-pushes it: a push needs a new hidden scene Sim
    //      (go-live rule 3) and the row is held for that Sim for 30 real min (FarSceneActCore.Cooling, counter cool);
    //   3. the watch (FsaWatch, once a far-frame second, read only): when the pushed instance leaves the queue (ended, or
    //      cancelled by needs or the player), the line "farsceneact: dance-end ..." says why, whether our code still holds the
    //      Sim (released: not in F2's hide, no row record) and the Sim's next head interaction (autonomous or pushed, the same row
    //      or not, or none within about one Sim hour). Counters FarSceneActCore.D at slots 9989-9997 (kFsaSlots2, docs/registry.md
    //      `fixes-9989`). [not compiled] NOT RUN.
    public static partial class Fixes
    {
        sealed class FsaRec { public Sim S; public int Row; public GameObject O; public bool Shown; }
        static readonly FarSceneActCore sFsa = new FarSceneActCore();
        static readonly List<FsaRec> sFsaL = new List<FsaRec>();
        static Type[][] sFsaObj;
        static InteractionDefinition[] sFsaDef;
        static bool[] sFsaPack;
        static object sFsaWorld;
        static int sFsaLines;
        const int kFsaSlots = 9922, kFsaSlots2 = 9989, kFsaLogCap = 400;
        // a watched non-autonomous push (condition 3): the Sim, its ids, the row, the pushed instance, the phase and its checks
        sealed class FsaEnd { public Sim S; public ulong Id, Lot; public int Row, Phase, Checks; public InteractionInstance Ia; public bool Cancelled, Hidden, Released; public string Why; }
        static readonly List<FsaEnd> sFsaEnd = new List<FsaEnd>();

        static bool FsaOn() { return ShortcutOn("farsceneact") && ScnOn(); }

        // hook (FarScene.cs ScnTry): place the new hidden scene Sim beside a table row object; false = no row here (F2 places it)
        static bool FsaPlace(ScnRec r, Household act)
        {
            if (!FsaOn() || r == null || r.S == null || r.D == null || r.L == null) return false;
            try { return FsaPlaceRow(r, act); }
            catch (ResetException) { throw; }
            catch (Exception) { sFsa.K[A.Errors]++; return false; }
            finally
            {
                if (kFsaSlots >= 0) KMirror(sFsa.K, kFsaSlots, A.kK);
                if (kFsaSlots2 >= 0) KMirror(sFsa.D, kFsaSlots2, A.kD);
                if (sFsa.K[A.Asked] % 10 == 0) FsaLog(sFsa.Line("sum", sFsaL.Count));
            }
        }

        static bool FsaPlaceRow(ScnRec r, Household act)
        {
            sFsa.K[A.Asked]++;
            FsaSweep();
            FsaResolve();
            Sim s = r.S;
            if (IsPlayerSim(s) || IsPlayerDesc(r.D)) return false;   // F2 asked at the pick and the build; never moved here
            GameObject[] all = r.L.GetObjects<GameObject>();
            if (all == null || all.Length == 0) { sFsa.K[A.NoRow]++; return false; }
            int age = FsaAge(r.D.Age), n = A.kRows.Length, start = sFsa.Start();
            float h = SimClock.HoursPassedOfDay;
            bool packs = ShortcutOn("farscenepacks"), hh = r.D.Household != null, snow = FsaDeepSnow(), open = FsaLotOpen(r.L);
            for (int j = 0; j < n; j++)
            {
                int i = (start + j) % n;
                A.Row row = A.kRows[i];
                string why = sFsa.Why(i, true, packs, row.Pack < sFsaPack.Length && sFsaPack[row.Pack], age, h, hh, sFsaObj[i] != null && sFsaDef[i] != null, snow, open);
                if (why != null) { FsaWhy(why); continue; }
                if (sFsa.Cooling(r.D.SimDescriptionId, i, CbNowUs())) { sFsa.D[A.DCool]++; continue; }   // condition 3: no row again on this Sim inside the cool-down
                GameObject o = FsaObjOn(all, sFsaObj[i]);
                if (o == null) continue;
                why = A.WhyObj(i, o.InWorld, o.Charred, (row.Flags & A.WMusic) != 0 ? FsaMusic(all, o) : -1);   // a non-autonomous row checks itself
                if (why != null) { FsaWhy(why); continue; }
                sFsa.RowTried[i]++;
                if (!FsaBeside(s, r.L, act, o)) { sFsa.K[A.NoSpot]++; continue; }
                sFsa.K[A.Placed]++;
                InteractionPriorityLevel lvl = InteractionPriorityLevel.Autonomous;
                if (IsPlayerSim(s) || !FsaMayPush(r, i, lvl)) { FsaLog("placed row=" + row.Name + " push=none", r); return true; }   // EA chooses (F2)
                bool ok = false;
                InteractionInstance ii = null;
                try
                {
                    ii = sFsaDef[i].CreateInstance(o, s, new InteractionPriority(lvl), row.Auto, A.kPushCancellable);   // row.Auto: the instance's own flag only
                    if (ii != null && !A.ShapeOk(row.Auto, ii.GetPriority().Level == InteractionPriorityLevel.Autonomous, ii.CancellableByPlayer, ii.MustRun))
                    { sFsa.K[A.ForgedPush]++; FsaLog("placed row=" + row.Name + " push=none shape", r); return true; }   // conditions 1-2: never pushed, EA chooses (F2)
                    ok = ii != null && s.InteractionQueue != null && s.InteractionQueue.Add(ii);   // runs EA's test: EA may refuse
                }
                catch (ResetException) { throw; }
                catch (Exception) { sFsa.K[A.Errors]++; }
                if (!ok) { sFsa.K[A.Refused]++; FsaFail(i, "refused", r); return true; }   // placed, EA chooses (F2)
                sFsa.K[A.Pushed]++;
                FsaRec a = new FsaRec(); a.S = s; a.Row = i; a.O = o;
                sFsaL.Add(a);
                if (!row.Auto) FsaWatchAdd(r, i, ii);
                FsaLog("placed row=" + row.Name + " push=ok obj=" + o.GetType().Name, r);
                return true;
            }
            sFsa.K[A.NoRow]++;
            return false;
        }

        // go-live rule 3 (docs/355 §4 line 3, §4.2): besides EA's visit, only the table allow-list: the row's own resolved definition
        // on its object, at autonomy priority, on this farscene Sim while it is still hidden, never household scope. A refusal counts
        // farsimForgedPush (must be 0) and nothing is pushed: EA chooses, as in F2.
        static bool FsaMayPush(ScnRec r, int i, InteractionPriorityLevel lvl)
        {
            bool row = i >= 0 && i < A.kRows.Length && A.kRows[i].Target == A.TObject && sFsaDef != null && sFsaDef[i] != null;
            return sFsa.PushOk(row, lvl == InteractionPriorityLevel.Autonomous, r.Phase == FarSceneCore.PHidden && r.D.CreatedSim == r.S, !IsPlayerSim(r.S));
        }

        static void FsaWhy(string why)
        {
            if (why == "packoff") sFsa.K[A.PackOff]++;
            else if (why == "stub") sFsa.K[A.Stub]++;
            else if (why == "nohh") sFsa.K[A.NoHh]++;
            else if (why == "nosnow") sFsa.K[A.NoSnow]++;
            else if (why == "nolot") sFsa.K[A.NoLot]++;
            else if (why == "nomusic") sFsa.K[A.NoMusic]++;
            else if (why == "objstate") sFsa.K[A.ObjState]++;
        }

        // PR #3 Read 5 round 4: the snowman rows need Seasons on and deep snow (EA's tuning availability; a push without it fails
        // silently). The world's snow level stands in for the level at the spot [inferred: a sheltered spot counts as none].
        static bool FsaDeepSnow()
        {
            try { return Sims3.Gameplay.Seasons.SeasonsManager.Enabled && Sims3.Gameplay.Seasons.SeasonsManager.CurrentSnowLevel == Sims3.Gameplay.Seasons.SnowLevel.Deep; }
            catch (ResetException) { throw; }
            catch (Exception) { return false; }
        }

        // WClub rows (the dance floor): a community lot, open now when it has hours (EA's own venue hours, the ones ts3agent venue_hours
        // reads); a lot EA cannot answer for counts closed
        static bool FsaLotOpen(Lot l)
        {
            try
            {
                if (l == null) return false;
                float open = -1f, close = -1f;
                bool has = l.GetHoursOfOperation(ref open, ref close);
                return A.LotOpen(l.IsCommunityLot, has, has && l.IsOpenVenue());
            }
            catch (ResetException) { throw; }
            catch (Exception) { return false; }
        }

        // WMusic rows: music for the floor from the dance objects in its room on the lot (EA pairs them by room, docs/253): 1 = a stereo
        // there is on, 0 = none there, -1 = not known (EA's own test decides) [awaiting test]
        static int FsaMusic(GameObject[] all, GameObject floor)
        {
            bool any = false, on = false;
            int room = floor.RoomId;
            foreach (GameObject o in all)
            {
                if (o == null || o == floor || o.HasBeenDestroyed || o is DanceFloor || !(o is IDanceable) || o.RoomId != room) continue;
                any = true;
                Stereo st = o as Stereo;
                if (st != null && st.TurnedOn) { on = true; break; }
            }
            return A.Music(any, on);
        }

        static int FsaAge(CASAgeGenderFlags g)
        {
            return g == CASAgeGenderFlags.Child ? A.AC : g == CASAgeGenderFlags.Teen ? A.AT : g == CASAgeGenderFlags.YoungAdult ? A.AY
                : g == CASAgeGenderFlags.Adult ? A.AA : g == CASAgeGenderFlags.Elder ? A.AE : 0;
        }

        // an object of the row's classes on the lot, from a moving start
        static GameObject FsaObjOn(GameObject[] all, Type[] ts)
        {
            int n = all.Length, at = (sScnProbe & 0x7FFFFFFF) % n;
            for (int j = 0; j < n; j++)
            {
                GameObject o = all[(at + j) % n];
                if (o == null || o.HasBeenDestroyed || o is Sim) continue;
                foreach (Type t in ts) if (t.IsInstanceOfType(o)) return o;
            }
            return null;
        }

        // F2's placement (ScnMove) aimed at one object: EA's FindGoodLocation about 3 m out, FarSceneCore.SpotOk and Rule2
        static bool FsaBeside(Sim s, Lot lot, Household act, GameObject o)
        {
            if (IsPlayerSim(s)) return false;
            for (int n = 0; n < FarSceneCore.kPlaceTries; n++)
            {
                double a = (sScnProbe++ & 7) * Math.PI / 4;
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(new Vector3(o.Position.x + (float)Math.Cos(a) * 3f, o.Position.y, o.Position.z + (float)Math.Sin(a) * 3f));
                fgl.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(s, fgl, out pos, out fwd)) continue;
                if (!FarSceneCore.SpotOk(LotManager.GetLotAtPoint(pos) == lot, act != null && lot == act.LotHome, ScnCm(pos, o.Position), ScnHhCm(pos))) continue;
                bool inView = VwInView(pos, kUfSimRadiusM);
                if (!FarSceneCore.Rule2(inView, true)) continue;
                if (inView) sScn.K[FarSceneCore.InViewHidden]++;
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.SetPosition(pos);
                s.SetForward(fwd);
                sScn.K[FarSceneCore.Moved]++;
                return true;
            }
            return false;
        }

        // hook (FarScene.cs ScnLooksRight): a pushed row Sim fades on its row's own test; false = not a row Sim (F2's test applies)
        static bool FsaLooksRight(Sim s, out bool looks)
        {
            looks = false;
            if (sFsaL.Count == 0) return false;
            FsaRec a = null;
            foreach (FsaRec x in sFsaL) if (x.S == s) { a = x; break; }
            if (a == null) return false;
            try { looks = FsaFadeOk(a, s); }
            catch (ResetException) { throw; }
            catch (Exception) { sFsa.K[A.Errors]++; }
            if (looks && !a.Shown)
            {
                a.Shown = true;
                sFsa.Show(a.Row);
                FsaLog("farsceneact: shown row=" + A.kRows[a.Row].Name + " ia=" + (s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "-"));
            }
            return true;
        }

        static bool FsaFadeOk(FsaRec a, Sim s)
        {
            A.Row row = A.kRows[a.Row];
            InteractionInstance ii = s.CurrentInteraction;
            string first = A.Part(row.Fade, 0);
            bool ia = ii != null && FsaTypeIs(ii.GetType(), first);
            bool posture = s.Posture != null && FsaTypeIs(s.Posture.GetType(), first);
            bool inRow = false, obj = false, performing = false, performerHh = false;
            if (row.FadeBy == A.FPostureIn) inRow = s.Posture != null && FsaIsRow(a.Row, s.Posture.Container);   // round 4: tree house, bar stool
            else if (row.FadeBy == A.FIaOn) inRow = ii != null && FsaIsRow(a.Row, ii.Target);                    // round 4: spring rider
            else if (row.FadeBy == A.FWatch && ia)                                                               // round 4: busker watcher
            {
                Sim p = ii.Target as Sim;
                performerHh = p == null || IsPlayerSim(p);   // a tip moves money into the performer's household: never a household performer
                performing = p != null && p.CurrentInteraction != null && FsaTypeIs(p.CurrentInteraction.GetType(), A.Part(row.Fade, 1));
            }
            else if ((row.FadeBy == A.FObj || row.FadeBy == A.FObjSim) && a.O != null && !a.O.HasBeenDestroyed) obj = FsaObjBool(a.O, row.Fade, row.FadeBy == A.FObjSim ? s : null);
            return A.LooksRight(ScnOutfitOk(s), A.Match(row.FadeBy, ia, posture, inRow, obj, performing, performerHh), s.IsRouting);   // F2's outfit part (fact 2)
        }

        // an object of row i's classes (the resolved object types)
        static bool FsaIsRow(int i, object o)
        {
            if (o == null || sFsaObj == null || sFsaObj[i] == null) return false;
            foreach (Type t in sFsaObj[i]) if (t.IsInstanceOfType(o)) return true;
            return false;
        }

        // the type, a base type or an interface has one of the names
        static bool FsaTypeIs(Type t, string names)
        {
            for (Type b = t; b != null; b = b.BaseType) if (A.NameIn(names, b.Name)) return true;
            foreach (Type i in t.GetInterfaces()) if (A.NameIn(names, i.Name)) return true;
            return false;
        }

        // a bool method of the row object by name, no argument or the Sim [guess: the parameter type was not read; any type a Sim fits]
        static bool FsaObjBool(GameObject o, string name, Sim s)
        {
            string key = o.GetType().FullName + (s == null ? " " : " Sim ") + name;
            MethodInfo found;
            if (!sFsaBools.TryGetValue(key, out found))   // looked up once per type and name; null = not found
            {
                foreach (MethodInfo m in o.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (m.Name != name || m.ReturnType != typeof(bool)) continue;
                    ParameterInfo[] p = m.GetParameters();
                    if (s == null ? p.Length == 0 : p.Length == 1 && p[0].ParameterType.IsAssignableFrom(typeof(Sim))) { found = m; break; }
                }
                sFsaBools[key] = found;
            }
            return found != null && (bool)found.Invoke(o, s == null ? null : new object[] { s });
        }
        static readonly Dictionary<string, MethodInfo> sFsaBools = new Dictionary<string, MethodInfo>();   // bounded by the row table

        // row Sims that left F2's hidden list: shown = done, else a fail of the row (gave up, lost, turned household scope)
        static void FsaSweep()
        {
            if (sFsaWorld != sFs) { sFsaL.Clear(); sFsaEnd.Clear(); sFsa.CoolClear(); sFsaWorld = sFs; }   // a new world: its Sims went with the old one
            for (int i = sFsaL.Count - 1; i >= 0; i--)
            {
                try
                {
                    FsaRec a = sFsaL[i];
                    bool hidden = false;
                    foreach (ScnRec r in sScnL) if (r.S == a.S) { hidden = r.Phase == FarSceneCore.PHidden; break; }
                    if (hidden) continue;
                    sFsaL.RemoveAt(i);
                    if (!a.Shown) FsaFail(a.Row, "no-fade", null);
                }
                catch (ResetException) { throw; }
                catch (Exception) { sFsa.K[A.Errors]++; if (i < sFsaL.Count) sFsaL.RemoveAt(i); }
            }
        }

        // condition 3: watch a non-autonomous push (read only); a full watch list counts watchmax and the push is not watched
        static void FsaWatchAdd(ScnRec r, int i, InteractionInstance ii)
        {
            sFsa.CoolNote(r.D.SimDescriptionId, i, CbNowUs());
            if (ii == null) return;
            if (sFsaEnd.Count >= A.kWatchMax) { sFsa.D[A.DMax]++; return; }
            FsaEnd e = new FsaEnd(); e.S = r.S; e.Id = r.D.SimDescriptionId; e.Lot = r.L != null ? r.L.LotId : 0UL; e.Row = i; e.Ia = ii; e.Phase = A.WRun;
            sFsaEnd.Add(e);
        }

        // hook (FarScene.cs ScnFrame, once a far-frame second): each watched push one step (FarSceneActCore.Watch). Reads the Sim's
        // queue only; writes nothing to the Sim. Switch off or a new world: the watch is dropped.
        static void FsaWatch()
        {
            if (sFsaEnd.Count == 0) return;
            if (!FsaOn() || sFsaWorld != sFs) { sFsaEnd.Clear(); return; }
            for (int i = sFsaEnd.Count - 1; i >= 0; i--)
            {
                try
                {
                    FsaEnd e = sFsaEnd[i];
                    Sim s = e.S;
                    bool gone = s == null || s.HasBeenDestroyed || s.SimDescription == null || s.SimDescription.CreatedSim != s || IsPlayerSim(s);   // household scope: EA's, not watched
                    InteractionQueue q = gone ? null : s.InteractionQueue;
                    InteractionInstance cur = gone ? null : s.CurrentInteraction;
                    bool inQ = q != null && (cur == e.Ia || q.HasInteraction(e.Ia));
                    if (inQ && e.Ia.Cancelled) e.Cancelled = true;
                    e.Checks++;
                    int st = A.Watch(e.Phase, e.Checks, gone, inQ, cur != null && cur != e.Ia);
                    if (st == A.EWait) continue;
                    if (st == A.EEnd)
                    {
                        e.Cancelled = e.Cancelled || e.Ia.Cancelled;
                        e.Why = e.Cancelled ? "cancelled" : "ended";
                        FsaSweep();
                        bool rec = false;
                        foreach (FsaRec x in sFsaL) if (x.S == s) { rec = true; break; }
                        e.Hidden = ScnHidden(s);
                        e.Released = A.Released(e.Hidden, rec);
                        sFsa.End(e.Cancelled, e.Hidden);
                        e.Phase = A.WAfter; e.Checks = 0;
                        continue;
                    }
                    sFsaEnd.RemoveAt(i);
                    int next = st == A.ENext ? A.Next(cur.Autonomous, cur.InteractionDefinition == sFsaDef[e.Row]) : -1;
                    sFsa.Outcome(st, next);
                    string how = st == A.ENext ? "next=" + cur.GetType().Name + " auto=" + (cur.Autonomous ? 1 : 0) + " same=" + (next == A.NSame ? 1 : 0)
                        : st == A.ENone ? "next=- auto=0 same=0" : st == A.EMax ? "next=watchmax" : "next=gone";
                    FsaLog("farsceneact: dance-end row=" + A.kRows[e.Row].Name + " why=" + (e.Why ?? "running") + " released=" + (e.Released ? 1 : 0) + " " + how
                        + " s=" + e.Checks + " sim=0x" + e.Id.ToString("X16") + " lot=0x" + e.Lot.ToString("X16"));
                }
                catch (ResetException) { throw; }
                catch (Exception) { sFsa.K[A.Errors]++; sFsaEnd.RemoveAt(i); }
            }
            if (kFsaSlots2 >= 0) KMirror(sFsa.D, kFsaSlots2, A.kD);
        }

        static void FsaFail(int i, string why, ScnRec r)
        {
            bool off = sFsa.Fail(i);
            string l = "fail row=" + A.kRows[i].Name + " why=" + why + " n=" + sFsa.RowFail[i] + (off ? " off-for-session" : "");
            if (r != null) FsaLog(l, r); else FsaLog("farsceneact: " + l);
        }

        // once a session: row types and definitions by name (Systems and Objects assemblies), packs installed
        static void FsaResolve()
        {
            if (sFsaDef != null) return;
            int n = A.kRows.Length;
            Type[][] obj = new Type[n][];
            InteractionDefinition[] def = new InteractionDefinition[n];
            Assembly[] asm = { typeof(Sim).Assembly, typeof(Sims3.Gameplay.Objects.Environment.SwingSet).Assembly };
            for (int i = 0; i < n; i++)
            {
                A.Row r = A.kRows[i];
                if (r.Target != A.TObject) continue;   // not built: never resolved, never pushed
                try
                {
                    List<Type> ts = new List<Type>();
                    foreach (string name in r.Obj.Split('|')) { Type t = FsaType(asm, name); if (t != null) ts.Add(t); }
                    if (ts.Count > 0) obj[i] = ts.ToArray();
                    def[i] = FsaDef(asm, r.Def);
                }
                catch (ResetException) { throw; }
                catch (Exception) { sFsa.K[A.Errors]++; }
                if (obj[i] == null || def[i] == null) { sFsa.K[A.Unresolved]++; FsaLog("farsceneact: unresolved row=" + r.Name + " obj=" + (obj[i] != null) + " def=" + (def[i] != null)); }
            }
            bool[] pk = new bool[11];
            pk[0] = true;
            for (int p = 1; p < pk.Length; p++)
                try { pk[p] = GameUtils.IsInstalled((ProductVersion)Enum.Parse(typeof(ProductVersion), "EP" + p)); } catch (Exception) { pk[p] = false; }
            sFsaObj = obj; sFsaPack = pk; sFsaDef = def;
        }

        static Type FsaType(Assembly[] asm, string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (Assembly a in asm) { Type t = a.GetType(name, false); if (t != null) return t; }
            if (name.IndexOf('.') >= 0) return null;
            foreach (Assembly a in asm)   // a bare name [guess: namespace not read]: the top-level class of that name
            {
                Type[] all;
                try { all = a.GetTypes(); } catch (ReflectionTypeLoadException x) { all = x.Types; }
                foreach (Type t in all) if (t != null && !t.IsNested && t.Name == name) return t;
            }
            return null;
        }

        // "Namespace.Class+Nested[:Field]" (Field defaults to Singleton); a nested name not found is tried as a top-level class of the
        // same namespace [guess where the read did not say]
        static InteractionDefinition FsaDef(Assembly[] asm, string spec)
        {
            string field = "Singleton";
            int c = spec.IndexOf(':');
            if (c > 0) { field = spec.Substring(c + 1); spec = spec.Substring(0, c); }
            Type t = FsaType(asm, spec);
            int p = spec.LastIndexOf('+');
            if (t == null && p > 0) { int dot = spec.LastIndexOf('.', p); if (dot > 0) t = FsaType(asm, spec.Substring(0, dot + 1) + spec.Substring(p + 1)); }
            FieldInfo f = t != null ? t.GetField(field, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
            return f != null ? f.GetValue(null) as InteractionDefinition : null;
        }

        // harness (reflect_call Ts3Fixes.Fixes.FarSceneActCheck "<what>", tour farsim-live-act-packs-1218): "expect broken" = farsceneact
        // off, nothing placed; "arm" = base counts; "expect fixed" = since arm a row Sim was shown on its row's test, no forged push and
        // no early show; "expect row <name>" = that row shown since arm; "expect off <name>" = that row never asked since arm (its pack
        // missing or farscenepacks off). A WRONG answer throws, so the repro step fails.
        static long[] sFsaArm, sFsaArmD;
        static int[] sFsaArmShown, sFsaArmTried;
        static long sFsaArmEarly;
        public static string FarSceneActCheck(string what)
        {
            string r;
            long[] k = sFsa.K;
            if (FsaOn()) FsaSweep();
            if (what == "expect broken") r = !FsaOn() && k[A.Placed] == 0 ? "as expected: farsceneact off, no row placed" : "WRONG: farsceneact on=" + FsaOn() + " placed=" + k[A.Placed];
            else if (what == "arm")
            {
                sFsaArm = (long[])k.Clone(); sFsaArmD = (long[])sFsa.D.Clone(); sFsaArmShown = (int[])sFsa.RowShown.Clone(); sFsaArmTried = (int[])sFsa.RowTried.Clone();
                sFsaArmEarly = sScn.K[FarSceneCore.ShownEarly];
                r = "armed: " + FarSceneActStatus();
            }
            else if (what == "cancel dance") r = FsaCancelDance();
            else if (sFsaArm == null) r = "WRONG: unknown check or not armed";
            else
            {
                long forged = k[A.ForgedPush], early = sScn.K[FarSceneCore.ShownEarly] - sFsaArmEarly;
                string tail = " farsimForgedPush " + forged + " sceneShownEarly " + early;
                bool clean = forged == 0 && early == 0;
                int i = what.StartsWith("expect row ") ? A.Find(what.Substring(11)) : what.StartsWith("expect off ") ? A.Find(what.Substring(11)) : -2;
                int rel = what.StartsWith("expect released ") ? A.Find(what.Substring(16)) : -2;
                if (what == "expect fixed") { long shown = k[A.Shown] - sFsaArm[A.Shown]; r = (shown > 0 && clean ? "as expected: " : "WRONG: ") + "rows shown " + shown + tail; }
                else if (rel >= 0 && !A.kRows[rel].Auto)   // condition 3: the pushed dance ended and the Sim chose its next action itself
                {
                    long[] d = sFsa.D;
                    long ended = d[A.DEnded] - sFsaArmD[A.DEnded] + d[A.DCancelled] - sFsaArmD[A.DCancelled], au = d[A.DNextAuto] - sFsaArmD[A.DNextAuto];
                    long same = d[A.DNextSame] - sFsaArmD[A.DNextSame], none = d[A.DNextNone] - sFsaArmD[A.DNextNone];
                    r = (A.ReleasedOk(ended, au, same, none) && clean ? "as expected: " : "WRONG: ") + "row " + A.kRows[rel].Name + " ended " + ended
                        + " cancelled " + (d[A.DCancelled] - sFsaArmD[A.DCancelled]) + " hidden " + (d[A.DHidden] - sFsaArmD[A.DHidden]) + " next auto " + au
                        + " other " + (d[A.DNextOther] - sFsaArmD[A.DNextOther]) + " same " + same + " none " + none + " watching " + sFsaEnd.Count + tail;
                }
                else if (i >= 0 && what.StartsWith("expect row "))
                {
                    int shown = sFsa.RowShown[i] - sFsaArmShown[i];
                    r = (shown > 0 && clean ? "as expected: " : "WRONG: ") + "row " + A.kRows[i].Name + " shown " + shown + " failed " + sFsa.RowFail[i] + " tried " + (sFsa.RowTried[i] - sFsaArmTried[i]) + tail;
                }
                else if (i >= 0) { int tried = sFsa.RowTried[i] - sFsaArmTried[i]; r = (tried == 0 && clean ? "as expected: " : "WRONG: ") + "row " + A.kRows[i].Name + " tried " + tried + tail; }
                else r = "WRONG: unknown check or row";
            }
            DiagLine("farsceneact check: " + r + " (" + what + ")");
            if (r.StartsWith("WRONG")) throw new InvalidOperationException("farsceneact check: " + r);
            return r;
        }

        // harness "cancel dance": cancel each watched running non-autonomous push as EA's own cancel call does, only when the instance
        // says it is cancellable by the player (condition 2); a running push that is not is WRONG. NPC scene Sims only.
        static string FsaCancelDance()
        {
            int run = 0, can = 0, done = 0;
            foreach (FsaEnd e in sFsaEnd)
            {
                Sim s = e.S;
                if (e.Phase != A.WRun || s == null || s.HasBeenDestroyed || IsPlayerSim(s) || s.InteractionQueue == null || !s.InteractionQueue.HasInteraction(e.Ia)) continue;
                run++;
                if (!e.Ia.CancellableByPlayer) continue;
                can++;
                try { s.InteractionQueue.CancelInteraction(e.Ia, false); done++; }
                catch (ResetException) { throw; }
                catch (Exception) { sFsa.K[A.Errors]++; }
            }
            return (can == run ? "" : "WRONG: ") + "dance cancel: running " + run + " cancellable " + can + " cancelled " + done;
        }

        // agent / harness: the counts now
        public static string FarSceneActStatus()
        {
            return sFsa.Line("now", sFsaL.Count) + " on=" + (FsaOn() ? 1 : 0) + " packs=" + (ShortcutOn("farscenepacks") ? 1 : 0);
        }

        static void FsaLog(string what, ScnRec r)
        {
            FsaLog("farsceneact: " + what + " sim=0x" + r.D.SimDescriptionId.ToString("X16") + " lot=0x" + (r.L != null ? r.L.LotId : 0UL).ToString("X16"));
        }
        static void FsaLog(string l) { if (sFsaLines++ < kFsaLogCap) DiagLine(l); }
    }
}
