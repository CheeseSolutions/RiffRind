using Fretbuzz.AppCore;
using Xunit;

namespace Fretbuzz.AppCore.Tests;

public class ProfileOrderTests
{
    private static Profile P(string id) => new() { Id = id, Name = id };

    [Fact]
    public void Profiles_nobody_ordered_go_by_their_number()
    {
        var ordered = SettingsStore.Ordered([P("p10"), P("p2"), P("p1")], []);
        Assert.Equal(["p1", "p2", "p10"], ordered.Select(p => p.Id));
    }

    [Fact]
    public void The_users_order_comes_first_and_new_profiles_after_it()
    {
        var ordered = SettingsStore.Ordered([P("p1"), P("p2"), P("p3"), P("p4")], ["p3", "p1", "gone"]);
        Assert.Equal(["p3", "p1", "p2", "p4"], ordered.Select(p => p.Id));
    }
}
