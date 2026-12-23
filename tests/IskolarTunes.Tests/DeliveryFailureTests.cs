using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace IskolarTunes.Tests;

public class DeliveryFailureTests
{
    [Theory]
    [InlineData("ngig")]
    [InlineData("nprod")]
    [InlineData("digest")]
    public async Task UnavailableNotificationControlsRejectWrites(string key)
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var settings = new UserSettingsService(db);
        Assert.Equal(SettingStatus.ComingSoon, SettingsCatalog.Find(key)?.Status);
        Assert.False(await settings.SetAsync("listener", key, "1"));
        Assert.Empty(db.UserSettings);
        Assert.True(await settings.SetAsync("listener", "nded", "0"));
        Assert.True(await settings.SetAsync("listener", "nrel", "0"));
    }

    [Fact]
    public async Task MissingOrInvalidMailConfigurationDoesNotClaimSuccessOrBreakPublicIdentity()
    {
        var options = new SmtpSettings();
        var sender = new SmtpEmailSender(Options.Create(options), NullLogger<SmtpEmailSender>.Instance);
        Assert.False(await sender.TrySendAsync("listener@example.invalid", "Confirm", "Test"));
        options.Host = "localhost";
        options.User = "invalid sender";
        options.Password = "fixture";
        Assert.False(await sender.TrySendAsync("listener@example.invalid", "Confirm", "Test"));
        await sender.SendEmailAsync("listener@example.invalid", "Confirm", "Test");
    }
}
