using LaravelDotnet.Database.Eloquent;
using System.Reflection;

namespace LaravelDotnet.Queue;

/// <summary>Converts direct queueable property values to model identifiers.</summary>
public sealed class ModelIdentifierSerializer(MorphMap? morphMap = null)
{
    private ModelIdentifier Alias(ModelIdentifier identifier)
    {
        if (identifier.Class is not null) identifier.MorphAlias = morphMap?.GetMorphAlias(identifier.Class);
        return identifier;
    }
    public IReadOnlyDictionary<string, object?> SerializeProperties(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = new Dictionary<string, object?>(StringComparer.Ordinal); var type = command.GetType();
        for (var owner = type; owner is not null; owner = owner.BaseType)
        {
            foreach (var field in owner.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.IsDefined(typeof(NonSerializedAttribute), false)) continue;
                var property = BackingProperty(field);
                if (!Visible(field, type, property)) continue;
                var name = property?.Name ?? field.Name;
                var isPrivate = property?.GetMethod?.IsPrivate ?? field.IsPrivate;
                var isPublic = property?.GetMethod?.IsPublic ?? field.IsPublic;
                var key = isPrivate ? "\0" + type.FullName + "\0" + name : isPublic ? name : "\0*\0" + name;
                var relations = !type.IsDefined(typeof(WithoutRelationsAttribute), true) && !field.IsDefined(typeof(WithoutRelationsAttribute), true) && property?.IsDefined(typeof(WithoutRelationsAttribute), true) != true;
                result.TryAdd(key, Serialize(field.GetValue(command), relations));
            }
        }
        return result;
    }
    internal static PropertyInfo? BackingProperty(FieldInfo field) => field.Name.StartsWith('<') && field.Name.Contains('>')
        ? field.DeclaringType?.GetProperty(field.Name[1..field.Name.IndexOf('>')], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
    internal static bool Visible(FieldInfo field, Type type, PropertyInfo? property) => field.DeclaringType == type || !(property?.GetMethod?.IsPrivate ?? field.IsPrivate);
    public object? Serialize(object? value, bool withRelations = true)
    {
        if (value is IQueueableCollection collection)
            return Alias(new ModelIdentifier(collection.GetQueueableClass(), collection.GetQueueableIds().ToArray(),
                withRelations ? collection.GetQueueableRelations() : [], collection.GetQueueableConnection())
                .UseCollectionClass(value.GetType() == typeof(ModelCollection) ? null : value.GetType()));
        if (value is IQueueableEntity entity)
            return Alias(new ModelIdentifier(value.GetType(), entity.GetQueueableId(),
                withRelations ? entity.GetQueueableRelations() : [], entity.GetQueueableConnection()));
        return value;
    }
}
