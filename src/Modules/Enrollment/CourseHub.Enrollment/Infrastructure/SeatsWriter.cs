using CourseHub.Enrollment.Domain;
using CourseHub.Shared.Results;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Enrollment.Infrastructure;

/*
 Runs any change on CourseSeats, retrying on concurrency conflicts:
 if another request changes the same course at the same moment, RowVersion detects it on save (DbUpdateConcurrencyException).
 We then wait a short random time, clear what is in memory, reload the seats from the database and apply the same change again (up to 8 times).
 Events (EnrollmentCreated, EnrollmentCancelled, ...) are no longer published here: the OutboxInterceptor writes them to
 enrollment.OutboxMessages inside the same SaveChanges, so a failed save writes no event, and a retry raises them again.
 */
/// <summary>
/// Runs a change on a course's seats with optimistic-concurrency retries (ENR-02):
/// load → change → save; on a conflict, wait a short jittered delay, reload and run the change again (up to 8 attempts).
/// Domain events become outbox messages inside the same SaveChanges (OutboxInterceptor), so a failed save writes none.
/// </summary>
internal sealed class SeatsWriter(EnrollmentDbContext db)
{
    private const int MaxAttempts = 8;

    /// <param name="change">
    /// Receives the tracked seats (or null when the course has no seats yet) and returns the result.
    /// It may add new seats to the context.
    /// </param>
    public async Task<Result<T>> ExecuteAsync<T>(
        Guid courseId,
        Func<CourseSeats?, Task<Result<T>>> change,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var seats = await db.LoadSeatsAsync(courseId, cancellationToken);

            var result = await change(seats);
            if (result.IsFailure)
            {
                return result;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsConcurrencyConflict(ex) && attempt < MaxAttempts)
            {
                // A parallel request changed the same course: wait a short random time (so the
                // competing requests don't collide again in lockstep), then reload and try again.
                await Task.Delay(Random.Shared.Next(10, 40) * attempt, cancellationToken);
                continue;
            }
            catch (DbUpdateException ex) when (IsConcurrencyConflict(ex))
            {
                return EnrollmentErrors.ConcurrencyConflict;
            }

            return result;
        }
    }

    /// <summary>
    /// RowVersion mismatch, or a unique index violated by a parallel request
    /// (SQL Server 2601/2627: duplicate seats row or duplicate active enrollment).
    /// </summary>
    private static bool IsConcurrencyConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException
        || exception.InnerException is SqlException { Number: 2601 or 2627 };
}
