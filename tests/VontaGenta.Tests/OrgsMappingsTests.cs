using VontaGenta.Entities;
using VontaGenta.Mapping;
using VontaGenta.Services;

namespace VontaGenta.Tests
{
    public class OrgsMappingsTests
    {
        [Fact]
        public void FinanceMembersAreSortedByNameAndShowWhoHasAccess()
        {
            var dto = new GetFinanceMembersDTO
            {
                Org = new Org { ID = 7, Name = "Org", AdminUserID = "admin-1" },
                Members = [Member("user-2", "Zoe"), Member("admin-1", "Mia"), Member("user-1", "Ann")],
                FinanceUserIds = ["user-2"],
            };

            var vm = dto.ToViewModel();

            Assert.Equal(7, vm.ID);
            Assert.Equal("Org", vm.Name);
            Assert.Equal(
                [("user-1", "Ann Smith", false, false), ("admin-1", "Mia Smith", true, false), ("user-2", "Zoe Smith", false, true)],
                vm.Members.Select(m => (m.UserID, m.Name, m.IsAdmin, m.HasFinanceRole)));
        }

        private static UserOrg Member(string userId, string firstName) =>
            new() { AppUserID = userId, User = new ApplicationUser { Id = userId, FirstNames = firstName, LastName = "Smith" } };
    }
}
