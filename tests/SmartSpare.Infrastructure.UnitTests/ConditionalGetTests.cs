using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSpare.Infrastructure.Http;

namespace SmartSpare.Infrastructure.UnitTests;

/// <summary>Revalidation of versioned reads (ADR 0036): 304 only when <c>If-None-Match</c> names the current version.</summary>
public sealed class ConditionalGetTests
{
    private const string Version = "\"8841\"";

    [Theory]
    [InlineData("\"8841\"", true)]
    [InlineData("W/\"8841\"", true)]
    [InlineData("\"1\", \"8841\"", true)]
    [InlineData("*", true)]
    [InlineData("\"8840\"", false)]
    [InlineData("8841", false)]
    [InlineData(null, false)]
    public void A_get_is_not_modified_only_when_If_None_Match_names_the_version(string? ifNoneMatch, bool notModified) =>
        ConditionalGet.IsNotModified(Request("GET", ifNoneMatch), Version).ShouldBe(notModified);

    [Fact]
    public void A_write_is_never_answered_304() =>
        ConditionalGet.IsNotModified(Request("PUT", Version), Version).ShouldBeFalse();

    [Fact]
    public async Task A_current_copy_gets_304_without_a_body_and_with_the_version_headers()
    {
        var context = Context("GET", Version);

        await ConditionalGet.ExecuteAsync(context, Results.Ok(new { name = "x" }), Version);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status304NotModified);
        context.Response.Headers.ETag.ToString().ShouldBe(Version);
        context.Response.Headers.CacheControl.ToString().ShouldBe("private, no-cache");
        context.Response.Body.Length.ShouldBe(0);
    }

    [Fact]
    public async Task A_stale_copy_gets_the_record_with_its_new_version()
    {
        var context = Context("GET", "\"8840\"");

        await ConditionalGet.ExecuteAsync(context, Results.Ok(new { name = "x" }), Version);

        context.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        context.Response.Headers.ETag.ToString().ShouldBe(Version);
        context.Response.Body.Length.ShouldBeGreaterThan(0);
    }

    private static HttpRequest Request(string method, string? ifNoneMatch) => Context(method, ifNoneMatch).Request;

    private static DefaultHttpContext Context(string method, string? ifNoneMatch)
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Request.Method = method;
        context.Response.Body = new MemoryStream();
        if (ifNoneMatch is not null)
        {
            context.Request.Headers.IfNoneMatch = ifNoneMatch;
        }

        return context;
    }
}
