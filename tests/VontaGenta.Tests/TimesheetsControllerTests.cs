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
    public sealed class TimesheetsControllerTests : IDisposable
    {
        private const int OrgId = 7;
        private const int TimesheetId = 3;
        private const string UserId = "user-1";
        private const string TimeZoneId = "Asia/Singapore";
        private const string Error = "Error: Not found";
        private const string ListError = "Error getting projects: Database down";

        private readonly Mock<ITimesheetsService> _timesheets = new();
        private readonly Mock<IProjectsService> _projects = new();
        private readonly Mock<IAppTimeZonesService> _timeZones = new();
        private readonly DateTime _day = new(2026, 12, 20);
        private readonly DateTime _userNow = new(2026, 12, 24, 7, 5, 9);
        private readonly TimesheetFormViewModel _vm = new() { Name = "Typed name", ProjectID = 5, DateStart = new(2026, 12, 20), TimeStart = new(2026, 12, 20, 9, 0, 0), FilterByDate = new(2026, 12, 20) };
        private readonly TimesheetsController _controller;

        public TimesheetsControllerTests()
        {
            _projects.Setup(p => p.GetProjectsForOrg(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetProjectsDTO { List = [new Project { ID = 5, Name = "Website" }] });
            _timeZones.Setup(t => t.ConvertFromUtcToTimeZone(TimeZoneId, It.IsAny<DateTime>())).Returns(_userNow);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["SystemVersion"] = "1.5" })
                .Build();
            var httpContext = new DefaultHttpContext();
            _controller = new TimesheetsController(_timesheets.Object, _projects.Object, _timeZones.Object, config)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
                CurrentUser = new ApplicationUser { Id = UserId, TimeZone = new AppTimeZone { ZoneId = TimeZoneId } },
                ActiveOrg = new Org { ID = OrgId },
            };
        }

        public void Dispose() => _controller.Dispose();

        [Fact]
        public async Task IndexShowsTheDayWithEachDurationAndTheSystemVersion()
        {
            _timesheets.Setup(s => s.GetTimesheets(OrgId, null, TimeZoneId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetTimesheetsDTO
                {
                    FromDate = _day,
                    List = [new Timesheet { ID = 1, Name = "Done" }, new Timesheet { ID = 2, Name = "Open" }],
                    TimesheetDuration = new() { [1] = "01:30" },
                    TotalTimePerProject = new() { ["5:Website"] = new(1, 30, 0) },
                });

            var result = await _controller.Index(new TimesheetIndexViewModel(), CancellationToken.None);

            var vm = Assert.IsType<TimesheetIndexViewModel>(Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([("Done", "01:30"), ("Open", null)], vm.Timesheets.Select(t => (t.Name, (string?)t.Duration)));
            Assert.Equal(new TimeSpan(1, 30, 0), vm.TotalTimePerProject["5:Website"]);
            Assert.Equal(_day, vm.FilterByDate);
            Assert.Equal(_userNow, vm.Today);
            Assert.Equal(1.5f, vm.SystemVersion);
        }

        [Fact]
        public async Task ANewTimesheetGoesBackToTheDayItStartsOn()
        {
            _timesheets.Setup(s => s.GetNewTimesheet(UserId, TimeZoneId, _day))
                .Returns(new GetTimesheetDTO { Timesheet = new Timesheet { DateTimeStart = _day.AddHours(9) } });

            var result = await _controller.Create(_day, CancellationToken.None);

            var vm = Assert.IsType<TimesheetFormViewModel>(Assert.IsType<ViewResult>(result).Model);
            Assert.Equal(_day, vm.FilterByDate);
            Assert.Equal(_day.AddHours(9), vm.DateTimeStart);
            Assert.Equal("5", Assert.Single(vm.Projects).Value);
        }

        [Theory]
        [InlineData("Details")]
        [InlineData("Edit")]
        [InlineData("Delete")]
        public async Task ATimesheetThatCannotBeLoadedGoesBackToTheDayWithTheError(string action)
        {
            _timesheets.Setup(s => s.GetTimesheetAndRelatedFieldsById(OrgId, TimesheetId, TimeZoneId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetTimesheetDTO { AppError = Error });

            var result = action switch
            {
                "Details" => await _controller.Details(TimesheetId, _day, CancellationToken.None),
                "Edit" => await _controller.Edit(TimesheetId, _day, CancellationToken.None),
                _ => await _controller.Delete(TimesheetId, _day, CancellationToken.None),
            };

            AssertRedirectsToTheDay(result, "filterByDate");
            Assert.Equal([Error], _controller.TempData.ReadErrorMessages());
        }

        [Fact]
        public async Task CreateSavesTheInputAndGoesBackToTheDay()
        {
            Timesheet? saved = null;
            _timesheets.Setup(s => s.SaveTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .Callback((int _, Timesheet timesheet, string _, string _, CancellationToken _) => saved = timesheet)
                .ReturnsAsync(new SaveTimesheetDTO { Status = "Item saved" });

            AssertRedirectsToTheDay(await _controller.Create(_vm, CancellationToken.None), "FilterByDate");

            Assert.NotNull(saved);
            Assert.Equal((_vm.Name, 5, _vm.DateTimeStart), (saved.Name, saved.ProjectID, saved.DateTimeStart));
            Assert.Equal(["Item saved"], _controller.TempData.ReadStatusMessages());
        }

        [Fact]
        public async Task EditUpdatesTheTimesheetFromTheUrlAndGoesBackToTheDay()
        {
            Timesheet? saved = null;
            _timesheets.Setup(s => s.UpdateTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .Callback((int _, Timesheet timesheet, string _, string _, CancellationToken _) => saved = timesheet)
                .ReturnsAsync(new UpdateTimesheetDTO { Status = "Item updated" });

            AssertRedirectsToTheDay(await _controller.Edit(TimesheetId, _vm, CancellationToken.None), "FilterByDate");

            Assert.NotNull(saved);
            Assert.Equal(TimesheetId, saved.ID);
            Assert.Equal((_vm.Name, 5, _vm.DateTimeStart), (saved.Name, saved.ProjectID, saved.DateTimeStart));
            Assert.Equal(["Item updated"], _controller.TempData.ReadStatusMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveShowsTheFormAgainWithTheInputAndErrors(string action)
        {
            KeyValuePair<string, string>[] errors = [new("ProjectID", "A project must be set.")];
            _timesheets.Setup(s => s.SaveTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveTimesheetDTO { AppError = Error, AppErrorList = errors });
            _timesheets.Setup(s => s.UpdateTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateTimesheetDTO { AppError = Error, AppErrorList = errors });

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
            _timesheets.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveKeepsTheInputWhenTheListsCannotBeLoadedEither(string action)
        {
            SetUpListError();
            _timesheets.Setup(s => s.SaveTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveTimesheetDTO { AppError = Error });
            _timesheets.Setup(s => s.UpdateTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateTimesheetDTO { AppError = Error });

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
            _timesheets.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task ASaveDoesNotNeedTheLists(string action)
        {
            SetUpListError();
            _timesheets.Setup(s => s.SaveTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveTimesheetDTO { Status = "Saved" });
            _timesheets.Setup(s => s.UpdateTimesheet(OrgId, It.IsAny<Timesheet>(), UserId, TimeZoneId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateTimesheetDTO { Status = "Saved" });

            AssertRedirectsToTheDay(await Post(action), "FilterByDate");

            Assert.Equal(["Saved"], _controller.TempData.ReadStatusMessages());
            Assert.Empty(_controller.TempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData("Item deleted", null)]
        [InlineData(null, Error)]
        public async Task DeleteGoesBackToTheDayWithTheResult(string? status, string? error)
        {
            _timesheets.Setup(s => s.DeleteTimesheet(OrgId, TimesheetId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DeleteTimesheetDTO { Status = status, AppError = error });

            AssertRedirectsToTheDay(await _controller.DeleteConfirmed(TimesheetId, _day, CancellationToken.None), "filterByDate");

            Assert.Equal(status == null ? [] : [status], _controller.TempData.ReadStatusMessages());
            Assert.Equal(error == null ? [] : [error], _controller.TempData.ReadErrorMessages());
        }

        private void SetUpListError() =>
            _projects.Setup(p => p.GetProjectsForOrg(OrgId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetProjectsDTO { AppError = "Database down" });

        private Task<IActionResult> Post(string action) =>
            action == "Create"
                ? _controller.Create(_vm, CancellationToken.None)
                : _controller.Edit(TimesheetId, _vm, CancellationToken.None);

        private void AssertRedirectsToTheDay(IActionResult result, string routeKey)
        {
            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal(_day, redirect.RouteValues![routeKey]);
        }
    }
}
