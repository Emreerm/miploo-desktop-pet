using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App.Tests;

public sealed class SamplePetTests
{
    [Fact]
    public void TheSheetIsEmbeddedInTheApp()
    {
        using var sheet = SamplePet.OpenSheet();
        Assert.NotNull(sheet);
        var header = new byte[12];
        sheet!.ReadExactly(header);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(header, 0, 4));
        Assert.Equal("WEBP", System.Text.Encoding.ASCII.GetString(header, 8, 4));
    }

    [Fact]
    public void BoncukIsInstalledIntoAnEmptyLibraryWithAllEightActions()
    {
        using var library = new TestLibrary("miploo-sample");

        Assert.True(SamplePet.InstallIfLibraryEmpty(library.Library));

        var record = Assert.Single(library.Library.Pets());
        Assert.Equal("Boncuk", record.Name);
        Assert.False(record.Hidden);
        var manifest = library.Library.Store(record.Id).LoadManifest();
        Assert.Equal(PetAction.GridOrder.Select(action => action.RawValue).Order(), manifest.Actions.Keys.Order());
        var pet = PetLoader.Load(library.Library.Store(record.Id));
        Assert.NotNull(pet);
        Assert.Empty(pet!.Skipped);
        Assert.Equal(8, pet.Actions.Count);
        Assert.All(pet.Actions.Values, action => Assert.NotEmpty(action.Frames));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void DemoPetsInstallTheSampleNTimesIntoAnEmptyLibrary(int count)
    {
        using var library = new TestLibrary("miploo-sample-demo");
        using var root = new TempDirectory("miploo-sample-demo-settings");
        Directory.CreateDirectory(root.Path);
        var settings = TestSettings.Open(root.Path);

        Assert.Equal(SamplePet.Outcome.Installed, SamplePet.InstallOnce(library.Library, settings, count));

        var records = library.Library.Pets();
        Assert.Equal(SamplePet.DemoNames.Take(count), records.Select(record => record.Name));
        Assert.Equal(count, records.Select(record => record.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(records, record =>
        {
            Assert.False(record.Hidden);
            var pet = PetLoader.Load(library.Library.Store(record.Id));
            Assert.NotNull(pet);
            Assert.Equal(8, pet!.Actions.Count);
        });
        Assert.True(settings.SamplePetInstalled);
        Assert.True(TestSettings.Open(root.Path).SamplePetInstalled);
        // A second launch with the option: the library has pets, which is what is reported; nothing changes.
        Assert.Equal(SamplePet.Outcome.LibraryHasPets, SamplePet.InstallOnce(library.Library, settings, count));
        Assert.Equal(records, library.Library.Pets());
    }

    [Fact]
    public void DemoPetsLeaveALibraryWithPetsUnchanged()
    {
        using var library = new TestLibrary("miploo-sample-demo-taken");
        using var root = new TempDirectory("miploo-sample-demo-taken-settings");
        Directory.CreateDirectory(root.Path);
        library.Library.AddPet("Ada");
        var before = library.Library.Pets();
        var settings = TestSettings.Open(root.Path);
        var opened = false;

        var outcome = SamplePet.InstallOnce(library.Library, settings, () =>
        {
            opened = true;
            return SamplePet.OpenSheet();
        }, count: 3);

        Assert.Equal(SamplePet.Outcome.LibraryHasPets, outcome);
        Assert.False(opened);
        Assert.Equal(before, library.Library.Pets());
        Assert.False(settings.SamplePetInstalled);
    }

    [Fact]
    public void ADemoInstallThatFailsAddsNothing()
    {
        using var library = new TestLibrary("miploo-sample-demo-bad");
        Assert.Throws<InvalidDataException>(() => SamplePet.InstallDemoIfLibraryEmpty(library.Library, () => null, 3));
        Assert.Empty(library.Library.Pets());
        Assert.Empty(Directory.Exists(Path.Combine(library.Library.Root, "pets"))
            ? Directory.GetDirectories(Path.Combine(library.Library.Root, "pets"))
            : []);
    }

    [Fact]
    public void EveryDemoNameIsAValidDistinctPetNameTheBubbleFontDraws()
    {
        using var raster = Miploo.App.Bubbles.BubbleRaster.LoadBundled();
        Assert.Equal(SamplePet.MaximumDemoPets, SamplePet.DemoNames.Count);
        Assert.Equal(SamplePet.Name, SamplePet.DemoNames[0]);
        for (var index = 0; index < SamplePet.DemoNames.Count; index++)
        {
            var name = SamplePet.DemoNames[index];
            Assert.Null(PetName.Problem(name, SamplePet.DemoNames.Take(index)));
            Assert.Equal(name, PetName.Normalized(name));
            Assert.True(raster.CanDraw(name), $"The bubble font cannot draw {name}.");
        }
    }

    [Fact]
    public void ItIsNotInstalledTwice()
    {
        using var library = new TestLibrary("miploo-sample-twice");
        Assert.True(SamplePet.InstallIfLibraryEmpty(library.Library));
        var before = library.Library.Pets();

        Assert.False(SamplePet.InstallIfLibraryEmpty(library.Library));

        Assert.Equal(before, library.Library.Pets());
    }

    [Fact]
    public void ALibraryWithAPetNeverGainsTheSample()
    {
        using var library = new TestLibrary("miploo-sample-taken");
        library.Library.AddPet("Ada");
        var opened = false;

        Assert.False(SamplePet.InstallIfLibraryEmpty(library.Library, () =>
        {
            opened = true;
            return SamplePet.OpenSheet();
        }));

        Assert.False(opened);
        Assert.Equal(["Ada"], library.Library.Pets().Select(record => record.Name));
    }

    [Fact]
    public void AMissingSheetAddsNothing()
    {
        using var library = new TestLibrary("miploo-sample-missing");
        Assert.Throws<InvalidDataException>(() => SamplePet.InstallIfLibraryEmpty(library.Library, () => null));
        Assert.Empty(library.Library.Pets());
    }

    [Fact]
    public void ASheetWithoutAUsableWalkAddsNothing()
    {
        using var library = new TestLibrary("miploo-sample-bad");
        // Eight bands whose first (walk) row has too few frames would be refused; an image that is not a sheet at all
        // is refused before anything is written.
        var png = new RgbaImage(64, 64, fill: (255, 255, 255, 255)).PngData();
        Assert.ThrowsAny<Exception>(() => SamplePet.InstallIfLibraryEmpty(library.Library, () => new MemoryStream(png)));
        Assert.Empty(library.Library.Pets());
        Assert.Empty(Directory.Exists(Path.Combine(library.Library.Root, "pets"))
            ? Directory.GetDirectories(Path.Combine(library.Library.Root, "pets"))
            : []);
    }
}

public sealed class SamplePetOnceTests : IDisposable
{
    private readonly TestLibrary _library = new("miploo-sample-once");

    public void Dispose() => _library.Dispose();

    private SettingsStore Settings() => TestSettings.Open(_library.Library.Root);

    [Fact]
    public void TheFirstInstallIsRecorded()
    {
        Assert.Equal(SamplePet.Outcome.Installed, SamplePet.InstallOnce(_library.Library, Settings()));
        Assert.True(Settings().SamplePetInstalled);
        Assert.Equal(["Boncuk"], _library.Library.Pets().Select(record => record.Name));
    }

    [Fact]
    public void AnEmptiedLibraryDoesNotGetBoncukBack()
    {
        SamplePet.InstallOnce(_library.Library, Settings());
        var id = _library.Library.Pets()[0].Id;
        _library.Library.Remove(id);
        Assert.Empty(_library.Library.Pets());
        var opened = false;

        var outcome = SamplePet.InstallOnce(_library.Library, Settings(), () =>
        {
            opened = true;
            return SamplePet.OpenSheet();
        });

        Assert.Equal(SamplePet.Outcome.InstalledBefore, outcome);
        Assert.False(opened);
        Assert.Empty(_library.Library.Pets());
    }

    [Fact]
    public void ALibraryWithPetsLeavesTheSettingUnset()
    {
        _library.Library.AddPet("Ada");
        Assert.Equal(SamplePet.Outcome.LibraryHasPets, SamplePet.InstallOnce(_library.Library, Settings()));
        Assert.False(Settings().SamplePetInstalled);
        Assert.False(File.Exists(Path.Combine(_library.Library.Root, AppSettings.FileName)));
    }

    [Fact]
    public void AFailedInstallLeavesTheSettingUnset()
    {
        Assert.Throws<InvalidDataException>(() => SamplePet.InstallOnce(_library.Library, Settings(), () => null));
        Assert.False(Settings().SamplePetInstalled);
    }

    [Fact]
    public void ASettingThatCannotBeSavedIsReportedAndThePetStays()
    {
        Directory.CreateDirectory(Path.Combine(_library.Library.Root, AppSettings.FileName));
        // A folder where settings.json goes: refused on every OS (IOException on macOS, access denied on Windows).
        var warnings = new List<string>();

        var outcome = SamplePet.InstallOnce(_library.Library, TestSettings.Open(_library.Library.Root, warnings.Add));

        Assert.Equal(SamplePet.Outcome.Installed, outcome);
        Assert.Contains(warnings, line => line.StartsWith("settings: samplePetInstalled not saved", StringComparison.Ordinal));
        Assert.Single(_library.Library.Pets());
        Assert.False(TestSettings.Open(_library.Library.Root).SamplePetInstalled);
    }
}

/// <summary>A settings store on a test folder, without launch options.</summary>
internal static class TestSettings
{
    public static SettingsStore Open(string dataRoot, Action<string>? warn = null) =>
        SettingsStore.Open(dataRoot, new LaunchOptions(), warn ?? (_ => { }));
}
