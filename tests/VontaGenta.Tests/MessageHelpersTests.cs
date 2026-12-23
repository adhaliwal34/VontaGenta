using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.ViewFeatures.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using VontaGenta.ViewHelpers;

namespace VontaGenta.Tests
{
    public class MessageHelpersTests
    {
        private readonly StoredTempDataProvider _provider = new();

        [Fact]
        public void MessagesAreAddedOldestFirst()
        {
            var tempData = NewRequest();

            tempData.AddStatusMessage("First");
            tempData.AddStatusMessage("Second");
            tempData.AddErrorMessage("First error");
            tempData.AddErrorMessage("Second error");

            Assert.Equal(["First", "Second"], tempData.ReadStatusMessages());
            Assert.Equal(["First error", "Second error"], tempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void EmptyMessagesAreIgnored(string? message)
        {
            var tempData = NewRequest();

            tempData.AddStatusMessage("Saved");
            tempData.AddStatusMessage(message);
            tempData.AddErrorMessage(message);

            Assert.Equal(["Saved"], tempData.ReadStatusMessages());
            Assert.Empty(tempData.ReadErrorMessages());
        }

        [Fact]
        public void MessagesFromBeforeARedirectAreKeptAndShownOnce()
        {
            var beforeRedirect = NewRequest();
            beforeRedirect.AddStatusMessage("Before");
            beforeRedirect.Save();

            var afterRedirect = NewRequest();
            afterRedirect.AddStatusMessage("After");
            Assert.Equal(["Before", "After"], afterRedirect.ReadStatusMessages());
            afterRedirect.Save();

            Assert.Empty(NewRequest().ReadStatusMessages());
        }

        private TempDataDictionary NewRequest() => new(new DefaultHttpContext(), _provider);

        /// <summary>
        /// Stores TempData between requests with the app's real serialiser, which only supports some types.
        /// </summary>
        private sealed class StoredTempDataProvider : ITempDataProvider
        {
            private readonly TempDataSerializer _serializer = CreateSerializer();
            private byte[] _stored = [];

            public IDictionary<string, object> LoadTempData(HttpContext context) =>
                _stored.Length == 0 ? new Dictionary<string, object>() : _serializer.Deserialize(_stored);

            public void SaveTempData(HttpContext context, IDictionary<string, object> values) =>
                _stored = _serializer.Serialize(values);

            private static TempDataSerializer CreateSerializer()
            {
                var services = new ServiceCollection();
                services.AddControllersWithViews();
                return services.BuildServiceProvider().GetRequiredService<TempDataSerializer>();
            }
        }
    }
}
