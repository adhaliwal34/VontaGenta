using Microsoft.Extensions.Logging;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class CurrenciesServiceTests
    {
        private readonly Mock<ICurrenciesRepo> _currencies = new();
        private readonly Mock<ILogger<CurrenciesService>> _logger = new();
        private readonly CurrenciesService _service;

        public CurrenciesServiceTests()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Currencies).Returns(_currencies.Object);
            _service = new CurrenciesService(unitOfWork.Object, _logger.Object);
        }

        [Fact]
        public async Task GetCurrenciesReturnsTheList()
        {
            List<Currency> currencies = [new() { ID = 1, Code = "GBP" }];
            _currencies.Setup(r => r.GetCurrencies(It.IsAny<CancellationToken>())).ReturnsAsync(currencies);

            var dto = await _service.GetCurrencies(CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(currencies, dto.List);
        }

        [Fact]
        public async Task GetCurrenciesReportsADatabaseError()
        {
            var exception = new InvalidOperationException("Database down");
            _currencies.Setup(r => r.GetCurrencies(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

            var dto = await _service.GetCurrencies(CancellationToken.None);

            Assert.Equal("Error on getting currencies", dto.AppError);
            Assert.Empty(dto.List);
            _logger.Verify(l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
            _logger.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ACancelledRequestIsRethrown()
        {
            _currencies.Setup(r => r.GetCurrencies(It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                _service.GetCurrencies(new CancellationToken(canceled: true)));

            _logger.VerifyNoOtherCalls();
        }
    }
}
