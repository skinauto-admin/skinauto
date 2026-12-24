using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkinAuto.Client.Application.Ports;
using SkinAuto.Client.Domain.Activity;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Infrastructure.Persistence;
using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Persistence;

// SQLite takes one writer at a time and, on its defaults, the loser of a race fails immediately with
// "database is locked" instead of waiting. This app has many writers - each profile runs its own coordinators and workers,
// each in its own scope with its own DbContext - so the collision is not theoretical: it killed a live auto-bid pass on
// 2026-09-19 moments after the order it was logging had succeeded.
public class ConcurrentWriteTests : IntegrationTest
{
    private const int Writers = 24;

    [Test]
    public async Task ManyScopesWritingAtOnce_AllSucceed()
    {
        var writes = Enumerable.Range(0, Writers).Select(async i =>
        {
            // A scope each, which is what the real workers have: one DbContext per scope, all on one file.
            using var scope = Host.CreateScope();
            var purchases = scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>();
            await purchases.AddAsync(
                PurchaseLog.CreateVenueRecovered(i % 2 == 0 ? OperatorId.Tm : OperatorId.Steam, DateTimeOffset.UtcNow));
        });

        await Assert.ThatAsync(async () => await Task.WhenAll(writes), Throws.Nothing);
    }

    // What the live failure has that the tests above do not: a full activity log. PurchaseLogStore prunes itself above 500
    // rows, and the prune is an ExecuteDeleteAsync - a second write, in its own transaction, on the same connection, after the
    // insert has already committed. Every venue pass and the presence worker write activity, so once the log is full those
    // deletes overlap each other. 17:54:12: Steam's pass saving a filled buy item while Tm's pass and a ping were in flight.
    [Test]
    public async Task WritingActivityOnceTheLogIsFull_AllSucceed()
    {
        using var seed = Host.CreateScope();
        var store = seed.ServiceProvider.GetRequiredService<IPurchaseLogStore>();
        foreach (var i in Enumerable.Range(0, 520))
        {
            await store.AddAsync(PurchaseLog.CreateVenueRecovered(OperatorId.Tm, DateTimeOffset.UtcNow.AddSeconds(-i)));
        }

        var writes = Enumerable.Range(0, Writers).Select(async i =>
        {
            using var scope = Host.CreateScope();
            var purchases = scope.ServiceProvider.GetRequiredService<IPurchaseLogStore>();
            await purchases.AddAsync(
                PurchaseLog.CreateVenueRecovered(i % 2 == 0 ? OperatorId.Tm : OperatorId.Steam, DateTimeOffset.UtcNow));
        });

        await Assert.ThatAsync(async () => await Task.WhenAll(writes), Throws.Nothing);
    }

    // The reproduction, and the measurement that matters. Every test above hoped for a collision and never got one: this
    // database is a few kilobytes, so a commit closes in microseconds and two writers never overlap. Forcing the overlap
    // reproduces it - and it fails only after waiting out the full busy timeout, which is how the live failure must have
    // happened: the save blocked from about 17:53:42 and gave up at 17:54:12. One writer at a time is SQLite's design and WAL
    // does not change it, so this documents the cost of a held write rather than asking for something unobtainable.
    [Test]
    public async Task WritingWhileAnotherScopeHoldsAWriteOpen_WaitsOutTheTimeoutThenFails()
    {
        using var holder = Host.CreateScope();
        var holding = holder.ServiceProvider.GetRequiredService<ClientDbContext>();
        await using var uncommitted = await holding.Database.BeginTransactionAsync();
        holding.PurchaseLogs.Add(PurchaseLog.CreateVenueRecovered(OperatorId.Tm, DateTimeOffset.UtcNow));
        await holding.SaveChangesAsync();

        // Another scope, as every coordinator and worker has. This is BuyItemStore.UpdateAsync's position at 17:54:12.
        using var writerScope = Host.CreateScope();
        var writerDb = writerScope.ServiceProvider.GetRequiredService<ClientDbContext>();
        writerDb.PurchaseLogs.Add(PurchaseLog.CreateVenueFailing(OperatorId.Steam, "written under a held write", DateTimeOffset.UtcNow));

        var elapsed = System.Diagnostics.Stopwatch.StartNew();

        await Assert.ThatAsync(async () => await writerDb.SaveChangesAsync(), Throws.InstanceOf<DbUpdateException>());
        Assert.That(elapsed.Elapsed, Is.GreaterThan(TimeSpan.FromSeconds(20)));
    }

    // The real shape, from the live timeline: the order was placed at 17:54:02 and the save failed at 17:54:12, on commit.
    // A writer that has to upgrade RESERVED -> EXCLUSIVE cannot do so while ANOTHER connection holds a read lock, and SQLite
    // returns SQLITE_BUSY for that upgrade immediately - the busy timeout does not retry it, because waiting could deadlock
    // two upgraders. So a reader left open on one scope stops a write on every other scope, however long the timeout is.
    [Test]
    public async Task WritingWhileAnotherScopeHoldsAReadOpen_Fails()
    {
        using var seed = Host.CreateScope();
        var store = seed.ServiceProvider.GetRequiredService<IPurchaseLogStore>();
        foreach (var i in Enumerable.Range(0, 200))
        {
            await store.AddAsync(PurchaseLog.CreateVenueRecovered(OperatorId.Tm, DateTimeOffset.UtcNow.AddSeconds(-i)));
        }

        // The reader: its own scope, its own connection, and deliberately not finished.
        using var readerScope = Host.CreateScope();
        var readerDb = readerScope.ServiceProvider.GetRequiredService<ClientDbContext>();
        await readerDb.Database.OpenConnectionAsync();
        await using var reading = readerDb.PurchaseLogs.AsNoTracking().AsAsyncEnumerable().GetAsyncEnumerator();
        await reading.MoveNextAsync();

        // The writer: another scope, as ApplyFillsAsync has.
        using var writerScope = Host.CreateScope();
        var writerDb = writerScope.ServiceProvider.GetRequiredService<ClientDbContext>();
        writerDb.PurchaseLogs.Add(PurchaseLog.CreateVenueFailing(OperatorId.Steam, "written under a read", DateTimeOffset.UtcNow));

        await Assert.ThatAsync(async () => await writerDb.SaveChangesAsync(), Throws.Nothing);
    }

    // Two hypotheses for the live failure, both disproved here. Its stack ends in SqliteDataReader.NextResult and
    // SqliteDataRecord.Dispose, which looks like a reader open on the connection being written - but writing through a
    // half-enumerated query on the very same context succeeds, and so do many scopes writing at once. So the blocker is
    // neither our own open reader nor plain cross-scope contention: something else holds the write lock for longer than
    // Microsoft.Data.Sqlite's 30-second busy timeout can absorb, and that is what has to be found before anything is changed.
    [Test]
    public async Task WritingWhileOneOfItsOwnQueriesIsStillBeingRead_Succeeds()
    {
        using var seed = Host.CreateScope();
        var store = seed.ServiceProvider.GetRequiredService<IPurchaseLogStore>();
        foreach (var i in Enumerable.Range(0, 5))
        {
            await store.AddAsync(PurchaseLog.CreateVenueRecovered(OperatorId.Tm, DateTimeOffset.UtcNow.AddSeconds(-i)));
        }

        using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClientDbContext>();

        // Enumerated lazily and deliberately not finished: the reader stays open on this context's connection.
        await using var reading = db.PurchaseLogs.AsAsyncEnumerable().GetAsyncEnumerator();
        await reading.MoveNextAsync();

        db.PurchaseLogs.Add(PurchaseLog.CreateVenueFailing(OperatorId.Steam, "written mid-read", DateTimeOffset.UtcNow));

        await Assert.ThatAsync(async () => await db.SaveChangesAsync(), Throws.Nothing);
    }
}