using Mono.Cecil;
using Mono.Cecil.Cil;

namespace TerrariaWeb;

/// <summary>
/// Rewrites a player's own Windows copy of the game, in memory, so that it runs on
/// .NET WebAssembly + FNA. Nothing from the game is contained in this project: hook
/// points are located by name in the file the player supplies.
/// </summary>
public sealed class GamePatcher
{
    const string ShimsName = "TerrariaWeb.Shims";

    // Supplied by this site instead of the copies embedded in the executable.
    static readonly HashSet<string> Provided = new() { "Newtonsoft.Json", "System.ValueTuple" };

    readonly ModuleDefinition shims;
    readonly Dictionary<string, TypeDefinition> shimTypes;
    readonly Action<string> log;
    readonly ModuleSetResolver resolver = new();

    /// <summary>Debugging aid: log entry to methods of types whose full name starts with one of these.</summary>
    public string[] Trace { get; set; } = Array.Empty<string>();

    public List<string> Warnings { get; } = new();

    public GamePatcher(byte[] shimsAssembly, Action<string>? log = null)
    {
        this.log = log ?? (_ => { });
        shims = ModuleDefinition.ReadModule(new MemoryStream(shimsAssembly));
        resolver.Add(shims);
        shimTypes = shims.GetTypes().Where(t => t.IsPublic || t.IsNestedPublic).ToDictionary(t => t.FullName);
    }

    /// <summary>Returns the patched assemblies, keyed by simple assembly name.</summary>
    public Dictionary<string, byte[]> Patch(byte[] terrariaExe, IEnumerable<byte[]>? looseLibraries = null)
    {
        var game = Read(terrariaExe);
        if (game.Assembly.Name.Name != "Terraria" || game.GetType("Terraria.Program") == null)
            throw new InvalidDataException("This file is not Terraria.exe.");

        var modules = new List<ModuleDefinition>();
        foreach (var res in game.Resources.OfType<EmbeddedResource>().Where(r => r.Name.EndsWith(".dll")))
        {
            var lib = Read(res.GetResourceData());
            if (!Provided.Contains(lib.Assembly.Name.Name)) modules.Add(lib);
        }
        foreach (var data in looseLibraries ?? Array.Empty<byte[]>())
            modules.Add(Read(data));

        var relogic = modules.FirstOrDefault(m => m.Assembly.Name.Name == "ReLogic")
            ?? throw new InvalidDataException("This Terraria.exe has no embedded ReLogic library.");

        PatchReLogic(relogic);
        PatchGame(game);
        modules.Add(game);

        var output = new Dictionary<string, byte[]>();
        foreach (var m in modules)
        {
            if (Trace.Length > 0) AddTrace(m);
            Retarget(m);
            var ms = new MemoryStream();
            m.Write(ms);
            output[m.Assembly.Name.Name] = ms.ToArray();
            log($"patched {m.Assembly.Name.Name} {m.Assembly.Name.Version}");
        }
        return output;
    }

    ModuleDefinition Read(byte[] data)
    {
        var m = ModuleDefinition.ReadModule(new MemoryStream(data), new ReaderParameters(ReadingMode.Deferred)
            { InMemory = true, MetadataResolver = resolver, AssemblyResolver = resolver });
        resolver.Add(m);
        return m;
    }

    // ---- reference rewriting ------------------------------------------------------

    void Retarget(ModuleDefinition m)
    {
        // 32-bit Windows image -> platform neutral.
        m.Architecture = TargetArchitecture.I386;
        m.Attributes = ModuleAttributes.ILOnly;
        m.Assembly.Name.PublicKey = Array.Empty<byte>();

        AssemblyNameReference? shimRef = null, fnaRef = null;
        AssemblyNameReference Ref(ref AssemblyNameReference? r, string name)
        {
            if (r == null) m.AssemblyReferences.Add(r = new AssemblyNameReference(name, new Version(0, 0, 0, 0)));
            return r;
        }

        foreach (var t in m.GetTypeReferences().ToArray())
        {
            if (t.DeclaringType != null || t.Scope is not AssemblyNameReference scope) continue;
            if (shimTypes.ContainsKey(t.FullName)) t.Scope = Ref(ref shimRef, ShimsName);
            else if (scope.Name.StartsWith("Microsoft.Xna.Framework")) t.Scope = Ref(ref fnaRef, "FNA");
        }
        foreach (var r in m.AssemblyReferences)
        {
            // Strong names no longer match the rewritten libraries.
            if (Provided.Contains(r.Name) || r.Name == "Ionic.Zip.CF" || r.Name == "CsvHelper")
            {
                r.PublicKeyToken = Array.Empty<byte>();
                r.Version = new Version(0, 0, 0, 0);
            }
        }
        foreach (var dead in m.AssemblyReferences.Where(r => r.Name.StartsWith("Microsoft.Xna.Framework")
                     || r.Name is "System.Windows.Forms" or "WindowsBase").ToArray())
            m.AssemblyReferences.Remove(dead);
    }

    void AddTrace(ModuleDefinition m)
    {
        var hook = new MethodReference("Trace", m.TypeSystem.Void, m.ImportReference(shimTypes["TerrariaWeb.Hooks"]));
        hook.Parameters.Add(new ParameterDefinition(m.TypeSystem.String));
        foreach (var method in m.GetTypes().Where(t => Trace.Any(t.FullName.StartsWith)).SelectMany(t => t.Methods).Where(x => x.HasBody && x.Body.Instructions.Count > 12))
        {
            var il = method.Body.GetILProcessor();
            var first = method.Body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldstr, method.DeclaringType.FullName + "." + method.Name));
            il.InsertBefore(first, il.Create(OpCodes.Call, hook));
        }
    }

    // ---- behaviour changes --------------------------------------------------------

    void PatchReLogic(ModuleDefinition m)
    {
        // The library still carries its Linux/SDL platform layer; use that one.
        var linuxCtor = Method(m, "ReLogic.OS.Linux.LinuxPlatform", ".ctor");
        var cctor = Method(m, "ReLogic.OS.Platform", ".cctor");
        if (linuxCtor != null && cctor != null)
        {
            var hit = cctor.Body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Newobj
                && i.Operand is MethodReference r && r.DeclaringType.Name.EndsWith("Platform"));
            if (hit != null) hit.Operand = linuxCtor; else Warn("Platform..cctor: no platform constructor found");
        }

        CallShim(m, "ReLogic.OS.Linux.Clipboard", "GetClipboard", "GetClipboard");
        CallShim(m, "ReLogic.OS.Linux.Clipboard", "SetClipboard", "SetClipboard");
        CallShim(m, "ReLogic.OS.Linux.PathService", "OpenURL", "OpenUrl");
        CallShim(m, "ReLogic.OS.Base.SDLWindowService", "GetBounds", "GetWindowBounds");
        ReturnConst(m, "ReLogic.OS.Base.SDLWindowService", "IsSizeable", 1);

        // The library's SDL text input class is present but not connected to anything in the Windows build.
        var ime = Method(m, "ReLogic.Localization.IME.FnaIme", ".ctor");
        if (ime != null)
        {
            var listen = new MethodReference("ListenForText", m.TypeSystem.Void, m.ImportReference(shimTypes["TerrariaWeb.Hooks"]));
            listen.Parameters.Add(new ParameterDefinition(m.TypeSystem.Object));
            var end = ime.Body.Instructions[^1];
            var il = ime.Body.GetILProcessor();
            il.InsertBefore(end, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(end, il.Create(OpCodes.Call, listen));
        }

        // The asset list comes from the archive rather than a directory scan.
        var refresh = Method(m, "ReLogic.Content.Sources.XnaContentSource", "Refresh");
        var scan = refresh?.Body.Instructions.FirstOrDefault(i => i.Operand is MethodReference { Name: "GetFiles" } r && r.Parameters.Count == 3);
        if (scan == null) { Warn("XnaContentSource.Refresh: directory scan not found"); return; }
        var old = (MethodReference)scan.Operand;
        var replacement = new MethodReference("GetFiles", old.ReturnType, m.ImportReference(shimTypes["TerrariaWeb.AssetPack"]));
        foreach (var p in old.Parameters) replacement.Parameters.Add(new ParameterDefinition(p.ParameterType));
        scan.Operand = replacement;
    }

    void PatchGame(ModuleDefinition m)
    {
        // Static defaults that select the FNA code paths the Linux/Mac builds use.
        SetStaticBool(m, "Terraria.Program", "IsXna", false);
        SetStaticBool(m, "Terraria.Program", "IsFna", true);

        // No storefront client in a browser: skip loading those modules.
        MakeEmpty(m, "Terraria.Social.SocialAPI", "LoadSteam");
        MakeEmpty(m, "Terraria.Social.SocialAPI", "LoadWeGame");
        SocialModeNone(m);

        // Pre-compiling every method makes no sense for an interpreter; only mark it done.
        MakeEmpty(m, "Terraria.Program", "ForceJITOnAssembly");
        MakeEmpty(m, "Terraria.Program", "SetupLogging");
        MakeEmpty(m, "Terraria.Program", "InitializeConsoleOutput");

        StubPInvokes(m);
    }

    void SocialModeNone(ModuleDefinition m)
    {
        var init = Method(m, "Terraria.Social.SocialAPI", "Initialize");
        var field = m.GetType("Terraria.Social.SocialAPI")?.Fields.FirstOrDefault(f => f.Name == "_mode");
        var store = init?.Body.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Stsfld
            && (i.Operand as FieldReference)?.Name == "_mode");
        if (field == null || store == null) { Warn("SocialAPI.Initialize: mode assignment not found"); return; }
        var none = field.FieldType.Resolve().Fields.First(f => f.Name == "None").Constant;
        var il = init!.Body.GetILProcessor();
        il.InsertBefore(store, il.Create(OpCodes.Pop));
        il.InsertBefore(store, il.Create(OpCodes.Ldc_I4, Convert.ToInt32(none)));
    }

    /// <summary>Native Windows calls return default values rather than failing to link.</summary>
    static void StubPInvokes(ModuleDefinition m)
    {
        foreach (var method in m.GetTypes().SelectMany(t => t.Methods).Where(x => x.HasPInvokeInfo).ToArray())
        {
            method.PInvokeInfo = null;
            method.IsPInvokeImpl = false;
            method.IsPreserveSig = false;
            method.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
            method.Body = new MethodBody(method);
            var il = method.Body.GetILProcessor();
            foreach (var p in method.Parameters.Where(p => p.IsOut && p.ParameterType.IsByReference))
            {
                il.Emit(OpCodes.Ldarg, p);
                il.Emit(OpCodes.Initobj, ((ByReferenceType)p.ParameterType).ElementType);
            }
            EmitDefaultReturn(method, il);
        }
    }

    static void EmitDefaultReturn(MethodDefinition method, ILProcessor il)
    {
        if (method.ReturnType.MetadataType != MetadataType.Void)
        {
            method.Body.InitLocals = true;
            var v = new VariableDefinition(method.ReturnType);
            method.Body.Variables.Add(v);
            il.Emit(OpCodes.Ldloc, v);
        }
        il.Emit(OpCodes.Ret);
    }

    void MakeEmpty(ModuleDefinition m, string type, string name)
    {
        var method = Method(m, type, name);
        if (method == null) return;
        method.Body = new MethodBody(method);
        EmitDefaultReturn(method, method.Body.GetILProcessor());
    }

    void ReturnConst(ModuleDefinition m, string type, string name, int value)
    {
        var method = Method(m, type, name);
        if (method == null) return;
        method.Body = new MethodBody(method);
        var il = method.Body.GetILProcessor();
        il.Emit(OpCodes.Ldc_I4, value);
        il.Emit(OpCodes.Ret);
    }

    /// <summary>Replaces a method body with a call to TerrariaWeb.Hooks.{hook}, passing its explicit parameters.</summary>
    void CallShim(ModuleDefinition m, string type, string name, string hook)
    {
        var method = Method(m, type, name);
        if (method == null) return;
        var target = shimTypes["TerrariaWeb.Hooks"].Methods.Single(x => x.Name == hook);
        var call = new MethodReference(hook, method.ReturnType, m.ImportReference(shimTypes["TerrariaWeb.Hooks"]));
        foreach (var p in method.Parameters) call.Parameters.Add(new ParameterDefinition(p.ParameterType));
        if (target.Parameters.Count != method.Parameters.Count) { Warn($"{type}.{name}: signature changed"); return; }
        method.Body = new MethodBody(method);
        var il = method.Body.GetILProcessor();
        foreach (var p in method.Parameters) il.Emit(OpCodes.Ldarg, p);
        il.Emit(OpCodes.Call, call);
        il.Emit(OpCodes.Ret);
    }

    void SetStaticBool(ModuleDefinition m, string type, string field, bool value)
    {
        var cctor = Method(m, type, ".cctor");
        var fd = m.GetType(type)?.Fields.FirstOrDefault(f => f.Name == field);
        if (cctor == null || fd == null) { Warn($"{type}.{field} not found"); return; }
        var il = cctor.Body.GetILProcessor();
        foreach (var ret in cctor.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray())
        {
            // Overwrite the ret so that branches to it still run the assignment.
            ret.OpCode = value ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0;
            var st = il.Create(OpCodes.Stsfld, fd);
            il.InsertAfter(ret, st);
            il.InsertAfter(st, il.Create(OpCodes.Ret));
        }
    }

    MethodDefinition? Method(ModuleDefinition m, string type, string name)
    {
        var found = m.GetType(type)?.Methods.FirstOrDefault(x => x.Name == name);
        if (found == null) Warn($"{type}.{name} not found (different game version?)");
        return found;
    }

    void Warn(string s) { Warnings.Add(s); log("warning: " + s); }
}
