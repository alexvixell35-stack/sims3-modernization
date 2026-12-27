using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;

// Stand-ins for the game (its own assembly, so that "ours" means what it means in the game): the task writer asks for a
// context, then for the fields by frame number, and writes the method table last. A save is a list of text lines.
namespace Sims3.SimIFace
{
    public class FastStreamWriter { public readonly List<string> Out = new List<string>(); }
    public interface IPersistWriter
    {
        bool WriteReference(object o);
        void WriteField(object o, Type t);
        bool WriteTypedField(object o);
    }
    public class Route { public bool DoRouteFail = true; public override string ToString() { return "route"; } }
}

namespace ScriptCore
{
    public struct TaskFieldInfo { public int mIndex; public RuntimeTypeHandle mTypeHandle; }
    public struct TaskFieldReference { public int mFrameIndex, mFieldIndex; public override string ToString() { return mFrameIndex + ":" + mFieldIndex; } }
    public struct TaskFrame
    {
        public RuntimeMethodHandle mMethodHandle;
        public uint mMethodChecksum, mIPOffset, mSPOffset, mVTSPOffset, mRetValOffset, mArgsOffset;
        public object mThisObj;
        public TaskFieldInfo[] mFields;
        public object[] mEvalStack;
    }
    public struct TaskContext
    {
        public RuntimeMethodHandle mYieldedMethodHandle;
        public TaskFrame[] mFrames;
        public int mSleepTicks;
        public Delegate mYieldCallback;
        public uint mNativeYieldCall;
    }

    public class FakeTask
    {
        public ulong Id;
        public TaskContext C;
        public object[][] Values;  // real frame -> field -> value; a by-reference field holds the TaskFieldReference it points to
    }

    public static class TaskControl
    {
        public static readonly List<FakeTask> Tasks = new List<FakeTask>();
        public static ulong ThrowContext, ThrowValue;
        public static FakeTask Find(ulong id) { foreach (FakeTask t in Tasks) if (t.Id == id) return t; return null; }
        public static bool GetTaskContext(ulong id, bool methodsOnly, out TaskContext c)
        {
            if (id == ThrowContext) throw new InvalidOperationException("context");
            c = Find(id).C;
            c.mFrames = (TaskFrame[])c.mFrames.Clone();
            return true;
        }
        public static object GetFieldValue(ulong id, TaskFieldReference r)
        {
            if (id == ThrowValue) throw new InvalidOperationException("value");
            return Find(id).Values[r.mFrameIndex][r.mFieldIndex];
        }
        public static bool ResolveFieldReference(ulong id, ref TaskFieldReference r)
        {
            object o = Find(id).Values[r.mFrameIndex][r.mFieldIndex];
            if (!(o is TaskFieldReference)) return false;
            r = (TaskFieldReference)o;
            return true;
        }

        public delegate bool ContextFn(ulong id, bool methodsOnly, out TaskContext c);
        public delegate object ValueFn(ulong id, TaskFieldReference r);
        public delegate bool ResolveFn(ulong id, ref TaskFieldReference r);
        public static ContextFn Context = GetTaskContext;   // the test puts the hooks here: the swap
        public static ValueFn Value = GetFieldValue;
        public static ResolveFn Resolve = ResolveFieldReference;
    }

    public class TaskStateCollection
    {
        public IPersistWriter Got;          // the writer the game's body was called with
        public Action Between;              // runs after the first task
        public bool Throw;
        public delegate void TaskSaveFailedHandler(ulong id, string message);
        public event TaskSaveFailedHandler SaveFailure;
        public List<ulong> Fail = new List<ulong>();  // tasks whose write fails: the game raises SaveFailure for each (message always null)
        public int Listeners { get { return SaveFailure == null ? 0 : SaveFailure.GetInvocationList().Length; } }

        protected void EaWrite(FastStreamWriter w, IPersistWriter pw)
        {
            Got = pw;
            List<RuntimeMethodHandle> table = new List<RuntimeMethodHandle>();
            for (int t = 0; t < TaskControl.Tasks.Count; t++)
            {
                WriteTask(w, pw, TaskControl.Tasks[t].Id, table);
                if (t == 0 && Throw) throw new InvalidOperationException("write");
                if (t == 0 && Between != null) Between();
                if (Fail.Contains(TaskControl.Tasks[t].Id) && SaveFailure != null) SaveFailure(TaskControl.Tasks[t].Id, null);
            }
            foreach (RuntimeMethodHandle h in table)
            {
                MethodBase m;
                try { m = MethodBase.GetMethodFromHandle(h); }
                catch (ArgumentException) { w.Out.Add("generic"); continue; }  // a method of a generic class
                pw.WriteReference(m);
            }
        }

        static void WriteTask(FastStreamWriter w, IPersistWriter pw, ulong id, List<RuntimeMethodHandle> table)
        {
            TaskContext c;
            if (!TaskControl.Context(id, false, out c)) { w.Out.Add("no context"); return; }
            w.Out.Add("task " + id + " sleep " + c.mSleepTicks);
            pw.WriteReference(c.mYieldCallback);
            pw.WriteReference(c.mYieldedMethodHandle.Value == IntPtr.Zero ? null : MethodBase.GetMethodFromHandle(c.mYieldedMethodHandle));
            for (int i = 0; i < c.mFrames.Length; i++)
            {
                TaskFrame f = c.mFrames[i];
                if (!table.Contains(f.mMethodHandle)) table.Add(f.mMethodHandle);
                w.Out.Add("frame m" + table.IndexOf(f.mMethodHandle) + " sum " + f.mMethodChecksum + " ip " + f.mIPOffset + " sp " + f.mSPOffset
                    + " vt " + f.mVTSPOffset + " ret " + f.mRetValOffset + " args " + f.mArgsOffset);
                pw.WriteTypedField(f.mThisObj);
                TaskFieldReference r = new TaskFieldReference();
                r.mFrameIndex = i;
                for (int k = 0; k < f.mFields.Length; k++)
                {
                    r.mFieldIndex = k;
                    if (!Type.GetTypeFromHandle(f.mFields[k].mTypeHandle).IsByRef) { pw.WriteTypedField(TaskControl.Value(id, r)); continue; }
                    TaskFieldReference to = r;
                    if (!TaskControl.Resolve(id, ref to)) { w.Out.Add("failed"); return; }
                    pw.WriteTypedField(to);
                }
                foreach (object o in f.mEvalStack) pw.WriteTypedField(o);
            }
        }
    }
}

// The game's classes whose methods stand on the stacks.
namespace Game
{
    public class Thing { public override string ToString() { return "thing"; } }
    public class Gen<T> { public void Run() { } }
    public class Sim
    {
        public override string ToString() { return "sim"; }
        public void Loop(int n) { }                          // the outer frame
        public bool Walk(Route r, object who) { return true; }  // the hooked methods
        public bool Wait(object who) { return true; }
        public bool Go(object who) { return true; }
        public void Sleep(ref int ticks, object what) { }    // the inner frame; selftest-pure-ok: a stub method named Sleep, no clock
        public void Called(object o) { }
    }
}
