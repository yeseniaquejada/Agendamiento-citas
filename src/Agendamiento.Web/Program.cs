using System.Globalization;
using Agendamiento.Application;
using Agendamiento.Application.Abstractions;
using Agendamiento.Infrastructure;
using Agendamiento.Infrastructure.Identity;
using Agendamiento.Infrastructure.Persistence;
using Agendamiento.Infrastructure.Persistence.Seed;
using Agendamiento.Web.Components;
using Agendamiento.Web.Components.Account;
using Agendamiento.Web.Tenancy;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The whole UI is in Spanish (Colombia): dates, numbers and "$ 35.000".
var colombian = CultureInfo.GetCultureInfo("es-CO");
CultureInfo.DefaultThreadCurrentCulture = colombian;
CultureInfo.DefaultThreadCurrentUICulture = colombian;

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Panel, p => p.RequireRole(Roles.Admin, Roles.Professional).RequireClaim(AppClaimTypes.BusinessId))
    .AddPolicy(Policies.AdminOnly, p => p.RequireRole(Roles.Admin).RequireClaim(AppClaimTypes.BusinessId));

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = true;
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        options.Password.RequiredLength = 10;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

builder.Services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
    await PrepareDevelopmentDatabaseAsync(app);
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapAdditionalIdentityEndpoints();

await app.RunAsync();

// Development only: apply migrations and load the demo business when Seed:Enabled is true.
static async Task PrepareDevelopmentDatabaseAsync(WebApplication app)
{
    var config = app.Configuration.GetSection("Seed");
    if (!config.GetValue<bool>("ApplyMigrations") && !config.GetValue<bool>("Enabled"))
    {
        return;
    }

    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();

    if (config.GetValue<bool>("Enabled"))
    {
        var password = config["DemoPassword"]
            ?? throw new InvalidOperationException("Seed:DemoPassword is required when Seed:Enabled is true.");
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(password);
    }
}
