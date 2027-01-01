using System.Reflection;
using System.Runtime.InteropServices;

namespace LaravelDotnet.Support;

internal static class IcuTransliteration
{
    private static readonly Lazy<Engine> Backend = new(() => new Engine());
    private static readonly Lazy<Engine> LatinBackend = new(() => new Engine("Any-Latin"));
    internal static string Transform(string value) => Backend.Value.Transform(value);
    internal static string TransformLatin(string value) => LatinBackend.Value.Transform(value);

    private sealed class Engine
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate nint Open(nint id, int length, int direction, nint rules, int rulesLength, nint parseError, ref int status);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void Apply(nint transform, nint text, ref int length, int capacity, int start, ref int limit, ref int status);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void Close(nint transform);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void Version([Out] byte[] version);

        private readonly Apply apply;
        private readonly TransformHandle transform;
        private readonly object sync = new();
        // Keep the libraries loaded for the lifetime of the delegates and native handles.
        private readonly nint data;
        private readonly nint common;
        private readonly nint international;
        internal Engine(string id = "NFKC; [:Nonspacing Mark:] Remove; NFKC; Any-Latin; Latin-ASCII;")
        {
            var assembly = typeof(IcuTransliteration).Assembly;
            data = Load(assembly, "icudt77.dll", "libicudata.so.77.1", "libicudata.77.1.dylib");
            common = Load(assembly, "icuuc77.dll", "libicuuc.so.77.1", "libicuuc.77.1.dylib");
            international = Load(assembly, "icuin77.dll", "libicui18n.so.77.1", "libicui18n.77.1.dylib");
            var version = new byte[4];
            Export<Version>(common, "u_getVersion")(version);
            if (version[0] != 77 || version[1] != 1) throw new InvalidOperationException("Transliteration requires the packaged ICU 77.1 runtime.");
            apply = Export<Apply>(international, "utrans_transUChars");
            var open = Export<Open>(international, "utrans_openU");
            var close = Export<Close>(international, "utrans_close");
            var nativeId = Marshal.StringToHGlobalUni(id);
            try
            {
                var status = 0;
                var handle = open(nativeId, id.Length, 0, 0, 0, 0, ref status);
                if (status > 0 || handle == 0) { if (handle != 0) close(handle); throw new InvalidOperationException($"ICU could not create the transliterator (status {status})."); }
                transform = new TransformHandle(handle, close);
            }
            finally { Marshal.FreeHGlobal(nativeId); }
        }
        private static nint Load(Assembly assembly, string windows, string linux, string macos)
        {
            var name = OperatingSystem.IsWindows() ? windows : OperatingSystem.IsMacOS() ? macos : linux;
            return NativeLibrary.Load(name, assembly, DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.SafeDirectories);
        }
        private static T Export<T>(nint library, string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name + "_77"));
        internal string Transform(string value)
        {
            lock (sync)
            {
                var capacity = checked(Math.Max(32, value.Length + 1));
                while (true)
                {
                    var buffer = Marshal.AllocHGlobal(checked(capacity * sizeof(char)));
                    try
                    {
                        Marshal.Copy(value.ToCharArray(), 0, buffer, value.Length);
                        var length = value.Length; var limit = length; var status = 0;
                        apply(transform.DangerousGetHandle(), buffer, ref length, capacity, 0, ref limit, ref status);
                        GC.KeepAlive(transform);
                        if (status == 15) { capacity = checked(Math.Max(capacity * 2, length + 1)); continue; }
                        if (status > 0) throw new InvalidOperationException($"ICU transliteration failed (status {status}).");
                        return Marshal.PtrToStringUni(buffer, length)!;
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                }
            }
        }
        private sealed class TransformHandle : SafeHandle
        {
            private readonly Close close;
            internal TransformHandle(nint value, Close close) : base(0, true) { this.close = close; SetHandle(value); }
            public override bool IsInvalid => handle == 0;
            protected override bool ReleaseHandle() { close(handle); return true; }
        }
    }
}
