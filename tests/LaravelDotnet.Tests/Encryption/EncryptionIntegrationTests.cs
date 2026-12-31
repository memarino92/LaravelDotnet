using LaravelDotnet.Encryption;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Encryption;

public sealed class EncryptionIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FluentEncryptionPreservesRawBytesAndSubclassFactories(bool serialize)
    {
        var encrypter = new Encrypter(new byte[16]);
        var input = new byte[] { 0xff, 0, 0xc0, 0x80 };
        var source = new DerivedStringable(input);
        var ciphertext = Assert.IsType<DerivedStringable>(source.Encrypt(encrypter, serialize));
        Assert.True(Encrypter.AppearsEncrypted(ciphertext.Value()));
        var plaintext = Assert.IsType<DerivedStringable>(ciphertext.Decrypt(encrypter, serialize));
        Assert.Equal(input, plaintext.ToBytes()); Assert.Equal(input, source.ToBytes());
        Assert.NotSame(source, ciphertext); Assert.NotSame(ciphertext, plaintext);
    }
    [Fact]
    public async Task EncrypterScopesRestoreAfterFailuresAndIsolateChildFlows()
    {
        var parent = new Encrypter(Enumerable.Repeat((byte)'a', 16).ToArray());
        var previous = Crypt.SetEncrypter(parent);
        try
        {
            var values = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => Task.Run(async () =>
            {
                Assert.Same(parent, Crypt.GetEncrypter());
                var child = new Encrypter(Enumerable.Repeat((byte)(index + 1), 16).ToArray());
                return await Crypt.WithEncrypterAsync(child, async () =>
                {
                    var encrypted = Str.Of("foo").Encrypt(); await Task.Yield();
                    Assert.Same(child, Crypt.GetEncrypter()); return encrypted.Decrypt().Value();
                });
            })));
            Assert.All(values, value => Assert.Equal("foo", value)); Assert.Same(parent, Crypt.GetEncrypter());
            var failure = new InvalidOperationException("scope failure");
            Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => Crypt.WithEncrypter<int>(new Encrypter(new byte[16]), () => throw failure)));
            Assert.Same(parent, Crypt.GetEncrypter());
        }
        finally { Crypt.SetEncrypter(previous); }
    }
    [Fact]
    public async Task MiddlewareResolvesTheRequestEncrypterAndRestoresTheOuterScope()
    {
        var requestEncrypter = new Encrypter(Enumerable.Repeat((byte)'b', 16).ToArray());
        using var services = new ServiceCollection().AddLogging().AddLaravelEncryption(requestEncrypter).BuildServiceProvider();
        var application = new ApplicationBuilder(services);
        string? payload = null;
        application.UseLaravelEncryption();
        application.Run(context => { payload = Str.Of("request value").Encrypt().Value(); return Task.CompletedTask; });
        var outer = new Encrypter(Enumerable.Repeat((byte)'a', 16).ToArray());
        var previous = Crypt.SetEncrypter(outer);
        try
        {
            await application.Build()(new DefaultHttpContext { RequestServices = services });
            Assert.Equal("request value", requestEncrypter.DecryptString(payload!)); Assert.Same(outer, Crypt.GetEncrypter());
            Assert.Same(requestEncrypter, services.GetRequiredService<IStringEncrypter>());
        }
        finally { Crypt.SetEncrypter(previous); }
    }
    private sealed class DerivedStringable(ReadOnlySpan<byte> value) : Stringable(value)
    {
        protected override Stringable New(ReadOnlySpan<byte> value) => new DerivedStringable(value);
    }
}
