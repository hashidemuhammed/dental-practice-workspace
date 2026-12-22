using System.Data;
using System.Security.Cryptography;
using System.Text;
using DentalPractice.Application;
using DentalPractice.Domain;
using DentalPractice.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DentalPractice.Api.HostedServices;

public sealed class DocumentRenderWorker(
    IServiceScopeFactory scopeFactory,
    IPdfRenderer renderer,
    IPrivateDocumentStorage storage,
    ILogger<DocumentRenderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<DentalPracticeDbContext>();
                var jobId = await ClaimNextJobAsync(db, stoppingToken);
                if (jobId is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                await ProcessJobAsync(db, jobId.Value, stoppingToken);
            }
            catch (SqlException exception)
            {
                logger.LogWarning(exception, "P05 render queue unavailable (SQL error {SqlErrorNumber}); worker will retry.", exception.Number);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task<Guid?> ClaimNextJobAsync(DentalPracticeDbContext db, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = """
            DECLARE @claimed TABLE ([Id] uniqueidentifier);
            ;WITH candidate AS
            (
                SELECT TOP (1) *
                FROM [DocumentRenderJobs] WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE [Status] = N'Queued'
                   OR ([Status] = N'Processing' AND [LeaseExpiresAtUtc] <= @now)
                ORDER BY [CreatedAtUtc], [Id]
            )
            UPDATE candidate
            SET [Status] = N'Processing',
                [AttemptCount] = [AttemptCount] + 1,
                [LeaseExpiresAtUtc] = @leaseExpires,
                [UpdatedAtUtc] = @now
            OUTPUT inserted.[Id] INTO @claimed;
            SELECT [Id] FROM @claimed;
            """;
        var nowParameter = command.CreateParameter();
        nowParameter.ParameterName = "@now";
        nowParameter.Value = DateTimeOffset.UtcNow;
        command.Parameters.Add(nowParameter);
        var leaseParameter = command.CreateParameter();
        leaseParameter.ParameterName = "@leaseExpires";
        leaseParameter.Value = DateTimeOffset.UtcNow.AddMinutes(10);
        command.Parameters.Add(leaseParameter);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result is Guid id ? id : null;
    }

    private async Task ProcessJobAsync(DentalPracticeDbContext db, Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.DocumentRenderJobs
            .Include(x => x.DocumentAsset)
            .ThenInclude(x => x!.ApprovalSnapshot)
            .ThenInclude(x => x!.Encounter)
            .FirstAsync(x => x.Id == jobId, cancellationToken);
        var asset = job.DocumentAsset!;
        var snapshot = asset.ApprovalSnapshot!;

        if (asset.Status == DocumentAssetStatus.Superseded
            || snapshot.HashSchemeVersion != 1
            || string.IsNullOrWhiteSpace(snapshot.ContentSnapshotJson)
            || !DigestMatches(snapshot.ContentSnapshotJson, snapshot.ContentDigest))
        {
            await FailAsync(db, job, asset, "approved_snapshot_integrity_unavailable", cancellationToken);
            return;
        }

        if (await db.AmendmentLinks.AsNoTracking().AnyAsync(x => x.OriginalApprovalSnapshotId == snapshot.Id, cancellationToken))
        {
            asset.Status = DocumentAssetStatus.Superseded;
            job.Status = DocumentRenderJobStatus.Failed;
            job.LastErrorCode = "document_superseded";
            job.LeaseExpiresAtUtc = null;
            job.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        asset.Status = DocumentAssetStatus.Processing;
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            var rendered = await renderer.RenderAsync(
                new PdfRenderRequest(
                    snapshot.ContentSnapshotJson,
                    asset.Locale,
                    asset.TemplateVersion,
                    snapshot.Id,
                    snapshot.ApprovedAtUtc,
                    snapshot.Encounter?.CreatedAtUtc),
                cancellationToken);
            var digest = Convert.ToHexStringLower(SHA256.HashData(rendered.Content));
            await storage.WriteAsync(asset.PrivateKey, rendered.Content, cancellationToken);
            asset.Digest = digest;
            asset.ByteLength = rendered.Content.LongLength;
            asset.Status = DocumentAssetStatus.Ready;
            asset.ReadyAtUtc = DateTimeOffset.UtcNow;
            job.Status = DocumentRenderJobStatus.Completed;
            job.LastErrorCode = null;
            job.LeaseExpiresAtUtc = null;
            job.UpdatedAtUtc = asset.ReadyAtUtc.Value;
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("P05 PDF render failed with {ExceptionType} for job {JobId}.", exception.GetType().Name, job.Id);
            await FailAsync(db, job, asset, "pdf_render_failed", cancellationToken);
        }
    }

    private static async Task FailAsync(
        DentalPracticeDbContext db,
        DocumentRenderJob job,
        DocumentAsset asset,
        string errorCode,
        CancellationToken cancellationToken)
    {
        asset.Status = DocumentAssetStatus.Failed;
        job.Status = DocumentRenderJobStatus.Failed;
        job.LastErrorCode = errorCode;
        job.LeaseExpiresAtUtc = null;
        job.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool DigestMatches(string content, string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest))
            return false;
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actual), Encoding.ASCII.GetBytes(digest));
    }
}
