namespace LaravelDotnet.Database;

public sealed class RecordNotFoundException() : InvalidOperationException("No record found for the given query.");
