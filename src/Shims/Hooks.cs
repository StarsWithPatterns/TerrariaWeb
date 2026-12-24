using System;
using Microsoft.Xna.Framework;

namespace TerrariaWeb;

/// <summary>Entry points the patched game calls; the loader fills in the browser side.</summary>
public static class Hooks
{
    public static Func<string> ReadClipboard = () => "";
    public static Action<string> WriteClipboard = _ => { };
    public static Action<string> OpenUrlHandler = _ => { };
    public static Action<string, string> ShowMessage = (t, m) => Console.Error.WriteLine($"{t}: {m}");

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> traced = new();
    /// <summary>Logs the first few calls of each traced method.</summary>
    public static void Trace(string name)
    {
        if (traced.AddOrUpdate(name, 1, (_, n) => n + 1) <= 2)
            Console.WriteLine($"trace {Environment.TickCount64 % 10000000} t{Environment.CurrentManagedThreadId} {name}");
    }

    /// <summary>Feeds typed characters to the game's text input class.</summary>
    public static void ListenForText(object ime) =>
        Microsoft.Xna.Framework.Input.TextInputEXT.TextInput += (Action<char>)ime.GetType()
            .GetMethod("OnCharCallback", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .CreateDelegate(typeof(Action<char>), ime);

    public static string GetClipboard() => ReadClipboard() ?? "";
    public static void SetClipboard(string text) => WriteClipboard(text ?? "");
    public static void OpenUrl(string url) => OpenUrlHandler(url);
    public static Rectangle GetWindowBounds(GameWindow window) => window.ClientBounds;
}
