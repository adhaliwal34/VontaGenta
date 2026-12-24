using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class RequestStatusTests
    {
        [Fact]
        public void ARequestWithNoErrorsIsASuccess()
        {
            Assert.True(new RequestStatus { Status = "Item saved" }.IsSuccess);
        }

        [Theory]
        [InlineData("Error on save", false)]
        [InlineData("Error on save", true)]
        [InlineData(null, true)]
        public void ARequestWithAnErrorIsNotASuccess(string? appError, bool hasValidationErrors)
        {
            var status = new RequestStatus { AppError = appError };

            if (hasValidationErrors)
            {
                status.AppErrorList = [new("ProjectID", "A project must be set.")];
            }

            Assert.False(status.IsSuccess);
        }
    }
}
