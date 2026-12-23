using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClaimsDesk.Api.Data;
using ClaimsDesk.Api.Domain;
using ClaimsDesk.ApiTests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Postgres))]

namespace ClaimsDesk.ApiTests;

/// <summary>One real PostgreSQL server. Each test class gets its own copy of a migrated database.</summary>
public sealed class Postgres : IAsyncLifetime
{
    private const string Template = "claimsdesk_template";
    private const string AppPassword = "app-account-in-tests";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithCommand("-c", "fsync=off", "-c", "max_connections=300").Build();

    private readonly SemaphoreSlim _copying = new(1);

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await ExecuteAsync($"CREATE ROLE {DatabaseSetup.AppAccount} LOGIN PASSWORD '{AppPassword}'");
        await ExecuteAsync($"CREATE DATABASE {Template}");
        await using (var host = new TestHost(OwnerConnection(Template), new FakeTimeProvider(DateTimeOffset.UtcNow)))
        {
            await DatabaseSetup.MigrateAsync(host.Services, CancellationToken.None);
        }

        NpgsqlConnection.ClearAllPools();
    }

    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await _copying.WaitAsync();
        try
        {
            await ExecuteAsync($"CREATE DATABASE {name} TEMPLATE {Template}");
        }
        finally
        {
            _copying.Release();
        }

        return name;
    }

    public string OwnerConnection(string database) =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = database }.ToString();

    public string AppConnection(string database) =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = database,
            Username = DatabaseSetup.AppAccount,
            Password = AppPassword,
            MaxPoolSize = 30,
        }.ToString();

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

public sealed class TestHost(
    string connection, FakeTimeProvider clock, IReadOnlyDictionary<string, string>? settings = null)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", connection);
        builder.UseSetting("RateLimits:SignInPerMinute", "100000");
        builder.UseSetting("RateLimits:RequestsPerMinute", "100000");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
    }
}

/// <summary>The app with its own database, plus shortcuts to create what a test needs.</summary>
public sealed class TestApp(Postgres postgres) : IAsyncLifetime
{
    public const string Password = "correct horse battery";

    private int _counter;
    private string _database = "";

    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
    public TestHost Host { get; private set; } = null!;
    public string AppConnection => postgres.AppConnection(_database);

    public async ValueTask InitializeAsync()
    {
        _database = await postgres.CreateDatabaseAsync();
        Host = CreateHost();
    }

    public ValueTask DisposeAsync() => Host.DisposeAsync();

    public TestHost CreateHost(IReadOnlyDictionary<string, string>? settings = null) =>
        new(AppConnection, Clock, settings);

    public ApiClient Anonymous(TestHost? host = null) =>
        new((host ?? Host).CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
        }));

    public async Task<ApiClient> SignInAsync(AppUser user)
    {
        var client = Anonymous();
        var response = await client.PostAsync("auth/login", new { email = user.Email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.Status);
        client.User = user;
        return client;
    }

    public async Task<ApiClient> SignInAsAsync(string role, decimal limit = 0) =>
        await SignInAsync(await AddUserAsync(role, limit));

    public async Task<AppUser> AddUserAsync(string role, decimal limit = 0)
    {
        var number = Interlocked.Increment(ref _counter);
        var email = $"user{number}@example.com";
        var user = new AppUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DisplayName = $"{role} {number}",
            PaymentLimit = limit,
        };
        await using var scope = Host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        return user;
    }

    /// <summary>Policies are read-only for the app, so they are added with the owner account.</summary>
    public async Task<Policy> AddPolicyAsync(
        decimal coverage = 10_000, PolicyType type = PolicyType.Auto, string? holder = null)
    {
        var number = Interlocked.Increment(ref _counter);
        var today = DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);
        var policyholder = new Policyholder
        {
            Id = Guid.CreateVersion7(),
            FullName = holder ?? $"Holder {number}",
            Email = "holder@example.com",
        };
        var policy = new Policy
        {
            Id = Guid.CreateVersion7(),
            PolicyNumber = $"POL-{number:D5}",
            PolicyholderId = policyholder.Id,
            Type = type,
            StartsOn = today.AddDays(-100),
            EndsOn = today.AddDays(100),
            CoverageLimit = coverage,
        };
        await using var owner = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(postgres.OwnerConnection(_database)).UseSnakeCaseNamingConvention().Options);
        owner.AddRange(policyholder, policy);
        await owner.SaveChangesAsync();
        return policy;
    }

    public string Today(int offset = 0) =>
        DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime).AddDays(offset).ToString("yyyy-MM-dd", null);

    public async Task<TestClaim> RegisterAsync(ApiClient client, Policy? policy = null)
    {
        policy ??= await AddPolicyAsync();
        var response = await client.PostAsync("claims", new
        {
            policyId = policy.Id,
            lossDate = Today(-1),
            description = "Rear-ended at a red light.",
        });
        Assert.Equal(HttpStatusCode.Created, response.Status);
        return new TestClaim(response.Json.Id(), response.ETag!);
    }

    /// <summary>A claim in review, owned by the adjuster.</summary>
    public async Task<TestClaim> InReviewAsync(ApiClient adjuster, ApiClient manager, decimal coverage = 10_000)
    {
        var claim = await RegisterAsync(manager, await AddPolicyAsync(coverage));
        await claim.DoAsync(manager, HttpMethod.Put, "assignee", new { userId = adjuster.User!.Id });
        await claim.DoAsync(adjuster, HttpMethod.Post, "start");
        return claim;
    }

    public async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}

/// <summary>Remembers the latest ETag, as the web app does.</summary>
public sealed class TestClaim(Guid id, string etag)
{
    public Guid Id { get; } = id;
    public string ETag { get; private set; } = etag;

    public async Task<ApiResponse> TryAsync(ApiClient client, HttpMethod method, string action, object? body = null)
    {
        var response = await client.SendAsync(method, $"claims/{Id}/{action}", body, ifMatch: ETag);
        ETag = response.ETag ?? ETag;
        return response;
    }

    public async Task DoAsync(ApiClient client, HttpMethod method, string action, object? body = null)
    {
        var response = await TryAsync(client, method, action, body);
        Assert.True(response.Status == HttpStatusCode.OK, $"{action}: {response.Status} {response.Text}");
    }

    public Task<ApiResponse> PayAsync(ApiClient client, string amount, Guid? key = null, string payee = "Capitol Auto Body") =>
        client.SendAsync(
            HttpMethod.Post, $"claims/{Id}/payments", new { payee, amount, reason = "Repair" }, key: key ?? Guid.NewGuid());
}

public sealed record ApiResponse(HttpStatusCode Status, string Text, string? ETag, HttpResponseMessage Raw)
{
    public JsonElement Json => JsonDocument.Parse(Text).RootElement;
    public string? Code => Json.GetProperty("code").GetString();

    public void Is(HttpStatusCode status, string? code = null)
    {
        Assert.True(status == Status, $"Expected {status}, got {Status}: {Text}");
        if (code is not null)
        {
            Assert.Equal(code, Code);
        }
    }

    public void HasFieldError(string field)
    {
        Is(HttpStatusCode.UnprocessableEntity, "validation_failed");
        Assert.True(Json.GetProperty("errors").TryGetProperty(field, out _), Text);
    }
}

/// <summary>Keeps cookies and adds the antiforgery header.</summary>
public sealed class ApiClient(HttpClient http) : IDisposable
{
    private string? _csrf;

    public AppUser? User { get; set; }

    public Task<ApiResponse> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    public Task<ApiResponse> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);

    public async Task<ApiResponse> SendAsync(
        HttpMethod method, string path, object? body = null, string? ifMatch = null, Guid? key = null, bool csrf = true)
    {
        using var request = new HttpRequestMessage(method, path.StartsWith('/') ? path : $"/api/v1/{path}");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (method != HttpMethod.Get && User is not null && csrf)
        {
            await PrepareChangesAsync();
            request.Headers.Add("X-CSRF-TOKEN", _csrf);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key.ToString());
        }

        var response = await http.SendAsync(request);
        return new ApiResponse(
            response.StatusCode, await response.Content.ReadAsStringAsync(), response.Headers.ETag?.ToString(), response);
    }

    /// <summary>Gets the antiforgery token now, for tests where the next change must not wait for it.</summary>
    public async Task PrepareChangesAsync() =>
        _csrf ??= (await GetAsync("auth/csrf")).Json.GetProperty("token").GetString();

    public void Dispose() => http.Dispose();
}

public static class JsonExtensions
{
    public static Guid Id(this JsonElement json) => json.GetProperty("id").GetGuid();

    public static string? Text(this JsonElement json, string name) => json.GetProperty(name).GetString();
}
