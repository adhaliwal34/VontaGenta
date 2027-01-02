using VontaGenta.Entities;

namespace VontaGenta.Mapping
{
    public static class CostEntriesEntityMappings
    {
        // When editing a cost entry we want to keep the existing user. It should not be overwritten.
        // Since ProjectID might change don't copy project reference.
        public static void MapTo(this CostEntry source, CostEntry dest)
        {
            dest.EntryDate = source.EntryDate;
            dest.Name = source.Name;
            dest.Description = source.Description;
            dest.CategoryID = source.CategoryID;
            dest.Amount = source.Amount;
            dest.CurrencyID = source.CurrencyID;
            dest.ProjectID = source.ProjectID;
        }
    }
}
