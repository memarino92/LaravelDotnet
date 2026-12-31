namespace LaravelDotnet.Validation;

internal interface INativeValidationRule
{
    JsonValidationRule SnapshotNativeRule();
}
