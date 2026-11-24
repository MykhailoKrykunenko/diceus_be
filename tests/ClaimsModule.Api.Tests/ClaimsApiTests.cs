using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClaimsModule.Infrastructure.BackgroundJobs;
using ClaimsModule.Persistence;
using ClaimsModule.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClaimsModule.Api.Tests;

[Collection(ApiCollection.Name)]
public sealed class ClaimsApiTests(ApiFactory factory)
{
    private static readonly Guid MeridianPolicy = Guid.Parse("b2000000-0000-4000-8000-000000000001");
    private static readonly Guid ArchivedPolicy = Guid.Parse("b2000000-0000-4000-8000-000000000005");

    [Fact]
    public async Task Requests_without_a_token_are_rejected()
    {
        var response = await factory.CreateClient().GetAsync("/api/claims");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Fnol_creates_the_whole_claim_in_one_call_and_audits_it()
    {
        var handler = await factory.ClientFor("alice.handler");

        var response = await handler.PostAsJsonAsync("/api/claims", Fnol(MeridianPolicy, initialReserve: 5_000m), ApiFactory.Json);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await Read(response);
        var claimId = created.GetProperty("id").GetGuid();
        Assert.Matches(@"^CLM-\d{4}-\d{7}$", created.GetProperty("claimNumber").GetString());
        Assert.Equal("Draft", created.GetProperty("status").GetString());
        Assert.Equal("AutoApproved", created.GetProperty("initialReserve").GetProperty("transaction").GetProperty("approvalStatus").GetString());

        var detail = await Read(await handler.GetAsync($"/api/claims/{claimId}"));
        Assert.Equal("Meridian Transport LLC", detail.GetProperty("clientName").GetString());
        Assert.Equal(1, detail.GetProperty("parties").GetArrayLength());
        Assert.Equal(5_000m, detail.GetProperty("reserves")[0].GetProperty("currentAmount").GetDecimal());
        Assert.Contains("Open", detail.GetProperty("allowedTransitions").EnumerateArray().Select(s => s.GetString()));

        var audit = await AuditTypes(handler, claimId);
        Assert.Contains("CLAIM_CREATED", audit);
        Assert.Contains("PARTY_ADDED", audit);
        Assert.Contains("RESERVE_CREATED", audit);
        Assert.Contains("RESERVE_AUTO_APPROVED", audit);

        var open = await handler.PutAsJsonAsync($"/api/claims/{claimId}/status", new { targetStatus = "Open" }, ApiFactory.Json);
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.Contains("STATUS_CHANGED", await AuditTypes(handler, claimId));
    }

    [Fact]
    public async Task Invalid_fnol_returns_422_in_the_spec_format()
    {
        var handler = await factory.ClientFor("alice.handler");
        var body = Fnol(MeridianPolicy) with
        {
            LossDate = DateTimeOffset.UtcNow.AddDays(2),
            LossDescription = "too short",
            CauseOfLossCode = "COL-NOPE"
        };

        var response = await handler.PostAsJsonAsync("/api/claims", body, ApiFactory.Json);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await Read(response);
        Assert.Equal("ValidationError", problem.GetProperty("type").GetString());
        Assert.Equal(422, problem.GetProperty("status").GetInt32());
        var errors = problem.GetProperty("errors");
        Assert.Equal("Loss date cannot be in the future.", errors.GetProperty("LossDate")[0].GetString());
        Assert.Equal("Loss description is required and must be at least 20 characters.", errors.GetProperty("LossDescription")[0].GetString());
        Assert.Equal("Cause of loss code is not recognised or is inactive.", errors.GetProperty("CauseOfLossCode")[0].GetString());
    }

    [Fact]
    public async Task Draft_cannot_jump_to_closed_and_the_422_lists_allowed_statuses()
    {
        var handler = await factory.ClientFor("alice.handler");
        var claimId = await CreateClaim(handler, MeridianPolicy);

        var response = await handler.PutAsJsonAsync($"/api/claims/{claimId}/status", new { targetStatus = "Closed" }, ApiFactory.Json);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await Read(response);
        Assert.Equal("Transition from Draft to Closed is not permitted.", problem.GetProperty("errors").GetProperty("StatusTransition")[0].GetString());
        Assert.Equal(["Open"], problem.GetProperty("allowedTransitions").EnumerateArray().Select(s => s.GetString()!).ToArray());
    }

    [Fact]
    public async Task Loss_outside_an_expired_policy_creates_a_warning_that_blocks_opening_until_acknowledged()
    {
        var handler = await factory.ClientFor("alice.handler");
        var created = await Read(await handler.PostAsJsonAsync("/api/claims", Fnol(ArchivedPolicy), ApiFactory.Json));
        var claimId = created.GetProperty("id").GetGuid();
        var warning = created.GetProperty("validationIssues").EnumerateArray().Single(i => i.GetProperty("ruleCode").GetString() == "BR-C-02");

        var blocked = await handler.PutAsJsonAsync($"/api/claims/{claimId}/status", new { targetStatus = "Open" }, ApiFactory.Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);

        var ack = await handler.PostAsJsonAsync(
            $"/api/claims/{claimId}/validation-issues/{warning.GetProperty("id").GetGuid()}/acknowledge",
            new { note = "Policy renewal confirmed by underwriting." }, ApiFactory.Json);
        Assert.Equal(HttpStatusCode.OK, ack.StatusCode);

        var open = await handler.PutAsJsonAsync($"/api/claims/{claimId}/status", new { targetStatus = "Open" }, ApiFactory.Json);
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
    }

    [Fact]
    public async Task Reserve_above_10k_waits_for_a_supervisor_who_cannot_approve_their_own()
    {
        var handler = await factory.ClientFor("alice.handler");
        var supervisor = await factory.ClientFor("carol.supervisor");
        var claimId = await CreateClaim(handler, MeridianPolicy);

        var submitted = await Read(await handler.PostAsJsonAsync($"/api/claims/{claimId}/reserves",
            new { component = "Indemnity", amount = 25_000m, changeReason = "Repair estimate", transactionType = "Add" }, ApiFactory.Json));
        var txn = submitted.GetProperty("transaction");
        Assert.Equal("PendingApproval", txn.GetProperty("approvalStatus").GetString());
        Assert.Equal("NotQueued", txn.GetProperty("postingStatus").GetString());
        var txnId = txn.GetProperty("id").GetGuid();

        var handlerApprove = await handler.PostAsync($"/api/claims/{claimId}/reserves/{txnId}/approve", null);
        Assert.Equal(HttpStatusCode.Forbidden, handlerApprove.StatusCode);

        var approved = await Read(await supervisor.PostAsync($"/api/claims/{claimId}/reserves/{txnId}/approve", null));
        Assert.Equal("Approved", approved.GetProperty("approvalStatus").GetString());
        Assert.Equal("Pending", approved.GetProperty("postingStatus").GetString());

        var own = await Read(await supervisor.PostAsJsonAsync($"/api/claims/{claimId}/reserves",
            new { component = "Expense", amount = 20_000m, changeReason = "Loss adjuster", transactionType = "Add" }, ApiFactory.Json));
        var ownId = own.GetProperty("transaction").GetProperty("id").GetGuid();
        var self = await supervisor.PostAsync($"/api/claims/{claimId}/reserves/{ownId}/approve", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, self.StatusCode);
        Assert.Equal("Self-approval is not permitted.", (await Read(self)).GetProperty("errors").GetProperty("ReserveApproval")[0].GetString());

        var reserves = await Read(await handler.GetAsync($"/api/claims/{claimId}/reserves"));
        Assert.Equal(25_000m, reserves.GetProperty("totalApproved").GetDecimal());
        Assert.Equal(20_000m, reserves.GetProperty("totalPending").GetDecimal());
        Assert.Equal("Alice Handler", reserves.GetProperty("transactions").EnumerateArray()
            .Single(t => t.GetProperty("id").GetGuid() == txnId).GetProperty("submittedByName").GetString());
    }

    [Fact]
    public async Task Gl_posting_job_is_idempotent()
    {
        var handler = await factory.ClientFor("alice.handler");
        var created = await Read(await handler.PostAsJsonAsync("/api/claims", Fnol(MeridianPolicy, initialReserve: 2_500m), ApiFactory.Json));
        var claimId = created.GetProperty("id").GetGuid();
        var txn = created.GetProperty("initialReserve").GetProperty("transaction");
        var txnId = txn.GetProperty("id").GetGuid();
        var key = txn.GetProperty("idempotencyKey").GetString()!;
        Assert.StartsWith("Reserve:", key);

        // Run the job twice, as Hangfire would on a retry after a crash.
        for (var run = 0; run < 2; run++)
        {
            using var scope = factory.Services.CreateScope();
            var job = ActivatorUtilities.CreateInstance<PostGlReserveChangeJob>(scope.ServiceProvider);
            await job.ExecuteAsync(SeedData.DefaultOrganisationId, txnId, claimId, key, null, CancellationToken.None);
        }

        var audit = await AuditTypes(handler, claimId);
        Assert.Single(audit, t => t == "GL_POSTING_SIMULATED");

        var reserves = await Read(await handler.GetAsync($"/api/claims/{claimId}/reserves"));
        var posted = reserves.GetProperty("transactions")[0];
        Assert.Equal("Posted", posted.GetProperty("postingStatus").GetString());
        Assert.Equal("inline", posted.GetProperty("postingJobId").GetString());
    }

    [Fact]
    public async Task Repeating_a_create_with_the_same_idempotency_key_replays_the_first_response()
    {
        var handler = await factory.ClientFor("alice.handler");
        var key = Guid.NewGuid().ToString();
        var body = Fnol(MeridianPolicy); // same body both times: a different body under the same key is rejected

        async Task<HttpResponseMessage> Send()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/claims") { Content = JsonContent.Create(body, options: ApiFactory.Json) };
            request.Headers.Add("Idempotency-Key", key);
            return await handler.SendAsync(request);
        }

        var first = await Send();
        var second = await Send();

        Assert.True(first.StatusCode == HttpStatusCode.Created, await first.Content.ReadAsStringAsync());
        Assert.True(second.StatusCode == HttpStatusCode.Created, await second.Content.ReadAsStringAsync());
        Assert.True(second.Headers.Contains("Idempotent-Replayed"));
        var number = (await Read(first)).GetProperty("claimNumber").GetString();
        Assert.Equal(number, (await Read(second)).GetProperty("claimNumber").GetString());

        var reused = new HttpRequestMessage(HttpMethod.Post, "/api/claims") { Content = JsonContent.Create(Fnol(ArchivedPolicy), options: ApiFactory.Json) };
        reused.Headers.Add("Idempotency-Key", key);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await handler.SendAsync(reused)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        Assert.Equal(1, await db.Claims.IgnoreQueryFilters().CountAsync(c => c.ClaimNumber == number));
    }

    [Fact]
    public async Task Reference_data_and_policy_search_work()
    {
        var handler = await factory.ClientFor("ben.handler");

        var codes = await Read(await handler.GetAsync("/api/reference/cause-of-loss-codes?perilCategory=Auto"));
        Assert.Equal(["COL-VEH-COL", "COL-VEH-COMP"], codes.EnumerateArray().Select(c => c.GetProperty("code").GetString()!).ToArray());

        var statuses = await Read(await handler.GetAsync("/api/reference/claim-statuses"));
        Assert.Equal(7, statuses.GetArrayLength());

        var policies = await Read(await handler.GetAsync("/api/policies/search?q=Harbor"));
        var policy = Assert.Single(policies.EnumerateArray());
        Assert.Equal(["Property", "Liability"], policy.GetProperty("coverageTypes").EnumerateArray().Select(c => c.GetString()!).ToArray());
    }

    // ------------------------------------------------------------------ helpers

    private static FnolBody Fnol(Guid? policyId, decimal? initialReserve = null) => new(
        policyId,
        DateTimeOffset.UtcNow.AddDays(-2),
        "Rear-end collision with a delivery van at a roundabout.",
        "COL-VEH-COL",
        "A34 roundabout",
        8_000m,
        [new { partyRole = "Claimant", partyType = "Person", firstName = "Jane", lastName = "Doe", email = "jane@example.com" }],
        [new { assetType = "Vehicle", assetDescription = "2022 Ford Transit", assetReference = "AB12 CDE", isPrimary = true }],
        initialReserve is null ? null : new { component = "Indemnity", amount = initialReserve });

    private sealed record FnolBody(
        Guid? PolicyId,
        DateTimeOffset LossDate,
        string LossDescription,
        string CauseOfLossCode,
        string? LossLocation,
        decimal? EstimatedLossAmount,
        object[] Parties,
        object[] RiskObjects,
        object? InitialReserve);

    private static async Task<Guid> CreateClaim(HttpClient client, Guid policyId)
    {
        var response = await client.PostAsJsonAsync("/api/claims", Fnol(policyId), ApiFactory.Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await Read(response)).GetProperty("id").GetGuid();
    }

    private static async Task<List<string>> AuditTypes(HttpClient client, Guid claimId)
    {
        var page = await Read(await client.GetAsync($"/api/claims/{claimId}/audit?pageSize=100"));
        return page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("eventType").GetString()!).ToList();
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
}
