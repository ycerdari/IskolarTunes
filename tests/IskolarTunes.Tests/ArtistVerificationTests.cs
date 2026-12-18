using System.Text.Json;
using IskolarTunes.Areas.Identity.Pages.Account;
using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Models;
using IskolarTunes.Services;
using IskolarTunes.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace IskolarTunes.Tests;

public class ArtistVerificationTests
{
    private static ApplicationDbContext Database() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("//example.org/song")]
    [InlineData("http://example.org/song")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://person@example.org/song")]
    [InlineData("https://127.0.0.1/song")]
    [InlineData("https://localhost/song")]
    [InlineData("https://example.org:8443/song")]
    [InlineData("https://example.org/\nnew")]
    public void UnsafeOrMissingLinksAreNeverRenderedAsSamples(string? link)
    {
        var application = new PendingArtistViewModel
        {
            SampleUrl = link, Contribution = "I played guitar on this song.", SubmissionId = Guid.NewGuid()
        };
        Assert.Null(application.Sample);
        Assert.False(application.HasEvidence);
    }

    [Theory]
    [InlineData("artist@PUP.EDU.PH", true, true)]
    [InlineData("artist@pup.edu.ph", false, false)]
    [InlineData("artist@pup.edu.ph.example.org", true, false)]
    [InlineData("artist@notpup.edu.ph", true, false)]
    [InlineData("artist@example.org", true, false)]
    public void UniversityEmailIndicatorRequiresConfirmedExactDomain(string email, bool confirmed, bool expected)
    {
        var application = new PendingArtistViewModel { Email = email, EmailConfirmed = confirmed };
        Assert.Equal(expected, application.HasPupEmail);
    }

    [Fact]
    public void EveryArtistFormRequiresMusicContributionAndConsent()
    {
        ArtistEvidence[] forms = [new ArtistRegisterModel.InputModel(), new ExternalLoginModel.InputModel(),
            new ArtistBecomeViewModel(), new ArtistEvidence()];
        foreach (var form in forms)
        {
            var errors = new ModelStateDictionary();
            form.SampleUrl = "https://example.org/" + new string('a', 990);
            form.Contribution = "                     brief ";
            form.ValidateEvidence(errors);
            Assert.Equal(3, errors.ErrorCount);
            form.SampleUrl = "  https://example.org/song?v=demo&t=10  ";
            form.Contribution = new string('a', 501);
            form.RightsConfirmed = true;
            errors.Clear();
            form.ValidateEvidence(errors, "");
            Assert.True(errors.ContainsKey("Contribution"));
            form.Contribution = "  I wrote and recorded this demo.  ";
            errors.Clear();
            form.ValidateEvidence(errors);
            Assert.True(errors.IsValid);
            Assert.Equal("I wrote and recorded this demo.", form.Contribution);
            Assert.Equal("https://example.org/song?v=demo&t=10", form.SampleUrl);
        }
    }

    [Fact]
    public void CollegeMetadataAndDiscoveryShareTheSameCodes()
    {
        Assert.Contains("CADBE", Colleges.Filters);
        Assert.Contains("CSSD", Colleges.Filters);
        Assert.Contains("CTHTM", Colleges.Filters);
        Assert.Equal(Colleges.Filters.Length, Colleges.Filters.Distinct().Count());
        foreach (var code in Colleges.Filters)
        {
            Assert.Contains(code, Colleges.ArtistRegistrationChoices);
            Assert.Equal(code, Colleges.ForTrackMetadata(code));
            Assert.True(code.Length <= 10);
        }
        Assert.DoesNotContain(Colleges.None, Colleges.Filters);
        Assert.DoesNotContain(Colleges.Other, Colleges.Filters);
    }

    [Fact]
    public async Task NewApplicationIsPrivateAndNeverAutoApproved()
    {
        await using var db = Database();
        db.Users.Add(new ApplicationUser { Id = "owner", EmailConfirmed = true, Email = "demo@pup.edu.ph" });
        await db.SaveChangesAsync();
        var accounts = new ArtistAccountService(db, new NotificationService(db));
        var evidence = new ArtistEvidence
        {
            SampleUrl = "https://example.org/private", Contribution = "I wrote all of the lyrics."
        };
        Assert.False((await accounts.CreatePendingProfileAsync("owner", "Artist", evidence)).Ok);
        Assert.Empty(db.ArtistProfiles);
        evidence.RightsConfirmed = true;
        Assert.True((await accounts.CreatePendingProfileAsync("owner", "Artist", evidence)).Ok);
        var profile = await accounts.GetApplicationAsync("owner");
        Assert.NotNull(profile);
        Assert.NotNull(profile.SubmissionId);
        Assert.NotNull(profile.SubmittedAt);
        Assert.Equal(ArtistStatus.Pending, profile.Status);
        Assert.False(profile.IsVerified);
        Assert.Null(await accounts.GetApplicationAsync("someone-else"));
        profile.ReviewNote = "Private comment";
        profile.ReviewedById = "Internal reviewer";
        var json = JsonSerializer.Serialize(profile);
        Assert.DoesNotContain(profile.SampleUrl!, json);
        Assert.DoesNotContain(profile.Contribution!, json);
        Assert.DoesNotContain(profile.ReviewNote, json);
        Assert.DoesNotContain(profile.ReviewedById, json);
    }

    [Fact]
    public async Task ApprovalRequiresTheReviewedSubmissionAndExplicitConfirmation()
    {
        await using var db = Database();
        var admin = new AdminController(db, null!, null!, null!, new NotificationService(db));
        Assert.IsType<BadRequestResult>(await admin.Approve(1, null, true));
        Assert.IsType<BadRequestResult>(await admin.Approve(1, Guid.NewGuid(), false));
        Assert.IsType<BadRequestResult>(await admin.Approve(1, Guid.NewGuid(), true, new string('a', 301)));
        Assert.Empty(db.AdminAuditEntries);
        Assert.Empty(db.Notifications);
    }

    [Fact]
    public async Task FullLengthFeedbackReachesOnlyTheApplicantAndAuditNotesStayPrivate()
    {
        await using var db = Database();
        db.Users.Add(new ApplicationUser { Id = "owner" });
        await db.SaveChangesAsync();
        var notices = new NotificationService(db);
        var reason = new string('a', 299) + "!";
        await notices.AddArtistReviewAsync("owner", false, reason);
        await notices.AddArtistReviewAsync("owner", true, "Private audit comment");
        await db.SaveChangesAsync();
        var messages = await db.Notifications.ToListAsync();
        Assert.Equal(2, messages.Count);
        Assert.All(messages, item => Assert.Equal("owner", item.UserId));
        Assert.Contains(messages, item => item.Text == reason);
        Assert.DoesNotContain(messages, item => item.Text.Contains("Private audit comment"));
    }
}
