using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class TimeZoneListServiceTests
    {
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly TimeZoneListService _service;

        public TimeZoneListServiceTests()
        {
            _service = new TimeZoneListService(_unitOfWork.Object);
        }

        [Fact]
        public async Task GetTimeZonesReturnsTheList()
        {
            List<AppTimeZone> timeZones = [new() { ID = 4, FriendlyName = "Singapore" }];
            _unitOfWork.Setup(u => u.AppTimeZones.GetTimeZones(It.IsAny<CancellationToken>())).ReturnsAsync(timeZones);

            var dto = await _service.GetTimeZones(CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(timeZones, dto.List);
        }

        [Fact]
        public async Task ADatabaseErrorReachesTheCaller()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.AppTimeZones.GetTimeZones(It.IsAny<CancellationToken>())).ThrowsAsync(exception);

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => _service.GetTimeZones(CancellationToken.None));

            Assert.Same(exception, thrown);
        }
    }
}
