namespace VontaGenta.Services
{
    public interface ITimeZoneListService
    {
        Task<GetTimeZonesDTO> GetTimeZones(CancellationToken ct);
    }
}
