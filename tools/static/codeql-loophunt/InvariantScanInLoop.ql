/**
 * @name Population scan with loop-invariant inputs inside a loop
 * @description A world/lot/household/room query whose receiver and arguments do not change between passes, so every
 *              pass repeats the same O(population) walk.
 * @kind problem
 * @id s3m/invariant-scan-in-loop
 * @problem.severity recommendation
 */
import csharp
import LoopCommon

from Call c, LoopStmt l
where
  l = innermost(c) and
  populationScan(c.getTarget()) and
  forall(Expr a | a = c.getAnArgument() | invariantIn(a, l)) and
  (not exists(c.(QualifiableExpr).getQualifier()) or invariantIn(c.(QualifiableExpr).getQualifier(), l))
select c, "invariant " + c.getTarget().getName() + " re-run every pass of " + l.getAPrimaryQlClass()
