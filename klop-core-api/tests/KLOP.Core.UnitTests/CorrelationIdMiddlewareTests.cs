using KLOP.Core.Api.Middleware;
using Microsoft.AspNetCore.Http;

namespace KLOP.Core.UnitTests;

public sealed class CorrelationIdMiddlewareTests
{
    [Fact]
    public async Task PreservesSafeCorrelationIdAndReturnsItInResponse()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Correlation-ID"] = "request-123.test";
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await context.Response.StartAsync();

        Assert.Equal("request-123.test", context.Items["X-Correlation-ID"]);
        Assert.Equal("request-123.test", context.Response.Headers["X-Correlation-ID"]);
    }

    [Fact]
    public async Task ReplacesUnsafeCorrelationId()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Correlation-ID"] = "unsafe\r\nheader";
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await context.Response.StartAsync();

        Assert.Matches("^[a-f0-9]{32}$", context.Response.Headers["X-Correlation-ID"].ToString());
    }
}
