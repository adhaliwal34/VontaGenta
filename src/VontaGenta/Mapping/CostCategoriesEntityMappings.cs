using VontaGenta.Entities;

namespace VontaGenta.Mapping
{
    public static class CostCategoriesEntityMappings
    {
        // When editing a category we want to keep the existing user and org. These should not be overwritten.
        public static void MapTo(this Category source, Category dest)
        {
            dest.Name = source.Name;
            dest.Description = source.Description;
        }
    }
}
