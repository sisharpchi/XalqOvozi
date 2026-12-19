using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static XalqOvozi.IntegrationTests.PortalFixture;

namespace XalqOvozi.IntegrationTests;

public sealed class PortalTests(PortalFixture fixture) : IClassFixture<PortalFixture>
{
    [Fact]
    public async Task DirectAppealHasOneReceiptAndSurvivesRestartWithScopedRangePlayback()
    {
        using var citizen = fixture.Client();
        var key = Secret();
        var secret = Secret();
        using var submitted = await Post(citizen, "/public/appeals", Form(fixture.Water, key, secret));
        Assert.Equal(HttpStatusCode.Created, submitted.StatusCode);
        var receipt = await Json(submitted);
        var reference = Str(receipt, "referenceNumber");
        using var retry = await Post(citizen, "/public/appeals", Form(fixture.Water, key, secret));
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(receipt.GetRawText(), (await Json(retry)).GetRawText());
        using var mismatch = await Post(citizen, "/public/appeals", Form(fixture.Water, key, Secret()));
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);

        await using var restarted = fixture.NewHost();
        using var water = await fixture.Login("water.admin", restarted);
        using var hokimlik = await fixture.Login("hokim.admin", restarted);
        using var electric = await fixture.Login("electric.admin", restarted);
        using var worker = await fixture.Login("water.employee", restarted);
        var item = await Find(water, reference);
        Assert.Equal(item.GetRawText(), (await Find(hokimlik, reference)).GetRawText());
        Assert.Equal("New", Str(item, "status"));
        Assert.NotNull(Str(item, "firstRoutedAt"));
        Assert.Empty(await Search(electric, reference));
        Assert.Empty(await Search(worker, reference));

        var path = "/api/v1/appeals/" + Str(item, "id");
        foreach (var route in new[] { "", "/media", "/history" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await electric.GetAsync(path + route)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await citizen.GetAsync(path + route)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Post(electric, path[7..] + "/accept", new { version = 1 })).StatusCode);

        using var range = new HttpRequestMessage(HttpMethod.Get, path + "/media");
        range.Headers.Range = new RangeHeaderValue(0, 15);
        using var playback = await water.SendAsync(range);
        Assert.Equal(HttpStatusCode.PartialContent, playback.StatusCode);
        Assert.Equal("audio/wav", playback.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Wave()[..16], await playback.Content.ReadAsByteArrayAsync());
        Assert.True(playback.Headers.CacheControl?.NoStore);
        Assert.True(playback.Headers.CacheControl?.Private);
        Assert.Equal(HttpStatusCode.OK, (await water.GetAsync(path + "/history")).StatusCode);
    }

    [Fact]
    public async Task TriageTransferAssignmentAndCorrectionMaintainHistoryAndTrackingPrivacy()
    {
        using var citizen = fixture.Client();
        using var supervisor = await fixture.Login("hokim.admin");
        using var operatorClient = await fixture.Login("hokim.operator");
        using var water = await fixture.Login("water.admin");
        using var worker = await fixture.Login("water.employee");
        using var otherWorker = await fixture.Login("water.employee2");
        using var electric = await fixture.Login("electric.admin");
        var code = Secret();
        var created = await Post(citizen, "/public/appeals", Form(null, Secret(), code, video: true));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var reference = Str(await Json(created), "referenceNumber");
        var entry = await Find(supervisor, reference);
        Assert.Equal("PendingRouting", Str(entry, "status"));
        var deadline = Str(entry, "deadlineAt");
        var path = "/appeals/" + Str(entry, "id");
        Assert.Empty(await Search(water, reference));
        Assert.Equal(HttpStatusCode.OK, (await Post(operatorClient, path + "/route",
            new { version = 1, organizationId = fixture.Water, reason = "Jurisdiction reviewed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(water, path + "/accept", new { version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(water, path + "/accept", new { version = 2 })).StatusCode);
        var workerId = Str(await worker.GetFromJsonAsync<JsonElement>("/api/v1/auth/me"), "id");
        var electricId = Str(await electric.GetFromJsonAsync<JsonElement>("/api/v1/auth/me"), "id");
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(water, path + "/assign", new { version = 3, userId = electricId })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(water, path + "/assign", new { version = 3, userId = workerId })).StatusCode);
        Assert.Single(await Search(worker, reference));
        Assert.Empty(await Search(otherWorker, reference));
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(worker, path + "/assign", new { version = 4, userId = workerId })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Post(operatorClient, path + "/route",
            new { version = 4, organizationId = fixture.Electric, reason = "Corrected jurisdiction" })).StatusCode);
        Assert.Empty(await Search(water, reference));
        Assert.Empty(await Search(worker, reference));
        Assert.Equal(HttpStatusCode.NotFound, (await water.GetAsync("/api/v1" + path + "/media")).StatusCode);
        entry = await Find(electric, reference);
        Assert.Equal(deadline, Str(entry, "deadlineAt"));
        Assert.Null(Str(entry, "assigneeName"));
        Assert.NotNull(Str(entry, "firstRoutedAt"));
        var video = await electric.GetAsync("/api/v1" + path + "/media");
        Assert.Equal("video/webm", video.Content.Headers.ContentType!.MediaType);

        Assert.Equal(HttpStatusCode.OK, (await Post(electric, path + "/accept", new { version = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(electric, path + "/start", new { version = 6 })).StatusCode);
        const string answer = "Published answer for this test";
        Assert.Equal(HttpStatusCode.OK, (await Post(electric, path + "/reply", new { version = 7, body = answer })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(electric, path + "/close", new { version = 8 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(supervisor, path + "/close", new { version = 8 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(supervisor, path + "/reopen",
            new { version = 9, reason = "Please clarify", deadlineAt = DateTimeOffset.UtcNow.AddDays(20) })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await Post(citizen, "/public/appeals/track", new { referenceNumber = reference })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(citizen, "/public/appeals/track",
            new { referenceNumber = reference, trackingCode = Secret() })).StatusCode);
        var tracking = await Json(await Post(citizen, "/public/appeals/track", new { referenceNumber = reference, trackingCode = code }));
        Assert.Equal("InProgress", Str(tracking, "status"));
        Assert.Equal(answer, Str(tracking.GetProperty("reply"), "body"));
        Assert.True(tracking.GetProperty("replyIsHistorical").GetBoolean());
        var responseText = tracking.GetRawText();
        foreach (var privateText in new[] { "fullName", "phone", "storageKey", "actorUserId", "Please clarify", "closedAt\":\"" })
            Assert.DoesNotContain(privateText, responseText);
        var history = await supervisor.GetFromJsonAsync<JsonElement>("/api/v1" + path + "/history");
        Assert.Contains(history.EnumerateArray(), value => Str(value, "action") == "Reopened" &&
            Str(value, "previousDeadlineAt") == deadline && Str(value, "details") == "Please clarify");
    }

    [Fact]
    public async Task AuthenticationCsrfAndDelegatedManagementAreEnforced()
    {
        using var anon = fixture.Client();
        using var water = await fixture.Login("water.admin");
        using var employee = fixture.Client();
        var protectedPath = "/api/v1/appeals";
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(protectedPath)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(anon, "/auth/login",
            new { userName = "water.admin", password = "Wrong-password1!" }, csrf: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(anon, "/auth/login",
            new { userName = "water.admin", password = "Wrong-password1!" })).StatusCode);
        using var invalid = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        invalid.Headers.Add("X-CSRF-Token", "invalid");
        Assert.Equal(HttpStatusCode.BadRequest, (await water.SendAsync(invalid)).StatusCode);

        var login = "employee." + Secret()[..10];
        const string password = "Integration-new!921";
        var account = new { userName = login, fullName = "New Staff", role = "OrganizationEmployee", organizationId = fixture.Water, password };
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(water, "/users", new
        { account.userName, account.fullName, role = "OrganizationAdmin", account.organizationId, account.password })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(water, "/users", new
        { account.userName, account.fullName, account.role, organizationId = fixture.Electric, account.password })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(water, "/organizations", new { name = "Unauthorized" })).StatusCode);
        var created = await Post(water, "/users", account);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = Str(await Json(created), "id");
        Assert.Equal(HttpStatusCode.OK, (await Post(employee, "/auth/login", new { userName = login, password })).StatusCode);
        var disabled = await Post(water, "/users/" + id, new { isActive = false }, method: HttpMethod.Patch);
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await employee.GetAsync(protectedPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(employee, "/auth/login", new { userName = login, password })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Post(water, "/auth/logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await water.GetAsync(protectedPath)).StatusCode);
    }

    [Fact]
    public async Task SupervisoryScopesAreIsolatedAndDisabledRecipientCannotReceiveNewAppeals()
    {
        using var admin = await fixture.Login("superadmin.demo");
        using var localSupervisor = await fixture.Login("hokim.admin");
        using var citizen = fixture.Client();
        var suffix = Secret()[..8];
        var other = await Post(admin, "/organizations", new { name = "Other Hokimlik " + suffix, type = "Hokimlik", isPublic = true });
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        var otherId = Str(await Json(other), "id");
        var recipient = await Post(admin, "/organizations",
            new { name = "Other Recipient " + suffix, type = "Organization", parentId = otherId, isPublic = true });
        Assert.Equal(HttpStatusCode.Created, recipient.StatusCode);
        var recipientId = Str(await Json(recipient), "id");
        var login = "other." + suffix;
        const string password = "Other-demo-!869";
        var account = await Post(admin, "/users", new
        {
            userName = login,
            fullName = "Other Admin",
            role = "HokimlikAdmin",
            organizationId = otherId,
            password
        });
        Assert.Equal(HttpStatusCode.Created, account.StatusCode);
        var accountId = Str(await Json(account), "id");
        using var otherStaff = fixture.Client();
        Assert.Equal(HttpStatusCode.OK, (await Post(otherStaff, "/auth/login", new { userName = login, password })).StatusCode);
        var received = await Post(citizen, "/public/appeals", Form(fixture.Water, Secret(), Secret()));
        Assert.Equal(HttpStatusCode.Created, received.StatusCode);
        var reference = Str(await Json(received), "referenceNumber");
        Assert.Empty(await Search(otherStaff, reference));
        Assert.Single(await Search(localSupervisor, reference));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(citizen, "/public/appeals",
            Form(Guid.Parse(recipientId), Secret(), Secret()))).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await Post(localSupervisor, $"/users/{accountId}/reset-password",
            new { password = "Replacement-!869" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post(admin, $"/users/{accountId}/reset-password",
            new { password = "Replacement-!869" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherStaff.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post(otherStaff, "/auth/login", new { userName = login, password = "Replacement-!869" })).StatusCode);

        const string localGas = "86bcad41-3c16-4bae-939d-190a02818c59";
        Assert.Equal(HttpStatusCode.OK, (await Post(admin, "/organizations/" + localGas, new { isActive = false },
            method: HttpMethod.Patch)).StatusCode);
        var recipients = await citizen.GetFromJsonAsync<JsonElement>("/api/v1/public/organizations");
        Assert.DoesNotContain(recipients.EnumerateArray(), org => Str(org, "id") == localGas);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(citizen, "/public/appeals", Form(Guid.Parse(localGas),
            Secret(), Secret()))).StatusCode);
    }

    [Fact]
    public async Task ConcurrentSubmissionsWithTheSameCredentialsCommitOnlyOneRecording()
    {
        using var first = fixture.Client();
        using var second = fixture.Client();
        var key = Secret();
        var tracker = Secret();
        var responses = await Task.WhenAll(
            Post(first, "/public/appeals", Form(fixture.Water, key, tracker)),
            Post(second, "/public/appeals", Form(fixture.Water, key, tracker)));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Created], responses.Select(x => x.StatusCode).Order());
        var receipts = await Task.WhenAll(responses.Select(Json));
        Assert.Equal(receipts[0].GetRawText(), receipts[1].GetRawText());
        using var staff = await fixture.Login("water.admin");
        Assert.Single(await Search(staff, Str(receipts[0], "referenceNumber")));
        foreach (var response in responses) response.Dispose();
    }

    [Fact]
    public async Task SubmissionRejectsBadInputAndCleansFilesAfterFailedDatabaseWrite()
    {
        using var client = fixture.Client();
        foreach (var invalid in new[]
        {
            (Form(null, Secret(), Secret(), name: ""), HttpStatusCode.BadRequest),
            (Form(null, Secret(), Secret(), phone: "123"), HttpStatusCode.BadRequest),
            (Form(Guid.NewGuid(), Secret(), Secret()), HttpStatusCode.BadRequest),
            (Form(null, Secret(), Secret(), consent: false), HttpStatusCode.BadRequest),
            (Form(null, Secret(), Secret(), bytes: new byte[128]), HttpStatusCode.UnsupportedMediaType),
            (Form(null, Secret(), Secret(), bytes: []), HttpStatusCode.BadRequest),
            (Form(null, Secret(), Secret(), bytes: new byte[15 * 1024 * 1024 + 1]), HttpStatusCode.RequestEntityTooLarge),
        })
        {
            var response = await Post(client, "/public/appeals", invalid.Item1);
            Assert.Equal(invalid.Item2, response.StatusCode);
        }

        var files = Directory.GetFiles(fixture.MediaPath, "*.media").Length;
        await fixture.Sql("ALTER TABLE \"Appeals\" ADD CONSTRAINT integration_reject CHECK (\"FullName\" <> 'Reject Test')");
        try
        {
            using var fail = await Post(client, "/public/appeals", Form(null, Secret(), Secret(), name: "Reject Test"));
            Assert.Equal(HttpStatusCode.InternalServerError, fail.StatusCode);
            Assert.Equal(files, Directory.GetFiles(fixture.MediaPath, "*.media").Length);
            Assert.Empty(Directory.GetFiles(Path.Combine(fixture.MediaPath, "staging")));
        }
        finally { await fixture.Sql("ALTER TABLE \"Appeals\" DROP CONSTRAINT integration_reject"); }
    }

    [Fact]
    public async Task TrackingLimitsRepeatedRequests()
    {
        await using var isolation = fixture.NewHost();
        using var client = fixture.Client(isolation);
        var token = await Token(client);
        for (var attempt = 0; attempt < 61; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/public/appeals/track");
            request.Headers.Add("X-CSRF-Token", token);
            request.Content = JsonContent.Create(new { referenceNumber = "MR-2026-900000", trackingCode = Secret() });
            using var result = await client.SendAsync(request);
            Assert.Equal(attempt < 60 ? HttpStatusCode.NotFound : HttpStatusCode.TooManyRequests, result.StatusCode);
        }
    }

    private static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private static string Str(JsonElement json, string key) => json.GetProperty(key).GetString()!;
    private static async Task<JsonElement> Json(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();
    private static async Task<JsonElement[]> Search(HttpClient client, string reference) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/v1/appeals?search=" + reference)).GetProperty("items").EnumerateArray().ToArray();
    private static async Task<JsonElement> Find(HttpClient client, string reference) => Assert.Single(await Search(client, reference));

    private static MultipartFormDataContent Form(Guid? destination, string key, string secret, bool video = false,
        string name = "Test Fuqaro", string phone = "+998 90 123 45 67", bool consent = true, byte[]? bytes = null)
    {
        var data = new MultipartFormDataContent();
        data.Add(new StringContent(name), "fullName");
        data.Add(new StringContent(phone), "phone");
        if (destination.HasValue) data.Add(new StringContent(destination.Value.ToString()), "organizationId");
        data.Add(new StringContent(video ? "video" : "audio"), "mediaType");
        data.Add(new StringContent(key), "submissionKey");
        data.Add(new StringContent(secret), "trackingCode");
        data.Add(new StringContent("demo-1"), "consentVersion");
        data.Add(new StringContent(consent ? "true" : "false"), "consentAccepted");
        var media = new ByteArrayContent(bytes ?? (video ? File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "synthetic.webm")) : Wave()));
        media.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        data.Add(media, "media", video ? "video.webm" : "audio.wav");
        return data;
    }

    private static byte[] Wave()
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer, Encoding.UTF8);
        const int samples = 4000;
        w.Write("RIFF"u8);
        w.Write(36 + samples * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(samples * 2);
        for (var i = 0; i < samples; i++) w.Write((short)(2000 * Math.Sin(i * Math.Tau * 440 / 8000)));
        return buffer.ToArray();
    }
}
