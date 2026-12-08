using Miploo.Core;

namespace Miploo.App.Shell;

/// <summary>The pet that ships with the app ("Boncuk"), installed into an empty library (Swift <c>SamplePet</c>).</summary>
/// <remarks>The sheet is the Mac app's <c>sample-pet.webp</c>, embedded in the app assembly. It is imported the way a
/// user's grid sheet is: <see cref="GridSheetProcessor"/> cuts it into the eight grid rows and
/// <see cref="GridImporter"/> prepares and saves them, with nothing excluded. The pet is added with
/// <see cref="PetLibrary.AddPetIfEmpty"/>, which checks for an empty library and lists the pet in one locked index
/// update, only after its files are complete; so a library with a pet never gains the sample, and an interrupted
/// install leaves either no Boncuk or a complete one. Slow (decoding and cutting a large sheet): call it off the UI
/// thread.
/// <para>Installed once, as on the Mac: <see cref="InstallOnce"/> records <c>samplePetInstalled</c> in the settings
/// file, so a user who deletes every pet does not get Boncuk back at the next launch. (The Mac installs it from the
/// first-run tour, which this edition does not have yet; here it happens at launch.)</para></remarks>
public static class SamplePet
{
    public const string Name = "Boncuk";

    /// <summary>The names of the pets <c>--demo-pets</c> installs (development), in order: Boncuk, then fixed names
    /// (the Mac app has no list of further names; these are the ones its tests use). All are valid pet names and
    /// drawable by the bubble font (tested).</summary>
    public static readonly IReadOnlyList<string> DemoNames = [Name, "Pamuk", "Zeytin", "Fındık"];

    /// <summary>The fewest and most pets <c>--demo-pets</c> accepts.</summary>
    public const int MinimumDemoPets = 2;

    /// <inheritdoc cref="MinimumDemoPets"/>
    public const int MaximumDemoPets = 4;

    /// <summary>The manifest resource name of the embedded sheet (see the app's project file).</summary>
    public const string ResourceName = "Miploo.SamplePet.webp";

    /// <summary>What <see cref="InstallOnce"/> did.</summary>
    public enum Outcome
    {
        /// <summary>Boncuk was added (and the setting written, unless that failed).</summary>
        Installed,

        /// <summary>The setting says it was installed before; nothing was read or written.</summary>
        InstalledBefore,

        /// <summary>The library already has a pet; nothing was written.</summary>
        LibraryHasPets,
    }

    /// <summary>Adds Boncuk to an empty library unless <paramref name="settings"/> says it was installed before; on
    /// success sets <c>samplePetInstalled</c>. The setting cannot make this fail: if it is not saved, the settings
    /// report it through their warning callback, the result is still <see cref="Outcome.Installed"/>, the flag holds
    /// for this run, and Boncuk may be offered again at the next launch (only if the library is empty then).</summary>
    /// <exception cref="Exception">As <see cref="InstallIfLibraryEmpty(PetLibrary)"/>; the setting is not written.</exception>
    /// <param name="count">How many copies (<c>--demo-pets</c>): 1 normally; 2 to 4 install Boncuk and the next
    /// <see cref="DemoNames"/>, each its own pet, all or none.</param>
    public static Outcome InstallOnce(PetLibrary library, SettingsStore settings, int count = 1) =>
        InstallOnce(library, settings, OpenSheet, count);

    internal static Outcome InstallOnce(PetLibrary library, SettingsStore settings, Func<Stream?> openSheet, int count = 1)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(settings);
        // --demo-pets: a library with pets is reported as such whatever the setting says, so the log names the reason.
        if (count > 1 && library.Pets().Count > 0)
        {
            return Outcome.LibraryHasPets;
        }
        if (settings.SamplePetInstalled)
        {
            return Outcome.InstalledBefore;
        }
        var installed = count <= 1
            ? InstallIfLibraryEmpty(library, openSheet)
            : InstallDemoIfLibraryEmpty(library, openSheet, count);
        if (!installed)
        {
            return Outcome.LibraryHasPets;
        }
        settings.SamplePetInstalled = true;
        // Waited for here (off the UI thread): a flag lost to a quick exit would bring Boncuk back at the next launch.
        settings.Flush();
        return Outcome.Installed;
    }

    private static readonly IReadOnlyDictionary<PetAction, IReadOnlyCollection<int>> NothingExcluded =
        new Dictionary<PetAction, IReadOnlyCollection<int>>();

    /// <summary>Adds Boncuk when <paramref name="library"/> has no pet. Returns false, writing nothing, when it already
    /// has one (also when one was added by someone else meanwhile).</summary>
    /// <exception cref="InvalidDataException">The embedded sheet is missing, or its walk row could not be saved
    /// (nothing is added).</exception>
    /// <exception cref="Exception">Whatever the library, the decoder or the grid pipeline throws (nothing is
    /// added).</exception>
    public static bool InstallIfLibraryEmpty(PetLibrary library) => InstallIfLibraryEmpty(library, OpenSheet);

    internal static bool InstallIfLibraryEmpty(PetLibrary library, Func<Stream?> openSheet)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(openSheet);
        // Cheap check first, so a library with pets never pays for cutting the sheet at every launch.
        if (library.Pets().Count > 0)
        {
            return false;
        }
        // The slow cut happens before the lock is taken (Swift InstallJob.run).
        var rows = GridSheetProcessor.Process(DecodeSheet(openSheet), PetAction.GridOrder);
        var added = library.AddPetIfEmpty(Name, store => Fill(rows, store));
        if (added is null)
        {
            return false;
        }
        library.Store(added.Id).PostChanged();
        return true;
    }

    /// <summary><paramref name="count"/> copies of Boncuk named by <see cref="DemoNames"/>, added to an empty library
    /// in one step (<see cref="PetLibrary.AddPetsIfEmpty"/>); false, writing nothing, when it has a pet.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is outside 2 to 4.</exception>
    internal static bool InstallDemoIfLibraryEmpty(PetLibrary library, Func<Stream?> openSheet, int count)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(openSheet);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, MinimumDemoPets);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaximumDemoPets);
        if (library.Pets().Count > 0)
        {
            return false;
        }
        var rows = GridSheetProcessor.Process(DecodeSheet(openSheet), PetAction.GridOrder);
        var added = library.AddPetsIfEmpty(DemoNames.Take(count).ToList(), store => Fill(rows, store));
        foreach (var record in added)
        {
            library.Store(record.Id).PostChanged();
        }
        return added.Count > 0;
    }

    private static void Fill(IReadOnlyList<GridRow> rows, PetStore store)
    {
        var prepared = GridImporter.Prepare(rows, NothingExcluded, store);
        var outcome = GridImporter.Save(rows, NothingExcluded, store, prepared);
        if (!outcome.Saved.Contains(PetAction.Walk))
        {
            throw new InvalidDataException("The sample pet's walk could not be saved.");
        }
    }

    /// <summary>The embedded sheet; null when the build left it out.</summary>
    internal static Stream? OpenSheet() => typeof(SamplePet).Assembly.GetManifestResourceStream(ResourceName);

    /// <summary>Decodes the sheet with the core's own decoder (<see cref="RgbaImage.Load"/>, the same colour handling
    /// as every imported sheet), through a temporary file because that decoder reads files.</summary>
    private static RgbaImage DecodeSheet(Func<Stream?> openSheet)
    {
        var path = Path.Combine(Path.GetTempPath(), $"miploo-sample-{Guid.NewGuid():N}.webp");
        try
        {
            using (var sheet = openSheet() ?? throw new InvalidDataException("The sample pet's sheet is not in the app."))
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                sheet.CopyTo(file);
            }
            return RgbaImage.Load(path);
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception error) when (FileErrors.IsFileSystem(error))
            {
                // A leftover file in the temp folder is harmless.
            }
        }
    }
}
