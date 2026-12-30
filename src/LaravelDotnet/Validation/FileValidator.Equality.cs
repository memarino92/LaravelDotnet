using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

internal sealed partial class FilePolicy
{
    private static string? NativeFieldEqualityError(string name, object? value, string[] parameters, bool defaultConfirmation, JsonFieldValidationContext context)
    {
        if (name != "confirmed" && parameters.Length == 0) throw new ArgumentException($"Validation rule {name} requires at least 1 parameters.");
        if (name == "confirmed")
        {
            var reference = defaultConfirmation ? context.NativeAttribute + "_confirmation" : parameters[0];
            return StrictNativeEqual(value, context.GetNativeValue(reference)) ? null : "The :attribute confirmation does not match.";
        }
        if (name == "same") return StrictNativeEqual(value, context.GetNativeValue(parameters[0])) ? null : "The :attribute field must match :other.";
        return parameters.Any(reference => context.HasNativeValue(reference) && StrictNativeEqual(value, context.GetNativeValue(reference)))
            ? "The :attribute field and :other must be different." : null;
    }

    internal static bool StrictNativeEqual(object? left, object? right)
    {
        left = NativePlain(left); right = NativePlain(right);
        if (Arr.Accessible(left) || Arr.Accessible(right))
        {
            if (!Arr.Accessible(left) || !Arr.Accessible(right)) return false;
            var first = Arr.Entries(left!).ToArray(); var second = Arr.Entries(right!).ToArray();
            return first.Length == second.Length && first.Zip(second).All(pair => pair.First.Key == pair.Second.Key && StrictNativeEqual(pair.First.Value, pair.Second.Value));
        }
        if (left is not null && !left.GetType().IsValueType && left is not string || right is not null && !right.GetType().IsValueType && right is not string)
            return ReferenceEquals(left, right);
        return Arr.ValuesEqual(left, right, strict: true);
    }
}
