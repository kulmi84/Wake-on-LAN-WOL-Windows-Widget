using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Windows.Widgets.Providers;
using WinRT;

[assembly: SupportedOSPlatform("windows10.0.19041")]

static class Program
{
    // Must match com:Class Id and CreateInstance ClassId in Package\AppxManifest.xml.
    static readonly Guid ProviderId = new("7c3e9a52-4b1d-4f6e-9a8c-2d5b61e0f3a7");

    // One executable, two roles: Windows starts it with --widget-provider for the widget board,
    // every other start (Start menu, the widget's "Manage devices" action) opens the settings window.
    static int Main(string[] args)
    {
        if (args.Any(arg => arg is "--widget-provider" or "-Embedding" or "/Embedding"))
        {
            RunProvider();
            return 0;
        }
        if (args.Contains("--self-test")) return SelfTest.Run();
        int preview = Array.IndexOf(args, "--render-preview");
        if (preview >= 0) return PreviewImage.Run(preview + 1 < args.Length ? args[preview + 1] : "Assets");

        int exitCode = 0;
        var ui = new Thread(() => exitCode = SettingsApp.Run());
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        return exitCode;
    }

    static void RunProvider()
    {
        WidgetDiagnostics.Record("Provider process started");
        Marshal.ThrowExceptionForHR(CoInitializeEx(IntPtr.Zero, 0));
        try
        {
            ComWrappersSupport.InitializeComWrappers();
            var factory = new WidgetFactory();
            Marshal.ThrowExceptionForHR(CoRegisterClassObject(in ProviderId, factory, 4, 1, out uint cookie));
            WidgetDiagnostics.Record("Provider COM class registered");
            factory.Provider.StartRecovery();
            try { Thread.Sleep(Timeout.Infinite); }
            finally
            {
                CoRevokeClassObject(cookie);
                GC.KeepAlive(factory);
            }
        }
        finally { CoUninitialize(); }
    }

    [DllImport("ole32.dll")]
    static extern int CoInitializeEx(IntPtr reserved, uint flags);

    [DllImport("ole32.dll")]
    static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    static extern int CoRegisterClassObject(in Guid id, [MarshalAs(UnmanagedType.IUnknown)] object factory,
        uint context, uint flags, out uint cookie);

    [DllImport("ole32.dll")]
    static extern int CoRevokeClassObject(uint cookie);
}

[ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IClassFactory
{
    [PreserveSig]
    int CreateInstance(IntPtr outer, in Guid iid, out IntPtr result);

    [PreserveSig]
    int LockServer([MarshalAs(UnmanagedType.Bool)] bool locked);
}

[ComVisible(true)]
sealed class WidgetFactory : IClassFactory
{
    readonly WidgetProvider provider = new();

    internal WidgetProvider Provider => provider;

    public int CreateInstance(IntPtr outer, in Guid iid, out IntPtr result)
    {
        result = IntPtr.Zero;
        if (outer != IntPtr.Zero) return unchecked((int)0x80040110);
        IntPtr pointer = IntPtr.Zero;
        try
        {
            pointer = MarshalInspectable<IWidgetProvider>.FromManaged(provider);
            int status = Marshal.QueryInterface(pointer, in iid, out result);
            WidgetDiagnostics.Record($"COM CreateInstance returned 0x{status:X8}");
            return status;
        }
        catch (Exception error)
        {
            WidgetDiagnostics.Record("COM CreateInstance failed", error);
            return Marshal.GetHRForException(error);
        }
        finally { if (pointer != IntPtr.Zero) Marshal.Release(pointer); }
    }

    public int LockServer(bool locked) => 0;
}

static class WidgetDiagnostics
{
    static readonly object gate = new();

    internal static void Record(string step, Exception? error = null)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(DeviceStore.Folder);
                string path = Path.Combine(DeviceStore.Folder, "widget-diagnostics.log");
                if (new FileInfo(path) is { Exists: true, Length: > 65536 }) File.WriteAllText(path, "");
                string detail = error == null ? "" : $" {error.GetType().Name} 0x{error.HResult:X8} {error.Message}";
                File.AppendAllText(path, $"{DateTime.UtcNow:O} {step}{detail}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

static class UiText
{
    // WOL_LANG=en or =de overrides the Windows language, for screenshots of the other language.
    internal static readonly bool English = Environment.GetEnvironmentVariable("WOL_LANG") is { Length: > 0 } language
        ? language != "de"
        : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "de";

    internal static string Get(string german, string english) => English ? english : german;
}
