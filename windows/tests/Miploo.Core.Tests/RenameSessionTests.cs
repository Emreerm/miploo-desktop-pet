namespace Miploo.Core.Tests;

public sealed class RenameSessionTests
{
    private readonly string[] _others = ["Mia", "Tom"];

    private static RenameSession Session(string draft) => new("pet-a", "Rex") { Draft = draft };

    [Fact]
    public void OpensWithTheCurrentNameAndRemembersItsPet()
    {
        var session = new RenameSession("pet-a", "Rex");
        Assert.Equal("Rex", session.Draft);
        Assert.Equal("pet-a", session.PetId);
    }

    [Fact]
    public void AValidChangedNameCommitsToThePetItWasOpenedFor()
    {
        RenameSession.Request[] requests =
        [
            RenameSession.Request.Submit, RenameSession.Request.FocusLoss, RenameSession.Request.SelectOtherPet,
            RenameSession.Request.AddPet, RenameSession.Request.DeletePet, RenameSession.Request.CloseWindow,
        ];
        foreach (var request in requests)
        {
            Assert.Equal(RenameSession.Resolution.Commit("pet-a", "Max"), Session("  Max ").Resolve(request, _others));
        }
    }

    [Fact]
    public void AChangeOfCaseIsAChange()
    {
        Assert.Equal(RenameSession.Resolution.Commit("pet-a", "REX"),
                     Session("REX").Resolve(RenameSession.Request.SelectOtherPet, _others));
    }

    [Fact]
    public void AnUnchangedNameJustEnds()
    {
        Assert.Equal(RenameSession.Resolution.End, Session(" Rex ").Resolve(RenameSession.Request.AddPet, _others));
    }

    [Fact]
    public void AnInvalidNameKeepsTheFieldAndDoesNotLetTheActionRun()
    {
        Assert.Equal(RenameSession.Resolution.KeepOpen(PetNameProblem.Empty),
                     Session("").Resolve(RenameSession.Request.SelectOtherPet, _others));
        Assert.Equal(RenameSession.Resolution.KeepOpen(PetNameProblem.Duplicate),
                     Session("mia").Resolve(RenameSession.Request.CloseWindow, _others));
        Assert.Equal(RenameSession.Resolution.KeepOpen(PetNameProblem.TooLong(30)),
                     Session(new string('x', 31)).Resolve(RenameSession.Request.FocusLoss, _others));
    }

    [Fact]
    public void CancelAlwaysEndsWithoutCommitting()
    {
        Assert.Equal(RenameSession.Resolution.End, Session("Max").Resolve(RenameSession.Request.Cancel, _others));
        Assert.Equal(RenameSession.Resolution.End, Session("").Resolve(RenameSession.Request.Cancel, _others));
    }

    [Fact]
    public void ResolutionTellsWhetherTheRequestMayGoOn()
    {
        Assert.True(RenameSession.Resolution.End.LetsRequestProceed);
        Assert.True(RenameSession.Resolution.Commit("a", "b").LetsRequestProceed);
        Assert.False(RenameSession.Resolution.KeepOpen(PetNameProblem.Empty).LetsRequestProceed);
    }

    /// <summary>A name stored before the character rules keeps working: opening and closing its field writes nothing.</summary>
    [Fact]
    public void UnchangedOldNameThatBreaksTheRulesJustEnds()
    {
        var session = new RenameSession("pet-1", "Ke\ndi");
        Assert.Equal(RenameSession.Resolution.End, session.Resolve(RenameSession.Request.FocusLoss, []));
        var bidi = new RenameSession("pet-2", "\u202EKedi");
        Assert.Equal(RenameSession.Resolution.End, bidi.Resolve(RenameSession.Request.Submit, []));
    }

    // Port-only

    /// <summary>Swift's <c>RenameSession</c> is a value type: two sessions with the same pet, name and draft are equal.</summary>
    [Fact]
    public void SessionsAndResolutionsCompareByValue()
    {
        Assert.Equal(Session("Max"), Session("Max"));
        Assert.NotEqual(Session("Max"), Session("Maks"));
        Assert.NotEqual(RenameSession.Resolution.Commit("a", "b"), RenameSession.Resolution.Commit("a", "c"));
        Assert.NotEqual(RenameSession.Resolution.KeepOpen(PetNameProblem.TooLong(30)),
                        RenameSession.Resolution.KeepOpen(PetNameProblem.TooLong(29)));
    }
}
