using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class OrgInvitesServiceTests
    {
        [Fact]
        public async Task GetAllInvitesToUserReturnsAnErrorWhenTheRepoFails()
        {
            // The repo logs a database error and returns null
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.OrgInvites.GetAllInvitesToUser("user-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync((List<OrgInvite>?)null);

            // This method doesn't use the UserManager
            var service = new OrgInvitesService(null!, unitOfWork.Object);
            var dto = await service.GetAllInvitesToUser("user-1", CancellationToken.None);

            Assert.False(dto.IsSuccess);
            Assert.Equal("Error getting invites to orgs.", dto.AppError);
        }
    }
}
