#if DEBUG
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Il2CppInterop.Runtime;

namespace GuideCat.DevTools
{
    /// <summary>
    /// Dumps every IL2CPP method's native code address as an RVA into GameAssembly.dll, straight from the
    /// runtime (domain → assemblies → images → classes → methods). The output feeds the Ghidra tooling
    /// (tools/ghidra): it labels functions so decompiled bodies show real callee names, and lets us
    /// decompile any method by "Namespace.Class::Method". Format, one per line:
    /// <c>RVA_hex\tNamespace.Class::Method(paramCount)</c>.
    /// </summary>
    internal static unsafe class MethodMap
    {
        public static string Write(string path)
        {
            IntPtr gameAssembly = IntPtr.Zero;
            foreach (ProcessModule m in Process.GetCurrentProcess().Modules)
                if (string.Equals(m.ModuleName, "GameAssembly.dll", StringComparison.OrdinalIgnoreCase)) { gameAssembly = m.BaseAddress; break; }
            if (gameAssembly == IntPtr.Zero) return "[methodmap] GameAssembly.dll not loaded\n";

            var sb = new StringBuilder();
            int classes = 0, methods = 0;
            IntPtr domain = IL2CPP.il2cpp_domain_get();
            uint asmCount = 0;
            IntPtr* assemblies = (IntPtr*)IL2CPP.il2cpp_domain_get_assemblies(domain, ref asmCount);
            for (uint a = 0; a < asmCount; a++)
            {
                IntPtr image = IL2CPP.il2cpp_assembly_get_image(assemblies[a]);
                uint classCount = IL2CPP.il2cpp_image_get_class_count(image);
                for (uint c = 0; c < classCount; c++)
                {
                    IntPtr klass = IL2CPP.il2cpp_image_get_class(image, c);
                    classes++;
                    string ns = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_namespace(klass));
                    string name = ClassName(klass);
                    string full = string.IsNullOrEmpty(ns) ? name : ns + "." + name;
                    IntPtr iter = IntPtr.Zero;
                    IntPtr method;
                    while ((method = IL2CPP.il2cpp_class_get_methods(klass, ref iter)) != IntPtr.Zero)
                    {
                        IntPtr code = *(IntPtr*)method; // MethodInfo.methodPointer is the first field
                        if (code == IntPtr.Zero) continue; // abstract / generic definitions without code
                        long rva = code.ToInt64() - gameAssembly.ToInt64();
                        if (rva <= 0 || rva > int.MaxValue) continue;
                        string mname = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_method_get_name(method));
                        uint pc = IL2CPP.il2cpp_method_get_param_count(method);
                        sb.Append(rva.ToString("x")).Append('\t').Append(full).Append("::").Append(mname)
                          .Append('(').Append(pc).Append(")\n");
                        methods++;
                    }
                }
            }
            File.WriteAllText(path, sb.ToString());
            return "[methodmap] " + methods + " methods in " + classes + " classes -> " + path + "\n";
        }

        // Nested classes print as Outer/Inner.
        private static string ClassName(IntPtr klass)
        {
            string name = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(klass));
            IntPtr outer = IL2CPP.il2cpp_class_get_declaring_type(klass);
            return outer != IntPtr.Zero ? ClassName(outer) + "/" + name : name;
        }
    }
}
#endif
