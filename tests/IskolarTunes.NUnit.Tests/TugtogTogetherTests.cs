using IskolarTunes.Models;
using IskolarTunes.Services;

namespace IskolarTunes.NUnit.Tests;

[TestFixture]
public sealed class TugtogTogetherTests
{
    [TestCase("owner", CollaborationStatus.Open, CollaborationApplicationStatus.Pending, true)]
    [TestCase("guest", CollaborationStatus.Open, CollaborationApplicationStatus.Pending, false)]
    [TestCase("owner", CollaborationStatus.Closed, CollaborationApplicationStatus.Pending, false)]
    [TestCase("owner", CollaborationStatus.Open, CollaborationApplicationStatus.Withdrawn, false)]
    [TestCase("owner", CollaborationStatus.Open, CollaborationApplicationStatus.Declined, false)]
    [TestCase("owner", CollaborationStatus.Open, CollaborationApplicationStatus.Accepted, false)]
    public void Decision_RequiresOwnerOpenProjectAndPendingApplication(
        string reviewer, CollaborationStatus projectStatus, CollaborationApplicationStatus applicationStatus,
        bool expected)
    {
        // Arrange
        var project = new CollaborationRequest { Id = 1, OwnerId = "owner", Status = projectStatus };
        var application = new CollaborationApplication
        {
            RequestId = project.Id, ApplicantId = "artist", Status = applicationStatus
        };

        // Act
        var canDecide = CollaborationRules.CanDecide(project, application, reviewer);

        // Assert
        Assert.That(canDecide, Is.EqualTo(expected));
    }
}
