namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereNot<TOther>(ModelQuery<TOther> query, object? value) where TOther : Model, new() => WhereNot(ScalarModelSource(query), value);
    public ModelQuery<T> WhereNot<TOther>(ModelQuery<TOther> query, string comparison, object? value) where TOther : Model, new() => WhereNot(ScalarModelSource(query), comparison, value);
    public ModelQuery<T> OrWhereNot<TOther>(ModelQuery<TOther> query, object? value) where TOther : Model, new() => OrWhereNot(ScalarModelSource(query), value);
    public ModelQuery<T> OrWhereNot<TOther>(ModelQuery<TOther> query, string comparison, object? value) where TOther : Model, new() => OrWhereNot(ScalarModelSource(query), comparison, value);
}
