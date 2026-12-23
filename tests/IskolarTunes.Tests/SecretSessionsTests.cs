using System.Security.Claims;
using System.Text.Json;
using IskolarTunes.Controllers;
using IskolarTunes.Data;
using IskolarTunes.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace IskolarTunes.Tests;

public sealed class SecretSessionsTests
{
    private static ApplicationDbContext Context() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static SecretSessionsController Listener(ApplicationDbContext db, string name, bool enabled = true)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["SecretSessions:Enabled"] = enabled.ToString();
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, name)], "Test");
        return new SecretSessionsController(db, config)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
            }
        };
    }

    [Fact]
    public async Task OnlyOwnerCanReadOrReplaceAShelfWithTheCurrentRevision()
    {
        await using var db = Context();
        var alice = Listener(db, "alice");
        var bob = Listener(db, "bob");
        var record = new { v = 1, id = Guid.NewGuid(), title = "Amihan", userId = "bob" };
        var initial = new SecretSessionsController.SaveRequest(Guid.Empty, JsonSerializer.SerializeToElement(new[] { record }));
        Assert.IsType<JsonResult>(await alice.Save(initial, default));
        var revision = (await db.SecretShelves.SingleAsync(x => x.UserId == "alice")).Revision;
        Assert.NotEqual(Guid.Empty, revision);
        var other = Assert.IsType<JsonResult>(await bob.Read(default));
        Assert.Equal(0, JsonSerializer.SerializeToElement(other.Value).GetProperty("records").GetArrayLength());
        Assert.IsType<ConflictResult>(await bob.Save(initial with { Revision = revision }, default));
        Assert.IsType<ConflictResult>(await alice.Save(initial, default));
        var empty = new SecretSessionsController.SaveRequest(revision, JsonSerializer.SerializeToElement(Array.Empty<object>()));
        Assert.IsType<JsonResult>(await alice.Save(empty, default));
        Assert.Equal("[]", (await db.SecretShelves.SingleAsync()).Document);
        Assert.IsType<ConflictResult>(await alice.Save(empty, default));
    }

    [Fact]
    public async Task DisabledFeatureAndInvalidRecordsCannotWrite()
    {
        await using var db = Context();
        var disabled = Listener(db, "alice", false);
        Assert.IsType<NotFoundResult>(await disabled.Read(default));
        Assert.IsType<NotFoundResult>(await disabled.Save(null, default));
        var alice = Listener(db, "alice");
        var item = new { id = Guid.NewGuid(), title = "My record", v = 1 };
        foreach (var records in new object[] { item, new[] { item, item }, new[] { item with { title = " " } },
            new[] { item with { v = 2 } }, Enumerable.Range(0, 25).Select(_ => item with { id = Guid.NewGuid() }) })
        {
            var request = new SecretSessionsController.SaveRequest(Guid.Empty, JsonSerializer.SerializeToElement(records));
            Assert.IsType<BadRequestResult>(await alice.Save(request, default));
        }
        Assert.False(await db.SecretShelves.AnyAsync());
    }

    [Theory]
    [InlineData("v10000aabbcc123456", true)]
    [InlineData("v1194f000000ffffff", true)]
    [InlineData("v1204f000000ffffff", false)]
    [InlineData("v1195f000000ffffff", false)]
    [InlineData("v1194f000000fffffZ", false)]
    [InlineData("heart", false)]
    [InlineData(null, false)]
    public void OnlyAcceptsCompactVinylStickers(string? value, bool valid) =>
        Assert.Equal(valid, DedicationService.IsPressing(value));

    [Fact]
    public void SqlServerModelAndMigrationAgree()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;Integrated Security=True").Options);
        Assert.Contains("20261219000100_AddSecretShelves", db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
