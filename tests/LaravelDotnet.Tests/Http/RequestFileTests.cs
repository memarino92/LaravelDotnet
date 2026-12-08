using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class RequestFileTests
{
    [Fact]
    public async Task CombinesFilesWithBlankFieldsAndPreservesPopulatedValues()
    {
        var request = new DefaultHttpContext().Request;
        request.Method = "POST";
        request.ContentType = "multipart/form-data; boundary=form";
        var uploads = new FormFileCollection();
        foreach (var name in new[] { "blank", "keep", "nested[blank]", "nested[keep]", "file_only" })
            uploads.Add(new FormFile(Stream.Null, 0, 0, name, "sample.txt"));
        request.Form = new FormCollection(new()
        {
            ["keep"] = "0", ["blank"] = " ", ["nested[blank]"] = "", ["nested[keep]"] = "text"
        }, uploads);
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(new[] { "keep", "blank", "nested", "file_only" }, input.AllInput().Keys);
        Assert.Equal("0", input["keep"]);
        Assert.Equal("text", input["nested.keep"]);
        Assert.Same(uploads[2], input["nested.blank"]);
        Assert.Same(uploads[0], input.Only("blank")["blank"]);
        Assert.True(input.Has("file_only"));
        Assert.Null(input.Input("file_only"));
        Assert.False(input.Array().ContainsKey("file_only"));
        Assert.Null(input.AllInput("absent")["absent"]);
        var selected = Assert.IsType<Dictionary<string, object?>>(input.AllInput("nested.blank", "nested.absent")["nested"]);
        Assert.Same(uploads[2], selected["blank"]);
        Assert.Null(selected["absent"]);
        foreach (var blank in new object?[] { null, System.Array.Empty<object>() })
        {
            input.Replace(new Dictionary<string, object?> { ["keep"] = blank });
            Assert.Same(uploads[1], input["keep"]);
        }
        input.Merge(new Dictionary<string, object?> { ["keep"] = false });
        Assert.Equal(false, input["keep"]);
    }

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
