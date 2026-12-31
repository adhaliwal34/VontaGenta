using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using VontaGenta.Controllers;
using VontaGenta.Entities;
using VontaGenta.Models;
using VontaGenta.Services;
using VontaGenta.ViewHelpers;

namespace VontaGenta.Tests
{
    public class OrgsControllerTests
    {
        [Fact]
        public async Task IndexStillShowsThePageWithAnErrorWhenLoadingInvitesFails()
        {
            const string error = "Error getting invites to orgs.";

            var orgsService = new Mock<IOrgsService>();
            orgsService.Setup(s => s.GetOrgs("user-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetOrgsDTO { ListHasActiveOrg = true });

            var invitesService = new Mock<IOrgInvitesService>();
            invitesService.Setup(s => s.GetAllInvitesToUser("user-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetOrgInvitesDTO { AppError = error });

            var httpContext = new DefaultHttpContext();
            using var controller = new OrgsController(orgsService.Object, Mock.Of<IUserOrgsService>(),
                invitesService.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                CurrentUser = new ApplicationUser { Id = "user-1" },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
            };

            var result = await controller.Index(CancellationToken.None);

            var view = Assert.IsType<ViewResult>(result);
            // The view needs a list, even an empty one
            Assert.Empty(Assert.IsType<OrgIndexViewModel>(view.Model).OrgInvites);
            Assert.Equal([error], controller.TempData.ReadErrorMessages());
        }
    }
}
