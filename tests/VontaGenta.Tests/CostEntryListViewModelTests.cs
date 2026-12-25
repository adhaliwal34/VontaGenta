using VontaGenta.Models;

namespace VontaGenta.Tests
{
    public class CostEntryListViewModelTests
    {
        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 1)]
        [InlineData(10, 1)]
        [InlineData(11, 2)]
        public void AnyItemsLeftOverGetTheirOwnPage(int totalCount, int expectedPages)
        {
            var vm = new CostEntryListViewModel { TotalCount = totalCount, ItemsPerPage = 10 };

            Assert.Equal(expectedPages, vm.TotalPages);
        }
    }
}
