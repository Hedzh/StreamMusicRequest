using Stream.MusicRequest.Core.Sources;
using Stream.MusicRequest.Yandex.Sources;
using YandexMusic;

namespace Stream.MusicRequest.Tests;

internal static class YandexUrlTests
{
    public static IEnumerable<TestCase> All()
    {
        var source = new YandexMusicSource(new YandexMusicClient());

        yield return Case("Ссылка: обычный трек", () =>
        {
            Assert.True(source.CanHandleTrackUrl("https://music.yandex.ru/album/123/track/456"), "Трек в альбоме");
            Assert.False(source.CanHandleAlbumUrl("https://music.yandex.ru/album/123/track/456"), "Трек не считается альбомом");
        });

        yield return Case("Ссылка: трек без альбома", () =>
        {
            Assert.True(source.CanHandleTrackUrl("https://music.yandex.ru/track/456"), "Отдельный трек");
        });

        yield return Case("Ссылка: альбом", () =>
        {
            Assert.True(source.CanHandleAlbumUrl("https://music.yandex.ru/album/123"), "Альбом");
            Assert.False(source.CanHandlePlaylistUrl("https://music.yandex.ru/album/123"), "Альбом не является плейлистом");
        });

        yield return Case("Ссылка: плейлист", () =>
        {
            Assert.True(source.CanHandlePlaylistUrl("https://music.yandex.ru/playlists/abc-def"), "Плейлист по uuid");
            Assert.True(source.CanHandlePlaylistUrl("https://music.yandex.ru/users/user/playlists/3"), "Пользовательский плейлист");
            Assert.False(source.CanHandleAlbumUrl("https://music.yandex.ru/playlists/abc-def"), "Плейлист не является альбомом");
        });

        yield return Case("Ссылка: чужой домен отклоняется", () =>
        {
            Assert.False(source.CanHandleUrl("https://example.com/album/1/track/2"), "Чужой домен");
            Assert.False(source.CanHandleTrackUrl("https://example.com/track/2"), "Чужой домен не трек");
        });

        yield return Case("Ссылка: не-URL отклоняется", () =>
        {
            Assert.False(source.CanHandleUrl("not a url"), "Строка не является адресом");
            Assert.False(source.CanHandleUrl(string.Empty), "Пустая строка");
        });

        yield return Case("Ссылка: регистр хоста не важен", () =>
        {
            Assert.True(source.CanHandleUrl("HTTPS://MUSIC.YANDEX.RU/track/1"), "Регистр хоста");
        });

        yield return Case("Резолвер: известный и неизвестный источник", () =>
        {
            var resolver = new MusicSourceResolver(new IMusicSource[] { source });

            Assert.NotNull(resolver.Resolve("https://music.yandex.ru/track/1"), "Известный источник должен находиться");
            Assert.Null(resolver.Resolve("https://example.com/track/1"), "Неизвестный источник");
        });
    }

    private static TestCase Case(string name, Action action) => new(name, action);
}
