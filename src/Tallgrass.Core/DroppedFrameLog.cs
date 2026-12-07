using System.Globalization;

namespace Tallgrass.Core;

/// <summary>Appends one line per dropped-frame event (task 1.1) to a plain text log, so a slow session can
/// be diagnosed after the fact without needing to have been watching at the time.</summary>
public sealed class DroppedFrameLog(string path)
{
    public void Record(long frameIndex, int droppedCount, DateTimeOffset at)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.AppendAllText(path, string.Create(
            CultureInfo.InvariantCulture,
            $"{at:O} frame {frameIndex}: dropped {droppedCount}\n"));
    }
}
