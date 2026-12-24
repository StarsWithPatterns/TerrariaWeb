// Browser stand-ins for sockets, processes and the registry. Web pages have no raw
// sockets, so objects can be created but every connection attempt fails cleanly.
using System;
using System.IO;

namespace System.Net.Sockets
{
    static class NoSockets { public static Exception Error() => new SocketException((int)SocketError.OperationNotSupported); }

    public class TcpClient : IDisposable
    {
        public bool NoDelay { get; set; }
        public Socket Client => null;
        public bool Connected => false;
        public void Connect(IPAddress address, int port) => throw NoSockets.Error();
        public NetworkStream GetStream() => throw NoSockets.Error();
        public void Close() { }
        public void Dispose() { }
    }

    public class TcpListener
    {
        public TcpListener(IPAddress address, int port) { }
        public void Start() => throw NoSockets.Error();
        public void Stop() { }
        public TcpClient AcceptTcpClient() => throw NoSockets.Error();
    }

    public class UdpClient : IDisposable
    {
        public UdpClient(AddressFamily family) => throw NoSockets.Error();
        public UdpClient(IPEndPoint local) => throw NoSockets.Error();
        public bool ExclusiveAddressUse { get; set; }
        public bool EnableBroadcast { get; set; }
        public Socket Client => null;
        public byte[] Receive(ref IPEndPoint from) => throw NoSockets.Error();
        public int Send(byte[] data, int length, IPEndPoint to) => throw NoSockets.Error();
        public void Close() { }
        public void Dispose() { }
    }
}

namespace System.Diagnostics
{
    public enum ProcessPriorityClass { Normal = 32, Idle = 64, High = 128, RealTime = 256, BelowNormal = 16384, AboveNormal = 32768 }

    public class ProcessStartInfo
    {
        public ProcessStartInfo() { }
        public ProcessStartInfo(string file) => FileName = file;
        public ProcessStartInfo(string file, string arguments) { FileName = file; Arguments = arguments; }
        public string FileName { get; set; } = "";
        public string Arguments { get; set; } = "";
        public bool UseShellExecute { get; set; }
        public bool CreateNoWindow { get; set; }
        public bool RedirectStandardOutput { get; set; }
        public bool RedirectStandardInput { get; set; }
    }

    public class Process : IDisposable
    {
        public static Process GetCurrentProcess() => new();
        public ProcessStartInfo StartInfo { get; set; } = new();
        public ProcessPriorityClass PriorityClass { get; set; } = ProcessPriorityClass.Normal;
        public string ProcessName => "Terraria";
        public int Id => 1;
        public IntPtr Handle => IntPtr.Zero;
        public bool HasExited => true;
        public StreamReader StandardOutput => StreamReader.Null;
        public StreamWriter StandardInput => StreamWriter.Null;
        public bool Start()
        {
            string target = StartInfo.FileName.Trim('"');
            if (target.StartsWith("http://") || target.StartsWith("https://")) { TerrariaWeb.Hooks.OpenUrl(target); return true; }
            throw new PlatformNotSupportedException("Other programs cannot be started from a browser.");
        }
        public static Process Start(ProcessStartInfo info) { var p = new Process { StartInfo = info }; p.Start(); return p; }
        public static Process Start(string file) => Start(new ProcessStartInfo(file));
        public static Process Start(string file, string arguments) => Start(new ProcessStartInfo(file, arguments));
        public void Kill() { }
        public void WaitForExit() { }
        public void Dispose() { }
    }
}

namespace Microsoft.Win32
{
    public class RegistryKey : IDisposable
    {
        public RegistryKey CreateSubKey(string name) => this;
        public RegistryKey OpenSubKey(string name) => null;
        public object GetValue(string name) => null;
        public void Dispose() { }
    }
    public static class Registry { public static readonly RegistryKey CurrentUser = new(), LocalMachine = new(); }
}
