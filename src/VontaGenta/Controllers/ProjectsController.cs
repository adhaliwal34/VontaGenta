using System.Globalization;
using System.Text;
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
    public class ProjectsController : BaseController
    {
        private readonly IProjectsService _projectsService;
        private readonly IClientsService _clientsService;

        public ProjectsController(IProjectsService projectsService,
            IClientsService clientsService)
        {
            _projectsService = projectsService;
            _clientsService = clientsService;
        }

        // GET: Projects
        public async Task<IActionResult> Index(ProjectIndexViewModel vm, CancellationToken ct)
        {
            // This action is often redirected to with status messages and should maintain that data.
            var existingStatus = GetStatus();

            var dto = await _projectsService.GetProjectsForOrg(ActiveOrg.ID, ct);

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

        // GET: Projects/Details/5
        public async Task<IActionResult> Details(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _projectsService.GetProjectAndRelatedFields(ActiveOrg.ID, id.Value, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new ProjectDetailsViewModel();

            dto.Project.MapTo(vm);

            return View(vm);
        }

        // GET: Projects/Create
        public async Task<IActionResult> Create(CancellationToken ct)
        {
            var vm = new ProjectFormViewModel();

            var errors = await PopulateCreateViewModelSelectLists(vm, CurrentUser.Id, ActiveOrg.ID, ct);

            if (!string.IsNullOrEmpty(errors))
            {
                SetError(errors);
                return RedirectToAction(nameof(Index));
            }

            return View(vm);
        }

        // POST: Projects/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ProjectFormViewModel vm, CancellationToken ct)
        {
            if (!ModelState.IsValid)
            {
                var errors = await PopulateCreateViewModelSelectLists(vm, CurrentUser.Id, ActiveOrg.ID, ct);

                // TODO ensure model errors not overwritten.
                if (!string.IsNullOrEmpty(errors))
                {
                    SetError(errors);
                }

                return View(vm);
            }

            var project = new Project
            {
                AppUserID = CurrentUser.Id,
                OrgID = ActiveOrg.ID
            };

            vm.MapTo(project);

            var dto = await _projectsService.SaveProject(ActiveOrg.ID, project, CurrentUser.Id, ct);

            if (!dto.IsSuccess)
            {
                var errors = await PopulateCreateViewModelSelectLists(vm, CurrentUser.Id, ActiveOrg.ID, ct);

                // TODO ensure model errors not overwritten.
                if (!string.IsNullOrEmpty(errors))
                {
                    SetError(errors);
                }

                SetError(dto.AppError);
            }
            else
            {
                SetStatus(dto.Status);
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Projects/Edit/5
        public async Task<IActionResult> Edit(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var vm = new ProjectFormViewModel();

            var errors = await PopulateCreateViewModelSelectLists(vm, CurrentUser.Id, ActiveOrg.ID, ct);

            if (!string.IsNullOrEmpty(errors))
            {
                SetError(errors);
                return RedirectToAction(nameof(Index));
            }

            var dto = await _projectsService.GetProjectAndRelatedFields(ActiveOrg.ID, id.Value, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            dto.Project.MapTo(vm);

            return View(vm);
        }

        // POST: Projects/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ProjectFormViewModel vm, CancellationToken ct)
        {
            if (ModelState.IsValid)
            {
                try
                {
                    var editedProject = new Project { ID = id };

                    vm.MapTo(editedProject);

                    var dto = await _projectsService.UpdateProject(ActiveOrg.ID, editedProject, CurrentUser.Id, ct);

                    if (!dto.IsSuccess)
                    {
                        SetError(dto.AppError);
                        return RedirectToAction(nameof(Index));
                    }

                    SetStatus(dto.Status);
                }
                catch (Exception)
                {
                    return NotFound();
                }

                return RedirectToAction(nameof(Index));
            }

            var errors = await PopulateCreateViewModelSelectLists(vm, CurrentUser.Id, ActiveOrg.ID, ct);

            if (!string.IsNullOrEmpty(errors))
            {
                // TODO ensure model errors not overwritten.
                SetError(errors);
            }

            return View(vm);
        }

        // GET: Projects/Delete/5
        public async Task<IActionResult> Delete(int? id, CancellationToken ct)
        {
            if (id == null)
            {
                return NotFound();
            }

            var dto = await _projectsService.GetProjectAndRelatedFields(ActiveOrg.ID, id.Value, ct);

            if (!dto.IsSuccess)
            {
                SetError(dto.AppError);
                return RedirectToAction(nameof(Index));
            }

            var vm = new ProjectDetailsViewModel();

            dto.Project.MapTo(vm);

            return View(vm);
        }

        // POST: Projects/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken ct)
        {
            var deleteDto = await _projectsService.DeleteProject(ActiveOrg.ID, id, CurrentUser.Id, ct);

            if (!deleteDto.IsSuccess)
            {
                SetError(deleteDto.AppError);
            }
            else
            {
                SetStatus(deleteDto.Status);
            }

            return RedirectToAction(nameof(Index));
        }

        private async Task<string?> PopulateCreateViewModelLists(ProjectFormViewModel vm, string userId, int orgId, CancellationToken ct)
        {
            var getClientsDTO = await _clientsService.GetClientsForOrg(orgId, userId, ct);

            var errors = new StringBuilder();

            if (!getClientsDTO.IsSuccess)
            {
                errors.AppendFormat(CultureInfo.InvariantCulture, "Error getting clients: {0}", getClientsDTO.AppError);
            }
            else
            {
                vm.ClientList = getClientsDTO.List;
            }

            if (errors.Length > 0)
            {
                return errors.ToString();
            }

            return null;
        }

        private async Task<string?> PopulateCreateViewModelSelectLists(ProjectFormViewModel vm, string userId, int orgId, CancellationToken ct)
        {
            var errors = await PopulateCreateViewModelLists(vm, userId, orgId, ct);

            if (!string.IsNullOrEmpty(errors))
            {
                return errors;
            }

            if (!SetClientSelectList(vm))
            {
                return "Error setting client select list";
            }

            return null;
        }
    }
}
