using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClaimsModule.Application.Features.Documents;
using ClaimsModule.Infrastructure.BackgroundJobs;
using ClaimsModule.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsModule.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class DocumentsSlaAndReserveUpdateTests(ApiFactory factory)
{
    private static readonly Guid MeridianPolicy = Guid.Parse("b2000000-0000-4000-8000-000000000001");

    [Theory]
    [InlineData("../../etc/passwd.txt", "passwd.txt")]
    [InlineData(@"C:\Users\x\report.pdf", "report.pdf")]
    [InlineData("in voice?*<>.pdf", "in voice____.pdf")]
    [InlineData("..pdf", "document.pdf")]
    [InlineData("scan..final.png", "scan.final.png")]
    public void File_names_are_sanitised(string input, string expected) =>
        Assert.Equal(expected, DocumentRules.SanitiseFileName(input));

    [Fact]
    public async Task Document_upload_stores_the_file_audits_it_and_lists_it_with_a_working_one_hour_link()
    {
        var handler = await factory.ClientFor("alice.handler");
        var claimId = await CreateClaim(handler);

        var uploaded = await Upload(handler, claimId, "police report.pdf", "application/pdf", "%PDF-1.7 test");
        Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
        var document = await Read(uploaded);
        Assert.Equal("police report.pdf", document.GetProperty("documentName").GetString());
        Assert.Equal($"{document.GetProperty("blobPath").GetString()!.Split('/')[0]}/{claimId}/police report.pdf",
            document.GetProperty("blobPath").GetString());

        // Same name again: stored next to the first one, never over it.
        var second = await Read(await Upload(handler, claimId, "police report.pdf", "application/pdf", "%PDF-1.7 second"));
        Assert.Equal("police report (2).pdf", second.GetProperty("documentName").GetString());

        var list = await Read(await handler.GetAsync($"/api/claims/{claimId}/documents"));
        Assert.Equal(2, list.GetArrayLength());
        var first = list.EnumerateArray().Single(d => d.GetProperty("documentName").GetString() == "police report.pdf");
        Assert.Equal("Alice Handler", first.GetProperty("uploadedByName").GetString());
        var expires = first.GetProperty("downloadUrlExpiresAt").GetDateTimeOffset();
        Assert.InRange(expires - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(61));

        // The link works without a Bearer token, and a tampered one does not.
        var url = new Uri(first.GetProperty("downloadUrl").GetString()!);
        var anonymous = factory.CreateClient();
        var download = await anonymous.GetAsync(url.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("%PDF-1.7 test", await download.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url.PathAndQuery + "x")).StatusCode);

        var audit = await Read(await handler.GetAsync($"/api/claims/{claimId}/audit?pageSize=100"));
        Assert.Contains(audit.GetProperty("items").EnumerateArray(), e =>
            e.GetProperty("eventType").GetString() == "DOCUMENT_UPLOADED"
            && e.GetProperty("relatedEntityId").GetGuid() == first.GetProperty("id").GetGuid());
    }

    [Theory]
    [InlineData("tool.exe", "application/x-msdownload")]
    [InlineData("photo.png", "application/pdf")]
    public async Task Disallowed_or_mismatched_files_are_rejected(string fileName, string contentType)
    {
        var handler = await factory.ClientFor("alice.handler");
        var claimId = await CreateClaim(handler);

        var response = await Upload(handler, claimId, fileName, contentType, "not really");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.True((await Read(response)).GetProperty("errors").TryGetProperty("File", out _));
    }

    [Fact]
    public async Task Sla_job_flags_stale_draft_claims_once_per_24_hours_without_changing_status()
    {
        var handler = await factory.ClientFor("alice.handler");
        var staleId = await CreateClaim(handler);
        var freshId = await CreateClaim(handler);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE Claims SET UpdatedAt = {DateTimeOffset.UtcNow.AddHours(-49)} WHERE ClaimId = {staleId}");
        }

        await RunSlaJob();
        await RunSlaJob(); // second run inside 24 hours must not add another entry

        var staleAudit = await EventTypes(handler, staleId);
        Assert.Single(staleAudit, t => t == "SLA_BREACH_DETECTED");
        Assert.DoesNotContain("SLA_BREACH_DETECTED", await EventTypes(handler, freshId));

        var claim = await Read(await handler.GetAsync($"/api/claims/{staleId}"));
        Assert.Equal("Draft", claim.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Put_reserve_sets_a_new_amount_as_an_adjustment_with_authority_checks()
    {
        var handler = await factory.ClientFor("alice.handler");
        var claimId = await CreateClaim(handler, initialReserve: 8_000m);
        var reserves = await Read(await handler.GetAsync($"/api/claims/{claimId}/reserves"));
        var componentId = reserves.GetProperty("components")[0].GetProperty("id").GetGuid();

        var small = await Read(await handler.PutAsJsonAsync($"/api/claims/{claimId}/reserves/{componentId}",
            new { newAmount = 9_500m, changeReason = "Updated repair quote" }, ApiFactory.Json));
        var smallTxn = small.GetProperty("transaction");
        Assert.Equal("Adjust", smallTxn.GetProperty("transactionType").GetString());
        Assert.Equal(1_500m, smallTxn.GetProperty("amount").GetDecimal());
        Assert.Equal("AutoApproved", smallTxn.GetProperty("approvalStatus").GetString());

        var big = await Read(await handler.PutAsJsonAsync($"/api/claims/{claimId}/reserves/{componentId}",
            new { newAmount = 60_000m, changeReason = "Total loss" }, ApiFactory.Json));
        Assert.Equal("PendingApproval", big.GetProperty("transaction").GetProperty("approvalStatus").GetString());
        Assert.Equal("Supervisor", big.GetProperty("transaction").GetProperty("requiredApprovalRole").GetString());

        var same = await handler.PutAsJsonAsync($"/api/claims/{claimId}/reserves/{componentId}",
            new { newAmount = 9_500m, changeReason = "No change" }, ApiFactory.Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, same.StatusCode);
    }

    // ------------------------------------------------------------------ helpers

    private async Task RunSlaJob()
    {
        using var scope = factory.Services.CreateScope();
        var job = ActivatorUtilities.CreateInstance<SlaMonitoringJob>(scope.ServiceProvider);
        await job.ExecuteAsync(CancellationToken.None);
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, Guid claimId, string fileName, string contentType, string text)
    {
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(text));
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var form = new MultipartFormDataContent
        {
            { file, "file", fileName },
            { new StringContent("PoliceReport"), "documentType" }
        };
        return await client.PostAsync($"/api/claims/{claimId}/documents", form);
    }

    private static async Task<Guid> CreateClaim(HttpClient client, decimal? initialReserve = null)
    {
        var response = await client.PostAsJsonAsync("/api/claims", new
        {
            policyId = MeridianPolicy,
            lossDate = DateTimeOffset.UtcNow.AddDays(-1),
            lossDescription = "Hail damage to the roof of the depot building.",
            causeOfLossCode = "COL-WIND",
            parties = new[] { new { partyRole = "Claimant", partyType = "Company", companyName = "Meridian Transport LLC" } },
            initialReserve = initialReserve is null ? null : new { component = "Indemnity", amount = initialReserve }
        }, ApiFactory.Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await Read(response)).GetProperty("id").GetGuid();
    }

    private static async Task<List<string>> EventTypes(HttpClient client, Guid claimId)
    {
        var page = await Read(await client.GetAsync($"/api/claims/{claimId}/audit?pageSize=100"));
        return page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("eventType").GetString()!).ToList();
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
}
