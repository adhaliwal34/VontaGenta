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
    public class ProjectsControllerTests
    {
        private const int OrgId = 7;
        private const string UserId = "user-1";
        private const string Error = "Error on save";

        private readonly Mock<IProjectsService> _projects = new();
        private readonly Mock<IClientsService> _clients = new();
        private readonly ProjectFormViewModel _vm = new() { Name = "Typed name", ClientID = 5 };

        public ProjectsControllerTests()
        {
            _projects.Setup(s => s.SaveProject(OrgId, It.IsAny<Project>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveProjectDTO { AppError = Error });
            _projects.Setup(s => s.UpdateProject(OrgId, It.IsAny<Project>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateProjectDTO { AppError = Error });
            SetUpClients(new GetClientsDTO { List = [new Client { ID = 5, Name = "Client" }] });
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveShowsTheFormAgainWithTheInputAndClients(string action)
        {
            using var controller = CreateController();

            var result = await Post(controller, action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal("5", Assert.Single(_vm.Clients).Value);
            Assert.Equal([Error], controller.TempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveKeepsTheInputWhenTheClientsCannotBeLoadedEither(string action)
        {
            SetUpClients(new GetClientsDTO { AppError = "Database down" });
            using var controller = CreateController();

            var result = await Post(controller, action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([Error, "Error getting clients: Database down"], controller.TempData.ReadErrorMessages());
        }

        private Task<IActionResult> Post(ProjectsController controller, string action) =>
            action == "Create"
                ? controller.Create(_vm, CancellationToken.None)
                : controller.Edit(3, _vm, CancellationToken.None);

        private void SetUpClients(GetClientsDTO dto) =>
            _clients.Setup(s => s.GetClientsForOrg(OrgId, UserId, It.IsAny<CancellationToken>())).ReturnsAsync(dto);

        private ProjectsController CreateController()
        {
            var httpContext = new DefaultHttpContext();
            return new ProjectsController(_projects.Object, _clients.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
                CurrentUser = new ApplicationUser { Id = UserId },
                ActiveOrg = new Org { ID = OrgId },
            };
        }
    }
}
