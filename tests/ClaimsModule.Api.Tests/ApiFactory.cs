using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsModule.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsModule.Api.Tests;

/// <summary>
/// Runs the real API in memory against a fresh SQL Server database built from the migrations
/// (LocalDB by default, CLAIMS_TEST_SQLSERVER to override). Hangfire is switched off; tests run
/// the GL job directly.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _connectionString =
        $"{Environment.GetEnvironmentVariable("CLAIMS_TEST_SQLSERVER") ?? "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True"};Database=ClaimsModule_ApiTests_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ClaimsDb", _connectionString);
        builder.UseSetting("BackgroundJobs:Enabled", "false");
        builder.UseSetting("Jwt:SigningKey", "integration-test-signing-key-0123456789abcdef");
        builder.UseSetting("Storage:Provider", "LocalFileSystem");
        builder.UseSetting("Storage:LocalFileSystem:RootPath", StorageRoot);
        builder.UseSetting("Storage:LocalFileSystem:PublicBaseUrl", "http://localhost");
    }

    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "claims-api-tests", Guid.NewGuid().ToString("N"));

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ClaimsDbContext>().Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ClaimsDbContext>().Database.EnsureDeletedAsync();
        }

        await base.DisposeAsync();

        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }
    }

    /// <summary>HTTP client signed in as one of the seeded users (mock JWT from /api/auth/token).</summary>
    public async Task<HttpClient> ClientFor(string userName)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/token", new { userName }, Json);
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
