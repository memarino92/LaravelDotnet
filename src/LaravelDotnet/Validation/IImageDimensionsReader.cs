namespace LaravelDotnet.Validation;

/// <summary>Image header dimensions, without applying EXIF orientation.</summary>
public readonly record struct ImageDimensions(long Width, long Height);

/// <summary>Reads raster dimensions from a stream positioned at its beginning; leaves it open.</summary>
public interface IImageDimensionsReader
{
    ImageDimensions? ReadDimensions(Stream stream);
}
