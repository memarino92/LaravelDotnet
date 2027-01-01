namespace LaravelDotnet.Queue;

/// <summary>Performs preparation before pending dispatch; only false suppresses submission.</summary>
public interface IPreparesForDispatch { object? PrepareForDispatch(); }
