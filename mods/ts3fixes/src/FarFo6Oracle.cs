using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/385 §9 (far-stack step 3, docs/410 §7 item 3): FO-6 as a check-only oracle for the clouding page-in catch-up.
    // Switch fo6oracle (kFarFo6Oracle), debug, default OFF; on per test job (fixesOn). Thanks to Dalexlol: the models are his
    // FO-6 (FarObjClasses.cs, public PR #977) and the row readers his FO-7 (FarApply.FaModelRow).
    // Fo6Pre runs in CxRun after its household / unknown-scope exits (a household lot or no active household is never read),
    // before the replay: each object timer whose callback class has an FO-6 closed form (PreparedFood, ServingContainer,
    // TrashPile; LitterPile and every other class are left out) gives a model row through FaModelRow, advanced to the page-in
    // clock (Fo6OracleCore.Far). Fo6Post runs in CxEnd after the replay: it reads the state EA's objects hold now and logs
    // one `fo6-oracle:` diff line per object that differs plus one summary per lot. It only reads: no alarm, field or object
    // is written, and an object held by a player Sim is skipped as a household object.
    public static partial class Fixes
    {
        static bool Fo6On() { return ShortcutOn("fo6oracle"); }   // tuning default kFarFo6Oracle (off), fixesOn turns it on per job

        static void Fo6Pre(CxJob j, AlarmManager mgr, long now)
        {
            if (!Fo6On()) return;
            List<object[]> rows = new List<object[]>();
            int refused = 0;
            try
            {
                if (sFaAncient == null) sFaAncient = typeof(TrashPile).GetField("kMinutesToAncient", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                IDictionary timers = sCxTimers.GetValue(mgr) as IDictionary;
                if (timers == null) return;
                Dictionary<GameObject, bool> seen = new Dictionary<GameObject, bool>();
                foreach (DictionaryEntry e in timers)
                {
                    IList ts = e.Value as IList;
                    if (ts == null || ts.Count == 0) continue;
                    object t = ts[0];
                    if ((bool)sCxCleared.GetValue(t, null)) continue;
                    GameObject owner = sCxOwner.GetValue(t) as GameObject;
                    if (owner == null || owner is Sim || owner.Proxy == null || seen.ContainsKey(owner)) continue;
                    Delegate cb = sCxCb.GetValue(t) as Delegate;
                    if (cb == null || cb.Method == null || cb.Method.DeclaringType == null) continue;
                    int c = FarObjClasses.ClassOf(cb.Method.DeclaringType.Name);
                    if (!Fo6OracleCore.Checks(c)) continue;
                    seen[owner] = true;
                    if (GcHeldByPlayer(owner)) { refused++; continue; }
                    int tune;
                    object row = FaModelRow(c, cb.Method.Name, owner, ((DateAndTime)sCxTicks.GetValue(t)).Ticks, out tune);
                    int far = row == null ? -1 : Fo6OracleCore.Far(c, row, tune, now);
                    if (far < 0) { refused++; continue; }
                    rows.Add(new object[] { owner, c, far });
                }
            }
            catch (Exception x) { refused++; DiagLine("fo6-oracle: lot=0x" + j.Id.ToString("X16") + " pre threw " + x.GetType().Name + ": " + x.Message); }
            j.Fo6 = rows; j.Fo6Refused = refused;
        }

        // EA's state now, in the model's units; -1 = unreadable
        static int Fo6Ours(int c, GameObject g)
        {
            if (g == null || g.HasBeenDestroyed) return -1;
            if (c == FarObjClasses.CFood)
            {
                PreparedFood p = g as PreparedFood;
                string q = p == null || p.CookingProcess == null ? "" : p.CookingProcess.Quality.ToString();
                return q == "Bad" ? 1 : q == "Foul" ? 2 : q == "Putrid" ? 3 : q == "Horrifying" ? 4 : 0;
            }
            if (c == FarObjClasses.CDish) { ServingContainer s = g as ServingContainer; return s == null ? -1 : s.CookingProcess != null && s.CookingProcess.IsDirty ? 1 : 0; }
            TrashPile tp = g as TrashPile;
            return tp == null ? -1 : (int)tp.TrashPileAge;
        }

        static void Fo6Post(CxJob j)
        {
            if (j.Fo6 == null) return;
            int equal = 0, differ = 0, refused = j.Fo6Refused;
            foreach (object[] r in j.Fo6)
            {
                GameObject g = (GameObject)r[0];
                int c = (int)r[1], far = (int)r[2], ours;
                try { ours = Fo6Ours(c, g); } catch (Exception) { ours = -1; }
                if (ours < 0) { refused++; continue; }   // destroyed by the catch-up (spoiled food thrown out) or unreadable
                string line = Fo6OracleCore.Line(j.Id, c, g.ObjectId.Value, ours, far);
                if (line == null) { equal++; continue; }
                differ++;
                DiagLine(line);
            }
            DiagLine(Fo6OracleCore.Sum(j.Id, j.Fo6.Count, equal, differ, refused));
            j.Fo6 = null;
        }
    }
}
