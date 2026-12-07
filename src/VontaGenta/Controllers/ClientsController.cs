using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Entities;
using VontaGenta.Mapping;
using VontaGenta.Models;
using VontaGenta.Services;

namespace VontaGenta.Controllers
{
    [Authorize]
    public class ClientsController : BaseController
    {
        private readonly ICurrentUser _currentUser;
        private readonly IClientsService _clientsService;

        public ClientsController(ICurrentUser currentUser,
            IClientsService clientsService,
            IUserOrgsService userOrgsService) : base(userOrgsService)
        {
            _currentUser = currentUser;
            _clientsService = clientsService;
        }

        // GET: Clients
        public async Task<IActionResult> Index(ClientIndexViewModel vm, CancellationToken ct)
        {
            // This action is often redirected to with status messages and should maintain that data.
            var existingStatus = GetStatus();

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _clientsService.GetClientsForMemberOrg(activeOrg.ID, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError($"{dto.AppError}");
            }

            if (existingStatus != null || dto.Status != null)
            {
                SetStatus($"{existingStatus} {dto.Status}");
                // Don't redirect from here. No sensible place to redirect to.
            }

            foreach (var item in dto.List)
            {
                vm.List.Add(item.ToDetailsViewModel());
            }

            return View(vm);
        }

        // GET: Clients/Details/5
        public async Task<IActionResult> Details(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _clientsService.GetClientAndRelatedFields(id.Value, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new ClientDetailsViewModel();

            dto.Client.MapTo(vm);

            return View(vm);
        }

        // GET: Clients/Create
        public async Task<IActionResult> Create(CancellationToken ct)
        {
            var vm = new ClientFormViewModel();

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            return View(vm);
        }

        // POST: Clients/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ClientFormViewModel vm, CancellationToken ct)
        {
            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            try
            {
                var client = new Client
                {
                    AppUserID = userId,
                    OrgID = activeOrg.ID
                };

                vm.MapTo(client);

                var dto = await _clientsService.SaveClient(client, userId, ct);

                if (!dto.IsSuccess)
                {
                    SetError(dto.AppError);
                    return View(vm);
                }

                SetStatus(dto.Status);
            }
            catch (Exception)
            {
                //TODO log error
                SetError("Error on create");
                return View(vm);
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Clients/Edit/5
        public async Task<IActionResult> Edit(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _clientsService.GetClientAndRelatedFields(id.Value, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new ClientFormViewModel();

            dto.Client.MapTo(vm);

            return View(vm);
        }

        // POST: Clients/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ClientFormViewModel vm, CancellationToken ct)
        {
            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            try
            {
                var editedClient = new Client { ID = id };

                vm.MapTo(editedClient);

                var dto = await _clientsService.UpdateClient(editedClient, userId, ct);

                if (!dto.IsSuccess)
                {
                    SetError(dto.AppError);
                    return View(vm);
                }

                SetStatus(dto.Status);
            }
            catch (Exception)
            {
                //TODO log error
                SetError("Error on update");
                return View(vm);
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Clients/Delete/5
        public async Task<IActionResult> Delete(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            var dto = await _clientsService.GetClientAndRelatedFields(id.Value, userId, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new ClientDetailsViewModel();

            dto.Client.MapTo(vm);

            return View(vm);
        }

        // POST: Clients/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken ct)
        {
            var userId = _currentUser.UserId ?? throw new InvalidOperationException("Logged in user not found");

            var activeOrg = await GetActiveOrgSetName(userId, ct);

            if (activeOrg == null)
            {
                return RedirectToAction("Index", "Orgs", new { error = 1 });
            }

            try
            {
                var dto = await _clientsService.DeleteClient(id, userId, ct);

                if (!dto.IsSuccess)
                {
                    SetError(dto.AppError);
                }

                SetStatus(dto.Status);
            }
            catch (Exception)
            {
                //TODO log error
                SetError("Error on delete");
                //TODO redirect to delete confirmation page
                return RedirectToAction(nameof(Index));
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
