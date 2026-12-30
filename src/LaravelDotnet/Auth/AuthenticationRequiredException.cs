namespace LaravelDotnet.Auth;

public sealed class AuthenticationRequiredException() : InvalidOperationException("Unauthenticated.")
{
    public int Status => 401;
}
