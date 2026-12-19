using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using XalqOvozi.Application;
using XalqOvozi.Domain;
using XalqOvozi.Infrastructure;

namespace XalqOvozi.Api;

public static class AppealEndpoints
{
    /// <summary>The public reference number and the separately held secret.</summary>
    public sealed record TrackRequest(string? ReferenceNumber, string? TrackingCode);

    public static void AddAppeals(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(config.GetSection("Media").Get<MediaSettings>() ?? new());
        services.AddSingleton<PrivateMedia>();
        services.AddHostedService<MediaCleanup>();
        services.AddScoped<AppealIntake>();
        services.AddScoped<AppealDesk>();
    }

    public static void MapAppeals(this RouteGroupBuilder api)
    {
        var citizen = api.MapGroup("/public");
        citizen.MapGet("/organizations", async (Accounts accounts, PortalSettings settings, CancellationToken ct) =>
            TypedResults.Ok(await accounts.PublicRecipients(settings.SupervisingOrganizationId).Where(x => x.IsPublic)
                .OrderBy(x => x.Type).ThenBy(x => x.Name).Select(x => new { x.Id, x.Name, x.Type }).ToArrayAsync(ct)));
        citizen.MapPost("/appeals", Submit).RequireRateLimiting("submit")
            .Accepts<PublicSubmissionForm>("multipart/form-data")
            .Produces<Receipt>(201).Produces<Receipt>();
        citizen.MapPost("/appeals/track", async (TrackRequest request, AppealIntake intake, CancellationToken ct) =>
            TypedResults.Ok(await intake.Track(request.ReferenceNumber, request.TrackingCode, ct))).RequireRateLimiting("track");

        var staff = api.MapGroup("/appeals").RequireAuthorization();
        staff.MapGet("", async ([AsParameters] AppealFilters filters, StaffSession session, AppealDesk desk, CancellationToken ct) =>
            TypedResults.Ok(await desk.List(await session.Require(ct), filters, ct)));
        staff.MapGet("/{id:guid}", async (Guid id, StaffSession session, AppealDesk desk, CancellationToken ct) =>
            TypedResults.Ok(await desk.Detail(await session.Require(ct), id, ct)));
        staff.MapGet("/{id:guid}/history", async (Guid id, StaffSession session, AppealDesk desk, CancellationToken ct) =>
            TypedResults.Ok(await desk.History(await session.Require(ct), id, ct)));
        staff.MapGet("/{id:guid}/media", async Task<IResult> (Guid id, StaffSession session, AppealDesk desk,
            PrivateMedia media, CancellationToken ct) =>
        {
            var file = await desk.AuthorizeMedia(await session.Require(ct), id, ct);
            var path = media.FinalPath(file.StorageKey);
            if (!File.Exists(path))
                return Results.Problem(statusCode: 404, title: "Yozuv fayli topilmadi.");
            return Results.File(path, file.ContentType, enableRangeProcessing: true);
        });
        foreach (var action in Enum.GetValues<WorkflowAction>())
        {
            var route = action.ToString().ToLowerInvariant();
            staff.MapPost($"/{{id:guid}}/{route}", async (Guid id, WorkflowRequest request, StaffSession session,
                AppealDesk desk, AppealConnections connections, CancellationToken ct) =>
            {
                var change = await desk.Change(await session.Require(ct), id, action, request, ct);
                await connections.Publish(change);
                return TypedResults.Ok(new { change.Version });
            });
        }

        api.MapGet("/dashboard/stats", async (StaffSession session, AppealDesk desk, CancellationToken ct) =>
            TypedResults.Ok(await desk.Stats(await session.Require(ct), ct))).RequireAuthorization();
    }

    /// <summary>The one-recording citizen submission form.</summary>
    public sealed record PublicSubmissionForm(string FullName, string Phone, Guid? OrganizationId, string MediaType,
        IFormFile Media, bool ConsentAccepted, string ConsentVersion, string SubmissionKey, string TrackingCode);

    private static async Task<IResult> Submit(HttpRequest request, PrivateMedia media, AppealIntake intake,
        AppealConnections connections, CancellationToken requestAborted)
    {
        if (request.ContentLength > Input.RequestLimit)
            throw PrivateMedia.TooLarge();
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var content) ||
            !string.Equals(content.MediaType.Value, "multipart/form-data", StringComparison.OrdinalIgnoreCase) ||
            HeaderUtilities.RemoveQuotes(content.Boundary).Value is not { Length: > 0 and <= 128 } boundary)
            throw new AppProblem(415, "Yozuv multipart shaklida yuborilishi kerak.");

        using var slot = await media.Reserve(requestAborted);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        var ct = timeout.Token;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        StagedMedia? file = null;
        try
        {
            var reader = new MultipartReader(boundary, request.Body) { HeadersCountLimit = 8, HeadersLengthLimit = 4096 };
            while (await reader.ReadNextSectionAsync(ct) is { } part)
            {
                if (!ContentDispositionHeaderValue.TryParse(part.ContentDisposition, out var disposition))
                    throw InvalidForm();
                var name = HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                if (disposition.IsFileDisposition())
                {
                    if (file is not null || name != "media")
                        throw new AppProblem(400, "Bitta yozuv faylini yuboring.", "media");
                    var filename = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue
                        ? disposition.FileNameStar : disposition.FileName).Value ?? "yozuv";
                    var limit = values.GetValueOrDefault("mediaType")?.Equals("audio", StringComparison.OrdinalIgnoreCase) == true
                        ? Input.AudioLimit : Input.VideoLimit;
                    file = await media.Stage(part.Body, filename, limit, ct);
                }
                else
                {
                    if (!disposition.IsFormDisposition() || name is not
                        ("fullName" or "phone" or "organizationId" or "mediaType" or "consentAccepted" or "consentVersion" or "submissionKey" or "trackingCode") ||
                        values.ContainsKey(name))
                        throw InvalidForm();
                    var data = new byte[1025];
                    var length = await part.Body.ReadAtLeastAsync(data, data.Length, false, ct);
                    if (length > 1024)
                        throw InvalidForm();
                    values.Add(name, new UTF8Encoding(false, true).GetString(data, 0, length));
                }
            }

            var draft = Parse(values);
            if (file is null)
                throw new AppProblem(400, "Murojaat yozuvini biriktiring.", "media");
            if (file.Size > (draft.MediaType == MediaType.Audio ? Input.AudioLimit : Input.VideoLimit))
                throw PrivateMedia.TooLarge();
            var result = await intake.Submit(draft, file, ct);
            if (result.Change is null)
                return TypedResults.Ok(result.Receipt);
            await connections.Publish(result.Change);
            return TypedResults.Created("/track", result.Receipt);
        }
        catch (Exception ex) when (ex is InvalidDataException or DecoderFallbackException || ex is IOException && !ct.IsCancellationRequested && ex.Message.Contains("Unexpected end", StringComparison.Ordinal))
        {
            throw InvalidForm();
        }
        catch (OperationCanceledException) when (!requestAborted.IsCancellationRequested)
        {
            throw new AppProblem(408, "Yuklash uchun ajratilgan vaqt tugadi. Qayta urinib ko‘ring.");
        }
        finally
        {
            if (file is not null)
                media.Discard(file);
        }
    }

    private static Submission Parse(Dictionary<string, string> fields)
    {
        string? Get(string key) => fields.GetValueOrDefault(key);
        var name = Input.Name(Get("fullName")) ?? throw new AppProblem(400, "Ism va familiyangizni kiriting.", "fullName");
        var phone = Input.Phone(Get("phone")) ?? throw new AppProblem(400, "Telefon raqami +998 va 9 ta raqamdan iborat bo‘lsin.", "phone");
        var type = Get("mediaType")?.ToLowerInvariant() switch
        {
            "audio" => MediaType.Audio,
            "video" => MediaType.Video,
            _ => throw new AppProblem(400, "Ovozli yoki video yozuvni tanlang.", "mediaType")
        };
        var consent = Get("consentVersion");
        if (!bool.TryParse(Get("consentAccepted"), out var accepted) || !accepted || consent != Input.ConsentVersion)
            throw new AppProblem(400, "Murojaat yuborish uchun maxfiylik shartlariga rozilik bering.", "consentAccepted");

        Guid? recipient = null;
        if (Get("organizationId") is { Length: > 0 } id)
            recipient = Guid.TryParse(id, out var value) ? value : throw new AppProblem(400, "Tashkilotni tanlang.", "organizationId");
        var key = Input.SecretHash(Get("submissionKey"));
        var tracking = Input.SecretHash(Get("trackingCode"));
        if (key is null || tracking is null || Input.SameHash(key, tracking))
            throw InvalidForm();
        return new Submission(name, phone, recipient, type, consent, key, tracking);
    }

    private static AppProblem InvalidForm() => new(400, "Yuborilgan shakl yaroqsiz. Ma’lumotlarni tekshirib, qayta urinib ko‘ring.");
}
