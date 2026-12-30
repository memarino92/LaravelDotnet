namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    // Supply unexpanded parameters to application replacers, including when no inline template is configured.
    private static string? DefaultTemplate(Check check, Field field, ValidationRun run)
    {
        var numeric = run.IsNumeric(field);
        var unit = numeric ? "" : field.File ? " kilobytes" : field.Array ? " items" : " characters";
        var suffix = check.Kind switch
        {
            Rule.SizeCheck => check.Size!.Name switch
            {
                "digits" => "must be :digits digits.",
                "min_digits" => "must have at least :min digits.",
                "max_digits" => "must not have more than :max digits.",
                "digits_between" => "must be between :min and :max digits.",
                "min" when field.Array && !numeric => "must have at least :min items.",
                "max" when field.Array && !numeric => "must not have more than :max items.",
                "size" when field.Array && !numeric => "must contain :size items.",
                "between" when field.Array && !numeric => "must have between :min and :max items.",
                "min" => $"must be at least :min{unit}.",
                "max" => $"must not be greater than :max{unit}.",
                "between" => $"must be between :min and :max{unit}.",
                _ => $"must be :size{unit}."
            },
            Rule.Extensions => "must have one of the following extensions: :values.",
            Rule.Mimes or Rule.Mimetypes => "must be a file of type: :values.",
            Rule.Image => "must be an image.",
            Rule.Dimensions => "has invalid image dimensions.",
            Rule.Encoding => "must be encoded in :encoding.",
            Rule.Decimal => "must have :decimal decimal places.",
            Rule.DateFormat => "must match the format :format.",
            Rule.DateEquals => "must be a date equal to :date.",
            Rule.BeforeDate => "must be a date before :date.",
            Rule.BeforeOrEqualDate => "must be a date before or equal to :date.",
            Rule.AfterDate => "must be a date after :date.",
            Rule.AfterOrEqualDate => "must be a date after or equal to :date.",
            Rule.MultipleOf => "must be a multiple of :value.",
            Rule.Affix => $"must {(check.Name.StartsWith("doesnt", StringComparison.Ordinal) ? "not " : "")}{(check.Name.Contains("start", StringComparison.Ordinal) ? "start" : "end")} with one of the following: :values.",
            Rule.DoesntContain => "must not contain any of the following: :values.",
            Rule.ArrayKeys => "must only contain the following keys: :values.",
            Rule.RequiredArrayKeys => "must contain entries for: :values.",
            Rule.InArrayKeys => "must contain at least one of the following keys: :values.",
            Rule.InArray => "must exist in :other.",
            Rule.Same => "must match :other.",
            Rule.Different => "and :other must be different.",
            Rule.RequiredWith or Rule.PresentWith => check.Kind == Rule.RequiredWith ? "is required when :values is present." : "must be present when :values is present.",
            Rule.RequiredWithAll or Rule.PresentWithAll => check.Kind == Rule.RequiredWithAll ? "is required when :values are present." : "must be present when :values are present.",
            Rule.RequiredWithout => "is required when :values is not present.",
            Rule.RequiredWithoutAll => "is required when none of :values are present.",
            Rule.MissingWith => "must be missing when :values is present.",
            Rule.MissingWithAll => "must be missing when :values are present.",
            Rule.Prohibits => "prohibits :values from being present.",
            Rule.RequiredIfAccepted or Rule.RequiredIfDeclined or Rule.ProhibitedIfAccepted or Rule.ProhibitedIfDeclined =>
                $"is {(check.Kind is Rule.RequiredIfAccepted or Rule.RequiredIfDeclined ? "required" : "prohibited")} when :other is {(check.Kind is Rule.RequiredIfAccepted or Rule.ProhibitedIfAccepted ? "accepted" : "declined")}.",
            Rule.Gt or Rule.Gte or Rule.Lt or Rule.Lte => field.Array && !numeric ? check.Kind switch
            {
                Rule.Gt => "must have more than :value items.", Rule.Gte => "must have :value items or more.",
                Rule.Lt => "must have less than :value items.", _ => "must not have more than :value items."
            } : $"must be {check.Kind switch { Rule.Gt => "greater than", Rule.Gte => "greater than or equal to", Rule.Lt => "less than", _ => "less than or equal to" }} :value{(numeric ? "" : " characters")}.",
            _ => null
        };
        if (check.Condition is not null)
        {
            var verb = check.Kind switch
            {
                Rule.RequiredIf or Rule.RequiredUnless => "is required", Rule.ProhibitedIf or Rule.ProhibitedUnless => "is prohibited",
                Rule.PresentIf or Rule.PresentUnless => "must be present", Rule.MissingIf or Rule.MissingUnless => "must be missing",
                Rule.AcceptedIf => "must be accepted", _ => "must be declined"
            };
            suffix = check.Kind is Rule.RequiredUnless or Rule.ProhibitedUnless ? $"{verb} unless :other is in :values." :
                $"{verb} {(check.Kind is Rule.PresentUnless or Rule.MissingUnless ? "unless" : "when")} :other is :value.";
        }
        return suffix is null ? null : "The :attribute field " + suffix;
    }
}
