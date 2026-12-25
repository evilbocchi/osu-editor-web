// Usage: RealmWeaver <assembly> <file listing the paths of referenced assemblies>
//
// Models are written as if they were plain classes. Realm .NET rewrites their properties after compilation to access the database, and this does the same for
// the replacement in shims/Realm:
//
//   - Setters go through RealmSet(), which does nothing special unless the object is managed.
//   - Get-only lists are created on first use by RealmGetList().
//   - Backlinks are looked up by RealmGetBacklinks().
//   - Overrides of RealmReadField(), RealmWriteField() and RealmCreateNew() are added, to avoid the need for reflection.

using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

string path = Path.GetFullPath(args[0]);
bool hasSymbols = File.Exists(Path.ChangeExtension(path, ".pdb"));

var resolver = new ReferenceResolver(File.ReadAllLines(args[1]));
var realm = resolver.Resolve("Realm");
using var assembly = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { InMemory = true, ReadSymbols = hasSymbols, AssemblyResolver = resolver });
var module = assembly.MainModule;

if (assembly.CustomAttributes.Any(a => a.AttributeType.Name == "WovenModelAttribute"))
    return 0;

var baseType = realm.MainModule.GetType("Realms.RealmObjectBase");
var set = import(baseType, "RealmSet");
var getList = import(baseType, "RealmGetList");
var getBacklinks = import(baseType, "RealmGetBacklinks");
var propertyAttribute = importConstructor("Realms.WovenPropertyAttribute");
var modelAttribute = importConstructor("Realms.WovenModelAttribute");
var systemType = module.ImportReference(realm.MainModule.GetType("Realms.WovenModelAttribute").Methods.Single(m => m.IsConstructor).Parameters[0].ParameterType);

int count = 0;

foreach (var type in module.GetAllTypes().Where(t => t.BaseType?.FullName is "Realms.RealmObject" or "Realms.EmbeddedObject"))
{
    weave(type);
    count++;
}

if (count == 0)
    throw new InvalidOperationException($"{path} doesn't contain any models.");

// Written elsewhere first, as an incomplete assembly would otherwise be left behind upon failure.
string temporary = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path)!, "woven")).FullName;
string output = Path.Combine(temporary, Path.GetFileName(path));
assembly.Write(output, new WriterParameters { WriteSymbols = hasSymbols });
foreach (string file in Directory.GetFiles(temporary))
    File.Move(file, Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(file)), true);
Directory.Delete(temporary);
Console.WriteLine($"Processed {count} models in {Path.GetFileName(path)}");
return 0;

MethodReference import(TypeDefinition type, string name) => module.ImportReference(type.Methods.Single(m => m.Name == name));

MethodReference importConstructor(string type) => module.ImportReference(realm.MainModule.GetType(type).Methods.Single(m => m.IsConstructor && !m.IsStatic));

void weave(TypeDefinition type)
{
    var woven = new List<(PropertyDefinition property, FieldDefinition field)>();

    foreach (var property in type.Properties)
    {
        var field = type.Fields.SingleOrDefault(f => f.Name == $"<{property.Name}>k__BackingField");

        // Only properties without custom accessors are persisted.
        if (field == null || field.IsStatic || has(property, "IgnoredAttribute"))
            continue;

        int index = woven.Count;
        var item = (property.PropertyType as GenericInstanceType)?.GenericArguments.FirstOrDefault();

        if (has(property, "BacklinkAttribute"))
        {
            var il = replaceBody(property.GetMethod);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, index);
            il.Emit(OpCodes.Call, instantiate(getBacklinks, item!));
            il.Emit(OpCodes.Ret);
        }
        else if (property.SetMethod != null)
        {
            var il = replaceBody(property.SetMethod);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, index);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldflda, field);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Call, instantiate(set, property.PropertyType));
            il.Emit(OpCodes.Ret);
        }
        else if (property.PropertyType.FullName.StartsWith("System.Collections.Generic.IList`1", StringComparison.Ordinal))
        {
            field.IsInitOnly = false;

            var il = replaceBody(property.GetMethod);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4, index);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldflda, field);
            il.Emit(OpCodes.Call, instantiate(getList, item!));
            il.Emit(OpCodes.Ret);
        }
        else
            continue;

        property.CustomAttributes.Add(new CustomAttribute(propertyAttribute) { ConstructorArguments = { new CustomAttributeArgument(module.TypeSystem.Int32, index) } });
        woven.Add((property, field));
    }

    addAccessor(type, "RealmReadField", woven, (il, property, field) =>
    {
        il.Emit(OpCodes.Ldarg_0);
        if (property.SetMethod == null)
            il.Emit(OpCodes.Call, property.GetMethod);
        else
            il.Emit(OpCodes.Ldfld, field);
        il.Emit(OpCodes.Box, property.PropertyType);
        il.Emit(OpCodes.Ret);
    });

    addAccessor(type, "RealmWriteField", woven, (il, property, field) =>
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Unbox_Any, property.PropertyType);
        il.Emit(OpCodes.Stfld, field);
        il.Emit(OpCodes.Ret);
    });

    var create = addOverride(type, "RealmCreateNew").Body.GetILProcessor();
    create.Emit(OpCodes.Newobj, type.GetConstructors().Single(c => !c.IsStatic && c.Parameters.Count == 0));
    create.Emit(OpCodes.Ret);

    assembly.CustomAttributes.Add(new CustomAttribute(modelAttribute) { ConstructorArguments = { new CustomAttributeArgument(systemType, type) } });
}

void addAccessor(TypeDefinition type, string name, List<(PropertyDefinition property, FieldDefinition field)> properties, Action<ILProcessor, PropertyDefinition, FieldDefinition> emit)
{
    var baseMethod = import(baseType, name);
    var il = addOverride(type, name).Body.GetILProcessor();
    var cases = properties.Select(_ => Instruction.Create(OpCodes.Nop)).ToArray();

    il.Emit(OpCodes.Ldarg_1);
    il.Emit(OpCodes.Switch, cases);

    // Out of range, which the base method throws for.
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Ldarg_1);
    if (baseMethod.Parameters.Count > 1)
        il.Emit(OpCodes.Ldarg_2);
    il.Emit(OpCodes.Call, baseMethod);
    il.Emit(OpCodes.Ret);

    for (int i = 0; i < cases.Length; i++)
    {
        il.Append(cases[i]);
        emit(il, properties[i].property, properties[i].field);
    }
}

MethodDefinition addOverride(TypeDefinition type, string name)
{
    var original = import(baseType, name);
    var method = new MethodDefinition(name, MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.HideBySig, original.ReturnType);
    foreach (var parameter in original.Parameters)
        method.Parameters.Add(new ParameterDefinition(parameter.Name, ParameterAttributes.None, parameter.ParameterType));
    type.Methods.Add(method);
    return method;
}

ILProcessor replaceBody(MethodDefinition method)
{
    method.Body = new MethodBody(method);
    method.DebugInformation.SequencePoints.Clear();
    method.DebugInformation.Scope = null;
    return method.Body.GetILProcessor();
}

GenericInstanceMethod instantiate(MethodReference method, TypeReference argument) => new(method) { GenericArguments = { argument } };

static bool has(PropertyDefinition property, string attribute) => property.CustomAttributes.Any(a => a.AttributeType.Name == attribute);

internal sealed class ReferenceResolver(string[] references) : IAssemblyResolver
{
    private readonly Dictionary<string, string> paths = references.Where(r => r.Length > 0).DistinctBy(Path.GetFileNameWithoutExtension).ToDictionary(r => Path.GetFileNameWithoutExtension(r)!);
    private readonly Dictionary<string, AssemblyDefinition> loaded = new();

    public AssemblyDefinition Resolve(string name)
    {
        if (!loaded.TryGetValue(name, out var assembly))
        {
            if (!paths.TryGetValue(name, out string? path))
                throw new FileNotFoundException($"{name} is not referenced.");
            loaded[name] = assembly = AssemblyDefinition.ReadAssembly(path, new ReaderParameters { AssemblyResolver = this });
        }

        return assembly;
    }

    public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name.Name);
    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) => Resolve(name.Name);

    public void Dispose()
    {
        foreach (var assembly in loaded.Values)
            assembly.Dispose();
    }
}
