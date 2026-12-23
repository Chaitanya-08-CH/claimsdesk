using System.Text.Json.Serialization;
using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Features.Auth;
using ClaimsDesk.Api.Features.Claims;
using ClaimsDesk.Api.Features.Overview;
using ClaimsDesk.Api.Features.Payments;
using ClaimsDesk.Api.Features.Policies;
using ClaimsDesk.Api.Features.Users;
using ClaimsDesk.Api.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);
var allowInsecureCookies =
    (builder.Configuration.GetSection(CookieSettings.Section).Get<CookieSettings>() ?? new()).AllowInsecure;
var cookieSecurity = allowInsecureCookies ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
var cookiePrefix = allowInsecureCookies ? "" : "__Host-";

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 64 * 1024; // The largest valid request is a 4,000 character note.
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<AppDbContext>((services, options) => options
    .UseNpgsql(
        services.GetRequiredService<IConfiguration>().GetConnectionString("Default")
        ?? throw new InvalidOperationException("Set ConnectionStrings__Default."))
    .UseSnakeCaseNamingConvention());

builder.Services.AddIdentityCore<AppUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.User.AllowedUserNameCharacters = ""; // User names are email addresses, checked on input.
    options.Password.RequiredLength = PasswordRules.MinLength;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<AppDbContext>().AddSignInManager();

builder.Services.AddScoped<SessionEvents>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = cookiePrefix + "claimsdesk-session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurity;
    options.ExpireTimeSpan = SessionEvents.IdleLimit;
    options.SlidingExpiration = true;
    options.EventsType = typeof(SessionEvents);
});
builder.Services.AddAuthorization(Access.Configure);
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AntiforgeryFilter.HeaderName;
    options.Cookie.Name = cookiePrefix + "claimsdesk-csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurity;
});
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    // Kept on disk so a restart doesn't sign everyone out.
    builder.Services.AddDataProtection().SetApplicationName("ClaimsDesk")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services.AddOptions<RateLimitSettings>().BindConfiguration(RateLimitSettings.Section)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddRateLimiter(RateLimits.Configure);
builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = Problems.Customize);
builder.Services.AddExceptionHandler<UnexpectedErrorHandler>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
    options.SerializerOptions.Converters.Add(new MoneyJsonConverter());
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddOpenApi(OpenApi.DocumentName, OpenApi.Configure);
builder.Services.AddHealthChecks().AddCheck<DatabaseHealth>("database", tags: ["ready"]);

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ClaimQueries>();
builder.Services.AddScoped<ClaimCommands>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<PolicyService>();
builder.Services.AddScoped<OverviewService>();
builder.Services.AddScoped<UserService>();

var app = builder.Build();

// Built files have a hash in their name and never change. Everything else is checked each time.
var webFiles = new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
        context.Context.Request.Path.StartsWithSegments("/assets")
            ? "public, max-age=31536000, immutable"
            : "no-cache",
};

app.UseExceptionHandler();
app.UseStatusCodePages();
if (!allowInsecureCookies)
{
    app.UseHsts();
}

app.UseSecurityHeaders();
app.UseDefaultFiles();
app.UseStaticFiles(webFiles);
app.UseRouting();
app.UseUnmatchedRoutes();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResultStatusCodes = { [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable },
}).AllowAnonymous();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

var api = app.MapGroup("/api/v1").AddEndpointFilter<AntiforgeryFilter>();
api.MapAuth();
api.MapPolicies();
api.MapClaims();
api.MapPayments();
api.MapOverview();
api.MapUsers();

// Any address outside the API opens the web app, which shows its own "not found" page.
app.MapFallbackToFile("{*path:regex(^(?!(api|health|openapi)(/|$)))}", "index.html", webFiles).AllowAnonymous();

switch (args)
{
    case ["migrate"]:
        await DatabaseSetup.MigrateAsync(app.Services, CancellationToken.None);
        await DemoData.SeedIfAskedAsync(app.Services, app.Configuration, CancellationToken.None);
        return;
    case ["seed-performance"]:
        await DemoData.AddManyClaimsAsync(app.Services, 10_000, CancellationToken.None);
        return;
    case ["openapi", var path]:
        // Routes are known only once the app has started, so it starts on a spare local port.
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        await OpenApi.WriteAsync(app.Services, path, CancellationToken.None);
        await app.StopAsync();
        return;
    default:
        await app.RunAsync();
        return;
}

/// <summary>Visible to the API tests, which host the app in memory.</summary>
public partial class Program;
