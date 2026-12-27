using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Set-up step of the forced repro relglowstale-forced (docs/2134, fix relglowstale in ts3fixes RelGlowStale.cs).
    // Test set-up only: relationships change through EA's Relationship / LTR calls and the panel hears of it through the
    // HUD model's own notification (HudModel.OnRelationshipChanged, what a social fires); the panel list is only read.
    public static partial class Handlers
    {
        static void RegisterReproRelGlowStale() { Dispatcher.Register("repro_relglowstale", ReproRelGlowStale); }

        static Sim sRgsKnown, sRgsNew;

        // repro_relglowstale {op}: op =
        //   setup: a new NPC adult (Sim.MakeRandomSim) next to the selected Sim; the selected Sim gets a relationship with
        //          her (LTR liking 15: acquaintance), the HUD is told, and the Relationships panel is opened
        //          (HudController.SetInfoState(Relationships)). Answer {me, known, panel, visible}.
        //   trigger: in one call (one panel tick), the known Sim's liking goes to 70 (its LTR text changes) and a new
        //          relationship with a second new Sim starts (the row count changes): EA's RelationshipsPanel.OnTick then takes
        //          the rebuild path (Repopulate) with the known Sim in mSimLTRChangedList. Answer {known_ltr, rels}.
        //   state: {panel, visible, changed (mSimLTRChangedList count)}.
        static object ReproRelGlowStale(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            Sim me = PlumbBob.SelectedActor;
            if (me == null) throw new McpException("repro_relglowstale: no selected Sim");
            if (op == "setup")
            {
                sRgsKnown = Sim.MakeRandomSim(me.Position + new Vector3(2f, 0f, 0f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                if (sRgsKnown == null) throw new McpException("repro_relglowstale: the game made no Sim");
                Relationship rel = Relationship.Get(me.SimDescription, sRgsKnown.SimDescription, true);
                if (rel == null || rel.LTR == null) throw new McpException("repro_relglowstale: no relationship");
                rel.LTR.SetLiking(15f);
                RgsNotify();
                HudController.SetInfoState(InfoState.Relationships);
                r["me"] = me.FullName; r["known"] = sRgsKnown.FullName;
                RgsState(r);
                return r;
            }
            if (op == "trigger")
            {
                if (sRgsKnown == null) throw new McpException("repro_relglowstale: setup first");
                // made here: a stranger who is on the lot already has a row, and the row count would stay the same
                sRgsNew = Sim.MakeRandomSim(me.Position + new Vector3(-2f, 0f, 0f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male);
                if (sRgsNew == null) throw new McpException("repro_relglowstale: the game made no Sim");
                Relationship rel = Relationship.Get(me.SimDescription, sRgsKnown.SimDescription, true);
                rel.LTR.SetLiking(70f);
                Relationship fresh = Relationship.Get(me.SimDescription, sRgsNew.SimDescription, true);
                if (fresh != null && fresh.LTR != null) fresh.LTR.SetLiking(15f);
                RgsNotify();
                r["known_ltr"] = rel.LTR.CurrentLTR.ToString();
                r["rels"] = new List<Relationship>(me.SocialComponent.Relationships).Count;
                return r;
            }
            if (op == "state") { RgsState(r); return r; }
            throw new McpException("repro_relglowstale: op setup|trigger|state");
        }

        static void RgsNotify()
        {
            HudModel hud = Sims3.UI.Responder.Instance.HudModel as HudModel;
            if (hud == null) throw new McpException("repro_relglowstale: no HUD model");
            hud.OnRelationshipChanged();
        }

        static void RgsState(Dictionary<string, object> r)
        {
            Type t = typeof(HudController).Assembly.GetType("Sims3.UI.Hud.RelationshipsPanel");
            PropertyInfo inst = t == null ? null : t.GetProperty("Instance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            object panel = inst == null ? null : inst.GetValue(null, null);
            r["panel"] = panel != null;
            WindowBase w = panel as WindowBase;
            r["visible"] = w != null && w.Visible;
            FieldInfo f = t == null ? null : t.GetField("mSimLTRChangedList", BindingFlags.Instance | BindingFlags.NonPublic);
            List<ulong> list = panel != null && f != null ? f.GetValue(panel) as List<ulong> : null;
            r["changed"] = list == null ? -1 : list.Count;
            FieldInfo g = t == null ? null : t.GetField("mRelItemGrid", BindingFlags.Instance | BindingFlags.NonPublic);
            ItemGrid grid = panel != null && g != null ? g.GetValue(panel) as ItemGrid : null;
            PropertyInfo cells = typeof(ItemGrid).GetProperty("InternalGrid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Grid table = grid != null && cells != null ? cells.GetValue(grid, null) as Grid : null;
            bool row = false;
            if (table != null && sRgsKnown != null)
                for (int i = 0; i < table.ColumnCount; i++)
                {
                    WindowBase cell = table.GetCellWindow(i, 0);
                    row |= cell != null && ReferenceEquals(cell.Tag, sRgsKnown.SimDescription);
                }
            r["rows"] = grid == null ? -1 : grid.Count; r["known_row"] = row;
        }
    }
}
