using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using VontaGenta.Controllers;
using VontaGenta.Entities;
using VontaGenta.Models;
using VontaGenta.Services;
using VontaGenta.ViewHelpers;

namespace VontaGenta.Tests
{
    public sealed class RevenuesControllerTests : IDisposable
    {
        private const int OrgId = 7;
        private const int RevenueId = 3;
        private const string UserId = "user-1";
        private const string TimeZoneId = "Asia/Singapore";
        private const string Error = "Error: Not found";
        private const string ListError = "Error getting projects: Database down";

        private readonly Mock<IRevenuesService> _revenues = new();
        private readonly Mock<IProjectsService> _projects = new();
        private readonly Mock<ICurrenciesService> _currencies = new();
        private readonly Mock<IAppTimeZonesService> _timeZones = new();
        private readonly DateTime _day = new(2026, 12, 20);
        private readonly DateTime _userNow = new(2026, 12, 24, 7, 5, 9);
        private readonly RevenueFormViewModel _vm = new() { Description = "Typed description", Amount = 12.5m, ProjectID = 5, CurrencyID = 6, EntryDate = new(2026, 12, 20), FilterByDate = new(2026, 12, 20) };
        private readonly RevenuesController _controller;

        public RevenuesControllerTests()
        {
            _projects.Setup(p => p.GetProjectsForOrg(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetProjectsDTO { List = [new Project { ID = 5, Name = "Website" }] });
            _currencies.Setup(c => c.GetCurrencies(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetCurrenciesDTO { List = [new Currency { ID = 6, Name = "Pound", Code = "GBP" }] });
            _timeZones.Setup(t => t.ConvertFromUtcToTimeZone(TimeZoneId, It.IsAny<DateTime>())).Returns(_userNow);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["SystemVersion"] = "1.5" })
                .Build();
            var httpContext = new DefaultHttpContext();
            _controller = new RevenuesController(_revenues.Object, _projects.Object, _timeZones.Object, _currencies.Object, config)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
                CurrentUser = new ApplicationUser { Id = UserId, TimeZone = new AppTimeZone { ZoneId = TimeZoneId } },
                ActiveOrg = new Org { ID = OrgId },
            };
        }

        public void Dispose() => _controller.Dispose();

        [Fact]
        public async Task IndexShowsTheRevenuesForTheDayAndTheSystemVersion()
        {
            _revenues.Setup(s => s.GetRevenues(OrgId, null, TimeZoneId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetRevenuesDTO
                {
                    AppDate = _day,
                    List = [new Revenue { ID = 1, Amount = 12.5m, Currency = new Currency { Symbol = "£" }, Project = new Project { Name = "Website" } }],
                });

            var result = await _controller.Index(new RevenueIndexViewModel(), CancellationToken.None);

            var vm = Assert.IsType<RevenueIndexViewModel>(Assert.IsType<ViewResult>(result).Model);
            var revenue = Assert.Single(vm.Revenues);
            Assert.Equal((12.5m, "£", "Website"), (revenue.Amount, revenue.CurrencySymbol, revenue.ProjectName));
            Assert.Equal(_day, vm.FilterByDate);
            Assert.Equal(_userNow, vm.Today);
            Assert.Equal(1.5f, vm.SystemVersion);
        }

        [Theory]
        [InlineData(null, "2026-12-24T07:05:09")]
        [InlineData("2026-12-24", "2026-12-24T07:05:09")]
        [InlineData("2026-12-20", "2026-12-20T00:00:00")]
        public async Task ANewRevenueIsForTheChosenDayOrTheUsersNow(string? filterByDate, string entryDate)
        {
            _revenues.Setup(s => s.GetNewRevenue(UserId, TimeZoneId, It.IsAny<DateTime?>()))
                .Returns((string _, string _, DateTime? date) => new GetRevenueDTO { Revenue = new Revenue { EntryDate = date!.Value } });

            var result = await _controller.Create(filterByDate == null ? null : ParseDate(filterByDate), CancellationToken.None);

            var vm = Assert.IsType<RevenueFormViewModel>(Assert.IsType<ViewResult>(result).Model);
            Assert.Equal(ParseDate(entryDate), vm.EntryDate);
            Assert.Equal("5", Assert.Single(vm.Projects).Value);
            Assert.Equal("6", Assert.Single(vm.Currencies).Value);
        }

        [Theory]
        [InlineData("Details")]
        [InlineData("Edit")]
        [InlineData("Delete")]
        public async Task ARevenueThatCannotBeLoadedGoesBackToTheDayWithTheError(string action)
        {
            _revenues.Setup(s => s.GetRevenueAndRelatedFieldsById(OrgId, RevenueId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetRevenueDTO { AppError = Error });

            var result = action switch
            {
                "Details" => await _controller.Details(RevenueId, _day, CancellationToken.None),
                "Edit" => await _controller.Edit(RevenueId, _day, CancellationToken.None),
                _ => await _controller.Delete(RevenueId, _day, CancellationToken.None),
            };

            AssertRedirectsToTheDay(result, "filterByDate");
            Assert.Equal([Error], _controller.TempData.ReadErrorMessages());
        }

        [Fact]
        public async Task CreateSavesTheInputAndGoesBackToTheDay()
        {
            Revenue? saved = null;
            _revenues.Setup(s => s.SaveRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .Callback((int _, Revenue revenue, string _, CancellationToken _) => saved = revenue)
                .ReturnsAsync(new SaveRevenueDTO { Status = "Item saved" });

            AssertRedirectsToTheDay(await _controller.Create(_vm, CancellationToken.None), "FilterByDate");

            Assert.NotNull(saved);
            Assert.Equal((_vm.Description, 12.5m, 5, 6), (saved.Description, saved.Amount, saved.ProjectID, saved.CurrencyID));
            Assert.Equal(["Item saved"], _controller.TempData.ReadStatusMessages());
        }

        [Fact]
        public async Task EditUpdatesTheRevenueFromTheUrlAndGoesBackToTheDay()
        {
            Revenue? saved = null;
            _revenues.Setup(s => s.UpdateRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .Callback((int _, Revenue revenue, string _, CancellationToken _) => saved = revenue)
                .ReturnsAsync(new UpdateRevenueDTO { Status = "Item updated" });

            AssertRedirectsToTheDay(await _controller.Edit(RevenueId, _vm, CancellationToken.None), "FilterByDate");

            Assert.NotNull(saved);
            Assert.Equal(RevenueId, saved.ID);
            Assert.Equal((_vm.Description, 12.5m, 5, 6), (saved.Description, saved.Amount, saved.ProjectID, saved.CurrencyID));
            Assert.Equal(["Item updated"], _controller.TempData.ReadStatusMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveShowsTheFormAgainWithTheInputAndErrors(string action)
        {
            KeyValuePair<string, string>[] errors = [new("ProjectID", "A project must be set.")];
            _revenues.Setup(s => s.SaveRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveRevenueDTO { AppError = Error, AppErrorList = errors });
            _revenues.Setup(s => s.UpdateRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateRevenueDTO { AppError = Error, AppErrorList = errors });

            var result = await Post(action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal("5", Assert.Single(_vm.Projects).Value);
            Assert.Equal([Error], _controller.TempData.ReadErrorMessages());
            Assert.Equal("A project must be set.", Assert.Single(_controller.ModelState[""]!.Errors).ErrorMessage);
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AnInvalidFormIsShownAgainWithoutSaving(string action)
        {
            _controller.ModelState.AddModelError("ProjectID", "Required");

            var result = await Post(action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal("5", Assert.Single(_vm.Projects).Value);
            _revenues.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveKeepsTheInputWhenTheListsCannotBeLoadedEither(string action)
        {
            SetUpListError();
            _revenues.Setup(s => s.SaveRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveRevenueDTO { AppError = Error });
            _revenues.Setup(s => s.UpdateRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateRevenueDTO { AppError = Error });

            var result = await Post(action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([Error, ListError], _controller.TempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AnInvalidFormKeepsTheInputWhenTheListsCannotBeLoaded(string action)
        {
            SetUpListError();
            _controller.ModelState.AddModelError("ProjectID", "Required");

            var result = await Post(action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([ListError], _controller.TempData.ReadErrorMessages());
            _revenues.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task ASaveDoesNotNeedTheLists(string action)
        {
            SetUpListError();
            _revenues.Setup(s => s.SaveRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveRevenueDTO { Status = "Saved" });
            _revenues.Setup(s => s.UpdateRevenue(OrgId, It.IsAny<Revenue>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateRevenueDTO { Status = "Saved" });

            AssertRedirectsToTheDay(await Post(action), "FilterByDate");

            Assert.Equal(["Saved"], _controller.TempData.ReadStatusMessages());
            Assert.Empty(_controller.TempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData("Item deleted", null)]
        [InlineData(null, Error)]
        public async Task DeleteGoesBackToTheDayWithTheResult(string? status, string? error)
        {
            _revenues.Setup(s => s.DeleteRevenue(OrgId, RevenueId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DeleteRevenueDTO { Status = status, AppError = error });

            AssertRedirectsToTheDay(await _controller.DeleteConfirmed(RevenueId, _day, CancellationToken.None), "filterByDate");

            Assert.Equal(status == null ? [] : [status], _controller.TempData.ReadStatusMessages());
            Assert.Equal(error == null ? [] : [error], _controller.TempData.ReadErrorMessages());
        }

        private void SetUpListError() =>
            _projects.Setup(p => p.GetProjectsForOrg(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetProjectsDTO { AppError = "Database down" });

        private Task<IActionResult> Post(string action) =>
            action == "Create"
                ? _controller.Create(_vm, CancellationToken.None)
                : _controller.Edit(RevenueId, _vm, CancellationToken.None);

        private static DateTime ParseDate(string date) => DateTime.Parse(date, CultureInfo.InvariantCulture);

        private void AssertRedirectsToTheDay(IActionResult result, string routeKey)
        {
            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal(_day, redirect.RouteValues![routeKey]);
        }
    }
}
