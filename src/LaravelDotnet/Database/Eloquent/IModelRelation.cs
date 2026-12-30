using LaravelDotnet.Events;

namespace LaravelDotnet.Database.Eloquent;

public interface IModelRelation
{
    EventDispatcher? EventDispatcher { get; set; }
    object? GetResults();
    int? Touch();
}

internal interface INamedModelRelation
{
    void SetRelationName(string name);
}
