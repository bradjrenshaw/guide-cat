// Label every IL2CPP method in GameAssembly.dll from the mod's method map (GET /methodmap on the dev
// server writes it: "RVA_hex<TAB>Namespace.Class::Method(paramCount)" per line). Labels only (no function
// creation), so it's fast; Decompile.java creates functions on demand, and calls in decompiled bodies then
// show these names.
// @category EK2
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.symbol.SourceType;
import ghidra.program.model.symbol.SymbolTable;
import java.io.BufferedReader;
import java.io.FileReader;

public class ApplyMethodMap extends GhidraScript {
    @Override
    protected void run() throws Exception {
        String path = getScriptArgs().length > 0 ? getScriptArgs()[0] : askFile("Method map", "Apply").getAbsolutePath();
        Address base = currentProgram.getImageBase();
        SymbolTable st = currentProgram.getSymbolTable();
        int n = 0, bad = 0;
        try (BufferedReader r = new BufferedReader(new FileReader(path))) {
            String line;
            while ((line = r.readLine()) != null) {
                int tab = line.indexOf('\t');
                if (tab < 0) continue;
                try {
                    Address a = base.add(Long.parseLong(line.substring(0, tab), 16));
                    st.createLabel(a, sanitize(line.substring(tab + 1)), SourceType.IMPORTED);
                    n++;
                } catch (Exception e) {
                    bad++;
                }
            }
        }
        println("ApplyMethodMap: " + n + " labels, " + bad + " skipped");
    }

    // Ghidra labels can't contain spaces; keep the rest readable.
    private static String sanitize(String s) {
        return s.replace(' ', '_');
    }
}
