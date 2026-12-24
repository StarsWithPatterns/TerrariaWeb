// Desktop check: patch a local Terraria.exe in memory and confirm that every type and
// member it refers to exists in the libraries the browser build provides.
// usage: dotnet run --project src/Check -- <game folder>
extern alias shims;
using System.Security.Cryptography;
using Mono.Cecil;
using TerrariaWeb;

int failures = 0;

// 1. AES shim against the platform implementation.
foreach (int keySize in new[] { 16, 24, 32 })
    for (int len = 0; len < 70; len++)
    {
        byte[] key = RandomNumberGenerator.GetBytes(keySize), iv = RandomNumberGenerator.GetBytes(16), data = RandomNumberGenerator.GetBytes(len);
        using var reference = Aes.Create();
        var expected = reference.CreateEncryptor(key, iv).TransformFinalBlock(data, 0, len);
        var mine = new shims::System.Security.Cryptography.RijndaelManaged();
        byte[] Run(ICryptoTransform t, byte[] d) { var ms = new MemoryStream(); using (var cs = new CryptoStream(ms, t, CryptoStreamMode.Write)) cs.Write(d); return ms.ToArray(); }
        var enc = Run(mine.CreateEncryptor(key, iv), data);
        using var rd = new CryptoStream(new MemoryStream(enc), mine.CreateDecryptor(key, iv), CryptoStreamMode.Read);
        var dec = new MemoryStream(); rd.CopyTo(dec);
        if (!enc.SequenceEqual(expected) || !dec.ToArray().SequenceEqual(data)) { failures++; Console.WriteLine($"AES mismatch key={keySize} len={len}"); }
    }
Console.WriteLine($"AES: {(failures == 0 ? "ok" : "FAILED")}");

// 2. Reference resolution.
string bin = AppContext.BaseDirectory, dir = args[0];
var patcher = new GamePatcher(File.ReadAllBytes(Path.Combine(bin, "TerrariaWeb.Shims.dll")), Console.WriteLine);
var loose = new[] { "OpenNAT.dll" }.Select(f => Path.Combine(dir, f)).Where(File.Exists).Select(File.ReadAllBytes);
var sw = System.Diagnostics.Stopwatch.StartNew();
var patched = patcher.Patch(File.ReadAllBytes(Path.Combine(dir, "Terraria.exe")), loose);
Console.WriteLine($"patched {patched.Count} assemblies in {sw.ElapsedMilliseconds} ms, {patcher.Warnings.Count} warnings");
failures += patcher.Warnings.Count;

var resolver = new Resolver(patched, bin, Path.GetDirectoryName(typeof(object).Assembly.Location)!);
foreach (var (name, data) in patched)
{
    var m = ModuleDefinition.ReadModule(new MemoryStream(data), new ReaderParameters { AssemblyResolver = resolver });
    var missing = new SortedSet<string>();
    foreach (var t in m.GetTypeReferences())
        try { if (t.Resolve() == null) missing.Add("type " + t.FullName + " [" + t.Scope?.Name + "]"); } catch (Exception e) { missing.Add($"type {t.FullName}: {e.Message}"); }
    foreach (var r in m.GetMemberReferences())
        try { if (r.DeclaringType is not ArrayType && r.Resolve() == null) missing.Add("member " + r.FullName); } catch (Exception e) { missing.Add($"member {r.FullName}: {e.Message}"); }
    Console.WriteLine($"{name}: {missing.Count} unresolved");
    foreach (var x in missing.Take(80)) Console.WriteLine("   " + x);
}
return failures == 0 ? 0 : 1;

sealed class Resolver(Dictionary<string, byte[]> patched, params string[] dirs) : IAssemblyResolver
{
    readonly Dictionary<string, AssemblyDefinition> cache = new();
    public AssemblyDefinition Resolve(AssemblyNameReference n) => Resolve(n, new ReaderParameters());
    public AssemblyDefinition Resolve(AssemblyNameReference n, ReaderParameters p)
    {
        if (cache.TryGetValue(n.Name, out var a)) return a;
        p = new ReaderParameters { AssemblyResolver = this };
        if (patched.TryGetValue(n.Name, out var d)) return cache[n.Name] = AssemblyDefinition.ReadAssembly(new MemoryStream(d), p);
        foreach (var dir in dirs) { var f = Path.Combine(dir, n.Name + ".dll"); if (File.Exists(f)) return cache[n.Name] = AssemblyDefinition.ReadAssembly(f, p); }
        throw new AssemblyResolutionException(n);
    }
    public void Dispose() { }
}
