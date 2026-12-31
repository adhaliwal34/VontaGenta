using VontaGenta.Data;

namespace VontaGenta.Services
{
    /// <summary>
    /// Gets the time zones that a user can choose from. <see cref="AppTimeZonesService"/> converts dates.
    /// </summary>
    public class TimeZoneListService(IUnitOfWork unitOfWork) : ITimeZoneListService
    {
        // A database error isn't caught here. The register and account pages are no use without the
        // list, so the user gets the error page and ASP.NET Core logs the exception.
        public async Task<GetTimeZonesDTO> GetTimeZones(CancellationToken ct)
        {
            // Time zones have no row level security, so this single read needs no transaction.
            return new GetTimeZonesDTO { List = await unitOfWork.AppTimeZones.GetTimeZones(ct) };
        }
    }
}
