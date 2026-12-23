using System;
using System.Reflection;
using System.Text;
using ScriptCore;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // savestackdump (docs/1016 §9, off by default, a tool): the stacks a save writes go into the log, frame by frame, with the
    // position the save has and the one SaveStackMapCore.cs expects. Types only, no values; the stack is never changed.
    // The caller is the GetTaskContext hook of the writer, with every context read with methodsOnly = false during a save.
    public static partial class Fixes
    {
        const int kSdStacks = 300;  // per session
        static int sSdStacks;

        static void SaveStackDump(ulong id, ref TaskContext c)
        {
            if (sSdStacks >= kSdStacks || !ShortcutOn("savestackdump")) return;
            TaskFrame[] fs = c.mFrames;
            if (fs == null || fs.Length == 0) return;
            sSdStacks++;
            try
            {
                SaveStackMap.Frame[] f = new SaveStackMap.Frame[fs.Length];
                string[] names = new string[fs.Length];
                for (int i = 0; i < fs.Length; i++) f[i] = SdFrame(ref fs[i], out names[i]);
                for (int i = 0; i < fs.Length; i++) DiagLine(SaveStackMap.DumpFrame(f, i, names[i], SdRaw(ref fs[i])));
                DiagLine("savestackdump: stack " + sSdStacks + " task=" + id.ToString("x") + " frames=" + fs.Length + ", session: fits=" + SaveStackMap.DumpFits
                    + " off=" + SaveStackMap.DumpOff + " unknown=" + SaveStackMap.DumpUnknown);
            }
            catch (Exception e) { DiagLine("savestackdump: stack " + sSdStacks + " " + e.GetType().Name + " " + e.Message); }
        }

        static SaveStackMap.Frame SdFrame(ref TaskFrame t, out string name)
        {
            SaveStackMap.Frame f = new SaveStackMap.Frame();
            f.Depth = t.mSPOffset;
            f.Ret = t.mRetValOffset;
            f.Args = t.mArgsOffset;
            name = null;
            MethodBase m = null;
            try { m = MethodBase.GetMethodFromHandle(t.mMethodHandle); }
            catch (Exception) { }  // a method of a generic class: logged as unknown
            if (m == null) return f;
            ParameterInfo[] ps = m.GetParameters();
            f.Params = ps.Length;
            f.HasThis = !m.IsStatic;
            f.ArgArea = SaveStackMap.ArgArea(ps);
            StringBuilder b = new StringBuilder(m.DeclaringType == null ? "" : m.DeclaringType.FullName).Append("::").Append(m.Name).Append('(');
            for (int i = 0; i < ps.Length; i++) b.Append(i == 0 ? "" : ",").Append(ps[i].ParameterType.Name);
            name = b.Append(')').ToString();
            return f;
        }

        static string SdRaw(ref TaskFrame t)
        {
            StringBuilder b = new StringBuilder("ip=").Append(t.mIPOffset).Append(" vts=").Append(t.mVTSPOffset).Append(" sum=").Append(t.mMethodChecksum.ToString("x"));
            b.Append(" this=").Append(SdType(t.mThisObj)).Append(" stack=[");
            for (int i = 0; t.mEvalStack != null && i < t.mEvalStack.Length; i++) b.Append(i == 0 ? "" : ",").Append(SdType(t.mEvalStack[i]));
            b.Append("] fields=[");
            for (int i = 0; t.mFields != null && i < t.mFields.Length; i++) b.Append(i == 0 ? "" : ",").Append(Type.GetTypeFromHandle(t.mFields[i].mTypeHandle).Name);
            return b.Append(']').ToString();
        }

        // savestackmap's line per stack (SaveStackHooks.cs SmStackLine): whose task it is. The task id is the Sim's object id (the
        // dump's task= is matched with sims_activity ids that way); else the outermost frame's this, when it is a Sim. scope:
        // household = IsPlayerSim (selected, selectable, active household, or a Sim whose state cannot be read), other, or
        // unknown = no Sim found. Reporting only: unknown counts as household for every rule.
        static string SmWho(ulong id, TaskFrame[] fs, out string scope)
        {
            Sim sim = null;
            try { sim = GameObject.GetObject(new ObjectGuid(id)) as Sim; }
            catch (Exception) { }
            if (sim == null && fs != null && fs.Length > 0) sim = fs[0].mThisObj as Sim;
            if (sim == null) { scope = "unknown"; return "?"; }
            scope = IsPlayerSim(sim) ? "household" : "other";
            string n = null;
            try { if (!sim.HasBeenDestroyed && sim.SimDescription != null) n = sim.SimDescription.FullName; }
            catch (Exception) { }
            return n ?? "?";
        }

        static string SdType(object o)
        {
            if (o is TaskFieldReference) { TaskFieldReference r = (TaskFieldReference)o; return "ref " + r.mFrameIndex + ":" + r.mFieldIndex; }
            return o == null ? "null" : o.GetType().Name;
        }
    }
}
