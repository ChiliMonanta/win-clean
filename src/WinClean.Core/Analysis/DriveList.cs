namespace WinClean.Core.Analysis;

public sealed record DriveSummary(string RootPath, string Label, long TotalBytes, long FreeBytes)
{
    public long UsedBytes => TotalBytes - FreeBytes;

    public double UsedShare => TotalBytes > 0 ? (double)UsedBytes / TotalBytes : 0;
}

public static class DriveList
{
    /// <summary>Lokala och flyttbara enheter som är redo att läsas.</summary>
    public static IReadOnlyList<DriveSummary> GetDrives()
    {
        var result = new List<DriveSummary>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                {
                    continue;
                }

                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Lokal disk" : drive.VolumeLabel;
                result.Add(new DriveSummary(drive.RootDirectory.FullName, label, drive.TotalSize, drive.TotalFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Enheten försvann eller gick inte att läsa; hoppa över den.
            }
        }

        return result;
    }
}
