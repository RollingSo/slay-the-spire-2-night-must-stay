using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.CompilerServices;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: inspect_sts2_api <sts2.dll> <type-name> [method-name-filter] [dependency-directory] [mod.dll for prepare-duchess/prepare-fortify/patch-all]");
    return 2;
}

string assemblyPath = Path.GetFullPath(args[0]);
string assemblyDirectory = Path.GetDirectoryName(assemblyPath)!;
string typeName = args[1];
string methodFilter = args.Length > 2 ? args[2] : string.Empty;

using InspectionLoadContext context = new(assemblyDirectory, args.Length > 3 ? args[3] : null);
Assembly assembly = context.LoadFromAssemblyPath(assemblyPath);
if (methodFilter == "patch-all")
{
    Assembly mod = context.LoadFromAssemblyPath(Path.GetFullPath(args[4]));
    // Resolve references even in rarely executed hooks (e.g. the Architect).
    var failures = new List<Exception>();
    int checkedMethods = 0;
    foreach (Type model in mod.GetTypes())
    {
        foreach (var method in model.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                     BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
            try { RuntimeHelpers.PrepareMethod(method.MethodHandle); }
            catch (Exception ex) { failures.Add(new InvalidOperationException($"Cannot bind {model.FullName}.{method.Name}", ex)); }
            checkedMethods++;
        }
    }
    if (failures.Count != 0) throw new AggregateException(failures);
    Console.WriteLine($"PASS: bound {checkedMethods} non-generic methods against {assemblyPath}");
    VerifyTelemetry(assembly, mod);
    Assembly harmonyAssembly = context.LoadFromAssemblyName(new AssemblyName("0Harmony"));
    Type harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony", true)!;
    string patchId = "night-must-stay.tests.full-branch-compatibility";
    object harmony = Activator.CreateInstance(harmonyType, patchId)!;
    try
    {
        harmonyType.GetMethod("PatchAll", new[] { typeof(Assembly) })!
            .Invoke(harmony, new object[] { mod });
        Type nullModifierPatch = mod.GetType(
            "NightMustStay.Core.Patches.NullDamageModifierListCompatibilityPatch",
            true)!;
        MethodInfo normalize = nullModifierPatch.GetMethod(
            "Normalize",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        object?[] normalizeArguments = { null };
        normalize.Invoke(null, normalizeArguments);
        if (normalizeArguments[0] is not System.Collections.IEnumerable normalized
            || normalized.Cast<object>().Any())
            throw new InvalidOperationException("Null damage modifiers were not normalized to an empty sequence.");

        Type branchCompat = mod.GetType("NightMustStay.Core.Compatibility.Sts2BranchCompat", true)!;
        MethodInfo prepareDamage = branchCompat.GetMethod(
            "PrepareDamageInvocation",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        Type choiceContextType = assembly.GetType(
            "MegaCrit.Sts2.Core.GameActions.Multiplayer.BlockingPlayerChoiceContext", true)!;
        Type creatureType = assembly.GetType(
            "MegaCrit.Sts2.Core.Entities.Creatures.Creature", true)!;
        Type valuePropType = assembly.GetType(
            "MegaCrit.Sts2.Core.ValueProps.ValueProp", true)!;
        object choiceContext = Activator.CreateInstance(choiceContextType, nonPublic: true)!;
        object targets = Array.CreateInstance(creatureType, 0);
        object dealer = RuntimeHelpers.GetUninitializedObject(creatureType);
        object props = Enum.Parse(valuePropType, "Unpowered");
        object?[] suppliedDamageArguments = { choiceContext, targets, 1m, props, dealer, null };
        object prepared = prepareDamage.Invoke(null, new object?[] { suppliedDamageArguments })!;
        MethodInfo selectedDamage = (MethodInfo)prepared.GetType().GetField("Item1")!.GetValue(prepared)!;
        object?[] completedDamageArguments =
            (object?[])prepared.GetType().GetField("Item2")!.GetValue(prepared)!;
        ParameterInfo[] selectedParameters = selectedDamage.GetParameters();
        if (selectedParameters.Length != completedDamageArguments.Length
            || selectedParameters.Length < suppliedDamageArguments.Length)
            throw new InvalidOperationException("Damage bridge did not match the runtime overload arguments.");
        for (int i = suppliedDamageArguments.Length; i < selectedParameters.Length; i++)
        {
            string trailingType = selectedParameters[i].ParameterType.Name;
            if (trailingType == "CardPlay" && completedDamageArguments[i] is not null)
                throw new InvalidOperationException("Damage bridge must supply a null CardPlay.");
            if (trailingType == "ModifyDamageHookType"
                && !string.Equals(completedDamageArguments[i]?.ToString(), "All", StringComparison.Ordinal))
                throw new InvalidOperationException("Damage bridge must supply ModifyDamageHookType.All.");
            if (trailingType is not ("CardPlay" or "ModifyDamageHookType"))
                throw new InvalidOperationException("Damage bridge completed an unexpected parameter: " + trailingType);
        }
        Console.WriteLine("PASS: every Night Must Stay Harmony patch applies against " + assemblyPath);
        Console.WriteLine("PASS: null legacy damage modifiers are normalized against " + assemblyPath);
        Console.WriteLine("PASS: multi-target card damage arguments match the runtime overload in " + assemblyPath);
    }
    finally { harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, new object[] { patchId }); }
    return 0;
}
if (methodFilter == "prepare-fortify")
{
    Assembly mod = context.LoadFromAssemblyPath(Path.GetFullPath(args[4]));
    Type patch = mod.GetType("NightMustStay.Core.Patches.FortifyAutomaticBlockRetentionPatch", true)!;
    Assembly harmonyAssembly = context.LoadFromAssemblyName(new AssemblyName("0Harmony"));
    Type harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony", true)!;
    string patchId = "night-must-stay.tests.fortify-branch";
    object harmony = Activator.CreateInstance(harmonyType, patchId)!;
    try
    {
        object processor = harmonyType.GetMethod("CreateClassProcessor")!.Invoke(harmony, new object[] { patch })!;
        processor.GetType().GetMethod("Patch")!.Invoke(processor, null);
        Console.WriteLine("PASS: Fortify native automatic-clear transpiler applies against " + assemblyPath);
    }
    finally { harmonyType.GetMethod("UnpatchAll")!.Invoke(harmony, new object[] { patchId }); }
    return 0;
}
if (methodFilter == "prepare-duchess")
{
    Assembly mod = context.LoadFromAssemblyPath(Path.GetFullPath(args[4]));
    Type card = mod.GetType("NightMustStay.Core.Models.Cards.DuchessCard", true)!;
    MethodInfo onPlay = card.GetMethod("OnPlay", BindingFlags.Instance | BindingFlags.NonPublic)!;
    Type state = onPlay.GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType;
    RuntimeHelpers.PrepareMethod(state.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.MethodHandle);
    RuntimeHelpers.RunClassConstructor(mod.GetType("NightMustStay.Core.Compatibility.Sts2BranchCompat", true)!.TypeHandle);
    Console.WriteLine("PASS: Duchess OnPlay async body JIT compiles against " + assemblyPath);
    return 0;
}
Type? type = assembly.GetType(typeName) ?? assembly.GetTypes().FirstOrDefault(candidate =>
    candidate.FullName == typeName || candidate.Name == typeName);
if (type is null)
{
    Console.Error.WriteLine($"Type not found: {typeName}");
    return 3;
}

Console.WriteLine(type.FullName);
if (methodFilter == "constructors")
{
    foreach (var constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        Console.WriteLine(constructor);
    return 0;
}
if (methodFilter == "fields")
{
    foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
        Console.WriteLine(field);
    return 0;
}
foreach (MethodInfo method in type
             .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)
             .Where(method => string.IsNullOrEmpty(methodFilter) || method.Name.Contains(methodFilter, StringComparison.OrdinalIgnoreCase))
             .OrderBy(method => method.Name))
{
    Console.WriteLine($"{(method.IsStatic ? "static" : "instance")} {method}");
}

return 0;

static void VerifyTelemetry(Assembly game, Assembly mod)
{
    const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    var service = mod.GetType("NightMustStay.Core.Telemetry.TelemetryService", true)!;
    var group = service.GetMethod("StatsGroup", BindingFlags.NonPublic | BindingFlags.Static)!;
    foreach (string mode in new[] { "Standard", "Daily", "Blitz", "Dread" })
    foreach (int count in new[] { 1, 2, 4 })
    foreach (bool custom in new[] { false, true })
    {
        string expected = (custom ? "Custom" : mode) + (count == 1 ? "/Solo" : "/Multiplayer");
        if (!Equals(group.Invoke(null, new object[] { mode, custom, count }), expected))
            throw new InvalidOperationException("Wrong telemetry group: " + expected);
    }

    // Exercise the real game storage implementation with an isolated data root.
    // Never initialize the uploader or access a player's account folder.
    var root = Directory.CreateTempSubdirectory("nms-storage-");
    try
    {
        var nativeType = game.GetType("MegaCrit.Sts2.Core.Modding.ModStorage");
        object? native = null;
        if (nativeType != null)
        {
            // The public factory and outer constructor call Godot ProjectSettings,
            // which is unavailable in a standalone .NET process. Supply the same
            // root as the scratch-storage constructor, without engine paths.
            var rootType = nativeType.GetNestedType("ModRoot", BindingFlags.NonPublic)!;
            object isolated = Activator.CreateInstance(rootType, true)!;
            rootType.GetField("modId", flags)!.SetValue(isolated, "NightMustStay");
            rootType.GetField("modFolder", flags)!.SetValue(isolated, root.FullName);
            rootType.GetField("rootDir", flags)!.SetValue(isolated, root.FullName);
            rootType.GetField("pathsToHide", flags)!.SetValue(isolated, Array.Empty<(string, string)>());
            native = Activator.CreateInstance(nativeType, flags, null,
                new object[] { isolated, root.FullName }, null);
        }
        var type = mod.GetType("NightMustStay.Core.Telemetry.TelemetryStorage", true)!;
        object store = Activator.CreateInstance(type, flags, null, new object?[] { root.FullName, native }, null)!;
        T Field<T>(string name) => (T)type.GetField(name, flags)!.GetValue(store)!;
        string[] Pending() => ((IEnumerable<string>)type.GetMethod("Pending", flags)!.Invoke(store, null)!).ToArray();
        const string file = "pending_test.json";
        var write = Field<Action<string, string>>("Write");
        write("config.json", "{}");
        write(file, "战局");
        if (!Field<Func<string, bool>>("Exists")(file) || Field<Func<string, string>>("Read")(file) != "战局"
            || !Pending().SequenceEqual(new[] { file }))
            throw new InvalidOperationException("Failed telemetry queue round trip");
        Field<Action<string>>("Delete")(file);
        if (Pending().Length != 0) throw new InvalidOperationException("Telemetry queue deletion failed");
        Console.WriteLine($"PASS: run groups and {nativeType?.Name ?? "legacy"} storage");
    }
    finally { root.Delete(true); }
}

internal sealed class InspectionLoadContext(string assemblyDirectory, string? fallbackDirectory)
    : AssemblyLoadContext(isCollectible: true), IDisposable
{
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        string candidate = Path.Combine(assemblyDirectory, $"{assemblyName.Name}.dll");
        if (File.Exists(candidate)) return LoadFromAssemblyPath(candidate);
        candidate = Path.Combine(fallbackDirectory ?? assemblyDirectory, $"{assemblyName.Name}.dll");
        return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
    }

    public void Dispose() => Unload();
}
