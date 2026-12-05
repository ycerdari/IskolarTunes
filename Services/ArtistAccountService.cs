using IskolarTunes.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Services;

public sealed record ArtistProfileResult(bool Ok, string? Message)
{
    public static ArtistProfileResult Success() => new(true, null);
    public static ArtistProfileResult Fail(string message) => new(false, message);
}

public class ArtistAccountService
{
    private readonly ApplicationDbContext _db;

    private readonly NotificationService _notifications;
    public ArtistAccountService(ApplicationDbContext db, NotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    public Task<ArtistStatus?> GetStatusAsync(string userId) => _db.ArtistProfiles
        .AsNoTracking()
        .Where(profile => profile.UserId == userId)
        .Select(profile => (ArtistStatus?)profile.Status)
        .SingleOrDefaultAsync();

    public Task<string?> GetReviewNoteAsync(string userId) => _db.ArtistProfiles
        .AsNoTracking()
        .Where(profile => profile.UserId == userId)
        .Select(profile => profile.ReviewNote)
        .SingleOrDefaultAsync();

    public async Task<bool> DeactivateAsync(string userId) =>
        await _db.ArtistProfiles
            .Where(profile => profile.UserId == userId && profile.Status == ArtistStatus.Approved)
            .ExecuteUpdateAsync(setters => setters.SetProperty(profile => profile.Status, ArtistStatus.Deactivated)) > 0;

    public async Task<bool> ReactivateAsync(string userId) =>
        await _db.ArtistProfiles
            .Where(profile => profile.UserId == userId && profile.Status == ArtistStatus.Deactivated)
            .ExecuteUpdateAsync(setters => setters.SetProperty(profile => profile.Status, ArtistStatus.Approved)) > 0;

    public async Task<ArtistProfileResult> CreatePendingProfileAsync(string userId, string? stageName)
    {
        stageName = stageName?.Trim();
        if (string.IsNullOrWhiteSpace(stageName) || stageName.Length > 60)
            return ArtistProfileResult.Fail("Enter a stage name up to 60 characters.");

        if (await _db.ArtistProfiles.AnyAsync(profile => profile.StageName == stageName))
            return ArtistProfileResult.Fail("That stage name is taken.");

        var profile = new ArtistProfile
        {
            UserId = userId,
            StageName = stageName,
            Status = ArtistStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };
        _db.ArtistProfiles.Add(profile);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            _db.Entry(profile).State = EntityState.Detached;
            if (await _db.ArtistProfiles.AsNoTracking().AnyAsync(existing => existing.StageName == stageName))
                return ArtistProfileResult.Fail("That stage name is taken.");
            throw;
        }

        // Registration, external sign-up and Become already hold the account/profile transaction.
        await _notifications.AddArtistApplicationAsync(stageName);
        await _db.SaveChangesAsync();
        return ArtistProfileResult.Success();
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        for (Exception? cause = exception; cause != null; cause = cause.InnerException)
        {
            if (cause is SqlException sqlException && sqlException.Number is 2601 or 2627)
                return true;
        }

        return false;
    }

    public async Task<bool> ReapplyAsync(string userId) =>
    await _db.ArtistProfiles
        .Where(p => p.UserId == userId && p.Status == ArtistStatus.Rejected)
        .ExecuteUpdateAsync(s => s
            .SetProperty(p => p.Status, ArtistStatus.Pending)
            .SetProperty(p => p.ReviewNote, (string?)null)) > 0;
}
