using System.Text.Json;
using Stream.MusicRequest.Core.Infrastructure.Storage;
using Stream.MusicRequest.DonationAlerts.Models;

namespace Stream.MusicRequest.DonationAlerts.Storage;

public sealed class DonationAlertsSettingsStorage
{
    private const string FileName = "donationalerts.json";

    private static readonly JsonSerializerOptions SerializerOptions =
        new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

    private readonly JsonFileStore _store;

    public DonationAlertsSettingsStorage(string? settingsDirectory = null)
    {
        _store =
            new JsonFileStore(
                Path.Combine(
                    settingsDirectory ?? StoragePaths.SettingsDirectory,
                    FileName),
                "настройки Donation Alerts",
                clearReadOnlyAttribute: true);
    }

    public DonationAlertsSettings Load()
    {
        var settings =
            _store.Load(
                static () => new DonationAlertsSettings(),
                SerializerOptions);

        NormalizeThresholds(settings);

        return settings;
    }

    public Task SaveAsync(
        DonationAlertsSettings settings)
    {
        if (settings == null)
        {
            throw new ArgumentNullException(
                nameof(settings));
        }

        return _store.SaveAsync(
            settings,
            SerializerOptions);
    }

    private static void NormalizeThresholds(
        DonationAlertsSettings settings)
    {
        var defaults =
            new DonationAlertsSettings()
                .DonationThresholds;

        settings.DonationThresholds ??=
            new Dictionary<string, DonationThresholdSettings>(
                StringComparer.OrdinalIgnoreCase);

        foreach (var currency in new[] { "RUB", "EUR", "USD" })
        {
            if (!settings.DonationThresholds.TryGetValue(
                    currency,
                    out var threshold))
            {
                settings.DonationThresholds[currency] =
                    new DonationThresholdSettings
                    {
                        Normal = defaults[currency].Normal,
                        SuperPriority = defaults[currency].SuperPriority,
                        SkipTrack = defaults[currency].SkipTrack
                    };

                continue;
            }

            if (threshold.SkipTrack <= 0)
            {
                threshold.SkipTrack =
                    defaults[currency].SkipTrack;
            }

            // Файлы, сохранённые промежуточной версией, могли получить 0
            // в обычном или приоритетном пороге. Нулевой порог означает,
            // что классификатор игнорирует все донаты этой валюты,
            // поэтому такие значения восстанавливаем к умолчанию (SMR-004).
            if (threshold.Normal <= 0)
            {
                threshold.Normal =
                    defaults[currency].Normal;
            }

            if (threshold.SuperPriority <= 0)
            {
                threshold.SuperPriority =
                    defaults[currency].SuperPriority;
            }
        }
    }
}
