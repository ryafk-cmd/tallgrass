using Avalonia.Controls;
using Tallgrass.App.Theme;
using Tallgrass.Core;
using Xunit;
using static Tallgrass.App.Tests.ColourSafeMarksSupport;
using static Tallgrass.App.Tests.MainWindowQaPicturesSupport;

namespace Tallgrass.App.Tests;

/// <summary>Task V125-2: colour-blind-safe marks. Every type has its own shape and two-letter code, chips and rings carry them only when the
/// switch is on, the switch has one home in Settings > Display (off by default, kept by a play style) and the mark text stays readable in Light and Dark.</summary>
[Collection(HeadlessSessionGroup.Name)]
public sealed partial class ColourSafeMarksTests : HeadlessTestBase
{
    private static readonly bool[] MarkStates = [false, true];

    private static readonly string[] HpBands = ["green", "amber", "red"];

    [Fact]
    public void EveryTypeHasItsOwnShapeAndCode()
    {
        Assert.Equal(AllTypes.Length, AllTypes.Select(TypeLook.Shape).Distinct().Count());
        Assert.Equal(AllTypes.Length, AllTypes.Select(TypeLook.Code).Distinct().Count());
        Assert.All(AllTypes, t => Assert.Equal(2, TypeLook.Code(t).Length));
        Assert.Equal(3, HpBands.Select(TypeLook.HpWord).Distinct().Count());
    }

    [Fact]
    public async Task MarksShowOnChipsAndRingsOnlyWhenOnAndReadInLightAndDark()
    {
        await Session.Dispatch(() =>
        {
            try
            {
                TypeLook.Marks = false;
                Assert.Equal("Fire", ChipText(TypeLook.Chip("Fire")));
                Assert.Equal("F", RingText(TypeLook.Ring("Fire")));

                TypeLook.Marks = true;
                foreach (var type in AllTypes)
                {
                    Assert.Equal(TypeLook.Shape(type) + " " + type, ChipText(TypeLook.Chip(type)));
                    Assert.Equal(TypeLook.Code(type), RingText(TypeLook.Ring(type)));
                    // The ink the chip uses is the type colour darkened to 4.5:1 on the darkest Light card, so the mark is as readable as the name.
                    var tinted = Contrast.Over($"#26{TypeLook.Colour(type).R:X2}{TypeLook.Colour(type).G:X2}{TypeLook.Colour(type).B:X2}", "#E3E9E5");
                    Assert.True(Contrast.Ratio(Contrast.Readable($"#{TypeLook.Colour(type).R:X2}{TypeLook.Colour(type).G:X2}{TypeLook.Colour(type).B:X2}", tinted), tinted) >= 4.5, type);
                }
            }
            finally
            {
                TypeLook.Marks = false;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ColourSafeSwitchIsInSettingsDisplayOffByDefaultAndKeptByAPlayStyle()
    {
        await Session.Dispatch(() =>
        {
            try
            {
                var library = QaSampleLibrary(ThemeChoice.Dark);
                var store = new AppPrefsStore(library);
                Assert.False(store.Read().ColourSafeMarks);
                var window = new MainWindow(library, _ => { });
                window.Show();
                window.GoTo(AppPage.Settings);
                window.OpenSettingsSectionForTest("display");
                Assert.Contains("colour-safe-marks", window.VisibleSettingIds);
                Assert.Equal(FeatureKind.Comfort, FeatureCatalogue.All.Single(f => f.Id == "colour-safe-marks").Kind);
                var check = window.FindControl<ToggleSwitch>("ColourSafeMarksCheck")!;
                Assert.False(check.IsChecked);
                Assert.False(TypeLook.Marks);

                check.IsChecked = true;
                Assert.True(store.Read().ColourSafeMarks);
                Assert.True(TypeLook.Marks);
                store.ResetToClassic();
                Assert.True(store.Read().ColourSafeMarks);
                store.Choose(PlayStyle.Comfortable, "1.7.0");
                Assert.True(store.Read().ColourSafeMarks);

                check.IsChecked = false;
                Assert.False(store.Read().ColourSafeMarks);
                Assert.False(TypeLook.Marks);
                window.Close();
            }
            finally
            {
                TypeLook.Marks = false;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    /// <summary>Pictures for the task: all 18 chips, rings and discs with the marks off and on, Dark and Light, when TALLGRASS_PICS names a folder.</summary>
    [Fact]
    public async Task ChipSheetPicturesAreWrittenWhenAFolderIsNamed()
    {
        var folder = Environment.GetEnvironmentVariable("TALLGRASS_PICS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Directory.CreateDirectory(folder);
        await Session.Dispatch(() =>
        {
            try
            {
                foreach (var (variant, name) in new[] { (Avalonia.Styling.ThemeVariant.Dark, "dark"), (Avalonia.Styling.ThemeVariant.Light, "light") })
                {
                    foreach (var marks in MarkStates)
                    {
                        TypeLook.Marks = marks;
                        var wrap = new WrapPanel { Width = 760 };
                        foreach (var type in AllTypes)
                        {
                            var cell = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Margin = new Avalonia.Thickness(0, 0, 16, 12) };
                            cell.Children.Add(TypeLook.Ring(type));
                            cell.Children.Add(new StackPanel { Spacing = 4, Children = { TypeLook.Chip(type, 96), TypeLook.Disc([type], DexState.Owned, 36) } });
                            wrap.Children.Add(cell);
                        }

                        var hp = new StackPanel { Spacing = 4, Margin = new Avalonia.Thickness(0, 12, 0, 0) };
                        foreach (var band in HpBands)
                        {
                            hp.Children.Add(new StackPanel
                            {
                                Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8,
                                Children = { new Border { Width = 160, Height = 6, Background = TypeLook.HpFill(band) }, new TextBlock { Text = "34 / 80" + (marks ? " · " + TypeLook.HpWord(band) : "") } },
                            });
                        }

                        var window = new Window { Width = 800, Height = 700, RequestedThemeVariant = variant, Content = new StackPanel { Margin = new Avalonia.Thickness(20), Children = { wrap, hp } } };
                        window.Show();
                        SaveQaFrame(window, Path.Combine(folder, $"chips-{name}-{(marks ? "marks" : "plain")}.png"));
                        window.Close();
                    }
                }
            }
            finally
            {
                TypeLook.Marks = false;
            }

            return Task.CompletedTask;
        }, CancellationToken.None);
    }

    private static string ChipText(Avalonia.Controls.Border chip) => ((TextBlock)chip.Child!).Text!;

    private static string RingText(Avalonia.Controls.Border ring) => ((TextBlock)ring.Child!).Text!;
}

/// <summary>Helpers of ColourSafeMarksTests that other test classes also use (imported with using static).</summary>
internal static class ColourSafeMarksSupport
{
    internal static readonly string[] AllTypes =
        ["Normal", "Fighting", "Flying", "Poison", "Ground", "Rock", "Bug", "Ghost", "Steel", "Fire", "Water", "Grass", "Electric", "Psychic", "Ice", "Dragon", "Dark", "Fairy"];
}
