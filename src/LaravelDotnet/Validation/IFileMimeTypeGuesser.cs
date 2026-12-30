namespace LaravelDotnet.Validation;

/// <summary>Detects a MIME type from file content. Implementations must leave the supplied stream open.</summary>
public interface IFileMimeTypeGuesser
{
    /// <summary>Returns the detected MIME type, or null when it cannot be determined. The stream starts at the file's beginning.</summary>
    string? GuessMimeType(Stream stream);
}
