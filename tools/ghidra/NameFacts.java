// Dumps the instruction facts that tools/ghidra/names/harvest.ts turns into function names. Read-only.
// The output holds instruction operands of the exe: it stays under game-copy/ and is never committed.
// Args: <outFile>. One "F" line per function, then its events in address order (tab separated, hex without 0x):
//   F entry end name source thunkTarget|-     U = default FUN_ name, A = analysis (Function ID, demangler), I = import, D = user defined
//   t at reg                 MOV reg, ECX
//   e at reg disp            MOV ECX, reg (disp "-") or LEA ECX, [reg + disp]
//   s at reg disp imm        MOV dword ptr [reg + disp], imm (imm inside the image)
//   p at imm                 PUSH imm (inside the image)
//   m at reg imm             MOV reg, imm (inside the image)
//   c at target / j at target / i at slot    direct call / jump out of the function / call or jump through a memory slot
//   v at reg disp            call through [reg + disp]
//   r at n                   RET n
// Headless: -process -noanalysis -readOnly -postScript NameFacts.java <outFile>
// @category Sims3
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.lang.Register;
import ghidra.program.model.listing.*;
import ghidra.program.model.scalar.Scalar;
import ghidra.program.model.symbol.SourceType;
import java.io.PrintWriter;

public class NameFacts extends GhidraScript {
    static final long LO = 0x401000L, HI = 0x1236000L; // TS3W.exe 1.67 .text to the end of .data

    static Long imm(Instruction in, int op) {
        Object[] o = in.getOpObjects(op);
        if (o.length != 1) return null;
        long v = o[0] instanceof Scalar s ? s.getUnsignedValue() : o[0] instanceof Address a ? a.getOffset() : -1;
        return v >= LO && v < HI ? v : null;
    }

    // "[reg + disp]" as {reg, disp}, null for any other shape
    static String[] mem(Instruction in, int op) {
        String reg = null;
        long d = 0;
        for (Object o : in.getOpObjects(op)) {
            if (o instanceof Register r) { if (reg != null) return null; reg = r.getName(); }
            else if (o instanceof Scalar s) d = s.getSignedValue();
            else return null;
        }
        return reg == null ? null : new String[] { reg, Long.toHexString(d) };
    }

    @Override
    protected void run() throws Exception {
        Listing l = currentProgram.getListing();
        int n = 0;
        try (PrintWriter w = new PrintWriter(getScriptArgs()[0], "UTF-8")) {
            for (Function f : currentProgram.getFunctionManager().getFunctions(true)) {
                SourceType st = f.getSymbol().getSource();
                Function th = f.isThunk() ? f.getThunkedFunction(true) : null;
                w.printf("F\t%x\t%x\t%s\t%s\t%s%n", f.getEntryPoint().getOffset(), f.getBody().getMaxAddress().getOffset(), f.getName(true),
                    st == SourceType.DEFAULT ? "U" : st == SourceType.IMPORTED ? "I" : st == SourceType.USER_DEFINED ? "D" : "A",
                    th == null ? "-" : th.getName(true));
                n++;
                for (Instruction in : l.getInstructions(f.getBody(), true)) {
                    long at = in.getAddress().getOffset();
                    String m = in.getMnemonicString();
                    int ops = in.getNumOperands();
                    if (m.equals("PUSH")) { Long v = imm(in, 0); if (v != null) w.printf("p\t%x\t%x%n", at, v); }
                    else if (m.equals("RET")) w.printf("r\t%x\t%s%n", at, ops > 0 && in.getScalar(0) != null ? in.getScalar(0).getUnsignedValue() : "0");
                    else if (m.equals("MOV") || m.equals("LEA")) {
                        Register d = in.getRegister(0), s = in.getRegister(1);
                        if (m.equals("LEA")) { String[] a = mem(in, 1); if (d != null && d.getName().equals("ECX") && a != null) w.printf("e\t%x\t%s\t%s%n", at, a[0], a[1]); continue; }
                        if (d != null && s != null) {
                            if (s.getName().equals("ECX")) w.printf("t\t%x\t%s%n", at, d.getName());
                            else if (d.getName().equals("ECX")) w.printf("e\t%x\t%s\t-%n", at, s.getName());
                            continue;
                        }
                        Long v = imm(in, 1);
                        if (v == null || (in.getOperandType(1) & ghidra.program.model.lang.OperandType.DYNAMIC) != 0) continue;
                        // MOV reg, dword ptr [abs] also shows an address object: only a real immediate has a scalar type
                        if (in.getDefaultOperandRepresentation(1).contains("[")) continue;
                        if (d != null) w.printf("m\t%x\t%s\t%x%n", at, d.getName(), v);
                        else { String[] a = mem(in, 0); if (a != null) w.printf("s\t%x\t%s\t%s\t%x%n", at, a[0], a[1], v); }
                    } else if (m.equals("CALL") || m.startsWith("JMP")) {
                        String rep = in.getDefaultOperandRepresentation(0);
                        boolean call = m.equals("CALL");
                        if (rep.contains("[")) {
                            Long v = null;
                            for (Object o : in.getOpObjects(0)) if (o instanceof Address a) v = a.getOffset(); else if (o instanceof Scalar s) v = s.getUnsignedValue();
                            String[] a = mem(in, 0);
                            if (a != null) { if (call) w.printf("v\t%x\t%s\t%s%n", at, a[0], a[1]); }
                            else if (v != null) w.printf("i\t%x\t%x%n", at, v);
                        } else {
                            Address[] fl = in.getFlows();
                            if (fl.length == 1 && (call || !f.getBody().contains(fl[0]))) w.printf("%s\t%x\t%x%n", call ? "c" : "j", at, fl[0].getOffset());
                        }
                    }
                }
            }
        }
        println("NameFacts: " + n + " functions");
    }
}
