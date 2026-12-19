using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XalqOvozi.Api;
using XalqOvozi.Application;
using XalqOvozi.Infrastructure;

var builder = WebApplication.CreateBuilder(args.Where(x => x is not ("--migrate" or "--seed-demo")).ToArray());
var settings = builder.Configuration.GetSection("Portal").Get<PortalSettings>() ?? new();
if (settings.DeadlineDays is < 1 or > 365)
    throw new InvalidOperationException("Portal:DeadlineDays must be between 1 and 365.");

var browserHttp = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("AllowLocalHttp");
var cookieSecurity = browserHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
var dataKeys = Path.GetFullPath(builder.Configuration["DataProtectionPath"] ?? ".demo/keys");
Directory.CreateDirectory(dataKeys);

builder.Services.AddSingleton(settings);
builder.Services.AddDbContext<AppDb>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Database")
    ?? "Host=localhost;Port=55429;Database=xalq;Username=xalq"));
builder.Services.AddScoped<Accounts>();
builder.Services.AddScoped<StaffSession>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddDataProtection().SetApplicationName("XalqOvozi").PersistKeysToFileSystem(new DirectoryInfo(dataKeys));
builder.Services.AddIdentity<StaffUser, IdentityRole<Guid>>(options =>
    {
        options.Password.RequiredLength = 12;
        options.Lockout.MaxFailedAccessAttempts = 8;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<AppDb>().AddDefaultTokenProviders();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = browserHttp ? "XalqOvozi.Session" : "__Host-XalqOvozi.Session";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurity;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.Events.OnValidatePrincipal = async context =>
    {
        if (!await context.HttpContext.RequestServices.GetRequiredService<StaffSession>()
                .Validate(context.Principal, context.HttpContext.RequestAborted))
            context.RejectPrincipal();
    };
    options.Events.OnRedirectToLogin = ctx => Results.Problem(statusCode: 401, title: "Tizimga kiring.").ExecuteAsync(ctx.HttpContext);
    options.Events.OnRedirectToAccessDenied = ctx => Results.Problem(statusCode: 403, title: "Ruxsat yo‘q.").ExecuteAsync(ctx.HttpContext);
});
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-Token";
    options.Cookie.Name = browserHttp ? "XalqOvozi.Csrf" : "__Host-XalqOvozi.Csrf";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurity;
});
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 4 * 1024);
builder.Services.AddSingleton<AppealConnections>();
builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = async (context, ct) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
            context.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(retry.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await Results.Problem(statusCode: 429, title: "So‘rovlar ko‘paydi. Birozdan keyin qayta urinib ko‘ring.").ExecuteAsync(context.HttpContext);
    };
    AddLimit("login", 60, TimeSpan.FromMinutes(5));
    AddLimit("submit", 30, TimeSpan.FromMinutes(10));
    AddLimit("track", 60, TimeSpan.FromMinutes(5));
    void AddLimit(string name, int max, TimeSpan window) => options.AddPolicy(name, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new()
        {
            PermitLimit = max,
            Window = window,
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = Input.RequestLimit;
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(20);
});
if (IPAddress.TryParse(builder.Configuration["TrustedProxy"], out var proxy))
    builder.Services.Configure<ForwardedHeadersOptions>(x =>
    {
        x.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        x.KnownProxies.Clear();
        x.KnownIPNetworks.Clear();
        x.KnownProxies.Add(proxy);
        x.ForwardLimit = 1;
    });

builder.Services.AddAppeals(builder.Configuration);
await using var app = builder.Build();
if (args.Contains("--migrate") || args.Contains("--seed-demo"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var provider = scope.ServiceProvider;
    var db = provider.GetRequiredService<AppDb>();
    await Bootstrap.Migrate(db, provider.GetRequiredService<RoleManager<IdentityRole<Guid>>>(), CancellationToken.None);
    if (args.Contains("--seed-demo"))
    {
        await Bootstrap.SeedDemo(db, provider.GetRequiredService<UserManager<StaffUser>>(), settings,
            builder.Configuration["DemoSeedPassword"], CancellationToken.None);
        await DemoSamples.Seed(provider, settings);
    }
    return;
}

if (proxy is not null)
    app.UseForwardedHeaders();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") &&
        !string.Equals(context.Request.Path.Value?.TrimEnd('/'), "/api/v1/public/appeals", StringComparison.OrdinalIgnoreCase) &&
        context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
        bodyLimit.MaxRequestBodySize = 32 * 1024;

    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Permissions-Policy"] = "camera=(self), microphone=(self), geolocation=()";
    headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob: data:; connect-src 'self'; media-src 'self' blob:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/hubs"))
        headers.CacheControl = "private, no-store";
    if (context.Request.IsHttps && !app.Environment.IsDevelopment())
        headers.StrictTransportSecurity = "max-age=31536000";
    await next();
});
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var status = error switch
    {
        AppProblem failure => failure.Status,
        BadHttpRequestException bad => bad.StatusCode,
        _ => 500
    };
    if (status >= 500 && error is not AppProblem)
        app.Logger.LogError("Request failed ({ErrorType}); trace {TraceId}.", error?.GetType().Name, context.TraceIdentifier);
    if (error is AppProblem { Field: { } field } problem)
        await Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [problem.Message] }, statusCode: status).ExecuteAsync(context);
    else
        await Results.Problem(statusCode: status, title: error is AppProblem expected ? expected.Message :
            status >= 500 ? "Serverda xatolik. Qayta urinib ko‘ring." : "So‘rov yaroqsiz.").ExecuteAsync(context);
}));

if (!browserHttp)
    app.Use(async (context, next) =>
    {
        if (!context.Request.IsHttps && !context.Request.Path.StartsWithSegments("/health"))
        {
            await Results.Problem(statusCode: 400, title: "HTTPS ulanishi talab qilinadi.").ExecuteAsync(context);
            return;
        }
        await next();
    });

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl =
        context.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache"
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

var api = app.MapGroup("/api/v1");
api.AddEndpointFilter(async (invocation, next) =>
{
    var context = invocation.HttpContext;
    if (HttpMethods.IsPost(context.Request.Method) || HttpMethods.IsPatch(context.Request.Method))
    {
        var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
        if (!context.Request.Headers.TryGetValue("X-CSRF-Token", out var token) || token.Count != 1 || string.IsNullOrWhiteSpace(token[0]))
            return Results.Problem(statusCode: 400, title: "Sahifani yangilang va qayta urinib ko‘ring.");
        try { await antiforgery.ValidateRequestAsync(context); }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(statusCode: 400, title: "Sahifani yangilang va qayta urinib ko‘ring.");
        }
    }

    return await next(invocation);
});
api.MapAuth();
api.MapManagement();
api.MapAppeals();
app.MapHub<AppealsHub>("/hubs/appeals", options => options.CloseOnAuthenticationExpiration = true);
app.MapGet("/health/live", () => TypedResults.Ok(new { status = "ok" }));
app.MapGet("/health/ready", async (AppDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) && !(await db.Database.GetPendingMigrationsAsync(ct)).Any()
        ? Results.Ok(new { status = "ok" }) : Results.StatusCode(503));
if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapFallback("/api/{**path}", () => Results.Problem(statusCode: 404, title: "API manzili topilmadi."));
app.MapFallback("/hubs/{**path}", () => Results.NotFound());
app.MapFallback("/health/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");
await app.RunAsync();

public partial class Program;
