using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using VontaGenta.Controllers;
using VontaGenta.Entities;
using VontaGenta.Filters;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class LoadCurrentUserFilterTests
    {
        private const string UserId = "user-1";

        private readonly Mock<IApplicationUsersService> _usersService = new();
        private readonly Mock<IAuthenticationService> _authentication = new();
        private readonly TestController _controller = new();
        private bool _actionRan;

        [Fact]
        public async Task TheUserIsLoadedByTheIdInTheirLoginCookie()
        {
            var user = new ApplicationUser { Id = UserId };
            SetupUser().ReturnsAsync(new GetApplicationUserDTO { User = user });

            await RunFilter(CreateContext(UserId));

            Assert.Same(user, _controller.CurrentUser);
            Assert.True(_actionRan);
        }

        [Fact]
        public async Task ADatabaseErrorIsNotReportedAsAMissingUser()
        {
            SetupUser().ThrowsAsync(new InvalidOperationException("Database down"));
            var context = CreateContext(UserId);

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => RunFilter(context));

            Assert.Equal("Database down", thrown.Message);
            Assert.Null(context.Result);
            Assert.False(_actionRan);
            _authentication.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ADeletedUserIsLoggedOutAndSentToTheLoginPage()
        {
            SetupUser().ReturnsAsync(new GetApplicationUserDTO { AppError = "Error: Not found" });
            var context = CreateContext(UserId);

            await RunFilter(context);

            _authentication.Verify(a => a.SignOutAsync(context.HttpContext, IdentityConstants.ApplicationScheme, null), Times.Once);
            Assert.IsType<ChallengeResult>(context.Result);
            Assert.False(_actionRan);
        }

        [Fact]
        public async Task NobodyIsLoadedForAVisitorWhoIsNotLoggedIn()
        {
            await RunFilter(CreateContext(userId: null));

            Assert.True(_actionRan);
            Assert.Throws<InvalidOperationException>(() => _controller.CurrentUser);
            _usersService.VerifyNoOtherCalls();
        }

        [Fact]
        public void EveryBaseControllerHasTheFilterAndItRunsBeforeTheActiveOrgFilter()
        {
            var filter = typeof(TestController).GetCustomAttribute<LoadCurrentUserAttribute>(inherit: true);

            Assert.NotNull(filter);
            // Filters without an order, such as [RequireActiveOrg], have 0
            Assert.True(filter.Order < 0);
            Assert.False(typeof(IOrderedFilter).IsAssignableFrom(typeof(RequireActiveOrgAttribute)));
        }

        private Moq.Language.Flow.ISetup<IApplicationUsersService, Task<GetApplicationUserDTO>> SetupUser() =>
            _usersService.Setup(s => s.GetAppUserAndRelatedFields(UserId, It.IsAny<CancellationToken>()));

        private Task RunFilter(ActionExecutingContext context) =>
            new LoadCurrentUserAttribute().OnActionExecutionAsync(context, () =>
            {
                _actionRan = true;
                return Task.FromResult(new ActionExecutedContext(context, [], _controller));
            });

        private ActionExecutingContext CreateContext(string? userId)
        {
            var identity = userId == null
                ? new ClaimsIdentity()
                : new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], authenticationType: "Test");
            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity),
                RequestServices = new ServiceCollection()
                    .AddSingleton(_usersService.Object)
                    .AddSingleton(_authentication.Object)
                    .BuildServiceProvider()
            };
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor { EndpointMetadata = [] });

            return new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), _controller);
        }

        private sealed class TestController : BaseController
        {
        }
    }
}
