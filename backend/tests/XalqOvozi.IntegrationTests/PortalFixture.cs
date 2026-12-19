using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using XalqOvozi.Application;
using XalqOvozi.Infrastructure;

namespace XalqOvozi.IntegrationTests;

public sealed class PortalFixture : IAsyncLifetime
{
    private readonly string dbName = "xalq_test_" + Guid.NewGuid().ToString("N");
    private readonly string root = Directory.CreateTempSubdirectory("xalqovozi-tests-").FullName;
    private readonly string password = "A1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) + "x";
    private string connection = "";
    private string master = "";
    public string MediaPath => Path.Combine(root, "media");
    public Guid Supervisor { get; } = new("86bcad41-3c16-4bae-939d-190a02818c56");
    public Guid Water { get; } = new("86bcad41-3c16-4bae-939d-190a02818c57");
    public Guid Electric { get; } = new("86bcad41-3c16-4bae-939d-190a02818c58");
    public PortalFactory App { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var db = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("XALQ_TEST_DATABASE")
            ?? throw new InvalidOperationException("Set XALQ_TEST_DATABASE to a test PostgreSQL login with CREATEDB."));
        master = db.ConnectionString;
        db.Database = dbName;
        connection = db.ConnectionString;
        await Sql($"CREATE DATABASE {dbName}", master);
        App = NewHost();
        await using var scope = App.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var context = provider.GetRequiredService<AppDb>();
        await Bootstrap.Migrate(context, provider.GetRequiredService<RoleManager<IdentityRole<Guid>>>(), CancellationToken.None);
        await Bootstrap.SeedDemo(context, provider.GetRequiredService<UserManager<StaffUser>>(),
            provider.GetRequiredService<PortalSettings>(), password, CancellationToken.None);
    }

    public PortalFactory NewHost() => new(connection, root);

    public async Task DisposeAsync()
    {
        if (App is not null) await App.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        if (master.Length > 0) await Sql($"DROP DATABASE IF EXISTS {dbName} WITH (FORCE)", master);
        Directory.Delete(root, recursive: true);
    }

    public HttpClient Client(PortalFactory? factory = null) => (factory ?? App).CreateClient(new()
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    public async Task<HttpClient> Login(string username, PortalFactory? factory = null)
    {
        var client = Client(factory);
        using var response = await Post(client, "/auth/login", new { userName = username, password });
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.Contains(".Session="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        return client;
    }

    public static async Task<HttpResponseMessage> Post(HttpClient client, string path, object? body = null, bool csrf = true,
        HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, "/api/v1" + path);
        if (csrf)
            request.Headers.Add("X-CSRF-Token", await Token(client));
        request.Content = body is HttpContent content ? content : JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    public static async Task<string> Token(HttpClient client) => (await client
        .GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/auth/csrf")).GetProperty("token").GetString()!;

    public static async Task<string> Token(HttpClient client, HttpRequestMessage request)
    {
        var token = await Token(client);
        request.Headers.Add("X-CSRF-Token", token);
        return token;
    }

    public async Task Sql(string sql, string? custom = null)
    {
        await using var db = new NpgsqlConnection(custom ?? connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
    }

    public sealed class PortalFactory(string connection, string root) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Database", connection);
            builder.UseSetting("Portal:DemoEnabled", "true");
            builder.UseSetting("DataProtectionPath", Path.Combine(root, "keys"));
            builder.UseSetting("Media:Path", Path.Combine(root, "media"));
            builder.UseSetting("Media:Probe", Environment.GetEnvironmentVariable("XALQ_FFPROBE") ?? "ffprobe");
        }
    }
}
