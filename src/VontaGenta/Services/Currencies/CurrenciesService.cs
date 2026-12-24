using VontaGenta.Data;

namespace VontaGenta.Services
{
    public class CurrenciesService : ICurrenciesService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<CurrenciesService> _logger;

        public CurrenciesService(IUnitOfWork unitOfWork, ILogger<CurrenciesService> logger)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
        }

        public async Task<GetCurrenciesDTO> GetCurrencies(CancellationToken ct)
        {
            var dto = new GetCurrenciesDTO();

            try
            {
                // Currencies have no row level security, so this single read needs no transaction.
                dto.List = await _unitOfWork.Currencies.GetCurrencies(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting currencies");
                dto.AppError = "Error on getting currencies";
            }

            return dto;
        }
    }
}
