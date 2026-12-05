/**
 * @name Handle opened and never closed
 * @description A kernel handle (file, event, mapping, thread, snapshot, find handle) is opened into a local that is not
 *              closed in the same function and does not escape (returned, stored in a global or a struct, passed on).
 *              Over a long session repeated leaks exhaust the handle table. docs/942 §6.
 * @kind problem
 * @problem.severity warning
 * @id s3m/nataudit/handle-leak
 */
import cpp
import semmle.code.cpp.dataflow.new.DataFlow

predicate opener(FunctionCall c) {
  c.getTarget().getName().regexpMatch("CreateFile[AW]?|CreateEvent[AW]?|CreateEventEx[AW]?|CreateFileMapping[AW]?|OpenThread|OpenProcess|CreateThread|_beginthreadex|CreateToolhelp32Snapshot|FindFirstFile[AW]?|FindFirstFileEx[AW]?|CreateWaitableTimer[AW]?|CreateMutex[AW]?|CreateSemaphore[AW]?|OpenEvent[AW]?|OpenFileMapping[AW]?|DuplicateHandle|MapViewOfFile|MapViewOfFileEx")
}

predicate consumed(Expr e) {
  exists(FunctionCall c | c.getAnArgument() = e and
    (c.getTarget().getName().regexpMatch("CloseHandle|FindClose|UnmapViewOfFile|CloseThreadpoolWait") or c.getTarget().hasDefinition()))  // closed, or handed to our own code
  or exists(ReturnStmt r | r.getExpr() = e)
  or exists(Assignment a | a.getRValue() = e and not a.getLValue().(VariableAccess).getTarget() instanceof LocalVariable)
  or exists(Initializer i | i.getExpr() = e and not i.getDeclaration() instanceof LocalVariable)
  or exists(AggregateLiteral a | a.getAChild() = e)
}

from FunctionCall open
where
  opener(open) and
  not consumed(open) and
  not exists(DataFlow::Node sink |
    DataFlow::localFlow(DataFlow::exprNode(open), sink) and sink.asExpr() != open and consumed(sink.asExpr())
  ) and
  not open.getFile().getBaseName().matches("%test%")
select open, "Handle from " + open.getTarget().getName() + " is never closed or handed on in " + open.getEnclosingFunction().getName() + "."
