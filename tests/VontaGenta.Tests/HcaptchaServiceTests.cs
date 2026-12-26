using System.Net;
using Microsoft.Extensions.Configuration;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class HcaptchaServiceTests
    {
        private readonly StubHandler _handler = new();

        [Fact]
        public async Task ASuccessfulCheckPostsTheResponseAndSecret()
        {
            var dto = await Verify("token");

            Assert.True(dto.IsSuccess);
            Assert.Equal("https://hcaptcha.com/siteverify", _handler.Url);
            Assert.Equal("response=token&secret=test-secret", _handler.Body);
        }

        [Fact]
        public async Task AFailedCheckIsReported()
        {
            _handler.Reply = """{ "success": false }""";

            Assert.Equal("Validation failed", (await Verify("token")).AppError);
        }

        [Theory]
        [InlineData("<html>Bad gateway</html>")]
        [InlineData("{}")]
        public async Task AReplyThatCannotBeReadIsNotASuccess(string reply)
        {
            _handler.Reply = reply;

            Assert.Equal("Error on reading the response.", (await Verify("token")).AppError);
        }

        [Fact]
        public async Task ANetworkErrorIsNotASuccess()
        {
            _handler.Exception = new HttpRequestException("Connection refused");

            Assert.Equal("Error on sending request to the hCaptcha end point.", (await Verify("token")).AppError);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public async Task AMissingResponseIsRefusedWithoutARequest(string? response)
        {
            Assert.Equal("Invalid hCaptcha response.", (await Verify(response)).AppError);
            Assert.Null(_handler.Url);
        }

        private async Task<HcaptchaDTO> Verify(string? response)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Hcaptcha:Secret"] = "test-secret" })
                .Build();
            using var client = new HttpClient(_handler, disposeHandler: false);
            return await new HcaptchaService(client, config).VerifyResponse(response!);
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            public string Reply { get; set; } = """{ "success": true }""";
            public Exception? Exception { get; set; }
            public string? Url { get; private set; }
            public string? Body { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Url = request.RequestUri?.ToString();
                Body = await request.Content!.ReadAsStringAsync(cancellationToken);
                return Exception == null
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Reply) }
                    : throw Exception;
            }
        }
    }
}
