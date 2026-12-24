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
    public class CostCategoriesControllerTests
    {
        private const int OrgId = 7;
        private const string UserId = "user-1";
        private const string Error = "Error on save";

        private readonly Mock<ICostCategoriesService> _categories = new();
        private readonly CostCategoryFormViewModel _vm = new() { Name = "Typed name" };

        [Fact]
        public async Task AFailedCreateShowsTheFormAgainWithTheInput()
        {
            _categories.Setup(s => s.SaveCategory(OrgId, It.IsAny<Category>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveCategoryDTO { AppError = Error });
            using var controller = CreateController();

            var result = await controller.Create(_vm, CancellationToken.None);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([Error], controller.TempData.ReadErrorMessages());
        }

        [Fact]
        public async Task AFailedEditShowsTheFormAgainWithTheInput()
        {
            _categories.Setup(s => s.UpdateCategory(OrgId, It.IsAny<Category>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateCategoryDTO { AppError = Error });
            using var controller = CreateController();

            var result = await controller.Edit(3, _vm, CancellationToken.None);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([Error], controller.TempData.ReadErrorMessages());
        }

        private CostCategoriesController CreateController()
        {
            var httpContext = new DefaultHttpContext();
            return new CostCategoriesController(_categories.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
                CurrentUser = new AppUser { Id = UserId },
                ActiveOrg = new Org { ID = OrgId },
            };
        }
    }
}
