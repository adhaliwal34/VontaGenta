using VontaGenta.ViewHelpers;

namespace VontaGenta.Tests
{
    public class EnumTests
    {
        // It should not return 1 and 2 as would be done if bit anding was used.
        [Fact]
        public void Filter_enum_does_not_use_flags()
        {
            var selectListHelpers = new SelectListHelpers();
            var daysFilter = new List<DayOfWeek> { DayOfWeek.Wednesday };
            var list = selectListHelpers.GetFilteredEnumSelectList(daysFilter);

            Assert.NotNull(list);
            Assert.Single(list);
            Assert.Contains(list, l => l.Value == "3");
        }

        [Fact]
        public void Filter_enum_adds_zero()
        {
            var selectListHelpers = new SelectListHelpers();
            var daysFilter = new List<DayOfWeek> { DayOfWeek.Sunday, DayOfWeek.Wednesday };
            var list = selectListHelpers.GetFilteredEnumSelectList(daysFilter);

            Assert.NotNull(list);
            Assert.Equal(2, list.Count());
            Assert.Contains(list, l => l.Value == "0");
            Assert.Contains(list, l => l.Value == "3");
        }

        [Fact]
        public void Filter_enum_adds_only_zero()
        {
            var selectListHelpers = new SelectListHelpers();
            var daysFilter = new List<DayOfWeek> { DayOfWeek.Sunday };
            var list = selectListHelpers.GetFilteredEnumSelectList(daysFilter);

            Assert.NotNull(list);
            Assert.Single(list);
            Assert.Contains(list, l => l.Value == "0");
        }

        [Fact]
        public void Filter_enum_adds_each_given_member()
        {
            var selectListHelpers = new SelectListHelpers();
            var daysFilter = new List<DayOfWeek> { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday };
            var list = selectListHelpers.GetFilteredEnumSelectList(daysFilter);

            Assert.NotNull(list);
            Assert.Equal(4, list.Count());
            Assert.Contains(list, l => l.Value == "0");
            Assert.Contains(list, l => l.Value == "1");
            Assert.Contains(list, l => l.Value == "2");
            Assert.Contains(list, l => l.Value == "3");
        }
    }
}
