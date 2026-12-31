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
    public sealed class ClientsControllerTests : IDisposable
    {
        private const int OrgId = 7;
        private const int ClientId = 3;
        private const string UserId = "user-1";
        private const string Error = "Error: Not found";

        private readonly Mock<IClientsService> _clients = new();
        private readonly ClientFormViewModel _vm = new() { Name = "Typed name", Description = "Typed description" };
        private readonly ClientsController _controller;

        public ClientsControllerTests()
        {
            var httpContext = new DefaultHttpContext();
            _controller = new ClientsController(_clients.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext },
                TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>()),
                CurrentUser = new ApplicationUser { Id = UserId },
                ActiveOrg = new Org { ID = OrgId },
            };
        }

        public void Dispose() => _controller.Dispose();

        [Fact]
        public async Task IndexListsTheOrgsClients()
        {
            var creator = new ApplicationUser { FirstNames = "Ann", LastName = "Smith" };
            _clients.Setup(s => s.GetClientsForOrg(OrgId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetClientsDTO { List = [new Client { ID = ClientId, Name = "Client", User = creator }] });

            var result = await _controller.Index(new ClientIndexViewModel(), CancellationToken.None);

            var client = Assert.Single(Assert.IsType<ClientIndexViewModel>(Assert.IsType<ViewResult>(result).Model).List);
            Assert.Equal((ClientId, "Client", "Ann Smith"), (client.ID, client.Name, client.UserName));
        }

        [Theory]
        [InlineData("Details")]
        [InlineData("Edit")]
        [InlineData("Delete")]
        public async Task AMissingIdIsNotFound(string action)
        {
            Assert.IsType<NotFoundResult>(await Get(action, null));
            _clients.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("Details")]
        [InlineData("Edit")]
        [InlineData("Delete")]
        public async Task AClientThatCannotBeLoadedGoesBackToTheListWithTheError(string action)
        {
            _clients.Setup(s => s.GetClientAndRelatedFields(OrgId, ClientId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new GetClientDTO { AppError = Error });

            AssertRedirectsToIndex(await Get(action, ClientId));
            Assert.Equal([Error], _controller.TempData.ReadErrorMessages());
        }

        [Fact]
        public async Task CreateSavesTheClientForTheUserAndActiveOrg()
        {
            Client? saved = null;
            _clients.Setup(s => s.SaveClient(OrgId, It.IsAny<Client>(), UserId, It.IsAny<CancellationToken>()))
                .Callback((int _, Client client, string _, CancellationToken _) => saved = client)
                .ReturnsAsync(new SaveClientDTO { Status = "Item saved" });

            AssertRedirectsToIndex(await _controller.Create(_vm, CancellationToken.None));

            Assert.NotNull(saved);
            Assert.Equal((UserId, OrgId, _vm.Name, _vm.Description), (saved.AppUserID, saved.OrgID, saved.Name, saved.Description));
            Assert.Equal(["Item saved"], _controller.TempData.ReadStatusMessages());
        }

        [Fact]
        public async Task EditUpdatesTheClientFromTheUrl()
        {
            Client? updated = null;
            _clients.Setup(s => s.UpdateClient(OrgId, It.IsAny<Client>(), UserId, It.IsAny<CancellationToken>()))
                .Callback((int _, Client client, string _, CancellationToken _) => updated = client)
                .ReturnsAsync(new UpdateClientDTO { Status = "Item updated" });

            AssertRedirectsToIndex(await _controller.Edit(ClientId, _vm, CancellationToken.None));

            Assert.NotNull(updated);
            Assert.Equal((ClientId, _vm.Name), (updated.ID, updated.Name));
            Assert.Equal(["Item updated"], _controller.TempData.ReadStatusMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AFailedSaveShowsTheFormAgainWithTheInput(string action)
        {
            _clients.Setup(s => s.SaveClient(OrgId, It.IsAny<Client>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaveClientDTO { AppError = Error });
            _clients.Setup(s => s.UpdateClient(OrgId, It.IsAny<Client>(), UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new UpdateClientDTO { AppError = Error });

            var result = await Post(action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            Assert.Equal([Error], _controller.TempData.ReadErrorMessages());
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Edit")]
        public async Task AnInvalidFormIsShownAgainWithoutSaving(string action)
        {
            _controller.ModelState.AddModelError("Name", "Required");

            var result = await Post(action);

            Assert.Same(_vm, Assert.IsType<ViewResult>(result).Model);
            _clients.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("Item deleted", null)]
        [InlineData(null, Error)]
        public async Task DeleteGoesBackToTheListWithTheResult(string? status, string? error)
        {
            _clients.Setup(s => s.DeleteClient(OrgId, ClientId, UserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DeleteClientDTO { Status = status, AppError = error });

            AssertRedirectsToIndex(await _controller.DeleteConfirmed(ClientId, CancellationToken.None));

            Assert.Equal(status == null ? [] : [status], _controller.TempData.ReadStatusMessages());
            Assert.Equal(error == null ? [] : [error], _controller.TempData.ReadErrorMessages());
        }

        private Task<IActionResult> Get(string action, int? id) => action switch
        {
            "Details" => _controller.Details(id, CancellationToken.None),
            "Edit" => _controller.Edit(id, CancellationToken.None),
            _ => _controller.Delete(id, CancellationToken.None),
        };

        private Task<IActionResult> Post(string action) =>
            action == "Create"
                ? _controller.Create(_vm, CancellationToken.None)
                : _controller.Edit(ClientId, _vm, CancellationToken.None);

        private static void AssertRedirectsToIndex(IActionResult result) =>
            Assert.Equal("Index", Assert.IsType<RedirectToActionResult>(result).ActionName);
    }
}
