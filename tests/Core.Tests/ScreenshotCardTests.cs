using Koy.Core.Notch;
using Koy.Core.Screenshots;
using Koy.Core.Settings;

namespace Koy.Core.Tests;

public class ScreenshotFilterTests
{
    [Theory]
    [InlineData(@"C:\Users\a\Pictures\Screenshots\Screenshot 2026-11-28 101500.png")]
    [InlineData(@"C:\x\shot.PNG")]
    [InlineData(@"C:\x\shot.jpg")]
    [InlineData(@"C:\x\shot.jpeg")]
    [InlineData(@"C:\x\shot.bmp")]
    [InlineData(@"C:\x\shot.webp")]
    [InlineData("shot.png")]
    public void Image_files_are_candidates(string path) => Assert.True(ScreenshotFilter.IsCandidate(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\x\notes.txt")]
    [InlineData(@"C:\x\clip.mp4")]
    [InlineData(@"C:\x\folder")]
    [InlineData(@"C:\x\shot.png.tmp")]
    [InlineData(@"C:\x\~shot.png")]
    [InlineData(@"C:\x\.hidden.png")]
    [InlineData(@"C:\x\shot.png.crdownload")]
    [InlineData(@"C:\x\shot.png.part")]
    [InlineData(@"C:\x\")]
    public void Non_images_and_temp_files_are_ignored(string? path) => Assert.False(ScreenshotFilter.IsCandidate(path));

    [Fact]
    public void Temp_marker_in_the_folder_name_does_not_hide_the_file() =>
        Assert.True(ScreenshotFilter.IsCandidate(@"C:\x.tmp\shot.png"));
}

public class ScreenshotEventGateTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
    private const string Path = @"C:\s\a.png";

    [Fact]
    public void First_event_begins_and_duplicates_are_dropped_while_pending()
    {
        var gate = new ScreenshotEventGate();
        Assert.True(gate.TryBegin(Path, T0));
        Assert.False(gate.TryBegin(Path, T0.AddMilliseconds(50)));
        Assert.False(gate.TryBegin(Path.ToUpperInvariant(), T0.AddMilliseconds(60)));
    }

    [Fact]
    public void Same_path_is_ignored_during_cooldown_then_allowed_again()
    {
        var gate = new ScreenshotEventGate(TimeSpan.FromSeconds(10));
        Assert.True(gate.TryBegin(Path, T0));
        gate.Complete(Path, T0.AddSeconds(1));

        Assert.False(gate.TryBegin(Path, T0.AddSeconds(5)));
        Assert.True(gate.TryBegin(Path, T0.AddSeconds(12)));
    }

    [Fact]
    public void Other_paths_are_independent()
    {
        var gate = new ScreenshotEventGate();
        Assert.True(gate.TryBegin(Path, T0));
        Assert.True(gate.TryBegin(@"C:\s\b.png", T0));
    }

    [Fact]
    public void Non_candidates_never_begin()
    {
        var gate = new ScreenshotEventGate();
        Assert.False(gate.TryBegin(@"C:\s\a.png.tmp", T0));
        Assert.False(gate.TryBegin(@"C:\s\a.txt", T0));
    }

    [Fact]
    public void Remembered_set_stays_bounded()
    {
        var gate = new ScreenshotEventGate(TimeSpan.FromSeconds(1));
        for (var i = 0; i < 200; i++)
        {
            var p = $@"C:\s\{i}.png";
            Assert.True(gate.TryBegin(p, T0.AddSeconds(i * 2)));
            gate.Complete(p, T0.AddSeconds(i * 2));
        }

        // Eski kayıtlar atıldıysa süresi dolmuş yol yeniden kabul edilir.
        Assert.True(gate.TryBegin(@"C:\s\0.png", T0.AddSeconds(1000)));
    }
}

public class ScreenshotReadyPolicyTests
{
    [Fact]
    public void Backoff_doubles_and_is_capped()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(100), ScreenshotReadyPolicy.BackoffAfter(1));
        Assert.Equal(TimeSpan.FromMilliseconds(200), ScreenshotReadyPolicy.BackoffAfter(2));
        Assert.Equal(TimeSpan.FromMilliseconds(400), ScreenshotReadyPolicy.BackoffAfter(3));
        Assert.Equal(TimeSpan.FromMilliseconds(1600), ScreenshotReadyPolicy.BackoffAfter(5));
        Assert.Equal(TimeSpan.FromMilliseconds(1600), ScreenshotReadyPolicy.BackoffAfter(50));
        Assert.Equal(TimeSpan.FromMilliseconds(100), ScreenshotReadyPolicy.BackoffAfter(0));
    }

    [Fact]
    public void Retries_stop_at_the_attempt_limit()
    {
        Assert.True(ScreenshotReadyPolicy.ShouldRetry(1));
        Assert.True(ScreenshotReadyPolicy.ShouldRetry(ScreenshotReadyPolicy.MaxAttempts - 1));
        Assert.False(ScreenshotReadyPolicy.ShouldRetry(ScreenshotReadyPolicy.MaxAttempts));
    }

    [Fact]
    public void Total_wait_is_bounded_to_a_few_seconds()
    {
        var total = ScreenshotReadyPolicy.SettleDelay;
        for (var a = 1; a < ScreenshotReadyPolicy.MaxAttempts; a++)
            total += ScreenshotReadyPolicy.BackoffAfter(a);

        Assert.True(total < TimeSpan.FromSeconds(10), total.ToString());
    }
}

public class ScreenshotFolderResolverTests
{
    [Fact]
    public void Known_folder_wins_when_it_exists() =>
        Assert.Equal(@"D:\Shots", ScreenshotFolderResolver.Resolve(@"D:\Shots", @"C:\Pictures", _ => true));

    [Fact]
    public void Falls_back_to_pictures_screenshots_when_known_folder_is_missing()
    {
        var result = ScreenshotFolderResolver.Resolve(@"D:\Shots", @"C:\Pictures\", p => p == @"C:\Pictures\Screenshots");
        Assert.Equal(@"C:\Pictures\Screenshots", result);
    }

    [Fact]
    public void Known_folder_is_kept_when_nothing_exists_yet() =>
        Assert.Equal(@"D:\Shots", ScreenshotFolderResolver.Resolve(@"D:\Shots", @"C:\Pictures", _ => false));

    [Fact]
    public void Pictures_fallback_is_used_when_known_folder_cannot_be_resolved() =>
        Assert.Equal(@"C:\Pictures\Screenshots", ScreenshotFolderResolver.Resolve(null, @"C:\Pictures", _ => false));

    [Fact]
    public void Nothing_resolvable_gives_null() =>
        Assert.Null(ScreenshotFolderResolver.Resolve(null, "", _ => true));
}

public class ScreenshotCardModelTests
{
    private static readonly ScreenshotCardLabels Labels = new("Rafa ekle", "Aç", "Klasörde göster");

    [Fact]
    public void Builds_card_with_name_actions_and_thumbnail_path()
    {
        var card = ScreenshotCardModel.Build(@"C:\s\Ekran görüntüsü 1.png", Labels);

        Assert.Equal(NotchCardKind.Screenshot, card.Kind);
        Assert.Equal("Ekran görüntüsü 1.png", card.Title);
        Assert.Equal("Rafa ekle", card.PrimaryActionLabel);
        Assert.Equal("Aç", card.SecondaryActionLabel);
        Assert.Equal("Klasörde göster", card.TertiaryActionLabel);
        Assert.Equal(@"C:\s\Ekran görüntüsü 1.png", card.ThumbnailPath);
        Assert.True(card.HasPrimaryAction);
        Assert.True(card.HasSecondaryActions);
        Assert.True(card.HasThumbnail);
        Assert.False(card.HasSubtitle);
    }

    [Fact]
    public void Long_names_are_shortened_but_keep_the_extension()
    {
        var name = new string('a', 80) + ".png";
        var card = ScreenshotCardModel.Build(@"C:\s\" + name, Labels);

        Assert.Equal(ScreenshotCardModel.MaxTitleLength, card.Title.Length);
        Assert.EndsWith("….png", card.Title);
    }

    [Fact]
    public void Freshness_expires_after_max_age()
    {
        var saved = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        Assert.True(ScreenshotCardModel.IsFresh(saved, saved.AddSeconds(5)));
        Assert.False(ScreenshotCardModel.IsFresh(saved, saved + ScreenshotCardModel.MaxAge + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Other_cards_have_no_secondary_actions_or_thumbnail()
    {
        var card = new NotchCard(NotchCardKind.Update, "t", "s", "Güncelle");
        Assert.False(card.HasSecondaryActions);
        Assert.False(card.HasThumbnail);
    }

    [Fact]
    public void Setting_is_on_by_default() => Assert.True(new NotchSettings().ShowScreenshotCard);
}
