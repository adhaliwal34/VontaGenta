using Dapper;
using VontaGenta.Entities;

namespace VontaGenta.Data
{
    public class CurrenciesRepo : RepoBase, ICurrenciesRepo
    {

        public CurrenciesRepo(IUnitOfWork uow, ILogger<CurrenciesRepo> logger)
        : base(uow, logger)
        {
            Logger.LogInformation("CurrenciesRepo instantiated");
        }

        public async Task<List<Currency>> GetCurrencies(CancellationToken ct)
        {
            try
            {
                var sql = @"SELECT
                            *
                            FROM currencies
                            ORDER BY currencies.name;";

                var command = new CommandDefinition(
                    sql,
                    cancellationToken: ct
                );

                return (await Connection.QueryAsync<Currency>(command)).ToList();
            }
            catch (Exception ex)
            {
                Logger.LogError("Error: {Exception}", ex);
                return new List<Currency>();
            }
        }
    }
}
