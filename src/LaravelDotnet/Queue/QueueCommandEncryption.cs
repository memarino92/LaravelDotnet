using System.Reflection;
using LaravelDotnet.Encryption;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public interface IShouldBeEncrypted { }

internal static class QueueCommandEncryption
{
    internal static bool ShouldEncrypt(object command)
    {
        if (command is IShouldBeEncrypted) return true;
        var type = command.GetType();
        return Arr.Truthy(type.GetProperty("ShouldBeEncrypted", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command)
            ?? type.GetField("ShouldBeEncrypted", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command));
    }

    internal static string Decrypt(string payload, IEncrypter? encrypter)
    {
        if (encrypter is null) throw new InvalidOperationException("Unable to extract job payload.");
        return encrypter.Decrypt(payload) is string body ? body : throw new DecryptException("The encrypted queue command did not contain a string.");
    }

    internal static IQueueCommandSnapshot Protect(IQueueCommandSnapshot snapshot, IEncrypter encrypter) => new EncryptedSnapshot(snapshot, encrypter);

    // Managed snapshots restore objects from their captured state. Authenticate their public body
    // before using that state, without turning payload type names into executable CLR types.
    private sealed class EncryptedSnapshot(IQueueCommandSnapshot source, IEncrypter encrypter) : IServiceAwareQueueCommandSnapshot
    {
        public Type CommandType => source.CommandType;
        public string Body { get; } = encrypter.Encrypt(source.Body);
        private void Authenticate(IEncrypter current)
        {
            if (!string.Equals(Decrypt(Body, current), source.Body, StringComparison.Ordinal)) throw new DecryptException("The encrypted queue command does not match its captured snapshot.");
        }
        public object Restore() { Authenticate(encrypter); return source.Restore(); }
        public object Restore(IServiceProvider services)
        {
            Authenticate(services.GetService<IEncrypter>() ?? encrypter);
            return source is IServiceAwareQueueCommandSnapshot scoped ? scoped.Restore(services) : source.Restore();
        }
    }
}
