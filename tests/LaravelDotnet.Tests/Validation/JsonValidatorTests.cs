using System.Text.Json;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned upstream source: tests/Validation/ValidationValidatorTest.php.
public class JsonValidatorTests
{
    private static MessageBag Validate(string data, string rules, string key = "foo")
    {
        using var json = JsonDocument.Parse(data);
        return new JsonValidator(new Dictionary<string, string> { [key] = rules }).Validate(json.RootElement);
    }

    // testValidateRequired, testValidateFilled, testValidatePresent, testSometimesCanSkipRequiredRules
    [Theory]
    [InlineData("{}", "required", false)]
    [InlineData("{}", "present", false)]
    [InlineData("{}", "filled", true)]
    [InlineData("{}", "sometimes|required", true)]
    [InlineData("""{"foo":null}""", "present", true)]
    [InlineData("""{"foo":null}""", "nullable|required", false)]
    [InlineData("""{"foo":false}""", "required", true)]
    [InlineData("""{"foo":0}""", "filled", true)]
    [InlineData("""{"foo":" \t"}""", "filled", false)]
    [InlineData("""{"foo":[]}""", "required|array", false)]
    [InlineData("""{"foo":{}}""", "required", false)]
    [InlineData("""{"foo":null}""", "array|nullable", true)]
    [InlineData("""{"foo":" "}""", "boolean", true)]
    public void ValidatesPresenceWithoutConflatingAbsentNullAndEmpty(string json, string rules, bool passes)
        => Assert.Equal(passes, Validate(json, rules).Count == 0);

    // testValidateHexColor and testValidateHexColorDoesNotThrowOnNonStringValue
    [Theory]
    [InlineData("#FFF", true)]
    [InlineData("#FFFF", true)]
    [InlineData("#FFFFFF", true)]
    [InlineData("#FF000080", true)]
    [InlineData("#00FF0080", true)]
    [InlineData("#abcD", true)]
    [InlineData("#GGG", false)]
    [InlineData("#GGGG", false)]
    [InlineData("#123AB", false)]
    [InlineData("#GGGGGG", false)]
    [InlineData("#GGGGGGG", false)]
    [InlineData("#FFGG00FF", false)]
    [InlineData("#00FF008X", false)]
    [InlineData("fff", false)]
    public void ValidatesHexColors(string color, bool passes)
    {
        var errors = Validate(JsonSerializer.Serialize(new { color }), "hex_color", "color");
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The color field must be a valid hexadecimal color.", errors.First("color"));
    }

    [Fact]
    public void RejectsNonStringHexColors()
    {
        Assert.Equal(1, Validate("""{"foo":["array"]}""", "hex_color").Count);
    }

    // testValidateMacAddress
    [Theory]
    [InlineData("foo", false)]
    [InlineData("01-23-45-67-89-ab", true)]
    [InlineData("01-23-45-67-89-AB", true)]
    [InlineData("01-23-45-67-89-aB", true)]
    [InlineData("01:23:45:67:89:ab", true)]
    [InlineData("01:23:45:67:89:AB", true)]
    [InlineData("01:23:45:67:89:aB", true)]
    [InlineData("01:23:45-67:89:aB", false)]
    [InlineData("xx:23:45:67:89:aB", false)]
    [InlineData("0123.4567.89ab", true)]
    [InlineData("0123456789ab", false)]
    [InlineData("01:23:45:67:89:AB\n", false)]
    public void ValidatesMacAddresses(string mac, bool passes)
    {
        var errors = Validate(JsonSerializer.Serialize(new { mac }), "mac_address", "mac");
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The mac field must be a valid MAC address.", errors.First("mac"));
    }

    // testValidateList
    [Theory]
    [InlineData("[1,2,3]", true)]
    [InlineData("[]", true)]
    [InlineData("{}", true)]
    [InlineData("""{"1":1,"2":2}""", false)]
    [InlineData("""{"bar":"baz"}""", false)]
    [InlineData("""{"0":"a","1":"b","0":"c"}""", true)]
    [InlineData("""{"0":"a","2":"b","1":"c"}""", false)]
    [InlineData("""{"00":"a"}""", false)]
    [InlineData("42", false)]
    [InlineData("null", false)]
    public void ValidatesSequentialListKeys(string raw, bool passes)
    {
        var errors = Validate("{\"foo\":" + raw + "}", "list");
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The foo field must be a list.", errors.First("foo"));
    }

    [Theory]
    [InlineData("\"yes\"", true, false)]
    [InlineData("\"on\"", true, false)]
    [InlineData("\"true\"", true, false)]
    [InlineData("\"1\"", true, false)]
    [InlineData("1", true, false)]
    [InlineData("true", true, false)]
    [InlineData("\"no\"", false, true)]
    [InlineData("\"off\"", false, true)]
    [InlineData("\"false\"", false, true)]
    [InlineData("\"0\"", false, true)]
    [InlineData("0", false, true)]
    [InlineData("false", false, true)]
    [InlineData("null", false, false)]
    [InlineData(null, false, false)]
    [InlineData("\"YES\"", false, false)]
    [InlineData("1.0", false, false)]
    [InlineData("\"\"", false, false)]
    public void ValidatesAcceptanceAndDeclination(string? raw, bool accepted, bool declined)
    {
        var json = raw is null ? "{}" : "{\"foo\":" + raw + "}";
        var accept = Validate(json, "nullable|accepted");
        var decline = Validate(json, "nullable|declined");
        Assert.Equal(accepted, accept.Count == 0);
        Assert.Equal(declined, decline.Count == 0);
        if (!accepted) Assert.Equal("The foo field must be accepted.", accept.First("foo"));
        if (!declined) Assert.Equal("The foo field must be declined.", decline.First("foo"));
    }

    [Theory]
    [InlineData("{}", true, true)]
    [InlineData("""{"bar":"bar"}""", true, true)]
    [InlineData("""{"foo":"yes"}""", false, false)]
    [InlineData("""{"foo":""}""", false, true)]
    [InlineData("""{"foo":" "}""", false, true)]
    [InlineData("""{"foo":null}""", false, true)]
    [InlineData("""{"foo":[]}""", false, true)]
    [InlineData("""{"foo":{}}""", false, true)]
    [InlineData("""{"foo":[1,2]}""", false, false)]
    [InlineData("""{"foo":false}""", false, false)]
    [InlineData("""{"foo":0}""", false, false)]
    public void ChecksMissingAndProhibitedFields(string json, bool missing, bool prohibited)
    {
        var absence = Validate(json, "nullable|missing");
        var prohibition = Validate(json, "prohibited");
        Assert.Equal(missing, absence.Count == 0);
        Assert.Equal(prohibited, prohibition.Count == 0);
        if (!missing) Assert.Equal("The foo field must be missing.", absence.First("foo"));
        if (!prohibited) Assert.Equal("The foo field is prohibited.", prohibition.First("foo"));
    }

    [Theory]
    [InlineData("Dusseldorf", true)]
    [InlineData("Düsseldorf", false)]
    [InlineData("abc\t\n\r\u0010\u0013", true)]
    [InlineData("abc\u007f", false)]
    [InlineData("abc\0", false)]
    public void ValidatesAsciiText(string text, bool passes)
    {
        Assert.Equal(passes, Str.IsAscii(text));
        var errors = Validate(JsonSerializer.Serialize(new { foo = text }), "ascii");
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The foo field must only contain single-byte alphanumeric characters and symbols.", errors.First("foo"));
    }

    [Fact]
    public void RequiresStringsForAsciiValidation()
    {
        Assert.True(Str.IsAscii(null));
        Assert.Equal(1, Validate("""{"foo":["array"]}""", "ascii").Count);
        Assert.Equal(1, Validate("""{"foo":null}""", "ascii").Count);
    }

    [Theory]
    [InlineData("aslsdlks", true, true)]
    [InlineData("aslsdlks\n1\n1", false, false)]
    [InlineData("http://google.com", false, false)]
    [InlineData("ユニコードを基盤技術と", true, false)]
    [InlineData("ユニコード を基盤技術と", false, false)]
    [InlineData("नमस्कार", true, false)]
    [InlineData("आपका स्वागत है", false, false)]
    [InlineData("Continuación", true, false)]
    [InlineData("ofreció su dimisión", false, false)]
    [InlineData("❤", false, false)]
    [InlineData("123", false, false)]
    [InlineData("abc123", false, false)]
    [InlineData("abc\n", false, false)]
    [InlineData("𐐀", true, false)]
    [InlineData("\u0301", true, false)]
    public void ValidatesAlphabeticText(string text, bool unicode, bool ascii)
    {
        var json = JsonSerializer.Serialize(new { foo = text });
        Assert.Equal(unicode, Validate(json, "Alpha").Count == 0);
        Assert.Equal(ascii, Validate(json, "Alpha:ascii").Count == 0);
    }

    [Theory]
    [InlineData("alpha")]
    [InlineData("alpha:ascii")]
    public void RejectsNumericValuesForAlphabeticFields(string rule)
    {
        Assert.Equal("The foo field must only contain letters.", Validate("""{"foo":123}""", rule).First("foo"));
    }

    [Theory]
    [InlineData("asls13dlks", true, true, true, true)]
    [InlineData("http://g232oogle.com", false, false, false, false)]
    [InlineData("http://-g232oogle.com", false, false, false, false)]
    [InlineData("asls1-_3dlks", false, false, true, true)]
    [InlineData("१२३", true, false, true, false)]
    [InlineData("٧٨٩", true, false, true, false)]
    [InlineData("नमस्कार", true, false, true, false)]
    [InlineData("नमस्कार-_", false, false, true, false)]
    [InlineData("ユニコードを基盤技術と123", true, false, true, false)]
    [InlineData("ユニコードを基盤技術と-_123", false, false, true, false)]
    [InlineData("abc\n", false, false, false, false)]
    public void ValidatesAlphanumericFields(string text, bool num, bool asciiNum, bool dash, bool asciiDash)
    {
        var json = JsonSerializer.Serialize(new { foo = text });
        Assert.Equal(num, Validate(json, "alpha_num").Count == 0);
        Assert.Equal(asciiNum, Validate(json, "AlphaNum:ascii").Count == 0);
        Assert.Equal(dash, Validate(json, "alpha_dash").Count == 0);
        Assert.Equal(asciiDash, Validate(json, "AlphaDash:ascii").Count == 0);
    }

    [Theory]
    [InlineData("123", true, true)]
    [InlineData("-123", false, true)]
    [InlineData("123.0", true, true)]
    [InlineData("1e-7", false, false)]
    [InlineData("1.5", false, false)]
    [InlineData("true", false, false)]
    public void ChecksNumericInputsAfterStringConversion(string raw, bool num, bool dash)
    {
        var json = "{\"foo\":" + raw + "}";
        Assert.Equal(num, Validate(json, "alpha_num").Count == 0);
        Assert.Equal(dash, Validate(json, "alpha_dash").Count == 0);
    }

    [Theory]
    [InlineData("hello world", "hello", true, false)]
    [InlineData("hello world", "world", false, true)]
    [InlineData("hello world", "world,hello", true, true)]
    [InlineData("world hello", "hello", false, true)]
    [InlineData("HTTP", "http", false, false)]
    [InlineData("hello world", ",", false, false)]
    [InlineData("hi,there", "\"hi,there\"", true, true)]
    public void ChecksAffixAlternatives(string text, string choices, bool starts, bool ends)
    {
        var json = JsonSerializer.Serialize(new { foo = text });
        Assert.Equal(starts, Validate(json, "starts_with:" + choices).Count == 0);
        Assert.Equal(ends, Validate(json, "ends_with:" + choices).Count == 0);
        Assert.Equal(!starts, Validate(json, "doesnt_start_with:" + choices).Count == 0);
        Assert.Equal(!ends, Validate(json, "doesnt_end_with:" + choices).Count == 0);
    }

    [Theory]
    [InlineData("starts_with:1", true)]
    [InlineData("starts_with:2", false)]
    [InlineData("ends_with:3", true)]
    [InlineData("ends_with:2", false)]
    [InlineData("doesnt_start_with:0", true)]
    [InlineData("doesnt_start_with:1", false)]
    [InlineData("doesnt_end_with:0", true)]
    [InlineData("doesnt_end_with:3", false)]
    public void ChecksNumericAffixesAndRejectsArrays(string rule, bool passes)
    {
        Assert.Equal(passes, Validate("""{"foo":123}""", rule).Count == 0);
        Assert.Equal(1, Validate("""{"foo":["array","value"]}""", rule).Count);
    }

    [Theory]
    [InlineData("starts_with:http", "start", "http")]
    [InlineData("starts_with:http,https", "start", "http, https")]
    [InlineData("ends_with:http", "end", "http")]
    [InlineData("ends_with:http,https", "end", "http, https")]
    public void ListsAllowedAffixesInErrors(string rule, string verb, string alternatives)
    {
        var errors = Validate("""{"url":"laravel.com"}""", rule, "url");
        Assert.Equal($"The url field must {verb} with one of the following: {alternatives}.", errors.First("url"));
    }

    [Theory]
    [InlineData("\"12345\"", "digits:5", true)]
    [InlineData("\"123\"", "digits:200", false)]
    [InlineData("\"+2.37\"", "digits:5", false)]
    [InlineData("\"2e7\"", "digits:3", false)]
    [InlineData("\"12345\"", "digits_between:1,6", true)]
    [InlineData("\"bar\"", "digits_between:1,10", false)]
    [InlineData("\"123\"", "digits_between:4,5", false)]
    [InlineData("\"+12.3\"", "digits_between:1,6", false)]
    [InlineData("[\"12345\"]", "digits_between:1,6", false)]
    [InlineData("\"12345\"", "min_digits:1", true)]
    [InlineData("\"bar\"", "min_digits:1", false)]
    [InlineData("\"123\"", "min_digits:4", false)]
    [InlineData("\"+12.3\"", "min_digits:1", false)]
    [InlineData("\"12345\"", "max_digits:6", true)]
    [InlineData("\"bar\"", "max_digits:10", false)]
    [InlineData("\"123\"", "max_digits:2", false)]
    [InlineData("\"+12.3\"", "max_digits:6", false)]
    [InlineData("[\"array\"]", "max_digits:5", false)]
    [InlineData("123", "max_digits:5", true)]
    [InlineData("123456", "max_digits:5", false)]
    [InlineData("[\"array\"]", "min_digits:1", false)]
    [InlineData("123", "min_digits:2", true)]
    [InlineData("1", "min_digits:2", false)]
    [InlineData("\"0012\"", "digits:4", true)]
    [InlineData("\"१२३\"", "digits:3", false)]
    [InlineData("123.0", "numeric|digits:3", true)]
    public void CountsAsciiDigits(string raw, string rule, bool passes)
    {
        Assert.Equal(passes, Validate("{\"foo\":" + raw + "}", rule).Count == 0);
    }

    [Theory]
    [InlineData("""{"foo":"bar","fee":"faa","laa":"lee"}""", "foo,fee,laa", true)]
    [InlineData("""{"foo":"bar","fee":"faa","laa":"lee"}""", "foo,fee", true)]
    [InlineData("""{"foo":"bar","fee":"faa","laa":"lee"}""", "foo,fee,boo,bar", false)]
    [InlineData("\"not an array\"", "foo,fee,boo,bar", false)]
    [InlineData("""{"a.b":null}""", "a.b", false)]
    [InlineData("""{"a":{"b":true}}""", "a.b", false)]
    [InlineData("[null,0]", "0,1", true)]
    [InlineData("[null,0]", "01", false)]
    public void RequiresImmediateArrayKeys(string raw, string keys, bool passes)
    {
        var errors = Validate("{\"foo\":" + raw + "}", "required_array_keys:" + keys);
        Assert.Equal(passes, errors.Count == 0);
        if (!passes)
            Assert.Equal($"The foo field must contain entries for: {keys.Replace(",", ", ")}.", errors.First("foo"));
    }

    [Theory]
    [InlineData("""{"name":"Duilio","username":"duilio"}""", "name,username", true)]
    [InlineData("""{"name":"Duilio"}""", "name,username", true)]
    [InlineData("""{"name":"Duilio","username":"duilio","is_admin":true}""", "name,username", false)]
    [InlineData("""{"key_1":"bar","key_3":"baz"}""", "key_1,key_2", false)]
    [InlineData("""{"key_1":"bar","key_2":""}""", "key_1,key_2", true)]
    [InlineData("""{"key_1":[]}""", "key_1", true)]
    [InlineData("[]", "key_1,key_2", true)]
    [InlineData("[1,2]", "0,1", true)]
    [InlineData("[1,2]", "key_1", false)]
    [InlineData("\"not an array\"", "key_1", false)]
    [InlineData("null", "key_1", true)]
    public void AllowsOnlyListedArrayKeys(string raw, string keys, bool passes)
    {
        var json = "{\"foo\":" + raw + "}";
        Assert.Equal(passes, Validate(json, "nullable|array:" + keys).Count == 0);
        var errors = Validate(json, "nullable|array_keys:" + keys);
        Assert.Equal(passes, errors.Count == 0);
        if (!passes)
            Assert.Equal($"The foo field must only contain the following keys: {keys.Replace(",", ", ")}.", errors.First("foo"));
    }

    [Fact]
    public void ArrayKeysRequiresAParameter() =>
        Assert.Throws<ArgumentException>(() => Validate("{}", "array_keys"));

    [Theory]
    [InlineData("""{"foo":{"first_key":"bar","second_key":"baz"}}""", "foo", "first_key,third_key", true)]
    [InlineData("""{"foo":{"first_key":"bar","second_key":"baz"}}""", "foo", "first_key,second_key", true)]
    [InlineData("""{"foo":{"first_key":"bar","second_key":"baz"}}""", "foo", "third_key,fourth_key", false)]
    [InlineData("""{"foo":"not-an-array"}""", "foo", "first_key", false)]
    [InlineData("""{"foo":{"first_key":"bar"}}""", "foo", "", false)]
    [InlineData("""{"foo":{"first_key":{"nested":"value"},"second_key":"baz"}}""", "foo", "first_key,third_key", true)]
    [InlineData("""{"foo":{"first":{"nested_key":"value"}}}""", "foo.first", "nested_key", true)]
    [InlineData("""{"foo":{"first":{"nested_key":"value"}}}""", "foo", "nested_key", false)]
    [InlineData("""{"foo":[null]}""", "foo", "1,0", true)]
    [InlineData("""{"foo":{"wrong_key":"bar"}}""", "foo", "first_key,second_key", false)]
    public void AcceptsAnyListedArrayKey(string json, string field, string keys, bool passes)
    {
        var errors = Validate(json, "in_array_keys:" + keys, field);
        Assert.Equal(passes, errors.Count == 0);
        if (!passes)
            Assert.Equal($"The {field} field must contain at least one of the following keys: {keys.Replace(",", ", ")}.",
                errors.First(field));
    }

    [Theory]
    [InlineData("TGFyYXZlbA==", true)]
    [InlineData("not-base64!", false)]
    [InlineData("YQ", false)]
    [InlineData("YQ==", true)]
    [InlineData("YR==", false)]
    [InlineData("YWI=", true)]
    [InlineData("YWJ=", false)]
    [InlineData("+///", true)]
    [InlineData("YW Jj", false)]
    [InlineData("AA=A", false)]
    [InlineData("", false)]
    public void RequiresCanonicalBase64(string text, bool passes)
    {
        var json = JsonSerializer.Serialize(new { foo = text });
        Assert.Equal(passes, Validate(json, "required|base64").Count == 0);
    }

    [Fact]
    public void RejectsNonStringBase64Values()
    {
        var errors = Validate("""{"foo":["array"]}""", "base64");
        Assert.Equal("The foo field must be a valid Base64 string.", errors.First("foo"));
    }

    [Theory]
    [InlineData("aslsdlks", false, false)]
    [InlineData("127.0.0.1", true, false)]
    [InlineData("::1", false, true)]
    [InlineData("2001:DB8::a", false, true)]
    [InlineData("::ffff:192.0.2.1", false, true)]
    [InlineData("::ffff:192.0.02.1", false, false)]
    [InlineData("127.1", false, false)]
    [InlineData("127.0.0.01", false, false)]
    [InlineData("0x7f000001", false, false)]
    [InlineData("[::1]", false, false)]
    [InlineData("fe80::1%2", false, false)]
    public void ValidatesIpAddressFamilies(string ip, bool ipv4, bool ipv6)
    {
        var json = JsonSerializer.Serialize(new { foo = ip });
        Assert.Equal(ipv4 || ipv6, Validate(json, "ip").Count == 0);
        Assert.Equal(ipv4, Validate(json, "ipv4").Count == 0);
        Assert.Equal(ipv6, Validate(json, "ipv6").Count == 0);
    }

    [Theory]
    [InlineData("01ARZ3NDEKTSV4RRFFQ69G5FAV", true)]
    [InlineData("01gd6r360bp37zj17nxb55yv40", true)]
    [InlineData("01gd6r36-bp37z-17nx-55yv40", false)]
    [InlineData("not-a-ulid", false)]
    [InlineData("01ARZ3NDEKTSV4RRFFQ69G5FA", false)]
    [InlineData("7ZZZZZZZZZZZZZZZZZZZZZZZZZ", true)]
    [InlineData("8ZZZZZZZZZZZZZZZZZZZZZZZZZ", false)]
    [InlineData("01ARZ3NDEKTSV4RRFFQ69G5FAI", false)]
    [InlineData(null, false)]
    public void ValidatesUlidStrings(string? text, bool passes)
    {
        Assert.Equal(passes, Str.IsUlid(text));
        var errors = Validate(JsonSerializer.Serialize(new { foo = text }), "ulid");
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The foo field must be a valid ULID.", errors.First("foo"));
    }

    [Fact]
    public void RejectsArraysAsUlids()
    {
        Assert.False(Str.IsUlid(new[] { "not", "a", "ulid" }));
        Assert.Equal(1, Validate("""{"foo":["not","a","ulid"]}""", "ulid").Count);
    }

    [Theory]
    [InlineData("""{"foo":"bar","baz":"boom"}""", false, true)]
    [InlineData("""{"foo":"bar"}""", false, true)]
    [InlineData("""{"foo":"bar","baz":"bar"}""", true, false)]
    [InlineData("""{"foo":"1e2","baz":"100"}""", false, true)]
    [InlineData("""{"foo":null,"baz":null}""", true, false)]
    [InlineData("""{"foo":"bar","baz":null}""", false, true)]
    [InlineData("""{"foo":null}""", true, true)]
    [InlineData("""{"foo":1,"baz":1.0}""", false, true)]
    [InlineData("""{"foo":[1],"baz":{"0":1}}""", true, false)]
    [InlineData("""{"foo":{"a":1,"b":2},"baz":{"b":2,"a":1}}""", false, true)]
    public void ComparesFieldsStrictly(string json, bool same, bool different)
    {
        Assert.Equal(same, Validate(json, "same:baz").Count == 0);
        Assert.Equal(different, Validate(json, "different:baz").Count == 0);
    }

    [Theory]
    [InlineData("""{"foo":"bar","fuu":"baa","baz":"boom"}""", true)]
    [InlineData("""{"foo":"bar","baz":"boom"}""", true)]
    [InlineData("""{"foo":"bar","fuu":"bar","baz":"boom"}""", false)]
    public void ComparesEachDifferentField(string json, bool passes) =>
        Assert.Equal(passes, Validate(json, "different:fuu,baz").Count == 0);

    [Fact]
    public void ResolvesComparisonWildcardsToTheCurrentRow()
    {
        var errors = Validate("""{"rows":[{"a":1,"b":1},{"a":2,"b":3}]}""", "same:rows.*.b", "rows.*.a");
        Assert.Equal(1, errors.Count);
        Assert.Equal("The rows.1.a field must match rows.1.b.", errors.First("rows.1.a"));
    }

    [Theory]
    [InlineData("""{"password":"foo"}""", "confirmed", false)]
    [InlineData("""{"password":"foo","password_confirmation":"bar"}""", "confirmed", false)]
    [InlineData("""{"password":"foo","password_confirmation":"foo"}""", "confirmed", true)]
    [InlineData("""{"password":"1e2","password_confirmation":"100"}""", "confirmed", false)]
    [InlineData("""{"password":"foo","passwordConfirmation":"foo"}""", "confirmed:passwordConfirmation", true)]
    [InlineData("""{"password":"foo","passwordConfirmation":"bar"}""", "confirmed:passwordConfirmation", false)]
    public void ConfirmsFields(string json, string rule, bool passes)
    {
        var errors = Validate(json, rule, "password");
        Assert.Equal(passes, errors.Count == 0);
        if (!passes) Assert.Equal("The password field confirmation does not match.", errors.First("password"));
    }

    [Fact]
    public void ConfirmsEachNestedWildcardRow()
    {
        const string json = """
            {"foo":[{"bar":[{"password":"p0","password_confirmation":"p0"},{"password":"p1","password_confirmation":"p1"}]},
                    {"bar":[{"password":"p2"},{"password":"p3","password_confirmation":"p2"}]}]}
            """;
        var errors = Validate(json, "confirmed", "foo.*.bar.*.password");
        Assert.Equal(2, errors.Count);
        Assert.True(errors.Has("foo.1.bar.0.password"));
        Assert.True(errors.Has("foo.1.bar.1.password"));
    }

    [Theory]
    [InlineData("""{"first":"Taylor"}""", false, true)]
    [InlineData("""{"first":"Taylor","last":""}""", false, true)]
    [InlineData("""{"first":""}""", true, false)]
    [InlineData("{}", true, false)]
    [InlineData("""{"first":"Taylor","last":"Otwell"}""", true, true)]
    [InlineData("""{"last":"Otwell"}""", true, true)]
    public void RequiresFieldWithOrWithoutAnother(string json, bool with, bool without)
    {
        Assert.Equal(with, Validate(json, "required_with:first", "last").Count == 0);
        Assert.Equal(without, Validate(json, "required_without:first", "last").Count == 0);
    }

    [Theory]
    [InlineData("""{"a":0,"b":false}""", false, false, true, true)]
    [InlineData("""{"a":[],"b":false}""", false, true, false, true)]
    [InlineData("""{"a":null,"b":" "}""", true, true, false, false)]
    public void UsesNonemptyValuesForDependentRules(string json, bool with, bool withAll, bool without, bool withoutAll)
    {
        Assert.Equal(with, Validate(json, "required_with:a,b").Count == 0);
        Assert.Equal(withAll, Validate(json, "required_with_all:a,b").Count == 0);
        Assert.Equal(without, Validate(json, "required_without:a,b").Count == 0);
        Assert.Equal(withoutAll, Validate(json, "required_without_all:a,b").Count == 0);
    }

    [Fact]
    public void EvaluatesRequiredDependenciesInEachRow()
    {
        var errors = Validate("""{"rows":[{"a":1},{"a":null}]}""", "nullable|required_with:rows.*.a", "rows.*.b");
        Assert.Equal(1, errors.Count);
        Assert.Equal("The rows.0.b field is required when rows.0.a is present.", errors.First("rows.0.b"));
    }

    [Theory]
    [InlineData("""{"bar":2,"baz":1}""", false, false, true, true)]
    [InlineData("""{"bar":null}""", false, true, true, true)]
    [InlineData("""{"foo":1,"bar":2,"baz":1}""", true, true, false, false)]
    [InlineData("""{"foo":null,"bar":2,"baz":1}""", true, true, false, false)]
    [InlineData("""{"foo":"","bar":2,"baz":1}""", true, true, false, false)]
    [InlineData("""{"foo":" ","bar":2,"baz":1}""", true, true, false, false)]
    [InlineData("""{"foo":[],"bar":2,"baz":1}""", true, true, false, false)]
    [InlineData("""{"foo":[],"bar":2,"qux":2}""", true, true, false, true)]
    [InlineData("""{"foo":1}""", true, true, true, true)]
    public void ConditionsPresenceOnRelatedKeys(string json, bool present, bool presentAll, bool missing, bool missingAll)
    {
        Assert.Equal(present, Validate(json, "present_with:baz,bar").Count == 0);
        Assert.Equal(presentAll, Validate(json, "present_with_all:baz,bar").Count == 0);
        Assert.Equal(missing, Validate(json, "missing_with:baz,bar").Count == 0);
        Assert.Equal(missingAll, Validate(json, "missing_with_all:baz,bar").Count == 0);
    }

    [Fact]
    public void ReportsExpandedConditionalPresenceFields()
    {
        var errors = Validate("""{"foo":[{"bar":1,"fred":2,"baz":null}]}""",
            "missing_with_all:foo.*.bar,foo.*.fred", "foo.*.baz");
        Assert.Equal("The foo.0.baz field must be missing when foo.0.bar / foo.0.fred are present.",
            errors.First("foo.0.baz"));
        errors = Validate("""{"foo":[{"name":"a"},{"id":""},{"id":null}],"bar":2}""", "present_with:bar", "foo.*.id");
        Assert.Equal(1, errors.Count);
        Assert.Equal("The foo.0.id field must be present when bar is present.", errors.First("foo.0.id"));
    }

    [Theory]
    [InlineData("""{"consent":"yes","foo":"baz"}""", true, true, false, true)]
    [InlineData("""{"consent":"no","foo":"baz"}""", true, true, true, false)]
    [InlineData("""{"consent":"yes","foo":""}""", false, true, true, true)]
    [InlineData("""{"consent":"no","foo":""}""", true, false, true, true)]
    [InlineData("""{"consent":true}""", false, true, true, true)]
    [InlineData("""{"consent":0,"foo":null}""", true, false, true, true)]
    [InlineData("""{"consent":"maybe"}""", true, true, true, true)]
    [InlineData("{}", true, true, true, true)]
    public void ConditionsFieldsOnConsent(string json, bool requireYes, bool requireNo, bool prohibitYes, bool prohibitNo)
    {
        Assert.Equal(requireYes, Validate(json, "nullable|required_if_accepted:consent").Count == 0);
        Assert.Equal(requireNo, Validate(json, "nullable|required_if_declined:consent").Count == 0);
        Assert.Equal(prohibitYes, Validate(json, "prohibited_if_accepted:consent").Count == 0);
        Assert.Equal(prohibitNo, Validate(json, "prohibited_if_declined:consent").Count == 0);
    }

    [Fact]
    public void NamesConsentFieldInRowErrors()
    {
        var errors = Validate("""{"rows":[{"consent":"off","foo":"x"},{"consent":"on","foo":"y"}]}""",
            "prohibited_if_declined:rows.*.consent", "rows.*.foo");
        Assert.Equal(1, errors.Count);
        Assert.Equal("The rows.0.foo field is prohibited when rows.0.consent is declined.", errors.First("rows.0.foo"));
    }

    [Theory]
    [InlineData("""{"email":"foo","emails":["foo"]}""", "emails", false)]
    [InlineData("""{"email":"foo","emails":[]}""", "emails", true)]
    [InlineData("""{"email":"foo","emails":""}""", "emails", true)]
    [InlineData("""{"email":"foo","emails":null}""", "emails", true)]
    [InlineData("""{"email":"foo","emails":false}""", "emails", false)]
    [InlineData("""{"email":"foo","emails":["foo"]}""", "email_address,emails", false)]
    [InlineData("""{"email":"foo"}""", "emails", true)]
    [InlineData("""{"email":"foo","other":"foo"}""", "email_address,emails", true)]
    [InlineData("""{"email":"foo","emails":"bar","email_address":"baz"}""", "emails,email_address", false)]
    public void ProhibitsOtherNonemptyValues(string json, string others, bool passes)
    {
        var errors = Validate(json, "prohibits:" + others, "email");
        Assert.Equal(passes, errors.Count == 0);
        if (!passes)
            Assert.Equal($"The email field prohibits {others.Replace(",", " / ").Replace('_', ' ')} from being present.",
                errors.First("email"));
    }

    [Fact]
    public void ProhibitsOnlyWithinTheMatchingRow()
    {
        var errors = Validate("""{"foo":[{"email":"foo","emails":"foo"},{"emails":"foo"}]}""",
            "prohibits:foo.*.emails", "foo.*.email");
        Assert.Equal(1, errors.Count);
        Assert.True(errors.Has("foo.0.email"));
    }

    // testValidateBoolean and testValidateBooleanStrict
    [Theory]
    [InlineData("true", true, true)]
    [InlineData("false", true, true)]
    [InlineData("1", true, false)]
    [InlineData("0", true, false)]
    [InlineData("\"1\"", true, false)]
    [InlineData("\"0\"", true, false)]
    [InlineData("\"true\"", false, false)]
    [InlineData("\"false\"", false, false)]
    [InlineData("\"yes\"", false, false)]
    [InlineData("1.5", false, false)]
    public void ValidatesBooleansWithOptionalStrictMode(string raw, bool loose, bool strict)
    {
        var json = "{\"foo\":" + raw + "}";
        Assert.Equal(loose, Validate(json, "Boolean").Count == 0);
        Assert.Equal(strict, Validate(json, "bool:strict").Count == 0);
    }

    // testValidateImplicitEachWithAsterisksForRequiredNonExistingKey and testSometimesWorksOnNestedArrays
    [Fact]
    public void ReportsConcreteWildcardKeysForMissingLeaves()
    {
        const string json = """{"people":[{"cars":[{"model":"one"},{}]},{"cars":[{"model":null}]}]}""";
        const string path = "people.*.cars.*.model";
        var errors = Validate(json, "required|string", path);
        Assert.Equal(["people.0.cars.1.model", "people.1.cars.0.model"], errors.Keys);
        Assert.Equal("The people.0.cars.1.model field is required.", errors.First());
        Assert.Equal(["people.1.cars.0.model"], Validate(json, "sometimes|required", path).Keys);
        Assert.Empty(Validate("{}", "required", path).Keys);
        Assert.Equal(["users.alice.email"], Validate("""{"users":{"alice":{}}}""", "required", "users.*.email").Keys);
    }

    [Fact]
    public void SupportsLiteralDotsAndStarsAndStopsOnBail()
    {
        Assert.Equal(0, Validate("""{"a.b":{"*":"literal"}}""", "required|string", @"a\.b.\*").Count);
        const string json = """{"foo":null}""";
        Assert.Equal(2, Validate(json, "string|array").Count);
        Assert.Equal(1, Validate(json, "string|array|bail").Count);
        Assert.Throws<ArgumentException>(() => Validate("{}", "typo"));
    }
}
