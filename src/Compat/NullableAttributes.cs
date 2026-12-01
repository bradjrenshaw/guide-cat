// IL2CPP interop quirk: nine generated proxy assemblies (UnityEngine.CoreModule among them) each expose a
// PUBLIC proxy of the compiler's System.Runtime.CompilerServices.NullableAttribute, copied out of the
// game's own builds. That breaks nullable-annotated code (the vendored Loadstar binding) with CS0656: the
// compiler finds those proxies, which lack the constructors it needs. A definition in our own source takes
// precedence over referenced ones, so these internal copies, the ones the compiler would otherwise
// synthesize, settle it.
#pragma warning disable CS0436
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Event | AttributeTargets.Field
        | AttributeTargets.GenericParameter | AttributeTargets.Parameter | AttributeTargets.Property
        | AttributeTargets.ReturnValue, AllowMultiple = false, Inherited = false)]
    internal sealed class NullableAttribute : Attribute
    {
        public readonly byte[] NullableFlags;
        public NullableAttribute(byte flag) { NullableFlags = new[] { flag }; }
        public NullableAttribute(byte[] flags) { NullableFlags = flags; }
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Delegate | AttributeTargets.Interface
        | AttributeTargets.Method | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
    internal sealed class NullableContextAttribute : Attribute
    {
        public readonly byte Flag;
        public NullableContextAttribute(byte flag) { Flag = flag; }
    }
}
