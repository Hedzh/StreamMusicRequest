using Stream.MusicRequest.Core.Models;
using Stream.MusicRequest.Core.Services;
using Stream.MusicRequest.Core.Sources;

namespace Stream.MusicRequest.Tests;

internal sealed class FakeMusicSource :
    IPlayableMusicSource,
    IAlbumMusicSource,
    IPlaylistMusicSource
{
    public string Name => "Fake Music";

    public Track? TrackToResolve { get; set; } =
        new()
        {
            Id = "track-1",
            Title = "Test Track",
            Artist = "Test Artist",
            Duration = TimeSpan.FromSeconds(120)
        };

    public MusicAlbum? AlbumToResolve { get; set; }

    public bool CanHandleUrl(string url) =>
        !string.IsNullOrWhiteSpace(url) &&
        url.StartsWith("https://fake/", StringComparison.Ordinal);

    public bool CanHandleTrackUrl(string url) =>
        CanHandleUrl(url) &&
        url.Contains("/track/", StringComparison.Ordinal);

    public bool CanHandleAlbumUrl(string url) =>
        CanHandleUrl(url) &&
        url.Contains("/album/", StringComparison.Ordinal);

    public bool CanHandlePlaylistUrl(string url) =>
        CanHandleUrl(url) &&
        url.Contains("/playlist/", StringComparison.Ordinal);

    public Task<Track?> ResolveTrackAsync(string url) =>
        Task.FromResult(TrackToResolve);

    public Task<string?> GetPlaybackUrlAsync(Track track) =>
        Task.FromResult<string?>("https://fake/stream.mp3");

    public Task<MusicAlbum?> ResolveAlbumAsync(string url) =>
        Task.FromResult(AlbumToResolve);

    public Task<MusicAlbum?> ResolvePlaylistAsync(string url) =>
        Task.FromResult(AlbumToResolve);
}

internal sealed class FakeSourceResolver : IMusicSourceResolver
{
    private readonly IMusicSource[] _sources;

    public FakeSourceResolver(params IMusicSource[] sources)
    {
        _sources = sources;
    }

    public IMusicSource? Resolve(string url)
    {
        foreach (var source in _sources)
        {
            if (source.CanHandleUrl(url))
            {
                return source;
            }
        }

        return null;
    }
}

internal sealed class FakeBanService : IBanService
{
    public HashSet<string> BannedUsers { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> BannedTracks { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? BanChanged;

    public bool IsUserBanned(string username) =>
        BannedUsers.Contains(username?.Trim() ?? string.Empty);

    public bool IsTrackBanned(string source, string trackId) =>
        BannedTracks.Contains($"{source}|{trackId}");

    public Task BanUserAsync(string username)
    {
        BannedUsers.Add(username);
        BanChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task UnbanUserAsync(string username)
    {
        BannedUsers.Remove(username);
        BanChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task BanTrackAsync(
        string source,
        string trackId,
        string title,
        string artist,
        string sourceUrl)
    {
        BannedTracks.Add($"{source}|{trackId}");
        BanChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task UnbanTrackAsync(string source, string trackId)
    {
        BannedTracks.Remove($"{source}|{trackId}");
        BanChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public IReadOnlyList<BannedUser> GetBannedUsers() =>
        Array.Empty<BannedUser>();

    public IReadOnlyList<BannedTrack> GetBannedTracks() =>
        Array.Empty<BannedTrack>();
}

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        // Каталог создаётся рядом с тестовой сборкой: в некоторых окружениях
        // запись в системный %TEMP% ограничена, а каталог сборки доступен.
        var root = System.IO.Path.Combine(
            AppContext.BaseDirectory,
            "smr-test-temp");

        Directory.CreateDirectory(root);

        Path = System.IO.Path.Combine(
            root,
            "run-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(
                         Path,
                         "*",
                         SearchOption.AllDirectories))
            {
                var attributes = File.GetAttributes(file);

                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(
                        file,
                        attributes & ~FileAttributes.ReadOnly);
                }
            }

            Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // Временный каталог не должен влиять на результат теста.
        }
    }
}
