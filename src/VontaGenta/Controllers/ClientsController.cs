using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VontaGenta.Entities;
using VontaGenta.Filters;
using VontaGenta.Mapping;
using VontaGenta.Models;
using VontaGenta.Services;

namespace VontaGenta.Controllers
{
    [Authorize]
    [RequireActiveOrg]
    public class ClientsController : BaseController
    {
        private readonly IClientsService _clientsService;

        public ClientsController(IClientsService clientsService)
        {
            _clientsService = clientsService;
        }

        // GET: Clients
        public async Task<IActionResult> Index(ClientIndexViewModel vm, CancellationToken ct)
        {
            // This action is often redirected to with status messages and should maintain that data.
            var existingStatus = GetStatus();

            var dto = await _clientsService.GetClientsForOrg(ActiveOrg.ID, CurrentUser.Id, ct);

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

            var dto = await _clientsService.GetClientAndRelatedFields(ActiveOrg.ID, id.Value, ct);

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
        public IActionResult Create()
        {
            var vm = new ClientFormViewModel();

            return View(vm);
        }

        // POST: Clients/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ClientFormViewModel vm, CancellationToken ct)
        {
            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            try
            {
                var client = new Client
                {
                    AppUserID = CurrentUser.Id,
                    OrgID = ActiveOrg.ID
                };

                vm.MapTo(client);

                var dto = await _clientsService.SaveClient(ActiveOrg.ID, client, CurrentUser.Id, ct);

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

            var dto = await _clientsService.GetClientAndRelatedFields(ActiveOrg.ID, id.Value, ct);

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
            if (!ModelState.IsValid)
            {
                return View(vm);
            }

            try
            {
                var editedClient = new Client { ID = id };

                vm.MapTo(editedClient);

                var dto = await _clientsService.UpdateClient(ActiveOrg.ID, editedClient, CurrentUser.Id, ct);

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

            var dto = await _clientsService.GetClientAndRelatedFields(ActiveOrg.ID, id.Value, ct);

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
            try
            {
                var dto = await _clientsService.DeleteClient(ActiveOrg.ID, id, CurrentUser.Id, ct);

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
