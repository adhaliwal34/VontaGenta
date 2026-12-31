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
    public class CostEntriesControllerTests
    {
        private const int OrgId = 7;
        private const string UserId = "user-1";
        private const string Error = "Error on save";
        private const string ListError = "Error getting projects: Database down";

        private readonly Mock<ICostCategoriesService> _categories = new();
        private readonly Mock<ICostEntriesService> _costEntries = new();
        private readonly Mock<IProjectsService> _projects = new();
        private readonly Mock<ICurrenciesService> _currencies = new();
        private readonly CostEntryFormViewModel _vm = new() { Name = "Typed name", ProjectID = 5 };

        public CostEntriesControllerTests()
        {
            _costEntries.Setup(s => s.SaveCostEntry(OrgId, It.IsAny<CostEntry>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveCostEntryDTO { AppError = Error });
            _costEntries.Setup(s => s.UpdateCostEntry(OrgId, It.IsAny<CostEntry>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateCostEntryDTO { AppError = Error });
            _categories.Setup(s => s.GetCategoriesForOrg(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetCategoriesDTO { List = [new Category { ID = 6, Name = "Category" }] });
            _currencies.Setup(s => s.GetCurrencies(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetCurrenciesDTO { List = [new Currency { ID = 8, Name = "Pound" }] });
            SetUpProjects(new GetProjectsDTO { List = [new Project { ID = 5, Name = "Project" }] });
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveShowsTheFormAgainWithTheInputAndLists(string action)
        {
            using var controller = CreateController();

            var result = await Post(controller, action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal("5", Assert.Single(_vm.Projects).Value);
            Assert.Equal("6", Assert.Single(_vm.Categories).Value);
            Assert.Equal("8", Assert.Single(_vm.Currencies).Value);
            Assert.Equal([Error], controller.TempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveKeepsTheInputWhenTheListsCannotBeLoadedEither(string action)
        {
            SetUpProjects(new GetProjectsDTO { AppError = "Database down" });
            using var controller = CreateController();

            var result = await Post(controller, action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([Error, ListError], controller.TempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AnInvalidFormKeepsTheInputWhenTheListsCannotBeLoaded(string action)
        {
            SetUpProjects(new GetProjectsDTO { AppError = "Database down" });
            using var controller = CreateController();
            controller.ModelState.AddModelError("Name", "Required");

            var result = await Post(controller, action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([ListError], controller.TempData.ReadErrorMessages());
        }

        private Task<IActionResult> Post(CostEntriesController controller, string action) =>
            action == "Create"
                ? controller.Create(_vm, CancellationToken.None)
                : controller.Edit(3, _vm, CancellationToken.None);

        private void SetUpProjects(GetProjectsDTO dto) =>
            _projects.Setup(s => s.GetProjectsForOrg(OrgId, It.IsAny<CancellationToken>())).ReturnsAsync(dto);

        private CostEntriesController CreateController()
        {
            var httpContext = new DefaultHttpContext();
            return new CostEntriesController(_categories.Object, _costEntries.Object, _projects.Object, _currencies.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
                CurrentUser = new ApplicationUser { Id = UserId },
                ActiveOrg = new Org { ID = OrgId },
            };
        }
    }
}
