using Masthead.Core.Setup;
using Masthead.Core.State;

namespace Masthead.Tests;

public class SetupTests
{
    [Fact]
    public void Pages_are_walked_in_order_and_stop_at_the_ends()
    {
        var setup = new SetupFlow(pending: true);
        setup.Back();
        Assert.True(setup.IsFirst);
        foreach (var page in SetupFlow.Pages)
        {
            Assert.Equal(page, setup.Page);
            setup.Next();
        }
        Assert.True(setup.IsLast);
        setup.Back();
        Assert.Equal(SetupPage.Privacy, setup.Page);
        setup.SkipToEnd();
        Assert.True(setup.IsLast);
    }

    [Fact]
    public void Finishing_and_reopening_are_saved_once()
    {
        var setup = new SetupFlow(pending: true);
        int saved = 0;
        setup.Changed += () => saved++;
        setup.SkipToEnd();
        setup.Finish();
        setup.Finish();
        Assert.Equal((false, 1), (setup.Pending, saved));
        setup.Restart();
        Assert.Equal((true, 2, true), (setup.Pending, saved, setup.IsFirst));
    }

    [Fact]
    public void Only_a_new_user_sees_the_setup()
    {
        var first = SetupFlow.FirstRun("notices");
        Assert.True(first.SetupPending);
        Assert.Contains("notices", first.DisabledModules);
        // Yarıda kalırsa sürer; bu alanı bilmeyen eski dosyada hiç çıkmaz.
        Assert.True(IslandSettings.Parse(first.Serialize())!.SetupPending);
        Assert.False(IslandSettings.Parse("{}")!.SetupPending);
        Assert.False(IslandSettings.Empty.SetupPending);
    }
}
