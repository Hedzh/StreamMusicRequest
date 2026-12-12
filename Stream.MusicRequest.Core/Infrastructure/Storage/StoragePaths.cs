namespace Stream.MusicRequest.Core.Infrastructure.Storage;

public static class StoragePaths
{
    public const string ProductDirectoryName =
        "StreamMusicRequest";

    public static string RootDirectory =>
        ResolveRootDirectory(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData));

    public static string SettingsDirectory =>
        Path.Combine(
            RootDirectory,
            "Settings");

    public static string AuthDirectory =>
        Path.Combine(
            RootDirectory,
            "Auth");

    public static string LogsDirectory =>
        Path.Combine(
            RootDirectory,
            "Logs");

    public static string SettingsFile(
        string fileName)
    {
        return Path.Combine(
            SettingsDirectory,
            fileName);
    }

    public static string AuthFile(
        string fileName)
    {
        return Path.Combine(
            AuthDirectory,
            fileName);
    }

    public static string ResolveRootDirectory(
        string? localAppData)
    {
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            throw new InvalidOperationException(
                "Не удалось определить каталог LocalAppData для данных SMR.");
        }

        return Path.Combine(
            localAppData,
            ProductDirectoryName);
    }
}
