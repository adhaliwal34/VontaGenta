using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VontaGenta.Data;
using VontaGenta.DependencyInjection;

namespace VontaGenta.DbTests
{
    public class DataProtectionTests(DatabaseFixture db)
    {
        /// <summary>If this fails, everyone is logged out whenever the app restarts.</summary>
        [Fact]
        public async Task ARestartedAppCanReadWhatItProtectedBefore()
        {
            db.SkipIfNotConfigured();

            string cookie;
            await using (var app = CreateServices())
                cookie = Protector(app).Protect("signed in");

            await using var restartedApp = CreateServices();
            Assert.Equal("signed in", Protector(restartedApp).Unprotect(cookie));
        }

        private ServiceProvider CreateServices()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDbContext<ApplicationDbContext>(options => options.UseNpgsql(db.AppDataSource));
            services.AddDataProtectionServices();
            return services.BuildServiceProvider();
        }

        private static IDataProtector Protector(ServiceProvider app) =>
            app.GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
    }
}
