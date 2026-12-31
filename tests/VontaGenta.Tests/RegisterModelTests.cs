using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using VontaGenta.Areas.Identity.Pages.Account;
using VontaGenta.Entities;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class RegisterModelTests
    {
        private readonly Mock<IHcaptchaService> _hcaptcha = new();
        private readonly Mock<UserManager<AppUser>> _userManager;
        private readonly RegisterModel _page;

        public RegisterModelTests()
        {
            var userStore = new Mock<IUserStore<AppUser>>();
            userStore.As<IUserEmailStore<AppUser>>();

            _userManager = new Mock<UserManager<AppUser>>(userStore.Object, null!, null!, null!, null!, null!, null!, null!, null!);
            _userManager.Setup(m => m.SupportsUserEmail).Returns(true);

            var signInManager = new Mock<SignInManager<AppUser>>(_userManager.Object, Mock.Of<IHttpContextAccessor>(),
                Mock.Of<IUserClaimsPrincipalFactory<AppUser>>(), null!, null!, null!, null!);

            var timeZones = new Mock<ITimeZoneListService>();
            timeZones.Setup(r => r.GetTimeZones(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetTimeZonesDTO { List = [new AppTimeZone { ID = 4, FriendlyName = "Singapore" }] });

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["RegistrationEnabled"] = "true" })
                .Build();

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Form = new FormCollection([]);

            _hcaptcha.Setup(s => s.VerifyResponse(It.IsAny<string>())).ReturnsAsync(new HcaptchaDTO());

            _page = new RegisterModel(_userManager.Object, userStore.Object, signInManager.Object,
                Mock.Of<ILogger<RegisterModel>>(), Mock.Of<IEmailService>(), config, _hcaptcha.Object, timeZones.Object)
            {
                PageContext = new PageContext { HttpContext = httpContext },
                Input = new RegisterModel.InputModel { Email = "user@example.com", Password = "password", TimeZoneId = 4 }
            };
        }

        [Fact]
        public async Task AFailedHcaptchaCheckKeepsTheTimeZones()
        {
            _hcaptcha.Setup(s => s.VerifyResponse(It.IsAny<string>())).ReturnsAsync(new HcaptchaDTO { AppError = "Failed" });

            await PostAndCheckTimeZones();

            Assert.NotNull(_page.HcaptchaError);
        }

        [Fact]
        public async Task AnInvalidFormKeepsTheTimeZones()
        {
            _page.ModelState.AddModelError("Input.LastName", "Required");

            await PostAndCheckTimeZones();
        }

        [Fact]
        public async Task ARejectedUserKeepsTheTimeZones()
        {
            _userManager.Setup(m => m.CreateAsync(It.IsAny<AppUser>(), "password"))
                .ReturnsAsync(IdentityResult.Failed(new IdentityErrorDescriber().PasswordRequiresDigit()));

            await PostAndCheckTimeZones();

            Assert.Equal(1, _page.ModelState.ErrorCount);
        }

        private async Task PostAndCheckTimeZones()
        {
            var result = await _page.OnPostAsync(CancellationToken.None, "/");

            Assert.IsType<PageResult>(result);
            Assert.Equal("4", Assert.Single(_page.Input.TimeZonesSelectList).Value);
        }
    }
}
