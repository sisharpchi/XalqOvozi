using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using XalqOvozi.Application;
using XalqOvozi.Domain;
using XalqOvozi.Infrastructure;

namespace XalqOvozi.Api;

internal static class DemoSamples
{
    public static async Task Seed(IServiceProvider provider, PortalSettings settings)
    {
        var db = provider.GetRequiredService<AppDb>();
        var media = provider.GetRequiredService<PrivateMedia>();
        var intake = provider.GetRequiredService<AppealIntake>();
        var waterId = new Guid("86bcad41-3c16-4bae-939d-190a02818c57");
        var waterAvailable = await db.Organizations.AnyAsync(x =>
            x.Id == waterId && x.ParentId == settings.SupervisingOrganizationId && x.IsActive && x.IsPublic);

        (string File, string Name, MediaType Type, Guid? Recipient)[] samples =
        [
            ("namuna-ovoz.wav", "Namuna Ovoz", MediaType.Audio, waterAvailable ? waterId : null),
            ("namuna-video.webm", "Namuna Video", MediaType.Video, null)
        ];
        foreach (var sample in samples)
        {
            // This hash is a stable fixture identifier. Each fixture still gets a random tracking hash.
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"demo-sample:{settings.SupervisingOrganizationId}:{sample.File}")));
            if (await db.Appeals.AnyAsync(a => a.SubmissionKeyHash == key))
                continue;
            await using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "DemoSamples", sample.File));
            using var slot = await media.Reserve(CancellationToken.None);
            var file = await media.Stage(input, sample.File, Input.AudioLimit, CancellationToken.None);
            try
            {
                var tracking = Convert.ToHexString(SHA256.HashData(RandomNumberGenerator.GetBytes(16)));
                var submission = new Submission(sample.Name, "+998000000000", sample.Recipient, sample.Type,
                    Input.ConsentVersion, key, tracking);
                await intake.Submit(submission, file, CancellationToken.None);
            }
            finally
            {
                media.Discard(file);
            }
        }
    }
}
