#nullable disable
using VontaGenta.Entities;

namespace VontaGenta.Services
{
    public class OrgDTO : Org
    {
        public bool IsActive { get; set; }
    }

    public class GetOrgsDTO : RequestStatus
    {
        public List<OrgDTO> List { get; set; }
        public bool ListHasActiveOrg { get; set; }

        public GetOrgsDTO()
        {
            List = new List<OrgDTO>();
        }
    }

    public class GetOrgDTO : RequestStatus
    {
        public Org Org { get; set; }
    }

    public class SaveOrgDTO : RequestStatus { }

    public class UpdateOrgDTO : RequestStatus { }

    public class ChangeOrgAdminDTO : RequestStatus { }

    public class GetFinanceMembersDTO : RequestStatus
    {
        public Org Org { get; set; }
        /// <summary>All the org's members, with or without the finance role.</summary>
        public List<UserOrg> Members { get; set; } = [];
        public HashSet<string> FinanceUserIds { get; set; } = [];
    }

    public class SetFinanceRoleDTO : RequestStatus { }

    public class DeleteOrgDTO : RequestStatus { }

}
