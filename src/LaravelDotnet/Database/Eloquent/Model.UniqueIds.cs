using System.Globalization;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public virtual bool UsesUniqueIds => false;
    public virtual IReadOnlyCollection<string> UniqueIds => [];
    public virtual string? NewUniqueId() => null;

    public Model SetUniqueIds()
    {
        foreach (var column in UniqueIds)
        {
            ArgumentException.ThrowIfNullOrEmpty(column);
            if (IsEmptyUniqueId(GetAttribute(column))) SetAttribute(column, NewUniqueId());
        }
        return this;
    }

    private static bool IsEmptyUniqueId(object? value) => value is null or false or "" or "0"
        || value is System.Collections.ICollection { Count: 0 }
        || (value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
            && Convert.ToDouble(value, CultureInfo.InvariantCulture) == 0);
}
