using CourseHub.Enrollment.Domain;
using CourseHub.Shared.Results;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Enrollment.Infrastructure;

/*
 تنفيذ أي تغيير على CourseSeats مع إعادة المحاولة عند التزامن:
 إذا غيّر طلب آخر نفس الكورس في نفس اللحظة، يكتشف RowVersion ذلك عند الحفظ (DbUpdateConcurrencyException).
 عندها ننتظر وقتًا قصيرًا عشوائيًا، ونمسح ما في الذاكرة، ونعيد تحميل المقاعد من قاعدة البيانات، ونطبّق نفس العملية من جديد (حتى 8 مرات).
 بعد نجاح الحفظ فقط تُنشر الأحداث (EnrollmentCreated و EnrollmentCancelled ...).
 */
/// <summary>
/// Runs a change on a course's seats with optimistic-concurrency retries (ENR-02):
/// load → change → save; on a conflict, wait a short jittered delay, reload and run the change again (up to 8 attempts).
/// Domain events are published only after a successful save.
/// </summary>
internal sealed class SeatsWriter(EnrollmentDbContext db, EnrollmentEventPublisher publisher)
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

            var changed = seats ?? db.ChangeTracker.Entries<CourseSeats>().Select(e => e.Entity).Single();
            await publisher.PublishAsync(changed, cancellationToken);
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
