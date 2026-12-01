// Decompile IL2CPP methods by name: each script arg is an output file followed by one or more queries,
// matched against the labels ApplyMethodMap created ("Namespace.Class::Method(n)"); a query matches when
// the label contains it, e.g. "MGSButton::Press" or "MenuManager::_ShowMenu(". Creates the function if
// Ghidra hasn't (the import is not auto-analyzed) and writes C pseudocode for every match.
// @category EK2
import ghidra.app.cmd.function.CreateFunctionCmd;
import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.Function;
import ghidra.program.model.symbol.Symbol;
import ghidra.program.model.symbol.SymbolIterator;
import java.io.FileWriter;
import java.io.PrintWriter;
import java.util.ArrayList;
import java.util.List;

public class Decompile extends GhidraScript {
    private static final int MAX_MATCHES = 12;

    @Override
    protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length < 2) { println("usage: Decompile.java <out.c> <query> [query...]"); return; }
        DecompInterface d = new DecompInterface();
        d.openProgram(currentProgram);
        try (PrintWriter out = new PrintWriter(new FileWriter(args[0]))) {
            for (int q = 1; q < args.length; q++) {
                String query = args[q];
                List<Symbol> hits = new ArrayList<>();
                if (query.startsWith("0x")) {
                    // A raw RVA (generic instantiations share labels; read the real pointer at runtime).
                    ghidra.program.model.address.Address a = currentProgram.getImageBase().add(Long.parseLong(query.substring(2), 16));
                    Symbol s = currentProgram.getSymbolTable().getPrimarySymbol(a);
                    if (s == null) s = currentProgram.getSymbolTable().createLabel(a, "rva_" + query.substring(2), ghidra.program.model.symbol.SourceType.USER_DEFINED);
                    hits.add(s);
                }
                SymbolIterator it = currentProgram.getSymbolTable().getAllSymbols(false);
                while (!query.startsWith("0x") && it.hasNext()) {
                    Symbol s = it.next();
                    if (s.getName().contains(query)) hits.add(s);
                }
                out.println("//==== query: " + query + " (" + hits.size() + " matches)");
                int shown = 0;
                for (Symbol s : hits) {
                    if (shown++ >= MAX_MATCHES) { out.println("// ... more matches omitted"); break; }
                    Function f = getFunctionAt(s.getAddress());
                    if (f == null) {
                        new CreateFunctionCmd(s.getAddress()).applyTo(currentProgram, monitor);
                        f = getFunctionAt(s.getAddress());
                    }
                    if (f == null) { out.println("// " + s.getName() + ": could not create function"); continue; }
                    DecompileResults res = d.decompileFunction(f, 120, monitor);
                    out.println("//---- " + s.getName() + " @ " + s.getAddress());
                    out.println(res.decompileCompleted() ? res.getDecompiledFunction().getC() : "// failed: " + res.getErrorMessage());
                }
            }
        } finally {
            d.dispose();
        }
    }
}
