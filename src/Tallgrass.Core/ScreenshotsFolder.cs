namespace Tallgrass.Core;

/// <summary>Task V17-4d3: the library's Screenshots folder, where the pause menu's Screenshot row saves the game picture (one PNG each).</summary>
public static class ScreenshotsFolder
{
    public const string Name = "Screenshots";

    public static string Path(string libraryRoot) => System.IO.Path.Combine(libraryRoot, Name);

    /// <summary>A file name for a screenshot of <paramref name="gameTitle"/> taken at <paramref name="when"/>: letters, digits, space and dash only.</summary>
    public static string FileName(string gameTitle, DateTime when, string extension = "png")
    {
        var clean = new string([.. gameTitle.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-')]).Trim();
        return $"{(clean.Length == 0 ? "Tallgrass" : clean)} {when:yyyy-MM-dd HH-mm-ss}.{extension}";
    }
}
