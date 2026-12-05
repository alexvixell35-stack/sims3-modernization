/**
 * @name Linear search or removal on a list inside a loop
 * @description List/array/LINQ Contains, IndexOf, Remove, Find, Any, First, Where ... on a collection the loop does
 *              not build, run on every pass: O(n*m), or O(n^2) when it is the collection the loop walks.
 * @kind problem
 * @id s3m/linear-op-in-loop
 * @problem.severity recommendation
 */
import csharp
import LoopCommon

predicate linearType(Type t) {
  t instanceof ArrayType
  or
  t.(ConstructedGeneric).getUnboundGeneric().getFullyQualifiedName().regexpMatch("System\\.Collections\\.Generic\\.(List|IList|ICollection|IEnumerable|LinkedList|Queue|Stack)`1")
  or
  t.getFullyQualifiedName().regexpMatch("System\\.Collections\\.(ArrayList|IList|IEnumerable|ICollection)")
}

from MethodCall c, LoopStmt l, Expr r, string same
where
  l = innermost(c) and
  r = receiver(c) and
  linearType(r.getType()) and
  c.getTarget().getName().regexpMatch("Contains|IndexOf|LastIndexOf|Remove|Find|FindIndex|FindAll|Exists|RemoveAll|Any|All|First|FirstOrDefault|Last|LastOrDefault|Where|Single|SingleOrDefault|ToList|ToArray|Count|Except|Intersect|Distinct") and
  not (c.getTarget().getName() = "Count" and c.getNumberOfArguments() <= 1) and
  invariantIn(r, l) and
  not leavesAfter(c, l) and   // find-and-remove then break: one pass, not O(n^2)
  (
    if sameRef(l.(ForeachStmt).getIterableExpr(), r)
    then same = "SAME"
    else same = "OTHER"
  )
select c, same + " " + c.getTarget().getName() + " on " + r.getType().getName() + " in " + l.getAPrimaryQlClass()
