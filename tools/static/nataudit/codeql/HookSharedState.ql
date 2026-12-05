/**
 * @name Plain shared index or pointer written from two entries
 * @description A non-volatile, non-atomic global (or function static) that is a pointer or is used as an array index is
 *              written, without a lock or Interlocked*, in code reached from two different entries where one of them is
 *              our own thread. A lost update there can index past a table or free twice. Writes in functions that test
 *              the thread id (thread-confined by design) are left out; plain counters are left out (a lost count is
 *              harmless). Check which threads really run the entries. docs/942 §4.
 * @kind problem
 * @problem.severity warning
 * @id s3m/nataudit/hook-shared-state
 */
import cpp
import NatCommon

predicate plainShared(Variable v) {
  (v instanceof GlobalVariable or v.(LocalVariable).isStatic() or v instanceof MemberVariable and v.isStatic()) and
  not v.getType().isVolatile() and
  not v.getType().getUnspecifiedType().getName().matches("%atomic%") and
  not v.isConst() and
  not v.getType().(SpecifiedType).isConst() and
  not exists(Attribute a | a = v.getAnAttribute() and a.getName() = "thread") and
  not v.getType().getUnspecifiedType().getName().regexpMatch("SRWLOCK|_RTL_SRWLOCK|CRITICAL_SECTION|_RTL_CRITICAL_SECTION")
}

/** A function that takes a lock: writes inside it are assumed protected. */
predicate locks(Function f) {
  exists(FunctionCall c | c.getEnclosingFunction() = f and
    c.getTarget().getName().regexpMatch("AcquireSRWLock.*|EnterCriticalSection|TryEnterCriticalSection|TryAcquireSRWLock.*|WaitForSingleObject"))
}

/** A function that checks which thread it is on (owner / sim / worker tid): writes behind it are thread-confined. */
predicate tidChecked(Function f) {
  exists(FunctionCall c | c.getEnclosingFunction() = f and c.getTarget().getName() = "GetCurrentThreadId")
  or
  exists(VariableAccess a | a.getEnclosingFunction() = f and a.getTarget().getName().regexpMatch("(?i).*(tid|owner).*") and
    a.getParent*() instanceof ComparisonOperation)
}

/** The variable can corrupt memory when an update is lost: a pointer, or an integer used to index an array. */
predicate dangerous(Variable v) {
  v.getType().getUnspecifiedType() instanceof PointerType
  or
  exists(ArrayExpr a | a.getArrayOffset().getAChild*() = v.getAnAccess())
}

predicate writes(Function f, Variable v, Expr w) {
  w.getEnclosingFunction() = f and
  (w.(Assignment).getLValue() = v.getAnAccess() or w.(CrementOperation).getOperand() = v.getAnAccess()) and
  not locks(f) and
  not tidChecked(f)
}

from Variable v, Function e1, Function e2, Function f1, Function f2, Expr w1
where
  plainShared(v) and
  dangerous(v) and
  writes(f1, v, w1) and
  exists(Expr w2 | writes(f2, v, w2)) and
  reachableFrom(e1, f1) and
  reachableFrom(e2, f2) and
  e1 != e2 and
  (e1 instanceof OurThreadProc or e2 instanceof OurThreadProc) and
  not v.getFile().getBaseName().matches("%test%")
select w1, "Plain write to " + v.getName() + " from entry " + e1.getName() + "; also written from entry " + e2.getName() + "."
