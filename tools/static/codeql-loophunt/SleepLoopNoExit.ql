/**
 * @name Sleep/yield loop with no exit, counter or clock
 * @description A while/do/for loop that sleeps or yields each pass, has no break/return/throw/goto, and whose
 *              condition reads nothing the loop writes and no clock: it ends only if another actor changes state.
 *              If that actor is reset or deleted the loop spins forever, one tick at a time. A HasExitReason test in
 *              the condition counts as an exit (ExitReason.Default / SocializingFailed are masks of most reasons).
 * @kind problem
 * @id s3m/sleep-loop-no-exit
 * @problem.severity warning
 */
import csharp
import LoopCommon

predicate sleeps(Callable t) {
  t.getName().regexpMatch("Sleep|Yield|YieldThread|WaitForMs") and
  t.getDeclaringType().getName().regexpMatch("Simulator|Sim|Task|.*Thread.*")
}

from LoopStmt l, Call s
where
  not l instanceof ForeachStmt and
  inLoop(s, l) and
  sleeps(s.getTarget()) and
  not exists(BreakStmt b | b.getParent+() = l and b.getEnclosingCallable() = l.getEnclosingCallable() and
    not exists(Stmt inner | (inner instanceof LoopStmt or inner instanceof SwitchStmt) and b.getParent+() = inner and inner.getParent+() = l)) and
  not exists(ReturnStmt r | r.getParent+() = l and r.getEnclosingCallable() = l.getEnclosingCallable()) and
  not exists(ThrowElement t | t.getParent+() = l and t.getEnclosingCallable() = l.getEnclosingCallable()) and
  not exists(GotoStmt g | g.getParent+() = l) and
  not exists(AssignableAccess a | a.getParent*() = l.getCondition() and writtenIn(a.getTarget(), l)) and
  not exists(Call k | k.getParent*() = l.getCondition() and k.getTarget().getName().regexpMatch("(?i).*(time|clock|elapsed|tick|timeout).*|HasExitReason")) and
  not exists(AssignableAccess a | a.getParent*() = l.getCondition() and a.getTarget().getName().regexpMatch("(?i).*(time|clock|elapsed|tick|timeout|count|tries|retry|attempt).*"))
select l, "loop sleeps via " + s.getTarget().getName() + " and leaves only when another actor changes its condition"
