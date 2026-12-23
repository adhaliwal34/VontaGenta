using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using VontaGenta.Controllers;
using VontaGenta.Data;
using VontaGenta.Entities;
using VontaGenta.Filters;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class RequireActiveOrgFilterTests
    {
        private readonly Mock<IUserOrgsService> _userOrgsService = new();

        [Fact]
        public async Task ADatabaseErrorIsNotTurnedIntoTheNoActiveOrgRedirect()
        {
            _userOrgsService.Setup(s => s.GetActiveOrg("user-1", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Database down"));
            var context = CreateContext();

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => RunFilter(context));

            Assert.Equal("Database down", thrown.Message);
            Assert.Null(context.Result);
        }

        [Fact]
        public async Task AUserWithNoActiveOrgIsRedirectedToTheOrgsPage()
        {
            _userOrgsService.Setup(s => s.GetActiveOrg("user-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetActiveOrgDTO { AppError = "Active org not found" });
            var context = CreateContext();

            await RunFilter(context);

            var redirect = Assert.IsType<RedirectToActionResult>(context.Result);
            Assert.Equal("Orgs", redirect.ControllerName);
            Assert.Equal("Index", redirect.ActionName);
        }

        private static Task RunFilter(ActionExecutingContext context) =>
            new RequireActiveOrgAttribute().OnActionExecutionAsync(context,
                () => throw new InvalidOperationException("The action must not run"));

        private ActionExecutingContext CreateContext()
        {
            var appUserRepo = new Mock<IAppUserRepo>();
            appUserRepo.Setup(r => r.GetAppUserAndRelatedFields(It.IsAny<string?>()))
                .ReturnsAsync(new AppUser { Id = "user-1" });

            var httpContext = new DefaultHttpContext
            {
                RequestServices = new ServiceCollection()
                    .AddSingleton(appUserRepo.Object)
                    .AddSingleton(_userOrgsService.Object)
                    .BuildServiceProvider()
            };
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor { EndpointMetadata = [] });

            return new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new TestController());
        }

        private sealed class TestController : BaseController
        {
        }
    }
}
