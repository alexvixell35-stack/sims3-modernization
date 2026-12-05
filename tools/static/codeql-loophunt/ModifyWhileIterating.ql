/**
 * @name Collection changed while a foreach walks it
 * @description Add/Remove/Insert/Clear on the same collection a foreach enumerates (same field of the same object, or
 *              the same local), with no break/return/throw later in the same block: List enumerators throw
 *              InvalidOperationException on the next MoveNext.
 * @kind problem
 * @id s3m/modify-while-iterating
 * @problem.severity warning
 */
import csharp
import LoopCommon

from ForeachStmt f, MethodCall c
where
  inLoop(c, f) and
  sameRef(f.getIterableExpr(), receiver(c)) and
  c.getTarget().getName().regexpMatch("Add|Remove|RemoveAt|Insert|Clear|AddRange|RemoveAll|RemoveRange") and
  not leavesAfter(c, f)
select c, c.getTarget().getName() + " on '" + receiver(c).(AssignableAccess).getTarget().getName() + "' while the foreach walks it"
