using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class HcaptchaEncodingTests
    {
        // The response comes from the visitor's form, so it could contain anything
        [Theory]
        [InlineData("token")]
        [InlineData("token&secret=other")]
        [InlineData("a+b c%26d=é")]
        public async Task TheResponseCannotAddOrChangeOtherFields(string hcaptchaResponse)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Hcaptcha:Secret"] = "test-secret" })
                .Build();
            using var handler = new RecordingHandler();
            using var client = new HttpClient(handler);

            var dto = await new HcaptchaService(client, config).VerifyResponse(hcaptchaResponse);

            Assert.True(dto.IsSuccess);
            Assert.Equal("application/x-www-form-urlencoded", handler.MediaType);
            var form = QueryHelpers.ParseQuery(handler.Body);
            Assert.Equal(["response", "secret"], form.Keys.Order());
            Assert.Equal(hcaptchaResponse, Assert.Single(form["response"].ToArray()));
            Assert.Equal("test-secret", Assert.Single(form["secret"].ToArray()));
        }

        private sealed class RecordingHandler : HttpMessageHandler
        {
            public string? Body { get; private set; }
            public string? MediaType { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Body = await request.Content!.ReadAsStringAsync(cancellationToken);
                MediaType = request.Content.Headers.ContentType?.MediaType;
                return new HttpResponseMessage { Content = new StringContent("""{ "success": true }""") };
            }
        }
    }
}
