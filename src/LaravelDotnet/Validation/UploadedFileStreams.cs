using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

internal static class UploadedFileStreams
{
    internal static T Read<T>(IFormFile file, Func<Stream, T> read)
    {
        using var stream = file.OpenReadStream();
        var position = stream.CanSeek ? stream.Position : (long?)null;
        try
        {
            if (position is not null) stream.Position = 0;
            return read(stream);
        }
        finally { if (position is not null) stream.Position = position.Value; }
    }
}
