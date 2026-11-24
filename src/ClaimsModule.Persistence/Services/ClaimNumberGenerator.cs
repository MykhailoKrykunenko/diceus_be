using ClaimsModule.Application.Common.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClaimsModule.Persistence.Services;

/// <summary>
/// Allocates CLM-{YYYY}-{0000000} with one atomic statement on ClaimNumberSequences.
/// </summary>
/// <remarks>
/// MERGE ... WITH (HOLDLOCK) serialises concurrent callers on the (organisation, year) key, so
/// parallel requests never read the same value, and the first claim of a year creates its row
/// without a race. It runs inside the claim-creation transaction: if the claim insert fails,
/// the increment rolls back with it, so numbers stay gap-free (a SEQUENCE object would leak gaps
/// on rollback). Soft-deleted claims keep their numbers because the counter only moves forward.
/// </remarks>
public sealed class ClaimNumberGenerator(ClaimsDbContext db, TimeProvider clock) : IClaimNumberGenerator
{
    private const string AllocateSql = """
        MERGE [dbo].[ClaimNumberSequences] WITH (HOLDLOCK) AS target
        USING (SELECT @organisationId AS [OrganisationId], @year AS [Year]) AS source
            ON target.[OrganisationId] = source.[OrganisationId] AND target.[Year] = source.[Year]
        WHEN MATCHED THEN
            UPDATE SET [LastValue] = target.[LastValue] + 1, [UpdatedAt] = @now
        WHEN NOT MATCHED THEN
            INSERT ([OrganisationId], [Year], [LastValue], [CreatedAt])
            VALUES (source.[OrganisationId], source.[Year], 1, @now)
        OUTPUT inserted.[LastValue] AS [Value];
        """;

    public async Task<string> NextAsync(Guid organisationId, int year, CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Claim numbers must be allocated inside the claim-creation transaction (IUnitOfWork.ExecuteInTransactionAsync), otherwise a failed insert leaves a gap.");
        }

        var values = await db.Database
            .SqlQueryRaw<int>(
                AllocateSql,
                new SqlParameter("@organisationId", organisationId),
                new SqlParameter("@year", year),
                new SqlParameter("@now", clock.GetUtcNow()))
            .ToListAsync(cancellationToken);

        return Format(year, values.Single());
    }

    public static string Format(int year, int sequence) => $"CLM-{year:D4}-{sequence:D7}";
}
