using Mono.Cecil;

namespace TerrariaWeb;

/// <summary>
/// Cecil resolves enum types while writing default parameter values. In the browser the
/// framework assemblies are not available as files, so types outside the set being
/// patched are treated as int-backed enums, which is all the writer needs to know.
/// </summary>
sealed class ModuleSetResolver : IMetadataResolver, IAssemblyResolver
{
    readonly List<ModuleDefinition> modules = new();
    readonly Dictionary<string, TypeDefinition> synthetic = new();

    public void Add(ModuleDefinition m) => modules.Add(m);

    public TypeDefinition Resolve(TypeReference type)
    {
        type = type.GetElementType();
        if (type is TypeDefinition d) return d;
        foreach (var m in modules)
            if (m.GetType(type.FullName) is { } found) return found;
        if (synthetic.TryGetValue(type.FullName, out var made)) return made;
        var module = type.Module;
        made = new TypeDefinition(type.Namespace, type.Name, TypeAttributes.Public | TypeAttributes.Sealed,
            new TypeReference("System", "Enum", module, module.TypeSystem.CoreLibrary));
        made.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName, module.TypeSystem.Int32));
        return synthetic[type.FullName] = made;
    }

    public FieldDefinition? Resolve(FieldReference field) => Resolve(field.DeclaringType).Fields.FirstOrDefault(f => f.Name == field.Name);
    public MethodDefinition? Resolve(MethodReference method) => Resolve(method.DeclaringType).Methods
        .FirstOrDefault(x => x.Name == method.Name && x.Parameters.Count == method.Parameters.Count);

    public AssemblyDefinition Resolve(AssemblyNameReference name) =>
        modules.FirstOrDefault(m => m.Assembly.Name.Name == name.Name)?.Assembly ?? throw new AssemblyResolutionException(name);
    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) => Resolve(name);
    public void Dispose() { }
}
