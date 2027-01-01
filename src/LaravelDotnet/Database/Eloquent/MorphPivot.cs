namespace LaravelDotnet.Database.Eloquent;

/// <summary>A pivot whose queue identity also includes its morph discriminator.</summary>
public class MorphPivot : Pivot
{
    protected override bool UsesMorphIdentity => true;
    public MorphPivot SetMorphType(string name) { MorphType = name; return this; }
    public MorphPivot SetMorphClass(string discriminator) { MorphDiscriminator = discriminator; return this; }
}
