using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public interface ICurrenciesRepo
    {
        Task<List<Currency>> GetCurrencies(CancellationToken ct);
    }
}
