using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class LibraryDiffTests
{
    private static PetFingerprint Print(string manifest, int minute = 0) =>
        new(System.Text.Encoding.UTF8.GetBytes(manifest), new DateTime(2026, 12, 8, 10, minute, 0, DateTimeKind.Utc), null);

    private static KnownPet Known(string id, bool hidden = false, PetFingerprint? print = null, string? name = null) =>
        new(id, name ?? id.ToUpperInvariant(), hidden, print);

    private static CurrentPet Current(string id, bool hidden = false, PetFingerprint? print = null, string? name = null) =>
        new(new PetRecord(id, name ?? id.ToUpperInvariant(), hidden), print);

    [Fact]
    public void NothingChangedIsEmpty()
    {
        var diff = LibraryDiff.Between(
            [Known("a", print: Print("1")), Known("b", hidden: true)],
            [Current("a", print: Print("1")), Current("b", hidden: true)]);

        Assert.True(diff.IsEmpty);
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Changed);
        Assert.Empty(diff.HiddenChanged);
        Assert.Empty(diff.Renamed);
        Assert.False(diff.Reordered);
        Assert.Equal(["a", "b"], diff.Order);
    }

    [Fact]
    public void BothEmptyIsEmpty()
    {
        Assert.True(LibraryDiff.Between([], []).IsEmpty);
    }

    [Fact]
    public void AddedPetsComeInIndexOrder()
    {
        var diff = LibraryDiff.Between([Known("b")], [Current("c"), Current("b"), Current("a", hidden: true)]);

        Assert.Equal(["c", "a"], diff.Added.Select(record => record.Id));
        Assert.True(diff.Added[1].Hidden);
        Assert.False(diff.Reordered);
        Assert.False(diff.IsEmpty);
    }

    [Fact]
    public void RemovedPetsAreListedInTheirFormerOrder()
    {
        var diff = LibraryDiff.Between([Known("a"), Known("b"), Known("c")], [Current("b")]);

        Assert.Equal(["a", "c"], diff.Removed);
        Assert.Empty(diff.Added);
        Assert.Equal(["b"], diff.Order);
    }

    [Fact]
    public void EveryPetRemoved()
    {
        var diff = LibraryDiff.Between([Known("a"), Known("b")], []);

        Assert.Equal(["a", "b"], diff.Removed);
        Assert.Empty(diff.Order);
    }

    /// <summary>A folder restored from the Recycle Bin is adopted with its old id (or a new one): either way the
    /// diff sees a pet that was not known.</summary>
    [Fact]
    public void AFirstLibraryIsAllAdded()
    {
        var diff = LibraryDiff.Between([], [Current("a"), Current("b")]);
        Assert.Equal(["a", "b"], diff.Added.Select(record => record.Id));
    }

    [Fact]
    public void AChangedManifestIsReported()
    {
        var diff = LibraryDiff.Between(
            [Known("a", print: Print("1")), Known("b", print: Print("1"))],
            [Current("a", print: Print("2")), Current("b", print: Print("1", minute: 5))]);

        Assert.Equal(["a", "b"], diff.Changed);
    }

    [Fact]
    public void ADeletedManifestIsAChange()
    {
        var diff = LibraryDiff.Between([Known("a", print: Print("1"))], [Current("a", print: new PetFingerprint(null, null, null))]);
        Assert.Equal(["a"], diff.Changed);
    }

    /// <summary>A pet never loaded (hidden) has no fingerprint to compare; a fingerprint not taken now means "not
    /// looked at", not "changed".</summary>
    [Fact]
    public void AMissingFingerprintOnEitherSideIsNotAChange()
    {
        var diff = LibraryDiff.Between(
            [Known("a"), Known("b", print: Print("1"))],
            [Current("a", print: Print("1")), Current("b")]);

        Assert.Empty(diff.Changed);
        Assert.True(diff.IsEmpty);
    }

    [Fact]
    public void HiddenFlagChangesAreReportedWithTheNewFlag()
    {
        var diff = LibraryDiff.Between(
            [Known("a"), Known("b", hidden: true), Known("c")],
            [Current("a", hidden: true), Current("b"), Current("c")]);

        Assert.Equal([new HiddenChange("a", Hidden: true), new HiddenChange("b", Hidden: false)], diff.HiddenChanged);
    }

    [Fact]
    public void ARenameIsReportedWithTheNewName()
    {
        var diff = LibraryDiff.Between([Known("a", name: "Ada")], [Current("a", name: "Ada Lovelace")]);

        Assert.Equal([new PetRename("a", "Ada Lovelace")], diff.Renamed);
        Assert.False(diff.IsEmpty);
    }

    [Fact]
    public void NamesCompareExactly()
    {
        Assert.Single(LibraryDiff.Between([Known("a", name: "Ada")], [Current("a", name: "ADA")]).Renamed);
        Assert.Single(LibraryDiff.Between([Known("a", name: "fındık")], [Current("a", name: "FINDIK")]).Renamed);
    }

    [Fact]
    public void AMovedPetIsAReorder()
    {
        var diff = LibraryDiff.Between([Known("a"), Known("b"), Known("c")], [Current("c"), Current("a"), Current("b")]);

        Assert.True(diff.Reordered);
        Assert.Equal(["c", "a", "b"], diff.Order);
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
    }

    /// <summary>Only the pets on both sides count: an addition or removal alone does not reorder.</summary>
    [Fact]
    public void AdditionsAndRemovalsAloneAreNotAReorder()
    {
        var diff = LibraryDiff.Between([Known("a"), Known("b"), Known("c")], [Current("x"), Current("a"), Current("c"), Current("y")]);

        Assert.False(diff.Reordered);
        Assert.Equal(["x", "y"], diff.Added.Select(record => record.Id));
        Assert.Equal(["b"], diff.Removed);
    }

    [Fact]
    public void EverythingAtOnce()
    {
        var diff = LibraryDiff.Between(
            [Known("a", print: Print("1")), Known("b"), Known("c", name: "Cat")],
            [Current("c", hidden: true, name: "Kedi"), Current("a", print: Print("2")), Current("d")]);

        Assert.Equal(["d"], diff.Added.Select(record => record.Id));
        Assert.Equal(["b"], diff.Removed);
        Assert.Equal(["a"], diff.Changed);
        Assert.Equal([new HiddenChange("c", true)], diff.HiddenChanged);
        Assert.Equal([new PetRename("c", "Kedi")], diff.Renamed);
        Assert.True(diff.Reordered);
        Assert.Equal(["c", "a", "d"], diff.Order);
    }

    /// <summary>As the Mac's <c>uniquingKeysWith: { first, _ in first }</c> (PetCoordinator.swift:110): a repeated id
    /// counts once, at its first place.</summary>
    [Fact]
    public void ARepeatedIdCountsOnceAtItsFirstPlace()
    {
        var diff = LibraryDiff.Between([Known("a")], [Current("a"), Current("b"), Current("a", hidden: true)]);

        Assert.Equal(["a", "b"], diff.Order);
        Assert.Empty(diff.HiddenChanged);
        Assert.Equal(["b"], diff.Added.Select(record => record.Id));
    }

    [Fact]
    public void IdsCompareExactly()
    {
        var diff = LibraryDiff.Between([Known("abc")], [Current("ABC")]);

        Assert.Equal(["abc"], diff.Removed);
        Assert.Equal(["ABC"], diff.Added.Select(record => record.Id));
    }

    [Fact]
    public void DiffsCompareByValue()
    {
        LibraryDiff Make() => LibraryDiff.Between([Known("a"), Known("b")], [Current("b"), Current("c")]);
        Assert.Equal(Make(), Make());
        Assert.Equal(Make().GetHashCode(), Make().GetHashCode());
        Assert.NotEqual(Make(), LibraryDiff.Between([Known("a")], []));
    }
}
