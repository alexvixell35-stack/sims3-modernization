using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI;

namespace Ts3Agent
{
    // Safety net of repro.ts: a modal window that a repro left open is closed by EA's own cancel path (what Escape does). Only repro.ts
    // calls it, after the repro's last step and its cleanup, so no window that a running repro needs is closed. Never answers OK or Yes:
    // a window without a cancel, or whose cancel is its OK button, stays open and is reported.
    public static partial class Handlers
    {
        static void RegisterDialogGuard() { Dispatcher.Register("dialog_guard", DialogGuard); }

        // The ModalDialog behind a modal window, found through the window's own event handlers (UIManager.mEventRegistry). Not through
        // DialogButtons: that list missed the Cancel of "Set Playlist" (r22-new6m, 2026-12-23). null: the window is no ModalDialog.
        static ModalDialog DgOwner(WindowBase modal)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            IDictionary registry = typeof(UIManager).GetField("mEventRegistry", all).GetValue(null) as IDictionary;
            if (registry == null) return null;
            FieldInfo handlers = typeof(UIManager).Assembly.GetType("Sims3.UI.UIEventHandlerGlueBase").GetField("mEventHandlers", all);
            foreach (object data in registry.Values)
            {
                IDictionary calls = data == null ? null : data.GetType().GetField("EventTypesAndCallbacks").GetValue(data) as IDictionary;
                if (calls == null) continue;
                foreach (object glue in calls.Values)
                    foreach (Delegate d in (List<Delegate>)handlers.GetValue(glue))
                    {
                        ModalDialog m = d == null ? null : d.Target as ModalDialog;
                        if (m != null && m.ModalDialogWindow != null && m.ModalDialogWindow == modal) return m;
                    }
            }
            return null;
        }

        // close:false only looks. One window per call; repro.ts calls again until open is false.
        static object DialogGuard(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            WindowBase modal = UIManager.GetModalWindow();
            r["open"] = modal != null;
            if (modal == null) return r;
            ModalDialog m = DgOwner(modal);
            string name = m != null ? m.GetType().FullName : modal.GetType().FullName;
            r["class"] = name;
            string why = m == null ? "no ModalDialog" : m.CancelID == uint.MaxValue ? "no cancel" : m.CancelID == m.OkayID ? "its cancel is its OK" : null;
            r["cancel"] = why ?? "yes";
            if (!a.Bool("close", false)) return r;
            DiagLine("window left open: " + name + (why == null ? "" : " (not closed: " + why + ")"));
            // The cancel may open the next window: keep it off the poll task.
            if (why == null) RunAsync("dialog_guard cancel " + name, delegate { m.OnTriggerCancel(); });
            r["closing"] = why == null;
            return r;
        }
    }
}
