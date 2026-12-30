using System.IO;
using System.Windows;
using System.Windows.Media;
using TaskbarLyrics.App;
using Xunit;

namespace TaskbarLyrics.App.Tests;

public sealed class BundledWpfFontServiceTests
{
    private static string ResolveBundledWoff2Path()
        => Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "SourceHanSansSC-VF.ttf.woff2");

    [Fact]
    public void UnpacksBundledWoff2AndResolvesWpfVariableFontFamily()
    {
        var sourcePath = ResolveBundledWoff2Path();
        Assert.True(File.Exists(sourcePath), $"Expected bundled font at {sourcePath}");

        var tempDir = Path.Combine(Path.GetTempPath(), "TaskbarLyrics-font-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var family = BundledWpfFontService.EnsureFontFamilyCore(sourcePath, tempDir);

            Assert.NotNull(family);
            Assert.Contains("Source Han Sans SC VF", family.Source, StringComparison.Ordinal);

            var cachedTtf = Assert.Single(Directory.GetFiles(tempDir, "SourceHanSansSC-VF.ttf", SearchOption.AllDirectories));
            Assert.True(File.Exists(cachedTtf));
            Assert.True(new FileInfo(cachedTtf).Length > 1_000_000);

            var discovered = Fonts.GetFontFamilies(new Uri(Path.GetDirectoryName(cachedTtf) + Path.DirectorySeparatorChar));
            var vfFamily = Assert.Single(discovered);
            var weights = vfFamily.GetTypefaces().Select(static tf => tf.Weight).ToHashSet();
            Assert.Contains(FontWeights.Normal, weights);
            Assert.Contains(FontWeights.Medium, weights);
            Assert.Contains(FontWeights.Bold, weights);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void ReusesLiveFontAcrossBuildDirectoriesDespiteDifferentTimestamps()
    {
        var sourcePath = ResolveBundledWoff2Path();
        var tempDir = Path.Combine(Path.GetTempPath(), "TaskbarLyrics-font-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var firstPath = BundledWpfFontService.EnsureUnpackedTtf(sourcePath, tempDir);
            Assert.NotNull(firstPath);

            var sentinelTime = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(firstPath, sentinelTime);

            var secondPath = BundledWpfFontService.EnsureUnpackedTtf(sourcePath, tempDir);
            Assert.Equal(firstPath, secondPath);
            Assert.Equal(sentinelTime, File.GetLastWriteTimeUtc(firstPath));

            var otherBuild = Path.Combine(tempDir, "second-build.woff2");
            File.Copy(sourcePath, otherBuild);
            File.SetLastWriteTimeUtc(otherBuild, sentinelTime);
            using var held = File.Open(firstPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.Equal(firstPath, BundledWpfFontService.EnsureUnpackedTtf(otherBuild, tempDir));
            Assert.Equal(sentinelTime, File.GetLastWriteTimeUtc(firstPath));
            Assert.True(held.Length > 1_000_000);
            Assert.False(File.Exists(Path.Combine(tempDir, "SourceHanSansSC-VF.ttf")));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ConcurrentPublishDoesNotReplaceTheFontOrTouchTheLegacyCache()
    {
        var sourcePath = ResolveBundledWoff2Path();
        var root = Directory.CreateTempSubdirectory("TaskbarLyrics-font-publish-");
        try
        {
            var old = Path.Combine(root.FullName, "SourceHanSansSC-VF.ttf");
            File.WriteAllText(old, "used by a legacy client");
            var jobs = Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
                BundledWpfFontService.EnsureUnpackedTtf(sourcePath, root.FullName))).ToArray();
            var paths = await Task.WhenAll(jobs);
            var published = Assert.Single(paths.Distinct());
            Assert.NotNull(published);
            Assert.True(new FileInfo(published).Length > 1_000_000);
            Assert.Equal("used by a legacy client", File.ReadAllText(old));
            Assert.Empty(root.GetFiles("*.tmp", SearchOption.AllDirectories));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void ReturnsNullSafelyWhenSourceMissingOrCorrupted()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "TaskbarLyrics-font-invalid-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            Assert.Null(BundledWpfFontService.EnsureFontFamilyCore(Path.Combine(tempDir, "missing.woff2"), tempDir));

            var corruptPath = Path.Combine(tempDir, "corrupt.woff2");
            File.WriteAllBytes(corruptPath, "not-a-valid-woff2-font-file"u8.ToArray());

            Assert.Null(BundledWpfFontService.EnsureFontFamilyCore(corruptPath, tempDir));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
