using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using VontaGenta.Controllers;
using VontaGenta.Filters;
using VontaGenta.ViewHelpers;

namespace VontaGenta.Tests
{
    public class RequireFinanceFilterTests
    {
        [Fact]
        public async Task AUserWithoutFinanceAccessIsSentToTheOrgsPageWithAnError()
        {
            using var controller = CreateController(hasFinanceAccess: false);

            var (context, actionRan) = await RunFilter(controller);

            Assert.False(actionRan);
            var redirect = Assert.IsType<RedirectToActionResult>(context.Result);
            Assert.Equal("Orgs", redirect.ControllerName);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal(["Error: Action not allowed"], controller.TempData.ReadErrorMessages());
        }

        [Fact]
        public async Task TheActionRunsForAUserWithFinanceAccess()
        {
            using var controller = CreateController(hasFinanceAccess: true);

            var (context, actionRan) = await RunFilter(controller);

            Assert.True(actionRan);
            Assert.Null(context.Result);
        }

        [Fact]
        public void RevenuesNeedAnActiveOrgAndThenFinanceAccess()
        {
            Assert.NotNull(typeof(RevenuesController).GetCustomAttribute<RequireActiveOrgAttribute>());
            var filter = typeof(RevenuesController).GetCustomAttribute<RequireFinanceAttribute>();

            // [RequireActiveOrg] has the default order, 0
            Assert.True(filter?.Order > 0);
        }

        private static async Task<(ActionExecutingContext Context, bool ActionRan)> RunFilter(BaseController controller)
        {
            var actionContext = new ActionContext(controller.HttpContext, new RouteData(), new ActionDescriptor());
            var context = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), controller);
            var actionRan = false;

            await new RequireFinanceAttribute().OnActionExecutionAsync(context, () =>
            {
                actionRan = true;
                return Task.FromResult(new ActionExecutedContext(actionContext, [], controller));
            });

            return (context, actionRan);
        }

        private static TestController CreateController(bool hasFinanceAccess)
        {
            var httpContext = new DefaultHttpContext();

            return new TestController
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
                HasFinanceAccess = hasFinanceAccess
            };
        }

        private sealed class TestController : BaseController
        {
        }
    }
}
