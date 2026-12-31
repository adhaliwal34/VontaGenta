using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Serilog;
using VontaGenta.Commands;
using VontaGenta.Data;
using VontaGenta.DependencyInjection;
using VontaGenta.Entities;
using VontaGenta.HealthChecks;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext();  // Optional: Adds context like request info
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

// Add services to the container.
// Set only in AWS. Everywhere else, including Azure, uses AddDatabaseServices.
var awsRegion = builder.Configuration["Database:AwsRegion"];
if (string.IsNullOrEmpty(awsRegion))
    builder.Services.AddDatabaseServices();
else
    builder.Services.AddAwsDatabaseServices(awsRegion);

builder.Services.AddDataProtectionServices();

builder.Services.AddAppHealthChecks();

builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<AppUser>(options => options.SignIn.RequireConfirmedAccount = true)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddControllersWithViews();

builder.Services.AddAppTimeZonesServices();

builder.Services.AddApplicationUsersServices();

builder.Services.AddClientsServices();

builder.Services.AddCurrenciesServices();

builder.Services.AddCostCategoriesServices();

builder.Services.AddCostEntriesServices();

builder.Services.AddDevUsersServices();

builder.Services.AddEmailsServices();

builder.Services.AddHcaptchaServices();

builder.Services.AddOrgsServices();

builder.Services.AddProjectsServices();

builder.Services.AddRevenuesServices();

builder.Services.AddTimesheetsServices();

builder.Services.AddUnitOfWorkServices();


var app = builder.Build();

// `dotnet run -- create-user` adds a user and exits instead of starting the site.
if (CreateUserCommand.IsRequested(args))
{
    Environment.ExitCode = await CreateUserCommand.RunAsync(app.Services);
    return;
}

// `dotnet run -- create-dev-users` adds the users listed in configuration, and exits.
if (CreateDevUsersCommand.IsRequested(args))
{
    Environment.ExitCode = await CreateDevUsersCommand.RunAsync(app.Services);
    return;
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Add custom middleware HERE (after auth/session, before MVC)

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();
app.MapAppHealthChecks();

// Logging is set to warnings and errors only, which hides the usual "Now listening on" message, so show the
// addresses in the terminal. This isn't logged, and isn't shown when the output is redirected,
// as it is by the browser tests.
if (!Console.IsOutputRedirected)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        foreach (var url in app.Urls)
        {
            // An endpoint with a host name, such as https://example.com:7172, listens on every
            // network interface and shows as https://[::]:7172, which a browser can't open.
            var browsableUrl = url.Replace("://[::]:", "://localhost:").Replace("://0.0.0.0:", "://localhost:");
            Console.WriteLine($"Running app now on {browsableUrl}");
        }
    });
}

app.Run();
