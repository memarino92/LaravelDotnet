namespace LaravelDotnet.Database.Eloquent;

public sealed class MassAssignmentException(string message) : InvalidOperationException(message);
