using System.Globalization;
using static Miploo.Core.Tests.TestImages;

namespace Miploo.Core.Tests;

/// <summary>C#-only: the pipeline gives byte-identical results to the Mac on the two fixtures.
///
/// The expected values were produced on macOS (arm64) on 2026-12-08 by a scratch Swift tool, built with
/// <c>swiftc -O</c> from the unmodified <c>Sources/ScreenPetCore/{RGBAImage,PetAction,ChromaKey,FrameSlicer,
/// SpriteSheetProcessor,GridSheetProcessor,ScaleEstimator,ContactSheet}.swift</c> plus a <c>main.swift</c> that
/// loads each fixture with <c>RGBAImage(contentsOf:)</c>, runs the same calls as below and prints sizes, counts,
/// FNV-1a 64 hashes of the RGBA bytes (<see cref="TestImages.Fnv1a"/>) and scales with <c>%.17g</c>.</summary>
public class PipelineParityTests
{
    [Fact]
    public void DecodedAndKeyedFixturesMatchTheMac()
    {
        var walk = Fixture("sample-walk");
        var grid = Fixture("sample-grid8");
        Assert.Equal((2172, 724, "b7813219f4ce6aba"), (walk.Width, walk.Height, Fnv1a(walk)));
        Assert.Equal((1536, 1024, "0be26b2b3274cd8f"), (grid.Width, grid.Height, Fnv1a(grid)));
        Assert.Equal("e0ed1721d950b868", Fnv1a(ChromaKey.RemoveBackground(walk)));
        Assert.Equal("f2600d4bd9e3aca5", Fnv1a(ChromaKey.RemoveBackground(grid)));
        Assert.Equal(1, GridSheetProcessor.RowCount(walk));
        Assert.Equal(8, GridSheetProcessor.RowCount(grid));
    }

    [Fact]
    public void WalkSheetMatchesTheMac()
    {
        var walk = Fixture("sample-walk");
        var sheet = SpriteSheetProcessor.Process(walk);
        AssertSheet(sheet, detected: 8, equalSplit: false, width: 257, height: 120,
        [
            "f9cff8b1c55b29ed", "0c136b42a81a5619", "a1a899cd580059b4", "1ff9b3362853a52c",
            "62514f158b53ce9b", "a1782bb05183546e", "6145cbca04d05ebc", "0903bf1ffb248528",
        ]);

        var hinted = SpriteSheetProcessor.Process(walk, frameCountHint: 4);
        AssertSheet(hinted, detected: 8, equalSplit: true, width: 527, height: 120,
                    ["4330133d8b9f6c05", "c75d49df0179e3b9", "d7602c75d87108dc", "4bc32e4bca6c7911"]);

        var contact = ContactSheet.Render(sheet.Frames, excluded: new HashSet<int> { 1, 5 });
        Assert.Equal((2128, 136, "5850ec4b447a2095"), (contact.Width, contact.Height, Fnv1a(contact)));
    }

    public static TheoryData<PetAction, int, string, int, int, string[], string> GridRows => new()
    {
        { PetAction.Walk, 121, "0cd2f7180b47d4ac", 191, 124,
          ["da297ffd3d74968c", "fdaf0c2888e072f4", "ed3ad560907e43a0", "b31f214b18aa03ee", "63793575076d2baa", "83f67480c042c127"],
          "1" },
        { PetAction.Run, 124, "a727fde6dd12b767", 210, 124,
          ["25b7e01ce3d0e6b7", "751deecad5e0de12", "f79aca6b25f573c5", "761218b6a76fb54d", "0c365edc468499d9", "8e9f30ae42531eff"],
          "0.99298642533936654" },
        { PetAction.Idle, 127, "5077177668c6ea63", 194, 131,
          ["13784dc43df524a4", "98daad93a94f0edd", "35c9e7bc86d05c98", "236900700556c73f", "4ba1d1a93876e978", "7c6418168fc4b1a0"],
          "0.93902439024390238" },
        { PetAction.Sit, 129, "d86b223dabd0b5ea", 146, 133,
          ["868b3e0dd76995e2", "85260dd3077fad7f", "a81d12c06d1a2c05", "9e0c1edc5d00a715", "26807b20ae4ccc08", "76ab29c3807867b9"],
          "1.0626" },
        { PetAction.Stretch, 127, "88ae98439f0f7cb2", 199, 131,
          ["2e6ef150979b45af", "67f41e8a545c810a", "df5ed09d5b0a8fa3", "be54edd8e23f3723", "0fecdd952265fea0", "d56bb9d3668fd07a"],
          "0.90786026200873371" },
        { PetAction.Sleep, 71, "65712b3ce962934a", 189, 75,
          ["81262c46120830e0", "09ac6d58776d46c9", "a3ad611d4509624a", "04c7c91b9cccaf73", "a92b1884667147ce", "33a6906dc0812b72"],
          "0.94813432835820899" },
        { PetAction.Fall, 143, "c05c35802852e179", 143, 146,
          ["dd06ab7552e8c9e0", "1183962ec276be0c", "2d836586bd5f1f1a", "690c7a54bc4402b6", "bff28c56e0e2eec6", "1ed84c30d2462b6b"],
          "1.025040516761254" },
        { PetAction.Petted, 144, "708138c94c6b2409", 151, 148,
          ["6dc4feb527f6e70f", "e2db58a1f63cda02", "7c10b7d323c24be5", "ec864207bf74dc4d", "c0192bed9e2a1259", "002d9ab2a2071ec1"],
          "0.9766544117647058" },
    };

    [Theory]
    [MemberData(nameof(GridRows))]
    public void GridRowMatchesTheMac(PetAction action, int sourceHeight, string sourceHash, int width, int height,
                                     string[] frameHashes, string scale)
    {
        var rows = GridSheetProcessor.Process(Fixture("sample-grid8"));
        Assert.Equal(PetAction.GridOrder, rows.Select(r => r.Action));
        var row = rows.Single(r => r.Action == action);
        Assert.Equal((1536, sourceHeight, sourceHash), (row.Source.Width, row.Source.Height, Fnv1a(row.Source)));

        var sheet = row.Result.Get();
        AssertSheet(sheet, detected: 6, equalSplit: false, width, height, frameHashes);

        var walkFrames = rows[0].Result.Get().Frames;
        var suggested = ScaleEstimator.SuggestedScale(action, sheet.Frames, walkFrames);
        // Exact: same doubles as Swift (round-trip formatting compared, not a tolerance).
        Assert.Equal(double.Parse(scale, CultureInfo.InvariantCulture), suggested);
    }

    private static void AssertSheet(ProcessedSheet sheet, int detected, bool equalSplit, int width, int height,
                                    string[] frameHashes)
    {
        Assert.Equal(detected, sheet.DetectedCount);
        Assert.Equal(equalSplit, sheet.UsedEqualSplit);
        Assert.Equal(frameHashes.Length, sheet.Frames.Count);
        Assert.All(sheet.Frames, frame => Assert.Equal((width, height), (frame.Width, frame.Height)));
        Assert.Equal(frameHashes, sheet.Frames.Select(Fnv1a));
    }
}
