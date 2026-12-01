#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GuideCat.Dev
{
    /// <summary>Values that persist across evals (the evaluator has no REPL state of its own):
    /// <c>V["hand"] = ...;</c> in one eval, <c>V["hand"]</c> in the next.</summary>
    public static class Repl
    {
        public static readonly Dictionary<string, object> V = new Dictionary<string, object>();
    }

    /// <summary>One per eval: resolves the module to the live generation, everything else as usual.</summary>
    internal sealed class EvalLoadContext : System.Runtime.Loader.AssemblyLoadContext
    {
        public EvalLoadContext() : base(isCollectible: false) { }

        protected override Assembly Load(AssemblyName name)
        {
            var module = Modularity.ModuleLoader.CurrentAssembly;
            if (module != null && name.Name == module.GetName().Name) return module;
            return null; // default resolution
        }
    }

    /// <summary>
    /// C# evaluator for the dev driver, over a plain Roslyn <see cref="CSharpCompilation"/> rather than the
    /// scripting API. Two IL2CPP-specific reasons: WrathAccess's Mono.CSharp can't run on CoreCLR, and the
    /// scripting API can't add source files, which we need. Nine interop proxy assemblies (UnityEngine.CoreModule
    /// among them) each expose a public proxy of <c>System.Runtime.CompilerServices.NullableAttribute</c>, so
    /// any code that makes the compiler emit that attribute (many lambdas do) fails with CS0656. A
    /// definition in source wins over references, so every eval compiles with our own copy alongside.
    ///
    /// Each eval: the body is wrapped in a static method (an expression returns its value, statements run
    /// and may <c>return</c> one), compiled with the PRELUDE (helper members added via
    /// <see cref="Define"/>, visible as plain calls), loaded and run on the Unity main thread. State that
    /// must survive between evals goes in <see cref="Repl.V"/> (also reachable as plain <c>V</c>).
    ///
    /// References: every managed trusted-platform assembly, every loaded assembly with a file on disk
    /// (BepInEx, the interop proxies, the host), and the CURRENT module generation from its raw image.
    /// </summary>
    public sealed class CSharpEvaluator
    {
        private const string Usings =
            "using System; using System.Linq; using System.Reflection; using System.Collections.Generic; "
            + "using System.Text; using UnityEngine; using GuideCat; using GuideCat.Dev; using static GuideCat.Dev.Repl;\n";

        private const string NullablePolyfill = @"
namespace System.Runtime.CompilerServices {
  [AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = false)]
  internal sealed class NullableAttribute : Attribute {
    public readonly byte[] NullableFlags;
    public NullableAttribute(byte f) { NullableFlags = new[] { f }; }
    public NullableAttribute(byte[] f) { NullableFlags = f; } }
  [AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = false)]
  internal sealed class NullableContextAttribute : Attribute {
    public readonly byte Flag; public NullableContextAttribute(byte f) { Flag = f; } }
}";

        private readonly List<string> _prelude = new List<string>();
        private List<MetadataReference> _refs;
        private int _counter;

        /// <summary>Rebuild references on the next eval (a module reload swaps the module image). The
        /// prelude survives; definitions naming removed module types just fail to compile until redefined.</summary>
        public void Reset() => _refs = null;

        public string ClearPrelude() { _prelude.Clear(); return "prelude cleared\n"; }

        /// <summary>Add member declarations (methods, fields, nested classes) to the prelude, after checking
        /// they compile. Each eval sees them as plain calls.</summary>
        public string Define(string members)
        {
            _prelude.Add(members);
            var errors = Compile("return null;", out _);
            if (errors != null)
            {
                _prelude.RemoveAt(_prelude.Count - 1);
                return "[compile] " + errors;
            }
            return "defined (" + _prelude.Count + " prelude blocks)\n";
        }

        public string Eval(string code)
        {
            string body = IsExpression(code) ? "return (object)(" + code.Trim().TrimEnd(';') + ");" : code + "\nreturn null;";
            var errors = Compile(body, out var run);
            if (errors != null) return "[compile] " + errors;

            var output = new StringWriter();
            TextWriter origOut = Console.Out;
            Console.SetOut(output);
            var sb = new StringBuilder();
            try
            {
                object value = run();
                Append(sb, output.ToString());
                if (value != null) sb.Append("=> ").Append(Describe(value)).Append('\n');
            }
            catch (TargetInvocationException e)
            {
                Append(sb, output.ToString());
                sb.Append("[exception] ").Append(e.InnerException ?? e).Append('\n');
            }
            catch (Exception e)
            {
                Append(sb, output.ToString());
                sb.Append("[exception] ").Append(e).Append('\n');
            }
            finally { Console.SetOut(origOut); }
            if (sb.Length == 0) sb.Append("(ok)\n");
            return sb.ToString();
        }

        private static bool IsExpression(string code)
        {
            var t = code.Trim();
            if (t.Length == 0) return false;
            var expr = SyntaxFactory.ParseExpression(t.TrimEnd(';'));
            return !expr.ContainsDiagnostics && expr.FullSpan.Length == t.TrimEnd(';').Length
                && !(expr is AssignmentExpressionSyntax);
        }

        // Returns null on success (run set), else the diagnostics text.
        private string Compile(string body, out Func<object> run)
        {
            run = null;
            int n = ++_counter;
            string cls = "__Eval" + n;
            var src = new StringBuilder(Usings);
            src.Append("public static class ").Append(cls).Append(" {\n");
            foreach (var p in _prelude) src.Append(p).Append('\n');
            src.Append("public static object __Run() {\n#line 1\n").Append(body).Append("\n}\n}\n");

            var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                allowUnsafe: true, optimizationLevel: OptimizationLevel.Debug);
            var parse = new CSharpParseOptions(LanguageVersion.Latest);
            var compilation = CSharpCompilation.Create("EK2Eval" + n,
                new[] { CSharpSyntaxTree.ParseText(src.ToString(), parse), CSharpSyntaxTree.ParseText(NullablePolyfill, parse) },
                References(), options);

            using var ms = new MemoryStream();
            var result = compilation.Emit(ms);
            if (!result.Success)
            {
                return string.Join("\n", result.Diagnostics
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Take(12).Select(d => d.ToString())) + "\n";
            }
            // Load into a context that binds "GuideCat.Module" to the CURRENT generation. Plain
            // Assembly.Load resolves that name to whichever generation the runtime found first (the
            // disposed gen 1 after a reload), so evals silently read dead statics.
            ms.Position = 0;
            var asm = new EvalLoadContext().LoadFromStream(ms);
            var method = asm.GetType(cls).GetMethod("__Run");
            run = () => method.Invoke(null, null);
            return null;
        }

        private List<MetadataReference> References()
        {
            if (_refs != null) return _refs;
            var refs = new List<MetadataReference>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // BepInEx's doorstop puts NATIVE dlls on the trusted list too (coreclr, GameAssembly, ...).
            if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
                foreach (var path in tpa.Split(Path.PathSeparator))
                    if (path.Length > 0 && IsManaged(path) && seen.Add(Path.GetFileNameWithoutExtension(path)))
                        refs.Add(MetadataReference.CreateFromFile(path));

            var module = Modularity.ModuleLoader.CurrentAssembly;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.IsDynamic || ReferenceEquals(asm, module)) continue;
                string loc;
                try { loc = asm.Location; } catch { continue; }
                if (string.IsNullOrEmpty(loc)) continue; // byte-loaded: old module generations, prior evals
                if (!seen.Add(asm.GetName().Name)) continue;
                try { refs.Add(MetadataReference.CreateFromFile(loc)); } catch { }
            }
            if (module != null && Modularity.ModuleLoader.CurrentImage != null)
                refs.Add(MetadataReference.CreateFromImage(Modularity.ModuleLoader.CurrentImage));
            return _refs = refs;
        }

        private static bool IsManaged(string path)
        {
            try { AssemblyName.GetAssemblyName(path); return true; }
            catch { return false; }
        }

        private static void Append(StringBuilder sb, string captured)
        {
            if (captured.Length == 0) return;
            sb.Append(captured);
            if (!captured.EndsWith("\n")) sb.Append('\n');
        }

        // IL2CPP proxies print their managed proxy type name unless the native ToString is overridden,
        // so show the native class name too.
        private static string Describe(object value)
        {
            string text;
            try { text = value.ToString(); } catch (Exception e) { text = "<ToString threw: " + e.Message + ">"; }
            if (value is Il2CppSystem.Object o)
            {
                try { return text + "  [" + o.GetIl2CppType().FullName + "]"; } catch { }
            }
            return text;
        }
    }
}
#endif
