using FluentAssertions;
using fraud_poc_project.CustomAttributes;
using fraud_poc_project.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using System.Text;
using Xunit;

namespace fraud_poc_project.Tests.Middleware
{
    public class CheckForXssMiddlewareTests
    {
        // Builds a request for an endpoint, optionally marked with [ValidateXss]
        private static DefaultHttpContext Request(bool validateXss, string path = "/api/fraud/events",
            string query = "", string body = "")
        {
            var context = new DefaultHttpContext();
            context.Request.Path = path;
            context.Request.QueryString = new QueryString(query);
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));

            var metadata = validateXss
                ? new EndpointMetadataCollection(new ValidateXssAttribute())
                : EndpointMetadataCollection.Empty;
            context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadata, "test"));

            return context;
        }

        // Runs the middleware and reports whether the rest of the pipeline was reached
        private static async Task<bool> Invoke(DefaultHttpContext context)
        {
            var reached = false;
            var middleware = new CheckForXssMiddleware(_ =>
            {
                reached = true;
                return Task.CompletedTask;
            });

            await middleware.InvokeAsync(context);
            return reached;
        }

        [Fact]
        public async Task EndpointWithoutTheAttribute_IsNotChecked()
        {
            var context = Request(validateXss: false, query: "?q=%3Cscript%3E");

            (await Invoke(context)).Should().BeTrue();
            context.Response.StatusCode.Should().Be(200);
        }

        [Fact]
        public async Task SafeQueryString_ReachesTheEndpoint()
        {
            var context = Request(validateXss: true, query: "?customerId=CUST-0001&page=2");

            (await Invoke(context)).Should().BeTrue();
            context.Response.StatusCode.Should().Be(200);
        }

        [Fact]
        public async Task ScriptInTheQueryString_IsRejectedWithBadRequest()
        {
            // The query string is URL-decoded before it is checked, so %3C is treated as '<'
            var context = Request(validateXss: true, query: "?q=%3Cscript%3E");

            (await Invoke(context)).Should().BeFalse();
            context.Response.StatusCode.Should().Be(400);
            context.Response.Headers["XXSValidation"].ToString().Should().Contain("Potential XSS");
        }

        [Fact]
        public async Task ScriptInThePath_IsRejectedWithBadRequest()
        {
            var context = Request(validateXss: true, path: "/api/<script>");

            (await Invoke(context)).Should().BeFalse();
            context.Response.StatusCode.Should().Be(400);
        }

        [Fact]
        public async Task MarkupInTheBody_IsRejectedWithBadRequest()
        {
            var context = Request(validateXss: true, body: "{\"customerId\":\"<b>bold</b>\"}");

            (await Invoke(context)).Should().BeFalse();
            context.Response.StatusCode.Should().Be(400);
        }

        [Fact]
        public async Task CleanBody_ReachesTheEndpointAndCanBeReadAgain()
        {
            const string json = "{\"customerId\":\"CUST-0001\",\"amount\":100.5}";
            var context = Request(validateXss: true, body: json);

            (await Invoke(context)).Should().BeTrue();

            // The middleware reads the body, so it must be rewound for the endpoint
            using var reader = new StreamReader(context.Request.Body);
            (await reader.ReadToEndAsync()).Should().Be(json);
        }
    }
}
