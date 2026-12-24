using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Loader;
using Microsoft.Xna.Framework;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

namespace TerrariaWeb;

/// <summary>Runs in the page: patches the player's Terraria.exe, then starts it.</summary>
public static partial class Program
{
    const string GameDir = "/data/game", SaveRoot = "/data/saves";

    [DllImport("native")] static extern int tw_mount_storage();

    [JSImport("status", "host")] internal static partial void Status(string text);
    [JSImport("fail", "host")] internal static partial void Fail(string title, string text);
    [JSImport("openUrl", "host")] internal static partial void OpenUrl(string url);
    [JSImport("setClipboard", "host")] internal static partial void SetClipboard(string text);

    static Dictionary<string, byte[]> patched = new();
    static readonly Dictionary<string, Assembly> loaded = new();
    static string clipboard = "";

    static void Main() { }

    [JSExport]
    internal static Task Prepare(string trace) => Task.Run(() =>
    {
        int r = tw_mount_storage();
        if (r != 0) throw new IOException($"Could not open browser storage ({r}).");
        Directory.CreateDirectory(SaveRoot);

        // FNA resolves "Content" against the base path; the game writes logs to the working directory.
        Environment.SetEnvironmentVariable("FNA_PLATFORM_BACKEND", "SDL3");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", SaveRoot);
        Environment.SetEnvironmentVariable("HOME", SaveRoot);
        Directory.SetCurrentDirectory(GameDir);
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", GameDir + "/");

        AssetPack.Open(GameDir);
        var patcher = new GamePatcher(ReadOwnAssembly("TerrariaWeb.Shims"), Console.WriteLine);
        patcher.Trace = trace.Split(',', StringSplitOptions.RemoveEmptyEntries);
        // The game hides many errors; show each kind once when tracing.
        var seen = new HashSet<string>();
        if (trace != "") AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
        {
            lock (seen) if (!seen.Add(e.Exception.GetType().Name + e.Exception.Message)) return;
            Console.WriteLine($"hidden {e.Exception.GetType().Name}: {e.Exception.Message}\n{Environment.StackTrace}");
        };
        var loose = new[] { "OpenNAT.dll" }.Select(f => Path.Combine(GameDir, f)).Where(File.Exists).Select(File.ReadAllBytes).ToList();
        patched = patcher.Patch(File.ReadAllBytes(Path.Combine(GameDir, "Terraria.exe")), loose);

        AssemblyLoadContext.Default.Resolving += (_, name) => Load(name.Name!);
    });

    /// <summary>The shims are embedded as a resource too: assembly files are not readable at run time here.</summary>
    static byte[] ReadOwnAssembly(string name)
    {
        using var s = typeof(Program).Assembly.GetManifestResourceStream(name + ".dll")!;
        var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    static Assembly? Load(string name)
    {
        lock (loaded)
        {
            if (loaded.TryGetValue(name, out var a)) return a;
            if (!patched.Remove(name, out var data)) return null;
            return loaded[name] = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(data));
        }
    }

    [JSExport]
    internal static Task Start()
    {
        Hooks.ReadClipboard = () => clipboard;
        Hooks.WriteClipboard = s => { clipboard = s; SetClipboard(s); };
        Hooks.OpenUrlHandler = OpenUrl;
        Hooks.ShowMessage = Fail;

        var game = Load("Terraria")!;
        try
        {
            game.GetType("Terraria.Program")!
                .GetMethod("LaunchGame", BindingFlags.Public | BindingFlags.Static)!
                .Invoke(null, new object[] { Array.Empty<string>(), false });
        }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        return Task.CompletedTask;
    }

    [JSExport]
    internal static Task Paste(string text) { clipboard = text; return Task.CompletedTask; }

    static bool typing;
    static (int W, int H)? pendingSize;
    static Action<int, int>? setResolution;

    /// <summary>Asks the game to match the size of the page.</summary>
    [JSExport]
    internal static Task Resize(int width, int height) { pendingSize = (width, height); return Task.CompletedTask; }

    /// <summary>One animation frame. Returns false once the player quits.</summary>
    [JSExport]
    internal static Task<bool> Frame()
    {
        var game = Game.BrowserInstance;
        if (game == null) return Task.FromResult(false);
        if (!typing && game.Window.Handle != IntPtr.Zero)
        {
            typing = true;
            Microsoft.Xna.Framework.Input.TextInputEXT.WindowHandle = game.Window.Handle;
            Microsoft.Xna.Framework.Input.TextInputEXT.StartTextInput();
        }
        if (pendingSize is { } size)
        {
            pendingSize = null;
            setResolution ??= game.GetType().GetMethod("SetResolution", BindingFlags.Public | BindingFlags.Static, new[] { typeof(int), typeof(int) })?.CreateDelegate<Action<int, int>>();
            setResolution?.Invoke(size.W, size.H);
        }
        game.RunOneFrame();
        return Task.FromResult(game.BrowserRunning);
    }
}
