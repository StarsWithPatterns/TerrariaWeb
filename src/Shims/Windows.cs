// Inert stand-ins for the few desktop-only types the Windows build refers to.
using System;
using System.Drawing;

namespace System.Windows.Forms
{
    public enum FormWindowState { Normal, Minimized, Maximized }
    public enum FormBorderStyle { None, FixedSingle, Fixed3D, FixedDialog, Sizable, FixedToolWindow, SizableToolWindow }
    public enum DialogResult { None, OK, Cancel, Abort, Retry, Ignore, Yes, No }
    public enum MessageBoxButtons { OK, OKCancel, AbortRetryIgnore, YesNoCancel, YesNo, RetryCancel }
    public enum MessageBoxIcon { None = 0, Error = 16, Question = 32, Warning = 48, Information = 64 }

    public class Control
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public Size MinimumSize { get; set; }
        public Size ClientSize { get; set; }
        public Rectangle Bounds => new(0, 0, Width, Height);
        public void BringToFront() { }
        public void SendToBack() { }
        public static Control FromHandle(IntPtr handle) => new Form();
    }

    public class Form : Control
    {
        public static Form ActiveForm => null;
        public FormWindowState WindowState { get; set; }
        public FormBorderStyle FormBorderStyle { get; set; } = FormBorderStyle.Sizable;
        public Point Location { get; set; }
        public new Size ClientSize { get => base.ClientSize; set => base.ClientSize = value; }
        public void Activate() { }
    }

    public class Screen
    {
        static readonly Screen Only = new();
        public static Screen[] AllScreens => new[] { Only };
        public static Screen FromPoint(Point p) => Only;
        public Rectangle Bounds => new(0, 0, 1920, 1080);
        public Rectangle WorkingArea => Bounds;
        public string DeviceName => "Browser";
    }

    public struct Message
    {
        public IntPtr HWnd { get; set; }
        public int Msg { get; set; }
        public IntPtr WParam { get; set; }
        public IntPtr LParam { get; set; }
        public IntPtr Result { get; set; }
        public static Message Create(IntPtr hWnd, int msg, IntPtr w, IntPtr l) => new() { HWnd = hWnd, Msg = msg, WParam = w, LParam = l };
    }

    public interface IMessageFilter { bool PreFilterMessage(ref Message m); }

    public static class Application
    {
        public static event EventHandler ApplicationExit;
        public static void AddMessageFilter(IMessageFilter f) { }
        public static void RemoveMessageFilter(IMessageFilter f) { }
    }

    public static class Clipboard
    {
        public static void SetText(string s) => TerrariaWeb.Hooks.SetClipboard(s);
        public static string GetText() => TerrariaWeb.Hooks.GetClipboard();
    }

    public static class MessageBox
    {
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            TerrariaWeb.Hooks.ShowMessage(caption, text);
            return DialogResult.OK;
        }
    }
}

namespace System.Windows.Threading
{
    public class DispatcherOperation { }
    public class Dispatcher
    {
        public static Dispatcher CurrentDispatcher { get; } = new();
        public DispatcherOperation BeginInvoke(Delegate d, params object[] args) { d.DynamicInvoke(args); return new(); }
    }
}

namespace System.IO
{
    public class FileFormatException : FormatException { public FileFormatException(string m) : base(m) { } }
}

namespace System.Drawing
{
    public class Graphics { public static Graphics FromHwnd(IntPtr h) => new(); public IntPtr GetHdc() => IntPtr.Zero; }
    public abstract class Image : IDisposable
    {
        public void Save(string file, Imaging.ImageFormat format) => throw new PlatformNotSupportedException();
        public void Dispose() { }
    }
    public class Bitmap : Image
    {
        public Bitmap(int w, int h) { }
        public Imaging.BitmapData LockBits(Rectangle r, Imaging.ImageLockMode m, Imaging.PixelFormat f) => throw new PlatformNotSupportedException();
        public void UnlockBits(Imaging.BitmapData d) { }
    }
}

namespace System.Drawing.Imaging
{
    public class ImageFormat { public static ImageFormat Png { get; } = new(); }
    public class BitmapData { public IntPtr Scan0 { get; set; } }
    public enum ImageLockMode { ReadOnly = 1, WriteOnly, ReadWrite, UserInputBuffer }
    public enum PixelFormat { Format32bppArgb = 2498570, Format32bppPArgb = 925707 }
}

namespace Microsoft.Xna.Framework.Content.Pipeline
{
    // Only used by a developer feature that recompiles shaders at runtime.
    public enum TargetPlatform { Windows, Xbox360, WindowsPhone }
    public class OpaqueDataDictionary { }
    public class ExternalReference<T> { }
    public class ContentIdentity { }
    public abstract class ContentBuildLogger
    {
        public abstract void LogImportantMessage(string message, params object[] args);
        public abstract void LogMessage(string message, params object[] args);
        public abstract void LogWarning(string helpLink, ContentIdentity identity, string message, params object[] args);
    }
    public abstract class ContentProcessorContext
    {
        public abstract string BuildConfiguration { get; }
        public abstract string IntermediateDirectory { get; }
        public abstract ContentBuildLogger Logger { get; }
        public abstract string OutputDirectory { get; }
        public abstract string OutputFilename { get; }
        public abstract OpaqueDataDictionary Parameters { get; }
        public abstract TargetPlatform TargetPlatform { get; }
        public abstract Microsoft.Xna.Framework.Graphics.GraphicsProfile TargetProfile { get; }
        public abstract void AddDependency(string filename);
        public abstract void AddOutputFile(string filename);
        public abstract TOutput BuildAndLoadAsset<TInput, TOutput>(ExternalReference<TInput> s, string p, OpaqueDataDictionary d, string i);
        public abstract ExternalReference<TOutput> BuildAsset<TInput, TOutput>(ExternalReference<TInput> s, string p, OpaqueDataDictionary d, string i, string a);
        public abstract TOutput Convert<TInput, TOutput>(TInput input, string p, OpaqueDataDictionary d);
    }
    public abstract class ContentProcessor<TIn, TOut> { public abstract TOut Process(TIn input, ContentProcessorContext context); }
}
namespace Microsoft.Xna.Framework.Content.Pipeline.Graphics
{
    public class EffectContent { public string EffectCode { get; set; } }
}
namespace Microsoft.Xna.Framework.Content.Pipeline.Processors
{
    public class CompiledEffectContent { public byte[] GetEffectCode() => throw new PlatformNotSupportedException(); }
    public class EffectProcessor : ContentProcessor<Graphics.EffectContent, CompiledEffectContent>
    {
        public override CompiledEffectContent Process(Graphics.EffectContent i, ContentProcessorContext c) => throw new PlatformNotSupportedException();
    }
}
