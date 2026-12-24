using System.Data;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using VontaGenta.Data;
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class OrgInvitesService : IOrgInvitesService
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<OrgInvitesService> _logger;

        public OrgInvitesService(UserManager<AppUser> userManager,
            IUnitOfWork unitOfWork,
            ILogger<OrgInvitesService> logger)
        {
            _userManager = userManager;
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<AddOrgInvitesDTO> AddOrgInvites(int id, string userId, string emailsToInvite, CancellationToken ct)
        {
            var dto = new AddOrgInvitesDTO();

            try
            {
                var org = await _unitOfWork.Orgs.GetOrg(id, userId, ct);

                if (org == null)
                {
                    dto.AppError = "Cannot find org";
                    return dto;
                }

                if (!org.IsAdmin(userId))
                {
                    dto.AppError = "Error: Action not allowed";
                    return dto;
                }

                if (string.IsNullOrEmpty(emailsToInvite))
                {
                    dto.AppError = "Must enter an email to invite or a comma separated list of emails to invite.";
                    return dto;
                }

                if (emailsToInvite.Length > 2500)
                {
                    dto.AppError = "The maximum length of the email list is 2500 characters.";
                    return dto;
                }

                var emailList = emailsToInvite.Split(',').Select(i => _userManager.NormalizeEmail(i.Trim())).Distinct();

                var orgInvites = new List<OrgInvite>();

                // Get org invites.
                var existingInvites = await _unitOfWork.OrgInvites.GetOrgInvites(id, userId, ct);

                if (existingInvites == null)
                {
                    dto.AppError = "Cannot find org";
                    return dto;
                }

                // Get org members.
                var orgMemberIds = (await _unitOfWork.UserOrgs.GetUsersInOrg(id, ct)).Select(u => u.AppUserID).ToList();

                foreach (var email in emailList)
                {
                    var user = await _userManager.FindByEmailAsync(email);

                    // Only create an invite if the person is not already a member and an invite doesn't already exist.
                    if (user != null && !orgMemberIds.Contains(user.Id) && !existingInvites.Any(i => i.ToUserID == user.Id))
                    {
                        orgInvites.Add(new OrgInvite { OrgID = id, ToUserID = user.Id });
                    }
                }

                if (orgInvites.Count > 0)
                {
                    await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                    var affectedRows = await _unitOfWork.OrgInvites.SaveOrgInvites(orgInvites, ct);

                    if (affectedRows > 0)
                    {
                        await _unitOfWork.CommitAsync(ct);
                        dto.Status = "Invites sent if the email(s) found on the site.";
                    }
                    else
                    {
                        await _unitOfWork.RollbackAsync(CancellationToken.None);
                        dto.AppError = "Sending invites failed";
                        return dto;
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                // Someone else invited the same person after the existing invites were loaded.
                _logger.LogWarning(ex, "Duplicate invite to org {OrgId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Someone on the list has just been invited. Please try again.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending invites to org {OrgId}", id);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error sending invites.";
            }

            return dto;
        }

        public async Task<GetOrgInvitesDTO> GetAllInvitesToUser(string userId, CancellationToken ct)
        {
            var dto = new GetOrgInvitesDTO();

            try
            {
                dto.OrgInvites = await _unitOfWork.OrgInvites.GetAllInvitesToUser(userId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting invites to user {UserId}", userId);
                dto.AppError = "Error getting invites to orgs.";
            }

            return dto;
        }

        public async Task<GetOrgInviteDTO> GetOrgInviteToUser(int id, string userId, CancellationToken ct)
        {
            var dto = new GetOrgInviteDTO();

            try
            {
                dto.OrgInvite = await _unitOfWork.OrgInvites.GetOrgInvite(id, userId, ct);

                if (dto.OrgInvite == null)
                {
                    dto.AppError = "Invite not found";
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting invite {OrgInviteId}", id);
                dto.AppError = "Error getting invites to orgs.";
            }

            return dto;
        }

        public async Task<AcceptOrgInviteDTO> AcceptOrgInvite(int orgInviteId, string userId, CancellationToken ct)
        {
            var dto = new AcceptOrgInviteDTO();

            try
            {
                var orgInvite = await _unitOfWork.OrgInvites.GetOrgInvite(orgInviteId, userId, ct);

                if (orgInvite == null)
                {
                    dto.AppError = "Error accepting invite to org.";
                    return dto;
                }

                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                var affectedRows = await _unitOfWork.OrgInvites.AcceptOrgInvite(orgInvite, userId, ct);
                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Accepted invite to org.";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error accepting invite to org.";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                _logger.LogWarning(ex, "User {UserId} accepted invite {OrgInviteId} but is already a member", userId, orgInviteId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "You are already a member of this org.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error accepting invite {OrgInviteId}", orgInviteId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error accepting invite to org.";
                return dto;
            }

            return dto;
        }

        public async Task<DeleteOrgInviteDTO> DeleteOrgInvite(int orgInviteId, string userId, CancellationToken ct)
        {
            var dto = new DeleteOrgInviteDTO();

            try
            {
                var orgInvite = await _unitOfWork.OrgInvites.GetOrgInvite(orgInviteId, userId, ct);

                if (orgInvite == null)
                {
                    dto.AppError = "Error ignoring invite to org.";
                    return dto;
                }

                await _unitOfWork.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

                var affectedRows = await _unitOfWork.OrgInvites.DeleteOrgInvite(orgInvite, userId, ct);

                if (affectedRows > 0)
                {
                    await _unitOfWork.CommitAsync(ct);
                    dto.Status = "Invite ignored. The inviter was not informed.";
                }
                else
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None);
                    dto.AppError = "Error ignoring invite to org.";
                    return dto;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error ignoring invite {OrgInviteId}", orgInviteId);
                await _unitOfWork.RollbackAsync(CancellationToken.None);
                dto.AppError = "Error ignoring invite to org.";
                return dto;
            }

            return dto;
        }
    }
}
