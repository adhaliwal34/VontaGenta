using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class ApplicationUsersServiceTests
    {
        private const string UserId = "user-1";

        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly ApplicationUsersService _service;

        public ApplicationUsersServiceTests()
        {
            _service = new ApplicationUsersService(_unitOfWork.Object);
        }

        [Fact]
        public async Task ReturnsTheUser()
        {
            var user = new ApplicationUser { Id = UserId };
            _unitOfWork.Setup(u => u.ApplicationUsers.GetAppUserAndRelatedFields(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

            var dto = await _service.GetAppUserAndRelatedFields(UserId, CancellationToken.None);

            Assert.True(dto.IsSuccess);
            Assert.Same(user, dto.User);
        }

        [Fact]
        public async Task ReportsAMissingUserAsNotFound()
        {
            _unitOfWork.Setup(u => u.ApplicationUsers.GetAppUserAndRelatedFields(UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((ApplicationUser?)null);

            var dto = await _service.GetAppUserAndRelatedFields(UserId, CancellationToken.None);

            Assert.Equal("Error: Not found", dto.AppError);
        }

        [Fact]
        public async Task ADatabaseErrorReachesTheCaller()
        {
            var exception = new InvalidOperationException("Database down");
            _unitOfWork.Setup(u => u.ApplicationUsers.GetAppUserAndRelatedFields(UserId, It.IsAny<CancellationToken>())).ThrowsAsync(exception);

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _service.GetAppUserAndRelatedFields(UserId, CancellationToken.None));

            Assert.Same(exception, thrown);
        }
    }
}
