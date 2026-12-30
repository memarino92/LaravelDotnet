using System.Buffers;
using System.Runtime.InteropServices;
using Joveler.FileMagician;

namespace LaravelDotnet.Validation;

/// <summary>Detects content using the libmagic 5.45 database supplied by Joveler.FileMagician.</summary>
public sealed class LibmagicFileMimeTypeGuesser : IFileMimeTypeGuesser
{
    public static LibmagicFileMimeTypeGuesser Instance { get; } = new();
    private static readonly Lazy<byte[]> Database = new(Initialize);

    public string? GuessMimeType(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        // A cookie belongs to this invocation: libmagic cookies are not thread-safe.
        var database = Database.Value;
        using var magic = Magic.Open(MagicFlags.MimeType);
        magic.LoadMagicBuffer(database, 0, database.Length);
        var limit = checked((int)magic.GetParam(MagicParam.BytesMax));
        var buffer = ArrayPool<byte>.Shared.Rent(limit);
        try
        {
            var read = 0;
            while (read < limit)
            {
                var count = stream.Read(buffer, read, limit - read);
                if (count == 0) break;
                read += count;
            }
            return magic.CheckBuffer(buffer, 0, read);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static byte[] Initialize()
    {
        var os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "osx" : "unsupported";
        var architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var library = os == "win" ? "libmagic-1.dll" : os == "linux" ? "libmagic.so" : "libmagic.dylib";
        var directories = new[] { AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "runtimes", os + "-" + architecture, "native") }
            .Concat(((string?)AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        var path = directories.Select(directory => Path.Combine(directory, library)).FirstOrDefault(File.Exists);
        if (path is null)
            throw new PlatformNotSupportedException("The bundled libmagic library is unavailable for this deployment. Configure FileValidationOptions.MimeTypeGuesser with a supported content detector.");
        Magic.GlobalInit(path);
        // Embed the database because dependency contentFiles do not propagate to NuGet consumers.
        using var source = typeof(LibmagicFileMimeTypeGuesser).Assembly.GetManifestResourceStream("LaravelDotnet.Validation.MagicDatabase")!;
        using var target = new MemoryStream();
        source.CopyTo(target);
        return target.ToArray();
    }
}
