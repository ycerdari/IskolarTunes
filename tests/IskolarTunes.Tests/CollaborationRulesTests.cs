using IskolarTunes.Models;
using IskolarTunes.Services;

namespace IskolarTunes.Tests;

public class CollaborationRulesTests
{
    [Fact]
    public void OnlyStructuredFieldsAreAccepted()
    {
        Assert.True(CollaborationRules.IsValid("Vocalist", "OPM", "Original single"));
        Assert.False(CollaborationRules.IsValid("Invalid role", "OPM", "Original single"));
        Assert.False(CollaborationRules.IsValid(null, "OPM", "Original single"));
    }
    [Fact]
    public void OwnerCannotApplyAndOnlyOpenRequestsAcceptApplications()
    {
        var request = new CollaborationRequest { OwnerId = "owner", Status = CollaborationStatus.Open };
        Assert.False(CollaborationRules.CanApply(request, "owner"));
        Assert.True(CollaborationRules.CanApply(request, "artist"));
        request.Status = CollaborationStatus.Pending;
        Assert.False(CollaborationRules.CanApply(request, "artist"));
    }
    [Fact]
    public void OnlyOwnerCanDecidePendingApplicationsOnOpenProjects()
    {
        var request = new CollaborationRequest { OwnerId = "owner", Status = CollaborationStatus.Open };
        var application = new CollaborationApplication { Status = CollaborationApplicationStatus.Pending };
        Assert.False(CollaborationRules.CanDecide(request, application, "other"));
        Assert.True(CollaborationRules.CanDecide(request, application, "owner"));
        application.Status = CollaborationApplicationStatus.Accepted;
        Assert.False(CollaborationRules.CanDecide(request, application, "owner"));
    }
    [Fact]
    public void OnlyApplicantCanWithdrawPendingOrAcceptedResponse()
    {
        var application = new CollaborationApplication { ApplicantId = "artist", Status = CollaborationApplicationStatus.Accepted };
        Assert.True(CollaborationRules.CanWithdraw(application, "artist"));
        Assert.False(CollaborationRules.CanWithdraw(application, "other"));
        application.Status = CollaborationApplicationStatus.Declined;
        Assert.False(CollaborationRules.CanWithdraw(application, "artist"));
    }
}
