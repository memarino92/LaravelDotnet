using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class RequestFileTests
{
    [Fact]
    public async Task ReadsUploadedFilesAndNestedGroups()
    {
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new ByteArrayContent([42]), "foo", "foo.jpg");
        multipart.Add(new ByteArrayContent([]), "photos[]", "empty.jpg");
        multipart.Add(new ByteArrayContent([1]), "photos[]", "second.jpg");
        var request = new DefaultHttpContext().Request;
        request.Method = "POST";
        request.ContentType = multipart.Headers.ContentType!.ToString();
        request.Body = new MemoryStream(await multipart.ReadAsByteArrayAsync());
        request.ContentLength = request.Body.Length;
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal("foo.jpg", Assert.IsAssignableFrom<IFormFile>(input.File("foo")).FileName);
        Assert.True(input.HasFile("foo"));
        Assert.False(input.HasFile("bar"));
        Assert.Equal("fallback", input.File("bar", "fallback"));
        Assert.True(input.HasFile("photos"));
        Assert.True(input.HasFile("photos.0"));
        Assert.Equal("second.jpg", Assert.IsAssignableFrom<IFormFile>(input.File("photos.1")).FileName);
        Assert.Equal(new[] { "foo", "photos" }, input.AllFiles().Keys);
        Assert.Null(input.Input("foo"));
    }
}
