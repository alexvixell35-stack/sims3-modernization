/**
 * @name ts3native.ini value used unclamped
 * @description An ini value (GetPrivateProfileInt / GetPrivateProfileString then a number parse) reaches an array index,
 *              an allocation size, a divisor, a shift count or a wait time without Clamp/min/max or a range check.
 *              docs/942 §5.
 * @kind problem
 * @problem.severity warning
 * @id s3m/nataudit/ini-unclamped
 */
import cpp
import semmle.code.cpp.dataflow.new.TaintTracking
import semmle.code.cpp.controlflow.Guards

module IniConfig implements DataFlow::ConfigSig {
  predicate isSource(DataFlow::Node n) {
    exists(FunctionCall c | c = n.asExpr() |
      c.getTarget().getName().regexpMatch("GetPrivateProfileInt[AW]?|_wtoi|_wtol|wcstol|wcstoul|atoi|strtol|strtoul|_wtof|wcstod")
    )
  }
  predicate isSink(DataFlow::Node n) {
    exists(ArrayExpr a | a.getArrayOffset() = n.asExpr())
    or
    exists(FunctionCall c | c.getAnArgument() = n.asExpr() and
      c.getTarget().getName().regexpMatch("malloc|calloc|realloc|HeapAlloc|VirtualAlloc|Sleep|WaitForSingleObject|memset|memcpy|SleepEx"))
    or
    exists(DivExpr d | d.getRightOperand() = n.asExpr())
    or
    exists(RemExpr d | d.getRightOperand() = n.asExpr())
    or
    exists(LShiftExpr s | s.getRightOperand() = n.asExpr())
    or
    exists(NewArrayExpr na | na.getExtent() = n.asExpr())
  }
  predicate isBarrier(DataFlow::Node n) {
    exists(FunctionCall c | c = n.asExpr() and c.getTarget().getName().regexpMatch("(?i).*clamp.*|min|max|__min|__max|std::.*"))
    or
    exists(GuardCondition g, Variable v, RelationalOperation r |
      r = g and r.getAnOperand() = v.getAnAccess() and n.asExpr() = v.getAnAccess() and g.controls(n.asExpr().getBasicBlock(), _))
    or
    exists(ConditionalExpr ce | ce.getCondition() instanceof RelationalOperation and n.asExpr() = ce)
    or
    n.asExpr() instanceof BitwiseAndExpr
  }
}
module IniFlow = TaintTracking::Global<IniConfig>;

from IniFlow::PathNode src, IniFlow::PathNode sink
where IniFlow::flowPath(src, sink) and not sink.getNode().getLocation().getFile().getBaseName().matches("%test%")
select sink.getNode(), "Ini value from $@ used here without a clamp.", src.getNode(), src.getNode().toString()
